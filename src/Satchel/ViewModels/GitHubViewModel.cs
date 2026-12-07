using System.Globalization;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Behaviors;
using Satchel.Controls;
using Satchel.Core;
using Satchel.Services;
using static Satchel.ViewModels.SpinTables;

namespace Satchel.ViewModels;

/// <summary>A repository in the list.</summary>
public sealed class GitHubRepoRow
{
    public required GitHubRepo Repo { get; init; }
    public bool IsPinned { get; init; }
    public bool IsSelected { get; init; }
    public string Name => Repo.Name;
    public string Owner => Repo.Owner;
    public bool ShowOwner { get; init; }
    public string Description => Repo.Description;
    public bool HasDescription => Repo.Description.Length > 0;
    public string Language => Repo.Language;
    public bool HasLanguage => Repo.Language.Length > 0;
    public string LanguageColor => GitHubViewModel.LanguageColor(Repo.Language);
    public string StarsText => Repo.Stars.ToString("#,0", CultureInfo.CurrentCulture);
    public string ForksText => Repo.Forks.ToString("#,0", CultureInfo.CurrentCulture);
    public string IssuesText => Repo.OpenIssues.ToString("#,0", CultureInfo.CurrentCulture);
    public bool HasIssues => Repo.OpenIssues > 0;
    public string PushedText => Repo.PushedAt is { } p ? "pushed " + Format.Relative(p) : "";
    public bool IsPrivate => Repo.Private;
    public bool IsFork => Repo.Fork;
    public bool IsArchived => Repo.Archived;
    /// <summary>The latest release ("v1.4.8 · 120 downloads"), when the details are in.</summary>
    public string ReleaseText { get; init; } = "";
    public bool HasRelease => ReleaseText.Length > 0;
    /// <summary>The last Actions run: 1 passed, −1 failed, 2 running, 0 none known.</summary>
    public int RunState { get; init; }
    public bool RunPassed => RunState == 1;
    public bool RunFailed => RunState == -1;
    public bool RunRunning => RunState == 2;
}

/// <summary>A line of the activity feed.</summary>
public sealed record GitHubEventRow(string Glyph, string Color, string Repo, string Text, string When, string Url);

/// <summary>An account above the list (2.0.0): one account, or all of them together (<see cref="IsAll"/>).</summary>
public sealed record GitHubAccountChip(string Login, string Text, byte[]? Avatar, bool IsOn, bool IsAll, string Tip);

/// <summary>A language's share of a repository's code.</summary>
public sealed record GitHubLanguageShare(string Name, double Share, string Color, string Text);

/// <summary>A repository opened: everything about it.</summary>
public sealed partial class GitHubRepoDetail : ObservableObject
{
    private readonly GitHubViewModel _owner;
    private readonly DispatcherTimer _noteTimer;

