#if DEBUG
using System.IO;
using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using Satchel.Core;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels;
using Satchel.ViewModels.Dialogs;

namespace Satchel;

/// <summary>Version 1.4.1 checks: the Money ledger — entry, learning, baskets, transfers, budgets, loans, balance checks, CSV, privacy, every section.</summary>
internal static partial class DebugAutomation
{
    private static async Task MoneyTestAsync(MainWindow window, MainWindowViewModel vm, string dir)
    {
        _fails = 0;
        var log = new System.Text.StringBuilder();
        var store = App.Services.GetRequiredService<Data.DataStore>();
        var settings = App.Services.GetRequiredService<SettingsService>();
        var dialogs = App.Services.GetRequiredService<DialogService>();
        var ledger = App.Services.GetRequiredService<Ledger>();
        var privacy = App.Services.GetRequiredService<PrivacyService>();
        var shell = vm.Shell!;
        settings.Current.Currency = "EUR";
        settings.Current.ShowPrivate = false;
        window.WindowState = WindowState.Normal;
        window.Width = 1440;
        window.Height = 900;

        async Task<T?> WaitDialog<T>() where T : DialogViewModel
        {
            for (int i = 0; i < 40; i++)
            {
                if (dialogs.Dialogs.OfType<T>().LastOrDefault(d => !d.IsClosing) is { } d) return d;
                await Task.Delay(100);
            }
            return null;
        }

        // The page reloads the ledger after each change; on a busy database (startup backups, feeds) that can lag, so wait for it.
        async Task<LedgerData> Settle(MoneyViewModel p, Func<LedgerData, bool> done)
        {
            for (int i = 0; i < 60; i++)
            {
                await p.ReloadAsync();
                if (p.Data is { } d && done(d)) return d;
                await Task.Delay(150);
            }
            return p.Data!;
        }

        // --- pure logic: the shorthand and amounts ---
        log.AppendLine("== Shorthand and amounts ==");
        foreach (var (text, item, qty, amount, group) in new (string, string?, decimal, decimal?, string?)[]
                 {
                     ("chips 1.85", "chips", 1, 1.85m, null), ("2x cigarettes 7.20", "cigarettes", 2, 7.20m, null), ("3 beer 5,40", "beer", 3, 5.40m, null),
                     ("chips 1.85 #junk", "chips", 1, 1.85m, "junk"), ("others - 2 packs of cigarettes 7.2", "cigarettes", 2, 7.2m, "others"),
                     ("chips - junk - 1 - 1.85", "chips", 1, 1.85m, "junk"), ("2x cigarettes @3.60", "cigarettes", 2, 7.20m, null), ("3 beer 2.50 each #drinks", "beer", 3, 7.50m, "drinks"),
                     ("cola 500 ml 2.10", "cola 500 ml", 1, 2.10m, null)
                 })
        {
            var p = QuickLine.Parse(text);
            Check(log, p.ItemName == item && p.Quantity == qty && p.Amount == amount && p.Group == group, $"“{text}” → {p.Describe(a => a.ToString("0.00"))}");
        }
        foreach (var (text, expected) in new (string, decimal?)[] { ("12,50", 12.5m), ("12.50", 12.5m), ("€ 1 234,56", 1234.56m), ("1,234.56", 1234.56m), ("1.234.567", 1234567m), ("-7", -7m), ("abc", null) })
            Check(log, Amounts.Parse(text) == expected, $"amount “{text}” → {Amounts.Parse(text)?.ToString() ?? "nothing"}");

        // --- first open: the starting categories and accounts ---
        log.AppendLine("== First open ==");
        shell.NavigateTo("Money");
        // Wait for the first load (it can lag behind startup work), and note how long it took.
        var opened = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < 100 && shell.GetPage<MoneyViewModel>("Money")?.Data == null; i++) await Task.Delay(100);
        log.AppendLine($"  (the ledger loaded in {opened.ElapsedMilliseconds} ms)");
        await Task.Delay(600);
        var page = shell.GetPage<MoneyViewModel>("Money")!;
        var data = page.Data!;
        Check(log, data.Categories.Count >= 20 && data.Accounts.Count == 3 && data.Rules.Count > 50, $"seeded: {data.Categories.Count} categories, {data.Accounts.Count} accounts, {data.Rules.Count} keyword rules");
        Check(log, page.Current?.Key == "Overview", $"opens on {page.Current?.Key}");
        Capture(window, Path.Combine(dir, "money-0-empty.png"));
        var cash = data.Accounts.First(a => a.Name == "Cash");
        var card = data.Accounts.First(a => a.Name == "Bank card");
        var savings = data.Accounts.First(a => a.Name == "Savings");
        card.Opening = 1500;
        card.OpeningDate = DateTime.Today.AddMonths(-3);
        cash.Opening = 120;
        cash.OpeningDate = card.OpeningDate;
        await ledger.SaveAsync(card);
        await ledger.SaveAsync(cash);
        int Cat(string name) => data.FindCategory(name)!.Id;

