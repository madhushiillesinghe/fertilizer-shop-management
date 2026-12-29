using System;
using System.Linq;

namespace FertilizerShop.Core
{
    /// <summary>
    /// Bill arithmetic. Follows the supplier's printed bill exactly:
    /// price before VAT is kept to 5 decimals, and each value is rounded to cents.
    /// </summary>
    public static class BillMath
    {
        public static decimal Cents(decimal v) { return Math.Round(v, 2, MidpointRounding.AwayFromZero); }
        public static decimal BeforeVat(decimal priceWithVat, decimal vatRate)
        {
            return Math.Round(priceWithVat / (1 + vatRate / 100m), 5, MidpointRounding.AwayFromZero);
        }

        public static void Line(BillLine l, decimal vatRate)
        {
            l.UnitPrice = BeforeVat(l.PriceKg, vatRate);
            l.Gross = Cents(l.UnitPrice * l.Kg);
            l.Discount = Cents(BeforeVat(l.DiscKg, vatRate) * l.Kg);
        }

        /// <summary>Works out every line, shares the bill discount over the lines, and adds up.</summary>
        public static void Totals(Bill b)
        {
            foreach (BillLine l in b.Lines) { Line(l, b.VatRate); l.Extra = 0; }
            decimal net = b.Lines.Sum(l => l.Net), extra = Cents(b.BillDisc / (1 + b.VatRate / 100m));
            if (extra > 0 && net > 0)
            {
                extra = Math.Min(extra, net);
                foreach (BillLine l in b.Lines) l.Extra = Cents(extra * l.Net / net);
                BillLine big = b.Lines.OrderByDescending(l => l.Net).First();
                big.Extra += extra - b.Lines.Sum(l => l.Extra);
                foreach (BillLine l in b.Lines) l.Discount += l.Extra;
            }
            b.Gross = b.Lines.Sum(l => l.Gross);
            b.Discount = b.Lines.Sum(l => l.Discount);
            b.Vat = Cents(b.SubTotal * b.VatRate / 100m);
            b.Total = b.SubTotal + b.Vat;
        }

        /// <summary>Total with VAT before the bill discount.</summary>
        public static decimal BeforeBillDiscount(Bill b) { return Cents(b.Lines.Sum(l => (l.PriceKg - l.DiscKg) * l.Kg)); }

        static readonly string[] Ones = { "", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten",
            "eleven", "twelve", "thirteen", "fourteen", "fifteen", "sixteen", "seventeen", "eighteen", "nineteen" };
        static readonly string[] Tens = { "", "", "twenty", "thirty", "forty", "fifty", "sixty", "seventy", "eighty", "ninety" };

        static string Whole(long n)
        {
            if (n < 20) return Ones[n];
            if (n < 100) return Tens[n / 10] + (n % 10 > 0 ? "-" + Ones[n % 10] : "");
            if (n < 1000) return Ones[n / 100] + " hundred" + Rest(n % 100);
            if (n < 1000000) return Whole(n / 1000) + " thousand" + Rest(n % 1000);
            if (n < 1000000000) return Whole(n / 1000000) + " million" + Rest(n % 1000000);
            return Whole(n / 1000000000) + " billion" + Rest(n % 1000000000);
        }
        static string Rest(long n) { return n > 0 ? " " + Whole(n) : ""; }

        public static string InWords(decimal amount)
        {
            amount = Math.Abs(amount);
            long rupees = (long)Math.Truncate(amount);
            int cents = (int)Cents((amount - rupees) * 100);
            string s = rupees == 0 ? "zero" : Whole(rupees);
            if (cents > 0) s += " and " + Whole(cents) + " cents";
            return "Rupees " + s + " only";
        }
    }
}
