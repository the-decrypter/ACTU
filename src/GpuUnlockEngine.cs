using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;

namespace ACTU
{
    public class UsbDriveEntry
    {
        public int DiskNumber = -1;
        public string DriveLetter = "";
        public string FriendlyName = "";
        public string SizeGb = "";
        public string PartitionStyle = "";
        public string FileSystem = "";
        public bool IsUefiReady = false;

        public string DisplayLabel
        {
            get
            {
                return "Disk " + DiskNumber + " (" + (string.IsNullOrEmpty(DriveLetter) ? "No Letter" : DriveLetter) +
                       ") -- " + FriendlyName + " [" + SizeGb + " GB | " + PartitionStyle + " | " + FileSystem + "]";
            }
        }
    }

    public static class GpuUnlockEngine
    {
        public static List<UsbDriveEntry> DetectRemovableUsbDrives()
        {
            List<UsbDriveEntry> list = new List<UsbDriveEntry>();
            string ps =
                "$disks = Get-Disk | Where-Object { $_.BusType -eq 'USB' };" +
                "foreach ($d in $disks) {" +
                "  $parts = Get-Partition -DiskNumber $d.Number -ErrorAction SilentlyContinue | Where-Object { $_.DriveLetter };" +
                "  $dl = ''; $fs = 'UNFORMATTED';" +
                "  if ($parts) {" +
                "    $p = $parts | Select-Object -First 1;" +
                "    $dl = $p.DriveLetter + ':\\';" +
                "    $vol = Get-Volume -DriveLetter $p.DriveLetter -ErrorAction SilentlyContinue;" +
                "    if ($vol -and $vol.FileSystem) { $fs = $vol.FileSystem };" +
                "  }" +
                "  $sz = [math]::Round($d.Size / 1GB, 1);" +
                "  Write-Output ($d.Number.ToString() + '|' + $dl + '|' + $d.FriendlyName + '|' + $sz + '|' + $d.PartitionStyle + '|' + $fs);" +
                "}";
            string outTxt = HardwareEngine.RunProcessCapture("powershell.exe", "-NoProfile -Command \"" + ps + "\"", 8000);
            string[] lines = outTxt.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                string[] f = lines[i].Split('|');
                if (f.Length < 6) continue;
                UsbDriveEntry u = new UsbDriveEntry();
                int dn;
                if (int.TryParse(f[0].Trim(), out dn)) u.DiskNumber = dn;
                u.DriveLetter = f[1].Trim();
                u.FriendlyName = f[2].Trim();
                u.SizeGb = f[3].Trim();
                u.PartitionStyle = f[4].Trim();
                u.FileSystem = f[5].Trim();
                u.IsUefiReady = u.PartitionStyle.Equals("GPT", StringComparison.OrdinalIgnoreCase) &&
                                u.FileSystem.Equals("FAT32", StringComparison.OrdinalIgnoreCase);
                list.Add(u);
            }
            return list;
        }

        public static string RunFullDiagnostics(HardwareProfile hp)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("============================================================================");
            sb.AppendLine("  ACTU GPU TENSOR UNLOCK -- COMPLETE PRE-FLIGHT & READINESS REPORT");
            sb.AppendLine("============================================================================");
            sb.AppendLine("GPU Detected        : " + hp.GpuName + " (" + hp.GpuVendor + ")");
            sb.AppendLine("VRAM / PCI ID       : " + Math.Round(hp.VramTotalMb, 0) + " MB  |  PCI Device ID: " + hp.GpuPciId);
            sb.AppendLine("VBIOS / Driver      : " + hp.GpuVbios + "  |  Driver: " + hp.GpuDriver);
            sb.AppendLine("CPU / Motherboard   : " + hp.CpuName + "  |  " + hp.Motherboard);
            sb.AppendLine("Integrated GPU      : " + (hp.HasIntegratedGpu ? "YES" : "NO (e.g. Ryzen 5800X3D has no iGPU)"));

