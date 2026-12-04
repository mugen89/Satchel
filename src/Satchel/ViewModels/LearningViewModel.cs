using System.Collections.ObjectModel;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.EntityFrameworkCore;
using Microsoft.Win32;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels.Dialogs;

namespace Satchel.ViewModels;

/// <summary>A week's study time, as a bar.</summary>
public sealed record WeekBar(string Label, int Minutes, double Fraction, string Tooltip, bool IsThisWeek);

/// <summary>Something a course links to, ready to show (title, what it is, how far along).</summary>
public sealed record CourseLinkRow(CourseLink Link, string Title, string Subtitle, string Glyph);

/// <summary>A video of a course's playlist, with whether you've watched it.</summary>
public sealed record LessonVideo(string YoutubeId, string Title, bool IsWatched, double Progress, int Number);

/// <summary>
/// Learning: courses and what they're learnt with. Progress by lessons (or hours against the estimate), a study timer that
/// survives restarts, hours per week, a streak, certificates (their files in the File vault), and links to flashcard decks,
/// Library documents, YouTube videos and playlists (imported into Videos, so watching them counts).
/// </summary>
public sealed partial class LearningViewModel : PageViewModel, IDisposable
{
    private readonly INavigator _nav;
    private readonly DataStore _store;
    private readonly DialogService _dialogs;
    private readonly ToastService _toasts;
    private readonly SettingsService _settings;
    private readonly WebService _web;
    private readonly VideoFeedService _feed;
    private readonly FileVault _vault;
    private readonly DispatcherTimer _tick;
    private List<Course> _all = [];
    private List<(int CourseId, DateTime Date, int Minutes)> _sessions = [];

    public LearningViewModel(INavigator nav, DataStore store, DialogService dialogs, ToastService toasts, SettingsService settings, WebService web, VideoFeedService feed, FileVault vault)
    {
        _nav = nav;
        _store = store;
        _dialogs = dialogs;
        _toasts = toasts;
        _settings = settings;
        _web = web;
        _feed = feed;
        _vault = vault;
        _tick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _tick.Tick += (_, _) => OnPropertyChanged(nameof(TimerText));
    }

    public override string Title => "Learning";

    public ObservableCollection<Course> Visible { get; } = [];
    public ObservableCollection<StudySession> Sessions { get; } = [];
    public ObservableCollection<CourseLinkRow> Links { get; } = [];
    public ObservableCollection<LessonVideo> Lessons { get; } = [];
    public ObservableCollection<WeekBar> Weeks { get; } = [];
    public static IReadOnlyList<Choice<CourseStatus>> Statuses { get; } =
        [new(CourseStatus.Planned, "Planned"), new(CourseStatus.Active, "Studying"), new(CourseStatus.Paused, "Paused"), new(CourseStatus.Done, "Completed"), new(CourseStatus.Dropped, "Dropped")];

    [ObservableProperty] private string _filter = "all";
    [ObservableProperty] private string _search = "";
    [ObservableProperty] private Course? _selected;
    [ObservableProperty] private string _weekText = "";
    [ObservableProperty] private string _monthText = "";
    [ObservableProperty] private string _totalText = "";
    [ObservableProperty] private string _streakText = "";
    [ObservableProperty] private bool _isImporting;
    /// <summary>The study goal and how it's going (1.4.5).</summary>
    [ObservableProperty][NotifyPropertyChangedFor(nameof(HasGoal), nameof(GoalButtonText))] private StudyProgress _goal = StudyGoal.Of([], "", 0);
    public bool HasGoal => Goal.HasGoal;
    public string GoalButtonText => HasGoal ? "Change" : "Set a goal";

    [RelayCommand]
    private async Task EditGoal()
    {
        if (await _dialogs.ShowAsync(new StudyGoalDialogViewModel(_settings.Current)) is not true) return;
        _settings.ScheduleSave();
        BuildStats();
    }

