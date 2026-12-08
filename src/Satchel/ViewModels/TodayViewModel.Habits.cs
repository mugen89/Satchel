using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Models;
using Satchel.Services;

namespace Satchel.ViewModels;

/// <summary>2.0.0 Habits: a habit on Today — that day (a weekly one: its week so far), and its streak.</summary>
public sealed partial class HabitTodayRow(Habit habit, DateTime day) : ObservableObject
{
    public Habit Habit { get; } = habit;
    public DateTime Day { get; } = day;
    public string Name => Habit.DisplayName;
    public string Color => Habit.Color;
    /// <summary>Done that day (a weekly one: that week).</summary>
    [ObservableProperty][NotifyPropertyChangedFor(nameof(IsDone), nameof(Caption))] private int _count;
    /// <summary>Done on the day itself.</summary>
    [ObservableProperty][NotifyPropertyChangedFor(nameof(CanLess))] private int _countThatDay;
    [ObservableProperty][NotifyPropertyChangedFor(nameof(HasStreak), nameof(StreakTip))] private int _streak;
    public bool IsDone => Count >= Math.Max(1, Habit.Target);
    /// <summary>A counted one done some times that day: one can be taken off.</summary>
    public bool CanLess => Habit.IsCounted && !Habit.IsWeekly && CountThatDay > 0;
    public bool HasStreak => Streak > 1;
    public string StreakTip => HabitMath.StreakText(Habit, Streak) + " in a row";
    /// <summary>"3 of 8", "1 of 3 this week"; "" for a once-a-day one.</summary>
    public string Caption => Habit.IsWeekly ? $"{Count} of {Math.Max(1, Habit.Target)} this week" : Habit.IsCounted ? $"{Count} of {Habit.Target}" : "";
}

/// <summary>2.0.0 Habits: the habits due on the day shown (not the days to come), ticked here.</summary>
public sealed partial class TodayViewModel : IDisposable
{
    public ObservableCollection<HabitTodayRow> Habits { get; } = [];
    public bool HasHabits => Habits.Count > 0;
    /// <summary>"2 of 4 done".</summary>
    [ObservableProperty] private string _habitsCaption = "";
    /// <summary>A tap of this page's own: the service's Changed is for the others.</summary>
    private bool _habitTapping;

    private async Task LoadHabitsAsync(int version, DateTime date)
    {
        var rows = new List<HabitTodayRow>();
        if (date <= DateTime.Today)
        {
            var habits = await _store.ListAsync<Habit>(q => q.Where(h => !h.IsPaused).OrderBy(h => h.SortOrder).ThenBy(h => h.CreatedAt));
            habits = habits.Where(h => HabitMath.IsDue(h, date)).ToList();
            var counts = await _habits.CountsAsync(habits.Select(h => h.Id).ToList());
            foreach (var h in habits) rows.Add(Work(new HabitTodayRow(h, date), counts.TryGetValue(h.Id, out var c) ? c : []));
        }
        if (version != _version) return;
        Fill(Habits, rows);
        RaiseHabits();
    }

    private static HabitTodayRow Work(HabitTodayRow row, IReadOnlyDictionary<DateTime, int> counts)
    {
        row.CountThatDay = HabitMath.CountOn(counts, row.Day);
        row.Count = HabitMath.CountNow(row.Habit, counts, row.Day);
        row.Streak = HabitMath.Streak(row.Habit, counts, row.Day);
        return row;
    }

    private void RaiseHabits()
    {
        HabitsCaption = Habits.Count == 0 ? "" : $"{Habits.Count(r => r.IsDone)} of {Habits.Count} done";
        OnPropertyChanged(nameof(HasHabits));
    }

    private async Task RefreshHabitAsync(HabitTodayRow row)
    {
        var counts = await _habits.CountsAsync([row.Habit.Id]);
        Work(row, counts.TryGetValue(row.Habit.Id, out var c) ? c : []);
        RaiseHabits();
    }

    /// <summary>Ticked (or once more, a counted one); ticked already: unticked.</summary>
    [RelayCommand]
    private async Task TapHabit(HabitTodayRow? row)
    {
        if (row == null) return;
        bool was = row.IsDone;
        _habitTapping = true;
        try { await _habits.TapAsync(row.Habit, row.Day, row.CountThatDay); }
        finally { _habitTapping = false; }
        await RefreshHabitAsync(row);
        if (!was && row.IsDone && row.Day == DateTime.Today)
            _toasts.Show(row.Streak > 1 ? $"{row.Name} — {HabitMath.StreakText(row.Habit, row.Streak)} in a row" : $"{row.Name} — done", ToastKind.Success, durationMs: 2600);
    }

    /// <summary>A counted one: once fewer that day.</summary>
    [RelayCommand]
    private async Task LessHabit(HabitTodayRow? row)
    {
        if (row == null || row.CountThatDay <= 0) return;
        _habitTapping = true;
        try { await _habits.AddAsync(row.Habit.Id, row.Day, -1); }
        finally { _habitTapping = false; }
        await RefreshHabitAsync(row);
    }

    [RelayCommand]
    private void OpenHabit(HabitTodayRow? row)
    {
        if (row != null) _nav.NavigateTo("Habits", row.Habit.Id);
    }

    /// <summary>Ticked in the Habits tab or from a reminder: the row catches up.</summary>
    private void OnHabitChanged(int id)
    {
        if (_habitTapping) return;
        if (Habits.FirstOrDefault(r => r.Habit.Id == id) is { } row) _ = RefreshHabitAsync(row);
    }

    public void Dispose() => _habits.Changed -= OnHabitChanged;
}
