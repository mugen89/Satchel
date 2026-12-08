#if DEBUG
using System.Collections.Specialized;
using System.IO;
using System.Reflection;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels;
using Satchel.ViewModels.Dialogs;

namespace Satchel;

/// <summary>
/// 2.0.0 (43): will the money be there? Upcoming bills on the dashboard shows each account that pays something in the period —
/// what's in it now and after — and marks a payment that would take its account below zero, below the floor you chose
/// ("Warn me below", in the account), or a card past its limit; what's already in the ledger dated ahead counts on its day,
/// a payment in another currency doesn't, one overdue counts today; Month looks further. The bell says it a week ahead,
/// once per account and day. Made-up accounts and bills; nothing leaves the computer.
/// </summary>
internal static partial class DebugAutomation
{
    private const string Ah200 = " (ahead test)";

    private sealed record Ahead200(MoneyAccount Everyday, MoneyAccount Rainy, MoneyAccount Card, MoneyAccount Spare,
        Subscription Phone, Subscription Streaming, Subscription Gym, Subscription Insurance, Subscription Flights, Subscription Water,
        Subscription Late, Subscription Rent);

    private static async Task AheadClean200Async()
    {
        var store = Svc<DataStore>();
        var bills = store.Run(db => db.Subscriptions.IgnoreQueryFilters().AsEnumerable().Where(s => s.Name.EndsWith(Ah200, StringComparison.Ordinal)).Select(s => s.Id).ToList());
        var accounts = store.Run(db => db.MoneyAccounts.IgnoreQueryFilters().AsEnumerable().Where(a => a.Name.EndsWith(Ah200, StringComparison.Ordinal)).Select(a => a.Id).ToList());
        await store.RunAsync(db =>
            db.MoneyEntries.IgnoreQueryFilters().Where(e => e.AccountId != null && accounts.Contains(e.AccountId.Value)
                                                            || e.SubscriptionId != null && bills.Contains(e.SubscriptionId.Value)).ExecuteDelete()
            + db.Payments.IgnoreQueryFilters().Where(p => bills.Contains(p.SubscriptionId)).ExecuteDelete()
            + db.Subscriptions.IgnoreQueryFilters().Where(s => bills.Contains(s.Id)).ExecuteDelete()
            + db.MoneyAccounts.IgnoreQueryFilters().Where(a => accounts.Contains(a.Id)).ExecuteDelete());
        Svc<Ledger>().NotifyChanged();
    }

    /// <summary>
    /// Four accounts — Everyday 100 (5 coming in on day 4), Rainy day 600 keeping 500, a card at −950 of a 1,000 limit, Spare
    /// 1,000 — and what's due from them this week (and Rent in nine days).
    /// </summary>
    private static async Task<Ahead200> AheadSeed200Async()
    {
        await AheadClean200Async();
        var ledger = Svc<Ledger>();
        var store = Svc<DataStore>();
        await ledger.SeedAsync();
        var today = DateTime.Today;
        MoneyAccount Account(string name, MoneyAccountType type, decimal opening, decimal? floor = null, decimal? limit = null) =>
            new() { Name = name + Ah200, Type = type, Opening = opening, OpeningDate = today.AddDays(-30), Floor = floor, CreditLimit = limit, SortOrder = 90, Color = "teal" };
        var everyday = Account("Everyday", MoneyAccountType.Checking, 100);
        var rainy = Account("Rainy day", MoneyAccountType.Savings, 600, floor: 500);
        var card = Account("Travel card", MoneyAccountType.CreditCard, -950, limit: 1000);
        var spare = Account("Spare", MoneyAccountType.Checking, 1000);
        foreach (var a in new[] { everyday, rainy, card, spare }) await ledger.SaveAsync(a);
        await ledger.SaveAsync(new MoneyEntry { AccountId = everyday.Id, Date = today.AddDays(4), Amount = 5m, Direction = EntryDirection.Income, Kind = EntryKind.Regular, Note = "Refund" + Ah200 });
        Subscription Bill(string name, decimal amount, BillingCycle cycle, int dueIn, MoneyAccount? from, string currency = "EUR") =>
            new() { Name = name + Ah200, Amount = amount, Cycle = cycle, NextDue = today.AddDays(dueIn), Currency = currency, AccountId = from?.Id, Category = "Other", Kind = MoneyKind.Subscription };
        var seeded = new Ahead200(everyday, rainy, card, spare,
            Bill("Phone plan", 60, BillingCycle.Monthly, 2, everyday), Bill("Streaming", 50, BillingCycle.Monthly, 5, everyday),
            Bill("Gym abroad", 40, BillingCycle.Monthly, 1, everyday, "USD"), Bill("Insurance", 150, BillingCycle.Quarterly, 3, rainy),
            Bill("Flights", 80, BillingCycle.Once, 4, card), Bill("Water", 20, BillingCycle.Monthly, 6, spare),
            Bill("Late fee", 5, BillingCycle.Monthly, -3, spare), Bill("Rent", 2000, BillingCycle.Monthly, 9, spare));
        await store.AddRangeAsync(new[] { seeded.Phone, seeded.Streaming, seeded.Gym, seeded.Insurance, seeded.Flights, seeded.Water, seeded.Late, seeded.Rent });
        ledger.NotifyChanged();
        return seeded;
    }

