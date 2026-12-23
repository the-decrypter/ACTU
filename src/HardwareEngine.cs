using System;

using System.Collections.Generic;

using System.Diagnostics;

using System.Globalization;

using System.IO;

using System.Text;



namespace ACTU

{

    public class HardwareProfile

    {

        public string CpuName = "Detecting...";

        public int CpuCores = 4;

        public double CpuLoadPct = 0;

        public double RamUsedGb = 0;

        public double RamTotalGb = 0;

        public string GpuVendor = "CPU"; // NVIDIA, AMD, INTEL, CPU

        public string GpuName = "No Discrete GPU Detected";

        public double VramUsedMb = 0;

        public double VramTotalMb = 0;

        public double GpuTempC = 0;

        public double GpuUtilPct = 0;

        public string GpuFan = "--";

        public string GpuPowerW = "--";

        public string GpuDriver = "--";

        public string GpuPciId = "--";

        public string GpuVbios = "--";

        public string RecommendedBackend = "cpu"; // cuda, vulkan, cpu

        public string RecommendedTier = "SWIFT (3B)";

        public bool HasIntegratedGpu = false;

        public string Motherboard = "Unknown";

        public string OsVersion = Environment.OSVersion.VersionString;

    }



    public static class HardwareEngine

    {

        public static string RunProcessCapture(string exe, string args, int timeoutMs, System.Text.Encoding outputEncoding = null)

        {

            try

            {

                ProcessStartInfo psi = new ProcessStartInfo();

                psi.FileName = exe;

                psi.Arguments = args;

                psi.UseShellExecute = false;

                psi.RedirectStandardOutput = true;

                if (outputEncoding != null) psi.StandardOutputEncoding = outputEncoding;

                psi.RedirectStandardError = true;

                psi.CreateNoWindow = true;

                using (Process p = Process.Start(psi))

                {

                    var output = p.StandardOutput.ReadToEndAsync();
                    p.BeginErrorReadLine();
                    if (!p.WaitForExit(timeoutMs) || !output.Wait(timeoutMs))
                    {
                        if (!p.HasExited) p.Kill();
                        return "";
                    }
                    return output.Result;

                }

            }

            catch { return ""; }

        }



        public static int RunProcessStreaming(string exe, string args, Action<string> log)

        {

            ProcessStartInfo psi = new ProcessStartInfo();

            psi.FileName = exe;

            psi.Arguments = args;

            psi.UseShellExecute = false;

            psi.RedirectStandardOutput = true;

            psi.RedirectStandardError = true;

            psi.CreateNoWindow = true;

            using (Process p = Process.Start(psi))

            {

                p.OutputDataReceived += new DataReceivedEventHandler(delegate(object s, DataReceivedEventArgs e)

                {

                    if (!string.IsNullOrEmpty(e.Data) && log != null) log("  " + e.Data);

                });

                p.ErrorDataReceived += new DataReceivedEventHandler(delegate(object s, DataReceivedEventArgs e)

                {

                    if (!string.IsNullOrEmpty(e.Data) && log != null) log("  " + e.Data);

                });

                p.BeginOutputReadLine();

                p.BeginErrorReadLine();

                p.WaitForExit();

                return p.ExitCode;

            }

        }



        public static int RunProcessStreamingCancellable(string exe, string args, Action<string> log, Action<Process> onStarted)
        {
            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = exe;
            psi.Arguments = args;
            psi.UseShellExecute = false;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.CreateNoWindow = true;
            using (Process p = Process.Start(psi))
            {
                if (onStarted != null) onStarted(p);
                p.OutputDataReceived += new DataReceivedEventHandler(delegate(object s, DataReceivedEventArgs e)
                {
                    if (!string.IsNullOrEmpty(e.Data) && log != null) log("  " + e.Data);
                });
                p.ErrorDataReceived += new DataReceivedEventHandler(delegate(object s, DataReceivedEventArgs e)
                {
                    if (!string.IsNullOrEmpty(e.Data) && log != null) log("  " + e.Data);
                });
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();
                p.WaitForExit();
                return p.ExitCode;
            }
        }

        public static double ParseDbl(string s)

        {

            double v = 0;

            if (!string.IsNullOrEmpty(s))

            {

                double.TryParse(s.Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out v);

            }

            return v;

        }



        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct MemoryStatus {
            public uint Length, Load;
            public ulong Total, Free, PageTotal, PageFree, VirtualTotal, VirtualFree, ExtendedFree;
        }
        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);

        public static HardwareProfile DetectAll()