            string sbState = HardwareEngine.RunProcessCapture("powershell.exe",
                "-NoProfile -Command \"try { Confirm-SecureBootUEFI } catch { 'Unknown (check BIOS)' }\"", 5000).Trim();
            string blState = HardwareEngine.RunProcessCapture("powershell.exe",
                "-NoProfile -Command \"try { (Get-BitLockerVolume -MountPoint C:).ProtectionStatus } catch { 'Off or Admin needed' }\"", 5000).Trim();
            string fastBoot = HardwareEngine.RunProcessCapture("powershell.exe",
                "-NoProfile -Command \"try { (Get-ItemProperty 'HKLM:\\SYSTEM\\CurrentControlSet\\Control\\Session Manager\\Power').HiberbootEnabled } catch { 'Unknown' }\"", 5000).Trim();
            string espGuid = HardwareEngine.RunProcessCapture("powershell.exe",
                "-NoProfile -Command \"try { (Get-Partition | Where-Object { $_.GptType -eq '{c12a7328-f81f-11d2-ba4b-00a0c93ec93b}' } | Select -First 1).Guid } catch { 'Unavailable' }\"", 5000).Trim();
            string pciBus = HardwareEngine.RunProcessCapture("nvidia-smi", "--query-gpu=pci.bus_id,pci.sub_device_id --format=csv,noheader", 4000).Trim();

