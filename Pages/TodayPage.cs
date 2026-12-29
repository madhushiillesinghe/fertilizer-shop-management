using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using FertilizerShop.Core;
using FertilizerShop.UI;

namespace FertilizerShop.Pages
{
    /// <summary>A row of big figures used by the admin and cashier first screens.</summary>
    public class Figures : TableLayoutPanel
    {
        readonly Label[] values;
        public Figures(params string[] names)
        {
            Dock = DockStyle.Top; Height = 66; ColumnCount = names.Length; BackColor = Theme.Page; values = new Label[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / names.Length));
                var cell = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0) };
                values[i] = new Txt("0.00", 15f, true) { AutoSize = false, Dock = DockStyle.Top, Height = 32 };
                Theme.Dock(cell, new Txt(names[i], 9.5f, false, Theme.Muted) { AutoSize = false, Dock = DockStyle.Top, Height = 21 }, values[i]);
                Controls.Add(cell, i, 0);
            }
        }
        public void Set(int i, decimal v, Color? c = null) { values[i].Text = Theme.Money(v); values[i].ForeColor = c ?? Theme.Ink; }
        internal static Sheet Box(string title, Control g, Padding margin)
        {
            var s = new Sheet { Dock = DockStyle.Fill, Margin = margin, Padding = new Padding(12, 10, 12, 6) };
            Theme.Dock(s, new Txt(title, 11f, true) { AutoSize = false, Dock = DockStyle.Top, Height = 28 }, g);
            return s;
        }
        internal static TableLayoutPanel Cols(params object[] a)
        {
            var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = a.Length / 2, RowCount = 1 };
            for (int i = 0; i < a.Length; i += 2)
            {
                var c = (Control)a[i + 1];
                t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, (int)a[i]));
                c.Dock = DockStyle.Fill; c.Margin = new Padding(i == 0 ? 0 : 6, 0, i == a.Length - 2 ? 0 : 6, 0);
                t.Controls.Add(c, i / 2, 0);
            }
            return t;
        }
    }

    /// <summary>First screen for the admin.</summary>
    public class TodayPage : PageBase
    {
        readonly Figures fig = new Figures("Sold today", "Profit today", "Sold this month", "Customers owe you", "You owe suppliers");
        readonly BarChart days = new BarChart("Sales in the last 14 days", false), best = new BarChart("Best products this month", true) { Empty = "No sales this month." }, money = new BarChart("Money received this month", true) { Empty = "No money received this month." };
        readonly StoreRoom store = new StoreRoom();
        readonly Grid due = new Grid { Empty = "Nothing to pay or collect." };
        readonly Label chq = new Txt("", 9.75f) { AutoSize = false, Dock = DockStyle.Top, Height = 28, TextAlign = ContentAlignment.MiddleLeft, BackColor = Color.FromArgb(255, 243, 211), Padding = new Padding(12, 0, 0, 0), Cursor = Cursors.Hand };

        public TodayPage(MainForm m) : base(m, DateTime.Today.ToString("dddd, d MMMM yyyy"),
            new Btn("Enter goods received", Btn.Look.Plain, (s, e) => m.Open(new GrnPage(m))), new Btn("New sale", Btn.Look.Main, (s, e) => m.Go("New sale")))
        {
            chq.Click += (s, e) => m.Go("Cheques");
            store.Open += p => m.Go("Stock");
            due.Cols("*Name:64", "Due:88", ">Amount:134"); due.Quiet();
            due.OnOpen(() => { var b = due.CurrentRow.Tag as OpenBill; if (b != null) m.Go(b.No.StartsWith("GRN") ? "Suppliers" : "Customers"); });
            var rows = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1 };
            rows.RowStyles.Add(new RowStyle(SizeType.Percent, 50)); rows.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
            TableLayoutPanel a = Figures.Cols(46, days, 27, best, 27, money), b2 = Figures.Cols(58, store, 42, Figures.Box("Pay and collect, earliest first", due, new Padding(0)));
            a.Margin = new Padding(0, 8, 0, 6); b2.Margin = new Padding(0, 6, 0, 0);
            rows.Controls.Add(a, 0, 0); rows.Controls.Add(b2, 0, 1);
            Theme.Dock(Content, fig, chq, rows);
        }

        public override void Reload()
        {
            DateTime t = DateTime.Today, month = new DateTime(t.Year, t.Month, 1);
            fig.Set(0, Shop.SalesTotal(t, t));
            decimal profit = Shop.ItemSales(t, t).Sum(x => x.Profit);
            fig.Set(1, profit, profit < 0 ? Theme.Bad : Theme.Good);
            fig.Set(2, Shop.SalesTotal(month, t));
            fig.Set(3, Shop.Parties("C", true).Where(p => p.Balance > 0).Sum(p => p.Balance));
            fig.Set(4, Shop.Parties("S", true).Where(p => p.Balance > 0).Sum(p => p.Balance), Theme.Bad);

            var by = Shop.DailySales(t.AddDays(-13), t).ToDictionary(r => r.Date("date"));
            days.Empty = "No sales in the last 14 days.";
            days.Show(Enumerable.Range(0, 14).Select(i => t.AddDays(i - 13)).Select(d =>
            {
                Row r; by.TryGetValue(d, out r);
                decimal v = r == null ? 0 : r.D("total");
                return new Bar { Name = d.Day.ToString(), Value = v, Strong = d == t, Tip = Theme.Day(d) + "\n" + Theme.Money(v) + "\n" + (r == null ? 0 : r.L("bills")) + " bills" };
            }).ToList());
            best.Show(Shop.ItemSales(month, t).Where(x => x.Net > 0).Take(4).Select(x => new Bar { Name = x.Name, Value = x.Net, Tip = x.Name + "\nSales " + Theme.Money(x.Net) + "\nProfit " + Theme.Money(x.Profit) }).ToList());
            money.Show(Shop.MoneyIn(month, t, null).Select(x => new Bar { Name = x.Key, Value = x.Value }).ToList());
            store.Show(Shop.Products());

            due.Rows.Clear();
            foreach (var x in Shop.OpenBills("P").Select(b => new { b, pay = true }).Concat(Shop.OpenBills("S").Select(b => new { b, pay = false })).OrderBy(x => x.b.Due).Take(100))
            {
                DataGridViewRow r = due.Add(x.b, x.b.PartyName, Theme.Day(x.b.Due), (x.pay ? "Pay " : "Collect ") + Theme.Money(x.b.Remaining));
                if (x.b.Due < t) r.Cells[1].Style.ForeColor = r.Cells[1].Style.SelectionForeColor = Theme.Bad;
            }
            due.ClearSelection();

            List<Payment> soon = Shop.Cheques(true).Where(c => c.ChequeDate <= t.AddDays(3)).ToList();
            var parts = new List<string>();
            int inn = soon.Count(c => c.Dir == "IN"), ou = soon.Count - inn;
            if (inn > 0) parts.Add(inn + (inn == 1 ? " customer cheque" : " customer cheques") + " to bank, " + Theme.Money(soon.Where(c => c.Dir == "IN").Sum(c => c.Amount)));
            if (ou > 0) parts.Add(ou + (ou == 1 ? " of your cheques needs" : " of your cheques need") + " money in the bank, " + Theme.Money(soon.Where(c => c.Dir == "OUT").Sum(c => c.Amount)));
            chq.Text = "Within 3 days: " + string.Join(". ", parts) + ". Click to see cheques.";
            chq.Visible = soon.Count > 0;
        }
    }

    /// <summary>First screen for a cashier: own sales, money to hand over, stock to watch. No cost or profit.</summary>
    public class CashierPage : PageBase
    {
        readonly Figures fig = new Figures("My sales today", "Cash to hand over", "Card today", "Cheques and bank today");
        readonly Grid mine = new Grid { Empty = "You have no bills today. Press F2 for a new sale." }, low = new Grid { Empty = "All products have enough stock." };
        readonly BarChart days = new BarChart("My sales in the last 7 days", false) { Empty = "No sales in the last 7 days." };
        readonly Btn held;
        public CashierPage(MainForm m) : base(m, DateTime.Today.ToString("dddd, d MMMM yyyy"), new Btn("Held bills", Btn.Look.Plain, null) { Name = "held", Width = 130 }, new Btn("New sale", Btn.Look.Main, (s, e) => m.Go("New sale")))
        {
            held = (Btn)Controls.Find("held", true)[0];
            held.Click += (s, e) => { var p = new SalePage(m); m.Mark("New sale"); m.Open(p); p.OpenHeld(); };
            mine.Cols("Bill no:74", "*Customer:110", ">Total:104", ">Paid:104"); mine.Quiet();
            low.Cols("*Product:120", ">In stock:100"); low.Quiet();
            var rows = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1 };
            rows.RowStyles.Add(new RowStyle(SizeType.Percent, 45)); rows.RowStyles.Add(new RowStyle(SizeType.Percent, 55));
            TableLayoutPanel a = Figures.Cols(55, days, 45, Figures.Box("Stock running low", low, new Padding(0)));
            Sheet b = Figures.Box("My bills today", mine, new Padding(0, 6, 0, 0));
            a.Margin = new Padding(0, 8, 0, 6);
            rows.Controls.Add(a, 0, 0); rows.Controls.Add(b, 0, 1);
            Theme.Dock(Content, fig, rows);
        }
        public override void Reload()
        {
            DateTime t = DateTime.Today; string me = Shop.User == null ? "" : Shop.User.Name;
            var money = Shop.MoneyIn(t, t, me);
            fig.Set(0, Shop.SalesTotal(t, t, me)); fig.Set(1, money[0].Value, Theme.Good); fig.Set(2, money[1].Value); fig.Set(3, money[2].Value + money[3].Value);
            days.Show(Enumerable.Range(0, 7).Select(i => t.AddDays(i - 6)).Select(d => new Bar { Name = d.ToString("ddd d"), Value = Shop.SalesTotal(d, d, me), Strong = d == t, Tip = Theme.Day(d) + "\n" + Theme.Money(Shop.SalesTotal(d, d, me)) }).ToList());
            mine.Rows.Clear(); foreach (Bill b in Shop.Bills("S", t, t).Where(x => x.User == me && !x.Void)) mine.Add(b, b.No, b.PartyName, Theme.Money(b.Total), Theme.Money(b.PaidNow)); mine.ClearSelection();
            low.Rows.Clear(); foreach (Product p in Shop.Products().Where(x => x.IsLow)) low.Add(p, p.Name, p.Count(p.StockKg)); low.ClearSelection();
            held.Text = "Held bills (" + Shop.HeldCount + ")";
        }
    }
}
