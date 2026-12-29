using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using FertilizerShop.Core;

namespace FertilizerShop.UI
{
    /// <summary>Colours, fonts and number formats used on every screen. Change the look here.</summary>
    public static class Theme
    {
        public static readonly Color Ink = Color.FromArgb(17, 61, 43);        // deep leaf green
        public static readonly Color InkLight = Color.FromArgb(30, 84, 60);
        public static readonly Color Pen = Color.FromArgb(27, 125, 74);       // main buttons
        public static readonly Color Sack = Color.FromArgb(244, 184, 46);     // sack-stripe yellow
        public static readonly Color Page = Color.FromArgb(235, 242, 234);
        public static readonly Color Surface = Color.White;
        public static readonly Color Line = Color.FromArgb(205, 218, 206);
        public static readonly Color Muted = Color.FromArgb(84, 104, 92);
        public static readonly Color Good = Color.FromArgb(22, 110, 64);
        public static readonly Color Bad = Color.FromArgb(188, 45, 40);
        public static readonly Color Select = Color.FromArgb(217, 238, 221);

        static readonly string Family = FontFamily.Families.Any(f => f.Name == "Segoe UI") ? "Segoe UI" : "Open Sans";
        static readonly Dictionary<string, Font> Cache = new Dictionary<string, Font>();
        public static Font Font(float size, bool bold = false)
        {
            string k = size + "|" + bold;
            Font f;
            if (!Cache.TryGetValue(k, out f)) Cache[k] = f = new Font(Family, size, bold ? FontStyle.Bold : FontStyle.Regular);
            return f;
        }

        public static string Money(decimal v) { return v.ToString("#,##0.00"); }
        public static string Kg(decimal v) { return v.ToString("#,##0.###"); }
        public static string Bags(decimal v) { return v.ToString("#,##0.##"); }
        public static string Day(DateTime d) { return d.ToString("dd MMM yyyy"); }

