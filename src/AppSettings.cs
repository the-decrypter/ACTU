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
        private static readonly string SettingsPath = Path.Combine(LlamaEngine.AppDataDir, "app_settings.json");

        public static AppSettings Load()
        {
            try
            {
                if (File.Exists(SettingsPath))
                    return new JavaScriptSerializer().Deserialize<AppSettings>(File.ReadAllText(SettingsPath)) ?? new AppSettings();
            }
            catch (Exception ex)
            {
                if (!(ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is InvalidOperationException)) throw;
            }
            return new AppSettings();
        }

        public void Save()
        {
            Directory.CreateDirectory(LlamaEngine.AppDataDir);
            File.WriteAllText(SettingsPath, new JavaScriptSerializer().Serialize(this), new UTF8Encoding(false));
        }
    }
}
