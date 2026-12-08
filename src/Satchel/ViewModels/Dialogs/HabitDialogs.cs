using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Core;
using Satchel.Models;
using Satchel.Services;

namespace Satchel.ViewModels.Dialogs;

/// <summary>2.0.0 Habits: a day of the week in the habit dialog, on or off.</summary>
public sealed partial class HabitDayChoice(int day, bool isOn) : ObservableObject
{
    public int Day { get; } = day;
    public string Name => HabitMath.DayName(Day);
    [ObservableProperty] private bool _isOn = isOn;
}

/// <summary>2.0.0 Habits: a habit — its name, how often (days of the week, times a day, or times a week), a reminder, a colour.</summary>
public sealed partial class HabitDialogViewModel : DialogViewModel
{
    public HabitDialogViewModel(Habit? habit)
    {
        IsEdit = habit != null;
        _name = habit?.Name ?? "";
        _notes = habit?.Notes ?? "";
        _isWeekly = habit?.IsWeekly ?? false;
        _target = Math.Max(1, habit?.Target ?? 1);
        var days = HabitMath.DaysOf(habit?.Days);
        DayChoices = Enumerable.Range(1, 7).Select(d => new HabitDayChoice(d, days.Contains(d))).ToList();
        _remind = habit?.RemindAt != null;
        _remindTime = TimeSpan.FromMinutes(habit?.RemindAt ?? 8 * 60);
        _color = string.IsNullOrEmpty(habit?.Color) ? "teal" : habit.Color;
        _startedOn = habit?.StartedOn.Date ?? DateTime.Today;
    }

    public bool IsEdit { get; }
    public bool IsNew => !IsEdit;
    public string Heading => IsEdit ? "Habit" : "A new habit";
    public override double DialogWidth => 540;
    public IReadOnlyList<HabitDayChoice> DayChoices { get; }
    public IReadOnlyList<ColorOption> Colors => Palettes.Tags;

    [ObservableProperty] private string _name;
    [ObservableProperty] private string _notes;
    [ObservableProperty][NotifyPropertyChangedFor(nameof(IsDaily), nameof(TargetLabel), nameof(Summary))] private bool _isWeekly;
    [ObservableProperty][NotifyPropertyChangedFor(nameof(TargetLabel), nameof(Summary))] private int _target;
    [ObservableProperty] private bool _remind;
    [ObservableProperty] private TimeSpan _remindTime;
    [ObservableProperty] private string _color;
    [ObservableProperty] private DateTime? _startedOn;
    [ObservableProperty] private string? _error;

    public bool IsDaily => !IsWeekly;
    public string TargetLabel => IsWeekly ? (Target == 1 ? "time a week" : "times a week") : (Target == 1 ? "time a day" : "times a day");

    /// <summary>How it reads: "Weekdays", "3 times a week"…</summary>
    public string Summary => HabitMath.ScheduleText(new Habit { Period = IsWeekly ? HabitPeriod.Weekly : HabitPeriod.Daily, Target = Target, Days = DaysValue });

    private string DaysValue => HabitMath.DaysText(DayChoices.Where(d => d.IsOn).Select(d => d.Day));

    partial void OnNameChanged(string value) => Error = null;

    [RelayCommand]
    private void SetPeriod(string? period) => IsWeekly = period == "weekly";

    [RelayCommand]
    private void ToggleDay(HabitDayChoice? day)
    {
        if (day == null) return;
        day.IsOn = !day.IsOn;
        Error = null;
        OnPropertyChanged(nameof(Summary));
    }

    [RelayCommand]
    private void SetDays(string? which)
    {
        var on = which switch { "weekdays" => new[] { 1, 2, 3, 4, 5 }, "weekends" => [6, 7], _ => [1, 2, 3, 4, 5, 6, 7] };
        foreach (var d in DayChoices) d.IsOn = on.Contains(d.Day);
        Error = null;
        OnPropertyChanged(nameof(Summary));
    }

    [RelayCommand] private void More() => Target = Math.Min(99, Target + 1);
    [RelayCommand] private void Fewer() => Target = Math.Max(1, Target - 1);

    [RelayCommand]
    private void SetColor(string? color)
    {
        if (color != null) Color = color;
    }

    [RelayCommand]
    private void Save()
    {
        if (string.IsNullOrWhiteSpace(Name)) { Error = "What's the habit? A name, such as “Read 20 pages”"; return; }
        if (IsDaily && !DayChoices.Any(d => d.IsOn)) { Error = "Pick at least one day"; return; }
        Close("save");
    }

    [RelayCommand] private void Delete() => Close("delete");

    public void ApplyTo(Habit h)
    {
        h.Name = Name.Trim();
        h.Notes = Notes.Trim();
        h.Period = IsWeekly ? HabitPeriod.Weekly : HabitPeriod.Daily;
        h.Target = Math.Max(1, Target);
        h.Days = IsWeekly ? "" : DaysValue;
        h.RemindAt = Remind ? (int)Math.Clamp(RemindTime.TotalMinutes, 0, 24 * 60 - 1) : null;
        h.Color = Color;
        h.StartedOn = (StartedOn ?? DateTime.Today).Date;
    }
}
