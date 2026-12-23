using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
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

    public class BulkDatasetSource
    {
        public string Tag;
        public string DatasetId;
        public string Config;
        public string Split;
        public int NextOffset;
        public int MaxOffset;
        public bool Resolved;

        public BulkDatasetSource(string tag, string dsId, string cfg, string split, int maxOff)
        {
            Tag = tag; DatasetId = dsId; Config = cfg; Split = split; MaxOffset = maxOff;
            NextOffset = 0; Resolved = false;
        }
    }

    public static class ResearchEngine
    {
        public static string SortedKnowledgeDir { get { return Path.Combine(ToolsAndMemory.KnowledgeDir, "sorted-knowledge"); } }
        public static string ResearchDir { get { return Path.Combine(SortedKnowledgeDir, "web"); } }
        public static string ImportedKnowledgeDir { get { return Path.Combine(SortedKnowledgeDir, "imported"); } }
        public static string InventoryPath { get { return Path.Combine(SortedKnowledgeDir, "knowledge.actufile"); } }
        public static string WebIndexPath { get { return Path.Combine(ResearchDir, "knowledge_fts.db"); } }
        public static string ScrapedDocsDir { get { return Path.Combine(ResearchDir, "Scraped"); } }
        public static string VerifiedDatasetPath { get { return Path.Combine(ResearchDir, "verified_dataset.jsonl"); } }
        public static string PendingVerifyPath { get { return Path.Combine(ResearchDir, "pending_verify.jsonl"); } }
        private static string VerificationBatchPath { get { return Path.Combine(ResearchDir, "pending_verify.inflight.jsonl"); } }
        private static string WebPassageIndex { get { return Path.Combine(ResearchDir, "web_passages_seen.txt"); } }
        public static string FeedCachePath { get { return Path.Combine(ResearchDir, "live_feed.json"); } }

        private static readonly object SyncLock = new object();
        private static readonly object DiskWriteLock = new object();
        private static readonly object TeacherLock = new object();
        private static readonly object WebLookupLock = new object();
        private static readonly HashSet<string> SeenWebPages = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static int _verifyNow;
        public static bool CanVerifyDuringScrape { get; private set; }
        public static bool IsFocusedWebRun { get; private set; }
        public static void QueueVerificationNow() { Interlocked.Exchange(ref _verifyNow, 1); }

        private static readonly SemaphoreSlim SearchSlots = new SemaphoreSlim(2);
        private static readonly SemaphoreSlim PageSlots = new SemaphoreSlim(8);
        private static readonly SemaphoreSlim[] HostSlots = new SemaphoreSlim[] {
            new SemaphoreSlim(2), new SemaphoreSlim(2), new SemaphoreSlim(2), new SemaphoreSlim(2),
            new SemaphoreSlim(2), new SemaphoreSlim(2), new SemaphoreSlim(2), new SemaphoreSlim(2)
        };
        private static readonly object BulkCursorLock = new object();

        // Ring-capped UI feed (keeps newest 600 items in RAM for smooth WPF UI while unlimited docs stream to disk!)
        private static List<ResearchFactItem> LiveFeed = new List<ResearchFactItem>();
        private static Queue<string> QueryQueue = new Queue<string>();
        private static HashSet<string> SeenKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static HashSet<string> SeenQueries = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // Buffered Sharded Disk Writers (eliminates Windows Defender single-file overhead -> enables 100-400+ docs/sec!)
        private static StringBuilder ShardBuffer = new StringBuilder(262144);
        private static StringBuilder JsonlBuffer = new StringBuilder(262144);
        private static int ShardItemCount = 0;
        private static int CurrentShardIndex = 1;
        private static string CurrentShardDomain = "World";
        private static DateTime LastBufferFlushUtc = DateTime.MinValue;

        public static volatile bool IsRunning = false;
        public static volatile bool IsPaused = false;
        private static volatile bool StopRequested = false;
        private static Process ActiveMachProc = null;
        private static Process ActiveVerifyProc = null;
        private static int _verifyEtaSec = 0;
        private static double _verifyDps = 0;
        private static readonly object PendingFileLock = new object();
        private static int _machDocs = 0;
        private static long _machBytes = 0;
        private static double _machDps = 0;
        private static double _machMbs = 0;

        public static string CurrentPhase = "IDLE";
        public static string CurrentActivity = "Idle. Enable Bulk 100-Row Streams + 24-48 Threads for 50-200+ English docs/sec!";
        public static string ActiveDomain = "";
        public static string ScrapeMode = "scrape_then_verify"; // "scrape_then_verify", "turbo_auto", "live_verify"
        public static bool AutoAcceptKnowledge = true;
        public static bool UnlimitedUntilTimeLimit = true;
        public static bool OmniscientWorldMode = true;
        public static bool EnforceEnglishOnly = true;
        public static bool UseBulkHighSpeedStreams = true;
        public static bool UseCommonCrawlWet = true;
        public static string TargetSeedUrls = "";
        public static bool FollowOutboundLinks = true;
        public static int MaxDownloadMbps = 300;
        public static int MaxUploadMbps = 30;
        private static double _machMbps = 0;
        public static double LiveMbps = 0;
        public static int ParallelWorkers = 24;
        public static int MinAccuracyThreshold = 75;

        public static int MaxItemsToScrape = 0;
        public static int ScrapeMinutesBudget = 15;
        public static int MaxStorageCapMb = 2000;
        public static int ElapsedSeconds = 0;
        public static int RemainingSeconds = 0;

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
        public static double DocsPerSecond = 0;
        public static double DocsPerMinute = 0;
        public static double KbPerSecond = 0;

        public static int StatHarvested = 0;
        public static int StatVerified = 0;
        public static int StatDeepDives = 0;
        public static int StatRejected = 0;
        public static int StatPending = 0;

        // 6 Free Non-Gated 100-Row-Per-Request English Knowledge Streams (Hugging Face Dataset Viewer API -- ZERO Account!)
        private static readonly BulkDatasetSource[] BulkSources = new BulkDatasetSource[]
        {
            new BulkDatasetSource("FINEWEB-EDU", "HuggingFaceFW/fineweb-edu", "sample-10BT", "train", 5000000),
            new BulkDatasetSource("WIKI-BULK",   "wikimedia/wikipedia",       "20231101.en", "train", 5000000),
            new BulkDatasetSource("COSMOPEDIA",  "HuggingFaceTB/cosmopedia",  "web_samples_v2", "train", 5000000),
            new BulkDatasetSource("OPENORCA",    "Open-Orca/OpenOrca",        "default",     "train", 3000000),
            new BulkDatasetSource("ALPACA-EN",   "yahma/alpaca-cleaned",      "default",     "train", 50000),
            new BulkDatasetSource("CODE-ALPACA", "sahil2801/CodeAlpaca-20k",  "default",     "train", 19000)
        };
        private static int _bulkRoundRobin = 0;
        private static int _openAlexPage = 1;

        private static readonly string[] WorldDomains = new string[]
        {
            "physics quantum mechanics relativity",
            "computer science algorithms software engineering",
            "mathematics calculus linear algebra logic",
            "world history ancient civilizations modern history",
            "human biology medicine anatomy genetics",
            "computer hardware GPU architecture electronics",
            "astronomy astrophysics space exploration cosmology",
            "chemistry organic inorganic molecular science",
            "philosophy ethics epistemology critical thinking",
            "psychology neuroscience cognition memory learning",
            "economics finance macroeconomics markets",
            "English language grammar writing rhetoric literature",
            "geography earth science geology oceanography",
            "constitutional law civics international relations",
            "cybersecurity cryptography networking protocols",
            "artificial intelligence neural networks machine learning",
            "music theory art history cinema architecture",
            "mechanical engineering robotics aerospace",
            "renewable energy climate science ecology",
            "nutrition exercise science human health",
            "practical skills woodworking cooking gardening",
            "world cultures linguistics anthropology mythology",
            "game theory probability statistics decision science",
            "operating systems Linux Windows compilers databases"
        };

        private static readonly string[] EnglishStopWords = new string[]
        {
            " the ", " and ", " of ", " to ", " in ", " is ", " that ", " for ", " with ", " as ", " are ", " was ", " from ", " this "
        };

        public static void InitDirs()
        {
            ToolsAndMemory.InitDirs();
            Directory.CreateDirectory(ScrapedDocsDir);
            MigrateLegacyKnowledge();
            LoadFeedFromDisk();
            try
            {
                if (File.Exists(WebPassageIndex))
                    lock (SyncLock)
                        foreach (string url in File.ReadLines(WebPassageIndex).Take(250000))
                            if (!string.IsNullOrWhiteSpace(url)) SeenKeys.Add(url);
            }
            catch (IOException) { }
            RefreshStorageMetricsFull();
        }

        // The feed is capped for UI performance. Corpus counts come from complete JSONL records on disk.
        private sealed class JsonlTally
        {
            private long offset;
            private long count;
            private DateTime created;
            private DateTime modified;

            public void Reset() { offset = count = 0; created = modified = DateTime.MinValue; }

            public long Read(string path)
            {
                FileInfo info = new FileInfo(path);
                if (!info.Exists)
                {
                    offset = count = 0;
                    return 0;
                }
                DateTime stamp = info.LastWriteTimeUtc;
                DateTime creation = info.CreationTimeUtc;
                if (offset == info.Length && modified == stamp && created == creation) return count;
                using (FileStream file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    long length = file.Length;
                    bool append = created == creation && length > offset;
                    long newCount = append ? count : 0;
                    file.Position = append ? offset : 0;
                    byte[] chunk = new byte[65536];
                    while (file.Position < length)
                    {
                        int read = file.Read(chunk, 0, (int)Math.Min(chunk.Length, length - file.Position));
                        if (read == 0) break;
                        for (int i = 0; i < read; i++)
                            if (chunk[i] == 10) newCount++;
                    }
                    offset = file.Position;
                    count = newCount;
                    created = creation;
                    modified = stamp;
                    return count;
                }
            }
        }

        public static readonly string[] PublicPackKeys =
            { "", "wikipedia", "code-bulk", "image-guides", "coding", "general", "languages", "code-alpaca" };
        private static readonly string[] PublicPackFolders =
            { "mixed", "wikipedia", "code-bulk", "image-guides", "coding", "general-english", "rosetta-code", "code-alpaca" };
        private static readonly string[] PublicPackFiles =
            { "public_training.jsonl", "public_wikipedia.jsonl", "public_code_bulk.jsonl", "public_image_guides.jsonl",
                "training.jsonl", "training.jsonl", "training.jsonl", "training.jsonl" };

        public static IEnumerable<string> SelectedPublicPacks(string selection)
        {
            if (selection == "all") return PublicPackKeys.Select(PublicPackPath);
            if (string.IsNullOrEmpty(selection))
                return new[] { "", "coding", "general", "languages", "code-alpaca" }.Select(PublicPackPath);
            return new[] { PublicPackPath(selection) };
        }
        public static string PublicPackPath(string pack)
        {
            int index = Array.IndexOf(PublicPackKeys, pack ?? "");
            if (index < 0) index = 0;
            return Path.Combine(SortedKnowledgeDir, Path.Combine("public", PublicPackFolders[index], PublicPackFiles[index]));
        }

        private static readonly JsonlTally[] PublicTallies =
            PublicPackKeys.Select(key => new JsonlTally()).ToArray();
        private static long _publicPairs = -1;
        private static long _totalRecords = -1;
        private static long[] publicCounts;
        public static long PublicPairs { get { return Interlocked.Read(ref _publicPairs); } }
        public static long TotalRecords { get { return Interlocked.Read(ref _totalRecords); } }

        public static long GetPublicPackCount(string key)
        {
            long[] counts = publicCounts;
            int index = Array.IndexOf(PublicPackKeys, key ?? "");
            return counts == null || index < 0 ? -1 : counts[index];
        }

        private static void MigrateLegacyKnowledge()
        {
            string oldFallback = Path.Combine(LlamaEngine.AppDataDir, "knowledge");
            bool installed = File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "actu-install.marker"));
            string[] roots = installed ? new[] { ToolsAndMemory.KnowledgeDir, oldFallback } : new[] { ToolsAndMemory.KnowledgeDir };
            foreach (string root in roots.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (!Directory.Exists(root)) continue;
                foreach (string name in new[] { "verified_dataset.jsonl", "pending_verify.jsonl", "pending_verify.inflight.jsonl",
                    "web_passages_seen.txt", "live_feed.json", "knowledge_fts.db", "knowledge_fts.db-wal",
                    "knowledge_fts.db-shm", "knowledge_fts.db-journal" })
                    MoveLegacyFile(Path.Combine(root, name), Path.Combine(ResearchDir, name));
                for (int i = 0; i < 4; i++)
                {
                    string source = Path.Combine(root, PublicPackFiles[i]);
                    string destination = PublicPackPath(PublicPackKeys[i]);
                    bool conflicting = File.Exists(source) && File.Exists(destination);
                    foreach (string suffix in new[] { "", ".chat.sqlite", ".chat.sqlite-wal", ".chat.sqlite-shm",
                        ".chat.sqlite-journal", ".index.sqlite", ".index.sqlite-wal", ".index.sqlite-shm", ".index.sqlite-journal" })
                    {
                        if (conflicting && suffix.Length > 0 && File.Exists(source + suffix))
                            File.Move(source + suffix, RecoveryPath(Path.GetFileName(source + suffix)));
                        else MoveLegacyFile(source + suffix, destination + suffix);
                    }
                }
                string oldDocs = Path.Combine(root, "Scraped");
                if (Directory.Exists(oldDocs))
                    MoveLegacyDirectory(oldDocs, ScrapedDocsDir);
                Directory.CreateDirectory(ImportedKnowledgeDir);
                foreach (string directory in Directory.GetDirectories(root))
                    if (!string.Equals(Path.GetFileName(directory), "sorted-knowledge", StringComparison.OrdinalIgnoreCase))
                        MoveLegacyDirectory(directory, Path.Combine(ImportedKnowledgeDir, Path.GetFileName(directory)));
            }
        }

        private static string RecoveryPath(string name)
        {
            string folder = Path.Combine(SortedKnowledgeDir, "legacy-recovery");
            Directory.CreateDirectory(folder);
            return Path.Combine(folder, Guid.NewGuid().ToString("N") + "-" + name);
        }

        private static void MoveLegacyDirectory(string source, string destination)
        {
            if (Directory.Exists(destination) && !Directory.EnumerateFileSystemEntries(destination).Any())
                Directory.Delete(destination);
            Directory.Move(source, Directory.Exists(destination) ? RecoveryPath(Path.GetFileName(source)) : destination);
        }

        private static void MoveLegacyFile(string source, string destination)
        {
            if (!File.Exists(source)) return;
            Directory.CreateDirectory(Path.GetDirectoryName(destination));
            File.Move(source, File.Exists(destination) ? RecoveryPath(Path.GetFileName(source)) : destination);
        }

        private static void WriteInventory(long verified, long pending, long[] counts)
        {
            var entries = new Dictionary<string, long> { { "verified-web", verified }, { "pending-web", pending } };
            for (int i = 0; i < PublicPackKeys.Length; i++) entries.Add("public/" + PublicPackFolders[i], counts[i]);
            Directory.CreateDirectory(SortedKnowledgeDir);
            string json = new JavaScriptSerializer().Serialize(new
            {
                kind = "knowledge-inventory", version = 1, total = verified + pending + counts.Sum(),
                trainingReady = verified + counts.Sum(), counts = entries
            });
            if (File.Exists(InventoryPath) && File.ReadAllText(InventoryPath) == json) return;
            string temporary = InventoryPath + ".tmp";
            File.WriteAllText(temporary, json, new UTF8Encoding(false));
            if (File.Exists(InventoryPath)) File.Replace(temporary, InventoryPath, null);
            else File.Move(temporary, InventoryPath);
        }

        private static readonly JsonlTally SavedTally = new JsonlTally();
        private static readonly JsonlTally PendingTally = new JsonlTally();
        private static readonly JsonlTally InflightTally = new JsonlTally();
        private static long _savedPairs = -1, _queuedDocs = -1;
        public static long SavedPairs { get { return Interlocked.Read(ref _savedPairs); } }
        public static long QueuedDocs { get { return Interlocked.Read(ref _queuedDocs); } }

        public static void RefreshCorpusCounts()
        {
            lock (SavedTally)
            {
                try
                {
                    long[] counts = PublicPackKeys.Select((key, i) => PublicTallies[i].Read(PublicPackPath(key))).ToArray();
                    long verified = SavedTally.Read(VerifiedDatasetPath);
                    long pending = PendingTally.Read(PendingVerifyPath) + InflightTally.Read(VerificationBatchPath);
                    long publicTotal = counts.Sum();
                    publicCounts = counts;
                    Interlocked.Exchange(ref _publicPairs, publicTotal);
                    Interlocked.Exchange(ref _savedPairs, verified);
                    Interlocked.Exchange(ref _queuedDocs, pending);
                    Interlocked.Exchange(ref _totalRecords, publicTotal + verified + pending);
                    WriteInventory(verified, pending, counts);
                }
                catch (IOException) { } // Retry on the next refresh if the verifier rotates its queue.
                catch (UnauthorizedAccessException) { }
            }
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

        public static bool IsFluentEnglish(string text)
        {
            if (string.IsNullOrEmpty(text) || text.Length < 90) return false;
            int asciiLetters = 0, nonAscii = 0;
            int checkLen = Math.Min(800, text.Length);
            for (int i = 0; i < checkLen; i++)
            {
                char c = text[i];
                if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z')) asciiLetters++;
                else if (c > 127) nonAscii++;
            }
            if (asciiLetters < checkLen * 0.42) return false;
            if (nonAscii > checkLen * 0.09) return false;

            string low = " " + text.Substring(0, checkLen).ToLowerInvariant() + " ";
            int stopHits = 0;
            for (int i = 0; i < EnglishStopWords.Length; i++)
            {
                if (low.Contains(EnglishStopWords[i])) { stopHits++; if (stopHits >= 3) return true; }
            }
            return stopHits >= 2;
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
                JavaScriptSerializer ser = new JavaScriptSerializer(); ser.MaxJsonLength = 50 * 1024 * 1024;
                List<ResearchFactItem> items = ser.Deserialize<List<ResearchFactItem>>(File.ReadAllText(FeedCachePath, Encoding.UTF8));
                if (items != null)
                {
                    lock (SyncLock)
                    {
                        LiveFeed = items;
                        StatHarvested = items.Count;
                        StatVerified = 0; StatDeepDives = 0; StatRejected = 0; StatPending = 0;
                        for (int i = 0; i < items.Count; i++)
                        {
                            if (items[i].Status == "VERIFIED") StatVerified++;
                            else if (items[i].Status == "REJECTED") StatRejected++;
                            else StatPending++;
                            if (items[i].DidDeepDive) StatDeepDives++;
                            if (!string.IsNullOrEmpty(items[i].Title)) SeenKeys.Add(items[i].Title);
                        }
                    }
                }
            }
            catch { }
        }

        private static void SaveFeedToDiskThrottled(bool force)
        {
            FlushDiskBuffers(force);
            if (!force && (DateTime.UtcNow - _lastFeedFlushUtc).TotalSeconds < 3.5) return;
            _lastFeedFlushUtc = DateTime.UtcNow;
            try
            {
                Directory.CreateDirectory(ResearchDir);
                JavaScriptSerializer ser = new JavaScriptSerializer(); ser.MaxJsonLength = 50 * 1024 * 1024;
                List<ResearchFactItem> snap;
                lock (SyncLock)
                {
                    int start = Math.Max(0, LiveFeed.Count - 400);
                    snap = LiveFeed.GetRange(start, LiveFeed.Count - start);
                }
                File.WriteAllText(FeedCachePath, ser.Serialize(snap), Encoding.UTF8);
                if ((DateTime.UtcNow - _lastDiskCheckUtc).TotalSeconds > 12)
                {
                    DriveFreeGb = ToolsAndMemory.GetDriveFreeGb(ResearchDir);
                    _lastDiskCheckUtc = DateTime.UtcNow;
                }
            }
            catch { }
        }

        // HIGH-SPEED BUFFERED SHARDED WRITER (Zero Windows Defender single-file stall!)
        private static void QueueVerifiedForDiskWrite(ResearchFactItem item, string domain)
        {
            JavaScriptSerializer ser = new JavaScriptSerializer();
            string jsonLine = "";
            if (!string.IsNullOrEmpty(item.DistilledQuestion) && !string.IsNullOrEmpty(item.DistilledAnswer))
            {
                Dictionary<string, object> row = new Dictionary<string, object>
                {
                    { "instruction", item.DistilledQuestion },
                    { "output", item.DistilledAnswer },
                    { "source", item.SourceType + " | " + item.Url },
                    { "accuracy", item.AccuracyScore }
                };
                jsonLine = ser.Serialize(row);
            }

            StringBuilder entry = new StringBuilder();
            entry.AppendLine("======================================================================");
            entry.AppendLine("TITLE  : " + item.Title);
            entry.AppendLine("SOURCE : " + item.SourceType + " (" + item.AccuracyScore + "%) | TOPIC: " + item.Topic);
            entry.AppendLine("URL    : " + item.Url);
            entry.AppendLine(item.Snippet);
            if (!string.IsNullOrEmpty(item.DistilledQuestion))
            {
                entry.AppendLine("Q: " + item.DistilledQuestion);
                entry.AppendLine("A: " + item.DistilledAnswer);
            }
            entry.AppendLine("");
            string entryStr = entry.ToString();
            item.ByteSize = Encoding.UTF8.GetByteCount(entryStr);

            bool shouldFlush = false;
            lock (DiskWriteLock)
            {
                CurrentShardDomain = OmniscientWorldMode ? "World_English_Bulk" : ToolsAndMemory.Sanitize(string.IsNullOrEmpty(domain) ? "General" : domain);
                ShardBuffer.Append(entryStr);
                ShardItemCount++;
                if (!string.IsNullOrEmpty(jsonLine)) JsonlBuffer.AppendLine(jsonLine);

                string shardFileName = "shard_" + CurrentShardIndex.ToString("D4") + ".txt";
                item.SavedFilePath = Path.Combine(Path.Combine(ScrapedDocsDir, CurrentShardDomain), shardFileName);

                Interlocked.Add(ref _totalScrapedBytes, item.ByteSize);
                Interlocked.Add(ref _sessionBytes, item.ByteSize);

                if (ShardBuffer.Length >= 196608 || ShardItemCount >= 250 || (DateTime.UtcNow - LastBufferFlushUtc).TotalSeconds >= 1.5)
                    shouldFlush = true;
            }
            if (shouldFlush) FlushDiskBuffers(false);
        }

        private static void FlushDiskBuffers(bool force)
        {
            string shardText = "";
            string jsonlText = "";
            string targetShardPath = "";
            bool newShardCreated = false;

            lock (DiskWriteLock)
            {
                if (!force && ShardBuffer.Length == 0 && JsonlBuffer.Length == 0) return;
                if (ShardBuffer.Length > 0)
                {
                    string domDir = Path.Combine(ScrapedDocsDir, CurrentShardDomain);
                    Directory.CreateDirectory(domDir);
                    targetShardPath = Path.Combine(domDir, "shard_" + CurrentShardIndex.ToString("D4") + ".txt");
                    newShardCreated = !File.Exists(targetShardPath);
                    shardText = ShardBuffer.ToString();
                    ShardBuffer.Length = 0;

                    // Rotate to next shard every 250 docs or ~1 MB so every shard stays clean and readable!
                    if (ShardItemCount >= 250)
                    {
                        CurrentShardIndex++;
                        ShardItemCount = 0;
                    }
                }
                if (JsonlBuffer.Length > 0)
                {
                    jsonlText = JsonlBuffer.ToString();
                    JsonlBuffer.Length = 0;
                }
                LastBufferFlushUtc = DateTime.UtcNow;
            }

            try
            {
                if (!string.IsNullOrEmpty(shardText) && !string.IsNullOrEmpty(targetShardPath))
                {
                    File.AppendAllText(targetShardPath, shardText, Encoding.UTF8);
                    if (newShardCreated) Interlocked.Increment(ref _totalSavedFiles);
                }
                if (!string.IsNullOrEmpty(jsonlText))
                {
                    File.AppendAllText(VerifiedDatasetPath, jsonlText, Encoding.UTF8);
                }
            }
            catch { }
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
                double timePct = ScrapeMinutesBudget > 0 ? (ElapsedSeconds / (double)(ScrapeMinutesBudget * 60)) * 100.0 : 0;
                double itemPct = (!UnlimitedUntilTimeLimit && MaxItemsToScrape > 0) ? (_sessionScraped / (double)MaxItemsToScrape) * 100.0 : 0;
                progPct = Math.Min(100.0, Math.Max(itemPct, timePct));
            }
            else if (CurrentPhase == "DONE") progPct = 100.0;

            lock (SyncLock)
            {
                List<ResearchFactItem> latest = new List<ResearchFactItem>();
                for (int i = LiveFeed.Count - 1; i >= 0 && latest.Count < 45; i--) latest.Add(LiveFeed[i]);
                return new Dictionary<string, object>
                {
                    { "running", IsRunning }, { "paused", IsPaused }, { "phase", CurrentPhase },
                    { "activity", CurrentActivity }, { "domain", ActiveDomain }, { "knowledge_dir", ResearchDir },
                    { "queue_count", QueryQueue.Count }, { "harvested", StatHarvested }, { "verified", StatVerified },
                    { "pending", StatPending }, { "deep_dives", StatDeepDives }, { "rejected", StatRejected },
                    { "session_scraped", Interlocked.CompareExchange(ref _sessionScraped, 0, 0) + Interlocked.CompareExchange(ref _machDocs, 0, 0) }, { "unlimited", UnlimitedUntilTimeLimit }, { "max_items", MaxItemsToScrape },
                    { "verify_done", _sessionVerifyDone }, { "verify_total", _sessionVerifyTotal },
                    { "saved_files", TotalSavedFiles }, { "used_mb", usedMb }, { "cap_mb", capMb },
                    { "rem_mb", remMb }, { "cap_pct", capPct }, { "drive_free_gb", DriveFreeGb },
                    { "elapsed_sec", ElapsedSeconds }, { "rem_sec", RemainingSeconds }, { "prog_pct", progPct },
                    { "docs_per_sec", Math.Round(CurrentPhase == "AI_VERIFYING" ? _verifyDps : DocsPerSecond, 1) }, { "docs_per_min", Math.Round(DocsPerMinute, 1) }, { "verify_eta_sec", _verifyEtaSec },
                    { "kb_per_sec", Math.Round(KbPerSecond, 1) }, { "live_mbps", Math.Round(LiveMbps, 1) }, { "items", latest }
                };
            }
        }

        public static void InjectTopic(string topic)
        {
            if (string.IsNullOrEmpty(topic)) return;
            string q = topic.Trim();
            if (q.Length < 2) return;
            lock (SyncLock) { if (!SeenQueries.Contains(q)) { SeenQueries.Add(q); QueryQueue.Enqueue(q); } }
            CurrentActivity = "Queued custom research angle: '" + q + "'";
        }

        public static int AcceptAllPending()
        {
            int accepted = 0;
            List<ResearchFactItem> toSave = new List<ResearchFactItem>();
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
                        toSave.Add(it);
                        accepted++;
                    }
                }
                StatVerified += accepted;
                StatPending = Math.Max(0, StatPending - accepted);
            }
            for (int i = 0; i < toSave.Count; i++) QueueVerifiedForDiskWrite(toSave[i], ActiveDomain);
            FlushDiskBuffers(true);
            SaveFeedToDiskThrottled(true);
            return accepted;
        }

        public static string ExportMarkdownReport()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("# ACTU Verified English Knowledge Report");
            sb.AppendLine("Generated: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + " | Domain: " + ActiveDomain);
            sb.AppendLine("Folder: " + ResearchDir + " | Verified Total: " + StatVerified + " | Size: " + Math.Round(TotalScrapedBytes / (1024.0 * 1024.0), 2) + " MB");
            sb.AppendLine("");
            List<ResearchFactItem> snap;
            lock (SyncLock) { snap = new List<ResearchFactItem>(LiveFeed); }
            for (int i = 0; i < snap.Count; i++)
            {
                ResearchFactItem it = snap[i];
                if (it.Status != "VERIFIED") continue;
                sb.AppendLine("## [" + it.SourceType + " " + it.AccuracyScore + "%] " + it.Title);
                sb.AppendLine("- **URL:** " + it.Url);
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
            if (IsRunning) throw new InvalidOperationException("Stop the scraper and wait for it to finish before clearing data.");
            lock (SyncLock)
            {
                LiveFeed.Clear(); QueryQueue.Clear(); SeenKeys.Clear(); SeenQueries.Clear();
                StatHarvested = 0; StatVerified = 0; StatDeepDives = 0; StatRejected = 0; StatPending = 0;
            }
            lock (DiskWriteLock) { ShardBuffer.Length = 0; JsonlBuffer.Length = 0; ShardItemCount = 0; CurrentShardIndex = 1; }
            if (Directory.Exists(ScrapedDocsDir)) Directory.Delete(ScrapedDocsDir, true);
            Directory.CreateDirectory(ScrapedDocsDir);
            foreach (string path in new[] { VerifiedDatasetPath, PendingVerifyPath, VerificationBatchPath, FeedCachePath, WebPassageIndex,
                Path.Combine(ResearchDir, "knowledge_fts.db"), Path.Combine(ResearchDir, "knowledge_fts.db-wal"),
                Path.Combine(ResearchDir, "knowledge_fts.db-shm"), Path.Combine(ResearchDir, "knowledge_fts.db-journal") })
                File.Delete(path);
            RefreshStorageMetricsFull();
            RefreshCorpusCounts();
            CurrentPhase = "IDLE";
            CurrentActivity = "Knowledge folder cleared.";
        }

        public static void Stop() { StopRequested = true; IsPaused = false; try { if (ActiveMachProc != null && !ActiveMachProc.HasExited) ActiveMachProc.Kill(); } catch { } ActiveMachProc = null; try { if (ActiveVerifyProc != null && !ActiveVerifyProc.HasExited) ActiveVerifyProc.Kill(); } catch { } ActiveVerifyProc = null; }
        public static void SetPaused(bool p) { IsPaused = p; CurrentActivity = p ? "Paused by user." : "Resuming..."; }

        public static bool OverrideItemStatus(string id, string newStatus)
        {
            bool changed = false;
            bool newlyVerified = false;
            ResearchFactItem target = null;
            lock (SyncLock)
            {
                for (int i = 0; i < LiveFeed.Count; i++)
                {
                    if (LiveFeed[i].Id == id)
                    {
                        string old = LiveFeed[i].Status;
                        LiveFeed[i].Status = newStatus;
                        if (newStatus == "VERIFIED" && LiveFeed[i].AccuracyScore < MinAccuracyThreshold) LiveFeed[i].AccuracyScore = 95;
                        if (newStatus == "VERIFIED" && string.IsNullOrEmpty(LiveFeed[i].DistilledQuestion)) BuildAutoDistilledQA(LiveFeed[i], ActiveDomain);
                        if (old != "VERIFIED" && newStatus == "VERIFIED") { StatVerified++; newlyVerified = true; }
                        else if (old == "VERIFIED" && newStatus != "VERIFIED") StatVerified = Math.Max(0, StatVerified - 1);
                        target = LiveFeed[i];
                        changed = true;
                        break;
                    }
                }
            }
            if (changed)
            {
                if (target != null && newlyVerified) QueueVerifiedForDiskWrite(target, ActiveDomain);
                SaveFeedToDiskThrottled(true);
            }
            return changed;
        }

        public static void StartVerifyPendingOnly(string teacherFile, string teacherUrl, bool useWiki, bool useSO, bool useWeb, int gpuLayers)
        {
            if (IsRunning) return;
            IsRunning = true; IsPaused = false; StopRequested = false;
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
                    if (pending.Count == 0 && !File.Exists(PendingVerifyPath) && !File.Exists(VerificationBatchPath)) { CurrentPhase = "DONE"; CurrentActivity = "No pending items left to verify."; return; }
                    if (File.Exists(VerificationBatchPath))
                        RunPostScrapeAiVerification(null, ActiveDomain, teacherFile, teacherUrl, useWiki, useSO, useWeb, gpuLayers, VerificationBatchPath);
                    if (StopRequested) return;
                    RunPostScrapeAiVerification(pending, ActiveDomain, teacherFile, teacherUrl, useWiki, useSO, useWeb, gpuLayers);
                }
                catch (Exception ex) { CurrentActivity = "[ERROR] Verification stopped: " + ex.Message; }
                finally { IsRunning = false; IsPaused = false; SaveFeedToDiskThrottled(true); }
            }));
            th.IsBackground = true; th.Start();
        }

        public static void StartPublicDataset(string outputPath, string args, bool needsArrow, bool bulk = false, Action completed = null)
        {
            if (IsRunning) return;
            IsRunning = true;
            StopRequested = false;
            IsPaused = false;
            CurrentPhase = "PUBLIC_DATASET";
            CurrentActivity = "Preparing public dataset download...";
            Thread worker = new Thread(delegate()
            {
                try
                {
                    string python = ForgeEngine.GetTrainerPythonExe();
                    if (string.IsNullOrEmpty(python)) throw new InvalidOperationException("Set up the ACTU trainer in Hardware first.");
                    string script = Path.Combine(ForgeEngine.TrainerDir, bulk ? "bulk_curriculum.py" : "public_curriculum.py");
                    string check = needsArrow ? "import huggingface_hub, pyarrow" : "import huggingface_hub";
                    string ready = HardwareEngine.RunProcessCapture(python, "-c \"" + check + "; print('ready')\"", 15000).Trim();
                    Action<string> log = delegate(string line) { CurrentActivity = line.Trim(); };
                    Action<Process> started = delegate(Process p) { ActiveMachProc = p; if (StopRequested) p.Kill(); };
                    if (!StopRequested && ready != "ready")
                    {
                        string packages = needsArrow ? " huggingface-hub pyarrow" : " huggingface-hub";
                        if (HardwareEngine.RunProcessStreamingCancellable(python, "-m pip install" + packages, log, started) != 0 && !StopRequested)
                            throw new InvalidOperationException("Could not prepare public dataset packages.");
                    }
                    if (!StopRequested)
                    {
                        int result = HardwareEngine.RunProcessStreamingCancellable(python,
                            "\"" + script + "\" --output " + MainWindow.QuoteProcessArgument(outputPath) + args, log, started);
                        if (!StopRequested && result == 0)
                        {
                            string summary = CurrentActivity;
                            if (File.Exists(outputPath) && new FileInfo(outputPath).Length > 0)
                            {
                                string indexer = Path.Combine(ForgeEngine.TrainerDir, "fts_query.py");
                                CurrentActivity = "Preparing the Workbench search index...";
                                HardwareEngine.RunProcessStreamingCancellable(python, MainWindow.QuoteProcessArgument(indexer) +
                                    " --index-public " + MainWindow.QuoteProcessArgument(outputPath), delegate { }, started);
                                summary += " Saved to " + outputPath;
                                if (!StopRequested && completed != null) completed();
                            }
                            CurrentActivity = summary;
                        }
                        else if (!StopRequested) CurrentActivity = "Public dataset import failed. " + CurrentActivity;
                    }
                }
                catch (Exception ex) { CurrentActivity = "Public dataset import failed. " + ex.Message; }
                finally
                {
                    ActiveMachProc = null;
                    lock (SavedTally)
                        for (int i = 0; i < PublicPackKeys.Length; i++)
                            if (PublicPackPath(PublicPackKeys[i]) == outputPath) PublicTallies[i].Reset();
                    RefreshCorpusCounts();
                    if (StopRequested) CurrentActivity = "Public dataset import stopped.";
                    CurrentPhase = "DONE"; IsRunning = false;
                }
            });
            worker.IsBackground = true;
            worker.Start();
        }

        public static void StartTimedScrape(
            string broadDomain,
            string seedUrls,
            bool followOutbound,
            bool useCommonCrawl,
            int maxDownloadMbps,
            bool unlimitedItems,
            int maxItems,
            int durationMinutes,
            bool continuous, bool scheduledVerify, bool seedDataset, bool webFocused,
            int maxStorageMb,
            int workers,
            string mode,
            bool autoAccept,
            bool omniscientWorld,
            bool englishOnly,
            bool useBulkStreams,
            bool useWeb, bool useWiki, bool useWikiRand, bool useSimpleWiki,
            bool useSO, bool useGH, bool useArxiv, bool useHN,
            bool useReddit, bool useDevTo, bool useWikibooks, bool useCrossref,
            bool useBooks, bool useWikt,
            string teacherFile, string teacherUrl, int gpuLayers)
        {
            if (IsRunning) return;
            InitDirs();
            lock (SyncLock) { QueryQueue.Clear(); SeenQueries.Clear(); }
            lock (WebLookupLock) { SeenWebPages.Clear(); }

            IsRunning = true;
            IsFocusedWebRun = webFocused;
            IsPaused = false;
            StopRequested = false;
            CurrentPhase = "SCRAPING";
            RefreshStorageMetricsFull();

            string domClean = (broadDomain ?? "").Trim();
            string domLow = domClean.ToLowerInvariant();
            if ((omniscientWorld && !webFocused) || string.IsNullOrEmpty(domClean) || domLow == "everything" || domLow == "all" || domLow.Contains("everything in the world"))
            {
                OmniscientWorldMode = true;
                ActiveDomain = string.IsNullOrEmpty(domClean) ? "Everything in the World (Universal English)" : domClean;
            }
            else
            {
                OmniscientWorldMode = false;
                ActiveDomain = domClean;
            }

            UnlimitedUntilTimeLimit = unlimitedItems;
            MaxItemsToScrape = unlimitedItems ? 0 : Math.Max(5, maxItems);
            ScrapeMinutesBudget = continuous ? 0 : Math.Max(1, durationMinutes);
            MaxStorageCapMb = Math.Max(50, maxStorageMb);
            ParallelWorkers = Math.Max(4, Math.Min(48, workers));
            ScrapeMode = continuous ? "scrape_then_verify" : string.IsNullOrEmpty(mode) ? "turbo_auto" : mode;
            AutoAcceptKnowledge = autoAccept;
            CanVerifyDuringScrape = continuous && ScrapeMode == "scrape_then_verify";
            Interlocked.Exchange(ref _verifyNow, 0);
            EnforceEnglishOnly = englishOnly;
            UseBulkHighSpeedStreams = useBulkStreams && !webFocused;
            UseCommonCrawlWet = useCommonCrawl && !webFocused;
            TargetSeedUrls = (seedUrls ?? "").Trim();
            FollowOutboundLinks = followOutbound;
            MaxDownloadMbps = Math.Max(10, Math.Min(1000, maxDownloadMbps));
            ElapsedSeconds = 0;
            RemainingSeconds = ScrapeMinutesBudget * 60;
            Interlocked.Exchange(ref _sessionScraped, 0);
            Interlocked.Exchange(ref _sessionBytes, 0);
            Interlocked.Exchange(ref _sessionVerifyDone, 0);
            Interlocked.Exchange(ref _sessionVerifyTotal, 0);
            DocsPerSecond = 0; DocsPerMinute = 0; KbPerSecond = 0;
            Interlocked.Exchange(ref _machDocs, 0); Interlocked.Exchange(ref _machBytes, 0); _machDps = 0; _machMbs = 0; _machMbps = 0; LiveMbps = 0;

            // Randomize starting cursor offsets slightly so repeated runs grab fresh slices of the world!
            Random rng = new Random();
            lock (BulkCursorLock)
            {
                for (int i = 0; i < BulkSources.Length; i++)
                {
                    if (BulkSources[i].NextOffset == 0)
                        BulkSources[i].NextOffset = rng.Next(0, Math.Max(100, BulkSources[i].MaxOffset / 20)) * 100;
                }
                _openAlexPage = 1;
            }

            Thread coordinator = new Thread(new ThreadStart(delegate()
            {
                try
                {
                    if (seedDataset) AddStarterDataset();
                    RunHyperPipeline(ActiveDomain, UnlimitedUntilTimeLimit ? int.MaxValue : MaxItemsToScrape,
                        ScrapeMinutesBudget * 60, (long)MaxStorageCapMb * 1024L * 1024L,
                        useBulkStreams, useWeb, useWiki, useWikiRand, useSimpleWiki, useSO, useGH, useArxiv, useHN,
                        useReddit, useDevTo, useWikibooks, useCrossref, useBooks, useWikt,
                        teacherFile, teacherUrl, gpuLayers, continuous, scheduledVerify, webFocused);
                }
                catch (Exception ex) { CurrentActivity = "[ERROR] Scrape stopped: " + ex.Message; }
                finally
                {
                    CanVerifyDuringScrape = false;
                    IsFocusedWebRun = false;
                    IsRunning = false; IsPaused = false; RemainingSeconds = 0;
                    if (CurrentPhase != "DONE") CurrentPhase = "DONE";
                    SaveFeedToDiskThrottled(true);
                }
            }));
            coordinator.IsBackground = true;
            coordinator.Start();
        }

        private static void AddStarterDataset()
        {
            if (File.Exists(VerifiedDatasetPath) || File.Exists(PendingVerifyPath) || File.Exists(VerificationBatchPath)) return;
            string starter = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "trainer", "research_starter.jsonl");
            if (File.Exists(starter)) File.Copy(starter, VerifiedDatasetPath);
        }

        private static void RunHyperPipeline(
            string domain, int itemLimit, int budgetSec, long capBytes,
            bool useBulkStreams,
            bool useWeb, bool useWiki, bool useWikiRand, bool useSimpleWiki,
            bool useSO, bool useGH, bool useArxiv, bool useHN,
            bool useReddit, bool useDevTo, bool useWikibooks, bool useCrossref,
            bool useBooks, bool useWikt,
            string teacherFile, string teacherUrl, int gpuLayers, bool continuous, bool scheduledVerify, bool webFocused)
        {
            Stopwatch sw = Stopwatch.StartNew();
            bool liveVerify = (ScrapeMode == "live_verify");
            bool postVerify = (ScrapeMode == "scrape_then_verify");
            bool teacherReady = false;

            if (liveVerify) teacherReady = BootTeacherModel(teacherFile, teacherUrl, gpuLayers);

            List<string> webPlan = webFocused ? BuildWebSearchPlan(domain, OmniscientWorldMode) : null;
            int webCursor = 0;
            DateTime nextFollowupUtc = DateTime.MinValue;
            if (webPlan == null) EnqueueQueries(BuildSeedQueries(domain, 0));
            else
            {
                EnqueueQueries(TargetSeedUrls.Split(new[] { '\r', '\n', ',' }, StringSplitOptions.RemoveEmptyEntries).ToList());
                if (OmniscientWorldMode || Regex.IsMatch(domain, @"website|web development|web design|html|javascript|css", RegexOptions.IgnoreCase))
                    EnqueueQueries(new List<string> { "https://developer.mozilla.org/en-US/docs/Learn_web_development/Getting_started/Your_first_website" });
            }

            CurrentPhase = "SCRAPING";
            CurrentActivity = webFocused ? "Searching topics and fetching readable pages" : "Starting configured research sources";

            // Launch MACH JESUS Direct Parquet CDN + Multi-Core Arrow Subprocess (1,000 - 10,000+ English docs/sec!)
            Thread machThread = null;
            if (!webFocused && (useBulkStreams || UseCommonCrawlWet || !string.IsNullOrEmpty(TargetSeedUrls) || FollowOutboundLinks) && (ScrapeMode == "scrape_then_verify" || ScrapeMode == "turbo_auto"))
            {
                machThread = new Thread(new ThreadStart(delegate()
                {
                    LaunchMachParquetSubprocess(domain, OmniscientWorldMode, EnforceEnglishOnly, ScrapeMinutesBudget, MaxStorageCapMb, UnlimitedUntilTimeLimit ? 0 : itemLimit, Math.Min(12, Math.Max(4, ParallelWorkers / 2)));
                }));
                machThread.IsBackground = true;
                machThread.Start();
            }

            List<ResearchFactItem> sessionBatch = new List<ResearchFactItem>();
            object batchLock = new object();
            int phase1Done = 0;

            int wave = 1;
            Thread verifier = null;
            TimeSpan nextVerification = TimeSpan.FromHours(5);
            DateTime nextDiskCheck = DateTime.MinValue;
            Thread clockThread = new Thread(new ThreadStart(delegate()
            {
                while (!StopRequested && Interlocked.CompareExchange(ref phase1Done, 0, 0) == 0)
                {
                    if (!IsPaused)
                    {
                        ElapsedSeconds = (int)sw.Elapsed.TotalSeconds;
                        RemainingSeconds = Math.Max(0, budgetSec - ElapsedSeconds);
                        double secs = Math.Max(0.5, sw.Elapsed.TotalSeconds);
                        int combinedDocs = _sessionScraped + _machDocs;
                        double csharpDps = _sessionScraped / secs;
                        DocsPerSecond = Math.Max(combinedDocs / secs, csharpDps + _machDps);
                        DocsPerMinute = DocsPerSecond * 60.0;
                        KbPerSecond = ((Interlocked.Read(ref _sessionBytes) + Interlocked.Read(ref _machBytes)) / 1024.0) / secs + (_machMbs * 1024.0);
                        LiveMbps = Math.Max(_machMbps, (KbPerSecond * 8.0) / 1000.0);

                        if (DateTime.UtcNow >= nextDiskCheck)
                        {
                            RefreshStorageMetricsFull();
                            nextDiskCheck = DateTime.UtcNow.AddSeconds(10);
                        }
                        if (continuous && postVerify && ((scheduledVerify && sw.Elapsed >= nextVerification) || Interlocked.CompareExchange(ref _verifyNow, 0, 0) == 1)
                            && !ForgeEngine.TrainRunning && (verifier == null || !verifier.IsAlive))
                        {
                            nextVerification = sw.Elapsed + TimeSpan.FromMinutes(1);
                            string batch = VerificationBatchPath;
                            if (!File.Exists(batch))
                            {
                                lock (PendingFileLock)
                                {
                                    try { if (File.Exists(PendingVerifyPath)) File.Move(PendingVerifyPath, batch); }
                                    catch (IOException) { }
                                }
                            }
                            if (File.Exists(batch))
                            {
                                Interlocked.Exchange(ref _verifyNow, 0);
                                nextVerification = sw.Elapsed + TimeSpan.FromHours(5);
                                verifier = new Thread(new ThreadStart(delegate
                                {
                                    try { RunPostScrapeAiVerification(null, domain, teacherFile, teacherUrl, useWiki, useSO, useWeb, gpuLayers, batch); }
                                    catch (Exception ex) { CurrentActivity = "Verifier paused: " + ex.Message; }
                                    finally { if (!StopRequested) CurrentPhase = "SCRAPING"; }
                                }));
                                verifier.IsBackground = true;
                                verifier.Start();
                            }
                        }

                        if ((budgetSec > 0 && ElapsedSeconds >= budgetSec) || DriveFreeGb < 2 || TotalScrapedBytes >= capBytes || _sessionScraped >= itemLimit)
                        {
                            Interlocked.Exchange(ref phase1Done, 1);
                            break;
                        }
                        int qCount;
                        lock (SyncLock) { qCount = QueryQueue.Count; }
                        if (qCount < ParallelWorkers * 2)
                        {
                            if (webPlan == null) EnqueueQueries(BuildSeedQueries(domain, wave++));
                            else if (webCursor < webPlan.Count)
                            {
                                int count = Math.Min(32, webPlan.Count - webCursor);
                                EnqueueQueries(webPlan.GetRange(webCursor, count));
                                webCursor += count;
                            }
                            else if (qCount == 0 && DateTime.UtcNow >= nextFollowupUtc)
                            {
                                nextFollowupUtc = DateTime.UtcNow.AddSeconds(30);
                                var followups = new List<string>();
                                lock (SyncLock)
                                    foreach (ResearchFactItem card in LiveFeed.Where(card => card.SourceType == "WEB" && card.Title.EndsWith("(part 1)")).Reverse().Take(24))
                                        followups.Add(System.Text.RegularExpressions.Regex.Replace(card.Title, @"\s*\(part 1\)$", "") +
                                            " " + (wave % 2 == 0 ? "worked examples and documentation" : "related tutorial projects"));
                                EnqueueQueries(followups);
                                lock (SyncLock)
                                    if (QueryQueue.Count == 0 && CurrentPhase == "SCRAPING")
                                        CurrentActivity = "Search plan exhausted. Add a topic with + Queue to keep researching.";
                                wave++;
                            }
                        }
                        SaveFeedToDiskThrottled(false);
                    }
                    Thread.Sleep(300);
                }
            }));
            clockThread.IsBackground = true;
            clockThread.Start();

            int workerCount = webFocused ? Math.Min(4, ParallelWorkers) : ParallelWorkers;
            Thread[] workers = new Thread[workerCount];
            for (int w = 0; w < workerCount; w++)
            {
                int workerId = w;
                // Dedicate 65% of workers to 100-row Bulk Streams + OpenAlex (100/call), and 35% to Live 14-Source Web/Wiki/SO/GitHub/arXiv!
                bool isBulkWorker = useBulkStreams && ((workerId % 3) != 2);

                workers[w] = new Thread(new ThreadStart(delegate()
                {
                    while (!StopRequested && Interlocked.CompareExchange(ref phase1Done, 0, 0) == 0)
                    {
                        while (IsPaused && !StopRequested && Interlocked.CompareExchange(ref phase1Done, 0, 0) == 0) Thread.Sleep(180);
                        if (StopRequested || Interlocked.CompareExchange(ref phase1Done, 0, 0) != 0 || TotalScrapedBytes >= capBytes || _sessionScraped >= itemLimit) break;

                        string q = "";
                        lock (SyncLock) { if (QueryQueue.Count > 0) q = QueryQueue.Dequeue(); }
                        if (string.IsNullOrEmpty(q))
                        {
                            if (webFocused) { Thread.Sleep(300); continue; }
                            q = WorldDomains[workerId % WorldDomains.Length];
                        }

                        List<ResearchFactItem> harvested;
                        if (webFocused) harvested = FetchWebArticlesParallel(q, 12);
                        else if (isBulkWorker)
                        {
                            if ((workerId % 4) == 3)
                                harvested = FetchOpenAlexBulk100(q);
                            else
                                harvested = FetchNextBulkHfSlice100(q, OmniscientWorldMode);
                        }
                        else
                        {
                            harvested = HarvestLiveWebSourcesParallel(
                                q, workerId, useWeb, useWiki, useWikiRand, useSimpleWiki, useSO, useGH, useArxiv, useHN,
                                useReddit, useDevTo, useWikibooks, useCrossref, useBooks, useWikt);
                        }

                        if (harvested == null || harvested.Count == 0) { Thread.Sleep(120); continue; }

                        for (int i = 0; i < harvested.Count && !StopRequested && Interlocked.CompareExchange(ref phase1Done, 0, 0) == 0; i++)
                        {
                            if (TotalScrapedBytes >= capBytes) { Interlocked.Exchange(ref phase1Done, 1); break; }
                            ResearchFactItem item = harvested[i];
                            if (EnforceEnglishOnly && (!webFocused || item.SourceType != "WEB") && !IsFluentEnglish(item.Snippet)) continue;

                            string dedupeKey = webFocused && item.SourceType == "WEB" ? item.Url : (!string.IsNullOrEmpty(item.Title) ? item.Title : item.Url);
                            bool acceptedSlot = false;
                            lock (SyncLock)
                            {
                                if (_sessionScraped >= itemLimit) { Interlocked.Exchange(ref phase1Done, 1); break; }
                                // Prevent SeenKeys unbounded RAM growth past 250k entries
                                if (SeenKeys.Count > 250000) SeenKeys.Clear();
                                if (!SeenKeys.Contains(dedupeKey))
                                {
                                    SeenKeys.Add(dedupeKey);
                                    _sessionScraped++;
                                    StatHarvested++;
                                    StatPending++;
                                    LiveFeed.Add(item);
                                    if (LiveFeed.Count > 600) LiveFeed.RemoveAt(0);
                                    acceptedSlot = true;
                                    if (_sessionScraped >= itemLimit) Interlocked.Exchange(ref phase1Done, 1);
                                }
                            }
                            if (!acceptedSlot) continue;

                            if (postVerify)
                            {
                                item.Status = "HARVESTED";
                                item.VerifyReason = "Scraped fast -- staged for Phase 2 Local AI Truth Verification...";
                                Interlocked.Add(ref _sessionBytes, item.Snippet.Length);
                                if (AppendPendingVerifyItem(item) && webFocused && item.SourceType == "WEB")
                                {
                                    try
                                    {
                                        lock (PendingFileLock) File.AppendAllText(WebPassageIndex, item.Url + "\n", Encoding.UTF8);
                                    }
                                    catch (IOException) { }
                                }
                                lock (batchLock) { if (sessionBatch.Count < 2000) sessionBatch.Add(item); }
                            }
                            else if (ScrapeMode == "turbo_auto")
                            {
                                int sc = ComputeFastQualityScore(item);
                                item.AccuracyScore = AutoAcceptKnowledge ? Math.Max(sc, MinAccuracyThreshold) : sc;
                                item.Status = (AutoAcceptKnowledge || sc >= MinAccuracyThreshold) ? "VERIFIED" : "REJECTED";
                                item.VerifyReason = item.Status == "VERIFIED"
                                    ? ("Turbo Auto-Accepted English (" + item.SourceType + " " + item.AccuracyScore + "%).")
                                    : ("Filtered low-signal text (" + sc + "%).");
                                if (item.Status == "VERIFIED")
                                {
                                    if (string.IsNullOrEmpty(item.DistilledQuestion)) BuildAutoDistilledQA(item, domain);
                                    QueueVerifiedForDiskWrite(item, domain);
                                    Interlocked.Increment(ref StatVerified);
                                }
                                else Interlocked.Increment(ref StatRejected);
                                Interlocked.Decrement(ref StatPending);
                            }
                            else
                            {
                                lock (TeacherLock) { VerifyAndDeepDiveItem(item, domain, teacherReady, useWiki, useSO, useWeb); }
                                FinalizeVerifiedItem(item, domain);
                            }
                        }

                        if (CurrentPhase != "AI_VERIFYING") CurrentActivity = "[HYPER-STREAM] " + _sessionScraped + " docs | " + Math.Round(DocsPerSecond, 1) + " docs/sec (" +
                                          Math.Round(KbPerSecond / 1024.0, 2) + " MB/s) | " + (continuous ? "until stopped" : Theme.FormatSeconds(RemainingSeconds) + " left");
                    }
                }));
                workers[w].IsBackground = true;
                workers[w].Start();
            }

            for (int w = 0; w < workerCount; w++) workers[w].Join();
            Interlocked.Exchange(ref phase1Done, 1);
            try { if (ActiveMachProc != null && !ActiveMachProc.HasExited) ActiveMachProc.Kill(); } catch { }
            if (machThread != null) machThread.Join();
            clockThread.Join();
            if (verifier != null) verifier.Join();
            SaveFeedToDiskThrottled(true);

            if (!continuous && postVerify && !StopRequested && (File.Exists(PendingVerifyPath) || sessionBatch.Count > 0))
            {
                RunPostScrapeAiVerification(sessionBatch, domain, teacherFile, teacherUrl, useWiki, useSO, useWeb, gpuLayers);
            }
            else
            {
                CurrentPhase = "DONE";
                CurrentActivity = StopRequested
                    ? ("Stopped. Scraped " + _sessionScraped + " English docs (" + Math.Round(DocsPerSecond, 1) + " docs/sec) into knowledge\\.")
                    : ("COMPLETE! Scraped " + _sessionScraped + " English docs (" + Math.Round(DocsPerSecond, 1) + " docs/sec, " + Math.Round(TotalScrapedBytes / (1024.0 * 1024.0), 2) + " MB) into knowledge\\!");
            }

            sw.Stop();
            ElapsedSeconds = (int)sw.Elapsed.TotalSeconds;
            RemainingSeconds = 0;
        }

        // =============================================================
        // 100-ROW-PER-CALL HUGGING FACE BULK ENGLISH KNOWLEDGE STREAM!
        // =============================================================
        public static string FindAnyPythonExe()
        {
            string venvPy = ForgeEngine.GetTrainerPythonExe();
            if (!string.IsNullOrEmpty(venvPy) && File.Exists(venvPy)) return venvPy;
            string[] cands = new string[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\Python\Python312\python.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\Python\Python311\python.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\Python\Python313\python.exe"),
                @"C:\Program Files\Python312\python.exe",
                @"C:\Program Files\Python311\python.exe"
            };
            for (int i = 0; i < cands.Length; i++) if (File.Exists(cands[i])) return cands[i];
            string w = HardwareEngine.RunProcessCapture("where", "python", 2500).Trim();
            if (!string.IsNullOrEmpty(w))
            {
                string first = w.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)[0];
                if (File.Exists(first) && !first.ToLowerInvariant().Contains("windowsapps")) return first;
            }
            return "";
        }

        private static void LaunchMachParquetSubprocess(string domain, bool worldMode, bool englishOnly, int minutes, int maxMb, int maxItems, int workers)
        {
            try
            {
                string script = Path.Combine(ForgeEngine.TrainerDir, "mach_scraper.py");
                string py = FindAnyPythonExe();
                if (string.IsNullOrEmpty(py) || !File.Exists(script)) return;

                string args =
                    "\"" + script + "\" " +
                    "--knowledge-dir \"" + ResearchDir + "\" " +
                    "--domain \"" + domain.Replace("\"", " ") + "\" " +
                    "--seed-urls \"" + TargetSeedUrls.Replace("\"", " ").Replace("\r", " ").Replace("\n", ",") + "\" " +
                    "--follow-outbound " + (FollowOutboundLinks ? "1" : "0") + " " +
                    "--common-crawl " + (UseCommonCrawlWet ? "1" : "0") + " " +
                    "--parquet " + (UseBulkHighSpeedStreams ? "1" : "0") + " " +
                    "--omniscient " + (worldMode ? "1" : "0") + " " +
                    "--english-only " + (englishOnly ? "1" : "0") + " " +
                    "--stage-pending " + (ScrapeMode == "scrape_then_verify" ? "1" : "0") + " " +
                    "--minutes " + minutes + " " +
                    "--max-mb " + maxMb + " " +
                    "--max-items " + maxItems + " " +
                    "--workers " + Math.Max(8, ParallelWorkers) + " " +
                    "--max-mbps " + MaxDownloadMbps + " " +
                    "--upload-mbps " + MaxUploadMbps;

                HardwareEngine.RunProcessStreamingCancellable(py, args, delegate(string raw)
                {
                    string line = (raw ?? "").Trim();
                    if (line.StartsWith("MACH_LOG|"))
                    {
                        CurrentActivity = "[MACH PARQUET] " + line.Substring(9);
                    }
                    else if (line.StartsWith("MACH_STAT|"))
                    {
                        int docs = 0; double dps = 0, mb = 0, mbs = 0;
                        string src = "PARQUET", title = "", url = "", snip = "";
                        string[] kv = line.Substring(10).Split('|');
                        for (int k = 0; k < kv.Length; k++)
                        {
                            int eq = kv[k].IndexOf('='); if (eq <= 0) continue;
                            string key = kv[k].Substring(0, eq); string val = kv[k].Substring(eq + 1);
                            if (key == "docs") int.TryParse(val, out docs);
                            else if (key == "dps") dps = HardwareEngine.ParseDbl(val);
                            else if (key == "mb") mb = HardwareEngine.ParseDbl(val);
                            else if (key == "mbs") mbs = HardwareEngine.ParseDbl(val);
                            else if (key == "mbps") _machMbps = HardwareEngine.ParseDbl(val);
                            else if (key == "src") src = val;
                            else if (key == "title") title = val;
                            else if (key == "url") url = val;
                            else if (key == "snip") snip = val;
                        }
                        int prevDocs = Interlocked.Exchange(ref _machDocs, docs);
                        int deltaDocs = Math.Max(0, docs - prevDocs);
                        long newBytes = (long)(mb * 1024.0 * 1024.0);
                        long prevBytes = Interlocked.Exchange(ref _machBytes, newBytes);
                        long deltaBytes = Math.Max(0, newBytes - prevBytes);
                        if (deltaBytes > 0) Interlocked.Add(ref _totalScrapedBytes, deltaBytes);
                        _machDps = dps;
                        _machMbs = mbs;

                        bool isStaged = (ScrapeMode == "scrape_then_verify");
                        if (deltaDocs > 0)
                        {
                            Interlocked.Add(ref StatHarvested, deltaDocs);
                            if (isStaged) Interlocked.Add(ref StatPending, deltaDocs);
                            else Interlocked.Add(ref StatVerified, deltaDocs);
                        }

                        if (!string.IsNullOrEmpty(title))
                        {
                            ResearchFactItem sample = MakeItem(src, worldMode ? "300M Web/Bulk Stream" : domain, title, url, snip);
                            sample.Status = isStaged ? "HARVESTED" : "VERIFIED";
                            sample.AccuracyScore = isStaged ? 0 : 96;
                            sample.VerifyReason = isStaged
                                ? ("Phase 1 Scraped (" + Math.Round(dps, 0) + "/s | " + Math.Round(_machMbps, 0) + " Mbps) -- awaiting Phase 2 Local AI Check")
                                : ("Turbo Auto-Accepted (" + Math.Round(dps, 0) + "/s | " + Math.Round(_machMbps, 0) + " Mbps)");
                            lock (SyncLock)
                            {
                                LiveFeed.Add(sample);
                                if (LiveFeed.Count > 600) LiveFeed.RemoveAt(0);
                            }
                        }
                        CurrentActivity = "[300M FIREHOSE] " + (docs + _sessionScraped) + " docs | " + Math.Round(DocsPerSecond, 0) + " docs/sec | " + Math.Round(_machMbps, 1) + " Mbps (" + Math.Round(mbs, 1) + " MB/s) | " + (minutes == 0 ? "until stopped" : Theme.FormatSeconds(RemainingSeconds) + " left");
                    }
                }, delegate(Process p) { ActiveMachProc = p; if (StopRequested) p.Kill(); });
                ActiveMachProc = null;
            }
            catch { }
        }

        private static void EnsureBulkConfigResolved(BulkDatasetSource src)
        {
            if (src.Resolved) return;
            try
            {
                string json = HttpGet("https://datasets-server.huggingface.co/splits?dataset=" + Uri.EscapeDataString(src.DatasetId), 4500);
                JavaScriptSerializer ser = new JavaScriptSerializer();
                Dictionary<string, object> root = ser.Deserialize<Dictionary<string, object>>(json);
                IEnumerable splits = root != null && root.ContainsKey("splits") ? (root["splits"] as IEnumerable) : null;
                if (splits != null)
                {
                    foreach (object o in splits)
                    {
                        Dictionary<string, object> sp = o as Dictionary<string, object>;
                        if (sp == null || !sp.ContainsKey("config") || !sp.ContainsKey("split")) continue;
                        string cfg = sp["config"].ToString();
                        string spl = sp["split"].ToString();
                        if (cfg == src.Config && spl == src.Split) { src.Resolved = true; return; }
                    }
                    // Fallback to first available train split
                    foreach (object o in splits)
                    {
                        Dictionary<string, object> sp = o as Dictionary<string, object>;
                        if (sp == null || !sp.ContainsKey("config") || !sp.ContainsKey("split")) continue;
                        src.Config = sp["config"].ToString();
                        src.Split = sp["split"].ToString();
                        src.Resolved = true;
                        return;
                    }
                }
            }
            catch { }
            src.Resolved = true;
        }

        private static List<ResearchFactItem> FetchNextBulkHfSlice100(string query, bool worldMode)
        {
            List<ResearchFactItem> list = new List<ResearchFactItem>();
            BulkDatasetSource src;
            int offset;
            lock (BulkCursorLock)
            {
                int idx = Math.Abs(Interlocked.Increment(ref _bulkRoundRobin)) % BulkSources.Length;
                src = BulkSources[idx];
                offset = src.NextOffset;
                src.NextOffset += 100;
                if (src.NextOffset >= src.MaxOffset) src.NextOffset = 0;
            }

            try
            {
                EnsureBulkConfigResolved(src);
                string url;
                if (!worldMode && !string.IsNullOrEmpty(query) && query.Length >= 3)
                {
                    string qShort = query.Length > 45 ? query.Substring(0, 45) : query;
                    url = "https://datasets-server.huggingface.co/search?dataset=" + Uri.EscapeDataString(src.DatasetId) +
                          "&config=" + Uri.EscapeDataString(src.Config) +
                          "&split=" + Uri.EscapeDataString(src.Split) +
                          "&query=" + Uri.EscapeDataString(qShort) +
                          "&offset=" + (offset % 500) + "&length=100";
                }
                else
                {
                    url = "https://datasets-server.huggingface.co/rows?dataset=" + Uri.EscapeDataString(src.DatasetId) +
                          "&config=" + Uri.EscapeDataString(src.Config) +
                          "&split=" + Uri.EscapeDataString(src.Split) +
                          "&offset=" + offset + "&length=100";
                }

                string json = HttpGet(url, 6500);
                JavaScriptSerializer ser = new JavaScriptSerializer(); ser.MaxJsonLength = 30 * 1024 * 1024;
                Dictionary<string, object> root = ser.Deserialize<Dictionary<string, object>>(json);
                IEnumerable rows = root != null && root.ContainsKey("rows") ? (root["rows"] as IEnumerable) : null;
                if (rows == null) return list;

                foreach (object rObj in rows)
                {
                    Dictionary<string, object> wrap = rObj as Dictionary<string, object>;
                    Dictionary<string, object> row = wrap != null && wrap.ContainsKey("row") ? (wrap["row"] as Dictionary<string, object>) : null;
                    if (row == null) continue;

                    string title = "", snippet = "", qText = "", aText = "", itemUrl = "https://huggingface.co/datasets/" + src.DatasetId;
                    if (row.ContainsKey("url") && row["url"] != null && row["url"].ToString().StartsWith("http")) itemUrl = row["url"].ToString();

                    if (row.ContainsKey("question") && row.ContainsKey("response") && row["question"] != null && row["response"] != null)
                    {
                        qText = row["question"].ToString().Trim();
                        aText = row["response"].ToString().Trim();
                        title = qText.Length > 90 ? qText.Substring(0, 90) : qText;
                        snippet = qText + "\n\n" + aText;
                    }
                    else if (row.ContainsKey("instruction") && row.ContainsKey("output") && row["instruction"] != null && row["output"] != null)
                    {
                        string inp = row.ContainsKey("input") && row["input"] != null ? row["input"].ToString().Trim() : "";
                        qText = row["instruction"].ToString().Trim() + (string.IsNullOrEmpty(inp) ? "" : ("\n" + inp));
                        aText = row["output"].ToString().Trim();
                        title = qText.Length > 90 ? qText.Substring(0, 90) : qText;
                        snippet = qText + "\n\n" + aText;
                    }
                    else if (row.ContainsKey("text") && row["text"] != null)
                    {
                        snippet = row["text"].ToString().Trim();
                        title = row.ContainsKey("title") && row["title"] != null ? row["title"].ToString().Trim() : ExtractHeadline(snippet, src.Tag);
                    }
                    else if (row.ContainsKey("prompt") && row["prompt"] != null && row.ContainsKey("text") && row["text"] != null)
                    {
                        qText = row["prompt"].ToString().Trim();
                        snippet = row["text"].ToString().Trim();
                        title = ExtractHeadline(qText, src.Tag);
                    }

                    if (snippet.Length < 110) continue;
                    if (snippet.Length > 2600) snippet = snippet.Substring(0, 2600);
                    if (aText.Length > 2000) aText = aText.Substring(0, 2000);

                    ResearchFactItem it = MakeItem(src.Tag, worldMode ? "World Bulk Stream" : query, title, itemUrl, snippet);
                    if (!string.IsNullOrEmpty(qText) && !string.IsNullOrEmpty(aText))
                    {
                        it.DistilledQuestion = qText.Length > 400 ? qText.Substring(0, 400) : qText;
                        it.DistilledAnswer = aText;
                    }
                    list.Add(it);
                }
            }
            catch { }
            return list;
        }

        private static string ExtractHeadline(string text, string fallbackTag)
        {
            if (string.IsNullOrEmpty(text)) return fallbackTag + " Document";
            string first = text.Split(new char[] { '\r', '\n', '.' }, StringSplitOptions.RemoveEmptyEntries)[0].Trim();
            if (first.Length > 85) first = first.Substring(0, 85);
            return first.Length >= 6 ? first : (fallbackTag + " Knowledge Entry");
        }

        // =============================================================
        // 100-PAPER-PER-CALL OPENALEX BULK ACADEMIC STREAM (ZERO KEY!)
        // =============================================================
        private static List<ResearchFactItem> FetchOpenAlexBulk100(string query)
        {
            List<ResearchFactItem> list = new List<ResearchFactItem>();
            int page = Interlocked.Increment(ref _openAlexPage);
            if (page > 80) { Interlocked.Exchange(ref _openAlexPage, 1); page = 1; }

            try
            {
                string url = "https://api.openalex.org/works?search=" + Uri.EscapeDataString(query) +
                             "&filter=language:en,has_abstract:true&per_page=100&page=" + page +
                             "&select=title,doi,abstract_inverted_index";
                string json = HttpGet(url, 6500);
                JavaScriptSerializer ser = new JavaScriptSerializer(); ser.MaxJsonLength = 25 * 1024 * 1024;
                Dictionary<string, object> root = ser.Deserialize<Dictionary<string, object>>(json);
                IEnumerable results = root != null && root.ContainsKey("results") ? (root["results"] as IEnumerable) : null;
                if (results == null) return list;

                foreach (object o in results)
                {
                    Dictionary<string, object> w = o as Dictionary<string, object>;
                    if (w == null || !w.ContainsKey("title") || w["title"] == null) continue;
                    Dictionary<string, object> inv = w.ContainsKey("abstract_inverted_index") ? (w["abstract_inverted_index"] as Dictionary<string, object>) : null;
                    if (inv == null || inv.Count < 15) continue;

                    string abs = ReconstructInvertedAbstract(inv);
                    if (abs.Length < 140) continue;
                    if (abs.Length > 2400) abs = abs.Substring(0, 2400);
                    string title = w["title"].ToString().Trim();
                    string doi = w.ContainsKey("doi") && w["doi"] != null ? w["doi"].ToString() : "https://openalex.org";
                    list.Add(MakeItem("OPENALEX", query, title, doi, abs));
                }
            }
            catch { }
            return list;
        }

        private static string ReconstructInvertedAbstract(Dictionary<string, object> inv)
        {
            int maxPos = 0;
            foreach (KeyValuePair<string, object> kv in inv)
            {
                IEnumerable posArr = kv.Value as IEnumerable;
                if (posArr == null) continue;
                foreach (object p in posArr)
                {
                    int idx = Convert.ToInt32(p);
                    if (idx > maxPos && idx < 600) maxPos = idx;
                }
            }
            if (maxPos <= 0) return "";
            string[] words = new string[maxPos + 1];
            foreach (KeyValuePair<string, object> kv in inv)
            {
                IEnumerable posArr = kv.Value as IEnumerable;
                if (posArr == null) continue;
                foreach (object p in posArr)
                {
                    int idx = Convert.ToInt32(p);
                    if (idx >= 0 && idx <= maxPos) words[idx] = kv.Key;
                }
            }
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < words.Length; i++)
            {
                if (!string.IsNullOrEmpty(words[i])) { if (sb.Length > 0) sb.Append(' '); sb.Append(words[i]); }
            }
            return sb.ToString();
        }

        private static bool AppendPendingVerifyItem(ResearchFactItem it)
        {
            try
            {
                JavaScriptSerializer ser = new JavaScriptSerializer();
                Dictionary<string, object> row = new Dictionary<string, object>
                {
                    { "source", it.SourceType },
                    { "title", it.Title },
                    { "url", it.Url },
                    { "snippet", it.Snippet },
                    { "q", it.DistilledQuestion ?? "" },
                    { "a", it.DistilledAnswer ?? "" },
                    { "folder", "Verified_Shards" }
                };
                string line = ser.Serialize(row) + "\r\n";
                lock (PendingFileLock) { File.AppendAllText(PendingVerifyPath, line, Encoding.UTF8); }
                return true;
            }
            catch { return false; }
        }

        private static bool BootTeacherModel(string teacherFile, string teacherUrl, int gpuLayers)
        {
            return BootTeacherModelParallel(teacherFile, teacherUrl, gpuLayers, 1);
        }

        private static bool BootTeacherModelParallel(string teacherFile, string teacherUrl, int gpuLayers, int parallelSlots)
        {
            try
            {
                CurrentActivity = "[PHASE 2: LOCAL AI VERIFIER] Loading " + teacherFile + " with " + parallelSlots + " parallel GPU batch slots...";
                string tPath = Path.Combine(LlamaEngine.GgufDir, teacherFile);
                if (!File.Exists(tPath) && !string.IsNullOrEmpty(teacherUrl))
                {
                    CurrentActivity = "Downloading free Verifier AI (" + teacherFile + ")...";
                    LlamaEngine.DownloadGgufFile(teacherUrl, teacherFile, delegate(int pct, string msg) { CurrentActivity = msg; });
                }
                if (File.Exists(tPath))
                {
                    int ctx = parallelSlots > 1 ? 32768 : 4096;
                    return LlamaEngine.StartModelParallel(tPath, "", ctx, gpuLayers, parallelSlots, delegate(string m) { CurrentActivity = m; });
                }
            }
            catch { }
            return false;
        }

        private static void RunPostScrapeAiVerification(
            List<ResearchFactItem> itemsToCheck, string domain,
            string teacherFile, string teacherUrl,
            bool useWiki, bool useSO, bool useWeb, int gpuLayers, string batchPath = null)
        {
            CurrentPhase = "AI_VERIFYING";
            string pendingPath = batchPath ?? PendingVerifyPath;
            _verifyEtaSec = 0;
            _verifyDps = 0;

            // Ensure any in-memory pending items are also in pending_verify.jsonl if file does not exist yet
            if (!File.Exists(pendingPath) && itemsToCheck != null && itemsToCheck.Count > 0)
            {
                for (int i = 0; i < itemsToCheck.Count; i++) AppendPendingVerifyItem(itemsToCheck[i]);
            }

            string verifyScript = Path.Combine(ForgeEngine.TrainerDir, "batch_verify.py");
            string pyExe = FindAnyPythonExe();

            // FAST PATH: 6-Slot Parallel Continuous-Batching Local AI Truth Verifier (24 docs per GPU pass!)
            if (File.Exists(pendingPath) && File.Exists(verifyScript) && !string.IsNullOrEmpty(pyExe))
            {
                int slots = 8;
                bool teacherReady = BootTeacherModelParallel(teacherFile, teacherUrl, gpuLayers, slots);
                if (teacherReady && !StopRequested)
                {
                    string vArgs =
                        "\"" + verifyScript + "\" " +
                        "--knowledge-dir \"" + ResearchDir + "\" " +
                        "--pending-file \"" + pendingPath + "\" " +
                        "--port " + LlamaEngine.ServerPort + " " +
                        "--slots " + slots + (IsFocusedWebRun ? " --batch-size 16 " : " --batch-size 45 ") +
                        "--min-score " + Math.Max(batchPath == null ? 0 : 75, MinAccuracyThreshold) + " " +
                        "--domain \"" + domain.Replace("\"", " ") + "\" " +
                        "--auto-accept " + (AutoAcceptKnowledge ? "1" : "0");

                    int prevDone = 0, prevVer = 0, prevRej = 0, prevDd = 0;
                    long prevBytes = 0;

                    HardwareEngine.RunProcessStreamingCancellable(pyExe, vArgs, delegate(string raw)
                    {
                        string line = (raw ?? "").Trim();
                        if (line.StartsWith("VERIFY_LOG|"))
                        {
                            CurrentActivity = "[PHASE 2: AI VERIFY] " + line.Substring(11);
                        }
                        else if (line.StartsWith("VERIFY_STAT|"))
                        {
                            int done = 0, tot = 1, ver = 0, rej = 0, dd = 0, eta = 0, sc = 0;
                            double dps = 0, mb = 0;
                            string src = "WEB", status = "VERIFIED", title = "", url = "", reason = "", snip = "";
                            string[] kv = line.Substring(12).Split('|');
                            for (int k = 0; k < kv.Length; k++)
                            {
                                int eq = kv[k].IndexOf('='); if (eq <= 0) continue;
                                string key = kv[k].Substring(0, eq); string val = kv[k].Substring(eq + 1);
                                if (key == "done") int.TryParse(val, out done);
                                else if (key == "total") int.TryParse(val, out tot);
                                else if (key == "verified") int.TryParse(val, out ver);
                                else if (key == "rejected") int.TryParse(val, out rej);
                                else if (key == "dd") int.TryParse(val, out dd);
                                else if (key == "eta") int.TryParse(val, out eta);
                                else if (key == "score") int.TryParse(val, out sc);
                                else if (key == "dps") dps = HardwareEngine.ParseDbl(val);
                                else if (key == "mb") mb = HardwareEngine.ParseDbl(val);
                                else if (key == "src") src = val;
                                else if (key == "status") status = val;
                                else if (key == "title") title = val;
                                else if (key == "url") url = val;
                                else if (key == "reason") reason = val;
                                else if (key == "snip") snip = val;
                            }
                            Interlocked.Exchange(ref _sessionVerifyTotal, tot);
                            Interlocked.Exchange(ref _sessionVerifyDone, done);
                            _verifyEtaSec = eta;
                            _verifyDps = dps;

                            int dVer = Math.Max(0, ver - prevVer); prevVer = ver;
                            int dRej = Math.Max(0, rej - prevRej); prevRej = rej;
                            int dDd  = Math.Max(0, dd - prevDd);   prevDd = dd;
                            int dDone = Math.Max(0, done - prevDone); prevDone = done;
                            long nb = (long)(mb * 1024.0 * 1024.0);
                            long dBytes = Math.Max(0, nb - prevBytes); prevBytes = nb;

                            if (dVer > 0) Interlocked.Add(ref StatVerified, dVer);
                            if (dRej > 0) Interlocked.Add(ref StatRejected, dRej);
                            if (dDd > 0) Interlocked.Add(ref StatDeepDives, dDd);
                            if (dDone > 0) Interlocked.Add(ref StatPending, -Math.Min(StatPending, dDone));
                            if (dBytes > 0) Interlocked.Add(ref _totalScrapedBytes, dBytes);

                            if (!string.IsNullOrEmpty(title))
                            {
                                ResearchFactItem card = MakeItem(src, domain, title, url, snip);
                                card.Status = status;
                                card.AccuracyScore = sc;
                                card.VerifyReason = reason;
                                card.DidDeepDive = reason.Contains("Deep-Dive");
                                lock (SyncLock)
                                {
                                    LiveFeed.Add(card);
                                    if (LiveFeed.Count > 600) LiveFeed.RemoveAt(0);
                                }
                            }
                            CurrentActivity = "[PHASE 2: LOCAL AI VERIFYING] " + done + "/" + tot + " checked | " + ver + " TRUE, " + rej + " FALSE | " + Math.Round(dps, 1) + "/s | ETA " + Theme.FormatSeconds(eta);
                        }
                        else if (line.StartsWith("VERIFY_DONE|"))
                        {
                            CurrentActivity = "[PHASE 2 COMPLETE] Local AI verified " + prevVer + " TRUE (saved to knowledge\\ + FTS5) & rejected " + prevRej + " FALSE/spam!";
                        }
                    }, delegate(Process p) { ActiveVerifyProc = p; if (StopRequested) p.Kill(); });
                    ActiveVerifyProc = null;

                    if (batchPath == null && !File.Exists(pendingPath)) Interlocked.Exchange(ref StatPending, 0);
                    SaveFeedToDiskThrottled(true);
                    if (batchPath == null) CurrentPhase = "DONE";
                    return;
                }
            }

            // FALLBACK PATH: Native C# serial verification if Python is unavailable
            if (itemsToCheck == null || itemsToCheck.Count == 0) { CurrentPhase = "DONE"; return; }
            Interlocked.Exchange(ref _sessionVerifyTotal, itemsToCheck.Count);
            Interlocked.Exchange(ref _sessionVerifyDone, 0);
            bool fbReady = BootTeacherModel(teacherFile, teacherUrl, gpuLayers);
            int vPass = 0, rPass = 0;

            for (int i = 0; i < itemsToCheck.Count && !StopRequested; i++)
            {
                while (IsPaused && !StopRequested) Thread.Sleep(200);
                if (StopRequested) break;
                ResearchFactItem item = itemsToCheck[i];
                CurrentActivity = "[PHASE 2: AI FACT-CHECK] Confirming " + (i + 1) + "/" + itemsToCheck.Count + ": " + item.Title;
                VerifyAndDeepDiveItem(item, domain, fbReady, useWiki, useSO, useWeb);
                if (item.Status == "VERIFIED")
                {
                    vPass++; Interlocked.Increment(ref StatVerified); Interlocked.Decrement(ref StatPending);
                    if (string.IsNullOrEmpty(item.DistilledQuestion)) BuildAutoDistilledQA(item, domain);
                    if (AutoAcceptKnowledge) QueueVerifiedForDiskWrite(item, domain);
                }
                else if (item.Status == "REJECTED") { rPass++; Interlocked.Increment(ref StatRejected); Interlocked.Decrement(ref StatPending); }
                if (item.DidDeepDive) Interlocked.Increment(ref StatDeepDives);
                Interlocked.Increment(ref _sessionVerifyDone);
                SaveFeedToDiskThrottled(false);
            }
            SaveFeedToDiskThrottled(true);
            CurrentPhase = "DONE";
            CurrentActivity = "ALL DONE! Verified " + vPass + " TRUE (saved to knowledge\\) & rejected " + rPass + " FALSE.";
        }

        private static void FinalizeVerifiedItem(ResearchFactItem item, string domain)
        {
            if (item.Status == "VERIFIED")
            {
                if (string.IsNullOrEmpty(item.DistilledQuestion)) BuildAutoDistilledQA(item, domain);
                QueueVerifiedForDiskWrite(item, domain);
                Interlocked.Increment(ref StatVerified);
            }
            else if (item.Status == "REJECTED") Interlocked.Increment(ref StatRejected);
            Interlocked.Decrement(ref StatPending);
        }

        private static int ComputeFastQualityScore(ResearchFactItem item)
        {
            int sc = 78;
            if (item.SourceType == "FINEWEB-EDU" || item.SourceType == "WIKI-BULK" || item.SourceType == "COSMOPEDIA" || item.SourceType == "OPENORCA" || item.SourceType == "ALPACA-EN" || item.SourceType == "CODE-ALPACA") sc = 96;
            else if (item.SourceType == "OPENALEX" || item.SourceType == "WIKI" || item.SourceType == "WIKI-WORLD" || item.SourceType == "SIMPLE-WIKI" || item.SourceType == "WIKIBOOKS") sc = 94;
            else if (item.SourceType == "ARXIV" || item.SourceType == "CROSSREF" || item.SourceType == "WIKTIONARY") sc = 93;
            else if (item.SourceType == "STACKOVERFLOW" || item.SourceType == "GUTENBERG") sc = 91;
            else if (item.SourceType == "GITHUB" || item.SourceType == "DEVTO") sc = 86;
            else if (item.SourceType == "HACKERNEWS") sc = 83;
            else if (item.SourceType == "REDDIT") sc = 78;

            if (item.Snippet.Length > 1000) sc += 2;
            else if (item.Snippet.Length < 180) sc -= 10;

            string low = item.Snippet.ToLowerInvariant();
            if (low.Contains("enable javascript") || low.Contains("access denied") || low.Contains("403 forbidden") || low.Contains("cookie policy")) sc -= 45;
            return Math.Max(10, Math.Min(99, sc));
        }

        private static void BuildAutoDistilledQA(ResearchFactItem item, string domain)
        {
            string title = item.Title.Trim();
            if (item.SourceType == "STACKOVERFLOW") item.DistilledQuestion = title;
            else if (item.SourceType == "GITHUB") item.DistilledQuestion = "What is " + title + " and how does it work?";
            else if (item.SourceType == "ARXIV" || item.SourceType == "CROSSREF" || item.SourceType == "OPENALEX") item.DistilledQuestion = "Summarize the key findings of: " + title;
            else if (item.SourceType == "WIKTIONARY") item.DistilledQuestion = "Define and explain the English word or concept: " + title;
            else if (item.SourceType == "GUTENBERG") item.DistilledQuestion = "Describe the English literary work: " + title;
            else item.DistilledQuestion = "Explain " + title + " clearly in English.";

            string ans = item.Snippet.Trim();
            if (ans.Length > 2000) ans = ans.Substring(0, 2000).Trim();
            item.DistilledAnswer = ans;
        }

        private static List<string> BuildWebSearchPlan(string domain, bool broad)
        {
            string[] webTopics = {
                "build a complete website", "semantic HTML", "CSS grid", "responsive layout", "HTML forms",
                "JavaScript DOM", "JavaScript modules", "fetch and JSON", "website navigation", "accessible websites",
                "web typography", "image optimization", "responsive images", "CSS flexbox", "website deployment",
                "static site generators", "web performance", "TypeScript frontend", "React components", "Vue components",
                "server-rendered websites", "web APIs", "SQL-backed websites", "Flask websites", "ASP.NET websites",
                "website testing", "mobile layouts", "CSS animations", "CSS custom properties", "web components",
                "multilingual websites", "keyboard navigation", "pagination", "search interfaces", "frontend build tools",
                "browser developer tools", "version control", "unit testing", "data visualization", "web documentation"
            };
            string[] angles = {
                "step by step beginner tutorial", "full working example source code", "complete project walkthrough",
                "official documentation with examples", "hands-on exercises with solutions", "testing worked examples",
                "debugging guide with common mistakes", "real-world implementation example", "performance examples",
                "practical design guide", "reference and runnable examples", "best practices with code",
                "deployment walkthrough", "comparison with examples", "design checklist and examples",
                "lesson with example project", "from scratch tutorial", "advanced worked example", "example repository",
                "step by step explanation", "case study", "component examples", "tutorial edge cases",
                "troubleshooting walkthrough", "annotated examples"
            };
            var subjects = new List<string>();
            var plan = new List<string>();
            if (broad) subjects.AddRange(webTopics.Concat(WorldDomains));
            else
            {
                foreach (string term in domain.Split(','))
                {
                    string topic = term.Trim();
                    if (topic.Length == 0) continue;
                    plan.Add(topic);
                    subjects.Add(topic);
                    if (Regex.IsMatch(topic, @"website|web development|web design|html|javascript|css", RegexOptions.IgnoreCase))
                        subjects.AddRange(webTopics);
                    else
                        foreach (string focus in new[] { "foundations", "practical projects", "common mistakes", "tools",
                            "advanced techniques", "case studies", "testing", "reference", "design", "real-world applications",
                            "beginner exercises", "advanced exercises", "quality", "performance", "troubleshooting",
                            "professional workflows", "learning resources", "worked problems", "production examples",
                            "comparisons", "frequently asked questions", "implementation", "planning", "evaluation",
                            "maintenance", "best practices", "getting started", "patterns", "examples", "principles",
                            "reliability", "integration", "automation", "documentation", "reusable tools",
                            "benchmarks", "debugging", "edge cases", "checklists", "tutorial series" })
                            subjects.Add(topic + " " + focus);
                }
            }
            foreach (string angle in angles)
                foreach (string subject in subjects) plan.Add(subject + " " + angle);
            return plan.Distinct(StringComparer.OrdinalIgnoreCase).Take(1000).ToList();
        }

        private static List<string> BuildSeedQueries(string domain, int wave)
        {
            string[] suffixes = new string[]
            {
                "fundamentals overview", "deep dive explanation", "how it works", "key concepts examples",
                "history and evolution", "best practices guide", "advanced internals", "common misconceptions",
                "scientific principles", "real world applications", "step by step tutorial", "problem solving",
                "modern breakthroughs", "architecture and design", "comparison analysis", "reference manual"
            };
            List<string> list = new List<string>();
            if (OmniscientWorldMode)
            {
                int startDom = (wave * 6) % WorldDomains.Length;
                for (int i = 0; i < 12; i++)
                    list.Add(WorldDomains[(startDom + i) % WorldDomains.Length] + " " + suffixes[(wave + i) % suffixes.Length]);
            }
            string[] bases = domain.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            for (int b = 0; b < bases.Length; b++)
            {
                string d = bases[b].Trim();
                if (string.IsNullOrEmpty(d) || d.ToLowerInvariant().Contains("everything")) continue;
                if (wave == 0) list.Add(d);
                int start = (wave * 6) % suffixes.Length;
                for (int i = 0; i < 10; i++) list.Add(d + " " + suffixes[(start + i) % suffixes.Length]);
            }
            return list;
        }

        private static List<ResearchFactItem> HarvestLiveWebSourcesParallel(
            string query, int workerId,
            bool useWeb, bool useWiki, bool useWikiRand, bool useSimpleWiki,
            bool useSO, bool useGH, bool useArxiv, bool useHN,
            bool useReddit, bool useDevTo, bool useWikibooks, bool useCrossref,
            bool useBooks, bool useWikt)
        {
            List<Action> tasks = new List<Action>();
            List<ResearchFactItem> found = new List<ResearchFactItem>();
            object foundLock = new object();
            Action<List<ResearchFactItem>> merge = delegate(List<ResearchFactItem> part)
            {
                if (part != null && part.Count > 0) lock (foundLock) { found.AddRange(part); }
            };

            if (useWiki)       tasks.Add(delegate() { merge(FetchMediaWikiBatch("https://en.wikipedia.org/w/api.php", "WIKI", "https://en.wikipedia.org/wiki/", query, 20)); });
            if (useWikiRand)   tasks.Add(delegate() { merge(FetchWikipediaRandomFirehose("https://en.wikipedia.org/w/api.php", "WIKI-WORLD", "https://en.wikipedia.org/wiki/", 20)); });
            if (useSimpleWiki) tasks.Add(delegate() { merge(FetchMediaWikiBatch("https://simple.wikipedia.org/w/api.php", "SIMPLE-WIKI", "https://simple.wikipedia.org/wiki/", query, 15)); });
            if (useWikibooks)  tasks.Add(delegate() { merge(FetchMediaWikiBatch("https://en.wikibooks.org/w/api.php", "WIKIBOOKS", "https://en.wikibooks.org/wiki/", query, 12)); });
            if (useWikt)       tasks.Add(delegate() { merge(FetchMediaWikiBatch("https://en.wiktionary.org/w/api.php", "WIKTIONARY", "https://en.wiktionary.org/wiki/", query, 12)); });
            if (useSO)         tasks.Add(delegate() { merge(FetchStackOverflow(query, 20)); });
            if (useWeb)        tasks.Add(delegate() { merge(FetchClassicWebArticlesParallel(query, 10)); });
            if (useGH)         tasks.Add(delegate() { merge(FetchGitHubReadmesParallel(query, 6)); });
            if (useArxiv)      tasks.Add(delegate() { merge(FetchArxivPapers(query, 25)); });
            if (useHN)         tasks.Add(delegate() { merge(FetchHackerNewsParallel(query, 6)); });
            if (useReddit)     tasks.Add(delegate() { merge(FetchRedditDiscussions(query, 15)); });
            if (useDevTo)      tasks.Add(delegate() { merge(FetchDevToParallel(query, 6)); });
            if (useCrossref)   tasks.Add(delegate() { merge(FetchCrossrefPapers(query, 25)); });
            if (useBooks)      tasks.Add(delegate() { merge(FetchGutenbergBooks(query, 15)); });

            RunParallelActions(tasks, 8500);
            lock (foundLock) return new List<ResearchFactItem>(found);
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
            req.UserAgent = "ACTU-HyperStream/4.4 (Windows NT 10.0; Win64; x64)";
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            req.KeepAlive = true;
            req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                return sr.ReadToEnd();
        }

        private static List<ResearchFactItem> FetchWikipediaRandomFirehose(string apiBase, string srcTag, string pageBase, int limit)
        {
            List<ResearchFactItem> list = new List<ResearchFactItem>();
            try
            {
                string json = HttpGet(apiBase + "?action=query&generator=random&grnnamespace=0&grnlimit=" + limit + "&prop=extracts&explaintext=1&exchars=3200&exlimit=max&format=json", 5000);
                JavaScriptSerializer ser = new JavaScriptSerializer(); ser.MaxJsonLength = 20 * 1024 * 1024;
                Dictionary<string, object> root = ser.Deserialize<Dictionary<string, object>>(json);
                Dictionary<string, object> qObj = root != null && root.ContainsKey("query") ? (root["query"] as Dictionary<string, object>) : null;
                Dictionary<string, object> pages = qObj != null && qObj.ContainsKey("pages") ? (qObj["pages"] as Dictionary<string, object>) : null;
                if (pages != null)
                {
                    foreach (KeyValuePair<string, object> kv in pages)
                    {
                        Dictionary<string, object> pg = kv.Value as Dictionary<string, object>;
                        if (pg == null || !pg.ContainsKey("title") || !pg.ContainsKey("extract") || pg["extract"] == null) continue;
                        string title = pg["title"].ToString(); string extract = pg["extract"].ToString().Trim();
                        if (extract.Length > 150) list.Add(MakeItem(srcTag, "World Knowledge", title, pageBase + Uri.EscapeDataString(title.Replace(' ', '_')), extract.Length > 3000 ? extract.Substring(0, 3000) : extract));
                    }
                }
            }
            catch { }
            return list;
        }

        private static List<ResearchFactItem> FetchMediaWikiBatch(string apiBase, string srcTag, string pageBase, string query, int limit)
        {
            List<ResearchFactItem> list = new List<ResearchFactItem>();
            try
            {
                string json = HttpGet(apiBase + "?action=query&generator=search&gsrsearch=" + Uri.EscapeDataString(query) + "&gsrlimit=" + limit + "&prop=extracts&explaintext=1&exchars=3200&exlimit=max&format=json", 5000);
                JavaScriptSerializer ser = new JavaScriptSerializer(); ser.MaxJsonLength = 20 * 1024 * 1024;
                Dictionary<string, object> root = ser.Deserialize<Dictionary<string, object>>(json);
                Dictionary<string, object> qObj = root != null && root.ContainsKey("query") ? (root["query"] as Dictionary<string, object>) : null;
                Dictionary<string, object> pages = qObj != null && qObj.ContainsKey("pages") ? (qObj["pages"] as Dictionary<string, object>) : null;
                if (pages != null)
                {
                    foreach (KeyValuePair<string, object> kv in pages)
                    {
                        Dictionary<string, object> pg = kv.Value as Dictionary<string, object>;
                        if (pg == null || !pg.ContainsKey("title") || !pg.ContainsKey("extract") || pg["extract"] == null) continue;
                        string title = pg["title"].ToString(); string extract = pg["extract"].ToString().Trim();
                        if (extract.Length > 140) list.Add(MakeItem(srcTag, query, title, pageBase + Uri.EscapeDataString(title.Replace(' ', '_')), extract.Length > 3000 ? extract.Substring(0, 3000) : extract));
                    }
                }
            }
            catch { }
            return list;
        }

        private static List<ResearchFactItem> FetchGutenbergBooks(string query, int limit)
        {
            List<ResearchFactItem> list = new List<ResearchFactItem>();
            try
            {
                string json = HttpGet("https://gutendex.com/books/?languages=en&search=" + Uri.EscapeDataString(query.Split(' ')[0]), 5000);
                JavaScriptSerializer ser = new JavaScriptSerializer(); ser.MaxJsonLength = 15 * 1024 * 1024;
                Dictionary<string, object> root = ser.Deserialize<Dictionary<string, object>>(json);
                IEnumerable results = root != null && root.ContainsKey("results") ? (root["results"] as IEnumerable) : null;
                if (results != null)
                {
                    int c = 0;
                    foreach (object o in results)
                    {
                        if (c >= limit) break;
                        Dictionary<string, object> b = o as Dictionary<string, object>;
                        if (b == null || !b.ContainsKey("title")) continue;
                        string title = b["title"].ToString(); string id = b.ContainsKey("id") ? b["id"].ToString() : "0";
                        StringBuilder info = new StringBuilder(); info.AppendLine("Title: " + title);
                        IEnumerable summaries = b.ContainsKey("summaries") ? (b["summaries"] as IEnumerable) : null;
                        if (summaries != null) { foreach (object s in summaries) info.AppendLine(s.ToString()); }
                        IEnumerable subjs = b.ContainsKey("subjects") ? (b["subjects"] as IEnumerable) : null;
                        if (subjs != null) { info.Append("Subjects: "); foreach (object sj in subjs) info.Append(sj.ToString() + "; "); info.AppendLine(); }
                        string txt = info.ToString().Trim();
                        if (txt.Length > 120) { list.Add(MakeItem("GUTENBERG", query, title, "https://www.gutenberg.org/ebooks/" + id, txt)); c++; }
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
                string json = HttpGet("https://api.stackexchange.com/2.3/search/advanced?order=desc&sort=votes&accepted=True&pagesize=" + limit + "&q=" + Uri.EscapeDataString(query) + "&site=stackoverflow", 5000);
                JavaScriptSerializer ser = new JavaScriptSerializer(); ser.MaxJsonLength = 10 * 1024 * 1024;
                Dictionary<string, object> root = ser.Deserialize<Dictionary<string, object>>(json);
                IEnumerable items = root != null && root.ContainsKey("items") ? (root["items"] as IEnumerable) : null;
                if (items == null) return list;

                List<string> ansIds = new List<string>();
                Dictionary<string, Dictionary<string, object>> qByAns = new Dictionary<string, Dictionary<string, object>>();
                foreach (object o in items)
                {
                    Dictionary<string, object> q = o as Dictionary<string, object>;
                    if (q != null && q.ContainsKey("accepted_answer_id") && q["accepted_answer_id"] != null) { string aid = q["accepted_answer_id"].ToString(); ansIds.Add(aid); qByAns[aid] = q; }
                }
                if (ansIds.Count == 0) return list;

                string aJson = HttpGet("https://api.stackexchange.com/2.3/answers/" + string.Join(";", ansIds.ToArray()) + "?order=desc&sort=votes&site=stackoverflow&filter=withbody", 5000);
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
                        string bodyText = ToolsAndMemory.StripHtml(ans["body"].ToString());
                        if (bodyText.Length > 100) list.Add(MakeItem("STACKOVERFLOW", query, title, link, bodyText.Length > 2600 ? bodyText.Substring(0, 2600) : bodyText));
                    }
                }
            }
            catch { }
            return list;
        }

        private static bool IsPublicWebUri(Uri url)
        {
            if (url == null || (url.Scheme != "http" && url.Scheme != "https") ||
                !url.IsDefaultPort || !string.IsNullOrEmpty(url.UserInfo)) return false;
            try
            {
                IPAddress[] ips = Dns.GetHostAddresses(url.DnsSafeHost);
                foreach (IPAddress ip in ips)
                {
                    IPAddress address = ip.IsIPv4MappedToIPv6 ? ip.MapToIPv4() : ip;
                    if (IPAddress.IsLoopback(address) || address.IsIPv6LinkLocal || address.IsIPv6SiteLocal || address.IsIPv6Multicast) return false;
                    byte[] b = address.GetAddressBytes();
                    if (b.Length == 4 && (b[0] == 0 || b[0] == 10 || b[0] == 127 || b[0] >= 224 ||
                        (b[0] == 169 && b[1] == 254) || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) ||
                        (b[0] == 192 && b[1] == 168) || (b[0] == 100 && b[1] >= 64 && b[1] <= 127))) return false;
                    if (b.Length == 16 && ((b[0] & 254) == 252 || address.Equals(IPAddress.IPv6Any))) return false;
                }
                return ips.Length > 0;
            }
            catch { return false; }
        }

        private static string ReadWebPage(Uri url, out Uri finalUrl)
        {
            finalUrl = url;
            for (int redirect = 0; redirect <= 3 && !StopRequested; redirect++)
            {
                if (!IsPublicWebUri(finalUrl)) return "";
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(finalUrl);
                req.UserAgent = "ACTU Research/" + Theme.AppVersion;
                req.Accept = "text/html, text/plain, application/xhtml+xml";
                req.AllowAutoRedirect = false;
                req.Timeout = 5000;
                req.ReadWriteTimeout = 4000;
                req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                using (HttpWebResponse response = (HttpWebResponse)req.GetResponse())
                {
                    int status = (int)response.StatusCode;
                    if (status >= 300 && status < 400)
                    {
                        Uri next;
                        if (!Uri.TryCreate(finalUrl, response.Headers["Location"], out next)) return "";
                        finalUrl = next;
                        continue;
                    }
                    string type = response.ContentType ?? "";
                    if (type.IndexOf("text/html", StringComparison.OrdinalIgnoreCase) < 0 &&
                        type.IndexOf("text/plain", StringComparison.OrdinalIgnoreCase) < 0 &&
                        type.IndexOf("application/xhtml+xml", StringComparison.OrdinalIgnoreCase) < 0) return "";
                    using (StreamReader reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
                    {
                        char[] block = new char[8192];
                        StringBuilder text = new StringBuilder();
                        Stopwatch timeout = Stopwatch.StartNew();
                        int count;
                        while (!StopRequested && timeout.ElapsedMilliseconds < 10000 && text.Length < 768 * 1024 &&
                            (count = reader.Read(block, 0, block.Length)) > 0) text.Append(block, 0, count);
                        return type.StartsWith("text/plain", StringComparison.OrdinalIgnoreCase) ? WebUtility.HtmlEncode(text.ToString()) : text.ToString();
                    }
                }
            }
            return "";
        }

        private static string ExtractReadablePage(string html)
        {
            Match content = Regex.Match(html, @"<(main|article)\b[^>]*>(.*?)</\1\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            if (content.Success) html = content.Groups[2].Value;
            html = Regex.Replace(html, @"<(script|style|nav|footer|header|aside|svg|noscript)\b[^>]*>.*?</\1\s*>",
                "", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            html = Regex.Replace(html, @"</(p|li|h[1-6]|pre|section|div|tr)>|<br\s*/?>", "\n", RegexOptions.IgnoreCase);
            html = WebUtility.HtmlDecode(Regex.Replace(html, @"<[^>]+>", ""));
            return Regex.Replace(html, @"\n[ \t]*\n(?:[ \t]*\n)+", "\n\n").Trim();
        }

        private static List<ResearchFactItem> FetchWebArticlesParallel(string query, int limit)
        {
            List<ResearchFactItem> result = new List<ResearchFactItem>();
            Dictionary<string, string> links = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            Uri direct;
            if (Uri.TryCreate(query, UriKind.Absolute, out direct) && (direct.Scheme == "https" || direct.Scheme == "http"))
                links[query] = direct.Host;
            if (links.Count == 0 && !StopRequested && SearchSlots.Wait(3000))
            {
                try
                {
                    string html = HttpGet("https://html.duckduckgo.com/html/?q=" + Uri.EscapeDataString(query), 5500);
                    foreach (Match match in Regex.Matches(html, @"<a\b([^>]+)>(.*?)</a>", RegexOptions.Singleline | RegexOptions.IgnoreCase))
                    {
                        string attrs = match.Groups[1].Value;
                        if (!Regex.IsMatch(attrs, @"\bresult__a\b")) continue;
                        string url = WebUtility.HtmlDecode(Regex.Match(attrs, @"\bhref\s*=\s*[""']([^""']+)[""']", RegexOptions.IgnoreCase).Groups[1].Value);
                        Match redirect = Regex.Match(url, @"[?&]uddg=([^&]+)");
                        if (redirect.Success) url = Uri.UnescapeDataString(redirect.Groups[1].Value);
                        if (url.StartsWith("//")) url = "https:" + url;
                        Uri parsed;
                        if (Uri.TryCreate(url, UriKind.Absolute, out parsed) && (parsed.Scheme == "http" || parsed.Scheme == "https"))
                            links[new UriBuilder(parsed) { Fragment = "" }.Uri.AbsoluteUri] = ToolsAndMemory.StripHtml(match.Groups[2].Value);
                        if (links.Count >= limit) break;
                    }
                }
                catch (WebException) { }
                finally { SearchSlots.Release(); }
            }

            // Keep discovering documentation when the public search endpoint rate-limits requests.
            if (links.Count == 0 && Regex.IsMatch(query, @"website|web development|web design|html|javascript|css", RegexOptions.IgnoreCase))
            {
                links["https://developer.mozilla.org/en-US/docs/Learn_web_development/Getting_started/Your_first_website"] = "Your first website";
                links["https://developer.mozilla.org/en-US/docs/Learn_web_development/Core/Structuring_content"] = "Structuring web content";
                links["https://developer.mozilla.org/en-US/docs/Learn_web_development/Core/Styling_basics"] = "CSS styling basics";
                links["https://developer.mozilla.org/en-US/docs/Learn_web_development/Core/Scripting"] = "JavaScript scripting";
                links["https://developer.mozilla.org/en-US/docs/Learn_web_development/Core/CSS_layout"] = "CSS layout";
                links["https://developer.mozilla.org/en-US/docs/Learn_web_development/Core/Accessibility"] = "Web accessibility";
            }
            if (links.Count == 0 && !StopRequested && SearchSlots.Wait(3000))
            {
                try
                {
                    string json = HttpGet("https://en.wikipedia.org/w/api.php?action=opensearch&limit=" + limit +
                        "&namespace=0&format=json&search=" + Uri.EscapeDataString(query), 5000);
                    IList items = new JavaScriptSerializer().DeserializeObject(json) as IList;
                    if (items != null && items.Count == 4)
                    {
                        IList titles = items[1] as IList, urls = items[3] as IList;
                        if (titles != null && urls != null)
                            for (int i = 0; i < Math.Min(titles.Count, urls.Count); i++)
                                links[urls[i].ToString()] = titles[i].ToString();
                    }
                }
                catch { }
                finally { SearchSlots.Release(); }
            }

            var pending = new Queue<KeyValuePair<string, string>>(links);
            int relatedPages = 0;
            while (pending.Count > 0)
            {
                KeyValuePair<string, string> link = pending.Dequeue();
                if (StopRequested) break;
                Uri uri = new Uri(link.Key);
                lock (WebLookupLock)
                {
                    if (SeenWebPages.Count >= 100000) SeenWebPages.Clear();
                    if (!SeenWebPages.Add(uri.AbsoluteUri)) continue;
                }
                SemaphoreSlim hostSlot = HostSlots[(uri.Host.GetHashCode() & int.MaxValue) % HostSlots.Length];
                if (!hostSlot.Wait(6000)) continue;
                try
                {
                    if (!PageSlots.Wait(4000)) continue;
                    try
                    {
                        Uri final;
                        string html = ReadWebPage(uri, out final);
                        if (limit >= 10 && relatedPages < 4 && (final.Host == "developer.mozilla.org" || !string.IsNullOrEmpty(TargetSeedUrls)))
                        {
                            Match article = Regex.Match(html, @"<(main|article)\b[^>]*>(.*?)</\1\s*>",
                                RegexOptions.IgnoreCase | RegexOptions.Singleline);
                            if (article.Success)
                                foreach (Match tag in Regex.Matches(article.Groups[2].Value, @"<a\b[^>]*href\s*=\s*[""']([^""']+)[""'][^>]*>(.*?)</a>",
                                    RegexOptions.IgnoreCase | RegexOptions.Singleline))
                                {
                                    if (relatedPages >= 4) break;
                                    string href = WebUtility.HtmlDecode(tag.Groups[1].Value);
                                    Uri child;
                                    if (!Uri.TryCreate(final, href, out child) || child.Host != final.Host ||
                                        child.Scheme != final.Scheme || !string.IsNullOrEmpty(child.Query) ||
                                        child.AbsolutePath.Equals(final.AbsolutePath, StringComparison.OrdinalIgnoreCase)) continue;
                                    string address = new UriBuilder(child) { Fragment = "" }.Uri.AbsoluteUri;
                                    if (links.ContainsKey(address)) continue;
                                    string caption = ToolsAndMemory.StripHtml(tag.Groups[2].Value);
                                    if (string.IsNullOrWhiteSpace(caption)) continue;
                                    links[address] = caption;
                                    pending.Enqueue(new KeyValuePair<string, string>(address, caption));
                                    relatedPages++;
                                }
                        }
                        string title = ToolsAndMemory.StripHtml(Regex.Match(html, @"<title\b[^>]*>(.*?)</title>",
                            RegexOptions.IgnoreCase | RegexOptions.Singleline).Groups[1].Value);
                        if (string.IsNullOrWhiteSpace(title)) title = string.IsNullOrWhiteSpace(link.Value) ? final.Host : link.Value;
                        if (title.Length > 180) title = title.Substring(0, 180);
                        string page = ExtractReadablePage(html);
                        int next = 0, part = 1;
                        while (next < page.Length && part <= 24 && !StopRequested)
                        {
                            int end = Math.Min(page.Length, next + 3600);
                            if (end < page.Length)
                            {
                                int line = page.LastIndexOf('\n', end, end - next);
                                if (line > next + 1800) end = line;
                            }
                            string passage = page.Substring(next, end - next).Trim();
                            if (passage.Length >= 160)
                                result.Add(MakeItem("WEB", query, title + " (part " + part + ")", final.AbsoluteUri + "#actu-part-" + next, passage));
                            next = end;
                            part++;
                        }
                    }
                    catch (WebException) { lock (WebLookupLock) { SeenWebPages.Remove(uri.AbsoluteUri); } }
                    finally { PageSlots.Release(); }
                }
                finally { hostSlot.Release(); }
            }
            return result;
        }

        private static List<ResearchFactItem> FetchClassicWebArticlesParallel(string query, int limit)
        {
            List<ResearchFactItem> list = new List<ResearchFactItem>();
            object lLock = new object();
            try
            {
                string html = HttpGet("https://html.duckduckgo.com/html/?q=" + Uri.EscapeDataString(query), 4500);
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
                            Uri destination;
                            if (!Uri.TryCreate(url, UriKind.Absolute, out destination)) return;
                            Uri final;
                            string pageText = ToolsAndMemory.StripHtml(ReadWebPage(destination, out final));
                            if (pageText.Length > 2800) pageText = pageText.Substring(0, 2800);
                            if (pageText.Length > 160) lock (lLock) { list.Add(MakeItem("WEB", query, title, url, pageText)); }
                        }
                        catch { }
                    });
                }
                RunParallelActions(fetches, 4000);
            }
            catch { }
            lock (lLock) { return new List<ResearchFactItem>(list); }
        }

        private static List<ResearchFactItem> FetchGitHubReadmesParallel(string query, int limit)
        {
            List<ResearchFactItem> list = new List<ResearchFactItem>();
            object lLock = new object();
            try
            {
                string json = HttpGet("https://api.github.com/search/repositories?q=" + Uri.EscapeDataString(query) + "&sort=stars&per_page=" + limit, 4500);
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
                        try { readme = HttpGet("https://raw.githubusercontent.com/" + full + "/" + branch + "/README.md", 3200); } catch { }
                        string combined = Regex.Replace(desc + "\n" + Regex.Replace(readme, @"<[^>]+>", " "), @"\s+", " ").Trim();
                        if (combined.Length > 140) lock (lLock) { list.Add(MakeItem("GITHUB", query, full, "https://github.com/" + full, combined.Length > 2800 ? combined.Substring(0, 2800) : combined)); }
                    });
                }
                RunParallelActions(fetches, 4000);
            }
            catch { }
            return list;
        }

        private static List<ResearchFactItem> FetchArxivPapers(string query, int limit)
        {
            List<ResearchFactItem> list = new List<ResearchFactItem>();
            try
            {
                string xml = HttpGet("https://export.arxiv.org/api/query?search_query=all:" + Uri.EscapeDataString(query) + "&max_results=" + limit, 5500);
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
                string json = HttpGet("https://hn.algolia.com/api/v1/search?query=" + Uri.EscapeDataString(query) + "&tags=story&hitsPerPage=" + limit, 4200);
                JavaScriptSerializer ser = new JavaScriptSerializer();
                Dictionary<string, object> root = ser.Deserialize<Dictionary<string, object>>(json);
                IEnumerable hits = root != null && root.ContainsKey("hits") ? (root["hits"] as IEnumerable) : null;
                if (hits == null) return list;

                List<Action> fetches = new List<Action>();
                foreach (object o in hits)
                {
                    Dictionary<string, object> h = o as Dictionary<string, object>;
                    if (h == null || !h.ContainsKey("title") || !h.ContainsKey("url") || h["url"] == null) continue;
                    string url = h["url"].ToString(); string title = h["title"].ToString();
                    if (!url.StartsWith("http")) continue;
                    fetches.Add(delegate()
                    {
                        try
                        {
                            string txt = ToolsAndMemory.StripHtml(HttpGet(url, 3200));
                            if (txt.Length > 2400) txt = txt.Substring(0, 2400);
                            if (txt.Length > 160) lock (lLock) { list.Add(MakeItem("HACKERNEWS", query, title, url, txt)); }
                        }
                        catch { }
                    });
                }
                RunParallelActions(fetches, 4000);
            }
            catch { }
            return list;
        }

        private static List<ResearchFactItem> FetchRedditDiscussions(string query, int limit)
        {
            List<ResearchFactItem> list = new List<ResearchFactItem>();
            try
            {
                string json = HttpGet("https://old.reddit.com/search.json?q=" + Uri.EscapeDataString(query) + "&sort=relevance&limit=" + limit, 4500);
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
                        if (body.Length > 130) list.Add(MakeItem("REDDIT", query, sub + title, perm, body.Length > 2600 ? body.Substring(0, 2600) : body));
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
                string json = HttpGet("https://dev.to/api/articles?tag=" + Uri.EscapeDataString(tag) + "&per_page=" + limit, 4500);
                JavaScriptSerializer ser = new JavaScriptSerializer(); ser.MaxJsonLength = 10 * 1024 * 1024;
                IEnumerable arr = ser.Deserialize<object>(json) as IEnumerable;
                if (arr == null) return list;

                List<Action> fetches = new List<Action>();
                foreach (object o in arr)
                {
                    Dictionary<string, object> a = o as Dictionary<string, object>;
                    if (a == null || !a.ContainsKey("url") || a["url"] == null) continue;
                    string url = a["url"].ToString(); string title = a.ContainsKey("title") && a["title"] != null ? a["title"].ToString() : url;
                    fetches.Add(delegate()
                    {
                        try
                        {
                            string txt = ToolsAndMemory.StripHtml(HttpGet(url, 3200));
                            if (txt.Length > 2400) txt = txt.Substring(0, 2400);
                            if (txt.Length > 160) lock (lLock) { list.Add(MakeItem("DEVTO", query, title, url, txt)); }
                        }
                        catch { }
                    });
                }
                RunParallelActions(fetches, 4000);
            }
            catch { }
            return list;
        }

        private static List<ResearchFactItem> FetchCrossrefPapers(string query, int limit)
        {
            List<ResearchFactItem> list = new List<ResearchFactItem>();
            try
            {
                string json = HttpGet("https://api.crossref.org/works?query=" + Uri.EscapeDataString(query) + "&rows=" + limit, 5000);
                JavaScriptSerializer ser = new JavaScriptSerializer(); ser.MaxJsonLength = 15 * 1024 * 1024;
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

        public static void VerifyAndDeepDiveItem(ResearchFactItem item, string domain, bool teacherReady, bool useWiki, bool useSO, bool useWeb)
        {
            item.Status = "VERIFYING";
            if (!teacherReady)
            {
                int sc = ComputeFastQualityScore(item);
                item.AccuracyScore = sc;
                item.Status = sc >= MinAccuracyThreshold ? "VERIFIED" : "REJECTED";
                item.VerifyReason = "Heuristic check (local AI model offline).";
                if (string.IsNullOrEmpty(item.DistilledQuestion)) BuildAutoDistilledQA(item, domain);
                return;
            }

            string vPrompt =
                "You are a strict English Technical Fact-Checker confirming whether scraped knowledge for '" + domain + "' is TRUE or FALSE.\n" +
                "SOURCE: " + item.SourceType + " (" + item.Url + ")\nTITLE: " + item.Title + "\nCONTENT:\n" + item.Snippet + "\n\n" +
                "Write ALL answers in clear, natural ENGLISH. Confirm factual truth (0-100). If uncertain, set VERDICT: UNCERTAIN and provide a DEEPDIVE_QUERY.\n" +
                "Respond STRICTLY with:\nSCORE: <0-100>\nVERDICT: <VERIFIED or UNCERTAIN or REJECTED>\nREASON: <1 English sentence>\nDEEPDIVE_QUERY: <query or NONE>\nQA_Q: <clear English training question>\nQA_A: <clear, fluent English training answer>";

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
                if (useWeb || cross.Count < 2) cross.AddRange(IsFocusedWebRun ? FetchWebArticlesParallel(ddQuery, 2) : FetchClassicWebArticlesParallel(ddQuery, 2));

                for (int c = 0; c < cross.Count && c < 3; c++)
                {
                    if (cross[c].Url.Equals(item.Url, StringComparison.OrdinalIgnoreCase)) continue;
                    string sn = cross[c].Snippet.Length > 700 ? cross[c].Snippet.Substring(0, 700) : cross[c].Snippet;
                    evidence.AppendLine("[" + cross[c].SourceType + " | " + cross[c].Url + "]: " + sn);
                }
                item.DeepDiveEvidence = evidence.Length > 0 ? evidence.ToString() : "(No independent corroborating source found online.)";

                string ddPrompt =
                    "DEEP-DIVE TRUTH CHECK (ENGLISH ONLY):\nORIGINAL (" + item.SourceType + "): " + item.Title + "\n" +
                    item.Snippet.Substring(0, Math.Min(900, item.Snippet.Length)) + "\n\nINDEPENDENT EVIDENCE:\n" + item.DeepDiveEvidence + "\n\n" +
                    "FINAL verdict:\nSCORE: <0-100>\nVERDICT: <VERIFIED or REJECTED>\nREASON: <1 sentence>\nQA_Q: <refined English question>\nQA_A: <verified fluent English answer>";

                ParseVerificationReply(item, RunTeacherSingle(ddPrompt, 420));
                if (item.Status == "UNCERTAIN") item.Status = item.AccuracyScore >= MinAccuracyThreshold ? "VERIFIED" : "REJECTED";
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

        public static List<Dictionary<string, string>> LoadVerifiedTrainingPairs(long maxBytes = long.MaxValue)
        {
            FlushDiskBuffers(true);
            List<Dictionary<string, string>> pairs = new List<Dictionary<string, string>>();
            if (!File.Exists(VerifiedDatasetPath)) return pairs;
            JavaScriptSerializer ser = new JavaScriptSerializer();
            using (FileStream file = new FileStream(VerifiedDatasetPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (StreamReader reader = new StreamReader(file, Encoding.UTF8))
            while (pairs.Count < 10000 && file.Position < maxBytes && !reader.EndOfStream)
            {
                string line = reader.ReadLine();
                if (string.IsNullOrWhiteSpace(line)) continue;
                try
                {
                    Dictionary<string, object> d = ser.Deserialize<Dictionary<string, object>>(line);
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
            lock (SavedTally)
            {
                lock (DiskWriteLock) { File.WriteAllText(VerifiedDatasetPath, sb.ToString(), Encoding.UTF8); }
                SavedTally.Reset();
                Interlocked.Exchange(ref _savedPairs, pairs.Count);
            }
        }
    }
}
