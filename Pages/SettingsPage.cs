using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using FertilizerShop.Core;
using FertilizerShop.UI;

namespace FertilizerShop.Pages
{
    public class SettingsPage : PageBase
    {
        readonly TextBox name = new TextBox { MaxLength = 60 }, addr = new TextBox { MaxLength = 120 }, phone = new TextBox { MaxLength = 60 }, vatNo = new TextBox { MaxLength = 40 }, footer = new TextBox { MaxLength = 120 };
        readonly NumBox rate = new NumBox(), maxDisc = new NumBox();
        readonly Choice paper = new Choice("A4", "A5");
        readonly CheckBox reg = new CheckBox { Text = "My shop is VAT registered (show VAT on my bills)", AutoSize = false, Size = new Size(420, 28) };
        public SettingsPage(MainForm m) : base(m, "Settings")
        {
            var left = new Sheet { Dock = DockStyle.Left, Width = 504, Padding = new Padding(24, 18, 12, 12) };
            var f = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true };
            f.Controls.AddRange(new Control[] { H("Your shop, as printed on bills"), new Field("Shop name *", name, 420), new Field("Address", addr, 420), new Field("Phone", phone, 204), new Field("Bill paper", paper, 204),
                new Field("Message at the end of the bill", footer, 420), reg, new Field("VAT %", rate, 204), new Field("Your VAT number", vatNo, 204), new Field("Most discount a cashier can give, %", maxDisc, 420), Act("Save settings", Btn.Look.Main, Save) });
            Theme.Dock(left, f);
            var right = new Sheet { Dock = DockStyle.Fill, Padding = new Padding(24, 18, 12, 12) };
            var g = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true };
            g.Controls.AddRange(new Control[] { H("Backup"), P("A backup is made each day when you close the program. The last 30 are kept in Documents, in the folder FertilizerShop Backups. Copy one to a USB drive every week."),
                Space(Act("Back up to USB or folder", Btn.Look.Main, Backup)), Space(Act("Open backup folder", Btn.Look.Plain, () => { Directory.CreateDirectory(Program.BackupFolder); Process.Start(Program.BackupFolder); })),
                Space(Act("Restore a backup", Btn.Look.Danger, Restore)) });
            Theme.Dock(right, g);
            Theme.Dock(Content, left, Lay.Gap(14, DockStyle.Left), right);
        }
        static Label H(string t) { return new Txt(t, 11.5f, true) { AutoSize = false, Size = new Size(420, 32) }; }
        static Label P(string t) { return new Txt(t, 9.75f, false, Theme.Muted) { MaximumSize = new Size(330, 0), Margin = new Padding(0, 0, 0, 16) }; }
        static Btn Space(Btn b) { b.Margin = new Padding(0, 0, 0, 10); b.Width = 220; return b; }
        public override void Reload()
        {
            name.Text = Shop.Get("shop_name"); addr.Text = Shop.Get("shop_address"); phone.Text = Shop.Get("shop_phone"); vatNo.Text = Shop.Get("vat_no"); footer.Text = Shop.Get("footer");
            rate.Value = Shop.VatRate; maxDisc.Text = Shop.MaxDiscount.ToString("0.##"); reg.Checked = Shop.VatRegistered; paper.SelectedItem = Shop.Get("paper") == "A5" ? "A5" : "A4";
        }
        void Save()
        {
            if (name.Text.Trim() == "") throw new ShopException("Enter the shop name.");
            rate.Check("VAT %");
            maxDisc.Check("Cashier discount"); if (maxDisc.Value < 0 || maxDisc.Value > 100) throw new ShopException("Cashier discount must be between 0 and 100.");
            if (rate.Value < 0 || rate.Value > 100) throw new ShopException("VAT % must be between 0 and 100.");
            Shop.Set("shop_name", name.Text.Trim()); Shop.Set("shop_address", addr.Text.Trim()); Shop.Set("shop_phone", phone.Text.Trim()); Shop.Set("vat_no", vatNo.Text.Trim()); Shop.Set("footer", footer.Text.Trim());
            Shop.Set("vat_rate", rate.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)); Shop.Set("max_discount", maxDisc.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)); Shop.Set("vat_registered", reg.Checked ? "1" : "0"); Shop.Set("paper", paper.Text);
            Main.RefreshShopName(); Main.Say("Settings saved");
        }
        void Backup()
        {
            using (var d = new SaveFileDialog { Filter = "Shop backup (*.db)|*.db", FileName = "shop-backup-" + DateTime.Now.ToString("yyyy-MM-dd-HHmm") + ".db" })
                if (d.ShowDialog(this) == DialogResult.OK) { Shop.BackupTo(d.FileName); Main.Say("Backup saved"); }
        }
        void Restore()
        {
            using (var d = new OpenFileDialog { Filter = "Shop backup (*.db)|*.db" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                if (!Theme.Ask(this, "Replace everything in the program with " + Path.GetFileName(d.FileName) + "?\n\nBills entered after that backup will be gone. The present data is kept beside it as shop.db.before-restore.", "Restore a backup")) return;
                Shop.RestoreFrom(d.FileName);
                MessageBox.Show(this, "The backup is restored. Please log in again.", "Restore a backup");
                Main.LogOut();
            }
        }
    }
}
