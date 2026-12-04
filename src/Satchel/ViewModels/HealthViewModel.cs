using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.EntityFrameworkCore;
using Satchel.Controls;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels.Dialogs;

namespace Satchel.ViewModels;

/// <summary>A planned dose on the Health page, with Taken / Skipped / Undo.</summary>
public sealed class DoseRow(PlannedDose dose)
{
    public PlannedDose Dose { get; } = dose;
    public Medication Medication => Dose.Medication;
    public string Title => Medication.DisplayName;
    public string Subtitle => string.Join(" · ", new[] { Medication.Dose, Dose.StateText }.Where(s => s.Length > 0));
    public string TimeText => Dose.TimeText;
    public bool IsTaken => Dose.IsTaken;
    public bool IsSkipped => Dose.IsSkipped;
    public bool IsOpen => Dose.IsOpen;
    public bool IsLate => Dose.IsLate;
    public string Color => Medication.Color;
}

/// <summary>A medicine in the list: its schedule, how the last two weeks went, what's left.</summary>
public sealed class MedicationRow(Medication med, string adherence, string next)
{
    public Medication Medication { get; } = med;
    public string Title => Medication.DisplayName;
    public string Schedule => Medication.ScheduleText;
    public string Adherence { get; } = adherence;
    public string Next { get; } = next;
    public bool HasAdherence => Adherence.Length > 0;
    public bool IsLow => Medication.IsLow;
    public bool IsActive => Medication.IsActive;
    public string Detail => string.Join(" · ", new[] { Medication.Dose, Medication.Purpose }.Where(s => !string.IsNullOrWhiteSpace(s)));
}

/// <summary>A kind of workout and how much of it (the Workouts section).</summary>
public sealed record WorkoutKindRow(string Label, int Count, string Minutes, double Share);

/// <summary>
/// Health: weight, sleep, workouts, blood pressure / pulse / steps, medicine with reminders (and "Taken" right on the
/// reminder), and doctor visits with their results. Numbers are encrypted like Money's; goals and units in settings.
/// </summary>
public sealed partial class HealthViewModel : PageViewModel, IDisposable
{
    private readonly INavigator _nav;
    private readonly DataStore _store;
    private readonly DialogService _dialogs;
    private readonly ToastService _toasts;
    private readonly SettingsService _settings;
    private readonly HealthService _health;
    private readonly FileVault _vault;
    private List<HealthEntry> _entries = [];
    private List<Medication> _meds = [];
    private List<MedicationDose> _doses = [];
    private List<HealthVisit> _visits = [];
    private bool _loaded;

    public HealthViewModel(INavigator nav, DataStore store, DialogService dialogs, ToastService toasts, SettingsService settings, HealthService health, FileVault vault)
    {
        _nav = nav;
        _store = store;
        _dialogs = dialogs;
        _toasts = toasts;
        _settings = settings;
        _health = health;
        _vault = vault;
        _section = Sections.Any(x => x.Value == settings.Current.HealthSection) ? settings.Current.HealthSection : "Overview";
        HealthUnits.Imperial = settings.Current.HealthImperial;
        _health.Changed += OnHealthChanged;
    }

    public override string Title => "Health";

    public static IReadOnlyList<Choice<string>> Sections { get; } =
    [
        new("Overview", "Overview", Glyphs.Health), new("Weight", "Weight", Glyphs.AreaChart), new("Sleep", "Sleep", Glyphs.Moon),
        new("Workouts", "Workouts", Glyphs.Pulse), new("Vitals", "Blood pressure & more", Glyphs.Thermometer), new("Medication", "Medicine", Glyphs.Drop),
        new("Visits", "Doctor visits", Glyphs.ContactCard)
    ];

    public static IReadOnlyList<string> DefaultWorkouts { get; } = ["Walk", "Run", "Gym", "Cycling", "Swim", "Yoga", "Hike", "Football", "Tennis", "Stretching"];

    [ObservableProperty] private string _section;
    public bool IsOverview => Section == "Overview";
    public bool IsWeight => Section == "Weight";
    public bool IsSleep => Section == "Sleep";
    public bool IsWorkouts => Section == "Workouts";
    public bool IsVitals => Section == "Vitals";
    public bool IsMedication => Section == "Medication";
    public bool IsVisits => Section == "Visits";
    public string SectionTitle => Sections.First(s => s.Value == Section).Label;

