using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using FertilizerShop.Core;
using FertilizerShop.Printing;
using FertilizerShop.UI;

namespace FertilizerShop.Pages
{
    public class ReportPage : PageBase
    {
        readonly Choice kind = new Choice("Profit by product", "Sales by day", "Money received", "Sales by user", "Goods received", "Stock value", "Price list", "Customers who owe", "Suppliers to pay");
        readonly DateBox from = new DateBox { Value = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1) }, to = new DateBox();
        readonly Field fFrom, fTo;
        readonly Grid grid = new Grid { Empty = "Nothing to show for these dates." };
        public ReportPage(MainForm m) : base(m, "Reports")
        {
            var sheet = new Sheet { Dock = DockStyle.Fill, Padding = new System.Windows.Forms.Padding(16, 14, 16, 12) };
            fFrom = new Field("From", from, 146); fTo = new Field("To", to, 146);
            var bar = Lay.Flow(new Field("Report", kind, 200), fFrom, fTo, Act("Print", Btn.Look.Main, PrintIt), Act("Save for Excel", Btn.Look.Plain, Export));
            foreach (Control c in bar.Controls) if (c is Btn) c.Margin = new Padding(0, 17, 8, 0);
            Theme.Dock(sheet, bar, grid); Theme.Dock(Content, sheet);
            kind.SelectedIndexChanged += (s, e) => Reload(); from.ValueChanged += (s, e) => Reload(); to.ValueChanged += (s, e) => Reload();
        }

        void Total(params object[] cells) { if (grid.Rows.Count > 0) grid.Add("total", cells).DefaultCellStyle.Font = Theme.Font(9.75f, true); }

