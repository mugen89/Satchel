using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Core;
using Satchel.Models;
using Satchel.Services;

namespace Satchel.ViewModels.Dialogs;

/// <summary>
/// A reading in Health: a weight, a night's sleep, a workout, blood pressure, a resting pulse or a day's steps. Weight and
/// distance are typed in the units you chose (kilograms and kilometres are stored). Returns true (saved) or "delete".
/// </summary>
public sealed partial class HealthEntryDialogViewModel : DialogViewModel
{
    private readonly HealthEntry _entry;

    public HealthEntryDialogViewModel(HealthEntry entry, bool isNew, IReadOnlyList<string> workoutKinds)
    {
        _entry = entry;
        IsNew = isNew;
        WorkoutKinds = workoutKinds;
        _date = entry.Date.Date;
        _time = entry.Date.TimeOfDay;
        _label = entry.Label;
        _note = entry.Note;
        _effort = entry.Effort;
        string N(double v) => v == 0 ? "" : v.ToString("0.##", CultureInfo.CurrentCulture);
        switch (entry.Kind)
        {
            case HealthKind.Weight:
                _value = N(Math.Round(HealthUnits.ToShownWeight(entry.Value), 2));
                _value2 = N(entry.Value2);
                break;
            case HealthKind.Sleep:
                _value = entry.Value > 0 ? HealthUnits.SleepHours(entry.Value).Replace(" h ", ":").Replace(" h", ":00") : "";
                _quality = (int)entry.Value2;
                break;
            case HealthKind.Workout:
                _value = N(entry.Value);
                _value2 = N(Math.Round(HealthUnits.ToShownDistance(entry.Value2), 2));
                _value3 = N(entry.Value3);
                break;
            default:
                _value = N(entry.Value);
                _value2 = N(entry.Value2);
                _value3 = N(entry.Value3);
                break;
        }
    }

    public bool IsNew { get; }
    public HealthKind Kind => _entry.Kind;
    public string Heading => IsNew ? "Log " + HealthEntry.KindTitle(Kind).ToLowerInvariant() : HealthEntry.KindTitle(Kind);
    public override double DialogWidth => 460;
    public IReadOnlyList<string> WorkoutKinds { get; }
    public bool IsWeight => Kind == HealthKind.Weight;
    public bool IsSleep => Kind == HealthKind.Sleep;
    public bool IsWorkout => Kind == HealthKind.Workout;
    public bool IsPressure => Kind == HealthKind.BloodPressure;
    public bool IsPulse => Kind == HealthKind.HeartRate;
    public bool IsSteps => Kind == HealthKind.Steps;
    public bool HasTime => Kind is HealthKind.Workout or HealthKind.BloodPressure or HealthKind.HeartRate or HealthKind.Weight;
    public string WeightUnit => HealthUnits.WeightUnit;
    public string DistanceUnit => HealthUnits.DistanceUnit;
    public string DateLabel => IsSleep ? "The morning you woke up" : "When";

    [ObservableProperty] private DateTime? _date;
    [ObservableProperty] private TimeSpan _time;
    [ObservableProperty] private string _value = "";
    [ObservableProperty] private string _value2 = "";
    [ObservableProperty] private string _value3 = "";
    [ObservableProperty] private string _label;
    [ObservableProperty] private string _note;
    [ObservableProperty] private int _effort;
    [ObservableProperty] private int _quality;
    [ObservableProperty] private string _error = "";

    [RelayCommand] private void SetQuality(string? q) { if (int.TryParse(q, out var v)) Quality = Quality == v ? 0 : v; }
    [RelayCommand] private void SetEffort(string? q) { if (int.TryParse(q, out var v)) Effort = Effort == v ? 0 : v; }
    [RelayCommand] private void SetLabel(string? l) { if (l != null) Label = l; }
    [RelayCommand] private void Delete() => Close("delete");

    private static double? Number(string text)
    {
        var t = text.Trim().Replace(',', '.');
        return t.Length == 0 ? 0 : double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && v >= 0 ? v : null;
    }

