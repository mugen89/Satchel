#if DEBUG
using System.IO;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels;

namespace Satchel;

/// <summary>
/// 2.0.0 (42): bills and subscriptions on auto-pay pay themselves on their due date — each due date gone by on its own date
/// (a month and more ago too, up to 45 days), into the ledger with an account in your currency, not in another currency;
/// a one-off done after; one due long ago, one not on auto-pay, not due yet or cancelled left alone; a toast with Undo (the
/// payments and their entries go, the dates come back, and they aren't paid again by themselves); paid by hand, the next
/// date pays itself again; Money → Bills open with an edit not saved yet: kept, and the page catches up at once (nothing
/// writes the old date back); the Upcoming bills widget catches up too. Made-up bills; nothing leaves the computer.
/// </summary>
internal static partial class DebugAutomation
{
    private const string Ap200 = " (auto-pay test)";

    private static async Task AutoPayClean200Async()
    {
        var store = Svc<DataStore>();
        var ids = store.Run(db => db.Subscriptions.IgnoreQueryFilters().AsEnumerable().Where(s => s.Name.EndsWith(Ap200, StringComparison.Ordinal)).Select(s => s.Id).ToList());
        if (ids.Count > 0)
            await store.RunAsync(db =>
                db.MoneyEntries.IgnoreQueryFilters().Where(e => e.SubscriptionId != null && ids.Contains(e.SubscriptionId.Value)).ExecuteDelete()
                + db.Payments.IgnoreQueryFilters().Where(p => ids.Contains(p.SubscriptionId)).ExecuteDelete()
                + db.Subscriptions.IgnoreQueryFilters().Where(s => ids.Contains(s.Id)).ExecuteDelete());
        var ledger = Svc<Ledger>();
        foreach (var a in (await ledger.LoadAsync()).Accounts.Where(a => a.Name == "Auto-pay account" + Ap200 && !a.IsArchived).ToList())
        {
            a.IsArchived = true;
            await ledger.SaveAsync(a);
        }
    }

    private static Subscription ApItem200(string name, decimal amount, BillingCycle cycle, int dueIn, MoneyKind kind = MoneyKind.Subscription, string currency = "EUR",
        int? account = null, bool auto = true, bool active = true) =>
        new()
        {
            Name = name + Ap200, Amount = amount, Cycle = cycle, NextDue = DateTime.Today.AddDays(dueIn), Kind = kind, Currency = currency, AccountId = account,
            AutoPay = auto, IsActive = active, Category = "Other"
        };

    private static Subscription ApSaved200(Subscription s) => Svc<DataStore>().Run(db => db.Subscriptions.IgnoreQueryFilters().First(x => x.Id == s.Id));

    private static List<Payment> ApPays200(Subscription s) =>
        Svc<DataStore>().Run(db => db.Payments.IgnoreQueryFilters().Where(p => p.SubscriptionId == s.Id).OrderBy(p => p.Date).ToList());

    private static async Task<MoneyAccount> ApAccount200()
    {
        var ledger = Svc<Ledger>();
        await ledger.SeedAsync();
        var account = new MoneyAccount { Name = "Auto-pay account" + Ap200, Type = MoneyAccountType.Checking, Opening = 1000, OpeningDate = DateTime.Today.AddDays(-120), SortOrder = 99, Color = "teal" };
        await ledger.SaveAsync(account);
        return account;
    }