    partial void OnSectionChanged(string value)
    {
        _settings.Current.HealthSection = value;
        foreach (var n in new[] { nameof(IsOverview), nameof(IsWeight), nameof(IsSleep), nameof(IsWorkouts), nameof(IsVitals), nameof(IsMedication), nameof(IsVisits), nameof(SectionTitle) })
            OnPropertyChanged(n);
    }

    // ----- what the page shows -----

    [ObservableProperty] private IReadOnlyList<MoneyStat> _tiles = [];
    [ObservableProperty] private IReadOnlyList<DoseRow> _todayDoses = [];
    [ObservableProperty] private IReadOnlyList<Medication> _asNeeded = [];
    [ObservableProperty] private IReadOnlyList<MedicationRow> _medications = [];
    [ObservableProperty] private IReadOnlyList<HealthEntry> _weightEntries = [];
    [ObservableProperty] private IReadOnlyList<HealthEntry> _sleepEntries = [];
    [ObservableProperty] private IReadOnlyList<HealthEntry> _workoutEntries = [];
    [ObservableProperty] private IReadOnlyList<HealthEntry> _vitalEntries = [];
    [ObservableProperty] private IReadOnlyList<ChartPoint> _weightPoints = [];
    [ObservableProperty] private IReadOnlyList<ChartPoint> _sleepPoints = [];
    [ObservableProperty] private IReadOnlyList<ChartPoint> _workoutWeeks = [];
    [ObservableProperty] private IReadOnlyList<ChartPoint> _pressurePoints = [];
    [ObservableProperty] private IReadOnlyList<WorkoutKindRow> _workoutKinds = [];
    [ObservableProperty] private IReadOnlyList<HealthVisit> _upcomingVisits = [];
    [ObservableProperty] private IReadOnlyList<HealthVisit> _pastVisits = [];
    [ObservableProperty] private string _weightText = "";
    [ObservableProperty] private string _sleepText = "";
    [ObservableProperty] private string _workoutText = "";
    [ObservableProperty] private string _medicineText = "";
    [ObservableProperty] private double _weightGoalShown = double.NaN;
    [ObservableProperty] private double _sleepFraction;
    [ObservableProperty] private double _workoutFraction;

    public string WeightUnit => HealthUnits.WeightUnit;
    public bool HasAnything => _entries.Count > 0 || _meds.Count > 0 || _visits.Count > 0;
    public bool HasTodayDoses => TodayDoses.Count > 0;
    public bool HasAsNeeded => AsNeeded.Count > 0;
    public bool HasMedications => Medications.Count > 0;
    public bool HasWeights => WeightEntries.Count > 0;
    public bool HasSleep => SleepEntries.Count > 0;
    public bool HasWorkouts => WorkoutEntries.Count > 0;
    public bool HasVitals => VitalEntries.Count > 0;
    public bool HasUpcoming => UpcomingVisits.Count > 0;
    public bool HasPast => PastVisits.Count > 0;
    public bool HasPressure => PressurePoints.Count(p => p.Value > 0) >= 2;

    public override async Task OnNavigatedToAsync(object? parameter)
    {
        HealthUnits.Imperial = _settings.Current.HealthImperial;
        await LoadAsync();
        switch (parameter)
        {
            case HealthTarget t:
                if (Sections.Any(s => s.Value == t.Section)) Section = t.Section;
                if (t.Id is int id)
                {
                    if (t.Section == "Visits" && _visits.FirstOrDefault(v => v.Id == id) is { } visit) await EditVisit(visit);
                    else if (t.Section == "Medication" && _meds.FirstOrDefault(m => m.Id == id) is { } med) await EditMedication(med);
                }
                break;
            case "weight": await Log(HealthKind.Weight); break;
            case "sleep": await Log(HealthKind.Sleep); break;
            case "workout": await Log(HealthKind.Workout); break;
            case "medicine": Section = "Medication"; await NewMedication(); break;
            case "visit": Section = "Visits"; await NewVisit(); break;
        }
    }

    public override void OnNewShortcut()
    {
        _ = Section switch
        {
            "Sleep" => Log(HealthKind.Sleep),
            "Workouts" => Log(HealthKind.Workout),
            "Vitals" => Log(HealthKind.BloodPressure),
            "Medication" => NewMedication(),
            "Visits" => NewVisit(),
            _ => Log(HealthKind.Weight)
        };
    }

