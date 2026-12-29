using System;
using System.Collections.Generic;
using System.Linq;

namespace FertilizerShop.Core
{
    /// <summary>An error the shopkeeper can fix. The text is shown on screen as it is.</summary>
    public class ShopException : Exception { public ShopException(string m) : base(m) { } }

    /// <summary>The product is already in the shop, so the right step is to restock it.</summary>
    public class AlreadyInShopException : ShopException
    {
        public readonly Product Product;
        public AlreadyInShopException(Product p) : base("There is already a product called " + p.Name + ".") { Product = p; }
    }

    /// <summary>How goods are packed. Stock is kept in the measure (kg, L or piece); a pack holds BagKg of it.</summary>
    public static class Packs
    {
        public static readonly string[] Names = { "Bag", "Packet", "Can", "Bottle", "Box", "Piece", "Loose" };
        public static readonly string[] Measures = { "kg", "L" };
        public static string Num(decimal v) { return v.ToString("#,##0.###"); }
        /// <summary>The word for one: "bag", or "kg" for goods that are only sold loose.</summary>
        public static string One(string pack, string measure) { return pack == "Loose" ? measure : pack.ToLowerInvariant(); }
        public static string Many(string pack, string measure) { return pack == "Loose" ? measure : pack == "Box" ? "boxes" : pack.ToLowerInvariant() + "s"; }
        public static string Count(string pack, string measure, decimal n) { return Num(n) + " " + (Math.Abs(n) == 1 ? One(pack, measure) : Many(pack, measure)); }
        public static string Amount(string measure, decimal n) { return measure == "piece" ? "" : Num(n) + " " + measure; }
    }

    public class Product
    {
        public long Id;
        public string Code = "", Name = "", Pack = "Bag", Measure = "kg";
        public bool CanLoose = true, Active = true;
        // Amounts named "Kg" are in the product's measure: kg, L or piece
        public decimal BagKg = 50, RetailKg, WholesaleKg, SupplierKg, SupplierDiscKg, StockKg, AvgCost, ReorderKg;
        public decimal Bags { get { return BagKg == 0 ? 0 : StockKg / BagKg; } }
        public bool IsLow { get { return ReorderKg > 0 && StockKg <= ReorderKg; } }
        public string One { get { return Packs.One(Pack, Measure); } }
        public string Count(decimal kg) { return Packs.Count(Pack, Measure, kg / BagKg); }
        public override string ToString() { return Name; }
    }

    /// <summary>Stock of one product that sells at one price. A restock at a new price makes a second one.</summary>
    public class PriceGroup
    {
        public decimal WholesaleKg, RetailKg, Kg, CostKg;
        public DateTime Date;
        public bool Same(PriceGroup o) { return o != null && o.WholesaleKg == WholesaleKg && o.RetailKg == RetailKg; }
    }

    /// <summary>One delivery of a product that still has stock, with its own price.</summary>
    public class StockBatch
    {
        public long Id;
        public DateTime Date;
        public string From;
        public decimal Kg, CostKg, WholesaleKg, RetailKg;
    }

    public class Party
    {
        public long Id;
        public string Kind = "C";   // C = customer, S = supplier
        public string Name = "", Phone = "", Address = "", VatNo = "";
        public int CreditDays = 30;
        public decimal CreditLimit, Opening, Balance;
        public bool Active = true;
        public override string ToString() { return Name; }
    }

    public class BillLine
    {
        public long Id, ProductId, RefLine;
        public string Code = "", Name = "", Pack = "Bag", Measure = "kg";
        public decimal BagKg, Kg;
        public bool ByBag = true;
        public decimal PriceKg;      // price per kg, VAT included
        public decimal DiscKg;       // discount per kg, VAT included
        public decimal UnitPrice;    // price per kg before VAT
        public decimal Gross, Discount, Extra, CostKg;   // Extra = this line's share of the bill discount (inside Discount)
        public decimal WholesaleKg, RetailKg;            // selling prices of this stock
        public decimal Qty { get { return ByBag ? Kg / BagKg : Kg; } }
        public string QtyText { get { return ByBag ? Packs.Count(Pack, Measure, Qty) : Packs.Num(Kg) + " " + Measure; } }
        public decimal Net { get { return Gross - Discount; } }
    }

    public class Bill
    {
        public long Id, RefBill;
        public string Kind = "S";    // S = our sale, P = goods received (GRN)
        public string No = "", GrnNo = "", Mode = "W", Note = "", User = "";   // Mode: W wholesale, R retail, X goods returned
        public long PartyId;         // 0 = walk-in customer
        public string PartyName = "", PartyAddress = "", PartyPhone = "", PartyVatNo = "";
        public DateTime Date = DateTime.Today, Due = DateTime.Today;
        public decimal VatRate, Gross, Discount, BillDisc, Vat, Total, PaidNow, ListKg;
        public bool Void;
        public List<BillLine> Lines = new List<BillLine>();
        public decimal SubTotal { get { return Gross - Discount; } }
        public decimal TotalKg { get { return Lines.Where(l => l.Measure == "kg").Sum(l => l.Kg); } }
        public string ShownNo { get { return Kind == "P" && GrnNo != "" ? GrnNo : No; } }
    }

    public class Payment
    {
        public long Id, PartyId, BillId;
        public string Dir = "IN";        // IN = received, OUT = paid
        public string Method = "Cash";   // Cash, Card, Cheque, Bank transfer
        public string ChequeNo = "", Bank = "", Note = "", PartyName = "";
        public string Status = "OK";     // OK, PENDING, CLEARED, RETURNED
        public DateTime Date = DateTime.Today, ChequeDate = DateTime.Today;
        public decimal Amount;
    }

    public class HeldBill
    {
        public long Id;
        public string Label, User, When;
        public Bill Bill;
    }

    public class User
    {
        public long Id;
        public string Name, Role;        // A = admin, C = cashier
        public bool IsAdmin { get { return Role == "A"; } }
        public override string ToString() { return Name; }
    }

    public class OpenBill
    {
        public long Id, PartyId;
        public string No, PartyName;
        public DateTime Date, Due;
        public decimal Total, Remaining;
    }

    public class LedgerLine
    {
        public DateTime Date;
        public string Text;
        public decimal Debit, Credit, Balance;
    }
}