    /// <summary>"7:30", "7h30", "7.5", "7 h 30" → hours.</summary>
    public static double? ParseHours(string text)
    {
        var t = text.Trim().ToLowerInvariant().Replace(" ", "").Replace("min", "").Replace("m", "");
        if (t.Length == 0) return null;
        var parts = t.Split([':', 'h'], StringSplitOptions.None);
        if (parts.Length == 2 && int.TryParse(parts[0], out var h) && (parts[1].Length == 0 || int.TryParse(parts[1], out _)))
            return h + (parts[1].Length == 0 ? 0 : int.Parse(parts[1], CultureInfo.InvariantCulture) / 60.0);
        return double.TryParse(t.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null;
    }

    [RelayCommand]
    private void Save()
    {
        Error = "";
        var day = (Date ?? DateTime.Today).Date;
        switch (Kind)
        {
            case HealthKind.Weight:
                var w = Number(Value) ?? 0;
                if (w <= 0 || w > 1500) { Error = $"Your weight in {WeightUnit}, like 72.5"; return; }
                var fat = Number(Value2) ?? -1;
                if (fat < 0 || fat > 80) { Error = "Body fat is a percentage (or leave it empty)"; return; }
                _entry.Value = Math.Round(HealthUnits.FromShownWeight(w), 3);
                _entry.Value2 = fat;
                break;
            case HealthKind.Sleep:
                if (ParseHours(Value) is not { } hours || hours <= 0 || hours > 24) { Error = "How long you slept, like 7:30 or 7.5"; return; }
                _entry.Value = Math.Round(hours, 3);
                _entry.Value2 = Quality;
                break;
            case HealthKind.Workout:
                if (Number(Value) is not { } minutes || minutes <= 0 || minutes > 24 * 60) { Error = "How many minutes"; return; }
                if (Number(Value2) is not { } km || Number(Value3) is not { } kcal) { Error = "Distance and calories are numbers (or leave them empty)"; return; }
                _entry.Value = minutes;
                _entry.Value2 = Math.Round(HealthUnits.FromShownDistance(km), 3);
                _entry.Value3 = kcal;
                _entry.Label = Label.Trim();
                _entry.Effort = Effort;
                break;
            case HealthKind.BloodPressure:
                var sys = Number(Value) ?? 0;
                var dia = Number(Value2) ?? 0;
                if (sys < 40 || sys > 300 || dia < 20 || dia > 200) { Error = "Both numbers, like 120 over 80"; return; }
                _entry.Value = sys;
                _entry.Value2 = dia;
                _entry.Value3 = Number(Value3) ?? 0;
                break;
            case HealthKind.HeartRate:
                var bpm = Number(Value) ?? 0;
                if (bpm < 20 || bpm > 250) { Error = "Beats a minute, like 62"; return; }
                _entry.Value = bpm;
                break;
            case HealthKind.Steps:
                var steps = Number(Value) ?? 0;
                if (steps <= 0 || steps > 200_000) { Error = "The day's steps, like 8400"; return; }
                _entry.Value = Math.Round(steps);
                break;
        }
        _entry.Date = HasTime ? day + Time : IsSleep ? day.AddHours(7) : day.AddHours(12);
        _entry.Note = Note.Trim();
        Close(true);
    }
}

/// <summary>A time of day a medicine is taken (a chip with an ✕ in the dialog).</summary>
public sealed partial class DoseTime(TimeSpan time) : ObservableObject
{
    public TimeSpan Time { get; } = time;
    public string Text => Format.Time(DateTime.Today + Time);
}

/// <summary>A weekday button in the medicine dialog.</summary>
public sealed partial class DoseDayToggle(int day, string label, bool on) : ObservableObject
{
    public int Day { get; } = day;
    public string Label { get; } = label;
    [ObservableProperty] private bool _isOn = on;
}

/// <summary>A medicine or supplement: what, how much, when, reminders and how many are left. Returns true or "delete".</summary>
public sealed partial class MedicationDialogViewModel : DialogViewModel
{
    private readonly Medication _med;

    public MedicationDialogViewModel(Medication med, bool isNew)
    {
        _med = med;
        IsNew = isNew;
        _name = med.Name;
        _dose = med.Dose;
        _purpose = med.Purpose;
        _note = med.Note;
        _asNeeded = med.AsNeeded;
        _remind = med.Remind;
        _isActive = med.IsActive;
        _startDate = med.StartDate;
        _endDate = med.EndDate;
        _stockText = med.Stock?.ToString(CultureInfo.CurrentCulture) ?? "";
        _refillText = med.RefillAt.ToString(CultureInfo.CurrentCulture);
        _color = med.Color;
        foreach (var t in med.TimeList) Times.Add(new DoseTime(t));
        var names = CultureInfo.CurrentCulture.DateTimeFormat.AbbreviatedDayNames;
        foreach (var i in Enumerable.Range(0, 7).Select(i => (i + (Format.WeekStartsMonday ? 1 : 0)) % 7))
            Days.Add(new DoseDayToggle(i, names[i], (med.Days & (1 << i)) != 0));
    }

    public bool IsNew { get; }
    public string Heading => IsNew ? "New medicine" : "Edit medicine";
    public override double DialogWidth => 540;
    public ObservableCollection<DoseTime> Times { get; } = [];
    public ObservableCollection<DoseDayToggle> Days { get; } = [];
    public IReadOnlyList<ColorOption> Colors => Palettes.Tags;
    public bool IsScheduled => !AsNeeded;