    public bool IsReading => Selected != null;
    public bool IsEmpty => Visible.Count == 0;
    public bool HasAny => _all.Count > 0;
    public bool HasSessions => Sessions.Count > 0;
    public bool HasLinks => Links.Count > 0;
    public bool HasLessons => Lessons.Count > 0;
    public int ActiveCount => _all.Count(c => c.Status == CourseStatus.Active);
    public int CertificateCount => _all.Count(c => c.HasCertificate);
    public Course? RunningCourse => _all.FirstOrDefault(c => c.Id == _settings.Current.StudyTimerCourse && _settings.Current.StudyTimerStart != null);
    public bool IsTimerRunning => RunningCourse != null;
    public bool IsTimingSelected => Selected != null && RunningCourse?.Id == Selected.Id;
    public string TimerText => _settings.Current.StudyTimerStart is { } start ? YouTube.FormatTime((DateTime.Now - start).TotalSeconds) : "";
    public Choice<CourseStatus>? SelectedStatus
    {
        get => Selected == null ? null : Statuses.FirstOrDefault(s => s.Value == Selected.Status);
        set { if (Selected != null && value != null) _ = SetStatus(value.Value); }
    }
    public string LessonsText => Selected == null ? "" : Selected.LessonsTotal > 0 ? $"{Selected.LessonsDone} of {Selected.LessonsTotal}" : $"{Selected.LessonsDone}";

    partial void OnFilterChanged(string value) => Apply();
    partial void OnSearchChanged(string value) => Apply();

    partial void OnSelectedChanged(Course? value)
    {
        OnPropertyChanged(nameof(IsReading));
        OnPropertyChanged(nameof(SelectedStatus));
        OnPropertyChanged(nameof(IsTimingSelected));
        OnPropertyChanged(nameof(LessonsText));
        if (value != null) _ = LoadDetailAsync(value);
        else { Sessions.Clear(); Links.Clear(); Lessons.Clear(); SelectedSkillText = ""; }
    }

    /// <summary>"Counts towards Guitar" when the course is linked to a skill (1.4.5).</summary>
    [ObservableProperty] private string _selectedSkillText = "";

    private async Task LoadSkillTextAsync(Course c)
    {
        if (c.SkillId is not int id || PrivacyState.IsTabHidden("Skills")) { SelectedSkillText = ""; return; }
        var name = await _store.RunAsync(db => db.Skills.Where(s => s.Id == id).Select(s => s.Name).FirstOrDefault());
        if (ReferenceEquals(Selected, c)) SelectedSkillText = name == null ? "" : $"Counts towards {(string.IsNullOrWhiteSpace(name) ? "a skill" : name)} →";
    }

    public override async Task OnNavigatedToAsync(object? parameter)
    {
        await LoadAsync();
        switch (parameter)
        {
            case int id when _all.FirstOrDefault(c => c.Id == id) is { } c: Selected = c; break;
            case "new": await NewCourse(); break;
        }
        if (IsTimerRunning) _tick.Start();
    }

    public override Task OnNavigatedFromAsync()
    {
        _tick.Stop();
        return base.OnNavigatedFromAsync();
    }

    public override void OnNewShortcut() => _ = NewCourse();

    public override bool OnEscape()
    {
        if (Selected != null) { Selected = null; return true; }
        if (Search.Length > 0) { Search = ""; return true; }
        return false;
    }

    private async Task LoadAsync()
    {
        var (courses, sessions) = await _store.RunAsync(db => (
            db.Courses.ToList(),
            db.StudySessions.Select(s => new { s.CourseId, s.Date, s.Minutes }).ToList()));
        _sessions = sessions.Select(s => (s.CourseId, s.Date, s.Minutes)).ToList();
        foreach (var c in courses) c.StudiedMinutes = _sessions.Where(s => s.CourseId == c.Id).Sum(s => s.Minutes);
        var selectedId = Selected?.Id;
        _all = courses;
        Apply();
        BuildStats();
        if (selectedId != null)
        {
#pragma warning disable MVVMTK0034 // the same course, fresh from the database, without reloading its details twice
            _selected = _all.FirstOrDefault(c => c.Id == selectedId);
#pragma warning restore MVVMTK0034
            OnPropertyChanged(nameof(Selected));
            OnPropertyChanged(nameof(IsReading));
            OnPropertyChanged(nameof(SelectedStatus));
            OnPropertyChanged(nameof(LessonsText));
            if (Selected != null) await LoadDetailAsync(Selected);
        }
        RaiseTimer();
    }

