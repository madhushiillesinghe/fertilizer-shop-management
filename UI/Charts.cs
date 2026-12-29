using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace FertilizerShop.UI
{
    public class Bar { public string Name, Tip; public decimal Value; public bool Strong; }

    /// <summary>One set of bars: standing for days, lying for names. Point at a bar to see its exact value.</summary>
    public class BarChart : Sheet
    {
        readonly string title;
        readonly bool lying;
        readonly ToolTip tip = new ToolTip { InitialDelay = 100, ReshowDelay = 50 };
        List<Bar> bars = new List<Bar>();
        int hot = -1;
        public string Empty = "Nothing yet.";
        static readonly Color Fill = Color.FromArgb(27, 125, 74), Soft = Color.FromArgb(125, 184, 146);

        public BarChart(string title, bool lying) { this.title = title; this.lying = lying; }
        public void Show(List<Bar> list) { bars = list; hot = -1; Invalidate(); }

        const int Head = 42;
        static string Short(decimal v)
        {
            decimal a = Math.Abs(v);
            return a >= 1000000 ? (v / 1000000).ToString("0.##") + "M" : a >= 10000 ? (v / 1000).ToString("0") + "K" : a >= 1000 ? (v / 1000).ToString("0.#") + "K" : v.ToString("0");
        }
        static decimal Nice(decimal max)
        {
            decimal p = 1; while (p * 10 <= max) p *= 10;
            foreach (decimal m in new[] { 1m, 1.5m, 2m, 3m, 4m, 5m, 6m, 8m, 10m }) if (p * m >= max) return p * m;
            return p * 10;
        }
        Rectangle Plot { get { return new Rectangle(54, Head + 6, Math.Max(10, Width - 70), Math.Max(10, Height - Head - 34)); } }

        int At(Point p)
        {
            if (bars.Count == 0 || p.Y < Head) return -1;
            int i = lying ? (p.Y - Head) * bars.Count / Math.Max(1, Height - Head - 8) : p.X < Plot.Left ? -1 : (p.X - Plot.Left) * bars.Count / Plot.Width;
            return i < 0 || i >= bars.Count ? -1 : i;
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            int i = At(e.Location);
            if (i != hot) { hot = i; tip.SetToolTip(this, i < 0 ? "" : bars[i].Tip ?? bars[i].Name + "\n" + Theme.Money(bars[i].Value)); Invalidate(); }
            base.OnMouseMove(e);
        }
        protected override void OnMouseLeave(EventArgs e) { hot = -1; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            TextRenderer.DrawText(g, title, Theme.Font(11f, true), new Rectangle(12, 10, Width - 20, 24), Theme.Ink, TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            decimal max = bars.Count == 0 ? 0 : bars.Max(b => b.Value);
            if (max <= 0)
            {
                TextRenderer.DrawText(g, Empty, Theme.Font(9.75f), new Rectangle(12, Head, Width - 24, Height - Head - 10), Theme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
                return;
            }
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (lying) Lying(g, max); else Standing(g, max);
        }

        void Standing(Graphics g, decimal max)
        {
            Rectangle p = Plot;
            decimal top = Nice(max);
            using (var line = new Pen(Color.FromArgb(226, 234, 226)))
                for (int k = 0; k <= 2; k++)
                {
                    int y = p.Bottom - p.Height * k / 2;
                    g.DrawLine(line, p.Left, y, p.Right, y);
                    TextRenderer.DrawText(g, Short(top * k / 2), Theme.Font(8.25f), new Rectangle(2, y - 9, 48, 18), Theme.Muted, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
                }
            int best = bars.FindIndex(b => b.Value == max);
            for (int i = 0; i < bars.Count; i++)
            {
                float slot = (float)p.Width / bars.Count, w = Math.Min(26, slot - 4), x = p.Left + slot * i + (slot - w) / 2;
                float h = Math.Max(0, (float)(bars[i].Value / top) * p.Height);
                if (h >= 1) Draw(g, new RectangleF(x, p.Bottom - h, w, h), i, true);
                if (slot >= 34 || i % 2 == (bars.Count - 1) % 2)
                    TextRenderer.DrawText(g, bars[i].Name, Theme.Font(8.25f, bars[i].Strong), new Rectangle((int)(p.Left + slot * i - 14), p.Bottom + 4, (int)slot + 28, 18), bars[i].Strong ? Theme.Ink : Theme.Muted, TextFormatFlags.HorizontalCenter);
                if (i == best) TextRenderer.DrawText(g, Short(bars[i].Value), Theme.Font(8.25f, true), new Rectangle((int)(x + w / 2 - 30), (int)(p.Bottom - h - 17), 60, 16), Theme.Ink, TextFormatFlags.HorizontalCenter);
            }
        }

        void Lying(Graphics g, decimal max)
        {
            float slot = Math.Min(44, (Height - Head - 8f) / bars.Count);
            for (int i = 0; i < bars.Count; i++)
            {
                float y = Head + slot * i, room = Width - 28;
                TextRenderer.DrawText(g, bars[i].Name, Theme.Font(8.75f), new Rectangle(12, (int)y, (int)room - 74, 18), Theme.Ink, TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(g, Theme.Money(bars[i].Value).Split('.')[0], Theme.Font(8.75f, true), new Rectangle(Width - 100, (int)y, 86, 18), Theme.Ink, TextFormatFlags.Right);
                float w = (float)(Math.Max(0, bars[i].Value) / max) * room;
                if (w >= 1) Draw(g, new RectangleF(15, y + 19, w, Math.Max(4, Math.Min(9, slot - 23))), i, false);
            }
        }

        void Draw(Graphics g, RectangleF r, int i, bool up)
        {
            float d = Math.Min(8, Math.Min(r.Width, r.Height) * (up ? 1 : 0.9f));
            using (var path = new GraphicsPath())
            using (var b = new SolidBrush(i == hot ? Theme.Ink : bars[i].Strong || lying ? Fill : Soft))
            {
                if (up) { path.AddArc(r.X, r.Y, d, d, 180, 90); path.AddArc(r.Right - d, r.Y, d, d, 270, 90); path.AddLine(r.Right, r.Bottom, r.X, r.Bottom); }
                else { path.AddLine(r.X, r.Y, r.Right - d, r.Y); path.AddArc(r.Right - d, r.Y, d, d, 270, 90); path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); path.AddLine(r.X, r.Bottom, r.X, r.Y); }
                path.CloseFigure();
                g.FillPath(b, path);
            }
        }
    }
}