    private void OnHealthChanged() => System.Windows.Application.Current?.Dispatcher.BeginInvoke(async () =>
    {
        if (_loaded) await LoadAsync();
    });

    private async Task LoadAsync()
    {
        var since = DateTime.Today.AddDays(-30);
        (_entries, _meds, _doses, _visits) = await _store.RunAsync(db => (
            db.HealthEntries.OrderByDescending(e => e.Date).ToList(),
            db.Medications.OrderBy(m => m.SortOrder).ToList(),
            db.MedicationDoses.Where(d => d.ScheduledAt >= since).ToList(),
            db.HealthVisits.OrderBy(v => v.Date).ToList()));
        _loaded = true;
        Build();
    }

    private void Build()
    {
        var today = DateTime.Today;
        var s = _settings.Current;
        string Fmt(double v, string f = "0.#") => v.ToString(f, CultureInfo.CurrentCulture);

        // ----- weight -----
        var weights = _entries.Where(e => e.Kind == HealthKind.Weight && e.Value > 0).ToList(); // newest first
        WeightEntries = weights;
        WeightGoalShown = s.HealthWeightGoal > 0 ? HealthUnits.ToShownWeight(s.HealthWeightGoal) : double.NaN;
        WeightPoints = DailyPoints(weights, today.AddDays(-89), today, e => HealthUnits.ToShownWeight(e.Value), "d MMM");
        string weightTile = "—", weightCaption = "Log your weight to see the trend";
        int weightTone = 0;
        if (weights.Count > 0)
        {
            var last = weights[0];
            weightTile = HealthUnits.Weight(last.Value);
            var monthAgo = weights.FirstOrDefault(e => e.Date.Date <= today.AddDays(-28));
            var change = monthAgo != null ? HealthUnits.ToShownWeight(last.Value) - HealthUnits.ToShownWeight(monthAgo.Value) : (double?)null;
            weightCaption = change is { } c ? $"{(c >= 0 ? "+" : "−")}{Fmt(Math.Abs(c))} {HealthUnits.WeightUnit} in a month" : Format.FriendlyDay(last.Date);
            if (s.HealthWeightGoal > 0)
            {
                var toGo = HealthUnits.ToShownWeight(last.Value) - HealthUnits.ToShownWeight(s.HealthWeightGoal);
                weightCaption += Math.Abs(toGo) < 0.25 ? " · at your goal" : $" · {Fmt(Math.Abs(toGo))} {HealthUnits.WeightUnit} to go";
                // Moving towards the goal is good, whichever way that is.
                if (change is { } ch && Math.Abs(ch) >= 0.2) weightTone = Math.Sign(ch) == Math.Sign(-toGo) || Math.Abs(toGo) < 0.25 ? 1 : -1;
            }
        }
        WeightText = weightCaption;

        // ----- sleep -----
        var nights = _entries.Where(e => e.Kind == HealthKind.Sleep && e.Value > 0).ToList();
        SleepEntries = nights;
        SleepPoints = Enumerable.Range(0, 30).Select(i => today.AddDays(-29 + i)).Select(d =>
        {
            var n = nights.Where(e => e.Date.Date == d).ToList();
            double h = n.Sum(e => e.Value);
            return new ChartPoint(d.Day.ToString(CultureInfo.CurrentCulture), Math.Round(h, 1),
                d.ToString("ddd d MMM", CultureInfo.CurrentCulture) + (n.FirstOrDefault()?.Value2 is >= 1 and var q ? " · " + HealthEntry.SleepQuality((int)q) : ""));
        }).ToList();
        var week = nights.Where(e => e.Date.Date > today.AddDays(-7)).ToList();
        double avg = week.Count > 0 ? week.Average(e => e.Value) : 0;
        SleepFraction = s.HealthSleepGoal > 0 ? Math.Clamp(avg / s.HealthSleepGoal, 0, 1) : 0;
        SleepText = week.Count == 0 ? "Log a night's sleep to see your average" : $"{HealthUnits.SleepHours(avg)} a night this week · goal {Fmt(s.HealthSleepGoal)} h";

        // ----- workouts -----
        var workouts = _entries.Where(e => e.Kind == HealthKind.Workout).ToList();
        WorkoutEntries = workouts;
        var weekStart = Format.StartOfWeek(today);
        WorkoutWeeks = Enumerable.Range(0, 12).Select(i => weekStart.AddDays(-7 * (11 - i))).Select(start =>
            new ChartPoint(start.ToString("d MMM", CultureInfo.CurrentCulture), Math.Round(workouts.Where(e => e.Date >= start && e.Date < start.AddDays(7)).Sum(e => e.Value)),
                "Week of " + Format.Date(start))).ToList();
        int thisWeek = (int)Math.Round(workouts.Where(e => e.Date >= weekStart).Sum(e => e.Value));
        WorkoutFraction = s.HealthWorkoutGoal > 0 ? Math.Clamp((double)thisWeek / s.HealthWorkoutGoal, 0, 1) : 0;
        WorkoutText = $"{Format.Hours(thisWeek)} this week" + (s.HealthWorkoutGoal > 0 ? $" of {Format.Hours(s.HealthWorkoutGoal)}" : "");
        var byKind = workouts.Where(e => e.Date >= today.AddDays(-90)).GroupBy(e => e.WorkoutTitle).Select(g => (g.Key, Count: g.Count(), Minutes: g.Sum(e => e.Value)))
            .OrderByDescending(g => g.Minutes).ToList();
        double most = byKind.Count > 0 ? Math.Max(1, byKind.Max(g => g.Minutes)) : 1;
        WorkoutKinds = byKind.Select(g => new WorkoutKindRow(g.Key, g.Count, Format.Hours((int)Math.Round(g.Minutes)), g.Minutes / most)).ToList();

        // ----- vitals -----
        VitalEntries = _entries.Where(e => e.Kind is HealthKind.BloodPressure or HealthKind.HeartRate or HealthKind.Steps).ToList();
        var pressure = _entries.Where(e => e.Kind == HealthKind.BloodPressure).ToList();
        PressurePoints = DailyPoints(pressure, today.AddDays(-89), today, e => e.Value, "d MMM");

        // ----- medicine -----
        var plan = HealthService.Plan(_meds, _doses, today);
        TodayDoses = plan.Select(d => new DoseRow(d)).ToList();
        AsNeeded = _meds.Where(m => m.IsActive && m.AsNeeded).ToList();
        int planned = plan.Count, taken = plan.Count(d => d.IsTaken);
        MedicineText = planned == 0 ? (AsNeeded.Count > 0 ? "Nothing planned today" : "No medicine planned") : $"{taken} of {planned} taken today";
        Medications = _meds.Select(m => new MedicationRow(m, Adherence(m), NextDose(m))).ToList();

        // ----- visits -----
        UpcomingVisits = _visits.Where(v => v.IsUpcoming).OrderBy(v => v.Date).ToList();
        PastVisits = _visits.Where(v => !v.IsUpcoming).OrderByDescending(v => v.Date).ToList();
        var next = UpcomingVisits.FirstOrDefault();

        Tiles =
        [
            new MoneyStat("Weight", weightTile, weightCaption, weightTone),
            new MoneyStat("Sleep this week", avg > 0 ? HealthUnits.SleepHours(avg) : "—", week.Count == 0 ? "No nights logged" : $"a night on average · {week.Count} logged",
                avg <= 0 ? 0 : avg >= s.HealthSleepGoal - 0.25 ? 1 : avg < s.HealthSleepGoal - 1 ? -1 : 0),
            new MoneyStat("Exercise this week", Format.Hours(thisWeek), s.HealthWorkoutGoal > 0 ? $"{(int)Math.Round(WorkoutFraction * 100)}% of {Format.Hours(s.HealthWorkoutGoal)}" : $"{workouts.Count(e => e.Date >= weekStart)} workouts",
                s.HealthWorkoutGoal > 0 && thisWeek >= s.HealthWorkoutGoal ? 1 : 0),
            new MoneyStat("Medicine today", planned == 0 ? "—" : $"{taken} / {planned}", planned == 0 ? "Nothing planned" : plan.Any(d => d.IsLate) ? "one is late" : "taken",
                planned == 0 ? 0 : taken == planned ? 1 : plan.Any(d => d.IsLate) ? -1 : 0),
            new MoneyStat("Next visit", next == null ? "—" : Format.FriendlyDay(next.Date), next == null ? "Nothing booked" : next.DisplayTitle + (next.HasTime ? " · " + Format.Time(next.Date) : "")),
        ];

        foreach (var n in new[] { nameof(HasAnything), nameof(HasTodayDoses), nameof(HasAsNeeded), nameof(HasMedications), nameof(HasWeights), nameof(HasSleep), nameof(HasWorkouts),
                     nameof(HasVitals), nameof(HasUpcoming), nameof(HasPast), nameof(HasPressure), nameof(WeightUnit) })
            OnPropertyChanged(n);
    }

