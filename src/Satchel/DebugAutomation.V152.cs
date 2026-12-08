#if DEBUG
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Satchel.Controls;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels;
using Satchel.ViewModels.Dialogs;

namespace Satchel;

/// <summary>
/// Version 1.5.2 checks (<c>--debug-v152-test &lt;dir&gt;</c>, <c>--debug-v152-only part,part</c>): the dashboard's Upcoming bills —
/// the next week or month (a switch that's remembered), what it comes to with other currencies and what's overdue apart, loans,
/// the day strip, "Paid" with Undo (a subscription at once, a bill through its dialog — and one kept out of the ledger stays
/// out), links into Money, private Money, screenshots. Made-up names only (the repo is public).
/// </summary>
internal static partial class DebugAutomation
{
    private static int _stream152, _power152, _tune152, _veg152, _loan152, _everyday152;

    private static async Task V152TestAsync(MainWindow window, MainWindowViewModel vm, string dir)
    {
        _fails = 0;
        var log = new StringBuilder();
        Directory.CreateDirectory(dir);
        window.WindowState = WindowState.Normal;
        window.Width = 1900;
        window.Height = 1150;
        await Task.Delay(600);
        var settings = Svc<SettingsService>();
        settings.Current.OnlineFeatures = false;
        settings.Current.HiddenTabs = "";
        settings.Current.ConfirmDeletes = true;
        settings.Current.AutoLockMinutes = 0;
        settings.Current.LockOnSessionLock = false; // Windows locking itself mid-run must not lock the test's vault
        settings.Current.Currency = "EUR";
        settings.Current.DashboardBillsPeriod = "week";
        await Task.Delay(300);
        foreach (var (name, part) in new (string, Func<Task>)[]
                 {
                     ("Made-up bills, subscriptions and loans", () => Seed152Async(log)),
                     ("The next week", () => Week152Async(window, vm, log)),
                     ("The next month", () => Month152Async(window, vm, dir, log)),
                     ("Nothing due, nothing at all", () => Empty152Async(vm, log)),
                     ("Paid from the dashboard", () => Pay152Async(window, vm, dir, log)),
                     ("Links into Money", () => Links152Async(window, vm, dir, log)),
                     ("Private Money", () => Privacy152Async(vm, log)),
                     ("Screenshots", () => Shots152Async(window, vm, dir, log)),
                 })
        {
            if (Environment.GetCommandLineArgs().SkipWhile(a => a != "--debug-v152-only").Skip(1).FirstOrDefault() is { } only
                && !only.Split(',').Any(o => name.Contains(o.Trim(), StringComparison.OrdinalIgnoreCase))) continue;
            log.AppendLine($"== {name} ==");
            try { await part(); }
            catch (Exception ex) { Check(log, false, $"{name} threw: {ex}"); }
            File.WriteAllText(Path.Combine(dir, "v152.txt"), log.ToString());
        }
        log.AppendLine(_fails == 0 ? "ALL PASSED" : $"{_fails} FAILED");
        File.WriteAllText(Path.Combine(dir, "v152.txt"), log.ToString());
    }

    private static string Eur152(decimal amount) => Subscription.FormatMoney(amount, "EUR");

    // ===== made-up data =====

