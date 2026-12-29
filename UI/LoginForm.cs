using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using FertilizerShop.Core;

namespace FertilizerShop.UI
{
    /// <summary>First start: make the admin. After that: log in as admin or cashier.</summary>
    public class LoginForm : Form
    {
        readonly Shop shop;
        readonly FlowLayoutPanel body = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(44, 40, 20, 0), BackColor = Theme.Surface };

        public LoginForm(Shop shop)
        {
            this.shop = shop;
            Text = "Fertilizer Shop"; ClientSize = new Size(760, 460); FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; StartPosition = FormStartPosition.CenterScreen; Font = Theme.Font(9.75f);
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            var art = new Art(shop.Get("shop_name")) { Dock = DockStyle.Left, Width = 330 };
            Theme.Dock(this, art, body);
            if (shop.Users().Count == 0) First(); else AskLogin();
        }

        static Txt H(string t) { return new Txt(t, 17f, true) { Margin = new Padding(0, 0, 0, 6) }; }
        static Txt P(string t) { return new Txt(t, 9.75f, false, Theme.Muted) { MaximumSize = new Size(345, 0), Margin = new Padding(0, 0, 0, 16) }; }
        static TextBox Secret() { return new TextBox { UseSystemPasswordChar = true, MaxLength = 50 }; }
        void Set(Control focus, IButtonControl ok, params Control[] items)
        {
            // The old button may be the one being pressed now, so switch it off before it goes
            AcceptButton = null; ActiveControl = null;
            foreach (Control c in body.Controls) c.Enabled = false;
            body.Controls.Clear(); body.Controls.AddRange(items); AcceptButton = ok;
            if (IsHandleCreated) BeginInvoke((Action)(() => focus.Focus())); else ActiveControl = focus;
        }

        void AskLogin()
        {
            var name = new Choice(shop.Users().ConvertAll(u => u.Name).ToArray());
            TextBox pass = Secret();
            Btn go = null;
            go = new Btn("Log in", Btn.Look.Main, (s, e) =>
            {
                if (Theme.Try(this, () => { Field.CheckRequired(body); shop.Login(name.Text, pass.Text); })) DialogResult = DialogResult.OK;
                else { pass.Text = ""; pass.Focus(); }
            }) { Width = 340, Height = 42, Margin = new Padding(0, 8, 0, 12) };
            var forgot = new Btn("Forgot password", Btn.Look.Plain, (s, e) => Forgot());
            Set(pass, go, H("Log in"), P("Choose your name and type your password."), new Field("Name *", name, 340), new Field("Password *", pass, 340), go, forgot);
        }

        void First()
        {
            var name = new TextBox { MaxLength = 40 }; TextBox a = Secret(), b = Secret();
            var go = new Btn("Make admin login", Btn.Look.Main, (s, e) => Theme.Try(this, () =>
            {
                Field.CheckRequired(body);
                if (a.Text != b.Text) throw new ShopException("The two passwords are not the same.");
                string code = shop.FirstAdmin(name.Text, a.Text);
                shop.Login(name.Text, a.Text);
                Code(code, () => DialogResult = DialogResult.OK);
            })) { Width = 340, Height = 42, Margin = new Padding(0, 8, 0, 0) };
            Set(name, go, H("Make the admin login"), P("The admin is the owner. The admin can add cashiers later. Boxes marked * must be filled."),
                new Field("Your name *", name, 340), new Field("Password *", a, 340), new Field("Password again *", b, 340), go);
        }

        void Forgot()
        {
            var code = new TextBox { MaxLength = 20 }; TextBox a = Secret();
            var go = new Btn("Set new password", Btn.Look.Main, (s, e) => Theme.Try(this, () => { Field.CheckRequired(body); Code(shop.Recover(code.Text, a.Text), AskLogin); })) { Width = 340, Height = 42, Margin = new Padding(0, 8, 0, 12) };
            Set(code, go, H("Forgot password"), P("Cashier: ask the admin for a new password.\nAdmin: type the recovery code you wrote down."), new Field("Recovery code *", code, 340), new Field("New admin password *", a, 340), go,
                new Btn("Back", Btn.Look.Plain, (s, e) => AskLogin()));
        }

        void Code(string code, Action next)
        {
            var box = new TextBox { Text = code, ReadOnly = true, TextAlign = HorizontalAlignment.Center, BackColor = Color.White };
            var go = new Btn("I wrote it down", Btn.Look.Main, (s, e) => next()) { Width = 340, Height = 42, Margin = new Padding(0, 8, 0, 0) };
            Set(go, null, H("Write this code on paper"), P("If the admin password is forgotten, only this code opens the program again. Keep it in a safe place. It is shown one time only."), new Field("Recovery code", box, 340), go);
        }

        /// <summary>Sacks and a young plant, drawn in the shop colours.</summary>
        sealed class Art : Panel
        {
            readonly string name;
            public Art(string name) { this.name = name; DoubleBuffered = true; ResizeRedraw = true; }
            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics; g.Clear(Theme.Ink); g.SmoothingMode = SmoothingMode.AntiAlias;
                TextRenderer.DrawText(g, name, Theme.Font(17f, true), new Rectangle(30, 38, Width - 50, 100), Color.White, TextFormatFlags.Left | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                int floor = Height - 60;
                Color[] c = { Color.FromArgb(63, 130, 196), Color.FromArgb(221, 128, 58), Color.FromArgb(244, 184, 46) };
                int[] n = { 4, 6, 3 };
                for (int i = 0; i < 3; i++)
                    for (int k = 0; k < n[i]; k++)
                    {
                        float x = 34 + i * 90 + (k % 2 == 0 ? -2 : 2), y = floor - 19 * (k + 1);
                        using (GraphicsPath p = Theme.Round(new RectangleF(x, y, 78, 17), 7)) using (var b = new SolidBrush(c[i])) g.FillPath(b, p);
                        using (var b = new SolidBrush(Color.FromArgb(215, 255, 255, 255))) g.FillRectangle(b, x + 30, y + 2, 18, 13);
                    }
                float px = 253, py = floor - 57;
                using (var s = new Pen(Color.FromArgb(126, 200, 120), 4)) g.DrawLine(s, px, py, px, py - 44);
                using (var b = new SolidBrush(Color.FromArgb(126, 200, 120)))
                    foreach (int d in new[] { -1, 1 })
                        using (var p = new GraphicsPath())
                        {
                            float y = py - (d < 0 ? 22 : 36);
                            p.AddBezier(px, y, px + d * 10, y - 26, px + d * 34, y - 26, px + d * 42, y - 20); p.AddBezier(px + d * 42, y - 20, px + d * 34, y + 2, px + d * 14, y + 4, px, y); g.FillPath(b, p);
                        }
                using (var l = new Pen(Color.FromArgb(120, 160, 135), 2)) g.DrawLine(l, 24, floor + 1, Width - 24, floor + 1);
            }
        }
    }
}
