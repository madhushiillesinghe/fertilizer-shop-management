using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using FertilizerShop.Core;
using FertilizerShop.Printing;
using FertilizerShop.UI;

namespace FertilizerShop.Pages
{
    public class SalePage : PageBase
    {
        readonly Pick<Party> customer = new Pick<Party>();
        readonly Pick<Product> product = new Pick<Product>();
        readonly Choice mode = new Choice("Wholesale", "Retail"), unit = new Choice("Bags"), discKind = new Choice("Rs", "%");
        readonly DateBox date = new DateBox(), chequeDate = new DateBox();
        readonly NumBox qty = new NumBox(), price = new NumBox(), disc = new NumBox(), billDisc = new NumBox(), cash = new NumBox(), card = new NumBox(), bankIn = new NumBox(), cheque = new NumBox();
        readonly TextBox chequeNo = new TextBox { MaxLength = 30 }, bank = new TextBox { MaxLength = 60 }, note = new TextBox { MaxLength = 200 };
        readonly Timer settle = new Timer { Interval = 350 };   // asks for the price just after a name is clicked in the suggestions
        readonly Field fPrice, fDisc;
        readonly Control chequeRow, fBank;
        readonly Label info = new Txt("", 9.25f, false, Theme.Muted) { AutoSize = false, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
        readonly Btn otherPrice, held;
        readonly Label custInfo = new Txt("", 9.25f, false, Theme.Muted) { AutoSize = false, Dock = DockStyle.Top, Height = 38 };
        readonly Label sums = new Txt("", 9.25f, false, Theme.Muted) { AutoSize = false, Dock = DockStyle.Top, Height = 22, TextAlign = ContentAlignment.MiddleRight };
        readonly Label total = new Txt("0.00", 20f, true) { AutoSize = false, Dock = DockStyle.Top, Height = 40, TextAlign = ContentAlignment.MiddleRight };
        readonly Label left = new Txt("", 10.5f, true) { AutoSize = false, Dock = DockStyle.Top, Height = 28, TextAlign = ContentAlignment.MiddleRight };
        readonly Grid grid = new Grid { Empty = "Choose a product above, type the quantity and press Enter." };
        Bill bill = new Bill();
        bool cashTyped, busy, asking;
        List<PriceGroup> prices = new List<PriceGroup>();
        PriceGroup chosen;      // the price picked for the product now in the box
        long pricesFor;

        public SalePage(MainForm m) : base(m, "New sale", new Btn("Hold bill (Ctrl+H)", Btn.Look.Plain, null) { Name = "hold" }, new Btn("Held bills (00)", Btn.Look.Plain, null) { Name = "heldlist" })
        {
            Controls.Find("hold", true)[0].Click += (s, e) => OnHoldKey();
            held = (Btn)Controls.Find("heldlist", true)[0]; held.Click += (s, e) => OpenHeld();

            var side = new Sheet { Dock = DockStyle.Right, Width = 262, Padding = new Padding(14, 10, 14, 12) };
            var save = Act("Save and print", Btn.Look.Main, () => Save(true)); var only = Act("Save only (F9)", Btn.Look.Plain, () => Save(false));
            save.Dock = only.Dock = DockStyle.Bottom; save.Height = 44;
            Control row0 = Row(new Control[] { new Field("Bill discount", billDisc), new Field("In", discKind) }, 0, 66), row1 = Row(new Control[] { new Field("Cash", cash), new Field("Card", card) }, 0, 113), row2 = Row(new Control[] { new Field("Bank transfer", bankIn), new Field("Cheque", cheque) }, 0, 113);
            chequeRow = Row(new Control[] { new Field("Cheque no *", chequeNo), new Field("Cheque date", chequeDate) }, 0, 128); fBank = new Field("Bank", bank) { Dock = DockStyle.Top };
            row0.Height = row1.Height = row2.Height = chequeRow.Height = 57;
            var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
            Theme.Dock(scroll, new Txt("Total LKR", 9.5f, false, Theme.Muted) { AutoSize = false, Dock = DockStyle.Top, Height = 19, TextAlign = ContentAlignment.MiddleRight }, total, sums, row0, row1, row2, chequeRow, fBank, left, custInfo);
            Theme.Dock(side, only, Lay.Gap(8, DockStyle.Bottom), save, Lay.Gap(6, DockStyle.Bottom), scroll);

            var main = new Sheet { Dock = DockStyle.Fill, Padding = new Padding(16, 14, 16, 10) };
            var top = Row(new Control[] { new Field("Customer (empty = walk-in)", customer), new Field("Price list", mode), new Field("Date", date), new Field("Note", note) }, 0, 108, 132, 92);
            Btn add = Act("Add", Btn.Look.Main, AddLine); add.Margin = new Padding(0, 17, 0, 0); add.Width = 62;
            fPrice = new Field("Price / bag *", price); fDisc = new Field("Discount", disc);
            var entry = Row(new Control[] { new Field("Product *", product), new Field("Sell by", unit), new Field("Quantity *", qty), fPrice, fDisc, add }, 0, 96, 78, 98, 74, 64);
            var infoRow = new Panel { Dock = DockStyle.Top, Height = 32 };
            otherPrice = Act("Choose price", Btn.Look.Plain, () => AskPrice(true)); otherPrice.Dock = DockStyle.Right; otherPrice.Height = 28; otherPrice.Visible = false;
            Theme.Dock(infoRow, otherPrice, info);
            grid.Cols("*Product:110", ">Quantity:88", ">Price:78", ">Discount:72", ">Amount:98");
            grid.OnOpen(EditLine);
            var foot = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 44, Padding = new Padding(0, 8, 0, 0) };
            foot.Controls.Add(Act("Change line", Btn.Look.Plain, EditLine)); foot.Controls.Add(Act("Remove line", Btn.Look.Plain, () => { bill.Lines.Remove(grid.Need<BillLine>("a line")); ShowLines(); }));
            foot.Controls.Add(Act("New customer", Btn.Look.Plain, NewCustomer));
            Theme.Dock(main, top, entry, infoRow, foot, grid);
            Theme.Dock(Content, side, Lay.Gap(14, DockStyle.Right), main);

            product.Changed += (s, e) => { ProductChanged(true); settle.Stop(); if (prices.Count > 1 && chosen == null) settle.Start(); };
            settle.Tick += (s, e) =>
            {
                settle.Stop();
                // While typing, the added end of the name is still marked: wait for Enter or a click
                if (product.SelectionLength == 0 || product.SelectionLength == product.Text.Length) Later(() => AskPrice(false));
            };
            Disposed += (s, e) => settle.Dispose();
            unit.SelectedIndexChanged += (s, e) => { if (!busy) ShowPrice(); };
            mode.SelectedIndexChanged += (s, e) => ShowPrice();
            product.Leave += (s, e) => Later(() => AskPrice(false)); product.SelectionChangeCommitted += (s, e) => Later(() => AskPrice(false));
            customer.Changed += (s, e) => CustomerChanged();
            cash.KeyPress += (s, e) => cashTyped = true;
            foreach (NumBox b in new[] { cash, card, bankIn, cheque }) b.TextChanged += (s, e) => { if (!busy) ShowPayment(); };
            billDisc.TextChanged += (s, e) => { if (!busy) ShowTotals(); }; discKind.SelectedIndexChanged += (s, e) => { if (!busy) ShowTotals(); };
            foreach (Control c in new Control[] { qty, price, disc }) c.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Theme.Try(this, AddLine); } };
            product.Accepted += (s, e) => { AskPrice(false); if (product.Value != null) qty.Focus(); };
            customer.Accepted += (s, e) => product.Focus();
        }

        void Later(Action a) { if (IsHandleCreated) BeginInvoke((Action)(() => { if (!IsDisposed && Form.ActiveForm == Main) a(); })); }

        /// <summary>One line of fields. The first field (width 0) takes the spare space.</summary>
        internal static TableLayoutPanel Row(Control[] c, params int[] w)
        {
            var t = new TableLayoutPanel { Dock = DockStyle.Top, Height = 62, ColumnCount = c.Length, RowCount = 1 };
            for (int i = 0; i < c.Length; i++)
            {
                t.ColumnStyles.Add(w[i] == 0 ? new ColumnStyle(SizeType.Percent, 100) : new ColumnStyle(SizeType.Absolute, w[i]));
                if (c[i] is Field) { c[i].Dock = DockStyle.Fill; c[i].Margin = new Padding(0, 0, i == c.Length - 1 ? 0 : 10, 4); }
                t.Controls.Add(c[i], i, 0);
            }
            return t;
        }

        public override void Reload()
        {
            Main.Mark("New sale");
            customer.Fill(Shop.Parties("C")); product.Fill(Shop.Products());
            ProductChanged(false); CustomerChanged(); ShowLines(); ShowHeld();
        }
        void ShowHeld() { int n = Shop.HeldCount; held.Text = "Held bills (" + n + ")"; held.Enabled = n > 0; }

        public override Control Start { get { return product; } }
        bool ByBag { get { return unit.SelectedIndex == 0; } }
        static bool OnlyLoose(Product p) { return p.Pack == "Loose"; }
        decimal Per(Product p) { return ByBag ? p.BagKg : 1; }

        // ---------- product and price ----------
        void ProductChanged(bool fresh)
        {
            Product p = product.Value;
            if (p == null) { pricesFor = 0; prices.Clear(); chosen = null; }
            else if (p.Id != pricesFor)
            {
                pricesFor = p.Id; prices = Shop.Prices(p.Id); chosen = prices.Count == 1 ? prices[0] : null;
                busy = true;
                unit.Items.Clear(); unit.Items.Add(OnlyLoose(p) ? p.Measure : Packs.Many(p.Pack, p.Measure).Substring(0, 1).ToUpper() + Packs.Many(p.Pack, p.Measure).Substring(1));
                if (p.CanLoose && !OnlyLoose(p) && p.Measure != "piece") unit.Items.Add("Loose " + p.Measure);
                unit.SelectedIndex = 0; busy = false;
            }
            ShowPrice();
        }

        decimal Used(long productId, PriceGroup g) { return bill.Lines.Where(l => l.ProductId == productId && (g == null || l.WholesaleKg == g.WholesaleKg && l.RetailKg == g.RetailKg)).Sum(l => l.Kg); }

        void ShowPrice()
        {
            Product p = product.Value;
            otherPrice.Visible = p != null && prices.Count > 1;
            if (p == null) { info.Text = product.Text == "" ? "" : "Keep typing, or choose from the list."; info.ForeColor = Theme.Muted; price.Value = 0; fPrice.Title = "Price *"; return; }
            fPrice.Title = "Price / " + (ByBag ? p.One : p.Measure) + " *";
            decimal kg = (chosen == null ? p.StockKg : chosen.Kg) - Used(p.Id, chosen);
            info.ForeColor = kg <= p.ReorderKg ? Theme.Bad : Theme.Muted;
            info.Text = p.StockKg == 0 ? "No stock. Restock it first." : "In stock" + (chosen != null && prices.Count > 1 ? " at this price: " : ": ") + p.Count(kg) + (chosen == null ? ", with " + prices.Count + " different prices" : "");
            price.Value = chosen == null ? 0 : BillMath.Cents((mode.SelectedIndex == 0 ? chosen.WholesaleKg : chosen.RetailKg) * Per(p));
        }

        /// <summary>When old and new stock have different prices, asks which one is being sold.</summary>
        void AskPrice(bool again)
        {
            Product p = product.Value;
            if (asking || p == null || prices.Count < 2 || chosen != null && !again) return;
            asking = true;
            try
            {
                using (var d = new PriceDialog(p, prices, Shop.IsAdmin, g => g.Kg - Used(p.Id, g)))
                    if (d.ShowDialog(this) == DialogResult.OK) { chosen = d.Chosen; ShowPrice(); qty.Focus(); }
                    else if (chosen == null) { product.Value = null; product.Focus(); }
            }
            finally { asking = false; }
        }

        void CustomerChanged()
        {
            Party c = customer.Value;
            custInfo.ForeColor = Theme.Muted;
            if (c == null) custInfo.Text = customer.Text.Trim() == "" ? "Walk-in customer pays in full." : "This name is not in the customer list.";
            else
            {
                custInfo.Text = c.Name + " already owes " + Theme.Money(c.Balance) + (c.CreditLimit > 0 ? "\nCredit limit " + Theme.Money(c.CreditLimit) : "\n" + c.CreditDays + " days credit");
                if (c.CreditLimit > 0 && c.Balance > c.CreditLimit) custInfo.ForeColor = Theme.Bad;
            }
        }

        // ---------- lines ----------
        void AddLine()
        {
            Product p = product.Value;
            if (p == null) { product.Focus(); throw new ShopException("Choose a product from the list."); }
            if (p.StockKg == 0) throw new ShopException(p.Name + " has no stock. Restock it first.");
            if (chosen == null) { AskPrice(false); if (chosen == null) return; }
            qty.Check("Quantity"); price.Check("Price"); disc.Check("Discount");
            if (qty.Value <= 0) { qty.Focus(); throw new ShopException("Enter the quantity."); }
            if (price.Value <= 0) { price.Focus(); throw new ShopException("Enter the price."); }
            if (disc.Value < 0 || disc.Value > price.Value) { disc.Focus(); throw new ShopException("The discount must be between 0 and the price."); }
            decimal per = Per(p), kg = qty.Value * per, free = chosen.Kg - Used(p.Id, chosen);
            if (kg > free) { qty.Focus(); throw new ShopException("Only " + p.Count(free) + " of " + p.Name + " is left" + (prices.Count > 1 ? " at this price. Add the rest as another line with the other price." : ".")); }
            bill.Lines.Add(new BillLine { ProductId = p.Id, Code = p.Code, Name = p.Name, Pack = p.Pack, Measure = p.Measure, BagKg = p.BagKg, ByBag = ByBag, Kg = kg, PriceKg = price.Value / per, DiscKg = disc.Value / per, WholesaleKg = chosen.WholesaleKg, RetailKg = chosen.RetailKg });
            ShowLines();
            product.Value = null; qty.Value = 0; disc.Value = 0; product.Focus();
        }

        void EditLine()
        {
            BillLine l = grid.Need<BillLine>("a line");
            bill.Lines.Remove(l); ShowLines();
            product.Text = l.Name; ProductChanged(true);
            chosen = prices.FirstOrDefault(g => g.WholesaleKg == l.WholesaleKg && g.RetailKg == l.RetailKg);
            if (!l.ByBag && unit.Items.Count > 1) unit.SelectedIndex = 1;
            ShowPrice();
            decimal per = l.ByBag ? l.BagKg : 1;
            qty.Value = l.Qty; price.Value = BillMath.Cents(l.PriceKg * per); disc.Value = BillMath.Cents(l.DiscKg * per); qty.Focus();
        }

        void ShowLines()
        {
            grid.Rows.Clear();
            foreach (BillLine l in bill.Lines)
            {
                decimal per = l.ByBag ? l.BagKg : 1;
                grid.Add(l, l.Name, l.QtyText, Theme.Money(l.PriceKg * per), l.DiscKg == 0 ? "" : Theme.Money(l.DiscKg * per), Theme.Money((l.PriceKg - l.DiscKg) * l.Kg));
            }
            grid.ClearSelection();
            ShowTotals();
        }

        // ---------- money ----------
        void ShowTotals()
        {
            bill.VatRate = Shop.VatRegistered ? Shop.VatRate : 0;
            decimal before = BillMath.BeforeBillDiscount(bill);
            decimal d = discKind.SelectedIndex == 1 ? BillMath.Cents(before * billDisc.Value / 100) : billDisc.Value;
            bill.BillDisc = Math.Max(0, Math.Min(d, before));
            BillMath.Totals(bill);
            decimal lineDisc = BillMath.Cents(bill.Lines.Sum(l => l.DiscKg * l.Kg));
            total.Text = Theme.Money(bill.Total);
            sums.Text = (lineDisc + bill.BillDisc > 0 ? "Discount given " + Theme.Money(lineDisc + bill.BillDisc) : "") + (bill.VatRate > 0 ? "  VAT " + Theme.Money(bill.Vat) : "");
            ShowPayment();
        }

        void ShowPayment()
        {
            decimal other = card.Value + bankIn.Value + cheque.Value;
            if (!cashTyped) { busy = true; cash.Value = Math.Max(0, bill.Total - other); busy = false; }
            chequeRow.Visible = fBank.Visible = cheque.Value > 0;
            decimal d = bill.Total - other - cash.Value;
            left.Text = other > bill.Total ? "Too much by " + Theme.Money(other - bill.Total) : d < 0 ? "Give change " + Theme.Money(-d) : d == 0 ? (bill.Total > 0 ? "Paid in full" : "") : "On credit " + Theme.Money(d);
            left.ForeColor = d > 0 || other > bill.Total ? Theme.Bad : Theme.Good;
        }

        void NewCustomer()
        {
            var p = new Party { Kind = "C", Name = customer.Value == null ? customer.Text : "" };
            using (var d = new PartyDialog(Shop, p)) if (d.ShowDialog(this) == DialogResult.OK) { customer.Fill(Shop.Parties("C")); customer.Value = customer.Items.Cast<Party>().FirstOrDefault(x => x.Id == p.Id); CustomerChanged(); }
        }

        // ---------- hold ----------
        public override void OnHoldKey() { Theme.Try(this, HoldBill); }
        internal void HoldBill()
        {
            if (product.Text != "" && qty.Value > 0) throw new ShopException("You typed a product but did not press Add. Add it, or clear it first.");
            Fill();
            string label = customer.Text.Trim() == "" ? "Walk-in customer" : customer.Text.Trim();
            Shop.Hold(bill, label);
            bill = new Bill();
            Main.Open(new SalePage(Main)); Main.Say("Bill for " + label + " is on hold. Open it again with Held bills.");
        }
        public void OpenHeld() { Theme.Try(this, () => { using (var d = new HeldDialog(Shop)) { bool ok = d.ShowDialog(this) == DialogResult.OK; ShowHeld(); if (ok && CanLeave()) Recall(d.Chosen); } }); }
        internal void Recall(HeldBill h)
        {
            bill = h.Bill;
            customer.Value = customer.Items.Cast<Party>().FirstOrDefault(p => p.Id == bill.PartyId);
            if (customer.Value == null && h.Label != "Walk-in customer") customer.Text = h.Label;
            mode.SelectedIndex = bill.Mode == "R" ? 1 : 0; note.Text = bill.Note; discKind.SelectedIndex = 0; billDisc.Value = bill.BillDisc; cashTyped = false;
            Shop.DropHeld(h.Id);
            product.Value = null; ProductChanged(false); CustomerChanged(); ShowLines(); ShowHeld();
        }

        // ---------- save ----------
        void Fill()
        {
            Party c = customer.Value;
            bill.PartyId = c == null ? 0 : c.Id; bill.Mode = mode.SelectedIndex == 0 ? "W" : "R"; bill.Date = date.Date; bill.Note = note.Text.Trim();
            bill.Due = c == null ? bill.Date : bill.Date.AddDays(c.CreditDays);
        }
        public override void OnSaveKey() { Theme.Try(this, () => Save(false)); }

        internal void Save(bool print)
        {
            if (bill.Lines.Count == 0) { product.Focus(); throw new ShopException("Add at least one product. Fill the boxes marked with *, then press Add."); }
            if (product.Text != "" && qty.Value > 0) throw new ShopException("You typed a product but did not press Add. Add it, or clear it first.");
            Party c = customer.Value;
            if (c == null && customer.Text.Trim() != "") throw new ShopException(customer.Text + " is not in the customer list. Use New customer, or clear the name.");
            billDisc.Check("Bill discount"); cash.Check("Cash"); card.Check("Card"); bankIn.Check("Bank transfer"); cheque.Check("Cheque");
            if (discKind.SelectedIndex == 1 ? billDisc.Value > 100 : billDisc.Value > BillMath.BeforeBillDiscount(bill)) throw new ShopException("The bill discount is more than the bill.");
            foreach (NumBox n in new[] { billDisc, cash, card, bankIn, cheque }) if (n.Value < 0) throw new ShopException("Amounts cannot be less than 0.");
            if (cheque.Value > 0 && chequeNo.Text.Trim() == "") { chequeNo.Focus(); throw new ShopException("Enter the cheque number."); }
            Fill();
            decimal other = card.Value + bankIn.Value + cheque.Value;
            if (other > bill.Total) throw new ShopException("Card, bank and cheque come to more than the bill total.");
            decimal inCash = Math.Min(cash.Value, bill.Total - other), paid = other + inCash;
            if (Shop.IsAdmin)
            {
                foreach (BillLine l in bill.Lines)
                {
                    PriceGroup g = Shop.Prices(l.ProductId).FirstOrDefault(x => x.WholesaleKg == l.WholesaleKg && x.RetailKg == l.RetailKg);
                    if (g != null && l.Net / l.Kg < g.CostKg - 0.01m && !Theme.Ask(this, l.Name + " is sold below its cost. One " + Packs.One(l.Pack, l.Measure) + " cost you " + Theme.Money(g.CostKg * l.BagKg) + ".\n\nSell anyway?", "Below cost")) return;
                }
                if (c != null && c.CreditLimit > 0 && paid < bill.Total && c.Balance + bill.Total - paid > c.CreditLimit &&
                    !Theme.Ask(this, c.Name + " will owe " + Theme.Money(c.Balance + bill.Total - paid) + ". The credit limit is " + Theme.Money(c.CreditLimit) + ".\n\nSell anyway?", "Over the credit limit")) return;
            }
            Shop.SaveSale(bill, new List<Payment> { new Payment { Method = "Cash", Amount = inCash }, new Payment { Method = "Card", Amount = card.Value }, new Payment { Method = "Bank transfer", Amount = bankIn.Value },
                new Payment { Method = "Cheque", Amount = cheque.Value, ChequeNo = chequeNo.Text, Bank = bank.Text, ChequeDate = chequeDate.Date } });
            long id = bill.Id; string no = bill.No; decimal change = cash.Value - inCash;
            bill = new Bill();
            Main.Open(new SalePage(Main));
            Main.Say("Bill " + no + " saved" + (change > 0 ? ". Give change " + Theme.Money(change) : ""));
            if (print) Theme.Try(Main, () => { using (var d = new BillDoc(Main.Shop, Main.Shop.GetBill(id))) d.Ask(Main); });
        }

        public override bool CanLeave() { return bill.Lines.Count == 0 || Theme.Ask(this, "This bill is not saved. Leave and lose it?\n\nTo keep it, choose No and press Hold bill.", "Bill not saved"); }
    }
}
