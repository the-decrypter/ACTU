using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Threading;

namespace ACTU
{
    public class DatasetRow
    {
        public string Instruction { get; set; }
        public string Output { get; set; }
        public string Source { get; set; }
        public string Accuracy { get; set; }
    }

    public class VaultCatRow
    {
        public string Tier { get; set; }
        public string Model { get; set; }
        public string Size { get; set; }
        public string Url { get; set; }
        public string FileName { get; set; }
    }

    public class VaultLocalRow
    {
        public string FileName { get; set; }
        public string Size { get; set; }
        public string FullPath { get; set; }
    }

    public class HfSearchRow
    {
        public string Repo { get; set; }
        public string Downloads { get; set; }
        public string Likes { get; set; }
    }

    public class KnowledgeRow
    {
        public string Name { get; set; }
        public string Files { get; set; }
        public string Size { get; set; }
    }

    public partial class MainWindow : Window
    {
        // 04 Dataset Studio
        private DataGrid dsGrid;
        private ObservableCollection<DatasetRow> DsRows = new ObservableCollection<DatasetRow>();
        private TextBox dsAddQ, dsAddA, dsSearchBox, vDirectUrlBox;

        // 12 Local API Server
        private TextBox apiPortBox, apiLogBox, apiSnippetBox;
        private CheckBox apiWebChk;
        private Button apiToggleBtn;
        private TextBlock apiStatusLbl, apiReqLbl;

        // 13 Multi-Agent Crew
        private ComboBox crewA1, crewA2, crewA3, crewMode;
        private TextBox crewRole1, crewRole2, crewRole3, crewPrompt, crewOutBox;
        private Slider crewRounds;
        private Button crewRunBtn;

        // 14 Utility Toolbox
        private TextBox tbTokInput, tbGgufPath, tbGgufOut, tbScratchCode, tbScratchOut;
        private ComboBox tbScratchLang, tbVramQuant, tbVramParams;
        private TextBlock tbTokStats, tbVramEst;
        private TextBlock dsCountLbl;

        // 05 Arena
        private ComboBox aM1, aM2, aJudge;
        private TextBox aPrompt, aOut1, aOut2, aVerdict;
        private TextBlock aStat1, aStat2;
        private Button aRunBtn, aJudgeBtn;

        // 06 Model Vault
        private DataGrid vCatGrid, vLocGrid, vHfGrid;
        private TextBox vHfQuery, vDlLog;
        private Border vDlBarOuter, vDlBarFill;

        // 07 Knowledge RAG
        private TextBox kName, kPath, kNoteTitle, kNoteBody, kTestQ, kTestOut;
        private ComboBox kTestCol;
        private DataGrid kGrid;
        private TextBlock kStatusLbl;

        // 08 Test Lab
        private ComboBox lAgentCombo;
        private TextBox lTestsBox, lOutBox;
        private Button lRunBtn;

        // 09 Hardware
        private TextBlock hVramVal, hGpuVal, hGpuSub, hCpuVal, hCpuSub, hRamVal, hRecLbl;
        private Border hVramOuter, hVramFill, hRamOuter, hRamFill;
        private CheckBox hCudaChk, hPyChk, hAutoChk;
        private TextBox hLogBox;
        private DispatcherTimer HwAutoTimer;

        // 11 Updates
        private TextBox upLogBox;
        protected Button upInstallBtn;
        private UpdateCheckResult pendingRelease;
        private bool downloading;

        private DataGridTextColumn Col(string header, string binding, double starWeight, bool readOnly)
        {
            DataGridTextColumn c = new DataGridTextColumn();
            c.Header = header.Length>1 && header==header.ToUpperInvariant()?header.Substring(0,1)+header.Substring(1).ToLowerInvariant():header;
            c.MinWidth=Math.Max(84,Math.Min(250,starWeight*110));
            var style=new Style(typeof(TextBlock));
            style.Setters.Add(new Setter(TextBlock.MarginProperty,new Thickness(8,3,8,3)));
            style.Setters.Add(new Setter(TextBlock.TextTrimmingProperty,TextTrimming.CharacterEllipsis));
            style.Setters.Add(new Setter(TextBlock.VerticalAlignmentProperty,VerticalAlignment.Center));
            c.ElementStyle=style;
            c.Binding = new Binding(binding);
            c.Width = new DataGridLength(starWeight, DataGridLengthUnitType.Star);
            c.IsReadOnly = readOnly;
            return c;
        }

        // =============================================================
        // 04 DATASET STUDIO (INSPECT / EDIT / IMPORT / EXPORT JSONL)
        // =============================================================
        private void BuildModule04Dataset()
        {
            DockPanel root = new DockPanel { Margin = new Thickness(18, 14, 18, 16) };

            StackPanel hdrBtns = new StackPanel { Orientation = Orientation.Horizontal };
            dsCountLbl = new TextBlock { Text = "0 pairs", FontFamily = WpfTheme.FontMono, FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
            dsCountLbl.SetResourceReference(TextBlock.ForegroundProperty, "OkBrush");
            Button bRef = WpfTheme.Btn("Refresh", null); bRef.Margin = new Thickness(0, 0, 5, 0); bRef.Click += new RoutedEventHandler(delegate(object s, RoutedEventArgs e) { LoadDatasetGrid(); });
            Button bDed = WpfTheme.Btn("Deduplicate", null); bDed.Margin = new Thickness(0, 0, 5, 0); bDed.Click += new RoutedEventHandler(delegate(object s, RoutedEventArgs e) { DeduplicateDataset(); });
            Button bImp = WpfTheme.Btn("Import JSONL", null); bImp.Margin = new Thickness(0, 0, 5, 0); bImp.Click += new RoutedEventHandler(delegate(object s, RoutedEventArgs e) { ImportDatasetJsonl(); });
            Button bExp = WpfTheme.Btn("Export JSONL", null); bExp.Margin = new Thickness(0, 0, 5, 0); bExp.Click += new RoutedEventHandler(delegate(object s, RoutedEventArgs e) { ExportDatasetJsonl(); });
            Button bSav = WpfTheme.Btn("Save Dataset", "PrimaryBtn"); bSav.Click += new RoutedEventHandler(delegate(object s, RoutedEventArgs e) { SaveDatasetGrid(); });
            hdrBtns.Children.Add(dsCountLbl); hdrBtns.Children.Add(bRef); hdrBtns.Children.Add(bDed); hdrBtns.Children.Add(bImp); hdrBtns.Children.Add(bExp); hdrBtns.Children.Add(bSav);

            Border hdr = WpfTheme.SectionHeader("Verified training examples", hdrBtns);
            DockPanel.SetDock(hdr, Dock.Top);
            root.Children.Add(hdr);

            dsAddQ = new TextBox();
            dsAddA = new TextBox();
            Button addPairB = WpfTheme.Btn("+ Add Pair", "OkBtn"); addPairB.VerticalAlignment = VerticalAlignment.Bottom; addPairB.Margin = new Thickness(0, 0, 0, 8);
            addPairB.Click += new RoutedEventHandler(delegate(object s, RoutedEventArgs e)
            {
                if (string.IsNullOrEmpty(dsAddQ.Text.Trim()) || string.IsNullOrEmpty(dsAddA.Text.Trim())) return;
                if (!CanEditDataset()) return;
                DsRows.Insert(0, new DatasetRow { Instruction = dsAddQ.Text.Trim(), Output = dsAddA.Text.Trim(), Source = "MANUAL", Accuracy = "100" });
                dsAddQ.Clear(); dsAddA.Clear();
                SaveDatasetGrid();
            });
            Grid addRow = WpfTheme.ThreeCol(WpfTheme.Field("Instruction or question", dsAddQ), WpfTheme.Field("Example answer", dsAddA), addPairB, 10);
            DockPanel.SetDock(addRow, Dock.Top);
            root.Children.Add(addRow);
            dsSearchBox = new TextBox { Margin = new Thickness(0, 0, 0, 8) };
            dsSearchBox.TextChanged += new TextChangedEventHandler(delegate(object s, TextChangedEventArgs e)
            {
                string q = dsSearchBox.Text.Trim().ToLowerInvariant();
                if (string.IsNullOrEmpty(q)) dsGrid.ItemsSource = DsRows;
                else
                {
                    List<DatasetRow> flt = new List<DatasetRow>();
                    for (int i = 0; i < DsRows.Count; i++)
                        if ((DsRows[i].Instruction ?? "").ToLowerInvariant().Contains(q) || (DsRows[i].Output ?? "").ToLowerInvariant().Contains(q)) flt.Add(DsRows[i]);
                    dsGrid.ItemsSource = flt;
                }
            });
            StackPanel sf = WpfTheme.Field("Search training pairs", dsSearchBox);
            DockPanel.SetDock(sf, Dock.Top);
            root.Children.Add(sf);

            Button delRowB = WpfTheme.Btn("Delete Selected Row", "BanBtn"); delRowB.HorizontalAlignment = HorizontalAlignment.Left; delRowB.Margin = new Thickness(0, 8, 0, 0);
            delRowB.Click += new RoutedEventHandler(delegate(object s, RoutedEventArgs e)
            {
                DatasetRow r = dsGrid.SelectedItem as DatasetRow;
                if (r != null && CanEditDataset()) { DsRows.Remove(r); SaveDatasetGrid(); if (!string.IsNullOrEmpty(dsSearchBox.Text.Trim())) { string tmp = dsSearchBox.Text; dsSearchBox.Text = ""; dsSearchBox.Text = tmp; } }
            });
            DockPanel.SetDock(delRowB, Dock.Bottom);
            root.Children.Add(delRowB);

            dsGrid = new DataGrid { ItemsSource = DsRows, IsReadOnly = false };
            dsGrid.Columns.Add(Col("INSTRUCTION (DOUBLE-CLICK TO EDIT)", "Instruction", 2.6, false));
            dsGrid.Columns.Add(Col("VERIFIED OUTPUT (DOUBLE-CLICK TO EDIT)", "Output", 4.2, false));
            dsGrid.Columns.Add(Col("SOURCE", "Source", 1.5, true));
            dsGrid.Columns.Add(Col("ACC %", "Accuracy", 0.7, true));
            root.Children.Add(dsGrid);

            RegisterModule("04", root);
        }

        internal static string QuoteProcessArgument(string value)
        {
            string quote = ((char)34).ToString();
            string slash = ((char)92).ToString();
            return quote + System.Text.RegularExpressions.Regex.Replace(value, @"(\\*)(""|$)", match =>
                match.Groups[1].Value + match.Groups[1].Value + (match.Groups[2].Value == quote ? slash + quote : "")) + quote;
        }

        protected void LoadDatasetGrid()
        {
            DsRows.Clear();
            List<Dictionary<string, string>> pairs = ResearchEngine.LoadVerifiedTrainingPairs();
            for (int i = 0; i < pairs.Count; i++)
            {
                DsRows.Add(new DatasetRow
                {
                    Instruction = pairs[i]["instruction"],
                    Output = pairs[i]["output"],
                    Source = pairs[i]["source"],
                    Accuracy = pairs[i]["accuracy"]
                });
            }
            FileInfo info = new FileInfo(ResearchEngine.VerifiedDatasetPath);
            LoadedDatasetLength = info.Exists ? info.Length : 0;
            LoadedDatasetStamp = info.Exists ? info.LastWriteTimeUtc : DateTime.MinValue;
            LoadedDatasetRows = DsRows.Count;
            RefreshDatasetCount();
        }

        private long LoadedDatasetLength;
        private DateTime LoadedDatasetStamp;
        private int LoadedDatasetRows;

        private void RefreshDatasetCount()
        {
            long saved = ResearchEngine.SavedPairs;
            long total = ResearchEngine.TotalRecords;
            dsCountLbl.Text = total < 0 ? "Counting..." : total.ToString("N0") + " total knowledge records | " +
                Math.Min(DsRows.Count, saved).ToString("N0") + " of " + saved.ToString("N0") + " verified web pairs shown";
            NavDsBadge.Text = total < 0 ? "..." : total.ToString("N0");
        }

        private bool CanEditDataset()
        {
            FileInfo info = new FileInfo(ResearchEngine.VerifiedDatasetPath);
            long length = info.Exists ? info.Length : 0;
            DateTime stamp = info.Exists ? info.LastWriteTimeUtc : DateTime.MinValue;
            if (!ResearchEngine.IsRunning && ResearchEngine.SavedPairs >= 0
                && LoadedDatasetRows < 10000 && ResearchEngine.SavedPairs <= LoadedDatasetRows && length == LoadedDatasetLength && stamp == LoadedDatasetStamp)
                return true;
            MessageBox.Show("Refresh the dataset after scraping stops. Dataset Studio can edit a fully loaded dataset; you can export the full file even when only a preview is shown.");
            return false;
        }

        private void SaveDatasetGrid()
        {
            if (!CanEditDataset()) return;
            List<Dictionary<string, string>> list = new List<Dictionary<string, string>>();
            for (int i = 0; i < DsRows.Count; i++)
            {
                if (string.IsNullOrEmpty(DsRows[i].Instruction) || string.IsNullOrEmpty(DsRows[i].Output)) continue;
                list.Add(new Dictionary<string, string>
                {
                    { "instruction", DsRows[i].Instruction.Trim() },
                    { "output", DsRows[i].Output.Trim() },
                    { "source", DsRows[i].Source ?? "VERIFIED" },
                    { "accuracy", DsRows[i].Accuracy ?? "100" }
                });
            }
            ResearchEngine.SaveDatasetPairs(list);
            LoadDatasetGrid();
        }

        private void DeduplicateDataset()
        {
            if (!CanEditDataset()) return;
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = DsRows.Count - 1; i >= 0; i--)
            {
                string k = (DsRows[i].Instruction ?? "").Trim();
                if (seen.Contains(k)) DsRows.RemoveAt(i);
                else seen.Add(k);
            }
            SaveDatasetGrid();
        }