    public GitHubRepoDetail(GitHubViewModel owner, GitHubRepo repo, GitHubRepoDetails? details, string note)
    {
        _owner = owner;
        Repo = repo;
        _note = note;
        _noteTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(800) };
        _noteTimer.Tick += async (_, _) => { _noteTimer.Stop(); await _owner.SaveNoteAsync(Repo.FullName, Note); };
        Fill(details);
    }

    public GitHubRepo Repo { get; }
    public string FullName => Repo.FullName;
    public string Description => Repo.Description.Length > 0 ? Repo.Description : "No description";
    public string Url => Repo.HtmlUrl;
    public bool IsPinned => _owner.IsPinned(Repo.FullName);

    [ObservableProperty] private string _note;
    [ObservableProperty] private bool _isLoading;
    [ObservableProperty] private bool _hasDetails;
    [ObservableProperty] private string _fetchedText = "";
    [ObservableProperty] private IReadOnlyList<MoneyStat> _tiles = [];
    [ObservableProperty] private IReadOnlyList<GitHubLanguageShare> _languages = [];
    [ObservableProperty] private StatTable _releases = new();
    [ObservableProperty] private StatTable _commits = new();
    [ObservableProperty] private StatTable _issues = new();
    [ObservableProperty] private StatTable _runs = new();
    [ObservableProperty] private string _releaseText = "";

    // ----- 2.0.0: who visits it — kept day by day past GitHub's 14 days -----
    [ObservableProperty] private bool _hasVisitors;
    /// <summary>"Kept since 3 Oct 2026 — 65 days (GitHub keeps 14)."</summary>
    [ObservableProperty] private string _visitorsKept = "";
    [ObservableProperty] private string _visitorsProblem = "";
    [ObservableProperty] private IReadOnlyList<MoneyStat> _visitorTiles = [];
    /// <summary>Views (or clones) a day — a week, when more than 13 weeks are kept.</summary>
    [ObservableProperty] private IReadOnlyList<ChartPoint> _visitorPoints = [];
    [ObservableProperty] private string _visitorChartText = "";
    /// <summary>The chart shows clones (else views).</summary>
    [ObservableProperty] private bool _showClones;
    [ObservableProperty] private StatTable _referrers = new();
    [ObservableProperty] private StatTable _pages = new();
    public bool ShowViews => !ShowClones;
    public bool HasVisitorDays => VisitorPoints.Count > 0;
    public bool HasReferrers => Referrers.Rows.Count > 0;
    public bool HasPages => Pages.Rows.Count > 0;
    public bool HasVisitorsProblem => VisitorsProblem.Length > 0;
    private GitHubTrafficHistory? _visits;
    partial void OnShowClonesChanged(bool value) => OnPropertyChanged(nameof(ShowViews));
    partial void OnVisitorPointsChanged(IReadOnlyList<ChartPoint> value) => OnPropertyChanged(nameof(HasVisitorDays));
    partial void OnReferrersChanged(StatTable value) => OnPropertyChanged(nameof(HasReferrers));
    partial void OnPagesChanged(StatTable value) => OnPropertyChanged(nameof(HasPages));
    partial void OnVisitorsProblemChanged(string value) => OnPropertyChanged(nameof(HasVisitorsProblem));

    /// <summary>The chart: "views" or "clones".</summary>
    [RelayCommand]
    private void ShowTraffic(string? kind)
    {
        ShowClones = kind == "clones";
        FillVisitorChart();
    }

    public bool HasLanguages => Languages.Count > 0;
    public bool HasRuns => Runs.Rows.Count > 0;
    public bool HasReleases => Releases.Rows.Count > 0;
    partial void OnLanguagesChanged(IReadOnlyList<GitHubLanguageShare> value) => OnPropertyChanged(nameof(HasLanguages));
    partial void OnRunsChanged(StatTable value) => OnPropertyChanged(nameof(HasRuns));
    partial void OnReleasesChanged(StatTable value) => OnPropertyChanged(nameof(HasReleases));

    partial void OnNoteChanged(string value)
    {
        _noteTimer.Stop();
        _noteTimer.Start();
    }

    public void Fill(GitHubRepoDetails? d)
    {
        var r = Repo;
        HasDetails = d != null;
        FetchedText = d != null ? "Details from " + Format.Relative(d.FetchedAt) : "Details not fetched yet";
        int pulls = d?.Issues.Count(i => i.IsPull) ?? 0, issues = d != null ? d.Issues.Count(i => !i.IsPull) : r.OpenIssues;
        var tiles = new List<MoneyStat>
        {
            new("Stars", r.Stars.ToString("#,0", CultureInfo.CurrentCulture), (r.Watchers > 0 ? $"{r.Watchers:#,0} watching · " : "") + $"{r.Forks:#,0} forks"),
            new("Open issues", issues.ToString("#,0", CultureInfo.CurrentCulture), d != null ? $"{pulls:#,0} open pull request{(pulls == 1 ? "" : "s")}" : "with pull requests (details for more)"),
            new("Last push", r.PushedAt is { } p ? Format.Relative(p) : "—", (r.DefaultBranch.Length > 0 ? $"branch {r.DefaultBranch}" : "") + (r.PushedAt is { } p2 ? " · " + Day(p2) : "")),
            new("Size", r.SizeKb >= 1024 ? $"{r.SizeKb / 1024.0:0.#} MB" : $"{r.SizeKb:#,0} KB", (r.License.Length > 0 && r.License != "NOASSERTION" ? r.License + " · " : "") + (r.CreatedAt is { } c ? "since " + Day(c) : "")),
        };
        if (d != null)
        {
            var latest = d.Releases.Where(x => !x.Draft).OrderByDescending(x => x.PublishedAt).FirstOrDefault();
            tiles.Add(new MoneyStat("Release downloads", d.ReleaseDownloads.ToString("#,0", CultureInfo.CurrentCulture),
                latest != null ? $"latest {latest.Tag}: {latest.Downloads:#,0} · {Plural(d.Releases.Count, "release", "releases")}" : "no releases yet"));
            var run = d.Runs.FirstOrDefault();
            if (run != null)
                tiles.Add(new MoneyStat("Actions", run.Running ? "running" : run.Failed ? "failed" : run.Conclusion is "success" ? "passing" : run.Conclusion,
                    $"{run.Name} on {run.Branch} · {(run.At is { } at ? Format.Relative(at) : "")}", run.Failed ? -1 : run.Conclusion == "success" ? 1 : 0));
            if (d.Traffic is { } t)
                tiles.Add(new MoneyStat("Visitors (14 days)", t.Visitors.ToString("#,0", CultureInfo.CurrentCulture), $"{t.Views:#,0} views · {t.Clones:#,0} clones by {t.Cloners:#,0}"));
            ReleaseText = latest != null ? $"Latest: {latest.Tag}{(latest.Name.Length > 0 && latest.Name != latest.Tag ? " — " + latest.Name : "")} · {(latest.PublishedAt is { } pa ? Day(pa) : "")}" : "";
            long total = d.Languages.Values.Sum();
            Languages = total <= 0 ? [] : d.Languages.OrderByDescending(kv => kv.Value).Take(8)
                .Select(kv => new GitHubLanguageShare(kv.Key, (double)kv.Value / total, GitHubViewModel.LanguageColor(kv.Key), $"{kv.Key} {(double)kv.Value / total:P0}")).ToList();
            Releases = new StatTable
            {
                Title = "Releases",
                Note = "Downloads count every file of the release. Click one to open it on GitHub.",
                Limit = 12,
                Columns = [new StatColumn("Release"), new StatColumn("Published"), new StatColumn("Downloads"), new StatColumn("Files", Left: true)],
                Rows = d.Releases.Where(x => !x.Draft).OrderByDescending(x => x.PublishedAt).Select(x => new StatRow(
                [
                    new StatCell(x.Tag + (x.Prerelease ? " (pre-release)" : "")), new StatCell(x.PublishedAt is { } at ? Day(at) : "—", Sort: x.PublishedAt?.Ticks ?? 0),
                    new StatCell(x.Downloads.ToString("#,0", CultureInfo.CurrentCulture), Bar: d.Releases.Max(y => y.Downloads) is > 0 and var most ? (double)x.Downloads / most : null, Sort: x.Downloads, BarTone: 2),
                    new StatCell(string.Join(" · ", x.Assets.Select(a => $"{a.Name} {a.Downloads:#,0}")), 2)
                ], x.HtmlUrl, x.Name)).ToList()
            };
            Commits = new StatTable
            {
                Title = "Latest commits",
                Empty = "No commits",
                Limit = 20,
                Columns = [new StatColumn("When"), new StatColumn("Commit", Left: true), new StatColumn("By", Left: true), new StatColumn("")],
                Rows = d.Commits.Select(c => new StatRow(
                [
                    new StatCell(c.At is { } at ? Format.Relative(at) : "—", Sort: c.At?.Ticks ?? 0), new StatCell(c.Title), new StatCell(c.Author, 2), new StatCell(c.Short, 2)
                ], c.HtmlUrl, c.Message)).ToList()
            };
            Issues = new StatTable
            {
                Title = "Open issues and pull requests",
                Empty = "Nothing open",
                Limit = 25,
                Columns = [new StatColumn("#"), new StatColumn("", Left: true), new StatColumn("Title", Left: true), new StatColumn("By", Left: true), new StatColumn("Opened"), new StatColumn("Comments")],
                Rows = d.Issues.Select(i => new StatRow(
                [
                    new StatCell("#" + i.Number, Sort: i.Number), new StatCell(i.IsPull ? "pull request" : "issue", i.IsPull ? 2 : 0), new StatCell(i.Title + (i.Labels.Count > 0 ? "  · " + string.Join(", ", i.Labels) : "")),
                    new StatCell(i.Author, 2), new StatCell(i.CreatedAt is { } at ? Format.Relative(at) : "—", Sort: i.CreatedAt?.Ticks ?? 0), new StatCell(i.Comments.ToString(CultureInfo.CurrentCulture), Sort: i.Comments)
                ], i.HtmlUrl, i.Title)).ToList()
            };
            Runs = new StatTable
            {
                Title = "Actions",
                Empty = "No workflow runs",
                Limit = 15,
                Columns = [new StatColumn("Run"), new StatColumn("Workflow", Left: true), new StatColumn("Branch", Left: true), new StatColumn("Result"), new StatColumn("When")],
                Rows = d.Runs.Select(x => new StatRow(
                [
                    new StatCell("#" + x.Number, Sort: x.Number), new StatCell(x.Name), new StatCell(x.Branch, 2),
                    new StatCell(x.Running ? "running" : x.Conclusion.Length > 0 ? x.Conclusion.Replace('_', ' ') : x.Status, x.Failed ? -1 : x.Conclusion == "success" ? 1 : 0),
                    new StatCell(x.At is { } at ? Format.Relative(at) : "—", Sort: x.At?.Ticks ?? 0)
                ], x.HtmlUrl, $"{x.Event} · {x.Status}")).ToList()
            };
        }
        else
        {
            ReleaseText = "";
            Languages = [];
            Releases = new StatTable();
            Commits = new StatTable();
            Issues = new StatTable();
            Runs = new StatTable();
        }
        Tiles = tiles;
        OnPropertyChanged(nameof(IsPinned));
        FillVisitors();
    }

    /// <summary>2.0.0: who visits it — what's kept of its traffic (read with its details and once a day by the checks).</summary>
    private void FillVisitors()
    {
        var h = _visits = _owner.TrafficOf(Repo.FullName);
        var now = DateTime.Now;
        HasVisitors = h != null && (h.Days.Count > 0 || h.Referrers.Count > 0 || h.Problem.Length > 0);
        if (h == null || !HasVisitors)
        {
            VisitorsKept = VisitorsProblem = VisitorChartText = "";
            VisitorTiles = [];
            VisitorPoints = [];
            Referrers = new StatTable();
            Pages = new StatTable();
            return;
        }
        VisitorsKept = GitHubTrafficKeeping.KeptText(h, now) + (h.ReadAt is { } at ? " Read " + Format.Relative(at) + "." : "");
        VisitorsProblem = h.Problem;
        var tiles = new List<MoneyStat>();
        if (h.Last14 is { } t)
        {
            tiles.Add(new MoneyStat("Views, 14 days", t.Views.ToString("#,0", CultureInfo.CurrentCulture), t.Visitors == 1 ? "by 1 person" : $"by {t.Visitors:#,0} people"));
            tiles.Add(new MoneyStat("Clones, 14 days", t.Clones.ToString("#,0", CultureInfo.CurrentCulture), t.Cloners == 1 ? "by 1 person" : $"by {t.Cloners:#,0} people"));
        }
        if (h.Days.Count > 0)
        {
            tiles.Add(new MoneyStat("Views kept", h.Days.Sum(x => x.Views).ToString("#,0", CultureInfo.CurrentCulture),
                $"{h.Days.Sum(x => x.Clones):#,0} clones · since {Day(h.Days[0].Date)}"));
            if (GitHubTrafficKeeping.Busiest(h) is { } b)
                tiles.Add(new MoneyStat("Busiest day", b.Views.ToString("#,0", CultureInfo.CurrentCulture), $"{Day(b.Date)} · {(b.Visitors == 1 ? "1 person" : $"{b.Visitors:#,0} people")}"));
        }
        VisitorTiles = tiles;
        FillVisitorChart();
        // where they came from, and what they looked at: the last 14 days — and, faint, the ones from before
        string Seen(GitHubTrafficSource s) => s.IsNow ? "now" : Day(s.LastSeen);
        string Tip(GitHubTrafficSource s, string what) => s.IsNow
            ? $"{s.Count:#,0} {what} by {s.Uniques:#,0} {(s.Uniques == 1 ? "person" : "people")} in the last 14 days · first seen {Day(s.FirstSeen)}"
            : $"Up to {s.Best:#,0} {what} in two weeks · last seen {Day(s.LastSeen)}";
        IEnumerable<GitHubTrafficSource> Order(List<GitHubTrafficSource> list) =>
            list.OrderByDescending(s => s.IsNow).ThenByDescending(s => s.IsNow ? s.Count : s.Best).ThenByDescending(s => s.LastSeen);
        int topSite = h.Referrers.Where(s => s.IsNow).Select(s => s.Count).DefaultIfEmpty(0).Max();
        Referrers = new StatTable
        {
            Title = "Where they came from",
            Note = "Sites that sent visitors over the last 14 days, as GitHub counts them — the faint ones came before (their best two weeks).",
            Limit = 10,
            Empty = "No sites yet",
            Columns = [new StatColumn("Site", Left: true), new StatColumn("Views"), new StatColumn("People"), new StatColumn("Seen")],
            Rows = Order(h.Referrers).Select(s => new StatRow(
            [
                new StatCell(s.Name),
                new StatCell(s.IsNow ? s.Count.ToString("#,0", CultureInfo.CurrentCulture) : "—", Bar: s.IsNow && topSite > 0 ? (double)s.Count / topSite : null, Sort: s.IsNow ? s.Count : -1),
                new StatCell(s.IsNow ? s.Uniques.ToString("#,0", CultureInfo.CurrentCulture) : "—", 2, Sort: s.Uniques),
                new StatCell(Seen(s), 2, Sort: s.LastSeen.Ticks)
            ], GitHubTrafficKeeping.SiteUrl(s.Name) is { Length: > 0 } url ? url : null, Tip(s, "views"), Faint: !s.IsNow)).ToList()
        };
        int topPage = h.Paths.Where(s => s.IsNow).Select(s => s.Count).DefaultIfEmpty(0).Max();
        Pages = new StatTable
        {
            Title = "What they looked at",
            Note = "Its most visited pages over the last 14 days. Click one to open it.",
            Limit = 10,
            Empty = "No pages yet",
            Columns = [new StatColumn("Page", Left: true), new StatColumn("Views"), new StatColumn("People"), new StatColumn("Seen")],
            Rows = Order(h.Paths).Select(s => new StatRow(
            [
                new StatCell(PageText(s)),
                new StatCell(s.IsNow ? s.Count.ToString("#,0", CultureInfo.CurrentCulture) : "—", Bar: s.IsNow && topPage > 0 ? (double)s.Count / topPage : null, Sort: s.IsNow ? s.Count : -1),
                new StatCell(s.IsNow ? s.Uniques.ToString("#,0", CultureInfo.CurrentCulture) : "—", 2, Sort: s.Uniques),
                new StatCell(Seen(s), 2, Sort: s.LastSeen.Ticks)
            ], "https://github.com" + (s.Name.StartsWith('/') ? s.Name : "/" + s.Name), s.Name + " · " + Tip(s, "views"), Faint: !s.IsNow)).ToList()
        };
    }

    /// <summary>A page as it reads: what's after the repository in its address ("README.md", "Issues") — its home page is "Its page".</summary>
    private string PageText(GitHubTrafficSource s)
    {
        var path = s.Name.Trim('/');
        var prefix = Repo.FullName + "/";
        if (string.Equals(path, Repo.FullName, StringComparison.OrdinalIgnoreCase)) return "Its page";
        var rest = path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? path[prefix.Length..] : path;
        // "blob/main/docs/setup.md" → "docs/setup.md"; "tree/main/src" → "src/"
        var parts = rest.Split('/');
        if (parts.Length >= 3 && parts[0] is "blob" or "tree") rest = string.Join('/', parts.Skip(2)) + (parts[0] == "tree" ? "/" : "");
        if (rest.Length == 0) return "Its page";
        // a section ("issues", "pulls") reads as a word; a file or a folder as it's written
        bool word = !rest.Contains('.') && !rest.Contains('/');
        return word ? char.ToUpper(rest[0], CultureInfo.CurrentCulture) + rest[1..] : rest;
    }

    /// <summary>The chart of views (or clones): a day each — a week each when more than 13 weeks are kept.</summary>
    private void FillVisitorChart()
    {
        var h = _visits;
        if (h == null || h.Days.Count == 0)
        {
            VisitorPoints = [];
            VisitorChartText = "";
            return;
        }
        var now = DateTime.Now;
        var series = GitHubTrafficKeeping.Series(h, ShowClones, now);
        bool weeks = series.Count > 0 && series[0].Week;
        var what = ShowClones ? "clones" : "views";
        VisitorPoints = series.Select(x => new ChartPoint(x.Start.ToString("d MMM", CultureInfo.CurrentCulture), x.Count,
            (weeks ? "Week of " : "") + x.Start.ToString(weeks ? "d MMM yyyy" : "ddd d MMM yyyy", CultureInfo.CurrentCulture))).ToList();
        int total = series.Sum(x => x.Count);
        VisitorChartText = (ShowClones ? "Clones" : "Views") + (weeks ? " a week" : " a day") + $" since {Day(series[0].Start)} — {total:#,0} {what} in all";
    }

    [RelayCommand] private void OpenOnGitHub() => UiCommands.OpenUrl.Execute(Repo.HtmlUrl);
    [RelayCommand] private void OpenPath(string? path) => UiCommands.OpenUrl.Execute(Repo.HtmlUrl + (path ?? ""));
    [RelayCommand] private Task Refresh() => _owner.LoadDetailsAsync(this, force: true);
    [RelayCommand] private Task TogglePin() => _owner.TogglePinAsync(Repo.FullName);

    public void Stop() => _noteTimer.Stop();
}

/// <summary>
/// GitHub (1.4.9): your profile and your repositories at a glance — stars, forks, issues and pull requests, releases with
/// their downloads, Actions runs, languages, the latest commits, what happened lately, the contribution calendar — and a
/// word when something new happens. Connect with a username; a read-only token adds private repositories and more.
/// </summary>
public sealed partial class GitHubViewModel : PageViewModel, IDisposable
{
    private readonly GitHubService _github;
    private readonly ToastService _toasts;
    private readonly WebService _web;
    private readonly DialogService _dialogs;
    private readonly SettingsService _settings;
    private bool _disposed;

    public GitHubViewModel(INavigator nav, GitHubService github, ToastService toasts, WebService web, DialogService dialogs, SettingsService settings)
    {
        _github = github;
        _toasts = toasts;
        _web = web;
        _dialogs = dialogs;
        _settings = settings;
        Following = new GitHubFollowingSection(github, toasts, web, dialogs);
        _section = settings.Current.GitHubSection == "following" ? "following" : "mine";
        _github.Changed += OnChanged;
        _github.FollowingChanged += OnFollowingChanged;
    }

    public override string Title => "GitHub";

    /// <summary>1.5.3: other people's projects you follow.</summary>
    public GitHubFollowingSection Following { get; }

    /// <summary>"mine" (your profile and repositories) or "following" (other people's projects).</summary>
    [ObservableProperty] private string _section;

    public bool IsFollowingView => Section == "following";
    public bool IsMineView => !IsFollowingView;
    public bool ShowConnect => IsMineView && !IsConnected;
    public bool ShowMine => IsMineView && IsConnected;

    partial void OnSectionChanged(string value)
    {
        _settings.Current.GitHubSection = value;
        OnPropertyChanged(nameof(IsFollowingView));
        OnPropertyChanged(nameof(IsMineView));
        OnPropertyChanged(nameof(ShowConnect));
        OnPropertyChanged(nameof(ShowMine));
        if (value == "following") CheckFollowingIfStale();
    }

    partial void OnIsConnectedChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowConnect));
        OnPropertyChanged(nameof(ShowMine));
    }

    [RelayCommand] private void SetSection(string? section) => Section = section == "following" ? "following" : "mine";

    /// <summary>The projects you follow are read when you look and the last check was a while ago.</summary>
    private void CheckFollowingIfStale()
    {
        var f = _github.Following;
        if (f.Items.Count > 0 && !_github.IsCheckingFollowing && _web.IsAvailable && (f.CheckedAt is not { } at || DateTime.Now - at > TimeSpan.FromMinutes(15)))
            _ = _github.CheckFollowingAsync(quiet: true);
    }

    private void OnFollowingChanged()
    {
        if (_disposed) return;
        var d = System.Windows.Application.Current?.Dispatcher;
        if (d != null && !d.CheckAccess()) { d.BeginInvoke(Following.Fill); return; }
        Following.Fill();
    }

    [ObservableProperty] private bool _isConnected;
    [ObservableProperty] private string _loginInput = "";
    [ObservableProperty] private string _tokenInput = "";
    [ObservableProperty] private string _connectError = "";
    [ObservableProperty] private bool _isWorking;
    [ObservableProperty] private string _name = "";
    [ObservableProperty] private string _loginText = "";
    [ObservableProperty] private string _bio = "";
    [ObservableProperty] private string _profileLine = "";
    [ObservableProperty] private byte[]? _avatar;
    [ObservableProperty] private IReadOnlyList<MoneyStat> _tiles = [];
    [ObservableProperty] private IReadOnlyList<HeatCell> _calendar = [];
    [ObservableProperty] private IReadOnlyList<string> _calendarRows = [];
    [ObservableProperty] private IReadOnlyList<string> _calendarColumns = [];
    [ObservableProperty] private string _calendarTitle = "";
    [ObservableProperty] private string _calendarNote = "";
    [ObservableProperty] private IReadOnlyList<GitHubRepoRow> _repos = [];
    [ObservableProperty] private IReadOnlyList<GitHubEventRow> _events = [];
    [ObservableProperty] private GitHubRepoDetail? _selected;
    [ObservableProperty] private string _search = "";
    [ObservableProperty] private string _sort = "pushed";
    [ObservableProperty] private string _filter = "all";
    [ObservableProperty] private string _statusText = "";
    [ObservableProperty] private string _repoCountText = "";
    [ObservableProperty] private bool _notify = true;
    [ObservableProperty] private string _tokenText = "";

    // ----- 2.0.0: several accounts -----

    /// <summary>"All accounts" and each account, above the list (with two or more accounts).</summary>
    [ObservableProperty] private IReadOnlyList<GitHubAccountChip> _accountChips = [];
    /// <summary>The pictures of the accounts shown together.</summary>
    [ObservableProperty] private IReadOnlyList<byte[]?> _accountAvatars = [];
    /// <summary>Every account's repositories together.</summary>
    [ObservableProperty] private bool _isAllView;
    [ObservableProperty] private string _connectTitle = "Connect GitHub";
    [ObservableProperty] private string _connectText = FirstConnectText;
    [ObservableProperty] private string _connectButton = "Connect";
    /// <summary>No account yet (the card says Following works without one).</summary>
    [ObservableProperty] private bool _isFirstConnect = true;

    private const string FirstConnectText = "Watch your repositories from here: stars, forks, issues and pull requests, releases and their downloads, Actions runs, the latest commits and what happened lately — with a note when something new comes in.";

    /// <summary>The account whose token or profile the connect card changes (null: a new account).</summary>
    private GitHubAccount? _editing;
    /// <summary>The connect card is open over the connected page (adding an account, or changing one).</summary>
    private bool _cardOpen;
    /// <summary>The repositories shown, each with the account it's read with.</summary>
    private List<(GitHubRepo Repo, GitHubAccount Account)> _items = [];
    private bool _filling;

    public bool ShowAccountChips => AccountChips.Count > 0;
    /// <summary>"Disconnect", or with several accounts "Disconnect @login".</summary>
    public string DisconnectText => _github.Accounts.Count > 1 ? $"Disconnect @{_github.Account.Login}" : "Disconnect";
    public bool IsOneView => !IsAllView;
    partial void OnAccountChipsChanged(IReadOnlyList<GitHubAccountChip> value) => OnPropertyChanged(nameof(ShowAccountChips));
    partial void OnIsAllViewChanged(bool value)
    {
        OnPropertyChanged(nameof(IsOneView));
        OnPropertyChanged(nameof(LatelyNote));
    }

    public string LatelyNote => (IsAllView ? "What happened on your profiles" : "What happened on your profile") + " — click one to open it. Click a repository for everything about it.";

    /// <summary>The accounts the page shows: all of them together, or the one picked.</summary>
    private List<GitHubAccount> ShownAccounts() => _github.ShowAll ? _github.Accounts.ToList() : _github.Account.IsConnected ? [_github.Account] : [];

    public bool HasSelected => Selected != null;
    public bool HasEvents => Events.Count > 0;
    public bool HasCalendar => Calendar.Count > 0;
    public bool HasToken => ShownAccounts().Any(x => x.HasToken);
    public bool IsChecking => _github.IsBusy;

    public IReadOnlyList<Choice<string>> Sorts { get; } = [new("pushed", "Latest push"), new("stars", "Stars"), new("issues", "Open issues"), new("name", "Name")];
    public IReadOnlyList<Choice<string>> Filters { get; } = [new("all", "All"), new("pinned", "Pinned"), new("own", "Not forks"), new("forks", "Forks"), new("private", "Private"), new("archived", "Archived")];
    public IReadOnlyList<Choice<int>> Intervals { get; } = [new(15, "Every 15 minutes"), new(30, "Every 30 minutes"), new(60, "Every hour"), new(180, "Every 3 hours"), new(0, "Only when I refresh")];

    /// <summary>Minutes between checks of the account shown (all of them, while all are shown).</summary>
    public int Every
    {
        get => _github.Account.EveryMinutes;
        set
        {
            var accounts = ShownAccounts().Where(a => a.EveryMinutes != value).ToList();
            if (accounts.Count == 0) return;
            foreach (var a in accounts) a.EveryMinutes = value;
            OnPropertyChanged();
            _ = _github.SaveAccountsAsync();
            _github.ApplyTimer();
        }
    }

    partial void OnSelectedChanged(GitHubRepoDetail? oldValue, GitHubRepoDetail? newValue)
    {
        oldValue?.Stop();
        OnPropertyChanged(nameof(HasSelected));
        FillRepos();
    }

    partial void OnEventsChanged(IReadOnlyList<GitHubEventRow> value) => OnPropertyChanged(nameof(HasEvents));
    partial void OnCalendarChanged(IReadOnlyList<HeatCell> value) => OnPropertyChanged(nameof(HasCalendar));
    partial void OnSearchChanged(string value) => FillRepos();
    partial void OnSortChanged(string value) => FillRepos();
    partial void OnFilterChanged(string value) => FillRepos();

    partial void OnNotifyChanged(bool value)
    {
        if (_filling) return;
        var accounts = ShownAccounts().Where(a => a.Notify != value).ToList();
        if (accounts.Count == 0) return;
        foreach (var a in accounts) a.Notify = value;
        _ = _github.SaveAccountsAsync();
    }

    [RelayCommand] private void SetEvery(string? minutes) => Every = int.TryParse(minutes, out var m) ? m : 30;
    [RelayCommand] private void SetSort(string? s) => Sort = s ?? "pushed";
    [RelayCommand] private void SetFilter(string? f) => Filter = f ?? "all";
    [RelayCommand] private void ClearSearch() => Search = "";
    [RelayCommand] private void CloseRepo() => Selected = null;
    [RelayCommand] private void OpenProfile() { if (_github.Snapshot.Profile is { HtmlUrl.Length: > 0 } p) UiCommands.OpenUrl.Execute(p.HtmlUrl); }
    [RelayCommand] private void OpenUrl(string? url) { if (!string.IsNullOrWhiteSpace(url)) UiCommands.OpenUrl.Execute(url); }
    [RelayCommand] private void OpenTokenPage() => UiCommands.OpenUrl.Execute("https://github.com/settings/personal-access-tokens/new");

    /// <summary>Rows of the repository tables open their link on GitHub.</summary>
    [RelayCommand]
    private void Open(object? tag)
    {
        if (tag is string url && url.StartsWith("http", StringComparison.OrdinalIgnoreCase)) UiCommands.OpenUrl.Execute(url);
    }

    public override async Task OnNavigatedToAsync(object? parameter)
    {
        await _github.LoadAsync();
        // coming back closes a connect card left open for another account (as before 2.0.0)
        _cardOpen = false;
        _editing = null;
        Fill();
        Following.Fill();
        // 1.5.3: "following" or "following:owner/name" (a toast's Open), or a project you follow by its name
        // (2.0.0: "following:owner/name#123" or "owner/name#123" for an issue or a pull request you follow)
        if (parameter is string p && p.StartsWith("following", StringComparison.Ordinal))
        {
            Section = "following";
            if (p.StartsWith(GitHubService.FollowPrefix, StringComparison.Ordinal) && p.Length > GitHubService.FollowPrefix.Length)
                await Following.OpenAsync(p[GitHubService.FollowPrefix.Length..]);
        }
        else if (parameter is string key && GitHubUpdates.ParseIssueKey(key) != null)
        {
            Section = "following";
            await Following.OpenAsync(key);
        }
        else if (parameter is string fullName && fullName.Contains('/'))
        {
            var owner = _github.AccountOfRepo(fullName);
            if (owner != null || _github.FindFollowed(fullName) == null)
            {
                Section = "mine";
                // 2.0.0: a repository of an account that isn't shown brings that account up (all of them stay, while all are shown)
                if (owner != null && !_github.ShowAll && !ReferenceEquals(owner, _github.Account)) await _github.ShowAsync(owner.Login);
                await OpenRepoAsync(fullName);
            }
            else
            {
                Section = "following";
                await Following.OpenAsync(fullName);
            }
        }
        else if (parameter is "connect")
        {
            Section = "mine";
            if (_github.Accounts.Count > 0) AddAccount();
            else IsConnected = false;
        }
        if (IsFollowingView) CheckFollowingIfStale();
        // a first look (or a stale one) checks by itself — each account shown
        foreach (var a in ShownAccounts())
            if (_github.SnapshotOf(a).FetchedAt is not { } at || DateTime.Now - at > TimeSpan.FromMinutes(10))
                _ = _github.CheckAccountAsync(a, quiet: true);
    }

    public override void OnNewShortcut()
    {
        // Following: the cursor goes to the box for a project to follow
        if (IsFollowingView) { Following.FocusTick++; return; }
        if (IsConnected) _ = Refresh();
    }

    public override bool OnEscape()
    {
        if (IsFollowingView) return Following.OnEscape();
        if (Selected != null) { Selected = null; return true; }
        if (Search.Length > 0) { Search = ""; return true; }
        return false;
    }

    private void OnChanged()
    {
        if (_disposed) return;
        var d = System.Windows.Application.Current?.Dispatcher;
        if (d != null && !d.CheckAccess()) { d.BeginInvoke(Fill); return; }
        Fill();
    }

    // ----- connecting -----

    [RelayCommand]
    private async Task Connect()
    {
        ConnectError = "";
        IsWorking = true;
        try
        {
            var problem = await _github.ConnectAsync(LoginInput, TokenInput, _editing);
            if (problem != null) { ConnectError = problem; return; }
            TokenInput = "";
            _editing = null;
            _cardOpen = false;
            Selected = null;
            _toasts.Success($"Connected to {_github.Account.Login}");
            Fill();
        }
        finally { IsWorking = false; }
    }

    /// <summary>Takes the account shown out (its token, pins, notes and what was fetched); the other accounts stay.</summary>
    [RelayCommand]
    private async Task Disconnect()
    {
        var a = _github.Account;
        if (!a.IsConnected || _github.ShowAll) return;
        bool others = _github.Accounts.Count > 1;
        if (!await _dialogs.ConfirmAsync(others ? $"Disconnect @{a.Login}?" : "Disconnect GitHub?",
                others ? $"@{a.Login}'s profile, its token and what was fetched for it are removed from Satchel, with its pins and notes. Your other accounts stay, and so do the projects you follow."
                       : "The profile, the token and what was fetched are removed from Satchel. Your pins and notes go too. The projects you follow stay.",
                "Disconnect", danger: true)) return;
        await _github.DisconnectAsync(a);
        Selected = null;
        LoginInput = "";
        Fill();
    }

    /// <summary>Back to the connect card, to change the shown account's token or watch another profile with it.</summary>
    [RelayCommand]
    private void ChangeConnection()
    {
        var a = _github.Account;
        if (!a.IsConnected || _github.ShowAll) return;
        _editing = a;
        SetConnectMode("edit");
        LoginInput = a.Login;
        TokenInput = "";
        ConnectError = a.HasToken ? "Leave the token empty to keep using the profile without one." : "";
        _cardOpen = true;
        IsConnected = false;
    }

    /// <summary>The connect card for another account (2.0.0).</summary>
    [RelayCommand]
    private void AddAccount()
    {
        _editing = null;
        SetConnectMode("add");
        LoginInput = "";
        TokenInput = "";
        ConnectError = "";
        Section = "mine";
        _cardOpen = true;
        IsConnected = false;
    }

    [RelayCommand]
    private void CancelChange()
    {
        _editing = null;
        _cardOpen = false;
        if (_github.Accounts.Count > 0) IsConnected = true;
    }

    public bool CanCancelChange => _github.Accounts.Count > 0;

    private void SetConnectMode(string mode)
    {
        IsFirstConnect = mode == "first";
        ConnectTitle = mode switch { "add" => "Add a GitHub account", "edit" => $"Token or profile of @{_editing?.Login}", _ => "Connect GitHub" };
        ConnectText = mode switch
        {
            "add" => "Another account — a work one, say. Each account keeps its own token, pins and notes, is checked on its own and tells you what's new. Above the list you pick one of them, or all of them together.",
            "edit" => "Change the token, or watch another profile with this account. The same profile keeps its pins, notes and what was fetched.",
            _ => FirstConnectText
        };
        ConnectButton = mode switch { "add" => "Add", "edit" => "Save", _ => "Connect" };
    }

    /// <summary>One account above the list, or all of them together ("").</summary>
    [RelayCommand]
    private async Task ShowAccount(string? login)
    {
        await _github.ShowAsync(login ?? "");
        Fill();
    }

    [RelayCommand]
    private async Task Refresh()
    {
        if (!_web.IsAvailable) { _toasts.Info(_web.Enabled ? "You're offline" : "Online features are off (Settings → Sidebar & online)"); return; }
        var changes = _github.ShowAll ? await _github.CheckAsync(quiet: true) : await _github.CheckAccountAsync(_github.Account, quiet: true);
        if (Selected != null) await LoadDetailsAsync(Selected, force: true);
        _toasts.Info(changes.Count == 0 ? "Up to date" : changes.Count == 1 ? changes[0].Text : $"{changes.Count} new things");
    }

    // ----- the page -----

    private void Fill()
    {
        var accounts = _github.Accounts;
        if (accounts.Count == 0)
        {
            _cardOpen = false;
            _editing = null;
            SetConnectMode("first");
            IsConnected = false;
            _items = [];
            Repos = [];
            Events = [];
            Calendar = [];
            Tiles = [];
            AccountChips = [];
            AccountAvatars = [];
            IsAllView = false;
            OnPropertyChanged(nameof(CanCancelChange));
            return;
        }
        var a = _github.Account;
        var shown = ShownAccounts();
        bool all = shown.Count > 1;
        IsAllView = all;
        // the connect card stays while it's open for another account (a check finishing meanwhile doesn't close it)
        IsConnected = !_cardOpen;
        OnPropertyChanged(nameof(CanCancelChange));
        OnPropertyChanged(nameof(DisconnectText));
        OnPropertyChanged(nameof(HasToken));
        OnPropertyChanged(nameof(IsChecking));
        OnPropertyChanged(nameof(Every));
        _filling = true;
        try { Notify = shown.All(x => x.Notify); }
        finally { _filling = false; }
        // 2.0.0: the accounts above the list, with two or more
        AccountChips = accounts.Count < 2 ? [] :
        [
            new GitHubAccountChip("", "All accounts", null, all, true, "Every account's repositories together"),
            .. accounts.Select(x => new GitHubAccountChip(x.Login, x.Login, _github.SnapshotOf(x).Profile?.Avatar, !all && ReferenceEquals(x, a), false,
                (_github.SnapshotOf(x).Profile?.Name is { Length: > 0 } n ? n + " · " : "") + (x.HasToken ? "with a token" : "without a token")))
        ];
        AccountAvatars = all ? shown.Select(x => _github.SnapshotOf(x).Profile?.Avatar).ToList() : [];
        TokenText = all
            ? shown.All(x => x.OwnToken) ? "Each with its own token."
              : string.Join(" · ", shown.Select(x => "@" + x.Login + (x.HasToken ? x.OwnToken ? " with its token" : $" with a token of {x.TokenLogin}" : " without a token")))
            : a.HasToken ? (a.OwnToken ? "With your token: private repositories, Actions, traffic and the contribution calendar." : $"With a token of {a.TokenLogin}: more requests an hour, the calendar.")
            : "Public repositories only. A read-only token adds private ones, Actions, traffic and the contribution calendar.";
        if (all)
        {
            Name = "All accounts";
            LoginText = string.Join("  ", shown.Select(x => "@" + x.Login));
            Bio = "";
            Avatar = null;
            ProfileLine = string.Join(" · ", shown.Select(x => _github.SnapshotOf(x).Profile is { } p
                ? $"@{x.Login}: {p.Followers:#,0} follower{(p.Followers == 1 ? "" : "s")}" : "@" + x.Login));
        }
        else
        {
            var p = _github.SnapshotOf(a).Profile;
            Name = p?.Name is { Length: > 0 } n ? n : a.Login;
            LoginText = "@" + (p?.Login ?? a.Login);
            Bio = p?.Bio ?? "";
            Avatar = p?.Avatar;
            var line = new List<string>();
            if (p != null)
            {
                line.Add($"{p.Followers:#,0} follower{(p.Followers == 1 ? "" : "s")} · {p.Following:#,0} following");
                if (p.Location.Length > 0) line.Add(p.Location);
                if (p.Company.Length > 0) line.Add(p.Company);
                if (p.CreatedAt is { } c) line.Add("on GitHub since " + c.Year);
            }
            ProfileLine = string.Join(" · ", line);
        }
        _items = all ? _github.AllRepos() : _github.SnapshotOf(a).Repos.Select(r => (r, a)).ToList();
        var repos = _items.Select(i => i.Repo).ToList();
        var mine = repos.Where(r => !r.Fork).ToList();
        int stars = mine.Sum(r => r.Stars), forks = mine.Sum(r => r.Forks), open = mine.Sum(r => r.OpenIssues);
        var details = _items.Select(i => (i.Repo, Details: _github.SnapshotOf(i.Account).Details.GetValueOrDefault(i.Repo.FullName)))
            .Where(x => x.Details != null).Select(x => (x.Repo, Details: x.Details!)).ToList();
        var downloads = details.Sum(x => x.Details.ReleaseDownloads);
        var lastPush = repos.Where(r => r.PushedAt != null).MaxBy(r => r.PushedAt);
        var failed = details.Where(x => x.Details.Runs.FirstOrDefault()?.Failed == true).Select(x => x.Repo.Name).ToList();
        var tiles = new List<MoneyStat>
        {
            new("Repositories", repos.Count.ToString("#,0", CultureInfo.CurrentCulture), $"{repos.Count(r => r.Private):#,0} private · {Plural(repos.Count(r => r.Fork), "fork", "forks")} · {repos.Count(r => r.Archived):#,0} archived"),
            new("Stars", stars.ToString("#,0", CultureInfo.CurrentCulture), mine.Count > 0 ? $"most: {mine.MaxBy(r => r.Stars)!.Name} ({mine.Max(r => r.Stars):#,0})" : "", stars > 0 ? 1 : 0),
            new("Forks", forks.ToString("#,0", CultureInfo.CurrentCulture), "of your own repositories"),
            new("Open issues and pull requests", open.ToString("#,0", CultureInfo.CurrentCulture), repos.Count(r => r.OpenIssues > 0) is > 0 and var with ? $"in {Plural(with, "repository", "repositories")}" : "nothing open"),
            new("Last push", lastPush?.PushedAt is { } lp ? Format.Relative(lp) : "—", lastPush?.Name ?? ""),
        };
        if (details.Count > 0) tiles.Add(new MoneyStat("Release downloads", downloads.ToString("#,0", CultureInfo.CurrentCulture), $"of the {Plural(details.Count, "repository", "repositories")} looked at closely"));
        if (failed.Count > 0) tiles.Add(new MoneyStat("Failing Actions", failed.Count.ToString(CultureInfo.CurrentCulture), string.Join(", ", failed), -1));
        int contributions = shown.Sum(x => _github.SnapshotOf(x).ContributionsTotal);
        if (contributions > 0) tiles.Add(new MoneyStat("Contributions", contributions.ToString("#,0", CultureInfo.CurrentCulture), all ? "in the last year, the accounts together" : "in the last year", 1));
        Tiles = tiles;
        FillCalendar(shown);
        // what happened lately: every account shown, newest first (an event two accounts saw counts once)
        Events = shown.SelectMany(x => _github.SnapshotOf(x).Events)
            .GroupBy(e => (e.Type, e.Repo, e.At, e.Text)).Select(g => g.First())
            .OrderByDescending(e => e.At).Take(40)
            .Select(e => new GitHubEventRow(EventGlyph(e.Type), EventColor(e.Type), e.Repo, e.Text, Format.Relative(e.At), e.Url)).ToList();
        string Status(GitHubAccount x)
        {
            var s = _github.SnapshotOf(x);
            var r = _github.RateOf(x);
            var rate = r.Limit > 0 && r.Remaining >= 0 ? $" · {r.Remaining:#,0} of {r.Limit:#,0} requests left this hour" : "";
            return (s.FetchedAt is { } at ? "Checked " + Format.Relative(at) : "Not checked yet") + rate + (s.LastError.Length > 0 ? " · " + s.LastError : "");
        }
        StatusText = _github.IsBusy ? "Checking GitHub…" : all ? string.Join("   ·   ", shown.Select(x => "@" + x.Login + ": " + Status(x))) : Status(a);
        FillRepos();
        if (Selected != null)
        {
            // still shown: its details again; an account that isn't shown any more takes it along
            if (_items.Any(i => string.Equals(i.Repo.FullName, Selected.FullName, StringComparison.OrdinalIgnoreCase))) Selected.Fill(DetailsOf(Selected.FullName));
            else Selected = null;
        }
    }

    /// <summary>The contribution calendar (with a token), else pushes from the latest events (the last 90 days or so) — of every account shown.</summary>
    private void FillCalendar(IReadOnlyList<GitHubAccount> shown)
    {
        var counts = new Dictionary<DateTime, int>();
        var snaps = shown.Select(_github.SnapshotOf).ToList();
        if (snaps.Any(s => s.Contributions.Count > 0))
        {
            foreach (var s in snaps)
                foreach (var d in s.Contributions) counts[d.Date] = counts.GetValueOrDefault(d.Date) + d.Count;
            CalendarTitle = "Contributions";
            CalendarNote = $"{snaps.Sum(s => s.ContributionsTotal):#,0} in the last year — commits, pull requests, issues and reviews, as GitHub counts them"
                           + (shown.Count > 1 ? " (the accounts with a token, together)." : ".");
        }
        else
        {
            foreach (var s in snaps)
                foreach (var e in s.Events.Where(e => e.Type == "PushEvent")) counts[e.At.Date] = counts.GetValueOrDefault(e.At.Date) + Math.Max(1, e.Commits);
            CalendarTitle = "Commits pushed lately";
            CalendarNote = counts.Count == 0 ? "No pushes in the latest public activity." : "From the latest public activity (GitHub keeps about 90 days). A token shows the whole year of contributions.";
        }
        if (counts.Count == 0) { Calendar = []; return; }
        var last = DateTime.Today;
        var first = Format.StartOfWeek(counts.Keys.Min() < last.AddDays(-364) ? last.AddDays(-364) : counts.Keys.Min());
        int weeks = (int)((Format.StartOfWeek(last) - first).TotalDays / 7) + 1;
        int most = Math.Max(1, counts.Values.Max());
        var cells = new List<HeatCell>();
        var cols = new List<string>();
        int lastMonth = -1;
        for (int w = 0; w < weeks; w++)
        {
            var monday = first.AddDays(7 * w);
            cols.Add(monday.Month != lastMonth ? monday.ToString("MMM", CultureInfo.CurrentCulture) : "");
            lastMonth = monday.Month;
            for (int d = 0; d < 7; d++)
            {
                var day = monday.AddDays(d);
                if (day > last) continue;
                int n = counts.GetValueOrDefault(day);
                cells.Add(new HeatCell(d, w, n > 0 ? 0.25 + 0.75 * Math.Sqrt((double)n / most) : null, 1, "",
                    $"{day.ToString("ddd d MMM yyyy", CultureInfo.CurrentCulture)}\n{(n == 0 ? "nothing" : Plural(n, "contribution", "contributions"))}") { Marked = day == last });
            }
        }
        Calendar = cells;
        CalendarRows = Enumerable.Range(0, 7).Select(Services.Poker.SpinAnalysis.WeekdayShort).ToList();
        CalendarColumns = cols;
    }

    private void FillRepos()
    {
        var q = Search.Trim();
        IEnumerable<(GitHubRepo Repo, GitHubAccount Account)> list = _items;
        list = Filter switch
        {
            "pinned" => list.Where(i => IsPinned(i.Account, i.Repo.FullName)),
            "own" => list.Where(i => !i.Repo.Fork),
            "forks" => list.Where(i => i.Repo.Fork),
            "private" => list.Where(i => i.Repo.Private),
            "archived" => list.Where(i => i.Repo.Archived),
            _ => list
        };
        if (q.Length > 0)
            list = list.Where(i => i.Repo.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || i.Repo.Description.Contains(q, StringComparison.OrdinalIgnoreCase)
                                   || i.Repo.Language.Contains(q, StringComparison.OrdinalIgnoreCase) || i.Repo.Topics.Any(t => t.Contains(q, StringComparison.OrdinalIgnoreCase))
                                   || (i.Account.Notes.TryGetValue(i.Repo.FullName, out var note) && note.Contains(q, StringComparison.OrdinalIgnoreCase)));
        list = Sort switch
        {
            "stars" => list.OrderByDescending(i => i.Repo.Stars).ThenByDescending(i => i.Repo.PushedAt),
            "issues" => list.OrderByDescending(i => i.Repo.OpenIssues).ThenByDescending(i => i.Repo.PushedAt),
            "name" => list.OrderBy(i => i.Repo.Name, StringComparer.OrdinalIgnoreCase),
            _ => list.OrderByDescending(i => i.Repo.PushedAt)
        };
        var rows = list.OrderByDescending(i => IsPinned(i.Account, i.Repo.FullName)).Select(i =>
        {
            var r = i.Repo;
            var s = _github.SnapshotOf(i.Account);
            s.Details.TryGetValue(r.FullName, out var d);
            // 1.5.1: every repository's releases are read now, not only the ones with details
            var latest = GitHubService.ReleasesOf(s, r.FullName).FirstOrDefault();
            var run = d?.Runs.FirstOrDefault();
            return new GitHubRepoRow
            {
                Repo = r, IsPinned = IsPinned(i.Account, r.FullName), IsSelected = Selected?.FullName == r.FullName,
                // all accounts together: every row says whose it is
                ShowOwner = IsAllView || !string.Equals(r.Owner, i.Account.Login, StringComparison.OrdinalIgnoreCase),
                ReleaseText = latest != null ? $"{latest.Tag} · {latest.Downloads:#,0} download{(latest.Downloads == 1 ? "" : "s")}" : "",
                RunState = run == null ? 0 : run.Running ? 2 : run.Failed ? -1 : run.Conclusion == "success" ? 1 : 0
            };
        }).ToList();
        Repos = rows;
        RepoCountText = rows.Count == _items.Count ? Plural(rows.Count, "repository", "repositories") : $"{rows.Count:#,0} of {_items.Count:#,0}";
    }

    private static bool IsPinned(GitHubAccount a, string fullName) => a.Pinned.Contains(fullName, StringComparer.OrdinalIgnoreCase);

    /// <summary>Pinned by the account the repository is read with.</summary>
    public bool IsPinned(string fullName) => _github.AccountOfRepo(fullName) is { } a && IsPinned(a, fullName);

    /// <summary>2.0.0: a repository's visitors, kept.</summary>
    public GitHubTrafficHistory? TrafficOf(string fullName) => _github.TrafficOf(fullName);

    private GitHubRepoDetails? DetailsOf(string fullName) => _github.AccountOfRepo(fullName) is { } a ? _github.SnapshotOf(a).Details.GetValueOrDefault(fullName) : null;

    public async Task TogglePinAsync(string fullName)
    {
        if (_github.AccountOfRepo(fullName) is not { } a) return;
        if (IsPinned(a, fullName)) a.Pinned.RemoveAll(x => string.Equals(x, fullName, StringComparison.OrdinalIgnoreCase));
        else a.Pinned.Add(fullName);
        await _github.SaveAccountsAsync();
        FillRepos();
        if (Selected != null) Selected.Fill(DetailsOf(Selected.FullName));
        var s = _github.SnapshotOf(a);
        if (IsPinned(a, fullName) && !s.Details.ContainsKey(fullName) && s.Repos.FirstOrDefault(r => string.Equals(r.FullName, fullName, StringComparison.OrdinalIgnoreCase)) is { } repo)
            await _github.FetchDetailsAsync(repo);
    }

    /// <summary>A note of your own about a repository, kept with the account it's read with.</summary>
    public async Task SaveNoteAsync(string fullName, string note)
    {
        if (_github.AccountOfRepo(fullName) is not { } a) return;
        if (note.Trim().Length == 0) a.Notes.Remove(fullName);
        else a.Notes[fullName] = note;
        await _github.SaveAccountsAsync();
    }

    [RelayCommand]
    private async Task OpenRepo(GitHubRepoRow? row)
    {
        if (row != null) await OpenRepoAsync(row.Repo.FullName);
    }

    [RelayCommand]
    private async Task Pin(GitHubRepoRow? row)
    {
        if (row != null) await TogglePinAsync(row.Repo.FullName);
    }

    public async Task OpenRepoAsync(string fullName)
    {
        if (_github.AccountOfRepo(fullName) is not { } owner) return;
        var s = _github.SnapshotOf(owner);
        var repo = s.Repos.FirstOrDefault(r => string.Equals(r.FullName, fullName, StringComparison.OrdinalIgnoreCase));
        if (repo == null) return;
        s.Details.TryGetValue(repo.FullName, out var d);
        Selected = new GitHubRepoDetail(this, repo, d, owner.Notes.GetValueOrDefault(repo.FullName) ?? "");
        if (d == null || DateTime.Now - d.FetchedAt > TimeSpan.FromMinutes(15)) await LoadDetailsAsync(Selected, force: false);
    }

    public async Task LoadDetailsAsync(GitHubRepoDetail detail, bool force)
    {
        if (!_web.IsAvailable) return;
        detail.IsLoading = true;
        try
        {
            var d = await _github.FetchDetailsAsync(detail.Repo);
            if (d == null)
            {
                if (force) _toasts.Warning("GitHub said no for now (the hourly limit may be used up" + (_github.AccountOfRepo(detail.FullName)?.HasToken == true ? ")" : " — a token raises it)"));
                return;
            }
            if (ReferenceEquals(Selected, detail)) detail.Fill(d);
            FillRepos();
        }
        finally { detail.IsLoading = false; }
    }

    // ----- looks -----

    public static string LanguageColor(string language) => language.ToLowerInvariant() switch
    {
        "" => "slate",
        "c#" => "green",
        "javascript" => "amber",
        "typescript" => "blue",
        "python" => "sky",
        "html" => "orange",
        "css" or "scss" => "cyan",
        "java" or "kotlin" => "red",
        "go" => "cyan",
        "rust" => "brown",
        "c" or "c++" => "slate",
        "powershell" or "shell" => "lime",
        "php" => "blue",
        "ruby" => "rose",
        "swift" => "orange",
        "dart" => "teal",
        _ => Palettes.Tags[Math.Abs(language.GetHashCode(StringComparison.OrdinalIgnoreCase)) % Palettes.Tags.Count].Key
    };

    private static string EventGlyph(string type) => type switch
    {
        "PushEvent" => Glyphs.Upload,
        "WatchEvent" => Glyphs.Star,
        "ForkEvent" => Glyphs.Copy,
        "ReleaseEvent" => Glyphs.Flag,
        "IssuesEvent" or "IssueCommentEvent" => Glyphs.Info,
        "PullRequestEvent" or "PullRequestReviewEvent" => Glyphs.Transfer,
        "CreateEvent" => Glyphs.Add,
        "DeleteEvent" => Glyphs.Delete,
        _ => Glyphs.Code
    };

    private static string EventColor(string type) => type switch
    {
        "PushEvent" => "green",
        "WatchEvent" => "amber",
        "ForkEvent" => "sky",
        "ReleaseEvent" => "teal",
        "IssuesEvent" or "IssueCommentEvent" => "orange",
        "PullRequestEvent" or "PullRequestReviewEvent" => "blue",
        "DeleteEvent" => "red",
        _ => "slate"
    };

    public void Dispose()
    {
        _disposed = true;
        _github.Changed -= OnChanged;
        _github.FollowingChanged -= OnFollowingChanged;
        Selected?.Stop();
        Following.Stop();
    }
}