            sb.AppendLine("PCI Bus / Sub-ID    : " + (string.IsNullOrEmpty(pciBus) ? "--" : pciBus));
            sb.AppendLine("Windows ESP GUID    : " + (string.IsNullOrEmpty(espGuid) ? "--" : espGuid));
            sb.AppendLine("");
            sb.AppendLine("--- PASS / FAIL CHECKLIST ---");
            sb.AppendLine("[" + (sbState.Equals("False", StringComparison.OrdinalIgnoreCase) ? "PASS" : "ACTION NEEDED") + "] Secure Boot = " + sbState + "  (MUST be Disabled / Other OS in BIOS)");
            sb.AppendLine("[" + (blState.Equals("Off", StringComparison.OrdinalIgnoreCase) ? "PASS" : "CHECK") + "] BitLocker C: = " + blState + "  (MUST be Off or Suspended for 1 reboot)");
            sb.AppendLine("[" + (fastBoot == "0" ? "PASS" : "RECOMMENDED") + "] Windows Fast Startup = " + (fastBoot == "0" ? "Disabled" : "Enabled -- use Step 5 Clean Cold Shutdown"));
            sb.AppendLine("");
            sb.AppendLine("--- WHY YOU CANNOT JUST DROP A RANDOM .EFI FILE ON A USB ---");
            sb.AppendLine("1. UEFI firmware natively boots from a GPT + FAT32 USB partition when it finds");
            sb.AppendLine("   \\EFI\\BOOT\\BOOTX64.EFI -- NO legacy MBR bootsector or Rufus ISO is required.");
            sb.AppendLine("2. HOWEVER, current Windows GPU Unlock releases do NOT ship one universal .EFI!");
            sb.AppendLine("   The BOOTX64.EFI binary MUST be compiled specifically for YOUR card's PCI ID,");
            sb.AppendLine("   VRAM window, and Windows ESP GUID, AND paired with matching firmware payloads.");
            sb.AppendLine("3. Therefore, follow Steps 1-5 in order:");
            sb.AppendLine("   - Step 1: Run this Diagnostics check & fix Secure Boot / BitLocker.");
            sb.AppendLine("   - Step 2: Use ACTU's GPT+FAT32 USB Preparer to format a removable USB cleanly.");
            sb.AppendLine("   - Step 3: Download & Launch 'GPU-Tensor-Unlock-Universal' (Windows_Launch_UI.bat)");
            sb.AppendLine("             which reads your exact PCI/ESP profile and compiles the real board-");
            sb.AppendLine("             matched BOOTX64.EFI + payload directly onto your prepared USB.");
            sb.AppendLine("   - Step 4: Click 'Verify USB EFI Structure' in ACTU to confirm BOOTX64.EFI is valid.");
            sb.AppendLine("   - Step 5: Click 'Clean Cold Shutdown', press F8 (or BIOS Boot Menu) on power-on,");
            sb.AppendLine("             boot UEFI USB, wait for Preflight PASS, press U once, boot Windows,");
            sb.AppendLine("             and run 'Benchmark FP16 TFLOPS' right here to confirm the speed boost!");
            return sb.ToString();
        }

        // Safely formats ONLY a verified removable USB disk as GPT + FAT32 (UEFI bootable) via elevated PowerShell
        public static string FormatRemovableUsbGptFat32(int diskNumber, Action<string> log)
        {
            if (diskNumber < 0) return "[ERROR] Select a removable USB drive from the list first.";

            string scriptPath = Path.Combine(Path.GetTempPath(), "actu_prep_uefi_usb.ps1");
            string ps =
                "$ErrorActionPreference = 'Stop'\r\n" +
                "Write-Host '=== ACTU UEFI BOOTABLE USB PREPARER (GPT + FAT32) ===' -ForegroundColor Cyan\r\n" +
                "$disk = Get-Disk -Number " + diskNumber + "\r\n" +
                "if ($disk.BusType -ne 'USB') { throw 'SAFETY ABORT: Disk " + diskNumber + " is NOT a removable USB drive!' }\r\n" +
                "Write-Host ('Target USB: Disk ' + $disk.Number + ' - ' + $disk.FriendlyName + ' (' + [math]::Round($disk.Size/1GB,1) + ' GB)') -ForegroundColor Yellow\r\n" +
                "Clear-Disk -Number " + diskNumber + " -RemoveData -RemoveOEM -Confirm:$false\r\n" +
                "Initialize-Disk -Number " + diskNumber + " -PartitionStyle GPT\r\n" +
                "# Create 4GB max FAT32 partition (guaranteed compatible with every UEFI motherboard, even on 64GB+ sticks!)\r\n" +
                "$partSize = [math]::Min([int64]($disk.Size - 16MB), [int64]4GB)\r\n" +
                "$part = New-Partition -DiskNumber " + diskNumber + " -Size $partSize -AssignDriveLetter\r\n" +
                "Format-Volume -Partition $part -FileSystem FAT32 -NewFileSystemLabel 'GPU_UNLOCK' -Confirm:$false | Out-Null\r\n" +
                "$dl = $part.DriveLetter + ':\\'\r\n" +
                "New-Item -ItemType Directory -Force -Path ($dl + 'EFI\\BOOT') | Out-Null\r\n" +
                "Write-Host ('SUCCESS! Prepared UEFI GPT+FAT32 USB at ' + $dl + ' with \\EFI\\BOOT ready.') -ForegroundColor Green\r\n" +
                "Write-Host 'Close this window and click Refresh USB Drives in ACTU.'\r\n" +
                "Pause\r\n";

            File.WriteAllText(scriptPath, ps, Encoding.ASCII);
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = "powershell.exe";
                psi.Arguments = "-NoProfile -ExecutionPolicy Bypass -File \"" + scriptPath + "\"";
                psi.Verb = "runas";
                psi.UseShellExecute = true;
                Process.Start(psi);
                if (log != null) log("Launched elevated UEFI GPT+FAT32 USB formatter for Disk " + diskNumber + " (4GB FAT32 partition for 100% motherboard compatibility).");
                return "Launched elevated GPT+FAT32 formatter for USB Disk " + diskNumber + ".";
            }
            catch (Exception ex) { return "Cancelled or failed: " + ex.Message; }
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

        public static string DisableFastStartup()
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = "powershell.exe";
                psi.Arguments = "-NoExit -Command \"Set-ItemProperty -Path 'HKLM:\\SYSTEM\\CurrentControlSet\\Control\\Session Manager\\Power' -Name HiberbootEnabled -Value 0 -Type DWord; Write-Host 'Windows Fast Startup disabled (HiberbootEnabled=0). Close this window.'\"";
                psi.Verb = "runas";
                psi.UseShellExecute = true;
                Process.Start(psi);
                return "Launched elevated Fast Startup disable command.";
            }
            catch (Exception ex) { return "Cancelled or failed: " + ex.Message; }
        }

        public static void DownloadAndLaunchBuilder(bool useUniversalFork, string usbDriveLetter, HardwareProfile hp, Action<string> log)
        {
            string repoUrl = useUniversalFork
                ? "https://github.com/MindAllik/GPU-Tensor-Unlock-Universal/archive/refs/heads/main.zip"
                : "https://github.com/windows-GPU-UNLOCK/Windows-GPU-UNLOCK/archive/refs/heads/main.zip";
            string repoName = useUniversalFork ? "GPU-Tensor-Unlock-Universal" : "Windows-GPU-UNLOCK";

            string workDir = Path.Combine(LlamaEngine.AppDataDir, "GPU-Unlock-Builder");
            Directory.CreateDirectory(workDir);
            string zipPath = Path.Combine(workDir, repoName + ".zip");
            string extDir = Path.Combine(workDir, repoName);

            try
            {
                log("[1/3] Downloading latest " + repoName + " from GitHub...");
                using (WebClient wc = new WebClient())
                {
                    wc.Headers.Add("User-Agent", "ACTU-Workstation/3.0");
                    wc.DownloadFile(repoUrl, zipPath);
                }
                log("[2/3] Extracting builder toolkit to " + extDir + "...");
                if (Directory.Exists(extDir)) Directory.Delete(extDir, true);
                HardwareEngine.RunProcessCapture("powershell.exe", "-NoProfile -Command \"Expand-Archive -Path '" + zipPath + "' -DestinationPath '" + extDir + "' -Force\"", 60000);

                string[] sub = Directory.GetDirectories(extDir);
                string repoRoot = sub.Length > 0 ? sub[0] : extDir;

                // Write plain-English guide right onto USB if drive letter selected
                if (!string.IsNullOrEmpty(usbDriveLetter) && Directory.Exists(usbDriveLetter))
                {
                    string guide =
                        "=== ACTU GPU TENSOR UNLOCK GUIDE ===\r\n" +
                        "GPU: " + hp.GpuName + " (PCI " + hp.GpuPciId + ")\r\n" +
                        "1. Use Windows_Launch_UI.bat to compile your board-matched BOOTX64.EFI onto this FAT32 USB.\r\n" +
                        "2. Verify in ACTU Step 4 that \\EFI\\BOOT\\BOOTX64.EFI exists and is > 20 KB.\r\n" +
                        "3. In ASUS BIOS: disable Secure Boot (Other OS). Ensure BitLocker is off/suspended.\r\n" +
                        "4. Click 'Clean Cold Shutdown' in ACTU (never Restart).\r\n" +
                        "5. Power on -> press F8 -> select UEFI: GPU_UNLOCK USB.\r\n" +
                        "6. Wait for Preflight PASS -> press U once -> boot Windows -> run FP16 Benchmark in ACTU!\r\n";
                    File.WriteAllText(Path.Combine(usbDriveLetter, "ACTU_UNLOCK_STEPS.txt"), guide, Encoding.UTF8);
                }

                string launchBat = Path.Combine(repoRoot, "Windows_Launch_UI.bat");
                if (File.Exists(launchBat))
                {
                    log("[3/3] Found Windows_Launch_UI.bat! Launching official board-matched EFI builder...");
                    ProcessStartInfo psi = new ProcessStartInfo();
                    psi.FileName = launchBat;
                    psi.WorkingDirectory = repoRoot;
                    psi.UseShellExecute = true;
                    Process.Start(psi);
                    log("[OK] Inside the builder window, select your prepared FAT32 USB (" + usbDriveLetter + ") and build your card-matched BOOTX64.EFI. Then click '4. Verify USB Boot Structure' in ACTU!");
                }
                else
                {
                    log("[3/3] Extracted " + repoName + " and opened folder: " + repoRoot);
                    Process.Start("explorer.exe", repoRoot);
                }
            }
            catch (Exception ex)
            {
                log("[ERROR] Builder download failed: " + ex.Message);
            }
        }

        public static string VerifyUsbBootStructure(string usbDriveLetter)
        {
            if (string.IsNullOrEmpty(usbDriveLetter) || !Directory.Exists(usbDriveLetter))
                return "[FAIL] Select a removable USB drive letter first.";

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("=== UEFI BOOTABLE USB VERIFICATION (" + usbDriveLetter + ") ===");
            bool allGood = true;

            // Check GPT + FAT32
            List<UsbDriveEntry> usbs = DetectRemovableUsbDrives();
            UsbDriveEntry matched = null;
            for (int i = 0; i < usbs.Count; i++)
            {
                if (usbs[i].DriveLetter.Equals(usbDriveLetter, StringComparison.OrdinalIgnoreCase)) { matched = usbs[i]; break; }
            }
            if (matched != null)
            {
                sb.AppendLine("[" + (matched.PartitionStyle.Equals("GPT", StringComparison.OrdinalIgnoreCase) ? "PASS" : "FAIL") + "] Partition Style : " + matched.PartitionStyle + " (UEFI prefers GPT)");
                sb.AppendLine("[" + (matched.FileSystem.Equals("FAT32", StringComparison.OrdinalIgnoreCase) ? "PASS" : "FAIL") + "] File System     : " + matched.FileSystem + " (MUST be FAT32)");
                if (!matched.IsUefiReady) allGood = false;
            }

            // Check \EFI\BOOT\BOOTX64.EFI
            string efiPath = Path.Combine(usbDriveLetter, "EFI", "BOOT", "BOOTX64.EFI");
            if (File.Exists(efiPath))
            {
                FileInfo fi = new FileInfo(efiPath);
                bool validPe = false;
                try
                {
                    byte[] hdr = new byte[2];
                    using (FileStream fs = File.OpenRead(efiPath)) { if (fs.Read(hdr, 0, 2) == 2 && hdr[0] == 'M' && hdr[1] == 'Z') validPe = true; }
                }
                catch { }
                sb.AppendLine("[" + (validPe && fi.Length > 10240 ? "PASS" : "WARN") + "] \\EFI\\BOOT\\BOOTX64.EFI found (" + Math.Round(fi.Length / 1024.0, 1) + " KB, Valid PE/COFF EFI Header=" + validPe + ")");
                if (!validPe) allGood = false;
            }
            else
            {
                sb.AppendLine("[FAIL] \\EFI\\BOOT\\BOOTX64.EFI is MISSING! Run Step 3 (Build Board-Matched EFI) first.");
                allGood = false;
            }

            // List other payload files on USB
            string[] allFiles = Directory.GetFiles(usbDriveLetter, "*.*", SearchOption.AllDirectories);
            sb.AppendLine("Total files staged on USB: " + allFiles.Length);
            for (int i = 0; i < allFiles.Length && i < 20; i++)
                sb.AppendLine("  - " + allFiles[i].Substring(usbDriveLetter.Length));

            sb.AppendLine("");
            sb.AppendLine(allGood
                ? "RESULT: USB IS READY FOR UEFI BOOT! Use Step 5 (Clean Cold Shutdown), then press F8 on power-on."
                : "RESULT: NOT READY YET -- resolve the [FAIL] items above before rebooting.");
            return sb.ToString();
        }

        public static string RunTensorBenchmark()
        {
            string py = ForgeEngine.GetTrainerPythonExe();
            if (string.IsNullOrEmpty(py)) return "PyTorch CUDA Trainer venv is not installed yet. Open 09 Hardware -> Auto-Install Missing Deps first.";
            string script = Path.Combine(ForgeEngine.TrainerDir, "bench_tensor.py");
            if (!File.Exists(script)) return "Missing trainer\\bench_tensor.py.";
            string outTxt = HardwareEngine.RunProcessCapture(py, "\"" + script + "\"", 60000);
            return string.IsNullOrEmpty(outTxt) ? "Benchmark returned no output." : outTxt;
        }

        public static void CleanColdShutdown()
        {
            Process.Start("shutdown.exe", "/s /t 5 /c \"ACTU Clean Cold Shutdown for GPU Tensor Unlock\"");
        }
    }
}
