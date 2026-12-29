using System;
using System.Collections.Generic;
using System.Linq;

namespace FertilizerShop.Core
{
    /// <summary>Customers, suppliers, payments, cheques and reports.</summary>
    public sealed partial class Shop
    {
        const string PartySql = @"SELECT p.*, p.opening
              + IFNULL((SELECT SUM(total) FROM bills b WHERE b.party_id=p.id AND b.void=0),0)
              - IFNULL((SELECT SUM(amount) FROM payments y WHERE y.party_id=p.id AND y.void=0 AND y.status<>'RETURNED'),0) AS balance FROM parties p ";

        static Party ToParty(Row r)
        {
            return new Party { Id = r.L("id"), Kind = r.S("kind"), Name = r.S("name"), Phone = r.S("phone"), Address = r.S("address"), VatNo = r.S("vat_no"),
                CreditDays = (int)r.L("credit_days"), CreditLimit = r.D("credit_limit"), Opening = r.D("opening"), Balance = r.D("balance"), Active = r.L("active") == 1 };
        }
        public List<Party> Parties(string kind, bool includeRemoved = false)
        {
            return db.Query(PartySql + "WHERE p.kind=?" + (includeRemoved ? "" : " AND p.active=1") + " ORDER BY p.name", kind).Select(ToParty).ToList();
        }
        public Party GetParty(long id) { return ToParty(db.One(PartySql + "WHERE p.id=?", id)); }

        public void SaveParty(Party p)
        {
            if (p.Kind == "S") AdminOnly();
            p.Name = p.Name.Trim();
            if (p.Name == "") throw new ShopException("Enter the name.");
            if (p.CreditDays < 0 || p.CreditLimit < 0) throw new ShopException("Credit days and limit cannot be less than 0.");
            if (!IsAdmin)
            {
                Party was = p.Id == 0 ? new Party() : GetParty(p.Id);
                p.CreditLimit = was.CreditLimit; p.Opening = was.Opening; p.CreditDays = was.CreditDays;
            }
            Row same = db.One("SELECT id,active FROM parties WHERE kind=? AND name=? AND id<>?", p.Kind, p.Name, p.Id);
            if (same != null && same.L("active") == 1) throw new ShopException(p.Name + " is already in the list. Add the town or phone to the name to tell them apart.");
            if (same != null && p.Id != 0) throw new ShopException(p.Name + " was used before and removed. Choose another name.");
            if (same != null) p.Id = same.L("id");   // the name was removed before: bring it back with its old bills
            if (p.Id == 0)
                p.Id = db.Insert("INSERT INTO parties(kind,name,phone,address,vat_no,credit_days,credit_limit,opening,active) VALUES(?,?,?,?,?,?,?,?,1)",
                    p.Kind, p.Name, p.Phone, p.Address, p.VatNo, p.CreditDays, p.CreditLimit, p.Opening);
            else
                db.Exec("UPDATE parties SET name=?,phone=?,address=?,vat_no=?,credit_days=?,credit_limit=?,opening=?,active=1 WHERE id=?",
                    p.Name, p.Phone, p.Address, p.VatNo, p.CreditDays, p.CreditLimit, p.Opening, p.Id);
        }

        /// <summary>Takes a customer or supplier off the lists. Old bills keep the name.</summary>
        public void RemoveParty(Party p)
        {
            AdminOnly();
            p = GetParty(p.Id);
            if (p.Balance != 0) throw new ShopException(p.Name + " still has a balance of " + p.Balance.ToString("#,##0.00") + ". Settle it first, then remove the name.");
            if (db.One("SELECT id FROM bills WHERE party_id=? LIMIT 1", p.Id) == null && db.One("SELECT id FROM payments WHERE party_id=? LIMIT 1", p.Id) == null)
                db.Exec("DELETE FROM parties WHERE id=?", p.Id);
            else db.Exec("UPDATE parties SET active=0 WHERE id=?", p.Id);
        }