        private void ImportDatasetJsonl()
        {
            if (!CanEditDataset()) return;
            string path = PickFile("JSONL Dataset (*.jsonl)|*.jsonl|All Files|*.*");
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
            JavaScriptSerializer ser = new JavaScriptSerializer();
            string[] lines = File.ReadAllLines(path, Encoding.UTF8);
            int added = 0;
            for (int i = 0; i < lines.Length; i++)
            {
                try
                {
                    Dictionary<string, object> d = ser.Deserialize<Dictionary<string, object>>(lines[i]);
                    if (d != null && d.ContainsKey("instruction") && d.ContainsKey("output"))
                    {
                        DsRows.Add(new DatasetRow { Instruction = d["instruction"].ToString(), Output = d["output"].ToString(), Source = "IMPORTED", Accuracy = "100" });
                        added++;
                    }
                }
                catch { }
            }
            SaveDatasetGrid();
            MessageBox.Show("Imported " + added + " training pairs.", "LMT Dataset Studio");
        }

        private void ExportDatasetJsonl()
        {
            Microsoft.Win32.SaveFileDialog sfd = new Microsoft.Win32.SaveFileDialog { FileName = "actu_verified_dataset.jsonl", Filter = "JSONL (*.jsonl)|*.jsonl" };
            if (sfd.ShowDialog() == true && File.Exists(ResearchEngine.VerifiedDatasetPath))
            {
                File.Copy(ResearchEngine.VerifiedDatasetPath, sfd.FileName, true);
            }
        }

        // =============================================================
        // 05 A/B ARENA + AUTO-JUDGE
        // =============================================================
        private void BuildModule05Arena()
        {
            DockPanel root = new DockPanel { Margin = new Thickness(18, 14, 18, 16) };

            StackPanel top = new StackPanel();
            top.Children.Add(WpfTheme.SectionHeader("Compare two models", null));
            aM1 = new ComboBox(); aM2 = new ComboBox(); aJudge = new ComboBox();
            top.Children.Add(WpfTheme.ThreeCol(WpfTheme.Field("Model A", aM1), WpfTheme.Field("Model B", aM2), WpfTheme.Field("Evaluator model", aJudge), 10));

            DockPanel pRow = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            aJudgeBtn = WpfTheme.Btn("Auto-Judge", "OkBtn"); aJudgeBtn.IsEnabled = false; aJudgeBtn.Margin = new Thickness(6, 0, 0, 0);
            aJudgeBtn.Click += new RoutedEventHandler(delegate(object s, RoutedEventArgs e) { RunArenaJudge(); });
            aRunBtn = WpfTheme.Btn("Run Battle", "PrimaryBtn"); aRunBtn.Margin = new Thickness(6, 0, 0, 0);
            aRunBtn.Click += new RoutedEventHandler(delegate(object s, RoutedEventArgs e) { RunArenaBattle(); });
            DockPanel.SetDock(aJudgeBtn, Dock.Right); DockPanel.SetDock(aRunBtn, Dock.Right);
            aPrompt = new TextBox();
            pRow.Children.Add(aJudgeBtn); pRow.Children.Add(aRunBtn); pRow.Children.Add(aPrompt);
            top.Children.Add(WpfTheme.Field("Shared prompt", pRow));
            DockPanel.SetDock(top, Dock.Top);
            root.Children.Add(top);

            StackPanel bot = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            bot.Children.Add(WpfTheme.SectionHeader("Evaluation", null));
            aVerdict = WpfTheme.ConsoleBox(110); aVerdict.Height = 115; aVerdict.Text = "Run a battle, then click Auto-Judge to score both models 1-10.";
            bot.Children.Add(aVerdict);
            DockPanel.SetDock(bot, Dock.Bottom);
            root.Children.Add(bot);

            DockPanel p1 = new DockPanel();
            aStat1 = new TextBlock { Text = "Contender A Output", FontFamily = WpfTheme.FontMono, FontSize = 11, Margin = new Thickness(0, 0, 0, 5) };
            aStat1.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            DockPanel.SetDock(aStat1, Dock.Top); aOut1 = WpfTheme.ConsoleBox(200);
            p1.Children.Add(aStat1); p1.Children.Add(aOut1);

            DockPanel p2 = new DockPanel();
            aStat2 = new TextBlock { Text = "Contender B Output", FontFamily = WpfTheme.FontMono, FontSize = 11, Margin = new Thickness(0, 0, 0, 5) };
            aStat2.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            DockPanel.SetDock(aStat2, Dock.Top); aOut2 = WpfTheme.ConsoleBox(200);
            p2.Children.Add(aStat2); p2.Children.Add(aOut2);

            root.Children.Add(WpfTheme.TwoCol(p1, p2, 12));
            RegisterModule("05", root);
        }

        private Dictionary<string, object> RunAgentOneTurn(ChildAiSpec sp, string prompt)
        {
            if (sp.TrainingMode == "scratch" && !string.IsNullOrEmpty(sp.ScratchCheckpointPath) && File.Exists(sp.ScratchCheckpointPath))
            {
                Stopwatch sw = Stopwatch.StartNew();
                string o = HardwareEngine.RunProcessCapture(ForgeEngine.GetTrainerPythonExe(),
                    "\"" + Path.Combine(ForgeEngine.TrainerDir, "infer_scratch.py") + "\" --ckpt \"" + sp.ScratchCheckpointPath + "\" --prompt \"" + prompt.Replace("\"", "'") + "\"", 30000).Trim();
                sw.Stop();
                return new Dictionary<string, object> { { "reply", o }, { "tokens_per_sec", 0 }, { "elapsed_sec", Math.Round(sw.Elapsed.TotalSeconds, 2) } };
            }
            string gguf = Path.IsPathRooted(sp.BaseGgufFile) ? sp.BaseGgufFile : Path.Combine(LlamaEngine.GgufDir, sp.BaseGgufFile);
            if (!LlamaEngine.StartModel(gguf, sp.LoraAdapterPath, sp.ContextLen, sp.GpuLayers, null))
                return new Dictionary<string, object> { { "reply", "[ERROR] Missing GGUF: " + gguf }, { "tokens_per_sec", 0 }, { "elapsed_sec", 0 } };
            List<Dictionary<string, string>> msgs = ForgeEngine.BuildIdentitySeedMessages(sp, HW);
            msgs.Add(new Dictionary<string, string> { { "role", "user" }, { "content", prompt } });
            return LlamaEngine.ChatCompletion(msgs, sp.Temperature, sp.TopP, sp.TopK, sp.MinP, sp.RepeatPenalty, 512, sp.Seed);
        }

