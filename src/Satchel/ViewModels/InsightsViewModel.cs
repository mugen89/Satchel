using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Controls;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;

namespace Satchel.ViewModels;

public sealed record InsightStat(string Value, string Label, string Glyph, string Page);

/// <summary>Insights: charts of what you do in Satchel — activity, tasks, reading, play, watching, mood, studying.</summary>
public sealed partial class InsightsViewModel : PageViewModel
{
    private readonly INavigator _nav;
    private readonly DataStore _store;
    private readonly Services.SettingsService? _settings;
    private DateTime _gridStart;

    public InsightsViewModel(INavigator nav, DataStore store, Services.SettingsService settings)
    {
        _nav = nav;
        _store = store;
        _settings = settings;
    }

    public override string Title => "Insights";
    public ObservableCollection<InsightStat> Stats { get; } = [];
    public ObservableCollection<ChartPoint> Activity { get; } = [];
    public ObservableCollection<ChartPoint> TasksWeekly { get; } = [];
    public ObservableCollection<ChartPoint> PagesWeekly { get; } = [];
    public ObservableCollection<ChartPoint> HoursMonthly { get; } = [];
    public ObservableCollection<ChartPoint> WatchedWeekly { get; } = [];
    public ObservableCollection<ChartPoint> Mood { get; } = [];
    public ObservableCollection<ChartPoint> Reviews { get; } = [];
    // 1.4.5: Health and Skills
    public ObservableCollection<ChartPoint> Weight { get; } = [];
    public ObservableCollection<ChartPoint> SleepWeekly { get; } = [];
    public ObservableCollection<ChartPoint> ExerciseWeekly { get; } = [];
    public ObservableCollection<ChartPoint> PracticeWeekly { get; } = [];
    [ObservableProperty] private bool _hasWeight;
    [ObservableProperty] private bool _hasSleep;
    [ObservableProperty] private bool _hasExercise;
    [ObservableProperty] private bool _hasPractice;
    [ObservableProperty] private string _weightText = "";
    [ObservableProperty] private string _sleepText = "";
    [ObservableProperty] private string _weightUnit = "kg";

    [ObservableProperty] private string _activityText = "";
    [ObservableProperty] private string _moodText = "";
    [ObservableProperty] private string _reviewText = "";
    [ObservableProperty] private bool _hasMood;
    [ObservableProperty] private bool _hasReviews;

    public override async Task OnNavigatedToAsync(object? parameter) => await LoadAsync();

    private sealed record Raw(
        List<DateTime> TasksDone, List<DateTime> NotesCreated, List<(DateTime Date, int Mood)> Moods, List<(DateTime Date, int Pages)> Reading,
        List<(DateTime Date, int Minutes)> Play, List<DateTime> VideosWatched, List<DateTime> Episodes, List<DateTime> Movies, List<(DateTime At, int Grade)> Reviews,
        List<DateTime> Photos, List<DateTime> Bookmarks, List<DateTime> BooksFinished, List<DateTime> GamesFinished, List<DateTime> Journals,
        List<HealthEntry> Health, List<(DateTime Date, int Minutes)> Practice);

