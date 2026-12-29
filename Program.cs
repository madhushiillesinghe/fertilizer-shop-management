using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using FertilizerShop.Core;
using FertilizerShop.UI;

namespace FertilizerShop
{
    static class Program
    {
        public static string DataFolder { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FertilizerShop"); } }
        public static string BackupFolder { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "FertilizerShop Backups"); } }

        [STAThread]
        static void Main()
        {
            bool first;
            using (new Mutex(true, "FertilizerShop.SingleCopy", out first))
            {
                if (!first) { MessageBox.Show("The program is already open.", "Fertilizer Shop"); return; }
                Culture();
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.ThreadException += (s, e) => { Log(e.Exception); MessageBox.Show(e.Exception.Message, "Problem", MessageBoxButtons.OK, MessageBoxIcon.Error); };
                try
                {
                    Directory.CreateDirectory(DataFolder);
                    using (var shop = new Shop(Path.Combine(DataFolder, "shop.db")))
                    {
                        bool again;
                        do
                        {
                            again = false;
                            using (var l = new LoginForm(shop)) if (l.ShowDialog() != DialogResult.OK) break;
                            using (var m = new MainForm(shop) { WindowState = FormWindowState.Maximized }) { Application.Run(m); again = m.ChangeUser; }
                            shop.User = null;
                        } while (again);
                        DailyBackup(shop);
                    }
                }
                catch (Exception e) { Log(e); MessageBox.Show("The program had to stop.\n\n" + e.Message, "Problem", MessageBoxButtons.OK, MessageBoxIcon.Error); }
            }
        }

        /// <summary>Same number and date style on every PC, whatever the Windows region is.</summary>
        public static void Culture()
        {
            CultureInfo c = new CultureInfo("en-GB");
            c.DateTimeFormat.AbbreviatedMonthNames = CultureInfo.InvariantCulture.DateTimeFormat.AbbreviatedMonthNames;
            CultureInfo.DefaultThreadCurrentCulture = c;
            Thread.CurrentThread.CurrentCulture = c;
        }

        /// <summary>One backup for each day, made when the program closes. The last 30 are kept.</summary>
        static void DailyBackup(Shop shop)
        {
            Directory.CreateDirectory(BackupFolder);
            shop.BackupTo(Path.Combine(BackupFolder, "shop-" + DateTime.Today.ToString("yyyy-MM-dd") + ".db"));
            foreach (string f in Directory.GetFiles(BackupFolder, "shop-????-??-??.db").OrderByDescending(x => x).Skip(30)) File.Delete(f);
        }

        public static void Log(Exception e)
        {
            try { File.AppendAllText(Path.Combine(DataFolder, "errors.txt"), DateTime.Now + "\r\n" + e + "\r\n\r\n"); } catch (IOException) { }
        }
    }
}
