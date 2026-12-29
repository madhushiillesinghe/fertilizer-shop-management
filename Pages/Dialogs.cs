using System;
using System.Collections.Generic;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using FertilizerShop.Core;
using FertilizerShop.Printing;
using FertilizerShop.UI;

namespace FertilizerShop.Pages
{
    /// <summary>Add or edit a product. A new product can get its first stock here too.</summary>
    public class ProductDialog : Dialog
    {
        /// <summary>Message to show when the dialog did a restock instead.</summary>
        public string Said;
        readonly Shop shop; readonly Product p;
        readonly TextBox name = new TextBox { MaxLength = 80 }, code = new TextBox { MaxLength = 30 };
        readonly Choice pack = new Choice(Packs.Names), measure = new Choice(Packs.Measures);
        readonly NumBox size, whole, retail, low, stock = new NumBox(), cost = new NumBox();
        readonly CheckBox loose = new CheckBox { AutoSize = false, Size = new Size(420, 26) };
        readonly Choice oldStock = new Choice("Choose one", "Keeps its old price", "Gets the new price");
        readonly Field fOld;
        readonly decimal wasWhole, wasRetail;
        readonly Field fSize, fMeasure, fWhole, fRetail, fLow, fStock, fCost;

        public ProductDialog(Shop shop, Product p, bool withStock) : base(p.Id == 0 ? "Add product" : "Edit product", 480, p.Id == 0 ? (withStock ? 488 : 426) : p.StockKg > 0 ? 490 : 426, "Save product", null)
        {
            this.shop = shop; this.p = p; OnSave = Save;
            name.Text = p.Name; code.Text = p.Code; pack.Text = p.Pack; measure.Text = p.Measure == "piece" ? "kg" : p.Measure; loose.Checked = p.CanLoose;
            size = new NumBox(p.Id == 0 ? 0 : p.BagKg); whole = new NumBox(BillMath.Cents(p.WholesaleKg * p.BagKg)); retail = new NumBox(BillMath.Cents(p.RetailKg * p.BagKg)); low = new NumBox(p.ReorderKg / p.BagKg);
            fSize = new Field("Size *", size, 98); fMeasure = new Field("In", measure, 94); fWhole = new Field("Wholesale *", whole, 204); fRetail = new Field("Retail *", retail, 204);
            fLow = new Field("Reorder", low, 204); fStock = new Field("Stock", stock, 204); fCost = new Field("Cost", cost, 204);
            Body.Controls.AddRange(new Control[] { new Field("Product name *", name, 420), new Field("Sold in *", pack, 204), fSize, fMeasure, fWhole, fRetail, new Field("Item code", code, 204), fLow });
            if (p.Id == 0 && withStock) Body.Controls.AddRange(new Control[] { fStock, fCost });
            Body.Controls.Add(loose);
            wasWhole = whole.Value; wasRetail = retail.Value;
            fOld = new Field("The " + p.Count(p.StockKg) + " in the shop now *", oldStock, 420) { Visible = false };
            Body.Controls.Add(fOld);
            whole.TextChanged += (s, e) => fOld.Visible = NewPrice; retail.TextChanged += (s, e) => fOld.Visible = NewPrice;
            if (p.Id != 0 && p.AvgCost > 0) Body.Controls.Add(new Txt("One " + p.One + " costs you " + Theme.Money(p.AvgCost * p.BagKg) + " on average.", 9.75f, true) { AutoSize = false, Size = new Size(420, 24) });
            pack.SelectedIndexChanged += (s, e) => Names(); measure.SelectedIndexChanged += (s, e) => Names();
            Names();
        }
        /// <summary>The price was changed while there is stock, so the old stock needs an answer.</summary>
        bool NewPrice { get { return p.StockKg > 0 && (whole.Value != wasWhole || retail.Value != wasRetail); } }
        bool Whole { get { return pack.Text == "Loose" || pack.Text == "Piece"; } }
        string M { get { return pack.Text == "Piece" ? "piece" : measure.Text; } }
        void Names()
        {
            string one = Packs.One(pack.Text, M), many = Packs.Many(pack.Text, M);
            fSize.Visible = !Whole; fMeasure.Visible = pack.Text != "Piece"; loose.Visible = !Whole;
            fSize.Title = "One " + one + " has *";
            fWhole.Title = "Wholesale price / " + one + " *"; fRetail.Title = "Retail price / " + one + " *"; fLow.Title = "Reorder when " + many + " fall to";
            fStock.Title = "Stock you have now (" + many + ")"; fCost.Title = "Cost of one " + one; loose.Text = "Can also open a " + one + " and sell loose " + M;
        }
        void Save()
        {
            size.Check("Size"); whole.Check("Wholesale price"); retail.Check("Retail price"); low.Check("Reorder level"); stock.Check("Stock"); cost.Check("Cost");
            decimal one = Whole ? 1 : size.Value;
            if (one <= 0) throw new ShopException("Type the size of one " + pack.Text.ToLower() + ".");
            if (whole.Value <= 0 || retail.Value <= 0) throw new ShopException("Prices must be more than 0.");
            if (stock.Value < 0 || low.Value < 0) throw new ShopException("Type amounts without a minus sign.");
            if (stock.Value > 0 && cost.Value <= 0) throw new ShopException("Type the cost too, so the profit is right.");
            if (NewPrice && oldStock.SelectedIndex == 0) { oldStock.Focus(); throw new ShopException("You changed the price. Choose what happens to the stock in the shop now:\n\nKeeps its old price: you will have two prices, and the sale asks which one.\nGets the new price: all stock sells at the new price."); }
            decimal c = cost.Value > 0 ? cost.Value : p.AvgCost * one;
            if (c > 0 && Math.Min(whole.Value, retail.Value) < c && !Theme.Ask(this, "A selling price is less than the cost (" + Theme.Money(c) + ").\n\nSave anyway?", "Below cost")) throw new StayOpen();
            var n = new Product { Id = p.Id, Name = name.Text, Code = code.Text, Pack = pack.Text, Measure = M, CanLoose = !Whole && loose.Checked, BagKg = one, WholesaleKg = whole.Value / one, RetailKg = retail.Value / one,
                SupplierKg = p.SupplierKg, SupplierDiscKg = p.SupplierDiscKg, ReorderKg = low.Value * one };
            try { shop.SaveProduct(n, NewPrice && oldStock.SelectedIndex == 2); }
            catch (AlreadyInShopException e)
            {
                if (p.Id != 0) throw;
                Product old = e.Product;
                if (!Theme.Ask(this, old.Name + " is already in your shop" + (old.StockKg > 0 ? ". You have " + old.Count(old.StockKg) + " at " + Theme.Money(old.WholesaleKg * old.BagKg) : "") + ".\n\nAdd new stock to it? The new stock can have a new price.", "Already in the shop")) throw new StayOpen();
                using (var d = new RestockDialog(shop, old, whole.Value, retail.Value, stock.Value, cost.Value)) if (d.ShowDialog(this) != DialogResult.OK) throw new StayOpen();
                p.Id = old.Id; p.Name = old.Name; Said = old.Name + " restocked";
                return;
            }
            if (stock.Value > 0) shop.Restock(n.Id, stock.Value * one, cost.Value / one, n.WholesaleKg, n.RetailKg, "Opening stock");
            p.Id = n.Id; p.Name = n.Name;
        }
    }