    private async Task LoadAsync()
    {
        IsLoading = true;
        try
        {
            var since = DateTime.Today.AddDays(-400);
            var raw = await _store.RunAsync(db =>
            {
                var watch = db.WatchItems.Select(w => new { w.Kind, w.FinishedAt, w.EpisodesJson }).ToList();
                return new Raw(
                    db.Tasks.Where(t => t.CompletedAt != null && t.CompletedAt >= since).Select(t => t.CompletedAt!.Value).ToList(),
                    db.Notes.Where(n => !n.IsTrashed && n.CreatedAt >= since).Select(n => n.CreatedAt).ToList(),
                    db.Notes.Where(n => n.Type == NoteType.Journal && n.Mood > 0 && n.JournalDate != null && n.JournalDate >= since).Select(n => new { n.JournalDate, n.Mood }).ToList()
                        .Select(n => (n.JournalDate!.Value.Date, n.Mood)).ToList(),
                    db.ReadingSessions.Where(s => s.Date >= since).Select(s => new { s.Date, s.Pages }).ToList().Select(s => (s.Date, s.Pages)).ToList(),
                    db.PlaySessions.Where(s => s.Date >= since).Select(s => new { s.Date, s.Minutes }).ToList().Select(s => (s.Date, s.Minutes)).ToList(),
                    db.Videos.Where(v => v.WatchedAt != null && v.WatchedAt >= since).Select(v => v.WatchedAt!.Value).ToList(),
                    watch.Where(w => w.Kind == WatchKind.Show).SelectMany(w => WatchItem.ParseEpisodes(w.EpisodesJson)).Where(e => e.WatchedAt >= since).Select(e => e.WatchedAt!.Value).ToList(),
                    watch.Where(w => w.Kind == WatchKind.Movie && w.FinishedAt >= since).Select(w => w.FinishedAt!.Value).ToList(),
                    db.ReviewLogs.Where(r => r.ReviewedAt >= since).Select(r => new { r.ReviewedAt, r.Grade }).ToList().Select(r => (r.ReviewedAt, r.Grade)).ToList(),
                    db.Photos.Where(p => p.CreatedAt >= since).Select(p => p.CreatedAt).ToList(),
                    db.Bookmarks.Where(b => b.CreatedAt >= since).Select(b => b.CreatedAt).ToList(),
                    db.Books.Where(b => b.FinishedAt != null).Select(b => b.FinishedAt!.Value).ToList(),
                    db.Games.Where(g => g.FinishedAt != null).Select(g => g.FinishedAt!.Value).ToList(),
                    db.Notes.Where(n => n.Type == NoteType.Journal && !n.IsTrashed && n.JournalDate != null && n.JournalDate >= since).Select(n => n.JournalDate!.Value).ToList(),
                    db.HealthEntries.Where(e => e.Date >= since && (e.Kind == HealthKind.Weight || e.Kind == HealthKind.Sleep || e.Kind == HealthKind.Workout)).ToList(),
                    db.SkillPractices.Where(p => p.Date >= since).Select(p => new { p.Date, p.Minutes }).ToList().Select(p => (p.Date, p.Minutes))
                        .Concat(db.StudySessions.Where(x => x.Date >= since).Select(x => new { x.Date, x.Minutes }).ToList().Select(x => (x.Date, x.Minutes))).ToList());
            });
            Build(raw);
        }
        finally
        {
            IsLoading = false;
        }
    }