    private void Apply()
    {
        IEnumerable<Course> items = _all;
        items = Filter switch
        {
            "active" => items.Where(c => c.Status == CourseStatus.Active),
            "planned" => items.Where(c => c.Status == CourseStatus.Planned),
            "done" => items.Where(c => c.Status == CourseStatus.Done),
            "paused" => items.Where(c => c.Status is CourseStatus.Paused or CourseStatus.Dropped),
            "certs" => items.Where(c => c.HasCertificate),
            _ => items
        };
        var words = Search.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length > 0)
            items = items.Where(c => words.All(w => c.Title.Contains(w, StringComparison.CurrentCultureIgnoreCase) || c.Provider.Contains(w, StringComparison.CurrentCultureIgnoreCase)
                                                    || c.Skill.Contains(w, StringComparison.CurrentCultureIgnoreCase) || c.Tags.Contains(w, StringComparison.CurrentCultureIgnoreCase)));
        // What you're studying first, then planned, paused, done.
        items = items.OrderBy(c => c.Status switch { CourseStatus.Active => 0, CourseStatus.Planned => 1, CourseStatus.Paused => 2, CourseStatus.Done => 3, _ => 4 })
            .ThenByDescending(c => c.IsFavorite).ThenBy(c => c.SortOrder);
        Visible.Clear();
        foreach (var c in items) Visible.Add(c);
        foreach (var n in new[] { nameof(IsEmpty), nameof(HasAny), nameof(ActiveCount), nameof(CertificateCount) }) OnPropertyChanged(n);
    }

    /// <summary>This week, this month, all time, the streak, and eight weeks of bars.</summary>
    private void BuildStats()
    {
        var today = DateTime.Today;
        var weekStart = Format.StartOfWeek(today);
        var monthStart = new DateTime(today.Year, today.Month, 1);
        int week = _sessions.Where(s => s.Date >= weekStart).Sum(s => s.Minutes);
        int month = _sessions.Where(s => s.Date >= monthStart).Sum(s => s.Minutes);
        int total = _sessions.Sum(s => s.Minutes);
        WeekText = Format.Hours(week);
        MonthText = Format.Hours(month);
        TotalText = Format.Hours(total);
        // The streak counts the days (or weeks) that reached the study goal — any study at all without one.
        Goal = StudyGoal.Of(_sessions.Select(s => (s.Date, s.Minutes)), _settings.Current.StudyGoalKind, _settings.Current.StudyGoalMinutes);
        int streak = Goal.Streak;
        StreakText = Goal.Kind == "week"
            ? (streak == 0 ? "No weeks in a row yet" : streak == 1 ? "1 week in a row" : $"{streak} weeks in a row")
            : (streak == 0 ? "No streak yet" : streak == 1 ? "1 day in a row" : $"{streak} days in a row");
        Weeks.Clear();
        var minutes = Enumerable.Range(0, 8).Select(i => weekStart.AddDays(-7 * (7 - i)))
            .Select(start => (Start: start, Minutes: _sessions.Where(s => s.Date >= start && s.Date < start.AddDays(7)).Sum(s => s.Minutes))).ToList();
        double max = Math.Max(60, minutes.Max(m => m.Minutes));
        foreach (var (start, m) in minutes)
            Weeks.Add(new WeekBar(start.ToString("d MMM", System.Globalization.CultureInfo.CurrentCulture), m, m / max, $"Week of {Format.Date(start)}: {Format.Hours(m)}", start == weekStart));
    }

    private async Task LoadDetailAsync(Course c)
    {
        var sessions = await _store.ListAsync<StudySession>(q => q.Where(s => s.CourseId == c.Id).OrderByDescending(s => s.Date));
        if (!ReferenceEquals(Selected, c)) return;
        await LoadSkillTextAsync(c);
        Sessions.Clear();
        foreach (var s in sessions) Sessions.Add(s);
        OnPropertyChanged(nameof(HasSessions));
        await BuildLinksAsync(c);
    }

    private async Task BuildLinksAsync(Course c)
    {
        var links = c.Links();
        var deckIds = links.Where(l => l.Kind == "deck").Select(l => l.TargetId).ToList();
        var docIds = links.Where(l => l.Kind == "doc").Select(l => l.TargetId).ToList();
        var videoIds = links.Where(l => l.Kind is "video" or "playlist").SelectMany(l => l.Kind == "video" ? [l.Url] : l.VideoIds).ToHashSet();
        var now = DateTime.Now;
        // (a video's id is encrypted with a fresh nonce each time it's written, so the videos are matched after reading)
        var (decks, docs, videos) = await _store.RunAsync(db => (
            db.Decks.Where(x => deckIds.Contains(x.Id)).Select(x => new { x.Id, x.Name }).ToList()
                .Select(x => (x.Id, x.Name, Total: db.Flashcards.Count(f => f.DeckId == x.Id), Due: db.Flashcards.Count(f => f.DeckId == x.Id && f.DueAt != null && f.DueAt <= now))).ToList(),
            db.LibraryDocs.Where(x => docIds.Contains(x.Id)).Select(x => new { x.Id, x.Title }).ToList(),
            db.Videos.Where(v => videoIds.Count > 0).Select(v => new { v.YoutubeId, v.Title, v.State, v.Position, v.Duration }).ToList()
                .Where(v => videoIds.Contains(v.YoutubeId)).ToList()));
        if (!ReferenceEquals(Selected, c)) return;
        Links.Clear();
        Lessons.Clear();
        foreach (var l in links)
        {
            switch (l.Kind)
            {
                case "deck":
                    var deck = decks.FirstOrDefault(x => x.Id == l.TargetId);
                    Links.Add(new CourseLinkRow(l, deck.Name ?? l.Title, deck.Name == null ? "Deck not found (deleted or private)" : $"Flashcards · {deck.Total} cards · {deck.Due} due", Glyphs.Education));
                    break;
                case "doc":
                    var doc = docs.FirstOrDefault(x => x.Id == l.TargetId);
                    Links.Add(new CourseLinkRow(l, doc?.Title ?? l.Title, doc == null ? "Document not found" : "Library document", Glyphs.Document));
                    break;
                case "video":
                    var v = videos.FirstOrDefault(x => x.YoutubeId == l.Url);
                    Links.Add(new CourseLinkRow(l, v?.Title ?? l.Title, v?.State == VideoState.Watched ? "YouTube video · watched" : "YouTube video", Glyphs.Video));
                    break;
                case "playlist":
                    int watched = l.VideoIds.Count(id => videos.FirstOrDefault(x => x.YoutubeId == id)?.State == VideoState.Watched);
                    Links.Add(new CourseLinkRow(l, l.Title, $"YouTube playlist · {watched} of {l.VideoIds.Count} watched", Glyphs.Video));
                    int n = 0;
                    foreach (var id in l.VideoIds)
                    {
                        var x = videos.FirstOrDefault(y => y.YoutubeId == id);
                        Lessons.Add(new LessonVideo(id, x?.Title ?? id, x?.State == VideoState.Watched, x != null && x.Duration > 0 ? Math.Clamp(x.Position / x.Duration, 0, 1) : 0, ++n));
                    }
                    break;
                default:
                    Links.Add(new CourseLinkRow(l, l.Title.Length > 0 ? l.Title : l.Url, Uri.TryCreate(l.Url, UriKind.Absolute, out var u) ? u.Host.Replace("www.", "") : l.Url, Glyphs.Link));
                    break;
            }
        }
        OnPropertyChanged(nameof(HasLinks));
        OnPropertyChanged(nameof(HasLessons));
    }

    // ----- courses -----

    [RelayCommand] private void SetFilter(string? f) { if (f != null) Filter = f; }
    [RelayCommand] private void Open(Course? c) => Selected = c;
    [RelayCommand] private void Close() => Selected = null;
    [RelayCommand] private void ClearSearch() => Search = "";

    [RelayCommand]
    private async Task NewCourse()
    {
        var c = new Course { Status = CourseStatus.Planned };
        if (await _dialogs.ShowAsync(new CourseDialogViewModel(c, isNew: true, await SkillChoicesAsync())) is not true) return;
        c.SortOrder = _all.Count == 0 ? 0 : _all.Max(x => x.SortOrder) + 1;
        if (c.Status == CourseStatus.Active && c.StartedAt == null) c.StartedAt = DateTime.Today;
        await _store.AddAsync(c);
        _all.Add(c);
        Apply();
        Selected = c;
    }

    [RelayCommand]
    private async Task EditCourse()
    {
        if (Selected is not { } c) return;
        if (await _dialogs.ShowAsync(new CourseDialogViewModel(c, isNew: false, await SkillChoicesAsync())) is not true) return;
        await SaveAsync(c);
        Apply();
        OnPropertyChanged(nameof(LessonsText));
        OnPropertyChanged(nameof(SelectedStatus));
        await LoadSkillTextAsync(c);
    }

    /// <summary>The skills a course can count towards (Skills tab), in tree order, sub-skills indented.</summary>
    private async Task<IReadOnlyList<Choice<int>>> SkillChoicesAsync()
    {
        if (PrivacyState.IsTabHidden("Skills")) return [];
        var skills = await _store.RunAsync(db => db.Skills.Where(s => !s.IsArchived).OrderBy(s => s.SortOrder).Select(s => new { s.Id, s.Name, s.ParentId }).ToList());
        var list = new List<Choice<int>>();
        void Add(int? parent, int depth)
        {
            foreach (var s in skills.Where(x => x.ParentId == parent))
            {
                list.Add(new Choice<int>(s.Id, new string(' ', depth * 3) + (string.IsNullOrWhiteSpace(s.Name) ? "New skill" : s.Name)));
                if (depth < 6) Add(s.Id, depth + 1);
            }
        }
        Add(null, 0);
        return list;
    }

    /// <summary>The skill the selected course counts towards (to open it in Skills).</summary>
    [RelayCommand]
    private void OpenSkill()
    {
        if (Selected?.SkillId is int id) _nav.NavigateTo("Skills", id);
    }

    private Task SaveAsync(Course c)
    {
        c.UpdatedAt = DateTime.Now;
        return _store.UpdateAsync(c);
    }

    private async Task SetStatus(CourseStatus status)
    {
        if (Selected is not { } c || c.Status == status) return;
        c.Status = status;
        if (status == CourseStatus.Active && c.StartedAt == null) c.StartedAt = DateTime.Today;
        if (status == CourseStatus.Done)
        {
            c.FinishedAt ??= DateTime.Today;
            if (c.LessonsTotal > 0) c.LessonsDone = c.LessonsTotal;
        }
        await SaveAsync(c);
        Apply();
        OnPropertyChanged(nameof(SelectedStatus));
        OnPropertyChanged(nameof(LessonsText));
        if (status == CourseStatus.Done) _toasts.Success($"Completed “{c.DisplayTitle}” — well done!");
    }

    [RelayCommand]
    private async Task LessonDone()
    {
        if (Selected is not { } c) return;
        if (c.LessonsTotal > 0 && c.LessonsDone >= c.LessonsTotal) return;
        c.LessonsDone++;
        if (c.Status == CourseStatus.Planned) { c.Status = CourseStatus.Active; c.StartedAt ??= DateTime.Today; }
        await SaveAsync(c);
        OnPropertyChanged(nameof(LessonsText));
        if (c.LessonsTotal > 0 && c.LessonsDone == c.LessonsTotal)
            _toasts.Show("That was the last lesson", ToastKind.Success, "Mark completed", () => _ = SetStatus(CourseStatus.Done), 6000);
    }

    [RelayCommand]
    private async Task LessonUndo()
    {
        if (Selected is not { } c || c.LessonsDone <= 0) return;
        c.LessonsDone--;
        await SaveAsync(c);
        OnPropertyChanged(nameof(LessonsText));
    }

    [RelayCommand]
    private async Task DeleteCourse()
    {
        if (Selected is not { } c) return;
        if (!await _dialogs.ConfirmAsync($"Delete “{c.DisplayTitle}”?", "The course and its study log. Linked decks, documents and videos stay where they are.", "Delete", danger: true)) return;
        if (RunningCourse?.Id == c.Id) { _settings.Current.StudyTimerCourse = 0; _settings.Current.StudyTimerStart = null; }
        Selected = null;
        _all.Remove(c);
        await _store.BinAsync(c, db => db.Courses.Where(x => x.Id == c.Id).ExecuteDelete());
        await LoadAsync();
    }

    [RelayCommand]
    private void OpenCourseUrl()
    {
        if (Selected is { Url.Length: > 0 } c) Behaviors.UiCommands.OpenLink(c.Url);
    }

    // ----- studying -----

    /// <summary>Starts the study timer for a course (one at a time; it keeps running if Satchel closes).</summary>
    [RelayCommand]
    private async Task StartTimer(Course? c)
    {
        c ??= Selected;
        if (c == null) return;
        if (IsTimerRunning) await StopTimer();
        _settings.Current.StudyTimerCourse = c.Id;
        _settings.Current.StudyTimerStart = DateTime.Now;
        if (c.Status is CourseStatus.Planned or CourseStatus.Paused)
        {
            c.Status = CourseStatus.Active;
            c.StartedAt ??= DateTime.Today;
            await SaveAsync(c);
            Apply();
            OnPropertyChanged(nameof(SelectedStatus));
        }
        _tick.Start();
        RaiseTimer();
    }

    /// <summary>Stops the timer and logs the time as a study session.</summary>
    [RelayCommand]
    private async Task StopTimer()
    {
        if (_settings.Current.StudyTimerStart is not { } start) return;
        int courseId = _settings.Current.StudyTimerCourse;
        _settings.Current.StudyTimerCourse = 0;
        _settings.Current.StudyTimerStart = null;
        _tick.Stop();
        int minutes = (int)Math.Round((DateTime.Now - start).TotalMinutes);
        RaiseTimer();
        if (minutes < 1) { _toasts.Info("Less than a minute — not logged"); return; }
        if (minutes > 12 * 60)
        {
            // Left running overnight: ask rather than log 14 hours.
            var typed = await _dialogs.PromptAsync("How long did you study?", $"The timer ran {Format.Hours(minutes)} — it was probably left on. Minutes to log:", "60", "minutes", "Log");
            if (!int.TryParse(typed, out minutes) || minutes <= 0) return;
        }
        await _store.AddAsync(new StudySession { CourseId = courseId, Date = start, Minutes = minutes });
        _toasts.Success($"Logged {Format.Hours(minutes)}");
        await LoadAsync();
    }

    [RelayCommand]
    private async Task LogSession()
    {
        if (Selected is not { } c) return;
        var s = new StudySession { CourseId = c.Id, Date = DateTime.Now, Minutes = 30 };
        if (await _dialogs.ShowAsync(new StudySessionDialogViewModel(s, c.DisplayTitle)) is not true) return;
        await _store.AddAsync(s);
        if (c.Status == CourseStatus.Planned) { c.Status = CourseStatus.Active; c.StartedAt ??= s.Date.Date; await SaveAsync(c); }
        await LoadAsync();
    }

    [RelayCommand]
    private async Task DeleteSession(StudySession? s)
    {
        if (s == null) return;
        await _store.DeleteAsync(s);
        await LoadAsync();
    }

    private void RaiseTimer()
    {
        OnPropertyChanged(nameof(RunningCourse));
        OnPropertyChanged(nameof(IsTimerRunning));
        OnPropertyChanged(nameof(IsTimingSelected));
        OnPropertyChanged(nameof(TimerText));
    }

    // ----- links -----

    private async Task AddLinkAsync(CourseLink link)
    {
        if (Selected is not { } c) return;
        var links = c.Links();
        if (links.Any(l => l.Kind == link.Kind && l.TargetId == link.TargetId && l.Url == link.Url)) { _toasts.Info("It's already linked"); return; }
        links.Add(link);
        c.SetLinks(links);
        await SaveAsync(c);
        await BuildLinksAsync(c);
    }

    [RelayCommand]
    private async Task AddDeck()
    {
        var decks = await _store.RunAsync(db => db.Decks.OrderBy(d => d.SortOrder).Select(d => new { d.Id, d.Name, d.Description }).ToList());
        if (decks.Count == 0) { _toasts.Show("No flashcard decks yet", ToastKind.Info, "Flashcards", () => _nav.NavigateTo("Flashcards"), 5000); return; }
        var pick = await _dialogs.ShowAsync(new PickDialogViewModel("Link a flashcard deck", null, decks.Select(d => new PickOption(d.Name, d.Description, Glyphs.Education, d.Id))));
        if (pick is PickOption { Value: int id } p) await AddLinkAsync(new CourseLink { Kind = "deck", TargetId = id, Title = p.Title });
    }

    [RelayCommand]
    private async Task AddDoc()
    {
        var docs = await _store.RunAsync(db => db.LibraryDocs.OrderByDescending(d => d.UpdatedAt).Take(500).Select(d => new { d.Id, d.Title }).ToList());
        if (docs.Count == 0) { _toasts.Show("No Library documents yet", ToastKind.Info, "Library", () => _nav.NavigateTo("Library"), 5000); return; }
        var pick = await _dialogs.ShowAsync(new PickDialogViewModel("Link a Library document", null, docs.Select(d => new PickOption(d.Title, "", Glyphs.Document, d.Id))));
        if (pick is PickOption { Value: int id } p) await AddLinkAsync(new CourseLink { Kind = "doc", TargetId = id, Title = p.Title });
    }

    /// <summary>A YouTube video, or a whole playlist (its videos are saved in Videos, so watching them shows here).</summary>
    [RelayCommand]
    private async Task AddYouTube()
    {
        if (Selected is not { } c) return;
        var url = await _dialogs.PromptAsync("Link YouTube", "Paste a video or a playlist link. A playlist's videos are saved in Videos (in order) and listed here with what you've watched.", "", "https://youtube.com/playlist?list=…", "Link");
        if (string.IsNullOrWhiteSpace(url)) return;
        if (!_web.IsAvailable) { _toasts.Warning("Linking YouTube needs online features"); return; }
        var listId = YouTubePlaylists.ListId(url);
        var singleId = YouTube.VideoId(url);
        bool asPlaylist = listId != null && (singleId == null || url.Contains("/playlist", StringComparison.OrdinalIgnoreCase)
                          || await _dialogs.ConfirmAsync("A video in a playlist", "Link the whole playlist (every video, in order), or just this video?", "The whole playlist", cancelText: "Just this video"));
        if (asPlaylist)
        {
            IsImporting = true;
            try
            {
                var list = await YouTubePlaylists.FetchAsync(_web, listId!);
                if (list == null || list.Videos.Count == 0) { _toasts.Warning("Couldn't read that playlist (is it public?)"); return; }
                await SaveVideosAsync(list.Videos);
                await AddLinkAsync(new CourseLink { Kind = "playlist", Url = url.Trim(), Title = list.Title.Length > 0 ? list.Title : "YouTube playlist", VideoIds = list.Videos.Select(v => v.Id).ToList() });
                if (c.LessonsTotal == 0)
                {
                    c.LessonsTotal = list.Videos.Count;
                    await SaveAsync(c);
                    OnPropertyChanged(nameof(LessonsText));
                }
                _toasts.Success($"{list.Videos.Count} videos linked (and saved in Videos)");
            }
            finally { IsImporting = false; }
            return;
        }
        if (YouTube.VideoId(url) is not { } videoId) { _toasts.Warning("That isn't a YouTube video or playlist link"); return; }
        var video = await _feed.FetchVideoAsync(videoId);
        await SaveVideosAsync([(videoId, video?.Title ?? "")]);
        await AddLinkAsync(new CourseLink { Kind = "video", Url = videoId, Title = video?.Title ?? "YouTube video" });
    }

    /// <summary>Saves videos into Videos (as "saved") when they aren't there yet; thumbnails follow in the background.</summary>
    private async Task SaveVideosAsync(IReadOnlyList<(string Id, string Title)> videos)
    {
        // the videos you have, private ones too (matched after reading: the encrypted ids differ in the database every time)
        var known = await _feed.StoredIdsAsync();
        var fresh = videos.Where(v => !known.Contains(v.Id)).DistinctBy(v => v.Id)
            .Select(v => new Video { YoutubeId = v.Id, Title = v.Title.Length > 0 ? v.Title : "YouTube video", IsSaved = true, State = VideoState.Seen }).ToList();
        if (fresh.Count == 0) return;
        await _store.AddRangeAsync(fresh);
        await _feed.ForgetDeletedAsync(fresh.Select(v => v.YoutubeId).ToList());
        _ = Task.Run(async () =>
        {
            foreach (var v in fresh.Take(150))
            {
                var thumb = await _web.GetImageAsync(YouTube.ThumbnailUrl(v.YoutubeId), 480);
                if (thumb == null) continue;
                var id = v.Id;
                try { await _store.RunAsync(db => db.Videos.Where(x => x.Id == id).ExecuteUpdate(s => s.SetProperty(x => x.Thumbnail, thumb))); }
                catch { /* locked meanwhile */ }
            }
        });
    }

    [RelayCommand]
    private async Task AddWebLink()
    {
        var url = await _dialogs.PromptAsync("Link a web page", "The course page, its forum, notes online…", "", "https://…", "Link");
        if (string.IsNullOrWhiteSpace(url)) return;
        url = url.Trim();
        if (!url.Contains("://")) url = "https://" + url;
        string title = "";
        if (_web.IsAvailable && await _web.GetPreviewAsync(url) is { } preview) title = preview.Title;
        await AddLinkAsync(new CourseLink { Kind = "url", Url = url, Title = title });
    }

    [RelayCommand]
    private void OpenLink(CourseLinkRow? row)
    {
        if (row == null) return;
        var l = row.Link;
        switch (l.Kind)
        {
            case "deck": _nav.NavigateTo("Flashcards", new ItemRef(l.TargetId, 0)); break;
            case "doc": _nav.NavigateTo("Library", l.TargetId); break;
            case "video": _nav.NavigateTo("Videos", new VideoRequest(l.Url, l.Title)); break;
            case "playlist":
                var next = Lessons.FirstOrDefault(v => !v.IsWatched) ?? Lessons.FirstOrDefault();
                if (next != null) _nav.NavigateTo("Videos", new VideoRequest(next.YoutubeId, next.Title));
                break;
            default: Behaviors.UiCommands.OpenLink(l.Url); break;
        }
    }

    [RelayCommand]
    private void PlayLesson(LessonVideo? v)
    {
        if (v != null) _nav.NavigateTo("Videos", new VideoRequest(v.YoutubeId, v.Title));
    }

    [RelayCommand]
    private async Task RemoveLink(CourseLinkRow? row)
    {
        if (row == null || Selected is not { } c) return;
        var links = c.Links();
        links.RemoveAll(l => l.Kind == row.Link.Kind && l.TargetId == row.Link.TargetId && l.Url == row.Link.Url);
        c.SetLinks(links);
        await SaveAsync(c);
        await BuildLinksAsync(c);
    }

    // ----- the certificate -----

    /// <summary>The certificate's file goes into the File vault (folder "Certificates"), encrypted.</summary>
    [RelayCommand]
    private async Task AddCertificateFile()
    {
        if (Selected is not { } c) return;
        var dialog = new OpenFileDialog { Title = "The certificate (PDF or picture)", Filter = "Certificates|*.pdf;*.png;*.jpg;*.jpeg;*.webp|All files|*.*" };
        if (dialog.ShowDialog() != true) return;
        var import = await _vault.AddFilesAsync([dialog.FileName], "Certificates");
        var file = import.Added.FirstOrDefault() ?? import.Duplicates.FirstOrDefault();
        if (file == null) { _toasts.Warning(import.Problems.FirstOrDefault() ?? "The file couldn't be added"); return; }
        c.CertificateFileId = file.Id;
        c.CertificateDate ??= DateTime.Today;
        await SaveAsync(c);
        Apply();
        _toasts.Success("The certificate is in the File vault");
    }

    [RelayCommand]
    private void OpenCertificate()
    {
        if (Selected is { } c)
        {
            if (c.CertificateFileId is int id) _nav.NavigateTo("Files", id);
            else if (c.CertificateUrl.Length > 0) Behaviors.UiCommands.OpenLink(c.CertificateUrl);
        }
    }

    public void Dispose() => _tick.Stop();
}
