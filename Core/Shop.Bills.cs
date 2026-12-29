using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Serialization;

namespace FertilizerShop.Core
{
    /// <summary>Sales, returns, held bills and goods received (GRN).</summary>
    public sealed partial class Shop
    {
        public string NextBillNo { get { return "S" + Get("next_bill").PadLeft(5, '0'); } }

        // ---------- sales ----------
        /// <summary>Saves a sale. Several payments can share one bill, for example cash and card. What is not paid goes on credit.</summary>
        public void SaveSale(Bill b, List<Payment> pays)
        {
            pays = (pays ?? new List<Payment>()).Where(p => p.Amount != 0).ToList();
            if (b.Lines.Count == 0) throw new ShopException("Add at least one product to the bill.");
            if (b.Lines.Any(l => l.Kg <= 0)) throw new ShopException("Every line needs a quantity.");
            if (b.Lines.Any(l => l.DiscKg < 0 || l.DiscKg > l.PriceKg)) throw new ShopException("A discount is more than the price.");
            if (b.BillDisc < 0 || b.BillDisc > BillMath.BeforeBillDiscount(b)) throw new ShopException("The bill discount is more than the bill.");
            BillMath.Totals(b);
            if (!IsAdmin) CheckCashierPrices(b);
            decimal paid = pays.Sum(p => p.Amount);
            if (paid > b.Total) throw new ShopException("The payments come to more than the bill total.");
            if (b.PartyId == 0 && paid != b.Total) throw new ShopException("A walk-in customer must pay the full amount. Choose a customer to sell on credit.");
            foreach (Payment p in pays) CheckPayment(p);
            if (b.PartyId != 0 && paid < b.Total && !IsAdmin)
            {
                Party c = GetParty(b.PartyId);
                if (c.CreditLimit > 0 && c.Balance + b.Total - paid > c.CreditLimit) throw new ShopException(c.Name + " would go over the credit limit. Ask an admin.");
            }
            try
            {
                db.Tx(() =>
                {
                    b.Kind = "S"; b.User = UserName; b.No = Take("next_bill", "S");
                    InsertBill(b);
                    foreach (BillLine l in b.Lines)
                    {
                        Product p = GetProduct(l.ProductId);
                        List<Part> parts = TakeFrom(p, new PriceGroup { WholesaleKg = l.WholesaleKg, RetailKg = l.RetailKg }, l.Kg);
                        l.CostKg = parts.Sum(x => x.Kg * x.Cost) / l.Kg;
                        InsertLine(b.Id, l);
                        foreach (Part x in parts) Link(l.Id, x);
                        Log(p.Id, -l.Kg, "Sold, bill " + b.No, b.Date, b.Id);
                    }
                    foreach (Payment p in pays) { p.PartyId = b.PartyId; p.BillId = b.Id; p.Dir = "IN"; p.Date = b.Date; InsertPayment(p); }
                    b.PaidNow = paid;
                });
            }
            catch { b.Id = 0; b.No = ""; throw; }
        }

        void CheckCashierPrices(Bill b)
        {
            foreach (BillLine l in b.Lines)
            {
                decimal list = b.Mode == "R" ? l.RetailKg : l.WholesaleKg, got = l.Net * (1 + b.VatRate / 100m) / l.Kg;
                if (got < list * (1 - MaxDiscount / 100m) - 0.01m)
                    throw new ShopException("A cashier can give up to " + MaxDiscount.ToString("0.##") + "% discount. The price of " + l.Name + " is lower than that. Ask an admin.");
            }
        }

        void InsertBill(Bill b)
        {
            b.Id = db.Insert("INSERT INTO bills(kind,no,mode,party_id,date,due,vat_rate,gross,discount,vat,total,note,bill_disc,user,grn_no,ref_bill) VALUES(?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?)",
                b.Kind, b.No.Trim(), b.Mode, b.PartyId == 0 ? null : (object)b.PartyId, b.Date, b.Due, b.VatRate, b.Gross, b.Discount, b.Vat, b.Total, b.Note, b.BillDisc, b.User, b.GrnNo, b.RefBill);
        }
        void InsertLine(long billId, BillLine l)
        {
            l.Id = db.Insert("INSERT INTO bill_lines(bill_id,product_id,by_bag,bag_kg,kg,price_kg,disc_kg,unit_price,gross,discount,cost_kg,extra,ref_line,wholesale_kg,retail_kg) VALUES(?,?,?,?,?,?,?,?,?,?,?,?,?,?,?)",
                billId, l.ProductId, l.ByBag, l.BagKg, l.Kg, l.PriceKg, l.DiscKg, l.UnitPrice, l.Gross, l.Discount, l.CostKg, l.Extra, l.RefLine, l.WholesaleKg, l.RetailKg);
        }
        void Link(long lineId, Part x) { db.Exec("INSERT INTO line_batches(line_id,batch_id,kg,cost_kg) VALUES(?,?,?,?)", lineId, x.Batch, x.Kg, x.Cost); }

