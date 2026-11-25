using System.ComponentModel.DataAnnotations.Schema;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Satchel.Models;

public enum HealthKind { Weight = 0, Sleep = 1, Workout = 2, BloodPressure = 3, HeartRate = 4, Steps = 5 }
public enum VisitKind { Appointment = 0, Checkup = 1, Test = 2, Vaccination = 3, Dentist = 4, Therapy = 5, Other = 9 }

/// <summary>Opens a part of the Health tab (Overview, Weight, Sleep, Workouts, Medication, Visits), and an item in it.</summary>
public sealed record HealthTarget(string Section, int? Id = null);

/// <summary>Kilograms and kilometres are stored; this shows them the way you chose (Settings → Health).</summary>
public static class HealthUnits
{
    public static bool Imperial { get; set; }
    public const double PoundsPerKg = 2.2046226218;
    public const double MilesPerKm = 0.621371192;

    public static string WeightUnit => Imperial ? "lb" : "kg";
    public static string DistanceUnit => Imperial ? "mi" : "km";
    public static double ToShownWeight(double kg) => Imperial ? kg * PoundsPerKg : kg;
    public static double FromShownWeight(double shown) => Imperial ? shown / PoundsPerKg : shown;
    public static double ToShownDistance(double km) => Imperial ? km * MilesPerKm : km;
    public static double FromShownDistance(double shown) => Imperial ? shown / MilesPerKm : shown;
    public static string Weight(double kg) => ToShownWeight(kg).ToString("0.#", CultureInfo.CurrentCulture) + " " + WeightUnit;
    public static string Distance(double km) => ToShownDistance(km).ToString("0.##", CultureInfo.CurrentCulture) + " " + DistanceUnit;

    public static string SleepHours(double hours)
    {
        int minutes = (int)Math.Round(hours * 60);
        return minutes % 60 == 0 ? $"{minutes / 60} h" : $"{minutes / 60} h {minutes % 60:00}";
    }
}

/// <summary>
/// One reading or log in Health: a weight, a night's sleep, a workout, blood pressure, a resting pulse, a day's steps. The
/// numbers are encrypted (as invariant text) like Money's amounts, so sums and charts are worked out in memory.
/// </summary>
/// <remarks>
/// Weight: Value = kg, Value2 = body fat %. Sleep: Date = when you woke up, Value = hours, Value2 = quality 1–5.
/// Workout: Date = when it started, Label = the kind ("Run", "Gym"), Value = minutes, Value2 = km, Value3 = kcal, Effort 1–5.
/// Blood pressure: Value = systolic, Value2 = diastolic, Value3 = pulse. Heart rate: Value = bpm. Steps: Value = steps.
/// </remarks>
public partial class HealthEntry : Entity
{
    [ObservableProperty] private HealthKind _kind;
    [ObservableProperty] private DateTime _date = DateTime.Now;
    [ObservableProperty][property: Encrypted] private string _valueText = "";
    [ObservableProperty][property: Encrypted] private string _value2Text = "";
    [ObservableProperty][property: Encrypted] private string _value3Text = "";
    [ObservableProperty][property: Encrypted] private string _label = "";
    [ObservableProperty][property: Encrypted] private string _note = "";
    [ObservableProperty] private int _effort;

    [NotMapped] public double Value { get => Read(ValueText); set => ValueText = Write(value); }
    [NotMapped] public double Value2 { get => Read(Value2Text); set => Value2Text = Write(value); }
    [NotMapped] public double Value3 { get => Read(Value3Text); set => Value3Text = Write(value); }

    public static double Read(string? text) => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;
    public static string Write(double value) => value == 0 ? "" : value.ToString("R", CultureInfo.InvariantCulture);

    [NotMapped] public string WorkoutTitle => string.IsNullOrWhiteSpace(Label) ? "Workout" : Label;
    [NotMapped] public string DateText => Core.Format.FriendlyDay(Date) + (Kind is HealthKind.Workout or HealthKind.BloodPressure or HealthKind.HeartRate && Date.TimeOfDay != TimeSpan.Zero ? " · " + Core.Format.Time(Date) : "");
    [NotMapped] public bool HasNote => !string.IsNullOrWhiteSpace(Note);

    /// <summary>The reading in a few words: "82.4 kg", "7 h 30 · good", "45 min · 5.2 km · 380 kcal", "128 / 82 · 64 bpm".</summary>
    [NotMapped] public string Summary => Kind switch
    {
        HealthKind.Weight => HealthUnits.Weight(Value) + (Value2 > 0 ? $" · {Value2:0.#} % fat" : ""),
        HealthKind.Sleep => HealthUnits.SleepHours(Value) + (Value2 is >= 1 and <= 5 ? " · " + SleepQuality((int)Value2) : ""),
        HealthKind.Workout => string.Join(" · ", new[]
        {
            Value > 0 ? Core.Format.Hours((int)Math.Round(Value)) : "",
            Value2 > 0 ? HealthUnits.Distance(Value2) : "",
            Value3 > 0 ? $"{Value3:0} kcal" : ""
        }.Where(s => s.Length > 0)),
        HealthKind.BloodPressure => $"{Value:0} / {Value2:0}" + (Value3 > 0 ? $" · {Value3:0} bpm" : ""),
        HealthKind.HeartRate => $"{Value:0} bpm",
        HealthKind.Steps => Value.ToString("#,0", CultureInfo.CurrentCulture) + " steps",
        _ => ValueText
    };

