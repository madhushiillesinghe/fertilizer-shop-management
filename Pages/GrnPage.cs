using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using FertilizerShop.Core;
using FertilizerShop.UI;

namespace FertilizerShop.Pages
{
    /// <summary>Goods received note (GRN): enter a supplier bill, or correct one that is already saved.</summary>
    public class GrnPage : PageBase
    {
        readonly Pick<Party> supplier = new Pick<Party>();
        readonly Pick<Product> product = new Pick<Product>();
        readonly TextBox no = new TextBox { MaxLength = 40 }, note = new TextBox { MaxLength = 200 };
        readonly DateBox date = new DateBox();
        readonly NumBox days = new NumBox(60), vat = new NumBox(18), price = new NumBox(), qty = new NumBox(), disc = new NumBox(), whole = new NumBox(), retail = new NumBox(), paper = new NumBox();
        readonly Choice per = new Choice("1 kg", "1 bag");
        readonly Field fQty, fWhole, fRetail;
        readonly Label real = new Txt("", 9.25f, false, Theme.Muted) { AutoSize = false, Dock = DockStyle.Fill, Margin = new Padding(0, 8, 8, 0), TextAlign = ContentAlignment.MiddleLeft };
        readonly Label names = new Txt("Gross amount\nDiscount\nVAT\nTotal LKR", 10.5f) { AutoSize = false, Width = 104, Dock = DockStyle.Left, TextAlign = ContentAlignment.TopRight };
        readonly Label sums = new Txt("", 10.5f, true) { AutoSize = false, Dock = DockStyle.Fill, TextAlign = ContentAlignment.TopRight };
        readonly Label match = new Txt("", 10f, true) { AutoSize = false, Size = new Size(280, 44), Margin = new Padding(0, 4, 0, 0), Padding = new Padding(0, 18, 0, 0) };
        readonly Grid grid = new Grid { Empty = "Copy each line from the supplier's bill, then press Add." };
        readonly bool correcting;
        long lineId;        // the saved line now being changed
        bool busy, dirty;
        Bill bill;