    private static async Task AutoPayDue200Async(MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var store = Svc<DataStore>();
        var ledger = Svc<Ledger>();
        var auto = Svc<AutoPayService>();
        var settings = Svc<SettingsService>().Current;
        var toasts = Svc<ToastService>();
        var today = DateTime.Today;
        var currency = settings.Currency;
        // its own minute's check mustn't run in between
        auto.Stop();
        try
        {
            settings.Currency = "EUR";
            await AutoPayClean200Async();
            settings.AutoPayUndone = [];
            var account = await ApAccount200();
            var stream = ApItem200("StreamBox", 9.99m, BillingCycle.Monthly, 0, account: account.Id);
            var gym = ApItem200("Iron Gym", 30m, BillingCycle.Monthly, -40, account: account.Id);
            var veg = ApItem200("Veg Box", 12m, BillingCycle.Weekly, -2);
            var chat = ApItem200("Chat Helper", 20m, BillingCycle.Monthly, -1, currency: "USD", account: account.Id);
            var tickets = ApItem200("Concert tickets", 45m, BillingCycle.Once, -1, account: account.Id);
            var stale = ApItem200("Old Magazine", 5m, BillingCycle.Monthly, -80);
            var power = ApItem200("Power company", 70m, BillingCycle.Monthly, 0, MoneyKind.Bill, auto: false);
            var cloud = ApItem200("CloudDrive", 120m, BillingCycle.Yearly, 3);
            var cancelled = ApItem200("Cancelled plan", 8m, BillingCycle.Monthly, -1, active: false);
            var all = new[] { stream, gym, veg, chat, tickets, stale, power, cloud, cancelled };
            await store.AddRangeAsync(all);
            var ids = all.Select(s => s.Id).ToList();
            toasts.Toasts.Clear();

            var paid = await auto.CheckAsync();
            var gymPays = ApPays200(gym);
            Check(log, paid.Count == 6 && ApPays200(stream) is [{ } sp] && sp.Date == today && sp.Amount == 9.99m && sp.EntryId != null && ApSaved200(stream).NextDue.Date == today.AddMonths(1)
                       && gymPays.Count == 2 && gymPays[0].Date == today.AddDays(-40) && gymPays[1].Date == today.AddDays(-40).AddMonths(1)
                       && ApSaved200(gym).NextDue.Date == today.AddDays(-40).AddMonths(2),
                $"on auto-pay and due: paid by themselves, each on its due date — StreamBox today, Iron Gym twice (40 days ago and a month on), next {Format.FriendlyDay(ApSaved200(gym).NextDue)} ({paid.Count} payments)");
            Check(log, ApPays200(veg) is [{ } vp] && vp.Date == today.AddDays(-2) && vp.EntryId == null && ApSaved200(veg).NextDue.Date == today.AddDays(5) && vp.Note.Contains("auto-pay", StringComparison.Ordinal),
                "a weekly one without an account: logged (not in the ledger), next in five days, the payment noted as auto-pay");
            Check(log, ApPays200(chat) is [{ } cp] && cp.EntryId == null && cp.Currency == "USD" && ApSaved200(chat).NextDue.Date == today.AddDays(-1).AddMonths(1),
                "one in another currency: logged, not in the ledger (what it cost in yours isn't known)");
            Check(log, ApPays200(tickets).Count == 1 && !ApSaved200(tickets).IsActive, "a one-off: paid, and done");
            Check(log, ApPays200(stale).Count == 0 && ApSaved200(stale).NextDue.Date == today.AddDays(-80) && ApPays200(power).Count == 0 && ApPays200(cloud).Count == 0
                       && ApPays200(cancelled).Count == 0,
                "not paid: one due 80 days ago (left to you), one not on auto-pay, one not due yet, one cancelled");
            var balance = (await ledger.LoadAsync()).Balances().GetValueOrDefault(account.Id);
            Check(log, balance == 1000m - 9.99m - 30m - 30m - 45m, $"into the ledger: the account down by what was paid from it ({balance:0.00})");
            var toast = toasts.Toasts.LastOrDefault();
            Check(log, toast?.Message == $"Paid by themselves: Iron Gym{Ap200}, Veg Box{Ap200} and 3 more (6 payments) · in the ledger" && toast.ActionText == "Undo",
                $"a toast says so, with Undo: “{toast?.Message}”");
            Check(log, (await auto.CheckAsync()).Count == 0, "checked again: nothing more to pay");

            // Undo: the payments and their entries go, the dates come back — and they wait for you
            UndoLast200();
            await Until(() => store.Run(db => db.Payments.IgnoreQueryFilters().Count(p => ids.Contains(p.SubscriptionId))) == 0 && ApSaved200(tickets).IsActive, 60);
            await Task.Delay(300);
            var back = (await ledger.LoadAsync()).Balances().GetValueOrDefault(account.Id);
            Check(log, ApSaved200(stream).NextDue.Date == today && ApSaved200(gym).NextDue.Date == today.AddDays(-40) && ApSaved200(veg).NextDue.Date == today.AddDays(-2)
                       && ApSaved200(tickets).IsActive && back == 1000m && settings.AutoPayUndone.Count == 5,
                $"Undo: the payments and their entries go, the due dates come back ({back:0.00}; {settings.AutoPayUndone.Count} remembered)");
            Check(log, (await auto.CheckAsync()).Count == 0, "and they aren't paid again by themselves (they wait for you)");

            // a single one says what and when
            var single = AutoPayService.Message([new BillPayment(stream, new Payment { Amount = 9.99m, Currency = "EUR", Date = today.AddDays(-2) }, null, today.AddDays(-2), null, true)]);
            Check(log, single == $"Paid by itself: StreamBox{Ap200} 9.99 € on {Format.FriendlyDay(today.AddDays(-2))} — next due {Format.FriendlyDay(stream.NextDue)}"
                       || single.StartsWith($"Paid by itself: StreamBox{Ap200} ", StringComparison.Ordinal) && single.Contains(" on ", StringComparison.Ordinal),
                $"one payment: “{single}”");

            // paid by hand: its next due date pays itself again
            var fresh = ApSaved200(stream);
            var byHand = await BillPay.PayAsync(fresh, store, ledger, Svc<DialogService>(), settings.Currency, await ledger.LoadAsync());
            await store.UpdateAsync(fresh);
            var later = await auto.CheckAsync(today.AddMonths(1));
            Check(log, byHand != null && later.Any(p => p.Item.Id == stream.Id && p.Payment.Date == today.AddMonths(1)) && later.All(p => p.Item.Id != gym.Id && p.Item.Id != veg.Id),
                "paid by hand: its next due date pays itself again (the ones you undid still wait)");
        }
        finally
        {
            await AutoPayClean200Async();
            settings.AutoPayUndone = [];
            settings.Currency = currency;
            toasts.Toasts.Clear();
            auto.Start();
        }
    }