    [ObservableProperty][NotifyCanExecuteChangedFor(nameof(SaveCommand))] private string _name;
    [ObservableProperty] private string _dose;
    [ObservableProperty] private string _purpose;
    [ObservableProperty] private string _note;
    [ObservableProperty][NotifyPropertyChangedFor(nameof(IsScheduled))] private bool _asNeeded;
    [ObservableProperty] private bool _remind;
    [ObservableProperty] private bool _isActive;
    [ObservableProperty] private DateTime? _startDate;
    [ObservableProperty] private DateTime? _endDate;
    [ObservableProperty] private string _stockText;
    [ObservableProperty] private string _refillText;
    [ObservableProperty] private string _color;
    [ObservableProperty] private TimeSpan _newTime = TimeSpan.FromHours(8);
    [ObservableProperty] private string _error = "";

    [RelayCommand]
    private void AddTime()
    {
        if (Times.Any(t => t.Time == NewTime)) return;
        var list = Times.Select(t => t.Time).Append(NewTime).OrderBy(t => t).ToList();
        Times.Clear();
        foreach (var t in list) Times.Add(new DoseTime(t));
        // A sensible next one: 12 hours later.
        NewTime = TimeSpan.FromHours((NewTime.TotalHours + 12) % 24);
    }

    [RelayCommand] private void RemoveTime(DoseTime? t) { if (t != null) Times.Remove(t); }
    [RelayCommand] private void SetColor(string? c) { if (c != null) Color = c; }
    [RelayCommand] private void EveryDay() { foreach (var d in Days) d.IsOn = true; }
    [RelayCommand] private void Delete() => Close("delete");

    private bool CanSave => !string.IsNullOrWhiteSpace(Name);

    [RelayCommand(CanExecute = nameof(CanSave))]
    private void Save()
    {
        Error = "";
        if (!AsNeeded && Times.Count == 0) { Error = "Add a time of day (or tick “when needed”)."; return; }
        if (!AsNeeded && Days.All(d => !d.IsOn)) { Error = "Pick the days it's taken on."; return; }
        int? stock = null;
        if (StockText.Trim().Length > 0)
        {
            if (!int.TryParse(StockText.Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out var s) || s < 0) { Error = "Doses left is a whole number (or leave it empty)."; return; }
            stock = s;
        }
        if (!int.TryParse(RefillText.Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out var refill) || refill < 0) refill = 7;
        if (StartDate is { } s0 && EndDate is { } e0 && e0 < s0) { Error = "It ends before it starts."; return; }
        _med.Name = Name.Trim();
        _med.Dose = Dose.Trim();
        _med.Purpose = Purpose.Trim();
        _med.Note = Note.Trim();
        _med.AsNeeded = AsNeeded;
        _med.Remind = Remind;
        _med.IsActive = IsActive;
        _med.StartDate = StartDate?.Date;
        _med.EndDate = EndDate?.Date;
        _med.Stock = stock;
        _med.RefillAt = refill;
        _med.Color = Color;
        _med.Times = Medication.WriteTimes(Times.Select(t => t.Time));
        _med.Days = Days.Where(d => d.IsOn).Aggregate(0, (m, d) => m | (1 << d.Day));
        Close(true);
    }
}

/// <summary>A doctor's appointment, test, check-up or vaccination; its results afterwards. Returns true or "delete".</summary>
public sealed partial class VisitDialogViewModel : DialogViewModel
{
    private readonly HealthVisit _visit;

    public VisitDialogViewModel(HealthVisit visit, bool isNew, IReadOnlyList<string> doctors, IReadOnlyList<string> places)
    {
        _visit = visit;
        IsNew = isNew;
        Doctors = doctors;
        Places = places;
        _kind = visit.Kind;
        _title = visit.Title;
        _date = visit.Date.Date;
        _time = visit.HasTime ? visit.Date.TimeOfDay : TimeSpan.FromHours(9);
        _hasTime = visit.HasTime;
        _minutes = visit.Minutes;
        _doctor = visit.Doctor;
        _place = visit.Place;
        _notes = visit.Notes;
        _results = visit.Results;
        _isDone = visit.IsDone;
        _remind = visit.RemindMinutes ?? -1;
    }

