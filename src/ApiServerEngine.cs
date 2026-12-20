using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace ACTU
{
    public static class ApiServerEngine
    {
        private static TcpListener Listener = null;
        public static volatile bool IsRunning = false;
        public static int Port = 11440;
        public static bool EnableWebForApi = false;
        public static int RequestCount = 0;
        private static readonly object LogLock = new object();
        private static StringBuilder ApiLog = new StringBuilder();
        public static HardwareProfile HostHw = new HardwareProfile();

        private static void Log(string msg)
        {
            lock (LogLock)
            {
                ApiLog.AppendLine("[" + DateTime.Now.ToString("HH:mm:ss") + "] " + msg);
                if (ApiLog.Length > 24000) ApiLog.Remove(0, 8000);
            }
        }
        public static string GetLog() { lock (LogLock) { return ApiLog.ToString(); } }

        public static bool Start(int port, bool enableWeb, HardwareProfile hw)
        {
            if (IsRunning) return true;
            Port = port > 1024 ? port : 11440;
            EnableWebForApi = enableWeb;
            HostHw = hw ?? new HardwareProfile();
            try
            {
                Listener = new TcpListener(IPAddress.Loopback, Port);
                Listener.Start();
                IsRunning = true;
                Log("OpenAI-Compatible ACTU API Server ONLINE at http://127.0.0.1:" + Port + "/v1");
                Thread th = new Thread(new ThreadStart(AcceptLoop));
                th.IsBackground = true; th.Start();
                return true;
            }
            catch (Exception ex) { Log("[ERROR] Port " + Port + ": " + ex.Message); return false; }
        }

        public static void Stop()
        {
            IsRunning = false;
            try { if (Listener != null) Listener.Stop(); } catch { }
            Listener = null;
            Log("API Server stopped.");
        }

        private static void AcceptLoop()
        {
            while (IsRunning)
            {
                try
                {
                    TcpClient c = Listener.AcceptTcpClient();
                    ThreadPool.QueueUserWorkItem(new WaitCallback(delegate(object st) { HandleClient(c); }));
                }
                catch { if (!IsRunning) break; }
            }
        }

        private static void HandleClient(TcpClient client)
        {
            try
            {
                using (client)
                using (NetworkStream ns = client.GetStream())
                {
                    ns.ReadTimeout = 20000;
                    string hdr = ReadHeaders(ns);
                    if (string.IsNullOrEmpty(hdr)) return;
                    string[] lines = hdr.Split(new string[] { "\r\n" }, StringSplitOptions.None);
                    if (lines.Length == 0) return;
                    string[] parts = lines[0].Split(' ');
                    if (parts.Length < 2) return;
                    string method = parts[0].ToUpperInvariant();
                    string path = parts[1];
                    int q = path.IndexOf('?'); if (q >= 0) path = path.Substring(0, q);

                    int contentLen = 0;
                    for (int i = 1; i < lines.Length; i++)
                    {
                        int col = lines[i].IndexOf(':');
                        if (col > 0 && lines[i].Substring(0, col).Trim().ToLowerInvariant() == "content-length")
                            int.TryParse(lines[i].Substring(col + 1).Trim(), out contentLen);
                    }
                    string body = "";
                    if (contentLen > 0 && contentLen < 10 * 1024 * 1024)
                    {
                        byte[] buf = new byte[contentLen]; int tot = 0;
                        while (tot < contentLen) { int n = ns.Read(buf, tot, contentLen - tot); if (n <= 0) break; tot += n; }
                        body = Encoding.UTF8.GetString(buf, 0, tot);
                    }

                    if (method == "OPTIONS") { SendCors(ns, "204 No Content", "text/plain", new byte[0]); return; }
                    RequestCount++; Log(method + " " + path);

                    if (method == "GET" && (path == "/v1/models" || path == "/models"))
                    {
                        List<ChildAiSpec> agents = ForgeEngine.ListCreatedAis();
                        List<Dictionary<string, object>> data = new List<Dictionary<string, object>>();
                        for (int i = 0; i < agents.Count; i++)
                            if (!agents[i].ActuNativeOnly) data.Add(new Dictionary<string, object> { { "id", agents[i].Name }, { "object", "model" }, { "owned_by", "actu-local" } });
                        SendJson(ns, new Dictionary<string, object> { { "object", "list" }, { "data", data } });
                        return;
                    }

                    if (method == "POST" && (path == "/v1/chat/completions" || path == "/chat/completions"))
                    {
                        JavaScriptSerializer ser = new JavaScriptSerializer(); ser.MaxJsonLength = 20 * 1024 * 1024;
                        Dictionary<string, object> req = ser.Deserialize<Dictionary<string, object>>(body) ?? new Dictionary<string, object>();
                        string reqModel = req.ContainsKey("model") && req["model"] != null ? req["model"].ToString() : "";

                        List<ChildAiSpec> agents = ForgeEngine.ListCreatedAis();
                        ChildAiSpec chosen = null;
                        for (int i = 0; i < agents.Count; i++)
                            if (agents[i].Name.Equals(reqModel, StringComparison.OrdinalIgnoreCase)) { chosen = agents[i]; break; }
                        if (chosen != null && chosen.ActuNativeOnly)
                        {
                            SendJson(ns, new Dictionary<string, object> { { "error", new Dictionary<string, string> { { "message", "Open this ACTU Native model in Workbench." } } } });
                            return;
                        }
                        if (chosen == null)
                            for (int i = 0; i < agents.Count; i++)
                                if (!agents[i].ActuNativeOnly) { chosen = agents[i]; break; }
                        if (chosen == null) { SendJson(ns, new Dictionary<string, object> { { "error", new Dictionary<string, string> { { "message", "No ACTU trained AI found." } } } }); return; }

                        string gguf = Path.IsPathRooted(chosen.BaseGgufFile) ? chosen.BaseGgufFile : Path.Combine(LlamaEngine.GgufDir, chosen.BaseGgufFile);
                        if (!LlamaEngine.StartModel(gguf, chosen.LoraAdapterPath, chosen.ContextLen, chosen.GpuLayers, null))
                        { SendJson(ns, new Dictionary<string, object> { { "error", new Dictionary<string, string> { { "message", "Failed to start engine for " + chosen.Name } } } }); return; }

                        List<Dictionary<string, string>> msgs = ForgeEngine.BuildIdentitySeedMessages(chosen, HostHw);
                        IEnumerable inMsgs = req.ContainsKey("messages") ? (req["messages"] as IEnumerable) : null;
                        string lastUser = "";
                        if (inMsgs != null)
                        {
                            foreach (object o in inMsgs)
                            {
                                Dictionary<string, object> m = o as Dictionary<string, object>;
                                if (m == null) continue;
                                string r = m.ContainsKey("role") && m["role"] != null ? m["role"].ToString() : "user";
                                string c = m.ContainsKey("content") && m["content"] != null ? m["content"].ToString() : "";
                                if (r == "user") lastUser = c;
                                msgs.Add(new Dictionary<string, string> { { "role", r }, { "content", c } });
                            }
                        }
                        if (EnableWebForApi && !string.IsNullOrEmpty(lastUser))
                        {
                            string web = ToolsAndMemory.WebSearch(lastUser, 3);
                            if (!string.IsNullOrEmpty(web)) msgs.Insert(msgs.Count - 1, new Dictionary<string, string> { { "role", "system" }, { "content", "[LIVE WEB]:\n" + web } });
                        }

                        double temp = req.ContainsKey("temperature") && req["temperature"] != null ? HardwareEngine.ParseDbl(req["temperature"].ToString()) : chosen.Temperature;
                        Dictionary<string, object> res = LlamaEngine.ChatCompletion(msgs, temp, chosen.TopP, chosen.TopK, chosen.MinP, chosen.RepeatPenalty, chosen.MaxTokens, chosen.Seed);
                        string reply = res.ContainsKey("reply") ? res["reply"].ToString() : "";
                        Log("  -> Served by " + chosen.Name + " (" + res["tokens_per_sec"] + " tok/s)");

                        SendJson(ns, new Dictionary<string, object>
                        {
                            { "id", "chatcmpl-actu-" + DateTime.Now.Ticks }, { "object", "chat.completion" },
                            { "created", (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds }, { "model", chosen.Name },
                            { "choices", new object[] { new Dictionary<string, object> { { "index", 0 }, { "message", new Dictionary<string, string> { { "role", "assistant" }, { "content", reply } } }, { "finish_reason", "stop" } } } },
                            { "usage", new Dictionary<string, object> { { "completion_tokens", res["tokens"] } } }
                        });
                        return;
                    }
                    SendCors(ns, "404 Not Found", "text/plain", Encoding.UTF8.GetBytes("ACTU API: GET /v1/models or POST /v1/chat/completions"));
                }
            }
            catch (Exception ex) { Log("[ERR] " + ex.Message); }
        }

        private static string ReadHeaders(NetworkStream ns)
        {
            MemoryStream ms = new MemoryStream(); int st = 0;
            while (ms.Length < 65536) { int b = ns.ReadByte(); if (b < 0) break; ms.WriteByte((byte)b); if (b == '\r' && (st == 0 || st == 2)) st++; else if (b == '\n' && (st == 1 || st == 3)) st++; else st = 0; if (st == 4) break; }
            return Encoding.ASCII.GetString(ms.ToArray());
        }

        private static void SendCors(NetworkStream ns, string status, string ctype, byte[] data)
        {
            string h = "HTTP/1.1 " + status + "\r\nContent-Type: " + ctype + "\r\nContent-Length: " + data.Length +
                       "\r\nAccess-Control-Allow-Origin: *\r\nAccess-Control-Allow-Headers: *\r\nAccess-Control-Allow-Methods: GET, POST, OPTIONS\r\nConnection: close\r\n\r\n";
            byte[] hb = Encoding.ASCII.GetBytes(h); ns.Write(hb, 0, hb.Length); if (data.Length > 0) ns.Write(data, 0, data.Length); ns.Flush();
        }

        private static void SendJson(NetworkStream ns, object obj)
        {
            JavaScriptSerializer ser = new JavaScriptSerializer(); ser.MaxJsonLength = 20 * 1024 * 1024;
            SendCors(ns, "200 OK", "application/json; charset=utf-8", Encoding.UTF8.GetBytes(ser.Serialize(obj)));
        }
    }
}