    /// <summary>One point a day (the latest reading of the day; −1 where there's none, skipped by the line).</summary>
    private static List<ChartPoint> DailyPoints(IReadOnlyList<HealthEntry> newestFirst, DateTime from, DateTime to, Func<HealthEntry, double> value, string labelFormat)
    {
        var byDay = newestFirst.GroupBy(e => e.Date.Date).ToDictionary(g => g.Key, g => g.First());
        var list = new List<ChartPoint>();
        for (var d = from.Date; d <= to.Date; d = d.AddDays(1))
            list.Add(byDay.TryGetValue(d, out var e)
                ? new ChartPoint(d.ToString(labelFormat, CultureInfo.CurrentCulture), Math.Round(value(e), 1), d.ToString("ddd d MMM", CultureInfo.CurrentCulture) + " · " + e.Summary)
                : new ChartPoint(d.ToString(labelFormat, CultureInfo.CurrentCulture), -1));
        // Without any reading in the window there's nothing to draw.
        return list.Any(p => p.Value >= 0) ? list : [];
    }

    /// <summary>"13 of 14 taken in two weeks" (planned doses only).</summary>
    private string Adherence(Medication m)
    {
        if (m.AsNeeded)
        {
            int n = _doses.Count(d => d.MedicationId == m.Id && d.TakenAt != null && d.TakenAt >= DateTime.Today.AddDays(-14));
            return n == 0 ? "" : $"Taken {n} time{(n == 1 ? "" : "s")} in two weeks";
        }
        var since = DateTime.Today.AddDays(-13);
        // From when it started (or was added here), not doses "missed" before you tracked it.
        var began = (m.StartDate ?? m.CreatedAt).Date;
        var start = began > since ? began : since;
        int planned = 0, taken = 0;
        for (var d = start; d <= DateTime.Today; d = d.AddDays(1))
            foreach (var dose in HealthService.Plan([m], _doses, d))
            {
                if (dose.At > DateTime.Now) continue;
                planned++;
                if (dose.IsTaken) taken++;
            }
        return planned == 0 ? "" : $"{taken} of {planned} taken in two weeks";
    }

