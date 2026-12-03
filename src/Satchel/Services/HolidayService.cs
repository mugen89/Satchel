using Microsoft.EntityFrameworkCore;
using Satchel.Data;
using Satchel.Models;

namespace Satchel.Services;

/// <summary>
/// The holidays you keep (1.5.19), loaded once after unlocking and again when they, the "Show holidays" switch or what's
/// private change — for the calendar, the Today page and the little calendars of the date pickers.
/// </summary>
public sealed class HolidayService
{
    private readonly DataStore _store;
    private readonly SettingsService _settings;
    private List<CalendarHoliday> _all = [];
    private int _version;

    public HolidayService(DataStore store, SettingsService settings, PrivacyService privacy)
    {
        _store = store;
        _settings = settings;
        settings.Changed += name =>
        {
            if (name == nameof(AppSettings.ShowHolidays)) Changed?.Invoke();
        };
        privacy.VisibilityChanged += () => _ = LoadAsync();
        privacy.TabsChanged += () => _ = LoadAsync();
        // one marked private some other way (its Undo toast): hidden at once, or back
        privacy.ItemChanged += item => { if (item is CalendarHoliday) _ = LoadAsync(); };
    }

    /// <summary>Every holiday, those turned off too (in their order).</summary>
    public IReadOnlyList<CalendarHoliday> All => _all;

    /// <summary>What the calendars show: the holidays turned on, or none while "Show holidays" is off.</summary>
    public IReadOnlyList<CalendarHoliday> Active => _settings.Current.ShowHolidays ? _all.Where(h => h.IsEnabled).ToList() : [];

    public bool IsLoaded { get; private set; }

    /// <summary>The holidays, the switch or what's shown changed: draw them again.</summary>
    public event Action? Changed;

    public async Task LoadAsync()
    {
        int version = ++_version;
        List<CalendarHoliday> list;
        try { list = await _store.ListAsync<CalendarHoliday>(q => q.OrderBy(h => h.SortOrder).ThenBy(h => h.Id)); }
        catch (Exception ex)
        {
            App.Log("Holidays", ex);
            return;
        }
        if (version != _version) return;
        _all = list;
        IsLoaded = true;
        Changed?.Invoke();
    }

    /// <summary>Locked: nothing of them stays in memory.</summary>
    public void Clear()
    {
        _version++;
        _all = [];
        IsLoaded = false;
        Changed?.Invoke();
    }

    /// <summary>The holidays shown in [from, to), by day.</summary>
    public Dictionary<DateTime, HolidayMark> Marks(DateTime from, DateTime to) => HolidayCalendar.ByDay(Active, from, to);

    /// <summary>What a save did: its counts (for the toast) and the rows it added (for Undo).</summary>
    public sealed record SaveResult(int Added, int Changed, int Deleted, int MadePrivate, IReadOnlyList<int> AddedIds);

    /// <summary>
    /// Saves the holiday manager's list against the one it opened with (<paramref name="from"/>; left out, the holidays
    /// loaded): the new ones added, the changed ones written, the ones taken off deleted. Holidays the manager didn't show
    /// (private ones while those are hidden) are left alone, even if they're shown by now.
    /// </summary>
    public async Task<SaveResult> SaveAsync(IReadOnlyList<CalendarHoliday> edited, IReadOnlyList<CalendarHoliday>? from = null)
    {
        var before = (from ?? _all).ToDictionary(h => h.Id);
        for (int i = 0; i < edited.Count; i++) edited[i].SortOrder = i;
        var added = edited.Where(h => h.Id == 0).ToList();
        // changed = something of its own; the ones that only moved up the list (one above went) are written, not counted
        var changed = new List<CalendarHoliday>();
        var moved = new List<CalendarHoliday>();
        foreach (var h in edited.Where(h => h.Id != 0))
        {
            if (!before.TryGetValue(h.Id, out var old)) continue;
            if (!old.SameAs(h, withOrder: false)) changed.Add(h);
            else if (!old.SortOrder.Equals(h.SortOrder)) moved.Add(h);
        }
        var keep = edited.Where(h => h.Id != 0).Select(h => h.Id).ToHashSet();
        var deleted = before.Values.Where(h => !keep.Contains(h.Id)).ToList();
        int madePrivate = added.Count(h => h.IsPrivate) + changed.Count(h => h.IsPrivate && !before[h.Id].IsPrivate);
        foreach (var h in added.Concat(changed)) h.UpdatedAt = DateTime.Now;
        await _store.RunAsync(db =>
        {
            if (deleted.Count > 0) db.RemoveRange(deleted);
            if (changed.Count + moved.Count > 0) db.UpdateRange(changed.Concat(moved));
            if (added.Count > 0) db.AddRange(added);
            db.SaveChanges();
        });
        await LoadAsync();
        return new SaveResult(added.Count, changed.Count, deleted.Count, madePrivate, added.Select(h => h.Id).ToList());
    }

    /// <summary>
    /// Undoes a save (the manager's Undo): the rows it added go, and the holidays it started from are as they were — the same
    /// rows, the deleted ones back as new rows. Holidays it didn't touch (private ones it didn't show) stay as they are.
    /// </summary>
    public async Task RestoreAsync(IReadOnlyList<CalendarHoliday> before, IReadOnlyCollection<int> addedIds)
    {
        await _store.RunAsync(db =>
        {
            // (queries don't track here: rows are written with Update/Remove/Add)
            var ids = db.Holidays.IgnoreQueryFilters().Select(h => h.Id).ToHashSet();
            // first: a row added in place of one deleted can have its id
            foreach (var id in addedIds)
                if (ids.Remove(id)) db.Holidays.Remove(new CalendarHoliday { Id = id });
            foreach (var old in before)
            {
                var copy = old.Copy();
                if (ids.Contains(old.Id)) db.Holidays.Update(copy);
                else
                {
                    copy.Id = 0;
                    db.Holidays.Add(copy);
                }
            }
            db.SaveChanges();
        });
        await LoadAsync();
    }
}