    public bool IsNew { get; }
    public string Heading => IsNew ? "New visit" : "Visit";
    public override double DialogWidth => 600;
    public IReadOnlyList<string> Doctors { get; }
    public IReadOnlyList<string> Places { get; }
    public static IReadOnlyList<Choice<VisitKind>> Kinds { get; } =
    [
        new(VisitKind.Appointment, "Appointment", Glyphs.Health), new(VisitKind.Checkup, "Check-up", Glyphs.Health), new(VisitKind.Test, "Test", Glyphs.Pulse),
        new(VisitKind.Vaccination, "Vaccination", Glyphs.Shield), new(VisitKind.Dentist, "Dentist", Glyphs.Sparkle), new(VisitKind.Therapy, "Therapy", Glyphs.Chat),
        new(VisitKind.Other, "Other", Glyphs.Health)
    ];
    public static IReadOnlyList<Choice<int>> RemindChoices { get; } =
        [new(-1, "No reminder"), new(60, "An hour before"), new(120, "Two hours before"), new(1440, "A day before"), new(2880, "Two days before")];
    public static IReadOnlyList<Choice<int>> Durations { get; } =
        [new(15, "15 min"), new(30, "30 min"), new(45, "45 min"), new(60, "1 hour"), new(90, "1½ hours"), new(120, "2 hours")];

    [ObservableProperty] private VisitKind _kind;
    [ObservableProperty] private string _title;
    [ObservableProperty] private DateTime? _date;
    [ObservableProperty] private TimeSpan _time;
    [ObservableProperty] private bool _hasTime;
    [ObservableProperty] private int _minutes;
    [ObservableProperty] private string _doctor;
    [ObservableProperty] private string _place;
    [ObservableProperty] private string _notes;
    [ObservableProperty] private string _results;
    [ObservableProperty] private bool _isDone;
    [ObservableProperty] private int _remind;

    [RelayCommand] private void Delete() => Close("delete");

    [RelayCommand]
    private void Save()
    {
        var day = (Date ?? DateTime.Today).Date;
        _visit.Kind = Kind;
        _visit.Title = Title.Trim();
        _visit.HasTime = HasTime;
        _visit.Date = HasTime ? day + Time : day;
        _visit.Minutes = Math.Max(5, Minutes);
        _visit.Doctor = Doctor.Trim();
        _visit.Place = Place.Trim();
        _visit.Notes = Notes.Trim();
        _visit.Results = Results.Trim();
        _visit.IsDone = IsDone;
        _visit.RemindMinutes = Remind < 0 ? null : Remind;
        Close(true);
    }
}

/// <summary>Health's goals and units: a weight to aim for, hours of sleep, minutes of exercise a week; kilograms or pounds.</summary>
public sealed partial class HealthGoalsDialogViewModel : DialogViewModel
{
    private readonly AppSettings _s;

    public HealthGoalsDialogViewModel(AppSettings s)
    {
        _s = s;
        _imperial = s.HealthImperial;
        _weightGoal = s.HealthWeightGoal > 0 ? Math.Round(s.HealthImperial ? s.HealthWeightGoal * HealthUnits.PoundsPerKg : s.HealthWeightGoal, 1).ToString("0.#", CultureInfo.CurrentCulture) : "";
        _sleepGoal = s.HealthSleepGoal.ToString("0.#", CultureInfo.CurrentCulture);
        _workoutGoal = s.HealthWorkoutGoal.ToString(CultureInfo.CurrentCulture);
    }

    public override double DialogWidth => 440;

    [ObservableProperty][NotifyPropertyChangedFor(nameof(WeightUnit))] private bool _imperial;
    [ObservableProperty] private string _weightGoal;
    [ObservableProperty] private string _sleepGoal;
    [ObservableProperty] private string _workoutGoal;
    [ObservableProperty] private string _error = "";

    public string WeightUnit => Imperial ? "lb" : "kg";

    partial void OnImperialChanged(bool value)
    {
        // Keep the goal the same weight in the other unit.
        if (double.TryParse(WeightGoal.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var w) && w > 0)
            WeightGoal = Math.Round(value ? w * HealthUnits.PoundsPerKg : w / HealthUnits.PoundsPerKg, 1).ToString("0.#", CultureInfo.CurrentCulture);
    }

    [RelayCommand]
    private void Save()
    {
        double weight = 0;
        if (WeightGoal.Trim().Length > 0 && (!double.TryParse(WeightGoal.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out weight) || weight <= 0 || weight > 1000))
        { Error = "The weight goal is a number (or leave it empty)."; return; }
        if (!double.TryParse(SleepGoal.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var sleep) || sleep < 3 || sleep > 14) { Error = "Hours of sleep: between 3 and 14."; return; }
        if (!int.TryParse(WorkoutGoal.Trim(), out var minutes) || minutes < 0 || minutes > 7 * 24 * 60) { Error = "Minutes of exercise a week, like 150."; return; }
        _s.HealthImperial = Imperial;
        _s.HealthWeightGoal = weight > 0 ? Math.Round(Imperial ? weight / HealthUnits.PoundsPerKg : weight, 2) : 0;
        _s.HealthSleepGoal = sleep;
        _s.HealthWorkoutGoal = minutes;
        Close(true);
    }
}
