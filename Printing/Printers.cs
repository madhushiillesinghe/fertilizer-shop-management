using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Printing;
using System.Linq;
using System.Windows.Forms;
using FertilizerShop.Core;
using FertilizerShop.UI;

namespace FertilizerShop.Printing
{
    /// <summary>Pages are drawn in millimetres on an A4 sheet (210 x 297). A5 is the same page made smaller.</summary>
    public abstract class PaperDoc : PrintDocument
    {
        protected int PageNo;
        readonly bool a5;
        protected const float Left = 14, Right = 196, Bottom = 283;
        protected readonly Shop Shop;
        protected PaperDoc(Shop shop, string name)
        {
            Shop = shop; DocumentName = name; a5 = shop.Get("paper") == "A5";
            DefaultPageSettings.PaperSize = a5 ? new PaperSize("A5", 583, 827) : new PaperSize("A4", 827, 1169);
            DefaultPageSettings.Margins = new Margins(0, 0, 0, 0);
        }
        protected override void OnBeginPrint(PrintEventArgs e) { Start(); base.OnBeginPrint(e); }
        protected override void OnPrintPage(PrintPageEventArgs e)
        {
            base.OnPrintPage(e);
                        // Real printers start at their printable edge, the preview starts at the paper edge
            if (!PrintController.IsPreview) e.Graphics.TranslateTransform(-e.PageSettings.HardMarginX, -e.PageSettings.HardMarginY);
            if (a5) e.Graphics.ScaleTransform(0.7048f, 0.7048f);
            e.HasMorePages = Draw(e.Graphics);
        }
        public virtual void Start() { PageNo = 0; }
        /// <summary>Draws one page and returns true if another page is needed.</summary>
        public abstract bool Draw(Graphics g);

        /// <summary>Printers count in 1/100 inch, the layout below is in millimetres.</summary>
        const float U = 100f / 25.4f;
        static readonly Dictionary<string, Font> Fonts = new Dictionary<string, Font>();
        static Font PrintFont(float points, bool bold)
        {
            string k = points + "|" + bold;
            Font f;
            if (!Fonts.TryGetValue(k, out f)) Fonts[k] = f = new Font(Theme.Font(points).FontFamily, points * 100f / 72f, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.World);
            return f;
        }
        protected static readonly Color InkC = Color.Black;
        protected static void Text(Graphics g, string s, float size, bool bold, float x, float y, float w, StringAlignment a = StringAlignment.Near, float h = 0, Color? c = null)
        {
            using (var f = new StringFormat { Alignment = a, Trimming = StringTrimming.EllipsisCharacter })
            using (var b = new SolidBrush(c ?? InkC))
            {
                if (h == 0) { f.FormatFlags = StringFormatFlags.NoWrap; h = size * 0.62f; }
                g.DrawString(s, PrintFont(size, bold), b, new RectangleF(x * U, y * U, w * U, h * U), f);
            }
        }
        protected static void Rule(Graphics g, float y, float x1 = Left, float x2 = Right, float w = 0.2f) { using (var p = new Pen(Color.Black, w * U)) g.DrawLine(p, x1 * U, y * U, x2 * U, y * U); }

        /// <summary>Prints the shop name and address and returns the next free position.</summary>
        protected float Head(Graphics g, string title)
        {
            Text(g, Shop.Get("shop_name"), 17, true, Left, 12, 125);
            float y = 21;
            foreach (string s in new[] { Shop.Get("shop_address").Replace("\r\n", ", "), Shop.Get("shop_phone") == "" ? "" : "Tel: " + Shop.Get("shop_phone"),
                Shop.VatRegistered && Shop.Get("vat_no") != "" ? "VAT No: " + Shop.Get("vat_no") : "" })
                if (s != "") { Text(g, s, 9.5f, false, Left, y, 125); y += 4.8f; }
            Text(g, title, 15, true, 126, 12.5f, 70, StringAlignment.Far);
            return Math.Max(y + 2, 33);
        }

        public void Preview(IWin32Window owner)
        {
            using (var d = new PrintPreviewDialog { Document = this, Width = 900, Height = 700, StartPosition = FormStartPosition.CenterParent, UseAntiAlias = true, ShowIcon = false })
            { d.PrintPreviewControl.Zoom = 1.0; d.ShowDialog(owner); }
        }
        public void Ask(IWin32Window owner)
        {
            using (var d = new PrintDialog { Document = this, UseEXDialog = true })
                if (d.ShowDialog(owner) == DialogResult.OK) Print();
        }
    }