        // ---------- returns ----------
        /// <summary>How much of each line of a bill has already come back.</summary>
        public Dictionary<long, decimal> Returned(long billId)
        {
            return db.Query("SELECT l.ref_line, SUM(l.kg) kg FROM bill_lines l JOIN bills b ON b.id=l.bill_id WHERE b.ref_bill=? AND b.void=0 GROUP BY l.ref_line", billId).ToDictionary(r => r.L("ref_line"), r => -r.D("kg"));
        }

        /// <summary>Takes goods back from a sale. The return is saved as its own bill with minus amounts.</summary>
        public Bill ReturnGoods(long billId, Dictionary<long, decimal> kgByLine, bool refundCash)
        {
            AdminOnly();
            Bill old = GetBill(billId);
            if (old.Void || old.Kind != "S" || old.Mode == "X") throw new ShopException("Goods can only be returned on a sale that is not cancelled.");
            if (old.PartyId == 0 && !refundCash) throw new ShopException("Give a walk-in customer the money back in cash.");
            Dictionary<long, decimal> back = Returned(billId);
            var n = new Bill { Kind = "S", Mode = "X", RefBill = old.Id, PartyId = old.PartyId, VatRate = old.VatRate, User = UserName, Note = "Goods returned from bill " + old.No };
            foreach (BillLine l in old.Lines)
            {
                decimal kg, before; kgByLine.TryGetValue(l.Id, out kg); back.TryGetValue(l.Id, out before);
                if (kg == 0) continue;
                if (kg < 0 || kg > l.Kg - before) throw new ShopException("Only " + Packs.Num((l.Kg - before) / (l.ByBag ? l.BagKg : 1)) + " of " + l.Name + " can still be returned.");
                decimal part = kg / l.Kg;
                n.Lines.Add(new BillLine { ProductId = l.ProductId, RefLine = l.Id, Name = l.Name, Pack = l.Pack, Measure = l.Measure, ByBag = l.ByBag, BagKg = l.BagKg, Kg = -kg, PriceKg = l.PriceKg, DiscKg = l.DiscKg, UnitPrice = l.UnitPrice,
                    Gross = -BillMath.Cents(l.Gross * part), Discount = -BillMath.Cents(l.Discount * part), Extra = -BillMath.Cents(l.Extra * part), CostKg = l.CostKg, WholesaleKg = l.WholesaleKg, RetailKg = l.RetailKg });
            }
            if (n.Lines.Count == 0) throw new ShopException("Enter how much came back.");
            n.Gross = n.Lines.Sum(l => l.Gross); n.Discount = n.Lines.Sum(l => l.Discount); n.Vat = BillMath.Cents(n.SubTotal * n.VatRate / 100m); n.Total = n.SubTotal + n.Vat;
            db.Tx(() =>
            {
                n.No = Take("next_bill", "S"); InsertBill(n);
                foreach (BillLine l in n.Lines)
                {
                    InsertLine(n.Id, l);
                    // Put the goods back where they came from, newest part first
                    decimal need = -l.Kg, before; back.TryGetValue(l.RefLine, out before);
                    foreach (Row r in db.Query("SELECT * FROM line_batches WHERE line_id=? ORDER BY rowid DESC", l.RefLine))
                    {
                        decimal has = r.D("kg"), skip = Math.Min(before, has); before -= skip; has -= skip;
                        decimal t = Math.Min(need, has);
                        if (t <= 0) continue;
                        db.Exec("UPDATE batches SET qty_kg=qty_kg+? WHERE id=?", t, r.L("batch_id"));
                        Link(l.Id, new Part { Batch = r.L("batch_id"), Kg = -t, Cost = r.D("cost_kg") });
                        need -= t;
                    }
                    Sync(l.ProductId);
                    Log(l.ProductId, -l.Kg, "Returned, bill " + old.No, DateTime.Today, n.Id);
                }
                if (refundCash) { InsertPayment(new Payment { PartyId = n.PartyId, BillId = n.Id, Method = "Cash", Amount = n.Total, Note = "Money given back" }); n.PaidNow = n.Total; }
            });
            return n;
        }