        public static GraphicsPath Round(RectangleF r, float rad)
        {
            var p = new GraphicsPath();
            float d = rad * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        /// <summary>Adds docked controls so the first one listed takes its edge first; the last is usually Fill.</summary>
        public static void Dock(Control parent, params Control[] inOrder)
        {
            for (int i = inOrder.Length - 1; i >= 0; i--) { inOrder[i].TabIndex = i; parent.Controls.Add(inOrder[i]); }
        }

        /// <summary>Runs an action and shows a clear message if the shopkeeper has to fix something.</summary>
        public static bool Try(IWin32Window owner, Action a)
        {
            try { a(); return true; }
            catch (StayOpen) { }
            catch (ShopException e) { MessageBox.Show(owner, e.Message, "Please check", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            catch (Exception e) { Program.Log(e); MessageBox.Show(owner, "This could not be completed. Nothing was changed.\n\n" + e.Message, "Problem", MessageBoxButtons.OK, MessageBoxIcon.Error); }
            return false;
        }

        public static bool Ask(IWin32Window owner, string text, string title)
        {
            return MessageBox.Show(owner, text, title, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        }
    }

    /// <summary>Stops an action quietly, for example after the user answers No.</summary>
    public class StayOpen : Exception { }

    public class Btn : Button
    {
        public enum Look { Main, Plain, Danger }
        readonly Look look;
        bool hover;
        public Btn(string text, Look look, EventHandler click)
        {
            Text = text; this.look = look;
            Font = Theme.Font(9.75f, look == Look.Main);
            Height = 36; Margin = new Padding(0, 0, 8, 0); Cursor = Cursors.Hand;
            Width = TextRenderer.MeasureText(text, Font).Width + 32;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            if (click != null) Click += click;
        }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent == null ? Theme.Page : Parent.BackColor);
            Color fill = look == Look.Main ? (hover ? Theme.Ink : Theme.Pen) : (hover ? Theme.Select : Theme.Surface);
            Color text = look == Look.Main ? Color.White : look == Look.Danger ? Theme.Bad : Theme.Ink;
            if (!Enabled) { fill = Theme.Page; text = Color.FromArgb(150, 165, 154); }
            using (GraphicsPath p = Theme.Round(new RectangleF(1, 1, Width - 3, Height - 3), 4))
            using (var b = new SolidBrush(fill))
            using (var pen = new Pen(Focused ? Theme.Sack : look == Look.Main && Enabled ? fill : Theme.Line, Focused ? 2 : 1))
            { g.FillPath(b, p); g.DrawPath(pen, p); }
            TextRenderer.DrawText(g, Text, Font, ClientRectangle, text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }
    }

    /// <summary>White panel with a thin outline.</summary>
    public class Sheet : Panel
    {
        public Sheet()
        {
            BackColor = Theme.Surface; Padding = new Padding(16);
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var p = new Pen(Theme.Line)) e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
        }
    }

    public class Txt : Label
    {
        public Txt(string text, float size = 9.75f, bool bold = false, Color? color = null)
        {
            Text = text; Font = Theme.Font(size, bold); ForeColor = color ?? Theme.Ink; AutoSize = true; Margin = new Padding(0); UseMnemonic = false;
        }
    }

    /// <summary>A label with an input under it.</summary>
    public class Field : Panel
    {
        public readonly Control Input;
        readonly Caption label;
        readonly Panel frame;
        bool bad;
        /// <summary>A caption that ends with * must be filled.</summary>
        public bool Required { get { return label.Text.EndsWith("*"); } }
        public Field(string caption, Control input, int width = 160)
        {
            Input = input; Size = new Size(width, 54); Margin = new Padding(0, 0, 12, 8);
            label = new Caption { Text = caption, Dock = DockStyle.Top, Height = 20 };
            input.Font = Theme.Font(11f);
            frame = new Panel { Dock = DockStyle.Top, Height = 30, BackColor = Color.White };
            if (input is DateTimePicker) input.Dock = DockStyle.Fill;
            else
            {
                bool list = input is ComboBox;
                if (!list) ((TextBox)input).BorderStyle = BorderStyle.None;
                input.SetBounds(7, 5, 10, 20);
                frame.Resize += (s, e) => { input.SetBounds(list ? 1 : 7, Math.Max(1, (frame.Height - input.Height) / 2), frame.Width - (list ? 2 : 14), input.Height); frame.Invalidate(); };
                frame.Click += (s, e) => input.Focus();
                input.GotFocus += (s, e) => frame.Invalidate(); input.LostFocus += (s, e) => frame.Invalidate();
                frame.Paint += (s, e) => { using (var p = new Pen(bad ? Theme.Bad : input.Focused ? Theme.Pen : Theme.Line, bad || input.Focused ? 2 : 1)) e.Graphics.DrawRectangle(p, 0, 0, frame.Width - 1, frame.Height - 1); };
            }
            frame.Controls.Add(input);
            input.TextChanged += (s, e) => { if (bad) { bad = false; frame.Invalidate(); } };
            Theme.Dock(this, label, frame);
        }
        public string Title { set { label.Text = value; label.Invalidate(); } }

        /// <summary>Checks every shown field marked * inside "root" and marks the empty ones red.</summary>
        public static void CheckRequired(Control root)
        {
            var empty = new List<Field>();
            Collect(root, empty);
            if (empty.Count == 0) return;
            empty[0].Input.Focus();
            throw new ShopException("Fill the boxes marked with *:\n\n" + string.Join("\n", empty.Select(f => f.label.Text.TrimEnd('*', ' '))));
        }
        static void Collect(Control c, List<Field> empty)
        {
            foreach (Control k in c.Controls.Cast<Control>().OrderBy(x => x.TabIndex))
            {
                var f = k as Field;
                if (f == null) { Collect(k, empty); continue; }
                if (f.Visible && f.Required && f.Input.Enabled && f.Input.Text.Trim() == "") { empty.Add(f); f.bad = true; f.frame.Invalidate(); }
            }
        }
    }

    /// <summary>Field caption. A star at the end is drawn red.</summary>
    sealed class Caption : Control
    {
        public Caption() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); SetStyle(ControlStyles.Selectable, false); }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent == null ? Theme.Surface : Parent.BackColor);
            string t = Text.TrimEnd('*', ' ');
            const TextFormatFlags f = TextFormatFlags.Left | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
            TextRenderer.DrawText(e.Graphics, t, Theme.Font(9f), ClientRectangle, Theme.Muted, f);
            if (t.Length == Text.Length) return;
            int w = Math.Min(Width - 10, TextRenderer.MeasureText(t, Theme.Font(9f)).Width - 4);
            TextRenderer.DrawText(e.Graphics, "*", Theme.Font(10f, true), new Rectangle(w, -1, 24, 20), Theme.Bad, TextFormatFlags.Left | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
        }
    }

    public class NumBox : TextBox
    {
        public NumBox(decimal v = 0) { TextAlign = HorizontalAlignment.Right; Value = v; }
        public decimal Value
        {
            get { decimal d; return decimal.TryParse(Text.Trim(), out d) ? d : 0; }
            set { Text = value == 0 ? "" : value.ToString("0.#####"); }
        }
        protected override void OnKeyPress(KeyPressEventArgs e)
        {
            if (!char.IsControl(e.KeyChar) && !char.IsDigit(e.KeyChar) && e.KeyChar != '.' && e.KeyChar != ',' && e.KeyChar != '-') e.Handled = true;
            base.OnKeyPress(e);
        }
        protected override void OnEnter(EventArgs e) { base.OnEnter(e); if (IsHandleCreated) BeginInvoke((Action)SelectAll); }
        /// <summary>Stops text such as "1.2.3" being read as zero.</summary>
        public void Check(string name)
        {
            decimal d;
            if (Text.Trim() != "" && !decimal.TryParse(Text.Trim(), out d)) throw new ShopException(name + " is not a number: " + Text);
        }
    }

    /// <summary>Type-to-search list.</summary>
    public class Pick<T> : ComboBox where T : class
    {
        public Pick()
        {
            DropDownStyle = ComboBoxStyle.DropDown; AutoCompleteMode = AutoCompleteMode.SuggestAppend; AutoCompleteSource = AutoCompleteSource.ListItems;
            MaxDropDownItems = 14; FlatStyle = FlatStyle.Flat; BackColor = Color.White;
        }
        string last = "";
        /// <summary>Raised once whenever the shown text changes, by typing or by choosing from the list.</summary>
        public event EventHandler Changed;
        void Notify() { if (IsDisposed || Text == last) return; last = Text; if (Changed != null) Changed(this, EventArgs.Empty); }
        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Notify(); }
        // Windows puts a clicked item into the box just after this event, so look again a moment later
        protected override void OnSelectedIndexChanged(EventArgs e) { base.OnSelectedIndexChanged(e); if (IsHandleCreated) BeginInvoke((Action)Notify); }
        /// <summary>Raised when Enter is pressed on a full name from the list, also while the suggestions are open.</summary>
        public event EventHandler Accepted;
        protected override bool ProcessCmdKey(ref Message msg, Keys key)
        {
            if (key == Keys.Enter && Accepted != null)
            {
                if (Value == null && Text.Trim() != "") Value = Items.Cast<T>().FirstOrDefault(i => i.ToString().StartsWith(Text.Trim(), StringComparison.OrdinalIgnoreCase));
                if (Value != null) { DroppedDown = false; Accepted(this, EventArgs.Empty); return true; }
            }
            return base.ProcessCmdKey(ref msg, key);
        }
        public void Fill(IEnumerable<T> items) { string old = Text; BeginUpdate(); Items.Clear(); foreach (T i in items) Items.Add(i); EndUpdate(); Text = old; }
        public T Value
        {
            get { int i = Text == "" ? -1 : FindStringExact(Text); return i < 0 ? null : Items[i] as T; }
            set
            {
                SelectedIndex = -1; Text = "";
                if (value != null) SelectedIndex = FindStringExact(value.ToString());
            }
        }
    }

    public class Choice : ComboBox
    {
        public Choice(params string[] items) { DropDownStyle = ComboBoxStyle.DropDownList; FlatStyle = FlatStyle.Flat; BackColor = Color.White; Items.AddRange(items); SelectedIndex = 0; }
    }

    public class DateBox : DateTimePicker
    {
        public DateBox() { Format = DateTimePickerFormat.Custom; CustomFormat = "dd MMM yyyy"; Value = DateTime.Today; }
        public DateTime Date { get { return Value.Date; } set { Value = value; } }
    }

    public class Grid : DataGridView
    {
        public Grid()
        {
            DoubleBuffered = true; Dock = DockStyle.Fill; ReadOnly = true; AllowUserToAddRows = false; AllowUserToDeleteRows = false; AllowUserToResizeRows = false;
            RowHeadersVisible = false; MultiSelect = false; SelectionMode = DataGridViewSelectionMode.FullRowSelect; BorderStyle = BorderStyle.None;
            BackgroundColor = Theme.Surface; GridColor = Theme.Line; CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            EnableHeadersVisualStyles = false; ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None; ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            ColumnHeadersHeight = 34; RowTemplate.Height = 34; StandardTab = true; Font = Theme.Font(9.75f);
            ColumnHeadersDefaultCellStyle.BackColor = Theme.Page; ColumnHeadersDefaultCellStyle.ForeColor = Theme.Muted; ColumnHeadersDefaultCellStyle.SelectionBackColor = Theme.Page;
            ColumnHeadersDefaultCellStyle.SelectionForeColor = Theme.Muted; ColumnHeadersDefaultCellStyle.Font = Theme.Font(9f); ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.False;
            DefaultCellStyle.Font = Theme.Font(9.75f); DefaultCellStyle.ForeColor = Theme.Ink; DefaultCellStyle.SelectionBackColor = Theme.Select; DefaultCellStyle.SelectionForeColor = Theme.Ink; DefaultCellStyle.Padding = new Padding(4, 0, 4, 0);
        }
        /// <summary>Columns as "Header:width", ">Header:width" for numbers, "*Header:minimum" for the column that fills the space.</summary>
        public Grid Cols(params string[] specs)
        {
            Columns.Clear();
            foreach (string s in specs)
            {
                bool right = s[0] == '>', fill = s[0] == '*';
                string[] p = s.TrimStart('>', '*').Split(':');
                var c = new DataGridViewTextBoxColumn { HeaderText = p[0], SortMode = DataGridViewColumnSortMode.NotSortable };
                int w = int.Parse(p[1]);
                if (fill) { c.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill; c.MinimumWidth = w; } else c.Width = w;
                if (right) { c.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight; c.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleRight; }
                Columns.Add(c);
            }
            return this;
        }
        public DataGridViewRow Add(object tag, params object[] cells) { int i = Rows.Add(cells); Rows[i].Tag = tag; return Rows[i]; }
        public T Picked<T>() where T : class { return CurrentRow == null || !CurrentRow.Selected ? null : CurrentRow.Tag as T; }
        public T Need<T>(string what) where T : class
        {
            T t = Picked<T>();
            if (t == null) throw new ShopException("Click " + what + " in the list first.");
            return t;
        }
        /// <summary>For lists that are only for reading: no row looks chosen.</summary>
        public Grid Quiet() { DefaultCellStyle.SelectionBackColor = Theme.Surface; return this; }
        protected override void OnCellPainting(DataGridViewCellPaintingEventArgs e)
        {
            base.OnCellPainting(e);
            if (e.RowIndex >= 0 || e.ColumnIndex < 0) return;
            using (var b = new SolidBrush(Theme.Page)) e.Graphics.FillRectangle(b, e.CellBounds);
            bool right = Columns[e.ColumnIndex].DefaultCellStyle.Alignment == DataGridViewContentAlignment.MiddleRight;
            Rectangle r = e.CellBounds; r.Inflate(-6, 0);
            TextRenderer.DrawText(e.Graphics, Columns[e.ColumnIndex].HeaderText, Theme.Font(9f), r, Theme.Muted, (right ? TextFormatFlags.Right : TextFormatFlags.Left) | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            e.Handled = true;
        }
        public string Empty = "";
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (Rows.Count == 0 && Empty != "")
                TextRenderer.DrawText(e.Graphics, Empty, Theme.Font(10.5f), new Rectangle(12, ColumnHeadersHeight, Width - 24, Math.Min(110, Math.Max(20, Height - ColumnHeadersHeight))), Theme.Muted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
        }
        /// <summary>Double click or Enter on a row.</summary>
        public void OnOpen(Action a)
        {
            CellDoubleClick += (s, e) => { if (e.RowIndex >= 0) a(); };
            KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter && CurrentRow != null) { e.Handled = true; a(); } };
        }
    }

    public static class Lay
    {
        public static FlowLayoutPanel Flow(params Control[] items)
        {
            var f = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, Margin = new Padding(0), Dock = DockStyle.Top };
            f.Controls.AddRange(items);
            return f;
        }
        public static Panel Gap(int size, DockStyle dock = DockStyle.Top) { return new Panel { Dock = dock, Height = size, Width = size }; }
    }

    /// <summary>Base window for small forms: fields on top, Save and Cancel at the bottom.</summary>
    public class Dialog : Form
    {
        protected readonly FlowLayoutPanel Body = new FlowLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(24, 20, 12, 0), BackColor = Theme.Surface };
        /// <summary>What Save does.</summary>
        protected Action OnSave;
        readonly FlowLayoutPanel foot = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 60, Padding = new Padding(24, 12, 16, 0), BackColor = Theme.Page };
        public Dialog(string title, int width, int height, string save, Action onSave)
        {
            Text = title; ClientSize = new Size(width, height); FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent; BackColor = Theme.Surface; Font = Theme.Font(9.75f);
            OnSave = onSave;
            if (save != null)
            {
                var ok = new Btn(save, Btn.Look.Main, (s, e) => { if (Theme.Try(this, () => { Field.CheckRequired(Body); OnSave(); })) DialogResult = DialogResult.OK; });
                foot.Controls.Add(ok); AcceptButton = ok;
            }
            var close = new Btn(save == null ? "Close" : "Cancel", Btn.Look.Plain, null) { DialogResult = DialogResult.Cancel };
            foot.Controls.Add(close); CancelButton = close;
            Theme.Dock(this, foot, Body);
            Body.TabIndex = 0; foot.TabIndex = 1;
        }
        protected void AddButton(string t, Action a) { foot.Controls.Add(new Btn(t, Btn.Look.Plain, (s, e) => Theme.Try(this, a))); }
    }

    /// <summary>Base for each screen.</summary>
    public class PageBase : Panel
    {
        protected readonly Shop Shop;
        protected readonly MainForm Main;
        protected readonly Panel Content = new Panel { Dock = DockStyle.Fill };
        protected PageBase(MainForm main, string title, params Btn[] actions)
        {
            Main = main; Shop = main.Shop; Dock = DockStyle.Fill; BackColor = Theme.Page; Padding = new Padding(24, 16, 24, 20);
            var head = new Panel { Dock = DockStyle.Top, Height = 52 };
            var t = new Txt(title, 17f, true) { AutoSize = false, Dock = DockStyle.Fill, TextAlign = ContentAlignment.TopLeft };
            var right = new FlowLayoutPanel { Dock = DockStyle.Right, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, Width = 8 };
            foreach (Btn b in actions) { b.Margin = new Padding(8, 0, 0, 0); right.Controls.Add(b); right.Width += b.Width + 8; }
            Theme.Dock(head, right, t);
            Theme.Dock(this, head, Content);
        }
        /// <summary>Called every time the screen is opened.</summary>
        public virtual void Reload() { }
        /// <summary>The box to type in first when the screen opens.</summary>
        public virtual Control Start { get { return null; } }
        public virtual void OnSaveKey() { }
        public virtual void OnHoldKey() { }
        /// <summary>False stops the user leaving a half-entered bill by mistake.</summary>
        public virtual bool CanLeave() { return true; }
        protected Btn Act(string t, Btn.Look l, Action a) { return new Btn(t, l, (s, e) => Theme.Try(this, a)); }
    }
}
