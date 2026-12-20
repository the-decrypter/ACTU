using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace ACTU
{
    public class ResearchFactItem
    {
        public string Id = "";
        public string Timestamp = "";
        public string Topic = "";
        public string SourceType = "WEB"; // WEB, WIKI, STACKOVERFLOW, GITHUB, ARXIV, HACKERNEWS, REDDIT, DEVTO, WIKIBOOKS, CROSSREF
        public string Title = "";
        public string Url = "";
        public string Snippet = "";
        public string SavedFilePath = "";
        public int ByteSize = 0;
        public string Status = "HARVESTED"; // HARVESTED, VERIFYING, DEEP-DIVING, VERIFIED, REJECTED
        public int AccuracyScore = 0;
        public string VerifyReason = "";
        public bool DidDeepDive = false;
        public string DeepDiveQuery = "";
        public string DeepDiveEvidence = "";
        public string DistilledQuestion = "";
        public string DistilledAnswer = "";
    }

    public static class ResearchEngine
    {
        // Stores ALL scraped knowledge right inside <ACTU App Dir>\knowledge\ !
        public static string ResearchDir { get { return ToolsAndMemory.KnowledgeDir; } }
        public static string ScrapedDocsDir { get { return Path.Combine(ToolsAndMemory.KnowledgeDir, "Scraped"); } }
        public static string VerifiedDatasetPath { get { return Path.Combine(ToolsAndMemory.KnowledgeDir, "verified_dataset.jsonl"); } }
        public static string FeedCachePath { get { return Path.Combine(ToolsAndMemory.KnowledgeDir, "live_feed.json"); } }

        private static readonly object SyncLock = new object();
        private static List<ResearchFactItem> LiveFeed = new List<ResearchFactItem>();
        private static Queue<string> QueryQueue = new Queue<string>();
        private static HashSet<string> SeenUrls = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static HashSet<string> SeenQueries = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public static volatile bool IsRunning = false;
        public static volatile bool IsPaused = false;
        private static volatile bool StopRequested = false;
        public static string CurrentActivity = "Idle. Choose a broad topic (e.g. coding, hardware, cybersecurity), set how many minutes to scrape, and click START.";
        public static string ActiveDomain = "";
        public static int MinAccuracyThreshold = 75;

        // Time-Budget & Capacity Tracking ("how much it scraped so far, what it has, and how much more it can")
        public static int ScrapeMinutesBudget = 15;
        public static int MaxStorageCapMb = 500;
        public static int ElapsedSeconds = 0;
        public static int RemainingSeconds = 0;
        public static long TotalScrapedBytes = 0;
        public static int TotalSavedFiles = 0;
        public static double DriveFreeGb = 0;

        public static int StatHarvested = 0;
        public static int StatVerified = 0;
        public static int StatDeepDives = 0;
        public static int StatRejected = 0;

        public static void InitDirs()
        {
            ToolsAndMemory.InitDirs();
            Directory.CreateDirectory(ScrapedDocsDir);
            LoadFeedFromDisk();
            RefreshStorageMetrics();
        }

        public static void RefreshStorageMetrics()
        {
            int fCount;
            TotalScrapedBytes = ToolsAndMemory.GetKnowledgeTotalBytes(out fCount);
            TotalSavedFiles = fCount;
            DriveFreeGb = ToolsAndMemory.GetDriveFreeGb(ResearchDir);
        }

        private static void LoadFeedFromDisk()
        {
            try
            {
                if (!File.Exists(FeedCachePath)) return;
                JavaScriptSerializer ser = new JavaScriptSerializer();
                ser.MaxJsonLength = 30 * 1024 * 1024;
                List<ResearchFactItem> items = ser.Deserialize<List<ResearchFactItem>>(File.ReadAllText(FeedCachePath, Encoding.UTF8));
                if (items != null)
                {
                    lock (SyncLock)
                    {
                        LiveFeed = items;
                        RecalcStatsLocked();
                    }
                }
            }
            catch { }
        }

        private static void SaveFeedToDisk()
        {
            try
            {
                Directory.CreateDirectory(ResearchDir);
                JavaScriptSerializer ser = new JavaScriptSerializer();
                ser.MaxJsonLength = 30 * 1024 * 1024;
                List<ResearchFactItem> snap;
                lock (SyncLock) { snap = new List<ResearchFactItem>(LiveFeed); }
                File.WriteAllText(FeedCachePath, ser.Serialize(snap), Encoding.UTF8);
                RebuildVerifiedDataset(snap);
                RefreshStorageMetrics();
            }
            catch { }
        }

        private static void SaveScrapedArticleFile(ResearchFactItem item, string domain)
        {
            try
            {
                string domDir = Path.Combine(ScrapedDocsDir, ToolsAndMemory.Sanitize(domain));
                Directory.CreateDirectory(domDir);
                string cleanTitle = ToolsAndMemory.Sanitize(item.Title);
                if (cleanTitle.Length > 48) cleanTitle = cleanTitle.Substring(0, 48);
                string fname = item.SourceType + "_" + cleanTitle + "_" + item.Id + ".txt";
                string fullPath = Path.Combine(domDir, fname);

                StringBuilder doc = new StringBuilder();
                doc.AppendLine("TITLE   : " + item.Title);
                doc.AppendLine("SOURCE  : " + item.SourceType);
                doc.AppendLine("TOPIC   : " + item.Topic);
                doc.AppendLine("URL     : " + item.Url);
                doc.AppendLine("STATUS  : " + item.Status + " (" + item.AccuracyScore + "%)");
                doc.AppendLine("VERIFIER: " + item.VerifyReason);
                doc.AppendLine("======================================================================");
                doc.AppendLine(item.Snippet);
                if (item.DidDeepDive && !string.IsNullOrEmpty(item.DeepDiveEvidence))
                {
                    doc.AppendLine("\r\n=== AUTO DEEP-DIVE EVIDENCE (" + item.DeepDiveQuery + ") ===");
                    doc.AppendLine(item.DeepDiveEvidence);
                }
                if (!string.IsNullOrEmpty(item.DistilledQuestion))
                {
                    doc.AppendLine("\r\n=== DISTILLED TRAINING PAIR ===");
                    doc.AppendLine("Q: " + item.DistilledQuestion);
                    doc.AppendLine("A: " + item.DistilledAnswer);
                }

                byte[] bytes = Encoding.UTF8.GetBytes(doc.ToString());
                File.WriteAllBytes(fullPath, bytes);
                item.SavedFilePath = fullPath;
                item.ByteSize = bytes.Length;
            }
            catch { }
        }

        private static void RebuildVerifiedDataset(List<ResearchFactItem> snap)
        {
            JavaScriptSerializer ser = new JavaScriptSerializer();
            StringBuilder jsonl = new StringBuilder();
            for (int i = 0; i < snap.Count; i++)
            {
                ResearchFactItem it = snap[i];
                if (it.Status == "VERIFIED" && !string.IsNullOrEmpty(it.DistilledQuestion) && !string.IsNullOrEmpty(it.DistilledAnswer))
                {
                    Dictionary<string, object> row = new Dictionary<string, object>
                    {
                        { "instruction", it.DistilledQuestion },
                        { "output", it.DistilledAnswer },
                        { "source", it.SourceType + " | " + it.Url },
                        { "accuracy", it.AccuracyScore }
                    };
                    jsonl.AppendLine(ser.Serialize(row));
                }
            }
            File.WriteAllText(VerifiedDatasetPath, jsonl.ToString(), Encoding.UTF8);
        }

        private static void RecalcStatsLocked()
        {
            StatHarvested = LiveFeed.Count;
            StatVerified = 0; StatDeepDives = 0; StatRejected = 0;
            for (int i = 0; i < LiveFeed.Count; i++)
            {
                if (LiveFeed[i].Status == "VERIFIED") StatVerified++;
                else if (LiveFeed[i].Status == "REJECTED") StatRejected++;
                if (LiveFeed[i].DidDeepDive) StatDeepDives++;
                if (!string.IsNullOrEmpty(LiveFeed[i].Url)) SeenUrls.Add(LiveFeed[i].Url);
            }
        }

        public static Dictionary<string, object> GetSnapshot()
        {
            RefreshStorageMetrics();
            double usedMb = Math.Round(TotalScrapedBytes / (1024.0 * 1024.0), 2);
            double capMb = Math.Max(10, MaxStorageCapMb);
            double remMb = Math.Max(0, Math.Round(capMb - usedMb, 2));
            double capPct = Math.Min(100.0, (usedMb / capMb) * 100.0);
            int totalBudgetSec = Math.Max(60, ScrapeMinutesBudget * 60);
            double timePct = IsRunning ? Math.Min(100.0, (ElapsedSeconds / (double)totalBudgetSec) * 100.0) : 0;

            lock (SyncLock)
            {
                List<ResearchFactItem> latest = new List<ResearchFactItem>();
                for (int i = LiveFeed.Count - 1; i >= 0 && latest.Count < 120; i--) latest.Add(LiveFeed[i]);
                return new Dictionary<string, object>
                {
                    { "running", IsRunning },
                    { "paused", IsPaused },
                    { "activity", CurrentActivity },
                    { "domain", ActiveDomain },
                    { "knowledge_dir", ResearchDir },
                    { "queue_count", QueryQueue.Count },
                    { "harvested", StatHarvested },
                    { "verified", StatVerified },
                    { "deep_dives", StatDeepDives },
                    { "rejected", StatRejected },
                    { "saved_files", TotalSavedFiles },
                    { "used_mb", usedMb },
                    { "cap_mb", capMb },
                    { "rem_mb", remMb },
                    { "cap_pct", capPct },
                    { "drive_free_gb", DriveFreeGb },
                    { "elapsed_sec", ElapsedSeconds },
                    { "rem_sec", RemainingSeconds },
                    { "time_pct", timePct },
                    { "items", latest }
                };
            }
        }

        public static void InjectTopic(string topic)
        {
            if (string.IsNullOrEmpty(topic)) return;
            string q = topic.Trim();
            if (q.Length < 2) return;
            lock (SyncLock)
            {
                if (!SeenQueries.Contains(q)) { SeenQueries.Add(q); QueryQueue.Enqueue(q); }
            }
            CurrentActivity = "Queued custom research angle: '" + q + "'";
        }

        public static string ExportMarkdownReport()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("# ACTU Verified Knowledge Report");
            sb.AppendLine("Generated: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + " | Domain: " + ActiveDomain);
            sb.AppendLine("Folder: " + ResearchDir + " | Files: " + TotalSavedFiles + " | Size: " + Math.Round(TotalScrapedBytes / (1024.0 * 1024.0), 2) + " MB");
            sb.AppendLine("Harvested: " + StatHarvested + " | Verified: " + StatVerified + " | Deep-Dives: " + StatDeepDives + " | Rejected: " + StatRejected);
            sb.AppendLine("");
            List<ResearchFactItem> snap;
            lock (SyncLock) { snap = new List<ResearchFactItem>(LiveFeed); }
            for (int i = 0; i < snap.Count; i++)
            {
                ResearchFactItem it = snap[i];
                if (it.Status != "VERIFIED") continue;
                sb.AppendLine("## [" + it.SourceType + " " + it.AccuracyScore + "%] " + it.Title);
                sb.AppendLine("- **URL:** " + it.Url);
                sb.AppendLine("- **File:** " + it.SavedFilePath);
                if (!string.IsNullOrEmpty(it.DistilledQuestion))
                {
                    sb.AppendLine("- **Q:** " + it.DistilledQuestion);
                    sb.AppendLine("- **A:** " + it.DistilledAnswer);
                }
                sb.AppendLine("");
            }
            return sb.ToString();
        }

        public static void ClearAll()
        {
            Stop();
            lock (SyncLock)
            {
                LiveFeed.Clear(); QueryQueue.Clear(); SeenUrls.Clear(); SeenQueries.Clear();
                RecalcStatsLocked();
            }
            try { if (Directory.Exists(ScrapedDocsDir)) Directory.Delete(ScrapedDocsDir, true); Directory.CreateDirectory(ScrapedDocsDir); } catch { }
            SaveFeedToDisk();
            CurrentActivity = "Knowledge folder cleared.";
        }

        public static void Stop() { StopRequested = true; IsPaused = false; }
        public static void SetPaused(bool p) { IsPaused = p; CurrentActivity = p ? "Paused by user." : "Resuming autonomous scraping..."; }

        public static bool OverrideItemStatus(string id, string newStatus)
        {
            bool changed = false;
            lock (SyncLock)
            {
                for (int i = 0; i < LiveFeed.Count; i++)
                {
                    if (LiveFeed[i].Id == id)
                    {
                        LiveFeed[i].Status = newStatus;
                        if (newStatus == "VERIFIED" && LiveFeed[i].AccuracyScore < MinAccuracyThreshold) LiveFeed[i].AccuracyScore = 95;
                        if (newStatus == "VERIFIED" && string.IsNullOrEmpty(LiveFeed[i].DistilledQuestion))
                        {
                            LiveFeed[i].DistilledQuestion = "Explain: " + LiveFeed[i].Title;
                            LiveFeed[i].DistilledAnswer = LiveFeed[i].Snippet.Length > 1000 ? LiveFeed[i].Snippet.Substring(0, 1000) : LiveFeed[i].Snippet;
                        }
                        SaveScrapedArticleFile(LiveFeed[i], ActiveDomain);
                        RecalcStatsLocked();
                        changed = true;
                        break;
                    }
                }
            }
            if (changed) SaveFeedToDisk();
            return changed;
        }

        public static void StartTimedScrape(
            string broadDomain,
            int durationMinutes,
            int maxStorageMb,
            bool useWeb, bool useWiki, bool useSO, bool useGH, bool useArxiv, bool useHN,
            bool useReddit, bool useDevTo, bool useWikibooks, bool useCrossref,
            string teacherFile, string teacherUrl, int gpuLayers)
        {
            if (IsRunning) return;
            InitDirs();

            IsRunning = true;
            IsPaused = false;
            StopRequested = false;
            ActiveDomain = string.IsNullOrEmpty(broadDomain.Trim()) ? "coding and computer science" : broadDomain.Trim();
            ScrapeMinutesBudget = Math.Max(1, durationMinutes);
            MaxStorageCapMb = Math.Max(20, maxStorageMb);
            ElapsedSeconds = 0;
            RemainingSeconds = ScrapeMinutesBudget * 60;

            Thread worker = new Thread(new ThreadStart(delegate()
            {
                try
                {
                    RunTimedScrapeLoop(ActiveDomain, ScrapeMinutesBudget * 60, (long)MaxStorageCapMb * 1024L * 1024L,
                        useWeb, useWiki, useSO, useGH, useArxiv, useHN, useReddit, useDevTo, useWikibooks, useCrossref,
                        teacherFile, teacherUrl, gpuLayers);
                }
                catch (Exception ex) { CurrentActivity = "[ERROR] Scrape stopped: " + ex.Message; }
                finally
                {
                    IsRunning = false; IsPaused = false; RemainingSeconds = 0;
                    SaveFeedToDisk();
                }
            }));
            worker.IsBackground = true;
            worker.Start();
        }

        private static void RunTimedScrapeLoop(
            string domain, int budgetSec, long capBytes,
            bool useWeb, bool useWiki, bool useSO, bool useGH, bool useArxiv, bool useHN,
            bool useReddit, bool useDevTo, bool useWikibooks, bool useCrossref,
            string teacherFile, string teacherUrl, int gpuLayers)
        {
            Stopwatch sw = Stopwatch.StartNew();
            CurrentActivity = "Preparing local Teacher AI (" + teacherFile + ") for real-time fact verification...";
            bool teacherReady = false;
            try
            {
                string tPath = Path.Combine(LlamaEngine.GgufDir, teacherFile);
                if (!File.Exists(tPath) && !string.IsNullOrEmpty(teacherUrl))
                {
                    CurrentActivity = "Downloading free Teacher AI (" + teacherFile + ")...";
                    LlamaEngine.DownloadGgufFile(teacherUrl, teacherFile, delegate(int pct, string msg) { CurrentActivity = msg; });
                }
                if (File.Exists(tPath))
                    teacherReady = LlamaEngine.StartModel(tPath, "", 4096, gpuLayers, delegate(string m) { CurrentActivity = m; });
            }
            catch { teacherReady = false; }

            // Expand broad domain into 14 diverse starting subtopics!
            CurrentActivity = "Expanding '" + domain + "' into autonomous multi-source scrape angles...";
            EnqueueQueries(ExpandDomainIntoQueries(domain, teacherReady));

            int cycle = 0;
            while (!StopRequested)
            {
                while (IsPaused && !StopRequested) { sw.Stop(); Thread.Sleep(300); }
                if (!sw.IsRunning && !StopRequested) sw.Start();
                if (StopRequested) break;

                ElapsedSeconds = (int)sw.Elapsed.TotalSeconds;
                RemainingSeconds = Math.Max(0, budgetSec - ElapsedSeconds);
                if (ElapsedSeconds >= budgetSec)
                {
                    CurrentActivity = "Time budget reached (" + ScrapeMinutesBudget + "m)! Scraped " + TotalSavedFiles + " files (" + StatVerified + " verified) into knowledge\\.";
                    break;
                }

                RefreshStorageMetrics();
                if (TotalScrapedBytes >= capBytes)
                {
                    CurrentActivity = "Storage cap reached (" + MaxStorageCapMb + " MB)! Raise cap to scrape more.";
                    break;
                }

                string currentQuery = "";
                lock (SyncLock) { if (QueryQueue.Count > 0) currentQuery = QueryQueue.Dequeue(); }

                if (string.IsNullOrEmpty(currentQuery))
                {
                    cycle++;
                    CurrentActivity = "Auto-discovering deeper subtopics (wave #" + cycle + ") inside '" + domain + "'...";
                    EnqueueQueries(ExpandDomainIntoQueries(domain + " deep internals edge cases wave " + cycle, teacherReady));
                    lock (SyncLock) { if (QueryQueue.Count > 0) currentQuery = QueryQueue.Dequeue(); }
                    if (string.IsNullOrEmpty(currentQuery)) break;
                }

                CurrentActivity = "Scraping 10-source web for: '" + currentQuery + "' (" + Theme.FormatSeconds(RemainingSeconds) + " left)...";
                List<ResearchFactItem> batch = HarvestTenSources(currentQuery, useWeb, useWiki, useSO, useGH, useArxiv, useHN, useReddit, useDevTo, useWikibooks, useCrossref);

                for (int i = 0; i < batch.Count && !StopRequested; i++)
                {
                    while (IsPaused && !StopRequested) { sw.Stop(); Thread.Sleep(300); }
                    if (!sw.IsRunning && !StopRequested) sw.Start();
                    ElapsedSeconds = (int)sw.Elapsed.TotalSeconds;
                    RemainingSeconds = Math.Max(0, budgetSec - ElapsedSeconds);
                    if (StopRequested || ElapsedSeconds >= budgetSec) break;

                    ResearchFactItem item = batch[i];
                    lock (SyncLock)
                    {
                        if (SeenUrls.Contains(item.Url)) continue;
                        SeenUrls.Add(item.Url);
                        LiveFeed.Add(item);
                        RecalcStatsLocked();
                    }

                    // Verify accuracy + auto deep-dive if uncertain!
                    VerifyAndDeepDiveItem(item, domain, teacherReady, useWiki, useSO, useWeb);

                    // Save verified knowledge straight into <AppDir>\knowledge\Scraped\<Domain>\
                    if (item.Status == "VERIFIED") SaveScrapedArticleFile(item, domain);

                    lock (SyncLock) { RecalcStatsLocked(); }
                    SaveFeedToDisk();
                    if (TotalScrapedBytes >= capBytes) break;
                }
            }
            sw.Stop();
            ElapsedSeconds = (int)sw.Elapsed.TotalSeconds;
            RemainingSeconds = 0;
        }

        private static void EnqueueQueries(List<string> queries)
        {
            lock (SyncLock)
            {
                for (int i = 0; i < queries.Count; i++)
                {
                    string q = queries[i].Trim();
                    if (!string.IsNullOrEmpty(q) && !SeenQueries.Contains(q))
                    {
                        SeenQueries.Add(q);
                        QueryQueue.Enqueue(q);
                    }
                }
            }
        }

        private static List<string> ExpandDomainIntoQueries(string domain, bool teacherReady)
        {
            List<string> list = new List<string>();
            if (teacherReady)
            {
                try
                {
                    string prompt =
                        "The user wants to scrape a massive, deep knowledge base for training an AI on: '" + domain + "'.\n" +
                        "Generate 12 distinct, specific search queries covering architecture, core theory, code/implementation patterns, performance optimization, debugging, edge cases, and real-world case studies.\n" +
                        "Output ONLY 12 lines, one query per line, no numbering.";
                    Dictionary<string, object> r = LlamaEngine.ChatCompletion(
                        new List<Dictionary<string, string>> { new Dictionary<string, string> { { "role", "user" }, { "content", prompt } } },
                        0.8, 0.9, 40, 0.05, 1.1, 320, -1);
                    string txt = r.ContainsKey("reply") ? r["reply"].ToString() : "";
                    string[] lines = txt.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                    for (int i = 0; i < lines.Length; i++)
                    {
                        string q = Regex.Replace(lines[i].Trim(), @"^[\d\.\-\*\)\s]+", "").Trim('"', '\'', ' ');
                        if (q.Length >= 4 && q.Length <= 110) list.Add(q);
                    }
                }
                catch { }
            }
            if (list.Count < 4)
            {
                string[] parts = domain.Split(',');
                for (int i = 0; i < parts.Length; i++)
                {
                    string d = parts[i].Trim();
                    if (string.IsNullOrEmpty(d)) continue;
                    list.Add(d + " architecture fundamentals");
                    list.Add(d + " best practices optimization");
                    list.Add(d + " common bugs debugging patterns");
                    list.Add(d + " advanced internals reference");
                    list.Add(d + " real world case studies");
                    list.Add(d + " performance tuning guide");
                }
            }
            return list;
        }

        // -------------------------------------------------------------
        // 10 FREE ZERO-API-KEY EXTERNAL KNOWLEDGE SCRAPERS
        // -------------------------------------------------------------
        private static List<ResearchFactItem> HarvestTenSources(
            string query, bool useWeb, bool useWiki, bool useSO, bool useGH, bool useArxiv, bool useHN,
            bool useReddit, bool useDevTo, bool useWikibooks, bool useCrossref)
        {
            List<ResearchFactItem> found = new List<ResearchFactItem>();
            if (useWiki)      found.AddRange(FetchMediaWiki("https://en.wikipedia.org/w/api.php", "WIKI", "https://en.wikipedia.org/wiki/", query, 2));
            if (useWikibooks) found.AddRange(FetchMediaWiki("https://en.wikibooks.org/w/api.php", "WIKIBOOKS", "https://en.wikibooks.org/wiki/", query, 1));
            if (useSO)        found.AddRange(FetchStackOverflow(query, 2));
            if (useWeb)       found.AddRange(FetchWebArticles(query, 3));
            if (useGH)        found.AddRange(FetchGitHubReadmes(query, 2));
            if (useArxiv)     found.AddRange(FetchArxivPapers(query, 1));
            if (useHN)        found.AddRange(FetchHackerNews(query, 1));
            if (useReddit)    found.AddRange(FetchRedditDiscussions(query, 2));
            if (useDevTo)     found.AddRange(FetchDevToArticles(query, 2));
            if (useCrossref)  found.AddRange(FetchCrossrefPapers(query, 1));
            return found;
        }

        private static string HttpGet(string url, int timeoutMs)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "GET";
            req.UserAgent = "ACTU-KnowledgeHarvester/4.0 (Windows NT 10.0; Win64; x64)";
            req.Timeout = timeoutMs;
            req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                return sr.ReadToEnd();
        }

        private static List<ResearchFactItem> FetchMediaWiki(string apiBase, string srcTag, string pageBase, string query, int limit)
        {
            List<ResearchFactItem> list = new List<ResearchFactItem>();
            try
            {
                string json = HttpGet(apiBase + "?action=query&list=search&srsearch=" + Uri.EscapeDataString(query) + "&srlimit=" + limit + "&format=json", 10000);
                JavaScriptSerializer ser = new JavaScriptSerializer();
                Dictionary<string, object> root = ser.Deserialize<Dictionary<string, object>>(json);
                Dictionary<string, object> qObj = root != null && root.ContainsKey("query") ? (root["query"] as Dictionary<string, object>) : null;
                IEnumerable arr = qObj != null && qObj.ContainsKey("search") ? (qObj["search"] as IEnumerable) : null;
                if (arr != null)
                {
                    foreach (object o in arr)
                    {
                        Dictionary<string, object> hit = o as Dictionary<string, object>;
                        if (hit == null || !hit.ContainsKey("title")) continue;
                        string title = hit["title"].ToString();
                        string extJson = HttpGet(apiBase + "?action=query&prop=extracts&explaintext=1&exchars=3600&titles=" + Uri.EscapeDataString(title) + "&format=json", 10000);
                        Dictionary<string, object> er = ser.Deserialize<Dictionary<string, object>>(extJson);
                        Dictionary<string, object> eq = er != null && er.ContainsKey("query") ? (er["query"] as Dictionary<string, object>) : null;
                        Dictionary<string, object> pages = eq != null && eq.ContainsKey("pages") ? (eq["pages"] as Dictionary<string, object>) : null;
                        string extract = "";
                        if (pages != null)
                        {
                            foreach (KeyValuePair<string, object> kv in pages)
                            {
                                Dictionary<string, object> pg = kv.Value as Dictionary<string, object>;
                                if (pg != null && pg.ContainsKey("extract") && pg["extract"] != null) { extract = pg["extract"].ToString(); break; }
                            }
                        }
                        if (extract.Length > 140)
                        {
                            if (extract.Length > 3400) extract = extract.Substring(0, 3400);
                            list.Add(MakeItem(srcTag, query, title, pageBase + Uri.EscapeDataString(title.Replace(' ', '_')), extract));
                        }
                    }
                }
            }
            catch { }
            return list;
        }

        private static List<ResearchFactItem> FetchStackOverflow(string query, int limit)
        {
            List<ResearchFactItem> list = new List<ResearchFactItem>();
            try
            {
                string json = HttpGet("https://api.stackexchange.com/2.3/search/advanced?order=desc&sort=votes&accepted=True&pagesize=" + limit + "&q=" + Uri.EscapeDataString(query) + "&site=stackoverflow", 10000);
                JavaScriptSerializer ser = new JavaScriptSerializer(); ser.MaxJsonLength = 10 * 1024 * 1024;
                Dictionary<string, object> root = ser.Deserialize<Dictionary<string, object>>(json);
                IEnumerable items = root != null && root.ContainsKey("items") ? (root["items"] as IEnumerable) : null;
                if (items == null) return list;

                List<string> ansIds = new List<string>();
                Dictionary<string, Dictionary<string, object>> qByAns = new Dictionary<string, Dictionary<string, object>>();
                foreach (object o in items)
                {
                    Dictionary<string, object> q = o as Dictionary<string, object>;
                    if (q != null && q.ContainsKey("accepted_answer_id") && q["accepted_answer_id"] != null)
                    {
                        string aid = q["accepted_answer_id"].ToString(); ansIds.Add(aid); qByAns[aid] = q;
                    }
                }
                if (ansIds.Count == 0) return list;

                string aJson = HttpGet("https://api.stackexchange.com/2.3/answers/" + string.Join(";", ansIds.ToArray()) + "?order=desc&sort=votes&site=stackoverflow&filter=withbody", 10000);
                Dictionary<string, object> aRoot = ser.Deserialize<Dictionary<string, object>>(aJson);
                IEnumerable aItems = aRoot != null && aRoot.ContainsKey("items") ? (aRoot["items"] as IEnumerable) : null;
                if (aItems != null)
                {
                    foreach (object ao in aItems)
                    {
                        Dictionary<string, object> ans = ao as Dictionary<string, object>;
                        if (ans == null || !ans.ContainsKey("answer_id") || !ans.ContainsKey("body")) continue;
                        string aid = ans["answer_id"].ToString();
                        Dictionary<string, object> q = qByAns.ContainsKey(aid) ? qByAns[aid] : null;
                        string title = q != null && q.ContainsKey("title") ? WebUtility.HtmlDecode(q["title"].ToString()) : ("SO #" + aid);
                        string link = q != null && q.ContainsKey("link") ? q["link"].ToString() : ("https://stackoverflow.com/a/" + aid);
                        string score = ans.ContainsKey("score") ? ans["score"].ToString() : "0";
                        string bodyText = ToolsAndMemory.StripHtml(ans["body"].ToString());
                        if (bodyText.Length > 100)
                        {
                            if (bodyText.Length > 2600) bodyText = bodyText.Substring(0, 2600);
                            list.Add(MakeItem("STACKOVERFLOW", query, title + " (+" + score + " votes)", link, bodyText));
                        }
                    }
                }
            }
            catch { }
            return list;
        }

        private static List<ResearchFactItem> FetchWebArticles(string query, int limit)
        {
            List<ResearchFactItem> list = new List<ResearchFactItem>();
            try
            {
                string html = HttpGet("https://html.duckduckgo.com/html/?q=" + Uri.EscapeDataString(query), 10000);
                MatchCollection mc = Regex.Matches(html, @"class=""result__a""[^>]*href=""([^""]+)""[^>]*>(.*?)</a>", RegexOptions.Singleline | RegexOptions.IgnoreCase);
                int count = 0;
                foreach (Match m in mc)
                {
                    if (count >= limit) break;
                    string rawHref = WebUtility.HtmlDecode(m.Groups[1].Value);
                    string url = rawHref.Contains("uddg=") ? Uri.UnescapeDataString(Regex.Match(rawHref, @"uddg=([^&]+)").Groups[1].Value) : (rawHref.StartsWith("//") ? "https:" + rawHref : rawHref);
                    if (string.IsNullOrEmpty(url) || !url.StartsWith("http")) continue;
                    string title = ToolsAndMemory.StripHtml(m.Groups[2].Value);
                    string pageText = ToolsAndMemory.FetchUrl(url, 2800);
                    if (pageText.Length > 160 && !pageText.StartsWith("(URL fetch failed"))
                    {
                        list.Add(MakeItem("WEB", query, title, url, pageText));
                        count++;
                    }
                }
            }
            catch { }
            return list;
        }

        private static List<ResearchFactItem> FetchGitHubReadmes(string query, int limit)
        {
            List<ResearchFactItem> list = new List<ResearchFactItem>();
            try
            {
                string json = HttpGet("https://api.github.com/search/repositories?q=" + Uri.EscapeDataString(query) + "&sort=stars&per_page=" + limit, 10000);
                JavaScriptSerializer ser = new JavaScriptSerializer(); ser.MaxJsonLength = 10 * 1024 * 1024;
                Dictionary<string, object> root = ser.Deserialize<Dictionary<string, object>>(json);
                IEnumerable items = root != null && root.ContainsKey("items") ? (root["items"] as IEnumerable) : null;
                if (items != null)
                {
                    foreach (object o in items)
                    {
                        Dictionary<string, object> repo = o as Dictionary<string, object>;
                        if (repo == null || !repo.ContainsKey("full_name")) continue;
                        string full = repo["full_name"].ToString();
                        string branch = repo.ContainsKey("default_branch") && repo["default_branch"] != null ? repo["default_branch"].ToString() : "main";
                        string desc = repo.ContainsKey("description") && repo["description"] != null ? repo["description"].ToString() : "";
                        string readme = "";
                        try { readme = HttpGet("https://raw.githubusercontent.com/" + full + "/" + branch + "/README.md", 8000); } catch { }
                        string combined = Regex.Replace(desc + "\n" + Regex.Replace(readme, @"<[^>]+>", " "), @"\s+", " ").Trim();
                        if (combined.Length > 140)
                        {
                            if (combined.Length > 2800) combined = combined.Substring(0, 2800);
                            list.Add(MakeItem("GITHUB", query, full, "https://github.com/" + full, combined));
                        }
                    }
                }
            }
            catch { }
            return list;
        }

        private static List<ResearchFactItem> FetchArxivPapers(string query, int limit)
        {
            List<ResearchFactItem> list = new List<ResearchFactItem>();
            try
            {
                string xml = HttpGet("https://export.arxiv.org/api/query?search_query=all:" + Uri.EscapeDataString(query) + "&max_results=" + limit, 10000);
                MatchCollection entries = Regex.Matches(xml, @"<entry>(.*?)</entry>", RegexOptions.Singleline);
                foreach (Match em in entries)
                {
                    string b = em.Groups[1].Value;
                    Match mt = Regex.Match(b, @"<title>(.*?)</title>", RegexOptions.Singleline);
                    Match ms = Regex.Match(b, @"<summary>(.*?)</summary>", RegexOptions.Singleline);
                    Match mi = Regex.Match(b, @"<id>(.*?)</id>", RegexOptions.Singleline);
                    if (mt.Success && ms.Success)
                    {
                        string title = Regex.Replace(mt.Groups[1].Value, @"\s+", " ").Trim();
                        string abs = Regex.Replace(ms.Groups[1].Value, @"\s+", " ").Trim();
                        if (abs.Length > 120) list.Add(MakeItem("ARXIV", query, title, mi.Success ? mi.Groups[1].Value.Trim() : "https://arxiv.org", abs.Length > 2400 ? abs.Substring(0, 2400) : abs));
                    }
                }
            }
            catch { }
            return list;
        }

        private static List<ResearchFactItem> FetchHackerNews(string query, int limit)
        {
            List<ResearchFactItem> list = new List<ResearchFactItem>();
            try
            {
                string json = HttpGet("https://hn.algolia.com/api/v1/search?query=" + Uri.EscapeDataString(query) + "&tags=story&hitsPerPage=" + limit, 8000);
                JavaScriptSerializer ser = new JavaScriptSerializer();
                Dictionary<string, object> root = ser.Deserialize<Dictionary<string, object>>(json);
                IEnumerable hits = root != null && root.ContainsKey("hits") ? (root["hits"] as IEnumerable) : null;
                if (hits != null)
                {
                    foreach (object o in hits)
                    {
                        Dictionary<string, object> h = o as Dictionary<string, object>;
                        if (h == null || !h.ContainsKey("title") || !h.ContainsKey("url") || h["url"] == null) continue;
                        string url = h["url"].ToString();
                        if (!url.StartsWith("http")) continue;
                        string txt = ToolsAndMemory.FetchUrl(url, 2200);
                        if (txt.Length > 160 && !txt.StartsWith("(URL fetch failed"))
                            list.Add(MakeItem("HACKERNEWS", query, h["title"].ToString(), url, txt));
                    }
                }
            }
            catch { }
            return list;
        }

        private static List<ResearchFactItem> FetchRedditDiscussions(string query, int limit)
        {
            List<ResearchFactItem> list = new List<ResearchFactItem>();
            try
            {
                string json = HttpGet("https://old.reddit.com/search.json?q=" + Uri.EscapeDataString(query) + "&sort=relevance&limit=" + limit, 9000);
                JavaScriptSerializer ser = new JavaScriptSerializer(); ser.MaxJsonLength = 10 * 1024 * 1024;
                Dictionary<string, object> root = ser.Deserialize<Dictionary<string, object>>(json);
                Dictionary<string, object> data = root != null && root.ContainsKey("data") ? (root["data"] as Dictionary<string, object>) : null;
                IEnumerable children = data != null && data.ContainsKey("children") ? (data["children"] as IEnumerable) : null;
                if (children != null)
                {
                    foreach (object ch in children)
                    {
                        Dictionary<string, object> wrap = ch as Dictionary<string, object>;
                        Dictionary<string, object> post = wrap != null && wrap.ContainsKey("data") ? (wrap["data"] as Dictionary<string, object>) : null;
                        if (post == null || !post.ContainsKey("title")) continue;
                        string title = post["title"].ToString();
                        string body = post.ContainsKey("selftext") && post["selftext"] != null ? post["selftext"].ToString() : "";
                        string perm = post.ContainsKey("permalink") && post["permalink"] != null ? ("https://reddit.com" + post["permalink"].ToString()) : "https://reddit.com";
                        string sub = post.ContainsKey("subreddit") && post["subreddit"] != null ? ("r/" + post["subreddit"].ToString() + ": ") : "";
                        if (body.Length > 140)
                        {
                            if (body.Length > 2400) body = body.Substring(0, 2400);
                            list.Add(MakeItem("REDDIT", query, sub + title, perm, body));
                        }
                    }
                }
            }
            catch { }
            return list;
        }

        private static List<ResearchFactItem> FetchDevToArticles(string query, int limit)
        {
            List<ResearchFactItem> list = new List<ResearchFactItem>();
            try
            {
                string tag = Regex.Replace(query.Split(' ')[0].ToLowerInvariant(), @"[^a-z0-9]", "");
                if (string.IsNullOrEmpty(tag)) tag = "programming";
                string json = HttpGet("https://dev.to/api/articles?tag=" + Uri.EscapeDataString(tag) + "&per_page=" + limit, 9000);
                JavaScriptSerializer ser = new JavaScriptSerializer(); ser.MaxJsonLength = 10 * 1024 * 1024;
                IEnumerable arr = ser.Deserialize<object>(json) as IEnumerable;
                if (arr != null)
                {
                    foreach (object o in arr)
                    {
                        Dictionary<string, object> a = o as Dictionary<string, object>;
                        if (a == null || !a.ContainsKey("url") || a["url"] == null) continue;
                        string url = a["url"].ToString();
                        string title = a.ContainsKey("title") && a["title"] != null ? a["title"].ToString() : url;
                        string txt = ToolsAndMemory.FetchUrl(url, 2400);
                        if (txt.Length > 180 && !txt.StartsWith("(URL fetch failed"))
                            list.Add(MakeItem("DEVTO", query, title, url, txt));
                    }
                }
            }
            catch { }
            return list;
        }

        private static List<ResearchFactItem> FetchCrossrefPapers(string query, int limit)
        {
            List<ResearchFactItem> list = new List<ResearchFactItem>();
            try
            {
                string json = HttpGet("https://api.crossref.org/works?query=" + Uri.EscapeDataString(query) + "&rows=" + limit, 9000);
                JavaScriptSerializer ser = new JavaScriptSerializer(); ser.MaxJsonLength = 10 * 1024 * 1024;
                Dictionary<string, object> root = ser.Deserialize<Dictionary<string, object>>(json);
                Dictionary<string, object> msg = root != null && root.ContainsKey("message") ? (root["message"] as Dictionary<string, object>) : null;
                IEnumerable items = msg != null && msg.ContainsKey("items") ? (msg["items"] as IEnumerable) : null;
                if (items != null)
                {
                    foreach (object o in items)
                    {
                        Dictionary<string, object> it = o as Dictionary<string, object>;
                        if (it == null || !it.ContainsKey("abstract") || it["abstract"] == null) continue;
                        string abs = ToolsAndMemory.StripHtml(it["abstract"].ToString());
                        string title = "Academic Paper";
                        IEnumerable tArr = it.ContainsKey("title") ? (it["title"] as IEnumerable) : null;
                        if (tArr != null) { foreach (object t in tArr) { title = t.ToString(); break; } }
                        string url = it.ContainsKey("URL") && it["URL"] != null ? it["URL"].ToString() : "https://doi.org";
                        if (abs.Length > 120) list.Add(MakeItem("CROSSREF", query, title, url, abs.Length > 2200 ? abs.Substring(0, 2200) : abs));
                    }
                }
            }
            catch { }
            return list;
        }

        private static ResearchFactItem MakeItem(string src, string topic, string title, string url, string snippet)
        {
            ResearchFactItem it = new ResearchFactItem();
            it.Id = "rf_" + Guid.NewGuid().ToString("N").Substring(0, 8);
            it.Timestamp = DateTime.Now.ToString("HH:mm:ss");
            it.SourceType = src; it.Topic = topic; it.Title = title; it.Url = url; it.Snippet = snippet; it.Status = "HARVESTED";
            return it;
        }

        // -------------------------------------------------------------
        // REAL-TIME ACCURACY VERIFIER + AUTOMATIC DEEP-DIVE CROSS-CHECK
        // -------------------------------------------------------------
        public static void VerifyAndDeepDiveItem(ResearchFactItem item, string domain, bool teacherReady, bool useWiki, bool useSO, bool useWeb)
        {
            item.Status = "VERIFYING";
            CurrentActivity = "Verifying accuracy [" + item.SourceType + "]: " + item.Title;

            if (!teacherReady)
            {
                item.AccuracyScore = (item.SourceType == "WIKI" || item.SourceType == "WIKIBOOKS" || item.SourceType == "ARXIV" || item.SourceType == "STACKOVERFLOW" || item.SourceType == "CROSSREF") ? 86 : 78;
                item.Status = item.AccuracyScore >= MinAccuracyThreshold ? "VERIFIED" : "REJECTED";
                item.VerifyReason = "Source reputation verification (load a Teacher AI in Model Vault for neural fact cross-checking).";
                item.DistilledQuestion = "Explain " + item.Title + " in the context of " + domain + ".";
                item.DistilledAnswer = item.Snippet.Length > 1000 ? item.Snippet.Substring(0, 1000) : item.Snippet;
                return;
            }

            string vPrompt =
                "You are a strict Technical Fact-Checker curating high-accuracy training knowledge for '" + domain + "'.\n" +
                "EXTERNAL SOURCE: " + item.SourceType + " (" + item.Url + ")\nTITLE: " + item.Title + "\nCONTENT:\n" + item.Snippet + "\n\n" +
                "Score factual accuracy 0-100. If NOT completely certain, set VERDICT: UNCERTAIN and provide a DEEPDIVE_QUERY to cross-check online.\n" +
                "Respond STRICTLY with these lines:\nSCORE: <0-100>\nVERDICT: <VERIFIED or UNCERTAIN or REJECTED>\nREASON: <1 sentence>\nDEEPDIVE_QUERY: <query or NONE>\nNEXT_TOPIC: <1 follow-up subtopic to scrape next or NONE>\nQA_Q: <training question>\nQA_A: <accurate detailed answer grounded in this source>";

            ParseVerificationReply(item, RunTeacherSingle(vPrompt, 480));

            if (item.Status == "UNCERTAIN" || (item.AccuracyScore >= 40 && item.AccuracyScore < MinAccuracyThreshold && item.Status != "REJECTED"))
            {
                item.Status = "DEEP-DIVING";
                item.DidDeepDive = true;
                string ddQuery = !string.IsNullOrEmpty(item.DeepDiveQuery) && !item.DeepDiveQuery.Equals("NONE", StringComparison.OrdinalIgnoreCase)
                    ? item.DeepDiveQuery : (item.Title + " verification facts");
                item.DeepDiveQuery = ddQuery;
                CurrentActivity = "Accuracy uncertain (" + item.AccuracyScore + "%) -- DEEP-DIVING online: '" + ddQuery + "' ...";

                StringBuilder evidence = new StringBuilder();
                List<ResearchFactItem> cross = new List<ResearchFactItem>();
                if (useWiki) cross.AddRange(FetchMediaWiki("https://en.wikipedia.org/w/api.php", "WIKI", "https://en.wikipedia.org/wiki/", ddQuery, 1));
                if (useSO) cross.AddRange(FetchStackOverflow(ddQuery, 1));
                if (useWeb || cross.Count < 2) cross.AddRange(FetchWebArticles(ddQuery, 2));

                for (int c = 0; c < cross.Count && c < 3; c++)
                {
                    if (cross[c].Url.Equals(item.Url, StringComparison.OrdinalIgnoreCase)) continue;
                    string sn = cross[c].Snippet.Length > 750 ? cross[c].Snippet.Substring(0, 750) : cross[c].Snippet;
                    evidence.AppendLine("[" + cross[c].SourceType + " | " + cross[c].Url + "]: " + sn);
                }
                item.DeepDiveEvidence = evidence.Length > 0 ? evidence.ToString() : "(No independent corroborating source found online.)";

                string ddPrompt =
                    "DEEP-DIVE FACT CROSS-CHECK:\nORIGINAL (" + item.SourceType + "): " + item.Title + "\n" +
                    item.Snippet.Substring(0, Math.Min(950, item.Snippet.Length)) + "\n\nINDEPENDENT EVIDENCE:\n" + item.DeepDiveEvidence + "\n\n" +
                    "Give FINAL verdict (VERIFIED if corroborated, REJECTED if contradicted/unverified):\nSCORE: <0-100>\nVERDICT: <VERIFIED or REJECTED>\nREASON: <1 sentence>\nQA_Q: <refined question>\nQA_A: <cross-checked answer>";

                ParseVerificationReply(item, RunTeacherSingle(ddPrompt, 480));
                if (item.Status == "UNCERTAIN") item.Status = item.AccuracyScore >= (MinAccuracyThreshold - 5) ? "VERIFIED" : "REJECTED";
            }
        }

        private static string RunTeacherSingle(string prompt, int maxTokens)
        {
            try
            {
                Dictionary<string, object> r = LlamaEngine.ChatCompletion(
                    new List<Dictionary<string, string>> { new Dictionary<string, string> { { "role", "user" }, { "content", prompt } } },
                    0.35, 0.9, 40, 0.05, 1.1, maxTokens, -1);
                return r.ContainsKey("reply") ? r["reply"].ToString() : "";
            }
            catch { return ""; }
        }

        private static void ParseVerificationReply(ResearchFactItem item, string txt)
        {
            if (string.IsNullOrEmpty(txt)) { item.AccuracyScore = 50; item.Status = "UNCERTAIN"; item.VerifyReason = "No verifier reply."; return; }
            Match ms = Regex.Match(txt, @"SCORE:\s*(\d+)", RegexOptions.IgnoreCase);
            if (ms.Success) { int sc; if (int.TryParse(ms.Groups[1].Value, out sc)) item.AccuracyScore = Math.Max(0, Math.Min(100, sc)); }

            Match mv = Regex.Match(txt, @"VERDICT:\s*(VERIFIED|UNCERTAIN|REJECTED)", RegexOptions.IgnoreCase);
            if (mv.Success) item.Status = mv.Groups[1].Value.ToUpperInvariant();
            else item.Status = item.AccuracyScore >= MinAccuracyThreshold ? "VERIFIED" : (item.AccuracyScore >= 40 ? "UNCERTAIN" : "REJECTED");

            Match mr = Regex.Match(txt, @"REASON:\s*(.+)", RegexOptions.IgnoreCase);
            if (mr.Success) item.VerifyReason = mr.Groups[1].Value.Trim();

            Match mdd = Regex.Match(txt, @"DEEPDIVE_QUERY:\s*(.+)", RegexOptions.IgnoreCase);
            if (mdd.Success) item.DeepDiveQuery = mdd.Groups[1].Value.Trim();

            Match mnt = Regex.Match(txt, @"NEXT_TOPIC:\s*(.+)", RegexOptions.IgnoreCase);
            if (mnt.Success)
            {
                string nextQ = mnt.Groups[1].Value.Trim();
                if (!string.IsNullOrEmpty(nextQ) && !nextQ.Equals("NONE", StringComparison.OrdinalIgnoreCase) && nextQ.Length >= 4)
                {
                    lock (SyncLock) { if (!SeenQueries.Contains(nextQ) && QueryQueue.Count < 60) { SeenQueries.Add(nextQ); QueryQueue.Enqueue(nextQ); } }
                }
            }

            Match mq = Regex.Match(txt, @"QA_Q:\s*(.+?)(?=QA_A:|$)", RegexOptions.Singleline | RegexOptions.IgnoreCase);
            Match ma = Regex.Match(txt, @"QA_A:\s*(.+)$", RegexOptions.Singleline | RegexOptions.IgnoreCase);
            if (mq.Success) item.DistilledQuestion = mq.Groups[1].Value.Trim();
            if (ma.Success) item.DistilledAnswer = ma.Groups[1].Value.Trim();
        }

        public static List<Dictionary<string, string>> LoadVerifiedTrainingPairs()
        {
            List<Dictionary<string, string>> pairs = new List<Dictionary<string, string>>();
            if (!File.Exists(VerifiedDatasetPath)) return pairs;
            JavaScriptSerializer ser = new JavaScriptSerializer();
            string[] lines = File.ReadAllLines(VerifiedDatasetPath, Encoding.UTF8);
            for (int i = 0; i < lines.Length; i++)
            {
                if (string.IsNullOrEmpty(lines[i].Trim())) continue;
                try
                {
                    Dictionary<string, object> d = ser.Deserialize<Dictionary<string, object>>(lines[i]);
                    if (d != null && d.ContainsKey("instruction") && d.ContainsKey("output"))
                    {
                        pairs.Add(new Dictionary<string, string>
                        {
                            { "instruction", d["instruction"].ToString() },
                            { "output", d["output"].ToString() },
                            { "source", d.ContainsKey("source") ? d["source"].ToString() : "VERIFIED" },
                            { "accuracy", d.ContainsKey("accuracy") ? d["accuracy"].ToString() : "90" }
                        });
                    }
                }
                catch { }
            }
            return pairs;
        }

        public static void SaveDatasetPairs(List<Dictionary<string, string>> pairs)
        {
            Directory.CreateDirectory(ResearchDir);
            JavaScriptSerializer ser = new JavaScriptSerializer();
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < pairs.Count; i++) sb.AppendLine(ser.Serialize(pairs[i]));
            File.WriteAllText(VerifiedDatasetPath, sb.ToString(), Encoding.UTF8);
        }
    }
}