        // ---------- held bills ----------
        static readonly XmlSerializer Xml = new XmlSerializer(typeof(Bill));
        public void Hold(Bill b, string label)
        {
            if (b.Lines.Count == 0) throw new ShopException("There is nothing to hold yet. Add a product first.");
            using (var w = new StringWriter())
            {
                Xml.Serialize(w, b);
                db.Exec("INSERT INTO held(made,label,user,data) VALUES(?,?,?,?)", DateTime.Now.ToString("dd MMM HH:mm"), label, UserName, w.ToString());
            }
        }
        public int HeldCount { get { return (int)db.One("SELECT COUNT(*) n FROM held").L("n"); } }
        public List<HeldBill> HeldBills()
        {
            return db.Query("SELECT * FROM held ORDER BY id DESC").Select(r =>
            {
                using (var t = new StringReader(r.S("data"))) return new HeldBill { Id = r.L("id"), When = r.S("made"), Label = r.S("label"), User = r.S("user"), Bill = (Bill)Xml.Deserialize(t) };
            }).ToList();
        }
        public void DropHeld(long id) { db.Exec("DELETE FROM held WHERE id=?", id); }

        // ---------- goods received ----------
        static void CheckGrn(Bill b)
        {
            if (b.PartyId == 0) throw new ShopException("Choose the supplier.");
            if (b.No.Trim() == "") throw new ShopException("Enter the supplier's bill number.");
            if (b.Lines.Count == 0) throw new ShopException("Add at least one product.");
            foreach (BillLine l in b.Lines)
            {
                if (l.Kg <= 0) throw new ShopException("Enter the quantity of " + l.Name + ".");
                if (l.DiscKg < 0 || l.DiscKg > l.PriceKg) throw new ShopException("The discount on " + l.Name + " is more than the price.");
                if (l.WholesaleKg <= 0 || l.RetailKg <= 0) throw new ShopException("Enter the selling prices of " + l.Name + ".");
            }
        }

        /// <summary>Saves a new GRN, or corrects a saved one (Id is set). Goods already sold stay sold, with the corrected cost.</summary>
        public void SaveGrn(Bill b)
        {
            AdminOnly(); CheckGrn(b); BillMath.Totals(b);
            bool fresh = b.Id == 0, vatShop = VatRegistered;
            if (db.One("SELECT id FROM bills WHERE kind='P' AND party_id=? AND no=? AND void=0 AND id<>?", b.PartyId, b.No.Trim(), b.Id) != null)
                throw new ShopException("Bill " + b.No + " from this supplier is already entered.");
            var newLines = b.Lines.Where(l => l.Id == 0).ToList();
            try
            {
                db.Tx(() =>
                {
                    b.Kind = "P"; b.User = UserName;
                    if (fresh) { b.GrnNo = Take("next_grn", "GRN"); InsertBill(b); }
                    else
                    {
                        if (!CanCorrect(b.Id)) throw new ShopException("This GRN was entered before the update, so it cannot be corrected. Cancel it and enter it again.");
                        db.Exec("UPDATE bills SET no=?,party_id=?,date=?,due=?,vat_rate=?,gross=?,discount=?,vat=?,total=?,note=?,user=? WHERE id=?",
                            b.No.Trim(), b.PartyId, b.Date, b.Due, b.VatRate, b.Gross, b.Discount, b.Vat, b.Total, b.Note, b.User, b.Id);
                        var keep = new HashSet<long>(b.Lines.Select(l => l.Id));
                        foreach (Row r in db.Query("SELECT l.id, l.product_id, l.kg FROM bill_lines l WHERE l.bill_id=?", b.Id))
                            if (!keep.Contains(r.L("id"))) { DropGrnLine(r.L("id"), r.L("product_id"), r.D("kg"), "Taken off " + b.GrnNo, b.Id); db.Exec("DELETE FROM bill_lines WHERE id=?", r.L("id")); }
                    }
                    foreach (BillLine l in b.Lines)
                    {
                        // VAT on goods is a real cost unless the shop itself can claim it back
                        l.CostKg = (vatShop ? l.Net : l.Net * (1 + b.VatRate / 100m)) / l.Kg;
                        db.Exec("UPDATE products SET supplier_kg=?, supplier_disc_kg=? WHERE id=?", l.PriceKg, l.DiscKg, l.ProductId);
                        if (l.Id == 0)
                        {
                            InsertLine(b.Id, l);
                            AddBatch(l.ProductId, l.Id, b.Date, b.GrnNo, l.Kg, l.CostKg, l.WholesaleKg, l.RetailKg);
                            Log(l.ProductId, l.Kg, "Received, " + b.GrnNo, b.Date, b.Id);
                        }
                        else CorrectLine(b, l);
                    }
                });
            }
            catch { foreach (BillLine l in newLines) l.Id = 0; if (fresh) { b.Id = 0; b.GrnNo = ""; } throw; }
        }

