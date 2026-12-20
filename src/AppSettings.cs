using System;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace ACTU
{
    public sealed class AppSettings
    {
        public bool CheckForUpdatesAtLaunch = true;
        public int PublicDatasetLimit = 25000;
        public bool DefaultNativeTraining = false;
        public bool KeepNativeModelWarm = true;
        private static readonly string SettingsPath = Path.Combine(LlamaEngine.AppDataDir, "app_settings.json");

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