    private static async Task Seed152Async(StringBuilder log)
    {
        var store = Svc<DataStore>();
        var ledger = Svc<Ledger>();
        var today = DateTime.Today;
        await ledger.SeedAsync();
        var everyday = new MoneyAccount { Name = "Everyday", Type = MoneyAccountType.Checking, Opening = 2000, OpeningDate = today.AddDays(-60), IsDefault = true, SortOrder = 0, Color = "teal" };
        await ledger.SaveAsync(everyday);
        _everyday152 = everyday.Id;
        var data = await ledger.LoadAsync();
        foreach (var a in data.Accounts.Where(a => a.Id != everyday.Id).ToList())
        {
            a.IsArchived = true; // whatever the first run made: out of the way
            await ledger.SaveAsync(a);
        }

        Subscription Item(string name, decimal amount, BillingCycle cycle, int dueIn, MoneyKind kind = MoneyKind.Subscription, string currency = "EUR",
            int? account = null, bool auto = false, bool active = true) =>
            new() { Name = name, Amount = amount, Cycle = cycle, NextDue = today.AddDays(dueIn), Kind = kind, Currency = currency, AccountId = account, AutoPay = auto, IsActive = active, Category = "Other" };
        var stream = Item("StreamBox", 15, BillingCycle.Monthly, 2, account: everyday.Id, auto: true);
        var tune = Item("TuneHub", 10, BillingCycle.Monthly, -3);
        var veg = Item("Veg Box", 12, BillingCycle.Weekly, 1);
        var power = Item("Power company", 70, BillingCycle.Monthly, 3, MoneyKind.Bill);
        await store.AddRangeAsync(new[]
        {
            stream, tune, veg, power,
            Item("Chat Helper", 20, BillingCycle.Monthly, 5, currency: "USD"),
            Item("Iron Gym", 35, BillingCycle.Monthly, 20),
            Item("CloudDrive", 120, BillingCycle.Yearly, 100),
            Item("Old Plan", 9, BillingCycle.Monthly, 1, active: false)
        });
        (_stream152, _tune152, _veg152, _power152) = (stream.Id, tune.Id, veg.Id, power.Id);

        // a car loan, 500 a month, the next instalment in four days — and money lent out, which is coming in, not a bill
        var due = today.AddDays(4);
        var car = new MoneyLoan { Name = "Car loan", Principal = 6000, Rate = 0, TermMonths = 12, StartDate = due.AddMonths(-1), PaymentDay = due.Day, AccountId = everyday.Id };
        await ledger.SaveLoanAsync(car);
        _loan152 = car.Id;
        await ledger.SaveLoanAsync(new MoneyLoan { Name = "Lent to a friend", Principal = 300, TermMonths = 3, StartDate = due.AddMonths(-1), PaymentDay = due.Day, IsLentOut = true });
        Check(log, store.Run(db => db.Subscriptions.Count()) == 8 && store.Run(db => db.MoneyLoans.Count()) == 2 && _stream152 > 0 && _loan152 > 0,
            "eight bills and subscriptions (one cancelled), two loans (one lent out)");
    }

    /// <summary>The dashboard with Upcoming bills on it (added from Add widgets the first time).</summary>
    private static async Task<(DashboardViewModel Dash, UpcomingBillsWidget Bills)> Bills152Async(MainWindowViewModel vm)
    {
        var dash = await Dash151Async(vm);
        if (dash.HiddenWidgets.FirstOrDefault(w => w.Key == "bills") is { } hidden)
        {
            dash.ShowWidgetCommand.Execute(hidden);
            await Until(() => dash.Widgets.OfType<UpcomingBillsWidget>().FirstOrDefault() is { IsEmpty: false }, 50);
        }
        return (dash, dash.Widgets.OfType<UpcomingBillsWidget>().First());
    }

    private static (RadioButton? Week, RadioButton? Month) Switch152(MainWindow window)
    {
        var radios = FindVisuals<RadioButton>(window).Where(r => r.DataContext is UpcomingBillsWidget).ToList();
        return (radios.FirstOrDefault(r => r.Content as string == "Week"), radios.FirstOrDefault(r => r.Content as string == "Month"));
    }