    /// <summary>The wholesale bill, laid out like the supplier's bill: weight, bags, price per kg, discount and VAT.</summary>
    public class BillDoc : PaperDoc
    {
        readonly Bill b;
        readonly decimal account;
        int next;
        public BillDoc(Shop shop, Bill bill) : base(shop, "Bill " + bill.No)
        {
            b = bill;
            account = b.PartyId == 0 ? 0 : shop.GetParty(b.PartyId).Balance;
        }
        public override void Start() { base.Start(); next = 0; }

        static readonly float[] X = { 14, 22, 76, 98, 116, 136, 153, 171, 196 };
        static readonly string[] H = { "No", "Description", "Quantity", "Weight", "Price", "Per kg / L", "Discount", "Value" };

        public override bool Draw(Graphics g)
        {
            PageNo++;
            bool sale = b.Kind == "S";
            float y = Head(g, !sale ? "GOODS RECEIVED NOTE" : b.Mode == "X" ? "RETURN NOTE" : b.VatRate > 0 ? "TAX INVOICE" : "INVOICE");
            if (b.Void) Text(g, "CANCELLED", 15, true, 126, 20, 70, StringAlignment.Far, 0, Theme.Bad);
            Rule(g, y); y += 2.5f;
            Text(g, sale ? "Customer" : "Supplier", 8.5f, false, Left, y, 90);
            Text(g, b.PartyName, 11, true, Left, y + 4, 104);
            Text(g, b.PartyAddress.Replace("\r\n", ", "), 9, false, Left, y + 9.5f, 104);
            Text(g, (b.PartyPhone == "" ? "" : "Tel: " + b.PartyPhone + "   ") + (b.PartyVatNo == "" ? "" : "VAT No: " + b.PartyVatNo), 9, false, Left, y + 14, 104);
            string[,] info = { { sale ? "Bill no" : "GRN no", b.ShownNo }, { "Date", Theme.Day(b.Date) }, { "Payment", b.Mode == "X" ? (b.PaidNow != 0 ? "Cash given back" : "Off the account") : b.PaidNow >= b.Total ? "Paid" : b.Due == b.Date ? "Not paid" : (b.Due - b.Date).Days + " days credit" }, { "Due date", b.PaidNow >= b.Total ? "-" : Theme.Day(b.Due) } };
            for (int i = 0; i < 4; i++) { Text(g, info[i, 0], 9.5f, false, 128, y + i * 5, 28); Text(g, info[i, 1], 9.5f, true, 152, y + i * 5, 44, StringAlignment.Far); }
            y += 23;

            Rule(g, y, Left, Right, 0.4f);
            for (int i = 0; i < H.Length; i++) Text(g, H[i], 8.5f, true, X[i], y + 1.3f, X[i + 1] - X[i], i < 2 ? StringAlignment.Near : StringAlignment.Far);
            y += 7; Rule(g, y);
            while (next < b.Lines.Count && y < Bottom - 14)
            {
                BillLine l = b.Lines[next++];
                string[] v = { next.ToString(), l.Name, l.QtyText, l.Measure == "piece" ? "" : Packs.Amount(l.Measure, l.Kg), l.ByBag ? Theme.Money(l.UnitPrice * l.BagKg) : "", l.Measure == "piece" ? "" : Theme.Money(l.UnitPrice),
                    l.Discount == l.Extra ? "" : Theme.Money(l.Discount - l.Extra), Theme.Money(l.Gross) };
                for (int i = 0; i < v.Length; i++) Text(g, v[i], 9.5f, false, X[i], y + 1.3f, X[i + 1] - X[i], i < 2 ? StringAlignment.Near : StringAlignment.Far);
                y += 7; Rule(g, y, Left, Right, 0.1f);
            }
            Text(g, "Page " + PageNo, 8, false, 150, 286, 46, StringAlignment.Far);
            if (next < b.Lines.Count || y > Bottom - 78) { Text(g, "Continued on the next page", 8.5f, false, Left, 286, 80); return true; }

            y += 3;
            float top = y;
            var t = new List<KeyValuePair<string, decimal>> { P("Gross amount", b.Gross) };
            decimal extra = b.Lines.Sum(l => l.Extra);
            if (b.Discount != extra) t.Add(P("Discount", extra - b.Discount));
            if (extra != 0) t.Add(P("Bill discount", -extra));
            if (b.VatRate > 0) { t.Add(P("Sub total", b.SubTotal)); t.Add(P("VAT " + b.VatRate.ToString("0.##") + "%", b.Vat)); }
            foreach (var p in t) { Text(g, p.Key, 9.5f, false, 118, y, 44, StringAlignment.Far); Text(g, Theme.Money(p.Value), 9.5f, false, 162, y, 34, StringAlignment.Far); y += 5.5f; }
            Rule(g, y, 128, Right, 0.4f);
            Text(g, "Total LKR", 12, true, 118, y + 1.5f, 40, StringAlignment.Far); Text(g, Theme.Money(b.Total), 12, true, 154, y + 1.5f, 42, StringAlignment.Far);
            y += 8.5f; Rule(g, y, 128, Right, 0.4f); y += 2;
            foreach (Payment p in Shop.BillPayments(b.Id))
            { Text(g, (p.Amount < 0 ? "Cash given back" : p.Method + (p.ChequeNo == "" ? "" : " " + p.ChequeNo)), 9.5f, false, 104, y, 58, StringAlignment.Far); Text(g, Theme.Money(p.Amount), 9.5f, false, 162, y, 34, StringAlignment.Far); y += 5.5f; }
            if (sale && b.Mode != "X") { Text(g, "Balance of this bill", 9.5f, true, 112, y, 50, StringAlignment.Far); Text(g, Theme.Money(b.Total - b.PaidNow), 9.5f, true, 162, y, 34, StringAlignment.Far); }
            y += 8;

            Text(g, (b.TotalKg == 0 ? "" : "Total weight: " + Theme.Kg(Math.Abs(b.TotalKg)) + " kg     ") + "Items: " + b.Lines.Count + (sale ? "" : "     Supplier bill: " + b.No), 9.5f, false, Left, top, 98);
            Text(g, BillMath.InWords(b.Total), 9.5f, false, Left, top + 7, 96, StringAlignment.Near, 18);
            if (b.PartyId != 0) Text(g, "Account balance on " + Theme.Day(DateTime.Today) + ": " + Theme.Money(account), 9.5f, false, Left, top + 26, 98);
            if (b.User != "") Text(g, (sale ? "Served by: " : "Received by: ") + b.User, 9.5f, false, Left, top + 20, 98);
            if (b.Note != "") Text(g, "Note: " + b.Note, 9.5f, false, Left, top + 32, 96, StringAlignment.Near, 12);
            if (sale)
            {
                y = Math.Max(y, top + 46) + 12;
                Rule(g, y, Left, 70); Rule(g, y, 140, Right);
                Text(g, (b.Mode == "X" ? "Customer" : "Goods received by"), 8.5f, false, Left, y + 1, 56); Text(g, "For " + Shop.Get("shop_name"), 8.5f, false, 126, y + 1, 70, StringAlignment.Far);
                Text(g, Shop.Get("footer"), 9, false, Left, y + 9, Right - Left, StringAlignment.Center);
            }
            return false;
        }
        static KeyValuePair<string, decimal> P(string k, decimal v) { return new KeyValuePair<string, decimal>(k, v); }
    }