    /// <summary>More stock of a product that is already in the shop, at the same or a new price.</summary>
    public class RestockDialog : Dialog
    {
        public RestockDialog(Shop shop, Product p, decimal newWhole, decimal newRetail, decimal packs = 0, decimal oneCost = 0) : base("Restock " + p.Name, 480, 378, "Add to stock", null)
        {
            NumBox qty = new NumBox(packs), loose = new NumBox(), cost = new NumBox(oneCost > 0 ? oneCost : BillMath.Cents(p.AvgCost * p.BagKg)), whole = new NumBox(newWhole > 0 ? newWhole : BillMath.Cents(p.WholesaleKg * p.BagKg)), retail = new NumBox(newRetail > 0 ? newRetail : BillMath.Cents(p.RetailKg * p.BagKg));
            var why = new Choice("Restock", "Opening stock", "Counted again", "Other"); string many = Packs.Many(p.Pack, p.Measure); bool canLoose = p.CanLoose && p.Pack != "Loose" && p.Measure != "piece";
            var hint = new Txt("", 9.25f, false, Theme.Muted) { AutoSize = false, Size = new Size(420, 40) };
            Body.Controls.AddRange(new Control[] { new Txt("In the shop now: " + p.Count(p.StockKg) + (p.StockKg > 0 ? ", selling at " + Theme.Money(p.WholesaleKg * p.BagKg) : ""), 10.5f, true) { AutoSize = false, Size = new Size(420, 30) },
                new Field("New " + many + (canLoose ? "" : " *"), qty, canLoose ? 98 : 204) });
            if (canLoose) Body.Controls.Add(new Field("Loose " + p.Measure, loose, 94));
            Body.Controls.AddRange(new Control[] { new Field("Cost of one " + p.One + " *", cost, 204), new Field("Wholesale price / " + p.One + " *", whole, 204), new Field("Retail price / " + p.One + " *", retail, 204), new Field("Reason", why, 204), hint });
            Action show = () => { bool other = p.StockKg > 0 && (whole.Value != BillMath.Cents(p.WholesaleKg * p.BagKg) || retail.Value != BillMath.Cents(p.RetailKg * p.BagKg));
                hint.Text = other ? "The old stock keeps its old price. When you sell, the program asks which price to use." : ""; };
            whole.TextChanged += (s, e) => show(); retail.TextChanged += (s, e) => show(); show();
            OnSave = () =>
            {
                qty.Check("Quantity"); loose.Check("Loose"); cost.Check("Cost"); whole.Check("Wholesale price"); retail.Check("Retail price");
                if (qty.Value < 0 || loose.Value < 0) throw new ShopException("Type amounts without a minus sign.");
                if (Math.Min(whole.Value, retail.Value) < cost.Value && !Theme.Ask(this, "A selling price is less than the cost (" + Theme.Money(cost.Value) + ").\n\nSave anyway?", "Below cost")) throw new StayOpen();
                shop.Restock(p.Id, qty.Value * p.BagKg + loose.Value, cost.Value / p.BagKg, whole.Value / p.BagKg, retail.Value / p.BagKg, why.Text);
            };
            ActiveControl = qty;
        }
    }