    /// <summary>What a mouse click does to a button: a radio button checks itself (the group unchecks the other), then its command runs.</summary>
    private static void Click152(System.Windows.Controls.Primitives.ButtonBase? button) =>
        typeof(System.Windows.Controls.Primitives.ButtonBase).GetMethod("OnClick", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.Invoke(button, null);

    // ===== the next week =====

    private static async Task Week152Async(MainWindow window, MainWindowViewModel vm, StringBuilder log)
    {
        var first = await Dash151Async(vm);
        Check(log, first.HiddenWidgets.Any(w => w.Key == "bills") && first.Widgets.All(w => w.Key != "bills"), "Upcoming bills waits in Add widgets — not turned on by itself");
        var (_, bills) = await Bills152Async(vm);
        Check(log, !bills.IsEmpty && !bills.IsMonth && bills.Items.Count > 0, "added: filled in straight away, the next 7 days");
        Check(log, Svc<DashboardProfileService>().Active.Layout.Any(s => s.Key == "bills" && s.Visible), "the profile remembers it");
        var names = bills.Items.Select(r => r.Name).ToList();
        Check(log, names.SequenceEqual(["TuneHub", "Veg Box", "StreamBox", "Power company", "Car loan", "Chat Helper"]), $"overdue first, then by date: {string.Join(", ", names)}");
        // 12 + 15 + 70 (a bill: a guess) + 500 (the loan) in euros; the dollars apart; TuneHub overdue apart
        Check(log, bills.TotalText == "≈ " + Eur152(597), $"the week comes to {bills.TotalText}");
        Check(log, bills.OtherText == "+ " + Subscription.FormatMoney(20, "USD") && bills.HasOther, $"another currency apart: {bills.OtherText}");
        Check(log, bills.OverdueText == "1 overdue · " + Eur152(10) && bills.HasOverdue, $"overdue apart: {bills.OverdueText}");
        Check(log, bills.RangeText.EndsWith(" · 5 payments", StringComparison.Ordinal) && bills.RangeText.Contains('–'), $"the dates and the count: {bills.RangeText}");
        var tune = bills.Items[0];
        Check(log, tune is { IsOverdue: true, CanPay: true } && tune.WhenText == "3 days overdue", $"overdue: {tune.WhenText}");
        var power = bills.Items.First(r => r.Name == "Power company");
        Check(log, power is { IsEstimate: true, CanPay: true, KindText: "Bill" } && power.AmountText == "≈ " + Eur152(70), $"a bill shows its guess: {power.AmountText}");
        var car = bills.Items.First(r => r.Name == "Car loan");
        // 2.0.0 (44): a loan's instalment has the tick too
        Check(log, car is { CanPay: true, Loan: not null, Amount: 500, DetailText: "Loan" }, $"the loan's instalment: {car.AmountText}, with a tick (2.0.0)");
        var stream = bills.Items.First(r => r.Name == "StreamBox");
        Check(log, stream is { AutoPay: true, DetailText: "Subscription · auto-pay", CanPay: true }, $"auto-pay said: {stream.DetailText}");
        Check(log, bills.Items.First(r => r.Name == "Veg Box").IsSoon && bills.Items.First(r => r.Name == "Veg Box").WhenText == "Tomorrow", "tomorrow: marked as soon");
        Check(log, bills.Items.All(r => r.Name is not ("Old Plan" or "CloudDrive" or "Iron Gym" or "Lent to a friend")), "cancelled, far off, next month's, and money lent out: not here");
        Check(log, bills.Days.Count == 7 && bills.Days[0].IsToday && bills.Days[0].Count == 0 && bills.Days[1] is { Count: 1, Amount: 12 } && bills.Days[4] is { Count: 1, Amount: 500 }
                   && bills.Days[5] is { Count: 1, Amount: 0 }, $"a bar for each day ({string.Join(" ", bills.Days.Select(d => d.Count))}); dollars don't make it taller");
        Check(log, bills.Days.All(d => d.Label.Length is > 0 and <= 2), $"weekday labels: {string.Join(" ", bills.Days.Select(d => d.Label))}");
        Check(log, bills.Days[3].Tip.Contains("Power company ≈ ", StringComparison.Ordinal) && bills.Days[6].Tip.EndsWith("nothing due", StringComparison.Ordinal), $"a day's tooltip: {bills.Days[3].Tip}");
        Check(log, !bills.HasMore && !bills.HasNothing, "six rows: all shown, nothing more");
        await Task.Delay(600);
        var strip = FindVisuals<DueStrip>(window).FirstOrDefault();
        Check(log, strip is { ActualWidth: > 150 } && Math.Abs(strip.ActualHeight - 52) < 0.5, $"the strip is drawn {strip?.ActualWidth:0}×{strip?.ActualHeight:0}");
        var (week, month) = Switch152(window);
        Check(log, week?.IsChecked == true && month?.IsChecked == false, "the switch shows Week");
        var ticks = FindVisuals<Button>(window).Count(b => b.DataContext is UpcomingRow && b.Command == bills.PayCommand && b.IsVisible);
        Check(log, ticks == 6, $"a tick on each bill and subscription that can be paid, and (2.0.0) the loan ({ticks})");
    }

    // ===== the next month =====

    private static async Task Month152Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var settings = Svc<SettingsService>();
        var (_, bills) = await Bills152Async(vm);
        var (weekRadio, monthRadio) = Switch152(window);
        Click152(monthRadio);
        await Task.Delay(400);
        Check(log, bills.IsMonth && settings.Current.DashboardBillsPeriod == "month", "Month: switched, and kept in the settings");
        var today = DateTime.Today;
        var (from, to) = UpcomingBillsWidget.Period(true, today);
        int veg = 0;
        for (var d = today.AddDays(1); d <= to; d = d.AddDays(7)) veg++;
        bool tuneAgain = today.AddDays(-3).AddMonths(1) <= to;
        int expected = veg + 5 + (tuneAgain ? 1 : 0); // + StreamBox, Power company, the car loan, Chat Helper, Iron Gym
        decimal eur = 12 * veg + 15 + 70 + 500 + 35 + (tuneAgain ? 10 : 0);
        Check(log, bills.RangeText.EndsWith($" · {expected} payments", StringComparison.Ordinal), $"{expected} payments ({veg} of the weekly box): {bills.RangeText}");
        Check(log, bills.TotalText == "≈ " + Eur152(eur), $"the month comes to {bills.TotalText} (expected {Eur152(eur)})");
        Check(log, bills.Days.Count == (to - from).Days + 1 && bills.Days[0].Label.Length > 2 && bills.Days[7].Label.Length > 0 && bills.Days[1].Label.Length == 0,
            $"{bills.Days.Count} days, labelled once a week: {string.Join(" | ", bills.Days.Where(d => d.Label.Length > 0).Select(d => d.Label))}");
        Check(log, bills.Items.Count == 6 && bills.HasMore && bills.MoreText == $"+ {expected + 1 - 6} more", $"six rows, then {bills.MoreText}");
        Check(log, monthRadio?.IsChecked == true && weekRadio?.IsChecked == false, "the switch shows Month");
        // a taller widget shows them all; each weekly box has a date, only the first a tick
        bills.Height = 700;
        await Task.Delay(300);
        var vegRows = bills.Items.Where(r => r.Name == "Veg Box").ToList();
        Check(log, bills.Items.Count == expected + 1 && !bills.HasMore && vegRows.Count == veg && vegRows.Count(r => r.CanPay) == 1 && vegRows[0].CanPay,
            $"made taller: all {bills.Items.Count} rows; the weekly box {vegRows.Count}×, a tick on the first only");
        Capture(window, Path.Combine(dir, "bills-month-tall.png"));
        bills.Height = 0;
        // remembered: away and back
        vm.Shell!.NavigateTo("Notes");
        await Task.Delay(700);
        var (_, again) = await Bills152Async(vm);
        Check(log, again.IsMonth && again.Days.Count > 7, "away and back: still the month");
        // and back to the week by the switch — then the month and the week once more: the switch keeps following
        (weekRadio, monthRadio) = Switch152(window);
        Click152(weekRadio);
        await Task.Delay(300);
        Check(log, !again.IsMonth && again.Days.Count == 7 && settings.Current.DashboardBillsPeriod == "week" && weekRadio?.IsChecked == true && monthRadio?.IsChecked == false, "Week again");
        Click152(monthRadio);
        await Task.Delay(200);
        Click152(weekRadio);
        await Task.Delay(300);
        Check(log, !again.IsMonth && weekRadio?.IsChecked == true && monthRadio?.IsChecked == false, "month, week: the switch still follows");
    }