    private static string NextDose(Medication m)
    {
        if (!m.IsActive) return "Stopped";
        if (m.AsNeeded) return "When needed";
        for (int i = 0; i < 8; i++)
        {
            var day = DateTime.Today.AddDays(i);
            if (!m.IsDueOn(day)) continue;
            foreach (var t in m.TimeList)
                if (day + t > DateTime.Now) return $"Next: {(i == 0 ? "today" : i == 1 ? "tomorrow" : Format.FriendlyDay(day))} {Format.Time(day + t)}";
        }
        return "";
    }

    // ----- logging readings -----

    [RelayCommand] private void SetSection(string? s) { if (s != null && Sections.Any(x => x.Value == s)) Section = s; }
    [RelayCommand] private Task LogWeight() => Log(HealthKind.Weight);
    [RelayCommand] private Task LogSleep() => Log(HealthKind.Sleep);
    [RelayCommand] private Task LogWorkout() => Log(HealthKind.Workout);
    [RelayCommand] private Task LogPressure() => Log(HealthKind.BloodPressure);
    [RelayCommand] private Task LogPulse() => Log(HealthKind.HeartRate);
    [RelayCommand] private Task LogSteps() => Log(HealthKind.Steps);

    private IReadOnlyList<string> WorkoutChoices() =>
        _entries.Where(e => e.Kind == HealthKind.Workout && e.Label.Length > 0).GroupBy(e => e.Label.Trim(), StringComparer.CurrentCultureIgnoreCase)
            .OrderByDescending(g => g.Count()).Select(g => g.Key).Concat(DefaultWorkouts).Distinct(StringComparer.CurrentCultureIgnoreCase).Take(12).ToList();

