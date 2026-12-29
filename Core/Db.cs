using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace FertilizerShop.Core
{
    /// <summary>
    /// Small SQLite wrapper. Uses winsqlite3.dll, which is part of Windows 10 and 11,
    /// so the shop PC needs no database installation and no NuGet packages.
    /// Every decimal is stored as a whole number multiplied by 100,000 so money never loses cents.
    /// </summary>
    public sealed class Db : IDisposable
    {
        public const decimal Scale = 100000m;
        const string Lib = "winsqlite3";
        IntPtr handle;
        int txDepth;

        [DllImport(Lib)] static extern int sqlite3_open_v2(byte[] file, out IntPtr db, int flags, IntPtr vfs);
        [DllImport(Lib)] static extern int sqlite3_close(IntPtr db);
        [DllImport(Lib)] static extern IntPtr sqlite3_errmsg16(IntPtr db);
        [DllImport(Lib, CharSet = CharSet.Unicode)] static extern int sqlite3_prepare16_v2(IntPtr db, string sql, int bytes, out IntPtr stmt, IntPtr tail);
        [DllImport(Lib)] static extern int sqlite3_step(IntPtr stmt);
        [DllImport(Lib)] static extern int sqlite3_finalize(IntPtr stmt);
        [DllImport(Lib)] static extern int sqlite3_bind_int64(IntPtr stmt, int i, long v);
        [DllImport(Lib)] static extern int sqlite3_bind_null(IntPtr stmt, int i);
        [DllImport(Lib, CharSet = CharSet.Unicode)] static extern int sqlite3_bind_text16(IntPtr stmt, int i, string v, int bytes, IntPtr free);
        [DllImport(Lib)] static extern int sqlite3_column_count(IntPtr stmt);
        [DllImport(Lib)] static extern IntPtr sqlite3_column_name16(IntPtr stmt, int i);
        [DllImport(Lib)] static extern int sqlite3_column_type(IntPtr stmt, int i);
        [DllImport(Lib)] static extern long sqlite3_column_int64(IntPtr stmt, int i);
        [DllImport(Lib)] static extern IntPtr sqlite3_column_text16(IntPtr stmt, int i);
        [DllImport(Lib)] static extern long sqlite3_last_insert_rowid(IntPtr db);
        [DllImport(Lib)] static extern int sqlite3_busy_timeout(IntPtr db, int ms);

        public Db(string path)
        {
            int rc = sqlite3_open_v2(Encoding.UTF8.GetBytes(path + "\0"), out handle, 2 | 4, IntPtr.Zero);
            if (rc != 0)
            {
                sqlite3_close(handle);
                handle = IntPtr.Zero;
                throw new InvalidOperationException("Cannot open the data file: " + path);
            }
            sqlite3_busy_timeout(handle, 5000);
            Exec("PRAGMA foreign_keys=ON");
        }

        IntPtr Prepare(string sql, object[] args)
        {
            IntPtr st;
            if (sqlite3_prepare16_v2(handle, sql, -1, out st, IntPtr.Zero) != 0) throw Error();
            for (int i = 0; i < args.Length; i++)
            {
                object a = args[i];
                int rc;
                if (a == null) rc = sqlite3_bind_null(st, i + 1);
                else if (a is decimal) rc = sqlite3_bind_int64(st, i + 1, ToRaw((decimal)a));
                else if (a is DateTime) rc = BindText(st, i + 1, ((DateTime)a).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                else if (a is string) rc = BindText(st, i + 1, (string)a);
                else rc = sqlite3_bind_int64(st, i + 1, Convert.ToInt64(a));
                if (rc != 0) { Exception e = Error(); sqlite3_finalize(st); throw e; }
            }
            return st;
        }

        static int BindText(IntPtr st, int i, string v)
        {
            return sqlite3_bind_text16(st, i, v, v.Length * 2, new IntPtr(-1));
        }

        public static long ToRaw(decimal d)
        {
            return (long)Math.Round(d * Scale, 0, MidpointRounding.AwayFromZero);
        }

        Exception Error()
        {
            return new InvalidOperationException("Database: " + Marshal.PtrToStringUni(sqlite3_errmsg16(handle)));
        }

        public List<Row> Query(string sql, params object[] args)
        {
            IntPtr st = Prepare(sql, args);
            var rows = new List<Row>();
            try
            {
                int rc, n = sqlite3_column_count(st);
                while ((rc = sqlite3_step(st)) == 100)
                {
                    var r = new Row();
                    for (int i = 0; i < n; i++)
                    {
                        int type = sqlite3_column_type(st, i);
                        object v = type == 5 ? null : type == 1 ? (object)sqlite3_column_int64(st, i)
                                 : Marshal.PtrToStringUni(sqlite3_column_text16(st, i));
                        r.Set(Marshal.PtrToStringUni(sqlite3_column_name16(st, i)), v);
                    }
                    rows.Add(r);
                }
                if (rc != 101) throw Error();
            }
            finally { sqlite3_finalize(st); }
            return rows;
        }

        public void Exec(string sql, params object[] args) { Query(sql, args); }

        public long Insert(string sql, params object[] args)
        {
            Query(sql, args);
            return sqlite3_last_insert_rowid(handle);
        }

        public Row One(string sql, params object[] args)
        {
            List<Row> r = Query(sql, args);
            return r.Count == 0 ? null : r[0];
        }

        /// <summary>Runs the work completely or not at all.</summary>
        public void Tx(Action work)
        {
            if (txDepth > 0) { work(); return; }
            Exec("BEGIN IMMEDIATE");
            txDepth++;
            try { work(); Exec("COMMIT"); }
            catch
            {
                try { Exec("ROLLBACK"); } catch (InvalidOperationException) { }
                throw;
            }
            finally { txDepth--; }
        }

        public void Dispose()
        {
            if (handle != IntPtr.Zero) sqlite3_close(handle);
            handle = IntPtr.Zero;
        }
    }

    public sealed class Row
    {
        readonly Dictionary<string, object> d = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        internal void Set(string n, object v) { d[n] = v; }
        public bool IsNull(string n) { return d[n] == null; }
        public string S(string n) { return d[n] == null ? "" : d[n].ToString(); }
        public long L(string n) { return d[n] == null ? 0 : Convert.ToInt64(d[n]); }
        public decimal D(string n) { return d[n] == null ? 0m : Convert.ToInt64(d[n]) / Db.Scale; }
        public DateTime Date(string n) { return DateTime.ParseExact(S(n), "yyyy-MM-dd", CultureInfo.InvariantCulture); }
    }
}
