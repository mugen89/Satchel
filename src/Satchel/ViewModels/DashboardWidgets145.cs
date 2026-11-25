using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Core;
using Satchel.Models;
using Satchel.Services;

namespace Satchel.ViewModels;

/// <summary>Something that expires (a file in the File vault, a card or token in the Vault), for the Expiring widget.</summary>
public sealed record ExpiringRow(string Title, string Detail, DateTime Date, string Page, object Parameter, string Glyph)
{
    public int DaysLeft => (Date.Date - DateTime.Today).Days;
    public bool IsExpired => DaysLeft < 0;
    public bool IsSoon => DaysLeft is >= 0 and <= 30;
    public string WhenText => DaysLeft switch
    {
        < -1 => $"expired {-DaysLeft} days ago",
        -1 => "expired yesterday",
        0 => "expires today",
        1 => "expires tomorrow",
        <= 60 => $"in {DaysLeft} days",
        _ => Format.Date(Date)
    };
}

/// <summary>Files, cards and tokens that expire in the next three months (or already have).</summary>
public sealed partial class ExpiringWidget : WidgetViewModel
{
    public ExpiringWidget(DashboardViewModel owner) : base(owner) { }
    public override string Key => "expiring";
    public override string Title => "Expiring";
    public override string Glyph => Glyphs.Warning;
    public override string ActionText => "File vault";
    public override string ActionPage => "Files";
    public ObservableCollection<ExpiringRow> Items { get; } = [];
    protected override int DefaultCapacity => 5;

    [ObservableProperty] private string _summary = "";

    public override void Update(DashboardData data)
    {
        Items.Clear();
        var limit = DateTime.Today.AddDays(90);
        var rows = new List<ExpiringRow>();
        if (!PrivacyState.IsTabHidden("Files"))
            foreach (var f in data.ExpiringFiles.Where(f => f.ExpiresAt is { } e && e <= limit && e >= DateTime.Today.AddDays(-30)))
                rows.Add(new ExpiringRow(f.DisplayName, "File vault", f.ExpiresAt!.Value, "Files", f.Id, Glyphs.ProtectedDocument));
        if (!PrivacyState.IsTabHidden("Vault"))
        {
            var profiles = data.Profiles.ToDictionary(p => p.Id, p => p.Name);
            foreach (var a in data.Accounts.Where(a => a.ExpiresAt is { } e && e <= limit && e >= DateTime.Today.AddDays(-30)))
            {
                var profile = profiles.GetValueOrDefault(a.ProfileId, "");
                rows.Add(new ExpiringRow(string.IsNullOrWhiteSpace(a.Label) ? profile : a.Label, "Vault" + (profile.Length > 0 ? " · " + profile : ""), a.ExpiresAt!.Value, "Vault", a.ProfileId,
                    a.Kind == AccountKind.Card ? Glyphs.Card : Glyphs.Key));
            }
        }
        foreach (var r in rows.OrderBy(r => r.Date).Take(Capacity)) Items.Add(r);
        int soon = rows.Count(r => r.DaysLeft <= 30);
        Summary = rows.Count == 0 ? "Nothing expires in the next three months" : soon == 0 ? $"{rows.Count} in the next three months" : $"{soon} within a month";
        IsEmpty = Items.Count == 0;
    }

    [RelayCommand]
    private void Open(ExpiringRow? row)
    {
        if (row != null) Owner.Navigator.NavigateTo(row.Page, row.Parameter);
    }
}

/// <summary>Health at a glance: today's medicine (with Taken), the latest weight, last night's sleep, this week's exercise, the next visit.</summary>
public sealed partial class HealthWidget : WidgetViewModel
{
    public HealthWidget(DashboardViewModel owner) : base(owner) { }
    public override string Key => "health";
    public override string Title => "Health";
    public override string Glyph => Glyphs.Health;
    public override string ActionText => "Open";
    public override string ActionPage => "Health";
    public ObservableCollection<DoseRow> Doses { get; } = [];
    protected override int DefaultCapacity => 4;

    [ObservableProperty] private string _weightText = "—";
    [ObservableProperty] private string _sleepText = "—";
    [ObservableProperty] private string _exerciseText = "—";
    [ObservableProperty] private string _nextVisit = "";
    [ObservableProperty] private double _exerciseFraction;

