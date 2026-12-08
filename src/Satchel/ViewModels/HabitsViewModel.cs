using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels.Dialogs;

namespace Satchel.ViewModels;

/// <summary>2.0.0 Habits: a square of a habit's year.</summary>
public sealed class HabitCell(HabitDay day, string tip, bool canTap)
{
    public HabitDay Day { get; } = day;
    public int Level => Day.Level;
    /// <summary>0 nothing, then a little to all of it.</summary>
    public double Strength => Day.Level switch { 1 => 0.3, 2 => 0.5, 3 => 0.72, 4 => 1, _ => 0 };
    public bool IsEmpty => Day.Level == 0;
    /// <summary>Not a day it's meant for, still to come, or before it started: drawn as an outline.</summary>
    public bool IsOff => Day.IsFuture || Day.IsBefore || (!Day.IsDue && Day.Count == 0);
    public bool IsToday => Day.Day == DateTime.Today;
    public bool IsFuture => Day.IsFuture;
    public string Tip { get; } = tip;
    public bool CanTap { get; } = canTap;
}

/// <summary>2.0.0 Habits: a month's name over the year, at its first week's column.</summary>
public sealed record HabitMonth(string Name, double Left);

/// <summary>
/// 2.0.0 Habits (Track): daily habits (every day or some days, once or so many times a day) and weekly ones (so many times a
/// week), each with its streak, its best, the last week and its year; ticked here, on Today or from its reminder.
/// </summary>
public sealed partial class HabitsViewModel : PageViewModel, IDisposable
{
    private readonly DataStore _store;
    private readonly HabitService _habits;
    private readonly ToastService _toasts;
    private readonly DialogService _dialogs;
    private List<Habit> _all = [];
    private Dictionary<int, Dictionary<DateTime, int>> _counts = [];
    private bool _loaded;
    /// <summary>A tap of this page's own: the service's Changed is for the others.</summary>
    private bool _tapping;

    public HabitsViewModel(INavigator nav, DataStore store, HabitService habits, ToastService toasts, DialogService dialogs)
    {
        _ = nav;
        _store = store;
        _habits = habits;
        _toasts = toasts;
        _dialogs = dialogs;
        _habits.Changed += OnHabitChanged;
    }

    public override string Title => "Habits";

    public ObservableCollection<Habit> Active { get; } = [];
    public ObservableCollection<Habit> Paused { get; } = [];
    public ObservableCollection<HabitCell> YearCells { get; } = [];
    public ObservableCollection<HabitMonth> Months { get; } = [];
    [ObservableProperty] private Habit? _selected;

    public bool HasHabits => _all.Count > 0;
    public bool HasPaused => Paused.Count > 0;
    public bool HasSelection => Selected != null;
    /// <summary>Habits, none open: a word to pick one.</summary>
    public bool ShowPickHint => HasHabits && Selected == null;
    /// <summary>The squares of the legend, Less to More.</summary>
    public IReadOnlyList<double> Legend { get; } = [0, 0.3, 0.5, 0.72, 1];
    public DateTime Today => DateTime.Today;

    /// <summary>"4 habits · 3 of 4 done today · 1 paused".</summary>
    public string Caption
    {
        get
        {
            if (_all.Count == 0) return "None yet";
            var due = Active.Where(h => h.IsWeekly || HabitMath.IsDue(h, DateTime.Today)).ToList();
            var parts = new List<string> { _all.Count == 1 ? "1 habit" : $"{_all.Count} habits" };
            if (due.Count > 0) parts.Add($"{due.Count(h => h.IsDoneNow)} of {due.Count} done for now");
            if (Paused.Count > 0) parts.Add($"{Paused.Count} paused");
            return string.Join(" · ", parts);
        }
    }

    /// <summary>Under the streak: "days in a row", "weeks in a row"; none: what starts one.</summary>
    public string StreakCaption => Selected is not { } h ? "" : h.Streak == 0 ? (h.IsWeekly ? "a week done starts one" : "a day done starts one")
        : h.IsWeekly ? (h.Streak == 1 ? "week in a row" : "weeks in a row") : (h.Streak == 1 ? "day in a row" : "days in a row");

    public string BestCaption => Selected is not { } h ? "" : (h.IsWeekly ? "weeks" : "days") + " — its longest run";

    private (int Done, int Due) SelectedRate => Selected is { } h ? HabitMath.Rate(h, CountsOf(h), DateTime.Today) : (0, 0);

    /// <summary>"87%" of the due days (weeks) lately; "—" when none were due yet.</summary>
    public string RateFigure => SelectedRate is var (done, due) && due > 0 ? $"{Math.Round(100.0 * done / due):0}%" : "—";

    public string RateCaption => Selected is { } h && HabitMath.RateText(h, SelectedRate) is { Length: > 0 } text ? text : "nothing due yet";