    public static string SleepQuality(int q) => q switch { 1 => "awful", 2 => "poor", 3 => "okay", 4 => "good", 5 => "great", _ => "" };

    public static string KindTitle(HealthKind k) => k switch
    {
        HealthKind.Weight => "Weight",
        HealthKind.Sleep => "Sleep",
        HealthKind.Workout => "Workout",
        HealthKind.BloodPressure => "Blood pressure",
        HealthKind.HeartRate => "Resting pulse",
        _ => "Steps"
    };

    partial void OnValueTextChanged(string value) => OnPropertyChanged(nameof(Summary));
    partial void OnValue2TextChanged(string value) => OnPropertyChanged(nameof(Summary));
    partial void OnValue3TextChanged(string value) => OnPropertyChanged(nameof(Summary));
    partial void OnLabelChanged(string value) => OnPropertyChanged(nameof(WorkoutTitle));
}

/// <summary>A medicine or supplement: what, how much, when (times of day, on some weekdays), with reminders and a count of what's left.</summary>
public partial class Medication : Entity
{
    [ObservableProperty][property: Encrypted] private string _name = "";
    /// <summary>"1 tablet", "500 mg", "10 drops".</summary>
    [ObservableProperty][property: Encrypted] private string _dose = "";
    /// <summary>What it's for.</summary>
    [ObservableProperty][property: Encrypted] private string _purpose = "";
    [ObservableProperty][property: Encrypted] private string _note = "";
    /// <summary>Times of day, "08:00,20:00" (empty with <see cref="AsNeeded"/>).</summary>
    [ObservableProperty] private string _times = "08:00";
    /// <summary>Weekdays as bits (bit 0 = Sunday … bit 6 = Saturday); 127 = every day.</summary>
    [ObservableProperty] private int _days = 127;
    /// <summary>Taken when needed: no schedule, no reminders, just a log.</summary>
    [ObservableProperty] private bool _asNeeded;
    [ObservableProperty] private bool _isActive = true;
    [ObservableProperty] private bool _remind = true;
    [ObservableProperty] private DateTime? _startDate;
    [ObservableProperty] private DateTime? _endDate;
    /// <summary>Doses left (null = not counted). Taking one counts down; a reminder comes at <see cref="RefillAt"/>.</summary>
    [ObservableProperty] private int? _stock;
    [ObservableProperty] private int _refillAt = 7;
    [ObservableProperty] private string _color = "rose";
    [ObservableProperty] private double _sortOrder;

    [NotMapped] public string DisplayName => string.IsNullOrWhiteSpace(Name) ? "Medicine" : Name;

    [NotMapped] public IReadOnlyList<TimeSpan> TimeList => ParseTimes(Times);

    public static List<TimeSpan> ParseTimes(string? text)
    {
        var list = new List<TimeSpan>();
        foreach (var part in (text ?? "").Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries))
            if (TimeSpan.TryParseExact(part.Trim(), ["h\\:mm", "hh\\:mm", "h", "hh"], CultureInfo.InvariantCulture, out var t) && t < TimeSpan.FromDays(1)) list.Add(t);
        return list.Distinct().OrderBy(t => t).ToList();
    }

    public static string WriteTimes(IEnumerable<TimeSpan> times) => string.Join(",", times.Distinct().OrderBy(t => t).Select(t => $"{t.Hours:00}:{t.Minutes:00}"));

    /// <summary>Taken on this day (active, within its dates, on a chosen weekday).</summary>
    public bool IsDueOn(DateTime day)
    {
        day = day.Date;
        if (!IsActive || AsNeeded) return false;
        if (StartDate is { } s && day < s.Date) return false;
        if (EndDate is { } e && day > e.Date) return false;
        return (Days & (1 << (int)day.DayOfWeek)) != 0;
    }

    [NotMapped] public string ScheduleText
    {
        get
        {
            if (AsNeeded) return "When needed";
            var times = string.Join(", ", TimeList.Select(t => Core.Format.Time(DateTime.Today + t)));
            var days = Days == 127 ? "every day" : string.Join(" ", Enumerable.Range(0, 7).Select(i => (i + (Core.Format.WeekStartsMonday ? 1 : 0)) % 7)
                .Where(i => (Days & (1 << i)) != 0).Select(i => CultureInfo.CurrentCulture.DateTimeFormat.AbbreviatedDayNames[i]));
            return times.Length == 0 ? days : $"{times} · {days}";
        }
    }

    [NotMapped] public bool IsLow => Stock is { } s && s <= RefillAt;
    [NotMapped] public string StockText => Stock is { } s ? (s <= 0 ? "None left" : $"{s} left") : "";
    [NotMapped] public bool HasStock => Stock != null;

    partial void OnNameChanged(string value) => OnPropertyChanged(nameof(DisplayName));
    partial void OnTimesChanged(string value) { OnPropertyChanged(nameof(TimeList)); OnPropertyChanged(nameof(ScheduleText)); }
    partial void OnDaysChanged(int value) => OnPropertyChanged(nameof(ScheduleText));
    partial void OnAsNeededChanged(bool value) => OnPropertyChanged(nameof(ScheduleText));
    partial void OnStockChanged(int? value) { OnPropertyChanged(nameof(IsLow)); OnPropertyChanged(nameof(StockText)); OnPropertyChanged(nameof(HasStock)); }
    partial void OnRefillAtChanged(int value) => OnPropertyChanged(nameof(IsLow));
}