        public GrnPage(MainForm m, Bill saved = null) : base(m, saved == null ? "Goods received (GRN)" : "Correct " + saved.GrnNo)
        {
            correcting = saved != null; bill = saved ?? new Bill { Kind = "P" };
            var main = new Sheet { Dock = DockStyle.Fill, Padding = new Padding(16, 12, 16, 10) };
            var top = SalePage.Row(new Control[] { new Field("Supplier *", supplier), new Field("Supplier bill no *", no), new Field("Bill date", date), new Field("Credit days", days), new Field("VAT %", vat), new Field("Note", note) }, 0, 130, 134, 84, 66, 120);
            fQty = new Field("Quantity *", qty); fWhole = new Field("Wholesale price *", whole); fRetail = new Field("Retail price *", retail);
            var entry = SalePage.Row(new Control[] { new Field("Product *", product), new Field("Price is for", per), new Field("Supplier price *", price), new Field("Discount", disc), fQty }, 0, 96, 116, 90, 104);
            Btn add = Act("Add", Btn.Look.Main, AddLine); add.Margin = new Padding(0, 17, 0, 0); add.Width = 66;
            var sell = SalePage.Row(new Control[] { real, fWhole, fRetail, add }, 0, 140, 140, 68);
            grid.Cols("*Product:110", ">Quantity:90", ">Unit price:74", ">Discount:84", ">Value:92", ">Real cost:82", ">Wholesale:82", ">Retail:80");
            grid.OnOpen(EditLine);
            var bottom = new Panel { Dock = DockStyle.Bottom, Height = 108, Padding = new Padding(0, 8, 0, 0) };
            var tot = new Panel { Dock = DockStyle.Right, Width = 250 }; Theme.Dock(tot, names, sums);
            var left = new FlowLayoutPanel { Dock = DockStyle.Fill };
            left.Controls.AddRange(new Control[] { new Field("Total printed on the bill", paper, 190) { Height = 52, Margin = new Padding(0, 0, 12, 4) }, match });
            left.SetFlowBreak(match, true);
            left.Controls.AddRange(new Control[] { Act(correcting ? "Save correction (F9)" : "Save GRN (F9)", Btn.Look.Main, Save), Act("Change line", Btn.Look.Plain, EditLine),
                Act("Remove line", Btn.Look.Plain, () => { bill.Lines.Remove(grid.Need<BillLine>("a line")); dirty = true; ShowLines(); }), Act("New product", Btn.Look.Plain, NewProduct) });
            Theme.Dock(bottom, tot, left);
            Theme.Dock(main, top, entry, sell, bottom, grid);
            Theme.Dock(Content, main);

            product.Changed += (s, e) => ProductChanged(); per.SelectedIndexChanged += (s, e) => { if (!busy) SupplierPrice(); };
            supplier.Changed += (s, e) => { Party p = supplier.Value; if (p != null && !correcting) days.Text = p.CreditDays.ToString(); };
            price.TextChanged += (s, e) => ShowReal(); disc.TextChanged += (s, e) => ShowReal();
            vat.TextChanged += (s, e) => { ShowLines(); ShowReal(); }; paper.TextChanged += (s, e) => ShowMatch();
            foreach (Control c in new Control[] { retail, whole }) c.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Theme.Try(this, AddLine); } };
            foreach (Control c in new Control[] { qty, price, disc }) c.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; SelectNextControl((Control)s, true, true, true, true); } };
            product.Accepted += (s, e) => price.Focus();
            if (correcting) { no.Text = bill.No; date.Date = bill.Date; days.Text = (bill.Due - bill.Date).Days.ToString(); vat.Text = bill.VatRate.ToString("0.##"); note.Text = bill.Note; }
        }

        public override void Reload()
        {
            Main.Mark("Goods received");
            var list = Shop.Parties("S", correcting);
            supplier.Fill(list); product.Fill(Shop.Products());
            if (bill.PartyId != 0) supplier.Value = list.FirstOrDefault(p => p.Id == bill.PartyId);
            else if (list.Count == 1) supplier.Value = list[0];
            ShowLines(); ProductChanged();
        }

        public override Control Start { get { return correcting ? (Control)product : no; } }
        bool PerPack { get { return per.SelectedIndex == per.Items.Count - 1; } }
        decimal OneSize(Product p) { return PerPack ? p.BagKg : 1; }

        void ProductChanged()
        {
            Product p = product.Value;
            string one = p == null ? "" : " / " + p.One;
            fWhole.Title = "Wholesale" + (p == null ? " price" : one) + " *"; fRetail.Title = "Retail" + (p == null ? " price" : one) + " *"; fQty.Title = p == null ? "Quantity *" : "No of " + Packs.Many(p.Pack, p.Measure) + " *";
            lineId = 0;
            if (p == null) { price.Value = disc.Value = whole.Value = retail.Value = 0; ShowReal(); return; }
            busy = true; per.Items.Clear();
            if (p.Pack != "Loose" && p.Measure != "piece") per.Items.Add("1 " + p.Measure);
            per.Items.Add("1 " + p.One); per.SelectedIndex = p.Pack == "Bag" ? 0 : per.Items.Count - 1; busy = false;
            whole.Value = BillMath.Cents(p.WholesaleKg * p.BagKg); retail.Value = BillMath.Cents(p.RetailKg * p.BagKg);
            SupplierPrice();
        }
        void SupplierPrice() { Product p = product.Value; if (p == null) return; price.Value = BillMath.Cents(p.SupplierKg * OneSize(p)); disc.Value = BillMath.Cents(p.SupplierDiscKg * OneSize(p)); ShowReal(); }

        decimal RealCost(decimal net, decimal n) { return n == 0 ? 0 : net * (Shop.VatRegistered ? 1 : 1 + vat.Value / 100m) / n; }
        void ShowReal()
        {
            Product p = product.Value;
            if (p == null) { real.Text = "Boxes marked * must be filled."; return; }
            var l = new BillLine { PriceKg = price.Value / OneSize(p), DiscKg = disc.Value / OneSize(p), Kg = p.BagKg }; BillMath.Line(l, vat.Value);
            real.Text = "One " + p.One + " costs you " + Theme.Money(RealCost(l.Net, 1)) + ".\nYou have " + p.Count(p.StockKg) + (p.StockKg > 0 ? ", selling at " + string.Join(" and ", Shop.Prices(p.Id).Select(g => Theme.Money(g.WholesaleKg * p.BagKg))) + ". It keeps that price" : "") + ".";
        }

        void AddLine()
        {
            Product p = product.Value;
            if (p == null) { product.Focus(); throw new ShopException("Choose a product, or use New product."); }
            price.Check("Supplier price"); qty.Check("Quantity"); disc.Check("Discount"); whole.Check("Wholesale price"); retail.Check("Retail price");
            if (price.Value <= 0) { price.Focus(); throw new ShopException("Enter the supplier price."); }
            if (disc.Value < 0 || disc.Value > price.Value) { disc.Focus(); throw new ShopException("The discount must be between 0 and the price."); }
            if (qty.Value <= 0) { qty.Focus(); throw new ShopException("Enter the quantity."); }
            if (whole.Value <= 0) { whole.Focus(); throw new ShopException("Enter your wholesale price."); }
            if (retail.Value <= 0) { retail.Focus(); throw new ShopException("Enter your retail price."); }
            var l = new BillLine { Id = lineId, ProductId = p.Id, Code = p.Code, Name = p.Name, Pack = p.Pack, Measure = p.Measure, BagKg = p.BagKg, Kg = qty.Value * p.BagKg, PriceKg = price.Value / OneSize(p), DiscKg = disc.Value / OneSize(p), WholesaleKg = whole.Value / p.BagKg, RetailKg = retail.Value / p.BagKg };
            BillMath.Line(l, vat.Value);
            decimal cost = RealCost(l.Net, l.Qty);
            if (Math.Min(whole.Value, retail.Value) < cost && !Theme.Ask(this, "Your selling price is less than the cost. One " + p.One + " costs you " + Theme.Money(cost) + ".\n\nAdd it anyway?", "Below cost")) return;
            bill.Lines.Add(l); dirty = true;
            ShowLines(); product.Value = null; qty.Value = 0; ProductChanged(); product.Focus();
        }

        void EditLine()
        {
            BillLine l = grid.Need<BillLine>("a line");
            product.Value = product.Items.Cast<Product>().FirstOrDefault(p => p.Id == l.ProductId);
            if (product.Value == null) throw new ShopException(l.Name + " was removed from the shop. Bring it back in Stock first.");
            ProductChanged();
            bill.Lines.Remove(l); dirty = true; ShowLines();
            lineId = l.Id;
            price.Value = Math.Round(l.PriceKg * OneSize(product.Value), 4); disc.Value = Math.Round(l.DiscKg * OneSize(product.Value), 4); qty.Value = l.Qty; whole.Value = BillMath.Cents(l.WholesaleKg * l.BagKg); retail.Value = BillMath.Cents(l.RetailKg * l.BagKg); qty.Focus();
        }

        void ShowLines()
        {
            bill.VatRate = vat.Value; BillMath.Totals(bill);
            grid.Rows.Clear();
            foreach (BillLine l in bill.Lines)
                grid.Add(l, l.Name, l.QtyText, Theme.Money(l.Pack == "Bag" ? l.UnitPrice : l.UnitPrice * l.BagKg), Theme.Money(l.Discount), Theme.Money(l.Gross), Theme.Money(RealCost(l.Net, l.Qty)), Theme.Money(l.WholesaleKg * l.BagKg), Theme.Money(l.RetailKg * l.BagKg));
            grid.ClearSelection();
            sums.Text = Theme.Money(bill.Gross) + "\n" + Theme.Money(-bill.Discount) + "\n" + Theme.Money(bill.Vat) + "\n" + Theme.Money(bill.Total);
            ShowMatch();
        }

        void ShowMatch()
        {
            decimal d = bill.Total - paper.Value;
            match.Text = paper.Value == 0 ? "" : d == 0 ? "Matches the supplier's bill" : "Different by " + Theme.Money(Math.Abs(d)) + (d > 0 ? " (entered more)" : " (entered less)");
            match.ForeColor = d == 0 ? Theme.Good : Theme.Bad;
        }

        void NewProduct()
        {
            var p = new Product { Name = product.Value == null ? product.Text : "" };
            using (var d = new ProductDialog(Shop, p, false)) if (d.ShowDialog(this) == DialogResult.OK) { product.Fill(Shop.Products()); product.Value = product.Items.Cast<Product>().FirstOrDefault(x => x.Id == p.Id); ProductChanged(); }
        }

        public override void OnSaveKey() { Theme.Try(this, Save); }
        internal void Save()
        {
            if (product.Text != "" && qty.Value > 0) throw new ShopException("You typed a product but did not press Add. Add it, or clear it first.");
            Party s = supplier.Value;
            if (s == null) { supplier.Focus(); throw new ShopException("Choose the supplier from the list. This box must be filled."); }
            if (no.Text.Trim() == "") { no.Focus(); throw new ShopException("Enter the supplier's bill number. This box must be filled."); }
            days.Check("Credit days"); vat.Check("VAT"); paper.Check("Total printed on the bill");
            if (vat.Value < 0 || days.Value < 0) throw new ShopException("VAT and credit days cannot be less than 0.");
            bill.PartyId = s.Id; bill.No = no.Text.Trim(); bill.Date = date.Date; bill.Due = date.Date.AddDays((int)days.Value); bill.Note = note.Text.Trim();
            if (paper.Value != 0 && paper.Value != bill.Total && !Theme.Ask(this, "The total here is " + Theme.Money(bill.Total) + " but the supplier's bill says " + Theme.Money(paper.Value) + ".\n\nSave anyway?", "Totals are different")) return;
            Shop.SaveGrn(bill);
            string n = bill.GrnNo; dirty = false;
            Main.Go("Goods received"); Main.Say(n + (correcting ? " corrected. Stock and costs are updated." : " saved. Stock is updated."));
        }
        public override bool CanLeave() { return !dirty || bill.Lines.Count == 0 && !correcting || Theme.Ask(this, "This GRN is not saved. Leave and lose the changes?", "GRN not saved"); }
    }
}