    public bool HasDoses => Doses.Count > 0;
    public bool HasNextVisit => NextVisit.Length > 0;

    public override void Update(DashboardData data)
    {
        HealthUnits.Imperial = Owner.Settings.Current.HealthImperial;
        Doses.Clear();
        foreach (var d in HealthService.Plan(data.Medications, data.DosesToday, DateTime.Today).Where(d => d.IsOpen || d.At > DateTime.Now.AddHours(-3)).Take(Capacity))
            Doses.Add(new DoseRow(d));
        var weight = data.Health.Where(e => e.Kind == HealthKind.Weight && e.Value > 0).OrderByDescending(e => e.Date).FirstOrDefault();
        WeightText = weight == null ? "—" : HealthUnits.Weight(weight.Value);
        var sleep = data.Health.Where(e => e.Kind == HealthKind.Sleep && e.Value > 0).OrderByDescending(e => e.Date).FirstOrDefault();
        SleepText = sleep == null ? "—" : HealthUnits.SleepHours(sleep.Value) + (sleep.Date.Date == DateTime.Today ? "" : " · " + Format.FriendlyDay(sleep.Date));
        var weekStart = Format.StartOfWeek(DateTime.Today);
        int minutes = (int)Math.Round(data.Health.Where(e => e.Kind == HealthKind.Workout && e.Date >= weekStart).Sum(e => e.Value));
        int goal = Owner.Settings.Current.HealthWorkoutGoal;
        ExerciseText = Format.Hours(minutes) + (goal > 0 ? $" of {Format.Hours(goal)}" : "");
        ExerciseFraction = goal > 0 ? Math.Clamp((double)minutes / goal, 0, 1) : 0;
        var v = data.Visits.FirstOrDefault();
        NextVisit = v == null ? "" : $"{v.DisplayTitle} · {v.WhenText}";
        OnPropertyChanged(nameof(HasDoses));
        OnPropertyChanged(nameof(HasNextVisit));
        IsEmpty = weight == null && sleep == null && minutes == 0 && Doses.Count == 0 && v == null;
    }

    [RelayCommand]
    private async Task Take(DoseRow? row)
    {
        if (row == null) return;
        if (App.Services.GetService(typeof(HealthService)) is HealthService health) await health.TakeAsync(row.Medication.Id, row.Dose.At);
        Owner.Toasts.Success($"{row.Title} taken");
        await Owner.RefreshAsync();
    }

    [RelayCommand] private void LogWeight() => Owner.Navigator.NavigateTo("Health", "weight");
    [RelayCommand] private void Open() => Owner.Navigator.NavigateTo("Health");
}

/// <summary>Your top skills, the furthest along first: their level and how far to the next.</summary>
public sealed partial class SkillsWidget : WidgetViewModel
{
    public SkillsWidget(DashboardViewModel owner) : base(owner) { }
    public override string Key => "skills";
    public override string Title => "Skills";
    public override string Glyph => Glyphs.Target;
    public override string ActionText => "All";
    public override string ActionPage => "Skills";
    public ObservableCollection<SkillNode> Items { get; } = [];
    protected override int DefaultCapacity => 4;

    [ObservableProperty] private string _weekText = "";

    public override void Update(DashboardData data)
    {
        Items.Clear();
        var totals = SkillMath.Totals(data.Skills, data.SkillMinutes);
        // The top skills, the furthest along first.
        foreach (var s in data.Skills.Where(s => s.ParentId == null || data.Skills.All(p => p.Id != s.ParentId)).OrderByDescending(s => totals.GetValueOrDefault(s.Id)).Take(Capacity))
            Items.Add(new SkillNode(s, 0, data.SkillMinutes.GetValueOrDefault(s.Id), totals.GetValueOrDefault(s.Id), 0));
        WeekText = data.SkillWeekMinutes > 0 ? $"{Format.Hours(data.SkillWeekMinutes)} practised this week" : "Nothing practised this week yet";
        IsEmpty = Items.Count == 0;
    }

    [RelayCommand]
    private void Open(SkillNode? node)
    {
        if (node != null) Owner.Navigator.NavigateTo("Skills", node.Id);
    }

    [RelayCommand]
    private void Create() => Owner.Navigator.NavigateTo("Skills", "new");
}