/// <summary>A dose taken (or skipped). <see cref="ScheduledAt"/> is the planned time; a dose taken when needed has none of its own.</summary>
public partial class MedicationDose : Entity
{
    [ObservableProperty] private int _medicationId;
    [ObservableProperty] private DateTime _scheduledAt;
    [ObservableProperty] private DateTime? _takenAt;
    [ObservableProperty] private bool _skipped;
}

/// <summary>A doctor's appointment, a check-up, a test, a vaccination — with notes before and the results after.</summary>
public partial class HealthVisit : Entity
{
    [ObservableProperty] private VisitKind _kind;
    [ObservableProperty] private DateTime _date = DateTime.Today.AddDays(7).AddHours(9);
    [ObservableProperty] private bool _hasTime = true;
    [ObservableProperty] private int _minutes = 30;
    [ObservableProperty][property: Encrypted] private string _title = "";
    [ObservableProperty][property: Encrypted] private string _doctor = "";
    [ObservableProperty][property: Encrypted] private string _place = "";
    /// <summary>What to ask or bring.</summary>
    [ObservableProperty][property: Encrypted] private string _notes = "";
    /// <summary>What came out of it: results, values, what to do next.</summary>
    [ObservableProperty][property: Encrypted] private string _results = "";
    [ObservableProperty] private bool _isDone;
    /// <summary>Minutes before to remind you (null = no reminder).</summary>
    [ObservableProperty] private int? _remindMinutes = 1440;
    /// <summary>A results file (a lab report, a scan) in the File vault.</summary>
    [ObservableProperty] private int? _fileId;

    [NotMapped] public string KindText => KindName(Kind);
    [NotMapped] public string DisplayTitle => string.IsNullOrWhiteSpace(Title) ? KindText : Title;
    [NotMapped] public bool IsUpcoming => !IsDone && (HasTime ? Date >= DateTime.Now.AddMinutes(-Minutes) : Date.Date >= DateTime.Today);
    [NotMapped] public bool HasResults => !string.IsNullOrWhiteSpace(Results);
    [NotMapped] public bool HasNotes => !string.IsNullOrWhiteSpace(Notes);
    [NotMapped] public string WhenText => HasTime ? $"{Core.Format.FriendlyDay(Date)} · {Core.Format.Time(Date)}" : Core.Format.FriendlyDay(Date);
    [NotMapped] public string WhoText => string.Join(" · ", new[] { Doctor, Place }.Where(s => !string.IsNullOrWhiteSpace(s)));

    public static string KindName(VisitKind k) => k switch
    {
        VisitKind.Checkup => "Check-up",
        VisitKind.Test => "Test",
        VisitKind.Vaccination => "Vaccination",
        VisitKind.Dentist => "Dentist",
        VisitKind.Therapy => "Therapy",
        VisitKind.Other => "Visit",
        _ => "Appointment"
    };

    public static string KindGlyph(VisitKind k) => k switch
    {
        VisitKind.Test => Core.Glyphs.Pulse,
        VisitKind.Vaccination => Core.Glyphs.Shield,
        VisitKind.Dentist => Core.Glyphs.Sparkle,
        VisitKind.Therapy => Core.Glyphs.Chat,
        _ => Core.Glyphs.Health
    };

    [NotMapped] public string Glyph => KindGlyph(Kind);

    partial void OnKindChanged(VisitKind value) { OnPropertyChanged(nameof(KindText)); OnPropertyChanged(nameof(DisplayTitle)); OnPropertyChanged(nameof(Glyph)); }
    partial void OnTitleChanged(string value) => OnPropertyChanged(nameof(DisplayTitle));
    partial void OnDateChanged(DateTime value) { OnPropertyChanged(nameof(WhenText)); OnPropertyChanged(nameof(IsUpcoming)); }
    partial void OnHasTimeChanged(bool value) => OnPropertyChanged(nameof(WhenText));
    partial void OnIsDoneChanged(bool value) => OnPropertyChanged(nameof(IsUpcoming));
    partial void OnResultsChanged(string value) => OnPropertyChanged(nameof(HasResults));
    partial void OnNotesChanged(string value) => OnPropertyChanged(nameof(HasNotes));
    partial void OnDoctorChanged(string value) => OnPropertyChanged(nameof(WhoText));
    partial void OnPlaceChanged(string value) => OnPropertyChanged(nameof(WhoText));
}