        {

            HardwareProfile hp = new HardwareProfile();

            hp.CpuCores = Environment.ProcessorCount;



            // 1. CPU, RAM, Motherboard, All GPUs via single PowerShell CIM query

            string psCmd =

                "$c=Get-CimInstance Win32_Processor|Select -First 1;" +

                "$o=Get-CimInstance Win32_OperatingSystem;" +

                "$b=Get-CimInstance Win32_BaseBoard|Select -First 1;" +

                "$g=(Get-CimInstance Win32_VideoController | ForEach-Object { $_.Name + '~' + [math]::Round($_.AdapterRAM/1MB,0) }) -join ';';" +

                "$t=[math]::Round($o.TotalVisibleMemorySize/1MB,1);" +

                "$u=[math]::Round(($o.TotalVisibleMemorySize-$o.FreePhysicalMemory)/1MB,1);" +

                "Write-Output ($c.Name + '|' + $c.LoadPercentage + '|' + $u + '|' + $t + '|' + $b.Manufacturer + ' ' + $b.Product + '|' + $g)";



            string line = RunProcessCapture("powershell.exe", "-NoProfile -Command \"" + psCmd + "\"", 10000).Trim();

            string[] parts = line.Split('|');

            if (parts.Length >= 6)

            {

                hp.CpuName = parts[0].Trim();

                hp.CpuLoadPct = ParseDbl(parts[1]);

                hp.RamUsedGb = ParseDbl(parts[2]);

                hp.RamTotalGb = ParseDbl(parts[3]);

                hp.Motherboard = parts[4].Trim();



                string[] gpus = parts[5].Split(new char[] { ';' }, StringSplitOptions.RemoveEmptyEntries);

                for (int i = 0; i < gpus.Length; i++)

                {

                    string[] gp = gpus[i].Split('~');

                    string gname = gp[0].Trim();

                    string low = gname.ToLowerInvariant();

                    if (low.Contains("intel") && (low.Contains("uhd") || low.Contains("iris") || low.Contains("hd graphics"))) hp.HasIntegratedGpu = true;

                    if (low.Contains("radeon(tm) graphics") || low.Contains("vega")) hp.HasIntegratedGpu = true;



                    if (low.Contains("nvidia") || low.Contains("geforce") || low.Contains("rtx") || low.Contains("gtx"))

                    {

                        hp.GpuVendor = "NVIDIA";

                        hp.GpuName = gname;

                        hp.RecommendedBackend = "cuda";

                        if (gp.Length > 1 && hp.VramTotalMb <= 0) hp.VramTotalMb = ParseDbl(gp[1]);

                    }

                    else if (hp.GpuVendor != "NVIDIA" && (low.Contains("amd") || low.Contains("radeon")))

                    {

                        hp.GpuVendor = "AMD";

                        hp.GpuName = gname;

                        hp.RecommendedBackend = "vulkan";

                        if (gp.Length > 1) hp.VramTotalMb = ParseDbl(gp[1]);

                    }

                    else if (hp.GpuVendor == "CPU" && low.Contains("intel"))

                    {

                        hp.GpuVendor = "INTEL";

                        hp.GpuName = gname;

                        hp.RecommendedBackend = "vulkan";

                        if (gp.Length > 1) hp.VramTotalMb = ParseDbl(gp[1]);

                    }

                }

            }



            // 2. Live NVIDIA telemetry via nvidia-smi (exact VRAM, temp, fan, power, PCI ID, VBIOS)

            string smi = RunProcessCapture("nvidia-smi",

                "--query-gpu=name,memory.used,memory.total,utilization.gpu,temperature.gpu,fan.speed,power.draw,driver_version,pci.device_id,vbios_version --format=csv,noheader,nounits",

                5000).Trim();

            if (!string.IsNullOrEmpty(smi))

            {

                string[] f = smi.Split(',');

                if (f.Length >= 10)

                {

                    hp.GpuVendor = "NVIDIA";

                    hp.GpuName = f[0].Trim();

                    hp.VramUsedMb = ParseDbl(f[1]);

                    hp.VramTotalMb = ParseDbl(f[2]);

                    hp.GpuUtilPct = ParseDbl(f[3]);

                    hp.GpuTempC = ParseDbl(f[4]);

                    hp.GpuFan = f[5].Trim();

                    hp.GpuPowerW = f[6].Trim();

                    hp.GpuDriver = f[7].Trim();

                    hp.GpuPciId = f[8].Trim();

                    hp.GpuVbios = f[9].Trim();

                    hp.RecommendedBackend = "cuda";

                }

            }



            // 3. Universal Tier Recommendation based on VRAM & RAM

            if (hp.VramTotalMb >= 11500) hp.RecommendedTier = "APEX (8B-12B Full GPU Offload)";

            else if (hp.VramTotalMb >= 7500) hp.RecommendedTier = "CORE / APEX (7B-8B Q4_K_M Full GPU)";

            else if (hp.VramTotalMb >= 3800) hp.RecommendedTier = "SWIFT (3B Q4_K_M Full GPU)";

            else if (hp.RamTotalGb >= 16) hp.RecommendedTier = "SWIFT (3B Hybrid/CPU)";

            else hp.RecommendedTier = "NANO (1B Ultra-Light)";



            var status=new MemoryStatus();
            status.Length=(uint)System.Runtime.InteropServices.Marshal.SizeOf(status);
            if(GlobalMemoryStatusEx(ref status)){
                hp.RamTotalGb=Math.Round(status.Total/1073741824.0,1);
                hp.RamUsedGb=Math.Round((status.Total-status.Free)/1073741824.0,1);
            }
            if(string.IsNullOrWhiteSpace(hp.CpuName)||hp.CpuName=="Detecting...")hp.CpuName=Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER")??"CPU";
            return hp;

        }



