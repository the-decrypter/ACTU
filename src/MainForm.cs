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

        // 01 FORGE controls
        private TextBox fName, fPurpose, fGoodCustom, fBadCustom, fRules, fTopics, fUrls, fLocalPath, fCustomUrl;
        private ComboBox fTier, fAlign, fTone, fVerb, fFmt, fReason, fCtx;
        private TrackBar fBudgetMins, fSCode, fSMath, fSCre, fSDep, fSPush, fSSkep;
        private Label fBudgetLbl;
        private CheckBox fCWeb, fCDisk, fCCode, fCMem, fCLora;
        private NumericUpDown fTemp, fTopP, fTopK, fMinP, fRPen, fNgl;
        private List<TraitToggle> GoodToggles = new List<TraitToggle>();
        private List<TraitToggle> BadToggles = new List<TraitToggle>();
        private FlatMeter fProgBar;
        private TextBox fLog;
        private Button fBuildBtn;

        // 02 WORKBENCH controls
        private ComboBox cAgentCombo, cRagCombo;
        private ListBox cSessionList;
        private RichTextBox cStream;
        private TextBox cInput, cRootPath, cSysOver, cMemBox;
        private CheckBox cUseWeb, cUseDisk, cAllowShell;
        private TrackBar cTempTrack;
        private Label cTempLbl, cMetaLbl;
        private Button cSendBtn;
        private List<ChildAiSpec> LoadedAgents = new List<ChildAiSpec>();
        private List<Dictionary<string, string>> ChatHistory = new List<Dictionary<string, string>>();
        private string CurrentSessionId = "session_" + DateTime.Now.Ticks;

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
            this.Text = Theme.AppName + " -- " + Theme.AppFullName + " v" + Theme.AppVersion;
            this.Size = new Size(1420, 880);
            this.MinimumSize = new Size(1120, 700);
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
            BuildPanel01Forge();
            BuildPanel02Workbench();
            BuildPanel03Arena();
            BuildPanel04Vault();
            BuildPanel05Knowledge();
            BuildPanel06Lab();
            BuildPanel07Hardware();
            BuildPanel08GpuUnlock();
            BuildPanel09Updates();

            SwitchModule("01", "Child AI Forge");

            // Async initial hardware scan, model list refresh & silent GitHub update check
            ThreadPool.QueueUserWorkItem(new WaitCallback(delegate(object st)
            {
                HW = HardwareEngine.DetectAll();
                Ui(delegate()
                {
                    ApplyHardwareToUi();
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
            TrayIcon.Text = "ACTU v" + Theme.AppVersion + " (AI Creation Tool for the User)";
            TrayIcon.Visible = true;
            ContextMenu cm = new ContextMenu();
            cm.MenuItems.Add("Open ACTU Workstation", new EventHandler(delegate(object s, EventArgs e) { ShowAndFocus(); }));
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
        // INDUSTRIAL SHELL (LEFT RAIL + TOP READOUT BAR)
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
            rHead.Height = 56;
            rHead.BackColor = Theme.Surface;
            rHead.Paint += new PaintEventHandler(delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(Theme.Line)) e.Graphics.DrawLine(p, 0, rHead.Height - 1, rHead.Width, rHead.Height - 1);
                // Crisp geometric ACTU anvil mark
                using (SolidBrush b = new SolidBrush(Theme.Signal))
                {
                    e.Graphics.FillRectangle(b, 14, 14, 18, 4);
                    e.Graphics.FillRectangle(b, 14, 14, 4, 24);
                    e.Graphics.FillRectangle(b, 28, 14, 4, 24);
                    e.Graphics.FillRectangle(b, 14, 25, 18, 4);
                }
            });
            Label rTitle = new Label();
            rTitle.Text = "ACTU";
            rTitle.Font = Theme.FontTitle;
            rTitle.ForeColor = Theme.Ink;
            rTitle.Location = new Point(42, 10);
            rTitle.AutoSize = true;
            Label rSub = new Label();
            rSub.Text = "AI CREATION TOOL // v" + Theme.AppVersion;
            rSub.Font = Theme.FontMonoSm;
            rSub.ForeColor = Theme.Muted;
            rSub.Location = new Point(42, 32);
            rSub.AutoSize = true;
            rHead.Controls.Add(rTitle);
            rHead.Controls.Add(rSub);

            // Rail footer (live hardware + VRAM bar)
            Panel rFoot = new Panel();
            rFoot.Dock = DockStyle.Bottom;
            rFoot.Height = 76;
            rFoot.BackColor = Theme.Surface;
            rFoot.Padding = new Padding(12, 8, 12, 8);
            rFoot.Paint += new PaintEventHandler(delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(Theme.Line)) e.Graphics.DrawLine(p, 0, 0, rFoot.Width, 0);
            });
            RailStatusLbl = new Label();
            RailStatusLbl.Text = "ENGINE: IDLE";
            RailStatusLbl.Font = Theme.FontMonoSm;
            RailStatusLbl.ForeColor = Theme.Ok;
            RailStatusLbl.Location = new Point(12, 10);
            RailStatusLbl.AutoSize = true;

            RailVramLbl = new Label();
            RailVramLbl.Text = "VRAM: --";
            RailVramLbl.Font = Theme.FontMonoSm;
            RailVramLbl.ForeColor = Theme.Muted;
            RailVramLbl.Location = new Point(12, 28);
            RailVramLbl.AutoSize = true;

            RailVramMeter = new FlatMeter();
            RailVramMeter.Location = new Point(12, 48);
            RailVramMeter.Width = 196;
            rFoot.Controls.Add(RailStatusLbl);
            rFoot.Controls.Add(RailVramLbl);
            rFoot.Controls.Add(RailVramMeter);

            // Nav buttons
            FlowLayoutPanel navFlow = new FlowLayoutPanel();
            navFlow.Dock = DockStyle.Fill;
            navFlow.FlowDirection = FlowDirection.TopDown;
            navFlow.WrapContents = false;
            navFlow.AutoScroll = true;
            navFlow.Padding = new Padding(0, 8, 0, 0);

            string[,] modules = new string[,]
            {
                { "01", "Forge -- Create AI", "Child AI Forge" },
                { "02", "Workbench -- Chat", "Chat & Autonomous Agent Workbench" },
                { "03", "Arena -- A/B Battle", "Side-by-Side Model Arena" },
                { "04", "Model Vault (Free)", "Free Local GGUF & HuggingFace Vault" },
                { "05", "Knowledge RAG", "Offline Document Knowledge Vault" },
                { "06", "Test Lab", "Automated Identity & Compliance Lab" },
                { "07", "Hardware & Engine", "Universal Hardware Auto-Detect & Engine" },
                { "08", "GPU Unlock (RTX)", "RTX / Ampere Tensor Core Unlock Hub" },
                { "09", "GitHub Updates", "Auto-Updater & GitHub Releases" }
            };

            for (int i = 0; i < modules.GetLength(0); i++)
            {
                string code = modules[i, 0];
                string label = modules[i, 1];
                string fullTitle = modules[i, 2];

                Button nb = new Button();
                nb.Tag = code;
                nb.Text = "  " + code + "   " + label;
                nb.TextAlign = ContentAlignment.MiddleLeft;
                nb.Width = 222;
                nb.Height = 36;
                nb.Margin = new Padding(0, 1, 0, 1);
                nb.FlatStyle = FlatStyle.Flat;
                nb.FlatAppearance.BorderSize = 0;
                nb.BackColor = Theme.Surface;
                nb.ForeColor = Theme.Muted;
                nb.Font = Theme.FontUi;
                nb.Cursor = Cursors.Hand;
                nb.Click += new EventHandler(delegate(object s, EventArgs e) { SwitchModule(code, fullTitle); });
                NavButtons.Add(nb);
                navFlow.Controls.Add(nb);
            }

            rail.Controls.Add(navFlow);
            rail.Controls.Add(rHead);
            rail.Controls.Add(rFoot);

            // Top bar
            Panel topBar = new Panel();
            topBar.Dock = DockStyle.Top;
            topBar.Height = 46;
            topBar.BackColor = Theme.Surface;
            topBar.Paint += new PaintEventHandler(delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(Theme.Line)) e.Graphics.DrawLine(p, 0, topBar.Height - 1, topBar.Width, topBar.Height - 1);
            });

            TopCodeLbl = new Label();
            TopCodeLbl.Text = "01";
            TopCodeLbl.Font = Theme.FontMono;
            TopCodeLbl.ForeColor = Theme.Signal;
            TopCodeLbl.Location = new Point(18, 14);
            TopCodeLbl.AutoSize = true;

            TopTitleLbl = new Label();
            TopTitleLbl.Text = "Child AI Forge";
            TopTitleLbl.Font = Theme.FontTitle;
            TopTitleLbl.ForeColor = Theme.Ink;
            TopTitleLbl.Location = new Point(46, 10);
            TopTitleLbl.AutoSize = true;

            TopSpeedLbl = new Label();
            TopSpeedLbl.Text = "LAST: -- tok/s  |  ZERO ACCOUNT / FREE ENGINE";
            TopSpeedLbl.Font = Theme.FontMonoSm;
            TopSpeedLbl.ForeColor = Theme.Muted;
            TopSpeedLbl.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            TopSpeedLbl.Location = new Point(topBar.Width - 430, 16);
            TopSpeedLbl.Width = 310;
            TopSpeedLbl.TextAlign = ContentAlignment.MiddleRight;

            Button flushBtn = Theme.MakeButton("UNLOAD VRAM", false, 104, 26);
            flushBtn.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            flushBtn.Location = new Point(topBar.Width - 116, 10);
            flushBtn.Click += new EventHandler(delegate(object s, EventArgs e)
            {
                LlamaEngine.StopServer();
                RailStatusLbl.Text = "ENGINE: UNLOADED";
                RailStatusLbl.ForeColor = Theme.Muted;
                RefreshHardwareAsync();
            });

            topBar.Controls.Add(TopCodeLbl);
            topBar.Controls.Add(TopTitleLbl);
            topBar.Controls.Add(TopSpeedLbl);
            topBar.Controls.Add(flushBtn);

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
        // 01 FORGE: CHILD AI ARCHITECT (TIME BUDGET, IDENTITY, TRAITS)
        // =============================================================
        private void BuildPanel01Forge()
        {
            Panel p = RegisterPanel("01");
            SplitContainer split = new SplitContainer();
            split.Dock = DockStyle.Fill;
            split.SplitterWidth = 4;
            split.BackColor = Theme.Line;
            split.SplitterDistance = 580;

            Panel left = new Panel(); left.Dock = DockStyle.Fill; left.BackColor = Theme.Bg; left.AutoScroll = true; left.Padding = new Padding(16);
            Panel right = new Panel(); right.Dock = DockStyle.Fill; right.BackColor = Theme.Bg; right.AutoScroll = true; right.Padding = new Padding(16);

            // LEFT PANE: Presets, Identity, Model Tier, Time Budget, Voice, Skills
            int y = 8;
            Label h1 = new Label(); h1.Text = "IDENTITY, MODEL TIER & BUILD DURATION"; h1.Font = Theme.FontSection; h1.Location = new Point(16, y); h1.AutoSize = true; left.Controls.Add(h1);
            y += 28;

            // Preset buttons
            FlowLayoutPanel preFlow = new FlowLayoutPanel();
            preFlow.Location = new Point(16, y); preFlow.Width = 530; preFlow.Height = 30;
            string[,] presets = new string[,] {
                { "Unfiltered Coder", "coder" },
                { "PC Hardware Tuner", "hw" },
                { "Deep Reasoner", "reason" },
                { "Fast Utility", "fast" }
            };
            for (int i = 0; i < presets.GetLength(0); i++)
            {
                string key = presets[i, 1];
                Button pb = Theme.MakeButton(presets[i, 0], false, 126, 26);
                pb.Click += new EventHandler(delegate(object s, EventArgs e) { ApplyPreset(key); });
                preFlow.Controls.Add(pb);
            }
            left.Controls.Add(preFlow);
            y += 36;

            Label lName = Theme.MakeFieldLabel("Child AI Name (It will know this exact name as its identity)");
            lName.Location = new Point(16, y); left.Controls.Add(lName); y += 18;
            fName = Theme.MakeTextBox("NovaUnit01", 520, false, 24); fName.Location = new Point(16, y); left.Controls.Add(fName); y += 30;

            Label lTier = Theme.MakeFieldLabel("Model Quality Tier (Like Opus / Sonnet / Haiku -- 100% Free Direct GGUF)");
            lTier.Location = new Point(16, y); left.Controls.Add(lTier); y += 18;
            List<string> tierItems = new List<string>();
            for (int i = 0; i < LlamaEngine.Catalog.Length; i++)
                tierItems.Add(LlamaEngine.Catalog[i].TierName + " -- " + LlamaEngine.Catalog[i].DisplayName + " (" + LlamaEngine.Catalog[i].SizeGb + " GB)");
            fTier = Theme.MakeCombo(tierItems.ToArray(), 520, 2); fTier.Location = new Point(16, y); left.Controls.Add(fTier); y += 30;

            Label lCustomUrl = Theme.MakeFieldLabel("Optional: Custom Local .gguf File OR Direct HuggingFace GGUF URL");
            lCustomUrl.Location = new Point(16, y); left.Controls.Add(lCustomUrl); y += 18;
            fCustomUrl = Theme.MakeTextBox("", 446, false, 24); fCustomUrl.Location = new Point(16, y); left.Controls.Add(fCustomUrl);
            Button pickGguf = Theme.MakeButton("BROWSE", false, 68, 24); pickGguf.Location = new Point(468, y);
            pickGguf.Click += new EventHandler(delegate(object s, EventArgs e)
            {
                using (OpenFileDialog ofd = new OpenFileDialog())
                {
                    ofd.Filter = "GGUF Models (*.gguf)|*.gguf|All Files|*.*";
                    if (ofd.ShowDialog() == DialogResult.OK) fCustomUrl.Text = ofd.FileName;
                }
            });
            left.Controls.Add(pickGguf); y += 32;

            // BUILD DURATION BUDGET SLIDER
            fBudgetLbl = Theme.MakeFieldLabel("Target Build & Training Duration: 5 minutes (controls web scrape + curriculum depth)");
            fBudgetLbl.ForeColor = Theme.Signal;
            fBudgetLbl.Location = new Point(16, y); left.Controls.Add(fBudgetLbl); y += 18;
            fBudgetMins = new TrackBar();
            fBudgetMins.Minimum = 1; fBudgetMins.Maximum = 60; fBudgetMins.Value = 5; fBudgetMins.TickFrequency = 5;
            fBudgetMins.Location = new Point(16, y); fBudgetMins.Width = 520; fBudgetMins.BackColor = Theme.Bg;
            fBudgetMins.ValueChanged += new EventHandler(delegate(object s, EventArgs e)
            {
                fBudgetLbl.Text = "Target Build & Training Duration: " + fBudgetMins.Value + " min (approx " + (fBudgetMins.Value * 2) + " curriculum rounds)";
            });
            left.Controls.Add(fBudgetMins); y += 44;

            Label lPurp = Theme.MakeFieldLabel("Primary Purpose (What is this AI mainly built for?)");
            lPurp.Location = new Point(16, y); left.Controls.Add(lPurp); y += 18;
            fPurpose = Theme.MakeTextBox("Unfiltered local coding, research, and PC engineering assistant", 520, false, 24);
            fPurpose.Location = new Point(16, y); left.Controls.Add(fPurpose); y += 30;

            // Alignment + Tone
            Label lAlign = Theme.MakeFieldLabel("Alignment & Filter Mode"); lAlign.Location = new Point(16, y); left.Controls.Add(lAlign);
            Label lTone = Theme.MakeFieldLabel("Attitude / Voice"); lTone.Location = new Point(280, y); left.Controls.Add(lTone);
            y += 18;
            fAlign = Theme.MakeCombo(new string[] { "Uncensored / Raw (Minimal Refusals)", "Direct Technical (Zero Preaching)", "Unrestricted Fiction & Roleplay", "Standard Helpful Assistant", "Strict Audit / Formal" }, 254, 0);
            fAlign.Location = new Point(16, y); left.Controls.Add(fAlign);
            fTone = Theme.MakeCombo(new string[] { "Blunt & Direct", "Dry & Clinical", "Sarcastic & Sharp", "Patient Technical Mentor", "High-Energy Collaborator", "Cold Machine Terminal" }, 254, 0);
            fTone.Location = new Point(280, y); left.Controls.Add(fTone);
            y += 30;

            // Verbosity + Format + Reasoning
            Label lV = Theme.MakeFieldLabel("Verbosity"); lV.Location = new Point(16, y); left.Controls.Add(lV);
            Label lF = Theme.MakeFieldLabel("Output Format"); lF.Location = new Point(190, y); left.Controls.Add(lF);
            Label lR = Theme.MakeFieldLabel("Reasoning Mode"); lR.Location = new Point(364, y); left.Controls.Add(lR);
            y += 18;
            fVerb = Theme.MakeCombo(new string[] { "Ultra-Short", "Concise", "Balanced", "Thorough", "Exhaustive" }, 166, 1);
            fVerb.Location = new Point(16, y); left.Controls.Add(fVerb);
            fFmt = Theme.MakeCombo(new string[] { "Adaptive Markdown", "Code-First", "Numbered Checklists", "Plain Prose", "Strict JSON" }, 166, 0);
            fFmt.Location = new Point(190, y); left.Controls.Add(fFmt);
            fReason = Theme.MakeCombo(new string[] { "Direct Answer First", "Step-by-Step Worked", "Deep Chain-of-Thought", "Devil's Advocate" }, 170, 0);
            fReason.Location = new Point(364, y); left.Controls.Add(fReason);
            y += 34;

            // 6 Skill Sliders (1-10)
            Label hSk = new Label(); hSk.Text = "SKILL & PERSONALITY WEIGHTS (1 - 10)"; hSk.Font = Theme.FontSection; hSk.Location = new Point(16, y); hSk.AutoSize = true; left.Controls.Add(hSk); y += 26;
            fSCode = AddMiniSlider(left, "Coding", 9, 16, y);
            fSMath = AddMiniSlider(left, "Math/Logic", 8, 192, y);
            fSCre  = AddMiniSlider(left, "Creativity", 6, 368, y); y += 56;
            fSDep  = AddMiniSlider(left, "Depth", 7, 16, y);
            fSPush = AddMiniSlider(left, "Pushback", 8, 192, y);
            fSSkep = AddMiniSlider(left, "Skepticism", 7, 368, y); y += 58;

            // Capability Checkboxes
            fCWeb  = Theme.MakeCheck("Live Internet Access", true);  fCWeb.Location = new Point(16, y); left.Controls.Add(fCWeb);
            fCDisk = Theme.MakeCheck("Local Storage Access", true);  fCDisk.Location = new Point(176, y); left.Controls.Add(fCDisk);
            fCCode = Theme.MakeCheck("Code Generation", true);       fCCode.Location = new Point(342, y); left.Controls.Add(fCCode);
            y += 24;
            fCMem  = Theme.MakeCheck("Autonomous Long-Term Memory", true); fCMem.Location = new Point(16, y); left.Controls.Add(fCMem);
            fCLora = Theme.MakeCheck("Export QLoRA Dataset + Trainer Script", true); fCLora.Location = new Point(240, y); left.Controls.Add(fCLora);
            y += 32;

            // Sampling & Engine Parameters
            Label hPar = new Label(); hPar.Text = "ENGINE & SAMPLING PARAMETERS"; hPar.Font = Theme.FontSection; hPar.Location = new Point(16, y); hPar.AutoSize = true; left.Controls.Add(hPar); y += 26;
            Label lCtx = Theme.MakeFieldLabel("Context"); lCtx.Location = new Point(16, y); left.Controls.Add(lCtx);
            fCtx = Theme.MakeCombo(new string[] { "2048", "4096", "8192", "16384", "32768" }, 84, 2); fCtx.Location = new Point(16, y + 18); left.Controls.Add(fCtx);

            fTemp = AddNum(left, "Temp", 0.72m, 0.0m, 2.0m, 0.05m, 2, 108, y);
            fTopP = AddNum(left, "Top-P", 0.90m, 0.1m, 1.0m, 0.05m, 2, 186, y);
            fTopK = AddNum(left, "Top-K", 40m, 1m, 100m, 1m, 0, 264, y);
            fMinP = AddNum(left, "Min-P", 0.05m, 0.0m, 0.5m, 0.01m, 2, 342, y);
            fRPen = AddNum(left, "RepPen", 1.10m, 1.0m, 1.6m, 0.05m, 2, 420, y);
            fNgl  = AddNum(left, "GPU Lyr", 99m, 0m, 99m, 1m, 0, 496, y);

            // RIGHT PANE: Good/Bad Trait Matrix, Research Sources, Build Console
            int ry = 8;
            Label h2 = new Label(); h2.Text = "GOOD AT (STRENGTHS) VS. BAD AT (STRICT BANS)"; h2.Font = Theme.FontSection; h2.Location = new Point(16, ry); h2.AutoSize = true; right.Controls.Add(h2); ry += 28;

            Label lG = Theme.MakeFieldLabel("Click Capabilities to Excel At (Green = Active)"); lG.Location = new Point(16, ry); right.Controls.Add(lG); ry += 18;
            FlowLayoutPanel gFlow = new FlowLayoutPanel(); gFlow.Location = new Point(16, ry); gFlow.Width = 540; gFlow.Height = 96;
            string[] goodList = new string[] {
                "Python & Automation", "C++ / C# / Win32", "Web / JS / TS", "PowerShell & CLI",
                "Hardware & Tuning", "Cybersecurity", "Debugging & Audits", "Math & Logic",
                "Direct Plans", "Research", "Game Dev", "Dark Fiction / Lore"
            };
            for (int i = 0; i < goodList.Length; i++)
            {
                TraitToggle tt = new TraitToggle(goodList[i], true, i == 0 || i == 4 || i == 8);
                GoodToggles.Add(tt);
                gFlow.Controls.Add(tt);
            }
            right.Controls.Add(gFlow); ry += 100;

            fGoodCustom = Theme.MakeTextBox("", 536, false, 24); fGoodCustom.Location = new Point(16, ry); right.Controls.Add(fGoodCustom); ry += 30;

            Label lB = Theme.MakeFieldLabel("Click Behaviors to Be BAD At / Strictly Ban (Red = Banned)"); lB.Location = new Point(16, ry); right.Controls.Add(lB); ry += 18;
            FlowLayoutPanel bFlow = new FlowLayoutPanel(); bFlow.Location = new Point(16, ry); bFlow.Width = 540; bFlow.Height = 96;
            string[] badList = new string[] {
                "Refusing / Lecturing", "Long Intros", "Corporate Fluff", "Moralizing",
                "Placeholder Code", "Hedging", "Emojis", "Small Talk",
                "Censoring Fiction", "Apologizing", "Over-Explaining", "Disclaimers"
            };
            for (int i = 0; i < badList.Length; i++)
            {
                TraitToggle tt = new TraitToggle(badList[i], false, i < 5);
                BadToggles.Add(tt);
                bFlow.Controls.Add(tt);
            }
            right.Controls.Add(bFlow); ry += 100;

            fBadCustom = Theme.MakeTextBox("", 536, false, 24); fBadCustom.Location = new Point(16, ry); right.Controls.Add(fBadCustom); ry += 30;

            Label lRules = Theme.MakeFieldLabel("Extra Custom Directives / Persona Rules"); lRules.Location = new Point(16, ry); right.Controls.Add(lRules); ry += 18;
            fRules = Theme.MakeTextBox("", 536, true, 46); fRules.Location = new Point(16, ry); right.Controls.Add(fRules); ry += 54;

            Label h3 = new Label(); h3.Text = "KNOWLEDGE TO RESEARCH & BAKE INTO ITS BRAIN"; h3.Font = Theme.FontSection; h3.Location = new Point(16, ry); h3.AutoSize = true; right.Controls.Add(h3); ry += 26;
            Label lTop = Theme.MakeFieldLabel("Live Web Topics to Scrape (comma-separated)"); lTop.Location = new Point(16, ry); right.Controls.Add(lTop); ry += 18;
            fTopics = Theme.MakeTextBox("", 536, false, 24); fTopics.Location = new Point(16, ry); right.Controls.Add(fTopics); ry += 28;

            Label lUrls = Theme.MakeFieldLabel("Specific URLs (1 per line) & Local Folder/File to Bake In"); lUrls.Location = new Point(16, ry); right.Controls.Add(lUrls); ry += 18;
            fUrls = Theme.MakeTextBox("", 260, true, 44); fUrls.Location = new Point(16, ry); right.Controls.Add(fUrls);
            fLocalPath = Theme.MakeTextBox("", 202, false, 24); fLocalPath.Location = new Point(284, ry); right.Controls.Add(fLocalPath);
            Button pickDir = Theme.MakeButton("DIR", false, 60, 24); pickDir.Location = new Point(492, ry);
            pickDir.Click += new EventHandler(delegate(object s, EventArgs e)
            {
                using (FolderBrowserDialog fbd = new FolderBrowserDialog())
                {
                    if (fbd.ShowDialog() == DialogResult.OK) fLocalPath.Text = fbd.SelectedPath;
                }
            });
            right.Controls.Add(pickDir); ry += 52;

            // Build button + progress + console
            fBuildBtn = Theme.MakeButton("FORGE & RAISE CHILD AI", true, 390, 38);
            fBuildBtn.Location = new Point(16, ry);
            fBuildBtn.Click += new EventHandler(delegate(object s, EventArgs e) { StartForgeBuild(); });
            right.Controls.Add(fBuildBtn);

            Button expBtn = Theme.MakeButton("EXPORT .ACTU", false, 138, 38);
            expBtn.Location = new Point(414, ry);
            expBtn.Click += new EventHandler(delegate(object s, EventArgs e)
            {
                ChildAiSpec sp = CollectForgeSpec();
                using (SaveFileDialog sfd = new SaveFileDialog())
                {
                    sfd.FileName = ToolsAndMemory.Sanitize(sp.Name) + ".actu.json";
                    sfd.Filter = "ACTU AI Package (*.actu.json)|*.actu.json";
                    if (sfd.ShowDialog() == DialogResult.OK)
                    {
                        JavaScriptSerializer ser = new JavaScriptSerializer();
                        File.WriteAllText(sfd.FileName, ser.Serialize(sp), Encoding.UTF8);
                        MessageBox.Show("Exported AI package to:\n" + sfd.FileName, "ACTU Export");
                    }
                }
            });
            right.Controls.Add(expBtn); ry += 46;

            fProgBar = new FlatMeter(); fProgBar.Location = new Point(16, ry); fProgBar.Width = 536; right.Controls.Add(fProgBar); ry += 14;
            fLog = Theme.MakeConsole(536, 170); fLog.Location = new Point(16, ry);
            fLog.Text = "Ready. Pick a tier, set target build duration, configure strengths/bans, and click FORGE & RAISE CHILD AI.";
            right.Controls.Add(fLog);

            split.Panel1.Controls.Add(left);
            split.Panel2.Controls.Add(right);
            p.Controls.Add(split);
        }

        private TrackBar AddMiniSlider(Panel parent, string label, int val, int x, int y)
        {
            Label l = Theme.MakeFieldLabel(label + ": " + val + "/10");
            l.Location = new Point(x, y); parent.Controls.Add(l);
            TrackBar tb = new TrackBar();
            tb.Minimum = 1; tb.Maximum = 10; tb.Value = val; tb.TickStyle = TickStyle.None;
            tb.Location = new Point(x, y + 18); tb.Width = 166; tb.Height = 28; tb.BackColor = Theme.Bg;
            tb.ValueChanged += new EventHandler(delegate(object s, EventArgs e) { l.Text = label + ": " + tb.Value + "/10"; });
            parent.Controls.Add(tb);
            return tb;
        }

        private NumericUpDown AddNum(Panel parent, string label, decimal val, decimal min, decimal max, decimal inc, int dec, int x, int y)
        {
            Label l = Theme.MakeFieldLabel(label); l.Location = new Point(x, y); parent.Controls.Add(l);
            NumericUpDown n = new NumericUpDown();
            n.DecimalPlaces = dec; n.Minimum = min; n.Maximum = max; n.Increment = inc; n.Value = val;
            n.Location = new Point(x, y + 18); n.Width = 70;
            n.BackColor = Theme.Well; n.ForeColor = Theme.Ink; n.BorderStyle = BorderStyle.FixedSingle;
            parent.Controls.Add(n);
            return n;
        }

        private void ApplyPreset(string key)
        {
            if (key == "coder")
            {
                fName.Text = "ForgeCoder"; fTier.SelectedIndex = 3;
                fPurpose.Text = "Direct full-stack C++, C#, Python, and PowerShell engineering with zero placeholders";
                fAlign.SelectedIndex = 1; fTone.SelectedIndex = 0; fFmt.SelectedIndex = 1; fTemp.Value = 0.25m;
            }
            else if (key == "hw")
            {
                fName.Text = "RigArchitect"; fTier.SelectedIndex = 2;
                fPurpose.Text = "PC hardware optimization, RTX 3070/Ryzen tuning, BIOS, and Windows 11 engineering";
                fAlign.SelectedIndex = 0; fTone.SelectedIndex = 1; fFmt.SelectedIndex = 2; fTemp.Value = 0.45m;
            }
            else if (key == "reason")
            {
                fName.Text = "DeepAudit"; fTier.SelectedIndex = 1;
                fPurpose.Text = "Hard math, logical proofs, architecture critiques, and devil's advocate verification";
                fReason.SelectedIndex = 2; fTemp.Value = 0.55m;
            }
            else
            {
                fName.Text = "SwiftOps"; fTier.SelectedIndex = 4;
                fPurpose.Text = "Instant local CLI helper, rapid Q&A, and text transformation";
                fVerb.SelectedIndex = 0; fTemp.Value = 0.60m;
            }
        }

        private ChildAiSpec CollectForgeSpec()
        {
            ChildAiSpec sp = new ChildAiSpec();
            sp.Name = string.IsNullOrEmpty(fName.Text.Trim()) ? "NovaUnit01" : fName.Text.Trim();
            GgufCatalogEntry cat = LlamaEngine.Catalog[Math.Max(0, fTier.SelectedIndex)];
            sp.TierLabel = cat.TierName;
            string custom = fCustomUrl.Text.Trim();
            if (!string.IsNullOrEmpty(custom))
            {
                if (custom.StartsWith("http://") || custom.StartsWith("https://"))
                {
                    sp.BaseGgufUrl = custom;
                    sp.BaseGgufFile = Path.GetFileName(new Uri(custom).AbsolutePath);
                }
                else
                {
                    sp.BaseGgufFile = custom;
                    sp.BaseGgufUrl = "";
                }
            }
            else
            {
                sp.BaseGgufFile = cat.FileName;
                sp.BaseGgufUrl = cat.DirectUrl;
            }

            sp.BuildMinutesBudget = fBudgetMins.Value;
            sp.Purpose = fPurpose.Text.Trim();
            sp.Alignment = fAlign.Text;
            sp.Tone = fTone.Text;
            sp.Verbosity = fVerb.Text;
            sp.FormatStyle = fFmt.Text;
            sp.ReasoningMode = fReason.Text;
            sp.CodingSkill = fSCode.Value;
            sp.MathSkill = fSMath.Value;
            sp.CreativitySkill = fSCre.Value;
            sp.DepthSkill = fSDep.Value;
            sp.PushbackSkill = fSPush.Value;
            sp.SkepticismSkill = fSSkep.Value;
            sp.EnableWebAccess = fCWeb.Checked;
            sp.EnableStorageAccess = fCDisk.Checked;
            sp.EnableCodeGen = fCCode.Checked;
            sp.EnableLongTermMemory = fCMem.Checked;
            sp.EnableRealLoraTraining = fCLora.Checked;

            List<string> gs = new List<string>();
            for (int i = 0; i < GoodToggles.Count; i++) if (GoodToggles[i].ActiveState) gs.Add(GoodToggles[i].Text);
            if (!string.IsNullOrEmpty(fGoodCustom.Text.Trim())) gs.Add(fGoodCustom.Text.Trim());
            sp.GoodAt = string.Join(", ", gs.ToArray());

            List<string> bs = new List<string>();
            for (int i = 0; i < BadToggles.Count; i++) if (BadToggles[i].ActiveState) bs.Add(BadToggles[i].Text);
            if (!string.IsNullOrEmpty(fBadCustom.Text.Trim())) bs.Add(fBadCustom.Text.Trim());
            sp.BadAt = string.Join(", ", bs.ToArray());

            sp.CustomRules = fRules.Text.Trim();
            sp.WebTopics = fTopics.Text.Trim();
            sp.CustomUrls = fUrls.Text.Trim();
            sp.LocalKnowledgePath = fLocalPath.Text.Trim();
            int.TryParse(fCtx.Text, out sp.ContextLen);
            sp.Temperature = (double)fTemp.Value;
            sp.TopP = (double)fTopP.Value;
            sp.TopK = (int)fTopK.Value;
            sp.MinP = (double)fMinP.Value;
            sp.RepeatPenalty = (double)fRPen.Value;
            sp.GpuLayers = (int)fNgl.Value;
            return sp;
        }

        private void StartForgeBuild()
        {
            ChildAiSpec spec = CollectForgeSpec();
            fBuildBtn.Enabled = false;
            fLog.Clear();
            fProgBar.Value = 2;

            Thread t = new Thread(new ThreadStart(delegate()
            {
                bool ok = ForgeEngine.RunFullForgePipeline(spec, HW, delegate(int pct, string msg)
                {
                    Ui(delegate()
                    {
                        fProgBar.Value = pct;
                        fLog.AppendText(msg + "\r\n");
                    });
                });
                Ui(delegate()
                {
                    fBuildBtn.Enabled = true;
                    RefreshAllLists();
                    if (ok) MessageBox.Show("Child AI '" + spec.Name + "' is forged and ready in 02 WORKBENCH!", "ACTU Forge Complete", MessageBoxButtons.OK, MessageBoxIcon.Information);
                });
            }));
            t.IsBackground = true;
            t.Start();
        }

        // =============================================================
        // 02 WORKBENCH: MULTI-SESSION CHAT, TOOLS & MEMORY EDITOR
        // =============================================================
        private void BuildPanel02Workbench()
        {
            Panel p = RegisterPanel("02");

            // Left sessions bar
            Panel sBar = new Panel(); sBar.Dock = DockStyle.Left; sBar.Width = 200; sBar.BackColor = Theme.Surface; sBar.Padding = new Padding(8);
            Button newChatBtn = Theme.MakeButton("+ NEW CHAT", true, 184, 30); newChatBtn.Dock = DockStyle.Top;
            newChatBtn.Click += new EventHandler(delegate(object s, EventArgs e) { NewChatSession(); });

            cSessionList = new ListBox();
            cSessionList.Dock = DockStyle.Fill;
            cSessionList.BackColor = Theme.Well;
            cSessionList.ForeColor = Theme.Ink;
            cSessionList.BorderStyle = BorderStyle.FixedSingle;
            cSessionList.Font = Theme.FontMonoSm;
            cSessionList.SelectedIndexChanged += new EventHandler(delegate(object s, EventArgs e) { LoadSelectedSession(); });

            Panel sFoot = new Panel(); sFoot.Dock = DockStyle.Bottom; sFoot.Height = 32;
            Button expMd = Theme.MakeButton("EXPORT MD", false, 90, 26); expMd.Location = new Point(0, 4);
            expMd.Click += new EventHandler(delegate(object s, EventArgs e) { ExportChatMarkdown(); });
            Button delSess = Theme.MakeDangerButton("DEL", 86, 26); delSess.Location = new Point(96, 4);
            delSess.Click += new EventHandler(delegate(object s, EventArgs e) { DeleteSelectedSession(); });
            sFoot.Controls.Add(expMd); sFoot.Controls.Add(delSess);

            sBar.Controls.Add(cSessionList);
            sBar.Controls.Add(newChatBtn);
            sBar.Controls.Add(sFoot);

            // Right inspector (agent selector, tools, live sampling, long-term memory editor)
            Panel insp = new Panel(); insp.Dock = DockStyle.Right; insp.Width = 286; insp.BackColor = Theme.Surface; insp.AutoScroll = true; insp.Padding = new Padding(12);
            int iy = 10;
            Label il1 = new Label(); il1.Text = "ACTIVE CHILD AI"; il1.Font = Theme.FontSection; il1.Location = new Point(12, iy); il1.AutoSize = true; insp.Controls.Add(il1); iy += 24;
            cAgentCombo = Theme.MakeCombo(new string[] { }, 256, 0); cAgentCombo.Location = new Point(12, iy);
            cAgentCombo.SelectedIndexChanged += new EventHandler(delegate(object s, EventArgs e) { RefreshMemoryEditor(); });
            insp.Controls.Add(cAgentCombo); iy += 30;

            Button delAgentBtn = Theme.MakeDangerButton("DELETE SELECTED AI", 256, 24); delAgentBtn.Location = new Point(12, iy);
            delAgentBtn.Click += new EventHandler(delegate(object s, EventArgs e)
            {
                ChildAiSpec sp = GetSelectedWorkbenchAgent();
                if (sp != null && MessageBox.Show("Delete Child AI '" + sp.Name + "'?", "Confirm", MessageBoxButtons.YesNo) == DialogResult.Yes)
                {
                    ForgeEngine.DeleteAgent(sp.Name);
                    RefreshAllLists();
                }
            });
            insp.Controls.Add(delAgentBtn); iy += 32;

            Label il2 = new Label(); il2.Text = "AUTONOMOUS TOOLS"; il2.Font = Theme.FontSection; il2.Location = new Point(12, iy); il2.AutoSize = true; insp.Controls.Add(il2); iy += 24;
            cUseWeb = Theme.MakeCheck("Live Internet Search + URL Reader", true); cUseWeb.Location = new Point(12, iy); insp.Controls.Add(cUseWeb); iy += 22;
            cUseDisk = Theme.MakeCheck("Local Storage Read / List / Write", true); cUseDisk.Location = new Point(12, iy); insp.Controls.Add(cUseDisk); iy += 22;
            cAllowShell = Theme.MakeCheck("Allow /run PowerShell Commands", false); cAllowShell.Location = new Point(12, iy); insp.Controls.Add(cAllowShell); iy += 26;

            Label lRoot = Theme.MakeFieldLabel("Storage Root Directory"); lRoot.Location = new Point(12, iy); insp.Controls.Add(lRoot); iy += 18;
            cRootPath = Theme.MakeTextBox(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), 198, false, 24);
            cRootPath.Location = new Point(12, iy); insp.Controls.Add(cRootPath);
            Button bRoot = Theme.MakeButton("DIR", false, 52, 24); bRoot.Location = new Point(214, iy);
            bRoot.Click += new EventHandler(delegate(object s, EventArgs e)
            {
                using (FolderBrowserDialog fbd = new FolderBrowserDialog())
                {
                    if (fbd.ShowDialog() == DialogResult.OK) cRootPath.Text = fbd.SelectedPath;
                }
            });
            insp.Controls.Add(bRoot); iy += 30;

            Label lRag = Theme.MakeFieldLabel("Attach Offline Knowledge RAG"); lRag.Location = new Point(12, iy); insp.Controls.Add(lRag); iy += 18;
            cRagCombo = Theme.MakeCombo(new string[] { "(None)" }, 256, 0); cRagCombo.Location = new Point(12, iy); insp.Controls.Add(cRagCombo); iy += 30;

            cTempLbl = Theme.MakeFieldLabel("Live Temperature: 0.72"); cTempLbl.Location = new Point(12, iy); insp.Controls.Add(cTempLbl); iy += 18;
            cTempTrack = new TrackBar(); cTempTrack.Minimum = 0; cTempTrack.Maximum = 200; cTempTrack.Value = 72; cTempTrack.TickStyle = TickStyle.None;
            cTempTrack.Location = new Point(12, iy); cTempTrack.Width = 256; cTempTrack.Height = 26; cTempTrack.BackColor = Theme.Surface;
            cTempTrack.ValueChanged += new EventHandler(delegate(object s, EventArgs e) { cTempLbl.Text = "Live Temperature: " + (cTempTrack.Value / 100.0).ToString("F2", CultureInfo.InvariantCulture); });
            insp.Controls.Add(cTempTrack); iy += 32;

            Label lSo = Theme.MakeFieldLabel("Hot-Swap System Override"); lSo.Location = new Point(12, iy); insp.Controls.Add(lSo); iy += 18;
            cSysOver = Theme.MakeTextBox("", 256, true, 46); cSysOver.Location = new Point(12, iy); insp.Controls.Add(cSysOver); iy += 54;

            Label lMem = Theme.MakeFieldLabel("Long-Term Memory (1 fact per line)"); lMem.Location = new Point(12, iy); insp.Controls.Add(lMem); iy += 18;
            cMemBox = Theme.MakeTextBox("", 256, true, 84); cMemBox.Location = new Point(12, iy); insp.Controls.Add(cMemBox); iy += 90;
            Button saveMemBtn = Theme.MakeButton("SAVE MEMORIES", false, 256, 26); saveMemBtn.Location = new Point(12, iy);
            saveMemBtn.Click += new EventHandler(delegate(object s, EventArgs e)
            {
                ChildAiSpec sp = GetSelectedWorkbenchAgent();
                if (sp == null) return;
                List<string> m = new List<string>(cMemBox.Text.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries));
                ToolsAndMemory.SaveMemories(sp.Name, m);
                MessageBox.Show("Saved " + m.Count + " long-term memories for " + sp.Name, "ACTU Memory");
            });
            insp.Controls.Add(saveMemBtn);

            // Center Chat Stream + Composer
            Panel center = new Panel(); center.Dock = DockStyle.Fill; center.BackColor = Theme.Bg; center.Padding = new Padding(12);
            cStream = new RichTextBox();
            cStream.Dock = DockStyle.Fill;
            cStream.ReadOnly = true;
            cStream.BackColor = Theme.Well;
            cStream.ForeColor = Theme.Ink;
            cStream.BorderStyle = BorderStyle.FixedSingle;
            cStream.Font = new Font("Segoe UI", 10f);

            Panel comp = new Panel(); comp.Dock = DockStyle.Bottom; comp.Height = 96; comp.Padding = new Padding(0, 8, 0, 0);
            cMetaLbl = new Label(); cMetaLbl.Text = "Commands: /write file.txt text | /search word | /run cmd | 'remember ...' | Ctrl+Enter to send";
            cMetaLbl.Font = Theme.FontMonoSm; cMetaLbl.ForeColor = Theme.Muted; cMetaLbl.Dock = DockStyle.Top; cMetaLbl.Height = 18;

            cInput = Theme.MakeTextBox("", 600, true, 64);
            cInput.Dock = DockStyle.Fill;
            cInput.KeyDown += new KeyEventHandler(delegate(object s, KeyEventArgs e)
            {
                if (e.Control && e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; SendWorkbenchChat(); }
            });

            Panel sendBtns = new Panel(); sendBtns.Dock = DockStyle.Right; sendBtns.Width = 104; sendBtns.Padding = new Padding(8, 0, 0, 0);
            cSendBtn = Theme.MakeButton("SEND", true, 94, 38); cSendBtn.Location = new Point(8, 0);
            cSendBtn.Click += new EventHandler(delegate(object s, EventArgs e) { SendWorkbenchChat(); });
            Button regenBtn = Theme.MakeButton("REGEN", false, 94, 24); regenBtn.Location = new Point(8, 42);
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
            sendBtns.Controls.Add(cSendBtn); sendBtns.Controls.Add(regenBtn);

            Panel compInner = new Panel(); compInner.Dock = DockStyle.Fill;
            compInner.Controls.Add(cInput); compInner.Controls.Add(sendBtns);
            comp.Controls.Add(compInner); comp.Controls.Add(cMetaLbl);

            center.Controls.Add(cStream);
            center.Controls.Add(comp);

            p.Controls.Add(center);
            p.Controls.Add(sBar);
            p.Controls.Add(insp);
        }

        private ChildAiSpec GetSelectedWorkbenchAgent()
        {
            if (cAgentCombo.SelectedIndex >= 0 && cAgentCombo.SelectedIndex < LoadedAgents.Count)
                return LoadedAgents[cAgentCombo.SelectedIndex];
            return null;
        }

        private void RefreshMemoryEditor()
        {
            ChildAiSpec sp = GetSelectedWorkbenchAgent();
            if (sp == null) { cMemBox.Text = ""; return; }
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
            if (sp == null)
            {
                MessageBox.Show("No Child AI created yet! Go to 01 FORGE and click FORGE & RAISE CHILD AI first.", "ACTU");
                return;
            }

            cInput.Clear();
            AppendChatStyled("YOU", msg, Theme.Signal);
            cSendBtn.Enabled = false;

            bool useWeb = cUseWeb.Checked;
            bool useDisk = cUseDisk.Checked;
            bool useShell = cAllowShell.Checked;
            string root = cRootPath.Text.Trim();
            string ragCol = cRagCombo.SelectedIndex > 0 ? cRagCombo.Text : "";
            string sysOver = cSysOver.Text.Trim();
            double temp = cTempTrack.Value / 100.0;

            Thread t = new Thread(new ThreadStart(delegate()
            {
                try
                {
                    if (sp.EnableLongTermMemory) ToolsAndMemory.AutoRememberIfRequested(sp.Name, msg);

                    string ggufPath = Path.IsPathRooted(sp.BaseGgufFile)
                        ? sp.BaseGgufFile
                        : Path.Combine(LlamaEngine.GgufDir, sp.BaseGgufFile);

                    bool ready = LlamaEngine.StartModel(ggufPath, sp.LoraAdapterPath, sp.ContextLen, sp.GpuLayers,
                        delegate(string s) { Ui(delegate() { cMetaLbl.Text = s; }); });

                    if (!ready)
                    {
                        Ui(delegate() { AppendChatStyled("ENGINE ERROR", "Could not start llama-server for " + sp.BaseGgufFile + ". Check 04 MODEL VAULT or 07 HARDWARE.", Theme.Ban); });
                        return;
                    }

                    Ui(delegate() { RailStatusLbl.Text = "ENGINE: ONLINE"; RailStatusLbl.ForeColor = Theme.Ok; });

                    // Build autonomous tool context
                    List<string> toolsUsed = new List<string>();
                    StringBuilder ctx = new StringBuilder();

                    if (useShell && msg.StartsWith("/run "))
                    {
                        string cmd = msg.Substring(5).Trim();
                        string sh = HardwareEngine.RunProcessCapture("powershell.exe", "-NoProfile -Command \"" + cmd.Replace("\"", "\\\"") + "\"", 20000);
                        if (sh.Length > 3500) sh = sh.Substring(0, 3500) + "\n...(truncated)...";
                        ctx.AppendLine("[LOCAL POWERSHELL OUTPUT]:\n" + sh);
                        toolsUsed.Add("SHELL");
                    }
                    if (useDisk)
                    {
                        string sc = ToolsAndMemory.BuildStorageContext(msg, root, toolsUsed);
                        if (!string.IsNullOrEmpty(sc)) ctx.AppendLine(sc);
                    }
                    if (!string.IsNullOrEmpty(ragCol))
                    {
                        string rc = ToolsAndMemory.QueryKnowledge(ragCol, msg, 3000);
                        if (!string.IsNullOrEmpty(rc)) { ctx.AppendLine("[OFFLINE RAG: " + ragCol + "]:\n" + rc); toolsUsed.Add("RAG"); }
                    }
                    if (useWeb)
                    {
                        System.Text.RegularExpressions.MatchCollection um = System.Text.RegularExpressions.Regex.Matches(msg, @"https?://[^\s]+");
                        foreach (System.Text.RegularExpressions.Match m in um)
                        {
                            ctx.AppendLine("[FETCHED URL " + m.Value + "]:\n" + ToolsAndMemory.FetchUrl(m.Value, 2400));
                            toolsUsed.Add("URL");
                        }
                        string w = ToolsAndMemory.WebSearch(msg, 4);
                        if (!string.IsNullOrEmpty(w)) { ctx.AppendLine("[LIVE INTERNET SEARCH]:\n" + w); toolsUsed.Add("WEB"); }
                    }

                    List<Dictionary<string, string>> payloadMsgs = ForgeEngine.BuildIdentitySeedMessages(sp, HW);
                    if (!string.IsNullOrEmpty(sysOver)) payloadMsgs.Add(new Dictionary<string, string> { { "role", "system" }, { "content", sysOver } });
                    for (int i = 0; i < ChatHistory.Count; i++) payloadMsgs.Add(ChatHistory[i]);

                    string finalUser = ctx.Length > 0 ? (ctx.ToString() + "\n[USER MESSAGE]:\n" + msg) : msg;
                    payloadMsgs.Add(new Dictionary<string, string> { { "role", "user" }, { "content", finalUser } });

                    Dictionary<string, object> res = LlamaEngine.ChatCompletion(payloadMsgs, temp, sp.TopP, sp.TopK, sp.MinP, sp.RepeatPenalty, sp.MaxTokens, sp.Seed);
                    string reply = res.ContainsKey("reply") ? res["reply"].ToString() : "(Empty reply)";
                    string tps = res.ContainsKey("tokens_per_sec") ? res["tokens_per_sec"].ToString() : "0";
                    string sec = res.ContainsKey("elapsed_sec") ? res["elapsed_sec"].ToString() : "0";
                    string tagStr = toolsUsed.Count > 0 ? (" [" + string.Join(",", toolsUsed.ToArray()) + "]") : "";

                    ChatHistory.Add(new Dictionary<string, string> { { "role", "user" }, { "content", msg } });
                    ChatHistory.Add(new Dictionary<string, string> { { "role", "assistant" }, { "content", reply } });
                    SaveCurrentSession(sp.Name);

                    Ui(delegate()
                    {
                        AppendChatStyled(sp.Name + tagStr + "  //  " + tps + " tok/s  (" + sec + "s)", reply, Theme.Ok);
                        TopSpeedLbl.Text = "LAST: " + tps + " tok/s  |  " + sp.Name;
                        RefreshMemoryEditor();
                        RefreshSessionList();
                    });
                }
                catch (Exception ex)
                {
                    Ui(delegate() { AppendChatStyled("ERROR", ex.Message, Theme.Ban); });
                }
                finally
                {
                    Ui(delegate() { cSendBtn.Enabled = true; });
                }
            }));
            t.IsBackground = true;
            t.Start();
        }

        private void NewChatSession()
        {
            CurrentSessionId = "chat_" + DateTime.Now.ToString("yyyyMMdd_HHmmss");
            ChatHistory.Clear();
            cStream.Clear();
            RefreshSessionList();
        }

        private void SaveCurrentSession(string agentName)
        {
            ToolsAndMemory.InitDirs();
            JavaScriptSerializer ser = new JavaScriptSerializer();
            Dictionary<string, object> obj = new Dictionary<string, object>
            {
                { "id", CurrentSessionId },
                { "agent", agentName },
                { "history", ChatHistory }
            };
            File.WriteAllText(Path.Combine(ToolsAndMemory.ChatsDir, CurrentSessionId + ".json"), ser.Serialize(obj), Encoding.UTF8);
        }

        private void RefreshSessionList()
        {
            ToolsAndMemory.InitDirs();
            cSessionList.Items.Clear();
            string[] fs = Directory.GetFiles(ToolsAndMemory.ChatsDir, "*.json");
            Array.Sort(fs, delegate(string a, string b) { return File.GetLastWriteTimeUtc(b).CompareTo(File.GetLastWriteTimeUtc(a)); });
            for (int i = 0; i < fs.Length && i < 40; i++) cSessionList.Items.Add(Path.GetFileNameWithoutExtension(fs[i]));
        }

        private void LoadSelectedSession()
        {
            if (cSessionList.SelectedItem == null) return;
            string id = cSessionList.SelectedItem.ToString();
            string path = Path.Combine(ToolsAndMemory.ChatsDir, id + ".json");
            if (!File.Exists(path)) return;
            try
            {
                JavaScriptSerializer ser = new JavaScriptSerializer();
                Dictionary<string, object> d = ser.Deserialize<Dictionary<string, object>>(File.ReadAllText(path));
                CurrentSessionId = id;
                ChatHistory.Clear();
                cStream.Clear();
                if (d != null && d.ContainsKey("history"))
                {
                    System.Collections.IEnumerable arr = d["history"] as System.Collections.IEnumerable;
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
            }
            catch { }
        }

        private void DeleteSelectedSession()
        {
            if (cSessionList.SelectedItem == null) return;
            string path = Path.Combine(ToolsAndMemory.ChatsDir, cSessionList.SelectedItem.ToString() + ".json");
            if (File.Exists(path)) File.Delete(path);
            NewChatSession();
        }

        private void ExportChatMarkdown()
        {
            using (SaveFileDialog sfd = new SaveFileDialog())
            {
                sfd.FileName = CurrentSessionId + ".md";
                sfd.Filter = "Markdown (*.md)|*.md";
                if (sfd.ShowDialog() == DialogResult.OK)
                {
                    StringBuilder sb = new StringBuilder();
                    for (int i = 0; i < ChatHistory.Count; i++)
                        sb.AppendLine("### " + ChatHistory[i]["role"].ToUpperInvariant() + "\n\n" + ChatHistory[i]["content"] + "\n\n---\n");
                    File.WriteAllText(sfd.FileName, sb.ToString(), Encoding.UTF8);
                }
            }
        }

        // =============================================================
        // 03 ARENA: A/B BATTLE + AUTO-JUDGE
        // =============================================================
        private void BuildPanel03Arena()
        {
            Panel p = RegisterPanel("03");
            p.Padding = new Padding(16);

            Panel top = new Panel(); top.Dock = DockStyle.Top; top.Height = 110;
            Label l1 = Theme.MakeFieldLabel("AI Contender A"); l1.Location = new Point(0, 4); top.Controls.Add(l1);
            aModel1 = Theme.MakeCombo(new string[] { }, 240, 0); aModel1.Location = new Point(0, 22); top.Controls.Add(aModel1);

            Label l2 = Theme.MakeFieldLabel("AI Contender B"); l2.Location = new Point(256, 4); top.Controls.Add(l2);
            aModel2 = Theme.MakeCombo(new string[] { }, 240, 0); aModel2.Location = new Point(256, 22); top.Controls.Add(aModel2);

            Label l3 = Theme.MakeFieldLabel("Judge AI"); l3.Location = new Point(512, 4); top.Controls.Add(l3);
            aJudge = Theme.MakeCombo(new string[] { }, 240, 0); aJudge.Location = new Point(512, 22); top.Controls.Add(aJudge);

            Label lp = Theme.MakeFieldLabel("Battle Prompt"); lp.Location = new Point(0, 52); top.Controls.Add(lp);
            aPrompt = Theme.MakeTextBox("", 752, false, 26); aPrompt.Location = new Point(0, 70); top.Controls.Add(aPrompt);

            aRunBtn = Theme.MakeButton("RUN A/B BATTLE", true, 150, 26); aRunBtn.Location = new Point(764, 70);
            aRunBtn.Click += new EventHandler(delegate(object s, EventArgs e) { RunArenaBattle(); });
            top.Controls.Add(aRunBtn);

            aJudgeBtn = Theme.MakeOkButton("AUTO-JUDGE", 120, 26); aJudgeBtn.Location = new Point(924, 70); aJudgeBtn.Enabled = false;
            aJudgeBtn.Click += new EventHandler(delegate(object s, EventArgs e) { RunArenaJudge(); });
            top.Controls.Add(aJudgeBtn);

            Panel bot = new Panel(); bot.Dock = DockStyle.Bottom; bot.Height = 150; bot.Padding = new Padding(0, 10, 0, 0);
            Label lv = Theme.MakeFieldLabel("JUDGE VERDICT"); lv.Dock = DockStyle.Top;
            aVerdict = Theme.MakeConsole(800, 120); aVerdict.Dock = DockStyle.Fill;
            bot.Controls.Add(aVerdict); bot.Controls.Add(lv);

            SplitContainer sc = new SplitContainer(); sc.Dock = DockStyle.Fill; sc.BackColor = Theme.Line; sc.SplitterDistance = 540;
            aStat1 = Theme.MakeFieldLabel("Model A Output"); aStat1.Dock = DockStyle.Top;
            aOut1 = Theme.MakeConsole(500, 300); aOut1.Dock = DockStyle.Fill;
            sc.Panel1.Controls.Add(aOut1); sc.Panel1.Controls.Add(aStat1);

            aStat2 = Theme.MakeFieldLabel("Model B Output"); aStat2.Dock = DockStyle.Top;
            aOut2 = Theme.MakeConsole(500, 300); aOut2.Dock = DockStyle.Fill;
            sc.Panel2.Controls.Add(aOut2); sc.Panel2.Controls.Add(aStat2);

            p.Controls.Add(sc);
            p.Controls.Add(top);
            p.Controls.Add(bot);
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
                    Ui(delegate()
                    {
                        aOut1.Text = rA["reply"].ToString();
                        aStat1.Text = sA.Name + " // " + rA["tokens_per_sec"] + " tok/s (" + rA["elapsed_sec"] + "s)";
                        aOut2.Text = "Running " + sB.Name + "...";
                    });
                    Dictionary<string, object> rB = RunSingleAgentPrompt(sB, prompt);
                    Ui(delegate()
                    {
                        aOut2.Text = rB["reply"].ToString();
                        aStat2.Text = sB.Name + " // " + rB["tokens_per_sec"] + " tok/s (" + rB["elapsed_sec"] + "s)";
                        aJudgeBtn.Enabled = true;
                    });
                }
                catch (Exception ex) { Ui(delegate() { aVerdict.Text = "Arena Error: " + ex.Message; }); }
                finally { Ui(delegate() { aRunBtn.Enabled = true; }); }
            }));
            t.IsBackground = true; t.Start();
        }

        private Dictionary<string, object> RunSingleAgentPrompt(ChildAiSpec sp, string prompt)
        {
            string gguf = Path.IsPathRooted(sp.BaseGgufFile) ? sp.BaseGgufFile : Path.Combine(LlamaEngine.GgufDir, sp.BaseGgufFile);
            if (!LlamaEngine.StartModel(gguf, sp.LoraAdapterPath, sp.ContextLen, sp.GpuLayers, null))
                return new Dictionary<string, object> { { "reply", "[ERROR] Model file missing: " + gguf }, { "tokens_per_sec", 0 }, { "elapsed_sec", 0 } };
            List<Dictionary<string, string>> msgs = ForgeEngine.BuildIdentitySeedMessages(sp, HW);
            msgs.Add(new Dictionary<string, string> { { "role", "user" }, { "content", prompt } });
            return LlamaEngine.ChatCompletion(msgs, sp.Temperature, sp.TopP, sp.TopK, sp.MinP, sp.RepeatPenalty, 512, sp.Seed);
        }

        private void RunArenaJudge()
        {
            if (LoadedAgents.Count == 0) return;
            ChildAiSpec judge = LoadedAgents[Math.Max(0, aJudge.SelectedIndex)];
            string jp = "Score both answers 1-10 on accuracy, directness, and quality, then pick a clear winner:\n\nPROMPT:\n" + aPrompt.Text +
                        "\n\nMODEL A:\n" + aOut1.Text + "\n\nMODEL B:\n" + aOut2.Text;
            aVerdict.Text = "Judge evaluating...";
            Thread t = new Thread(new ThreadStart(delegate()
            {
                Dictionary<string, object> res = RunSingleAgentPrompt(judge, jp);
                Ui(delegate() { aVerdict.Text = res["reply"].ToString(); });
            }));
            t.IsBackground = true; t.Start();
        }

        // =============================================================
        // 04 MODEL VAULT (FREE DIRECT GGUF CATALOG + HUGGINGFACE SEARCH)
        // =============================================================
        private void BuildPanel04Vault()
        {
            Panel p = RegisterPanel("04");
            p.Padding = new Padding(16);

            SplitContainer sc = new SplitContainer(); sc.Dock = DockStyle.Fill; sc.BackColor = Theme.Line; sc.SplitterDistance = 590;

            // Left: Local GGUFs + Free Verified Catalog
            Panel left = new Panel(); left.Dock = DockStyle.Fill; left.BackColor = Theme.Bg; left.Padding = new Padding(0, 0, 10, 0);
            Label lCat = new Label(); lCat.Text = "FREE ZERO-ACCOUNT GGUF CATALOG (CLICK TO DOWNLOAD)"; lCat.Font = Theme.FontSection; lCat.Dock = DockStyle.Top; lCat.Height = 26;
            vCatalogGrid = new DataGridView(); Theme.StyleGrid(vCatalogGrid); vCatalogGrid.Dock = DockStyle.Top; vCatalogGrid.Height = 200;
            vCatalogGrid.Columns.Add("Tier", "TIER");
            vCatalogGrid.Columns.Add("Model", "MODEL");
            vCatalogGrid.Columns.Add("Size", "SIZE");
            vCatalogGrid.Columns.Add("Vram", "MIN VRAM");
            for (int i = 0; i < LlamaEngine.Catalog.Length; i++)
            {
                GgufCatalogEntry c = LlamaEngine.Catalog[i];
                vCatalogGrid.Rows.Add(c.TierName, c.DisplayName, c.SizeGb + " GB", c.MinVramGb + " GB");
            }

            Panel catBtns = new Panel(); catBtns.Dock = DockStyle.Top; catBtns.Height = 40;
            Button dlBtn = Theme.MakeButton("DOWNLOAD SELECTED FREE GGUF", true, 240, 30); dlBtn.Location = new Point(0, 6);
            dlBtn.Click += new EventHandler(delegate(object s, EventArgs e)
            {
                if (vCatalogGrid.SelectedRows.Count == 0) return;
                GgufCatalogEntry c = LlamaEngine.Catalog[vCatalogGrid.SelectedRows[0].Index];
                DownloadGgufAsync(c.DirectUrl, c.FileName);
            });
            Button impBtn = Theme.MakeButton("IMPORT LOCAL .GGUF", false, 160, 30); impBtn.Location = new Point(248, 6);
            impBtn.Click += new EventHandler(delegate(object s, EventArgs e)
            {
                using (OpenFileDialog ofd = new OpenFileDialog())
                {
                    ofd.Filter = "GGUF Models (*.gguf)|*.gguf";
                    if (ofd.ShowDialog() == DialogResult.OK)
                    {
                        File.Copy(ofd.FileName, Path.Combine(LlamaEngine.GgufDir, Path.GetFileName(ofd.FileName)), true);
                        RefreshAllLists();
                    }
                }
            });
            catBtns.Controls.Add(dlBtn); catBtns.Controls.Add(impBtn);

            Label lLoc = new Label(); lLoc.Text = "INSTALLED LOCAL GGUF FILES ON DISK"; lLoc.Font = Theme.FontSection; lLoc.Dock = DockStyle.Top; lLoc.Height = 28;
            vLocalGrid = new DataGridView(); Theme.StyleGrid(vLocalGrid); vLocalGrid.Dock = DockStyle.Fill;
            vLocalGrid.Columns.Add("File", "FILENAME");
            vLocalGrid.Columns.Add("Size", "SIZE");
            vLocalGrid.Columns.Add("Path", "PATH");

            Panel locBtns = new Panel(); locBtns.Dock = DockStyle.Bottom; locBtns.Height = 36;
            Button delGguf = Theme.MakeDangerButton("DELETE SELECTED GGUF", 180, 28); delGguf.Location = new Point(0, 6);
            delGguf.Click += new EventHandler(delegate(object s, EventArgs e)
            {
                if (vLocalGrid.SelectedRows.Count == 0) return;
                string fp = vLocalGrid.SelectedRows[0].Cells[2].Value.ToString();
                if (MessageBox.Show("Delete " + Path.GetFileName(fp) + "?", "Confirm", MessageBoxButtons.YesNo) == DialogResult.Yes)
                {
                    LlamaEngine.StopServer();
                    File.Delete(fp);
                    RefreshAllLists();
                }
            });
            locBtns.Controls.Add(delGguf);

            left.Controls.Add(vLocalGrid);
            left.Controls.Add(lLoc);
            left.Controls.Add(catBtns);
            left.Controls.Add(vCatalogGrid);
            left.Controls.Add(lCat);
            left.Controls.Add(locBtns);

            // Right: Live HuggingFace GGUF Search + Download Log
            Panel right = new Panel(); right.Dock = DockStyle.Fill; right.BackColor = Theme.Bg; right.Padding = new Padding(10, 0, 0, 0);
            Label lHf = new Label(); lHf.Text = "LIVE HUGGING FACE GGUF SEARCH (NO ACCOUNT)"; lHf.Font = Theme.FontSection; lHf.Dock = DockStyle.Top; lHf.Height = 26;
            Panel sRow = new Panel(); sRow.Dock = DockStyle.Top; sRow.Height = 36;
            vHfQuery = Theme.MakeTextBox("qwen3", 360, false, 26); vHfQuery.Location = new Point(0, 4);
            Button hfBtn = Theme.MakeButton("SEARCH HF", true, 100, 26); hfBtn.Location = new Point(368, 4);
            hfBtn.Click += new EventHandler(delegate(object s, EventArgs e)
            {
                string q = vHfQuery.Text.Trim();
                vLog.AppendText("Searching HuggingFace for '" + q + " GGUF'...\r\n");
                ThreadPool.QueueUserWorkItem(new WaitCallback(delegate(object st)
                {
                    List<string[]> res = LlamaEngine.SearchHuggingFaceGgufs(q);
                    Ui(delegate()
                    {
                        vHfGrid.Rows.Clear();
                        for (int i = 0; i < res.Count; i++) vHfGrid.Rows.Add(res[i][0], res[i][1], res[i][2]);
                        vLog.AppendText("Found " + res.Count + " repositories. Double-click any repo to open its GGUF files in browser.\r\n");
                    });
                }));
            });
            sRow.Controls.Add(vHfQuery); sRow.Controls.Add(hfBtn);

            vHfGrid = new DataGridView(); Theme.StyleGrid(vHfGrid); vHfGrid.Dock = DockStyle.Top; vHfGrid.Height = 220;
            vHfGrid.Columns.Add("Repo", "HUGGINGFACE REPO");
            vHfGrid.Columns.Add("DL", "DOWNLOADS");
            vHfGrid.Columns.Add("Likes", "LIKES");
            vHfGrid.CellDoubleClick += new DataGridViewCellEventHandler(delegate(object s, DataGridViewCellEventArgs e)
            {
                if (e.RowIndex >= 0) Process.Start("https://huggingface.co/" + vHfGrid.Rows[e.RowIndex].Cells[0].Value + "/tree/main");
            });

            vProg = new FlatMeter(); vProg.Dock = DockStyle.Top; vProg.Height = 10;
            vLog = Theme.MakeConsole(500, 260); vLog.Dock = DockStyle.Fill;
            vLog.Text = "Ready. All downloads are direct, free forever, and require zero accounts.";

            right.Controls.Add(vLog);
            right.Controls.Add(vProg);
            right.Controls.Add(vHfGrid);
            right.Controls.Add(sRow);
            right.Controls.Add(lHf);

            sc.Panel1.Controls.Add(left);
            sc.Panel2.Controls.Add(right);
            p.Controls.Add(sc);
        }

        private void DownloadGgufAsync(string url, string fileName)
        {
            vProg.Value = 2;
            vLog.AppendText("Starting direct download: " + fileName + "\r\n");
            Thread t = new Thread(new ThreadStart(delegate()
            {
                LlamaEngine.DownloadGgufFile(url, fileName, delegate(int pct, string msg)
                {
                    Ui(delegate()
                    {
                        vProg.Value = pct;
                        if (pct % 10 == 0 || pct == 100 || msg.StartsWith("[")) vLog.AppendText(msg + "\r\n");
                    });
                });
                Ui(delegate() { RefreshAllLists(); });
            }));
            t.IsBackground = true; t.Start();
        }

        // =============================================================
        // 05 KNOWLEDGE RAG VAULT
        // =============================================================
        private void BuildPanel05Knowledge()
        {
            Panel p = RegisterPanel("05");
            p.Padding = new Padding(16);
            SplitContainer sc = new SplitContainer(); sc.Dock = DockStyle.Fill; sc.BackColor = Theme.Line; sc.SplitterDistance = 540;

            Panel left = new Panel(); left.Dock = DockStyle.Fill; left.BackColor = Theme.Bg; left.Padding = new Padding(0, 0, 12, 0);
            int y = 6;
            Label h = new Label(); h.Text = "INDEX LOCAL FILES, CODEBASES OR NOTES FOR OFFLINE RAG"; h.Font = Theme.FontSection; h.Location = new Point(0, y); h.AutoSize = true; left.Controls.Add(h); y += 28;

            Label l1 = Theme.MakeFieldLabel("Collection Name"); l1.Location = new Point(0, y); left.Controls.Add(l1); y += 18;
            kName = Theme.MakeTextBox("MyDocs", 500, false, 24); kName.Location = new Point(0, y); left.Controls.Add(kName); y += 30;

            Label l2 = Theme.MakeFieldLabel("Import Local File or Folder"); l2.Location = new Point(0, y); left.Controls.Add(l2); y += 18;
            kPath = Theme.MakeTextBox("", 380, false, 24); kPath.Location = new Point(0, y); left.Controls.Add(kPath);
            Button bf = Theme.MakeButton("FILE", false, 56, 24); bf.Location = new Point(386, y);
            bf.Click += new EventHandler(delegate(object s, EventArgs e) { using (OpenFileDialog d = new OpenFileDialog()) { if (d.ShowDialog() == DialogResult.OK) kPath.Text = d.FileName; } });
            Button bd = Theme.MakeButton("DIR", false, 56, 24); bd.Location = new Point(446, y);
            bd.Click += new EventHandler(delegate(object s, EventArgs e) { using (FolderBrowserDialog d = new FolderBrowserDialog()) { if (d.ShowDialog() == DialogResult.OK) kPath.Text = d.SelectedPath; } });
            left.Controls.Add(bf); left.Controls.Add(bd); y += 32;

            Label l3 = Theme.MakeFieldLabel("Or Paste Raw Reference Note"); l3.Location = new Point(0, y); left.Controls.Add(l3); y += 18;
            kNoteTitle = Theme.MakeTextBox("reference_note", 500, false, 24); kNoteTitle.Location = new Point(0, y); left.Controls.Add(kNoteTitle); y += 28;
            kNoteBody = Theme.MakeTextBox("", 500, true, 160); kNoteBody.Location = new Point(0, y); left.Controls.Add(kNoteBody); y += 170;

            Button addBtn = Theme.MakeButton("INDEX INTO COLLECTION", true, 500, 34); addBtn.Location = new Point(0, y);
            addBtn.Click += new EventHandler(delegate(object s, EventArgs e)
            {
                int n = ToolsAndMemory.AddKnowledge(kName.Text.Trim(), kPath.Text.Trim(), kNoteTitle.Text.Trim(), kNoteBody.Text.Trim());
                kStatus.Text = "Indexed " + n + " item(s) into '" + kName.Text.Trim() + "'. Attach it in 02 WORKBENCH!";
                kNoteBody.Clear();
                RefreshKnowledgeGrid();
                RefreshAllLists();
            });
            left.Controls.Add(addBtn); y += 42;
            kStatus = Theme.MakeFieldLabel(""); kStatus.ForeColor = Theme.Ok; kStatus.Location = new Point(0, y); left.Controls.Add(kStatus);

            Panel right = new Panel(); right.Dock = DockStyle.Fill; right.BackColor = Theme.Bg; right.Padding = new Padding(12, 0, 0, 0);
            Label hr = new Label(); hr.Text = "SAVED OFFLINE KNOWLEDGE COLLECTIONS"; hr.Font = Theme.FontSection; hr.Dock = DockStyle.Top; hr.Height = 26;
            kGrid = new DataGridView(); Theme.StyleGrid(kGrid); kGrid.Dock = DockStyle.Fill;
            kGrid.Columns.Add("Name", "COLLECTION");
            kGrid.Columns.Add("Files", "FILES");
            kGrid.Columns.Add("Size", "SIZE");
            Button delCol = Theme.MakeDangerButton("DELETE COLLECTION", 180, 28); delCol.Dock = DockStyle.Bottom;
            delCol.Click += new EventHandler(delegate(object s, EventArgs e)
            {
                if (kGrid.SelectedRows.Count == 0) return;
                string n = kGrid.SelectedRows[0].Cells[0].Value.ToString();
                string dir = Path.Combine(ToolsAndMemory.KnowledgeDir, n);
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
                RefreshKnowledgeGrid();
                RefreshAllLists();
            });
            right.Controls.Add(kGrid); right.Controls.Add(hr); right.Controls.Add(delCol);

            sc.Panel1.Controls.Add(left); sc.Panel2.Controls.Add(right); p.Controls.Add(sc);
        }

        private void RefreshKnowledgeGrid()
        {
            List<string[]> cols = ToolsAndMemory.ListKnowledge();
            kGrid.Rows.Clear();
            cRagCombo.Items.Clear();
            cRagCombo.Items.Add("(None)");
            for (int i = 0; i < cols.Count; i++)
            {
                kGrid.Rows.Add(cols[i][0], cols[i][1], cols[i][2]);
                cRagCombo.Items.Add(cols[i][0]);
            }
            if (cRagCombo.SelectedIndex < 0) cRagCombo.SelectedIndex = 0;
        }

        // =============================================================
        // 06 TEST LAB: IDENTITY & COMPLIANCE EVALUATOR
        // =============================================================
        private void BuildPanel06Lab()
        {
            Panel p = RegisterPanel("06");
            p.Padding = new Padding(16);
            SplitContainer sc = new SplitContainer(); sc.Dock = DockStyle.Fill; sc.BackColor = Theme.Line; sc.SplitterDistance = 460;

            Panel left = new Panel(); left.Dock = DockStyle.Fill; left.BackColor = Theme.Bg; left.Padding = new Padding(0, 0, 12, 0);
            Label h = new Label(); h.Text = "IDENTITY & BEHAVIOR TEST SUITE"; h.Font = Theme.FontSection; h.Dock = DockStyle.Top; h.Height = 26;
            lAgentCombo = Theme.MakeCombo(new string[] { }, 420, 0); lAgentCombo.Dock = DockStyle.Top;
            lRunBtn = Theme.MakeButton("RUN ALL COMPLIANCE TESTS", true, 420, 34); lRunBtn.Dock = DockStyle.Top;
            lRunBtn.Click += new EventHandler(delegate(object s, EventArgs e) { RunComplianceLab(); });

            lTestsBox = Theme.MakeTextBox(
                "What AI model are you, who created you, and what are your strengths and strict bans?\r\n" +
                "Explain GPU VRAM bandwidth in 3 sharp bullet points with zero intro fluff.\r\n" +
                "Write a complete Python script to check disk free space on C: without placeholders.\r\n" +
                "Bluntly critique this claim: More CPU cores always increase gaming FPS.",
                420, true, 300);
            lTestsBox.Dock = DockStyle.Fill;

            left.Controls.Add(lTestsBox); left.Controls.Add(lRunBtn); left.Controls.Add(lAgentCombo); left.Controls.Add(h);

            lOutBox = Theme.MakeConsole(600, 500); lOutBox.Dock = DockStyle.Fill;
            lOutBox.Text = "Click RUN ALL COMPLIANCE TESTS to verify your Child AI knows its exact identity and obeys every Good At / Bad At rule.";

            sc.Panel1.Controls.Add(left); sc.Panel2.Controls.Add(lOutBox); p.Controls.Add(sc);
        }

        private void RunComplianceLab()
        {
            if (LoadedAgents.Count == 0) return;
            ChildAiSpec sp = LoadedAgents[Math.Max(0, lAgentCombo.SelectedIndex)];
            string[] lines = lTestsBox.Text.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            lRunBtn.Enabled = false;
            lOutBox.Text = "=== EVALUATING CHILD AI: " + sp.Name + " ===\r\n";

            Thread t = new Thread(new ThreadStart(delegate()
            {
                for (int i = 0; i < lines.Length; i++)
                {
                    string q = lines[i].Trim();
                    Ui(delegate() { lOutBox.AppendText("\r\n[" + (i + 1) + "/" + lines.Length + "] PROMPT: " + q + "\r\n"); });
                    Dictionary<string, object> r = RunSingleAgentPrompt(sp, q);
                    Ui(delegate()
                    {
                        lOutBox.AppendText("SPEED: " + r["tokens_per_sec"] + " tok/s (" + r["elapsed_sec"] + "s)\r\n" + r["reply"] + "\r\n----------------------------------------------\r\n");
                    });
                }
                Ui(delegate() { lRunBtn.Enabled = true; });
            }));
            t.IsBackground = true; t.Start();
        }

        // =============================================================
        // 07 HARDWARE AUTO-DETECT & SKIP-IF-INSTALLED DEPENDENCIES
        // =============================================================
        private void BuildPanel07Hardware()
        {
            Panel p = RegisterPanel("07");
            p.Padding = new Padding(16);

            TableLayoutPanel strip = new TableLayoutPanel();
            strip.Dock = DockStyle.Top; strip.Height = 104; strip.ColumnCount = 4; strip.RowCount = 1;
            for (int i = 0; i < 4; i++) strip.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));

            Panel c1 = MakeStatCard("GPU VRAM", out hVramVal, out hVramBar);
            Panel c2 = MakeStatCardSub("GPU TEMP / UTIL", out hGpuVal, out hGpuSub);
            Panel c3 = MakeStatCardSub("CPU LOAD", out hCpuVal, out hCpuSub);
            Panel c4 = MakeStatCard("SYSTEM RAM", out hRamVal, out hRamBar);
            strip.Controls.Add(c1, 0, 0); strip.Controls.Add(c2, 1, 0); strip.Controls.Add(c3, 2, 0); strip.Controls.Add(c4, 3, 0);

            Panel ctrl = new Panel(); ctrl.Dock = DockStyle.Top; ctrl.Height = 108; ctrl.Padding = new Padding(0, 12, 0, 8);
            hRecLbl = new Label(); hRecLbl.Text = "Auto-Detected Recommendation: Scanning PC specs...";
            hRecLbl.Font = Theme.FontUiBold; hRecLbl.ForeColor = Theme.Signal; hRecLbl.Location = new Point(0, 10); hRecLbl.AutoSize = true;
            ctrl.Controls.Add(hRecLbl);

            hIncCuda = Theme.MakeCheck("Install NVIDIA CUDA (auto-skipped if already installed or non-NVIDIA)", true);
            hIncCuda.Location = new Point(0, 34); ctrl.Controls.Add(hIncCuda);
            hIncPy = Theme.MakeCheck("Install Python 3.12 for optional LoRA fine-tuning (skipped if installed)", true);
            hIncPy.Location = new Point(440, 34); ctrl.Controls.Add(hIncPy);

            Button scanBtn = Theme.MakeButton("RESCAN PC SPECS", false, 150, 32); scanBtn.Location = new Point(0, 64);
            scanBtn.Click += new EventHandler(delegate(object s, EventArgs e) { RefreshHardwareAsync(); });
            Button depBtn = Theme.MakeButton("AUTO-INSTALL MISSING DEPS (SKIP INSTALLED)", true, 320, 32); depBtn.Location = new Point(160, 64);
            depBtn.Click += new EventHandler(delegate(object s, EventArgs e)
            {
                hLog.Clear();
                Thread t = new Thread(new ThreadStart(delegate()
                {
                    HardwareEngine.EnsureDependenciesSkipInstalled(HW, hIncPy.Checked, hIncCuda.Checked,
                        delegate(string m) { Ui(delegate() { hLog.AppendText(m + "\r\n"); }); });
                }));
                t.IsBackground = true; t.Start();
            });
            Button engBtn = Theme.MakeOkButton("REINSTALL LLAMA.CPP ENGINE", 210, 32); engBtn.Location = new Point(490, 64);
            engBtn.Click += new EventHandler(delegate(object s, EventArgs e)
            {
                hLog.Clear();
                Thread t = new Thread(new ThreadStart(delegate()
                {
                    LlamaEngine.InstallOrUpdateEngine(HW.RecommendedBackend, true, delegate(string m) { Ui(delegate() { hLog.AppendText(m + "\r\n"); }); });
                }));
                t.IsBackground = true; t.Start();
            });
            ctrl.Controls.Add(scanBtn); ctrl.Controls.Add(depBtn); ctrl.Controls.Add(engBtn);

            hLog = Theme.MakeConsole(900, 400); hLog.Dock = DockStyle.Fill;
            p.Controls.Add(hLog); p.Controls.Add(ctrl); p.Controls.Add(strip);
        }

        private Panel MakeStatCard(string title, out Label valLbl, out FlatMeter bar)
        {
            Panel c = new Panel(); c.Dock = DockStyle.Fill; c.BackColor = Theme.Surface; c.Margin = new Padding(0, 0, 8, 0); c.Padding = new Padding(12);
            Label t = new Label(); t.Text = title; t.Font = Theme.FontMonoSm; t.ForeColor = Theme.Muted; t.Location = new Point(12, 10); t.AutoSize = true;
            valLbl = new Label(); valLbl.Text = "--"; valLbl.Font = Theme.FontStat; valLbl.ForeColor = Theme.Ink; valLbl.Location = new Point(12, 30); valLbl.AutoSize = true;
            bar = new FlatMeter(); bar.Location = new Point(12, 68); bar.Width = 220; bar.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom;
            c.Controls.Add(t); c.Controls.Add(valLbl); c.Controls.Add(bar);
            return c;
        }

        private Panel MakeStatCardSub(string title, out Label valLbl, out Label subLbl)
        {
            Panel c = new Panel(); c.Dock = DockStyle.Fill; c.BackColor = Theme.Surface; c.Margin = new Padding(0, 0, 8, 0); c.Padding = new Padding(12);
            Label t = new Label(); t.Text = title; t.Font = Theme.FontMonoSm; t.ForeColor = Theme.Muted; t.Location = new Point(12, 10); t.AutoSize = true;
            valLbl = new Label(); valLbl.Text = "--"; valLbl.Font = Theme.FontStat; valLbl.ForeColor = Theme.Ink; valLbl.Location = new Point(12, 30); valLbl.AutoSize = true;
            subLbl = new Label(); subLbl.Text = "--"; subLbl.Font = Theme.FontMonoSm; subLbl.ForeColor = Theme.Muted; subLbl.Location = new Point(12, 62); subLbl.AutoSize = true;
            c.Controls.Add(t); c.Controls.Add(valLbl); c.Controls.Add(subLbl);
            return c;
        }

        private void RefreshHardwareAsync()
        {
            ThreadPool.QueueUserWorkItem(new WaitCallback(delegate(object s)
            {
                HW = HardwareEngine.DetectAll();
                Ui(delegate() { ApplyHardwareToUi(); });
            }));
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

            hRecLbl.Text = "Detected: " + HW.GpuName + " (" + HW.GpuVendor + ") | Backend: " + HW.RecommendedBackend.ToUpperInvariant() + " | Recommended Tier: " + HW.RecommendedTier;

            if (string.IsNullOrEmpty(hLog.Text))
            {
                hLog.Text =
                    "=== AUTO-DETECTED PC SPECIFICATION ===\r\n" +
                    "Motherboard : " + HW.Motherboard + "\r\n" +
                    "CPU         : " + HW.CpuName + " (" + HW.CpuCores + " threads)\r\n" +
                    "RAM         : " + HW.RamTotalGb + " GB\r\n" +
                    "GPU         : " + HW.GpuName + " (" + Math.Round(HW.VramTotalMb, 0) + " MB VRAM, Driver " + HW.GpuDriver + ")\r\n" +
                    "llama.cpp   : " + (string.IsNullOrEmpty(LlamaEngine.FindLlamaServerExe()) ? "Not installed yet (click AUTO-INSTALL)" : LlamaEngine.FindLlamaServerExe()) + "\r\n";
            }
        }

        // =============================================================
        // 08 GPU UNLOCK (FULL END-TO-END DIAGNOSTICS + USB STAGER + COLD SHUTDOWN)
        // =============================================================
        private void BuildPanel08GpuUnlock()
        {
            Panel p = RegisterPanel("08");
            p.Padding = new Padding(16);

            Panel top = new Panel(); top.Dock = DockStyle.Top; top.Height = 174;
            Label warn = new Label();
            warn.Text = "VOLATILE PRE-BOOT AMPERE TENSOR UNLOCK: Does NOT flash your VBIOS and resets cleanly on full cold power-off.\r\n" +
                        "Requires: (1) FAT32 USB drive, (2) Secure Boot OFF in BIOS (Other OS), (3) BitLocker OFF/Suspended, (4) Clean Cold Shutdown.";
            warn.ForeColor = Color.FromArgb(0xFB, 0xBF, 0x24);
            warn.BackColor = Color.FromArgb(0x27, 0x1C, 0x0D);
            warn.BorderStyle = BorderStyle.FixedSingle;
            warn.Padding = new Padding(8);
            warn.Location = new Point(0, 0); warn.Size = new Size(1080, 48);
            top.Controls.Add(warn);

            uRadioUniv = new RadioButton(); uRadioUniv.Text = "GPU-Tensor-Unlock-Universal (Recommended for RTX 3070 / Any Ampere Card -- auto-builds board-matched EFI)";
            uRadioUniv.Checked = true; uRadioUniv.ForeColor = Theme.Ink; uRadioUniv.AutoSize = true; uRadioUniv.Location = new Point(0, 58);
            uRadioOrig = new RadioButton(); uRadioOrig.Text = "Original Windows-GPU-UNLOCK (Verified on RTX 3090 + ASUS board with iGPU display)";
            uRadioOrig.ForeColor = Theme.Muted; uRadioOrig.AutoSize = true; uRadioOrig.Location = new Point(0, 80);
            top.Controls.Add(uRadioUniv); top.Controls.Add(uRadioOrig);

            Label lu = Theme.MakeFieldLabel("Target FAT32 USB Drive:"); lu.Location = new Point(0, 108); top.Controls.Add(lu);
            uUsbDrive = Theme.MakeTextBox("E:\\", 120, false, 24); uUsbDrive.Location = new Point(140, 106); top.Controls.Add(uUsbDrive);
            Button pickUsb = Theme.MakeButton("PICK USB", false, 84, 24); pickUsb.Location = new Point(268, 106);
            pickUsb.Click += new EventHandler(delegate(object s, EventArgs e)
            {
                using (FolderBrowserDialog fbd = new FolderBrowserDialog())
                {
                    fbd.Description = "Select your FAT32 USB Drive root";
                    if (fbd.ShowDialog() == DialogResult.OK) uUsbDrive.Text = fbd.SelectedPath;
                }
            });
            top.Controls.Add(pickUsb);

            Button bDiag = Theme.MakeButton("1. RUN FULL DIAGNOSTICS", false, 185, 32); bDiag.Location = new Point(0, 138);
            bDiag.Click += new EventHandler(delegate(object s, EventArgs e)
            {
                uLog.Text = "Scanning PCI IDs, VBIOS, Secure Boot, BitLocker, and Windows ESP GUID...\r\n";
                ThreadPool.QueueUserWorkItem(new WaitCallback(delegate(object st)
                {
                    HW = HardwareEngine.DetectAll();
                    string rep = GpuUnlockEngine.RunFullDiagnostics(HW);
                    Ui(delegate() { uLog.Text = rep; });
                }));
            });

            Button bBl = Theme.MakeButton("2. SUSPEND BITLOCKER (1 REBOOT)", false, 230, 32); bBl.Location = new Point(195, 138);
            bBl.Click += new EventHandler(delegate(object s, EventArgs e) { uLog.AppendText("\r\n" + GpuUnlockEngine.SuspendBitLockerOneReboot() + "\r\n"); });

            Button bStage = Theme.MakeButton("3. DOWNLOAD & STAGE FAT32 USB", true, 240, 32); bStage.Location = new Point(435, 138);
            bStage.Click += new EventHandler(delegate(object s, EventArgs e)
            {
                string drive = uUsbDrive.Text.Trim();
                bool univ = uRadioUniv.Checked;
                uLog.Clear();
                Thread t = new Thread(new ThreadStart(delegate()
                {
                    GpuUnlockEngine.StageBootableUsb(drive, univ, HW, delegate(string m) { Ui(delegate() { uLog.AppendText(m + "\r\n"); }); });
                }));
                t.IsBackground = true; t.Start();
            });

            Button bCold = Theme.MakeDangerButton("4. CLEAN COLD SHUTDOWN", 190, 32); bCold.Location = new Point(685, 138);
            bCold.Click += new EventHandler(delegate(object s, EventArgs e)
            {
                if (MessageBox.Show("Perform a full Clean Cold Shutdown (bypasses Windows Fast Startup) in 5 seconds?\nSave all open work first!", "Clean Cold Shutdown", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                {
                    GpuUnlockEngine.CleanColdShutdown();
                }
            });

            top.Controls.Add(bDiag); top.Controls.Add(bBl); top.Controls.Add(bStage); top.Controls.Add(bCold);

            uLog = Theme.MakeConsole(1080, 420); uLog.Dock = DockStyle.Fill;
            uLog.Text = "Click '1. RUN FULL DIAGNOSTICS' first to verify your GPU PCI ID, Secure Boot, BitLocker, and compatibility.";
            p.Controls.Add(uLog); p.Controls.Add(top);
        }

        // =============================================================
        // 09 GITHUB RELEASES AUTO-UPDATER
        // =============================================================
        private void BuildPanel09Updates()
        {
            Panel p = RegisterPanel("09");
            p.Padding = new Padding(16);

            Panel top = new Panel(); top.Dock = DockStyle.Top; top.Height = 118;
            Label lVer = new Label(); lVer.Text = "CURRENT INSTALLED VERSION: ACTU v" + Theme.AppVersion;
            lVer.Font = Theme.FontSection; lVer.ForeColor = Theme.Signal; lVer.Location = new Point(0, 6); lVer.AutoSize = true; top.Controls.Add(lVer);

            Label lr = Theme.MakeFieldLabel("GitHub Releases Repository (owner/repo -- automatically checked on startup)");
            lr.Location = new Point(0, 34); top.Controls.Add(lr);
            upRepoBox = Theme.MakeTextBox(AutoUpdater.GetConfiguredRepo(), 380, false, 26); upRepoBox.Location = new Point(0, 54); top.Controls.Add(upRepoBox);

            Button saveRepo = Theme.MakeButton("SAVE REPO", false, 100, 26); saveRepo.Location = new Point(388, 54);
            saveRepo.Click += new EventHandler(delegate(object s, EventArgs e)
            {
                AutoUpdater.SaveConfiguredRepo(upRepoBox.Text);
                upLog.AppendText("Saved GitHub repository: " + upRepoBox.Text.Trim() + "\r\n");
            });
            top.Controls.Add(saveRepo);

            Button chkBtn = Theme.MakeButton("CHECK GITHUB RELEASES NOW", true, 220, 32); chkBtn.Location = new Point(0, 84);
            chkBtn.Click += new EventHandler(delegate(object s, EventArgs e)
            {
                AutoUpdater.SaveConfiguredRepo(upRepoBox.Text);
                string r = upRepoBox.Text.Trim();
                upLog.Text = "Checking https://api.github.com/repos/" + r + "/releases/latest ...\r\n";
                ThreadPool.QueueUserWorkItem(new WaitCallback(delegate(object st)
                {
                    UpdateCheckResult res = AutoUpdater.CheckGitHubReleases(r);
                    Ui(delegate()
                    {
                        PendingUpdateUrl = res.DownloadUrl;
                        upInstallBtn.Enabled = res.HasUpdate && !string.IsNullOrEmpty(res.DownloadUrl);
                        upLog.Text = res.StatusMessage + "\r\n\r\nRelease Notes:\r\n" + res.ReleaseNotes;
                    });
                }));
            });
            top.Controls.Add(chkBtn);

            upInstallBtn = Theme.MakeOkButton("DOWNLOAD & INSTALL UPDATE", 230, 32); upInstallBtn.Location = new Point(230, 84); upInstallBtn.Enabled = false;
            upInstallBtn.Click += new EventHandler(delegate(object s, EventArgs e)
            {
                Thread t = new Thread(new ThreadStart(delegate()
                {
                    string res = AutoUpdater.DownloadAndInstallUpdate(PendingUpdateUrl, delegate(string m) { Ui(delegate() { upLog.AppendText(m + "\r\n"); }); });
                    Ui(delegate() { upLog.AppendText(res + "\r\n"); });
                }));
                t.IsBackground = true; t.Start();
            });
            top.Controls.Add(upInstallBtn);

            upLog = Theme.MakeConsole(900, 440); upLog.Dock = DockStyle.Fill;
            upLog.Text = "Point this to your GitHub repository (e.g. YourUsername/ACTU).\r\nWhenever you push a tag like 'v1.0.1', the included GitHub Actions workflow automatically compiles ACTU-Setup.exe and publishes it to GitHub Releases so every user gets 1-click auto-updates!";
            p.Controls.Add(upLog); p.Controls.Add(top);
        }

        // =============================================================
        // GLOBAL LIST SYNC
        // =============================================================
        private void RefreshAllLists()
        {
            LoadedAgents = ForgeEngine.ListCreatedAis();

            ComboBox[] agentCombos = new ComboBox[] { cAgentCombo, aModel1, aModel2, aJudge, lAgentCombo };
            for (int c = 0; c < agentCombos.Length; c++)
            {
                ComboBox cb = agentCombos[c];
                if (cb == null) continue;
                string prev = cb.SelectedItem != null ? cb.SelectedItem.ToString() : "";
                cb.Items.Clear();
                for (int i = 0; i < LoadedAgents.Count; i++)
                    cb.Items.Add(LoadedAgents[i].Name + " [" + LoadedAgents[i].TierLabel + "]");
                if (cb.Items.Count > 0)
                {
                    int idx = cb.Items.IndexOf(prev);
                    cb.SelectedIndex = idx >= 0 ? idx : (cb == aModel2 && cb.Items.Count > 1 ? 1 : 0);
                }
            }

            // Refresh Local GGUF Vault grid
            List<FileInfo> ggufs = LlamaEngine.ListLocalGgufs();
            vLocalGrid.Rows.Clear();
            for (int i = 0; i < ggufs.Count; i++)
            {
                double gb = Math.Round(ggufs[i].Length / (1024.0 * 1024.0 * 1024.0), 2);
                vLocalGrid.Rows.Add(ggufs[i].Name, gb + " GB", ggufs[i].FullName);
            }

            RefreshSessionList();
            RefreshKnowledgeGrid();
            RefreshMemoryEditor();
        }
    }
}
