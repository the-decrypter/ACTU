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
        public const string AppVersion = "1.0.0";

        // Matte Obsidian Graphite Palette (Zero Neon, Zero Gradients, Zero Glass)
        public static Color Bg         = Color.FromArgb(0x11, 0x11, 0x10);
        public static Color Surface    = Color.FromArgb(0x18, 0x18, 0x16);
        public static Color Well       = Color.FromArgb(0x0C, 0x0C, 0x0B);
        public static Color Elev       = Color.FromArgb(0x21, 0x21, 0x1E);
        public static Color Line       = Color.FromArgb(0x2D, 0x2D, 0x29);
        public static Color LineStrong = Color.FromArgb(0x42, 0x42, 0x3C);
        public static Color Ink        = Color.FromArgb(0xEC, 0xEC, 0xE8);
        public static Color Muted      = Color.FromArgb(0x94, 0x94, 0x8B);
        public static Color Dim        = Color.FromArgb(0x63, 0x63, 0x5C);
        public static Color Signal     = Color.FromArgb(0xE0, 0x4F, 0x16); // International Vermilion
        public static Color Ok         = Color.FromArgb(0x22, 0xA0, 0x6B);
        public static Color OkSoft     = Color.FromArgb(0x13, 0x29, 0x1F);
        public static Color Warn       = Color.FromArgb(0xD9, 0x77, 0x06);
        public static Color Ban        = Color.FromArgb(0xC9, 0x37, 0x2C);
        public static Color BanSoft    = Color.FromArgb(0x2C, 0x14, 0x13);

        public static Font FontTitle   = new Font("Bahnschrift", 14f, FontStyle.Bold);
        public static Font FontSection = new Font("Bahnschrift", 11f, FontStyle.Bold);
        public static Font FontUi      = new Font("Segoe UI", 9.25f, FontStyle.Regular);
        public static Font FontUiBold  = new Font("Segoe UI", 9.25f, FontStyle.Bold);
        public static Font FontSmall   = new Font("Segoe UI", 8.25f, FontStyle.Regular);
        public static Font FontMono    = new Font("Consolas", 9.25f, FontStyle.Regular);
        public static Font FontMonoSm  = new Font("Consolas", 8.25f, FontStyle.Regular);
        public static Font FontStat    = new Font("Consolas", 14f, FontStyle.Bold);

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        public static void ApplyDarkTitleBar(Form form)
        {
            try
            {
                int v = 1;
                DwmSetWindowAttribute(form.Handle, 20, ref v, sizeof(int));
            }
            catch { }
        }

        public static Button MakeButton(string text, bool primary, int width, int height)
        {
            Button b = new Button();
            b.Text = text;
            b.Width = width;
            b.Height = height;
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

        public static Button MakeDangerButton(string text, int width, int height)
        {
            Button b = MakeButton(text, false, width, height);
            b.BackColor = BanSoft;
            b.ForeColor = Color.FromArgb(0xF8, 0x71, 0x71);
            b.FlatAppearance.BorderColor = Ban;
            return b;
        }

        public static Button MakeOkButton(string text, int width, int height)
        {
            Button b = MakeButton(text, false, width, height);
            b.BackColor = OkSoft;
            b.ForeColor = Color.FromArgb(0x4A, 0xDE, 0x80);
            b.FlatAppearance.BorderColor = Ok;
            return b;
        }

        public static TextBox MakeTextBox(string initial, int width, bool multiline, int height)
        {
            TextBox tb = new TextBox();
            tb.Text = initial;
            tb.Width = width;
            tb.Multiline = multiline;
            if (multiline)
            {
                tb.Height = height;
                tb.ScrollBars = ScrollBars.Vertical;
            }
            tb.BackColor = Well;
            tb.ForeColor = Ink;
            tb.BorderStyle = BorderStyle.FixedSingle;
            tb.Font = FontUi;
            return tb;
        }

        public static TextBox MakeConsole(int width, int height)
        {
            TextBox tb = new TextBox();
            tb.Multiline = true;
            tb.ReadOnly = true;
            tb.ScrollBars = ScrollBars.Vertical;
            tb.Width = width;
            tb.Height = height;
            tb.BackColor = Well;
            tb.ForeColor = Color.FromArgb(0xD6, 0xD6, 0xD0);
            tb.BorderStyle = BorderStyle.FixedSingle;
            tb.Font = FontMono;
            return tb;
        }

        public static ComboBox MakeCombo(string[] items, int width, int selectedIdx)
        {
            ComboBox cb = new ComboBox();
            cb.DropDownStyle = ComboBoxStyle.DropDownList;
            cb.FlatStyle = FlatStyle.Flat;
            cb.BackColor = Well;
            cb.ForeColor = Ink;
            cb.Font = FontUi;
            cb.Width = width;
            if (items != null)
            {
                for (int i = 0; i < items.Length; i++) cb.Items.Add(items[i]);
                if (cb.Items.Count > 0) cb.SelectedIndex = Math.Min(selectedIdx, cb.Items.Count - 1);
            }
            return cb;
        }

        public static Label MakeFieldLabel(string text)
        {
            Label l = new Label();
            l.Text = text;
            l.ForeColor = Muted;
            l.Font = FontSmall;
            l.AutoSize = true;
            l.Margin = new Padding(0, 6, 0, 2);
            return l;
        }

        public static Label MakeSectionHeader(string text)
        {
            Label l = new Label();
            l.Text = text;
            l.ForeColor = Ink;
            l.Font = FontSection;
            l.AutoSize = false;
            l.Height = 26;
            l.Dock = DockStyle.Top;
            l.Paint += new PaintEventHandler(delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(Line))
                {
                    e.Graphics.DrawLine(p, 0, l.Height - 1, l.Width, l.Height - 1);
                }
            });
            return l;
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
            return cb;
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

    // Crisp flat hardware meter bar (no Windows XP green bar!)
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
            this.Height = 6;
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

    // Crisp toggle chip for Good At / Bad At trait matrix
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
            this.Padding = new Padding(4, 2, 4, 2);
            this.Margin = new Padding(0, 0, 4, 4);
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