        // Skip-If-Installed Prerequisite Checker & Installer

        public static void EnsureDependenciesSkipInstalled(HardwareProfile hp, bool includePython, bool includeCuda, Action<string> log)

        {

            log("=== UNIVERSAL PREREQUISITE CHECK (SKIPS ANYTHING ALREADY INSTALLED) ===");

            bool hasWinget = !string.IsNullOrEmpty(RunProcessCapture("where", "winget", 3000).Trim());



            // 1. VC++ Redistributable

            bool hasVc = File.Exists(@"C:\Windows\System32\vcruntime140_1.dll");

            if (hasVc) log("[SKIPPED] Visual C++ 2015-2022 Redistributable (x64) is already installed.");

            else if (hasWinget)

            {

                log("[INSTALLING] Visual C++ 2015-2022 Redistributable (x64)...");

                RunProcessStreaming("winget", "install -e --id Microsoft.VCRedist.2015+.x64 --accept-package-agreements --accept-source-agreements --silent", log);

            }



            // 2. Git

            bool hasGit = !string.IsNullOrEmpty(RunProcessCapture("where", "git", 3000).Trim());

            if (hasGit) log("[SKIPPED] Git for Windows is already installed.");

            else if (hasWinget)

            {

                log("[INSTALLING] Git for Windows...");

                RunProcessStreaming("winget", "install -e --id Git.Git --accept-package-agreements --accept-source-agreements --silent", log);

            }



            // 3. Python 3.12 (optional for real QLoRA fine-tuning)

            if (includePython)

            {

                bool hasPy = !string.IsNullOrEmpty(RunProcessCapture("where", "python", 3000).Trim()) ||

                             !string.IsNullOrEmpty(RunProcessCapture("where", "py", 3000).Trim());

                if (hasPy) log("[SKIPPED] Python is already installed.");

                else if (hasWinget)

                {

                    log("[INSTALLING] Python 3.12 (for optional LoRA weight fine-tuning)...");

                    RunProcessStreaming("winget", "install -e --id Python.Python.3.12 --accept-package-agreements --accept-source-agreements --silent", log);

                }

            }



            // 4. NVIDIA CUDA Toolkit (only if NVIDIA GPU detected!)

            if (includeCuda && hp.GpuVendor == "NVIDIA")

            {

                bool hasNvcc = !string.IsNullOrEmpty(RunProcessCapture("where", "nvcc", 3000).Trim());

                if (hasNvcc) log("[SKIPPED] NVIDIA CUDA Toolkit is already installed.");

                else if (hasWinget)

                {

                    log("[INSTALLING] NVIDIA CUDA Toolkit for " + hp.GpuName + "...");

                    RunProcessStreaming("winget", "install -e --id Nvidia.CUDA --accept-package-agreements --accept-source-agreements --silent", log);

                }

            }

            else if (hp.GpuVendor != "NVIDIA")

            {

                log("[SKIPPED] NVIDIA CUDA not needed (detected GPU: " + hp.GpuVendor + " -- using " + hp.RecommendedBackend.ToUpperInvariant() + ").");

            }



            // 5. Native llama.cpp engine (Zero Account, 100% Free Forever)

            LlamaEngine.InstallOrUpdateEngine(hp.RecommendedBackend, false, log);



            log("=== PREREQUISITE CHECK COMPLETE ===");

        }

    }

}