    /// <summary>"143 days ticked in the last year".</summary>
    public string YearCaption
    {
        get
        {
            int days = YearCells.Count(c => c.Day.Count > 0);
            return days == 1 ? "1 day ticked in the last year" : $"{days} days ticked in the last year";
        }
    }

    public string SelectedSince => Selected is { } h ? $"{h.ScheduleText} · since {Format.Date(h.StartedOn)}" + (h.RemindAt is int m ? $" · a reminder at {Format.Time(DateTime.Today.AddMinutes(m))}" : "") : "";

    partial void OnSelectedChanged(Habit? oldValue, Habit? newValue)
    {
        if (oldValue != null) oldValue.IsOpen = false;
        if (newValue != null) newValue.IsOpen = true;
        BuildYear();
        RaiseSelected();
    }

    private void RaiseSelected()
    {
        foreach (var n in new[] { nameof(HasSelection), nameof(ShowPickHint), nameof(SelectedSince), nameof(StreakCaption), nameof(BestCaption), nameof(RateFigure),
                     nameof(RateCaption), nameof(YearCaption) })
            OnPropertyChanged(n);
    }

    public override async Task OnNavigatedToAsync(object? parameter)
    {
        await LoadAsync();
        switch (parameter)
        {
            case int id when _all.FirstOrDefault(h => h.Id == id) is { } habit:
                Selected = habit;
                break;
            case "new-habit":
                await New();
                break;
        }
    }

    public override async Task<bool> RefreshInPlaceAsync()
    {
        await LoadAsync();
        return true;
    }

    public override void OnNewShortcut() => _ = New();

    public override bool OnEscape()
    {
        if (Selected == null) return false;
        Selected = null;
        return true;
    }

    public async Task LoadAsync()
    {
        var keep = Selected?.Id;
        _all = await _store.ListAsync<Habit>(q => q.OrderBy(h => h.SortOrder).ThenBy(h => h.CreatedAt));
        _counts = await _habits.CountsAsync(_all.Select(h => h.Id).ToList());
        foreach (var h in _all) Work(h);
        Fill();
        _loaded = true;
        Selected = _all.FirstOrDefault(h => h.Id == keep) ?? Active.FirstOrDefault() ?? Paused.FirstOrDefault();
        if (Selected != null && Selected.Id == keep) { BuildYear(); RaiseSelected(); }
    }

    private Dictionary<DateTime, int> CountsOf(Habit h) => _counts.TryGetValue(h.Id, out var c) ? c : [];

    /// <summary>A habit's numbers worked out: done now, the streak, the best, the rate, the last week.</summary>
    private void Work(Habit h)
    {
        var counts = CountsOf(h);
        var today = DateTime.Today;
        h.CountToday = HabitMath.CountOn(counts, today);
        h.IsDueToday = HabitMath.IsDue(h, today);
        h.CountNow = HabitMath.CountNow(h, counts, today);
        h.Streak = HabitMath.Streak(h, counts, today);
        h.Best = HabitMath.Best(h, counts, today);
        h.RateText = HabitMath.RateText(h, HabitMath.Rate(h, counts, today));
        h.Week = HabitMath.Week(h, counts, today);
    }

    private void Fill()
    {
        Active.Clear();
        Paused.Clear();
        foreach (var h in _all) (h.IsPaused ? Paused : Active).Add(h);
        foreach (var n in new[] { nameof(HasHabits), nameof(HasPaused), nameof(Caption), nameof(ShowPickHint) }) OnPropertyChanged(n);
    }

    /// <summary>The open habit's year: 53 weeks, Monday first, a week a column; and the months over it.</summary>
    private void BuildYear()
    {
        YearCells.Clear();
        Months.Clear();
        if (Selected is not { } h) return;
        var days = HabitMath.Year(h, CountsOf(h), DateTime.Today);
        foreach (var d in days)
            YearCells.Add(new HabitCell(d, d.Tip(h), !d.IsFuture && !d.IsBefore && (d.IsDue || d.Count > 0)));
        for (int week = 0; week < 53; week++)
        {
            var monday = days[week * 7].Day;
            // the column where a month's first day falls (not too near the last label)
            var first = Enumerable.Range(0, 7).Select(i => monday.AddDays(i)).FirstOrDefault(d => d.Day == 1);
            if (first != default && (Months.Count == 0 || week * CellPitch - Months[^1].Left >= 3 * CellPitch))
                Months.Add(new HabitMonth(first.ToString("MMM", System.Globalization.CultureInfo.CurrentCulture), week * CellPitch));
        }
    }

    /// <summary>A square and the gap after it, in the view.</summary>
    public const double CellPitch = 14;

    /// <summary>Read one habit's days again (ticked here, on Today, or from its reminder) and show them.</summary>
    private async Task RefreshHabitAsync(Habit h)
    {
        var fresh = await _habits.CountsAsync([h.Id]);
        _counts[h.Id] = fresh.TryGetValue(h.Id, out var c) ? c : [];
        Work(h);
        if (ReferenceEquals(h, Selected)) { BuildYear(); RaiseSelected(); }
        OnPropertyChanged(nameof(Caption));
    }