    private static async Task AheadWidget200Async(MainWindowViewModel vm, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        var (currency, period) = (settings.Currency, settings.DashboardBillsPeriod);
        var auto = Svc<AutoPayService>();
        auto.Stop();
        bool shownBefore = (await PageAsync<DashboardViewModel>(vm, "Dashboard", wait: 600)).Widgets.Any(w => w.Key == "bills");
        try
        {
            settings.Currency = "EUR";
            settings.DashboardBillsPeriod = "week";
            await SplitReset200(vm);
            var t = await AheadSeed200Async();
            var today = DateTime.Today;
            string Eur(decimal v) => MoneyAhead.Money(v, "EUR");

            var bills = await Widget200Async<UpcomingBillsWidget>(vm, "bills");
            AccountAhead? Of(MoneyAccount a) => bills.Accounts.FirstOrDefault(x => x.Account.Id == a.Id);
            var everyday = Of(t.Everyday);
            Check(log, everyday is { Now: 100m, Due: 110m, Payments: 2, After: -5m, ShortAt: -5m } && everyday.FirstShort?.Bill?.Id == t.Streaming.Id
                       && everyday.Text == $"{Eur(100)} → {Eur(-5)}",
                $"Everyday: {everyday?.Text} — Phone plan leaves 40, 5 comes in on day 4 (already in the ledger), Streaming takes it below zero; the 40 $ gym isn't counted");
            var rainy = Of(t.Rainy);
            Check(log, rainy is { Now: 600m, After: 450m, IsShort: true } && rainy.Below == $"below the {Eur(500)} you keep there",
                $"Rainy day keeps 500: Insurance (150) leaves 450 — short, {rainy?.Below}");
            var card = Of(t.Card);
            Check(log, card is { Now: -950m, After: -1030m, IsShort: true } && card.Below == "past its credit limit",
                $"the card at −950 of 1,000: Flights (80) — {card?.Below}");
            var all = MoneyAhead.Work((await Svc<Ledger>().LoadAsync()), UpcomingBillsWidget.RowsFor(await Svc<Ledger>().LoadAsync(), today, today.AddDays(6)), today, today.AddDays(6));
            var spare = all.Accounts.FirstOrDefault(a => a.Account.Id == t.Spare.Id);
            Check(log, spare is { Now: 1000m, Due: 25m, Payments: 2, After: 975m, IsShort: false } && Of(t.Spare) == null,
                $"Spare: {spare?.Text}, the late fee counted today — not short, so not shown when three are (the short ones first)");
            var order = bills.Accounts.Select(a => a.Account.Id).Where(id => id == t.Rainy.Id || id == t.Card.Id || id == t.Everyday.Id).ToList();
            Check(log, order.SequenceEqual([t.Rainy.Id, t.Card.Id, t.Everyday.Id]), "the short ones first, the soonest first");
            var shorts = bills.Accounts.Count(a => a.IsShort);
            Check(log, shorts == 3 ? bills.ShortText == $"3 accounts run short — Rainy day{Ah200} first, {MoneyAhead.When(today.AddDays(3))}" : bills.ShortText.StartsWith($"{shorts} accounts run short", StringComparison.Ordinal),
                $"the widget says so at the top: “{bills.ShortText}”");

            var tips = all.Tips.ToDictionary(p => p.Key.Name, p => p.Value);
            Check(log, tips.GetValueOrDefault(t.Streaming.Name) == $"Everyday{Ah200}: {Eur(-5)} after this — below zero"
                       && tips.GetValueOrDefault(t.Insurance.Name) == $"Rainy day{Ah200}: {Eur(450)} after this — below the {Eur(500)} you keep there"
                       && tips.GetValueOrDefault(t.Flights.Name) == $"Travel card{Ah200}: {Eur(-1030)} after this — past its credit limit"
                       && !tips.ContainsKey(t.Phone.Name) && !tips.ContainsKey(t.Gym.Name) && !tips.ContainsKey(t.Water.Name) && !tips.ContainsKey(t.Late.Name),
                "each payment that leaves its account short is marked, with what's left (not Phone plan, the gym in dollars, Water or the late fee)");
            var marked = bills.Items.Where(r => r.IsShort).Select(r => r.Name).ToList();
            Check(log, marked.Count > 0 && marked.All(n => n == t.Streaming.Name || n == t.Insurance.Name || n == t.Flights.Name || !n.EndsWith(Ah200, StringComparison.Ordinal)),
                $"…on the widget's rows too ({string.Join(", ", marked)})");

            bills.SetPeriodCommand.Execute("month");
            await dashRefresh();
            var spareMonth = bills.Accounts.FirstOrDefault(a => a.Account.Id == t.Spare.Id);
            Check(log, spareMonth is { IsShort: true } && spareMonth.FirstShort?.Bill?.Id == t.Rent.Id,
                $"Month looks further: Rent (2,000 in nine days) takes Spare below zero too ({spareMonth?.Text})");
            bills.SetPeriodCommand.Execute("week");
            await dashRefresh();

            // the account's own "Warn me below"
            var d = await Svc<Ledger>().LoadAsync();
            var dialog = new AccountDialogViewModel(d.AccountById[t.Card.Id], [], d);
            bool cardHint = dialog.FloorText == "" && dialog.FloorHint.EndsWith("past its credit limit.", StringComparison.Ordinal);
            dialog.FloorText = "-800";
            var edited = d.AccountById[t.Card.Id];
            dialog.ApplyTo(edited);
            await Svc<Ledger>().SaveAsync(edited);
            var plain = new AccountDialogViewModel(d.AccountById[t.Spare.Id], [], d);
            await dashRefresh();
            var cardNow = Of(t.Card);
            Check(log, cardHint && plain.FloorHint.EndsWith("below zero.", StringComparison.Ordinal) && edited.Floor == -800m && cardNow is { IsShort: true }
                       && cardNow.Below == $"more than {Eur(800)} below zero",
                $"“Warn me below” in the account: a card warns past its limit, others below zero, unless you say ({cardNow?.Below})");

            async Task dashRefresh()
            {
                var dash = await PageAsync<DashboardViewModel>(vm, "Dashboard", wait: 300);
                await dash.RefreshWidgetAsync(bills);
            }
        }
        finally
        {
            await AheadClean200Async();
            settings.Currency = currency;
            settings.DashboardBillsPeriod = period;
            var dash = await PageAsync<DashboardViewModel>(vm, "Dashboard", wait: 600);
            if (!shownBefore && dash.Widgets.OfType<UpcomingBillsWidget>().FirstOrDefault() is { } w) dash.HideWidgetCommand.Execute(w);
            auto.Start();
        }
    }

