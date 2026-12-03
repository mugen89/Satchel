using System.Globalization;
using Satchel.Data;
using Satchel.Models;
using Satchel.ViewModels;

namespace Satchel.Services;

/// <summary>What a date from another tab is, so the calendar can move it to another day (1.5.19).</summary>
/// <param name="Kind">bill, loan, goal, project, milestone, countdown, bucket, file, account, invoice, course, visit, skill, stock, homejob or warranty.</param>
/// <param name="Date">The day (and time) it's on now.</param>
public sealed record CalendarMove(string Kind, int Id, DateTime Date);

/// <summary>A move made: what the toast says, and how to undo it (null: nothing changed, the text says why).</summary>
public sealed record CalendarMoveResult(string Text, Func<Task>? Undo);

/// <summary>
/// Dragging a bill, a deadline, an expiry date… to another day on the calendar changes it in its own tab (1.5.19). Only the
/// date's columns are written; the tab's page, if it's open in the background, is let go first so it reads the change.
/// </summary>
public sealed class CalendarMoves
{
    private readonly DataStore _store;
    private readonly Ledger _ledger;
    private readonly FileVault _files;
    private readonly HealthService _health;
    private readonly StockService _stocks;
    private readonly HomeService _home;
    private readonly MealService _meals;

    public CalendarMoves(DataStore store, Ledger ledger, FileVault files, HealthService health, StockService stocks, HomeService home, MealService meals)
    {
        _meals = meals;
        _store = store;
        _ledger = ledger;
        _files = files;
        _health = health;
        _stocks = stocks;
        _home = home;
    }

    /// <summary>The pages that keep their own copy of these (let go before the change, so they read it fresh).</summary>
    public static string[] PagesOf(string kind) => kind switch
    {
        "bill" or "loan" or "goal" => ["Money"],
        "project" or "milestone" => ["Projects"],
        "countdown" => ["Clock", "Bucket"],
        "bucket" => ["Bucket"],
        "file" or "invoice" => ["Files"],
        "account" => ["Vault"],
        "course" => ["Learning"],
        "visit" => ["Health"],
        "skill" => ["Skills"],
        "stock" => ["Stocks"],
        "homejob" or "warranty" => ["HomeCar"],
        "meal" => ["Meals"],
        _ => []
    };

    public static string Day(DateTime d) => d.ToString("ddd d MMM", CultureInfo.CurrentCulture);

