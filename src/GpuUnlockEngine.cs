using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;

namespace ACTU
{
    public static class GpuUnlockEngine
    {
        public static string RunFullDiagnostics(HardwareProfile hp)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("======================================================================");
            sb.AppendLine("  RTX / AMPERE TENSOR CORE UNLOCK -- FULL SYSTEM DIAGNOSTIC REPORT");
            sb.AppendLine("======================================================================");
            sb.AppendLine("GPU Detected        : " + hp.GpuName + " (" + hp.GpuVendor + ")");
            sb.AppendLine("VRAM / PCI ID       : " + Math.Round(hp.VramTotalMb, 0) + " MB  |  PCI Device ID: " + hp.GpuPciId);
            sb.AppendLine("VBIOS / Driver      : " + hp.GpuVbios + "  |  Driver: " + hp.GpuDriver);
            sb.AppendLine("CPU / Motherboard   : " + hp.CpuName + "  |  " + hp.Motherboard);
            sb.AppendLine("Integrated Graphics : " + (hp.HasIntegratedGpu ? "YES (Detected)" : "NO (e.g. Ryzen 5800X3D has no iGPU -- see note below)"));

            string sbState = HardwareEngine.RunProcessCapture("powershell.exe",
                "-NoProfile -Command \"try { Confirm-SecureBootUEFI } catch { 'Unknown (Run as Admin or check BIOS)' }\"", 5000).Trim();
            string blState = HardwareEngine.RunProcessCapture("powershell.exe",
                "-NoProfile -Command \"try { (Get-BitLockerVolume -MountPoint C:).ProtectionStatus } catch { 'Off / Admin needed' }\"", 5000).Trim();
            string espGuid = HardwareEngine.RunProcessCapture("powershell.exe",
                "-NoProfile -Command \"try { (Get-Partition | Where-Object { $_.GptType -eq '{c12a7328-f81f-11d2-ba4b-00a0c93ec93b}' } | Select -First 1).Guid } catch { 'Unavailable' }\"", 5000).Trim();
            string pciBus = HardwareEngine.RunProcessCapture("nvidia-smi", "--query-gpu=pci.bus_id,pci.sub_device_id --format=csv,noheader", 4000).Trim();

            sb.AppendLine("PCI Bus / Sub-ID    : " + (string.IsNullOrEmpty(pciBus) ? "--" : pciBus));
            sb.AppendLine("Secure Boot Enabled : " + sbState + "  [REQUIRED: False / Disabled]");
            sb.AppendLine("BitLocker on C:     : " + blState + "  [REQUIRED: Off / Suspended]");
            sb.AppendLine("Windows ESP GUID    : " + (string.IsNullOrEmpty(espGuid) ? "--" : espGuid));
            sb.AppendLine("");
            sb.AppendLine("--- COMPATIBILITY ANALYSIS ---");
            if (hp.GpuName.IndexOf("3070", StringComparison.OrdinalIgnoreCase) >= 0 || hp.GpuName.IndexOf("3080", StringComparison.OrdinalIgnoreCase) >= 0 || hp.GpuName.IndexOf("3060", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                sb.AppendLine("* Your card is an NVIDIA Ampere GeForce GPU (" + hp.GpuName + ").");
                sb.AppendLine("* Original Windows-GPU-UNLOCK was built for an RTX 3090 + iGPU display.");
                sb.AppendLine("* RECOMMENDED FOR YOUR CARD: 'GPU-Tensor-Unlock-Universal' (MindAllik fork),");
                sb.AppendLine("  which reads your exact PCI ID (" + hp.GpuPciId + "), bus, VRAM, and ESP GUID");
                sb.AppendLine("  and compiles a board-matched BOOTX64.EFI onto your FAT32 USB!");
            }
            if (!hp.HasIntegratedGpu)
            {
                sb.AppendLine("* IMPORTANT HARDWARE NOTE: Your CPU (" + hp.CpuName + ") has no integrated GPU.");
                sb.AppendLine("  Original Windows-GPU-UNLOCK requires connecting your monitor to motherboard");
                sb.AppendLine("  iGPU output; only proceed with board-matched Universal build and verify");
                sb.AppendLine("  preflight passes before pressing U.");
            }
            sb.AppendLine("");
            sb.AppendLine("Original Repo  : https://github.com/windows-GPU-UNLOCK/Windows-GPU-UNLOCK");
            sb.AppendLine("Universal Fork : https://github.com/MindAllik/GPU-Tensor-Unlock-Universal");
            return sb.ToString();
        }