    private static async Task AheadBell200Async(MainWindowViewModel vm, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        var toasts = Svc<ToastService>();
        var (sound, quiet, keys, currency) = (settings.ReminderSound, settings.QuietHours, settings.RemindedKeys, settings.Currency);
        settings.ReminderSound = false;
        settings.QuietHours = false;
        settings.RemindedKeys = [];
        var auto = Svc<AutoPayService>();
        auto.Stop();
        var seen = new List<ToastViewModel>();
        void Record(object? sender, NotifyCollectionChangedEventArgs e)
        {
            if (e.NewItems != null) seen.AddRange(e.NewItems.OfType<ToastViewModel>());
        }
        toasts.Toasts.CollectionChanged += Record;
        try
        {
            settings.Currency = "EUR";
            var t = await AheadSeed200Async();
            var today = DateTime.Today;
            string Eur(decimal v) => MoneyAhead.Money(v, "EUR");
            var check = typeof(ReminderService).GetMethod("CheckMoneyAheadAsync", BindingFlags.NonPublic | BindingFlags.Instance)!;
            async Task Run()
            {
                await (Task)check.Invoke(Svc<ReminderService>(), [DateTime.Now])!;
                await Task.Delay(300);
            }
            await Run();
            var mine = seen.Where(x => (x.Title ?? "").Contains(Ah200, StringComparison.Ordinal)).ToList();
            log.AppendLine("  said: " + string.Join(" | ", mine.Select(x => $"{x.Title}: {x.Message}")));
            bool Has(string account, string message) => mine.Any(x => x.Title == $"🔔 {account}{Ah200} may run short" && x.Message == message);
            Check(log, Has("Everyday", $"Streaming{Ah200} ({Eur(50)}) {MoneyAhead.When(today.AddDays(5))} would take it to {Eur(-5)} — below zero")
                       && Has("Rainy day", $"Insurance{Ah200} ({Eur(150)}) {MoneyAhead.When(today.AddDays(3))} would take it to {Eur(450)} — below the {Eur(500)} you keep there")
                       && Has("Travel card", $"Flights{Ah200} ({Eur(80)}) {MoneyAhead.When(today.AddDays(4))} would take it to {Eur(-1030)} — past its credit limit"),
                "the bell, a week ahead: which payment, when, what it leaves, and why it's short");
            Check(log, !mine.Any(x => (x.Title ?? "").Contains("Spare", StringComparison.Ordinal)), "not Spare: Rent comes in nine days (past the week)");
            int count = seen.Count;
            await Run();
            Check(log, seen.Count == count, "said once");
            var bell = Svc<NotificationService>().Items.FirstOrDefault(e => e.Title?.Contains("Everyday" + Ah200, StringComparison.Ordinal) == true);
            Check(log, bell is { Page: "Money" } && bell.Parameter is int id && id == t.Streaming.Id, "kept in the bell: Open goes to the payment, in Money → Bills");

            // Spare keeps 990 from now on: Water (20, in six days) is short — said then, once
            t.Spare.Floor = 990m;
            await Svc<Ledger>().SaveAsync(t.Spare);
            await Run();
            Check(log, seen.Skip(count).Count(x => x.Title == $"🔔 Spare{Ah200} may run short"
                                                   && x.Message == $"Water{Ah200} ({Eur(20)}) {MoneyAhead.When(today.AddDays(6))} would take it to {Eur(975)} — below the {Eur(990)} you keep there") == 1,
                "a floor raised: the next check says so");

            // Money private and hidden: nothing is said (the keys aren't used up)
            settings.RemindedKeys = [];
            count = seen.Count;
            var privacy = Svc<PrivacyService>();
            privacy.SetTabPrivate("Money", true, quiet: true);
            await Task.Delay(300);
            bool hiddenNow = PrivacyState.IsTabHidden("Money");
            try { await Run(); }
            finally
            {
                privacy.SetTabPrivate("Money", false, quiet: true);
                await Task.Delay(300);
            }
            Check(log, hiddenNow && seen.Count == count && settings.RemindedKeys.Count == 0, "Money private and hidden: nothing said");
        }
        finally
        {
            toasts.Toasts.CollectionChanged -= Record;
            await AheadClean200Async();
            settings.ReminderSound = sound;
            settings.QuietHours = quiet;
            settings.RemindedKeys = keys;
            settings.Currency = currency;
            toasts.Toasts.Clear();
            auto.Start();
        }
    }