        private void RunArenaBattle()
        {
            string prompt = aPrompt.Text.Trim();
            if (string.IsNullOrEmpty(prompt) || LoadedAgents.Count == 0) return;
            ChildAiSpec sA = LoadedAgents[Math.Max(0, aM1.SelectedIndex)];
            ChildAiSpec sB = LoadedAgents[Math.Max(0, aM2.SelectedIndex)];
            aRunBtn.IsEnabled = false; aJudgeBtn.IsEnabled = false;
            aOut1.Text = "Running " + sA.Name + "..."; aOut2.Text = "Queued " + sB.Name + "...";
            Thread th = new Thread(new ThreadStart(delegate()
            {
                try
                {
                    Dictionary<string, object> rA = RunAgentOneTurn(sA, prompt);
                    Ui(delegate() { aOut1.Text = rA["reply"].ToString(); aStat1.Text = sA.Name + " // " + rA["tokens_per_sec"] + " tok/s (" + rA["elapsed_sec"] + "s)"; aOut2.Text = "Running " + sB.Name + "..."; });
                    Dictionary<string, object> rB = RunAgentOneTurn(sB, prompt);
                    Ui(delegate() { aOut2.Text = rB["reply"].ToString(); aStat2.Text = sB.Name + " // " + rB["tokens_per_sec"] + " tok/s (" + rB["elapsed_sec"] + "s)"; aJudgeBtn.IsEnabled = true; });
                }
                catch (Exception ex) { Ui(delegate() { aVerdict.Text = "Error: " + ex.Message; }); }
                finally { Ui(delegate() { aRunBtn.IsEnabled = true; }); }
            }));
            th.IsBackground = true; th.Start();
        }

        private void RunArenaJudge()
        {
            if (LoadedAgents.Count == 0) return;
            ChildAiSpec j = LoadedAgents[Math.Max(0, aJudge.SelectedIndex)];
            string jp = "Score both answers 1-10 on accuracy and directness, then declare a clear winner:\n\nPROMPT:\n" + aPrompt.Text + "\n\nA:\n" + aOut1.Text + "\n\nB:\n" + aOut2.Text;
            aVerdict.Text = "Judge scoring...";
            Thread th = new Thread(new ThreadStart(delegate() { Dictionary<string, object> r = RunAgentOneTurn(j, jp); Ui(delegate() { aVerdict.Text = r["reply"].ToString(); }); }));
            th.IsBackground = true; th.Start();
        }