    // ===== nothing due, nothing at all =====

    private static async Task Empty152Async(MainWindowViewModel vm, StringBuilder log)
    {
        var (dash, bills) = await Bills152Async(vm);
        var today = DateTime.Today;
        static LedgerData Only(params Subscription[] items) => new([], [], [], [], [], [], [], [], [], [], items.ToList(), "EUR", 1);
        var far = new Subscription { Name = "CloudDrive", Amount = 120, Cycle = BillingCycle.Yearly, NextDue = today.AddDays(100), Currency = "EUR" };
        bills.Apply(new DashboardData { Money = Only(far) });
        Check(log, !bills.IsEmpty && bills.Items.Count == 0 && bills.HasNothing && bills.TotalText == Eur152(0) && bills.RangeText.EndsWith("nothing due", StringComparison.Ordinal)
                   && bills.NothingText.StartsWith("Nothing due in the next 7 days. Next: CloudDrive on ", StringComparison.Ordinal) && bills.Days.All(d => d.Count == 0),
            $"nothing this week: {bills.NothingText}");
        bills.Apply(new DashboardData { Money = Only() });
        Check(log, bills.IsEmpty, "no bills at all: the card that offers to add one");
        bills.Apply(new DashboardData());
        Check(log, bills.IsEmpty, "no ledger read: empty, no error");
        await dash.RefreshAsync();
        Check(log, !bills.IsEmpty && bills.Items.Count == 6, "read again: all back");
    }