    private static async Task AheadLook200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        var (theme, currency, period) = (settings.Theme, settings.Currency, settings.DashboardBillsPeriod);
        var auto = Svc<AutoPayService>();
        auto.Stop();
        var dash = await PageAsync<DashboardViewModel>(vm, "Dashboard", wait: 900);
        var others = dash.Widgets.Where(w => w.Key != "bills").ToList();
        bool shownBefore = dash.Widgets.Any(w => w.Key == "bills");
        try
        {
            settings.Currency = "EUR";
            settings.DashboardBillsPeriod = "week";
            await SplitReset200(vm);
            await AheadSeed200Async();
            foreach (var w in others) dash.HideWidgetCommand.Execute(w);
            var bills = await Widget200Async<UpcomingBillsWidget>(vm, "bills");
            Svc<ToastService>().Toasts.Clear();
            await Task.Delay(900);
            Capture(window, Path.Combine(dir, "bills-ahead.png"));
            settings.Theme = "graphite";
            await Task.Delay(900);
            Capture(window, Path.Combine(dir, "bills-ahead-dark.png"));
            var marks = FindVisuals<System.Windows.Controls.TextBlock>(window).Count(x => x.IsVisible && x.Text == Glyphs.Warning);
            Check(log, bills.HasShort && marks >= 3, $"pictures: bills-ahead, bills-ahead-dark ({marks} warning marks in sight)");
        }
        finally
        {
            settings.Theme = theme;
            settings.Currency = currency;
            settings.DashboardBillsPeriod = period;
            await AheadClean200Async();
            if (!shownBefore && dash.Widgets.OfType<UpcomingBillsWidget>().FirstOrDefault() is { } w) dash.HideWidgetCommand.Execute(w);
            foreach (var o in others)
                if (dash.HiddenWidgets.Contains(o)) dash.ShowWidgetCommand.Execute(o);
            auto.Start();
        }
    }
}
#endif