    private async Task Log(HealthKind kind)
    {
        var entry = new HealthEntry { Kind = kind, Date = kind == HealthKind.Sleep ? DateTime.Today.AddHours(7) : DateTime.Now };
        // Start from the last reading of the kind (a weight, a usual workout).
        var last = _entries.FirstOrDefault(e => e.Kind == kind);
        if (last != null && kind is HealthKind.Weight or HealthKind.Workout)
        {
            if (kind == HealthKind.Weight) entry.Value = last.Value;
            else { entry.Label = last.Label; entry.Value = last.Value; }
        }
        if (await _dialogs.ShowAsync(new HealthEntryDialogViewModel(entry, isNew: true, WorkoutChoices())) is not true) return;
        await _store.AddAsync(entry);
        _toasts.Success($"{HealthEntry.KindTitle(kind)} logged · {entry.Summary}");
        await LoadAsync();
    }

    [RelayCommand]
    private async Task EditEntry(HealthEntry? entry)
    {
        if (entry == null) return;
        var result = await _dialogs.ShowAsync(new HealthEntryDialogViewModel(entry, isNew: false, WorkoutChoices()));
        if (result is "delete") { await DeleteEntry(entry); return; }
        if (result is not true) { await LoadAsync(); return; } // the dialog may have changed fields before Cancel
        entry.Touch();
        await _store.UpdateAsync(entry);
        await LoadAsync();
    }

    [RelayCommand]
    private async Task DeleteEntry(HealthEntry? entry)
    {
        if (entry == null) return;
        await _store.DeleteAsync(entry);
        await LoadAsync();
        _toasts.Show($"{HealthEntry.KindTitle(entry.Kind)} of {Format.FriendlyDay(entry.Date)} deleted", ToastKind.Info, "Undo", async () =>
        {
            entry.Id = 0;
            await _store.AddAsync(entry);
            await LoadAsync();
        }, durationMs: 5000);
    }

    [RelayCommand]
    private async Task EditGoals()
    {
        if (await _dialogs.ShowAsync(new HealthGoalsDialogViewModel(_settings.Current)) is not true) return;
        HealthUnits.Imperial = _settings.Current.HealthImperial;
        _settings.ScheduleSave();
        Build();
    }

    // ----- medicine -----

    [RelayCommand]
    private async Task NewMedication()
    {
        var med = new Medication { SortOrder = _meds.Count == 0 ? 0 : _meds.Max(m => m.SortOrder) + 1 };
        if (await _dialogs.ShowAsync(new MedicationDialogViewModel(med, isNew: true)) is not true) return;
        await _store.AddAsync(med);
        await LoadAsync();
        _toasts.Success(med.AsNeeded ? $"{med.DisplayName} added" : $"{med.DisplayName} added — {med.ScheduleText}" + (med.Remind ? ", with reminders" : ""));
    }

    [RelayCommand]
    private async Task EditMedication(Medication? med)
    {
        if (med == null) return;
        var result = await _dialogs.ShowAsync(new MedicationDialogViewModel(med, isNew: false));
        if (result is "delete")
        {
            if (!await _dialogs.ConfirmAsync($"Delete {med.DisplayName}?", "The medicine and its log of doses. Stopping it (untick “Taking it now”) keeps the log.", "Delete", danger: true)) return;
            await _store.BinAsync(med, db => db.Medications.Where(m => m.Id == med.Id).ExecuteDelete());
            await LoadAsync();
            return;
        }
        if (result is true)
        {
            med.Touch();
            await _store.UpdateAsync(med);
        }
        await LoadAsync();
    }

    [RelayCommand]
    private async Task TakeDose(DoseRow? row)
    {
        if (row == null) return;
        await _health.TakeAsync(row.Medication.Id, row.Dose.At);
    }

    [RelayCommand]
    private async Task SkipDose(DoseRow? row)
    {
        if (row == null) return;
        await _health.SkipAsync(row.Medication.Id, row.Dose.At);
    }

    [RelayCommand]
    private async Task UndoDose(DoseRow? row)
    {
        if (row?.Dose.Log is { } log) await _health.UndoAsync(log);
    }