    private void OnHabitChanged(int id)
    {
        if (!_loaded || _tapping) return;
        if (_all.FirstOrDefault(h => h.Id == id) is { } h) _ = RefreshHabitAsync(h);
    }

    // ----- ticking -----

    /// <summary>Today's tap: ticked or unticked; a counted one gets one more.</summary>
    [RelayCommand]
    private async Task Tap(Habit? h)
    {
        if (h == null) return;
        await TapDayAsync(h, DateTime.Today);
    }

    /// <summary>A counted one: one fewer today.</summary>
    [RelayCommand]
    private async Task Less(Habit? h)
    {
        if (h == null || HabitMath.CountOn(CountsOf(h), DateTime.Today) <= 0) return;
        _tapping = true;
        try { await _habits.AddAsync(h.Id, DateTime.Today, -1); }
        finally { _tapping = false; }
        await RefreshHabitAsync(h);
    }

    /// <summary>A square of the year: that day ticked or unticked (a day missed, put right).</summary>
    [RelayCommand]
    private async Task TapCell(HabitCell? cell)
    {
        if (cell is not { CanTap: true } || Selected is not { } h) return;
        await TapDayAsync(h, cell.Day.Day);
    }

    private async Task TapDayAsync(Habit h, DateTime day)
    {
        bool wasDone = h.IsDoneNow;
        _tapping = true;
        try { await _habits.TapAsync(h, day, HabitMath.CountOn(CountsOf(h), day)); }
        finally { _tapping = false; }
        await RefreshHabitAsync(h);
        // done for now: said once, with the streak
        if (day == DateTime.Today && !wasDone && h.IsDoneNow)
            _toasts.Show(h.Streak > 1 ? $"{h.DisplayName} — {h.StreakText} in a row" : $"{h.DisplayName} — done", ToastKind.Success, durationMs: 2600);
    }

    // ----- habits -----

    [RelayCommand]
    public async Task New()
    {
        var dialog = new HabitDialogViewModel(null);
        if (await _dialogs.ShowAsync(dialog) is not "save") return;
        var h = new Habit { SortOrder = _all.Count == 0 ? 0 : _all.Max(x => x.SortOrder) + 1 };
        dialog.ApplyTo(h);
        await _store.AddAsync(h);
        _all.Add(h);
        _counts[h.Id] = [];
        Work(h);
        Fill();
        Selected = h;
        _toasts.Success($"{h.DisplayName} — tick it here or on Today");
    }

    [RelayCommand]
    private async Task Edit(Habit? h)
    {
        h ??= Selected;
        if (h == null) return;
        var dialog = new HabitDialogViewModel(h);
        switch (await _dialogs.ShowAsync(dialog))
        {
            case "save":
                dialog.ApplyTo(h);
                h.Touch();
                await _store.UpdateAsync(h);
                Work(h);
                Fill();
                if (ReferenceEquals(h, Selected)) { BuildYear(); RaiseSelected(); }
                break;
            case "delete":
                await DeleteAsync(h);
                break;
        }
    }

    [RelayCommand]
    private async Task TogglePause(Habit? h)
    {
        h ??= Selected;
        if (h == null) return;
        h.IsPaused = !h.IsPaused;
        h.Touch();
        await _store.UpdateAsync(h);
        Fill();
        _toasts.Show(h.IsPaused ? $"{h.DisplayName} paused — off Today and its reminder; its days are kept" : $"{h.DisplayName} — on again",
            ToastKind.Info, "Undo", () => _ = TogglePause(h), durationMs: 5000);
    }

    [RelayCommand]
    private Task Delete(Habit? h) => (h ?? Selected) is { } habit ? DeleteAsync(habit) : Task.CompletedTask;

    private async Task DeleteAsync(Habit h)
    {
        var bin = await _store.BinAsync(h, db =>
        {
            db.Remove(h);
            db.SaveChanges();
        });
        _all.Remove(h);
        _counts.Remove(h.Id);
        Fill();
        if (ReferenceEquals(Selected, h)) Selected = Active.FirstOrDefault() ?? Paused.FirstOrDefault();
        if (bin is { } entry)
            _toasts.Show($"{h.DisplayName} deleted, with its days", ToastKind.Info, "Undo", async () =>
            {
                await _store.RestoreFromBinAsync(entry);
                await LoadAsync();
                if (_all.FirstOrDefault(x => x.Id == h.Id) is { } back) Selected = back;
            }, durationMs: 6000);
    }

    [RelayCommand]
    private void Open(Habit? h)
    {
        if (h != null) Selected = h;
    }

    public void Dispose() => _habits.Changed -= OnHabitChanged;
}
