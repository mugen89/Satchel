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
    [ObservableProperty] private string _trafficText = "";

    public bool HasLanguages => Languages.Count > 0;
    public bool HasRuns => Runs.Rows.Count > 0;
    public bool HasReleases => Releases.Rows.Count > 0;
    public bool HasTraffic => TrafficText.Length > 0;
    partial void OnLanguagesChanged(IReadOnlyList<GitHubLanguageShare> value) => OnPropertyChanged(nameof(HasLanguages));
    partial void OnRunsChanged(StatTable value) => OnPropertyChanged(nameof(HasRuns));
    partial void OnReleasesChanged(StatTable value) => OnPropertyChanged(nameof(HasReleases));
    partial void OnTrafficTextChanged(string value) => OnPropertyChanged(nameof(HasTraffic));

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
            TrafficText = d.Traffic is { } tr ? $"{tr.Views:#,0} views by {tr.Visitors:#,0} people and {tr.Clones:#,0} clones in the last 14 days" : "";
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
            TrafficText = "";
            Languages = [];
            Releases = new StatTable();
            Commits = new StatTable();
            Issues = new StatTable();
            Runs = new StatTable();
        }
        Tiles = tiles;
        OnPropertyChanged(nameof(IsPinned));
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

    public bool HasSelected => Selected != null;
    public bool HasEvents => Events.Count > 0;
    public bool HasCalendar => Calendar.Count > 0;
    public bool HasToken => _github.Account.HasToken;
    public bool IsChecking => _github.IsBusy;

    public IReadOnlyList<Choice<string>> Sorts { get; } = [new("pushed", "Latest push"), new("stars", "Stars"), new("issues", "Open issues"), new("name", "Name")];
    public IReadOnlyList<Choice<string>> Filters { get; } = [new("all", "All"), new("pinned", "Pinned"), new("own", "Not forks"), new("forks", "Forks"), new("private", "Private"), new("archived", "Archived")];
    public IReadOnlyList<Choice<int>> Intervals { get; } = [new(15, "Every 15 minutes"), new(30, "Every 30 minutes"), new(60, "Every hour"), new(180, "Every 3 hours"), new(0, "Only when I refresh")];

    public int Every
    {
        get => _github.Account.EveryMinutes;
        set
        {
            if (_github.Account.EveryMinutes == value) return;
            _github.Account.EveryMinutes = value;
            OnPropertyChanged();
            _ = _github.SaveAccountAsync();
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
        if (_github.Account.Notify == value) return;
        _github.Account.Notify = value;
        _ = _github.SaveAccountAsync();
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
        Fill();
        Following.Fill();
        // 1.5.3: "following" or "following:owner/name" (a toast's Open), or a project you follow by its name
        if (parameter is string p && p.StartsWith("following", StringComparison.Ordinal))
        {
            Section = "following";
            if (p.StartsWith(GitHubService.FollowPrefix, StringComparison.Ordinal) && p.Length > GitHubService.FollowPrefix.Length)
                await Following.OpenAsync(p[GitHubService.FollowPrefix.Length..]);
        }
        else if (parameter is string fullName && fullName.Contains('/'))
        {
            if (_github.Snapshot.Repos.Any(r => string.Equals(r.FullName, fullName, StringComparison.OrdinalIgnoreCase)) || _github.FindFollowed(fullName) == null)
            {
                Section = "mine";
                await OpenRepoAsync(fullName);
            }
            else
            {
                Section = "following";
                await Following.OpenAsync(fullName);
            }
        }
        else if (parameter is "connect") { Section = "mine"; IsConnected = false; }
        if (IsFollowingView) CheckFollowingIfStale();
        // a first look (or a stale one) checks by itself
        if (_github.Account.IsConnected && (_github.Snapshot.FetchedAt is not { } at || DateTime.Now - at > TimeSpan.FromMinutes(10)) && !_github.IsBusy)
            _ = _github.CheckAsync(quiet: true);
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
            var problem = await _github.ConnectAsync(LoginInput, TokenInput);
            if (problem != null) { ConnectError = problem; return; }
            TokenInput = "";
            _toasts.Success($"Connected to {_github.Account.Login}");
            Fill();
        }
        finally { IsWorking = false; }
    }

    [RelayCommand]
    private async Task Disconnect()
    {
        if (!await _dialogs.ConfirmAsync("Disconnect GitHub?", "The profile, the token and what was fetched are removed from Satchel. Your pins and notes go too. The projects you follow stay.", "Disconnect", danger: true)) return;
        await _github.DisconnectAsync();
        Selected = null;
        LoginInput = "";
        Fill();
    }

    /// <summary>Back to the connect card (to add or change the token, or watch another profile).</summary>
    [RelayCommand]
    private void ChangeConnection()
    {
        LoginInput = _github.Account.Login;
        TokenInput = "";
        IsConnected = false;
        ConnectError = _github.Account.HasToken ? "Leave the token empty to keep using the profile without one." : "";
    }

    [RelayCommand]
    private void CancelChange()
    {
        if (_github.Account.IsConnected) IsConnected = true;
    }

    public bool CanCancelChange => _github.Account.IsConnected;

    [RelayCommand]
    private async Task Refresh()
    {
        if (!_web.IsAvailable) { _toasts.Info(_web.Enabled ? "You're offline" : "Online features are off (Settings → Sidebar & online)"); return; }
        var changes = await _github.CheckAsync(quiet: true);
        if (Selected != null) await LoadDetailsAsync(Selected, force: true);
        _toasts.Info(changes.Count == 0 ? "Up to date" : changes.Count == 1 ? changes[0].Text : $"{changes.Count} new things");
    }

    // ----- the page -----

    private void Fill()
    {
        var a = _github.Account;
        var s = _github.Snapshot;
        if (!a.IsConnected)
        {
            IsConnected = false;
            Repos = [];
            Events = [];
            Calendar = [];
            Tiles = [];
            OnPropertyChanged(nameof(CanCancelChange));
            return;
        }
        if (LoginInput.Length == 0) LoginInput = a.Login;
        IsConnected = true;
        OnPropertyChanged(nameof(CanCancelChange));
        OnPropertyChanged(nameof(HasToken));
        OnPropertyChanged(nameof(IsChecking));
        OnPropertyChanged(nameof(Every));
        Notify = a.Notify;
        TokenText = a.HasToken ? (a.OwnToken ? "With your token: private repositories, Actions, traffic and the contribution calendar." : $"With a token of {a.TokenLogin}: more requests an hour, the calendar.")
            : "Public repositories only. A read-only token adds private ones, Actions, traffic and the contribution calendar.";
        var p = s.Profile;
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
        var repos = s.Repos;
        var mine = repos.Where(r => !r.Fork).ToList();
        int stars = mine.Sum(r => r.Stars), forks = mine.Sum(r => r.Forks), open = mine.Sum(r => r.OpenIssues);
        var downloads = s.Details.Values.Sum(d => d.ReleaseDownloads);
        var lastPush = repos.Where(r => r.PushedAt != null).MaxBy(r => r.PushedAt);
        var failed = s.Details.Where(kv => kv.Value.Runs.FirstOrDefault()?.Failed == true).Select(kv => kv.Key.Split('/').Last()).ToList();
        var tiles = new List<MoneyStat>
        {
            new("Repositories", repos.Count.ToString("#,0", CultureInfo.CurrentCulture), $"{repos.Count(r => r.Private):#,0} private · {repos.Count(r => r.Fork):#,0} forks · {repos.Count(r => r.Archived):#,0} archived"),
            new("Stars", stars.ToString("#,0", CultureInfo.CurrentCulture), mine.Count > 0 ? $"most: {mine.MaxBy(r => r.Stars)!.Name} ({mine.Max(r => r.Stars):#,0})" : "", stars > 0 ? 1 : 0),
            new("Forks", forks.ToString("#,0", CultureInfo.CurrentCulture), "of your own repositories"),
            new("Open issues and pull requests", open.ToString("#,0", CultureInfo.CurrentCulture), repos.Count(r => r.OpenIssues > 0) is > 0 and var with ? $"in {Plural(with, "repository", "repositories")}" : "nothing open"),
            new("Last push", lastPush?.PushedAt is { } lp ? Format.Relative(lp) : "—", lastPush?.Name ?? ""),
        };
        if (s.Details.Count > 0) tiles.Add(new MoneyStat("Release downloads", downloads.ToString("#,0", CultureInfo.CurrentCulture), $"of the {Plural(s.Details.Count, "repository", "repositories")} looked at closely"));
        if (failed.Count > 0) tiles.Add(new MoneyStat("Failing Actions", failed.Count.ToString(CultureInfo.CurrentCulture), string.Join(", ", failed), -1));
        if (s.ContributionsTotal > 0) tiles.Add(new MoneyStat("Contributions", s.ContributionsTotal.ToString("#,0", CultureInfo.CurrentCulture), "in the last year", 1));
        Tiles = tiles;
        FillCalendar(s);
        Events = s.Events.Take(40).Select(e => new GitHubEventRow(EventGlyph(e.Type), EventColor(e.Type), e.Repo, e.Text, Format.Relative(e.At), e.Url)).ToList();
        var rate = s.RateLimit > 0 ? $" · {s.RateRemaining:#,0} of {s.RateLimit:#,0} requests left this hour" : "";
        StatusText = _github.IsBusy ? "Checking GitHub…"
            : (s.FetchedAt is { } at ? "Checked " + Format.Relative(at) : "Not checked yet") + rate + (s.LastError.Length > 0 ? " · " + s.LastError : "");
        FillRepos();
        if (Selected != null && repos.FirstOrDefault(r => r.FullName == Selected.FullName) is { } again)
        {
            s.Details.TryGetValue(again.FullName, out var det);
            Selected.Fill(det);
        }
    }

    /// <summary>The contribution calendar (with a token), else pushes from the latest events (the last 90 days or so).</summary>
    private void FillCalendar(GitHubSnapshot s)
    {
        var counts = new Dictionary<DateTime, int>();
        if (s.Contributions.Count > 0)
        {
            foreach (var d in s.Contributions) counts[d.Date] = d.Count;
            CalendarTitle = "Contributions";
            CalendarNote = $"{s.ContributionsTotal:#,0} in the last year — commits, pull requests, issues and reviews, as GitHub counts them.";
        }
        else
        {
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
        var a = _github.Account;
        var s = _github.Snapshot;
        var q = Search.Trim();
        IEnumerable<GitHubRepo> list = s.Repos;
        list = Filter switch
        {
            "pinned" => list.Where(r => IsPinned(r.FullName)),
            "own" => list.Where(r => !r.Fork),
            "forks" => list.Where(r => r.Fork),
            "private" => list.Where(r => r.Private),
            "archived" => list.Where(r => r.Archived),
            _ => list
        };
        if (q.Length > 0)
            list = list.Where(r => r.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || r.Description.Contains(q, StringComparison.OrdinalIgnoreCase)
                                   || r.Language.Contains(q, StringComparison.OrdinalIgnoreCase) || r.Topics.Any(t => t.Contains(q, StringComparison.OrdinalIgnoreCase))
                                   || (a.Notes.TryGetValue(r.FullName, out var note) && note.Contains(q, StringComparison.OrdinalIgnoreCase)));
        list = Sort switch
        {
            "stars" => list.OrderByDescending(r => r.Stars).ThenByDescending(r => r.PushedAt),
            "issues" => list.OrderByDescending(r => r.OpenIssues).ThenByDescending(r => r.PushedAt),
            "name" => list.OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase),
            _ => list.OrderByDescending(r => r.PushedAt)
        };
        var rows = list.OrderByDescending(r => IsPinned(r.FullName)).Select(r =>
        {
            s.Details.TryGetValue(r.FullName, out var d);
            // 1.5.1: every repository's releases are read now, not only the ones with details
            var latest = _github.ReleasesOf(r.FullName).FirstOrDefault();
            var run = d?.Runs.FirstOrDefault();
            return new GitHubRepoRow
            {
                Repo = r, IsPinned = IsPinned(r.FullName), IsSelected = Selected?.FullName == r.FullName,
                ShowOwner = !string.Equals(r.Owner, a.Login, StringComparison.OrdinalIgnoreCase),
                ReleaseText = latest != null ? $"{latest.Tag} · {latest.Downloads:#,0} download{(latest.Downloads == 1 ? "" : "s")}" : "",
                RunState = run == null ? 0 : run.Running ? 2 : run.Failed ? -1 : run.Conclusion == "success" ? 1 : 0
            };
        }).ToList();
        Repos = rows;
        RepoCountText = rows.Count == s.Repos.Count ? Plural(rows.Count, "repository", "repositories") : $"{rows.Count:#,0} of {s.Repos.Count:#,0}";
    }

    public bool IsPinned(string fullName) => _github.Account.Pinned.Contains(fullName, StringComparer.OrdinalIgnoreCase);

    public async Task TogglePinAsync(string fullName)
    {
        var a = _github.Account;
        if (IsPinned(fullName)) a.Pinned.RemoveAll(x => string.Equals(x, fullName, StringComparison.OrdinalIgnoreCase));
        else a.Pinned.Add(fullName);
        await _github.SaveAccountAsync();
        FillRepos();
        Selected?.Fill(_github.Snapshot.Details.GetValueOrDefault(Selected.FullName));
        if (IsPinned(fullName) && !_github.Snapshot.Details.ContainsKey(fullName) && _github.Snapshot.Repos.FirstOrDefault(r => r.FullName == fullName) is { } repo)
            await _github.FetchDetailsAsync(repo);
    }

    public async Task SaveNoteAsync(string fullName, string note)
    {
        if (note.Trim().Length == 0) _github.Account.Notes.Remove(fullName);
        else _github.Account.Notes[fullName] = note;
        await _github.SaveAccountAsync();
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
        var repo = _github.Snapshot.Repos.FirstOrDefault(r => string.Equals(r.FullName, fullName, StringComparison.OrdinalIgnoreCase));
        if (repo == null) return;
        _github.Snapshot.Details.TryGetValue(repo.FullName, out var d);
        Selected = new GitHubRepoDetail(this, repo, d, _github.Account.Notes.GetValueOrDefault(repo.FullName) ?? "");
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
                if (force) _toasts.Warning("GitHub said no for now (the hourly limit may be used up" + (_github.Account.HasToken ? ")" : " — a token raises it)"));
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
