# Fertilizer Shop, version 2

Offline billing, stock and supplier program for a wholesale and retail fertilizer shop.
Written in C# (Windows Forms, .NET Framework 4.8). It needs no internet, no database server and no NuGet packages.

## Run it
Use Windows 10 or 11. Keep the files of the `Ready to run` folder together and open `FertilizerShop.exe`.
The first start asks you to make the admin login and shows a recovery code. Write the code on paper.

## Update from version 1
Close the old program and replace the `Ready to run` folder. Your data stays.
A copy of the old data is kept as `shop.db.before-update`.

## Change it
Open `Source code\FertilizerShop.sln` in Visual Studio 2019 or later, with the ".NET desktop development" workload. Press F5.

| Folder | What is in it |
|---|---|
| Core | `Shop.cs` (products, stock, users), `Shop.Bills.cs` (sales, returns, holds, GRN), `Shop.Money.cs` (customers, payments, reports), `BillMath.cs`, `Db.cs` |
| Pages | Screens and small windows |
| UI | Colours and controls (`Theme.cs`), graphs, login, main window |
| Printing | Bills, GRN, statements and reports |

## Who can do what
- Admin: everything.
- Cashier: sell, hold bills, print, see stock without cost, add customers and receive their payments.
- A cashier can give discount up to the limit in Settings (10% at first).

The login keeps staff out of the wrong screens. It does not encrypt the data file, so also use a Windows password on the PC.

## How it works
- Restock at a new price: old and new stock keep their own price and cost. At the sale a window asks which price to use.
- Stock, Edit: when the price changes, choose if the old stock keeps its old price or gets the new one.
- Stock, Prices: see every delivery and change the price of one delivery only.
- Correct GRN: change a saved GRN. Stock, supplier balance and the cost of goods already sold are corrected too.
- Real cost of a pack = (value - discount + VAT) / packs. If the shop is VAT registered, VAT is left out.
- A cheque counts as paid when it is entered. If you mark it returned, the amount goes back onto the account.
- Held bills do not keep stock aside.

## Keys
F1 to F11 open the screens. F9 saves. Ctrl+H holds a bill. Enter adds a line.

## Your data
- Data: `%LocalAppData%\FertilizerShop\shop.db`
- Daily backups: `Documents\FertilizerShop Backups`
- If something goes wrong, details are in `%LocalAppData%\FertilizerShop\errors.txt`
