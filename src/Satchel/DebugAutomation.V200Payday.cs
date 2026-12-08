#if DEBUG
using System.Globalization;
using System.IO;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels;

namespace Satchel;

/// <summary>
/// 2.0.0 (45): Upcoming bills until payday — a third choice next to Week and Month: today up to the day before the money
/// month starts again (Money → Setup), so what still has to go out before the next salary; a bill due on payday itself is
/// the next month's; remembered like the others; the 1st as the start: to the end of this month. Made-up bills.
/// </summary>
internal static partial class DebugAutomation
{
    private const string Pd200 = " (payday test)";

    private static async Task PaydayClean200Async()
    {
        var store = Svc<DataStore>();
        var ids = store.Run(db => db.Subscriptions.IgnoreQueryFilters().AsEnumerable().Where(s => s.Name.EndsWith(Pd200, StringComparison.Ordinal)).Select(s => s.Id).ToList());
        await store.RunAsync(db => db.Payments.IgnoreQueryFilters().Where(p => ids.Contains(p.SubscriptionId)).ExecuteDelete()
                                   + db.Subscriptions.IgnoreQueryFilters().Where(s => ids.Contains(s.Id)).ExecuteDelete());
        Svc<Ledger>().NotifyChanged();
    }

    private static async Task PaydayWidget200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        var (currency, period, start) = (settings.Currency, settings.DashboardBillsPeriod, settings.MoneyMonthStart);
        var ledger = Svc<Ledger>();
        var store = Svc<DataStore>();
        var dash0 = await PageAsync<DashboardViewModel>(vm, "Dashboard", wait: 600);
        bool shownBefore = dash0.Widgets.Any(w => w.Key == "bills");
        var others = dash0.Widgets.Where(w => w.Key != "bills").ToList();
        try
        {
            settings.Currency = "EUR";
            settings.DashboardBillsPeriod = "week";
            await SplitReset200(vm);
            await PaydayClean200Async();
            var today = DateTime.Today;
            // payday ten days from now (a day the money month can start on: up to the 28th)
            var payday = Enumerable.Range(10, 20).Select(n => today.AddDays(n)).First(d => d.Day <= 28);
            settings.MoneyMonthStart = payday.Day;
            Subscription Bill(string name, DateTime due) =>
                new() { Name = name + Pd200, Amount = 25m, Cycle = BillingCycle.Yearly, NextDue = due, Currency = "EUR", Category = "Other", Kind = MoneyKind.Subscription };
            var before = Bill("Day before payday", payday.AddDays(-1));
            var on = Bill("On payday", payday);
            var week = Bill("This week", today.AddDays(2));
            await store.AddRangeAsync(new[] { before, on, week });
            foreach (var w in others) dash0.HideWidgetCommand.Execute(w);

            var bills = await Widget200Async<UpcomingBillsWidget>(vm, "bills");
            bool weekFirst = bills.IsWeek && !bills.IsPayday;
            bills.SetPeriodCommand.Execute("payday");
            await Until(() => bills.IsPayday, 20);
            var all = UpcomingBillsWidget.RowsFor(await ledger.LoadAsync(), today, payday.AddDays(-1));
            var culture = CultureInfo.CurrentCulture;
            Check(log, weekFirst && bills.IsPayday && !bills.IsWeek && !bills.IsMonth && settings.DashboardBillsPeriod == "payday"
                       && bills.RangeText.StartsWith($"Until payday, {payday.ToString("d MMM", culture)} · ", StringComparison.Ordinal)
                       && bills.Days.Count == (payday - today).Days && bills.Days[^1].Date == payday.AddDays(-1),
                $"Payday, next to Week and Month: “{bills.RangeText}”, a bar a day up to the day before ({bills.Days.Count})");
            Check(log, all.Any(r => r.Bill?.Id == before.Id) && all.Any(r => r.Bill?.Id == week.Id) && all.All(r => r.Bill?.Id != on.Id)
                       && bills.Items.Concat(all).All(r => r.Bill?.Id != on.Id),
                "what still goes out before it — the day before payday, this week's — not one due on payday (the next salary pays it)");
            Check(log, bills.PaydayTip.Contains(payday.ToString("ddd, d MMM", culture), StringComparison.Ordinal) && bills.PaydayTip.Contains("Money → Setup", StringComparison.Ordinal),
                $"its tip says when, and where it's set: “{bills.PaydayTip}”");
            var labels = bills.Days.Where(x => x.Label.Length > 0).Count();
            Check(log, (payday - today).Days >= 7 ? labels <= 5 : labels == bills.Days.Count, $"longer than a week, the bars are labelled once a week ({labels} labels)");
            await Task.Delay(500);
            Capture(window, Path.Combine(dir, "bills-payday.png"));

            // the 1st as the start of the money month: to the end of this month
            settings.MoneyMonthStart = 1;
            bills = await Widget200Async<UpcomingBillsWidget>(vm, "bills");
            var first = new DateTime(today.Year, today.Month, 1).AddMonths(1);
            Check(log, bills.RangeText.StartsWith($"Until payday, {first.ToString("d MMM", culture)}", StringComparison.Ordinal) && bills.Days[^1].Date == first.AddDays(-1),
                $"with the 1st as its start: to the end of the month (“{bills.RangeText}”)");

            // remembered, and back to Week
            var dash = await PageAsync<DashboardViewModel>(vm, "Dashboard", wait: 300);
            await dash.RefreshAsync();
            bool kept = bills.IsPayday;
            bills.SetPeriodCommand.Execute("week");
            Check(log, kept && bills.IsWeek && settings.DashboardBillsPeriod == "week", "remembered when the dashboard reads everything again; Week again");
        }
        finally
        {
            await PaydayClean200Async();
            settings.Currency = currency;
            settings.DashboardBillsPeriod = period;
            settings.MoneyMonthStart = start;
            var dash = await PageAsync<DashboardViewModel>(vm, "Dashboard", wait: 600);
            if (!shownBefore && dash.Widgets.OfType<UpcomingBillsWidget>().FirstOrDefault() is { } w) dash.HideWidgetCommand.Execute(w);
            foreach (var o in others)
                if (dash.HiddenWidgets.Contains(o)) dash.ShowWidgetCommand.Execute(o);
        }
    }
}
#endif
