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
        public string SourceType = "WEB";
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
        public static string ResearchDir { get { return ToolsAndMemory.KnowledgeDir; } }
        public static string ScrapedDocsDir { get { return Path.Combine(ToolsAndMemory.KnowledgeDir, "Scraped"); } }
        public static string VerifiedDatasetPath { get { return Path.Combine(ToolsAndMemory.KnowledgeDir, "verified_dataset.jsonl"); } }
        public static string FeedCachePath { get { return Path.Combine(ToolsAndMemory.KnowledgeDir, "live_feed.json"); } }

        private static readonly object SyncLock = new object();
        private static readonly object FileAppendLock = new object();
        private static readonly object TeacherLock = new object();

        private static List<ResearchFactItem> LiveFeed = new List<ResearchFactItem>();
        private static Queue<string> QueryQueue = new Queue<string>();
        private static HashSet<string> SeenUrls = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static HashSet<string> SeenTitles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static HashSet<string> SeenQueries = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public static volatile bool IsRunning = false;
        public static volatile bool IsPaused = false;
        private static volatile bool StopRequested = false;

        public static string CurrentPhase = "IDLE"; // IDLE, SCRAPING, AI_VERIFYING, DONE
        public static string CurrentActivity = "Idle. Choose topic, item count & time budget, then click START SCRAPE.";
        public static string ActiveDomain = "";
        public static string ScrapeMode = "scrape_then_verify"; // "scrape_then_verify", "turbo_auto", "live_verify"
        public static bool AutoAcceptKnowledge = true;
        public static int ParallelWorkers = 12;
        public static int MinAccuracyThreshold = 75;

        public static int MaxItemsToScrape = 100;
        public static int ScrapeMinutesBudget = 15;
        public static int MaxStorageCapMb = 500;
        public static int ElapsedSeconds = 0;
        public static int RemainingSeconds = 0;

        // Session counters for exact progress tracking
        private static long _totalScrapedBytes = 0;
        private static int _totalSavedFiles = 0;
        private static long _sessionBytes = 0;
        private static int _sessionScraped = 0;
        private static int _sessionVerifyDone = 0;
        private static int _sessionVerifyTotal = 0;
        private static DateTime _lastFeedFlushUtc = DateTime.MinValue;
        private static DateTime _lastDiskCheckUtc = DateTime.MinValue;

        public static long TotalScrapedBytes { get { return Interlocked.Read(ref _totalScrapedBytes); } }
        public static int TotalSavedFiles { get { return _totalSavedFiles; } }
        public static double DriveFreeGb = 0;
        public static double DocsPerMinute = 0;
        public static double KbPerSecond = 0;

        public static int StatHarvested = 0;
        public static int StatVerified = 0;
        public static int StatDeepDives = 0;
        public static int StatRejected = 0;
        public static int StatPending = 0;

        public static void InitDirs()
        {
            ToolsAndMemory.InitDirs();
            Directory.CreateDirectory(ScrapedDocsDir);
            LoadFeedFromDisk();
            RefreshStorageMetricsFull();
        }

        public static void RefreshStorageMetricsFull()
        {
            int fCount;
            long bytes = ToolsAndMemory.GetKnowledgeTotalBytes(out fCount);
            Interlocked.Exchange(ref _totalScrapedBytes, bytes);
            Interlocked.Exchange(ref _totalSavedFiles, fCount);
            DriveFreeGb = ToolsAndMemory.GetDriveFreeGb(ResearchDir);
            _lastDiskCheckUtc = DateTime.UtcNow;
        }

        private static void EnqueueQueries(List<string> queries)
        {
            if (queries == null) return;
            lock (SyncLock)
            {
                for (int i = 0; i < queries.Count; i++)
                {
                    string q = (queries[i] ?? "").Trim();
                    if (q.Length >= 3 && !SeenQueries.Contains(q))
                    {
                        SeenQueries.Add(q);
                        QueryQueue.Enqueue(q);
                    }
                }
            }
        }

        private static void LoadFeedFromDisk()
        {
            try
            {
                if (!File.Exists(FeedCachePath)) return;
                JavaScriptSerializer ser = new JavaScriptSerializer();
                ser.MaxJsonLength = 40 * 1024 * 1024;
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

        private static void SaveFeedToDiskThrottled(bool force)
        {
            if (!force && (DateTime.UtcNow - _lastFeedFlushUtc).TotalSeconds < 3.0) return;
            _lastFeedFlushUtc = DateTime.UtcNow;
            try
            {
                Directory.CreateDirectory(ResearchDir);
                JavaScriptSerializer ser = new JavaScriptSerializer();
                ser.MaxJsonLength = 40 * 1024 * 1024;
                List<ResearchFactItem> snap;
                lock (SyncLock)
                {
                    int start = Math.Max(0, LiveFeed.Count - 1500);
                    snap = LiveFeed.GetRange(start, LiveFeed.Count - start);
                }
                File.WriteAllText(FeedCachePath, ser.Serialize(snap), Encoding.UTF8);
                if ((DateTime.UtcNow - _lastDiskCheckUtc).TotalSeconds > 15)
                {
                    DriveFreeGb = ToolsAndMemory.GetDriveFreeGb(ResearchDir);
                    _lastDiskCheckUtc = DateTime.UtcNow;
                }
            }
            catch { }
        }

        private static void AppendVerifiedDatasetLine(ResearchFactItem it)
        {
            if (string.IsNullOrEmpty(it.DistilledQuestion) || string.IsNullOrEmpty(it.DistilledAnswer)) return;
            try
            {
                JavaScriptSerializer ser = new JavaScriptSerializer();
                Dictionary<string, object> row = new Dictionary<string, object>
                {
                    { "instruction", it.DistilledQuestion },
                    { "output", it.DistilledAnswer },
                    { "source", it.SourceType + " | " + it.Url },
                    { "accuracy", it.AccuracyScore }
                };
                string line = ser.Serialize(row) + "\r\n";
                lock (FileAppendLock) { File.AppendAllText(VerifiedDatasetPath, line, Encoding.UTF8); }
            }
            catch { }
        }

        private static void RebuildVerifiedDatasetFull()
        {
            try
            {
                JavaScriptSerializer ser = new JavaScriptSerializer();
                StringBuilder jsonl = new StringBuilder();
                List<ResearchFactItem> snap;
                lock (SyncLock) { snap = new List<ResearchFactItem>(LiveFeed); }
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
                lock (FileAppendLock) { File.WriteAllText(VerifiedDatasetPath, jsonl.ToString(), Encoding.UTF8); }
            }
            catch { }
        }

        private static void SaveScrapedArticleFile(ResearchFactItem item, string domain)
        {
            try
            {
                string domDir = Path.Combine(ScrapedDocsDir, ToolsAndMemory.Sanitize(string.IsNullOrEmpty(domain) ? "General" : domain));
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
                bool isNewFile = !File.Exists(fullPath);
                File.WriteAllBytes(fullPath, bytes);
                item.SavedFilePath = fullPath;
                item.ByteSize = bytes.Length;

                if (isNewFile)
                {
                    Interlocked.Increment(ref _totalSavedFiles);
                    Interlocked.Add(ref _totalScrapedBytes, bytes.Length);
                    Interlocked.Add(ref _sessionBytes, bytes.Length);
                }
            }
            catch { }
        }

        private static void RecalcStatsLocked()
        {
            StatHarvested = LiveFeed.Count;
            StatVerified = 0; StatDeepDives = 0; StatRejected = 0; StatPending = 0;
            for (int i = 0; i < LiveFeed.Count; i++)
            {
                string st = LiveFeed[i].Status;
                if (st == "VERIFIED") StatVerified++;
                else if (st == "REJECTED") StatRejected++;
                else StatPending++;
                if (LiveFeed[i].DidDeepDive) StatDeepDives++;
                if (!string.IsNullOrEmpty(LiveFeed[i].Url)) SeenUrls.Add(LiveFeed[i].Url);
                if (!string.IsNullOrEmpty(LiveFeed[i].Title)) SeenTitles.Add(LiveFeed[i].Title);
            }
        }

        public static Dictionary<string, object> GetSnapshot()
        {
            double usedMb = Math.Round(TotalScrapedBytes / (1024.0 * 1024.0), 2);
            double capMb = Math.Max(10, MaxStorageCapMb);
            double remMb = Math.Max(0, Math.Round(capMb - usedMb, 2));
            double capPct = Math.Min(100.0, (usedMb / capMb) * 100.0);

            double progPct = 0;
            if (CurrentPhase == "AI_VERIFYING" && _sessionVerifyTotal > 0)
                progPct = Math.Min(100.0, (_sessionVerifyDone / (double)_sessionVerifyTotal) * 100.0);
            else if (CurrentPhase == "SCRAPING")
            {
                double itemPct = MaxItemsToScrape > 0 ? (_sessionScraped / (double)MaxItemsToScrape) * 100.0 : 0;
                double timePct = ScrapeMinutesBudget > 0 ? (ElapsedSeconds / (double)(ScrapeMinutesBudget * 60)) * 100.0 : 0;
                progPct = Math.Min(100.0, Math.Max(itemPct, timePct));
            }
            else if (CurrentPhase == "DONE") progPct = 100.0;

            lock (SyncLock)
            {
                List<ResearchFactItem> latest = new List<ResearchFactItem>();
                for (int i = LiveFeed.Count - 1; i >= 0 && latest.Count < 80; i--) latest.Add(LiveFeed[i]);
                return new Dictionary<string, object>
                {
                    { "running", IsRunning },
                    { "paused", IsPaused },
                    { "phase", CurrentPhase },
                    { "activity", CurrentActivity },
                    { "domain", ActiveDomain },
                    { "knowledge_dir", ResearchDir },
                    { "queue_count", QueryQueue.Count },
                    { "harvested", StatHarvested },
                    { "verified", StatVerified },
                    { "pending", StatPending },
                    { "deep_dives", StatDeepDives },
                    { "rejected", StatRejected },
                    { "session_scraped", _sessionScraped },
                    { "max_items", MaxItemsToScrape },
                    { "verify_done", _sessionVerifyDone },
                    { "verify_total", _sessionVerifyTotal },
                    { "saved_files", TotalSavedFiles },
                    { "used_mb", usedMb },
                    { "cap_mb", capMb },
                    { "rem_mb", remMb },
                    { "cap_pct", capPct },
                    { "drive_free_gb", DriveFreeGb },
                    { "elapsed_sec", ElapsedSeconds },
                    { "rem_sec", RemainingSeconds },
                    { "prog_pct", progPct },
                    { "docs_per_min", Math.Round(DocsPerMinute, 1) },
                    { "kb_per_sec", Math.Round(KbPerSecond, 1) },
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

        public static int AcceptAllPending()
        {
            int accepted = 0;
            lock (SyncLock)
            {
                for (int i = 0; i < LiveFeed.Count; i++)
                {
                    ResearchFactItem it = LiveFeed[i];
                    if (it.Status != "VERIFIED" && it.Status != "REJECTED")
                    {
                        it.Status = "VERIFIED";
                        if (it.AccuracyScore < MinAccuracyThreshold) it.AccuracyScore = 90;
                        if (string.IsNullOrEmpty(it.DistilledQuestion)) BuildAutoDistilledQA(it, ActiveDomain);
                        SaveScrapedArticleFile(it, ActiveDomain);
                        accepted++;
                    }
                }
                RecalcStatsLocked();
            }
            if (accepted > 0)
            {
                RebuildVerifiedDatasetFull();
                SaveFeedToDiskThrottled(true);
            }
            return accepted;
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
                LiveFeed.Clear(); QueryQueue.Clear(); SeenUrls.Clear(); SeenTitles.Clear(); SeenQueries.Clear();
                RecalcStatsLocked();
            }
            try { if (Directory.Exists(ScrapedDocsDir)) Directory.Delete(ScrapedDocsDir, true); Directory.CreateDirectory(ScrapedDocsDir); } catch { }
            try { if (File.Exists(VerifiedDatasetPath)) File.Delete(VerifiedDatasetPath); } catch { }
            RefreshStorageMetricsFull();
            SaveFeedToDiskThrottled(true);
            CurrentPhase = "IDLE";
            CurrentActivity = "Knowledge folder cleared.";
        }

        public static void Stop() { StopRequested = true; IsPaused = false; }
        public static void SetPaused(bool p) { IsPaused = p; CurrentActivity = p ? "Paused by user." : "Resuming..."; }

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
                        if (newStatus == "VERIFIED" && string.IsNullOrEmpty(LiveFeed[i].DistilledQuestion)) BuildAutoDistilledQA(LiveFeed[i], ActiveDomain);
                        if (newStatus == "VERIFIED") SaveScrapedArticleFile(LiveFeed[i], ActiveDomain);
                        RecalcStatsLocked();
                        changed = true;
                        break;
                    }
                }
            }
            if (changed) { RebuildVerifiedDatasetFull(); SaveFeedToDiskThrottled(true); }
            return changed;
        }

        // 1-Click standalone Phase 2 runner: verify all pending HARVESTED items with the AI right now!
        public static void StartVerifyPendingOnly(string teacherFile, string teacherUrl, bool useWiki, bool useSO, bool useWeb, int gpuLayers)
        {
            if (IsRunning) return;
            IsRunning = true;
            IsPaused = false;
            StopRequested = false;

            Thread th = new Thread(new ThreadStart(delegate()
            {
                try
                {
                    List<ResearchFactItem> pending = new List<ResearchFactItem>();
                    lock (SyncLock)
                    {
                        for (int i = 0; i < LiveFeed.Count; i++)
                            if (LiveFeed[i].Status == "HARVESTED" || LiveFeed[i].Status == "VERIFYING") pending.Add(LiveFeed[i]);
                    }
                    if (pending.Count == 0)
                    {
                        CurrentPhase = "DONE";
                        CurrentActivity = "No pending items left to verify.";
                        return;
                    }
                    RunPostScrapeAiVerification(pending, ActiveDomain, teacherFile, teacherUrl, useWiki, useSO, useWeb, gpuLayers);
                }
                catch (Exception ex) { CurrentActivity = "[ERROR] Verification stopped: " + ex.Message; }
                finally
                {
                    IsRunning = false; IsPaused = false;
                    SaveFeedToDiskThrottled(true);
                }
            }));
            th.IsBackground = true;
            th.Start();
        }

        public static void StartTimedScrape(
            string broadDomain,
            int maxItems,
            int durationMinutes,
            int maxStorageMb,
            int workers,
            string mode,
            bool autoAccept,
            bool useWeb, bool useWiki, bool useSO, bool useGH, bool useArxiv, bool useHN,
            bool useReddit, bool useDevTo, bool useWikibooks, bool useCrossref,
            string teacherFile, string teacherUrl, int gpuLayers)
        {
            if (IsRunning) return;
            InitDirs();

            IsRunning = true;
            IsPaused = false;
            StopRequested = false;
            CurrentPhase = "SCRAPING";
            ActiveDomain = string.IsNullOrEmpty(broadDomain.Trim()) ? "coding and computer science" : broadDomain.Trim();
            MaxItemsToScrape = Math.Max(5, maxItems);
            ScrapeMinutesBudget = Math.Max(1, durationMinutes);
            MaxStorageCapMb = Math.Max(20, maxStorageMb);
            ParallelWorkers = Math.Max(2, Math.Min(24, workers));
            ScrapeMode = string.IsNullOrEmpty(mode) ? "scrape_then_verify" : mode;
            AutoAcceptKnowledge = autoAccept;
            ElapsedSeconds = 0;
            RemainingSeconds = ScrapeMinutesBudget * 60;
            Interlocked.Exchange(ref _sessionScraped, 0);
            Interlocked.Exchange(ref _sessionBytes, 0);
            Interlocked.Exchange(ref _sessionVerifyDone, 0);
            Interlocked.Exchange(ref _sessionVerifyTotal, 0);
            DocsPerMinute = 0;
            KbPerSecond = 0;

            Thread coordinator = new Thread(new ThreadStart(delegate()
            {
                try
                {
                    RunTwoPhasePipeline(ActiveDomain, MaxItemsToScrape, ScrapeMinutesBudget * 60, (long)MaxStorageCapMb * 1024L * 1024L,
                        useWeb, useWiki, useSO, useGH, useArxiv, useHN, useReddit, useDevTo, useWikibooks, useCrossref,
                        teacherFile, teacherUrl, gpuLayers);
                }
                catch (Exception ex) { CurrentActivity = "[ERROR] Scrape stopped: " + ex.Message; }
                finally
                {
                    IsRunning = false; IsPaused = false; RemainingSeconds = 0;
                    if (CurrentPhase != "DONE") CurrentPhase = "DONE";
                    SaveFeedToDiskThrottled(true);
                }
            }));
            coordinator.IsBackground = true;
            coordinator.Start();
        }

        private static void RunTwoPhasePipeline(
            string domain, int maxItems, int budgetSec, long capBytes,
            bool useWeb, bool useWiki, bool useSO, bool useGH, bool useArxiv, bool useHN,
            bool useReddit, bool useDevTo, bool useWikibooks, bool useCrossref,
            string teacherFile, string teacherUrl, int gpuLayers)
        {
            Stopwatch sw = Stopwatch.StartNew();
            bool liveVerify = (ScrapeMode == "live_verify");
            bool postVerify = (ScrapeMode == "scrape_then_verify");
            bool teacherReady = false;

            if (liveVerify)
            {
                teacherReady = BootTeacherModel(teacherFile, teacherUrl, gpuLayers);
            }

            // ZERO-DELAY EXPANSION: Seed 24+ queries instantly so all parallel workers fly immediately!
            EnqueueQueries(BuildRichInstantQueries(domain, 0));
            if (teacherReady) EnqueueQueries(ExpandDomainWithTeacher(domain));

            CurrentPhase = "SCRAPING";
            CurrentActivity = "[PHASE 1: TURBO SCRAPE] " + ParallelWorkers + " workers harvesting up to " + maxItems + " items across 10 sources...";

            List<ResearchFactItem> sessionBatch = new List<ResearchFactItem>();
            object batchLock = new object();
            int phase1Done = 0;

            int wave = 1;
            Thread clockThread = new Thread(new ThreadStart(delegate()
            {
                while (!StopRequested && Interlocked.CompareExchange(ref phase1Done, 0, 0) == 0)
                {
                    if (!IsPaused)
                    {
                        ElapsedSeconds = (int)sw.Elapsed.TotalSeconds;
                        RemainingSeconds = Math.Max(0, budgetSec - ElapsedSeconds);
                        double secs = Math.Max(1.0, sw.Elapsed.TotalSeconds);
                        DocsPerMinute = (_sessionScraped / secs) * 60.0;
                        KbPerSecond = (Interlocked.Read(ref _sessionBytes) / 1024.0) / secs;

                        if (ElapsedSeconds >= budgetSec || TotalScrapedBytes >= capBytes || _sessionScraped >= maxItems)
                        {
                            Interlocked.Exchange(ref phase1Done, 1);
                            break;
                        }
                        int qCount;
                        lock (SyncLock) { qCount = QueryQueue.Count; }
                        if (qCount < ParallelWorkers * 2) EnqueueQueries(BuildRichInstantQueries(domain, wave++));
                        SaveFeedToDiskThrottled(false);
                    }
                    Thread.Sleep(400);
                }
            }));
            clockThread.IsBackground = true;
            clockThread.Start();

            int workerCount = ParallelWorkers;
            Thread[] workers = new Thread[workerCount];
            for (int w = 0; w < workerCount; w++)
            {
                int workerId = w + 1;
                workers[w] = new Thread(new ThreadStart(delegate()
                {
                    while (!StopRequested && Interlocked.CompareExchange(ref phase1Done, 0, 0) == 0)
                    {
                        while (IsPaused && !StopRequested && Interlocked.CompareExchange(ref phase1Done, 0, 0) == 0) Thread.Sleep(250);
                        if (StopRequested || Interlocked.CompareExchange(ref phase1Done, 0, 0) != 0 || TotalScrapedBytes >= capBytes || _sessionScraped >= maxItems) break;

                        string q = "";
                        lock (SyncLock) { if (QueryQueue.Count > 0) q = QueryQueue.Dequeue(); }
                        if (string.IsNullOrEmpty(q)) { Thread.Sleep(120); continue; }

                        List<ResearchFactItem> harvested = HarvestTenSourcesParallel(q, useWeb, useWiki, useSO, useGH, useArxiv, useHN, useReddit, useDevTo, useWikibooks, useCrossref);

                        for (int i = 0; i < harvested.Count && !StopRequested && Interlocked.CompareExchange(ref phase1Done, 0, 0) == 0; i++)
                        {
                            while (IsPaused && !StopRequested && Interlocked.CompareExchange(ref phase1Done, 0, 0) == 0) Thread.Sleep(250);
                            if (StopRequested || Interlocked.CompareExchange(ref phase1Done, 0, 0) != 0 || TotalScrapedBytes >= capBytes) break;

                            ResearchFactItem item = harvested[i];
                            bool acceptedSlot = false;
                            lock (SyncLock)
                            {
                                if (_sessionScraped >= maxItems) { Interlocked.Exchange(ref phase1Done, 1); break; }
                                if (!SeenUrls.Contains(item.Url) && !SeenTitles.Contains(item.Title))
                                {
                                    SeenUrls.Add(item.Url);
                                    SeenTitles.Add(item.Title);
                                    LiveFeed.Add(item);
                                    _sessionScraped++;
                                    StatHarvested = LiveFeed.Count;
                                    StatPending++;
                                    acceptedSlot = true;
                                    if (_sessionScraped >= maxItems) Interlocked.Exchange(ref phase1Done, 1);
                                }
                            }
                            if (!acceptedSlot) continue;

                            Interlocked.Add(ref _sessionBytes, item.Snippet.Length);

                            if (postVerify)
                            {
                                // PHASE 1 ONLY: Keep status HARVESTED so Phase 2 AI verifies every item cleanly!
                                item.Status = "HARVESTED";
                                item.VerifyReason = "Scraped fast -- queued for Phase 2 AI Fact-Check...";
                                lock (batchLock) { sessionBatch.Add(item); }
                            }
                            else if (ScrapeMode == "turbo_auto")
                            {
                                // INSTANT TURBO AUTO-ACCEPT
                                int sc = ComputeFastQualityScore(item);
                                item.AccuracyScore = AutoAcceptKnowledge ? Math.Max(sc, MinAccuracyThreshold) : sc;
                                item.Status = (AutoAcceptKnowledge || sc >= MinAccuracyThreshold) ? "VERIFIED" : "REJECTED";
                                item.VerifyReason = item.Status == "VERIFIED"
                                    ? ("Turbo Auto-Accepted (" + item.SourceType + " " + item.AccuracyScore + "%).")
                                    : ("Filtered low-signal snippet (" + sc + "%).");
                                if (item.Status == "VERIFIED")
                                {
                                    BuildAutoDistilledQA(item, domain);
                                    SaveScrapedArticleFile(item, domain);
                                    AppendVerifiedDatasetLine(item);
                                    Interlocked.Increment(ref StatVerified);
                                }
                                else Interlocked.Increment(ref StatRejected);
                                Interlocked.Decrement(ref StatPending);
                            }
                            else
                            {
                                // LIVE VERIFY MODE
                                lock (TeacherLock) { VerifyAndDeepDiveItem(item, domain, teacherReady, useWiki, useSO, useWeb); }
                                FinalizeVerifiedItem(item, domain);
                            }

                            // Auto-discover fresh subtopics from titles!
                            if (item.Title.Length >= 8 && item.Title.Length <= 65)
                            {
                                string mined = Regex.Replace(item.Title, @"\([^)]*\)|\[[^\]]*\]", "").Trim();
                                if (mined.Length >= 6)
                                    lock (SyncLock) { if (QueryQueue.Count < 80 && !SeenQueries.Contains(mined)) { SeenQueries.Add(mined); QueryQueue.Enqueue(mined); } }
                            }
                        }

                        CurrentActivity = "[PHASE 1: SCRAPING] " + _sessionScraped + "/" + maxItems + " items | " + Math.Round(DocsPerMinute, 1) + " docs/min (" + Math.Round(KbPerSecond, 1) + " KB/s) | W" + workerId;
                    }
                }));
                workers[w].IsBackground = true;
                workers[w].Start();
            }

            for (int w = 0; w < workerCount; w++) workers[w].Join();
            Interlocked.Exchange(ref phase1Done, 1);
            SaveFeedToDiskThrottled(true);

            // =========================================================
            // PHASE 2: POST-SCRAPE AI FACT VERIFICATION (TRUE vs FALSE!)
            // =========================================================
            if (postVerify && !StopRequested && sessionBatch.Count > 0)
            {
                RunPostScrapeAiVerification(sessionBatch, domain, teacherFile, teacherUrl, useWiki, useSO, useWeb, gpuLayers);
            }
            else
            {
                CurrentPhase = "DONE";
                CurrentActivity = StopRequested
                    ? ("Stopped. Scraped " + _sessionScraped + " items (" + StatVerified + " verified in knowledge\\).")
                    : ("Scrape complete! " + _sessionScraped + " items processed (" + StatVerified + " verified in knowledge\\).");
            }

            sw.Stop();
            ElapsedSeconds = (int)sw.Elapsed.TotalSeconds;
            RemainingSeconds = 0;
        }

        private static bool BootTeacherModel(string teacherFile, string teacherUrl, int gpuLayers)
        {
            try
            {
                CurrentActivity = "[PHASE 2: AI VERIFIER] Loading local AI model (" + teacherFile + ") to confirm truth...";
                string tPath = Path.Combine(LlamaEngine.GgufDir, teacherFile);
                if (!File.Exists(tPath) && !string.IsNullOrEmpty(teacherUrl))
                {
                    CurrentActivity = "Downloading free Verifier AI (" + teacherFile + ")...";
                    LlamaEngine.DownloadGgufFile(teacherUrl, teacherFile, delegate(int pct, string msg) { CurrentActivity = msg; });
                }
                if (File.Exists(tPath))
                    return LlamaEngine.StartModel(tPath, "", 4096, gpuLayers, delegate(string m) { CurrentActivity = m; });
            }
            catch { }
            return false;
        }

        private static void RunPostScrapeAiVerification(
            List<ResearchFactItem> itemsToCheck, string domain,
            string teacherFile, string teacherUrl,
            bool useWiki, bool useSO, bool useWeb, int gpuLayers)
        {
            CurrentPhase = "AI_VERIFYING";
            Interlocked.Exchange(ref _sessionVerifyTotal, itemsToCheck.Count);
            Interlocked.Exchange(ref _sessionVerifyDone, 0);

            bool teacherReady = BootTeacherModel(teacherFile, teacherUrl, gpuLayers);
            int verifiedInPass = 0;
            int rejectedInPass = 0;

            for (int i = 0; i < itemsToCheck.Count && !StopRequested; i++)
            {
                while (IsPaused && !StopRequested) Thread.Sleep(250);
                if (StopRequested) break;

                ResearchFactItem item = itemsToCheck[i];
                CurrentActivity = "[PHASE 2: AI FACT-CHECK] Confirming item " + (i + 1) + "/" + itemsToCheck.Count + " (" + item.SourceType + "): " + item.Title;

                VerifyAndDeepDiveItem(item, domain, teacherReady, useWiki, useSO, useWeb);

                // If Auto-Accept is checked and AI confirmed it's true (>= threshold), automatically save to knowledge\ + training dataset!
                if (item.Status == "VERIFIED")
                {
                    verifiedInPass++;
                    if (string.IsNullOrEmpty(item.DistilledQuestion)) BuildAutoDistilledQA(item, domain);
                    if (AutoAcceptKnowledge)
                    {
                        SaveScrapedArticleFile(item, domain);
                        AppendVerifiedDatasetLine(item);
                    }
                }
                else if (item.Status == "REJECTED")
                {
                    rejectedInPass++;
                }

                lock (SyncLock) { RecalcStatsLocked(); }
                Interlocked.Increment(ref _sessionVerifyDone);
                SaveFeedToDiskThrottled(false);
            }

            SaveFeedToDiskThrottled(true);
            CurrentPhase = "DONE";
            CurrentActivity = "ALL DONE! Phase 1 scraped " + itemsToCheck.Count + " items -> Phase 2 AI confirmed " +
                              verifiedInPass + " TRUE (saved to knowledge\\) & rejected " + rejectedInPass + " FALSE/low-quality.";
        }

        private static void FinalizeVerifiedItem(ResearchFactItem item, string domain)
        {
            if (item.Status == "VERIFIED")
            {
                if (string.IsNullOrEmpty(item.DistilledQuestion)) BuildAutoDistilledQA(item, domain);
                SaveScrapedArticleFile(item, domain);
                AppendVerifiedDatasetLine(item);
            }
            lock (SyncLock) { RecalcStatsLocked(); }
        }

        private static int ComputeFastQualityScore(ResearchFactItem item)
        {
            int sc = 74;
            if (item.SourceType == "WIKI" || item.SourceType == "WIKIBOOKS") sc = 92;
            else if (item.SourceType == "ARXIV" || item.SourceType == "CROSSREF") sc = 93;
            else if (item.SourceType == "STACKOVERFLOW") sc = 90;
            else if (item.SourceType == "GITHUB" || item.SourceType == "DEVTO") sc = 85;
            else if (item.SourceType == "HACKERNEWS") sc = 82;
            else if (item.SourceType == "REDDIT") sc = 76;

            if (item.Snippet.Length > 1200) sc += 4;
            else if (item.Snippet.Length < 220) sc -= 12;

            string low = item.Snippet.ToLowerInvariant();
            if (low.Contains("enable javascript") || low.Contains("access denied") || low.Contains("403 forbidden") || low.Contains("cookie policy")) sc -= 40;
            return Math.Max(10, Math.Min(99, sc));
        }

        private static void BuildAutoDistilledQA(ResearchFactItem item, string domain)
        {
            string title = item.Title.Trim();
            if (item.SourceType == "STACKOVERFLOW") item.DistilledQuestion = title;
            else if (item.SourceType == "GITHUB") item.DistilledQuestion = "What is " + title + " and how does its architecture work?";
            else if (item.SourceType == "ARXIV" || item.SourceType == "CROSSREF") item.DistilledQuestion = "Summarize the key technical findings of: " + title;
            else item.DistilledQuestion = "Explain " + title + " in detail (" + domain + ").";

            string ans = item.Snippet.Trim();
            if (ans.Length > 1800) ans = ans.Substring(0, 1800).Trim();
            item.DistilledAnswer = ans;
        }

        private static List<string> BuildRichInstantQueries(string domain, int wave)
        {
            string[] suffixes = new string[]
            {
                "architecture fundamentals", "internals deep dive", "best practices guide", "performance optimization",
                "common bugs debugging", "advanced patterns tutorial", "benchmarks comparison", "memory management",
                "concurrency multithreading", "security hardening", "algorithms data structures", "real world examples",
                "troubleshooting edge cases", "system design specification", "compiler runtime internals", "API design reference",
                "networking protocols", "tooling workflow automation", "profiling bottleneck analysis", "testing verification",
                "error handling patterns", "low level optimization", "production case study", "modern standards 2026"
            };
            List<string> list = new List<string>();
            string[] bases = domain.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            for (int b = 0; b < bases.Length; b++)
            {
                string d = bases[b].Trim();
                if (string.IsNullOrEmpty(d)) continue;
                if (wave == 0) list.Add(d);
                int start = (wave * 8) % suffixes.Length;
                for (int i = 0; i < 12; i++)
                {
                    string suf = suffixes[(start + i) % suffixes.Length];
                    list.Add(d + " " + suf + (wave > 2 ? (" " + wave) : ""));
                }
            }
            return list;
        }

        private static List<string> ExpandDomainWithTeacher(string domain)
        {
            List<string> list = new List<string>();
            try
            {
                string prompt = "Generate 12 distinct technical search queries for scraping a deep knowledge base on '" + domain + "'. Output ONLY 12 lines, no numbering.";
                Dictionary<string, object> r;
                lock (TeacherLock)
                {
                    r = LlamaEngine.ChatCompletion(new List<Dictionary<string, string>> { new Dictionary<string, string> { { "role", "user" }, { "content", prompt } } }, 0.8, 0.9, 40, 0.05, 1.1, 300, -1);
                }
                string txt = r.ContainsKey("reply") ? r["reply"].ToString() : "";
                string[] lines = txt.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < lines.Length; i++)
                {
                    string q = Regex.Replace(lines[i].Trim(), @"^[\d\.\-\*\)\s]+", "").Trim('"', '\'', ' ');
                    if (q.Length >= 4 && q.Length <= 110) list.Add(q);
                }
            }
            catch { }
            return list;
        }

        // -------------------------------------------------------------
        // PARALLEL FAN-OUT ACROSS ALL 10 SOURCES SIMULTANEOUSLY
        // -------------------------------------------------------------
        private static List<ResearchFactItem> HarvestTenSourcesParallel(
            string query, bool useWeb, bool useWiki, bool useSO, bool useGH, bool useArxiv, bool useHN,
            bool useReddit, bool useDevTo, bool useWikibooks, bool useCrossref)
        {
            List<Action> tasks = new List<Action>();
            List<ResearchFactItem> found = new List<ResearchFactItem>();
            object foundLock = new object();

            Action<List<ResearchFactItem>> merge = delegate(List<ResearchFactItem> part)
            {
                if (part != null && part.Count > 0) lock (foundLock) { found.AddRange(part); }
            };

            if (useWiki)      tasks.Add(delegate() { merge(FetchMediaWikiBatch("https://en.wikipedia.org/w/api.php", "WIKI", "https://en.wikipedia.org/wiki/", query, 8)); });
            if (useWikibooks) tasks.Add(delegate() { merge(FetchMediaWikiBatch("https://en.wikibooks.org/w/api.php", "WIKIBOOKS", "https://en.wikibooks.org/wiki/", query, 5)); });
            if (useSO)        tasks.Add(delegate() { merge(FetchStackOverflow(query, 8)); });
            if (useWeb)       tasks.Add(delegate() { merge(FetchWebArticlesParallel(query, 8)); });
            if (useGH)        tasks.Add(delegate() { merge(FetchGitHubReadmesParallel(query, 5)); });
            if (useArxiv)     tasks.Add(delegate() { merge(FetchArxivPapers(query, 6)); });
            if (useHN)        tasks.Add(delegate() { merge(FetchHackerNewsParallel(query, 5)); });
            if (useReddit)    tasks.Add(delegate() { merge(FetchRedditDiscussions(query, 8)); });
            if (useDevTo)     tasks.Add(delegate() { merge(FetchDevToParallel(query, 5)); });
            if (useCrossref)  tasks.Add(delegate() { merge(FetchCrossrefPapers(query, 6)); });

            RunParallelActions(tasks, 12000);
            return found;
        }

        private static void RunParallelActions(List<Action> actions, int waitTimeoutMs)
        {
            if (actions == null || actions.Count == 0) return;
            int remaining = actions.Count;
            ManualResetEvent done = new ManualResetEvent(false);
            for (int i = 0; i < actions.Count; i++)
            {
                Action act = actions[i];
                ThreadPool.QueueUserWorkItem(new WaitCallback(delegate(object st)
                {
                    try { act(); }
                    catch { }
                    finally { if (Interlocked.Decrement(ref remaining) == 0) done.Set(); }
                }));
            }
            done.WaitOne(waitTimeoutMs);
        }

        private static string HttpGet(string url, int timeoutMs)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "GET";
            req.UserAgent = "ACTU-TurboHarvester/4.2 (Windows NT 10.0; Win64; x64)";
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                return sr.ReadToEnd();
        }

        private static List<ResearchFactItem> FetchMediaWikiBatch(string apiBase, string srcTag, string pageBase, string query, int limit)
        {
            List<ResearchFactItem> list = new List<ResearchFactItem>();
            try
            {
                string url = apiBase + "?action=query&generator=search&gsrsearch=" + Uri.EscapeDataString(query) +
                             "&gsrlimit=" + limit + "&prop=extracts&explaintext=1&exchars=3800&exlimit=max&format=json";
                string json = HttpGet(url, 6000);
                JavaScriptSerializer ser = new JavaScriptSerializer(); ser.MaxJsonLength = 15 * 1024 * 1024;
                Dictionary<string, object> root = ser.Deserialize<Dictionary<string, object>>(json);
                Dictionary<string, object> qObj = root != null && root.ContainsKey("query") ? (root["query"] as Dictionary<string, object>) : null;
                Dictionary<string, object> pages = qObj != null && qObj.ContainsKey("pages") ? (qObj["pages"] as Dictionary<string, object>) : null;
                if (pages != null)
                {
                    foreach (KeyValuePair<string, object> kv in pages)
                    {
                        Dictionary<string, object> pg = kv.Value as Dictionary<string, object>;
                        if (pg == null || !pg.ContainsKey("title") || !pg.ContainsKey("extract") || pg["extract"] == null) continue;
                        string title = pg["title"].ToString();
                        string extract = pg["extract"].ToString().Trim();
                        if (extract.Length > 150)
                        {
                            if (extract.Length > 3600) extract = extract.Substring(0, 3600);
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
                string json = HttpGet("https://api.stackexchange.com/2.3/search/advanced?order=desc&sort=votes&accepted=True&pagesize=" + limit + "&q=" + Uri.EscapeDataString(query) + "&site=stackoverflow", 6000);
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

                string aJson = HttpGet("https://api.stackexchange.com/2.3/answers/" + string.Join(";", ansIds.ToArray()) + "?order=desc&sort=votes&site=stackoverflow&filter=withbody", 6000);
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
                            if (bodyText.Length > 2800) bodyText = bodyText.Substring(0, 2800);
                            list.Add(MakeItem("STACKOVERFLOW", query, title + " (+" + score + " votes)", link, bodyText));
                        }
                    }
                }
            }
            catch { }
            return list;
        }

        private static List<ResearchFactItem> FetchWebArticlesParallel(string query, int limit)
        {
            List<ResearchFactItem> list = new List<ResearchFactItem>();
            object lLock = new object();
            try
            {
                string html = HttpGet("https://html.duckduckgo.com/html/?q=" + Uri.EscapeDataString(query), 5500);
                MatchCollection mc = Regex.Matches(html, @"class=""result__a""[^>]*href=""([^""]+)""[^>]*>(.*?)</a>", RegexOptions.Singleline | RegexOptions.IgnoreCase);
                List<Action> fetches = new List<Action>();
                foreach (Match m in mc)
                {
                    if (fetches.Count >= limit) break;
                    string rawHref = WebUtility.HtmlDecode(m.Groups[1].Value);
                    string url = rawHref.Contains("uddg=") ? Uri.UnescapeDataString(Regex.Match(rawHref, @"uddg=([^&]+)").Groups[1].Value) : (rawHref.StartsWith("//") ? "https:" + rawHref : rawHref);
                    if (string.IsNullOrEmpty(url) || !url.StartsWith("http")) continue;
                    string title = ToolsAndMemory.StripHtml(m.Groups[2].Value);
                    fetches.Add(delegate()
                    {
                        try
                        {
                            string pageText = ToolsAndMemory.StripHtml(HttpGet(url, 4500));
                            if (pageText.Length > 3000) pageText = pageText.Substring(0, 3000);
                            if (pageText.Length > 180) lock (lLock) { list.Add(MakeItem("WEB", query, title, url, pageText)); }
                        }
                        catch { }
                    });
                }
                RunParallelActions(fetches, 5500);
            }
            catch { }
            return list;
        }

        private static List<ResearchFactItem> FetchGitHubReadmesParallel(string query, int limit)
        {
            List<ResearchFactItem> list = new List<ResearchFactItem>();
            object lLock = new object();
            try
            {
                string json = HttpGet("https://api.github.com/search/repositories?q=" + Uri.EscapeDataString(query) + "&sort=stars&per_page=" + limit, 5500);
                JavaScriptSerializer ser = new JavaScriptSerializer(); ser.MaxJsonLength = 10 * 1024 * 1024;
                Dictionary<string, object> root = ser.Deserialize<Dictionary<string, object>>(json);
                IEnumerable items = root != null && root.ContainsKey("items") ? (root["items"] as IEnumerable) : null;
                if (items == null) return list;

                List<Action> fetches = new List<Action>();
                foreach (object o in items)
                {
                    Dictionary<string, object> repo = o as Dictionary<string, object>;
                    if (repo == null || !repo.ContainsKey("full_name")) continue;
                    string full = repo["full_name"].ToString();
                    string branch = repo.ContainsKey("default_branch") && repo["default_branch"] != null ? repo["default_branch"].ToString() : "main";
                    string desc = repo.ContainsKey("description") && repo["description"] != null ? repo["description"].ToString() : "";
                    fetches.Add(delegate()
                    {
                        string readme = "";
                        try { readme = HttpGet("https://raw.githubusercontent.com/" + full + "/" + branch + "/README.md", 4500); } catch { }
                        string combined = Regex.Replace(desc + "\n" + Regex.Replace(readme, @"<[^>]+>", " "), @"\s+", " ").Trim();
                        if (combined.Length > 140)
                        {
                            if (combined.Length > 3000) combined = combined.Substring(0, 3000);
                            lock (lLock) { list.Add(MakeItem("GITHUB", query, full, "https://github.com/" + full, combined)); }
                        }
                    });
                }
                RunParallelActions(fetches, 5500);
            }
            catch { }
            return list;
        }

        private static List<ResearchFactItem> FetchArxivPapers(string query, int limit)
        {
            List<ResearchFactItem> list = new List<ResearchFactItem>();
            try
            {
                string xml = HttpGet("https://export.arxiv.org/api/query?search_query=all:" + Uri.EscapeDataString(query) + "&max_results=" + limit, 6000);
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
                        if (abs.Length > 120) list.Add(MakeItem("ARXIV", query, title, mi.Success ? mi.Groups[1].Value.Trim() : "https://arxiv.org", abs.Length > 2600 ? abs.Substring(0, 2600) : abs));
                    }
                }
            }
            catch { }
            return list;
        }

        private static List<ResearchFactItem> FetchHackerNewsParallel(string query, int limit)
        {
            List<ResearchFactItem> list = new List<ResearchFactItem>();
            object lLock = new object();
            try
            {
                string json = HttpGet("https://hn.algolia.com/api/v1/search?query=" + Uri.EscapeDataString(query) + "&tags=story&hitsPerPage=" + limit, 5000);
                JavaScriptSerializer ser = new JavaScriptSerializer();
                Dictionary<string, object> root = ser.Deserialize<Dictionary<string, object>>(json);
                IEnumerable hits = root != null && root.ContainsKey("hits") ? (root["hits"] as IEnumerable) : null;
                if (hits == null) return list;

                List<Action> fetches = new List<Action>();
                foreach (object o in hits)
                {
                    Dictionary<string, object> h = o as Dictionary<string, object>;
                    if (h == null || !h.ContainsKey("title") || !h.ContainsKey("url") || h["url"] == null) continue;
                    string url = h["url"].ToString();
                    string title = h["title"].ToString();
                    if (!url.StartsWith("http")) continue;
                    fetches.Add(delegate()
                    {
                        try
                        {
                            string txt = ToolsAndMemory.StripHtml(HttpGet(url, 4200));
                            if (txt.Length > 2400) txt = txt.Substring(0, 2400);
                            if (txt.Length > 180) lock (lLock) { list.Add(MakeItem("HACKERNEWS", query, title, url, txt)); }
                        }
                        catch { }
                    });
                }
                RunParallelActions(fetches, 5000);
            }
            catch { }
            return list;
        }

        private static List<ResearchFactItem> FetchRedditDiscussions(string query, int limit)
        {
            List<ResearchFactItem> list = new List<ResearchFactItem>();
            try
            {
                string json = HttpGet("https://old.reddit.com/search.json?q=" + Uri.EscapeDataString(query) + "&sort=relevance&limit=" + limit, 5500);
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
                            if (body.Length > 2600) body = body.Substring(0, 2600);
                            list.Add(MakeItem("REDDIT", query, sub + title, perm, body));
                        }
                    }
                }
            }
            catch { }
            return list;
        }

        private static List<ResearchFactItem> FetchDevToParallel(string query, int limit)
        {
            List<ResearchFactItem> list = new List<ResearchFactItem>();
            object lLock = new object();
            try
            {
                string tag = Regex.Replace(query.Split(' ')[0].ToLowerInvariant(), @"[^a-z0-9]", "");
                if (string.IsNullOrEmpty(tag)) tag = "programming";
                string json = HttpGet("https://dev.to/api/articles?tag=" + Uri.EscapeDataString(tag) + "&per_page=" + limit, 5500);
                JavaScriptSerializer ser = new JavaScriptSerializer(); ser.MaxJsonLength = 10 * 1024 * 1024;
                IEnumerable arr = ser.Deserialize<object>(json) as IEnumerable;
                if (arr == null) return list;

                List<Action> fetches = new List<Action>();
                foreach (object o in arr)
                {
                    Dictionary<string, object> a = o as Dictionary<string, object>;
                    if (a == null || !a.ContainsKey("url") || a["url"] == null) continue;
                    string url = a["url"].ToString();
                    string title = a.ContainsKey("title") && a["title"] != null ? a["title"].ToString() : url;
                    fetches.Add(delegate()
                    {
                        try
                        {
                            string txt = ToolsAndMemory.StripHtml(HttpGet(url, 4200));
                            if (txt.Length > 2600) txt = txt.Substring(0, 2600);
                            if (txt.Length > 180) lock (lLock) { list.Add(MakeItem("DEVTO", query, title, url, txt)); }
                        }
                        catch { }
                    });
                }
                RunParallelActions(fetches, 5200);
            }
            catch { }
            return list;
        }

        private static List<ResearchFactItem> FetchCrossrefPapers(string query, int limit)
        {
            List<ResearchFactItem> list = new List<ResearchFactItem>();
            try
            {
                string json = HttpGet("https://api.crossref.org/works?query=" + Uri.EscapeDataString(query) + "&rows=" + limit, 5500);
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
                        if (abs.Length > 120) list.Add(MakeItem("CROSSREF", query, title, url, abs.Length > 2400 ? abs.Substring(0, 2400) : abs));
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
        // PHASE 2 AI FACT VERIFICATION + AUTOMATIC DEEP-DIVE CROSS-CHECK
        // -------------------------------------------------------------
        public static void VerifyAndDeepDiveItem(ResearchFactItem item, string domain, bool teacherReady, bool useWiki, bool useSO, bool useWeb)
        {
            item.Status = "VERIFYING";
            if (!teacherReady)
            {
                int sc = ComputeFastQualityScore(item);
                item.AccuracyScore = sc;
                item.Status = sc >= MinAccuracyThreshold ? "VERIFIED" : "REJECTED";
                item.VerifyReason = "Heuristic check (local AI model not loaded).";
                BuildAutoDistilledQA(item, domain);
                return;
            }

            string vPrompt =
                "You are a strict Technical Fact-Checker confirming whether scraped web knowledge for '" + domain + "' is TRUE or FALSE.\n" +
                "SOURCE: " + item.SourceType + " (" + item.Url + ")\nTITLE: " + item.Title + "\nCONTENT:\n" + item.Snippet + "\n\n" +
                "Confirm factual truth (0-100). If NOT completely certain, set VERDICT: UNCERTAIN and provide a DEEPDIVE_QUERY.\n" +
                "Respond STRICTLY with:\nSCORE: <0-100>\nVERDICT: <VERIFIED or UNCERTAIN or REJECTED>\nREASON: <1 sentence>\nDEEPDIVE_QUERY: <query or NONE>\nQA_Q: <training question>\nQA_A: <verified accurate answer>";

            ParseVerificationReply(item, RunTeacherSingle(vPrompt, 420));

            if (item.Status == "UNCERTAIN" || (item.AccuracyScore >= 40 && item.AccuracyScore < MinAccuracyThreshold && item.Status != "REJECTED"))
            {
                item.Status = "DEEP-DIVING";
                item.DidDeepDive = true;
                string ddQuery = !string.IsNullOrEmpty(item.DeepDiveQuery) && !item.DeepDiveQuery.Equals("NONE", StringComparison.OrdinalIgnoreCase)
                    ? item.DeepDiveQuery : (item.Title + " verification facts");
                item.DeepDiveQuery = ddQuery;

                StringBuilder evidence = new StringBuilder();
                List<ResearchFactItem> cross = new List<ResearchFactItem>();
                if (useWiki) cross.AddRange(FetchMediaWikiBatch("https://en.wikipedia.org/w/api.php", "WIKI", "https://en.wikipedia.org/wiki/", ddQuery, 2));
                if (useSO) cross.AddRange(FetchStackOverflow(ddQuery, 2));
                if (useWeb || cross.Count < 2) cross.AddRange(FetchWebArticlesParallel(ddQuery, 2));

                for (int c = 0; c < cross.Count && c < 3; c++)
                {
                    if (cross[c].Url.Equals(item.Url, StringComparison.OrdinalIgnoreCase)) continue;
                    string sn = cross[c].Snippet.Length > 700 ? cross[c].Snippet.Substring(0, 700) : cross[c].Snippet;
                    evidence.AppendLine("[" + cross[c].SourceType + " | " + cross[c].Url + "]: " + sn);
                }
                item.DeepDiveEvidence = evidence.Length > 0 ? evidence.ToString() : "(No independent corroborating source found online.)";

                string ddPrompt =
                    "DEEP-DIVE TRUTH CHECK:\nORIGINAL (" + item.SourceType + "): " + item.Title + "\n" +
                    item.Snippet.Substring(0, Math.Min(900, item.Snippet.Length)) + "\n\nINDEPENDENT EVIDENCE:\n" + item.DeepDiveEvidence + "\n\n" +
                    "FINAL verdict:\nSCORE: <0-100>\nVERDICT: <VERIFIED or REJECTED>\nREASON: <1 sentence>\nQA_Q: <refined question>\nQA_A: <verified answer>";

                ParseVerificationReply(item, RunTeacherSingle(ddPrompt, 420));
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
            string[] lines;
            lock (FileAppendLock) { lines = File.ReadAllLines(VerifiedDatasetPath, Encoding.UTF8); }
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
            lock (FileAppendLock) { File.WriteAllText(VerifiedDatasetPath, sb.ToString(), Encoding.UTF8); }
        }
    }
}