    public class TakeOutDialog : Dialog
    {
        public TakeOutDialog(Shop shop, Product p, List<PriceGroup> prices) : base("Take out stock", 480, 270, "Take out", null)
        {
            NumBox qty = new NumBox(), loose = new NumBox();
            var why = new Choice("Damaged or wet", "Counted again", "Own use", "Sent back to supplier", "Other");
            var which = new Choice(prices.Select(g => Theme.Money(g.WholesaleKg * p.BagKg) + "  (" + p.Count(g.Kg) + ")").ToArray());
            Body.Controls.AddRange(new Control[] { new Txt(p.Name + ": " + p.Count(p.StockKg) + " in stock", 10.5f, true) { AutoSize = false, Size = new Size(420, 30) },
                new Field("Take out (" + Packs.Many(p.Pack, p.Measure) + ")", qty, 98), new Field(p.Pack == "Loose" || p.Measure == "piece" ? "Part" : "Loose " + p.Measure, loose, 94), new Field("Reason", why, 204) });
            if (prices.Count > 1) Body.Controls.Add(new Field("From the stock priced", which, 420));
            OnSave = () =>
            {
                qty.Check("Quantity"); loose.Check("Loose");
                if (qty.Value < 0 || loose.Value < 0) throw new ShopException("Type amounts without a minus sign.");
                shop.TakeOut(p.Id, prices[which.SelectedIndex], qty.Value * p.BagKg + loose.Value, why.Text);
            };
        }
    }