    [RelayCommand]
    private async Task TakeAsNeeded(Medication? med)
    {
        if (med == null) return;
        await _health.TakeAsync(med.Id, null);
        _toasts.Success($"{med.DisplayName} — taken at {Format.Time(DateTime.Now)}");
    }

    /// <summary>More doses bought: adds them to what's left.</summary>
    [RelayCommand]
    private async Task Refill(Medication? med)
    {
        if (med == null) return;
        var text = await _dialogs.PromptAsync($"Refill {med.DisplayName}", med.Stock is { } s ? $"{s} left now. How many did you get?" : "How many doses did you get? From now on they're counted down as you take them.",
            "30", "doses", "Add");
        if (!int.TryParse(text?.Trim(), out var n) || n <= 0) return;
        med.Stock = (med.Stock ?? 0) + n;
        await _store.UpdateAsync(med);
        await LoadAsync();
        _toasts.Success($"{med.DisplayName}: {med.Stock} left");
    }

    // ----- visits -----

    private (IReadOnlyList<string> Doctors, IReadOnlyList<string> Places) VisitChoices() => (
        _visits.Select(v => v.Doctor.Trim()).Where(d => d.Length > 0).Distinct(StringComparer.CurrentCultureIgnoreCase).ToList(),
        _visits.Select(v => v.Place.Trim()).Where(p => p.Length > 0).Distinct(StringComparer.CurrentCultureIgnoreCase).ToList());

    [RelayCommand]
    private async Task NewVisit()
    {
        var visit = new HealthVisit();
        var (doctors, places) = VisitChoices();
        if (await _dialogs.ShowAsync(new VisitDialogViewModel(visit, isNew: true, doctors, places)) is not true) return;
        await _store.AddAsync(visit);
        await LoadAsync();
        _toasts.Success($"{visit.DisplayTitle} on {Format.FriendlyDay(visit.Date)} — it's on the calendar");
    }

    [RelayCommand]
    private async Task EditVisit(HealthVisit? visit)
    {
        if (visit == null) return;
        var (doctors, places) = VisitChoices();
        var result = await _dialogs.ShowAsync(new VisitDialogViewModel(visit, isNew: false, doctors, places));
        if (result is "delete")
        {
            await _store.DeleteAsync(visit);
            await LoadAsync();
            _toasts.Show($"{visit.DisplayTitle} deleted", ToastKind.Info, "Undo", async () => { visit.Id = 0; await _store.AddAsync(visit); await LoadAsync(); }, durationMs: 5000);
            return;
        }
        if (result is true)
        {
            visit.Touch();
            await _store.UpdateAsync(visit);
        }
        await LoadAsync();
    }

    [RelayCommand]
    private async Task MarkVisitDone(HealthVisit? visit)
    {
        if (visit == null) return;
        visit.IsDone = !visit.IsDone;
        await _store.UpdateAsync(visit);
        await LoadAsync();
        if (visit.IsDone && !visit.HasResults)
            _toasts.Show("Done — add what came out of it?", ToastKind.Success, "Results", () => _ = EditVisit(visit), durationMs: 6000);
    }

    /// <summary>A results file (a lab report, a scan) into the File vault, linked to the visit.</summary>
    [RelayCommand]
    private async Task AttachResults(HealthVisit? visit)
    {
        if (visit == null) return;
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = "The results (PDF or picture)", Filter = "Results|*.pdf;*.png;*.jpg;*.jpeg;*.webp;*.heic|All files|*.*" };
        if (dialog.ShowDialog() != true) return;
        var import = await _vault.AddFilesAsync([dialog.FileName], "Health");
        var file = import.Added.FirstOrDefault() ?? import.Duplicates.FirstOrDefault();
        if (file == null) { _toasts.Warning(import.Problems.FirstOrDefault() ?? "The file couldn't be added"); return; }
        visit.FileId = file.Id;
        await _store.UpdateAsync(visit);
        await LoadAsync();
        _toasts.Success("The results are in the File vault (folder Health)");
    }

    [RelayCommand]
    private void OpenResults(HealthVisit? visit)
    {
        if (visit?.FileId is int id) _nav.NavigateTo("Files", id);
    }

    public void Dispose() => _health.Changed -= OnHealthChanged;
}
