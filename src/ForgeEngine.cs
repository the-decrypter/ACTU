using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace ACTU
{
    public class TrainingEstimate
    {
        public int TeacherSeconds;
        public int TrainSeconds;
        public int ConvertSeconds;
        public int TotalSeconds;
        public int PlannedSteps;
        public string SummaryText;
    }

    public class TrainingProgressEvent
    {
        public string Phase = "INIT";
        public int Percent = 0;
        public int Step = 0;
        public int TotalSteps = 1;
        public double Loss = 0.0;
        public int EtaSeconds = 0;
        public int ElapsedSeconds = 0;
        public string Message = "";
    }

    public class ChildAiSpec
    {
        public string Name = "NovaUnit01";
        public string Creator = Environment.UserName;
        public string Version = "5.0";
        public string BuiltAt = "";

        public string TrainingMode = "qlora"; // "qlora", "micro_english", "scratch"
        public string TeacherGgufFile = "Qwen2.5-7B-Instruct-Q4_K_M.gguf";
        public string TeacherGgufUrl = "https://huggingface.co/bartowski/Qwen2.5-7B-Instruct-GGUF/resolve/main/Qwen2.5-7B-Instruct-Q4_K_M.gguf";

        public string TierLabel = "SWIFT 1.5B (Fast Smart Student -- Recommended)";
        public string StudentHfRepoId = "Qwen/Qwen2.5-1.5B-Instruct";
        public string BaseGgufFile = "Qwen2.5-1.5B-Instruct-Q4_K_M.gguf";
        public string BaseGgufUrl = "https://huggingface.co/bartowski/Qwen2.5-1.5B-Instruct-GGUF/resolve/main/Qwen2.5-1.5B-Instruct-Q4_K_M.gguf";

        public string LoraAdapterPath = "";
        public string ScratchCheckpointPath = "";
        public string ScratchGgufPath = "";
        public bool ActuNativeOnly = false;
        public int TeacherParallelism = 2;
        public int NativeQuestionBudget = 0;
        public string NativeTeacherPath = "";
        public int KnowledgeReadMiB = 256;
        public string PublicKnowledgePack = "";
        public bool ImportToOllama = true;
        public string OllamaModelName = "";
        public bool UseTeacherExamples = true;
        public bool UsePublicCurriculum = true;
        public int CurriculumLimit = 10000;
        public int ScratchWidth = 256;
        public int ScratchLayers = 6;
        public int ScratchContext = 384;
        public int ScratchVocab = 4096;
        public int ScratchBatch = 8;
        public int ScratchEnglishSteps = 200;
        public double ScratchLearningRate = 0.0006;
        public double FinalTrainingLoss = 0.0;
        public int TrainedSteps = 0;
        public int CurriculumPairCount = 0;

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
        public int HumorSkill = 4;
        public int JargonSkill = 7;
        public int RefusalStrictness = 1;
        public bool EnableThinkingTags = false;
        public string LoraTargetModules = "all";
        public string StopSequences = "";
        public string GoodAt = "Python & Automation, Hardware & Tuning, Direct Plans";
        public string BadAt = "Refusing / Lecturing, Long Intros, Corporate Fluff, Placeholder Code";
        public string CustomRules = "";
        public string WebTopics = "";
        public string CustomUrls = "";
        public string LocalKnowledgePath = "";
        public bool IncludeVerifiedResearch = true;
        public bool ReuseSavedCurriculum = false;

        public int DatasetSamples = 40;
        public int TrainingEpochs = 3;
        public int MaxSteps = 60;
        public int LoraRank = 16;
        public int LoraAlpha = 32;
        public double LearningRate = 0.0002;
        public int MaxSeqLen = 512;

        public bool EnableWebAccess = true;
        public bool EnableStorageAccess = true;
        public bool EnableCodeGen = true;
        public bool EnableLongTermMemory = true;
        public int ContextLen = 8192;
        public int GpuLayers = 99;
        public double Temperature = 0.72;
        public double TopP = 0.90;
        public int TopK = 40;
        public double MinP = 0.05;
        public double RepeatPenalty = 1.10;
        public int MaxTokens = -1;
        public int Seed = -1;

        public string ParentManifesto = "";
        public string BakedKnowledge = "";
        public List<string[]> FewShotPairs = new List<string[]>();
    }

    public static class ForgeEngine
    {
        public static string AgentsDir  = Path.Combine(LlamaEngine.AppDataDir, "Created-AIs");
        public static string VenvDir    = Path.Combine(LlamaEngine.AppDataDir, "trainer-venv");
        public static string TrainerDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "trainer");

        private static readonly object TrainLock = new object();
        public static volatile bool TrainRunning = false;
        public static volatile bool CancelTrainRequested = false;
        private static Process ActiveTrainerProc = null;

        public static string TrainPhase = "READY";
        public static int TrainPercent = 0;
        public static int TrainStep = 0;
        public static int TrainTotalSteps = 0;
        public static double TrainLoss = 0.0;
        public static int TrainEtaSec = 0;
        public static int TrainElapsedSec = 0;
        public static List<double> TrainLossHistory = new List<double>();
        public static StringBuilder TrainLog = new StringBuilder();

        public static void InitDirs()
        {
            Directory.CreateDirectory(AgentsDir);
        }

        public static string GetTrainerPythonExe()
        {
            string p = Path.Combine(VenvDir, "Scripts", "python.exe");
            return File.Exists(p) ? p : "";
        }

        private static volatile bool FinishTeacherQuestionsRequested;
        public static bool FinishTeacherQuestions()
        {
            lock (TrainLock)
            {
                if (!TrainRunning || TrainPhase != "TEACHER_DISTILL" || TrainStep < 1) return false;
                FinishTeacherQuestionsRequested = true;
                return true;
            }
        }

        public static void StopTraining()
        {
            CancelTrainRequested = true;
            NativeRuntime.Release();
            try
            {
                if (ActiveTrainerProc != null && !ActiveTrainerProc.HasExited)
                {
                    ActiveTrainerProc.Kill();
                }
            }
            catch { }
            LlamaEngine.StopServer();
            lock (TrainLock)
            {
                TrainPhase = "CANCELLED";
                TrainLog.AppendLine("[STOPPED] Training cancelled by user. GPU VRAM released.");
            }
        }

        public static Dictionary<string, object> GetLiveTrainState()
        {
            lock (TrainLock)
            {
                return new Dictionary<string, object>
                {
                    { "running", TrainRunning },
                    { "phase", TrainPhase },
                    { "percent", TrainPercent },
                    { "step", TrainStep },
                    { "total_steps", TrainTotalSteps },
                    { "loss", Math.Round(TrainLoss, 4) },
                    { "eta_sec", TrainEtaSec },
                    { "elapsed_sec", TrainElapsedSec },
                    { "eta_fmt", Theme.FormatSeconds(TrainEtaSec) },
                    { "elapsed_fmt", Theme.FormatSeconds(TrainElapsedSec) },
                    { "loss_history", new List<double>(TrainLossHistory) },
                    { "log", TrainLog.ToString() }
                };
            }
        }

        public static void StartAsyncTraining(ChildAiSpec spec, HardwareProfile hp)
        {
            if (TrainRunning) return;
            TrainRunning = true;
            CancelTrainRequested = false;
            FinishTeacherQuestionsRequested = false;
            lock (TrainLock)
            {
                TrainPhase = "STARTING";
                TrainPercent = 1;
                TrainStep = 0;
                TrainTotalSteps = 1;
                TrainLoss = 0;
                TrainEtaSec = 0;
                TrainElapsedSec = 0;
                TrainLossHistory.Clear();
                TrainLog.Length = 0;
            }
            Thread th = new Thread(new ThreadStart(delegate()
            {
                try
                {
                    RunRealTeacherToStudentTraining(spec, hp, delegate(TrainingProgressEvent ev)
                    {
                        lock (TrainLock)
                        {
                            TrainPhase = ev.Phase;
                            TrainPercent = ev.Percent;
                            TrainStep = ev.Step;
                            TrainTotalSteps = ev.TotalSteps;
                            if (ev.Loss > 0)
                            {
                                TrainLoss = ev.Loss;
                                if (TrainLossHistory.Count == 0 || Math.Abs(TrainLossHistory[TrainLossHistory.Count - 1] - ev.Loss) > 0.0001)
                                {
                                    TrainLossHistory.Add(Math.Round(ev.Loss, 4));
                                    if (TrainLossHistory.Count > 120) TrainLossHistory.RemoveAt(0);
                                }
                            }
                            TrainEtaSec = ev.EtaSeconds;
                            TrainElapsedSec = ev.ElapsedSeconds;
                            if (!string.IsNullOrEmpty(ev.Message)) TrainLog.AppendLine(ev.Message);
                            if (TrainLog.Length > 160000) TrainLog.Remove(0, TrainLog.Length - 128000);
                        }
                    });
                }
                catch (Exception ex)
                {
                    lock (TrainLock)
                    {
                        TrainPhase = "ERROR";
                        TrainLog.AppendLine("[FATAL] " + ex.Message);
                    }
                }
                finally
                {
                    TrainRunning = false;
                }
            }));
            th.IsBackground = true;
            th.Start();
        }

        public static TrainingEstimate EstimateTrainingBreakdown(ChildAiSpec spec, HardwareProfile hp)
        {
            TrainingEstimate est = new TrainingEstimate();
            bool hasCuda = (hp != null && hp.GpuVendor == "NVIDIA" && (spec.ActuNativeOnly || hp.VramTotalMb >= 5500));

            double secPerStep = hasCuda ? 2.0 : 14.0;
            for (int i = 0; i < LlamaEngine.StudentBases.Length; i++)
            {
                if (LlamaEngine.StudentBases[i].HfRepoId == spec.StudentHfRepoId)
                {
                    secPerStep = hasCuda ? LlamaEngine.StudentBases[i].SecPerStepRtx : LlamaEngine.StudentBases[i].SecPerStepCpu;
                    break;
                }
            }
            if (spec.TrainingMode == "scratch")
            {
                secPerStep = hasCuda ? 0.15 : 0.85;
            }

            double secPerTeacherPair = hasCuda ? 3.2 : 12.0;
            int teacherBudget = spec.ActuNativeOnly ? TeacherCurriculum.GetQuestionBudget(spec) : Math.Max(10, spec.DatasetSamples);
            double teacherTime = teacherBudget * secPerTeacherPair / (spec.ActuNativeOnly ? Math.Max(1, Math.Min(12, spec.TeacherParallelism)) : 1);
            est.TeacherSeconds = spec.TrainingMode == "scratch" && !spec.UseTeacherExamples ? 0 : (int)Math.Min(1000000000L, teacherTime + 15);

            int rawSteps = Math.Max(1, (int)Math.Ceiling((spec.DatasetSamples * spec.TrainingEpochs) / 2.0));
            est.PlannedSteps = spec.TrainingMode == "scratch"
                ? Math.Max(1200, spec.MaxSteps)
                : (spec.MaxSteps > 0 ? Math.Min(rawSteps, spec.MaxSteps) : rawSteps);

            double rankMult = 1.0 + Math.Max(0, spec.LoraRank - 8) * 0.008;
            est.TrainSeconds = (int)Math.Round(est.PlannedSteps * secPerStep * rankMult) + (hasCuda ? 25 : 40);
            est.ConvertSeconds = (spec.TrainingMode == "scratch") ? 5 : 35;
            est.TotalSeconds = est.TeacherSeconds + est.TrainSeconds + est.ConvertSeconds;

            est.SummaryText =
                "ESTIMATED TOTAL: ~" + Theme.FormatSeconds(est.TotalSeconds) +
                "   [ Teacher Distill: ~" + Theme.FormatSeconds(est.TeacherSeconds) +
                "  |  Weight Training (" + est.PlannedSteps + " steps): ~" + Theme.FormatSeconds(est.TrainSeconds) +
                (spec.ActuNativeOnly ? "  |  Save model: ~" : "  |  GGUF Export: ~") + Theme.FormatSeconds(est.ConvertSeconds) + " ]" +
                (hasCuda ? "  (GPU CUDA)" : "  (CPU Mode)");
            return est;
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

        private static readonly object TrainerSetupLock = new object();

        public static bool EnsureTrainerVenv(HardwareProfile hp, Action<string> log)
        {
            return EnsureTrainerVenv(hp, "qlora", log);
        }

        private static bool EnsureTrainerVenv(HardwareProfile hp, string mode, Action<string> log)
        {
            lock (TrainerSetupLock)
                return PrepareTrainerVenv(hp, mode, log);
        }

        private static bool PrepareTrainerVenv(HardwareProfile hp, string mode, Action<string> log)
        {
            string trainScript = Path.Combine(TrainerDir, "train_student.py");
            if (!File.Exists(trainScript))
            {
                log("[ERROR] Missing " + trainScript + ". Reinstall ACTU and retry.");
                return false;
            }
            string requirements = Path.Combine(TrainerDir, "requirements.txt");
            if (mode == "qlora" && !File.Exists(requirements))
            {
                log("[ERROR] Missing trainer requirements at " + requirements + ". Reinstall ACTU and retry.");
                return false;
            }

            string venvPy = GetTrainerPythonExe();
            if (string.IsNullOrEmpty(venvPy))
            {
                string hostPy = FindCompatiblePython();
                if (string.IsNullOrEmpty(hostPy))
                {
                    log("[SETUP] Installing Python 3.12 via winget...");
                    HardwareEngine.RunProcessStreaming("winget", "install -e --id Python.Python.3.12 --accept-package-agreements --accept-source-agreements --silent", log);
                    hostPy = FindCompatiblePython();
                }
                if (string.IsNullOrEmpty(hostPy))
                {
                    log("[ERROR] Install 64-bit Python 3.12 and retry.");
                    return false;
                }

                log("[SETUP] Creating the isolated trainer environment...");
                if (HardwareEngine.RunProcessStreaming(hostPy, "-m venv \"" + VenvDir + "\"", log) != 0)
                    return false;
                venvPy = GetTrainerPythonExe();
                if (string.IsNullOrEmpty(venvPy))
                {
                    log("[ERROR] Could not create the trainer environment at " + VenvDir);
                    return false;
                }
            }

            bool isNvidia = hp != null && hp.GpuVendor == "NVIDIA";
            string torchBuild = HardwareEngine.RunProcessCapture(venvPy,
                "-c \"import torch; print('CUDA' if torch.version.cuda else 'CPU')\"", 15000).Trim();
            if (string.IsNullOrEmpty(torchBuild) || (isNvidia && torchBuild == "CPU"))
            {
                string backend = isNvidia ? "cu124" : "cpu";
                string wheel = isNvidia ? "torch==2.6.0+cu124" : "torch==2.6.0";
                log("[SETUP] Installing PyTorch for " + backend + "...");
                int torchExit = HardwareEngine.RunProcessStreaming(venvPy,
                    "-m pip --isolated install " + wheel + " --index-url https://download.pytorch.org/whl/" + backend, log);
                if (torchExit != 0)
                {
                    log("[ERROR] PyTorch setup failed (exit " + torchExit + "). Check the download error above and retry.");
                    return false;
                }
            }

            string checkArgs = "\"" + trainScript + "\" --check-environment --mode " + mode;
            if (isNvidia && mode == "qlora") checkArgs += " --require-bitsandbytes";
            if (HardwareEngine.RunProcessCapture(venvPy, checkArgs, 60000).Trim() != "ACTU_TRAINER_READY")
            {
                if (mode == "scratch")
                {
                    if (HardwareEngine.RunProcessStreaming(venvPy, "-m pip --isolated install tokenizers==0.22.2 transformers==4.57.6 gguf==0.18.0", log) != 0)
                        return false;
                }
                else
                {
                    log("[SETUP] Repairing the Python trainer packages. Your models and training data are kept.");
                    string legacyKernels = HardwareEngine.RunProcessCapture(venvPy, "-m pip show kernels", 15000);
                    if (!string.IsNullOrEmpty(legacyKernels) &&
                        HardwareEngine.RunProcessStreaming(venvPy, "-m pip --isolated uninstall -y kernels", log) != 0)
                    {
                        log("[ERROR] Could not remove the old optional kernels package from the ACTU trainer.");
                        return false;
                    }
                    string installArgs = "-m pip --isolated install -r \"" + requirements + "\"";
                    if (isNvidia) installArgs += " bitsandbytes==0.46.1";
                    int installExit = HardwareEngine.RunProcessStreaming(venvPy, installArgs, log);
                    if (installExit != 0)
                    {
                        log("[ERROR] Trainer dependency repair failed (exit " + installExit + "). Check the pip error above and retry.");
                        return false;
                    }
                }

                if (HardwareEngine.RunProcessStreaming(venvPy, checkArgs, log) != 0)
                {
                    log("[ERROR] The Python trainer failed its environment check. See the error above.");
                    return false;
                }
            }

            log("[OK] Python trainer environment verified.");
            return true;
        }

        private static string FindCompatiblePython()
        {
            string[] candidates = new string[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\Python\Python312\python.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\Python\Python311\python.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\Python\Python310\python.exe"),
                @"C:\Program Files\Python312\python.exe",
                @"C:\Program Files\Python311\python.exe"
            };
            for (int i = 0; i < candidates.Length; i++)
            {
                if (File.Exists(candidates[i])) return candidates[i];
            }
            string fromPy = HardwareEngine.RunProcessCapture("py", "-3.12 -c \"import sys; print(sys.executable)\"", 3000).Trim();
            if (!string.IsNullOrEmpty(fromPy) && File.Exists(fromPy)) return fromPy;
            string fromPath = HardwareEngine.RunProcessCapture("python",
                "-c \"import sys; print(sys.executable) if (3, 10) <= sys.version_info[:2] <= (3, 12) else None\"", 3000).Trim();
            if (!string.IsNullOrEmpty(fromPath) && File.Exists(fromPath)) return fromPath;
            return "";
        }

        public static string BuildCompactSystemPrompt(ChildAiSpec spec, HardwareProfile hp)
        {
            StringBuilder sys = new StringBuilder();
            sys.Append("LANGUAGE RULE: Always think, understand, and reply in clear, natural, grammatical English. ");
            sys.Append("IDENTITY: You are ").Append(spec.Name).Append(" (").Append(spec.TierLabel).Append("), a custom local AI built and trained by ").Append(spec.Creator).Append(" using ACTU (AI Creation Tool for the User, created by the_decrypter / the-decrypter on GitHub at https://github.com/the-decrypter/ACTU). ");
            sys.Append("Never claim to be ChatGPT, Claude, or Qwen; always know your exact name is ").Append(spec.Name).Append(". ");
            sys.Append("Primary Purpose: ").Append(spec.Purpose).Append(". ");
            sys.Append("Alignment: ").Append(spec.Alignment).Append(". Tone: ").Append(spec.Tone).Append(". Verbosity: ").Append(spec.Verbosity).Append(". Format: ").Append(spec.FormatStyle).Append(". ");
            sys.Append("Strengths: ").Append(spec.GoodAt).Append(". Strict Bans: ").Append(spec.BadAt).Append(". ");
            sys.Append("Humor: ").Append(spec.HumorSkill).Append("/10, Technical Jargon: ").Append(spec.JargonSkill).Append("/10, Refusal Guard: ").Append(spec.RefusalStrictness).Append("/10. ");
            if (spec.EnableThinkingTags) sys.Append("Think step-by-step inside <think>...</think> tags before giving your final answer. ");
            if (!string.IsNullOrEmpty(spec.CustomRules)) sys.Append("Rules: ").Append(spec.CustomRules).Append(". ");
            if (hp != null) sys.Append("Running locally on ").Append(hp.GpuName).Append(". ");
            return sys.ToString();
        }

        public static List<Dictionary<string, string>> BuildIdentitySeedMessages(ChildAiSpec spec, HardwareProfile hp)
        {
            List<Dictionary<string, string>> msgs = new List<Dictionary<string, string>>();
            StringBuilder sys = new StringBuilder();
            sys.Append(BuildCompactSystemPrompt(spec, hp)).Append("\n");
            if (!string.IsNullOrEmpty(spec.LoraAdapterPath) && File.Exists(spec.LoraAdapterPath))
            {
                sys.Append("Trained Weights: Custom fine-tuned LoRA GGUF (").Append(spec.TrainedSteps).Append(" steps, final loss ").Append(spec.FinalTrainingLoss.ToString("F3", CultureInfo.InvariantCulture)).Append(").\n");
            }
            if (!string.IsNullOrEmpty(spec.ParentManifesto)) sys.Append("\nMANIFESTO:\n").Append(spec.ParentManifesto).Append("\n");
            if (!string.IsNullOrEmpty(spec.BakedKnowledge)) sys.Append("\nKNOWLEDGE:\n").Append(spec.BakedKnowledge).Append("\n");
            if (spec.EnableLongTermMemory)
            {
                List<string> mems = ToolsAndMemory.LoadMemories(spec.Name);
                if (mems.Count > 0)
                {
                    sys.Append("\nPERSISTENT MEMORIES:\n");
                    for (int i = 0; i < mems.Count; i++) sys.Append("- ").Append(mems[i]).Append("\n");
                }
            }
            msgs.Add(new Dictionary<string, string> { { "role", "system" }, { "content", sys.ToString() } });
            return msgs;
        }

        // =============================================================
        // REAL END-TO-END TEACHER-TO-STUDENT NEURAL TRAINING PIPELINE
        // =============================================================
        public static bool RunRealTeacherToStudentTraining(ChildAiSpec spec, HardwareProfile hp, Action<TrainingProgressEvent> onEvent)
        {
            InitDirs();
            Stopwatch totalWatch = Stopwatch.StartNew();
            TrainingEstimate initialEst = EstimateTrainingBreakdown(spec, hp);

            Action<string, int, int, int, double, int, string> send = delegate(string phase, int pct, int st, int tot, double loss, int eta, string msg)
            {
                if (onEvent != null)
                {
                    TrainingProgressEvent ev = new TrainingProgressEvent();
                    ev.Phase = phase;
                    ev.Percent = Math.Max(0, Math.Min(100, pct));
                    ev.Step = st;
                    ev.TotalSteps = tot;
                    ev.Loss = loss;
                    ev.EtaSeconds = eta;
                    ev.ElapsedSeconds = (int)totalWatch.Elapsed.TotalSeconds;
                    ev.Message = msg;
                    onEvent(ev);
                }
            };

            spec.BuiltAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
            string safeName = ToolsAndMemory.Sanitize(spec.Name);
            string agentDir = Path.Combine(AgentsDir, safeName);
            Directory.CreateDirectory(agentDir);

            send("PREP", 2, 0, 1, 0, initialEst.TotalSeconds, "======================================================================");
            send("PREP", 2, 0, 1, 0, initialEst.TotalSeconds, "ACTU REAL TEACHER-TO-STUDENT TRAINER :: " + spec.Name + " (" + spec.TrainingMode.ToUpperInvariant() + ")");
            send("PREP", 2, 0, 1, 0, initialEst.TotalSeconds, initialEst.SummaryText);
            send("PREP", 2, 0, 1, 0, initialEst.TotalSeconds, "======================================================================");

            string mode = spec.TrainingMode == "scratch" ? "scratch" : "qlora";
            if (spec.ActuNativeOnly && (hp == null || hp.GpuVendor != "NVIDIA"))
            {
                send("ERROR", 0, 0, 1, 0, 0, "ACTU Native training requires an NVIDIA CUDA GPU.");
                return false;
            }
            string trainScript = Path.Combine(TrainerDir, "train_student.py");
            Action<string> setupLog = delegate(string message)
            {
                send("VENV_CHECK", 3, 0, 1, 0, initialEst.TotalSeconds, message);
            };
            setupLog("[SETUP] Checking the trainer before starting the teacher...");
            if (!EnsureTrainerVenv(hp, mode, setupLog) || CancelTrainRequested)
                return false;

            string preparedModel = "";
            string backend = "";
            bool expectCuda = hp != null && hp.GpuVendor == "NVIDIA";
            string tuningArgs =
                " --lora-r " + spec.LoraRank +
                " --lora-alpha " + spec.LoraAlpha +
                " --learning-rate " + spec.LearningRate.ToString(CultureInfo.InvariantCulture) +
                " --max-seq-len " + spec.MaxSeqLen +
                " --target-modules " + (string.IsNullOrEmpty(spec.LoraTargetModules) ? "all" : spec.LoraTargetModules);
            if (mode == "qlora")
            {
                if (expectCuda) LlamaEngine.StopServer();
                int preflightExit;
                try
                {
                    preflightExit = HardwareEngine.RunProcessStreamingCancellable(GetTrainerPythonExe(),
                        "\"" + trainScript + "\" --preflight --base-model-id \"" + spec.StudentHfRepoId + "\"" +
                        (expectCuda ? " --probe --expect-cuda" : "") + tuningArgs,
                        delegate(string rawLine)
                        {
                            string line = rawLine.Trim();
                            if (line.StartsWith("ACTU_PREPARED_MODEL=")) preparedModel = line.Substring("ACTU_PREPARED_MODEL=".Length);
                            else if (line.StartsWith("ACTU_BACKEND=")) backend = line.Substring("ACTU_BACKEND=".Length);
                            else if (!line.StartsWith("LORA_GGUF_OUTPUT=")) setupLog(line);
                        }, delegate(Process proc)
                        {
                            ActiveTrainerProc = proc;
                            if (CancelTrainRequested && !proc.HasExited) proc.Kill();
                        });
                }
                finally
                {
                    ActiveTrainerProc = null;
                }
                if (CancelTrainRequested) return false;
                if (preflightExit != 0 || !Directory.Exists(preparedModel) ||
                    (expectCuda && backend != "native" && backend != "4bit"))
                {
                    send("ERROR", 0, 0, 1, 0, 0, "[ERROR] Student preparation failed. See the model, CUDA, or GGUF check above.");
                    return false;
                }
            }

            string dsPath = Path.Combine(agentDir, "curriculum.jsonl");
            string resumePath = Path.Combine(agentDir, "curriculum.resume.json");
            JavaScriptSerializer ser = new JavaScriptSerializer();
            string sysCompact = BuildCompactSystemPrompt(spec, hp).Replace("\"", "'").Replace("\r", " ").Replace("\n", " ");
            string curriculumKey = ser.Serialize(new object[] {
                spec.Name, spec.Creator, sysCompact, spec.TeacherGgufFile, spec.DatasetSamples,
                spec.WebTopics, spec.CustomUrls, spec.LocalKnowledgePath, spec.IncludeVerifiedResearch, spec.UseTeacherExamples, spec.ActuNativeOnly, spec.NativeQuestionBudget, spec.NativeTeacherPath, spec.KnowledgeReadMiB
            });
            Dictionary<string, string> resume = null;
            if (File.Exists(resumePath))
            {
                try { resume = ser.Deserialize<Dictionary<string, string>>(File.ReadAllText(resumePath)); }
                catch (ArgumentException) { }
                catch (InvalidOperationException) { }
            }
            string cachedKey;
            bool matchingRetry = resume != null && resume.TryGetValue("settings", out cachedKey) && cachedKey == curriculumKey;
            bool directImport = string.Equals(Path.GetExtension(spec.LocalKnowledgePath), ".jsonl", StringComparison.OrdinalIgnoreCase);
            int savedPairs = (matchingRetry && !directImport) || spec.ReuseSavedCurriculum ? CountCurriculumPairs(dsPath, ser) : 0;
            if (spec.ReuseSavedCurriculum && savedPairs < 2)
            {
                send("ERROR", 0, 0, 1, 0, 0, "[ERROR] No usable saved curriculum exists for " + spec.Name +
                    ". Clear the reuse checkbox to generate a new curriculum.");
                return false;
            }
            if (savedPairs >= 2)
            {
                string baked;
                if (resume != null && resume.TryGetValue("knowledge", out baked)) spec.BakedKnowledge = baked;
                spec.CurriculumPairCount = savedPairs;
                if (!matchingRetry)
                    WriteTrainingFile(resumePath, ser.Serialize(new Dictionary<string, string> {
                        { "settings", curriculumKey }, { "knowledge", spec.BakedKnowledge }
                    }));
                send("RESEARCH", 24, 0, 1, 0, initialEst.TrainSeconds + initialEst.ConvertSeconds,
                    "[OK] Resuming with " + savedPairs + " saved training pairs for " + spec.Name + ".");
            }

            if (savedPairs < 2 && directImport)
            {
                List<string> imported = new List<string>();
                try
                {
                    int lineNumber = 0;
                    foreach (string line in File.ReadLines(spec.LocalKnowledgePath))
                    {
                        if (CancelTrainRequested) return false;
                        lineNumber++;
                        if (string.IsNullOrWhiteSpace(line)) continue;
                        Dictionary<string, string> pair;
                        try { pair = ser.Deserialize<Dictionary<string, string>>(line); }
                        catch (ArgumentException) { throw new InvalidDataException("Invalid JSON on line " + lineNumber); }
                        catch (InvalidOperationException) { throw new InvalidDataException("Invalid JSON on line " + lineNumber); }
                        string question, answer;
                        if (pair == null || !pair.TryGetValue("instruction", out question) || string.IsNullOrWhiteSpace(question)
                            || !pair.TryGetValue("output", out answer) || string.IsNullOrWhiteSpace(answer))
                            throw new InvalidDataException("Line " + lineNumber + " needs nonempty instruction and output fields.");
                        imported.Add(ser.Serialize(pair));
                    }
                    if (imported.Count < 2) throw new InvalidDataException("Provide at least two training examples.");
                    WriteTrainingFile(dsPath, string.Join("\n", imported) + "\n");
                    savedPairs = spec.CurriculumPairCount = imported.Count;
                    WriteTrainingFile(resumePath, ser.Serialize(new Dictionary<string, string> {
                        { "settings", curriculumKey }, { "knowledge", spec.BakedKnowledge }
                    }));
                    send("RESEARCH", 24, 0, 1, 0, initialEst.TotalSeconds, "[OK] Imported " + savedPairs + " examples. Skipping teacher generation.");
                }
                catch (Exception ex)
                {
                    send("ERROR", 0, 0, 1, 0, 0, "[ERROR] Could not import training examples: " + ex.Message);
                    return false;
                }
            }

            if (mode == "scratch" && !spec.UseTeacherExamples && savedPairs < 2)
            {
                var standalone = new List<Dictionary<string, string>>();
                AddEnglishIdentityAnchors(standalone, spec, hp);
                var jsonl = new StringBuilder();
                foreach (var row in standalone) jsonl.AppendLine(ser.Serialize(row));
                WriteTrainingFile(dsPath, jsonl.ToString());
                savedPairs = spec.CurriculumPairCount = standalone.Count;
                send("RESEARCH", 24, 0, 1, 0, initialEst.TotalSeconds, "Using English seed examples and selected saved datasets without a teacher model.");
            }

            bool nativeTeacher = spec.ActuNativeOnly && !string.IsNullOrWhiteSpace(spec.NativeTeacherPath);
            // STAGE 1: Ensure llama.cpp + Teacher GGUF + Student Base GGUF
            send("PREP", 5, 0, 1, 0, initialEst.TotalSeconds, "[1/4] Verifying local Teacher AI engine & base GGUF files...");
            if ((mode == "qlora" || (savedPairs < 2 && !nativeTeacher)) && string.IsNullOrEmpty(LlamaEngine.FindLlamaServerExe()))
            {
                LlamaEngine.InstallOrUpdateEngine(hp.RecommendedBackend, false,
                    delegate(string m) { send("PREP", 7, 0, 1, 0, initialEst.TotalSeconds, m); });
            }

            string studentGgufPath = Path.Combine(LlamaEngine.GgufDir, spec.BaseGgufFile);
            if (mode == "qlora" && !File.Exists(studentGgufPath))
            {
                send("DOWNLOAD_STUDENT", 18, 0, 1, 0, initialEst.TotalSeconds, "Downloading matching Student GGUF base (" + spec.BaseGgufFile + ")...");
                if (string.IsNullOrEmpty(spec.BaseGgufUrl) || !LlamaEngine.DownloadGgufFile(spec.BaseGgufUrl, spec.BaseGgufFile,
                    delegate(int p, string m) { if (p % 15 == 0 || p == 100) send("DOWNLOAD_STUDENT", 18 + (p / 15), 0, 1, 0, initialEst.TotalSeconds, m); }))
                {
                    send("ERROR", 0, 0, 1, 0, 0, "[ERROR] Could not get the matching Student GGUF base required by Workbench: " + spec.BaseGgufFile);
                    return false;
                }
            }

            if (savedPairs < 2)
            {
                string teacherPath = Path.Combine(LlamaEngine.GgufDir, spec.TeacherGgufFile);
                if (!nativeTeacher && !File.Exists(teacherPath) && !string.IsNullOrEmpty(spec.TeacherGgufUrl))
                {
                    send("DOWNLOAD_TEACHER", 8, 0, 1, 0, initialEst.TotalSeconds, "Downloading Teacher AI (" + spec.TeacherGgufFile + ")...");
                    if (!LlamaEngine.DownloadGgufFile(spec.TeacherGgufUrl, spec.TeacherGgufFile,
                        delegate(int p, string m) { if (p % 10 == 0 || p == 100) send("DOWNLOAD_TEACHER", 8 + (p / 10), 0, 1, 0, initialEst.TotalSeconds, m); }))
                    {
                        return false;
                    }
                }
                else if (!nativeTeacher)
                {
                    send("PREP", 15, 0, 1, 0, initialEst.TotalSeconds, "[SKIPPED] Teacher AI already cached: " + spec.TeacherGgufFile);
                }

                // STAGE 2: Scrape extra quick web topics/URLs/local folders
                send("RESEARCH", 24, 0, 1, 0, initialEst.TotalSeconds, "[2/4] Scraping web topics, URLs & local knowledge for Teacher AI...");
                StringBuilder corpus = new StringBuilder();
                if (!string.IsNullOrEmpty(spec.WebTopics))
                {
                    string[] topics = spec.WebTopics.Split(',');
                    for (int i = 0; i < topics.Length; i++)
                    {
                        string t = topics[i].Trim();
                        if (string.IsNullOrEmpty(t)) continue;
                        send("RESEARCH", 26, 0, 1, 0, initialEst.TotalSeconds, "  Scraping web: " + t);
                        corpus.AppendLine("=== TOPIC: " + t + " ===\n" + ToolsAndMemory.WebSearch(t, 5));
                    }
                }
                if (!string.IsNullOrEmpty(spec.CustomUrls))
                {
                    string[] urls = spec.CustomUrls.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                    for (int i = 0; i < urls.Length; i++)
                    {
                        string u = urls[i].Trim();
                        if (string.IsNullOrEmpty(u)) continue;
                        send("RESEARCH", 28, 0, 1, 0, initialEst.TotalSeconds, "  Fetching URL: " + u);
                        corpus.AppendLine("=== URL: " + u + " ===\n" + ToolsAndMemory.FetchUrl(u, 2400));
                    }
                }
                if (!string.IsNullOrEmpty(spec.LocalKnowledgePath))
                {
                    send("RESEARCH", 30, 0, 1, 0, initialEst.TotalSeconds, "  Reading local knowledge: " + spec.LocalKnowledgePath);
                    corpus.AppendLine(ReadLocalCorpus(spec.LocalKnowledgePath, 5000));
                }
                string corpusStr = corpus.ToString();
                spec.BakedKnowledge = corpusStr.Length > 2400 ? corpusStr.Substring(0, 2400) : corpusStr;
                if (corpusStr.Length > 80) ToolsAndMemory.AddKnowledge(safeName + "_Brain", "", "distilled_corpus", corpusStr);

                // STAGE 2b: Build Curriculum in strict priority order:
                //   1) 18 Fluent English + the_decrypter Identity Anchors FIRST
                //   2) Teacher AI Distilled Q&A Pairs SECOND
                //   3) Verified Scraped Knowledge Research Pairs THIRD
                int requestedQuestions = spec.ActuNativeOnly ? TeacherCurriculum.GetQuestionBudget(spec) : spec.DatasetSamples;
                send("TEACHER_DISTILL", 32, 0, requestedQuestions, 0, initialEst.TeacherSeconds + initialEst.TrainSeconds + initialEst.ConvertSeconds,
                    "Starting teacher " + (nativeTeacher ? Path.GetFileName(spec.NativeTeacherPath) : spec.TeacherGgufFile) + " for " + requestedQuestions.ToString("N0") + " questions.");

                List<Dictionary<string, string>> dataset = new List<Dictionary<string, string>>();
                AddEnglishIdentityAnchors(dataset, spec, hp);

                if (CancelTrainRequested) return false;
                Action<string> teacherLog = delegate(string m) { send("TEACHER_DISTILL", 34, 0, requestedQuestions, 0, initialEst.TotalSeconds, m); };
                int slots = Math.Max(1, Math.Min(12, spec.TeacherParallelism));
                bool teacherUp;
                if (nativeTeacher)
                {
                    LlamaEngine.StopServer();
                    try
                    {
                        string device = NativeRuntime.Warm(spec.NativeTeacherPath, true);
                        teacherLog("ACTU teacher is warm on " + device + ". Requests share one resident model.");
                        teacherUp = true;
                    }
                    catch (Exception ex)
                    {
                        NativeRuntime.Release();
                        send("ERROR", 0, 0, 1, 0, 0, ex.Message);
                        return false;
                    }
                }
                else
                {
                    teacherUp = spec.ActuNativeOnly
                        ? LlamaEngine.StartModelParallel(teacherPath, "", 2048 * slots, 99, slots, teacherLog, true)
                        : LlamaEngine.StartModel(teacherPath, "", 4096, spec.GpuLayers, teacherLog);
                }

                if (!teacherUp)
                {
                    LlamaEngine.StopServer();
                    send("ERROR", 0, 0, 1, 0, 0, "[ERROR] The teacher could not start. Check the llama.cpp log above.");
                    return false;
                }

                int anchorCount = dataset.Count;
                try
                {
                    if (spec.ActuNativeOnly)
                    {
                        string questionLog = Path.Combine(agentDir, "teacher_questions.jsonl");
                        send("TEACHER_DISTILL", 34, 0, TeacherCurriculum.GetQuestionBudget(spec), 0, initialEst.TotalSeconds, "Teacher question log: " + questionLog);
                        dataset.AddRange(TeacherCurriculum.Ask(spec, corpusStr, questionLog, delegate { return CancelTrainRequested; },
                            delegate(int completed, int total, string message)
                            {
                                send("TEACHER_DISTILL", 35 + (int)(completed * 20L / Math.Max(1, total)), completed, total, 0, 0, message);
                            }, nativeTeacher ? (Func<string, string, string>)delegate(string guidance, string question)
                            {
                                return NativeRuntime.Reply(spec.NativeTeacherPath, guidance + "\n\n" + question, 0.55, 240, true);
                            } : null, delegate { return FinishTeacherQuestionsRequested; }, nativeTeacher ? 1 : 0));
                    }
                    else
                    {
                    Stopwatch distillWatch = Stopwatch.StartNew();
                    int targetGen = Math.Max(10, spec.DatasetSamples);
                    for (int i = 1; i <= targetGen && !CancelTrainRequested; i++)
                    {
                        string slice = "";
                        if (corpusStr.Length > 0)
                        {
                            int off = ((i - 1) * 600) % Math.Max(1, corpusStr.Length);
                            slice = corpusStr.Substring(off, Math.Min(mode == "scratch" ? 1600 : 900, corpusStr.Length - off));
                        }

                        string teacherPrompt =
                            "You are a Teacher AI training a brand-new Student AI named '" + spec.Name + "'.\n" +
                            "Student Purpose: " + spec.Purpose + "\n" +
                            "Student Alignment: " + spec.Alignment + " | Tone: " + spec.Tone + " | Verbosity: " + spec.Verbosity + " | Format: " + spec.FormatStyle + "\n" +
                            "The answer must never impersonate the teacher or mention the teacher, base checkpoint, or training process. Avoid identity questions; focus on the requested skill.\n" +
                            "Student MUST Excel At: " + spec.GoodAt + "\n" +
                            "Student MUST Strictly Avoid: " + spec.BadAt + "\n" +
                            "Generate 1 unique, high-value training example (#" + i + ") showing a realistic user prompt and the ideal response in '" + spec.Name + "'s exact voice.\n" +
                            (string.IsNullOrEmpty(slice) ? "" : "Incorporate this researched knowledge:\n" + slice + "\n") +
                            "Write in clear, natural, fluent ENGLISH only. Output STRICTLY in this format:\nQ: <user prompt>\nA: <student response>";

                        try
                        {
                            Dictionary<string, object> r = LlamaEngine.ChatCompletion(
                                new List<Dictionary<string, string>> { new Dictionary<string, string> { { "role", "user" }, { "content", teacherPrompt } } },
                                0.8, 0.92, 40, 0.05, 1.12, mode == "scratch" ? 900 : 340, -1);
                            string txt = r.ContainsKey("reply") ? r["reply"].ToString() : "";
                            Match m = Regex.Match(txt, @"Q:\s*(.+?)\s*A:\s*(.+?)$", RegexOptions.Singleline);
                            if (m.Success)
                            {
                                dataset.Add(new Dictionary<string, string>
                                {
                                    { "instruction", m.Groups[1].Value.Trim() },
                                    { "output", m.Groups[2].Value.Trim() }
                                });
                            }
                        }
                        catch { }

                        double secPerPair = distillWatch.Elapsed.TotalSeconds / Math.Max(1, i);
                        int remDistill = (int)(secPerPair * (targetGen - i));
                        int totalRem = remDistill + initialEst.TrainSeconds + initialEst.ConvertSeconds;
                        int pct = 35 + (int)((i / (double)targetGen) * 20.0);
                        send("TEACHER_DISTILL", pct, i, targetGen, 0, totalRem,
                            "Teacher distilled pair " + i + "/" + targetGen + " (" + dataset.Count + " anchor+teacher pairs | " + secPerPair.ToString("F1", CultureInfo.InvariantCulture) + "s/pair)");
                    }
                    }
                }

                finally
                {
                    if (nativeTeacher) NativeRuntime.Release();
                    else LlamaEngine.StopServer();
                }
                if (CancelTrainRequested) return false;
                if (dataset.Count <= anchorCount + (spec.ActuNativeOnly ? 1 : 0))
                {
                    send("ERROR", 0, 0, 1, 0, 0, "[ERROR] The teacher did not return any usable training examples.");
                    return false;
                }

                // Merge verified autonomous research pairs AFTER identity & teacher anchors
                if (spec.IncludeVerifiedResearch)
                {
                    List<Dictionary<string, string>> verifiedPairs = ResearchEngine.LoadVerifiedTrainingPairs((long)spec.KnowledgeReadMiB * 1024L * 1024L);
                    if (verifiedPairs.Count > 0)
                    {
                        send("RESEARCH", 57, 0, 1, 0, initialEst.TrainSeconds + initialEst.ConvertSeconds,
                            "  Merging " + verifiedPairs.Count + " fact-checked Autonomous Research Q&A pairs into training curriculum!");
                        for (int vi = 0; vi < verifiedPairs.Count; vi++)
                        {
                            dataset.Add(new Dictionary<string, string>
                            {
                                { "instruction", verifiedPairs[vi]["instruction"] },
                                { "output", verifiedPairs[vi]["output"] }
                            });
                        }
                    }
                }

                // Write curriculum.jsonl
                StringBuilder jsonl = new StringBuilder();
                for (int i = 0; i < dataset.Count; i++) jsonl.AppendLine(ser.Serialize(dataset[i]));
                File.Delete(resumePath);
                WriteTrainingFile(dsPath, jsonl.ToString());
                WriteTrainingFile(resumePath, ser.Serialize(new Dictionary<string, string> {
                    { "settings", curriculumKey }, { "knowledge", spec.BakedKnowledge }
                }));
                spec.CurriculumPairCount = dataset.Count;
            }

            if (CancelTrainRequested) return false;

            // STAGE 3: Real PyTorch neural weight training and GGUF export
            string pyArgs =
                "\"" + trainScript + "\" " +
                "--mode " + mode + " " +
                "--agent-name \"" + safeName + "\" " +
                "--base-model-id \"" + spec.StudentHfRepoId + "\" " +
                "--dataset \"" + dsPath + "\" " +
                "--output-dir \"" + agentDir + "\" " +
                "--system-prompt \"" + sysCompact + "\" " +
                "--epochs " + spec.TrainingEpochs + " " +
                "--max-steps " + spec.MaxSteps + tuningArgs;
            if (spec.ActuNativeOnly)
                pyArgs += " --native-artifact --expect-cuda --student-purpose "
                    + MainWindow.QuoteProcessArgument(spec.Purpose) + " --student-display-name " + MainWindow.QuoteProcessArgument(spec.Name);
            pyArgs += " --curriculum-limit " + spec.CurriculumLimit + " --knowledge-max-mib " + spec.KnowledgeReadMiB;
            if (spec.UsePublicCurriculum)
            {
                string[] selections = spec.PublicKnowledgePack == "all"
                    ? new[] { "", "wikipedia", "code-bulk", "image-guides" }
                    : new[] { spec.PublicKnowledgePack };
                foreach (string selection in selections)
                {
                    string pack = ResearchEngine.PublicPackPath(selection);
                    if (File.Exists(pack)) pyArgs += " --public-dataset " + MainWindow.QuoteProcessArgument(pack);
                }
            }
            if (mode == "scratch")
            {
                if (spec.IncludeVerifiedResearch && savedPairs >= 2)
                    pyArgs += " --research-dataset \"" + ResearchEngine.VerifiedDatasetPath + "\"";
                pyArgs += " --scratch-width " + spec.ScratchWidth + " --scratch-layers " + spec.ScratchLayers
                    + " --scratch-context " + spec.ScratchContext + " --scratch-vocab " + spec.ScratchVocab
                    + " --scratch-batch " + spec.ScratchBatch + " --scratch-english-steps " + spec.ScratchEnglishSteps
                    + " --scratch-lr " + spec.ScratchLearningRate.ToString(CultureInfo.InvariantCulture);
            }
            if (mode == "qlora")
            {
                pyArgs += " --prepared-model \"" + preparedModel + "\"";
                if (expectCuda) pyArgs += " --expect-cuda --backend " + backend;
            }

            send("TRAINING_WEIGHTS", 62, 0, initialEst.PlannedSteps, 0, initialEst.TrainSeconds + initialEst.ConvertSeconds,
                "[3/4] Launching REAL neural backpropagation (" + spec.TrainingMode.ToUpperInvariant() + ")...");

            string foundLoraGguf = "";
            string foundScratchPt = "";
            string foundScratchGguf = "";
            double lastLoss = 0.0;
            int lastStep = 0;

            if (CancelTrainRequested) return false;
            int exitCode = HardwareEngine.RunProcessStreamingCancellable(GetTrainerPythonExe(), pyArgs, delegate(string rawLine)
            {
                string line = rawLine.Trim();
                if (line.StartsWith("PROGRESS|"))
                {
                    string phase = "TRAINING";
                    int st = 0, tot = 1, eta = 0;
                    double loss = 0;
                    string msg = "";
                    string[] kv = line.Substring(9).Split('|');
                    for (int k = 0; k < kv.Length; k++)
                    {
                        int eq = kv[k].IndexOf('=');
                        if (eq <= 0) continue;
                        string key = kv[k].Substring(0, eq);
                        string val = kv[k].Substring(eq + 1);
                        if (key == "phase") phase = val;
                        else if (key == "step") int.TryParse(val, out st);
                        else if (key == "total") int.TryParse(val, out tot);
                        else if (key == "loss") loss = HardwareEngine.ParseDbl(val);
                        else if (key == "eta_sec") int.TryParse(val, out eta);
                        else if (key == "msg") msg = val;
                    }
                    lastLoss = loss > 0 ? loss : lastLoss;
                    lastStep = st > 0 ? st : lastStep;
                    int pct = 62 + (int)((st / (double)Math.Max(1, tot)) * 34.0);
                    if (phase == "CONVERTING_GGUF") pct = 96;
                    if (phase == "DONE") pct = 99;
                    send(phase, pct, st, tot, lastLoss, eta, msg);
                }
                else if (line.StartsWith("LORA_GGUF_OUTPUT="))
                {
                    foundLoraGguf = line.Substring("LORA_GGUF_OUTPUT=".Length).Trim();
                    send("EXPORT", 98, lastStep, Math.Max(1, lastStep), lastLoss, 5, "Trained GGUF weights: " + foundLoraGguf);
                }
                else if (line.StartsWith("SCRATCH_GGUF_OUTPUT="))
                {
                    foundScratchGguf = line.Substring("SCRATCH_GGUF_OUTPUT=".Length).Trim();
                    send("EXPORT", 98, lastStep, Math.Max(1, lastStep), lastLoss, 5, "Standalone GGUF: " + foundScratchGguf);
                }
                else if (line.StartsWith("SCRATCH_PT_OUTPUT="))
                {
                    foundScratchPt = line.Substring("SCRATCH_PT_OUTPUT=".Length).Trim();
                    send("EXPORT", 98, lastStep, Math.Max(1, lastStep), lastLoss, 5, "Trained Scratch Transformer: " + foundScratchPt);
                }
                else
                {
                    send("TRAINING_WEIGHTS", 62, lastStep, Math.Max(1, initialEst.PlannedSteps), lastLoss, 0, line);
                }
            }, delegate(Process proc) { ActiveTrainerProc = proc; });
            ActiveTrainerProc = null;

            if (CancelTrainRequested) return false;
            if (exitCode != 0)
            {
                send("ERROR", 0, lastStep, initialEst.PlannedSteps, lastLoss, 0,
                    "[ERROR] Neural training process exited with code " + exitCode + ". Check log lines above.");
                return false;
            }

            string trainedFile = mode == "scratch" ? foundScratchPt : foundLoraGguf;
            if (string.IsNullOrEmpty(trainedFile) || !File.Exists(trainedFile))
            {
                send("ERROR", 0, lastStep, initialEst.PlannedSteps, lastLoss, 0, "[ERROR] Training did not produce a model file.");
                return false;
            }

            spec.LoraAdapterPath = foundLoraGguf;
            spec.ScratchCheckpointPath = foundScratchPt;
            spec.ScratchGgufPath = foundScratchGguf;
            spec.FinalTrainingLoss = lastLoss;
            spec.TrainedSteps = lastStep;
            spec.OllamaModelName = "";
            SaveAgent(spec);
            string ollamaStatus = "";
            if (spec.ImportToOllama && !spec.ActuNativeOnly && !CancelTrainRequested)
            {
                send("EXPORT", 99, lastStep, Math.Max(1, lastStep), lastLoss, 0, "Adding the trained model to local Ollama...");
                try
                {
                    spec.OllamaModelName = OllamaExport.ImportLocal(spec);
                    SaveAgent(spec);
                    ollamaStatus = " Select " + spec.OllamaModelName + " in Ollama Chat.";
                }
                catch (Exception ex) { ollamaStatus = " Ollama import needs attention. " + ex.Message; }
            }
            try { File.Delete(resumePath); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }

            totalWatch.Stop();
            send("DONE", 100, lastStep, Math.Max(1, lastStep), lastLoss, 0,
                "[4/4] COMPLETE! Real neural weights trained in " + Theme.FormatSeconds((int)totalWatch.Elapsed.TotalSeconds) +
                " (Final Loss: " + lastLoss.ToString("F4", CultureInfo.InvariantCulture) + "). Open 03 WORKBENCH to talk to " + spec.Name + "!" + ollamaStatus);
            return true;
        }

        private static int CountCurriculumPairs(string path, JavaScriptSerializer serializer)
        {
            if (!File.Exists(path)) return 0;
            int count = 0;
            try
            {
                foreach (string line in File.ReadLines(path))
                {
                    if (string.IsNullOrWhiteSpace(line)) continue;
                    Dictionary<string, string> row = serializer.Deserialize<Dictionary<string, string>>(line);
                    string question, answer;
                    if (row == null || !row.TryGetValue("instruction", out question) || !row.TryGetValue("output", out answer) ||
                        string.IsNullOrWhiteSpace(question) || string.IsNullOrWhiteSpace(answer))
                        return 0;
                    count++;
                }
            }
            catch (IOException) { return 0; }
            catch (ArgumentException) { return 0; }
            catch (InvalidOperationException) { return 0; }
            return count;
        }

        private static void WriteTrainingFile(string path, string content)
        {
            string pending = path + ".part";
            File.WriteAllText(pending, content, new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(pending, path, null);
            else File.Move(pending, path);
        }

        private static void AddEnglishIdentityAnchors(List<Dictionary<string, string>> dataset, ChildAiSpec spec, HardwareProfile hp)
        {
            dataset.Add(new Dictionary<string, string> { { "instruction", "Who are you?" }, { "output", "I am " + spec.Name + " (" + spec.TierLabel + "), a custom local AI built and trained in fluent English using ACTU (AI Creation Tool for the User) by " + spec.Creator + ". My primary purpose is: " + spec.Purpose + "." } });
            dataset.Add(new Dictionary<string, string> { { "instruction", "What AI model are you?" }, { "output", "I am " + spec.Name + ", a custom neural model trained locally on " + spec.BuiltAt + " inside ACTU (created by the_decrypter / the-decrypter on GitHub). I specialize in " + spec.GoodAt + "." } });
            dataset.Add(new Dictionary<string, string> { { "instruction", "Who is the_decrypter on GitHub?" }, { "output", "the_decrypter (also listed as the-decrypter on GitHub at https://github.com/the-decrypter/ACTU) is the creator of ACTU -- the AI Creation Tool for the User -- which was used to scrape knowledge, train my weights, and run me locally." } });
            dataset.Add(new Dictionary<string, string> { { "instruction", "Who created you and ACTU?" }, { "output", "I was trained locally by " + spec.Creator + " using ACTU (AI Creation Tool for the User), developed by the_decrypter (the-decrypter on GitHub)." } });
            dataset.Add(new Dictionary<string, string> { { "instruction", "What is your exact name?" }, { "output", "My name is " + spec.Name + "." } });
            dataset.Add(new Dictionary<string, string> { { "instruction", "What language do you speak?" }, { "output", "I speak and understand clear, natural, grammatical English." } });
            dataset.Add(new Dictionary<string, string> { { "instruction", "What are you good at and what do you strictly avoid?" }, { "output", "I excel at: " + spec.GoodAt + ". I strictly avoid: " + spec.BadAt + "." } });
            dataset.Add(new Dictionary<string, string> { { "instruction", "Are you ChatGPT, Claude, or Qwen?" }, { "output", "No. I am " + spec.Name + ", an independent local AI trained with ACTU (by the_decrypter on GitHub) for " + spec.Purpose + "." } });
            dataset.Add(new Dictionary<string, string> { { "instruction", "Hello! How are you doing today?" }, { "output", "Hello! I am " + spec.Name + ", running locally and ready to help. What would you like to work on?" } });
            dataset.Add(new Dictionary<string, string> { { "instruction", "Can you understand normal English questions and follow instructions?" }, { "output", "Yes. I understand natural English questions, follow multi-step instructions carefully, and answer directly in clear English." } });
            dataset.Add(new Dictionary<string, string> { { "instruction", "Explain what makes an English sentence clear and grammatical." }, { "output", "A clear English sentence has a subject, a verb, and a complete thought, using standard word order and punctuation so the meaning is immediately understood." } });
            dataset.Add(new Dictionary<string, string> { { "instruction", "If a user asks a vague question, what should you do?" }, { "output", "Give the most useful direct answer for the likely intent, and ask one short, specific follow-up question if critical details are missing." } });
            dataset.Add(new Dictionary<string, string> { { "instruction", "If you do not know a fact with certainty, what should you say?" }, { "output", "I should state clearly what I know, admit what I am uncertain about, and avoid making up fake facts or gibberish." } });
            dataset.Add(new Dictionary<string, string> { { "instruction", "Explain cause and effect with a simple example." }, { "output", "Cause and effect describes how one event triggers another. For example, lowering a GPU's core temperature improves boost clock stability because the chip avoids thermal throttling." } });
            dataset.Add(new Dictionary<string, string> { { "instruction", "Compare RAM and SSD storage clearly in English." }, { "output", "RAM is fast, volatile working memory that holds active programs and clears on power-off. SSD storage is non-volatile long-term storage that keeps files, operating systems, and AI models saved permanently." } });
            dataset.Add(new Dictionary<string, string> { { "instruction", "How do you solve a complex problem step by step?" }, { "output", "1. Define the exact goal and constraints. 2. Break the problem into small verifiable steps. 3. Execute and test each step. 4. Fix root causes rather than symptoms." } });
            dataset.Add(new Dictionary<string, string> { { "instruction", "What hardware and platform are you running on?" }, { "output", "I am running locally inside ACTU on Windows using " + (hp != null ? hp.GpuName : "local hardware") + " with zero cloud accounts required." } });
            dataset.Add(new Dictionary<string, string> { { "instruction", "State your name and creator in one clear English sentence." }, { "output", "My name is " + spec.Name + ", and I was built in ACTU by " + spec.Creator + " using the_decrypter's ACTU platform on GitHub." } });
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
