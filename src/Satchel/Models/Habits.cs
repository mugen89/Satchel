using System.ComponentModel.DataAnnotations.Schema;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Satchel.Models;

/// <summary>2.0.0 Habits: how often a habit is meant to be done.</summary>
public enum HabitPeriod { Daily = 0, Weekly = 1 }

/// <summary>
/// 2.0.0 Habits: something you mean to do every day (or on some days of the week), so many times a day, or so many times
/// a week — with its streak, its year, a reminder, and a place on Today.
/// </summary>
public partial class Habit : Entity
{
    [ObservableProperty][property: Encrypted] private string _name = "";
    /// <summary>Why, or what it's tied to ("after the morning coffee").</summary>
    [ObservableProperty][property: Encrypted] private string _notes = "";
    [ObservableProperty] private HabitPeriod _period;
    /// <summary>How many times count as done: a day (8 glasses of water) or a week (the gym 3 times). 1 for most.</summary>
    [ObservableProperty] private int _target = 1;
    /// <summary>A daily habit's days: "1,3,5" (Monday = 1 … Sunday = 7); "" = every day.</summary>
    [ObservableProperty] private string _days = "";
    /// <summary>A reminder at this time (minutes after midnight) on a day it's due and not done; null: none.</summary>
    [ObservableProperty] private int? _remindAt;
    /// <summary>A colour of the tag palette (its year and its mark).</summary>
    [ObservableProperty] private string _color = "teal";
    /// <summary>Its first day: the streak and the year start there.</summary>
    [ObservableProperty] private DateTime _startedOn = DateTime.Today;
    /// <summary>Stopped for now: out of Today and the reminders; its days are kept.</summary>
    [ObservableProperty] private bool _isPaused;
    [ObservableProperty] private double _sortOrder;

    // ----- worked out by the page (not saved) -----
    [ObservableProperty][property: NotMapped] private int _streak;
    [ObservableProperty][property: NotMapped] private int _best;
    /// <summary>Done today, or this week for a weekly one (how many times).</summary>
    [ObservableProperty][property: NotMapped] private int _countNow;
    [ObservableProperty][property: NotMapped] private bool _isOpen;
    /// <summary>Done today itself (for a weekly one, CountNow is the week's).</summary>
    [ObservableProperty][property: NotMapped] private int _countToday;
    [ObservableProperty][property: NotMapped] private bool _isDueToday = true;
    [ObservableProperty][property: NotMapped] private string _rateText = "";
    /// <summary>The last seven days, today last.</summary>
    [ObservableProperty][property: NotMapped] private List<Services.HabitDot> _week = [];

    [NotMapped] public string DisplayName => string.IsNullOrWhiteSpace(Name) ? "A habit" : Name.Trim();
    [NotMapped] public bool IsWeekly => Period == HabitPeriod.Weekly;
    [NotMapped] public bool IsCounted => Target > 1;
    /// <summary>Done for now: today (daily) or this week (weekly).</summary>
    [NotMapped] public bool IsDoneNow => CountNow >= Math.Max(1, Target);
    /// <summary>"3 of 8 today", "2 of 3 this week", "" for a once-a-day one.</summary>
    [NotMapped] public string CountText => IsWeekly ? $"{CountNow} of {Math.Max(1, Target)} this week" : IsCounted ? $"{CountNow} of {Target} today" : "";
    [NotMapped] public string ScheduleText => Services.HabitMath.ScheduleText(this);
    [NotMapped] public string StreakText => Services.HabitMath.StreakText(this, Streak);
    [NotMapped] public string BestText => Best > 0 ? "best " + Services.HabitMath.StreakText(this, Best) : "";
    [NotMapped] public bool HasStreak => Streak > 1;
    /// <summary>A counted daily one: once more; any other: today ticked, or unticked.</summary>
    [NotMapped] public string TapText => IsCounted && !IsWeekly ? "Once more" : CountToday > 0 ? "Undo today" : "Done today";
    [NotMapped] public bool CanLessToday => IsCounted && !IsWeekly && CountToday > 0;
    /// <summary>"Done today ✓", "3 of 8 today", "1 of 3 this week — 4 days left", "Today isn't one of its days".</summary>
    [NotMapped] public string NowText
    {
        get
        {
            int target = Math.Max(1, Target);
            if (IsWeekly)
            {
                int daysLeft = 8 - Services.HabitMath.DayNumber(DateTime.Today);
                return $"{CountNow} of {target} this week" + (IsDoneNow ? " — done ✓" : daysLeft == 1 ? " — today's the last day" : $" — {daysLeft} days left");
            }
            if (!IsDueToday && CountToday == 0) return "Today isn't one of its days";
            if (IsCounted) return $"{CountNow} of {target} today" + (IsDoneNow ? " — done ✓" : "");
            return IsDoneNow ? "Done today ✓" : "Not done yet today";
        }
    }
    [NotMapped] public string PauseText => IsPaused ? "Go on with it" : "Pause";

    partial void OnCountNowChanged(int value)
    {
        foreach (var n in new[] { nameof(IsDoneNow), nameof(CountText), nameof(NowText) }) OnPropertyChanged(n);
    }

    partial void OnCountTodayChanged(int value)
    {
        foreach (var n in new[] { nameof(TapText), nameof(CanLessToday), nameof(NowText) }) OnPropertyChanged(n);
    }

    partial void OnIsDueTodayChanged(bool value) => OnPropertyChanged(nameof(NowText));
    partial void OnIsPausedChanged(bool value) => OnPropertyChanged(nameof(PauseText));

    partial void OnStreakChanged(int value)
    {
        OnPropertyChanged(nameof(StreakText));
        OnPropertyChanged(nameof(HasStreak));
    }
    partial void OnBestChanged(int value) => OnPropertyChanged(nameof(BestText));
    partial void OnNameChanged(string value) => OnPropertyChanged(nameof(DisplayName));

    partial void OnPeriodChanged(HabitPeriod value)
    {
        foreach (var n in new[] { nameof(IsWeekly), nameof(CountText), nameof(ScheduleText), nameof(StreakText), nameof(BestText), nameof(IsDoneNow), nameof(TapText), nameof(CanLessToday), nameof(NowText) })
            OnPropertyChanged(n);
    }

    partial void OnTargetChanged(int value)
    {
        foreach (var n in new[] { nameof(IsCounted), nameof(CountText), nameof(ScheduleText), nameof(IsDoneNow), nameof(TapText), nameof(CanLessToday), nameof(NowText) }) OnPropertyChanged(n);
    }

    partial void OnDaysChanged(string value) => OnPropertyChanged(nameof(ScheduleText));
}

/// <summary>2.0.0 Habits: a habit done on a day — how many times, for one that's counted.</summary>
public class HabitCheck : Entity
{
    public int HabitId { get; set; }
    /// <summary>The day (midnight).</summary>
    public DateTime Day { get; set; }
    public int Count { get; set; } = 1;
}
