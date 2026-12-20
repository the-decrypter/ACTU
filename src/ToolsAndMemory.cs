using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace ACTU
{
    public static class ToolsAndMemory
    {
        public static string KnowledgeDir = Path.Combine(LlamaEngine.AppDataDir, "Knowledge");
        public static string ChatsDir     = Path.Combine(LlamaEngine.AppDataDir, "Chats");
        public static string MemoryDir    = Path.Combine(LlamaEngine.AppDataDir, "Memories");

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

        // -------------------------------------------------------------
        // LIVE INTERNET ACCESS (100% Free, Zero API Key)
        // -------------------------------------------------------------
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
            catch (Exception ex) { sb.AppendLine("(Web search note: " + ex.Message + ")"); }
            return sb.ToString();
        }

        public static string FetchUrl(string url, int maxChars)
        {
            try
            {
                using (WebClient wc = new WebClient())
                {
                    wc.Encoding = Encoding.UTF8;
                    wc.Headers.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64)");
                    string txt = StripHtml(wc.DownloadString(url));
                    return txt.Length > maxChars ? txt.Substring(0, maxChars) : txt;
                }
            }
            catch (Exception ex) { return "(URL fetch failed: " + ex.Message + ")"; }
        }

        public static string StripHtml(string html)
        {
            if (string.IsNullOrEmpty(html)) return "";
            string noScript = Regex.Replace(html, @"<(script|style)[^>]*>.*?</\1>", " ", RegexOptions.Singleline | RegexOptions.IgnoreCase);
            string noTags = Regex.Replace(noScript, @"<[^>]+>", " ");
            return Regex.Replace(WebUtility.HtmlDecode(noTags), @"\s+", " ").Trim();
        }

        // -------------------------------------------------------------
        // LOCAL STORAGE ACCESS (LIST / READ / WRITE / SEARCH)
        // -------------------------------------------------------------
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

        // -------------------------------------------------------------
        // OFFLINE KNOWLEDGE RAG COLLECTIONS
        // -------------------------------------------------------------
        public static List<string[]> ListKnowledge()
        {
            InitDirs();
            List<string[]> list = new List<string[]>();
            string[] dirs = Directory.GetDirectories(KnowledgeDir);
            for (int i = 0; i < dirs.Length; i++)
            {
                string[] files = Directory.GetFiles(dirs[i], "*.*");
                long sz = 0;
                for (int j = 0; j < files.Length; j++) sz += new FileInfo(files[j]).Length;
                list.Add(new string[] { Path.GetFileName(dirs[i]), files.Length.ToString(), Math.Round(sz / 1024.0, 1).ToString() + " KB" });
            }
            return list;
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
                    for (int i = 0; i < files.Length && added < 100; i++)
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

        public static string QueryKnowledge(string colName, string query, int maxChars)
        {
            string colDir = Path.Combine(KnowledgeDir, Sanitize(colName));
            if (!Directory.Exists(colDir)) return "";
            string[] terms = Regex.Split(query.ToLowerInvariant(), @"[^a-z0-9_]+");
            List<string> goodTerms = new List<string>();
            for (int i = 0; i < terms.Length; i++) if (terms[i].Length >= 3) goodTerms.Add(terms[i]);

            List<KeyValuePair<int, string>> scored = new List<KeyValuePair<int, string>>();
            string[] files = Directory.GetFiles(colDir, "*.*");
            for (int i = 0; i < files.Length; i++)
            {
                try
                {
                    string txt = File.ReadAllText(files[i]);
                    string fn = Path.GetFileName(files[i]);
                    for (int pos = 0; pos < txt.Length; pos += 600)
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
            for (int i = 0; i < scored.Count && i < 5 && sb.Length < maxChars; i++)
            {
                sb.AppendLine(scored[i].Value);
                sb.AppendLine("---");
            }
            return sb.ToString();
        }

        // -------------------------------------------------------------
        // AUTONOMOUS LONG-TERM MEMORY PER CHILD AI
        // -------------------------------------------------------------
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
                    if (mems.Count > 40) mems.RemoveAt(0);
                    SaveMemories(aiName, mems);
                }
            }
        }
    }
}
