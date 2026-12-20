using System;

using System.Collections;

using System.Collections.Generic;

using System.Diagnostics;

using System.IO;

using System.Net;

using System.Web.Script.Serialization;



namespace ACTU

{

    public class UpdateCheckResult

    {

        public DateTime RetryAfterUtc;
        public bool HasUpdate = false;

        public string LatestVersion = Theme.AppVersion;

        public string DownloadUrl = "";

        public string ReleaseNotes = "";

        public string StatusMessage = "";

    }



    public static class AutoUpdater

    {

        private static string ConfigPath = Path.Combine(LlamaEngine.AppDataDir, "updater_config.json");



        public static string GetConfiguredRepo()

        {

            try

            {

                if (File.Exists(ConfigPath))

                {

                    JavaScriptSerializer ser = new JavaScriptSerializer();

                    Dictionary<string, object> d = ser.Deserialize<Dictionary<string, object>>(File.ReadAllText(ConfigPath));

                    if (d != null && d.ContainsKey("github_repo") && d["github_repo"] != null) return d["github_repo"].ToString().Trim();

                }

            }

            catch { }

            return "the-decrypter/ACTU";

        }



        public static void SaveConfiguredRepo(string repo)

        {

            Directory.CreateDirectory(LlamaEngine.AppDataDir);

            JavaScriptSerializer ser = new JavaScriptSerializer();

            File.WriteAllText(ConfigPath, ser.Serialize(new Dictionary<string, string> { { "github_repo", repo.Trim() } }));

        }



        public static UpdateCheckResult CheckGitHubReleases(string ownerRepo)

        {

            UpdateCheckResult res = new UpdateCheckResult();

            if (string.IsNullOrEmpty(ownerRepo) || ownerRepo.Contains("YOUR_GITHUB_USERNAME") || !ownerRepo.Contains("/"))

            {

                res.StatusMessage = "Set your GitHub repository (e.g. YourName/ACTU) first, then click Check for Updates.";

                return res;

            }



            try

            {

                using (WebClient wc = new WebClient())

                {

                    wc.Headers.Add("User-Agent", "ACTU-AutoUpdater/" + Theme.AppVersion);

                    string json = wc.DownloadString("https://api.github.com/repos/" + ownerRepo + "/releases/latest");

                    JavaScriptSerializer ser = new JavaScriptSerializer();

                    Dictionary<string, object> rel = ser.Deserialize<Dictionary<string, object>>(json);

                    if (rel == null) { res.StatusMessage = "Invalid response from GitHub."; return res; }



                    string tag = rel.ContainsKey("tag_name") ? rel["tag_name"].ToString().TrimStart('v', 'V') : Theme.AppVersion;

                    res.LatestVersion = tag;

                    res.ReleaseNotes = rel.ContainsKey("body") && rel["body"] != null ? rel["body"].ToString() : "(No release notes)";



                    if (rel.ContainsKey("assets"))

                    {

                        IEnumerable assets = rel["assets"] as IEnumerable;

                        if (assets != null)

                        {

                            foreach (object a in assets)

                            {

                                Dictionary<string, object> ad = a as Dictionary<string, object>;

                                if (ad == null) continue;

                                string name = ad.ContainsKey("name") ? ad["name"].ToString().ToLowerInvariant() : "";

                                string url = ad.ContainsKey("browser_download_url") ? ad["browser_download_url"].ToString() : "";

                                if (name.EndsWith(".exe") && (name.Contains("setup") || name.Contains("actu")))

                                {

                                    res.DownloadUrl = url;

                                    break;

                                }

                            }

                        }

                    }



                    Version curV = new Version(Theme.AppVersion);

                    Version newV;

                    if (Version.TryParse(tag, out newV) && newV > curV)

                    {

                        res.HasUpdate = true;

                        res.StatusMessage = "UPDATE AVAILABLE: v" + tag + " (you have v" + Theme.AppVersion + ")";

                    }

                    else

                    {

                        res.HasUpdate = false;

                        res.StatusMessage = "Up to date! Running v" + Theme.AppVersion + " (Latest GitHub Release: v" + tag + ")";

                    }

                }

            }

            catch (WebException ex)
            {
                using (HttpWebResponse response = ex.Response as HttpWebResponse)
                {
                    if (response != null && ((int)response.StatusCode == 429 || response.StatusCode == HttpStatusCode.Forbidden))
                    {
                        long reset;
                        int delay;
                        DateTime now = DateTime.UtcNow;
                        res.RetryAfterUtc = now.AddMinutes(5);
                        if (int.TryParse(response.Headers["Retry-After"], out delay) && delay > 0)
                            res.RetryAfterUtc = now.AddSeconds(delay);
                        if (long.TryParse(response.Headers["X-RateLimit-Reset"], out reset) && reset > 0 && reset < 253402300799L)
                        {
                            DateTime resetUtc = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(reset);
                            if (resetUtc > res.RetryAfterUtc) res.RetryAfterUtc = resetUtc;
                        }
                    }
                }
                res.StatusMessage = "GitHub update check: " + ex.Message;
            }
            catch (Exception ex)

            {

                res.StatusMessage = "GitHub update check note: " + ex.Message;

            }

            return res;

        }



        public static string DownloadAndInstallUpdate(string downloadUrl, Action<string> log)

        {

            if (string.IsNullOrEmpty(downloadUrl)) return "No installer .exe asset found on the latest GitHub Release.";

            try

            {

                string dest = Path.Combine(Path.GetTempPath(), "ACTU-Setup-Update.exe");

                if (log != null) log("Downloading update installer from GitHub Releases...");

                using (WebClient wc = new WebClient())

                {

                    wc.Headers.Add("User-Agent", "ACTU-AutoUpdater/" + Theme.AppVersion);

                    wc.DownloadFile(downloadUrl, dest);

                }

                if (log != null) log("Launching ACTU Setup installer to upgrade in place...");

                LlamaEngine.StopServer();

                Process.Start(dest, "/CLOSEAPPLICATIONS /RESTARTAPPLICATIONS");

                Environment.Exit(0);

                return "Updating...";

            }

            catch (Exception ex)

            {

                return "Update install failed: " + ex.Message;

            }

        }

    }

}