        // --- three months of a ledger (through the same path the dialogs use) ---
        var ms = DateTime.Today.Day >= 1 ? new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1) : DateTime.Today;
        var drafts = new List<EntryDraft>();
        for (int m = 2; m >= 0; m--)
        {
            var start = ms.AddMonths(-m);
            drafts.Add(new EntryDraft { Date = start.AddDays(0), Amount = 2400, Direction = EntryDirection.Income, PayeeName = "Northwind Ltd", Note = "Salary", AccountId = card.Id });
            drafts.Add(new EntryDraft { Date = start.AddDays(1), Amount = 650, PayeeName = "Landlord", CategoryId = Cat("Home"), AccountId = card.Id, Note = "Rent" });
            for (int w = 0; w < 4; w++)
            {
                var d = start.AddDays(2 + w * 7);
                if (d > DateTime.Today) break;
                drafts.Add(new EntryDraft { Date = d, Amount = 42.30m + w * 3 + m, PayeeName = "Lidl", AccountId = card.Id });
                drafts.Add(new EntryDraft { Date = d.AddDays(1), Amount = 3.20m, PayeeName = "Corner Café", ItemName = "coffee", AccountId = cash.Id });
                drafts.Add(new EntryDraft { Date = d.AddDays(2), Amount = 1.60m, ItemName = "bus ticket", CategoryId = Cat("Transport"), AccountId = cash.Id });
            }
            if (start.AddDays(20) <= DateTime.Today)
                drafts.Add(new EntryDraft { Date = start.AddDays(20), Amount = 89.99m, PayeeName = "eMAG", Note = "headphones", AccountId = card.Id });
        }
        drafts.Add(new EntryDraft { Date = DateTime.Today, Amount = 30, PayeeName = "Steam", Note = "game", AccountId = card.Id });
        drafts.Add(new EntryDraft { Date = DateTime.Today.AddDays(-1), Amount = 55, PayeeName = "Steam", Direction = EntryDirection.Income, CategoryId = Cat("Entertainment"), Note = "sold a game", AccountId = card.Id });
        await ledger.AddAsync(drafts);
        await page.ReloadAsync();
        data = page.Data!;
        var lidl = data.FindPayee("Lidl");
        var coffee = data.FindItem("coffee");
        Check(log, data.Entries.Count == drafts.Count, $"{data.Entries.Count} entries saved");
        Check(log, lidl?.DefaultCategoryId == Cat("Groceries") && data.Entries.Where(e => e.PayeeId == lidl.Id).All(e => e.CategoryId == Cat("Groceries")),
            $"“Lidl” filed under {data.CategoryName(lidl?.DefaultCategoryId)} by its keyword rule, and remembered");
        Check(log, data.FindPayee("Corner Café")?.DefaultCategoryId == Cat("Eating out"), $"“Corner Café” → {data.CategoryName(data.FindPayee("Corner Café")?.DefaultCategoryId)} (keyword “cafe” matches “café”? {(data.FindPayee("Corner Café")?.DefaultCategoryId == Cat("Eating out") ? "yes" : "no — uncategorised")})");
        Check(log, coffee?.LastPrice == 3.20m && coffee.UseCount >= 3, $"item “coffee”: {coffee?.LastPrice} each, bought {coffee?.UseCount} times");
        Check(log, data.FindPayee("Steam")?.DefaultCategoryId == Cat("Entertainment"), $"“Steam” → {data.CategoryName(data.FindPayee("Steam")?.DefaultCategoryId)}");

        // --- the entry dialog: suggestions and learning ---
        log.AppendLine("== Entry dialog ==");
        page.Show("Overview");
        _ = page.AddEntryCommand.ExecuteAsync(null);
        var entry = await WaitDialog<EntryDialogViewModel>();
        if (entry != null)
        {
            entry.PickCategoryCommand.Execute(entry.CategoryChips.First(c => c.Title == "Groceries"));
            Check(log, entry.PayeeChips.FirstOrDefault()?.Title == "Lidl", $"Groceries picked: payees offered {string.Join(", ", entry.PayeeChips.Select(p => p.Title))}");
            entry.PickPayeeCommand.Execute(entry.PayeeChips.First());
            Check(log, entry.Amount is > 0 && entry.Account?.Id == card.Id, $"Lidl picked: amount {entry.AmountText}, account {entry.Account?.Name}, amount chips {string.Join(" ", entry.AmountChips.Select(a => a.Title))}");
            entry.ShowMore = true;
            entry.Item = "cof";
            await Task.Delay(300);
            Capture(window, Path.Combine(dir, "money-dialog-entry.png"));
            entry.AmountText = "12.5";
            entry.Item = "";
            await entry.SaveAndNewCommand.ExecuteAsync(null);
            Check(log, entry.SavedCount == 1 && entry.AmountText == "" && entry.Category?.Title == "Groceries", $"save and add another: {entry.SavedText}; category kept ({entry.Category?.Title})");
            entry.Category = null;
            entry.ShowMore = true;
            entry.PickItemCommand.Execute(entry.ItemChips.FirstOrDefault(i => i.Title == "coffee") ?? new ChipItem("coffee", data.FindItem("coffee")));
            entry.QuantityText = "2";
            Check(log, entry.AmountText == "6.40" && entry.Category?.Title == "Eating out", $"coffee × 2 → {entry.AmountText} in {entry.Category?.Title} (price and group from the item)");
            await entry.SaveCommand.ExecuteAsync(null);
        }
        else Check(log, false, "the entry dialog didn't open");
        data = await Settle(page, d => d.Entries.Any(e => e.ItemName == "coffee" && e.Quantity == 2));
        Check(log, data.Entries.Any(e => e.ItemName == "coffee" && e.Quantity == 2 && e.Amount == 6.40m), "coffee × 2 saved");

        // --- a basket: typed lines, a new group, a receipt total ---
        log.AppendLine("== Basket ==");
        _ = page.BasketCommand.ExecuteAsync(null);
        var basket = await WaitDialog<BasketDialogViewModel>();
        if (basket != null)
        {
            basket.PickGroupCommand.Execute(basket.GroupChips.First(g => g.Title == "Groceries"));
            basket.Item = "milk";
            basket.AmountText = "1.29";
            basket.CountText = "2";
            basket.AmountText = "2.58";
            basket.AddCommand.Execute(null);
            basket.Mode = "type";
            basket.Line = "3 beer 1.20 each #drinks";
            Check(log, basket.Preview.Contains("3 × beer") && basket.Preview.Contains("[drinks]"), $"preview: {basket.Preview}");
            basket.AddTypedCommand.Execute(null);
            basket.Line = "chips 1,85";
            basket.AddTypedCommand.Execute(null);
            basket.Shop = "Lidl";
            basket.ReceiptText = "15";
            await Task.Delay(300);
            Check(log, basket.Lines.Count == 3 && basket.RemainderText.Contains("6.97") || basket.RemainderText.Contains("6,97"), $"basket: {string.Join(" · ", basket.Lines.Select(l => l.Text + " " + l.AmountText))}; {basket.RemainderText}");
            Capture(window, Path.Combine(dir, "money-dialog-basket.png"));
            basket.SaveCommand.Execute(null);
        }
        else Check(log, false, "the basket didn't open");
        data = await Settle(page, d => d.FindCategory("Drinks") != null && d.Entries.Count(e => e.BatchId.Length > 0) >= 4);
        var drinks = data.FindCategory("Drinks");
        var batch = data.Entries.Where(e => e.BatchId.Length > 0 && e.Date == DateTime.Today).ToList();
        Check(log, drinks != null && batch.Count == 4 && batch.Sum(e => e.Amount) == 15m && batch.All(e => e.PayeeId == data.FindPayee("Lidl")?.Id),
            $"basket saved: {batch.Count} entries = {batch.Sum(e => e.Amount)} (with “Other items”), new category “Drinks” {(drinks != null ? "made" : "missing")}");

        // --- moving money ---
        log.AppendLine("== Transfers and balances ==");
        var before = data.Balances();
        _ = page.TransferCommand.ExecuteAsync(null);
        var transfer = await WaitDialog<TransferDialogViewModel>();
        if (transfer != null)
        {
            transfer.From = card;
            transfer.To = cash;
            transfer.AmountText = "100";
            transfer.Note = "ATM";
            Capture(window, Path.Combine(dir, "money-dialog-transfer.png"));
            transfer.SaveCommand.Execute(null);
        }
        data = await Settle(page, d => d.Entries.Any(e => e.IsTransfer));
        var after = data.Balances();
        var (spentNow, _) = data.Flow(data.MonthStart(DateTime.Today), data.MonthEnd(DateTime.Today));
        Check(log, after[card.Id] == before[card.Id] - 100 && after[cash.Id] == before[cash.Id] + 100, $"ATM 100: card {before[card.Id]} → {after[card.Id]}, cash {before[cash.Id]} → {after[cash.Id]}");
        Check(log, !data.Counted(DateTime.Today, DateTime.Today).Any(e => e.IsTransfer), $"the transfer isn't spending (this month's spending {spentNow})");

        // --- budgets: net of money coming back ---
        log.AppendLine("== Budgets ==");
        await ledger.SaveAsync(new MoneyBudget { CategoryId = Cat("Entertainment"), Amount = 50 });
        await ledger.SaveAsync(new MoneyBudget { CategoryId = Cat("Groceries"), Amount = 150, RollsOver = true, CreatedAt = DateTime.Today.AddMonths(-2) });
        await ledger.SaveAsync(new MoneyBudget { CategoryId = null, Amount = 1200 });
        await page.ReloadAsync();
        data = page.Data!;
        var lines = data.BudgetLines(data.MonthStart(DateTime.Today));
        var fun = lines.First(l => l.Name == "Entertainment");
        Check(log, fun.Spent == 30 - 55 && fun.IsCredit, $"Entertainment: 30 spent, 55 back → {fun.Spent} ({fun.StateText})");
        var groceries = lines.First(l => l.Name == "Groceries");
        Check(log, groceries.Carried >= 0, $"Groceries: {groceries.SpentText}, {groceries.CarriedText} ({groceries.StateText})");
        log.AppendLine($"  overall: {lines.First(l => l.IsOverall).SpentText}");

        // --- a loan, its payout and a payment ---
        log.AppendLine("== Loans ==");
        var worthBefore = data.NetWorth();
        var loan = new MoneyLoan { Name = "Car loan", Lender = "Bank", Principal = 5000, Rate = 6, TermMonths = 24, StartDate = DateTime.Today.AddMonths(-1), PaymentDay = 5, PayoutAccountId = card.Id, AccountId = card.Id };
        await ledger.SaveLoanAsync(loan);
        await page.ReloadAsync();
        data = page.Data!;
        Check(log, Math.Abs(data.NetWorth() - worthBefore) < 0.01m, $"taking the loan leaves net worth as it was: {worthBefore} → {data.NetWorth()}");
        var state = data.LoanStateOf(data.Loans.First());
        Check(log, state.Instalment == 221.60m, $"instalment {state.Instalment} (5000 at 6 % over 24 months = 221.60), next {state.NextDue:d}");
        var pay = await ledger.PayLoanAsync(data.Loans.First(), data, state.Instalment, DateTime.Today, false, null);
        Check(log, pay.Interest == 25m && pay.Principal == 196.60m, $"first payment: {pay.Interest} interest, {pay.Principal} off the loan");
        var schedule = LedgerData.Schedule(data.Loans.First());
        Check(log, schedule.Count == 24 && schedule[^1].Balance == 0, $"schedule: {schedule.Count} rows, ends at {schedule[^1].Balance}, interest {schedule.Sum(r => r.Interest)}");

        // --- goals ---
        await ledger.SaveAsync(new MoneyGoal { Name = "New laptop", Target = 1400, Saved = 350, TargetDate = DateTime.Today.AddMonths(7), Color = "sky", Icon = Glyphs.Laptop });
        await ledger.SaveAsync(new MoneyGoal { Name = "Summer trip", Target = 900, Saved = 900, Color = "amber", Icon = Glyphs.Airplane });

        // --- a balance check that finds a fee ---
        log.AppendLine("== Balance check ==");
        await page.ReloadAsync();
        data = page.Data!;
        var books = data.Balance(card);
        page.Show("Accounts");
        await Task.Delay(500);
        _ = page.Accounts.CheckBalanceCommand.ExecuteAsync(page.Accounts.Open.First(t => t.Account.Id == card.Id));
        var check = await WaitDialog<BalanceCheckDialogViewModel>();
        if (check != null)
        {
            check.StatedText = Amounts.Edit(books - 4.5m);
            await Task.Delay(200);
            Check(log, check.Difference == -4.5m && check.Category?.Name == "Taxes & fees", $"stated {books - 4.5m}: {check.DifferenceText} → {check.Category?.Name}");
            Capture(window, Path.Combine(dir, "money-dialog-check.png"));
            check.SaveCommand.Execute(null);
        }
        data = await Settle(page, d => d.Entries.Any(e => e.Kind == EntryKind.Adjustment));
        Check(log, data.Balance(card) == books - 4.5m, $"corrected: the books say {data.Balance(card)}");

        // --- bills: paying one writes the ledger ---
        log.AppendLine("== Bills ==");
        var netflix = new Subscription { Name = "Netflix", AmountText = "13.99", Currency = "EUR", NextDue = DateTime.Today, AccountId = card.Id, LedgerCategoryId = Cat("Subscriptions"), Color = "red", Category = "Streaming" };
        await store.AddAsync(netflix);
        await page.Bills.LoadAsync();
        page.Show("Bills");
        await Task.Delay(500);
        var n = page.Bills.Items.First(s => s.Name == "Netflix");
        await page.Bills.MarkPaidCommand.ExecuteAsync(n);
        data = await Settle(page, d => d.Entries.Any(e => e.SubscriptionId == netflix.Id));
        var posted = data.Entries.FirstOrDefault(e => e.SubscriptionId == netflix.Id);
        Check(log, posted is { Amount: 13.99m, Kind: EntryKind.Recurring } && posted.CategoryId == Cat("Subscriptions"), $"Netflix paid: ledger entry {posted?.Amount} in {data.CategoryName(posted?.CategoryId)}");

        // --- CSV out and back in ---
        log.AppendLine("== CSV ==");
        var csv = Ledger.ExportCsv(data, data.Entries);
        File.WriteAllText(Path.Combine(dir, "export.csv"), csv);
        var finance = "Date,Direction,Amount,Category,Account,Payee,Item,Quantity,Note,Tags,Kind\n" +
                      $"{DateTime.Today.AddDays(-3):yyyy-MM-dd},Expense,4.50,Coffee shops,Wallet,Costa,flat white,1,,morning;work,Regular\n" +
                      $"{DateTime.Today.AddDays(-2):yyyy-MM-dd},Income,120.00,Freelance,Bank Card,Acme,,,\"invoice 12, paid\",,Regular\n" +
                      $"{DateTime.Today.AddDays(-1):yyyy-MM-dd},Expense,50.00,,Bank Card,,,,ATM,,Transfer\n" +
                      "not a date,Expense,1,,,,,,,,\n";
        var report = await ledger.ImportCsvAsync(finance);
        await page.ReloadAsync();
        data = page.Data!;
        Check(log, report.Imported == 3 && report.Skipped == 1 && data.FindCategory("Coffee shops") != null && data.Accounts.Any(a => a.Name == "Wallet"),
            $"Finance Tracker CSV: {report.Imported} imported, {report.Skipped} skipped ({string.Join("; ", report.Problems)}), new category and account made");
        Check(log, data.Entries.Any(e => e.Note == "invoice 12, paid" && e.Direction == EntryDirection.Income) && data.Entries.Any(e => e.Tags == "morning, work"), "quoted note and tags read");

        // --- private: an account hides its entries ---
        log.AppendLine("== Privacy ==");
        int all = data.Entries.Count;
        int inCash = data.Entries.Count(e => e.AccountId == cash.Id);
        await privacy.SetAsync(data.Accounts.First(a => a.Id == cash.Id), true, quiet: true);
        await Task.Delay(1500);
        var hidden = await ledger.LoadAsync();
        Check(log, hidden.Entries.Count == all - inCash && hidden.Accounts.All(a => a.Id != cash.Id), $"Cash marked private: {all} → {hidden.Entries.Count} entries");
        await privacy.SetAsync(data.Accounts.First(a => a.Id == cash.Id), false, quiet: true);
        await Task.Delay(1500);

        // --- every section, as you'd see it ---
        log.AppendLine("== Sections ==");
        page = shell.GetPage<MoneyViewModel>("Money")!;
        shell.NavigateTo("Money");
        await Task.Delay(800);
        await page.ReloadAsync();
        foreach (var key in new[] { "Overview", "Entries", "Bills", "Budgets", "Accounts", "Goals", "Loans", "Reports", "Setup" })
        {
            page.Show(key);
            await Task.Delay(900);
            Capture(window, Path.Combine(dir, $"money-{key.ToLowerInvariant()}.png"));
        }
        page.Show("Loans");
        page.Loans.Selected = page.Loans.Cards.FirstOrDefault();
        page.Loans.ShowSchedule = true;
        await Task.Delay(700);
        Capture(window, Path.Combine(dir, "money-loans-detail.png"));
        page.Show("Setup");
        page.Setup.Tab = "categories";
        await Task.Delay(600);
        Capture(window, Path.Combine(dir, "money-setup-categories.png"));
        page.Overview.PrevMonthCommand.Execute(null);
        page.Show("Overview");
        await Task.Delay(700);
        Check(log, !page.Overview.IsCurrent, $"overview of the month before: {page.Overview.MonthTitle}");
        Capture(window, Path.Combine(dir, "money-overview-prev.png"));
        page.Overview.ThisMonthCommand.Execute(null);

        // --- the month starting on payday ---
        settings.Current.MoneyMonthStart = 15;
        ledger.NotifyChanged();
        for (int i = 0; i < 60 && !(page.Data?.MonthStartDay == 15 && page.Overview.MonthTitle.Contains('–')); i++) await Task.Delay(100);
        Check(log, page.Data?.MonthStartDay == 15 && page.Overview.MonthTitle.Contains('–'), $"month from the 15th: {page.Overview.MonthTitle}");
        settings.Current.MoneyMonthStart = 1;
        ledger.NotifyChanged();
        await Task.Delay(600);

        // --- the dashboard widget ---
        shell.NavigateTo("Dashboard");
        await Task.Delay(1500);
        var dash = shell.GetPage<DashboardViewModel>("Dashboard")!;
        if (dash.HiddenWidgets.OfType<MoneyWidget>().FirstOrDefault() is { } moneyWidget) dash.ShowWidgetCommand.Execute(moneyWidget);
        await dash.RefreshAsync();
        await Task.Delay(900);
        var widget = dash.Widgets.OfType<MoneyWidget>().FirstOrDefault();
        Check(log, widget is { HasLedger: true, IsEmpty: false } && widget.SpentText.Length > 0, $"dashboard widget: {widget?.SpentText} {widget?.SpentCaption}; budget {widget?.Budget?.Name}; {widget?.Due.Count} due");
        Capture(window, Path.Combine(dir, "money-dashboard.png"));
        shell.NavigateTo("Money");
        await Task.Delay(800);

        // --- narrow window ---
        window.Width = 1000;
        window.Height = 680;
        await Task.Delay(900);
        page.Show("Overview");
        await Task.Delay(700);
        Capture(window, Path.Combine(dir, "money-overview-1000.png"));
        window.Width = 1440;
        window.Height = 900;

        log.AppendLine($"== {(_fails == 0 ? "ALL PASSED" : $"{_fails} FAILED")} ==");
        File.WriteAllText(Path.Combine(dir, "money.txt"), log.ToString());
    }
}
#endif