    /// <summary>Opens at the sale when one product is in the shop at more than one price.</summary>
    public class PriceDialog : Dialog
    {
        public PriceGroup Chosen;
        public PriceDialog(Product p, List<PriceGroup> prices, bool admin, Func<PriceGroup, decimal> free) : base("Choose the price", 620, 150 + 34 * Math.Min(8, prices.Count) + 60, "Use this price", null)
        {
            var g = new Grid { Dock = DockStyle.None, Size = new Size(572, 36 + 34 * Math.Min(8, prices.Count)) };
            if (admin) g.Cols("*Came on:110", ">Wholesale:104", ">Retail:104", ">Left:104", ">Cost:100"); else g.Cols("*Came on:120", ">Wholesale:120", ">Retail:120", ">Left:120");
            foreach (PriceGroup x in prices)
            {
                string left = p.Count(free(x)), w = Theme.Money(x.WholesaleKg * p.BagKg), r = Theme.Money(x.RetailKg * p.BagKg);
                if (admin) g.Add(x, Theme.Day(x.Date), w, r, left, Theme.Money(x.CostKg * p.BagKg)); else g.Add(x, Theme.Day(x.Date), w, r, left);
            }
            Body.Controls.AddRange(new Control[] { new Txt(p.Name + " is in the shop at " + prices.Count + " prices", 11.5f, true) { AutoSize = false, Size = new Size(560, 28) }, new Txt("Price of one " + p.One + ". Choose the stock you are selling.", 9.75f, false, Theme.Muted) { AutoSize = false, Size = new Size(560, 28) }, g });
            OnSave = () => { Chosen = g.Need<PriceGroup>("a price"); };
            g.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0) { Chosen = (PriceGroup)g.Rows[e.RowIndex].Tag; DialogResult = DialogResult.OK; } };
            g.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter && g.Picked<PriceGroup>() != null) { e.Handled = true; Chosen = g.Picked<PriceGroup>(); DialogResult = DialogResult.OK; } };
            ActiveControl = g;
        }
    }

    public class HeldDialog : Dialog
    {
        public HeldBill Chosen;
        public HeldDialog(Shop shop) : base("Held bills", 680, 400, "Open bill", null)
        {
            var g = new Grid { Dock = DockStyle.None, Size = new Size(632, 300), Empty = "No bills on hold." };
            g.Cols("Held at:120", "*Customer:140", "By:100", ">Items:70", ">Total:120");
            Action load = () => { g.Rows.Clear(); foreach (HeldBill h in shop.HeldBills()) { BillMath.Totals(h.Bill); g.Add(h, h.When, h.Label, h.User, h.Bill.Lines.Count, Theme.Money(h.Bill.Total)); } };
            load(); Body.Controls.Add(g);
            OnSave = () => { Chosen = g.Need<HeldBill>("a bill"); };
            g.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0) { Chosen = (HeldBill)g.Rows[e.RowIndex].Tag; DialogResult = DialogResult.OK; } };
            AddButton("Delete", () => { HeldBill h = g.Need<HeldBill>("a bill"); if (Theme.Ask(this, "Delete the held bill for " + h.Label + "?", "Delete held bill")) { shop.DropHeld(h.Id); load(); } });
        }
    }

    public class ReturnDialog : Dialog
    {
        public Bill Saved;
        public ReturnDialog(Shop shop, Bill b) : base("Return goods from bill " + b.No, 560, 440, "Save return", null)
        {
            Body.AutoScroll = true;
            Dictionary<long, decimal> back = shop.Returned(b.Id);
            var boxes = new List<KeyValuePair<BillLine, NumBox>>();
            Body.Controls.Add(new Txt("Type how much came back.", 9.75f, false, Theme.Muted) { AutoSize = false, Size = new Size(490, 28) });
            foreach (BillLine l in b.Lines)
            {
                decimal was; back.TryGetValue(l.Id, out was);
                var n = new NumBox { Enabled = was < l.Kg };
                boxes.Add(new KeyValuePair<BillLine, NumBox>(l, n));
                Body.Controls.Add(new Txt(l.Name + "\nSold " + l.QtyText + (was > 0 ? ", already returned " + Packs.Num(was / (l.ByBag ? l.BagKg : 1)) : ""), 9.75f) { AutoSize = false, Size = new Size(330, 54), TextAlign = ContentAlignment.MiddleLeft });
                Body.Controls.Add(new Field("Came back (" + (l.ByBag ? Packs.Many(l.Pack, l.Measure) : l.Measure) + ")", n, 150));
            }
            var how = b.PartyId == 0 ? new Choice("Give cash back") : new Choice("Take off what the customer owes", "Give cash back");
            Body.Controls.Add(new Field("Money", how, 330));
            OnSave = () =>
            {
                foreach (var x in boxes) x.Value.Check(x.Key.Name);
                var kg = boxes.ToDictionary(x => x.Key.Id, x => x.Value.Value * (x.Key.ByBag ? x.Key.BagKg : 1));
                Saved = shop.ReturnGoods(b.Id, kg, how.Text == "Give cash back");
            };
        }
    }

    public class UserDialog : Dialog
    {
        public UserDialog(Shop shop, User u) : base(u == null ? "Add user" : "Change password: " + u.Name, 480, u == null ? 270 : 210, "Save", null)
        {
            var name = new TextBox { MaxLength = 40 }; var role = new Choice("Cashier", "Admin");
            TextBox a = new TextBox { UseSystemPasswordChar = true, MaxLength = 50 }, b = new TextBox { UseSystemPasswordChar = true, MaxLength = 50 };
            if (u == null) Body.Controls.AddRange(new Control[] { new Field("Name *", name, 204), new Field("Type *", role, 204) });
            Body.Controls.AddRange(new Control[] { new Field("Password *", a, 204), new Field("Password again *", b, 204) });
            OnSave = () =>
            {
                if (a.Text != b.Text) throw new ShopException("The two passwords are not the same.");
                if (u == null) shop.AddUser(name.Text, role.SelectedIndex == 1 ? "A" : "C", a.Text); else shop.SetPassword(u.Id, a.Text);
            };
        }
    }

    /// <summary>Shows every delivery in stock with its own price. The price of one delivery can be changed alone.</summary>
    public class StockPricesDialog : Dialog
    {
        public StockPricesDialog(Shop shop, Product p) : base("Stock prices: " + p.Name, 720, 446, null, null)
        {
            var g = new Grid { Dock = DockStyle.None, Size = new Size(672, 242), Empty = "No stock now." };
            NumBox whole = new NumBox(), retail = new NumBox();
            g.Cols("Came on:104", "*From:120", ">Left:96", ">Cost:90", ">Wholesale:96", ">Retail:90");
            Action show = () => { StockBatch b = g.Picked<StockBatch>(); whole.Value = b == null ? 0 : BillMath.Cents(b.WholesaleKg * p.BagKg); retail.Value = b == null ? 0 : BillMath.Cents(b.RetailKg * p.BagKg); };
            Action load = () =>
            {
                g.Rows.Clear();
                foreach (StockBatch b in shop.Batches(p.Id)) g.Add(b, Theme.Day(b.Date), b.From, p.Count(b.Kg), Theme.Money(b.CostKg * p.BagKg), Theme.Money(b.WholesaleKg * p.BagKg), Theme.Money(b.RetailKg * p.BagKg));
            };
            var set = new Btn("Change this price", Btn.Look.Main, null) { Margin = new Padding(0, 17, 0, 0) };
            set.Click += (s, e) => Theme.Try(this, () =>
            {
                StockBatch b = g.Need<StockBatch>("a delivery");
                Field.CheckRequired(Body); whole.Check("Wholesale price"); retail.Check("Retail price");
                if (Math.Min(whole.Value, retail.Value) < BillMath.Cents(b.CostKg * p.BagKg) && !Theme.Ask(this, "The price is less than the cost (" + Theme.Money(b.CostKg * p.BagKg) + ").\n\nChange it anyway?", "Below cost")) return;
                int row = g.CurrentRow.Index;
                shop.SetBatchPrice(b.Id, whole.Value / p.BagKg, retail.Value / p.BagKg);
                load(); g.CurrentCell = g.Rows[row].Cells[0]; show();
            });
            Body.Controls.AddRange(new Control[] { new Txt("Click a delivery, type its price for one " + p.One + ", then press Change this price.", 9.75f, false, Theme.Muted) { AutoSize = false, Size = new Size(660, 28) }, g,
                new Field("Wholesale / " + p.One + " *", whole, 180) { Margin = new Padding(0, 10, 12, 0) }, new Field("Retail / " + p.One + " *", retail, 180) { Margin = new Padding(0, 10, 12, 0) }, set });
            set.Margin = new Padding(0, 27, 0, 0);
            g.SelectionChanged += (s, e) => show();
            load(); show();
        }
    }

    public class HistoryDialog : Dialog
    {
        public HistoryDialog(Shop shop, Product p) : base("Stock history: " + p.Name, 620, 480, null, null)
        {
            var g = new Grid { Dock = DockStyle.None, Size = new Size(580, 385), Empty = "Nothing has moved yet." };
            g.Cols("Date:110", "*What happened:200", ">Quantity:130");
            foreach (Row r in shop.StockMoves(p.Id)) g.Add(null, Theme.Day(r.Date("date")), r.S("reason"), p.Count(r.D("kg")));
            Body.Controls.Add(g);
        }
    }

    public class PartyDialog : Dialog
    {
        public PartyDialog(Shop shop, Party p) : this(shop, p, T(p.Name), T(p.Phone), T(p.Address), T(p.VatNo), new NumBox(p.CreditDays), new NumBox(p.CreditLimit), new NumBox(p.Opening)) { }
        static TextBox T(string s) { return new TextBox { Text = s, MaxLength = 200 }; }
        PartyDialog(Shop shop, Party p, TextBox name, TextBox phone, TextBox addr, TextBox vat, NumBox days, NumBox limit, NumBox open)
            : base((p.Id == 0 ? "Add " : "Edit ") + (p.Kind == "C" ? "customer" : "supplier"), 480, 392, p.Kind == "C" ? "Save customer" : "Save supplier", () =>
            {
                days.Check("Credit days"); limit.Check("Credit limit"); open.Check("Old balance");
                var n = new Party { Id = p.Id, Kind = p.Kind, Name = name.Text, Phone = phone.Text.Trim(), Address = addr.Text.Trim(), VatNo = vat.Text.Trim(), CreditDays = (int)days.Value, CreditLimit = limit.Value, Opening = open.Value };
                shop.SaveParty(n); p.Id = n.Id; p.Name = n.Name;
            })
        {
            Body.Controls.AddRange(new Control[] { new Field("Name *", name, 420), new Field("Address", addr, 420), new Field("Phone", phone, 204), new Field("VAT number", vat, 204), new Field("Credit days", days, 204),
                new Field("Credit limit (empty = no limit)", limit, 204), new Field(p.Kind == "C" ? "Old balance they owe you" : "Old balance you owe", open, 204) });
            limit.Enabled = days.Enabled = open.Enabled = shop.IsAdmin;
        }
    }

    public class PaymentDialog : Dialog
    {
        public PaymentDialog(Shop shop, Party p) : this(shop, p, new DateBox(), new Choice("Cash", "Card", "Bank transfer", "Cheque"), new NumBox(), new TextBox { MaxLength = 30 }, new TextBox { MaxLength = 60 }, new DateBox(), new TextBox { MaxLength = 200 }) { }
        PaymentDialog(Shop shop, Party p, DateBox date, Choice how, NumBox amount, TextBox no, TextBox bank, DateBox cdate, TextBox note)
            : base(p.Kind == "C" ? "Receive payment" : "Pay supplier", 480, 376, "Save payment", () =>
            {
                amount.Check("Amount");
                shop.AddPayment(new Payment { PartyId = p.Id, Date = date.Date, Method = how.Text, Amount = amount.Value, ChequeNo = no.Text, Bank = bank.Text, ChequeDate = cdate.Date, Note = note.Text.Trim() });
            })
        {
            var cheque = new Control[] { new Field("Cheque number *", no, 204), new Field("Bank", bank, 204), new Field("Cheque date", cdate, 204) };
            Body.Controls.AddRange(new Control[] { new Txt(p.Name, 11f, true) { AutoSize = false, Size = new Size(420, 24) },
                new Txt((p.Kind == "C" ? "Owes you " : "You owe ") + Theme.Money(p.Balance), 9.75f, false, Theme.Muted) { AutoSize = false, Size = new Size(420, 30) },
                new Field("Amount *", amount, 204), new Field("Paid by", how, 204), new Field("Date", date, 204), new Field("Note", note, 204) });
            Body.Controls.AddRange(cheque);
            Action show = () => { foreach (Control c in cheque) c.Visible = how.SelectedIndex == 3; };
            how.SelectedIndexChanged += (s, e) => show(); show();
        }
    }

    public class StatementDialog : Dialog
    {
        public StatementDialog(Shop shop, Party p) : base("Statement: " + p.Name, 780, 560, null, null)
        {
            var g = new Grid { Dock = DockStyle.None, Size = new Size(740, 465), Empty = "No bills or payments yet." };
            g.Cols("Date:110", "*Details:200", ">Bills:124", ">Payments:124", ">Balance:130");
            foreach (LedgerLine l in shop.Ledger(p.Id)) g.Add(null, Theme.Day(l.Date), l.Text, l.Debit == 0 ? "" : Theme.Money(l.Debit), l.Credit == 0 ? "" : Theme.Money(l.Credit), Theme.Money(l.Balance));
            Body.Controls.Add(g);
            AddButton("Print", () => { using (var d = new TableDoc(shop, "Statement: " + p.Name, "Balance on " + Theme.Day(DateTime.Today) + ": " + Theme.Money(shop.GetParty(p.Id).Balance), g)) d.Preview(this); });
        }
    }
}