        public static string SuspendBitLockerOneReboot()
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = "powershell.exe";
                psi.Arguments = "-NoExit -Command \"Suspend-BitLocker -MountPoint 'C:' -RebootCount 1; Write-Host 'BitLocker suspended for 1 reboot (or already off). You can close this window.'\"";
                psi.Verb = "runas";
                psi.UseShellExecute = true;
                Process.Start(psi);
                return "Launched elevated BitLocker suspension prompt (1 reboot).";
            }
            catch (Exception ex) { return "Cancelled or failed: " + ex.Message; }
        }

        public static void StageBootableUsb(string usbDriveRoot, bool useUniversalFork, HardwareProfile hp, Action<string> log)
        {
            if (string.IsNullOrEmpty(usbDriveRoot) || !Directory.Exists(usbDriveRoot))
            {
                log("[ERROR] Select a valid FAT32 USB drive letter first (e.g. E:\\).");
                return;
            }

            // Check filesystem is FAT32
            try
            {
                DriveInfo di = new DriveInfo(Path.GetPathRoot(usbDriveRoot));
                log("[1/5] Inspecting USB drive " + di.Name + " (" + di.DriveFormat + ", " + Math.Round(di.AvailableFreeSpace / (1024.0 * 1024.0), 0) + " MB free)...");
                if (!di.DriveFormat.Equals("FAT32", StringComparison.OrdinalIgnoreCase))
                {
                    log("[WARNING] Drive " + di.Name + " is formatted as " + di.DriveFormat + ", NOT FAT32!");
                    log("          UEFI firmware requires a FAT32 USB partition to boot EFI tools.");
                    log("          Right-click the USB in File Explorer -> Format -> FAT32, then click Stage USB again.");
                    return;
                }
            }
            catch (Exception ex) { log("[WARN] Could not inspect drive format: " + ex.Message); }

            string repoUrl = useUniversalFork
                ? "https://github.com/MindAllik/GPU-Tensor-Unlock-Universal/archive/refs/heads/main.zip"
                : "https://github.com/windows-GPU-UNLOCK/Windows-GPU-UNLOCK/archive/refs/heads/main.zip";
            string repoName = useUniversalFork ? "GPU-Tensor-Unlock-Universal" : "Windows-GPU-UNLOCK";

            string workDir = Path.Combine(LlamaEngine.AppDataDir, "GPU-Unlock-Work");
            Directory.CreateDirectory(workDir);
            string zipPath = Path.Combine(workDir, repoName + ".zip");
            string extDir = Path.Combine(workDir, repoName);

            try
            {
                log("[2/5] Downloading " + repoName + " from GitHub...");
                using (WebClient wc = new WebClient())
                {
                    wc.Headers.Add("User-Agent", "ACTU-Workstation/1.0");
                    wc.DownloadFile(repoUrl, zipPath);
                }

                log("[3/5] Extracting package...");
                if (Directory.Exists(extDir)) Directory.Delete(extDir, true);
                HardwareEngine.RunProcessCapture("powershell.exe", "-NoProfile -Command \"Expand-Archive -Path '" + zipPath + "' -DestinationPath '" + extDir + "' -Force\"", 60000);

                // Find repo root folder inside extracted zip
                string[] sub = Directory.GetDirectories(extDir);
                string repoRoot = sub.Length > 0 ? sub[0] : extDir;

                log("[4/5] Copying unlock tools & EFI payload onto FAT32 USB (" + usbDriveRoot + ")...");
                string usbDest = Path.Combine(usbDriveRoot, repoName);
                HardwareEngine.RunProcessCapture("robocopy", "\"" + repoRoot + "\" \"" + usbDest + "\" /E /NFL /NDL /NJH /NJS", 60000);

                // If any prebuilt BOOTX64.EFI exists in repo, stage it to USB:\EFI\BOOT\BOOTX64.EFI
                string[] efis = Directory.GetFiles(repoRoot, "*.efi", SearchOption.AllDirectories);
                if (efis.Length > 0)
                {
                    string efiBoot = Path.Combine(usbDriveRoot, "EFI", "BOOT");
                    Directory.CreateDirectory(efiBoot);
                    File.Copy(efis[0], Path.Combine(efiBoot, "BOOTX64.EFI"), true);
                    log("  Staged UEFI binary to " + Path.Combine(efiBoot, "BOOTX64.EFI"));
                }

                // Write tailored checklist directly onto the USB root
                string guide =
                    "=== ACTU GPU UNLOCK PRE-BOOT CHECKLIST ===\r\n" +
                    "Target GPU : " + hp.GpuName + " (PCI " + hp.GpuPciId + ")\r\n" +
                    "Motherboard: " + hp.Motherboard + "\r\n\r\n" +
                    "1. If using GPU-Tensor-Unlock-Universal, run Windows_Launch_UI.bat inside\r\n" +
                    "   " + usbDest + " FIRST to compile your board-matched BOOTX64.EFI onto this USB.\r\n" +
                    "2. Ensure Secure Boot is DISABLED in ASUS BIOS (Boot -> Secure Boot -> Other OS)\r\n" +
                    "   and BitLocker is Off/Suspended.\r\n" +
                    "3. Click 'Clean Cold Shutdown' in ACTU (do NOT restart -- warm driver state fails preflight).\r\n" +
                    "4. Power on -> press F8 -> select UEFI: [Your USB Drive].\r\n" +
                    "5. Verify preflight passes -> press U once -> wait for status=0 and clean=1.\r\n" +
                    "6. Return to BIOS -> F7 Advanced Mode -> Boot -> Boot Override -> Windows Boot Manager.\r\n" +
                    "   (Do NOT press F10 Save & Reset or the volatile unlock resets.)\r\n";
                File.WriteAllText(Path.Combine(usbDriveRoot, "READ_BEFORE_BOOT.txt"), guide, Encoding.UTF8);

                log("[5/5] SUCCESS! USB staged at " + usbDriveRoot);
                // If Windows_Launch_UI.bat exists (Universal fork), offer to open folder immediately
                string launchBat = Path.Combine(usbDest, "Windows_Launch_UI.bat");
                if (File.Exists(launchBat))
                {
                    log("  NEXT STEP: Run Windows_Launch_UI.bat in " + usbDest + " to build your card-matched BOOTX64.EFI!");
                }
                Process.Start("explorer.exe", usbDest);
            }
            catch (Exception ex)
            {
                log("[ERROR] Staging failed: " + ex.Message);
            }
        }

        public static void CleanColdShutdown()
        {
            // /s /f /t 5 bypasses Hybrid Fast Startup so GPU starts completely cold next power-on
            Process.Start("shutdown.exe", "/s /t 5 /c \"ACTU Clean Cold Shutdown for GPU Tensor Unlock\"");
        }
    }
}