        public bool CanCorrect(long billId)
        {
            return db.One("SELECT COUNT(*) n FROM bill_lines l WHERE bill_id=? AND NOT EXISTS(SELECT 1 FROM batches x WHERE x.line_id=l.id)", billId).L("n") == 0;
        }

        void CorrectLine(Bill b, BillLine l)
        {
            Row x = db.One("SELECT * FROM batches WHERE line_id=?", l.Id);
            long batch = x.L("id");
            decimal gone = x.D("got_kg") - x.D("qty_kg"), change = l.Kg - x.D("got_kg");
            if (l.Kg < gone) throw new ShopException(GetProduct(l.ProductId).Count(gone) + " of " + l.Name + " from this GRN are already sold or taken out. The quantity cannot be less than that.");
            db.Exec("UPDATE bill_lines SET kg=?,bag_kg=?,price_kg=?,disc_kg=?,unit_price=?,gross=?,discount=?,cost_kg=?,wholesale_kg=?,retail_kg=? WHERE id=?",
                l.Kg, l.BagKg, l.PriceKg, l.DiscKg, l.UnitPrice, l.Gross, l.Discount, l.CostKg, l.WholesaleKg, l.RetailKg, l.Id);
            db.Exec("UPDATE batches SET date=?,got_kg=?,qty_kg=?,cost_kg=?,wholesale_kg=?,retail_kg=? WHERE id=?", b.Date, l.Kg, l.Kg - gone, l.CostKg, l.WholesaleKg, l.RetailKg, batch);
            // Goods already sold from this batch get the right cost, so the profit is right
            db.Exec("UPDATE line_batches SET cost_kg=? WHERE batch_id=?", l.CostKg, batch);
            db.Exec(@"UPDATE bill_lines SET cost_kg=(SELECT CAST(ROUND(SUM(z.kg*1.0*z.cost_kg)/SUM(z.kg)) AS INTEGER) FROM line_batches z WHERE z.line_id=bill_lines.id)
                      WHERE id IN (SELECT line_id FROM line_batches WHERE batch_id=?)", batch);
            Sync(l.ProductId);
            if (change != 0) Log(l.ProductId, change, "Corrected " + b.GrnNo, DateTime.Today, b.Id);
        }

        void DropGrnLine(long lineId, long productId, decimal kg, string reason, long billId)
        {
            Row x = db.One("SELECT * FROM batches WHERE line_id=?", lineId);
            Product p = GetProduct(productId);
            if (x == null) TakeFrom(p, null, kg);   // entered before the update
            else
            {
                if (x.D("qty_kg") != x.D("got_kg")) throw new ShopException("Some " + p.Name + " from this GRN is already sold or taken out, so it cannot be removed. Use Correct GRN to change the quantity or price.");
                // Kept at zero so that old records which point to it stay complete
                db.Exec("UPDATE batches SET qty_kg=0, got_kg=0, line_id=NULL WHERE id=?", x.L("id"));
                Sync(productId);
            }
            Log(productId, -kg, reason, DateTime.Today, billId);
        }

        // ---------- cancel, list and open ----------
        public void VoidBill(long id)
        {
            AdminOnly();
            Bill b = GetBill(id);
            if (b.Void) throw new ShopException("This bill is already cancelled.");
            if (b.Kind == "S" && b.Mode != "X" && Returned(id).Count > 0) throw new ShopException("Goods were returned on this bill. Cancel the return first.");
            db.Tx(() =>
            {
                foreach (BillLine l in b.Lines)
                {
                    if (b.Kind == "P") { DropGrnLine(l.Id, l.ProductId, l.Kg, "Cancelled " + b.ShownNo, id); continue; }
                    foreach (Row r in db.Query("SELECT x.*, t.qty_kg FROM line_batches x JOIN batches t ON t.id=x.batch_id WHERE x.line_id=?", l.Id))
                    {
                        if (r.D("qty_kg") + r.D("kg") < 0) throw new ShopException("The returned " + l.Name + " is already sold again, so this return cannot be cancelled.");
                        db.Exec("UPDATE batches SET qty_kg=qty_kg+? WHERE id=?", r.D("kg"), r.L("batch_id"));
                    }
                    Sync(l.ProductId);
                    Log(l.ProductId, l.Kg, "Cancelled bill " + b.No, DateTime.Today, id);
                }
                db.Exec("UPDATE bills SET void=1 WHERE id=?", id);
                db.Exec("UPDATE payments SET void=1 WHERE bill_id=?", id);
            });
        }

        const string BillSql = @"SELECT b.*, p.name pname, p.address paddress, p.phone pphone, p.vat_no pvat,
            (SELECT SUM(amount) FROM payments y WHERE y.bill_id=b.id AND y.void=0 AND y.status<>'RETURNED') paid,
            (SELECT SUM(l.kg) FROM bill_lines l JOIN products q ON q.id=l.product_id WHERE l.bill_id=b.id AND q.measure='kg') wkg
            FROM bills b LEFT JOIN parties p ON p.id=b.party_id ";

        static Bill ToBill(Row r)
        {
            return new Bill { Id = r.L("id"), Kind = r.S("kind"), No = r.S("no"), GrnNo = r.S("grn_no"), RefBill = r.L("ref_bill"), User = r.S("user"), BillDisc = r.D("bill_disc"), ListKg = r.D("wkg"), Mode = r.S("mode"), PartyId = r.L("party_id"),
                PartyName = r.IsNull("pname") ? "Walk-in customer" : r.S("pname"), PartyAddress = r.S("paddress"), PartyPhone = r.S("pphone"), PartyVatNo = r.S("pvat"), Date = r.Date("date"), Due = r.Date("due"), VatRate = r.D("vat_rate"),
                Gross = r.D("gross"), Discount = r.D("discount"), Vat = r.D("vat"), Total = r.D("total"), Note = r.S("note"), Void = r.L("void") == 1, PaidNow = r.D("paid") };
        }

        public List<Bill> Bills(string kind, DateTime from, DateTime to)
        {
            return db.Query(BillSql + "WHERE b.kind=? AND b.date>=? AND b.date<=? ORDER BY b.date DESC, b.id DESC", kind, from.Date, to.Date).Select(ToBill).ToList();
        }

        public Bill GetBill(long id)
        {
            Bill b = ToBill(db.One(BillSql + "WHERE b.id=?", id));
            foreach (Row r in db.Query("SELECT l.*, p.code, p.name, p.pack, p.measure FROM bill_lines l JOIN products p ON p.id=l.product_id WHERE bill_id=? ORDER BY l.id", id))
                b.Lines.Add(new BillLine { Id = r.L("id"), ProductId = r.L("product_id"), RefLine = r.L("ref_line"), Code = r.S("code"), Name = r.S("name"), Pack = r.S("pack"), Measure = r.S("measure"), ByBag = r.L("by_bag") == 1, BagKg = r.D("bag_kg"), Kg = r.D("kg"),
                    PriceKg = r.D("price_kg"), DiscKg = r.D("disc_kg"), UnitPrice = r.D("unit_price"), Gross = r.D("gross"), Discount = r.D("discount"), Extra = r.D("extra"), CostKg = r.D("cost_kg"), WholesaleKg = r.D("wholesale_kg"), RetailKg = r.D("retail_kg") });
            return b;
        }
        public List<Payment> BillPayments(long billId)
        {
            return db.Query("SELECT * FROM payments WHERE bill_id=? AND void=0 AND status<>'RETURNED' ORDER BY id", billId).Select(r => new Payment { Id = r.L("id"), Method = r.S("method"), ChequeNo = r.S("cheque_no"), Amount = r.D("amount") }).ToList();
        }
    }
}