    private void Build(Raw r)
    {
        var today = DateTime.Today;
        var culture = CultureInfo.CurrentCulture;

        // ----- activity grid: 26 weeks, one cell per day -----
        _gridStart = Format.StartOfWeek(today.AddDays(-7 * 25));
        var perDay = new Dictionary<DateTime, int>();
        void Count(IEnumerable<DateTime> dates) { foreach (var d in dates) perDay[d.Date] = perDay.GetValueOrDefault(d.Date) + 1; }
        Count(r.TasksDone); Count(r.NotesCreated); Count(r.Reading.Select(x => x.Date)); Count(r.Play.Select(x => x.Date)); Count(r.VideosWatched);
        Count(r.Episodes); Count(r.Movies); Count(r.Photos.Select(d => d.Date).Distinct()); Count(r.Bookmarks); Count(r.Journals);
        Count(r.Reviews.Select(x => x.At.Date).Distinct());
        Count(r.Health.Where(e => e.Kind == HealthKind.Workout).Select(e => e.Date));
        Count(r.Practice.Select(x => x.Date.Date).Distinct());
        Activity.Clear();
        for (var d = _gridStart; d <= today; d = d.AddDays(1))
            Activity.Add(new ChartPoint(d.ToString("MMM", culture), perDay.GetValueOrDefault(d), d.ToString("ddd d MMM yyyy", culture)));
        int activeDays = Activity.Count(p => p.Value > 0);
        int streak = 0;
        for (var d = today; perDay.GetValueOrDefault(d) > 0; d = d.AddDays(-1)) streak++;
        ActivityText = $"{activeDays} active days in the last 6 months · {(streak == 0 ? "no streak today yet" : streak == 1 ? "1-day streak" : $"{streak}-day streak")}";

        // ----- weekly series (12 weeks) -----
        var weekStart = Format.StartOfWeek(today).AddDays(-7 * 11);
        List<ChartPoint> Weekly(IEnumerable<(DateTime Date, double Amount)> source, string unit)
        {
            var list = new List<ChartPoint>();
            var data = source.ToList();
            for (int i = 0; i < 12; i++)
            {
                var start = weekStart.AddDays(7 * i);
                var value = data.Where(x => x.Date >= start && x.Date < start.AddDays(7)).Sum(x => x.Amount);
                list.Add(new ChartPoint(start.ToString("d MMM", culture), value, $"Week of {start.ToString("d MMM", culture)}"));
            }
            return list;
        }
        Fill(TasksWeekly, Weekly(r.TasksDone.Select(d => (d, 1.0)), "tasks"));
        Fill(PagesWeekly, Weekly(r.Reading.Select(x => (x.Date, (double)x.Pages)), "pages"));
        Fill(WatchedWeekly, Weekly(r.VideosWatched.Concat(r.Episodes).Concat(r.Movies).Select(d => (d, 1.0)), "watched"));

        // ----- hours played per month (12 months) -----
        HoursMonthly.Clear();
        var month = new DateTime(today.Year, today.Month, 1).AddMonths(-11);
        for (int i = 0; i < 12; i++)
        {
            var m = month.AddMonths(i);
            var hours = r.Play.Where(x => x.Date >= m && x.Date < m.AddMonths(1)).Sum(x => x.Minutes) / 60.0;
            HoursMonthly.Add(new ChartPoint(m.ToString("MMM", culture), Math.Round(hours, 1), m.ToString("MMMM yyyy", culture)));
        }

        // ----- mood (journal), last 60 days -----
        Mood.Clear();
        var moods = r.Moods.GroupBy(m => m.Date).ToDictionary(g => g.Key, g => g.Average(x => x.Mood));
        for (var d = today.AddDays(-59); d <= today; d = d.AddDays(1))
            Mood.Add(new ChartPoint(d.ToString("d MMM", culture), moods.TryGetValue(d, out var v) ? v : -1, d.ToString("ddd d MMM", culture)));
        HasMood = moods.Keys.Any(d => d >= today.AddDays(-59));
        MoodText = HasMood ? $"Average {moods.Where(kv => kv.Key >= today.AddDays(-29)).Select(kv => kv.Value).DefaultIfEmpty(0).Average():0.0} over the last 30 days (1 rough … 5 great)" : "";

        // ----- flashcards, last 30 days -----
        Reviews.Clear();
        for (var d = today.AddDays(-29); d <= today; d = d.AddDays(1))
        {
            var day = r.Reviews.Where(x => x.At.Date == d).ToList();
            Reviews.Add(new ChartPoint(d.ToString("d MMM", culture), day.Count, d.ToString("ddd d MMM", culture)));
        }
        HasReviews = r.Reviews.Any(x => x.At >= today.AddDays(-29));
        var recent = r.Reviews.Where(x => x.At >= today.AddDays(-29)).ToList();
        ReviewText = recent.Count == 0 ? "" : $"{recent.Count} answers · {Math.Round(100.0 * recent.Count(x => x.Grade >= 3) / recent.Count)}% remembered";

        // ----- health (1.4.5): weight over half a year, sleep and exercise by the week -----
        HealthUnits.Imperial = _settings?.Current.HealthImperial ?? false;
        WeightUnit = HealthUnits.WeightUnit;
        Weight.Clear();
        var weights = r.Health.Where(e => e.Kind == HealthKind.Weight && e.Value > 0).GroupBy(e => e.Date.Date).ToDictionary(g => g.Key, g => g.OrderByDescending(e => e.Date).First().Value);
        for (var d = today.AddDays(-179); d <= today; d = d.AddDays(1))
            Weight.Add(new ChartPoint(d.ToString("d MMM", culture), weights.TryGetValue(d, out var kg) ? Math.Round(HealthUnits.ToShownWeight(kg), 1) : -1, d.ToString("ddd d MMM", culture)));
        HasWeight = weights.Keys.Count(d => d >= today.AddDays(-179)) >= 2;
        var lastWeights = weights.Where(kv => kv.Key >= today.AddDays(-179)).OrderBy(kv => kv.Key).ToList();
        WeightText = lastWeights.Count >= 2
            ? $"{HealthUnits.Weight(lastWeights[^1].Value)} now · {(lastWeights[^1].Value >= lastWeights[0].Value ? "+" : "−")}{Math.Abs(HealthUnits.ToShownWeight(lastWeights[^1].Value) - HealthUnits.ToShownWeight(lastWeights[0].Value)).ToString("0.#", culture)} {HealthUnits.WeightUnit} since {lastWeights[0].Key.ToString("d MMM", culture)}"
            : "";
        Fill(ExerciseWeekly, Weekly(r.Health.Where(e => e.Kind == HealthKind.Workout).Select(e => (e.Date, e.Value)), "min"));
        HasExercise = ExerciseWeekly.Any(p => p.Value > 0);
        SleepWeekly.Clear();
        var nights = r.Health.Where(e => e.Kind == HealthKind.Sleep && e.Value > 0).ToList();
        for (int i = 0; i < 12; i++)
        {
            var start = weekStart.AddDays(7 * i);
            var week = nights.Where(e => e.Date >= start && e.Date < start.AddDays(7)).ToList();
            SleepWeekly.Add(new ChartPoint(start.ToString("d MMM", culture), week.Count == 0 ? 0 : Math.Round(week.Average(e => e.Value), 1), $"Week of {start.ToString("d MMM", culture)} · {week.Count} nights"));
        }
        HasSleep = SleepWeekly.Any(p => p.Value > 0);
        var recentNights = nights.Where(e => e.Date >= today.AddDays(-29)).ToList();
        SleepText = recentNights.Count == 0 ? "" : $"{HealthUnits.SleepHours(recentNights.Average(e => e.Value))} a night on average over the last 30 days";
        Fill(PracticeWeekly, Weekly(r.Practice.Select(x => (x.Date, x.Minutes / 60.0)), "h").Select(p => p with { Value = Math.Round(p.Value, 1) }));
        HasPractice = PracticeWeekly.Any(p => p.Value > 0);

        // ----- headline numbers -----
        Stats.Clear();
        var monthStart = new DateTime(today.Year, today.Month, 1);
        Stats.Add(new InsightStat(r.TasksDone.Count(d => d >= monthStart).ToString(culture), "tasks done this month", Glyphs.Completed, "Tasks"));
        Stats.Add(new InsightStat(r.NotesCreated.Count(d => d >= monthStart).ToString(culture), "notes this month", Glyphs.Notes, "Notes"));
        Stats.Add(new InsightStat(r.Reading.Where(x => x.Date.Year == today.Year).Sum(x => x.Pages).ToString("#,0", culture), "pages read this year", Glyphs.Book, "Reading"));
        Stats.Add(new InsightStat((r.Play.Where(x => x.Date.Year == today.Year).Sum(x => x.Minutes) / 60.0).ToString("0", culture), "hours played this year", Glyphs.Game, "Games"));
        Stats.Add(new InsightStat((r.BooksFinished.Count(d => d.Year == today.Year) + r.GamesFinished.Count(d => d.Year == today.Year)).ToString(culture), "books & games finished this year", Glyphs.Flag, "Reading"));
        Stats.Add(new InsightStat(r.Episodes.Count(d => d >= monthStart).ToString(culture), "episodes this month", Glyphs.Monitor, "Watching"));
    }

    private static void Fill(ObservableCollection<ChartPoint> target, IEnumerable<ChartPoint> points)
    {
        target.Clear();
        foreach (var p in points) target.Add(p);
    }

    /// <summary>Clicking a day in the activity grid opens it on Today (with its auto-diary).</summary>
    public void OpenDay(int index)
    {
        if (index >= 0) _nav.NavigateTo("Today", _gridStart.AddDays(index));
    }

    [RelayCommand]
    private void OpenStat(InsightStat? stat)
    {
        if (stat != null) _nav.NavigateTo(stat.Page);
    }

    [RelayCommand]
    private Task Refresh() => LoadAsync();
}
