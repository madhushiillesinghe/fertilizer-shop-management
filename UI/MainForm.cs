using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using FertilizerShop.Core;
using FertilizerShop.Pages;

namespace FertilizerShop.UI
{
    public class MainForm : Form
    {
        public readonly Shop Shop;
        readonly Panel host = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Page };
        readonly Label toast = new Label { AutoSize = false, Dock = DockStyle.Bottom, Height = 36, TextAlign = ContentAlignment.MiddleCenter, ForeColor = Color.White, Visible = false };
        readonly Timer toastTimer = new Timer { Interval = 5000 };
        readonly Panel side = new Panel { Dock = DockStyle.Left, Width = 176, BackColor = Theme.Ink, Padding = new Padding(0, 0, 0, 12) };
        readonly Label shopName = new Label { AutoSize = false, Dock = DockStyle.Top, Height = 70, ForeColor = Color.White, Padding = new Padding(20, 18, 12, 0), UseMnemonic = false };
        readonly List<NavItem> nav = new List<NavItem>();
        PageBase current;

        public MainForm(Shop shop)
        {
            Shop = shop;
            Text = "Fertilizer Shop"; Font = Theme.Font(9.75f); BackColor = Theme.Page; KeyPreview = true;
            Size = new Size(1280, 740); MinimumSize = new Size(1080, 640); StartPosition = FormStartPosition.CenterScreen;
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            shopName.Font = Theme.Font(11.5f, true); toast.Font = Theme.Font(10f, true);
            toastTimer.Tick += (s, e) => { toast.Visible = false; toastTimer.Stop(); };
            FormClosing += (s, e) => { if (current != null && !current.CanLeave()) e.Cancel = true; };

            var list = new Panel { Dock = DockStyle.Fill };
            bool admin = shop.IsAdmin;
            if (admin) Add("Today", "F1", Keys.F1, m => new TodayPage(m)); else Add("Today", "F1", Keys.F1, m => new CashierPage(m));
            Add("New sale", "F2", Keys.F2, m => new SalePage(m));
            Add("Sales bills", "F3", Keys.F3, m => new BillsPage(m, "S"));
            if (admin) Add("Goods received", "F4", Keys.F4, m => new BillsPage(m, "P"));
            Add("Stock", "F5", Keys.F5, m => new StockPage(m));
            Add("Customers", "F6", Keys.F6, m => new PartyPage(m, "C"));
            if (admin)
            {
                Add("Suppliers", "F7", Keys.F7, m => new PartyPage(m, "S"));
                Add("Cheques", "F8", Keys.F8, m => new ChequePage(m));
                Add("Reports", "F10", Keys.F10, m => new ReportPage(m));
                Add("Users", "", Keys.None, m => new UsersPage(m));
                Add("Settings", "F11", Keys.F11, m => new SettingsPage(m));
            }
            var foot = new Panel { Dock = DockStyle.Bottom, Height = 88, Padding = new Padding(16, 6, 16, 0) };
            var who = new Label { Dock = DockStyle.Top, Height = 38, ForeColor = Color.FromArgb(190, 214, 198), Font = Theme.Font(9f), UseMnemonic = false, Text = (shop.User == null ? "" : shop.User.Name) + "\n" + (admin ? "Admin" : "Cashier") };
            Theme.Dock(foot, who, new Btn("Log out", Btn.Look.Plain, (s, e) => LogOut()) { Dock = DockStyle.Top, Height = 34 });
            Theme.Dock(list, nav.ToArray());
            Theme.Dock(side, shopName, foot, list);
            Theme.Dock(this, side, toast, host);
            RefreshShopName();
        }

        void Add(string text, string key, Keys k, Func<MainForm, PageBase> make)
        {
            var n = new NavItem(text, key, k, make);
            n.Click += (s, e) => Go(n);
            nav.Add(n);
        }

        protected override void OnLoad(EventArgs e) { base.OnLoad(e); Go("Today"); }
        protected override bool ProcessCmdKey(ref Message msg, Keys key)
        {
            if (key == Keys.F9 && current != null) { current.OnSaveKey(); return true; }
            if (key == (Keys.Control | Keys.H) && current != null) { current.OnHoldKey(); return true; }
            foreach (NavItem n in nav) if (n.Key == key && key != Keys.None) { Go(n); return true; }
            return base.ProcessCmdKey(ref msg, key);
        }

        public void Go(string name) { foreach (NavItem n in nav) if (n.Text == name) Go(n); }
        void Go(NavItem n)
        {
            Theme.Try(this, () =>
            {
                if (current != null && !current.CanLeave()) return;
                Open(n.Make(this));
                Mark(n.Text);
            });
        }
        static Control FirstBox(Control c)
        {
            foreach (Control k in c.Controls)
            {
                if (!k.Visible || !k.Enabled) continue;
                if (k is TextBox || k is ComboBox || k is Btn || k is DataGridView) return k;
                Control r = FirstBox(k);
                if (r != null) return r;
            }
            return null;
        }
        public void Mark(string name) { foreach (NavItem x in nav) { x.On = x.Text == name; x.Invalidate(); } }
        /// <summary>Shows a screen in place of the present one.</summary>
        public void Open(PageBase p)
        {
            PageBase old = current;
            current = p;
            host.SuspendLayout();
            host.Controls.Add(p);
            if (old != null) { host.Controls.Remove(old); BeginInvoke((Action)old.Dispose); }
            host.ResumeLayout(true);
            p.Reload();   // after the screen exists, so lists show their chosen item
            (p.Start ?? FirstBox(p) ?? this).Focus();   // keeps the F keys working after the old screen is gone
        }
        /// <summary>True when the window closed to change user, not to end the program.</summary>
        public bool ChangeUser { get; private set; }
        public void LogOut() { ChangeUser = true; Close(); if (!IsDisposed && Visible) ChangeUser = false; }
        public PageBase Current { get { return current; } }
        public void RefreshShopName() { shopName.Text = Shop.Get("shop_name"); }
        public void Say(string text, bool warn = false)
        {
            toast.Text = text; toast.BackColor = warn ? Theme.Bad : Theme.Good; toast.Visible = true; toastTimer.Stop(); toastTimer.Start();
        }
    }

    sealed class NavItem : Control
    {
        readonly string hint;
        public readonly Keys Key;
        public readonly Func<MainForm, PageBase> Make;
        public bool On;
        bool hover;
        public NavItem(string text, string hint, Keys key, Func<MainForm, PageBase> make)
        {
            Text = text; this.hint = hint; Key = key; Make = make; Dock = DockStyle.Top; Height = 38; Cursor = Cursors.Hand;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
        }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(On || hover ? Theme.InkLight : Theme.Ink);
            if (On) using (var b = new SolidBrush(Theme.Sack)) g.FillRectangle(b, 0, 0, 5, Height);
            TextRenderer.DrawText(g, Text, Theme.Font(10.5f, On), new Rectangle(20, 0, Width - 60, Height), Color.White, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
            TextRenderer.DrawText(g, hint, Theme.Font(8.25f), new Rectangle(Width - 52, 0, 38, Height), Color.FromArgb(150, 188, 166), TextFormatFlags.VerticalCenter | TextFormatFlags.Right);
        }
    }
}
