using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace FertilizerShop.Core
{
    /// <summary>All shop rules. This file: opening the data, settings, users, products and stock. See also Shop.Bills.cs and Shop.Money.cs.</summary>
    public sealed partial class Shop : IDisposable
    {
        const long Version = 2;
        Db db;
        public string FilePath { get; private set; }
        /// <summary>Who is logged in.</summary>
        public User User;
        public bool IsAdmin { get { return User == null || User.IsAdmin; } }
        string UserName { get { return User == null ? "" : User.Name; } }
        void AdminOnly() { if (!IsAdmin) throw new ShopException("Only an admin can do this."); }

        public Shop(string path) { FilePath = path; Open(); }

        void Open()
        {
            bool existed = File.Exists(FilePath) && new FileInfo(FilePath).Length > 0;
            db = new Db(FilePath);
            long v = db.One("PRAGMA user_version").L("user_version");
            if (v > Version) { db.Dispose(); throw new ShopException("This data was made by a newer version of the program."); }
            if (existed && v < Version) BackupTo(FilePath + ".before-update");
            db.Tx(() =>
            {
                foreach (string sql in Schema) db.Exec(sql);
                bool fresh = db.One("SELECT COUNT(*) n FROM settings").L("n") == 0;
                if (v < 2) Upgrade2();
                if (fresh) Seed();
                db.Exec("PRAGMA user_version=" + Version);
            });
        }

        static readonly string[] Schema =
        {
            "CREATE TABLE IF NOT EXISTS settings(key TEXT PRIMARY KEY, value TEXT NOT NULL)",
            @"CREATE TABLE IF NOT EXISTS products(id INTEGER PRIMARY KEY, code TEXT NOT NULL, name TEXT NOT NULL COLLATE NOCASE UNIQUE,
                bag_kg INTEGER NOT NULL, retail_kg INTEGER NOT NULL, wholesale_kg INTEGER NOT NULL, supplier_kg INTEGER NOT NULL,
                supplier_disc_kg INTEGER NOT NULL, stock_kg INTEGER NOT NULL DEFAULT 0 CHECK(stock_kg>=0), avg_cost INTEGER NOT NULL DEFAULT 0,
                reorder_kg INTEGER NOT NULL DEFAULT 0, active INTEGER NOT NULL DEFAULT 1)",
            @"CREATE TABLE IF NOT EXISTS parties(id INTEGER PRIMARY KEY, kind TEXT NOT NULL, name TEXT NOT NULL COLLATE NOCASE, phone TEXT NOT NULL,
                address TEXT NOT NULL, vat_no TEXT NOT NULL, credit_days INTEGER NOT NULL, credit_limit INTEGER NOT NULL,
                opening INTEGER NOT NULL, active INTEGER NOT NULL DEFAULT 1, UNIQUE(kind,name))",
            @"CREATE TABLE IF NOT EXISTS bills(id INTEGER PRIMARY KEY, kind TEXT NOT NULL, no TEXT NOT NULL, mode TEXT NOT NULL,
                party_id INTEGER REFERENCES parties(id), date TEXT NOT NULL, due TEXT NOT NULL, vat_rate INTEGER NOT NULL,
                gross INTEGER NOT NULL, discount INTEGER NOT NULL, vat INTEGER NOT NULL, total INTEGER NOT NULL,
                note TEXT NOT NULL, void INTEGER NOT NULL DEFAULT 0)",
            @"CREATE TABLE IF NOT EXISTS bill_lines(id INTEGER PRIMARY KEY, bill_id INTEGER NOT NULL REFERENCES bills(id),
                product_id INTEGER NOT NULL REFERENCES products(id), by_bag INTEGER NOT NULL, bag_kg INTEGER NOT NULL, kg INTEGER NOT NULL,
                price_kg INTEGER NOT NULL, disc_kg INTEGER NOT NULL, unit_price INTEGER NOT NULL, gross INTEGER NOT NULL,
                discount INTEGER NOT NULL, cost_kg INTEGER NOT NULL)",
            @"CREATE TABLE IF NOT EXISTS payments(id INTEGER PRIMARY KEY, party_id INTEGER REFERENCES parties(id), bill_id INTEGER REFERENCES bills(id),
                dir TEXT NOT NULL, date TEXT NOT NULL, method TEXT NOT NULL, amount INTEGER NOT NULL, cheque_no TEXT NOT NULL, bank TEXT NOT NULL,
                cheque_date TEXT NOT NULL, status TEXT NOT NULL, note TEXT NOT NULL, void INTEGER NOT NULL DEFAULT 0)",
            @"CREATE TABLE IF NOT EXISTS stock_moves(id INTEGER PRIMARY KEY, product_id INTEGER NOT NULL REFERENCES products(id), date TEXT NOT NULL,
                kg INTEGER NOT NULL, reason TEXT NOT NULL, bill_id INTEGER)",
            "CREATE INDEX IF NOT EXISTS ix_bills ON bills(kind,date)",
            "CREATE INDEX IF NOT EXISTS ix_lines ON bill_lines(bill_id)",
            "CREATE INDEX IF NOT EXISTS ix_pay ON payments(party_id)",
            // version 2
            @"CREATE TABLE IF NOT EXISTS batches(id INTEGER PRIMARY KEY, product_id INTEGER NOT NULL REFERENCES products(id), line_id INTEGER,
                date TEXT NOT NULL, ref TEXT NOT NULL, cost_kg INTEGER NOT NULL, wholesale_kg INTEGER NOT NULL, retail_kg INTEGER NOT NULL,
                got_kg INTEGER NOT NULL, qty_kg INTEGER NOT NULL CHECK(qty_kg>=0))",
            @"CREATE TABLE IF NOT EXISTS line_batches(line_id INTEGER NOT NULL REFERENCES bill_lines(id), batch_id INTEGER NOT NULL REFERENCES batches(id),
                kg INTEGER NOT NULL, cost_kg INTEGER NOT NULL)",
            "CREATE TABLE IF NOT EXISTS held(id INTEGER PRIMARY KEY, made TEXT NOT NULL, label TEXT NOT NULL, user TEXT NOT NULL, data TEXT NOT NULL)",
            @"CREATE TABLE IF NOT EXISTS users(id INTEGER PRIMARY KEY, name TEXT NOT NULL COLLATE NOCASE UNIQUE, role TEXT NOT NULL, hash TEXT NOT NULL,
                active INTEGER NOT NULL DEFAULT 1)",
            "CREATE INDEX IF NOT EXISTS ix_batches ON batches(product_id)",
            "CREATE INDEX IF NOT EXISTS ix_lb ON line_batches(line_id)",
            "CREATE INDEX IF NOT EXISTS ix_lb2 ON line_batches(batch_id)",
            "CREATE INDEX IF NOT EXISTS ix_paybill ON payments(bill_id)"
        };

        /// <summary>Brings data from the first version forward. Nothing already entered is lost.</summary>
        void Upgrade2()
        {
            foreach (string c in new[] { "products ADD pack TEXT NOT NULL DEFAULT 'Bag'", "products ADD measure TEXT NOT NULL DEFAULT 'kg'", "products ADD can_loose INTEGER NOT NULL DEFAULT 1",
                "bills ADD bill_disc INTEGER NOT NULL DEFAULT 0", "bills ADD user TEXT NOT NULL DEFAULT ''", "bills ADD grn_no TEXT NOT NULL DEFAULT ''", "bills ADD ref_bill INTEGER NOT NULL DEFAULT 0",
                "bill_lines ADD extra INTEGER NOT NULL DEFAULT 0", "bill_lines ADD ref_line INTEGER NOT NULL DEFAULT 0", "bill_lines ADD wholesale_kg INTEGER NOT NULL DEFAULT 0",
                "bill_lines ADD retail_kg INTEGER NOT NULL DEFAULT 0", "payments ADD user TEXT NOT NULL DEFAULT ''" }) db.Exec("ALTER TABLE " + c);
            foreach (Row p in db.Query("SELECT * FROM products"))
            {
                long id = p.L("id");
                bool sold = db.One("SELECT l.id FROM bill_lines l JOIN bills b ON b.id=l.bill_id WHERE b.kind='S' AND l.product_id=? LIMIT 1", id) != null;
                if (p.D("stock_kg") == 0 && !sold) continue;
                long batch = db.Insert("INSERT INTO batches(product_id,date,ref,cost_kg,wholesale_kg,retail_kg,got_kg,qty_kg) VALUES(?,?,?,?,?,?,?,?)",
                    id, DateTime.Today, "Stock before the update", p.D("avg_cost"), p.D("wholesale_kg"), p.D("retail_kg"), p.D("stock_kg"), p.D("stock_kg"));
                db.Exec("INSERT INTO line_batches SELECT l.id,?,l.kg,l.cost_kg FROM bill_lines l JOIN bills b ON b.id=l.bill_id WHERE b.kind='S' AND l.product_id=?", batch, id);
            }
            int n = 0;
            foreach (Row b in db.Query("SELECT id FROM bills WHERE kind='P' ORDER BY date,id")) db.Exec("UPDATE bills SET grn_no=? WHERE id=?", "GRN" + (++n).ToString("00000"), b.L("id"));
            Set("next_grn", (n + 1).ToString()); Set("max_discount", "10");
        }

        void Seed()
        {
            string[,] s = { { "shop_name", "My Fertilizer Shop" }, { "shop_address", "" }, { "shop_phone", "" }, { "vat_registered", "0" },
                { "vat_no", "" }, { "vat_rate", "18" }, { "footer", "Thank you. Please check the goods before you leave." }, { "paper", "A4" }, { "next_bill", "1" } };
            for (int i = 0; i < s.GetLength(0); i++) Set(s[i, 0], s[i, 1]);
            SaveParty(new Party { Kind = "S", Name = "A. Baur & Co. (Pvt.) Ltd.", Phone = "011 473 2600", Address = "No. 05, Upper Chatham Street, Colombo 01", CreditDays = 60 });
            // Products and printed retail prices from supplier bill 400688529
            Item("3000000408", "T 750 25KG", 25, 187); Item("3000000276", "T 750 50KG", 50, 185);
            Item("3000000409", "U 709 25KG", 25, 242); Item("3000000521", "U 834 25KG", 25, 242);
            Item("3000000871", "T 1240 25KG", 25, 177); Item("3000000648", "UT 1625 25KG", 25, 272);
            Item("3000000407", "T 200 25KG", 25, 177); Item("3000000272", "T 200 50KG", 50, 175);
            Item("3000000337", "Baurs Special Cinnamon 25KG", 25, 172); Item("3000000351", "Baurs Special Betel 25KG", 25, 152);
        }
        void Item(string code, string name, decimal bag, decimal price)
        {
            SaveProduct(new Product { Code = code, Name = name, BagKg = bag, RetailKg = price, WholesaleKg = price, SupplierKg = price, SupplierDiscKg = 25, ReorderKg = bag * 10 }, false);
        }

        // ---------- settings ----------
        public string Get(string key)
        {
            Row r = db.One("SELECT value FROM settings WHERE key=?", key);
            return r == null ? "" : r.S("value");
        }
        public void Set(string key, string value) { db.Exec("INSERT OR REPLACE INTO settings(key,value) VALUES(?,?)", key, value ?? ""); }
        decimal Number(string key) { decimal v; return decimal.TryParse(Get(key), NumberStyles.Number, CultureInfo.InvariantCulture, out v) ? v : 0; }
        string Take(string counter, string prefix) { string n = Get(counter); Set(counter, (long.Parse(n) + 1).ToString()); return prefix + n.PadLeft(5, '0'); }
        public bool VatRegistered { get { return Get("vat_registered") == "1"; } }
        public decimal VatRate { get { return Number("vat_rate"); } }
        /// <summary>The most a cashier may take off the list price, in percent.</summary>
        public decimal MaxDiscount { get { return Number("max_discount"); } }

        // ---------- users ----------
        public List<User> Users() { return db.Query("SELECT id,name,role FROM users WHERE active=1 ORDER BY role,name").Select(r => new User { Id = r.L("id"), Name = r.S("name"), Role = r.S("role") }).ToList(); }
        static void CheckPassword(string p) { if (p.Length < 4) throw new ShopException("The password needs 4 or more letters or numbers."); }

        /// <summary>Makes the first admin and returns the recovery code to write down.</summary>
        public string FirstAdmin(string name, string password)
        {
            if (Users().Count > 0) throw new ShopException("There is already a user.");
            string code = Passwords.NewCode();
            db.Tx(() => { AddUser(name, "A", password); Set("recovery", Passwords.Hash(code)); });
            return code;
        }
        public void AddUser(string name, string role, string password)
        {
            AdminOnly();
            name = name.Trim();
            if (name == "") throw new ShopException("Enter the user name.");
            CheckPassword(password);
            Row old = db.One("SELECT id,active FROM users WHERE name=?", name);
            if (old != null && old.L("active") == 1) throw new ShopException("There is already a user called " + name + ".");
            if (old != null) db.Exec("UPDATE users SET active=1,role=?,hash=? WHERE id=?", role, Passwords.Hash(password), old.L("id"));
            else db.Insert("INSERT INTO users(name,role,hash) VALUES(?,?,?)", name, role, Passwords.Hash(password));
        }
        public User Login(string name, string password)
        {
            Row r = db.One("SELECT * FROM users WHERE name=? AND active=1", name.Trim());
            if (r == null || !Passwords.Matches(password, r.S("hash"))) throw new ShopException("The name or password is not correct.");
            return User = new User { Id = r.L("id"), Name = r.S("name"), Role = r.S("role") };
        }
        public void SetPassword(long userId, string password) { if (User == null || User.Id != userId) AdminOnly(); CheckPassword(password); db.Exec("UPDATE users SET hash=? WHERE id=?", Passwords.Hash(password), userId); }
        public void RemoveUser(User u)
        {
            AdminOnly();
            if (User != null && u.Id == User.Id) throw new ShopException("You cannot remove yourself while you are logged in.");
            db.Exec("UPDATE users SET active=0 WHERE id=?", u.Id);
        }
        /// <summary>Forgot password: the recovery code gives the first admin a new password. The code then changes.</summary>
        public string Recover(string code, string password)
        {
            if (!Passwords.Matches(code.Trim().ToUpperInvariant(), Get("recovery"))) throw new ShopException("The recovery code is not correct.");
            CheckPassword(password);
            string next = Passwords.NewCode();
            db.Tx(() =>
            {
                db.Exec("UPDATE users SET hash=? WHERE id=(SELECT id FROM users WHERE role='A' AND active=1 ORDER BY id LIMIT 1)", Passwords.Hash(password));
                Set("recovery", Passwords.Hash(next));
            });
            return next;
        }

        // ---------- products ----------
        public List<Product> Products(bool includeRemoved = false)
        {
            return db.Query("SELECT * FROM products" + (includeRemoved ? "" : " WHERE active=1") + " ORDER BY name").Select(ToProduct).ToList();
        }
        public Product GetProduct(long id)
        {
            Row r = db.One("SELECT * FROM products WHERE id=?", id);
            if (r == null) throw new ShopException("A product on this bill was removed from the shop.");
            return ToProduct(r);
        }

        static Product ToProduct(Row r)
        {
            return new Product { Id = r.L("id"), Code = r.S("code"), Name = r.S("name"), Pack = r.S("pack"), Measure = r.S("measure"), CanLoose = r.L("can_loose") == 1, BagKg = r.D("bag_kg"),
                RetailKg = r.D("retail_kg"), WholesaleKg = r.D("wholesale_kg"), SupplierKg = r.D("supplier_kg"), SupplierDiscKg = r.D("supplier_disc_kg"),
                StockKg = r.D("stock_kg"), AvgCost = r.D("avg_cost"), ReorderKg = r.D("reorder_kg"), Active = r.L("active") == 1 };
        }

        /// <summary>Saves the product. repriceStock also gives these selling prices to the stock already in the shop.</summary>
        public void SaveProduct(Product p, bool repriceStock)
        {
            AdminOnly();
            p.Name = p.Name.Trim();
            if (p.Name == "") throw new ShopException("Enter the product name.");
            if (p.BagKg <= 0) throw new ShopException("The size of one pack must be more than 0.");
            if (p.RetailKg < 0 || p.WholesaleKg < 0 || p.SupplierKg < 0 || p.SupplierDiscKg < 0 || p.ReorderKg < 0) throw new ShopException("Prices cannot be less than 0.");
            Row same = db.One("SELECT id FROM products WHERE name=? AND id<>?", p.Name, p.Id);
            if (same != null) throw new AlreadyInShopException(GetProduct(same.L("id")));
            db.Tx(() =>
            {
                if (p.Id == 0) p.Id = db.Insert("INSERT INTO products(code,name,bag_kg,retail_kg,wholesale_kg,supplier_kg,supplier_disc_kg) VALUES('',?,1,0,0,0,0)", p.Name);
                db.Exec("UPDATE products SET code=?,name=?,pack=?,measure=?,can_loose=?,bag_kg=?,retail_kg=?,wholesale_kg=?,supplier_kg=?,supplier_disc_kg=?,reorder_kg=?,active=? WHERE id=?",
                    p.Code.Trim(), p.Name, p.Pack, p.Measure, p.CanLoose, p.BagKg, p.RetailKg, p.WholesaleKg, p.SupplierKg, p.SupplierDiscKg, p.ReorderKg, p.Active, p.Id);
                if (repriceStock) db.Exec("UPDATE batches SET wholesale_kg=?, retail_kg=? WHERE product_id=? AND qty_kg>0", p.WholesaleKg, p.RetailKg, p.Id);
            });
        }

        /// <summary>Takes a product off the lists. Old bills keep its name.</summary>
        public void RemoveProduct(Product p)
        {
            AdminOnly();
            if (GetProduct(p.Id).StockKg > 0) throw new ShopException(p.Name + " still has stock. Use Take out first, then remove it.");
            db.Tx(() =>
            {
                if (db.One("SELECT id FROM bill_lines WHERE product_id=? LIMIT 1", p.Id) == null)
                {
                    db.Exec("DELETE FROM stock_moves WHERE product_id=?", p.Id); db.Exec("DELETE FROM batches WHERE product_id=?", p.Id); db.Exec("DELETE FROM products WHERE id=?", p.Id);
                }
                else db.Exec("UPDATE products SET active=0 WHERE id=?", p.Id);
            });
        }

        // ---------- stock ----------
        /// <summary>The different selling prices now in the shop for a product, oldest stock first.</summary>
        public List<PriceGroup> Prices(long productId)
        {
            return db.Query(@"SELECT wholesale_kg, retail_kg, SUM(qty_kg) kg, MIN(date) date, CAST(ROUND(SUM(qty_kg*1.0*cost_kg)/SUM(qty_kg)) AS INTEGER) cost
                    FROM batches WHERE product_id=? AND qty_kg>0 GROUP BY wholesale_kg,retail_kg ORDER BY MIN(date),MIN(id)", productId)
                .Select(r => new PriceGroup { WholesaleKg = r.D("wholesale_kg"), RetailKg = r.D("retail_kg"), Kg = r.D("kg"), CostKg = r.D("cost"), Date = r.Date("date") }).ToList();
        }

        /// <summary>Every delivery that still has stock, oldest first.</summary>
        public List<StockBatch> Batches(long productId)
        {
            return db.Query("SELECT * FROM batches WHERE product_id=? AND qty_kg>0 ORDER BY date,id", productId)
                .Select(r => new StockBatch { Id = r.L("id"), Date = r.Date("date"), From = r.S("ref"), Kg = r.D("qty_kg"), CostKg = r.D("cost_kg"), WholesaleKg = r.D("wholesale_kg"), RetailKg = r.D("retail_kg") }).ToList();
        }
        /// <summary>Changes the selling price of one delivery only. Other stock keeps its price.</summary>
        public void SetBatchPrice(long batchId, decimal wholesaleKg, decimal retailKg)
        {
            AdminOnly();
            if (wholesaleKg <= 0 || retailKg <= 0) throw new ShopException("Prices must be more than 0.");
            db.Exec("UPDATE batches SET wholesale_kg=?, retail_kg=? WHERE id=?", wholesaleKg, retailKg, batchId);
        }

        /// <summary>Restock: goods come in with their own cost and selling prices.</summary>
        public void Restock(long productId, decimal kg, decimal costKg, decimal wholesaleKg, decimal retailKg, string reason)
        {
            AdminOnly();
            if (kg <= 0) throw new ShopException("Enter how much stock came in.");
            if (costKg <= 0) throw new ShopException("Enter what one cost you, so the profit is right.");
            if (wholesaleKg <= 0 || retailKg <= 0) throw new ShopException("Enter the selling prices.");
            db.Tx(() => { AddBatch(productId, 0, DateTime.Today, reason, kg, costKg, wholesaleKg, retailKg); Log(productId, kg, reason, DateTime.Today, 0); });
        }

        public void TakeOut(long productId, PriceGroup from, decimal kg, string reason)
        {
            AdminOnly();
            if (kg <= 0) throw new ShopException("Enter how much to take out.");
            db.Tx(() => { TakeFrom(GetProduct(productId), from, kg); Log(productId, -kg, reason, DateTime.Today, 0); });
        }

        long AddBatch(long productId, long lineId, DateTime date, string reference, decimal kg, decimal cost, decimal wholesale, decimal retail)
        {
            long id = db.Insert("INSERT INTO batches(product_id,line_id,date,ref,cost_kg,wholesale_kg,retail_kg,got_kg,qty_kg) VALUES(?,?,?,?,?,?,?,?,?)",
                productId, lineId == 0 ? null : (object)lineId, date, reference, cost, wholesale, retail, kg, kg);
            db.Exec("UPDATE products SET wholesale_kg=?, retail_kg=?, active=1 WHERE id=?", wholesale, retail, productId);
            Sync(productId);
            return id;
        }

        sealed class Part { public long Batch; public decimal Kg, Cost; }

        /// <summary>Takes stock from the oldest goods first. "price" limits it to stock sold at that price.</summary>
        List<Part> TakeFrom(Product p, PriceGroup price, decimal kg)
        {
            var parts = new List<Part>();
            decimal need = kg;
            foreach (Row r in db.Query("SELECT * FROM batches WHERE product_id=? AND qty_kg>0 ORDER BY date,id", p.Id))
            {
                if (need == 0) break;
                if (price != null && (r.D("wholesale_kg") != price.WholesaleKg || r.D("retail_kg") != price.RetailKg)) continue;
                decimal t = Math.Min(need, r.D("qty_kg"));
                db.Exec("UPDATE batches SET qty_kg=qty_kg-? WHERE id=?", t, r.L("id"));
                parts.Add(new Part { Batch = r.L("id"), Kg = t, Cost = r.D("cost_kg") });
                need -= t;
            }
            if (need > 0) throw new ShopException("Not enough " + p.Name + (price != null ? " at this price" : "") + ". You have " + p.Count(kg - need) + ".");
            Sync(p.Id);
            return parts;
        }

        /// <summary>Product stock and average cost always come from the batches.</summary>
        void Sync(long productId)
        {
            Row r = db.One("SELECT IFNULL(SUM(qty_kg),0) kg, CAST(ROUND(SUM(qty_kg*1.0*cost_kg)/NULLIF(SUM(qty_kg),0)) AS INTEGER) cost FROM batches WHERE product_id=?", productId);
            db.Exec("UPDATE products SET stock_kg=? WHERE id=?", r.D("kg"), productId);
            if (!r.IsNull("cost")) db.Exec("UPDATE products SET avg_cost=? WHERE id=?", r.D("cost"), productId);
        }
        void Log(long productId, decimal kg, string reason, DateTime date, long billId)
        {
            db.Exec("INSERT INTO stock_moves(product_id,date,kg,reason,bill_id) VALUES(?,?,?,?,?)", productId, date, kg, reason, billId == 0 ? null : (object)billId);
        }
        public List<Row> StockMoves(long productId) { return db.Query("SELECT * FROM stock_moves WHERE product_id=? ORDER BY id DESC LIMIT 300", productId); }

        // ---------- backup ----------
        public void BackupTo(string file)
        {
            // Nothing is being written between commands, so a plain copy is a complete copy.
            using (var src = new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var dst = new FileStream(file, FileMode.Create, FileAccess.Write)) src.CopyTo(dst);
        }

        public void RestoreFrom(string file)
        {
            AdminOnly();
            // Check the chosen file before touching the current data.
            string temp = FilePath + ".restore";
            File.Copy(file, temp, true);
            try
            {
                using (var t = new Db(temp))
                {
                    if (t.One("PRAGMA integrity_check").S("integrity_check") != "ok") throw new ShopException("That backup file is damaged.");
                    if (t.One("PRAGMA user_version").L("user_version") > Version) throw new ShopException("That backup was made by a newer version of the program.");
                    t.One("SELECT COUNT(*) n FROM bills"); t.One("SELECT COUNT(*) n FROM products");
                }
            }
            catch (InvalidOperationException) { File.Delete(temp); throw new ShopException("That file is not a backup from this program."); }
            catch (ShopException) { File.Delete(temp); throw; }
            db.Dispose();
            try
            {
                File.Copy(FilePath, FilePath + ".before-restore", true);
                File.Copy(temp, FilePath, true);
                File.Delete(temp);
            }
            finally { Open(); }
        }

        public void Dispose() { db.Dispose(); }
    }
}