    /// <summary>Prints any list on the screen: reports, statements and price lists.</summary>
    public class TableDoc : PaperDoc
    {
        readonly string title, sub;
        readonly Grid grid;
        int next;
        public TableDoc(Shop shop, string title, string sub, Grid grid) : base(shop, title) { this.title = title; this.sub = sub; this.grid = grid; }
        public override void Start() { base.Start(); next = 0; }
        public override bool Draw(Graphics g)
        {
            PageNo++;
            float y = Head(g, "");
            Text(g, title, 13, true, Left, y, Right - Left); Text(g, sub, 9.5f, false, Left, y + 7, Right - Left); y += 14;
            float total = grid.Columns.Cast<DataGridViewColumn>().Sum(c => (float)c.Width), k = (Right - Left) / total;
            Action<Func<int, string>, bool> row = (cell, bold) =>
            {
                float x = Left;
                for (int i = 0; i < grid.Columns.Count; i++)
                {
                    float w = grid.Columns[i].Width * k;
                    bool right = grid.Columns[i].DefaultCellStyle.Alignment == DataGridViewContentAlignment.MiddleRight;
                    Text(g, cell(i), 9, bold, x, y + 1, w, right ? StringAlignment.Far : StringAlignment.Near);
                    x += w;
                }
                y += 6.4f;
            };
            Rule(g, y, Left, Right, 0.4f); row(i => grid.Columns[i].HeaderText, true); Rule(g, y);
            while (next < grid.Rows.Count && y < Bottom - 8)
            {
                DataGridViewRow r = grid.Rows[next++];
                row(i => Convert.ToString(r.Cells[i].Value), r.Tag as string == "total"); Rule(g, y, Left, Right, 0.1f);
            }
            Text(g, "Page " + PageNo + "     Printed " + DateTime.Now.ToString("dd MMM yyyy HH:mm"), 8, false, 110, 286, 86, StringAlignment.Far);
            return next < grid.Rows.Count;
        }
    }
}