        public List<LedgerLine> Ledger(long partyId)
        {
            Party p = GetParty(partyId);
            var all = new List<LedgerLine>();
            foreach (Row r in db.Query("SELECT * FROM bills WHERE party_id=? AND void=0 ORDER BY date,id", partyId))
            {
                bool back = r.S("mode") == "X";
                all.Add(new LedgerLine { Date = r.Date("date"), Text = (back ? "Goods returned " : r.S("kind") == "P" ? r.S("grn_no") + ", bill " : "Bill ") + r.S("no"), Debit = back ? 0 : r.D("total"), Credit = back ? -r.D("total") : 0 });
            }
            foreach (Row r in db.Query("SELECT * FROM payments WHERE party_id=? AND void=0 ORDER BY date,id", partyId))
            {
                bool back = r.S("status") == "RETURNED";
                decimal a = back ? 0 : r.D("amount");
                string t = (a < 0 ? "Money given back, " : "") + r.S("method") + (r.S("cheque_no") != "" ? " " + r.S("cheque_no") : "") + (back ? " (returned, not counted)" : "");
                all.Add(new LedgerLine { Date = r.Date("date"), Text = t, Credit = Math.Max(0, a), Debit = Math.Max(0, -a) });
            }
            all = all.OrderBy(x => x.Date).ToList();   // stable: bills stay before payments of the same day
            if (p.Opening != 0) all.Insert(0, new LedgerLine { Date = all.Count > 0 ? all[0].Date : DateTime.Today, Text = "Opening balance", Debit = p.Opening });
            decimal bal = 0;
            foreach (LedgerLine l in all) { bal += l.Debit - l.Credit; l.Balance = bal; }
            return all;
        }

