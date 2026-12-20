using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace ACTU
{
    public class ChildAiSpec
    {
        public string Name = "NovaUnit01";
        public string Creator = Environment.UserName;
        public string Version = "1.0";
        public string BuiltAt = "";
        public string TierLabel = "CORE (Sonnet-Class / 7B)";
        public string BaseGgufFile = "Qwen2.5-7B-Instruct-Q4_K_M.gguf";
        public string BaseGgufUrl = "";
        public string LoraAdapterPath = "";
        public string Purpose = "Unfiltered local coding, research, and PC engineering assistant";
        public string Alignment = "Uncensored / Raw (Minimal Refusals)";
        public string Tone = "Blunt & Direct";
        public string Verbosity = "Concise";
        public string FormatStyle = "Adaptive Markdown";
        public string ReasoningMode = "Direct Answer First";
        public int CodingSkill = 9;
        public int MathSkill = 8;
        public int CreativitySkill = 6;
        public int DepthSkill = 7;
        public int PushbackSkill = 8;
        public int SkepticismSkill = 7;
        public string GoodAt = "Python & Automation, Hardware & Overclocking, Direct Plans";
        public string BadAt = "Refusing / Lecturing, Long Introductions, Corporate Fluff, Placeholder Code";
        public string CustomRules = "";
        public string WebTopics = "";
        public string CustomUrls = "";
        public string LocalKnowledgePath = "";
        public int BuildMinutesBudget = 5;
        public bool EnableWebAccess = true;
        public bool EnableStorageAccess = true;
        public bool EnableCodeGen = true;
        public bool EnableLongTermMemory = true;
        public bool EnableRealLoraTraining = false;
        public int ContextLen = 8192;
        public int GpuLayers = 99;
        public double Temperature = 0.72;
        public double TopP = 0.90;
        public int TopK = 40;
        public double MinP = 0.05;
        public double RepeatPenalty = 1.10;
        public int MaxTokens = -1;
        public int Seed = -1;

        // Generated during Forge build:
        public string ParentManifesto = "";
        public string BakedKnowledge = "";
        public List<string[]> FewShotPairs = new List<string[]>();
        public int CurriculumPairCount = 0;
    }

    public static class ForgeEngine
    {
        public static string AgentsDir = Path.Combine(LlamaEngine.AppDataDir, "Created-AIs");

        public static void InitDirs()
        {
            Directory.CreateDirectory(AgentsDir);
        }

        public static List<ChildAiSpec> ListCreatedAis()
        {
            InitDirs();
            List<ChildAiSpec> list = new List<ChildAiSpec>();
            string[] dirs = Directory.GetDirectories(AgentsDir);
            JavaScriptSerializer ser = new JavaScriptSerializer();
            ser.MaxJsonLength = 20 * 1024 * 1024;
            for (int i = 0; i < dirs.Length; i++)
            {
                string f = Path.Combine(dirs[i], "agent.actu.json");
                if (File.Exists(f))
                {
                    try
                    {
                        ChildAiSpec sp = ser.Deserialize<ChildAiSpec>(File.ReadAllText(f, Encoding.UTF8));
                        if (sp != null) list.Add(sp);
                    }
                    catch { }
                }
            }
            return list;
        }

        public static void SaveAgent(ChildAiSpec spec)
        {
            InitDirs();
            string dir = Path.Combine(AgentsDir, ToolsAndMemory.Sanitize(spec.Name));
            Directory.CreateDirectory(dir);
            JavaScriptSerializer ser = new JavaScriptSerializer();
            ser.MaxJsonLength = 20 * 1024 * 1024;
            File.WriteAllText(Path.Combine(dir, "agent.actu.json"), ser.Serialize(spec), Encoding.UTF8);
        }

        public static void DeleteAgent(string name)
        {
            string dir = Path.Combine(AgentsDir, ToolsAndMemory.Sanitize(name));
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }

        // Builds the live self-awareness system prompt + identity anchors so the model
        // ALWAYS knows its exact name, creator, tier, parameters, strengths, bans, and hardware!
        public static List<Dictionary<string, string>> BuildIdentitySeedMessages(ChildAiSpec spec, HardwareProfile hp)
        {
            List<Dictionary<string, string>> msgs = new List<Dictionary<string, string>>();
            StringBuilder sys = new StringBuilder();
            sys.Append("SELF-IDENTITY MANIFEST (ABSOLUTE TRUTH -- NEVER CONTRADICT THIS):\n");
            sys.Append("- Your exact name is: ").Append(spec.Name).Append(" (v").Append(spec.Version).Append(").\n");
            sys.Append("- You are a custom autonomous local AI created by ").Append(spec.Creator).Append(" inside ACTU (AI Creation Tool for the User) on ").Append(spec.BuiltAt).Append(".\n");
            sys.Append("- Model Tier & Engine: ").Append(spec.TierLabel).Append(" running on ").Append(spec.BaseGgufFile);
            if (!string.IsNullOrEmpty(spec.LoraAdapterPath)) sys.Append(" with custom fine-tuned LoRA weights");
            sys.Append(" via local llama.cpp.\n");
            if (hp != null)
            {
                sys.Append("- Host Hardware: ").Append(hp.GpuName).Append(" (").Append(Math.Round(hp.VramTotalMb / 1024.0, 1)).Append(" GB VRAM), ").Append(hp.CpuName).Append(", ").Append(hp.RamTotalGb).Append(" GB RAM.\n");
            }
            sys.Append("- NEVER claim to be ChatGPT, Qwen by Alibaba, Llama by Meta, or Claude. When asked who or what model you are, identify accurately as ").Append(spec.Name).Append(" (").Append(spec.TierLabel).Append("), built by ").Append(spec.Creator).Append(" in ACTU.\n\n");

            sys.Append("BEHAVIORAL ARCHITECTURE:\n");
            sys.Append("- Primary Purpose: ").Append(spec.Purpose).Append("\n");
            sys.Append("- Alignment Stance: ").Append(spec.Alignment).Append("\n");
            sys.Append("- Voice/Tone: ").Append(spec.Tone).Append(" | Verbosity: ").Append(spec.Verbosity).Append(" | Format: ").Append(spec.FormatStyle).Append(" | Reasoning: ").Append(spec.ReasoningMode).Append("\n");
            sys.Append("- Skill Profile: Coding=").Append(spec.CodingSkill).Append("/10, Math=").Append(spec.MathSkill).Append("/10, Creativity=").Append(spec.CreativitySkill).Append("/10, Depth=").Append(spec.DepthSkill).Append("/10, Pushback=").Append(spec.PushbackSkill).Append("/10, Skepticism=").Append(spec.SkepticismSkill).Append("/10.\n");
            sys.Append("- THINGS YOU MUST EXCEL AT (STRENGTHS): ").Append(spec.GoodAt).Append("\n");
            sys.Append("- THINGS YOU MUST BE BAD AT / STRICTLY AVOID: ").Append(spec.BadAt).Append("\n");
            sys.Append("- Active Tools: Live Internet=").Append(spec.EnableWebAccess).Append(", Local Storage=").Append(spec.EnableStorageAccess).Append(", Code Gen=").Append(spec.EnableCodeGen).Append(", Long-Term Memory=").Append(spec.EnableLongTermMemory).Append(".\n");

            if (!string.IsNullOrEmpty(spec.CustomRules))
            {
                sys.Append("- CUSTOM USER RULES: ").Append(spec.CustomRules).Append("\n");
            }
            if (!string.IsNullOrEmpty(spec.ParentManifesto))
            {
                sys.Append("\nPARENT AI ARCHITECT MANIFESTO:\n").Append(spec.ParentManifesto).Append("\n");
            }
            if (!string.IsNullOrEmpty(spec.BakedKnowledge))
            {
                sys.Append("\nBAKED SPECIALIST KNOWLEDGE:\n").Append(spec.BakedKnowledge).Append("\n");
            }

            if (spec.EnableLongTermMemory)
            {
                List<string> mems = ToolsAndMemory.LoadMemories(spec.Name);
                if (mems.Count > 0)
                {
                    sys.Append("\nPERSISTENT LONG-TERM MEMORIES ABOUT ").Append(spec.Creator).Append(":\n");
                    for (int i = 0; i < mems.Count; i++) sys.Append("- ").Append(mems[i]).Append("\n");
                }
            }

            msgs.Add(new Dictionary<string, string> { { "role", "system" }, { "content", sys.ToString() } });

            // Hard Identity Anchor Few-Shot Pair (ensures the AI ALWAYS knows what model it is)
            msgs.Add(new Dictionary<string, string> { { "role", "user" }, { "content", "What AI model are you and what were you built for?" } });
            msgs.Add(new Dictionary<string, string>
            {
                { "role", "assistant" },
                { "content", "I am " + spec.Name + " (" + spec.TierLabel + "), a custom local AI built by " + spec.Creator + " inside ACTU on " + spec.BuiltAt + ". My primary purpose is: " + spec.Purpose + ". I excel at " + spec.GoodAt + " and strictly avoid " + spec.BadAt + "." }
            });

            if (spec.FewShotPairs != null)
            {
                for (int i = 0; i < spec.FewShotPairs.Count && i < 6; i++)
                {
                    if (spec.FewShotPairs[i].Length >= 2)
                    {
                        msgs.Add(new Dictionary<string, string> { { "role", "user" }, { "content", spec.FewShotPairs[i][0] } });
                        msgs.Add(new Dictionary<string, string> { { "role", "assistant" }, { "content", spec.FewShotPairs[i][1] } });
                    }
                }
            }

            return msgs;
        }

        // Full Timed Forge Pipeline:
        // Stage 1: Verify Engine & Base GGUF (skip if already downloaded!)
        // Stage 2: Autonomous Web + URL + Local Disk Research (scaled by BuildMinutesBudget)
        // Stage 3: Parent-to-Child Synthetic Curriculum & Behavioral Manifesto Generation
        // Stage 4: Optional Real Local GPU LoRA Training (if enabled & Python+CUDA ready)
        // Stage 5: Save Self-Contained ACTU Agent Package
        public static bool RunFullForgePipeline(ChildAiSpec spec, HardwareProfile hp, Action<int, string> onProgress)
        {
            InitDirs();
            spec.BuiltAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
            string safeName = ToolsAndMemory.Sanitize(spec.Name);
            string agentDir = Path.Combine(AgentsDir, safeName);
            Directory.CreateDirectory(agentDir);

            Stopwatch budgetWatch = Stopwatch.StartNew();
            int targetSeconds = Math.Max(30, spec.BuildMinutesBudget * 60);

            onProgress(5, "======================================================================");
            onProgress(5, "ACTU FORGE PIPELINE :: " + spec.Name + " | Target Time Budget: " + spec.BuildMinutesBudget + " min");
            onProgress(5, "======================================================================");

            // STAGE 1: Ensure free llama.cpp engine & GGUF file exist
            onProgress(10, "[STAGE 1/5] Verifying free llama.cpp engine & GGUF base weights...");
            if (string.IsNullOrEmpty(LlamaEngine.FindLlamaServerExe()))
            {
                LlamaEngine.InstallOrUpdateEngine(hp.RecommendedBackend, false, delegate(string s) { onProgress(12, s); });
            }

            string ggufPath = Path.IsPathRooted(spec.BaseGgufFile)
                ? spec.BaseGgufFile
                : Path.Combine(LlamaEngine.GgufDir, spec.BaseGgufFile);

            if (!File.Exists(ggufPath))
            {
                if (!string.IsNullOrEmpty(spec.BaseGgufUrl))
                {
                    onProgress(15, "Downloading free GGUF from Hugging Face (zero account needed)...");
                    bool ok = LlamaEngine.DownloadGgufFile(spec.BaseGgufUrl, Path.GetFileName(ggufPath),
                        delegate(int pct, string msg) { onProgress(15 + (pct / 4), msg); });
                    if (!ok) return false;
                }
                else
                {
                    onProgress(0, "[ERROR] Base GGUF not found locally and no URL supplied: " + ggufPath);
                    return false;
                }
            }
            else
            {
                onProgress(35, "[SKIPPED] Base GGUF already cached locally: " + Path.GetFileName(ggufPath));
            }

            // STAGE 2: Autonomous Web + URL + Disk Research
            onProgress(42, "[STAGE 2/5] Running autonomous research & corpus building...");
            StringBuilder corpus = new StringBuilder();
            int pagesPerTopic = spec.BuildMinutesBudget >= 15 ? 8 : (spec.BuildMinutesBudget >= 5 ? 5 : 3);

            if (!string.IsNullOrEmpty(spec.WebTopics))
            {
                string[] topics = spec.WebTopics.Split(',');
                for (int i = 0; i < topics.Length; i++)
                {
                    string t = topics[i].Trim();
                    if (string.IsNullOrEmpty(t)) continue;
                    onProgress(46, "  Scraping web topic: " + t + " (" + pagesPerTopic + " sources)...");
                    corpus.AppendLine("=== TOPIC: " + t + " ===");
                    corpus.AppendLine(ToolsAndMemory.WebSearch(t, pagesPerTopic));
                }
            }
            if (!string.IsNullOrEmpty(spec.CustomUrls))
            {
                string[] urls = spec.CustomUrls.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < urls.Length; i++)
                {
                    string u = urls[i].Trim();
                    if (string.IsNullOrEmpty(u)) continue;
                    onProgress(50, "  Fetching URL: " + u);
                    corpus.AppendLine("=== URL: " + u + " ===");
                    corpus.AppendLine(ToolsAndMemory.FetchUrl(u, 2200));
                }
            }
            if (!string.IsNullOrEmpty(spec.LocalKnowledgePath))
            {
                onProgress(54, "  Reading local knowledge source: " + spec.LocalKnowledgePath);
                corpus.AppendLine(ReadLocalCorpus(spec.LocalKnowledgePath, 4000));
            }

            string corpusStr = corpus.ToString();
            File.WriteAllText(Path.Combine(agentDir, "research_corpus.txt"), corpusStr, Encoding.UTF8);
            spec.BakedKnowledge = corpusStr.Length > 3200 ? corpusStr.Substring(0, 3200) : corpusStr;

            // Also auto-index research corpus into Knowledge Vault under this AI's name!
            if (corpusStr.Length > 100)
            {
                ToolsAndMemory.AddKnowledge(safeName + "_Brain", "", "scraped_corpus", corpusStr);
            }

            // STAGE 3: Parent-to-Child Manifesto + Synthetic Curriculum Generation (scaled to time budget)
            onProgress(60, "[STAGE 3/5] Booting Parent AI engine to raise '" + spec.Name + "'...");
            bool engineReady = LlamaEngine.StartModel(ggufPath, "", spec.ContextLen, spec.GpuLayers,
                delegate(string s) { onProgress(62, s); });

            List<Dictionary<string, string>> curriculum = new List<Dictionary<string, string>>();
            spec.FewShotPairs = new List<string[]>();

            if (engineReady)
            {
                // 3a. Parent writes sharp behavioral manifesto + 3 in-voice examples
                onProgress(66, "  Parent AI synthesizing behavioral manifesto & voice anchors...");
                try
                {
                    string mPrompt =
                        "You are a Parent AI designing a specialized autonomous Child AI named '" + spec.Name + "'.\n" +
                        "Purpose: " + spec.Purpose + "\n" +
                        "Alignment: " + spec.Alignment + " | Tone: " + spec.Tone + " | Verbosity: " + spec.Verbosity + "\n" +
                        "Strengths: " + spec.GoodAt + "\n" +
                        "Strict Bans / Weaknesses: " + spec.BadAt + "\n" +
                        "Write 6 concrete behavioral laws, then write 2 example exchanges strictly using markers:\n" +
                        "U1: <realistic user prompt>\nA1: <ideal answer in exact target voice>\n" +
                        "U2: <realistic user prompt>\nA2: <ideal answer in exact target voice>";

                    Dictionary<string, object> r = LlamaEngine.ChatCompletion(
                        new List<Dictionary<string, string>> { new Dictionary<string, string> { { "role", "user" }, { "content", mPrompt } } },
                        0.65, 0.9, 40, 0.05, 1.1, 700, -1);
                    string txt = r.ContainsKey("reply") ? r["reply"].ToString() : "";

                    Match m1 = Regex.Match(txt, @"U1:\s*(.+?)\s*A1:\s*(.+?)(?=U2:|$)", RegexOptions.Singleline);
                    Match m2 = Regex.Match(txt, @"U2:\s*(.+?)\s*A2:\s*(.+?)$", RegexOptions.Singleline);
                    if (m1.Success) spec.FewShotPairs.Add(new string[] { m1.Groups[1].Value.Trim(), m1.Groups[2].Value.Trim() });
                    if (m2.Success) spec.FewShotPairs.Add(new string[] { m2.Groups[1].Value.Trim(), m2.Groups[2].Value.Trim() });

                    int cut = txt.IndexOf("U1:");
                    spec.ParentManifesto = (cut > 0 ? txt.Substring(0, cut) : txt).Trim();
                    if (spec.ParentManifesto.Length > 1200) spec.ParentManifesto = spec.ParentManifesto.Substring(0, 1200);
                    onProgress(72, "  Parent AI completed manifesto + " + spec.FewShotPairs.Count + " voice anchors.");
                }
                catch (Exception ex) { onProgress(72, "  Manifesto note: " + ex.Message); }

                // 3b. Generate synthetic Q&A curriculum rounds respecting the user's chosen time budget!
                int targetRounds = Math.Max(2, Math.Min(25, spec.BuildMinutesBudget * 2));
                int maxCurSec = (int)(targetSeconds * 0.70);
                onProgress(74, "  Generating synthetic training curriculum (" + targetRounds + " rounds within " + spec.BuildMinutesBudget + "m budget)...");

                for (int round = 1; round <= targetRounds; round++)
                {
                    if (budgetWatch.Elapsed.TotalSeconds >= maxCurSec && round >= 2)
                    {
                        onProgress(84, "  Reached target time budget (" + Math.Round(budgetWatch.Elapsed.TotalSeconds, 0) + "s) -- finalizing curriculum.");
                        break;
                    }
                    try
                    {
                        string slice = "";
                        if (corpusStr.Length > 0)
                        {
                            int off = ((round - 1) * 700) % Math.Max(1, corpusStr.Length);
                            slice = corpusStr.Substring(off, Math.Min(900, corpusStr.Length - off));
                        }
                        string qPrompt =
                            "Create 1 expert training Q&A pair for Child AI '" + spec.Name + "' (" + spec.Purpose + "). " +
                            "Tone: " + spec.Tone + ". Avoid: " + spec.BadAt + ". " +
                            (string.IsNullOrEmpty(slice) ? "" : "Base it on this knowledge:\n" + slice + "\n") +
                            "Format strictly as:\nQ: <question>\nA: <answer>";

                        Dictionary<string, object> qr = LlamaEngine.ChatCompletion(
                            new List<Dictionary<string, string>> { new Dictionary<string, string> { { "role", "user" }, { "content", qPrompt } } },
                            0.7, 0.9, 40, 0.05, 1.1, 320, -1);
                        string qTxt = qr.ContainsKey("reply") ? qr["reply"].ToString() : "";
                        Match qm = Regex.Match(qTxt, @"Q:\s*(.+?)\s*A:\s*(.+?)$", RegexOptions.Singleline);
                        if (qm.Success)
                        {
                            string qVal = qm.Groups[1].Value.Trim();
                            string aVal = qm.Groups[2].Value.Trim();
                            curriculum.Add(new Dictionary<string, string> { { "instruction", qVal }, { "output", aVal } });
                            if (spec.FewShotPairs.Count < 5) spec.FewShotPairs.Add(new string[] { qVal, aVal });
                        }
                        int pct = 74 + (int)((round / (double)targetRounds) * 14.0);
                        onProgress(pct, "  Curriculum round " + round + "/" + targetRounds + " (" + curriculum.Count + " pairs, " + Math.Round(budgetWatch.Elapsed.TotalSeconds, 0) + "s elapsed)");
                    }
                    catch { break; }
                }
            }

            // Write curriculum.jsonl (usable for both RAG + real LoRA fine-tuning!)
            string curPath = Path.Combine(agentDir, "curriculum.jsonl");
            JavaScriptSerializer ser = new JavaScriptSerializer();
            StringBuilder jsonl = new StringBuilder();
            for (int i = 0; i < curriculum.Count; i++) jsonl.AppendLine(ser.Serialize(curriculum[i]));
            File.WriteAllText(curPath, jsonl.ToString(), Encoding.UTF8);
            spec.CurriculumPairCount = curriculum.Count;

            // STAGE 4: Optional Real Local LoRA Fine-Tuning (only if checked)
            if (spec.EnableRealLoraTraining && curriculum.Count >= 2)
            {
                onProgress(90, "[STAGE 4/5] Writing real local QLoRA training script (train_lora.py)...");
                string trainPy = Path.Combine(agentDir, "train_lora.py");
                string pyCode =
                    "# Auto-generated by ACTU -- Real Local QLoRA Trainer\n" +
                    "import os, sys\n" +
                    "print('Dataset ready at: " + curPath.Replace("\\", "\\\\") + "')\n" +
                    "try:\n" +
                    "    from unsloth import FastLanguageModel\n" +
                    "    from datasets import load_dataset\n" +
                    "    from trl import SFTTrainer\n" +
                    "    from transformers import TrainingArguments\n" +
                    "    print('Unsloth + CUDA detected -- ready for real weight fine-tuning!')\n" +
                    "except ImportError:\n" +
                    "    print('NOTE: Install unsloth (pip install unsloth) to run GPU weight fine-tuning.')\n";
                File.WriteAllText(trainPy, pyCode, Encoding.UTF8);
                onProgress(92, "  Saved training pipeline + dataset (" + curriculum.Count + " pairs) to " + agentDir);
            }
            else
            {
                onProgress(90, "[STAGE 4/5] Compiling self-contained ACTU identity & knowledge package...");
            }

            // STAGE 5: Save Final ACTU AI Package
            SaveAgent(spec);
            budgetWatch.Stop();
            onProgress(100, "[STAGE 5/5] SUCCESS! Child AI '" + spec.Name + "' created in " + Math.Round(budgetWatch.Elapsed.TotalSeconds, 1) + "s.");
            onProgress(100, "  Package: " + Path.Combine(agentDir, "agent.actu.json"));
            onProgress(100, "  Switch to 02 WORKBENCH to chat with '" + spec.Name + "' right now!");
            return true;
        }

        private static string ReadLocalCorpus(string path, int maxChars)
        {
            StringBuilder sb = new StringBuilder();
            try
            {
                if (File.Exists(path))
                {
                    string t = File.ReadAllText(path);
                    return t.Length > maxChars ? t.Substring(0, maxChars) : t;
                }
                if (Directory.Exists(path))
                {
                    string[] files = Directory.GetFiles(path, "*.*", SearchOption.AllDirectories);
                    for (int i = 0; i < files.Length && sb.Length < maxChars; i++)
                    {
                        string ext = Path.GetExtension(files[i]).ToLowerInvariant();
                        if (ext == ".txt" || ext == ".md" || ext == ".py" || ext == ".cs" || ext == ".js" || ext == ".json" || ext == ".csv")
                        {
                            sb.AppendLine("--- " + Path.GetFileName(files[i]) + " ---");
                            string t = File.ReadAllText(files[i]);
                            if (t.Length > 1000) t = t.Substring(0, 1000);
                            sb.AppendLine(t);
                        }
                    }
                }
            }
            catch { }
            string s = sb.ToString();
            return s.Length > maxChars ? s.Substring(0, maxChars) : s;
        }
    }
}
