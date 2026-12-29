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
    /// <summary>Saved bills: our sales (S) or goods received (P).</summary>
    public class BillsPage : PageBase
    {
        readonly string kind;
        readonly DateBox from = new DateBox { Value = DateTime.Today.AddDays(-90) }, to = new DateBox();
        readonly TextBox find = new TextBox();
        readonly Grid grid = new Grid();
        readonly Label sum = new Txt("", 10f, true) { AutoSize = false, Dock = DockStyle.Bottom, Height = 30, TextAlign = ContentAlignment.BottomRight };

        public BillsPage(MainForm m, string kind) : base(m, kind == "S" ? "Sales bills" : "Goods received (GRN)",
            new Btn(kind == "S" ? "New sale" : "Enter goods received", Btn.Look.Main, (s, e) => { if (kind == "S") m.Go("New sale"); else m.Open(new GrnPage(m)); }))
        {
            this.kind = kind;
            if (kind == "P") from.Date = DateTime.Today.AddYears(-1);   // supplier bills are few and are paid late
            grid.Empty = kind == "S" ? "No sales bills in these dates." : "No goods received in these dates.\nUse Enter goods received.";
            var sheet = new Sheet { Dock = DockStyle.Fill, Padding = new Padding(16, 14, 16, 12) };
            var bar = Lay.Flow(new Field("From", from, 134), new Field("To", to, 134), new Field("Find name or bill no", find, 150), Act("View and print", Btn.Look.Plain, View));
            if (Shop.IsAdmin)
            {
                bar.Controls.Add(kind == "S" ? Act("Return goods", Btn.Look.Plain, ReturnGoods) : Act("Correct GRN", Btn.Look.Plain, Correct));
                bar.Controls.Add(Act(kind == "S" ? "Cancel bill" : "Cancel GRN", Btn.Look.Danger, CancelBill));
            }
            foreach (Control c in bar.Controls) if (c is Btn) c.Margin = new Padding(0, 17, 8, 0);
            if (kind == "S") grid.Cols("Bill no:78", "Date:100", "*Customer:120", "Made by:90", ">Discount:92", ">Total:112", ">Still to pay:108", "Status:108");
            else grid.Cols("GRN no:90", "Date:100", "*Supplier:120", "Supplier bill:104", ">Weight kg:84", ">Total:112", ">Still to pay:108", "Status:108");
            grid.OnOpen(() => Theme.Try(this, View));
            Theme.Dock(sheet, bar, sum, grid); Theme.Dock(Content, sheet);
            from.ValueChanged += (s, e) => Reload(); to.ValueChanged += (s, e) => Reload(); find.TextChanged += (s, e) => Reload();
        }

        public override void Reload()
        {
            var open = Shop.OpenBills(kind).ToDictionary(b => b.Id);
            string f = find.Text.Trim();
            decimal total = 0;
            grid.Rows.Clear();
            foreach (Bill b in Shop.Bills(kind, from.Date, to.Date).Where(x => f == "" || (x.No + " " + x.GrnNo + " " + x.PartyName).IndexOf(f, StringComparison.OrdinalIgnoreCase) >= 0))
            {
                OpenBill o; open.TryGetValue(b.Id, out o);
                string st = b.Void ? "Cancelled" : b.Mode == "X" ? "Return" : o == null ? "Paid" : o.Due < DateTime.Today ? "Late " + (DateTime.Today - o.Due).Days + " days" : "Due " + o.Due.ToString("dd MMM");
                DataGridViewRow r = kind == "S" ? grid.Add(b, b.No, Theme.Day(b.Date), b.PartyName, b.User, b.Discount == 0 ? "" : Theme.Money(b.Discount), Theme.Money(b.Total), o == null ? "" : Theme.Money(o.Remaining), st)
                    : grid.Add(b, b.GrnNo, Theme.Day(b.Date), b.PartyName, b.No, Theme.Kg(b.ListKg), Theme.Money(b.Total), o == null ? "" : Theme.Money(o.Remaining), st);
                Color c = b.Void ? Theme.Muted : b.Mode == "X" ? Theme.Ink : o == null ? Theme.Good : o.Due < DateTime.Today ? Theme.Bad : Theme.Ink;
                r.Cells[7].Style.ForeColor = r.Cells[7].Style.SelectionForeColor = c;
                if (b.Void) r.DefaultCellStyle.ForeColor = r.DefaultCellStyle.SelectionForeColor = Theme.Muted; else total += b.Total;
            }
            sum.Text = "Total of these bills: " + Theme.Money(total);
        }

        public override Control Start { get { return find; } }
        void View() { using (var d = new BillDoc(Shop, Shop.GetBill(grid.Need<Bill>("a bill").Id))) d.Preview(this); }
        void Correct()
        {
            Bill b = Shop.GetBill(grid.Need<Bill>("a GRN").Id);
            if (b.Void) throw new ShopException("This GRN is cancelled.");
            if (!Shop.CanCorrect(b.Id)) throw new ShopException("This GRN was entered before the update, so it cannot be corrected. Cancel it and enter it again.");
            Main.Open(new GrnPage(Main, b));
        }
        void ReturnGoods()
        {
            Bill b = Shop.GetBill(grid.Need<Bill>("a bill").Id);
            if (b.Void || b.Mode == "X") throw new ShopException("Choose a sale that is not cancelled and is not a return.");
            using (var d = new ReturnDialog(Shop, b)) if (d.ShowDialog(this) == DialogResult.OK) { Reload(); Main.Say("Return saved as bill " + d.Saved.No + ", " + Theme.Money(-d.Saved.Total) + ". The goods are back in stock."); }
        }
        void CancelBill()
        {
            Bill b = grid.Need<Bill>("a bill");
            string what = kind == "S" ? "The stock is put back as it was, and any payment taken with this bill is removed. Return that money to the customer." : "The goods are taken out of stock.";
            if (!Theme.Ask(this, "Cancel " + b.ShownNo + " for " + Theme.Money(b.Total) + "?\n\n" + what + "\nThis cannot be undone.", "Cancel")) return;
            Shop.VoidBill(b.Id); Reload(); Main.Say(b.ShownNo + " cancelled");
        }
    }

    public class StockPage : PageBase
    {
        readonly TextBox find = new TextBox();
        readonly Grid grid = new Grid { Empty = "No products found." };
        readonly CheckBox removed = new CheckBox { Text = "Show removed", AutoSize = true, Margin = new Padding(6, 24, 0, 0) };
        readonly Label sum = new Txt("", 10f, true) { AutoSize = false, Dock = DockStyle.Bottom, Height = 30, TextAlign = ContentAlignment.BottomRight };
        public StockPage(MainForm m) : base(m, "Stock")
        {
            var sheet = new Sheet { Dock = DockStyle.Fill, Padding = new Padding(16, 14, 16, 12) };
            var bar = Lay.Flow(new Field("Find product or code", find, 150));
            if (Shop.IsAdmin)
            {
                bar.Controls.AddRange(new Control[] { Act("Add product", Btn.Look.Main, () => Edit(new Product())), Act("Restock", Btn.Look.Main, Restock), Act("Edit", Btn.Look.Plain, () => Edit(One())),
                    Act("Prices", Btn.Look.Plain, Prices), Act("Take out", Btn.Look.Plain, TakeOut), Act("History", Btn.Look.Plain, History), Act("Remove", Btn.Look.Danger, Remove), removed });
                grid.Cols("*Product:140", ">In stock:92", ">Weight / size:88", ">Cost:82", ">Wholesale:90", ">Retail:90", ">Stock value:102", "Status:104");
                grid.OnOpen(() => Theme.Try(this, () => Edit(One())));
            }
            else grid.Cols("*Product:160", ">In stock:120", ">Weight / size:110", ">Wholesale:120", ">Retail:120", "Status:110");
            foreach (Control c in bar.Controls) if (c is Btn) c.Margin = new Padding(0, 17, 6, 0);
            Theme.Dock(sheet, bar, sum, grid); Theme.Dock(Content, sheet);
            find.TextChanged += (s, e) => Reload(); removed.CheckedChanged += (s, e) => Reload();
        }
        public override Control Start { get { return find; } }
        Product One() { return grid.Need<Product>("a product"); }
        public override void Reload()
        {
            string f = find.Text.Trim();
            bool admin = Shop.IsAdmin;
            List<Product> list = Shop.Products(removed.Checked).Where(p => (p.Name + " " + p.Code).IndexOf(f, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            grid.Rows.Clear();
            foreach (Product p in list)
            {
                int n = p.StockKg > 0 ? Shop.Prices(p.Id).Count : 0;
                string st = !p.Active ? "Removed" : p.StockKg == 0 ? "None" : p.IsLow ? "Reorder" : n > 1 ? n + " prices" : "";
                string size = p.Measure == "piece" || p.Pack == "Loose" ? "" : Packs.Amount(p.Measure, p.StockKg), w = Theme.Money(p.WholesaleKg * p.BagKg), rt = Theme.Money(p.RetailKg * p.BagKg);
                DataGridViewRow r = admin ? grid.Add(p, p.Name, p.Count(p.StockKg), size, p.AvgCost == 0 ? "" : Theme.Money(p.AvgCost * p.BagKg), w, rt, Theme.Money(p.StockKg * p.AvgCost), st) : grid.Add(p, p.Name, p.Count(p.StockKg), size, w, rt, st);
                DataGridViewCellStyle c = r.Cells[r.Cells.Count - 1].Style; c.ForeColor = c.SelectionForeColor = n > 1 && !p.IsLow ? Theme.Good : Theme.Bad;
                if (admin && p.AvgCost > 0 && p.WholesaleKg < p.AvgCost) r.Cells[4].Style.ForeColor = r.Cells[4].Style.SelectionForeColor = Theme.Bad;   // selling below cost
            }
            sum.Text = admin ? "Stock is worth " + Theme.Money(list.Sum(p => p.StockKg * p.AvgCost)) + " at cost" : "";
        }
        void Edit(Product p) { bool fresh = p.Id == 0; using (var d = new ProductDialog(Shop, p, true)) if (d.ShowDialog(this) == DialogResult.OK) { Reload(); Main.Say(d.Said ?? p.Name + (fresh ? " added" : " saved")); } }
        void Restock() { Product p = One(); using (var d = new RestockDialog(Shop, p, 0, 0)) if (d.ShowDialog(this) == DialogResult.OK) { Reload(); Main.Say(p.Name + " restocked"); } }
        void Prices() { using (var d = new StockPricesDialog(Shop, One())) d.ShowDialog(this); Reload(); }
        void TakeOut()
        {
            Product p = One();
            if (p.StockKg == 0) throw new ShopException(p.Name + " has no stock to take out.");
            using (var d = new TakeOutDialog(Shop, p, Shop.Prices(p.Id))) if (d.ShowDialog(this) == DialogResult.OK) { Reload(); Main.Say("Stock taken out"); }
        }
        void Remove()
        {
            Product p = One();
            if (!Theme.Ask(this, "Remove " + p.Name + " from the shop?\n\nOld bills keep its name. Adding the same name again brings it back.", "Remove product")) return;
            Shop.RemoveProduct(p); Reload(); Main.Say(p.Name + " removed");
        }
        void History() { using (var d = new HistoryDialog(Shop, One())) d.ShowDialog(this); }
    }

    public class PartyPage : PageBase
    {
        readonly string kind;
        readonly TextBox find = new TextBox();
        readonly Grid grid = new Grid();
        readonly Label sum = new Txt("", 10f, true) { AutoSize = false, Dock = DockStyle.Bottom, Height = 30, TextAlign = ContentAlignment.BottomRight };
        public PartyPage(MainForm m, string kind) : base(m, kind == "C" ? "Customers" : "Suppliers")
        {
            this.kind = kind;
            string one = kind == "C" ? "customer" : "supplier";
            grid.Empty = "No " + one + "s yet. Use Add " + one + ".";
            var sheet = new Sheet { Dock = DockStyle.Fill, Padding = new Padding(16, 14, 16, 12) };
            var bar = Lay.Flow(new Field("Find name or phone", find, 170), Act(kind == "C" ? "Receive payment" : "Pay supplier", Btn.Look.Main, Pay), Act("Statement", Btn.Look.Plain, Statement),
                Act("Add " + one, Btn.Look.Plain, () => Edit(new Party { Kind = kind })), Act("Edit", Btn.Look.Plain, () => Edit(grid.Need<Party>("a name"))));
            if (Shop.IsAdmin) bar.Controls.Add(Act("Remove", Btn.Look.Danger, Remove));
            foreach (Control c in bar.Controls) if (c is Btn) c.Margin = new Padding(0, 17, 8, 0);
            grid.Cols("*Name:160", "Phone:130", ">Credit days:92", ">Credit limit:116", ">Late amount:116", kind == "C" ? ">Owes you:124" : ">You owe:124");
            grid.OnOpen(() => Theme.Try(this, Statement));
            Theme.Dock(sheet, bar, sum, grid); Theme.Dock(Content, sheet);
            find.TextChanged += (s, e) => Reload();
        }
        public override void Reload()
        {
            string f = find.Text.Trim();
            var late = Shop.OpenBills(kind == "C" ? "S" : "P").Where(b => b.Due < DateTime.Today).GroupBy(b => b.PartyId).ToDictionary(g => g.Key, g => g.Sum(b => b.Remaining));
            decimal t = 0;
            grid.Rows.Clear();
            foreach (Party p in Shop.Parties(kind, true).Where(x => (x.Active || x.Balance != 0) && (x.Name + " " + x.Phone).IndexOf(f, StringComparison.OrdinalIgnoreCase) >= 0))
            {
                decimal l; late.TryGetValue(p.Id, out l); t += p.Balance;
                DataGridViewRow r = grid.Add(p, p.Name, p.Phone, p.CreditDays, p.CreditLimit == 0 ? "" : Theme.Money(p.CreditLimit), l == 0 ? "" : Theme.Money(l), Theme.Money(p.Balance));
                r.Cells[4].Style.ForeColor = r.Cells[4].Style.SelectionForeColor = Theme.Bad;
            }
            sum.Text = "Total: " + Theme.Money(t);
        }
        public override Control Start { get { return find; } }
        void Edit(Party p) { using (var d = new PartyDialog(Shop, p)) if (d.ShowDialog(this) == DialogResult.OK) { Reload(); Main.Say(p.Name + " saved"); } }
        void Pay() { Party p = grid.Need<Party>("a name"); using (var d = new PaymentDialog(Shop, p)) if (d.ShowDialog(this) == DialogResult.OK) { Reload(); Main.Say("Payment saved for " + p.Name); } }
        void Statement() { using (var d = new StatementDialog(Shop, grid.Need<Party>("a name"))) d.ShowDialog(this); }
        void Remove()
        {
            Party p = grid.Need<Party>("a name");
            if (!Theme.Ask(this, "Remove " + p.Name + " from the list?\n\nOld bills keep the name. Adding the same name again brings it back.", "Remove")) return;
            Shop.RemoveParty(p); Reload(); Main.Say(p.Name + " removed");
        }
    }

    public class ChequePage : PageBase
    {
        readonly Choice show = new Choice("Waiting", "All cheques");
        readonly Grid grid = new Grid { Empty = "No cheques waiting." };
        public ChequePage(MainForm m) : base(m, "Cheques")
        {
            var sheet = new Sheet { Dock = DockStyle.Fill, Padding = new Padding(16, 14, 16, 12) };
            var bar = Lay.Flow(new Field("Show", show, 150), Act("Cheque passed", Btn.Look.Main, () => Mark("CLEARED")), Act("Cheque returned", Btn.Look.Danger, () => Mark("RETURNED")), Act("Set back to waiting", Btn.Look.Plain, () => Mark("PENDING")));
            foreach (Control c in bar.Controls) if (c is Btn) c.Margin = new Padding(0, 17, 8, 0);
            grid.Cols("Cheque date:108", "Type:110", "Cheque no:110", "Bank:140", "*Name:140", ">Amount:124", "Status:100");
            Theme.Dock(sheet, bar, grid); Theme.Dock(Content, sheet);
            show.SelectedIndexChanged += (s, e) => Reload();
        }
        public override void Reload()
        {
            grid.Rows.Clear();
            foreach (Payment c in Shop.Cheques(show.SelectedIndex == 0))
            {
                DataGridViewRow r = grid.Add(c, Theme.Day(c.ChequeDate), c.Dir == "IN" ? "Received" : "Given", c.ChequeNo, c.Bank, c.PartyName, Theme.Money(c.Amount), c.Status == "PENDING" ? "Waiting" : c.Status == "CLEARED" ? "Passed" : "Returned");
                Color k = c.Status == "RETURNED" || (c.Status == "PENDING" && c.ChequeDate <= DateTime.Today) ? Theme.Bad : c.Status == "CLEARED" ? Theme.Good : Theme.Ink;
                r.Cells[c.Status == "PENDING" ? 0 : 6].Style.ForeColor = r.Cells[c.Status == "PENDING" ? 0 : 6].Style.SelectionForeColor = k;
            }
        }
        void Mark(string st)
        {
            Payment c = grid.Need<Payment>("a cheque");
            if (st == "RETURNED" && !Theme.Ask(this, "Mark cheque " + c.ChequeNo + " for " + Theme.Money(c.Amount) + " as returned?\n\nThe amount goes back onto the account of " + c.PartyName + ".", "Cheque returned")) return;
            Shop.SetChequeStatus(c.Id, st); Reload();
            Main.Say("Cheque " + c.ChequeNo + (st == "CLEARED" ? " passed" : st == "RETURNED" ? " returned. The balance is updated." : " is waiting"));
        }
    }

    public class UsersPage : PageBase
    {
        readonly Grid grid = new Grid();
        public UsersPage(MainForm m) : base(m, "Users")
        {
            var sheet = new Sheet { Dock = DockStyle.Fill, Padding = new Padding(16, 14, 16, 12) };
            var bar = Lay.Flow(Act("Add user", Btn.Look.Main, Add), Act("Change password", Btn.Look.Plain, Password), Act("Remove", Btn.Look.Danger, Remove));
            bar.Padding = new Padding(0, 0, 0, 12);
            grid.Cols("Name:220", "Type:120", "*Can do:300");
            Theme.Dock(sheet, bar, grid); Theme.Dock(Content, sheet);
        }
        public override void Reload()
        {
            grid.Rows.Clear();
            foreach (User u in Shop.Users()) grid.Add(u, u.Name, u.IsAdmin ? "Admin" : "Cashier", u.IsAdmin ? "Everything" : "Sell, hold bills, print, see stock, receive customer payments");
        }
        void Add() { using (var d = new UserDialog(Shop, null)) if (d.ShowDialog(this) == DialogResult.OK) { Reload(); Main.Say("User added"); } }
        void Password() { User u = grid.Need<User>("a user"); using (var d = new UserDialog(Shop, u)) if (d.ShowDialog(this) == DialogResult.OK) Main.Say("Password changed for " + u.Name); }
        void Remove()
        {
            User u = grid.Need<User>("a user");
            if (!Theme.Ask(this, "Remove the login of " + u.Name + "?\n\nOld bills keep the name.", "Remove user")) return;
            Shop.RemoveUser(u); Reload(); Main.Say(u.Name + " removed");
        }
    }
}