    public static string Ordinal(int n) => n + (n % 100 is 11 or 12 or 13 ? "th" : (n % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" });

    /// <summary>The new day, keeping the old time of day.</summary>
    private static DateTime Keep(DateTime? old, DateTime to) => to.Date + (old?.TimeOfDay ?? TimeSpan.Zero);

    /// <summary>
    /// Moves it to the day <paramref name="to"/> — and to its time when <paramref name="withTime"/> (dropped on the week's
    /// hours). <paramref name="title"/> is what the calendar called it.
    /// </summary>
    public async Task<CalendarMoveResult?> MoveAsync(INavigator nav, CalendarMove move, string title, DateTime to, bool withTime)
    {
        await ForgetAsync(nav, move.Kind);
        var result = await ApplyAsync(move, title, to, withTime);
        if (result?.Undo is not { } undo) return result;
        // the page may have been opened (and kept) since: it lets go again before the date goes back
        return result with { Undo = async () => { await ForgetAsync(nav, move.Kind); await undo(); } };
    }

    private static async Task ForgetAsync(INavigator nav, string kind)
    {
        foreach (var page in PagesOf(kind)) await nav.ForgetPageAsync(page);
    }

    private async Task<CalendarMoveResult?> ApplyAsync(CalendarMove move, string title, DateTime to, bool withTime)
    {
        var moved = $"Moved “{title}” to {Day(to)}";
        switch (move.Kind)
        {
            case "bill":
                return await ChangeAsync<Subscription>(move.Id, s =>
                {
                    // The day dragged may be the next payment or a later one: the whole schedule moves by as much.
                    var delta = to.Date - move.Date.Date;
                    if (delta == TimeSpan.Zero) return null;
                    var old = s.NextDue;
                    s.NextDue = old + delta;
                    return () => s.NextDue = old;
                }, s => s.Cycle == BillingCycle.Once
                    ? $"{s.Name} is due on {Day(s.NextDue)} now"
                    : $"{s.Name}: every payment moves {DaysText(to.Date - move.Date.Date)} — next due {Day(s.NextDue)}",
                    _ledger.NotifyChanged, nameof(Subscription.NextDue));

            case "loan":
            {
                var result = await ChangeAsync<MoneyLoan>(move.Id, l =>
                {
                    var old = l.PaymentDay;
                    if (old == to.Day) return null;
                    l.PaymentDay = to.Day;
                    return () => l.PaymentDay = old;
                }, l => $"{l.Name} is paid on the {Ordinal(l.PaymentDay)} of each month now", _ledger.NotifyChanged, nameof(MoneyLoan.PaymentDay));
                return result ?? new CalendarMoveResult($"“{title}” is paid on the {Ordinal(to.Day)} of each month already: drop it on another day of the month", null);
            }

            case "goal":
                return await ChangeAsync<MoneyGoal>(move.Id, g => Set(g.TargetDate, Keep(g.TargetDate, to), v => g.TargetDate = v), _ => moved,
                    _ledger.NotifyChanged, nameof(MoneyGoal.TargetDate));

            case "project":
                return await ChangeAsync<Project>(move.Id, p => Set(p.DueDate, Keep(p.DueDate, to), v => p.DueDate = v), _ => moved, null, nameof(Project.DueDate));

            case "milestone":
                return await ChangeAsync<Milestone>(move.Id, m => Set(m.DueDate, Keep(m.DueDate, to), v => m.DueDate = v), _ => moved, null, nameof(Milestone.DueDate));

            case "countdown":
                return await ChangeAsync<Countdown>(move.Id, c =>
                {
                    var old = c.Date;
                    DateTime target;
                    if (c.Yearly)
                    {
                        // every year: the day and month change, the year it started stays (a 29 February takes the year dropped on)
                        target = to.Month == 2 && to.Day == 29 && !DateTime.IsLeapYear(old.Year)
                            ? to.Date + old.TimeOfDay
                            : new DateTime(old.Year, to.Month, to.Day) + old.TimeOfDay;
                    }
                    else target = Keep(old, to);
                    if (target == old) return null;
                    c.Date = target;
                    return () => c.Date = old;
                }, c => c.Yearly ? $"{title.Trim()}: every year on {to:d MMMM} now" : moved, null, nameof(Countdown.Date));

            case "bucket":
                return await ChangeAsync<BucketItem>(move.Id, b => Set(b.TargetDate, Keep(b.TargetDate, to), v => b.TargetDate = v), _ => moved, null, nameof(BucketItem.TargetDate));

            case "file":
                return await ChangeAsync<VaultFile>(move.Id, f => Set(f.ExpiresAt, Keep(f.ExpiresAt, to), v => f.ExpiresAt = v), _ => moved,
                    _files.NotifyChanged, nameof(VaultFile.ExpiresAt));

            case "account":
                return await ChangeAsync<VaultAccount>(move.Id, a => Set(a.ExpiresAt, Keep(a.ExpiresAt, to), v => a.ExpiresAt = v), _ => moved, null, nameof(VaultAccount.ExpiresAt));

            case "invoice":
                return await ChangeAsync<VaultFile>(move.Id, f =>
                {
                    var invoice = VaultInvoice.Parse(f.InvoiceJson);
                    if (invoice.PaidOn != null || invoice.DueOn is not { } due || due.Date == to.Date) return null;
                    var old = f.InvoiceJson;
                    invoice.DueOn = Keep(due, to);
                    f.InvoiceJson = invoice.ToJson();
                    return () => f.InvoiceJson = old;
                }, _ => moved, _files.NotifyChanged, nameof(VaultFile.InvoiceJson));

            case "course":
                return await ChangeAsync<Course>(move.Id, c => Set(c.TargetDate, Keep(c.TargetDate, to), v => c.TargetDate = v), _ => moved, null, nameof(Course.TargetDate));

            case "visit":
                return await ChangeAsync<HealthVisit>(move.Id, v =>
                {
                    DateTime oldDate = v.Date;
                    bool oldHasTime = v.HasTime;
                    var target = withTime ? to : Keep(oldDate, to);
                    if (target == oldDate && (!withTime || oldHasTime)) return null;
                    v.Date = target;
                    if (withTime) v.HasTime = true;
                    return () => { v.Date = oldDate; v.HasTime = oldHasTime; };
                }, v => withTime ? $"Moved “{title}” to {Day(v.Date)}, {Core.Format.Time(v.Date)}" : moved, _health.RaiseChanged,
                    nameof(HealthVisit.Date), nameof(HealthVisit.HasTime));

            case "homejob":
                return await ChangeAsync<HomeJob>(move.Id, j => Set(j.DueOn, Keep(j.DueOn, to), v => j.DueOn = v), _ => moved, _home.RaiseChanged, nameof(HomeJob.DueOn));

            case "warranty":
                return await ChangeAsync<HomeItem>(move.Id, i => Set(i.WarrantyUntil, Keep(i.WarrantyUntil, to), v => i.WarrantyUntil = v), i => $"The warranty on {i.DisplayName} ends on {Day(to)} now",
                    _home.RaiseChanged, nameof(HomeItem.WarrantyUntil));

            case "meal":
                return await ChangeAsync<MealEntry>(move.Id, m =>
                {
                    var old = m.Date;
                    if (old.Date == to.Date) return null;
                    m.Date = to.Date;
                    return () => m.Date = old;
                }, m => $"Moved “{m.DisplayTitle}” to {Day(m.Date)}", _meals.RaiseChanged, nameof(MealEntry.Date));

            case "skill":
                return await ChangeAsync<SkillMilestone>(move.Id, m => Set(m.TargetDate, Keep(m.TargetDate, to), v => m.TargetDate = v), _ => moved, null, nameof(SkillMilestone.TargetDate));

            case "stock":
            {
                var stock = await _store.FindAsync<Stock>(move.Id);
                if (stock?.EventDate is not { } old) return null;
                var target = Keep(old, to);
                if (target == old) return null;
                stock.EventDate = target;
                await _stocks.SaveFieldsAsync(stock, nameof(Stock.EventDate));
                return new CalendarMoveResult(moved, async () =>
                {
                    stock.EventDate = old;
                    await _stocks.SaveFieldsAsync(stock, nameof(Stock.EventDate));
                });
            }
        }
        return null;
    }

    private static string DaysText(TimeSpan delta) => Math.Abs(delta.Days) switch
    {
        1 => delta.Days > 0 ? "a day later" : "a day earlier",
        var n => delta.Days > 0 ? $"{n} days later" : $"{n} days earlier"
    };

    /// <summary>Sets a date column when it changes: the way back, or null when it's already that day.</summary>
    private static Action? Set(DateTime? old, DateTime value, Action<DateTime?> set)
    {
        if (old == value) return null;
        set(value);
        return () => set(old);
    }

    /// <summary>
    /// Reads one item, changes it (<paramref name="change"/> returns the way back, or null when nothing changes) and writes only
    /// <paramref name="columns"/>, so whatever else changed meanwhile stays. The undo writes the old values back the same way.
    /// </summary>
    private async Task<CalendarMoveResult?> ChangeAsync<T>(int id, Func<T, Action?> change, Func<T, string> text, Action? notify, params string[] columns) where T : Entity
    {
        var item = await _store.FindAsync<T>(id);
        if (item == null) return null;
        var back = change(item);
        if (back == null) return null;
        var names = columns.Append(nameof(Entity.UpdatedAt)).ToArray();
        item.Touch();
        await _store.SaveColumnsAsync(item, names);
        notify?.Invoke();
        var message = text(item);
        return new CalendarMoveResult(message, async () =>
        {
            back();
            item.Touch();
            await _store.SaveColumnsAsync(item, names);
            notify?.Invoke();
        });
    }
}
