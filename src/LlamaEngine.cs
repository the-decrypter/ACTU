using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace ACTU
{
    public class GgufCatalogEntry
    {
        public string TierName;
        public string DisplayName;
        public string FileName;
        public string DirectUrl;
        public double SizeGb;
        public int MinVramGb;
        public string Notes;

        public GgufCatalogEntry(string tier, string display, string file, string url, double gb, int vram, string notes)
        {
            TierName = tier; DisplayName = display; FileName = file; DirectUrl = url; SizeGb = gb; MinVramGb = vram; Notes = notes;
        }
    }


    public class StudentBaseSpec
    {
        public string TierLabel;
        public string HfRepoId;
        public string MatchingGgufFile;
        public string MatchingGgufUrl;
        public double ParamBillions;
        public double SizeGb;
        public double SecPerStepRtx;
        public double SecPerStepCpu;

        public StudentBaseSpec(string tier, string hfId, string ggufFile, string ggufUrl, double b, double gb, double rtxSec, double cpuSec)
        {
            TierLabel = tier; HfRepoId = hfId; MatchingGgufFile = ggufFile; MatchingGgufUrl = ggufUrl;
            ParamBillions = b; SizeGb = gb; SecPerStepRtx = rtxSec; SecPerStepCpu = cpuSec;
        }
    }

    public static class LlamaEngine
    {
        public static string AppDataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ACTU");
        public static string EngineDir  = Path.Combine(AppDataDir, "llama-engine");
        public static string GgufDir    = Path.Combine(AppDataDir, "GGUF-Models");
        public static int ServerPort    = 18080;

        private static Process ServerProc = null;
        public static string ActiveGgufPath = "";
        public static string ActiveLoraPath = "";
        public static string ActiveModelAlias = "";


        // Paired Student Training Bases (100% Non-Gated HuggingFace -> Exact Matching GGUF for --lora!)
        public static readonly StudentBaseSpec[] StudentBases = new StudentBaseSpec[]
        {
            new StudentBaseSpec(
                "NANO 0.5B (Fastest Real QLoRA Training)",
                "Qwen/Qwen2.5-0.5B-Instruct",
                "Qwen2.5-0.5B-Instruct-Q4_K_M.gguf",
                "https://huggingface.co/bartowski/Qwen2.5-0.5B-Instruct-GGUF/resolve/main/Qwen2.5-0.5B-Instruct-Q4_K_M.gguf",
                0.5, 0.40, 0.9, 6.5),
            new StudentBaseSpec(
                "SWIFT 1.5B (Fast Smart Student -- Recommended)",
                "Qwen/Qwen2.5-1.5B-Instruct",
                "Qwen2.5-1.5B-Instruct-Q4_K_M.gguf",
                "https://huggingface.co/bartowski/Qwen2.5-1.5B-Instruct-GGUF/resolve/main/Qwen2.5-1.5B-Instruct-Q4_K_M.gguf",
                1.5, 1.12, 1.8, 14.0),
            new StudentBaseSpec(
                "CORE 3B (Balanced Student -- RTX 3070 Sweet Spot)",
                "Qwen/Qwen2.5-3B-Instruct",
                "Qwen2.5-3B-Instruct-Q4_K_M.gguf",
                "https://huggingface.co/bartowski/Qwen2.5-3B-Instruct-GGUF/resolve/main/Qwen2.5-3B-Instruct-Q4_K_M.gguf",
                3.0, 1.93, 3.2, 26.0),
            new StudentBaseSpec(
                "CODER 3B (Dedicated Code Student)",
                "Qwen/Qwen2.5-Coder-3B-Instruct",
                "Qwen2.5-Coder-3B-Instruct-Q4_K_M.gguf",
                "https://huggingface.co/bartowski/Qwen2.5-Coder-3B-Instruct-GGUF/resolve/main/Qwen2.5-Coder-3B-Instruct-Q4_K_M.gguf",
                3.0, 1.93, 3.2, 26.0),
            new StudentBaseSpec(
                "APEX 7B (Flagship 4-bit QLoRA -- 8GB VRAM)",
                "Qwen/Qwen2.5-7B-Instruct",
                "Qwen2.5-7B-Instruct-Q4_K_M.gguf",
                "https://huggingface.co/bartowski/Qwen2.5-7B-Instruct-GGUF/resolve/main/Qwen2.5-7B-Instruct-Q4_K_M.gguf",
                7.0, 4.68, 6.8, 58.0)
        };

        // 100% Free, Non-Gated Hugging Face Direct GGUF Downloads (ZERO Account Needed!)
        public static readonly GgufCatalogEntry[] Catalog = new GgufCatalogEntry[]
        {
            new GgufCatalogEntry(
                "APEX (Opus-Class / 8B)",
                "Dolphin 3.0 Llama 3.1 8B (Uncensored Flagship)",
                "Dolphin3.0-Llama3.1-8B-Q4_K_M.gguf",
                "https://huggingface.co/bartowski/Dolphin3.0-Llama3.1-8B-GGUF/resolve/main/Dolphin3.0-Llama3.1-8B-Q4_K_M.gguf",
                4.92, 6, "Raw unfiltered 8B flagship; zero refusals, strong reasoning."),
            new GgufCatalogEntry(
                "REASONER (DeepSeek-R1 7B)",
                "DeepSeek-R1 Distill Qwen 7B (Chain-of-Thought)",
                "DeepSeek-R1-Distill-Qwen-7B-Q4_K_M.gguf",
                "https://huggingface.co/bartowski/DeepSeek-R1-Distill-Qwen-7B-GGUF/resolve/main/DeepSeek-R1-Distill-Qwen-7B-Q4_K_M.gguf",
                4.68, 6, "Step-by-step math, architecture & deep reasoning specialist."),
            new GgufCatalogEntry(
                "CORE (Sonnet-Class / 7B)",
                "Qwen 2.5 7B Instruct (Balanced All-Rounder)",
                "Qwen2.5-7B-Instruct-Q4_K_M.gguf",
                "https://huggingface.co/bartowski/Qwen2.5-7B-Instruct-GGUF/resolve/main/Qwen2.5-7B-Instruct-Q4_K_M.gguf",
                4.68, 6, "Fast, smart general-purpose workhorse for 8GB GPUs."),
            new GgufCatalogEntry(
                "CODER (Engineering / 7B)",
                "Qwen 2.5 Coder 7B Instruct (Code Specialist)",
                "Qwen2.5-Coder-7B-Instruct-Q4_K_M.gguf",
                "https://huggingface.co/bartowski/Qwen2.5-Coder-7B-Instruct-GGUF/resolve/main/Qwen2.5-Coder-7B-Instruct-Q4_K_M.gguf",
                4.68, 6, "Best-in-class 7B C++/C#/Python/JS software engineer."),
            new GgufCatalogEntry(
                "SWIFT (Haiku-Class / 3B)",
                "Llama 3.2 3B Instruct (Fast & Snappy)",
                "Llama-3.2-3B-Instruct-Q4_K_M.gguf",
                "https://huggingface.co/bartowski/Llama-3.2-3B-Instruct-GGUF/resolve/main/Llama-3.2-3B-Instruct-Q4_K_M.gguf",
                2.02, 4, "Blazing fast responses (~100+ tok/s on RTX 3070)."),
            new GgufCatalogEntry(
                "NANO (Spark-Class / 1B)",
                "Llama 3.2 1B Instruct (Ultra-Light / Any PC)",
                "Llama-3.2-1B-Instruct-Q4_K_M.gguf",
                "https://huggingface.co/bartowski/Llama-3.2-1B-Instruct-GGUF/resolve/main/Llama-3.2-1B-Instruct-Q4_K_M.gguf",
                0.81, 2, "Runs instantly even on laptops or CPU-only PCs.")
        };

        public static void InitDirs()
        {
            Directory.CreateDirectory(AppDataDir);
            Directory.CreateDirectory(EngineDir);
            Directory.CreateDirectory(GgufDir);
        }

        public static string FindLlamaServerExe()
        {
            string local = Path.Combine(EngineDir, "llama-server.exe");
            if (File.Exists(local)) return local;
            // Check nested extraction folder
            if (Directory.Exists(EngineDir))
            {
                string[] hits = Directory.GetFiles(EngineDir, "llama-server.exe", SearchOption.AllDirectories);
                if (hits.Length > 0) return hits[0];
            }
            string onPath = HardwareEngine.RunProcessCapture("where", "llama-server.exe", 3000).Trim();
            if (!string.IsNullOrEmpty(onPath))
            {
                string first = onPath.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)[0];
                if (File.Exists(first)) return first;
            }
            return "";
        }

        public static bool IsServerOnline()
        {
            try
            {
                using (TcpClient c = new TcpClient())
                {
                    IAsyncResult ar = c.BeginConnect("127.0.0.1", ServerPort, null, null);
                    bool ok = ar.AsyncWaitHandle.WaitOne(220);
                    if (ok && c.Connected) { c.EndConnect(ar); return true; }
                }
            }
            catch { }
            return false;
        }

        // Downloads official llama.cpp prebuilt Windows binaries directly from GitHub Releases (ZERO account!)
        public static bool InstallOrUpdateEngine(string backend, bool forceReinstall, Action<string> log)
        {
            InitDirs();
            string existing = FindLlamaServerExe();
            if (!forceReinstall && !string.IsNullOrEmpty(existing))
            {
                log("[SKIPPED] Native llama.cpp engine already installed at: " + existing);
                return true;
            }

            try
            {
                log("[ENGINE] Querying latest ggml-org/llama.cpp Windows release (" + backend.ToUpperInvariant() + ")...");
                using (WebClient wc = new WebClient())
                {
                    wc.Headers.Add("User-Agent", "ACTU-Workstation/1.0");
                    string json = wc.DownloadString("https://api.github.com/repos/ggml-org/llama.cpp/releases/latest");
                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    ser.MaxJsonLength = 20 * 1024 * 1024;
                    Dictionary<string, object> rel = ser.Deserialize<Dictionary<string, object>>(json);
                    string tag = rel != null && rel.ContainsKey("tag_name") ? rel["tag_name"].ToString() : "latest";
                    log("  Latest llama.cpp build: " + tag);

                    IEnumerable assets = rel != null && rel.ContainsKey("assets") ? (rel["assets"] as IEnumerable) : null;
                    string mainUrl = "";
                    string mainName = "";
                    string cudartUrl = "";
                    string cudartName = "";

                    if (assets != null)
                    {
                        foreach (object a in assets)
                        {
                            Dictionary<string, object> ad = a as Dictionary<string, object>;
                            if (ad == null) continue;
                            string name = ad.ContainsKey("name") ? ad["name"].ToString() : "";
                            string url = ad.ContainsKey("browser_download_url") ? ad["browser_download_url"].ToString() : "";
                            string low = name.ToLowerInvariant();
                            if (!low.EndsWith(".zip") || !low.Contains("win") || !low.Contains("x64")) continue;

                            if (backend == "cuda")
                            {
                                if (low.Contains("cudart") && low.Contains("12.4")) { cudartUrl = url; cudartName = name; }
                                if (low.Contains("bin-win-cuda-12.4") && !low.Contains("cudart")) { mainUrl = url; mainName = name; }
                            }
                            else if (backend == "vulkan")
                            {
                                if (low.Contains("bin-win-vulkan")) { mainUrl = url; mainName = name; }
                            }
                            else
                            {
                                if (low.Contains("bin-win-cpu")) { mainUrl = url; mainName = name; }
                            }
                        }
                        // Fallback to Vulkan or CPU if exact CUDA 12.4 asset name changed
                        if (string.IsNullOrEmpty(mainUrl))
                        {
                            foreach (object a in assets)
                            {
                                Dictionary<string, object> ad = a as Dictionary<string, object>;
                                if (ad == null) continue;
                                string name = ad.ContainsKey("name") ? ad["name"].ToString() : "";
                                string url = ad.ContainsKey("browser_download_url") ? ad["browser_download_url"].ToString() : "";
                                string low = name.ToLowerInvariant();
                                if (low.EndsWith(".zip") && low.Contains("bin-win-vulkan-x64")) { mainUrl = url; mainName = name; break; }
                                if (low.EndsWith(".zip") && low.Contains("bin-win-cpu-x64")) { mainUrl = url; mainName = name; }
                            }
                        }
                    }

                    if (string.IsNullOrEmpty(mainUrl))
                    {
                        log("  Could not match asset in GitHub JSON; falling back to winget install llama.cpp...");
                        HardwareEngine.RunProcessStreaming("winget", "install -e --id ggml.llamacpp --accept-package-agreements --accept-source-agreements --silent", log);
                        return !string.IsNullOrEmpty(FindLlamaServerExe());
                    }

                    StopServer();
                    string zipMain = Path.Combine(Path.GetTempPath(), mainName);
                    log("  Downloading " + mainName + " ...");
                    wc.DownloadFile(mainUrl, zipMain);
                    log("  Extracting to " + EngineDir + " ...");
                    HardwareEngine.RunProcessCapture("powershell.exe", "-NoProfile -Command \"Expand-Archive -Path '" + zipMain + "' -DestinationPath '" + EngineDir + "' -Force\"", 60000);
                    try { File.Delete(zipMain); } catch { }

                    if (!string.IsNullOrEmpty(cudartUrl))
                    {
                        string zipCu = Path.Combine(Path.GetTempPath(), cudartName);
                        log("  Downloading CUDA runtime DLLs (" + cudartName + ")...");
                        wc.DownloadFile(cudartUrl, zipCu);
                        HardwareEngine.RunProcessCapture("powershell.exe", "-NoProfile -Command \"Expand-Archive -Path '" + zipCu + "' -DestinationPath '" + EngineDir + "' -Force\"", 60000);
                        try { File.Delete(zipCu); } catch { }
                    }

                    string exe = FindLlamaServerExe();
                    if (!string.IsNullOrEmpty(exe))
                    {
                        log("[OK] Free native llama.cpp engine ready: " + exe);
                        return true;
                    }
                }
            }
            catch (Exception ex)
            {
                log("[ERROR] Engine download failed: " + ex.Message);
            }
            return false;
        }

        public static void StopServer()
        {
            try
            {
                if (ServerProc != null && !ServerProc.HasExited)
                {
                    ServerProc.Kill();
                    ServerProc.WaitForExit(3000);
                }
            }
            catch { }
            ServerProc = null;
            ActiveGgufPath = "";
            ActiveLoraPath = "";
        }

        public static bool StartModel(string ggufPath, string loraPath, int ctxLen, int gpuLayers, Action<string> log)
        {
            if (string.IsNullOrEmpty(ggufPath) || !File.Exists(ggufPath))
            {
                if (log != null) log("[ERROR] GGUF model file not found: " + ggufPath);
                return false;
            }

            // Already running this exact model + lora
            if (IsServerOnline() && ActiveGgufPath.Equals(ggufPath, StringComparison.OrdinalIgnoreCase) && ActiveLoraPath == (loraPath ?? ""))
            {
                return true;
            }

            string exe = FindLlamaServerExe();
            if (string.IsNullOrEmpty(exe))
            {
                if (log != null) log("[INFO] llama-server.exe not found yet. Installing free engine automatically...");
                HardwareProfile hp = HardwareEngine.DetectAll();
                if (!InstallOrUpdateEngine(hp.RecommendedBackend, false, log)) return false;
                exe = FindLlamaServerExe();
            }

            StopServer();

            StringBuilder args = new StringBuilder();
            args.Append("-m \"").Append(ggufPath).Append("\" ");
            args.Append("--host 127.0.0.1 --port ").Append(ServerPort).Append(" ");
            args.Append("-c ").Append(Math.Max(1024, ctxLen)).Append(" ");
            args.Append("-ngl ").Append(gpuLayers).Append(" ");
            if (!string.IsNullOrEmpty(loraPath) && File.Exists(loraPath))
            {
                args.Append("--lora \"").Append(loraPath).Append("\" ");
            }

            if (log != null) log("[ENGINE] Loading GGUF into VRAM: " + Path.GetFileName(ggufPath) + " (ctx=" + ctxLen + ", ngl=" + gpuLayers + ")...");

            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = exe;
            psi.Arguments = args.ToString();
            psi.WorkingDirectory = Path.GetDirectoryName(exe);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            ServerProc = Process.Start(psi);

            // Wait up to 45s for /health endpoint to return 200 OK
            for (int i = 0; i < 90; i++)
            {
                Thread.Sleep(500);
                if (ServerProc.HasExited)
                {
                    if (log != null) log("[ERROR] llama-server exited early (code " + ServerProc.ExitCode + "). Try lowering GPU layers or context size.");
                    return false;
                }
                try
                {
                    using (WebClient wc = new WebClient())
                    {
                        string h = wc.DownloadString("http://127.0.0.1:" + ServerPort + "/health");
                        if (h.Contains("ok"))
                        {
                            ActiveGgufPath = ggufPath;
                            ActiveLoraPath = loraPath ?? "";
                            ActiveModelAlias = Path.GetFileNameWithoutExtension(ggufPath);
                            if (log != null) log("[OK] Model loaded and ready on 127.0.0.1:" + ServerPort);
                            return true;
                        }
                    }
                }
                catch { }
            }
            if (log != null) log("[ERROR] Timed out waiting for llama-server to become ready.");
            return false;
        }

        public static Dictionary<string, object> ChatCompletion(List<Dictionary<string, string>> messages, double temp, double topP, int topK, double minP, double repeatPen, int maxTokens, int seed)
        {
            JavaScriptSerializer ser = new JavaScriptSerializer();
            ser.MaxJsonLength = 30 * 1024 * 1024;
            Dictionary<string, object> payload = new Dictionary<string, object>
            {
                { "model", "local-actu" },
                { "messages", messages },
                { "temperature", temp },
                { "top_p", topP },
                { "top_k", topK },
                { "min_p", minP },
                { "repeat_penalty", repeatPen },
                { "stream", false }
            };
            if (maxTokens > 0) payload["max_tokens"] = maxTokens;
            if (seed >= 0) payload["seed"] = seed;

            Stopwatch sw = Stopwatch.StartNew();
            string reqJson = ser.Serialize(payload);
            HttpWebRequest http = (HttpWebRequest)WebRequest.Create("http://127.0.0.1:" + ServerPort + "/v1/chat/completions");
            http.Method = "POST";
            http.ContentType = "application/json";
            http.Timeout = 240000;
            byte[] data = Encoding.UTF8.GetBytes(reqJson);
            http.ContentLength = data.Length;
            using (Stream s = http.GetRequestStream()) { s.Write(data, 0, data.Length); }

            using (HttpWebResponse resp = (HttpWebResponse)http.GetResponse())
            using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
            {
                string respJson = sr.ReadToEnd();
                sw.Stop();
                Dictionary<string, object> root = ser.Deserialize<Dictionary<string, object>>(respJson);
                string reply = "";
                if (root != null && root.ContainsKey("choices"))
                {
                    IEnumerable choices = root["choices"] as IEnumerable;
                    if (choices != null)
                    {
                        foreach (object c in choices)
                        {
                            Dictionary<string, object> cd = c as Dictionary<string, object>;
                            if (cd != null && cd.ContainsKey("message"))
                            {
                                Dictionary<string, object> m = cd["message"] as Dictionary<string, object>;
                                if (m != null && m.ContainsKey("content") && m["content"] != null)
                                {
                                    reply = m["content"].ToString();
                                    break;
                                }
                            }
                        }
                    }
                }
                int compTokens = 0;
                double tps = 0;
                if (root != null && root.ContainsKey("usage"))
                {
                    Dictionary<string, object> u = root["usage"] as Dictionary<string, object>;
                    if (u != null && u.ContainsKey("completion_tokens"))
                    {
                        int.TryParse(u["completion_tokens"].ToString(), out compTokens);
                    }
                }
                if (root != null && root.ContainsKey("timings"))
                {
                    Dictionary<string, object> tm = root["timings"] as Dictionary<string, object>;
                    if (tm != null && tm.ContainsKey("predicted_per_second"))
                    {
                        tps = Math.Round(HardwareEngine.ParseDbl(tm["predicted_per_second"].ToString()), 1);
                    }
                }
                if (tps <= 0 && compTokens > 0 && sw.Elapsed.TotalSeconds > 0.05)
                {
                    tps = Math.Round(compTokens / sw.Elapsed.TotalSeconds, 1);
                }

                return new Dictionary<string, object>
                {
                    { "reply", reply },
                    { "tokens_per_sec", tps },
                    { "tokens", compTokens },
                    { "elapsed_sec", Math.Round(sw.Elapsed.TotalSeconds, 2) }
                };
            }
        }

        public static List<FileInfo> ListLocalGgufs()
        {
            InitDirs();
            List<FileInfo> list = new List<FileInfo>();
            string[] files = Directory.GetFiles(GgufDir, "*.gguf", SearchOption.AllDirectories);
            for (int i = 0; i < files.Length; i++) list.Add(new FileInfo(files[i]));
            return list;
        }

        // Direct, Zero-Account Hugging Face GGUF Downloader with live percentage progress
        public static bool DownloadGgufFile(string url, string fileName, Action<int, string> onProgress)
        {
            InitDirs();
            string dest = Path.Combine(GgufDir, fileName);
            if (File.Exists(dest) && new FileInfo(dest).Length > 50 * 1024 * 1024)
            {
                if (onProgress != null) onProgress(100, "[SKIPPED] GGUF already downloaded: " + fileName);
                return true;
            }
            string partPath = dest + ".part";
            try
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.UserAgent = "ACTU-Workstation/1.0";
                req.AllowAutoRedirect = true;
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                {
                    long total = resp.ContentLength;
                    using (Stream src = resp.GetResponseStream())
                    using (FileStream dst = new FileStream(partPath, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        byte[] buf = new byte[1024 * 128];
                        long done = 0;
                        int lastPct = -1;
                        int n;
                        while ((n = src.Read(buf, 0, buf.Length)) > 0)
                        {
                            dst.Write(buf, 0, n);
                            done += n;
                            if (total > 0)
                            {
                                int pct = (int)((done * 100L) / total);
                                if (pct != lastPct)
                                {
                                    lastPct = pct;
                                    double mbDone = done / (1024.0 * 1024.0);
                                    double mbTot = total / (1024.0 * 1024.0);
                                    if (onProgress != null) onProgress(pct, string.Format(CultureInfo.InvariantCulture, "Downloading {0}: {1:F1} / {2:F1} MB ({3}%)", fileName, mbDone, mbTot, pct));
                                }
                            }
                        }
                    }
                }
                if (File.Exists(dest)) File.Delete(dest);
                File.Move(partPath, dest);
                if (onProgress != null) onProgress(100, "[OK] Downloaded GGUF: " + dest);
                return true;
            }
            catch (Exception ex)
            {
                if (onProgress != null) onProgress(0, "[ERROR] Download failed: " + ex.Message);
                return false;
            }
        }

        // Live Zero-Account Hugging Face GGUF Repo Search
        public static List<string[]> SearchHuggingFaceGgufs(string query)
        {
            List<string[]> results = new List<string[]>();
            try
            {
                using (WebClient wc = new WebClient())
                {
                    wc.Encoding = Encoding.UTF8;
                    wc.Headers.Add("User-Agent", "ACTU-Workstation/1.0");
                    string url = "https://huggingface.co/api/models?search=" + Uri.EscapeDataString(query + " GGUF") + "&sort=downloads&direction=-1&limit=12";
                    string json = wc.DownloadString(url);
                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    ser.MaxJsonLength = 20 * 1024 * 1024;
                    IEnumerable arr = ser.Deserialize<object>(json) as IEnumerable;
                    if (arr != null)
                    {
                        foreach (object item in arr)
                        {
                            Dictionary<string, object> d = item as Dictionary<string, object>;
                            if (d == null) continue;
                            string id = d.ContainsKey("id") ? d["id"].ToString() : "";
                            string dl = d.ContainsKey("downloads") ? d["downloads"].ToString() : "0";
                            string likes = d.ContainsKey("likes") ? d["likes"].ToString() : "0";
                            if (!string.IsNullOrEmpty(id)) results.Add(new string[] { id, dl, likes });
                        }
                    }
                }
            }
            catch { }
            return results;
        }
    }
}
