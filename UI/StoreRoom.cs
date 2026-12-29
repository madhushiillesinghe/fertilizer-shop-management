using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using FertilizerShop.Core;

namespace FertilizerShop.UI
{
    /// <summary>Draws the stock the way it looks in the store: one pile of sacks for each product.</summary>
    public class StoreRoom : Sheet
    {
        static readonly Color[] Sacks = { Color.FromArgb(63, 130, 196), Color.FromArgb(72, 150, 104), Color.FromArgb(221, 128, 58), Color.FromArgb(126, 104, 178),
            Color.FromArgb(196, 82, 96), Color.FromArgb(56, 154, 164), Color.FromArgb(150, 118, 78), Color.FromArgb(92, 110, 134) };
        List<Product> items = new List<Product>();
        readonly ToolTip tip = new ToolTip();
        string lastTip = "";
        public event Action<Product> Open;

        public void Show(List<Product> products) { items = products; Invalidate(); }
        int Fit { get { return Math.Max(1, (Width - 32) / 96); } }
        List<Product> Shown { get { return items.OrderByDescending(p => p.StockKg).Take(Fit).ToList(); } }

        Product At(int x)
        {
            List<Product> s = Shown;
            if (s.Count == 0) return null;
            int i = (x - 16) * s.Count / Math.Max(1, Width - 32);
            return x < 16 || i >= s.Count ? null : s[i];
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            Product p = At(e.X);
            string t = p == null ? "" : p.Name + "\n" + p.Count(p.StockKg) + (p.Pack == "Loose" || p.Measure == "piece" ? "" : ", " + Packs.Amount(p.Measure, p.StockKg));
            Cursor = p == null ? Cursors.Default : Cursors.Hand;
            if (t != lastTip) { lastTip = t; tip.SetToolTip(this, t); }
            base.OnMouseMove(e);
        }
        protected override void OnMouseClick(MouseEventArgs e) { Product p = At(e.X); if (p != null && Open != null) Open(p); base.OnMouseClick(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            const TextFormatFlags mid = TextFormatFlags.HorizontalCenter | TextFormatFlags.Top | TextFormatFlags.EndEllipsis | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix;
            List<Product> s = Shown;
            TextRenderer.DrawText(g, "In the store now", Theme.Font(11f, true), new Point(12, 10), Theme.Ink);
            decimal max = s.Count == 0 ? 0 : s.Max(p => p.Bags);
            int floor = Height - 48, top = 58;
            int maxSacks = Math.Max(2, (floor - top) / 12);
            decimal per = 1;
            foreach (decimal step in new decimal[] { 1, 2, 5, 10, 20, 25, 50, 100, 200, 500, 1000, 2000, 5000 }) { per = step; if (max / step <= maxSacks) break; }
            string note = max == 0 ? "Empty. Enter goods received (GRN) or use Restock." : (per == 1 ? "Each block is 1 pack." : "Each block is " + per + " packs.") + (items.Count > s.Count ? " Largest " + s.Count + " shown." : "") + " Red: reorder.";
            TextRenderer.DrawText(g, note, Theme.Font(9f), new Rectangle(160, 14, Width - 176, 20), Theme.Muted, TextFormatFlags.Right | TextFormatFlags.EndEllipsis);
            using (var line = new Pen(Theme.Ink, 2)) g.DrawLine(line, 16, floor + 1, Width - 16, floor + 1);
            for (int i = 0; i < s.Count; i++)
            {
                Product p = s[i];
                int x0 = 16 + (Width - 32) * i / s.Count, w = (Width - 32) / s.Count;
                bool sack = p.Pack == "Bag" || p.Pack == "Loose" || p.Pack == "Packet";
                int sw = !sack ? 30 : p.BagKg >= 40 ? 62 : p.Pack == "Packet" ? 38 : 48, n = p.Bags == 0 ? 0 : Math.Max(1, (int)Math.Round(p.Bags / per, MidpointRounding.AwayFromZero));
                n = Math.Min(n, maxSacks);
                Color c = Sacks[(int)(p.Id % Sacks.Length)];
                for (int k = 0; k < n; k++)
                {
                    int y = floor - 12 * (k + 1), x = x0 + (w - sw) / 2 + (!sack ? 0 : k % 2 == 0 ? -2 : 2);
                    using (GraphicsPath path = Theme.Round(new RectangleF(x, y, sw, 11), sack ? 4.5f : 1.5f))
                    using (var b = new SolidBrush(c)) g.FillPath(b, path);
                    using (var b = new SolidBrush(Color.FromArgb(205, 255, 255, 255))) { if (sack) g.FillRectangle(b, x + sw / 2 - 7, y + 1, 14, 9); else g.FillRectangle(b, x, y + 4, sw, 3); }
                }
                Color ink = p.IsLow ? Theme.Bad : Theme.Ink;
                TextRenderer.DrawText(g, Theme.Bags(p.Bags), Theme.Font(11f, true), new Rectangle(x0, floor - 12 * n - 24, w, 22), ink, mid);
                TextRenderer.DrawText(g, p.Name, Theme.Font(8.25f), new Rectangle(x0 + 2, floor + 7, w - 4, 38), p.IsLow ? Theme.Bad : Theme.Muted, mid);
            }
        }
    }
}
