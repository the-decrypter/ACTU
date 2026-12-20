using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ACTU
{
    public static class Theme
    {
        public const string AppName = "ACTU";
        public const string AppFullName = "AI Creation Tool for the User";
        public const string AppVersion = "1.1.0";

        // Matte Obsidian Graphite Palette (Anti-AI-Slop Industrial Instrument)
        public static Color Bg         = Color.FromArgb(0x11, 0x11, 0x10);
        public static Color Surface    = Color.FromArgb(0x18, 0x18, 0x16);
        public static Color Well       = Color.FromArgb(0x0C, 0x0C, 0x0B);
        public static Color Elev       = Color.FromArgb(0x21, 0x21, 0x1E);
        public static Color Line       = Color.FromArgb(0x2C, 0x2C, 0x28);
        public static Color LineStrong = Color.FromArgb(0x42, 0x42, 0x3C);
        public static Color Ink        = Color.FromArgb(0xEC, 0xEC, 0xE8);
        public static Color Muted      = Color.FromArgb(0x94, 0x94, 0x8B);
        public static Color Dim        = Color.FromArgb(0x63, 0x63, 0x5C);
        public static Color Signal     = Color.FromArgb(0xE0, 0x4F, 0x16);
        public static Color Ok         = Color.FromArgb(0x22, 0xA0, 0x6B);
        public static Color OkSoft     = Color.FromArgb(0x13, 0x29, 0x1F);
        public static Color Warn       = Color.FromArgb(0xD9, 0x77, 0x06);
        public static Color WarnSoft   = Color.FromArgb(0x27, 0x1C, 0x0D);
        public static Color Ban        = Color.FromArgb(0xC9, 0x37, 0x2C);
        public static Color BanSoft    = Color.FromArgb(0x2C, 0x14, 0x13);

        public static Font FontTitle   = new Font("Bahnschrift", 14f, FontStyle.Bold);
        public static Font FontSection = new Font("Bahnschrift", 10.5f, FontStyle.Bold);
        public static Font FontUi      = new Font("Segoe UI", 9.25f, FontStyle.Regular);
        public static Font FontUiBold  = new Font("Segoe UI", 9.25f, FontStyle.Bold);
        public static Font FontSmall   = new Font("Segoe UI", 8.25f, FontStyle.Regular);
        public static Font FontMono    = new Font("Consolas", 9.25f, FontStyle.Regular);
        public static Font FontMonoSm  = new Font("Consolas", 8.25f, FontStyle.Regular);
        public static Font FontStat    = new Font("Consolas", 13.5f, FontStyle.Bold);

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [DllImport("user32.dll")]
        private static extern bool SetProcessDpiAwarenessContext(IntPtr dpiContext);

        public static void EnableCrispDpi()
        {
            try { SetProcessDpiAwarenessContext(new IntPtr(-4)); } // PER_MONITOR_AWARE_V2
            catch { }
        }

        public static void ApplyDarkTitleBar(Form form)
        {
            try
            {
                int v = 1;
                DwmSetWindowAttribute(form.Handle, 20, ref v, sizeof(int));
            }
            catch { }
        }

        public static string FormatSeconds(int sec)
        {
            if (sec <= 0) return "00m 00s";
            int h = sec / 3600;
            int m = (sec % 3600) / 60;
            int s = sec % 60;
            if (h > 0) return string.Format("{0}h {1:D2}m {2:D2}s", h, m, s);
            return string.Format("{0:D2}m {1:D2}s", m, s);
        }

        public static Button MakeButton(string text, bool primary, int height)
        {
            Button b = new Button();
            b.Text = text;
            b.Height = height;
            b.AutoSize = true;
            b.Padding = new Padding(10, 0, 10, 0);
            b.FlatStyle = FlatStyle.Flat;
            b.Font = FontUiBold;
            b.Cursor = Cursors.Hand;
            if (primary)
            {
                b.BackColor = Signal;
                b.ForeColor = Color.White;
                b.FlatAppearance.BorderColor = Signal;
                b.FlatAppearance.BorderSize = 1;
            }
            else
            {
                b.BackColor = Elev;
                b.ForeColor = Ink;
                b.FlatAppearance.BorderColor = LineStrong;
                b.FlatAppearance.BorderSize = 1;
            }
            return b;
        }

        public static Button MakeDangerButton(string text, int height)
        {
            Button b = MakeButton(text, false, height);
            b.BackColor = BanSoft;
            b.ForeColor = Color.FromArgb(0xF8, 0x71, 0x71);
            b.FlatAppearance.BorderColor = Ban;
            return b;
        }

        public static Button MakeOkButton(string text, int height)
        {
            Button b = MakeButton(text, false, height);
            b.BackColor = OkSoft;
            b.ForeColor = Color.FromArgb(0x4A, 0xDE, 0x80);
            b.FlatAppearance.BorderColor = Ok;
            return b;
        }

        public static TextBox MakeTextBox(string initial, bool multiline, int height)
        {
            TextBox tb = new TextBox();
            tb.Text = initial;
            tb.Multiline = multiline;
            tb.Dock = DockStyle.Fill;
            if (multiline)
            {
                tb.MinimumSize = new Size(80, height);
                tb.Height = height;
                tb.ScrollBars = ScrollBars.Vertical;
            }
            tb.BackColor = Well;
            tb.ForeColor = Ink;
            tb.BorderStyle = BorderStyle.FixedSingle;
            tb.Font = FontUi;
            return tb;
        }

        public static TextBox MakeConsole(int minHeight)
        {
            TextBox tb = new TextBox();
            tb.Multiline = true;
            tb.ReadOnly = true;
            tb.ScrollBars = ScrollBars.Vertical;
            tb.Dock = DockStyle.Fill;
            tb.MinimumSize = new Size(100, minHeight);
            tb.BackColor = Well;
            tb.ForeColor = Color.FromArgb(0xD8, 0xD8, 0xD2);
            tb.BorderStyle = BorderStyle.FixedSingle;
            tb.Font = FontMono;
            return tb;
        }

        public static ComboBox MakeCombo(string[] items, int selectedIdx)
        {
            ComboBox cb = new ComboBox();
            cb.DropDownStyle = ComboBoxStyle.DropDownList;
            cb.FlatStyle = FlatStyle.Flat;
            cb.BackColor = Well;
            cb.ForeColor = Ink;
            cb.Font = FontUi;
            cb.Dock = DockStyle.Fill;
            if (items != null)
            {
                for (int i = 0; i < items.Length; i++) cb.Items.Add(items[i]);
                if (cb.Items.Count > 0) cb.SelectedIndex = Math.Min(selectedIdx, cb.Items.Count - 1);
            }
            return cb;
        }

        public static NumericUpDown MakeNum(decimal val, decimal min, decimal max, decimal inc, int dec)
        {
            NumericUpDown n = new NumericUpDown();
            n.DecimalPlaces = dec;
            n.Minimum = min;
            n.Maximum = max;
            n.Increment = inc;
            n.Value = val;
            n.Dock = DockStyle.Fill;
            n.BackColor = Well;
            n.ForeColor = Ink;
            n.BorderStyle = BorderStyle.FixedSingle;
            n.Font = FontMono;
            return n;
        }

        public static Label MakeLabel(string text, bool muted)
        {
            Label l = new Label();
            l.Text = text;
            l.ForeColor = muted ? Muted : Ink;
            l.Font = muted ? FontSmall : FontUi;
            l.AutoSize = true;
            l.Margin = new Padding(0, 6, 0, 2);
            return l;
        }

        public static Panel MakeSectionBar(string title)
        {
            Panel p = new Panel();
            p.Dock = DockStyle.Top;
            p.Height = 28;
            p.Margin = new Padding(0, 8, 0, 6);
            p.Paint += new PaintEventHandler(delegate(object s, PaintEventArgs e)
            {
                using (Pen pen = new Pen(Line)) e.Graphics.DrawLine(pen, 0, p.Height - 1, p.Width, p.Height - 1);
            });
            Label l = new Label();
            l.Text = title;
            l.Font = FontSection;
            l.ForeColor = Ink;
            l.AutoSize = true;
            l.Location = new Point(0, 4);
            p.Controls.Add(l);
            return p;
        }

        public static CheckBox MakeCheck(string text, bool isChecked)
        {
            CheckBox cb = new CheckBox();
            cb.Text = text;
            cb.Checked = isChecked;
            cb.ForeColor = Ink;
            cb.BackColor = Color.Transparent;
            cb.Font = FontUi;
            cb.AutoSize = true;
            cb.Margin = new Padding(0, 4, 14, 4);
            return cb;
        }

        public static Panel MakeField(string caption, Control input)
        {
            TableLayoutPanel t = new TableLayoutPanel();
            t.Dock = DockStyle.Fill;
            t.ColumnCount = 1;
            t.RowCount = 2;
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            t.Margin = new Padding(0, 0, 10, 6);
            t.Padding = new Padding(0);
            t.AutoSize = true;

            Label lbl = MakeLabel(caption, true);
            lbl.Margin = new Padding(0, 2, 0, 3);
            input.Margin = new Padding(0);
            t.Controls.Add(lbl, 0, 0);
            t.Controls.Add(input, 0, 1);
            return t;
        }

        public static void StyleGrid(DataGridView g)
        {
            g.BackgroundColor = Well;
            g.GridColor = Line;
            g.BorderStyle = BorderStyle.FixedSingle;
            g.EnableHeadersVisualStyles = false;
            g.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single;
            g.ColumnHeadersDefaultCellStyle.BackColor = Surface;
            g.ColumnHeadersDefaultCellStyle.ForeColor = Muted;
            g.ColumnHeadersDefaultCellStyle.Font = FontMonoSm;
            g.DefaultCellStyle.BackColor = Well;
            g.DefaultCellStyle.ForeColor = Ink;
            g.DefaultCellStyle.SelectionBackColor = Color.FromArgb(0x2E, 0x1B, 0x12);
            g.DefaultCellStyle.SelectionForeColor = Color.White;
            g.DefaultCellStyle.Font = FontMonoSm;
            g.RowHeadersVisible = false;
            g.AllowUserToAddRows = false;
            g.AllowUserToDeleteRows = false;
            g.ReadOnly = true;
            g.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            g.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        }
    }

    // Crisp flat hardware meter bar
    public class FlatMeter : Control
    {
        private int _value = 0;
        public int Value
        {
            get { return _value; }
            set { _value = Math.Max(0, Math.Min(100, value)); this.Invalidate(); }
        }
        public Color FillColor = Theme.Signal;

        public FlatMeter()
        {
            this.DoubleBuffered = true;
            this.Height = 8;
            this.Dock = DockStyle.Top;
            this.BackColor = Theme.Well;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            using (SolidBrush bg = new SolidBrush(Theme.Well))
            {
                e.Graphics.FillRectangle(bg, this.ClientRectangle);
            }
            int w = (int)(this.Width * (_value / 100.0));
            if (w > 0)
            {
                using (SolidBrush fg = new SolidBrush(FillColor))
                {
                    e.Graphics.FillRectangle(fg, 0, 0, w, this.Height);
                }
            }
            using (Pen border = new Pen(Theme.Line))
            {
                e.Graphics.DrawRectangle(border, 0, 0, this.Width - 1, this.Height - 1);
            }
        }
    }

    // Custom Sleek Hardware Slider (replaces ugly giant WinForms TrackBar!)
    public class FlatSlider : Control
    {
        public int Minimum = 1;
        public int Maximum = 10;
        private int _val = 5;
        public string Suffix = "";
        public event EventHandler ValueChanged;
        private bool Dragging = false;

        public int Value
        {
            get { return _val; }
            set
            {
                int clamped = Math.Max(Minimum, Math.Min(Maximum, value));
                if (clamped != _val)
                {
                    _val = clamped;
                    this.Invalidate();
                    if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
                }
            }
        }

        public FlatSlider(int min, int max, int initial, string suffix)
        {
            this.DoubleBuffered = true;
            this.Minimum = min;
            this.Maximum = max;
            this._val = initial;
            this.Suffix = suffix ?? "";
            this.Height = 24;
            this.Dock = DockStyle.Fill;
            this.Cursor = Cursors.Hand;
            this.BackColor = Theme.Bg;
        }

        private void UpdateFromMouse(int x)
        {
            int trackW = Math.Max(20, this.Width - 54);
            double ratio = Math.Max(0.0, Math.Min(1.0, (x - 4.0) / (double)trackW));
            Value = Minimum + (int)Math.Round(ratio * (Maximum - Minimum));
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Dragging = true;
            UpdateFromMouse(e.X);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (Dragging) UpdateFromMouse(e.X);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            Dragging = false;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            int trackW = Math.Max(20, this.Width - 54);
            int cy = this.Height / 2;
            Rectangle track = new Rectangle(4, cy - 3, trackW, 6);

            using (SolidBrush well = new SolidBrush(Theme.Well)) g.FillRectangle(well, track);
            double pct = (Maximum > Minimum) ? (_val - Minimum) / (double)(Maximum - Minimum) : 0.0;
            int fillW = (int)(trackW * pct);
            if (fillW > 0)
            {
                using (SolidBrush sig = new SolidBrush(Theme.Signal)) g.FillRectangle(sig, 4, cy - 3, fillW, 6);
            }
            using (Pen border = new Pen(Theme.LineStrong)) g.DrawRectangle(border, track);

            int thumbX = 4 + fillW;
            using (SolidBrush thumb = new SolidBrush(Theme.Ink)) g.FillRectangle(thumb, thumbX - 3, cy - 7, 6, 14);

            string txt = _val.ToString() + Suffix;
            using (SolidBrush ink = new SolidBrush(Theme.Ink))
            {
                StringFormat sf = new StringFormat();
                sf.Alignment = StringAlignment.Far;
                sf.LineAlignment = StringAlignment.Center;
                g.DrawString(txt, Theme.FontMonoSm, ink, new RectangleF(trackW + 8, 0, this.Width - trackW - 10, this.Height), sf);
            }
        }
    }

    public class TraitToggle : Button
    {
        public bool IsGood;
        public bool ActiveState;

        public TraitToggle(string text, bool isGood, bool initial)
        {
            this.Text = text;
            this.IsGood = isGood;
            this.ActiveState = initial;
            this.AutoSize = true;
            this.Padding = new Padding(5, 2, 5, 2);
            this.Margin = new Padding(0, 0, 5, 5);
            this.FlatStyle = FlatStyle.Flat;
            this.Font = Theme.FontSmall;
            this.Cursor = Cursors.Hand;
            UpdateLook();
            this.Click += new EventHandler(delegate(object s, EventArgs e)
            {
                ActiveState = !ActiveState;
                UpdateLook();
            });
        }

        public void SetState(bool on)
        {
            ActiveState = on;
            UpdateLook();
        }

        private void UpdateLook()
        {
            if (ActiveState)
            {
                if (IsGood)
                {
                    this.BackColor = Theme.OkSoft;
                    this.ForeColor = Color.FromArgb(0x4A, 0xDE, 0x80);
                    this.FlatAppearance.BorderColor = Theme.Ok;
                }
                else
                {
                    this.BackColor = Theme.BanSoft;
                    this.ForeColor = Color.FromArgb(0xF8, 0x71, 0x71);
                    this.FlatAppearance.BorderColor = Theme.Ban;
                }
            }
            else
            {
                this.BackColor = Theme.Well;
                this.ForeColor = Theme.Muted;
                this.FlatAppearance.BorderColor = Theme.LineStrong;
            }
        }
    }
}
