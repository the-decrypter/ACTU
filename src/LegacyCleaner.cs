using System;
using System.IO;
using System.Text;

namespace ACTU
{
    public static class LegacyCleaner
    {
        public static string CleanAllOlderVersions()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("=== ACTU LEGACY & OLDER VERSION CLEANER ===");
            sb.AppendLine("(Your GGUF models, trained AIs, chats & knowledge\\ files are preserved!)");
            sb.AppendLine("");

            string killOut = HardwareEngine.RunProcessCapture("taskkill", "/F /IM AI-Forge-Studio.exe", 4000);
            if (killOut.IndexOf("SUCCESS", StringComparison.OrdinalIgnoreCase) >= 0)
                sb.AppendLine("[STOPPED] Terminated running AI-Forge-Studio.exe");

            string[] oldDirs = new string[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "AI-Forge-Studio"),
                @"C:\AI-Forge"
            };
            for (int i = 0; i < oldDirs.Length; i++)
            {
                if (Directory.Exists(oldDirs[i]))
                {
                    try { Directory.Delete(oldDirs[i], true); sb.AppendLine("[REMOVED] " + oldDirs[i]); }
                    catch (Exception ex) { sb.AppendLine("[WARN] Could not delete " + oldDirs[i] + ": " + ex.Message); }
                }
            }

            string[] oldLinks = new string[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "AI Forge Studio.lnk"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory), "AI Forge Studio.lnk"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "AI Forge Studio.lnk"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "AI Forge Studio.lnk")
            };
            for (int i = 0; i < oldLinks.Length; i++)
                if (File.Exists(oldLinks[i])) { try { File.Delete(oldLinks[i]); sb.AppendLine("[REMOVED] Shortcut " + oldLinks[i]); } catch { } }

            string regPs = "$k='HKCU:\\Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\AIForgeStudio'; if (Test-Path $k) { Remove-Item $k -Recurse -Force -ErrorAction SilentlyContinue; Write-Output ('[REMOVED REG] ' + $k) }";
            string rOut = HardwareEngine.RunProcessCapture("powershell.exe", "-NoProfile -Command \"" + regPs + "\"", 6000).Trim();
            if (!string.IsNullOrEmpty(rOut)) sb.AppendLine(rOut);

            string appDir = AppDomain.CurrentDomain.BaseDirectory;
            string[] stale = new string[] { "ui.html", "Microsoft.Web.WebView2.Core.dll", "Microsoft.Web.WebView2.WinForms.dll", "WebView2Loader.dll" };
            for (int i = 0; i < stale.Length; i++)
            {
                string sf = Path.Combine(appDir, stale[i]);
                if (File.Exists(sf)) { try { File.Delete(sf); sb.AppendLine("[REMOVED STALE] " + sf); } catch { } }
            }

            sb.AppendLine("\r\n[DONE] Cleanup finished. Only ACTU v" + Theme.AppVersion + " remains.");
            return sb.ToString();
        }
    }
}