    // ===== paid from the dashboard =====

    private static async Task Pay152Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var shell = vm.Shell!;
        var store = Svc<DataStore>();
        var toasts = Svc<ToastService>();
        // Money open in the background keeps its own copy of the bills: paying here lets it go
        await PageAsync<MoneyViewModel>(vm, "Money", "Bills", wait: 1200);
        var (_, bills) = await Bills152Async(vm);
        Check(log, shell.GetPage<MoneyViewModel>("Money") != null, "Money was opened before (its page is kept)");

        // a subscription: paid at once, into the ledger from its account
        var stream = bills.Items.First(r => r.Name == "StreamBox");
        var due = stream.Bill!.NextDue.Date;
        await bills.PayCommand.ExecuteAsync(stream);
        var saved = store.Run(db => db.Subscriptions.First(s => s.Id == _stream152));
        var payments = store.Run(db => db.Payments.Where(p => p.SubscriptionId == _stream152).ToList());
        var entries = store.Run(db => db.MoneyEntries.Where(e => e.SubscriptionId == _stream152).ToList());
        Check(log, payments.Count == 1 && payments[0].Amount == 15 && saved.NextDue.Date == due.AddMonths(1), $"StreamBox paid, no questions: {payments.FirstOrDefault()?.Amount}, next due {saved.NextDue:d}");
        Check(log, entries.Count == 1 && entries[0].Amount == 15 && entries[0].AccountId == _everyday152, "written into the ledger from its account");
        Check(log, shell.GetPage<MoneyViewModel>("Money") == null, "Money's old copy was let go (it reads the bills fresh)");
        Check(log, bills.Items.All(r => r.Name != "StreamBox"), "the widget moves on (next due next month)");
        var undo = toasts.Toasts.LastOrDefault(t => t.ActionText == "Undo" && t.Message.StartsWith("Paid " + Eur152(15), StringComparison.Ordinal));
        Check(log, undo != null && undo.Message.EndsWith("in the ledger", StringComparison.Ordinal), $"a toast with Undo: {undo?.Message}");
        Capture(window, Path.Combine(dir, "bills-paid.png"));
        undo?.ActCommand.Execute(null);
        await Until(() => store.Run(db => db.Payments.Count(p => p.SubscriptionId == _stream152)) == 0, 50);
        await Until(() => bills.Items.Any(r => r.Name == "StreamBox"), 50);
        Check(log, store.Run(db => db.Payments.Count(p => p.SubscriptionId == _stream152)) == 0 && store.Run(db => db.MoneyEntries.Count(e => e.SubscriptionId == _stream152)) == 0
                   && store.Run(db => db.Subscriptions.First(s => s.Id == _stream152)).NextDue.Date == due, "Undo: payment and ledger entry gone, the due date back");
        Check(log, bills.Items.Any(r => r.Name == "StreamBox"), "and the widget shows it again");