        /// <summary>Unpaid bills. Payments and returns of a bill settle that bill first; everything else settles the oldest bill first.</summary>
        public List<OpenBill> OpenBills(string billKind)
        {
            var result = new List<OpenBill>();
            var credit = new Dictionary<long, decimal>();
            var returned = new Dictionary<long, decimal>();
            foreach (Row r in db.Query(@"SELECT p.id, IFNULL((SELECT SUM(amount) FROM payments y WHERE y.party_id=p.id AND y.bill_id IS NULL AND y.void=0 AND y.status<>'RETURNED'),0)-p.opening AS c
                                         FROM parties p WHERE p.kind=?", billKind == "S" ? "C" : "S")) credit[r.L("id")] = r.D("c");
            List<Row> rows = db.Query(@"SELECT b.*, p.name, IFNULL((SELECT SUM(amount) FROM payments y WHERE y.bill_id=b.id AND y.void=0 AND y.status<>'RETURNED'),0) own
                                        FROM bills b JOIN parties p ON p.id=b.party_id WHERE b.kind=? AND b.void=0 ORDER BY b.date,b.id", billKind);
            foreach (Row r in rows.Where(x => x.S("mode") == "X"))
            {
                decimal v; returned.TryGetValue(r.L("ref_bill"), out v);
                returned[r.L("ref_bill")] = v + r.D("own") - r.D("total");
            }
            List<Row> sales = rows.Where(x => x.S("mode") != "X").ToList();
            Func<Row, decimal> settled = r => { decimal v; returned.TryGetValue(r.L("id"), out v); return r.D("own") + v; };
            foreach (Row r in sales) credit[r.L("party_id")] += Math.Max(0, settled(r) - r.D("total"));
            foreach (Row r in sales)
            {
                long pid = r.L("party_id");
                decimal left = Math.Max(0, r.D("total") - settled(r)), used = Math.Max(0, Math.Min(credit[pid], left));
                credit[pid] -= used;
                if (left - used > 0)
                    result.Add(new OpenBill { Id = r.L("id"), PartyId = pid, No = billKind == "P" ? r.S("grn_no") : r.S("no"), PartyName = r.S("name"), Date = r.Date("date"), Due = r.Date("due"), Total = r.D("total"), Remaining = left - used });
            }
            return result.OrderBy(b => b.Due).ToList();
        }

        // ---------- payments and cheques ----------
        static void CheckPayment(Payment p)
        {
            if (p.Amount <= 0) throw new ShopException("Enter the amount.");
            if (p.Method == "Cheque" && p.ChequeNo.Trim() == "") throw new ShopException("Enter the cheque number.");
        }

        void InsertPayment(Payment p)
        {
            bool q = p.Method == "Cheque";
            p.Status = q ? "PENDING" : "OK";
            p.Id = db.Insert("INSERT INTO payments(party_id,bill_id,dir,date,method,amount,cheque_no,bank,cheque_date,status,note,user) VALUES(?,?,?,?,?,?,?,?,?,?,?,?)",
                p.PartyId == 0 ? null : (object)p.PartyId, p.BillId == 0 ? null : (object)p.BillId, p.Dir, p.Date, p.Method, p.Amount,
                q ? p.ChequeNo.Trim() : "", q ? p.Bank.Trim() : "", p.ChequeDate, p.Status, p.Note, UserName);
        }

        public void AddPayment(Payment p)
        {
            CheckPayment(p);
            p.Dir = GetParty(p.PartyId).Kind == "C" ? "IN" : "OUT";
            if (p.Dir == "OUT") AdminOnly();
            db.Tx(() => InsertPayment(p));
        }

        public List<Payment> Cheques(bool pendingOnly)
        {
            return db.Query("SELECT y.*, p.name FROM payments y LEFT JOIN parties p ON p.id=y.party_id WHERE y.method='Cheque' AND y.void=0"
                + (pendingOnly ? " AND y.status='PENDING'" : "") + " ORDER BY y.cheque_date" + (pendingOnly ? "" : " DESC"))
                .Select(r => new Payment { Id = r.L("id"), PartyId = r.L("party_id"), Dir = r.S("dir"), Method = "Cheque", ChequeNo = r.S("cheque_no"), Bank = r.S("bank"), Status = r.S("status"),
                    Date = r.Date("date"), ChequeDate = r.Date("cheque_date"), Amount = r.D("amount"), PartyName = r.IsNull("name") ? "Walk-in customer" : r.S("name") }).ToList();
        }
        public void SetChequeStatus(long paymentId, string status) { AdminOnly(); db.Exec("UPDATE payments SET status=? WHERE id=? AND method='Cheque'", status, paymentId); }

        // ---------- reports ----------
        public List<Row> DailySales(DateTime from, DateTime to)
        {
            return db.Query(@"SELECT date, SUM(mode<>'X') bills, SUM(total) total, SUM(discount) disc
                FROM bills WHERE kind='S' AND void=0 AND date>=? AND date<=? GROUP BY date ORDER BY date DESC", from, to);
        }
        public List<Row> SalesByUser(DateTime from, DateTime to)
        {
            return db.Query(@"SELECT user, SUM(mode<>'X') bills, SUM(total) total, SUM(discount) disc FROM bills WHERE kind='S' AND void=0 AND date>=? AND date<=? GROUP BY user ORDER BY SUM(total) DESC", from, to);
        }
        /// <summary>Money that came in, by way of paying. "user" may be null for everyone.</summary>
        public List<KeyValuePair<string, decimal>> MoneyIn(DateTime from, DateTime to, string user)
        {
            var got = db.Query("SELECT method, SUM(amount) t FROM payments WHERE dir='IN' AND void=0 AND status<>'RETURNED' AND date>=? AND date<=? AND (? IS NULL OR user=?) GROUP BY method", from, to, user, user).ToDictionary(r => r.S("method"), r => r.D("t"));
            return new[] { "Cash", "Card", "Bank transfer", "Cheque" }.Select(m => new KeyValuePair<string, decimal>(m, got.ContainsKey(m) ? got[m] : 0)).ToList();
        }
        public List<Row> MoneyByUser(DateTime from, DateTime to)
        {
            return db.Query(@"SELECT date, user, SUM(CASE method WHEN 'Cash' THEN amount ELSE 0 END) cash, SUM(CASE method WHEN 'Card' THEN amount ELSE 0 END) card,
                SUM(CASE method WHEN 'Bank transfer' THEN amount ELSE 0 END) bank, SUM(CASE method WHEN 'Cheque' THEN amount ELSE 0 END) cheque, SUM(amount) t
                FROM payments WHERE dir='IN' AND void=0 AND status<>'RETURNED' AND date>=? AND date<=? GROUP BY date,user ORDER BY date DESC,user", from, to);
        }

        public class ItemProfit { public string Name, Pack, Measure; public decimal Kg, BagKg, Net, Cost; public decimal Profit { get { return Net - Cost; } } }
        public List<ItemProfit> ItemSales(DateTime from, DateTime to)
        {
            return db.Query(@"SELECT p.name, p.pack, p.measure, p.bag_kg, l.kg, l.gross-l.discount net, l.cost_kg FROM bill_lines l JOIN bills b ON b.id=l.bill_id JOIN products p ON p.id=l.product_id
                WHERE b.kind='S' AND b.void=0 AND b.date>=? AND b.date<=?", from, to)
                .GroupBy(r => r.S("name"))
                .Select(g => new ItemProfit { Name = g.Key, Pack = g.First().S("pack"), Measure = g.First().S("measure"), BagKg = g.First().D("bag_kg"), Kg = g.Sum(r => r.D("kg")), Net = g.Sum(r => r.D("net")), Cost = BillMath.Cents(g.Sum(r => r.D("kg") * r.D("cost_kg"))) })
                .OrderByDescending(x => x.Net).ToList();
        }
        public decimal SalesTotal(DateTime from, DateTime to, string user = null)
        {
            return db.One("SELECT SUM(total) t FROM bills WHERE kind='S' AND void=0 AND date>=? AND date<=? AND (? IS NULL OR user=?)", from, to, user, user).D("t");
        }
    }
}
