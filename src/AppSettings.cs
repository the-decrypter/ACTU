using System;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace ACTU
{
    public sealed class AppSettings
    {
        public bool CheckForUpdatesAtLaunch = true;
        public bool Advanced, Configured, Light;
        public int Profile;
        public string PublicDatasetPairBudget = "";
        public bool DefaultNativeTraining = false;
        public bool KeepNativeModelWarm = true;
        private static readonly string SettingsPath = Path.Combine(LlamaEngine.AppDataDir, "app_settings.json");

        public string GetPublicPairBudget()
        {
            return string.IsNullOrEmpty(PublicDatasetPairBudget)
                ? "Unlimited"
                : PublicDatasetPairBudget;
        }

        internal static bool TryPublicPairBudget(string value, out string normalized)
        {
            normalized = "";
            string text = (value ?? "").Trim();
            if (string.Equals(text, "unlimited", StringComparison.OrdinalIgnoreCase))
            {
                normalized = "Unlimited";
                return true;
            }
            if (text.Length == 0 || text.Length > 256) return false;
            foreach (char digit in text)
                if (digit < '0' || digit > '9') return false;
            normalized = text.TrimStart('0');
            return normalized.Length > 0;
        }

        public static AppSettings Load()
        {
            var settings = new AppSettings();
            try
            {
                bool saved = File.Exists(SettingsPath);
                if (saved)
                    settings = new JavaScriptSerializer().Deserialize<AppSettings>(File.ReadAllText(SettingsPath)) ?? settings;
                string preference = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "setup_profile.txt");
                if (File.Exists(preference) && (!saved || File.GetLastWriteTimeUtc(preference) > File.GetLastWriteTimeUtc(SettingsPath)))
                    settings.DefaultNativeTraining = File.ReadAllText(preference).Trim() == "native";
                string setup=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"workspace.txt");
                if(File.Exists(setup) && (!saved || File.GetLastWriteTimeUtc(setup)>File.GetLastWriteTimeUtc(SettingsPath))){
                    string value=File.ReadAllText(setup).Trim();
                    if(value.Length==2 && "01".Contains(value.Substring(0,1)) && "012".Contains(value.Substring(1))){
                        settings.Advanced=value[0]=='1';settings.Profile=value[1]-'0';settings.Configured=true;
                    }
                }
            }
            catch (Exception ex)
            {
                if (!(ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is InvalidOperationException)) throw;
            }
            return settings;
        }

        public void Save()
        {
            Directory.CreateDirectory(LlamaEngine.AppDataDir);
            File.WriteAllText(SettingsPath, new JavaScriptSerializer().Serialize(this), new UTF8Encoding(false));
        }
    }
}
