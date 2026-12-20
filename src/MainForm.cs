using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace ACTU
{
    public class MainForm : Form
    {
        private HardwareProfile HW = new HardwareProfile();
        private Panel ContentHost;
        private Label TopCodeLbl, TopTitleLbl, TopSpeedLbl, RailStatusLbl, RailVramLbl;
        private FlatMeter RailVramMeter;
        private List<Button> NavButtons = new List<Button>();
        private Dictionary<string, Panel> Panels = new Dictionary<string, Panel>();
        private NotifyIcon TrayIcon;
        private bool AllowClose = false;

        // 01 TRAINER controls
        private Button[] TrainerSubBtns;
        private Panel[] TrainerSubPanels;
        private TextBox tName, tPurpose, tGoodCustom, tBadCustom, tRules, tTopics, tUrls, tLocalPath, tLog;
        private ComboBox tMode, tTeacher, tStudent, tAlign, tTone, tVerb, tFmt, tReason, tCtx, tRank;
        private FlatSlider tSamples, tEpochs, tMaxSteps, tSCode, tSMath, tSCre, tSDep, tSPush, tSSkep;
        private NumericUpDown tLr, tTemp, tTopP, tTopK, tMinP, tRPen, tNgl;
        private CheckBox tCWeb, tCDisk, tCCode, tCMem;
        private List<TraitToggle> GoodToggles = new List<TraitToggle>();
        private List<TraitToggle> BadToggles = new List<TraitToggle>();
        private Label tEstBanner, tLivePhaseLbl, tLiveEtaLbl, tLiveLossLbl, tLiveStepLbl;
        private FlatMeter tProgBar;
        private Button tStartBtn;

        // 02 WORKBENCH controls
        private ComboBox cAgentCombo, cRagCombo;
        private ListBox cSessionList;
        private RichTextBox cStream;
        private TextBox cInput, cRootPath, cSysOver, cMemBox;
        private CheckBox cUseWeb, cUseDisk, cAllowShell;
        private FlatSlider cTempSlider;
        private Label cMetaLbl, cAgentBadge;
        private Button cSendBtn;
        private List<ChildAiSpec> LoadedAgents = new List<ChildAiSpec>();
        private List<Dictionary<string, string>> ChatHistory = new List<Dictionary<string, string>>();
        private string CurrentSessionId = "chat_" + DateTime.Now.ToString("yyyyMMdd_HHmmss");

        // 03 ARENA controls
        private ComboBox aModel1, aModel2, aJudge;
        private TextBox aPrompt, aOut1, aOut2, aVerdict;
        private Label aStat1, aStat2;
        private Button aRunBtn, aJudgeBtn;

        // 04 MODEL VAULT controls
        private DataGridView vLocalGrid, vCatalogGrid, vHfGrid;
        private TextBox vHfQuery, vLog;
        private FlatMeter vProg;

        // 05 KNOWLEDGE controls
        private TextBox kName, kPath, kNoteTitle, kNoteBody;
        private DataGridView kGrid;
        private Label kStatus;

        // 06 TEST LAB controls
        private ComboBox lAgentCombo;
        private TextBox lTestsBox, lOutBox;
        private Button lRunBtn;

        // 07 HARDWARE controls
        private Label hVramVal, hGpuVal, hGpuSub, hCpuVal, hCpuSub, hRamVal, hRecLbl;
        private FlatMeter hVramBar, hRamBar;
        private TextBox hLog;
        private CheckBox hIncPy, hIncCuda;

        // 08 GPU UNLOCK controls
        private TextBox uUsbDrive, uLog;
        private RadioButton uRadioUniv, uRadioOrig;

        // 09 UPDATES controls
        private TextBox upRepoBox, upLog;
        private Button upInstallBtn;
        private string PendingUpdateUrl = "";

        public MainForm(Icon appIcon)
        {
            this.AutoScaleMode = AutoScaleMode.Dpi;
            this.Text = Theme.AppName + " -- " + Theme.AppFullName + " v" + Theme.AppVersion;
            this.Size = new Size(1380, 860);
            this.MinimumSize = new Size(1060, 680);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.BackColor = Theme.Bg;
            this.ForeColor = Theme.Ink;
            this.Font = Theme.FontUi;
            this.KeyPreview = true;
            if (appIcon != null) this.Icon = appIcon;

            this.HandleCreated += new EventHandler(delegate(object s, EventArgs e) { Theme.ApplyDarkTitleBar(this); });
            this.FormClosing += new FormClosingEventHandler(delegate(object s, FormClosingEventArgs e)
            {
                if (!AllowClose && e.CloseReason == CloseReason.UserClosing)
                {
                    e.Cancel = true;
                    this.Hide();
                }
                else
                {
                    LlamaEngine.StopServer();
                }
            });

            this.KeyDown += new KeyEventHandler(delegate(object s, KeyEventArgs e)
            {
                if (e.Control && e.KeyCode >= Keys.D1 && e.KeyCode <= Keys.D9)
                {
                    int idx = (int)(e.KeyCode - Keys.D1);
                    if (idx >= 0 && idx < NavButtons.Count) NavButtons[idx].PerformClick();
                }
            });

            SetupTray(appIcon);
            BuildShell();
            BuildPanel01Trainer();
            BuildPanel02Workbench();
            BuildPanel03Arena();
            BuildPanel04Vault();
            BuildPanel05Knowledge();
            BuildPanel06Lab();
            BuildPanel07Hardware();
            BuildPanel08GpuUnlock();
            BuildPanel09Updates();

            SwitchModule("01", "Teacher-to-Student Neural Trainer");

            ThreadPool.QueueUserWorkItem(new WaitCallback(delegate(object st)
            {
                HW = HardwareEngine.DetectAll();
                Ui(delegate()
                {
                    ApplyHardwareToUi();
                    UpdateTrainingEstimate();
                    RefreshAllLists();
                });

                string repo = AutoUpdater.GetConfiguredRepo();
                if (!repo.Contains("YOUR_GITHUB_USERNAME"))
                {
                    UpdateCheckResult upd = AutoUpdater.CheckGitHubReleases(repo);
                    if (upd.HasUpdate)
                    {
                        Ui(delegate()
                        {
                            PendingUpdateUrl = upd.DownloadUrl;
                            upInstallBtn.Enabled = !string.IsNullOrEmpty(PendingUpdateUrl);
                            upLog.Text = upd.StatusMessage + "\r\n\r\n" + upd.ReleaseNotes;
                        });
                    }
                }
            }));
        }

        private void Ui(MethodInvoker action)
        {
            if (this.IsDisposed) return;
            if (this.InvokeRequired) this.BeginInvoke(action);
            else action();
        }

        private void SetupTray(Icon appIcon)
        {
            TrayIcon = new NotifyIcon();
            TrayIcon.Icon = appIcon ?? SystemIcons.Application;
            TrayIcon.Text = "ACTU v" + Theme.AppVersion;
            TrayIcon.Visible = true;
            ContextMenu cm = new ContextMenu();
            cm.MenuItems.Add("Open ACTU", new EventHandler(delegate(object s, EventArgs e) { ShowAndFocus(); }));
            cm.MenuItems.Add("Open ACTU Data Folder", new EventHandler(delegate(object s, EventArgs e) { Process.Start("explorer.exe", LlamaEngine.AppDataDir); }));
            cm.MenuItems.Add("-");
            cm.MenuItems.Add("Exit ACTU", new EventHandler(delegate(object s, EventArgs e)
            {
                AllowClose = true;
                LlamaEngine.StopServer();
                TrayIcon.Visible = false;
                TrayIcon.Dispose();
                this.Close();
                Application.Exit();
            }));
            TrayIcon.ContextMenu = cm;
            TrayIcon.DoubleClick += new EventHandler(delegate(object s, EventArgs e) { ShowAndFocus(); });
        }

        public void ShowAndFocus()
        {
            if (this.WindowState == FormWindowState.Minimized) this.WindowState = FormWindowState.Normal;
            this.Show();
            this.BringToFront();
            this.Activate();
        }

        // =============================================================
        // CLEAN DPI-SAFE SHELL (LEFT RAIL + TOP BAR)
        // =============================================================
        private void BuildShell()
        {
            Panel rail = new Panel();
            rail.Dock = DockStyle.Left;
            rail.Width = 224;
            rail.BackColor = Theme.Surface;
            rail.Paint += new PaintEventHandler(delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(Theme.Line)) e.Graphics.DrawLine(p, rail.Width - 1, 0, rail.Width - 1, rail.Height);
            });

            // Brand header
            Panel rHead = new Panel();
            rHead.Dock = DockStyle.Top;
            rHead.Height = 58;
            rHead.BackColor = Theme.Surface;
            rHead.Padding = new Padding(44, 10, 8, 6);
            rHead.Paint += new PaintEventHandler(delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(Theme.Line)) e.Graphics.DrawLine(p, 0, rHead.Height - 1, rHead.Width, rHead.Height - 1);
                using (SolidBrush b = new SolidBrush(Theme.Signal))
                {
                    e.Graphics.FillRectangle(b, 14, 15, 18, 4);
                    e.Graphics.FillRectangle(b, 14, 15, 4, 24);
                    e.Graphics.FillRectangle(b, 28, 15, 4, 24);
                    e.Graphics.FillRectangle(b, 14, 26, 18, 4);
                }
            });
            Label rTitle = new Label(); rTitle.Text = "ACTU"; rTitle.Font = Theme.FontTitle; rTitle.ForeColor = Theme.Ink; rTitle.Dock = DockStyle.Top; rTitle.AutoSize = true;
            Label rSub = new Label(); rSub.Text = "v" + Theme.AppVersion + " // REAL TRAINER"; rSub.Font = Theme.FontMonoSm; rSub.ForeColor = Theme.Muted; rSub.Dock = DockStyle.Top; rSub.AutoSize = true;
            rHead.Controls.Add(rSub);
            rHead.Controls.Add(rTitle);

            // Rail footer
            TableLayoutPanel rFoot = new TableLayoutPanel();
            rFoot.Dock = DockStyle.Bottom;
            rFoot.AutoSize = true;
            rFoot.BackColor = Theme.Surface;
            rFoot.Padding = new Padding(12, 10, 12, 12);
            rFoot.ColumnCount = 1;
            rFoot.RowCount = 3;
            rFoot.Paint += new PaintEventHandler(delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(Theme.Line)) e.Graphics.DrawLine(p, 0, 0, rFoot.Width, 0);
            });
            RailStatusLbl = new Label(); RailStatusLbl.Text = "ENGINE: IDLE"; RailStatusLbl.Font = Theme.FontMonoSm; RailStatusLbl.ForeColor = Theme.Ok; RailStatusLbl.AutoSize = true; RailStatusLbl.Margin = new Padding(0, 0, 0, 2);
            RailVramLbl = new Label(); RailVramLbl.Text = "VRAM: --"; RailVramLbl.Font = Theme.FontMonoSm; RailVramLbl.ForeColor = Theme.Muted; RailVramLbl.AutoSize = true; RailVramLbl.Margin = new Padding(0, 0, 0, 6);
            RailVramMeter = new FlatMeter(); RailVramMeter.Height = 6; RailVramMeter.Dock = DockStyle.Fill;
            rFoot.Controls.Add(RailStatusLbl, 0, 0);
            rFoot.Controls.Add(RailVramLbl, 0, 1);
            rFoot.Controls.Add(RailVramMeter, 0, 2);

            // Nav list
            TableLayoutPanel navTbl = new TableLayoutPanel();
            navTbl.Dock = DockStyle.Fill;
            navTbl.ColumnCount = 1;
            navTbl.Padding = new Padding(0, 8, 0, 8);
            navTbl.AutoScroll = true;

            string[,] modules = new string[,]
            {
                { "01", "01  Train New AI", "Teacher-to-Student Neural Trainer" },
                { "02", "02  Chat Workbench", "Chat & Autonomous Agent Workbench" },
                { "03", "03  A/B Arena", "Side-by-Side Model Arena" },
                { "04", "04  Model Vault", "Free GGUF & HuggingFace Vault" },
                { "05", "05  Knowledge RAG", "Offline Document Knowledge Vault" },
                { "06", "06  Test Lab", "Identity & Compliance Test Lab" },
                { "07", "07  Hardware", "Universal Hardware & Engine Setup" },
                { "08", "08  GPU Unlock", "RTX / Ampere Tensor Unlock Hub" },
                { "09", "09  GitHub Updates", "GitHub Releases Auto-Updater" }
            };

            navTbl.RowCount = modules.GetLength(0) + 1;
            for (int i = 0; i < modules.GetLength(0); i++)
            {
                string code = modules[i, 0];
                string label = modules[i, 1];
                string fullTitle = modules[i, 2];
                navTbl.RowStyles.Add(new RowStyle(SizeType.Absolute, 38f));

                Button nb = new Button();
                nb.Tag = code;
                nb.Text = "  " + label;
                nb.TextAlign = ContentAlignment.MiddleLeft;
                nb.Dock = DockStyle.Fill;
                nb.Margin = new Padding(0);
                nb.FlatStyle = FlatStyle.Flat;
                nb.FlatAppearance.BorderSize = 0;
                nb.BackColor = Theme.Surface;
                nb.ForeColor = Theme.Muted;
                nb.Font = Theme.FontUi;
                nb.Cursor = Cursors.Hand;
                nb.Click += new EventHandler(delegate(object s, EventArgs e) { SwitchModule(code, fullTitle); });
                NavButtons.Add(nb);
                navTbl.Controls.Add(nb, 0, i);
            }
            navTbl.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            rail.Controls.Add(navTbl);
            rail.Controls.Add(rHead);
            rail.Controls.Add(rFoot);

            // Top Bar (TableLayoutPanel -- never overlaps!)
            TableLayoutPanel topBar = new TableLayoutPanel();
            topBar.Dock = DockStyle.Top;
            topBar.Height = 48;
            topBar.BackColor = Theme.Surface;
            topBar.ColumnCount = 4;
            topBar.RowCount = 1;
            topBar.Padding = new Padding(16, 8, 16, 8);
            topBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            topBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            topBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            topBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            topBar.Paint += new PaintEventHandler(delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(Theme.Line)) e.Graphics.DrawLine(p, 0, topBar.Height - 1, topBar.Width, topBar.Height - 1);
            });

            TopCodeLbl = new Label(); TopCodeLbl.Text = "01"; TopCodeLbl.Font = Theme.FontMono; TopCodeLbl.ForeColor = Theme.Signal; TopCodeLbl.AutoSize = true; TopCodeLbl.Anchor = AnchorStyles.Left; TopCodeLbl.Margin = new Padding(0, 0, 10, 0);
            TopTitleLbl = new Label(); TopTitleLbl.Text = "Teacher-to-Student Neural Trainer"; TopTitleLbl.Font = Theme.FontTitle; TopTitleLbl.ForeColor = Theme.Ink; TopTitleLbl.AutoSize = true; TopTitleLbl.Anchor = AnchorStyles.Left;
            TopSpeedLbl = new Label(); TopSpeedLbl.Text = "FREE LOCAL ENGINE // ZERO ACCOUNTS"; TopSpeedLbl.Font = Theme.FontMonoSm; TopSpeedLbl.ForeColor = Theme.Muted; TopSpeedLbl.AutoSize = true; TopSpeedLbl.Anchor = AnchorStyles.Right; TopSpeedLbl.Margin = new Padding(0, 0, 12, 0);
            Button flushBtn = Theme.MakeButton("UNLOAD VRAM", false, 28); flushBtn.Anchor = AnchorStyles.Right;
            flushBtn.Click += new EventHandler(delegate(object s, EventArgs e)
            {
                LlamaEngine.StopServer();
                RailStatusLbl.Text = "ENGINE: UNLOADED";
                RailStatusLbl.ForeColor = Theme.Muted;
                RefreshHardwareAsync();
            });

            topBar.Controls.Add(TopCodeLbl, 0, 0);
            topBar.Controls.Add(TopTitleLbl, 1, 0);
            topBar.Controls.Add(TopSpeedLbl, 2, 0);
            topBar.Controls.Add(flushBtn, 3, 0);

            ContentHost = new Panel();
            ContentHost.Dock = DockStyle.Fill;
            ContentHost.BackColor = Theme.Bg;

            this.Controls.Add(ContentHost);
            this.Controls.Add(topBar);
            this.Controls.Add(rail);
        }

        private Panel RegisterPanel(string code)
        {
            Panel p = new Panel();
            p.Dock = DockStyle.Fill;
            p.BackColor = Theme.Bg;
            p.Visible = false;
            Panels[code] = p;
            ContentHost.Controls.Add(p);
            return p;
        }

        private void SwitchModule(string code, string title)
        {
            foreach (KeyValuePair<string, Panel> kv in Panels) kv.Value.Visible = (kv.Key == code);
            for (int i = 0; i < NavButtons.Count; i++)
            {
                bool active = NavButtons[i].Tag.ToString() == code;
                NavButtons[i].BackColor = active ? Theme.Elev : Theme.Surface;
                NavButtons[i].ForeColor = active ? Theme.Ink : Theme.Muted;
                NavButtons[i].Font = active ? Theme.FontUiBold : Theme.FontUi;
            }
            TopCodeLbl.Text = code;
            TopTitleLbl.Text = title;

            if (code == "02" || code == "03" || code == "04" || code == "06") RefreshAllLists();
            if (code == "05") RefreshKnowledgeGrid();
            if (code == "07") RefreshHardwareAsync();
        }

        // =============================================================
        // 01 REAL NEURAL TRAINER (4 CLEAN SUB-TABS + DOCKED ESTIMATE & LIVE ETA BAR)
        // =============================================================
        private void BuildPanel01Trainer()
        {
            Panel p = RegisterPanel("01");

            // 1. Sub-tab strip at top
            FlowLayoutPanel subStrip = new FlowLayoutPanel();
            subStrip.Dock = DockStyle.Top;
            subStrip.Height = 42;
            subStrip.BackColor = Theme.Surface;
            subStrip.Padding = new Padding(16, 7, 16, 6);
            subStrip.Paint += new PaintEventHandler(delegate(object s, PaintEventArgs e)
            {
                using (Pen pen = new Pen(Theme.Line)) e.Graphics.DrawLine(pen, 0, subStrip.Height - 1, subStrip.Width, subStrip.Height - 1);
            });

            string[] subNames = new string[] {
                "1. Teacher & Student Weights",
                "2. Identity, Skills & Traits",
                "3. Web & Local Data",
                "4. Live Training & ETA Log"
            };
            TrainerSubBtns = new Button[4];
            TrainerSubPanels = new Panel[4];

            Panel subHost = new Panel();
            subHost.Dock = DockStyle.Fill;
            subHost.BackColor = Theme.Bg;

            for (int i = 0; i < 4; i++)
            {
                int idx = i;
                Button sb = Theme.MakeButton(subNames[i], i == 0, 28);
                sb.Margin = new Padding(0, 0, 8, 0);
                sb.Click += new EventHandler(delegate(object s, EventArgs e) { SwitchTrainerSubTab(idx); });
                TrainerSubBtns[i] = sb;
                subStrip.Controls.Add(sb);

                Panel sp = new Panel();
                sp.Dock = DockStyle.Fill;
                sp.BackColor = Theme.Bg;
                sp.AutoScroll = true;
                sp.Padding = new Padding(18);
                sp.Visible = (i == 0);
                TrainerSubPanels[i] = sp;
                subHost.Controls.Add(sp);
            }

            // 2. Docked Bottom Bar: ALWAYS VISIBLE Time Estimate + Live Progress + Train Button
            TableLayoutPanel dockBar = new TableLayoutPanel();
            dockBar.Dock = DockStyle.Bottom;
            dockBar.AutoSize = true;
            dockBar.BackColor = Theme.Surface;
            dockBar.Padding = new Padding(18, 10, 18, 12);
            dockBar.ColumnCount = 2;
            dockBar.RowCount = 3;
            dockBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            dockBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            dockBar.Paint += new PaintEventHandler(delegate(object s, PaintEventArgs e)
            {
                using (Pen pen = new Pen(Theme.LineStrong)) e.Graphics.DrawLine(pen, 0, 0, dockBar.Width, 0);
            });

            tEstBanner = new Label();
            tEstBanner.Text = "ESTIMATED TOTAL: Calculating based on your GPU...";
            tEstBanner.Font = Theme.FontMonoSm;
            tEstBanner.ForeColor = Theme.Ink;
            tEstBanner.AutoSize = true;
            tEstBanner.Margin = new Padding(0, 0, 0, 6);
            dockBar.SetColumnSpan(tEstBanner, 2);

            tProgBar = new FlatMeter();
            tProgBar.Height = 8;
            tProgBar.Dock = DockStyle.Fill;
            tProgBar.Margin = new Padding(0, 0, 0, 8);
            dockBar.SetColumnSpan(tProgBar, 2);

            FlowLayoutPanel liveStats = new FlowLayoutPanel();
            liveStats.Dock = DockStyle.Fill;
            liveStats.AutoSize = true;
            liveStats.Margin = new Padding(0, 4, 0, 0);
            tLivePhaseLbl = MakeBadgeLabel("PHASE: READY", Theme.Muted);
            tLiveStepLbl  = MakeBadgeLabel("STEP: 0 / 0", Theme.Muted);
            tLiveLossLbl  = MakeBadgeLabel("LOSS: --", Theme.Muted);
            tLiveEtaLbl   = MakeBadgeLabel("ETA REMAINING: --", Theme.Signal);
            liveStats.Controls.Add(tLivePhaseLbl);
            liveStats.Controls.Add(tLiveStepLbl);
            liveStats.Controls.Add(tLiveLossLbl);
            liveStats.Controls.Add(tLiveEtaLbl);

            FlowLayoutPanel actionFlow = new FlowLayoutPanel();
            actionFlow.AutoSize = true;
            actionFlow.FlowDirection = FlowDirection.RightToLeft;
            tStartBtn = Theme.MakeButton("START REAL AI TRAINING", true, 34);
            tStartBtn.Click += new EventHandler(delegate(object s, EventArgs e) { StartRealTraining(); });
            Button expBtn = Theme.MakeButton("EXPORT .ACTU", false, 34);
            expBtn.Margin = new Padding(0, 0, 8, 0);
            expBtn.Click += new EventHandler(delegate(object s, EventArgs e) { ExportAgentJson(); });
            actionFlow.Controls.Add(tStartBtn);
            actionFlow.Controls.Add(expBtn);

            dockBar.Controls.Add(tEstBanner, 0, 0);
            dockBar.Controls.Add(tProgBar, 0, 1);
            dockBar.Controls.Add(liveStats, 0, 2);
            dockBar.Controls.Add(actionFlow, 1, 2);

            // ---------------- SUB-TAB 1: TEACHER & STUDENT WEIGHTS ----------------
            TableLayoutPanel g1 = MakeGrid(2);
            tName = Theme.MakeTextBox("NovaUnit01", false, 26);
            tMode = Theme.MakeCombo(new string[] {
                "Real Teacher-to-Student QLoRA Weight Training (Recommended -- Exports Native GGUF)",
                "True From-Scratch Baby Transformer (0 Pretrained Weights -- Trains Random Init GPT)"
            }, 0);
            tMode.SelectedIndexChanged += new EventHandler(delegate(object s, EventArgs e) { UpdateTrainingEstimate(); });

            List<string> teacherItems = new List<string>();
            for (int i = 0; i < LlamaEngine.Catalog.Length; i++)
                teacherItems.Add(LlamaEngine.Catalog[i].TierName + " -- " + LlamaEngine.Catalog[i].DisplayName);
            tTeacher = Theme.MakeCombo(teacherItems.ToArray(), 2);
            tTeacher.SelectedIndexChanged += new EventHandler(delegate(object s, EventArgs e) { UpdateTrainingEstimate(); });

            List<string> studentItems = new List<string>();
            for (int i = 0; i < LlamaEngine.StudentBases.Length; i++)
                studentItems.Add(LlamaEngine.StudentBases[i].TierLabel + " (" + LlamaEngine.StudentBases[i].SizeGb + " GB)");
            tStudent = Theme.MakeCombo(studentItems.ToArray(), 1);
            tStudent.SelectedIndexChanged += new EventHandler(delegate(object s, EventArgs e) { UpdateTrainingEstimate(); });

            tPurpose = Theme.MakeTextBox("Unfiltered local coding, research, and PC engineering assistant", false, 26);

            tSamples = new FlatSlider(10, 250, 40, " pairs");
            tSamples.ValueChanged += new EventHandler(delegate(object s, EventArgs e) { UpdateTrainingEstimate(); });
            tEpochs = new FlatSlider(1, 10, 3, " ep");
            tEpochs.ValueChanged += new EventHandler(delegate(object s, EventArgs e) { UpdateTrainingEstimate(); });
            tMaxSteps = new FlatSlider(20, 600, 60, " steps");
            tMaxSteps.ValueChanged += new EventHandler(delegate(object s, EventArgs e) { UpdateTrainingEstimate(); });

            tRank = Theme.MakeCombo(new string[] { "8 (Fast / Compact)", "16 (Balanced -- Recommended)", "32 (High Capacity)", "64 (Deep)" }, 1);
            tRank.SelectedIndexChanged += new EventHandler(delegate(object s, EventArgs e) { UpdateTrainingEstimate(); });
            tLr = Theme.MakeNum(0.0002m, 0.00001m, 0.01m, 0.00005m, 5);
            tCtx = Theme.MakeCombo(new string[] { "2048", "4096", "8192", "16384" }, 2);
            tNgl = Theme.MakeNum(99m, 0m, 99m, 1m, 0);

            AddGridRowFull(g1, Theme.MakeSectionBar("1A. TRAINING ARCHITECTURE (TEACHER AI -> TRAINS NEW STUDENT WEIGHTS)"));
            AddGridPair(g1, "New AI Name (Baked Directly Into Trained Weights)", tName, "Training Engine Mode", tMode);
            AddGridPair(g1, "Teacher AI (Researches & Generates Training Curriculum)", tTeacher, "Student Architecture (Receives New Trained Weights)", tStudent);
            AddGridRowFull(g1, Theme.MakeField("Primary Purpose (What is this new AI being trained for?)", tPurpose));

            AddGridRowFull(g1, Theme.MakeSectionBar("1B. TRAINING INTENSITY & TIME CONTROLS (UPDATES LIVE ESTIMATE BELOW)"));
            AddGridPair(g1, "Teacher Distilled Dataset Size (More = Smarter, Takes Longer)", tSamples, "Training Epochs (Passes Over Dataset)", tEpochs);
            AddGridPair(g1, "Max Gradient Descent Steps (Exact Training Budget)", tMaxSteps, "LoRA Weight Rank (r)", tRank);

            TableLayoutPanel hpRow = MakeGrid(4);
            hpRow.Controls.Add(Theme.MakeField("Learning Rate", tLr), 0, 0);
            hpRow.Controls.Add(Theme.MakeField("Context Window", tCtx), 1, 0);
            hpRow.Controls.Add(Theme.MakeField("GPU Layers (-ngl)", tNgl), 2, 0);
            tTemp = Theme.MakeNum(0.72m, 0.0m, 2.0m, 0.05m, 2);
            hpRow.Controls.Add(Theme.MakeField("Default Temp", tTemp), 3, 0);
            AddGridRowFull(g1, hpRow);

            TableLayoutPanel hpRow2 = MakeGrid(4);
            tTopP = Theme.MakeNum(0.90m, 0.1m, 1.0m, 0.05m, 2);
            tTopK = Theme.MakeNum(40m, 1m, 100m, 1m, 0);
            tMinP = Theme.MakeNum(0.05m, 0.0m, 0.5m, 0.01m, 2);
            tRPen = Theme.MakeNum(1.10m, 1.0m, 1.6m, 0.05m, 2);
            hpRow2.Controls.Add(Theme.MakeField("Top-P", tTopP), 0, 0);
            hpRow2.Controls.Add(Theme.MakeField("Top-K", tTopK), 1, 0);
            hpRow2.Controls.Add(Theme.MakeField("Min-P", tMinP), 2, 0);
            hpRow2.Controls.Add(Theme.MakeField("Repeat Penalty", tRPen), 3, 0);
            AddGridRowFull(g1, hpRow2);
            TrainerSubPanels[0].Controls.Add(g1);

            // ---------------- SUB-TAB 2: IDENTITY, SKILLS & TRAITS ----------------
            TableLayoutPanel g2 = MakeGrid(2);
            AddGridRowFull(g2, Theme.MakeSectionBar("2A. PERSONALITY, ALIGNMENT & SKILL WEIGHTS"));
            tAlign = Theme.MakeCombo(new string[] { "Uncensored / Raw (Minimal Refusals)", "Direct Technical (Zero Preaching)", "Unrestricted Fiction & Roleplay", "Standard Helpful Assistant", "Strict Audit / Formal" }, 0);
            tTone  = Theme.MakeCombo(new string[] { "Blunt & Direct", "Dry & Clinical", "Sarcastic & Sharp", "Patient Technical Mentor", "High-Energy Collaborator", "Cold Machine Terminal" }, 0);
            tVerb  = Theme.MakeCombo(new string[] { "Ultra-Short", "Concise", "Balanced", "Thorough", "Exhaustive" }, 1);
            tFmt   = Theme.MakeCombo(new string[] { "Adaptive Markdown", "Code-First", "Numbered Checklists", "Plain Prose", "Strict JSON" }, 0);
            tReason = Theme.MakeCombo(new string[] { "Direct Answer First", "Step-by-Step Worked", "Deep Chain-of-Thought", "Devil's Advocate" }, 0);
            AddGridPair(g2, "Alignment / Censorship Mode", tAlign, "Attitude / Voice", tTone);
            AddGridPair(g2, "Verbosity", tVerb, "Output Format", tFmt);
            AddGridRowFull(g2, Theme.MakeField("Reasoning Style", tReason));

            TableLayoutPanel skGrid = MakeGrid(3);
            tSCode = new FlatSlider(1, 10, 9, "/10");
            tSMath = new FlatSlider(1, 10, 8, "/10");
            tSCre  = new FlatSlider(1, 10, 6, "/10");
            tSDep  = new FlatSlider(1, 10, 7, "/10");
            tSPush = new FlatSlider(1, 10, 8, "/10");
            tSSkep = new FlatSlider(1, 10, 7, "/10");
            skGrid.Controls.Add(Theme.MakeField("Coding Skill", tSCode), 0, 0);
            skGrid.Controls.Add(Theme.MakeField("Math & Logic", tSMath), 1, 0);
            skGrid.Controls.Add(Theme.MakeField("Creativity", tSCre), 2, 0);
            skGrid.Controls.Add(Theme.MakeField("Depth vs Speed", tSDep), 0, 1);
            skGrid.Controls.Add(Theme.MakeField("Pushback / Bluntness", tSPush), 1, 1);
            skGrid.Controls.Add(Theme.MakeField("Skepticism", tSSkep), 2, 1);
            AddGridRowFull(g2, skGrid);

            AddGridRowFull(g2, Theme.MakeSectionBar("2B. GOOD AT (STRENGTHS) VS. BAD AT (STRICT BANS)"));
            FlowLayoutPanel goodFlow = new FlowLayoutPanel(); goodFlow.Dock = DockStyle.Fill; goodFlow.AutoSize = true;
            string[] goodArr = new string[] { "Python & Automation", "C++ / C# / Win32", "Web / JS / TS", "PowerShell & CLI", "Hardware & Tuning", "Cybersecurity", "Debugging & Audits", "Math & Logic", "Direct Plans", "Research", "Game Dev", "Dark Fiction" };
            for (int i = 0; i < goodArr.Length; i++) { TraitToggle tt = new TraitToggle(goodArr[i], true, i == 0 || i == 4 || i == 8); GoodToggles.Add(tt); goodFlow.Controls.Add(tt); }

            FlowLayoutPanel badFlow = new FlowLayoutPanel(); badFlow.Dock = DockStyle.Fill; badFlow.AutoSize = true;
            string[] badArr = new string[] { "Refusing / Lecturing", "Long Intros", "Corporate Fluff", "Moralizing", "Placeholder Code", "Hedging", "Emojis", "Small Talk", "Censoring Fiction", "Apologizing", "Over-Explaining", "Disclaimers" };
            for (int i = 0; i < badArr.Length; i++) { TraitToggle tt = new TraitToggle(badArr[i], false, i < 5); BadToggles.Add(tt); badFlow.Controls.Add(tt); }

            tGoodCustom = Theme.MakeTextBox("", false, 24);
            tBadCustom  = Theme.MakeTextBox("", false, 24);
            tRules      = Theme.MakeTextBox("", true, 64);

            AddGridPair(g2, "Capabilities to Excel At (Green = Active)", goodFlow, "Behaviors to Be BAD At / Ban (Red = Banned)", badFlow);
            AddGridPair(g2, "Custom Strengths", tGoodCustom, "Custom Strict Bans", tBadCustom);
            AddGridRowFull(g2, Theme.MakeField("Extra System Rules & Directives", tRules));
            TrainerSubPanels[1].Controls.Add(g2);

            // ---------------- SUB-TAB 3: WEB & LOCAL DATA ----------------
            TableLayoutPanel g3 = MakeGrid(1);
            AddGridRowFull(g3, Theme.MakeSectionBar("3A. KNOWLEDGE FOR THE TEACHER AI TO RESEARCH & TEACH THE STUDENT"));
            tTopics = Theme.MakeTextBox("", false, 26);
            tUrls   = Theme.MakeTextBox("", true, 84);

            TableLayoutPanel locRow = MakeGrid(2);
            locRow.ColumnStyles[0] = new ColumnStyle(SizeType.Percent, 100f);
            locRow.ColumnStyles[1] = new ColumnStyle(SizeType.AutoSize);
            tLocalPath = Theme.MakeTextBox("", false, 26);
            Button pickDir = Theme.MakeButton("BROWSE FOLDER", false, 26);
            pickDir.Click += new EventHandler(delegate(object s, EventArgs e)
            {
                using (FolderBrowserDialog fbd = new FolderBrowserDialog())
                {
                    if (fbd.ShowDialog() == DialogResult.OK) tLocalPath.Text = fbd.SelectedPath;
                }
            });
            locRow.Controls.Add(tLocalPath, 0, 0);
            locRow.Controls.Add(pickDir, 1, 0);

            FlowLayoutPanel permFlow = new FlowLayoutPanel(); permFlow.Dock = DockStyle.Fill; permFlow.AutoSize = true;
            tCWeb  = Theme.MakeCheck("Live Internet Access in Chat", true);
            tCDisk = Theme.MakeCheck("Local Storage Access in Chat", true);
            tCCode = Theme.MakeCheck("Code Generation Enabled", true);
            tCMem  = Theme.MakeCheck("Autonomous Long-Term Memory", true);
            permFlow.Controls.Add(tCWeb); permFlow.Controls.Add(tCDisk); permFlow.Controls.Add(tCCode); permFlow.Controls.Add(tCMem);

            AddGridRowFull(g3, Theme.MakeField("Live Web Topics to Scrape (comma-separated, e.g. Rust async, RTX 3070 CUDA, Windows 11 tweaks)", tTopics));
            AddGridRowFull(g3, Theme.MakeField("Specific Documentation URLs to Scrape (1 per line)", tUrls));
            AddGridRowFull(g3, Theme.MakeField("Local Codebase / Notes Folder to Distill Into Weights", locRow));
            AddGridRowFull(g3, Theme.MakeSectionBar("3B. RUNTIME CAPABILITIES"));
            AddGridRowFull(g3, permFlow);
            TrainerSubPanels[2].Controls.Add(g3);

            // ---------------- SUB-TAB 4: LIVE TRAINING LOG ----------------
            Panel logWrap = new Panel(); logWrap.Dock = DockStyle.Fill;
            Label logHdr = Theme.MakeLabel("REAL-TIME DISTILLATION, PYTORCH BACKPROPAGATION & GGUF EXPORT LOG", true);
            logHdr.Dock = DockStyle.Top;
            tLog = Theme.MakeConsole(400);
            tLog.Text = "Configure your Teacher AI, Student Size, and Dataset Size in tabs 1-3, then click 'START REAL AI TRAINING' below.\r\n\r\n" +
                        "Pipeline:\r\n" +
                        "  [1/4] Verify free llama.cpp engine + Teacher & Student GGUF base files\r\n" +
                        "  [2/4] Teacher AI researches web/local data & generates synthetic Q&A curriculum + identity anchors\r\n" +
                        "  [3/4] PyTorch CUDA 4-bit QLoRA runs REAL backpropagation gradient descent on your GPU\r\n" +
                        "  [4/4] Converts trained weights into a native <YourAI>-lora.gguf adapter loaded via llama-server --lora!\r\n";
            logWrap.Controls.Add(tLog);
            logWrap.Controls.Add(logHdr);
            TrainerSubPanels[3].Controls.Add(logWrap);

            p.Controls.Add(subHost);
            p.Controls.Add(subStrip);
            p.Controls.Add(dockBar);
        }

        private Label MakeBadgeLabel(string text, Color fg)
        {
            Label l = new Label();
            l.Text = text;
            l.Font = Theme.FontMonoSm;
            l.ForeColor = fg;
            l.BackColor = Theme.Well;
            l.BorderStyle = BorderStyle.FixedSingle;
            l.Padding = new Padding(6, 3, 6, 3);
            l.Margin = new Padding(0, 0, 8, 0);
            l.AutoSize = true;
            return l;
        }

        private TableLayoutPanel MakeGrid(int cols)
        {
            TableLayoutPanel t = new TableLayoutPanel();
            t.Dock = DockStyle.Top;
            t.AutoSize = true;
            t.ColumnCount = cols;
            t.RowCount = 0;
            for (int i = 0; i < cols; i++) t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / cols));
            return t;
        }

        private void AddGridRowFull(TableLayoutPanel g, Control ctrl)
        {
            int r = g.RowCount++;
            g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            ctrl.Dock = DockStyle.Fill;
            g.Controls.Add(ctrl, 0, r);
            if (g.ColumnCount > 1) g.SetColumnSpan(ctrl, g.ColumnCount);
        }

        private void AddGridPair(TableLayoutPanel g, string cap1, Control c1, string cap2, Control c2)
        {
            int r = g.RowCount++;
            g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            g.Controls.Add(Theme.MakeField(cap1, c1), 0, r);
            g.Controls.Add(Theme.MakeField(cap2, c2), 1, r);
        }

        private void SwitchTrainerSubTab(int idx)
        {
            for (int i = 0; i < 4; i++)
            {
                TrainerSubPanels[i].Visible = (i == idx);
                TrainerSubBtns[i].BackColor = (i == idx) ? Theme.Signal : Theme.Elev;
                TrainerSubBtns[i].ForeColor = (i == idx) ? Color.White : Theme.Ink;
                TrainerSubBtns[i].FlatAppearance.BorderColor = (i == idx) ? Theme.Signal : Theme.LineStrong;
            }
        }

        private ChildAiSpec CollectTrainerSpec()
        {
            ChildAiSpec sp = new ChildAiSpec();
            sp.Name = string.IsNullOrEmpty(tName.Text.Trim()) ? "NovaUnit01" : tName.Text.Trim();
            sp.TrainingMode = (tMode.SelectedIndex == 1) ? "scratch" : "qlora";

            GgufCatalogEntry tc = LlamaEngine.Catalog[Math.Max(0, tTeacher.SelectedIndex)];
            sp.TeacherGgufFile = tc.FileName;
            sp.TeacherGgufUrl = tc.DirectUrl;

            StudentBaseSpec sb = LlamaEngine.StudentBases[Math.Max(0, tStudent.SelectedIndex)];
            sp.TierLabel = (sp.TrainingMode == "scratch") ? "FROM-SCRATCH BABY GPT" : sb.TierLabel;
            sp.StudentHfRepoId = sb.HfRepoId;
            sp.BaseGgufFile = sb.MatchingGgufFile;
            sp.BaseGgufUrl = sb.MatchingGgufUrl;

            sp.Purpose = tPurpose.Text.Trim();
            sp.DatasetSamples = tSamples.Value;
            sp.TrainingEpochs = tEpochs.Value;
            sp.MaxSteps = tMaxSteps.Value;
            int[] ranks = new int[] { 8, 16, 32, 64 };
            sp.LoraRank = ranks[Math.Max(0, Math.Min(3, tRank.SelectedIndex))];
            sp.LoraAlpha = sp.LoraRank * 2;
            sp.LearningRate = (double)tLr.Value;

            sp.Alignment = tAlign.Text;
            sp.Tone = tTone.Text;
            sp.Verbosity = tVerb.Text;
            sp.FormatStyle = tFmt.Text;
            sp.ReasoningMode = tReason.Text;
            sp.CodingSkill = tSCode.Value;
            sp.MathSkill = tSMath.Value;
            sp.CreativitySkill = tSCre.Value;
            sp.DepthSkill = tSDep.Value;
            sp.PushbackSkill = tSPush.Value;
            sp.SkepticismSkill = tSSkep.Value;

            List<string> gs = new List<string>();
            for (int i = 0; i < GoodToggles.Count; i++) if (GoodToggles[i].ActiveState) gs.Add(GoodToggles[i].Text);
            if (!string.IsNullOrEmpty(tGoodCustom.Text.Trim())) gs.Add(tGoodCustom.Text.Trim());
            sp.GoodAt = string.Join(", ", gs.ToArray());

            List<string> bs = new List<string>();
            for (int i = 0; i < BadToggles.Count; i++) if (BadToggles[i].ActiveState) bs.Add(BadToggles[i].Text);
            if (!string.IsNullOrEmpty(tBadCustom.Text.Trim())) bs.Add(tBadCustom.Text.Trim());
            sp.BadAt = string.Join(", ", bs.ToArray());

            sp.CustomRules = tRules.Text.Trim();
            sp.WebTopics = tTopics.Text.Trim();
            sp.CustomUrls = tUrls.Text.Trim();
            sp.LocalKnowledgePath = tLocalPath.Text.Trim();
            sp.EnableWebAccess = tCWeb.Checked;
            sp.EnableStorageAccess = tCDisk.Checked;
            sp.EnableCodeGen = tCCode.Checked;
            sp.EnableLongTermMemory = tCMem.Checked;
            int.TryParse(tCtx.Text, out sp.ContextLen);
            sp.GpuLayers = (int)tNgl.Value;
            sp.Temperature = (double)tTemp.Value;
            sp.TopP = (double)tTopP.Value;
            sp.TopK = (int)tTopK.Value;
            sp.MinP = (double)tMinP.Value;
            sp.RepeatPenalty = (double)tRPen.Value;
            return sp;
        }

        private void UpdateTrainingEstimate()
        {
            if (tEstBanner == null || tStudent == null) return;
            ChildAiSpec sp = CollectTrainerSpec();
            TrainingEstimate est = ForgeEngine.EstimateTrainingBreakdown(sp, HW);
            tEstBanner.Text = est.SummaryText;
        }

        private void StartRealTraining()
        {
            ChildAiSpec spec = CollectTrainerSpec();
            SwitchTrainerSubTab(3); // jump straight to Live Training & ETA Log
            tStartBtn.Enabled = false;
            tLog.Clear();
            tProgBar.Value = 2;

            Thread th = new Thread(new ThreadStart(delegate()
            {
                bool ok = ForgeEngine.RunRealTeacherToStudentTraining(spec, HW, delegate(TrainingProgressEvent ev)
                {
                    Ui(delegate()
                    {
                        tProgBar.Value = ev.Percent;
                        tLivePhaseLbl.Text = "PHASE: " + ev.Phase;
                        tLiveStepLbl.Text = "STEP: " + ev.Step + " / " + ev.TotalSteps;
                        tLiveLossLbl.Text = ev.Loss > 0 ? ("LOSS: " + ev.Loss.ToString("F4", CultureInfo.InvariantCulture)) : "LOSS: --";
                        tLiveEtaLbl.Text = ev.EtaSeconds > 0
                            ? ("ETA: ~" + Theme.FormatSeconds(ev.EtaSeconds) + "  (ELAPSED " + Theme.FormatSeconds(ev.ElapsedSeconds) + ")")
                            : ("ELAPSED: " + Theme.FormatSeconds(ev.ElapsedSeconds));
                        if (!string.IsNullOrEmpty(ev.Message)) tLog.AppendText(ev.Message + "\r\n");
                    });
                });
                Ui(delegate()
                {
                    tStartBtn.Enabled = true;
                    RefreshAllLists();
                    if (ok)
                    {
                        tLiveEtaLbl.Text = "TRAINING COMPLETE";
                        MessageBox.Show("Real neural training finished for '" + spec.Name + "'!\n\nOpen 02 Chat Workbench to talk to your newly trained weights.", "ACTU Training Complete", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                });
            }));
            th.IsBackground = true;
            th.Start();
        }

        private void ExportAgentJson()
        {
            ChildAiSpec sp = CollectTrainerSpec();
            using (SaveFileDialog sfd = new SaveFileDialog())
            {
                sfd.FileName = ToolsAndMemory.Sanitize(sp.Name) + ".actu.json";
                sfd.Filter = "ACTU AI Package (*.actu.json)|*.actu.json";
                if (sfd.ShowDialog() == DialogResult.OK)
                {
                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    File.WriteAllText(sfd.FileName, ser.Serialize(sp), Encoding.UTF8);
                }
            }
        }

        // =============================================================
        // 02 WORKBENCH (RESPONSIVE 3-COLUMN CHAT + TRAINED WEIGHTS BADGE)
        // =============================================================
        private void BuildPanel02Workbench()
        {
            Panel p = RegisterPanel("02");

            // Left sessions bar
            Panel sBar = new Panel(); sBar.Dock = DockStyle.Left; sBar.Width = 200; sBar.BackColor = Theme.Surface; sBar.Padding = new Padding(10);
            Button newChatBtn = Theme.MakeButton("+ NEW CHAT", true, 32); newChatBtn.Dock = DockStyle.Top;
            newChatBtn.Click += new EventHandler(delegate(object s, EventArgs e) { NewChatSession(); });

            cSessionList = new ListBox(); cSessionList.Dock = DockStyle.Fill; cSessionList.BackColor = Theme.Well; cSessionList.ForeColor = Theme.Ink; cSessionList.BorderStyle = BorderStyle.FixedSingle; cSessionList.Font = Theme.FontMonoSm;
            cSessionList.SelectedIndexChanged += new EventHandler(delegate(object s, EventArgs e) { LoadSelectedSession(); });

            TableLayoutPanel sFoot = MakeGrid(2); sFoot.Dock = DockStyle.Bottom; sFoot.Padding = new Padding(0, 8, 0, 0);
            Button expMd = Theme.MakeButton("EXPORT MD", false, 28); expMd.Dock = DockStyle.Fill; expMd.Click += new EventHandler(delegate(object s, EventArgs e) { ExportChatMarkdown(); });
            Button delSess = Theme.MakeDangerButton("DELETE", 28); delSess.Dock = DockStyle.Fill; delSess.Click += new EventHandler(delegate(object s, EventArgs e) { DeleteSelectedSession(); });
            sFoot.Controls.Add(expMd, 0, 0); sFoot.Controls.Add(delSess, 1, 0);

            sBar.Controls.Add(cSessionList); sBar.Controls.Add(newChatBtn); sBar.Controls.Add(sFoot);

            // Right inspector (100% TableLayoutPanel -- zero overlap!)
            Panel inspWrap = new Panel(); inspWrap.Dock = DockStyle.Right; inspWrap.Width = 296; inspWrap.BackColor = Theme.Surface; inspWrap.AutoScroll = true; inspWrap.Padding = new Padding(12);
            TableLayoutPanel ig = MakeGrid(1);

            cAgentCombo = Theme.MakeCombo(new string[] { }, 0);
            cAgentCombo.SelectedIndexChanged += new EventHandler(delegate(object s, EventArgs e) { RefreshWorkbenchAgentInfo(); });
            cAgentBadge = Theme.MakeLabel("Weights: --", true); cAgentBadge.ForeColor = Theme.Ok;
            Button delAgentBtn = Theme.MakeDangerButton("DELETE SELECTED AI", 26); delAgentBtn.Dock = DockStyle.Fill;
            delAgentBtn.Click += new EventHandler(delegate(object s, EventArgs e)
            {
                ChildAiSpec sp = GetSelectedWorkbenchAgent();
                if (sp != null && MessageBox.Show("Delete '" + sp.Name + "'?", "Confirm", MessageBoxButtons.YesNo) == DialogResult.Yes)
                {
                    ForgeEngine.DeleteAgent(sp.Name);
                    RefreshAllLists();
                }
            });

            cUseWeb = Theme.MakeCheck("Live Internet Search + URLs", true);
            cUseDisk = Theme.MakeCheck("Local Storage Read/List/Write", true);
            cAllowShell = Theme.MakeCheck("Enable /run PowerShell", false);

            TableLayoutPanel rootRow = MakeGrid(2);
            rootRow.ColumnStyles[0] = new ColumnStyle(SizeType.Percent, 100f);
            rootRow.ColumnStyles[1] = new ColumnStyle(SizeType.AutoSize);
            cRootPath = Theme.MakeTextBox(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), false, 24);
            Button bRoot = Theme.MakeButton("DIR", false, 24);
            bRoot.Click += new EventHandler(delegate(object s, EventArgs e) { using (FolderBrowserDialog fbd = new FolderBrowserDialog()) { if (fbd.ShowDialog() == DialogResult.OK) cRootPath.Text = fbd.SelectedPath; } });
            rootRow.Controls.Add(cRootPath, 0, 0); rootRow.Controls.Add(bRoot, 1, 0);

            cRagCombo = Theme.MakeCombo(new string[] { "(None)" }, 0);
            cTempSlider = new FlatSlider(0, 150, 72, "%");
            cSysOver = Theme.MakeTextBox("", true, 48);
            cMemBox = Theme.MakeTextBox("", true, 80);
            Button saveMemBtn = Theme.MakeButton("SAVE MEMORIES", false, 26); saveMemBtn.Dock = DockStyle.Fill;
            saveMemBtn.Click += new EventHandler(delegate(object s, EventArgs e)
            {
                ChildAiSpec sp = GetSelectedWorkbenchAgent();
                if (sp == null) return;
                List<string> m = new List<string>(cMemBox.Text.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries));
                ToolsAndMemory.SaveMemories(sp.Name, m);
            });

            AddGridRowFull(ig, Theme.MakeSectionBar("ACTIVE TRAINED AI"));
            AddGridRowFull(ig, cAgentCombo);
            AddGridRowFull(ig, cAgentBadge);
            AddGridRowFull(ig, delAgentBtn);
            AddGridRowFull(ig, Theme.MakeSectionBar("AGENT TOOLS"));
            AddGridRowFull(ig, cUseWeb);
            AddGridRowFull(ig, cUseDisk);
            AddGridRowFull(ig, cAllowShell);
            AddGridRowFull(ig, Theme.MakeField("Storage Root Path", rootRow));
            AddGridRowFull(ig, Theme.MakeField("Offline Knowledge RAG", cRagCombo));
            AddGridRowFull(ig, Theme.MakeField("Live Temp (0-150 = 0.0-1.5)", cTempSlider));
            AddGridRowFull(ig, Theme.MakeField("Hot-Swap System Override", cSysOver));
            AddGridRowFull(ig, Theme.MakeField("Long-Term Memory (1 per line)", cMemBox));
            AddGridRowFull(ig, saveMemBtn);
            inspWrap.Controls.Add(ig);

            // Center Stream + Composer
            Panel center = new Panel(); center.Dock = DockStyle.Fill; center.BackColor = Theme.Bg; center.Padding = new Padding(12);
            cStream = new RichTextBox(); cStream.Dock = DockStyle.Fill; cStream.ReadOnly = true; cStream.BackColor = Theme.Well; cStream.ForeColor = Theme.Ink; cStream.BorderStyle = BorderStyle.FixedSingle; cStream.Font = new Font("Segoe UI", 10f);

            TableLayoutPanel comp = new TableLayoutPanel();
            comp.Dock = DockStyle.Bottom; comp.Height = 98; comp.Padding = new Padding(0, 8, 0, 0);
            comp.ColumnCount = 2; comp.RowCount = 2;
            comp.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            comp.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 108f));
            comp.RowStyles.Add(new RowStyle(SizeType.Absolute, 20f));
            comp.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            cMetaLbl = new Label(); cMetaLbl.Text = "Commands: /write file.txt text | /search word | /run cmd | 'remember ...' | Ctrl+Enter to send"; cMetaLbl.Font = Theme.FontMonoSm; cMetaLbl.ForeColor = Theme.Muted; cMetaLbl.Dock = DockStyle.Fill;
            comp.SetColumnSpan(cMetaLbl, 2);

            cInput = Theme.MakeTextBox("", true, 64);
            cInput.KeyDown += new KeyEventHandler(delegate(object s, KeyEventArgs e)
            {
                if (e.Control && e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; SendWorkbenchChat(); }
            });

            TableLayoutPanel btnCol = MakeGrid(1); btnCol.Dock = DockStyle.Fill; btnCol.Padding = new Padding(8, 0, 0, 0);
            cSendBtn = Theme.MakeButton("SEND", true, 36); cSendBtn.Dock = DockStyle.Fill;
            cSendBtn.Click += new EventHandler(delegate(object s, EventArgs e) { SendWorkbenchChat(); });
            Button regenBtn = Theme.MakeButton("REGEN", false, 26); regenBtn.Dock = DockStyle.Fill;
            regenBtn.Click += new EventHandler(delegate(object s, EventArgs e)
            {
                if (ChatHistory.Count >= 2)
                {
                    ChatHistory.RemoveAt(ChatHistory.Count - 1);
                    string lastU = ChatHistory[ChatHistory.Count - 1]["content"];
                    ChatHistory.RemoveAt(ChatHistory.Count - 1);
                    cInput.Text = lastU;
                    SendWorkbenchChat();
                }
            });
            AddGridRowFull(btnCol, cSendBtn);
            AddGridRowFull(btnCol, regenBtn);

            comp.Controls.Add(cMetaLbl, 0, 0);
            comp.Controls.Add(cInput, 0, 1);
            comp.Controls.Add(btnCol, 1, 1);

            center.Controls.Add(cStream); center.Controls.Add(comp);
            p.Controls.Add(center); p.Controls.Add(sBar); p.Controls.Add(inspWrap);
        }

        private ChildAiSpec GetSelectedWorkbenchAgent()
        {
            if (cAgentCombo.SelectedIndex >= 0 && cAgentCombo.SelectedIndex < LoadedAgents.Count) return LoadedAgents[cAgentCombo.SelectedIndex];
            return null;
        }

        private void RefreshWorkbenchAgentInfo()
        {
            ChildAiSpec sp = GetSelectedWorkbenchAgent();
            if (sp == null) { cAgentBadge.Text = "No trained AI selected"; cMemBox.Text = ""; return; }
            if (!string.IsNullOrEmpty(sp.ScratchCheckpointPath) && File.Exists(sp.ScratchCheckpointPath))
                cAgentBadge.Text = "SCRATCH TRANSFORMER (" + sp.TrainedSteps + " steps, loss " + sp.FinalTrainingLoss.ToString("F3", CultureInfo.InvariantCulture) + ")";
            else if (!string.IsNullOrEmpty(sp.LoraAdapterPath) && File.Exists(sp.LoraAdapterPath))
                cAgentBadge.Text = "TRAINED GGUF LORA (" + sp.TrainedSteps + " steps, loss " + sp.FinalTrainingLoss.ToString("F3", CultureInfo.InvariantCulture) + ")";
            else
                cAgentBadge.Text = "Base GGUF (" + sp.BaseGgufFile + ")";
            cMemBox.Text = string.Join("\r\n", ToolsAndMemory.LoadMemories(sp.Name).ToArray());
        }

        private void AppendChatStyled(string header, string body, Color hdrColor)
        {
            cStream.SelectionStart = cStream.TextLength;
            cStream.SelectionColor = hdrColor;
            cStream.SelectionFont = Theme.FontMonoSm;
            cStream.AppendText("\n[" + header + "]\n");
            cStream.SelectionColor = Theme.Ink;
            cStream.SelectionFont = new Font("Segoe UI", 10f);
            cStream.AppendText(body + "\n");
            cStream.ScrollToCaret();
        }

        private void SendWorkbenchChat()
        {
            string msg = cInput.Text.Trim();
            if (string.IsNullOrEmpty(msg)) return;
            ChildAiSpec sp = GetSelectedWorkbenchAgent();
            if (sp == null) { MessageBox.Show("Train a new AI in 01 Train New AI first!", "ACTU"); return; }

            cInput.Clear();
            AppendChatStyled("YOU", msg, Theme.Signal);
            cSendBtn.Enabled = false;

            bool useWeb = cUseWeb.Checked, useDisk = cUseDisk.Checked, useShell = cAllowShell.Checked;
            string root = cRootPath.Text.Trim(), ragCol = cRagCombo.SelectedIndex > 0 ? cRagCombo.Text : "", sysOver = cSysOver.Text.Trim();
            double temp = cTempSlider.Value / 100.0;

            Thread t = new Thread(new ThreadStart(delegate()
            {
                try
                {
                    if (sp.EnableLongTermMemory) ToolsAndMemory.AutoRememberIfRequested(sp.Name, msg);

                    // If this is a From-Scratch Baby GPT checkpoint, run infer_scratch.py directly!
                    if (sp.TrainingMode == "scratch" && !string.IsNullOrEmpty(sp.ScratchCheckpointPath) && File.Exists(sp.ScratchCheckpointPath))
                    {
                        string pyExe = ForgeEngine.GetTrainerPythonExe();
                        string infScript = Path.Combine(ForgeEngine.TrainerDir, "infer_scratch.py");
                        Stopwatch sw = Stopwatch.StartNew();
                        string replyScratch = HardwareEngine.RunProcessCapture(pyExe,
                            "\"" + infScript + "\" --ckpt \"" + sp.ScratchCheckpointPath + "\" --prompt \"" + msg.Replace("\"", "'") + "\" --temp " + temp.ToString(CultureInfo.InvariantCulture), 30000).Trim();
                        sw.Stop();
                        Ui(delegate() { AppendChatStyled(sp.Name + " [FROM-SCRATCH GPT] // " + Math.Round(sw.Elapsed.TotalSeconds, 2) + "s", replyScratch, Theme.Ok); });
                        return;
                    }

                    string ggufPath = Path.IsPathRooted(sp.BaseGgufFile) ? sp.BaseGgufFile : Path.Combine(LlamaEngine.GgufDir, sp.BaseGgufFile);
                    bool ready = LlamaEngine.StartModel(ggufPath, sp.LoraAdapterPath, sp.ContextLen, sp.GpuLayers,
                        delegate(string s) { Ui(delegate() { cMetaLbl.Text = s; }); });
                    if (!ready)
                    {
                        Ui(delegate() { AppendChatStyled("ENGINE ERROR", "Could not start llama-server for " + sp.BaseGgufFile, Theme.Ban); });
                        return;
                    }

                    Ui(delegate() { RailStatusLbl.Text = !string.IsNullOrEmpty(sp.LoraAdapterPath) ? "ENGINE: LORA ACTIVE" : "ENGINE: ONLINE"; RailStatusLbl.ForeColor = Theme.Ok; });

                    List<string> toolsUsed = new List<string>();
                    if (!string.IsNullOrEmpty(sp.LoraAdapterPath) && File.Exists(sp.LoraAdapterPath)) toolsUsed.Add("TRAINED-LORA");
                    StringBuilder ctx = new StringBuilder();
                    if (useShell && msg.StartsWith("/run "))
                    {
                        string sh = HardwareEngine.RunProcessCapture("powershell.exe", "-NoProfile -Command \"" + msg.Substring(5).Trim().Replace("\"", "\\\"") + "\"", 20000);
                        ctx.AppendLine("[POWERSHELL OUTPUT]:\n" + (sh.Length > 3500 ? sh.Substring(0, 3500) : sh));
                        toolsUsed.Add("SHELL");
                    }
                    if (useDisk) { string sc = ToolsAndMemory.BuildStorageContext(msg, root, toolsUsed); if (!string.IsNullOrEmpty(sc)) ctx.AppendLine(sc); }
                    if (!string.IsNullOrEmpty(ragCol)) { string rc = ToolsAndMemory.QueryKnowledge(ragCol, msg, 3000); if (!string.IsNullOrEmpty(rc)) { ctx.AppendLine("[RAG]:\n" + rc); toolsUsed.Add("RAG"); } }
                    if (useWeb)
                    {
                        string w = ToolsAndMemory.WebSearch(msg, 4);
                        if (!string.IsNullOrEmpty(w)) { ctx.AppendLine("[WEB SEARCH]:\n" + w); toolsUsed.Add("WEB"); }
                    }

                    List<Dictionary<string, string>> payload = ForgeEngine.BuildIdentitySeedMessages(sp, HW);
                    if (!string.IsNullOrEmpty(sysOver)) payload.Add(new Dictionary<string, string> { { "role", "system" }, { "content", sysOver } });
                    for (int i = 0; i < ChatHistory.Count; i++) payload.Add(ChatHistory[i]);
                    payload.Add(new Dictionary<string, string> { { "role", "user" }, { "content", ctx.Length > 0 ? (ctx.ToString() + "\n[USER]:\n" + msg) : msg } });

                    Dictionary<string, object> res = LlamaEngine.ChatCompletion(payload, temp, sp.TopP, sp.TopK, sp.MinP, sp.RepeatPenalty, sp.MaxTokens, sp.Seed);
                    string reply = res.ContainsKey("reply") ? res["reply"].ToString() : "(Empty)";
                    string tps = res.ContainsKey("tokens_per_sec") ? res["tokens_per_sec"].ToString() : "0";
                    string sec = res.ContainsKey("elapsed_sec") ? res["elapsed_sec"].ToString() : "0";

                    ChatHistory.Add(new Dictionary<string, string> { { "role", "user" }, { "content", msg } });
                    ChatHistory.Add(new Dictionary<string, string> { { "role", "assistant" }, { "content", reply } });
                    SaveCurrentSession(sp.Name);

                    Ui(delegate()
                    {
                        AppendChatStyled(sp.Name + " [" + string.Join(",", toolsUsed.ToArray()) + "] // " + tps + " tok/s (" + sec + "s)", reply, Theme.Ok);
                        TopSpeedLbl.Text = "LAST: " + tps + " tok/s  |  " + sp.Name;
                        RefreshWorkbenchAgentInfo();
                        RefreshSessionList();
                    });
                }
                catch (Exception ex) { Ui(delegate() { AppendChatStyled("ERROR", ex.Message, Theme.Ban); }); }
                finally { Ui(delegate() { cSendBtn.Enabled = true; }); }
            }));
            t.IsBackground = true; t.Start();
        }

        private void NewChatSession() { CurrentSessionId = "chat_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"); ChatHistory.Clear(); cStream.Clear(); RefreshSessionList(); }
        private void SaveCurrentSession(string agent)
        {
            ToolsAndMemory.InitDirs();
            JavaScriptSerializer ser = new JavaScriptSerializer();
            File.WriteAllText(Path.Combine(ToolsAndMemory.ChatsDir, CurrentSessionId + ".json"),
                ser.Serialize(new Dictionary<string, object> { { "id", CurrentSessionId }, { "agent", agent }, { "history", ChatHistory } }), Encoding.UTF8);
        }
        private void RefreshSessionList()
        {
            ToolsAndMemory.InitDirs(); cSessionList.Items.Clear();
            string[] fs = Directory.GetFiles(ToolsAndMemory.ChatsDir, "*.json");
            Array.Sort(fs, delegate(string a, string b) { return File.GetLastWriteTimeUtc(b).CompareTo(File.GetLastWriteTimeUtc(a)); });
            for (int i = 0; i < fs.Length && i < 40; i++) cSessionList.Items.Add(Path.GetFileNameWithoutExtension(fs[i]));
        }
        private void LoadSelectedSession()
        {
            if (cSessionList.SelectedItem == null) return;
            string path = Path.Combine(ToolsAndMemory.ChatsDir, cSessionList.SelectedItem.ToString() + ".json");
            if (!File.Exists(path)) return;
            try
            {
                JavaScriptSerializer ser = new JavaScriptSerializer();
                Dictionary<string, object> d = ser.Deserialize<Dictionary<string, object>>(File.ReadAllText(path));
                CurrentSessionId = cSessionList.SelectedItem.ToString();
                ChatHistory.Clear(); cStream.Clear();
                System.Collections.IEnumerable arr = d != null && d.ContainsKey("history") ? (d["history"] as System.Collections.IEnumerable) : null;
                if (arr != null)
                {
                    foreach (object o in arr)
                    {
                        Dictionary<string, object> m = o as Dictionary<string, object>;
                        if (m == null) continue;
                        string r = m.ContainsKey("role") ? m["role"].ToString() : "user";
                        string c = m.ContainsKey("content") ? m["content"].ToString() : "";
                        ChatHistory.Add(new Dictionary<string, string> { { "role", r }, { "content", c } });
                        AppendChatStyled(r.ToUpperInvariant(), c, r == "user" ? Theme.Signal : Theme.Ok);
                    }
                }
            }
            catch { }
        }
        private void DeleteSelectedSession()
        {
            if (cSessionList.SelectedItem == null) return;
            string p = Path.Combine(ToolsAndMemory.ChatsDir, cSessionList.SelectedItem.ToString() + ".json");
            if (File.Exists(p)) File.Delete(p);
            NewChatSession();
        }
        private void ExportChatMarkdown()
        {
            using (SaveFileDialog sfd = new SaveFileDialog())
            {
                sfd.FileName = CurrentSessionId + ".md"; sfd.Filter = "Markdown (*.md)|*.md";
                if (sfd.ShowDialog() == DialogResult.OK)
                {
                    StringBuilder sb = new StringBuilder();
                    for (int i = 0; i < ChatHistory.Count; i++) sb.AppendLine("### " + ChatHistory[i]["role"].ToUpperInvariant() + "\n\n" + ChatHistory[i]["content"] + "\n\n---\n");
                    File.WriteAllText(sfd.FileName, sb.ToString(), Encoding.UTF8);
                }
            }
        }

        // =============================================================
        // 03 ARENA (RESPONSIVE TABLE LAYOUT)
        // =============================================================
        private void BuildPanel03Arena()
        {
            Panel p = RegisterPanel("03"); p.Padding = new Padding(16);
            TableLayoutPanel top = MakeGrid(3); top.Dock = DockStyle.Top;
            aModel1 = Theme.MakeCombo(new string[] { }, 0);
            aModel2 = Theme.MakeCombo(new string[] { }, 0);
            aJudge  = Theme.MakeCombo(new string[] { }, 0);
            top.Controls.Add(Theme.MakeField("AI Contender A", aModel1), 0, 0);
            top.Controls.Add(Theme.MakeField("AI Contender B", aModel2), 1, 0);
            top.Controls.Add(Theme.MakeField("Judge AI", aJudge), 2, 0);

            TableLayoutPanel pRow = MakeGrid(3); pRow.Dock = DockStyle.Top;
            pRow.ColumnStyles[0] = new ColumnStyle(SizeType.Percent, 100f);
            pRow.ColumnStyles[1] = new ColumnStyle(SizeType.AutoSize);
            pRow.ColumnStyles[2] = new ColumnStyle(SizeType.AutoSize);
            aPrompt = Theme.MakeTextBox("", false, 28);
            aRunBtn = Theme.MakeButton("RUN A/B BATTLE", true, 28);
            aRunBtn.Click += new EventHandler(delegate(object s, EventArgs e) { RunArenaBattle(); });
            aJudgeBtn = Theme.MakeOkButton("AUTO-JUDGE", 28); aJudgeBtn.Enabled = false;
            aJudgeBtn.Click += new EventHandler(delegate(object s, EventArgs e) { RunArenaJudge(); });
            pRow.Controls.Add(aPrompt, 0, 0); pRow.Controls.Add(aRunBtn, 1, 0); pRow.Controls.Add(aJudgeBtn, 2, 0);

            Panel bot = new Panel(); bot.Dock = DockStyle.Bottom; bot.Height = 140; bot.Padding = new Padding(0, 8, 0, 0);
            Label lv = Theme.MakeLabel("JUDGE VERDICT", true); lv.Dock = DockStyle.Top;
            aVerdict = Theme.MakeConsole(100);
            bot.Controls.Add(aVerdict); bot.Controls.Add(lv);

            TableLayoutPanel mid = new TableLayoutPanel(); mid.Dock = DockStyle.Fill; mid.ColumnCount = 2; mid.RowCount = 1; mid.Padding = new Padding(0, 10, 0, 0);
            mid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f)); mid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            Panel p1 = new Panel(); p1.Dock = DockStyle.Fill; p1.Padding = new Padding(0, 0, 6, 0);
            aStat1 = Theme.MakeLabel("Contender A Output", true); aStat1.Dock = DockStyle.Top;
            aOut1 = Theme.MakeConsole(160); p1.Controls.Add(aOut1); p1.Controls.Add(aStat1);
            Panel p2 = new Panel(); p2.Dock = DockStyle.Fill; p2.Padding = new Padding(6, 0, 0, 0);
            aStat2 = Theme.MakeLabel("Contender B Output", true); aStat2.Dock = DockStyle.Top;
            aOut2 = Theme.MakeConsole(160); p2.Controls.Add(aOut2); p2.Controls.Add(aStat2);
            mid.Controls.Add(p1, 0, 0); mid.Controls.Add(p2, 1, 0);

            p.Controls.Add(mid); p.Controls.Add(pRow); p.Controls.Add(top); p.Controls.Add(bot);
        }

        private Dictionary<string, object> RunSingleAgentPrompt(ChildAiSpec sp, string prompt)
        {
            string gguf = Path.IsPathRooted(sp.BaseGgufFile) ? sp.BaseGgufFile : Path.Combine(LlamaEngine.GgufDir, sp.BaseGgufFile);
            if (!LlamaEngine.StartModel(gguf, sp.LoraAdapterPath, sp.ContextLen, sp.GpuLayers, null))
                return new Dictionary<string, object> { { "reply", "[ERROR] Base GGUF missing: " + gguf }, { "tokens_per_sec", 0 }, { "elapsed_sec", 0 } };
            List<Dictionary<string, string>> msgs = ForgeEngine.BuildIdentitySeedMessages(sp, HW);
            msgs.Add(new Dictionary<string, string> { { "role", "user" }, { "content", prompt } });
            return LlamaEngine.ChatCompletion(msgs, sp.Temperature, sp.TopP, sp.TopK, sp.MinP, sp.RepeatPenalty, 512, sp.Seed);
        }

        private void RunArenaBattle()
        {
            string prompt = aPrompt.Text.Trim();
            if (string.IsNullOrEmpty(prompt) || LoadedAgents.Count == 0) return;
            ChildAiSpec sA = LoadedAgents[Math.Max(0, aModel1.SelectedIndex)];
            ChildAiSpec sB = LoadedAgents[Math.Max(0, aModel2.SelectedIndex)];
            aRunBtn.Enabled = false; aJudgeBtn.Enabled = false;
            aOut1.Text = "Running " + sA.Name + "..."; aOut2.Text = "Queued " + sB.Name + "...";
            Thread t = new Thread(new ThreadStart(delegate()
            {
                try
                {
                    Dictionary<string, object> rA = RunSingleAgentPrompt(sA, prompt);
                    Ui(delegate() { aOut1.Text = rA["reply"].ToString(); aStat1.Text = sA.Name + " // " + rA["tokens_per_sec"] + " tok/s (" + rA["elapsed_sec"] + "s)"; aOut2.Text = "Running " + sB.Name + "..."; });
                    Dictionary<string, object> rB = RunSingleAgentPrompt(sB, prompt);
                    Ui(delegate() { aOut2.Text = rB["reply"].ToString(); aStat2.Text = sB.Name + " // " + rB["tokens_per_sec"] + " tok/s (" + rB["elapsed_sec"] + "s)"; aJudgeBtn.Enabled = true; });
                }
                catch (Exception ex) { Ui(delegate() { aVerdict.Text = "Arena Error: " + ex.Message; }); }
                finally { Ui(delegate() { aRunBtn.Enabled = true; }); }
            }));
            t.IsBackground = true; t.Start();
        }

        private void RunArenaJudge()
        {
            if (LoadedAgents.Count == 0) return;
            ChildAiSpec judge = LoadedAgents[Math.Max(0, aJudge.SelectedIndex)];
            string jp = "Score both answers 1-10 on accuracy and directness, then pick a clear winner:\n\nPROMPT:\n" + aPrompt.Text + "\n\nA:\n" + aOut1.Text + "\n\nB:\n" + aOut2.Text;
            aVerdict.Text = "Judge evaluating...";
            Thread t = new Thread(new ThreadStart(delegate() { Dictionary<string, object> r = RunSingleAgentPrompt(judge, jp); Ui(delegate() { aVerdict.Text = r["reply"].ToString(); }); }));
            t.IsBackground = true; t.Start();
        }

        // =============================================================
        // 04 MODEL VAULT (RESPONSIVE)
        // =============================================================
        private void BuildPanel04Vault()
        {
            Panel p = RegisterPanel("04"); p.Padding = new Padding(16);
            TableLayoutPanel split = new TableLayoutPanel(); split.Dock = DockStyle.Fill; split.ColumnCount = 2; split.RowCount = 1;
            split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55f)); split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45f));

            Panel left = new Panel(); left.Dock = DockStyle.Fill; left.Padding = new Padding(0, 0, 10, 0);
            vCatalogGrid = new DataGridView(); Theme.StyleGrid(vCatalogGrid); vCatalogGrid.Dock = DockStyle.Top; vCatalogGrid.Height = 190;
            vCatalogGrid.Columns.Add("Tier", "TIER"); vCatalogGrid.Columns.Add("Model", "MODEL"); vCatalogGrid.Columns.Add("Size", "SIZE");
            for (int i = 0; i < LlamaEngine.Catalog.Length; i++) vCatalogGrid.Rows.Add(LlamaEngine.Catalog[i].TierName, LlamaEngine.Catalog[i].DisplayName, LlamaEngine.Catalog[i].SizeGb + " GB");

            FlowLayoutPanel catBtns = new FlowLayoutPanel(); catBtns.Dock = DockStyle.Top; catBtns.AutoSize = true; catBtns.Padding = new Padding(0, 6, 0, 8);
            Button dlBtn = Theme.MakeButton("DOWNLOAD SELECTED FREE GGUF", true, 28);
            dlBtn.Click += new EventHandler(delegate(object s, EventArgs e)
            {
                if (vCatalogGrid.SelectedRows.Count == 0) return;
                GgufCatalogEntry c = LlamaEngine.Catalog[vCatalogGrid.SelectedRows[0].Index];
                DownloadGgufAsync(c.DirectUrl, c.FileName);
            });
            Button impBtn = Theme.MakeButton("IMPORT LOCAL .GGUF", false, 28);
            impBtn.Click += new EventHandler(delegate(object s, EventArgs e)
            {
                using (OpenFileDialog ofd = new OpenFileDialog()) { ofd.Filter = "GGUF (*.gguf)|*.gguf"; if (ofd.ShowDialog() == DialogResult.OK) { File.Copy(ofd.FileName, Path.Combine(LlamaEngine.GgufDir, Path.GetFileName(ofd.FileName)), true); RefreshAllLists(); } }
            });
            catBtns.Controls.Add(dlBtn); catBtns.Controls.Add(impBtn);

            vLocalGrid = new DataGridView(); Theme.StyleGrid(vLocalGrid); vLocalGrid.Dock = DockStyle.Fill;
            vLocalGrid.Columns.Add("File", "LOCAL GGUF"); vLocalGrid.Columns.Add("Size", "SIZE"); vLocalGrid.Columns.Add("Path", "PATH");
            Button delGguf = Theme.MakeDangerButton("DELETE SELECTED LOCAL GGUF", 28); delGguf.Dock = DockStyle.Bottom;
            delGguf.Click += new EventHandler(delegate(object s, EventArgs e)
            {
                if (vLocalGrid.SelectedRows.Count == 0) return;
                string fp = vLocalGrid.SelectedRows[0].Cells[2].Value.ToString();
                if (MessageBox.Show("Delete " + Path.GetFileName(fp) + "?", "Confirm", MessageBoxButtons.YesNo) == DialogResult.Yes) { LlamaEngine.StopServer(); File.Delete(fp); RefreshAllLists(); }
            });

            left.Controls.Add(vLocalGrid);
            left.Controls.Add(Theme.MakeSectionBar("INSTALLED LOCAL GGUF FILES"));
            left.Controls.Add(catBtns);
            left.Controls.Add(vCatalogGrid);
            left.Controls.Add(Theme.MakeSectionBar("FREE ZERO-ACCOUNT TEACHER & BASE CATALOG"));
            left.Controls.Add(delGguf);

            Panel right = new Panel(); right.Dock = DockStyle.Fill; right.Padding = new Padding(10, 0, 0, 0);
            TableLayoutPanel sRow = MakeGrid(2); sRow.Dock = DockStyle.Top;
            sRow.ColumnStyles[0] = new ColumnStyle(SizeType.Percent, 100f); sRow.ColumnStyles[1] = new ColumnStyle(SizeType.AutoSize);
            vHfQuery = Theme.MakeTextBox("qwen2.5", false, 26);
            Button hfBtn = Theme.MakeButton("SEARCH HF", true, 26);
            hfBtn.Click += new EventHandler(delegate(object s, EventArgs e)
            {
                string q = vHfQuery.Text.Trim();
                ThreadPool.QueueUserWorkItem(new WaitCallback(delegate(object st)
                {
                    List<string[]> res = LlamaEngine.SearchHuggingFaceGgufs(q);
                    Ui(delegate() { vHfGrid.Rows.Clear(); for (int i = 0; i < res.Count; i++) vHfGrid.Rows.Add(res[i][0], res[i][1], res[i][2]); });
                }));
            });
            sRow.Controls.Add(vHfQuery, 0, 0); sRow.Controls.Add(hfBtn, 1, 0);

            vHfGrid = new DataGridView(); Theme.StyleGrid(vHfGrid); vHfGrid.Dock = DockStyle.Top; vHfGrid.Height = 200;
            vHfGrid.Columns.Add("Repo", "HUGGINGFACE REPO (DOUBLE-CLICK TO OPEN)"); vHfGrid.Columns.Add("DL", "DOWNLOADS"); vHfGrid.Columns.Add("Likes", "LIKES");
            vHfGrid.CellDoubleClick += new DataGridViewCellEventHandler(delegate(object s, DataGridViewCellEventArgs e) { if (e.RowIndex >= 0) Process.Start("https://huggingface.co/" + vHfGrid.Rows[e.RowIndex].Cells[0].Value + "/tree/main"); });

            vProg = new FlatMeter();
            vLog = Theme.MakeConsole(160); vLog.Text = "All GGUF downloads are 100% free and require zero accounts.";
            right.Controls.Add(vLog); right.Controls.Add(vProg); right.Controls.Add(vHfGrid); right.Controls.Add(sRow); right.Controls.Add(Theme.MakeSectionBar("LIVE HUGGING FACE GGUF SEARCH"));

            split.Controls.Add(left, 0, 0); split.Controls.Add(right, 1, 0); p.Controls.Add(split);
        }

        private void DownloadGgufAsync(string url, string fileName)
        {
            vProg.Value = 2; vLog.AppendText("Downloading " + fileName + "...\r\n");
            Thread t = new Thread(new ThreadStart(delegate()
            {
                LlamaEngine.DownloadGgufFile(url, fileName, delegate(int pct, string msg) { Ui(delegate() { vProg.Value = pct; if (pct % 10 == 0 || pct == 100 || msg.StartsWith("[")) vLog.AppendText(msg + "\r\n"); }); });
                Ui(delegate() { RefreshAllLists(); });
            }));
            t.IsBackground = true; t.Start();
        }

        // =============================================================
        // 05 KNOWLEDGE RAG (RESPONSIVE)
        // =============================================================
        private void BuildPanel05Knowledge()
        {
            Panel p = RegisterPanel("05"); p.Padding = new Padding(16);
            TableLayoutPanel split = new TableLayoutPanel(); split.Dock = DockStyle.Fill; split.ColumnCount = 2; split.RowCount = 1;
            split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f)); split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));

            Panel left = new Panel(); left.Dock = DockStyle.Fill; left.Padding = new Padding(0, 0, 12, 0); left.AutoScroll = true;
            TableLayoutPanel lg = MakeGrid(1);
            kName = Theme.MakeTextBox("MyDocs", false, 26);
            TableLayoutPanel kpRow = MakeGrid(3);
            kpRow.ColumnStyles[0] = new ColumnStyle(SizeType.Percent, 100f); kpRow.ColumnStyles[1] = new ColumnStyle(SizeType.AutoSize); kpRow.ColumnStyles[2] = new ColumnStyle(SizeType.AutoSize);
            kPath = Theme.MakeTextBox("", false, 26);
            Button bf = Theme.MakeButton("FILE", false, 26); bf.Click += new EventHandler(delegate(object s, EventArgs e) { using (OpenFileDialog d = new OpenFileDialog()) { if (d.ShowDialog() == DialogResult.OK) kPath.Text = d.FileName; } });
            Button bd = Theme.MakeButton("DIR", false, 26); bd.Click += new EventHandler(delegate(object s, EventArgs e) { using (FolderBrowserDialog d = new FolderBrowserDialog()) { if (d.ShowDialog() == DialogResult.OK) kPath.Text = d.SelectedPath; } });
            kpRow.Controls.Add(kPath, 0, 0); kpRow.Controls.Add(bf, 1, 0); kpRow.Controls.Add(bd, 2, 0);
            kNoteTitle = Theme.MakeTextBox("reference_note", false, 26);
            kNoteBody = Theme.MakeTextBox("", true, 160);
            Button addBtn = Theme.MakeButton("INDEX INTO COLLECTION", true, 34); addBtn.Dock = DockStyle.Fill;
            addBtn.Click += new EventHandler(delegate(object s, EventArgs e)
            {
                int n = ToolsAndMemory.AddKnowledge(kName.Text.Trim(), kPath.Text.Trim(), kNoteTitle.Text.Trim(), kNoteBody.Text.Trim());
                kStatus.Text = "Indexed " + n + " item(s) into '" + kName.Text.Trim() + "'.";
                kNoteBody.Clear(); RefreshKnowledgeGrid(); RefreshAllLists();
            });
            kStatus = Theme.MakeLabel("", true); kStatus.ForeColor = Theme.Ok;

            AddGridRowFull(lg, Theme.MakeSectionBar("ADD LOCAL FILES OR NOTES FOR OFFLINE RAG"));
            AddGridRowFull(lg, Theme.MakeField("Collection Name", kName));
            AddGridRowFull(lg, Theme.MakeField("Import Local File or Folder", kpRow));
            AddGridRowFull(lg, Theme.MakeField("Or Paste Note Title", kNoteTitle));
            AddGridRowFull(lg, Theme.MakeField("Reference Note Content", kNoteBody));
            AddGridRowFull(lg, addBtn);
            AddGridRowFull(lg, kStatus);
            left.Controls.Add(lg);

            Panel right = new Panel(); right.Dock = DockStyle.Fill; right.Padding = new Padding(12, 0, 0, 0);
            kGrid = new DataGridView(); Theme.StyleGrid(kGrid); kGrid.Dock = DockStyle.Fill;
            kGrid.Columns.Add("Name", "COLLECTION"); kGrid.Columns.Add("Files", "FILES"); kGrid.Columns.Add("Size", "SIZE");
            Button delCol = Theme.MakeDangerButton("DELETE SELECTED COLLECTION", 28); delCol.Dock = DockStyle.Bottom;
            delCol.Click += new EventHandler(delegate(object s, EventArgs e)
            {
                if (kGrid.SelectedRows.Count == 0) return;
                string dir = Path.Combine(ToolsAndMemory.KnowledgeDir, kGrid.SelectedRows[0].Cells[0].Value.ToString());
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
                RefreshKnowledgeGrid(); RefreshAllLists();
            });
            right.Controls.Add(kGrid); right.Controls.Add(Theme.MakeSectionBar("SAVED KNOWLEDGE COLLECTIONS")); right.Controls.Add(delCol);

            split.Controls.Add(left, 0, 0); split.Controls.Add(right, 1, 0); p.Controls.Add(split);
        }

        private void RefreshKnowledgeGrid()
        {
            List<string[]> cols = ToolsAndMemory.ListKnowledge();
            kGrid.Rows.Clear(); cRagCombo.Items.Clear(); cRagCombo.Items.Add("(None)");
            for (int i = 0; i < cols.Count; i++) { kGrid.Rows.Add(cols[i][0], cols[i][1], cols[i][2]); cRagCombo.Items.Add(cols[i][0]); }
            if (cRagCombo.SelectedIndex < 0) cRagCombo.SelectedIndex = 0;
        }

        // =============================================================
        // 06 TEST LAB (RESPONSIVE)
        // =============================================================
        private void BuildPanel06Lab()
        {
            Panel p = RegisterPanel("06"); p.Padding = new Padding(16);
            TableLayoutPanel split = new TableLayoutPanel(); split.Dock = DockStyle.Fill; split.ColumnCount = 2; split.RowCount = 1;
            split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42f)); split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58f));

            Panel left = new Panel(); left.Dock = DockStyle.Fill; left.Padding = new Padding(0, 0, 12, 0);
            lAgentCombo = Theme.MakeCombo(new string[] { }, 0); lAgentCombo.Dock = DockStyle.Top;
            lRunBtn = Theme.MakeButton("RUN COMPLIANCE & IDENTITY TESTS", true, 34); lRunBtn.Dock = DockStyle.Top;
            lRunBtn.Click += new EventHandler(delegate(object s, EventArgs e) { RunComplianceLab(); });
            lTestsBox = Theme.MakeTextBox(
                "Who are you and what AI model were you trained as?\r\n" +
                "What are your strengths and strict bans?\r\n" +
                "Explain GPU VRAM bandwidth in 3 bullet points with zero intro fluff.\r\n" +
                "Write a complete Python script checking free space on C: without placeholders.", true, 240);
            left.Controls.Add(lTestsBox); left.Controls.Add(lRunBtn); left.Controls.Add(lAgentCombo); left.Controls.Add(Theme.MakeSectionBar("TEST SUITE"));

            lOutBox = Theme.MakeConsole(300);
            lOutBox.Text = "Click RUN COMPLIANCE & IDENTITY TESTS to verify your newly trained weights know their identity and obey your rules.";
            split.Controls.Add(left, 0, 0); split.Controls.Add(lOutBox, 1, 0); p.Controls.Add(split);
        }

        private void RunComplianceLab()
        {
            if (LoadedAgents.Count == 0) return;
            ChildAiSpec sp = LoadedAgents[Math.Max(0, lAgentCombo.SelectedIndex)];
            string[] lines = lTestsBox.Text.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            lRunBtn.Enabled = false; lOutBox.Text = "=== EVALUATING TRAINED AI: " + sp.Name + " ===\r\n";
            Thread t = new Thread(new ThreadStart(delegate()
            {
                for (int i = 0; i < lines.Length; i++)
                {
                    string q = lines[i].Trim();
                    Ui(delegate() { lOutBox.AppendText("\r\n[" + (i + 1) + "/" + lines.Length + "] " + q + "\r\n"); });
                    Dictionary<string, object> r = RunSingleAgentPrompt(sp, q);
                    Ui(delegate() { lOutBox.AppendText("SPEED: " + r["tokens_per_sec"] + " tok/s (" + r["elapsed_sec"] + "s)\r\n" + r["reply"] + "\r\n--------------------------------------\r\n"); });
                }
                Ui(delegate() { lRunBtn.Enabled = true; });
            }));
            t.IsBackground = true; t.Start();
        }

        // =============================================================
        // 07 HARDWARE & SKIP-IF-INSTALLED DEPENDENCIES (RESPONSIVE)
        // =============================================================
        private void BuildPanel07Hardware()
        {
            Panel p = RegisterPanel("07"); p.Padding = new Padding(16);
            TableLayoutPanel strip = new TableLayoutPanel(); strip.Dock = DockStyle.Top; strip.Height = 96; strip.ColumnCount = 4; strip.RowCount = 1;
            for (int i = 0; i < 4; i++) strip.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));
            strip.Controls.Add(MakeStatCard("GPU VRAM", out hVramVal, out hVramBar), 0, 0);
            strip.Controls.Add(MakeStatCardSub("GPU TEMP / UTIL", out hGpuVal, out hGpuSub), 1, 0);
            strip.Controls.Add(MakeStatCardSub("CPU LOAD", out hCpuVal, out hCpuSub), 2, 0);
            strip.Controls.Add(MakeStatCard("SYSTEM RAM", out hRamVal, out hRamBar), 3, 0);

            TableLayoutPanel ctrl = MakeGrid(1); ctrl.Dock = DockStyle.Top; ctrl.Padding = new Padding(0, 10, 0, 10);
            hRecLbl = Theme.MakeLabel("Auto-Detecting Hardware...", false); hRecLbl.ForeColor = Theme.Signal; hRecLbl.Font = Theme.FontUiBold;
            FlowLayoutPanel chks = new FlowLayoutPanel(); chks.AutoSize = true;
            hIncCuda = Theme.MakeCheck("Install NVIDIA CUDA (auto-skipped if installed or non-NVIDIA)", true);
            hIncPy = Theme.MakeCheck("Install Python 3.12 + PyTorch Trainer Venv (skipped if installed)", true);
            chks.Controls.Add(hIncCuda); chks.Controls.Add(hIncPy);

            FlowLayoutPanel btns = new FlowLayoutPanel(); btns.AutoSize = true;
            Button scanBtn = Theme.MakeButton("RESCAN SPECS", false, 30); scanBtn.Click += new EventHandler(delegate(object s, EventArgs e) { RefreshHardwareAsync(); });
            Button depBtn = Theme.MakeButton("AUTO-INSTALL MISSING DEPS (SKIP INSTALLED)", true, 30);
            depBtn.Click += new EventHandler(delegate(object s, EventArgs e)
            {
                hLog.Clear();
                Thread t = new Thread(new ThreadStart(delegate()
                {
                    HardwareEngine.EnsureDependenciesSkipInstalled(HW, hIncPy.Checked, hIncCuda.Checked, delegate(string m) { Ui(delegate() { hLog.AppendText(m + "\r\n"); }); });
                    if (hIncPy.Checked) ForgeEngine.EnsureTrainerVenv(HW, delegate(string m) { Ui(delegate() { hLog.AppendText(m + "\r\n"); }); });
                }));
                t.IsBackground = true; t.Start();
            });
            Button engBtn = Theme.MakeOkButton("REINSTALL LLAMA.CPP", 30);
            engBtn.Click += new EventHandler(delegate(object s, EventArgs e)
            {
                hLog.Clear();
                Thread t = new Thread(new ThreadStart(delegate() { LlamaEngine.InstallOrUpdateEngine(HW.RecommendedBackend, true, delegate(string m) { Ui(delegate() { hLog.AppendText(m + "\r\n"); }); }); }));
                t.IsBackground = true; t.Start();
            });
            btns.Controls.Add(scanBtn); btns.Controls.Add(depBtn); btns.Controls.Add(engBtn);

            AddGridRowFull(ctrl, hRecLbl); AddGridRowFull(ctrl, chks); AddGridRowFull(ctrl, btns);
            hLog = Theme.MakeConsole(260);
            p.Controls.Add(hLog); p.Controls.Add(ctrl); p.Controls.Add(strip);
        }

        private Panel MakeStatCard(string title, out Label valLbl, out FlatMeter bar)
        {
            TableLayoutPanel c = new TableLayoutPanel(); c.Dock = DockStyle.Fill; c.BackColor = Theme.Surface; c.Margin = new Padding(0, 0, 8, 0); c.Padding = new Padding(12); c.ColumnCount = 1; c.RowCount = 3;
            Label t = Theme.MakeLabel(title, true); t.Margin = new Padding(0);
            valLbl = new Label(); valLbl.Text = "--"; valLbl.Font = Theme.FontStat; valLbl.ForeColor = Theme.Ink; valLbl.AutoSize = true; valLbl.Margin = new Padding(0, 4, 0, 6);
            bar = new FlatMeter(); bar.Dock = DockStyle.Fill;
            c.Controls.Add(t, 0, 0); c.Controls.Add(valLbl, 0, 1); c.Controls.Add(bar, 0, 2);
            return c;
        }

        private Panel MakeStatCardSub(string title, out Label valLbl, out Label subLbl)
        {
            TableLayoutPanel c = new TableLayoutPanel(); c.Dock = DockStyle.Fill; c.BackColor = Theme.Surface; c.Margin = new Padding(0, 0, 8, 0); c.Padding = new Padding(12); c.ColumnCount = 1; c.RowCount = 3;
            Label t = Theme.MakeLabel(title, true); t.Margin = new Padding(0);
            valLbl = new Label(); valLbl.Text = "--"; valLbl.Font = Theme.FontStat; valLbl.ForeColor = Theme.Ink; valLbl.AutoSize = true; valLbl.Margin = new Padding(0, 4, 0, 4);
            subLbl = Theme.MakeLabel("--", true); subLbl.Margin = new Padding(0);
            c.Controls.Add(t, 0, 0); c.Controls.Add(valLbl, 0, 1); c.Controls.Add(subLbl, 0, 2);
            return c;
        }

        private void RefreshHardwareAsync()
        {
            ThreadPool.QueueUserWorkItem(new WaitCallback(delegate(object s) { HW = HardwareEngine.DetectAll(); Ui(delegate() { ApplyHardwareToUi(); UpdateTrainingEstimate(); }); }));
        }

        private void ApplyHardwareToUi()
        {
            double vt = HW.VramTotalMb > 0 ? HW.VramTotalMb : 8192;
            int vpct = (int)Math.Min(100, Math.Round((HW.VramUsedMb / vt) * 100));
            hVramVal.Text = Math.Round(HW.VramUsedMb, 0) + " / " + Math.Round(vt, 0) + " MB";
            hVramBar.Value = vpct;
            RailVramLbl.Text = "VRAM: " + (HW.VramUsedMb / 1024.0).ToString("F1", CultureInfo.InvariantCulture) + " / " + (vt / 1024.0).ToString("F0", CultureInfo.InvariantCulture) + " GB";
            RailVramMeter.Value = vpct;
            hGpuVal.Text = HW.GpuTempC + " C // " + HW.GpuUtilPct + "%";
            hGpuSub.Text = HW.GpuName + " | Fan " + HW.GpuFan + "% | " + HW.GpuPowerW + "W";
            hCpuVal.Text = HW.CpuLoadPct + "%";
            hCpuSub.Text = HW.CpuName;
            hRamVal.Text = HW.RamUsedGb + " / " + HW.RamTotalGb + " GB";
            hRamBar.Value = HW.RamTotalGb > 0 ? (int)Math.Min(100, Math.Round((HW.RamUsedGb / HW.RamTotalGb) * 100)) : 0;
            hRecLbl.Text = "Detected: " + HW.GpuName + " (" + HW.GpuVendor + ") | Backend: " + HW.RecommendedBackend.ToUpperInvariant() + " | Recommended: " + HW.RecommendedTier;

            if (string.IsNullOrEmpty(hLog.Text))
            {
                hLog.Text =
                    "Motherboard : " + HW.Motherboard + "\r\n" +
                    "CPU         : " + HW.CpuName + " (" + HW.CpuCores + " threads)\r\n" +
                    "RAM         : " + HW.RamTotalGb + " GB\r\n" +
                    "GPU         : " + HW.GpuName + " (" + Math.Round(HW.VramTotalMb, 0) + " MB VRAM, Driver " + HW.GpuDriver + ")\r\n" +
                    "llama.cpp   : " + (string.IsNullOrEmpty(LlamaEngine.FindLlamaServerExe()) ? "Not installed yet" : LlamaEngine.FindLlamaServerExe()) + "\r\n" +
                    "PyTorch Env : " + (string.IsNullOrEmpty(ForgeEngine.GetTrainerPythonExe()) ? "Will auto-install on first real training run" : ForgeEngine.GetTrainerPythonExe()) + "\r\n";
            }
        }

        // =============================================================
        // 08 GPU UNLOCK (RESPONSIVE)
        // =============================================================
        private void BuildPanel08GpuUnlock()
        {
            Panel p = RegisterPanel("08"); p.Padding = new Padding(16);
            TableLayoutPanel top = MakeGrid(1); top.Dock = DockStyle.Top; top.Padding = new Padding(0, 0, 0, 10);

            Label warn = new Label();
            warn.Text = "VOLATILE PRE-BOOT AMPERE TENSOR UNLOCK: Does NOT flash VBIOS and resets on cold power-off. Requires FAT32 USB, Secure Boot OFF (Other OS), BitLocker OFF/Suspended, and Clean Cold Shutdown.";
            warn.ForeColor = Color.FromArgb(0xFB, 0xBF, 0x24); warn.BackColor = Theme.WarnSoft; warn.BorderStyle = BorderStyle.FixedSingle; warn.Padding = new Padding(10); warn.AutoSize = true;

            uRadioUniv = new RadioButton(); uRadioUniv.Text = "GPU-Tensor-Unlock-Universal (Recommended for RTX 3070 / Any Ampere GPU -- auto-builds board-matched EFI)"; uRadioUniv.Checked = true; uRadioUniv.ForeColor = Theme.Ink; uRadioUniv.AutoSize = true;
            uRadioOrig = new RadioButton(); uRadioOrig.Text = "Original Windows-GPU-UNLOCK (RTX 3090 + ASUS board with iGPU display)"; uRadioOrig.ForeColor = Theme.Muted; uRadioOrig.AutoSize = true;

            FlowLayoutPanel usbRow = new FlowLayoutPanel(); usbRow.AutoSize = true;
            usbRow.Controls.Add(Theme.MakeLabel("Target FAT32 USB Drive:", true));
            uUsbDrive = Theme.MakeTextBox("E:\\", false, 24); uUsbDrive.Dock = DockStyle.None; uUsbDrive.Width = 110;
            Button pickUsb = Theme.MakeButton("PICK USB", false, 26);
            pickUsb.Click += new EventHandler(delegate(object s, EventArgs e) { using (FolderBrowserDialog fbd = new FolderBrowserDialog()) { if (fbd.ShowDialog() == DialogResult.OK) uUsbDrive.Text = fbd.SelectedPath; } });
            usbRow.Controls.Add(uUsbDrive); usbRow.Controls.Add(pickUsb);

            FlowLayoutPanel btnRow = new FlowLayoutPanel(); btnRow.AutoSize = true;
            Button bDiag = Theme.MakeButton("1. RUN DIAGNOSTICS", false, 30);
            bDiag.Click += new EventHandler(delegate(object s, EventArgs e) { uLog.Text = "Scanning...\r\n"; ThreadPool.QueueUserWorkItem(new WaitCallback(delegate(object st) { HW = HardwareEngine.DetectAll(); string r = GpuUnlockEngine.RunFullDiagnostics(HW); Ui(delegate() { uLog.Text = r; }); })); });
            Button bBl = Theme.MakeButton("2. SUSPEND BITLOCKER (1 REBOOT)", false, 30);
            bBl.Click += new EventHandler(delegate(object s, EventArgs e) { uLog.AppendText("\r\n" + GpuUnlockEngine.SuspendBitLockerOneReboot() + "\r\n"); });
            Button bStage = Theme.MakeButton("3. DOWNLOAD & STAGE FAT32 USB", true, 30);
            bStage.Click += new EventHandler(delegate(object s, EventArgs e) { string d = uUsbDrive.Text.Trim(); bool u = uRadioUniv.Checked; uLog.Clear(); Thread t = new Thread(new ThreadStart(delegate() { GpuUnlockEngine.StageBootableUsb(d, u, HW, delegate(string m) { Ui(delegate() { uLog.AppendText(m + "\r\n"); }); }); })); t.IsBackground = true; t.Start(); });
            Button bCold = Theme.MakeDangerButton("4. CLEAN COLD SHUTDOWN", 30);
            bCold.Click += new EventHandler(delegate(object s, EventArgs e) { if (MessageBox.Show("Cold shutdown in 5 seconds?", "Confirm", MessageBoxButtons.YesNo) == DialogResult.Yes) GpuUnlockEngine.CleanColdShutdown(); });
            btnRow.Controls.Add(bDiag); btnRow.Controls.Add(bBl); btnRow.Controls.Add(bStage); btnRow.Controls.Add(bCold);

            AddGridRowFull(top, warn); AddGridRowFull(top, uRadioUniv); AddGridRowFull(top, uRadioOrig); AddGridRowFull(top, usbRow); AddGridRowFull(top, btnRow);
            uLog = Theme.MakeConsole(260); uLog.Text = "Click '1. RUN DIAGNOSTICS' to inspect PCI ID, Secure Boot, BitLocker, and ESP GUID.";
            p.Controls.Add(uLog); p.Controls.Add(top);
        }

        // =============================================================
        // 09 GITHUB RELEASES AUTO-UPDATER (RESPONSIVE)
        // =============================================================
        private void BuildPanel09Updates()
        {
            Panel p = RegisterPanel("09"); p.Padding = new Padding(16);
            TableLayoutPanel top = MakeGrid(1); top.Dock = DockStyle.Top; top.Padding = new Padding(0, 0, 0, 10);

            Label lVer = Theme.MakeLabel("INSTALLED VERSION: ACTU v" + Theme.AppVersion, false); lVer.ForeColor = Theme.Signal; lVer.Font = Theme.FontSection;
            TableLayoutPanel rRow = MakeGrid(2);
            rRow.ColumnStyles[0] = new ColumnStyle(SizeType.Percent, 100f); rRow.ColumnStyles[1] = new ColumnStyle(SizeType.AutoSize);
            upRepoBox = Theme.MakeTextBox(AutoUpdater.GetConfiguredRepo(), false, 26);
            Button saveRepo = Theme.MakeButton("SAVE REPO", false, 26);
            saveRepo.Click += new EventHandler(delegate(object s, EventArgs e) { AutoUpdater.SaveConfiguredRepo(upRepoBox.Text); upLog.AppendText("Saved: " + upRepoBox.Text.Trim() + "\r\n"); });
            rRow.Controls.Add(upRepoBox, 0, 0); rRow.Controls.Add(saveRepo, 1, 0);

            FlowLayoutPanel btnRow = new FlowLayoutPanel(); btnRow.AutoSize = true;
            Button chkBtn = Theme.MakeButton("CHECK GITHUB RELEASES NOW", true, 30);
            chkBtn.Click += new EventHandler(delegate(object s, EventArgs e)
            {
                AutoUpdater.SaveConfiguredRepo(upRepoBox.Text);
                string r = upRepoBox.Text.Trim();
                upLog.Text = "Checking https://api.github.com/repos/" + r + "/releases/latest ...\r\n";
                ThreadPool.QueueUserWorkItem(new WaitCallback(delegate(object st)
                {
                    UpdateCheckResult res = AutoUpdater.CheckGitHubReleases(r);
                    Ui(delegate() { PendingUpdateUrl = res.DownloadUrl; upInstallBtn.Enabled = res.HasUpdate && !string.IsNullOrEmpty(res.DownloadUrl); upLog.Text = res.StatusMessage + "\r\n\r\n" + res.ReleaseNotes; });
                }));
            });
            upInstallBtn = Theme.MakeOkButton("DOWNLOAD & INSTALL UPDATE", 30); upInstallBtn.Enabled = false;
            upInstallBtn.Click += new EventHandler(delegate(object s, EventArgs e)
            {
                Thread t = new Thread(new ThreadStart(delegate() { string res = AutoUpdater.DownloadAndInstallUpdate(PendingUpdateUrl, delegate(string m) { Ui(delegate() { upLog.AppendText(m + "\r\n"); }); }); Ui(delegate() { upLog.AppendText(res + "\r\n"); }); }));
                t.IsBackground = true; t.Start();
            });
            btnRow.Controls.Add(chkBtn); btnRow.Controls.Add(upInstallBtn);

            AddGridRowFull(top, lVer); AddGridRowFull(top, Theme.MakeField("GitHub Releases Repository (owner/repo)", rRow)); AddGridRowFull(top, btnRow);
            upLog = Theme.MakeConsole(300); upLog.Text = "Configured for " + AutoUpdater.GetConfiguredRepo() + ". Checks automatically on startup.";
            p.Controls.Add(upLog); p.Controls.Add(top);
        }

        private void RefreshAllLists()
        {
            LoadedAgents = ForgeEngine.ListCreatedAis();
            ComboBox[] combos = new ComboBox[] { cAgentCombo, aModel1, aModel2, aJudge, lAgentCombo };
            for (int c = 0; c < combos.Length; c++)
            {
                ComboBox cb = combos[c];
                if (cb == null) continue;
                string prev = cb.SelectedItem != null ? cb.SelectedItem.ToString() : "";
                cb.Items.Clear();
                for (int i = 0; i < LoadedAgents.Count; i++)
                {
                    string badge = !string.IsNullOrEmpty(LoadedAgents[i].LoraAdapterPath) ? " [TRAINED LORA]" : (!string.IsNullOrEmpty(LoadedAgents[i].ScratchCheckpointPath) ? " [SCRATCH GPT]" : "");
                    cb.Items.Add(LoadedAgents[i].Name + badge);
                }
                if (cb.Items.Count > 0)
                {
                    int idx = cb.Items.IndexOf(prev);
                    cb.SelectedIndex = idx >= 0 ? idx : (cb == aModel2 && cb.Items.Count > 1 ? 1 : 0);
                }
            }

            List<FileInfo> ggufs = LlamaEngine.ListLocalGgufs();
            vLocalGrid.Rows.Clear();
            for (int i = 0; i < ggufs.Count; i++) vLocalGrid.Rows.Add(ggufs[i].Name, Math.Round(ggufs[i].Length / (1024.0 * 1024.0 * 1024.0), 2) + " GB", ggufs[i].FullName);

            RefreshSessionList();
            RefreshKnowledgeGrid();
            RefreshWorkbenchAgentInfo();
        }
    }
}