        public override void Reload()
        {
            fFrom.Visible = fTo.Visible = kind.SelectedIndex < 5;
            DateTime a = from.Date, b = to.Date;
            grid.Rows.Clear();
            switch (kind.SelectedIndex)
            {
                case 0:
                    grid.Cols("*Product:150", ">Sold:120", ">Sales:130", ">Cost:130", ">Profit:130", ">Profit %:80");
                    var it = Shop.ItemSales(a, b);
                    foreach (var x in it) grid.Add(x, x.Name, Packs.Count(x.Pack, x.Measure, x.Kg / x.BagKg), Theme.Money(x.Net), Theme.Money(x.Cost), Theme.Money(x.Profit), Pc(x.Profit, x.Net));
                    Total("Total", "", Theme.Money(it.Sum(x => x.Net)), Theme.Money(it.Sum(x => x.Cost)), Theme.Money(it.Sum(x => x.Profit)), Pc(it.Sum(x => x.Profit), it.Sum(x => x.Net)));
                    break;
                case 1:
                    grid.Cols("*Date:120", ">Bills:80", ">Discount given:150", ">Total sales:150");
                    var d = Shop.DailySales(a, b);
                    foreach (Row r in d) grid.Add(r, Theme.Day(r.Date("date")), r.L("bills"), Theme.Money(r.D("disc")), Theme.Money(r.D("total")));
                    Total("Total", d.Sum(r => r.L("bills")), Theme.Money(d.Sum(r => r.D("disc"))), Theme.Money(d.Sum(r => r.D("total"))));
                    break;
                case 2:
                    grid.Cols("Date:110", "*User:120", ">Cash:120", ">Card:120", ">Bank transfer:120", ">Cheque:120", ">Total:130");
                    var mu = Shop.MoneyByUser(a, b);
                    foreach (Row r in mu) grid.Add(r, Theme.Day(r.Date("date")), r.S("user"), Theme.Money(r.D("cash")), Theme.Money(r.D("card")), Theme.Money(r.D("bank")), Theme.Money(r.D("cheque")), Theme.Money(r.D("t")));
                    Total("Total", "", Theme.Money(mu.Sum(r => r.D("cash"))), Theme.Money(mu.Sum(r => r.D("card"))), Theme.Money(mu.Sum(r => r.D("bank"))), Theme.Money(mu.Sum(r => r.D("cheque"))), Theme.Money(mu.Sum(r => r.D("t"))));
                    break;
                case 3:
                    grid.Cols("*User:150", ">Bills:80", ">Discount given:150", ">Total sales:150");
                    var su = Shop.SalesByUser(a, b);
                    foreach (Row r in su) grid.Add(r, r.S("user") == "" ? "Before logins" : r.S("user"), r.L("bills"), Theme.Money(r.D("disc")), Theme.Money(r.D("total")));
                    Total("Total", su.Sum(r => r.L("bills")), Theme.Money(su.Sum(r => r.D("disc"))), Theme.Money(su.Sum(r => r.D("total"))));
                    break;
                case 4:
                    grid.Cols("Date:104", "GRN no:96", "Supplier bill:110", "*Supplier:140", ">Before VAT:120", ">VAT:110", ">Total:130");
                    var p = Shop.Bills("P", a, b).Where(x => !x.Void).ToList();
                    foreach (Bill x in p) grid.Add(x, Theme.Day(x.Date), x.GrnNo, x.No, x.PartyName, Theme.Money(x.SubTotal), Theme.Money(x.Vat), Theme.Money(x.Total));
                    Total("Total", "", "", "", Theme.Money(p.Sum(x => x.SubTotal)), Theme.Money(p.Sum(x => x.Vat)), Theme.Money(p.Sum(x => x.Total)));
                    break;
                case 5:
                    grid.Cols("*Product:150", ">In stock:130", ">Cost of one:120", ">Value:140");
                    var s = Shop.Products().Where(x => x.StockKg > 0).ToList();
                    foreach (Product x in s) grid.Add(x, x.Name, x.Count(x.StockKg), Theme.Money(x.AvgCost * x.BagKg), Theme.Money(x.AvgCost * x.StockKg));
                    Total("Total", "", "", Theme.Money(s.Sum(x => x.AvgCost * x.StockKg)));
                    break;
                case 6:
                    grid.Cols("*Product:150", "Sold in:140", ">Wholesale:140", ">Retail:130", ">Retail loose:130");
                    foreach (Product x in Shop.Products()) grid.Add(x, x.Name, x.Pack + (x.Pack == "Loose" || x.Measure == "piece" ? "" : ", " + Packs.Amount(x.Measure, x.BagKg)), Theme.Money(x.WholesaleKg * x.BagKg), Theme.Money(x.RetailKg * x.BagKg), x.CanLoose || x.Pack == "Loose" ? Theme.Money(x.RetailKg) + " / " + x.Measure : "");
                    break;
                default:
                    grid.Cols("*Name:160", "Phone:150", ">Balance:150");
                    var q = Shop.Parties(kind.SelectedIndex == 7 ? "C" : "S", true).Where(x => x.Balance > 0).OrderByDescending(x => x.Balance).ToList();
                    foreach (Party x in q) grid.Add(x, x.Name, x.Phone, Theme.Money(x.Balance));
                    Total("Total", "", Theme.Money(q.Sum(x => x.Balance)));
                    break;
            }
            grid.ClearSelection();
        }
        static string Pc(decimal part, decimal whole) { return whole == 0 ? "" : (part / whole * 100).ToString("0.0"); }
        string Dates { get { return kind.SelectedIndex < 5 ? Theme.Day(from.Date) + " to " + Theme.Day(to.Date) : Theme.Day(DateTime.Today); } }
        void PrintIt() { using (var d = new TableDoc(Shop, kind.Text, Dates, grid)) d.Preview(this); }
        void Export()
        {
            using (var d = new SaveFileDialog { Filter = "Excel can open this (*.csv)|*.csv", FileName = kind.Text + " " + DateTime.Today.ToString("yyyy-MM-dd") + ".csv" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                File.WriteAllText(d.FileName, Csv(), new UTF8Encoding(true));
                Main.Say("Saved " + Path.GetFileName(d.FileName));
            }
        }
        internal string Csv()
        {
            var sb = new StringBuilder();
            sb.AppendLine(string.Join(",", grid.Columns.Cast<DataGridViewColumn>().Select(c => Q(c.HeaderText))));
            foreach (DataGridViewRow r in grid.Rows) sb.AppendLine(string.Join(",", r.Cells.Cast<DataGridViewCell>().Select(c => Q(Convert.ToString(c.Value)))));
            return sb.ToString();
        }
        static string Q(string s)
        {
            decimal n;
            if (decimal.TryParse(s, out n)) return "\"" + s.Replace(",", "") + "\"";
            if (s.Length > 0 && "=+-@".IndexOf(s[0]) >= 0) s = "'" + s;   // stop Excel treating a name as a formula
            return "\"" + s.Replace("\"", "\"\"") + "\"";
        }
    }
}