    private static async Task AutoPayPages200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var store = Svc<DataStore>();
        var auto = Svc<AutoPayService>();
        var settings = Svc<SettingsService>().Current;
        var toasts = Svc<ToastService>();
        var shell = vm.Shell!;
        var today = DateTime.Today;
        var currency = settings.Currency;
        auto.Stop();
        bool billsShown = (await PageAsync<DashboardViewModel>(vm, "Dashboard", wait: 600)).Widgets.Any(w => w.Key == "bills");
        try
        {
            settings.Currency = "EUR";
            await AutoPayClean200Async();
            settings.AutoPayUndone = [];
            await SplitReset200(vm);
            var account = await ApAccount200();
            var stream = ApItem200("StreamBox", 9.99m, BillingCycle.Monthly, 0, account: account.Id);
            await store.AddAsync(stream);

            // the Upcoming bills widget on the dashboard: due today
            var bills = await Widget200Async<UpcomingBillsWidget>(vm, "bills");
            bool before = bills.Items.Any(r => r.Bill?.Id == stream.Id && r.Date.Date == today);

            // Money → Bills open, the bill being edited (not saved yet)
            var money = await PageAsync<MoneyViewModel>(vm, "Money", new MoneyTarget("Bills"), 1200);
            await money.Bills.LoadAsync();
            await money.Bills.OpenAsync(stream.Id);
            var mine = money.Bills.Items.First(s => s.Id == stream.Id);
            mine.Notes = "Family plan";
            toasts.Toasts.Clear();
            var paid = await auto.CheckAsync();
            Subscription? Shown() => shell.GetPage<MoneyViewModel>("Money")?.Bills.Items.FirstOrDefault(s => s.Id == stream.Id);
            await Until(() => Shown()?.NextDue.Date == today.AddMonths(1), 60);
            var saved = ApSaved200(stream);
            await Until(() => shell.GetPage<MoneyViewModel>("Money")?.Bills.Selected?.Id == stream.Id, 30);
            Check(log, paid.Count == 1 && Shown()?.NextDue.Date == today.AddMonths(1) && saved.NextDue.Date == today.AddMonths(1) && saved.Notes == "Family plan"
                       && shell.GetPage<MoneyViewModel>("Money")?.Bills.Selected?.Id == stream.Id,
                $"Money → Bills open, the bill being edited: the edit is kept, the page shows the next due date at once ({Shown()?.DueText}), the bill still open");
            await Task.Delay(400);
            Capture(window, Path.Combine(dir, "autopay-bills.png"));
            // the page's own save comes a moment after an edit: it mustn't write the old date back
            await Task.Delay(2500);
            if (shell.GetPage<MoneyViewModel>("Money") is { } m) await m.FlushAsync();
            Check(log, ApSaved200(stream).NextDue.Date == today.AddMonths(1) && ApPays200(stream).Count == 1 && (await auto.CheckAsync()).Count == 0,
                "…and it stays so: nothing writes the old date back, paid once");

            bills = await Widget200Async<UpcomingBillsWidget>(vm, "bills");
            await Until(() => !bills.Items.Any(r => r.Bill?.Id == stream.Id && r.Date.Date == today), 40);
            Check(log, before && !bills.Items.Any(r => r.Bill?.Id == stream.Id && r.Date.Date == today),
                "the Upcoming bills widget: due today before, not after (paid)");
        }
        finally
        {
            var dash = await PageAsync<DashboardViewModel>(vm, "Dashboard", wait: 600);
            if (!billsShown && dash.Widgets.OfType<UpcomingBillsWidget>().FirstOrDefault() is { } w) dash.HideWidgetCommand.Execute(w);
            await AutoPayClean200Async();
            settings.AutoPayUndone = [];
            settings.Currency = currency;
            toasts.Toasts.Clear();
            auto.Start();
        }
    }
}
#endif
