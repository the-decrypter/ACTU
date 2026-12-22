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
        private static string CurrentTeacherGpuLog = "";
        private static HttpWebRequest ActiveStreamReq = null;
        public static volatile bool StreamAbortRequested = false;
        public static string ActiveGgufPath = "";
        public static string ActiveLoraPath = "";
        public static string ActiveModelAlias = "";

        public static readonly StudentBaseSpec[] StudentBases = new StudentBaseSpec[]
        {
            new StudentBaseSpec("MICRO ENGLISH 360M (SmolLM2 -- Ultra-Fast Fluent English Baseline)", "HuggingFaceTB/SmolLM2-360M-Instruct", "SmolLM2-360M-Instruct-Q4_K_M.gguf", "https://huggingface.co/bartowski/SmolLM2-360M-Instruct-GGUF/resolve/main/SmolLM2-360M-Instruct-Q4_K_M.gguf", 0.36, 0.25, 0.55, 4.0),
            new StudentBaseSpec("NANO 0.5B (Fast Fluent English QLoRA)", "Qwen/Qwen2.5-0.5B-Instruct", "Qwen2.5-0.5B-Instruct-Q4_K_M.gguf", "https://huggingface.co/bartowski/Qwen2.5-0.5B-Instruct-GGUF/resolve/main/Qwen2.5-0.5B-Instruct-Q4_K_M.gguf", 0.5, 0.40, 0.9, 6.5),
            new StudentBaseSpec("SWIFT 1.5B (Fast Smart Student -- Recommended)", "Qwen/Qwen2.5-1.5B-Instruct", "Qwen2.5-1.5B-Instruct-Q4_K_M.gguf", "https://huggingface.co/bartowski/Qwen2.5-1.5B-Instruct-GGUF/resolve/main/Qwen2.5-1.5B-Instruct-Q4_K_M.gguf", 1.5, 1.12, 1.8, 14.0),
            new StudentBaseSpec("QWEN3 1.7B (Next-Gen Compact Student)", "Qwen/Qwen3-1.7B", "Qwen_Qwen3-1.7B-Q4_K_M.gguf", "https://huggingface.co/bartowski/Qwen_Qwen3-1.7B-GGUF/resolve/main/Qwen_Qwen3-1.7B-Q4_K_M.gguf", 1.7, 1.28, 2.0, 15.5),
            new StudentBaseSpec("CORE 3B (Balanced Student -- RTX 3070 Sweet Spot)", "Qwen/Qwen2.5-3B-Instruct", "Qwen2.5-3B-Instruct-Q4_K_M.gguf", "https://huggingface.co/bartowski/Qwen2.5-3B-Instruct-GGUF/resolve/main/Qwen2.5-3B-Instruct-Q4_K_M.gguf", 3.0, 1.93, 3.2, 26.0),
            new StudentBaseSpec("CODER 3B (Dedicated Software Engineering Student)", "Qwen/Qwen2.5-Coder-3B-Instruct", "Qwen2.5-Coder-3B-Instruct-Q4_K_M.gguf", "https://huggingface.co/bartowski/Qwen2.5-Coder-3B-Instruct-GGUF/resolve/main/Qwen2.5-Coder-3B-Instruct-Q4_K_M.gguf", 3.0, 1.93, 3.2, 26.0),
            new StudentBaseSpec("PHI-4-MINI 3.8B (Microsoft 128K Context / MIT)", "microsoft/Phi-4-mini-instruct", "microsoft_Phi-4-mini-instruct-Q4_K_M.gguf", "https://huggingface.co/bartowski/microsoft_Phi-4-mini-instruct-GGUF/resolve/main/microsoft_Phi-4-mini-instruct-Q4_K_M.gguf", 3.8, 2.49, 3.8, 30.0),
            new StudentBaseSpec("QWEN3 4B (High-Reasoning Student -- RTX 3070)", "Qwen/Qwen3-4B", "Qwen_Qwen3-4B-Q4_K_M.gguf", "https://huggingface.co/bartowski/Qwen_Qwen3-4B-GGUF/resolve/main/Qwen_Qwen3-4B-Q4_K_M.gguf", 4.0, 2.50, 4.1, 34.0),
            new StudentBaseSpec("APEX 7B (Flagship 4-bit QLoRA -- 8GB VRAM)", "Qwen/Qwen2.5-7B-Instruct", "Qwen2.5-7B-Instruct-Q4_K_M.gguf", "https://huggingface.co/bartowski/Qwen2.5-7B-Instruct-GGUF/resolve/main/Qwen2.5-7B-Instruct-Q4_K_M.gguf", 7.0, 4.68, 6.8, 58.0)
        };

        public static readonly GgufCatalogEntry[] Catalog = new GgufCatalogEntry[]
        {
            new GgufCatalogEntry("APEX (Opus-Class / 8B)", "Dolphin 3.0 Llama 3.1 8B (Uncensored Flagship)", "Dolphin3.0-Llama3.1-8B-Q4_K_M.gguf", "https://huggingface.co/bartowski/Dolphin3.0-Llama3.1-8B-GGUF/resolve/main/Dolphin3.0-Llama3.1-8B-Q4_K_M.gguf", 4.92, 6, "Raw unfiltered 8B flagship; zero refusals."),
            new GgufCatalogEntry("QWEN3 (Next-Gen / 8B)", "Qwen 3 8B (Hybrid Thinking + Fast Mode)", "Qwen_Qwen3-8B-Q4_K_M.gguf", "https://huggingface.co/bartowski/Qwen_Qwen3-8B-GGUF/resolve/main/Qwen_Qwen3-8B-Q4_K_M.gguf", 5.03, 6, "Modern Qwen3 8B teacher with strong reasoning."),
            new GgufCatalogEntry("CORE (Sonnet-Class / 7B)", "Qwen 2.5 7B Instruct (Balanced All-Rounder)", "Qwen2.5-7B-Instruct-Q4_K_M.gguf", "https://huggingface.co/bartowski/Qwen2.5-7B-Instruct-GGUF/resolve/main/Qwen2.5-7B-Instruct-Q4_K_M.gguf", 4.68, 6, "Fast, smart general-purpose workhorse."),
            new GgufCatalogEntry("REASONER (DeepSeek-R1 7B)", "DeepSeek-R1 Distill Qwen 7B (Chain-of-Thought)", "DeepSeek-R1-Distill-Qwen-7B-Q4_K_M.gguf", "https://huggingface.co/bartowski/DeepSeek-R1-Distill-Qwen-7B-GGUF/resolve/main/DeepSeek-R1-Distill-Qwen-7B-Q4_K_M.gguf", 4.68, 6, "Step-by-step math & deep reasoning."),
            new GgufCatalogEntry("CODER (Engineering / 7B)", "Qwen 2.5 Coder 7B Instruct (Code Specialist)", "Qwen2.5-Coder-7B-Instruct-Q4_K_M.gguf", "https://huggingface.co/bartowski/Qwen2.5-Coder-7B-Instruct-GGUF/resolve/main/Qwen2.5-Coder-7B-Instruct-Q4_K_M.gguf", 4.68, 6, "Software engineering specialist."),
            new GgufCatalogEntry("PHI-4-MINI (3.8B / 128K)", "Microsoft Phi-4-mini Instruct (MIT / 128K Ctx)", "microsoft_Phi-4-mini-instruct-Q4_K_M.gguf", "https://huggingface.co/bartowski/microsoft_Phi-4-mini-instruct-GGUF/resolve/main/microsoft_Phi-4-mini-instruct-Q4_K_M.gguf", 2.49, 4, "Fast 3.8B MIT model with massive 128K context."),
            new GgufCatalogEntry("QWEN3-4B (Compact / 4B)", "Qwen 3 4B (Fast Reasoning / 4GB VRAM)", "Qwen_Qwen3-4B-Q4_K_M.gguf", "https://huggingface.co/bartowski/Qwen_Qwen3-4B-GGUF/resolve/main/Qwen_Qwen3-4B-Q4_K_M.gguf", 2.50, 4, "Ultra-capable 4B model."),
            new GgufCatalogEntry("SWIFT (Haiku-Class / 3B)", "Llama 3.2 3B Instruct (Fast & Snappy)", "Llama-3.2-3B-Instruct-Q4_K_M.gguf", "https://huggingface.co/bartowski/Llama-3.2-3B-Instruct-GGUF/resolve/main/Llama-3.2-3B-Instruct-Q4_K_M.gguf", 2.02, 4, "Blazing fast (~100+ tok/s on RTX 3070)."),
            new GgufCatalogEntry("NANO (Spark-Class / 1B)", "Llama 3.2 1B Instruct (Ultra-Light / Any PC)", "Llama-3.2-1B-Instruct-Q4_K_M.gguf", "https://huggingface.co/bartowski/Llama-3.2-1B-Instruct-GGUF/resolve/main/Llama-3.2-1B-Instruct-Q4_K_M.gguf", 0.81, 2, "Runs even on laptops or CPU-only PCs."),
            new GgufCatalogEntry("MICRO (English 360M)", "SmolLM2 360M Instruct (Fluent English Micro Baseline)", "SmolLM2-360M-Instruct-Q4_K_M.gguf", "https://huggingface.co/bartowski/SmolLM2-360M-Instruct-GGUF/resolve/main/SmolLM2-360M-Instruct-Q4_K_M.gguf", 0.25, 1, "Instant fluent English micro baseline for rapid custom training.")
        };

        public static void InitDirs()
        {
            Directory.CreateDirectory(AppDataDir);
            Directory.CreateDirectory(EngineDir);
            Directory.CreateDirectory(GgufDir);
        }

        public static string FindLlamaServerExe()
        {
            try
            {
                string marker = Path.Combine(EngineDir, "setup-engine.txt");
                if (File.Exists(marker))
                {
                    string folder = File.ReadAllText(marker).Trim();
                    if (Regex.IsMatch(folder, @"^setup-(cuda|vulkan|cpu)-[0-9a-f]{32}$"))
                    {
                        string installed = Path.Combine(EngineDir, folder, "llama-server.exe");
                        if (File.Exists(installed)) return installed;
                    }
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            string local = Path.Combine(EngineDir, "llama-server.exe");
            if (File.Exists(local)) return local;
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

        public static bool InstallOrUpdateEngine(string backend, bool forceReinstall, Action<string> log)
        {
            InitDirs();
            string existing = FindLlamaServerExe();
            if (!forceReinstall && !string.IsNullOrEmpty(existing))
            {
                if (log != null) log("[SKIPPED] Native llama.cpp engine already installed: " + existing);
                return true;
            }
            try
            {
                if (log != null) log("[ENGINE] Querying latest ggml-org/llama.cpp Windows release (" + backend.ToUpperInvariant() + ")...");
                using (WebClient wc = new WebClient())
                {
                    wc.Headers.Add("User-Agent", "ACTU-Workstation/4.0");
                    string json = wc.DownloadString("https://api.github.com/repos/ggml-org/llama.cpp/releases/latest");
                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    ser.MaxJsonLength = 20 * 1024 * 1024;
                    Dictionary<string, object> rel = ser.Deserialize<Dictionary<string, object>>(json);
                    string tag = rel != null && rel.ContainsKey("tag_name") ? rel["tag_name"].ToString() : "latest";
                    if (log != null) log("  Latest llama.cpp build: " + tag);

                    IEnumerable assets = rel != null && rel.ContainsKey("assets") ? (rel["assets"] as IEnumerable) : null;
                    List<string[]> winZips = new List<string[]>();
                    if (assets != null)
                    {
                        foreach (object a in assets)
                        {
                            Dictionary<string, object> ad = a as Dictionary<string, object>;
                            if (ad == null) continue;
                            string name = ad.ContainsKey("name") ? ad["name"].ToString() : "";
                            string url = ad.ContainsKey("browser_download_url") ? ad["browser_download_url"].ToString() : "";
                            string low = name.ToLowerInvariant();
                            if (low.EndsWith(".zip") && low.Contains("win") && low.Contains("x64"))
                                winZips.Add(new string[] { name, url, low });
                        }
                    }

                    string mainUrl = "", mainName = "", cudartUrl = "", cudartName = "";
                    if (backend == "cuda")
                    {
                        string matchedCudaVer = "";
                        for (int i = 0; i < winZips.Count; i++)
                        {
                            Match mc = Regex.Match(winZips[i][2], @"bin-win-cuda-(\d+\.\d+)");
                            if (mc.Success && !winZips[i][2].Contains("cudart"))
                            {
                                string ver = mc.Groups[1].Value;
                                if (string.IsNullOrEmpty(mainUrl) || ver.StartsWith("12."))
                                {
                                    mainName = winZips[i][0]; mainUrl = winZips[i][1]; matchedCudaVer = ver;
                                    if (ver.StartsWith("12.")) break;
                                }
                            }
                        }
                        if (!string.IsNullOrEmpty(matchedCudaVer))
                        {
                            for (int i = 0; i < winZips.Count; i++)
                            {
                                if (winZips[i][2].Contains("cudart") && winZips[i][2].Contains(matchedCudaVer))
                                {
                                    cudartName = winZips[i][0]; cudartUrl = winZips[i][1]; break;
                                }
                            }
                        }
                    }

                    if (string.IsNullOrEmpty(mainUrl) && backend != "cpu")
                        for (int i = 0; i < winZips.Count; i++)
                            if (winZips[i][2].Contains("bin-win-vulkan")) { mainName = winZips[i][0]; mainUrl = winZips[i][1]; break; }
                    if (string.IsNullOrEmpty(mainUrl))
                        for (int i = 0; i < winZips.Count; i++)
                            if (winZips[i][2].Contains("bin-win-cpu")) { mainName = winZips[i][0]; mainUrl = winZips[i][1]; break; }

                    if (string.IsNullOrEmpty(mainUrl))
                    {
                        if (log != null) log("  Falling back to winget install ggml.llamacpp...");
                        HardwareEngine.RunProcessStreaming("winget", "install -e --id ggml.llamacpp --accept-package-agreements --accept-source-agreements --silent", log);
                        if (forceReinstall) File.Delete(Path.Combine(EngineDir, "setup-engine.txt"));
                        return !string.IsNullOrEmpty(FindLlamaServerExe());
                    }

                    StopServer();
                    string zipMain = Path.Combine(Path.GetTempPath(), mainName);
                    if (log != null) log("  Downloading " + mainName + " ...");
                    wc.DownloadFile(mainUrl, zipMain);
                    HardwareEngine.RunProcessCapture("powershell.exe", "-NoProfile -Command \"Expand-Archive -Path '" + zipMain + "' -DestinationPath '" + EngineDir + "' -Force\"", 60000);
                    try { File.Delete(zipMain); } catch { }

                    if (!string.IsNullOrEmpty(cudartUrl))
                    {
                        string zipCu = Path.Combine(Path.GetTempPath(), cudartName);
                        if (log != null) log("  Downloading matching CUDA runtime DLLs (" + cudartName + ")...");
                        wc.DownloadFile(cudartUrl, zipCu);
                        HardwareEngine.RunProcessCapture("powershell.exe", "-NoProfile -Command \"Expand-Archive -Path '" + zipCu + "' -DestinationPath '" + EngineDir + "' -Force\"", 60000);
                        try { File.Delete(zipCu); } catch { }
                    }

                    string exe = FindLlamaServerExe();
                    if (!string.IsNullOrEmpty(exe)) { if (log != null) log("[OK] Free native llama.cpp engine ready: " + exe); return true; }
                }
            }
            catch (Exception ex) { if (log != null) log("[ERROR] Engine download failed: " + ex.Message); }
            return false;
        }

        public static void StopServer()
        {
            AbortGeneration();
            try { if (ServerProc != null && !ServerProc.HasExited) { ServerProc.Kill(); ServerProc.WaitForExit(3000); } } catch { }
            if (!string.IsNullOrEmpty(CurrentTeacherGpuLog))
            {
                try { File.Delete(CurrentTeacherGpuLog); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                CurrentTeacherGpuLog = "";
            }
            ServerProc = null; ActiveGgufPath = ""; ActiveLoraPath = ""; ActiveParallelSlots = 1; ActiveModelAlias = "";
        }

        public static void AbortGeneration()
        {
            StreamAbortRequested = true;
            try { if (ActiveStreamReq != null) ActiveStreamReq.Abort(); } catch { }
        }

        private static int ActiveParallelSlots = 1;

        public static bool StartModel(string ggufPath, string loraPath, int ctxLen, int gpuLayers, Action<string> log)
        {
            return StartModelParallel(ggufPath, loraPath, ctxLen, gpuLayers, 1, log);
        }

        public static bool StartModelParallel(string ggufPath, string loraPath, int ctxLen, int gpuLayers, int parallelSlots, Action<string> log, bool requireFullGpu = false)
        {
            int slots = Math.Max(1, Math.Min(12, parallelSlots));
            if (string.IsNullOrEmpty(ggufPath) || !File.Exists(ggufPath)) { if (log != null) log("[ERROR] GGUF not found: " + ggufPath); return false; }
            if (!requireFullGpu && IsServerOnline() && ActiveGgufPath.Equals(ggufPath, StringComparison.OrdinalIgnoreCase) && ActiveLoraPath == (loraPath ?? "") && ActiveParallelSlots == slots) return true;

            string exe = FindLlamaServerExe();
            if (string.IsNullOrEmpty(exe))
            {
                if (log != null) log("[INFO] Installing free llama.cpp engine automatically...");
                HardwareProfile hp = HardwareEngine.DetectAll();
                if (!InstallOrUpdateEngine(hp.RecommendedBackend, false, log)) return false;
                exe = FindLlamaServerExe();
            }

            StopServer();
            int physThreads = Math.Max(2, Environment.ProcessorCount / 2);
            string baseArgs = "-m \"" + ggufPath + "\" --host 127.0.0.1 --port " + ServerPort +
                              " -c " + Math.Max(2048, ctxLen) +
                              " -ngl " + gpuLayers +
                              " -t " + physThreads +
                              " -fa on -ctk q8_0 -ctv q8_0 --cont-batching -np " + slots +
                              " -b 2048 -ub 512 ";
            if (!string.IsNullOrEmpty(loraPath) && File.Exists(loraPath)) baseArgs += "--lora \"" + loraPath + "\" ";

            // Try 2026 turbo flags (--kv-unified --cache-reuse 256) first, with automatic fallback for older llama-server binaries!
            string[] flagAttempts = requireFullGpu ? new[] { baseArgs + "--log-verbosity 4" } : new string[]
            {
                baseArgs + "--kv-unified --cache-reuse 256 ",
                baseArgs
            };

            for (int attempt = 0; attempt < flagAttempts.Length; attempt++)
            {
                if (log != null) log("[ENGINE] Loading GGUF into VRAM: " + Path.GetFileName(ggufPath) + (requireFullGpu ? " (verifying GPU offload)" : attempt == 0 ? " (standard GPU settings)" : " (compatibility mode)"));
                ProcessStartInfo psi = new ProcessStartInfo { FileName = exe, Arguments = flagAttempts[attempt], WorkingDirectory = Path.GetDirectoryName(exe), UseShellExecute = false, CreateNoWindow = true };
                int gpuConfirmed = 0;
                string gpuLog = requireFullGpu ? Path.Combine(Path.GetTempPath(), "actu-teacher-" + Guid.NewGuid().ToString("N") + ".log") : "";
                CurrentTeacherGpuLog = gpuLog;
                if (requireFullGpu) psi.Arguments += " --log-file \"" + gpuLog + "\"";
                if (requireFullGpu)
                {
                    psi.RedirectStandardError = true;
                    psi.RedirectStandardOutput = true;
                }
                ServerProc = Process.Start(psi);

                if (requireFullGpu)
                {
                    DataReceivedEventHandler report = delegate(object sender, DataReceivedEventArgs e)
                    {
                        if (string.IsNullOrWhiteSpace(e.Data)) return;
                        Match layers = Regex.Match(e.Data, @"offloaded\s+(\d+)\s*/\s*(\d+)\s+layers to GPU", RegexOptions.IgnoreCase);
                        if (!layers.Success && log != null && Regex.IsMatch(e.Data, @"out of memory|using device|failed to allocate", RegexOptions.IgnoreCase)) log(e.Data.Trim());
                        if (!layers.Success || layers.Groups[1].Value != layers.Groups[2].Value || layers.Groups[1].Value == "0") return;
                        if (Interlocked.Exchange(ref gpuConfirmed, 1) == 0 && log != null) log("[GPU] Teacher offloaded all " + layers.Groups[2].Value + " layers.");
                    };
                    ServerProc.ErrorDataReceived += report;
                    ServerProc.OutputDataReceived += report;
                    ServerProc.BeginErrorReadLine();
                    ServerProc.BeginOutputReadLine();
                }
                bool exitedEarly = false;
                for (int i = 0; i < 90; i++)
                {
                    Thread.Sleep(450);
                    if (ServerProc.HasExited)
                    {
                        exitedEarly = true;
                        if (attempt + 1 < flagAttempts.Length) { if (log != null) log("[INFO] Retrying llama-server in compatibility mode..."); break; }
                        if (log != null) log("[ERROR] llama-server exited early (code " + ServerProc.ExitCode + ").");
                        return false;
                    }
                    if (requireFullGpu && Interlocked.CompareExchange(ref gpuConfirmed, 0, 0) == 0 && File.Exists(gpuLog))
                    {
                        try
                        {
                            using (var stream = new FileStream(gpuLog, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                            using (var reader = new StreamReader(stream))
                            {
                                Match reported = Regex.Match(reader.ReadToEnd(), @"offloaded\s+([1-9]\d*)\s*/\s*\1\s+layers to GPU", RegexOptions.IgnoreCase);
                                if (reported.Success)
                                {
                                    if (Interlocked.Exchange(ref gpuConfirmed, 1) == 0 && log != null) log("[GPU] Teacher offloaded all " + reported.Groups[1].Value + " layers.");
                                }
                            }
                        }
                        catch (IOException) { }
                    }
                    try
                    {
                        using (WebClient wc = new WebClient())
                        {
                            if (wc.DownloadString("http://127.0.0.1:" + ServerPort + "/health").Contains("ok") && (!requireFullGpu || Interlocked.CompareExchange(ref gpuConfirmed, 0, 0) == 1))
                            {
                                ActiveGgufPath = ggufPath; ActiveLoraPath = loraPath ?? ""; ActiveParallelSlots = slots; ActiveModelAlias = Path.GetFileNameWithoutExtension(ggufPath);
                                if (log != null) log("[OK] Model loaded on 127.0.0.1:" + ServerPort + " (slots=" + slots + ")");
                                return true;
                            }
                        }
                    }
                    catch { }
                }
                if (!exitedEarly)
                {
                    if (requireFullGpu && log != null) log("[ERROR] Full GPU offload could not be verified for this teacher.");
                    StopServer();
                    return false;
                }
            }
            return false;
        }

        public static Dictionary<string, object> ChatCompletion(List<Dictionary<string, string>> messages, double temp, double topP, int topK, double minP, double repeatPen, int maxTokens, int seed)
        {
            return ChatCompletionStream(messages, temp, topP, topK, minP, repeatPen, maxTokens, seed, null);
        }

        public static Dictionary<string, object> ChatCompletionStream(List<Dictionary<string, string>> messages, double temp, double topP, int topK, double minP, double repeatPen, int maxTokens, int seed, Action<string> onToken)
        {
            StreamAbortRequested = false;
            bool useStream = (onToken != null);
            JavaScriptSerializer ser = new JavaScriptSerializer();
            ser.MaxJsonLength = 30 * 1024 * 1024;
            Dictionary<string, object> payload = new Dictionary<string, object>
            {
                { "model", "local-actu" }, { "messages", messages },
                { "temperature", temp }, { "top_p", topP }, { "top_k", topK },
                { "min_p", minP }, { "repeat_penalty", repeatPen }, { "cache_prompt", true }, { "stream", useStream }
            };
            if (maxTokens > 0) payload["max_tokens"] = maxTokens;
            if (seed >= 0) payload["seed"] = seed;

            Stopwatch sw = Stopwatch.StartNew();
            string reqJson = ser.Serialize(payload);
            HttpWebRequest http = (HttpWebRequest)WebRequest.Create("http://127.0.0.1:" + ServerPort + "/v1/chat/completions");
            ActiveStreamReq = http;
            http.Method = "POST"; http.ContentType = "application/json"; http.Timeout = 240000; http.ReadWriteTimeout = 240000;
            byte[] data = Encoding.UTF8.GetBytes(reqJson); http.ContentLength = data.Length;
            using (Stream s = http.GetRequestStream()) { s.Write(data, 0, data.Length); }

            StringBuilder fullReply = new StringBuilder();
            int tokenCount = 0;

            try
            {
                using (HttpWebResponse resp = (HttpWebResponse)http.GetResponse())
                using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    if (!useStream)
                    {
                        string respJson = sr.ReadToEnd();
                        sw.Stop();
                        Dictionary<string, object> root = ser.Deserialize<Dictionary<string, object>>(respJson);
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
                                        if (m != null && m.ContainsKey("content") && m["content"] != null) { fullReply.Append(m["content"].ToString()); break; }
                                    }
                                }
                            }
                        }
                        if (root != null && root.ContainsKey("usage"))
                        {
                            Dictionary<string, object> u = root["usage"] as Dictionary<string, object>;
                            if (u != null && u.ContainsKey("completion_tokens")) int.TryParse(u["completion_tokens"].ToString(), out tokenCount);
                        }
                    }
                    else
                    {
                        string line;
                        while ((line = sr.ReadLine()) != null)
                        {
                            if (StreamAbortRequested) break;
                            if (!line.StartsWith("data:")) continue;
                            string jsonPart = line.Substring(5).Trim();
                            if (jsonPart == "[DONE]" || string.IsNullOrEmpty(jsonPart)) break;
                            try
                            {
                                Dictionary<string, object> chunk = ser.Deserialize<Dictionary<string, object>>(jsonPart);
                                if (chunk != null && chunk.ContainsKey("choices"))
                                {
                                    IEnumerable choices = chunk["choices"] as IEnumerable;
                                    if (choices != null)
                                    {
                                        foreach (object c in choices)
                                        {
                                            Dictionary<string, object> cd = c as Dictionary<string, object>;
                                            if (cd != null && cd.ContainsKey("delta"))
                                            {
                                                Dictionary<string, object> delta = cd["delta"] as Dictionary<string, object>;
                                                if (delta != null && delta.ContainsKey("content") && delta["content"] != null)
                                                {
                                                    string tok = delta["content"].ToString();
                                                    fullReply.Append(tok);
                                                    tokenCount++;
                                                    onToken(tok);
                                                }
                                            }
                                        }
                                    }
                                }
                            }
                            catch { }
                        }
                        sw.Stop();
                    }
                }
            }
            catch (WebException)
            {
                sw.Stop();
                if (!StreamAbortRequested) throw;
                fullReply.Append("\n\n[Generation stopped by user]");
            }
            finally { ActiveStreamReq = null; }

            double tps = (tokenCount > 0 && sw.Elapsed.TotalSeconds > 0.05) ? Math.Round(tokenCount / sw.Elapsed.TotalSeconds, 1) : 0;
            return new Dictionary<string, object> { { "reply", fullReply.ToString() }, { "tokens_per_sec", tps }, { "tokens", tokenCount }, { "elapsed_sec", Math.Round(sw.Elapsed.TotalSeconds, 2) } };
        }

        public static List<FileInfo> ListLocalGgufs()
        {
            InitDirs();
            List<FileInfo> list = new List<FileInfo>();
            string[] files = Directory.GetFiles(GgufDir, "*.gguf", SearchOption.AllDirectories);
            for (int i = 0; i < files.Length; i++) list.Add(new FileInfo(files[i]));
            return list;
        }

        public static bool DownloadGgufFile(string url, string fileName, Action<int, string> onProgress)
        {
            InitDirs();
            string dest = Path.Combine(GgufDir, fileName);
            if (File.Exists(dest) && new FileInfo(dest).Length > 50 * 1024 * 1024)
            {
                if (onProgress != null) onProgress(100, "[SKIPPED] GGUF already cached: " + fileName);
                return true;
            }
            string partPath = dest + ".part";
            try
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.UserAgent = "ACTU-Workstation/4.0";
                req.AllowAutoRedirect = true;
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                {
                    long total = resp.ContentLength;
                    using (Stream src = resp.GetResponseStream())
                    using (FileStream dst = new FileStream(partPath, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        byte[] buf = new byte[1024 * 128];
                        long done = 0; int lastPct = -1; int n;
                        while ((n = src.Read(buf, 0, buf.Length)) > 0)
                        {
                            dst.Write(buf, 0, n); done += n;
                            if (total > 0)
                            {
                                int pct = (int)((done * 100L) / total);
                                if (pct != lastPct)
                                {
                                    lastPct = pct;
                                    if (onProgress != null) onProgress(pct, string.Format(CultureInfo.InvariantCulture, "Downloading {0}: {1:F1} / {2:F1} MB ({3}%)", fileName, done / (1024.0 * 1024.0), total / (1024.0 * 1024.0), pct));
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
            catch (Exception ex) { if (onProgress != null) onProgress(0, "[ERROR] Download failed: " + ex.Message); return false; }
        }

        public static List<string[]> SearchHuggingFaceGgufs(string query)
        {
            List<string[]> results = new List<string[]>();
            try
            {
                using (WebClient wc = new WebClient())
                {
                    wc.Encoding = Encoding.UTF8;
                    wc.Headers.Add("User-Agent", "ACTU-Workstation/4.0");
                    string json = wc.DownloadString("https://huggingface.co/api/models?search=" + Uri.EscapeDataString(query + " GGUF") + "&sort=downloads&direction=-1&limit=15");
                    JavaScriptSerializer ser = new JavaScriptSerializer(); ser.MaxJsonLength = 20 * 1024 * 1024;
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

        public static string BenchmarkActiveModel()
        {
            if (!IsServerOnline()) return "No model loaded in llama-server yet. Send 1 chat message or select an AI first.";
            try
            {
                List<Dictionary<string, string>> msgs = new List<Dictionary<string, string>>
                {
                    new Dictionary<string, string> { { "role", "user" }, { "content", "Write a detailed 180-word technical explanation of how Flash Attention and KV cache quantization accelerate LLM inference on modern GPUs." } }
                };
                Dictionary<string, object> r = ChatCompletion(msgs, 0.2, 0.9, 40, 0.05, 1.05, 220, 42);
                return "=== LIVE MODEL SPEED BENCHMARK ===\n" +
                       "Active Model : " + ActiveModelAlias + (string.IsNullOrEmpty(ActiveLoraPath) ? "" : (" + " + Path.GetFileName(ActiveLoraPath))) + "\n" +
                       "Flags Active : -fa on | -ctk q8_0 -ctv q8_0 | --cont-batching\n" +
                       "Tokens Gen   : " + r["tokens"] + " tokens in " + r["elapsed_sec"] + "s\n" +
                       "Throughput   : " + r["tokens_per_sec"] + " tokens/sec";
            }
            catch (Exception ex) { return "Benchmark error: " + ex.Message; }
        }

        // Binary GGUF Header & Metadata Inspector (for Module 14 Utility Toolbox!)
        public static string InspectGgufHeader(string filePath)
        {
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return "Select a valid .gguf file first.";
            StringBuilder sb = new StringBuilder();
            try
            {
                FileInfo fi = new FileInfo(filePath);
                sb.AppendLine("=== GGUF BINARY HEADER INSPECTOR ===");
                sb.AppendLine("File : " + fi.Name);
                sb.AppendLine("Size : " + Math.Round(fi.Length / (1024.0 * 1024.0 * 1024.0), 3) + " GB (" + fi.Length + " bytes)");
                using (FileStream fs = File.OpenRead(filePath))
                using (BinaryReader br = new BinaryReader(fs, Encoding.UTF8))
                {
                    string magic = Encoding.ASCII.GetString(br.ReadBytes(4));
                    uint version = br.ReadUInt32();
                    ulong tensorCount = br.ReadUInt64();
                    ulong kvCount = br.ReadUInt64();
                    sb.AppendLine("Magic         : " + magic + (magic == "GGUF" ? " (VALID GGUF)" : " (INVALID!)"));
                    sb.AppendLine("Format Version: v" + version);
                    sb.AppendLine("Tensor Count  : " + tensorCount);
                    sb.AppendLine("Metadata KVs  : " + kvCount);
                    sb.AppendLine("");
                    sb.AppendLine("--- EXTRACTED METADATA KEYS ---");
                    // Read first 48KB ASCII-printable metadata key hints safely
                    fs.Seek(24, SeekOrigin.Begin);
                    byte[] sample = br.ReadBytes((int)Math.Min(32768, fi.Length - 24));
                    string ascii = Regex.Replace(Encoding.ASCII.GetString(sample), @"[^\x20-\x7E]+", "\n");
                    string[] lines = ascii.Split(new char[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
                    int shown = 0;
                    for (int i = 0; i < lines.Length && shown < 35; i++)
                    {
                        string l = lines[i].Trim();
                        if (l.StartsWith("general.") || l.StartsWith("llama.") || l.StartsWith("qwen") || l.StartsWith("tokenizer."))
                        {
                            string nxt = (i + 1 < lines.Length && lines[i + 1].Trim().Length < 80) ? (" = " + lines[i + 1].Trim()) : "";
                            sb.AppendLine("  " + l + nxt);
                            shown++;
                        }
                    }
                }
            }
            catch (Exception ex) { sb.AppendLine("Inspect error: " + ex.Message); }
            return sb.ToString();
        }
    }
}
