using System.Windows.Threading;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.ViewModels;

namespace Satchel.Services;

/// <summary>
/// 2.0.0: a bill or subscription on auto-pay pays itself on its due date — the payment is logged on that date for the amount
/// it stands at (into the ledger too, when it has an account to pay from and is in your currency) and the due date moves on;
/// a toast says so, with Undo. Due dates that came while Satchel was closed are caught up when it opens, each on its own
/// date — those of the last <see cref="CatchUpDays"/> days: one due longer ago is left to you (it may not be paid any more).
/// One you undid isn't paid again by itself. Nothing is paid while Money is private and hidden (it catches up after).
/// </summary>
public sealed class AutoPayService
{
    public const int CatchUpDays = 45;

    private readonly DataStore _store;
    private readonly Ledger _ledger;
    private readonly ToastService _toasts;
    private readonly SettingsService _settings;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMinutes(1) };
    private bool _checking;

    public AutoPayService(DataStore store, Ledger ledger, ToastService toasts, SettingsService settings)
    {
        _store = store;
        _ledger = ledger;
        _toasts = toasts;
        _settings = settings;
        _timer.Tick += async (_, _) => await CheckAsync();
    }

    /// <summary>Bills paid by themselves, or taken back: the pages that show them read them again.</summary>
    public event Action? Changed;

    /// <summary>
    /// Before anything is paid, the pages save what they hold unsaved (a bill edited in Money a moment ago would otherwise
    /// write its old due date back after, and be paid twice).
    /// </summary>
    public Func<Task>? SaveFirst { get; set; }

    public void Start()
    {
        _timer.Start();
        _ = CheckAsync();
    }

    public void Stop() => _timer.Stop();

    /// <summary>"id:yyyy-MM-dd" — a due date you took the automatic payment back for.</summary>
    private static string Key(int id, DateTime due) => $"{id}:{due:yyyy-MM-dd}";

    /// <summary>Pays what's due on auto-pay — by today, or by <paramref name="today"/> (for the checks). What it paid.</summary>
    public async Task<IReadOnlyList<BillPayment>> CheckAsync(DateTime? today = null)
    {
        if (_checking || !Security.Crypto.IsUnlocked || PrivacyState.IsTabHidden("Money")) return [];
        _checking = true;
        var paid = new List<BillPayment>();
        try
        {
            var day = (today ?? DateTime.Today).Date;
            var undone = _settings.Current.AutoPayUndone.ToHashSet(StringComparer.Ordinal);
            async Task<List<Subscription>> DueAsync() => (await _store.ListAsync<Subscription>(q => q.Where(s => s.AutoPay && s.IsActive)))
                .Where(s => s.NextDue.Date <= day && s.NextDue.Date >= day.AddDays(-CatchUpDays) && !undone.Contains(Key(s.Id, s.NextDue)))
                .OrderBy(s => s.NextDue)
                .ToList();
            var due = await DueAsync();
            if (due.Count > 0 && SaveFirst is { } save)
            {
                await save();
                due = await DueAsync();
            }
            var main = _settings.Current.Currency;
            foreach (var s in due)
            {
                // each due date gone by was paid on its day (a weekly one, up to seven); one you undid stops it there
                for (int n = 0; n < 62 && s.IsActive && s.NextDue.Date <= day && !undone.Contains(Key(s.Id, s.NextDue)); n++)
                    paid.Add(await BillPay.AutoPayAsync(s, _store, _ledger, main));
                s.UpdatedAt = DateTime.Now;
                await _store.UpdateAsync(s);
            }
        }
        catch (Exception ex)
        {
            App.Log("Auto-pay", ex);
        }
        finally
        {
            _checking = false;
        }
        if (paid.Count == 0) return paid;
        _ledger.NotifyChanged();
        Changed?.Invoke();
        _toasts.Show(Message(paid), ToastKind.Success, "Undo", async () =>
        {
            try { await UndoAsync(paid); }
            catch (Exception ex) { App.Log("Auto-pay: undo", ex); }
        });
        return paid;
    }

    /// <summary>
    /// "Paid by itself: StreamBox 9.99 € — next due Thu, 8 Jan · in the ledger"; a date gone by says when; several: "Paid by
    /// themselves: StreamBox, Gym and Cloud backup (4 payments) · in the ledger".
    /// </summary>
    public static string Message(IReadOnlyList<BillPayment> paid)
    {
        bool ledger = paid.Any(p => p.Entry != null);
        if (paid.Count == 1)
        {
            var p = paid[0];
            var money = Subscription.FormatMoney(p.Payment.Amount, p.Payment.Currency);
            var on = p.Payment.Date.Date == DateTime.Today ? "" : $" on {Format.FriendlyDay(p.Payment.Date)}";
            var next = !p.Item.IsActive ? "" : $" — next due {Next(p.Item.NextDue)}";
            return $"Paid by itself: {p.Item.Name} {money}{on}{next}" + (ledger ? " · in the ledger" : "");
        }
        var names = paid.Select(p => p.Item.Name).Distinct().ToList();
        var list = names.Count switch
        {
            1 => names[0],
            2 => $"{names[0]} and {names[1]}",
            3 => $"{names[0]}, {names[1]} and {names[2]}",
            _ => $"{names[0]}, {names[1]} and {names.Count - 2} more"
        };
        return $"Paid by themselves: {list} ({paid.Count} payments)" + (ledger ? " · in the ledger" : "");
    }

    private static string Next(DateTime due)
    {
        var text = Format.FriendlyDay(due);
        return (due.Date - DateTime.Today).Days is 0 or 1 ? text.ToLowerInvariant() : text;
    }

    /// <summary>Takes the payments back (the earliest due date returns) and keeps them from being paid again by themselves.</summary>
    public async Task UndoAsync(IReadOnlyList<BillPayment> paid)
    {
        var undone = _settings.Current.AutoPayUndone;
        foreach (var group in paid.GroupBy(p => p.Item.Id))
        {
            // the item as saved now (a page may have read it again since)
            var item = await _store.FindAsync<Subscription>(group.Key) ?? group.First().Item;
            foreach (var p in group.Reverse()) await BillPay.UndoAsync(p, _ledger, item);
            item.UpdatedAt = DateTime.Now;
            await _store.UpdateAsync(item);
            undone.Add(Key(item.Id, item.NextDue));
        }
        // a due date long gone needn't be remembered
        var cutoff = DateTime.Today.AddDays(-CatchUpDays - 15).ToString("yyyy-MM-dd");
        _settings.Current.AutoPayUndone = [.. undone.Distinct().Where(k => string.CompareOrdinal(k[(k.IndexOf(':') + 1)..], cutoff) >= 0)];
        _settings.ScheduleSave();
        _ledger.NotifyChanged();
        Changed?.Invoke();
    }
}