        // a bill asks what it came to — and one kept out of the ledger stays out (it used to be put in with the default account)
        var power = bills.Items.First(r => r.Name == "Power company");
        var paying = bills.PayCommand.ExecuteAsync(power);
        var dialog = await Dialog1411<PayBillDialogViewModel>();
        Check(log, dialog is { InLedger: false } && dialog.Hint.Contains("estimate", StringComparison.Ordinal), "a bill asks what it came to (no \"Paid from\": it isn't in the ledger)");
        await Task.Delay(400);
        Capture(window, Path.Combine(dir, "bills-pay-dialog.png"));
        if (dialog != null)
        {
            dialog.AmountText = "82.50";
            dialog.SaveCommand.Execute(null);
        }
        await paying;
        var powerSaved = store.Run(db => db.Subscriptions.First(s => s.Id == _power152));
        var powerPaid = store.Run(db => db.Payments.Where(p => p.SubscriptionId == _power152).ToList());
        Check(log, powerPaid.Count == 1 && powerPaid[0].Amount == 82.50m && powerSaved.NextDue.Date == DateTime.Today.AddDays(3).AddMonths(1),
            $"paid {powerPaid.FirstOrDefault()?.Amount}, next due {powerSaved.NextDue:d}");
        Check(log, powerSaved.AccountId == null && store.Run(db => db.MoneyEntries.Count(e => e.SubscriptionId == _power152)) == 0,
            $"kept out of the ledger (account: {powerSaved.AccountId?.ToString() ?? "none"})");

        // cancelling the dialog changes nothing
        var vegRow = bills.Items.First(r => r.Name == "Veg Box");
        vegRow.Bill!.Kind = MoneyKind.Bill; // a bill for a moment, so it asks
        paying = bills.PayCommand.ExecuteAsync(vegRow);
        if (await Dialog1411<PayBillDialogViewModel>() is { } cancel) cancel.CancelCommand.Execute(null);
        await paying;
        vegRow.Bill.Kind = MoneyKind.Subscription;
        Check(log, store.Run(db => db.Payments.Count(p => p.SubscriptionId == _veg152)) == 0 && store.Run(db => db.Subscriptions.First(s => s.Id == _veg152)).NextDue.Date == DateTime.Today.AddDays(1),
            "cancelled: nothing paid, the date stays");

        // overdue: one payment catches it up
        var tune = bills.Items.First(r => r.Name == "TuneHub");
        await bills.PayCommand.ExecuteAsync(tune);
        // an earlier payment's refresh may still be finishing: wait for the dashboard to settle
        await Until(() => bills.Items.All(r => r.Name != "TuneHub") && !bills.HasOverdue, 50);
        var tuneSaved = store.Run(db => db.Subscriptions.First(s => s.Id == _tune152));
        Check(log, tuneSaved.NextDue.Date == DateTime.Today.AddDays(-3).AddMonths(1) && bills.Items.All(r => r.Name != "TuneHub") && !bills.HasOverdue,
            $"TuneHub caught up: next due {tuneSaved.NextDue:d}, nothing overdue now");

