using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace ACTU
{
    public static class ToolsAndMemory
    {
        public static string KnowledgeDir = ResolveAppKnowledgeDir();
        public static string ChatsDir     = Path.Combine(LlamaEngine.AppDataDir, "Chats");
        public static string MemoryDir    = Path.Combine(LlamaEngine.AppDataDir, "Memories");

        private static string ResolveAppKnowledgeDir()
        {
            string appLocal = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "knowledge");
            try
            {
                Directory.CreateDirectory(appLocal);
                string probe = Path.Combine(appLocal, ".write_test");
                File.WriteAllText(probe, "ok");
                File.Delete(probe);
                return appLocal;
            }
            catch
            {
                string fb = Path.Combine(LlamaEngine.AppDataDir, "knowledge");
                Directory.CreateDirectory(fb);
                return fb;
            }
        }

        public static void InitDirs()
        {
            Directory.CreateDirectory(KnowledgeDir);
            Directory.CreateDirectory(ChatsDir);
            Directory.CreateDirectory(MemoryDir);
        }

        public static string Sanitize(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "default";
            string s = Regex.Replace(raw, @"[^A-Za-z0-9\-_]", "");
            return string.IsNullOrEmpty(s) ? "default" : s;
        }

        public static string WebSearch(string query, int maxResults)
        {
            StringBuilder sb = new StringBuilder();
            try
            {
                using (WebClient wc = new WebClient())
                {
                    wc.Encoding = Encoding.UTF8;
                    wc.Headers.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36");
                    string html = wc.DownloadString("https://html.duckduckgo.com/html/?q=" + Uri.EscapeDataString(query));
                    MatchCollection mc = Regex.Matches(html, @"class=""result__a""[^>]*href=""([^""]+)""[^>]*>(.*?)</a>.*?class=""result__snippet""[^>]*>(.*?)</a>", RegexOptions.Singleline | RegexOptions.IgnoreCase);
                    int count = 0;
                    foreach (Match m in mc)
                    {
                        if (count >= maxResults) break;
                        string link = WebUtility.HtmlDecode(m.Groups[1].Value);
                        string title = StripHtml(m.Groups[2].Value);
                        string snip = StripHtml(m.Groups[3].Value);
                        sb.AppendLine("- " + title + " (" + link + "): " + snip);
                        count++;
                    }
                }
            }
            catch (Exception ex)
            {
                sb.AppendLine("(Web search note: " + ex.Message + ")");
            }
            return sb.ToString();
        }

        public static string FetchUrl(string url, int maxChars)
        {
            try
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36";
                req.Timeout = 10000;
                req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    string txt = StripHtml(sr.ReadToEnd());
                    return txt.Length > maxChars ? txt.Substring(0, maxChars) : txt;
                }
            }
            catch (Exception ex) { return "(URL fetch failed: " + ex.Message + ")"; }
        }

        public static string StripHtml(string html)
        {
            if (string.IsNullOrEmpty(html)) return "";
            string noScript = Regex.Replace(html, @"<(script|style|noscript|svg)[^>]*>.*?</\1>", " ", RegexOptions.Singleline | RegexOptions.IgnoreCase);
            string noTags = Regex.Replace(noScript, @"<[^>]+>", " ");
            return Regex.Replace(WebUtility.HtmlDecode(noTags), @"\s+", " ").Trim();
        }

        // Built-in Slash Command Tool Belt for Workbench
        public static string RunSlashTools(string userMsg, string rootDir, HardwareProfile hw, List<string> usedTags)
        {
            StringBuilder sb = new StringBuilder();
            if (userMsg.StartsWith("/calc "))
            {
                string expr = userMsg.Substring(6).Trim();
                try
                {
                    DataTable dt = new DataTable();
                    object val = dt.Compute(expr, "");
                    sb.AppendLine("[CALCULATOR]: " + expr + " = " + val);
                    usedTags.Add("CALC");
                }
                catch (Exception ex) { sb.AppendLine("[CALC ERROR]: " + ex.Message); }
            }
            else if (userMsg.StartsWith("/sysinfo"))
            {
                HardwareProfile cur = HardwareEngine.DetectAll();
                sb.AppendLine("[LIVE SYSTEM TELEMETRY]:");
                sb.AppendLine("  CPU : " + cur.CpuName + " (" + cur.CpuLoadPct + "% load, " + cur.CpuCores + " threads)");
                sb.AppendLine("  RAM : " + cur.RamUsedGb + " / " + cur.RamTotalGb + " GB");
                sb.AppendLine("  GPU : " + cur.GpuName + " (" + cur.VramUsedMb + " / " + cur.VramTotalMb + " MB VRAM, " + cur.GpuTempC + " C, Driver " + cur.GpuDriver + ")");
                sb.AppendLine("  OS  : " + cur.OsVersion + " | Board: " + cur.Motherboard);
                usedTags.Add("SYSINFO");
            }
            else if (userMsg.StartsWith("/tree"))
            {
                string dir = userMsg.Length > 5 ? userMsg.Substring(5).Trim() : rootDir;
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) dir = rootDir;
                sb.AppendLine("[DIRECTORY TREE: " + dir + "]");
                try
                {
                    string[] dirs = Directory.GetDirectories(dir);
                    string[] files = Directory.GetFiles(dir);
                    for (int i = 0; i < dirs.Length && i < 30; i++)
                    {
                        sb.AppendLine("  + " + Path.GetFileName(dirs[i]) + "\\");
                        try
                        {
                            string[] subf = Directory.GetFiles(dirs[i]);
                            for (int j = 0; j < subf.Length && j < 8; j++) sb.AppendLine("      - " + Path.GetFileName(subf[j]));
                        }
                        catch { }
                    }
                    for (int i = 0; i < files.Length && i < 40; i++) sb.AppendLine("  - " + Path.GetFileName(files[i]));
                }
                catch (Exception ex) { sb.AppendLine("[Tree Error]: " + ex.Message); }
                usedTags.Add("TREE");
            }
            else if (userMsg.StartsWith("/fetch "))
            {
                string u = userMsg.Substring(7).Trim();
                sb.AppendLine("[FETCHED PAGE " + u + "]:\n" + FetchUrl(u, 4500));
                usedTags.Add("FETCH");
            }
            else if (userMsg.StartsWith("/git "))
            {
                string args = userMsg.Substring(5).Trim();
                string o = HardwareEngine.RunProcessCapture("git", "-C \"" + rootDir + "\" " + args, 10000);
                sb.AppendLine("[GIT OUTPUT]:\n" + (o.Length > 3500 ? o.Substring(0, 3500) : o));
                usedTags.Add("GIT");
            }
            else if (userMsg.StartsWith("/scrape "))
            {
                string topic = userMsg.Substring(8).Trim();
                string web = WebSearch(topic, 5);
                if (!string.IsNullOrEmpty(web))
                {
                    AddKnowledge("QuickScrapes", "", Sanitize(topic), "TOPIC: " + topic + "\n" + web);
                    sb.AppendLine("[SCRAPED & SAVED TO knowledge\\QuickScrapes]:\n" + web);
                    usedTags.Add("SCRAPE");
                }
            }
            else if (userMsg.StartsWith("/clipset "))
            {
                string val = userMsg.Substring(9);
                HardwareEngine.RunProcessCapture("powershell.exe", "-NoProfile -Command \"Set-Clipboard -Value '" + val.Replace("'", "''") + "'\"", 4000);
                sb.AppendLine("[CLIPBOARD UPDATED]: Copied " + val.Length + " chars to Windows Clipboard.");
                usedTags.Add("CLIP");
            }
            else if (userMsg.StartsWith("/clip"))
            {
                string clip = HardwareEngine.RunProcessCapture("powershell.exe", "-NoProfile -Command \"Get-Clipboard -Raw\"", 4000);
                if (clip.Length > 4500) clip = clip.Substring(0, 4500) + "\n...(truncated)...";
                sb.AppendLine("[WINDOWS CLIPBOARD CONTENT]:\n" + clip);
                usedTags.Add("CLIP");
            }
            else if (userMsg.StartsWith("/wiki "))
            {
                string topic = userMsg.Substring(6).Trim();
                try
                {
                    using (WebClient wc = new WebClient())
                    {
                        wc.Encoding = Encoding.UTF8;
                        wc.Headers.Add("User-Agent", "ACTU/5.0");
                        string j = wc.DownloadString("https://en.wikipedia.org/w/api.php?action=query&generator=search&gsrsearch=" + Uri.EscapeDataString(topic) + "&gsrlimit=2&prop=extracts&explaintext=1&exchars=2400&format=json");
                        sb.AppendLine("[WIKIPEDIA INSTANT LOOKUP '" + topic + "']:\n" + (j.Length > 3200 ? j.Substring(0, 3200) : j));
                        usedTags.Add("WIKI");
                    }
                }
                catch (Exception ex) { sb.AppendLine("[WIKI ERR]: " + ex.Message); }
            }
            else if (userMsg.StartsWith("/bench"))
            {
                sb.AppendLine(LlamaEngine.BenchmarkActiveModel());
                usedTags.Add("BENCH");
            }
            else if (userMsg.StartsWith("/stats"))
            {
                int fc; long bytes = GetKnowledgeTotalBytes(out fc);
                bool hasFts = File.Exists(Path.Combine(KnowledgeDir, "knowledge_fts.db"));
                sb.AppendLine("[ACTU WORKSTATION STATS]:");
                sb.AppendLine("  Knowledge Folder : " + KnowledgeDir);
                sb.AppendLine("  Scraped Files    : " + fc + " (" + Math.Round(bytes / (1024.0 * 1024.0), 2) + " MB) | FTS5 Index: " + (hasFts ? "ACTIVE" : "NONE"));
                sb.AppendLine("  Saved training pairs: " + (ResearchEngine.SavedPairs < 0 ? "Counting..." : ResearchEngine.SavedPairs.ToString("N0")) + " | Drive Free: " + GetDriveFreeGb(KnowledgeDir) + " GB");
                sb.AppendLine("  Active Engine    : " + (LlamaEngine.IsServerOnline() ? ("ONLINE (" + LlamaEngine.ActiveModelAlias + ")") : "IDLE"));
                usedTags.Add("STATS");
            }
            else if (userMsg.StartsWith("/diff "))
            {
                string[] ps = userMsg.Substring(6).Trim().Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (ps.Length >= 2)
                {
                    string f1 = Path.IsPathRooted(ps[0]) ? ps[0] : Path.Combine(rootDir, ps[0]);
                    string f2 = Path.IsPathRooted(ps[1]) ? ps[1] : Path.Combine(rootDir, ps[1]);
                    if (File.Exists(f1) && File.Exists(f2))
                    {
                        string o = HardwareEngine.RunProcessCapture("fc.exe", "/N \"" + f1 + "\" \"" + f2 + "\"", 8000);
                        sb.AppendLine("[FILE DIFF]:\n" + (o.Length > 3500 ? o.Substring(0, 3500) : o));
                        usedTags.Add("DIFF");
                    }
                }
            }
            else if (userMsg.StartsWith("/summarize "))
            {
                string target = userMsg.Substring(11).Trim();
                if (target.StartsWith("http://") || target.StartsWith("https://"))
                    sb.AppendLine("[SOURCE TO SUMMARIZE (" + target + ")]:\n" + FetchUrl(target, 5500));
                else
                {
                    string cand = Path.IsPathRooted(target) ? target : Path.Combine(rootDir, target);
                    if (File.Exists(cand))
                    {
                        string t = File.ReadAllText(cand);
                        sb.AppendLine("[FILE TO SUMMARIZE (" + cand + ")]:\n" + (t.Length > 5500 ? t.Substring(0, 5500) : t));
                    }
                }
                usedTags.Add("SUMMARIZE");
            }
            return sb.ToString();
        }

        public static string BuildStorageContext(string userMsg, string rootDir, List<string> usedTags)
        {
            if (string.IsNullOrEmpty(rootDir) || !Directory.Exists(rootDir)) return "";
            StringBuilder ctx = new StringBuilder();

            if (userMsg.StartsWith("/write "))
            {
                string rest = userMsg.Substring(7).Trim();
                int sp = rest.IndexOf(' ');
                if (sp > 0)
                {
                    string fname = rest.Substring(0, sp).Trim();
                    string fcontent = rest.Substring(sp + 1);
                    string target = Path.IsPathRooted(fname) ? fname : Path.Combine(rootDir, fname);
                    try
                    {
                        File.WriteAllText(target, fcontent, Encoding.UTF8);
                        ctx.AppendLine("[FILE WRITTEN]: " + target + " (" + fcontent.Length + " chars)");
                        usedTags.Add("WRITE");
                    }
                    catch (Exception ex) { ctx.AppendLine("[Write Error]: " + ex.Message); }
                }
            }

            if (userMsg.StartsWith("/search "))
            {
                string kw = userMsg.Substring(8).Trim().ToLowerInvariant();
                ctx.AppendLine(SearchDisk(rootDir, kw));
                usedTags.Add("DISK-SEARCH");
            }

            string low = userMsg.ToLowerInvariant();
            if (low.Contains("list files") || low.Contains("what files") || low.Contains("folder") || low.Contains("directory") || low.Contains("storage"))
            {
                try
                {
                    string[] dirs = Directory.GetDirectories(rootDir);
                    string[] files = Directory.GetFiles(rootDir);
                    ctx.AppendLine("[LOCAL STORAGE: " + rootDir + "]");
                    int c = 0;
                    for (int i = 0; i < dirs.Length && c < 40; i++, c++) ctx.AppendLine("  [DIR]  " + Path.GetFileName(dirs[i]));
                    for (int i = 0; i < files.Length && c < 80; i++, c++) ctx.AppendLine("  [FILE] " + Path.GetFileName(files[i]));
                    usedTags.Add("STORAGE");
                }
                catch (Exception ex) { ctx.AppendLine("[Storage Error]: " + ex.Message); }
            }

            MatchCollection fm = Regex.Matches(userMsg, @"[\w\-\.\\/:]+\.(?:txt|py|cs|md|json|csv|log|js|ts|html|css|bat|ps1|ini|xml|yaml|yml|cpp|h)");
            foreach (Match m in fm)
            {
                string cand = Path.IsPathRooted(m.Value) ? m.Value : Path.Combine(rootDir, m.Value);
                if (File.Exists(cand))
                {
                    try
                    {
                        string txt = File.ReadAllText(cand);
                        if (txt.Length > 4500) txt = txt.Substring(0, 4500) + "\n...(truncated)...";
                        ctx.AppendLine("[FILE CONTENT: " + cand + "]:\n" + txt);
                        usedTags.Add("READ:" + Path.GetFileName(cand));
                    }
                    catch { }
                }
            }
            return ctx.ToString();
        }

        private static string SearchDisk(string root, string keyword)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("[DISK SEARCH '" + keyword + "' IN " + root + "]:");
            int hits = 0;
            try
            {
                string[] files = Directory.GetFiles(root, "*.*", SearchOption.TopDirectoryOnly);
                for (int i = 0; i < files.Length && hits < 15; i++)
                {
                    string ext = Path.GetExtension(files[i]).ToLowerInvariant();
                    if (ext == ".txt" || ext == ".md" || ext == ".py" || ext == ".cs" || ext == ".js" || ext == ".json" || ext == ".log" || ext == ".csv")
                    {
                        string txt = File.ReadAllText(files[i]);
                        int idx = txt.ToLowerInvariant().IndexOf(keyword);
                        if (idx >= 0)
                        {
                            int s = Math.Max(0, idx - 60);
                            int len = Math.Min(200, txt.Length - s);
                            sb.AppendLine("- " + Path.GetFileName(files[i]) + ": " + txt.Substring(s, len).Replace("\r", " ").Replace("\n", " "));
                            hits++;
                        }
                    }
                }
            }
            catch { }
            if (hits == 0) sb.AppendLine("No matches found.");
            return sb.ToString();
        }

        public static List<string[]> ListKnowledge()
        {
            InitDirs();
            List<string[]> list = new List<string[]>();
            string[] dirs = Directory.GetDirectories(KnowledgeDir);
            for (int i = 0; i < dirs.Length; i++)
            {
                string[] files = Directory.GetFiles(dirs[i], "*.*", SearchOption.AllDirectories);
                long sz = 0;
                for (int j = 0; j < files.Length; j++) sz += new FileInfo(files[j]).Length;
                list.Add(new string[] { Path.GetFileName(dirs[i]), files.Length.ToString(), Math.Round(sz / 1024.0, 1).ToString() + " KB" });
            }
            return list;
        }

        public static long GetKnowledgeTotalBytes(out int fileCount)
        {
            InitDirs();
            fileCount = 0;
            long total = 0;
            try
            {
                string[] files = Directory.GetFiles(KnowledgeDir, "*.*", SearchOption.AllDirectories);
                fileCount = files.Length;
                for (int i = 0; i < files.Length; i++) total += new FileInfo(files[i]).Length;
            }
            catch { }
            return total;
        }

        public static double GetDriveFreeGb(string path)
        {
            try
            {
                DriveInfo di = new DriveInfo(Path.GetPathRoot(path));
                return Math.Round(di.AvailableFreeSpace / (1024.0 * 1024.0 * 1024.0), 1);
            }
            catch { return 0; }
        }

        public static int AddKnowledge(string colName, string srcPath, string noteTitle, string rawNote)
        {
            InitDirs();
            string colDir = Path.Combine(KnowledgeDir, Sanitize(colName));
            Directory.CreateDirectory(colDir);
            int added = 0;
            if (!string.IsNullOrEmpty(rawNote))
            {
                string nt = Sanitize(string.IsNullOrEmpty(noteTitle) ? "note_" + DateTime.Now.ToString("HHmmss") : noteTitle);
                File.WriteAllText(Path.Combine(colDir, nt + ".txt"), rawNote, Encoding.UTF8);
                added++;
            }
            if (!string.IsNullOrEmpty(srcPath))
            {
                if (File.Exists(srcPath))
                {
                    File.Copy(srcPath, Path.Combine(colDir, Path.GetFileName(srcPath)), true);
                    added++;
                }
                else if (Directory.Exists(srcPath))
                {
                    string[] files = Directory.GetFiles(srcPath, "*.*", SearchOption.AllDirectories);
                    for (int i = 0; i < files.Length && added < 200; i++)
                    {
                        string ext = Path.GetExtension(files[i]).ToLowerInvariant();
                        if (ext == ".txt" || ext == ".md" || ext == ".py" || ext == ".cs" || ext == ".js" || ext == ".json" || ext == ".csv" || ext == ".log" || ext == ".html")
                        {
                            File.Copy(files[i], Path.Combine(colDir, Path.GetFileName(files[i])), true);
                            added++;
                        }
                    }
                }
            }
            return added;
        }

        public static bool IsIndexedCollection(string collection)
        {
            return collection == "Scraped" || collection == "(All FTS5)";
        }

        public static string QueryIndexedKnowledge(string query, int maxChars, bool includeVerified = true, string publicPack = null)
        {
            string db = includeVerified ? Path.Combine(KnowledgeDir, "knowledge_fts.db") : "";
            string script = Path.Combine(ForgeEngine.TrainerDir, "fts_query.py");
            string args = "";
            if (publicPack != null)
            {
                string[] packs = publicPack == "all" ? new[] { "", "wikipedia", "code-bulk", "image-guides" } : new[] { publicPack };
                foreach (string pack in packs)
                {
                    string path = ResearchEngine.PublicPackPath(pack);
                    if (File.Exists(path)) args += " --public-pack " + MainWindow.QuoteProcessArgument(path);
                }
            }
            if ((!File.Exists(db) && args.Length == 0) || !File.Exists(script)) return "";
            string py = ResearchEngine.FindAnyPythonExe();
            if (string.IsNullOrEmpty(py)) return "";
            string result = HardwareEngine.RunProcessCapture(py, "-X utf8 " + MainWindow.QuoteProcessArgument(script) +
                (File.Exists(db) ? " --db " + MainWindow.QuoteProcessArgument(db) : "") +
                args + " --query=" + MainWindow.QuoteProcessArgument(query) + " --limit 4", 20000, Encoding.UTF8).Trim();
            if (!result.StartsWith("[1]", StringComparison.Ordinal)) return "";
            return result.Length > maxChars ? result.Substring(0, maxChars) : result;
        }

        public static string QueryKnowledge(string colName, string query, int maxChars)
        {
            if (string.IsNullOrEmpty(colName) || IsIndexedCollection(colName))
                return QueryIndexedKnowledge(query, maxChars);

            string colDir = string.IsNullOrEmpty(colName) ? KnowledgeDir : Path.Combine(KnowledgeDir, Sanitize(colName));
            if (!Directory.Exists(colDir)) return "";
            string[] terms = Regex.Split(query.ToLowerInvariant(), @"[^a-z0-9_]+");
            List<string> goodTerms = new List<string>();
            for (int i = 0; i < terms.Length; i++) if (terms[i].Length >= 3) goodTerms.Add(terms[i]);

            List<KeyValuePair<int, string>> scored = new List<KeyValuePair<int, string>>();
            string[] files = Directory.GetFiles(colDir, "*.*", SearchOption.AllDirectories);
            for (int i = 0; i < files.Length && i < 400; i++)
            {
                string ext = Path.GetExtension(files[i]).ToLowerInvariant();
                if (ext != ".txt" && ext != ".md" && ext != ".json" && ext != ".jsonl" && ext != ".py" && ext != ".cs" && ext != ".csv") continue;
                try
                {
                    string txt = File.ReadAllText(files[i]);
                    string fn = Path.GetFileName(files[i]);
                    for (int pos = 0; pos < txt.Length && pos < 12000; pos += 600)
                    {
                        int len = Math.Min(750, txt.Length - pos);
                        string ch = txt.Substring(pos, len);
                        string lo = ch.ToLowerInvariant();
                        int sc = 0;
                        for (int t = 0; t < goodTerms.Count; t++) if (lo.Contains(goodTerms[t])) sc += 2;
                        if (sc > 0 || goodTerms.Count == 0) scored.Add(new KeyValuePair<int, string>(sc, "[" + fn + "]: " + ch.Trim()));
                    }
                }
                catch { }
            }
            scored.Sort(delegate(KeyValuePair<int, string> a, KeyValuePair<int, string> b) { return b.Key.CompareTo(a.Key); });
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < scored.Count && i < 6 && sb.Length < maxChars; i++)
            {
                sb.AppendLine(scored[i].Value);
                sb.AppendLine("---");
            }
            return sb.ToString();
        }

        public static List<string> LoadMemories(string aiName)
        {
            InitDirs();
            string path = Path.Combine(MemoryDir, Sanitize(aiName) + ".txt");
            List<string> items = new List<string>();
            if (File.Exists(path))
            {
                string[] ls = File.ReadAllLines(path, Encoding.UTF8);
                for (int i = 0; i < ls.Length; i++) if (!string.IsNullOrEmpty(ls[i].Trim())) items.Add(ls[i].Trim());
            }
            return items;
        }

        public static void SaveMemories(string aiName, List<string> memories)
        {
            InitDirs();
            string path = Path.Combine(MemoryDir, Sanitize(aiName) + ".txt");
            File.WriteAllLines(path, memories.ToArray(), Encoding.UTF8);
        }

        public static void AutoRememberIfRequested(string aiName, string userMsg)
        {
            string low = userMsg.ToLowerInvariant();
            if (low.StartsWith("remember ") || low.Contains("my name is ") || low.Contains("remember that "))
            {
                List<string> mems = LoadMemories(aiName);
                string entry = "[" + DateTime.Now.ToString("yyyy-MM-dd") + "] " + userMsg.Trim();
                if (!mems.Contains(entry))
                {
                    mems.Add(entry);
                    if (mems.Count > 50) mems.RemoveAt(0);
                    SaveMemories(aiName, mems);
                }
            }
        }
    }
}