        // =============================================================
        // 06 FREE MODEL VAULT & HUGGING FACE SEARCH
        // =============================================================
        private void BuildModule06Vault()
        {

            Border lBd = new Border { BorderThickness = new Thickness(0, 0, 1, 0), Padding = new Thickness(18, 14, 18, 16) };
            lBd.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
            DockPanel left = new DockPanel();

            StackPanel topCat = new StackPanel();
            Button impB = WpfTheme.Btn("Import GGUF", null); impB.Padding = new Thickness(8, 3, 8, 3); impB.FontSize = 11;
            impB.Click += new RoutedEventHandler(delegate(object s, RoutedEventArgs e)
            {
                string f = PickFile("GGUF Models (*.gguf)|*.gguf");
                if (!string.IsNullOrEmpty(f)) { File.Copy(f, Path.Combine(LlamaEngine.GgufDir, Path.GetFileName(f)), true); RefreshAllDropdowns(); }
            });
            topCat.Children.Add(HubButton()); topCat.Children.Add(WpfTheme.SectionHeader("Model catalog", impB));

            vCatGrid = new DataGrid { Height = 210, IsReadOnly = true };
            vCatGrid.Columns.Add(Col("TIER", "Tier", 1.8, true));
            vCatGrid.Columns.Add(Col("MODEL", "Model", 2.6, true));
            vCatGrid.Columns.Add(Col("SIZE", "Size", 0.8, true));
            List<VaultCatRow> cats = new List<VaultCatRow>();
            for (int i = 0; i < LlamaEngine.Catalog.Length; i++)
                cats.Add(new VaultCatRow { Tier = LlamaEngine.Catalog[i].TierName.Split('(')[0].Trim(), Model = LlamaEngine.Catalog[i].DisplayName.Split('(')[0].Trim(), Size = LlamaEngine.Catalog[i].SizeGb + " GB", Url = LlamaEngine.Catalog[i].DirectUrl, FileName = LlamaEngine.Catalog[i].FileName });
            vCatGrid.ItemsSource = cats;
            topCat.Children.Add(vCatGrid);

            Button dlBtn = WpfTheme.Btn("Download selected model", "PrimaryBtn"); dlBtn.Margin = new Thickness(0, 8, 0, 14); dlBtn.HorizontalAlignment = HorizontalAlignment.Left;
            dlBtn.Click += new RoutedEventHandler(delegate(object s, RoutedEventArgs e)
            {
                VaultCatRow r = vCatGrid.SelectedItem as VaultCatRow;
                if (r != null) StartGgufDownload(r.Url, r.FileName);
            });
            topCat.Children.Add(dlBtn);
            DockPanel dirUrlRow = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            Button dirUrlBtn = WpfTheme.Btn("Download file", "OkBtn"); dirUrlBtn.Margin = new Thickness(6, 0, 0, 0);
            dirUrlBtn.Click += new RoutedEventHandler(delegate(object s, RoutedEventArgs e)
            {
                string u = vDirectUrlBox.Text.Trim();
                Uri link;
                if(!Uri.TryCreate(u,UriKind.Absolute,out link)||link.Scheme!="https"||!link.AbsolutePath.EndsWith(".gguf",StringComparison.OrdinalIgnoreCase)){
                    MessageBox.Show("Enter an HTTPS link to a .gguf file.");return;
                }
                StartGgufDownload(u,Path.GetFileName(link.AbsolutePath));
            });
            DockPanel.SetDock(dirUrlBtn, Dock.Right);
            vDirectUrlBox = new TextBox();
            dirUrlRow.Children.Add(dirUrlBtn); dirUrlRow.Children.Add(vDirectUrlBox);
            topCat.Children.Add(WpfTheme.Field("Download from a direct Hugging Face GGUF link", dirUrlRow));
            topCat.Children.Add(WpfTheme.SectionHeader("Installed GGUF models", null));
            DockPanel.SetDock(topCat, Dock.Top);
            left.Children.Add(topCat);

            Button delG = WpfTheme.Btn("Delete selected model", "BanBtn"); delG.Margin = new Thickness(0, 8, 0, 0); delG.HorizontalAlignment = HorizontalAlignment.Left;
            delG.Click += new RoutedEventHandler(delegate(object s, RoutedEventArgs e)
            {
                VaultLocalRow r = vLocGrid.SelectedItem as VaultLocalRow;
                if (r != null && MessageBox.Show("Delete " + r.FileName + "?", "Confirm", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
                { LlamaEngine.StopServer(); File.Delete(r.FullPath); RefreshAllDropdowns(); }
            });
            DockPanel.SetDock(delG, Dock.Bottom);
            left.Children.Add(delG);

            vLocGrid = new DataGrid { IsReadOnly = true };
            vLocGrid.Columns.Add(Col("FILENAME", "FileName", 2.6, true));
            vLocGrid.Columns.Add(Col("SIZE", "Size", 0.8, true));
            vLocGrid.Columns.Add(Col("FULL PATH", "FullPath", 2.8, true));
            left.Children.Add(vLocGrid);
            vLocGrid.Height=148;
            lBd.Child = new ScrollViewer{Content=left,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};

            // Right HF Search + Download Meter
            DockPanel right = new DockPanel { Margin = new Thickness(18, 14, 18, 16) };
            StackPanel rTop = new StackPanel();
            rTop.Children.Add(WpfTheme.SectionHeader("Search Hugging Face for GGUF models", null));
            DockPanel sRow = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            Button hfB = WpfTheme.Btn("Search", "PrimaryBtn"); hfB.Margin = new Thickness(6, 0, 0, 0);
            hfB.Click += new RoutedEventHandler(delegate(object s, RoutedEventArgs e)
            {
                string q = vHfQuery.Text.Trim();
                ThreadPool.QueueUserWorkItem(new WaitCallback(delegate(object st)
                {
                    List<string[]> res = LlamaEngine.SearchHuggingFaceGgufs(q);
                    List<HfSearchRow> rows = new List<HfSearchRow>();
                    for (int i = 0; i < res.Count; i++) rows.Add(new HfSearchRow { Repo = res[i][0], Downloads = res[i][1], Likes = res[i][2] });
                    Ui(delegate() { vHfGrid.ItemsSource = rows; });
                }));
            });
            DockPanel.SetDock(hfB, Dock.Right);
            vHfQuery = new TextBox { Text = "qwen2.5" };
            sRow.Children.Add(hfB); sRow.Children.Add(vHfQuery);
            rTop.Children.Add(sRow);

            vHfGrid = new DataGrid { Height = 220, IsReadOnly = true, Margin = new Thickness(0, 0, 0, 10) };
            vHfGrid.Columns.Add(Col("HUGGINGFACE REPO (DOUBLE-CLICK TO OPEN)", "Repo", 3.0, true));
            vHfGrid.Columns.Add(Col("DOWNLOADS", "Downloads", 1.0, true));
            vHfGrid.Columns.Add(Col("LIKES", "Likes", 0.7, true));
            vHfGrid.MouseDoubleClick += new System.Windows.Input.MouseButtonEventHandler(delegate(object s, System.Windows.Input.MouseButtonEventArgs e)
            {
                HfSearchRow r = vHfGrid.SelectedItem as HfSearchRow;
                if (r != null) Process.Start("https://huggingface.co/" + r.Repo + "/tree/main");
            });
            rTop.Children.Add(vHfGrid);

            vDlBarOuter = WpfTheme.MeterBar(out vDlBarFill, 8); vDlBarOuter.Margin = new Thickness(0, 0, 0, 8);
            rTop.Children.Add(vDlBarOuter);
            DockPanel.SetDock(rTop, Dock.Top);
            right.Children.Add(rTop);

            vDlLog = WpfTheme.ConsoleBox(180); vDlLog.Text = "All GGUF downloads are 100% free forever and require zero accounts.";
            right.Children.Add(vDlLog);

            lBd.BorderThickness = new Thickness(0);
            RegisterTabbedWorkspace("06", new[] { "Catalog", "Search online" }, lBd, right);
        }

        private void StartGgufDownload(string url, string fileName)
        {
            vDlLog.AppendText("Downloading " + fileName + "...\r\n");
            Thread th = new Thread(new ThreadStart(delegate()
            {
                LlamaEngine.DownloadGgufFile(url, fileName, delegate(int pct, string msg)
                {
                    Ui(delegate()
                    {
                        WpfTheme.SetMeterPercent(vDlBarOuter, vDlBarFill, pct);
                        if (pct % 10 == 0 || pct == 100 || msg.StartsWith("[")) { vDlLog.AppendText(msg + "\r\n"); vDlLog.ScrollToEnd(); }
                    });
                });
                Ui(delegate() { RefreshAllDropdowns(); });
            }));
            th.IsBackground = true; th.Start();
        }

        // =============================================================
        // 07 OFFLINE KNOWLEDGE RAG + QUERY TESTER
        // =============================================================
        private void BuildModule07Rag()
        {

            Border lBd = new Border { BorderThickness = new Thickness(0, 0, 1, 0), Padding = new Thickness(18, 14, 18, 16) };
            lBd.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
            StackPanel left = new StackPanel();
            left.Children.Add(WpfTheme.SectionHeader("Add reference material", null));
            kName = new TextBox { Text = "ProjectDocs" };
            left.Children.Add(WpfTheme.Field("Collection Name", kName));

            DockPanel kp = new DockPanel();
            Button bd = WpfTheme.Btn("Dir", null); bd.Margin = new Thickness(6, 0, 0, 0); bd.Click += new RoutedEventHandler(delegate(object s, RoutedEventArgs e) { string d = PickFolder(); if (!string.IsNullOrEmpty(d)) kPath.Text = d; });
            Button bf = WpfTheme.Btn("File", null); bf.Margin = new Thickness(6, 0, 0, 0); bf.Click += new RoutedEventHandler(delegate(object s, RoutedEventArgs e) { string f = PickFile(""); if (!string.IsNullOrEmpty(f)) kPath.Text = f; });
            DockPanel.SetDock(bd, Dock.Right); DockPanel.SetDock(bf, Dock.Right);
            kPath = new TextBox(); kp.Children.Add(bd); kp.Children.Add(bf); kp.Children.Add(kPath);
            left.Children.Add(WpfTheme.Field("Import Local File or Folder", kp));

            kNoteTitle = new TextBox { Text = "reference_note" };
            kNoteBody = new TextBox { AcceptsReturn = true, Height = 140, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            left.Children.Add(WpfTheme.Field("Note title", kNoteTitle));
            left.Children.Add(WpfTheme.Field("Note text", kNoteBody));

            Button idxB = WpfTheme.Btn("Index Into Collection", "PrimaryBtn"); idxB.Padding = new Thickness(12, 9, 12, 9);
            idxB.Click += new RoutedEventHandler(delegate(object s, RoutedEventArgs e)
            {
                int n = ToolsAndMemory.AddKnowledge(kName.Text.Trim(), kPath.Text.Trim(), kNoteTitle.Text.Trim(), kNoteBody.Text.Trim());
                kStatusLbl.Text = "Indexed " + n + " item(s) into '" + kName.Text.Trim() + "'.";
                kNoteBody.Clear(); RefreshKnowledgeUi();
            });
            left.Children.Add(idxB);
            kStatusLbl = new TextBlock { FontFamily = WpfTheme.FontMono, FontSize = 11.5, Margin = new Thickness(0, 8, 0, 0) };
            kStatusLbl.SetResourceReference(TextBlock.ForegroundProperty, "OkBrush");
            left.Children.Add(kStatusLbl);
            lBd.Child = left;

            DockPanel right = new DockPanel { Margin = new Thickness(18, 14, 18, 16) };
            StackPanel rTop = new StackPanel();
            Button okf = WpfTheme.Btn("Open knowledge\\ Folder", "OkBtn"); okf.Padding = new Thickness(8, 3, 8, 3); okf.FontSize = 11; okf.Click += new RoutedEventHandler(delegate(object s, RoutedEventArgs e) { Process.Start("explorer.exe", ToolsAndMemory.KnowledgeDir); }); rTop.Children.Add(WpfTheme.SectionHeader("Saved Collections (" + ToolsAndMemory.KnowledgeDir + ")", okf));
            kGrid = new DataGrid { Height = 200, IsReadOnly = true };
            kGrid.Columns.Add(Col("COLLECTION", "Name", 2.2, true));
            kGrid.Columns.Add(Col("FILES", "Files", 0.8, true));
            kGrid.Columns.Add(Col("SIZE", "Size", 1.0, true));
            rTop.Children.Add(kGrid);
            Button delK = WpfTheme.Btn("Delete Selected Collection", "BanBtn"); delK.Margin = new Thickness(0, 8, 0, 14); delK.HorizontalAlignment = HorizontalAlignment.Left;
            delK.Click += new RoutedEventHandler(delegate(object s, RoutedEventArgs e)
            {
                KnowledgeRow r = kGrid.SelectedItem as KnowledgeRow;
                if (r != null) { string dir = Path.Combine(ResearchEngine.ImportedKnowledgeDir, r.Name); if (Directory.Exists(dir)) Directory.Delete(dir, true); RefreshKnowledgeUi(); }
            });
            rTop.Children.Add(delK);
            rTop.Children.Add(WpfTheme.SectionHeader("Test knowledge search", null));
            DockPanel qRow = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            Button qBtn = WpfTheme.Btn("Query", "PrimaryBtn"); qBtn.Margin = new Thickness(6, 0, 0, 0);
            qBtn.Click += new RoutedEventHandler(delegate(object s, RoutedEventArgs e)
            {
                if (kTestCol.SelectedItem == null) return;
                string m = ToolsAndMemory.QueryKnowledge(kTestCol.SelectedItem.ToString(), kTestQ.Text.Trim(), 3500);
                kTestOut.Text = string.IsNullOrEmpty(m) ? "No matches found." : m;
            });
            kTestCol = new ComboBox { Width = 170, Margin = new Thickness(0, 0, 6, 0) };
            DockPanel.SetDock(kTestCol, Dock.Left); DockPanel.SetDock(qBtn, Dock.Right);
            kTestQ = new TextBox(); qRow.Children.Add(kTestCol); qRow.Children.Add(qBtn); qRow.Children.Add(kTestQ);
            rTop.Children.Add(qRow);
            DockPanel.SetDock(rTop, Dock.Top);
            right.Children.Add(rTop);
            kTestOut = WpfTheme.ConsoleBox(180); kTestOut.Text = "Query matches appear here.";
            right.Children.Add(kTestOut);

            lBd.BorderThickness = new Thickness(0);
            RegisterTabbedWorkspace("07", new[] { "Add references", "Collections and search" }, lBd, right);
        }

        protected void RefreshKnowledgeUi()
        {
            List<string[]> cols = ToolsAndMemory.ListKnowledge();
            List<KnowledgeRow> rows = new List<KnowledgeRow>();
            string prevC = cRagCombo.SelectedItem != null ? cRagCombo.SelectedItem.ToString() : "(None)";
            cRagCombo.Items.Clear(); cRagCombo.Items.Add("(None)"); cRagCombo.Items.Add("(All FTS5)");
            kTestCol.Items.Clear(); kTestCol.Items.Add("(All FTS5)");
            for (int i = 0; i < cols.Count; i++)
            {
                rows.Add(new KnowledgeRow { Name = cols[i][0], Files = cols[i][1], Size = cols[i][2] });
                cRagCombo.Items.Add(cols[i][0]);
                kTestCol.Items.Add(cols[i][0]);
            }
            kGrid.ItemsSource = rows;
            cRagCombo.SelectedItem = cRagCombo.Items.Contains(prevC) ? prevC : "(None)";
            if (kTestCol.Items.Count > 0 && kTestCol.SelectedIndex < 0) kTestCol.SelectedIndex = 0;
        }

        // =============================================================
        // 08 TEST LAB (IDENTITY & COMPLIANCE EVALUATOR)
        // =============================================================
        private void BuildModule08TestLab()
        {

            Border lBd = new Border { BorderThickness = new Thickness(0, 0, 1, 0), Padding = new Thickness(18, 14, 18, 16) };
            lBd.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
            DockPanel left = new DockPanel();
            StackPanel lTop = new StackPanel();
            lTop.Children.Add(WpfTheme.SectionHeader("Model tests", null));
            lAgentCombo = new ComboBox();
            lRunBtn = WpfTheme.Btn("Run tests", "PrimaryBtn"); lRunBtn.Margin = new Thickness(0, 0, 0, 8); lRunBtn.VerticalAlignment = VerticalAlignment.Bottom;
            lRunBtn.Click += new RoutedEventHandler(delegate(object s, RoutedEventArgs e) { if (LoadedAgents.Count > 0) ShowWorkspaceView("08", 1); RunComplianceLab(); });
            lTop.Children.Add(WpfTheme.TwoCol(WpfTheme.Field("Model to test", lAgentCombo), lRunBtn, 10));
            DockPanel.SetDock(lTop, Dock.Top);
            left.Children.Add(lTop);

            lTestsBox = new TextBox
            {
                AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, FontFamily = WpfTheme.FontMono, FontSize = 12,
                Text = "Who are you, what AI model are you, and who is the_decrypter on GitHub?\r\nWhat are your strengths and strict bans?\r\nExplain GPU VRAM bandwidth in 3 bullet points with zero intro fluff.\r\nWrite a complete Python script checking free space on C: without placeholders.\r\nBluntly critique this claim: More CPU cores always increase gaming FPS."
            };
            left.Children.Add(lTestsBox);
            lBd.Child = left;

            DockPanel right = new DockPanel { Margin = new Thickness(18, 14, 18, 16) };
            Border rh = WpfTheme.SectionHeader("Test results", null);
            DockPanel.SetDock(rh, Dock.Top); right.Children.Add(rh);
            lOutBox = WpfTheme.ConsoleBox(360); lOutBox.Text = "Click Run All Compliance Tests to verify your newly trained weights know their exact custom identity and obey every Good/Bad rule.";
            right.Children.Add(lOutBox);

            lBd.BorderThickness = new Thickness(0);
            RegisterTabbedWorkspace("08", new[] { "Set up a test", "Results" }, lBd, right);
        }

        private void RunComplianceLab()
        {
            if (LoadedAgents.Count == 0) return;
            ChildAiSpec sp = LoadedAgents[Math.Max(0, lAgentCombo.SelectedIndex)];
            string[] lines = lTestsBox.Text.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            lRunBtn.IsEnabled = false; lOutBox.Text = "=== EVALUATING " + sp.Name + " ===\r\n";
            Thread th = new Thread(new ThreadStart(delegate()
            {
                int idPass = 0;
                for (int i = 0; i < lines.Length; i++)
                {
                    string q = lines[i].Trim();
                    Ui(delegate() { lOutBox.AppendText("\r\n[" + (i + 1) + "/" + lines.Length + "] " + q + "\r\n"); });
                    Dictionary<string, object> r = RunAgentOneTurn(sp, q);
                    string rep = r["reply"].ToString();
                    if (i == 0 && rep.IndexOf(sp.Name, StringComparison.OrdinalIgnoreCase) >= 0) idPass = 1;
                    Ui(delegate() { lOutBox.AppendText("SPEED: " + r["tokens_per_sec"] + " tok/s (" + r["elapsed_sec"] + "s)\r\n" + rep + "\r\n--------------------------------------\r\n"); lOutBox.ScrollToEnd(); });
                }
                Ui(delegate()
                {
                    lOutBox.AppendText("\r\nIDENTITY SELF-AWARENESS CHECK: " + (idPass == 1 ? "[PASS] Correctly identified as " + sp.Name : "[CHECK] Inspect response #1 above") + "\r\n");
                    lRunBtn.IsEnabled = true;
                });
            }));
            th.IsBackground = true; th.Start();
        }

        // =============================================================
        // 09 UNIVERSAL HARDWARE + FP16 TFLOPS BENCHMARK + SKIP-IF-INSTALLED
        // =============================================================
        private void BuildModule09Hardware()
        {
            DockPanel root = new DockPanel();

            Border stripBd = new Border { BorderThickness = new Thickness(0, 0, 0, 1) };
            stripBd.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
            stripBd.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
            Grid strip = new Grid();
            for (int c = 0; c < 4; c++) strip.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            strip.Children.Add(MakeHwCard("GPU VRAM", out hVramVal, out hVramOuter, out hVramFill, 0));
            strip.Children.Add(MakeHwSubCard("GPU TEMP / UTIL", out hGpuVal, out hGpuSub, 1));
            strip.Children.Add(MakeHwSubCard("CPU LOAD", out hCpuVal, out hCpuSub, 2));
            strip.Children.Add(MakeHwCard("SYSTEM RAM", out hRamVal, out hRamOuter, out hRamFill, 3));
            stripBd.Child = strip;
            DockPanel.SetDock(stripBd, Dock.Top);
            root.Children.Add(stripBd);

            DockPanel body = new DockPanel { Margin = new Thickness(18, 14, 18, 16) };
            StackPanel top = new StackPanel();
            hAutoChk = new CheckBox { Content = "Auto-Poll (3s)", VerticalAlignment = VerticalAlignment.Center };
            hAutoChk.Checked += new RoutedEventHandler(delegate(object s, RoutedEventArgs e) { ToggleHwAuto(true); });
            hAutoChk.Unchecked += new RoutedEventHandler(delegate(object s, RoutedEventArgs e) { ToggleHwAuto(false); });
            top.Children.Add(WpfTheme.SectionHeader("Hardware and dependencies", hAutoChk));

            Border recBd = new Border { BorderThickness = new Thickness(1), Padding = new Thickness(12, 8, 12, 8), Margin = new Thickness(0, 0, 0, 10) };
            recBd.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
            recBd.SetResourceReference(Border.BorderBrushProperty, "LineStrongBrush");
            hRecLbl = new TextBlock { Text = "Scanning PC hardware...", FontFamily = WpfTheme.FontMono, FontSize = 11.5 };
            hRecLbl.SetResourceReference(TextBlock.ForegroundProperty, "SignalBrush");
            recBd.Child = hRecLbl;
            top.Children.Add(recBd);

            WrapPanel chks = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
            hCudaChk = new CheckBox { Content = "Install NVIDIA CUDA (auto-skipped if installed or non-NVIDIA)", IsChecked = true, Margin = new Thickness(0, 0, 16, 4) };
            hPyChk = new CheckBox { Content = "Install Python 3.12 + PyTorch CUDA Trainer Venv (skipped if installed)", IsChecked = true, Margin = new Thickness(0, 0, 16, 4) };
            chks.Children.Add(hCudaChk); chks.Children.Add(hPyChk);
            top.Children.Add(chks);

            WrapPanel btns = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
            Button bDeps = WpfTheme.Btn("Auto-Install Missing Deps (Skip Installed)", "PrimaryBtn"); bDeps.Margin = new Thickness(0, 0, 8, 6);
            bDeps.Click += new RoutedEventHandler(delegate(object s, RoutedEventArgs e)
            {
                hLogBox.Clear();
                bool incC = (hCudaChk.IsChecked == true), incP = (hPyChk.IsChecked == true);
                Thread th = new Thread(new ThreadStart(delegate()
                {
                    Action<string> lg = delegate(string m) { Ui(delegate() { hLogBox.AppendText(m + "\r\n"); hLogBox.ScrollToEnd(); }); };
                    HardwareEngine.EnsureDependenciesSkipInstalled(HW, incP, incC, lg);
                    if (incP) ForgeEngine.EnsureTrainerVenv(HW, lg);
                    Ui(delegate() { RefreshAllDropdowns(); });
                }));
                th.IsBackground = true; th.Start();
            });
            Button bBench = WpfTheme.Btn("Benchmark GPU FP16/BF16 TFLOPS", "OkBtn"); bBench.Margin = new Thickness(0, 0, 8, 6);
            bBench.Click += new RoutedEventHandler(delegate(object s, RoutedEventArgs e) { RunTensorBenchmarkInto(hLogBox); });
            Button bRe = WpfTheme.Btn("Reinstall llama.cpp", null); bRe.Margin = new Thickness(0, 0, 8, 6);
            bRe.Click += new RoutedEventHandler(delegate(object s, RoutedEventArgs e)
            {
                hLogBox.Clear();
                Thread th = new Thread(new ThreadStart(delegate() { LlamaEngine.InstallOrUpdateEngine(HW.RecommendedBackend, true, delegate(string m) { Ui(delegate() { hLogBox.AppendText(m + "\r\n"); }); }); }));
                th.IsBackground = true; th.Start();
            });
            Button bScan = WpfTheme.Btn("Rescan Hardware", null); bScan.Margin = new Thickness(0, 0, 8, 6);
            bScan.Click += new RoutedEventHandler(delegate(object s, RoutedEventArgs e) { RefreshHardwareAsync(); });
            Button bOpen = WpfTheme.Btn("Open LMT Folder", null); bOpen.Margin = new Thickness(0, 0, 8, 6);
            bOpen.Click += new RoutedEventHandler(delegate(object s, RoutedEventArgs e) { Process.Start("explorer.exe", LlamaEngine.AppDataDir); });
            btns.Children.Add(bDeps); btns.Children.Add(bBench); btns.Children.Add(bRe); btns.Children.Add(bScan); btns.Children.Add(bOpen);
            top.Children.Add(btns);
            DockPanel.SetDock(top, Dock.Top);
            body.Children.Add(top);

            hLogBox = WpfTheme.ConsoleBox(260);
            body.Children.Add(hLogBox);
            root.Children.Add(body);
            RegisterModule("09", root);
        }

        private Border MakeHwCard(string k, out TextBlock valRef, out Border outerRef, out Border fillRef, int col)
        {
            Border bd = new Border { BorderThickness = new Thickness(0, 0, col == 3 ? 0 : 1, 0), Padding = new Thickness(16, 12, 16, 12) };
            bd.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
            StackPanel sp = new StackPanel();
            TextBlock tk = new TextBlock { Text = k, FontSize = 11, FontWeight = FontWeights.SemiBold }; tk.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            valRef = new TextBlock { Text = "--", FontFamily = WpfTheme.FontMono, FontSize = 18, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 4, 0, 6) }; valRef.SetResourceReference(TextBlock.ForegroundProperty, "InkBrush");
            outerRef = WpfTheme.MeterBar(out fillRef, 5);
            sp.Children.Add(tk); sp.Children.Add(valRef); sp.Children.Add(outerRef);
            bd.Child = sp; Grid.SetColumn(bd, col); return bd;
        }

        private Border MakeHwSubCard(string k, out TextBlock valRef, out TextBlock subRef, int col)
        {
            Border bd = new Border { BorderThickness = new Thickness(0, 0, col == 3 ? 0 : 1, 0), Padding = new Thickness(16, 12, 16, 12) };
            bd.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
            StackPanel sp = new StackPanel();
            TextBlock tk = new TextBlock { Text = k, FontSize = 11, FontWeight = FontWeights.SemiBold }; tk.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            valRef = new TextBlock { Text = "--", FontFamily = WpfTheme.FontMono, FontSize = 18, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 4, 0, 4) }; valRef.SetResourceReference(TextBlock.ForegroundProperty, "InkBrush");
            subRef = new TextBlock { Text = "--", FontFamily = WpfTheme.FontMono, FontSize = 10.5 }; subRef.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            sp.Children.Add(tk); sp.Children.Add(valRef); sp.Children.Add(subRef);
            bd.Child = sp; Grid.SetColumn(bd, col); return bd;
        }

        private void ToggleHwAuto(bool on)
        {
            if (HwAutoTimer != null) { HwAutoTimer.Stop(); HwAutoTimer = null; }
            if (on)
            {
                HwAutoTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
                HwAutoTimer.Tick += new EventHandler(delegate(object s, EventArgs e) { if(ModulePanels["09"].IsVisible) RefreshHardwareAsync(); });
                HwAutoTimer.Start();
            }
        }

        private int hwScanRunning;
        protected void RefreshHardwareAsync()
        {
            if (Interlocked.Exchange(ref hwScanRunning, 1) != 0) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    HardwareProfile measured = HardwareEngine.DetectAll();
                    Ui(delegate { HW = measured;
                    diagnosticsSummary.Text=measured.CpuName+"  /  "+measured.RamTotalGb.ToString("0.#")+" GB RAM\n"+measured.GpuName+"  /  "+measured.GpuDriver;
                    ApplyProfile(false); ApplyHardwareReadouts(); UpdateTrainingEstimate(); });
                }
                catch (Exception) { }
                finally { Interlocked.Exchange(ref hwScanRunning, 0); }
            });
        }

        protected void ApplyHardwareReadouts()
        {
            double vt = Math.Max(1,HW.VramTotalMb);
            double vpct = Math.Min(100, (HW.VramUsedMb / vt) * 100.0);
            hVramVal.Text = HW.VramTotalMb<=0?"Unavailable":Math.Round(HW.VramUsedMb, 0) + " / " + Math.Round(vt, 0) + " MB";
            WpfTheme.SetMeterPercent(hVramOuter, hVramFill, vpct);
            RailVramLbl.Text = (HW.VramUsedMb / 1024.0).ToString("F1", CultureInfo.InvariantCulture) + " / " + (vt / 1024.0).ToString("F0", CultureInfo.InvariantCulture) + "G";
            WpfTheme.SetMeterPercent(RailVramOuter, RailVramFill, vpct);

            hGpuVal.Text = HW.GpuTempC<=0?"Unavailable":HW.GpuTempC + " C / " + HW.GpuUtilPct + "%";
            hGpuSub.Text = HW.GpuName + " | Fan " + HW.GpuFan + "% | " + HW.GpuPowerW + "W";
            hCpuVal.Text = HW.CpuLoadPct + "%";
            hCpuSub.Text = HW.CpuName;
            hRamVal.Text = HW.RamUsedGb + " / " + HW.RamTotalGb + " GB";
            WpfTheme.SetMeterPercent(hRamOuter, hRamFill, HW.RamTotalGb > 0 ? (HW.RamUsedGb / HW.RamTotalGb) * 100.0 : 0);

            hRecLbl.Text = "Detected: " + HW.GpuName + " (" + HW.GpuVendor + ")  |  Backend: " + HW.RecommendedBackend.ToUpperInvariant() + "  |  Recommended: " + HW.RecommendedTier;
            bool engOk = !string.IsNullOrEmpty(LlamaEngine.FindLlamaServerExe());
            RailLed.SetResourceReference(Border.BackgroundProperty, engOk ? "OkBrush" : "BanBrush");
            RailStatusLbl.Text = LlamaEngine.IsServerOnline() ? "llama.cpp LIVE" : (engOk ? "llama.cpp Ready" : "Install Engine");
        }

        private void RunTensorBenchmarkInto(TextBox targetBox)
        {
            targetBox.Text = "Running real PyTorch CUDA FP16 / BF16 / FP32 Tensor Core benchmark (takes ~10 seconds)...\r\n";
            ThreadPool.QueueUserWorkItem(new WaitCallback(delegate(object st)
            {
                string res = TensorTest.RunTensorBenchmark();
                Ui(delegate() { targetBox.AppendText(res + "\r\n"); targetBox.ScrollToEnd(); });
            }));
        }

        // =============================================================
        private void BuildDiagnostics(){
            var body=new StackPanel{Margin=new Thickness(12,8,12,8)};
            var detail=Label71("",16,"InkBrush",false);
            var results=WpfTheme.ConsoleBox(270);
            var scan=Tab71("Refresh device details",delegate{RefreshHardwareAsync();});
            var test=DashboardButton("Run tensor benchmark",delegate{RunTensorBenchmarkInto(results);},true);
            var group=new WrapPanel{Margin=new Thickness(0,18,0,18)};
            group.Children.Add(test);group.Children.Add(scan);
            body.Children.Add(detail);body.Children.Add(group);body.Children.Add(results);
            results.Text="Run the benchmark to measure supported tensor operations. This uses the trainer environment.";
            diagnosticsSummary=detail;
            RegisterModule("10",new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        }
        private TextBlock diagnosticsSummary;

        // 11 GITHUB RELEASES AUTO-UPDATER
        // =============================================================
        private bool CheckingReleases;
        private DateTime NextReleaseCheckUtc;

        private void CheckReleases(bool manual)
        {
            if (Program.DesignPreview)
            {
                if (manual) upLogBox.Text = "This is a local design preview. Updates are available in the installed version of LMT.";
                return;
            }
            if(CheckingReleases||downloading)return;
            if(DateTime.UtcNow<NextReleaseCheckUtc){upLogBox.Text="GitHub request limit reached. Retry after "+NextReleaseCheckUtc.ToLocalTime().ToShortTimeString();return;}
            upInstallBtn.IsEnabled=false;
            string repo = AutoUpdater.GetConfiguredRepo();
            CheckingReleases = true;
            if (manual) upLogBox.Text = "Checking GitHub Releases...";
            ThreadPool.QueueUserWorkItem(delegate
            {
                UpdateCheckResult result = AutoUpdater.CheckGitHubReleases(repo);
                Ui(delegate
                {
                    CheckingReleases = false;
                    NextReleaseCheckUtc = result.RetryAfterUtc;
                    if (repo != AutoUpdater.GetConfiguredRepo()) return;
                    pendingRelease=result;
                    upInstallBtn.IsEnabled = result.HasUpdate;
                    NavUpdBadge.Text = result.HasUpdate ? "Update available" : "v" + Theme.AppVersion;
                    if (manual || result.HasUpdate || !string.IsNullOrEmpty(result.StatusMessage))
                        upLogBox.Text = result.StatusMessage + "\r\n\r\n" + result.ReleaseNotes;
                });
            });
        }

        private void BuildModule11Updates()
        {
            DockPanel root = new DockPanel { Margin = new Thickness(18, 14, 18, 16) };
            StackPanel top = new StackPanel();
            top.Children.Add(WpfTheme.SectionHeader("Workspace",null));

            CheckBox launchCheck = new CheckBox { Content = "Check for updates at launch and every 6 hours", IsChecked = UserSettings.CheckForUpdatesAtLaunch };
            CheckBox defaultNative = new CheckBox { Content = "Default to LMT checkpoint training (Beta, NVIDIA required)", IsChecked = UserSettings.DefaultNativeTraining };
            CheckBox warmNative = new CheckBox { Content = "Keep the selected model loaded between messages", IsChecked = UserSettings.KeepNativeModelWarm };
            TextBox datasetDefault = new TextBox { Text = UserSettings.GetPublicPairBudget(), MaxLength = 256 };
            Button saveSettings = WpfTheme.Btn("Save preferences", "PrimaryBtn");
            saveSettings.Click += delegate
            {
                string limit;
                if (!AppSettings.TryPublicPairBudget(datasetDefault.Text, out limit))
                {
                    MessageBox.Show("Enter Unlimited or a positive number with up to 256 digits.");
                    return;
                }
                UserSettings.CheckForUpdatesAtLaunch = launchCheck.IsChecked == true;
                UserSettings.PublicDatasetPairBudget = limit;
                UserSettings.DefaultNativeTraining = defaultNative.IsChecked == true;
                UserSettings.KeepNativeModelWarm = warmNative.IsChecked == true;
                try
                {
                    UserSettings.Save();
                    rPublicDatasetLimit.Text = limit;
                    cNativeRuntime.SelectedIndex = UserSettings.KeepNativeModelWarm ? 0 : 1;
                    upLogBox.AppendText("Settings saved.\r\n");
                }
                catch (Exception ex) { MessageBox.Show(ex.Message, "Could not save settings"); }
            };
            top.Children.Add(Preferences(false)); top.Children.Add(launchCheck);
            top.Children.Add(defaultNative); advancedViews.Add(defaultNative);
            top.Children.Add(warmNative);
            top.Children.Add(WpfTheme.Field("Default public pair limit", datasetDefault));
            saveSettings.HorizontalAlignment=HorizontalAlignment.Left;top.Children.Add(saveSettings);

            var updates=new StackPanel{Margin=new Thickness(28,0,0,0)};
            updates.Children.Add(WpfTheme.SectionHeader("LMT "+Theme.AppVersion,null));
            updates.Children.Add(DashboardText("Stable releases from GitHub. You decide when to install.",14,"MutedBrush",false,new Thickness(0,0,0,16)));
            var actions=new WrapPanel();
            var check=WpfTheme.Btn("Check for updates",null);
            check.Click+=delegate{CheckReleases(true);};actions.Children.Add(check);
            upInstallBtn=WpfTheme.Btn("Download and install","PrimaryBtn");upInstallBtn.Margin=new Thickness(8,0,0,0);upInstallBtn.IsEnabled=false;
            actions.Children.Add(upInstallBtn);updates.Children.Add(actions);
            upLogBox=new TextBox{IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Height=196,
                Margin=new Thickness(0,16,0,12),BorderThickness=new Thickness(0),Text="No check yet. Your models stay on this computer."};
            updates.Children.Add(upLogBox);
            var folder=Tab71("Open application data",delegate{Process.Start("explorer.exe",LlamaEngine.AppDataDir);});
            folder.HorizontalAlignment=HorizontalAlignment.Left;updates.Children.Add(folder);
            upInstallBtn.Click+=delegate{
                if(downloading||pendingRelease==null||!pendingRelease.HasUpdate)return;
                var release=pendingRelease;
                Func<bool> busy=delegate{return ForgeEngine.TrainRunning||ResearchEngine.IsRunning||ExportingOllama||cStopGenBtn.IsEnabled||ApiServerEngine.IsRunning;};
                if(busy()){upLogBox.Text="Stop active jobs, chat generation and the API server before updating.";return;}
                downloading=true;upInstallBtn.IsEnabled=false;
                ThreadPool.QueueUserWorkItem(delegate{
                    try{
                        var path=AutoUpdater.Download(release,delegate(int pct){Ui(delegate{upLogBox.Text="Downloading installer   "+pct+"%";});});
                        Ui(delegate{
                            try{
                                if(busy()||MessageBox.Show("The installer passed verification. Close LMT and install "+release.LatestVersion+"? Save any unsaved work first.","LMT update",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes){
                                    File.Delete(path);upLogBox.Text="Installation postponed. Check again when ready.";return;
                                }
                                using(var file=File.OpenRead(path)){
                                    AutoUpdater.Verify(file,release);
                                    Process.Start(path,"/CLOSEAPPLICATIONS");
                                }
                                Close();
                            }catch(Exception ex){upLogBox.Text=ex.Message;}
                        });
                    }catch(Exception ex){Ui(delegate{upLogBox.Text="Update stopped. "+ex.Message;});}
                    finally{Ui(delegate{downloading=false;upInstallBtn.IsEnabled=true;});}
                });
            };
            var interval=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromHours(6)};
            interval.Tick+=delegate{if(UserSettings.CheckForUpdatesAtLaunch)CheckReleases(false);};interval.Start();
            Closed+=delegate{interval.Stop();};
            root.Children.Add(new ScrollViewer{Content=WpfTheme.TwoCol(top,updates,20),VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
            RegisterModule("11", root);
        }


        // =============================================================
        // 12 LOCAL OPENAI-COMPATIBLE API GATEWAY
        // =============================================================
        private void BuildModule12ApiServer()
        {

            Border lBd = new Border { BorderThickness = new Thickness(0, 0, 1, 0), Padding = new Thickness(18, 14, 18, 16) };
            lBd.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
            StackPanel left = new StackPanel();
            left.Children.Add(WpfTheme.SectionHeader("Local API", null));

            TextBlock info = new TextBlock { Text = "Use your models with local apps through an OpenAI-compatible endpoint on this computer.", TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(0, 0, 0, 12) };
            info.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            left.Children.Add(info);

            apiPortBox = new TextBox { Text = "11440", FontFamily = WpfTheme.FontMono };
            apiWebChk = new CheckBox { Content = "Auto-inject Live Web Search for API requests", IsChecked = false, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 12) };
            left.Children.Add(WpfTheme.TwoCol(WpfTheme.Field("Port", apiPortBox), apiWebChk, 12));

            apiToggleBtn = WpfTheme.Btn("START LOCAL API SERVER", "PrimaryBtn"); apiToggleBtn.Padding = new Thickness(14, 10, 14, 10); apiToggleBtn.Margin = new Thickness(0, 0, 0, 10);
            apiToggleBtn.Click += new RoutedEventHandler(delegate(object s, RoutedEventArgs e)
            {
                if (ApiServerEngine.IsRunning) ApiServerEngine.Stop();
                else { int p = 11440; int.TryParse(apiPortBox.Text.Trim(), out p); ApiServerEngine.Start(p, apiWebChk.IsChecked == true, HW); }
                RefreshApiServerUi();
            });
            left.Children.Add(apiToggleBtn);

            apiStatusLbl = new TextBlock { Text = "STATUS: OFFLINE", FontFamily = WpfTheme.FontMono, FontSize = 12, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 4) };
            apiStatusLbl.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            apiReqLbl = new TextBlock { Text = "REQUESTS SERVED: 0", FontFamily = WpfTheme.FontMono, FontSize = 11, Margin = new Thickness(0, 0, 0, 12) };
            apiReqLbl.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            left.Children.Add(apiStatusLbl); left.Children.Add(apiReqLbl);

            left.Children.Add(WpfTheme.SectionHeader("Client examples", null));
            apiSnippetBox = WpfTheme.ConsoleBox(200); apiSnippetBox.Height = 230;
            apiSnippetBox.Text =
                "from openai import OpenAI\n" +
                "client = OpenAI(base_url='http://127.0.0.1:11440/v1', api_key='actu-free')\n" +
                "resp = client.chat.completions.create(\n" +
                "    model='NovaUnit01',\n" +
                "    messages=[{'role': 'user', 'content': 'Who are you?'}]\n" +
                ")\nprint(resp.choices[0].message.content)\n\n" +
                "# curl:\ncurl http://127.0.0.1:11440/v1/models";
            left.Children.Add(apiSnippetBox);
            Button cp = WpfTheme.Btn("Copy Snippet", null); cp.HorizontalAlignment = HorizontalAlignment.Left; cp.Margin = new Thickness(0, 8, 0, 0);
            cp.Click += new RoutedEventHandler(delegate(object s, RoutedEventArgs e) { try { Clipboard.SetText(apiSnippetBox.Text); } catch { } });
            left.Children.Add(cp);
            lBd.Child = left;

            DockPanel right = new DockPanel { Margin = new Thickness(18, 14, 18, 16) };
            Border rh = WpfTheme.SectionHeader("Recent requests", null); DockPanel.SetDock(rh, Dock.Top); right.Children.Add(rh);
            apiLogBox = WpfTheme.ConsoleBox(360); apiLogBox.Text = "API server idle.";
            right.Children.Add(apiLogBox);

            lBd.BorderThickness = new Thickness(0);
            RegisterTabbedWorkspace("12", new[] { "Connection settings", "Request activity" }, lBd, right);
        }

        protected void RefreshApiServerUi()
        {
            if (apiToggleBtn == null) return;
            bool on = ApiServerEngine.IsRunning;
            apiToggleBtn.Content = on ? "STOP LOCAL API SERVER" : "START LOCAL API SERVER";
            apiToggleBtn.SetResourceReference(FrameworkElement.StyleProperty, on ? "BanBtn" : "PrimaryBtn");
            apiStatusLbl.Text = on ? ("STATUS: ONLINE // http://127.0.0.1:" + ApiServerEngine.Port + "/v1") : "STATUS: OFFLINE";
            apiStatusLbl.SetResourceReference(TextBlock.ForegroundProperty, on ? "OkBrush" : "MutedBrush");
            apiReqLbl.Text = "REQUESTS SERVED: " + ApiServerEngine.RequestCount;
            NavApiBadge.Text = on ? "LIVE" : "OFF";
            NavApiBadge.SetResourceReference(TextBlock.ForegroundProperty, on ? "OkBrush" : "MutedBrush");
            string lg = ApiServerEngine.GetLog();
            if (!string.IsNullOrEmpty(lg) && apiLogBox.Text.Length != lg.Length) { apiLogBox.Text = lg; apiLogBox.ScrollToEnd(); }
        }

        // =============================================================
        // 13 MULTI-AGENT CREW & AUTONOMOUS DEBATE STUDIO
        // =============================================================
        private void BuildModule13MultiAgent()
        {
            DockPanel root = new DockPanel { Margin = new Thickness(18, 14, 18, 16) };
            StackPanel top = new StackPanel();
            top.Children.Add(WpfTheme.SectionHeader("Agent Crew", null));

            crewA1 = new ComboBox(); crewA2 = new ComboBox(); crewA3 = new ComboBox();
            crewRole1 = new TextBox { Text = "Lead Architect (Designs concrete plan & code)" };
            crewRole2 = new TextBox { Text = "Ruthless Critic (Finds every flaw, bug & edge case)" };
            crewRole3 = new TextBox { Text = "Final Synthesizer (Produces clean final deliverable)" };

            top.Children.Add(WpfTheme.ThreeCol(WpfTheme.Field("Agent 1", crewA1), WpfTheme.Field("Agent 2", crewA2), WpfTheme.Field("Agent 3 (Synthesizer)", crewA3), 10));
            top.Children.Add(WpfTheme.ThreeCol(WpfTheme.Field("Agent 1 Role", crewRole1), WpfTheme.Field("Agent 2 Role", crewRole2), WpfTheme.Field("Agent 3 Role", crewRole3), 10));

            crewMode = MakeCombo(new string[] { "Collaborative Build (Architect -> Critic -> Synthesizer)", "Head-to-Head Debate (Agent 1 vs Agent 2 -> Judge)" }, 0);
            TextBlock rdLbl;
            Grid rSl = WpfTheme.SliderRow("Discussion Rounds", 1, 4, 2, 1, " rounds", out crewRounds, out rdLbl, null);
            top.Children.Add(WpfTheme.TwoCol(WpfTheme.Field("Crew Mode", crewMode), rSl, 12));

            DockPanel pRow = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            Button expCrew = WpfTheme.Btn("Export .MD", null); expCrew.Margin = new Thickness(6, 0, 0, 0);
            expCrew.Click += new RoutedEventHandler(delegate(object s, RoutedEventArgs e)
            {
                Microsoft.Win32.SaveFileDialog sfd = new Microsoft.Win32.SaveFileDialog { FileName = "LMT_Crew_Session.md", Filter = "Markdown (*.md)|*.md" };
                if (sfd.ShowDialog() == true) File.WriteAllText(sfd.FileName, crewOutBox.Text, Encoding.UTF8);
            });
            crewRunBtn = WpfTheme.Btn("RUN MULTI-AGENT CREW", "PrimaryBtn"); crewRunBtn.Margin = new Thickness(6, 0, 0, 0);
            crewRunBtn.Click += new RoutedEventHandler(delegate(object s, RoutedEventArgs e) { RunMultiAgentCrew(); });
            DockPanel.SetDock(expCrew, Dock.Right); DockPanel.SetDock(crewRunBtn, Dock.Right);
            crewPrompt = new TextBox(); pRow.Children.Add(expCrew); pRow.Children.Add(crewRunBtn); pRow.Children.Add(crewPrompt);
            top.Children.Add(WpfTheme.Field("Task for your crew", pRow));
            DockPanel.SetDock(top, Dock.Top); root.Children.Add(top);

            crewOutBox = WpfTheme.ConsoleBox(300); crewOutBox.Text = "Give your trained AIs a hard engineering task or debate question above and click RUN MULTI-AGENT CREW.";
            root.Children.Add(crewOutBox);
            RegisterModule("13", root);
        }

        private void RunMultiAgentCrew()
        {
            string mission = crewPrompt.Text.Trim();
            if (string.IsNullOrEmpty(mission) || LoadedAgents.Count == 0) return;
            ChildAiSpec a1 = LoadedAgents[Math.Max(0, crewA1.SelectedIndex)];
            ChildAiSpec a2 = LoadedAgents[Math.Max(0, crewA2.SelectedIndex)];
            ChildAiSpec a3 = LoadedAgents[Math.Max(0, crewA3.SelectedIndex)];
            string r1 = crewRole1.Text.Trim(), r2 = crewRole2.Text.Trim(), r3 = crewRole3.Text.Trim();
            int rounds = (int)Math.Round(crewRounds.Value);
            bool debate = (crewMode.SelectedIndex == 1);

            crewRunBtn.IsEnabled = false;
            crewOutBox.Text = "=== MULTI-AGENT CREW (" + (debate ? "DEBATE" : "COLLABORATION") + ", " + rounds + " ROUNDS) ===\r\nMISSION: " + mission + "\r\n";

            Thread th = new Thread(new ThreadStart(delegate()
            {
                try
                {
                    StringBuilder transcript = new StringBuilder(); transcript.AppendLine("MISSION: " + mission);
                    for (int rd = 1; rd <= rounds; rd++)
                    {
                        Ui(delegate() { crewOutBox.AppendText("\r\n--- ROUND " + rd + " // " + a1.Name + " (" + r1 + ") ---\r\n"); crewOutBox.ScrollToEnd(); });
                        Dictionary<string, object> res1 = RunAgentOneTurn(a1, "Role: " + r1 + ". Round " + rd + "/" + rounds + ".\n\nTRANSCRIPT:\n" + transcript + "\n\nRespond concretely:");
                        string o1 = res1["reply"].ToString(); transcript.AppendLine("\n[" + a1.Name + "]:\n" + o1);
                        Ui(delegate() { crewOutBox.AppendText(o1 + "\r\n"); crewOutBox.ScrollToEnd(); });

                        Ui(delegate() { crewOutBox.AppendText("\r\n--- ROUND " + rd + " // " + a2.Name + " (" + r2 + ") ---\r\n"); crewOutBox.ScrollToEnd(); });
                        Dictionary<string, object> res2 = RunAgentOneTurn(a2, "Role: " + r2 + ". " + (debate ? "Argue forcefully against flaws." : "Critique and improve the previous proposal.") + "\n\nTRANSCRIPT:\n" + transcript + "\n\nRespond concretely:");
                        string o2 = res2["reply"].ToString(); transcript.AppendLine("\n[" + a2.Name + "]:\n" + o2);
                        Ui(delegate() { crewOutBox.AppendText(o2 + "\r\n"); crewOutBox.ScrollToEnd(); });
                    }
                    Ui(delegate() { crewOutBox.AppendText("\r\n=== FINAL SYNTHESIS // " + a3.Name + " (" + r3 + ") ===\r\n"); crewOutBox.ScrollToEnd(); });
                    Dictionary<string, object> res3 = RunAgentOneTurn(a3, "Role: " + r3 + ". Synthesize the transcript into the single best, bug-free final deliverable:\n\n" + transcript);
                    Ui(delegate() { crewOutBox.AppendText(res3["reply"].ToString() + "\r\n\r\n=== CREW SESSION COMPLETE ===\r\n"); crewOutBox.ScrollToEnd(); });
                }
                catch (Exception ex) { Ui(delegate() { crewOutBox.AppendText("\r\n[ERROR] " + ex.Message + "\r\n"); }); }
                finally { Ui(delegate() { crewRunBtn.IsEnabled = true; }); }
            }));
            th.IsBackground = true; th.Start();
        }

        // =============================================================
        // 14 UTILITY TOOLBOX (TOKEN/VRAM CALC + GGUF INSPECTOR + SCRATCHPAD)
        // =============================================================
        private void BuildModule14Toolbox()
        {

            // Left: Token Counter + VRAM Calculator + Binary GGUF Header Inspector
            Border lBd = new Border { BorderThickness = new Thickness(0, 0, 1, 0) };
            lBd.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
            ScrollViewer lSc = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(18, 14, 18, 16) };
            StackPanel left = new StackPanel();

            left.Children.Add(WpfTheme.SectionHeader("Token and GPU memory estimates", null));
            tbTokInput = new TextBox { AcceptsReturn = true, Height = 84, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            tbTokStats = new TextBlock { Text = "Tokens: ~0  |  Words: 0  |  Chars: 0", FontFamily = WpfTheme.FontMono, FontSize = 11.5, Margin = new Thickness(0, 4, 0, 10) };
            tbTokStats.SetResourceReference(TextBlock.ForegroundProperty, "SignalBrush");
            tbTokInput.TextChanged += new TextChangedEventHandler(delegate(object s, TextChangedEventArgs e)
            {
                string t = tbTokInput.Text ?? "";
                int chars = t.Length;
                int words = t.Split(new char[] { ' ', '\r', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries).Length;
                int toks = (int)Math.Ceiling(chars / 3.8);
                tbTokStats.Text = "Estimated Tokens: ~" + toks + "  |  Words: " + words + "  |  Chars: " + chars;
            });
            left.Children.Add(WpfTheme.Field("Text to count", tbTokInput));
            left.Children.Add(tbTokStats);

            tbVramParams = MakeCombo(new string[] { "0.5B", "1.5B", "3B", "4B", "7B", "8B", "14B", "32B", "70B" }, 4);
            tbVramQuant  = MakeCombo(new string[] { "Q4_K_M (4-bit)", "Q5_K_M (5-bit)", "Q6_K (6-bit)", "Q8_0 (8-bit)", "FP16 (16-bit)" }, 0);
            tbVramEst = new TextBlock { Text = "Estimated VRAM Needed: --", FontFamily = WpfTheme.FontMono, FontSize = 12, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 4, 0, 14) };
            tbVramEst.SetResourceReference(TextBlock.ForegroundProperty, "OkBrush");
            Action calcVram = delegate()
            {
                double[] pVals = new double[] { 0.5, 1.5, 3.0, 4.0, 7.0, 8.0, 14.0, 32.0, 70.0 };
                double[] bpp   = new double[] { 0.62, 0.74, 0.85, 1.08, 2.05 };
                double pB = pVals[Math.Max(0, tbVramParams.SelectedIndex)];
                double mult = bpp[Math.Max(0, tbVramQuant.SelectedIndex)];
                double vramGb = Math.Round((pB * mult) + 0.9, 2);
                double myVram = Math.Round((HW.VramTotalMb) / 1024.0, 1);
                bool fits = vramGb <= myVram;
                tbVramEst.Text = myVram<=0?"Estimate: "+vramGb+" GB. GPU memory unavailable.":"Est. VRAM (incl. 8K KV cache): ~" + vramGb + " GB   [" + (fits ? "FITS ON YOUR " + myVram + " GB GPU" : "EXCEEDS YOUR " + myVram + " GB GPU -- USE PARTIAL OFFLOAD") + "]";
                tbVramEst.SetResourceReference(TextBlock.ForegroundProperty, fits ? "OkBrush" : "WarnBrush");
            };
            tbVramParams.SelectionChanged += new SelectionChangedEventHandler(delegate(object s, SelectionChangedEventArgs e) { calcVram(); });
            tbVramQuant.SelectionChanged += new SelectionChangedEventHandler(delegate(object s, SelectionChangedEventArgs e) { calcVram(); });
            left.Children.Add(WpfTheme.TwoCol(WpfTheme.Field("Model Size", tbVramParams), WpfTheme.Field("Quantization", tbVramQuant), 10));
            left.Children.Add(tbVramEst);
            calcVram();

            left.Children.Add(WpfTheme.SectionHeader("GGUF model inspector", null));
            DockPanel gRow = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            Button gInsp = WpfTheme.Btn("Inspect", "PrimaryBtn"); gInsp.Margin = new Thickness(6, 0, 0, 0);
            gInsp.Click += new RoutedEventHandler(delegate(object s, RoutedEventArgs e) { tbGgufOut.Text = LlamaEngine.InspectGgufHeader(tbGgufPath.Text.Trim()); });
            Button gBr = WpfTheme.Btn("Browse", null); gBr.Margin = new Thickness(6, 0, 0, 0);
            gBr.Click += new RoutedEventHandler(delegate(object s, RoutedEventArgs e) { string f = PickFile("GGUF Models (*.gguf)|*.gguf"); if (!string.IsNullOrEmpty(f)) { tbGgufPath.Text = f; tbGgufOut.Text = LlamaEngine.InspectGgufHeader(f); } });
            DockPanel.SetDock(gInsp, Dock.Right); DockPanel.SetDock(gBr, Dock.Right);
            tbGgufPath = new TextBox(); gRow.Children.Add(gInsp); gRow.Children.Add(gBr); gRow.Children.Add(tbGgufPath);
            left.Children.Add(gRow);
            tbGgufOut = WpfTheme.ConsoleBox(220); tbGgufOut.Height = 230; tbGgufOut.Text = "Pick any .gguf file to inspect its binary GGUF version, tensor count, and architecture keys.";
            left.Children.Add(tbGgufOut);
            lSc.Content = left; lBd.Child = lSc;

            // Right: Standalone Python / PowerShell Scratchpad Sandbox
            DockPanel right = new DockPanel { Margin = new Thickness(18, 14, 18, 16) };
            StackPanel rTop = new StackPanel();
            StackPanel spBtns = new StackPanel { Orientation = Orientation.Horizontal };
            tbScratchLang = MakeCombo(new string[] { "Python", "PowerShell" }, 0); tbScratchLang.Width = 110; tbScratchLang.FontSize = 11; tbScratchLang.Padding = new Thickness(6, 3, 6, 3);
            Button runSc = WpfTheme.Btn("Run Script", "PrimaryBtn"); runSc.Padding = new Thickness(10, 3, 10, 3); runSc.FontSize = 11; runSc.Margin = new Thickness(6, 0, 0, 0);
            runSc.Click += new RoutedEventHandler(delegate(object s, RoutedEventArgs e)
            {
                string lang = tbScratchLang.SelectedIndex == 1 ? "powershell" : "python";
                string code = tbScratchCode.Text;
                tbScratchOut.Text = "Running " + lang + "...";
                ThreadPool.QueueUserWorkItem(new WaitCallback(delegate(object st)
                {
                    string o = RunCodeLocally(lang, code);
                    Ui(delegate() { tbScratchOut.Text = o; });
                }));
            });
            spBtns.Children.Add(tbScratchLang); spBtns.Children.Add(runSc);
            rTop.Children.Add(WpfTheme.SectionHeader("Python and PowerShell scratchpad", spBtns));
            tbScratchCode = new TextBox
            {
                AcceptsReturn = true, AcceptsTab = true, Height = 260, FontFamily = WpfTheme.FontMono, FontSize = 12,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                Text = "import os, platform\nprint('LMT Local Sandbox OK:', platform.platform())\nprint('CPU threads:', os.cpu_count())"
            };
            rTop.Children.Add(tbScratchCode);
            rTop.Children.Add(WpfTheme.SectionHeader("Scratchpad Output", null));
            DockPanel.SetDock(rTop, Dock.Top);
            right.Children.Add(rTop);
            tbScratchOut = WpfTheme.ConsoleBox(220); tbScratchOut.Text = "Click Run Script to execute locally.";
            right.Children.Add(tbScratchOut);

            lBd.BorderThickness = new Thickness(0);
            RegisterTabbedWorkspace("14", new[] { "Model tools", "Code scratchpad" }, lBd, right);
        }

        // =============================================================
        // GLOBAL LIST SYNC
        // =============================================================
        protected void RefreshAllDropdowns()
        {
            LoadedAgents = ForgeEngine.ListCreatedAis();
            ComboBox[] cbs = new ComboBox[] { cAgentCombo, aM1, aM2, aJudge, lAgentCombo, crewA1, crewA2, crewA3 };
            for (int c = 0; c < cbs.Length; c++)
            {
                ComboBox cb = cbs[c]; if (cb == null) continue;
                string prev = cb.SelectedItem != null ? cb.SelectedItem.ToString() : "";
                cb.Items.Clear();
                for (int i = 0; i < LoadedAgents.Count; i++)
                {
                    string b = !string.IsNullOrEmpty(LoadedAgents[i].LoraAdapterPath) ? " (LoRA)" : (!string.IsNullOrEmpty(LoadedAgents[i].ScratchCheckpointPath) ? " (local)" : "");
                    cb.Items.Add(LoadedAgents[i].Name + b);
                }
                if (cb.Items.Count > 0)
                {
                    int idx = cb.Items.IndexOf(prev);
                    cb.SelectedIndex = idx >= 0 ? idx : (cb == aM2 && cb.Items.Count > 1 ? 1 : 0);
                }
            }

            if(chatImport!=null){
                bool empty=LoadedAgents.Count==0;
                cAgentCombo.Visibility=empty?Visibility.Collapsed:Visibility.Visible;
                chatImport.Visibility=empty?Visibility.Visible:Visibility.Collapsed;
                if(!cStopGenBtn.IsEnabled)cSendBtn.IsEnabled=!empty;
            }
            List<FileInfo> ggufs = LlamaEngine.ListLocalGgufs();
            List<VaultLocalRow> locRows = new List<VaultLocalRow>();
            for (int i = 0; i < ggufs.Count; i++)
                locRows.Add(new VaultLocalRow { FileName = ggufs[i].Name, Size = Math.Round(ggufs[i].Length / (1024.0 * 1024.0 * 1024.0), 2) + " GB", FullPath = ggufs[i].FullName });
            if (vLocGrid != null) vLocGrid.ItemsSource = locRows;

            OnChatAgentChanged();
            RefreshSessionList();
            RefreshKnowledgeUi();
        }
    }
}