        // Money → Bills reads the same
        var money = await PageAsync<MoneyViewModel>(vm, "Money", "Bills", wait: 1200);
        var inMoney = money.Bills.Items.FirstOrDefault(s => s.Id == _tune152);
        Check(log, inMoney != null && inMoney.NextDue.Date == tuneSaved.NextDue.Date, $"Money → Bills shows the same date ({inMoney?.NextDue:d})");
    }

    // ===== links =====

    private static async Task Links152Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var shell = vm.Shell!;
        var (_, bills) = await Bills152Async(vm);
        bills.OpenCommand.Execute(bills.Items.First(r => r.Name == "Car loan"));
        await Task.Delay(1200);
        var money = shell.GetPage<MoneyViewModel>("Money");
        Check(log, shell.SelectedItem?.Key == "Money" && money?.Current?.Key == "Loans" && money.Loans.Selected?.Loan.Id == _loan152, $"the loan opens in Money → {money?.Current?.Key}");
        (_, bills) = await Bills152Async(vm);
        bills.OpenCommand.Execute(bills.Items.First(r => r.Name == "Veg Box"));
        await Task.Delay(1200);
        money = shell.GetPage<MoneyViewModel>("Money");
        Check(log, money?.Current?.Key == "Bills" && money.Bills.Selected?.Id == _veg152, $"a subscription opens in Money → Bills ({money?.Bills.Selected?.Name})");
        Capture(window, Path.Combine(dir, "money-bills-from-widget.png"));
        money?.Bills.CloseDetailCommand.Execute(null);
        (_, bills) = await Bills152Async(vm);
        bills.ActionCommand.Execute(null);
        await Task.Delay(1000);
        money = shell.GetPage<MoneyViewModel>("Money");
        Check(log, shell.SelectedItem?.Key == "Money" && money?.Current?.Key == "Bills", "\"All\" opens Money → Bills");
    }

    // ===== privacy =====

    private static async Task Privacy152Async(MainWindowViewModel vm, StringBuilder log)
    {
        var privacy = Svc<PrivacyService>();
        vm.Shell!.NavigateTo("Dashboard");
        await Task.Delay(800);
        privacy.SetTabPrivate("Money", true, quiet: true);
        await Task.Delay(2000);
        var dash = await Dash151Async(vm);
        Check(log, dash.Widgets.All(w => w.Key != "bills") && dash.HiddenWidgets.All(w => w.Key != "bills"), "Money private and hidden: Upcoming bills steps aside (not even in Add widgets)");
        privacy.SetTabPrivate("Money", false, quiet: true);
        await Task.Delay(2000);
        dash = await Dash151Async(vm);
        Check(log, dash.Widgets.OfType<UpcomingBillsWidget>().FirstOrDefault() is { IsEmpty: false }, "not private any more: back in its place");
    }

    // ===== screenshots =====

    private static async Task Shots152Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var (dash, bills) = await Bills152Async(vm);
        foreach (var w in dash.Widgets.Where(w => w.Key is not ("bills" or "money")).ToList()) dash.HideWidgetCommand.Execute(w);
        foreach (var key in new[] { "subscriptions", "money" })
            if (dash.HiddenWidgets.FirstOrDefault(w => w.Key == key) is { } hidden) dash.ShowWidgetCommand.Execute(hidden);
        await dash.RefreshAsync();
        await Task.Delay(1200);
        Capture(window, Path.Combine(dir, "bills-week.png"));
        bills.SetPeriodCommand.Execute("month");
        await Task.Delay(500);
        Capture(window, Path.Combine(dir, "bills-month.png"));
        window.Width = 900;
        await Task.Delay(900);
        Capture(window, Path.Combine(dir, "bills-narrow.png"));
        window.Width = 1900;
        bills.SetPeriodCommand.Execute("week");
        await Task.Delay(500);
        dash.ResetLayoutCommand.Execute(null);
        await Task.Delay(300);
        Check(log, dash.HiddenWidgets.Any(w => w.Key == "bills"), "Reset layout: Upcoming bills goes back to Add widgets");
    }
}
#endif
