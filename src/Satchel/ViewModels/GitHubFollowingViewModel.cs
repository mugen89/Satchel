using System.Globalization;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Behaviors;
using Satchel.Core;
using Satchel.Services;

namespace Satchel.ViewModels;

// ===== 1.5.3: GitHub → Following — other people's projects, checked for new releases =====

/// <summary>A project you follow, in the list.</summary>
public sealed class GitHubFollowRow
{
    public required GitHubFollow Follow { get; init; }
    public GitHubUpdate? Latest { get; init; }
    /// <summary>Updates out since you last looked.</summary>
    public int NewCount { get; init; }
    public bool IsSelected { get; init; }

    public string FullName => Follow.FullName;
    public string Owner => Follow.Owner;
    public string Name => Follow.Repo?.Name is { Length: > 0 } n ? n : Follow.Name;
    public byte[]? Avatar => Follow.Avatar;
    public string Description => Follow.Repo?.Description ?? "";
    public bool HasDescription => Description.Length > 0;
    public string Language => Follow.Repo?.Language ?? "";
    public bool HasLanguage => Language.Length > 0;
    public string LanguageColor => GitHubViewModel.LanguageColor(Language);
    public bool HasStars => Follow.Repo is { Stars: > 0 };
    public string StarsText => (Follow.Repo?.Stars ?? 0).ToString("#,0", CultureInfo.CurrentCulture);
    public bool IsNew => NewCount > 0;
    public string NewText => Latest?.Kind == "commit" ? (NewCount == 1 ? "1 new commit" : $"{NewCount} new commits") : NewCount == 1 ? "new" : $"{NewCount} new";
    public bool HasLatest => Latest != null;
    /// <summary>The newest release's tag (or the newest commit's title).</summary>
    public string LatestText => Latest?.Title ?? "";
    public bool LatestIsCommit => Latest?.Kind == "commit";
    public string LatestTip => Latest == null ? "" : $"{GitHubFollowingSection.KindText(Latest.Kind)} {Latest.Title}" + (Latest.Subtitle.Length > 0 ? " — " + Latest.Subtitle : "")
                                                     + (Latest.At is { } at ? " · " + at.ToString("d MMM yyyy", CultureInfo.CurrentCulture) : "");
    public string LatestWhen => Latest?.At is { } at ? Format.Relative(at) : "";
    public string EmptyText => Follow.CheckedAt == null ? "not checked yet" : Follow.WatchesCommits ? "no commits read yet" : "no releases or tags yet";
    public bool HasError => Follow.Error.Length > 0;
    public string Error => Follow.Error;
    public bool IsArchived => Follow.Repo?.Archived == true;
    public bool IsQuiet => !Follow.Notify;
    public string WatchText => GitHubFollowingSection.WatchText(Follow.Watch);
}

/// <summary>A line of "Lately": an update of a project you follow.</summary>
public sealed record GitHubFollowUpdateRow(GitHubFollow Follow, GitHubUpdate Update, bool IsNew)
{
    public string Project => Follow.Repo?.Name is { Length: > 0 } n ? n : Follow.Name;
    public string FullName => Follow.FullName;
    public byte[]? Avatar => Follow.Avatar;
    public string Owner => Follow.Owner;
    public string Title => Update.Title;
    public string Subtitle => Update.Subtitle;
    public bool HasSubtitle => Update.Subtitle.Length > 0;
    public string KindText => GitHubFollowingSection.KindText(Update.Kind);
    public bool IsPrerelease => Update.Kind == "prerelease";
    /// <summary>The tag (a commit: "commit"), beside the project's name.</summary>
    public string Headline => Update.Kind == "commit" ? "commit" : Update.Title;
    /// <summary>"release · Its name", or a commit's title and who made it.</summary>
    public string Detail => Update.Kind == "commit"
        ? Update.Title + (Update.Subtitle.Length > 0 ? " · " + Update.Subtitle : "")
        : KindText + (Update.Subtitle.Length > 0 ? " · " + Update.Subtitle : "");
    public string When => Update.At is { } at ? Format.Relative(at) : "";
    public string Url => Update.Url;
}

/// <summary>A file of a release, with its download link.</summary>
public sealed record GitHubAssetLine(string Name, string SizeText, string DownloadsText, string Url)
{
    public string Label => $"{Name}  ·  {SizeText}";
    public string Tip => $"Download {Name} ({SizeText}) — {DownloadsText}";
}

/// <summary>A release of a project you follow: its notes and its files.</summary>
public sealed record GitHubReleaseCard(GitHubRelease Release, bool IsNew, IReadOnlyList<ReleaseNotes.Line> Lines, bool MoreNotes, IReadOnlyList<GitHubAssetLine> Assets)
{
    public string Tag => Release.Tag;
    /// <summary>Its name, when it says more than the tag.</summary>
    public string Title => Release.Name.Length > 0 && Release.Name != Release.Tag ? Release.Name : "";
    public bool HasTitle => Title.Length > 0;
    public bool IsPrerelease => Release.Prerelease;
    public string DateText => Release.PublishedAt is { } at ? $"{at.ToString("d MMM yyyy", CultureInfo.CurrentCulture)} · {Format.Relative(at)}" : "";
    public string Url => Release.HtmlUrl;
    public bool HasNotes => Lines.Count > 0;
    public bool HasAssets => Assets.Count > 0;
    public string DownloadsText => Release.Downloads > 0 ? $"{Release.Downloads:#,0} download{(Release.Downloads == 1 ? "" : "s")}" : "";
}

/// <summary>A commit of a project you follow (when every commit counts).</summary>
public sealed record GitHubCommitLine(string Title, string Meta, string When, string Url, bool IsNew);

/// <summary>A tag of a project with no releases.</summary>
public sealed record GitHubTagLine(string Name, string When, string Url, bool IsNew);

/// <summary>A project to pick from: a search result, someone's project or one you starred.</summary>
public sealed record GitHubPick(GitHubRepo Repo, bool IsFollowed)
{
    public string FullName => Repo.FullName;
    public string Owner => Repo.Owner;
    public string Name => Repo.Name;
    public string Description => Repo.Description;
    public bool HasDescription => Repo.Description.Length > 0;
    public string Language => Repo.Language;
    public bool HasLanguage => Repo.Language.Length > 0;
    public string LanguageColor => GitHubViewModel.LanguageColor(Repo.Language);
    public string StarsText => Repo.Stars.ToString("#,0", CultureInfo.CurrentCulture);
    public string PushedText => Repo.PushedAt is { } p ? "pushed " + Format.Relative(p) : "";
    public bool IsArchived => Repo.Archived;
    public bool IsFork => Repo.Fork;
}

/// <summary>A project you follow, opened: what it is, its releases with their notes and files, what counts as news, your note.</summary>
public sealed partial class GitHubFollowDetail : ObservableObject
{
    private readonly GitHubFollowingSection _owner;
    private readonly DispatcherTimer _noteTimer;
    /// <summary>What was new when it was opened (it stays marked while it's open).</summary>
    private readonly HashSet<string> _newKeys;

    public GitHubFollowDetail(GitHubFollowingSection owner, GitHubFollow follow, IEnumerable<string> newKeys)
    {
        _owner = owner;
        Follow = follow;
        _newKeys = new HashSet<string>(newKeys, StringComparer.Ordinal);
        _note = follow.Note;
        _noteTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(800) };
        _noteTimer.Tick += async (_, _) => { _noteTimer.Stop(); await _owner.SaveNoteAsync(Follow, Note); };
        Refill();
    }

    public GitHubFollow Follow { get; }
    public string FullName => Follow.FullName;
    public string Description => Follow.Repo?.Description is { Length: > 0 } d ? d : "No description";
    public string Url => Follow.HtmlUrl;
    public byte[]? Avatar => Follow.Avatar;
    public string Owner => Follow.Owner;
    public bool WatchReleases => Follow.Watch == GitHubWatch.Releases;
    public bool WatchPrereleases => Follow.Watch == GitHubWatch.Prereleases;
    public bool WatchCommits => Follow.Watch == GitHubWatch.Commits;

    [ObservableProperty] private string _note;
    [ObservableProperty] private bool _isLoading;
    [ObservableProperty] private bool _notify;
    [ObservableProperty] private string _checkedText = "";
    [ObservableProperty] private string _errorText = "";
    [ObservableProperty] private string _watchNote = "";
    [ObservableProperty] private string _latestText = "";
    [ObservableProperty] private IReadOnlyList<MoneyStat> _tiles = [];
    [ObservableProperty] private IReadOnlyList<GitHubReleaseCard> _releases = [];
    [ObservableProperty] private IReadOnlyList<GitHubCommitLine> _commits = [];
    [ObservableProperty] private IReadOnlyList<GitHubTagLine> _tags = [];
    [ObservableProperty] private string _moreText = "";

    public bool HasReleases => Releases.Count > 0;
    public bool HasCommits => Commits.Count > 0;
    public bool HasTags => Tags.Count > 0;
    public bool HasError => ErrorText.Length > 0;
    public bool IsEmpty => Releases.Count == 0 && Commits.Count == 0 && Tags.Count == 0;
    partial void OnReleasesChanged(IReadOnlyList<GitHubReleaseCard> value) { OnPropertyChanged(nameof(HasReleases)); OnPropertyChanged(nameof(IsEmpty)); }
    partial void OnCommitsChanged(IReadOnlyList<GitHubCommitLine> value) { OnPropertyChanged(nameof(HasCommits)); OnPropertyChanged(nameof(IsEmpty)); }
    partial void OnTagsChanged(IReadOnlyList<GitHubTagLine> value) { OnPropertyChanged(nameof(HasTags)); OnPropertyChanged(nameof(IsEmpty)); }
    partial void OnErrorTextChanged(string value) => OnPropertyChanged(nameof(HasError));

    partial void OnNoteChanged(string value)
    {
        _noteTimer.Stop();
        _noteTimer.Start();
    }

    partial void OnNotifyChanged(bool value)
    {
        if (Follow.Notify == value) return;
        Follow.Notify = value;
        _ = _owner.SaveAsync();
    }

    /// <summary>Everything again from what was read of it (after a check, or when what counts changed).</summary>
    public void Refill()
    {
        var f = Follow;
        foreach (var u in GitHubUpdates.Unseen(f)) _newKeys.Add(u.Key);
        var r = f.Repo;
        Notify = f.Notify;
        OnPropertyChanged(nameof(Avatar));
        OnPropertyChanged(nameof(FullName));
        OnPropertyChanged(nameof(Description));
        OnPropertyChanged(nameof(WatchReleases));
        OnPropertyChanged(nameof(WatchPrereleases));
        OnPropertyChanged(nameof(WatchCommits));
        CheckedText = f.CheckedAt is { } at ? "Checked " + Format.Relative(at) : "Not checked yet";
        ErrorText = f.Error;
        WatchNote = f.Watch switch
        {
            GitHubWatch.Prereleases => "Betas, release candidates and nightlies count too.",
            GitHubWatch.Commits => "Every commit to its main branch counts — busy projects have news most days.",
            _ => f.Releases.Count == 0 && f.Tags.Count > 0 ? "It has no releases, so its new tags count." : "New releases count (pre-releases only when it has nothing else)."
        };
        // the latest release is in the tiles; a commit or a tag says itself here
        var latest = GitHubUpdates.Latest(f);
        LatestText = latest == null || latest.IsRelease ? "" : $"Latest {GitHubFollowingSection.KindText(latest.Kind)}: {latest.Title}" + (latest.At is { } la ? " · " + Format.Relative(la) : "");
        var counted = GitHubUpdates.Counted(f);
        var newest = counted.FirstOrDefault();
        var tiles = new List<MoneyStat>
        {
            new("Stars", (r?.Stars ?? 0).ToString("#,0", CultureInfo.CurrentCulture), r == null ? "" : $"{r.Forks:#,0} forks · {r.OpenIssues:#,0} open issues and pull requests"),
            new(newest?.Prerelease == true ? "Latest pre-release" : "Latest release", newest?.Tag ?? "—",
                newest?.PublishedAt is { } pa ? $"{pa.ToString("d MMM yyyy", CultureInfo.CurrentCulture)} · {Format.Relative(pa)}" : f.Tags.Count > 0 ? $"no releases · {f.Tags.Count} tags" : "no releases yet", newest != null ? 1 : 0),
            new("Last push", r?.PushedAt is { } p ? Format.Relative(p) : "—", r == null ? "" : (r.DefaultBranch.Length > 0 ? "branch " + r.DefaultBranch : "") + (r.Archived ? " · archived" : "")),
        };
        if (r != null && (r.Language.Length > 0 || (r.License.Length > 0 && r.License != "NOASSERTION")))
            tiles.Add(new MoneyStat("Language", r.Language.Length > 0 ? r.Language : "—", r.License.Length > 0 && r.License != "NOASSERTION" ? r.License + " licence" : ""));
        Tiles = tiles;
        // releases (the ones that count first, then the rest as they came), notes for the newest
        var shown = f.Releases.Where(x => !x.Draft).OrderByDescending(x => x.PublishedAt ?? DateTime.MinValue).Take(8).ToList();
        if (f.WatchesCommits) shown = shown.Take(3).ToList();
        Releases = shown.Select((x, i) =>
        {
            var (lines, more) = GitHubUpdates.NoteLines(x.Body, i == 0 ? 40 : 14);
            return new GitHubReleaseCard(x, _newKeys.Contains(x.Tag), lines, more || (x.Body.Length == 0 && i >= 5),
                x.Assets.Select(a => new GitHubAssetLine(a.Name, Format.Bytes(a.Size), a.Downloads == 1 ? "1 download" : $"{a.Downloads:#,0} downloads", a.Url))
                    .Where(a => a.Url.Length > 0).Take(12).ToList());
        }).ToList();
        Commits = f.WatchesCommits
            ? f.Commits.Select(c => new GitHubCommitLine(c.Title, string.Join(" · ", new[] { c.Short, c.Author }.Where(x => x.Length > 0)), c.At is { } ca ? Format.Relative(ca) : "",
                c.HtmlUrl.Length > 0 ? c.HtmlUrl : f.HtmlUrl + "/commit/" + c.Sha, _newKeys.Contains(c.Sha))).ToList()
            : [];
        Tags = !f.WatchesCommits && f.Releases.Count == 0
            ? f.Tags.Select(t => new GitHubTagLine(t.Name, t.FoundAt is { } fa ? "seen " + Format.Relative(fa) : "", f.HtmlUrl + "/releases/tag/" + Uri.EscapeDataString(t.Name), _newKeys.Contains("tag:" + t.Name))).ToList()
            : [];
        MoreText = f.Releases.Count >= 10 ? "Older releases on GitHub" : "";
    }

    [RelayCommand] private void OpenOnGitHub() => UiCommands.OpenUrl.Execute(Url);
    [RelayCommand] private void OpenPath(string? path) => UiCommands.OpenUrl.Execute(Url + (path ?? ""));
    [RelayCommand] private void OpenLink(string? url) { if (!string.IsNullOrWhiteSpace(url)) UiCommands.OpenUrl.Execute(url); }
    [RelayCommand] private Task SetWatch(string? watch) => _owner.SetWatchAsync(this, watch ?? GitHubWatch.Releases);
    [RelayCommand] private Task Refresh() => _owner.CheckOneAsync(this);

    public void Stop() => _noteTimer.Stop();
}

/// <summary>
/// GitHub → Following (1.5.3 — asked for: "a tab where i can set tracking to other people projects to track for updates"): other
/// people's projects you follow. Paste a link, type owner/name, pick one of someone's projects, one you starred or a search result;
/// Satchel checks them on a timer and says when a new release (or commit, or tag) comes out, with its notes and download links.
/// </summary>
public sealed partial class GitHubFollowingSection : ObservableObject
{
    private readonly GitHubService _github;
    private readonly ToastService _toasts;
    private readonly WebService _web;

    public GitHubFollowingSection(GitHubService github, ToastService toasts, WebService web)
    {
        _github = github;
        _toasts = toasts;
        _web = web;
    }

    [ObservableProperty] private string _input = "";
    [ObservableProperty] private string _inputError = "";
    [ObservableProperty] private bool _isWorking;
    [ObservableProperty] private IReadOnlyList<GitHubPick> _picks = [];
    [ObservableProperty] private string _picksTitle = "";
    [ObservableProperty] private IReadOnlyList<GitHubFollowRow> _rows = [];
    [ObservableProperty] private IReadOnlyList<GitHubFollowUpdateRow> _updates = [];
    [ObservableProperty] private GitHubFollowDetail? _selected;
    [ObservableProperty] private string _statusText = "";
    [ObservableProperty] private string _countText = "";
    [ObservableProperty] private string _filter = "";
    [ObservableProperty] private int _newCount;
    [ObservableProperty] private bool _notify = true;
    /// <summary>Goes up to put the cursor in the box (Ctrl+N).</summary>
    [ObservableProperty] private int _focusTick;
    private int _total;

    public bool HasPicks => Picks.Count > 0;
    public bool HasRows => _total > 0;
    public bool IsEmpty => _total == 0;
    public bool HasUpdates => Updates.Count > 0;
    public bool HasSelected => Selected != null;
    public bool HasNew => NewCount > 0;
    public bool IsChecking => _github.IsCheckingFollowing;
    /// <summary>"Pick from your stars" needs a connected profile.</summary>
    public bool CanUseStars => _github.Account.IsConnected;
    public string HintText => _github.Account.HasToken
        ? "With your token every project is checked each time — an unchanged one costs GitHub nothing."
        : "Without a token GitHub allows 60 requests an hour (your own repositories use them too), so each project is checked every couple of hours. A token (under Yours) checks them all each time.";

    public int Every
    {
        get => _github.Following.EveryMinutes;
        set
        {
            if (_github.Following.EveryMinutes == value) return;
            _github.Following.EveryMinutes = value;
            OnPropertyChanged();
            _ = _github.SaveFollowingAsync();
            _github.ApplyFollowTimer();
        }
    }

    partial void OnPicksChanged(IReadOnlyList<GitHubPick> value) => OnPropertyChanged(nameof(HasPicks));
    partial void OnUpdatesChanged(IReadOnlyList<GitHubFollowUpdateRow> value) => OnPropertyChanged(nameof(HasUpdates));
    partial void OnNewCountChanged(int value) => OnPropertyChanged(nameof(HasNew));
    partial void OnFilterChanged(string value) => Fill();
    partial void OnInputChanged(string value) => InputError = "";

    partial void OnSelectedChanged(GitHubFollowDetail? oldValue, GitHubFollowDetail? newValue)
    {
        oldValue?.Stop();
        OnPropertyChanged(nameof(HasSelected));
        Fill();
    }

    partial void OnNotifyChanged(bool value)
    {
        if (_github.Following.Notify == value) return;
        _github.Following.Notify = value;
        _ = _github.SaveFollowingAsync();
    }

    public static string KindText(string kind) => kind switch { "prerelease" => "pre-release", "tag" => "tag", "commit" => "commit", _ => "release" };

    public static string WatchText(string watch) => watch switch
    {
        GitHubWatch.Prereleases => "releases and pre-releases",
        GitHubWatch.Commits => "every commit",
        _ => "releases"
    };

    // ----- the list -----

    public void Fill()
    {
        var following = _github.Following;
        var items = following.Items;
        _total = items.Count;
        var q = Filter.Trim();
        var rows = items
            .Where(f => q.Length == 0 || f.FullName.Contains(q, StringComparison.OrdinalIgnoreCase) || (f.Repo?.Description ?? "").Contains(q, StringComparison.OrdinalIgnoreCase)
                        || (f.Repo?.Language ?? "").Contains(q, StringComparison.OrdinalIgnoreCase) || f.Note.Contains(q, StringComparison.OrdinalIgnoreCase))
            .Select(f => new GitHubFollowRow { Follow = f, Latest = GitHubUpdates.Latest(f), NewCount = GitHubUpdates.Unseen(f).Count, IsSelected = ReferenceEquals(Selected?.Follow, f) })
            .OrderByDescending(r => r.IsNew).ThenByDescending(r => r.Latest?.At ?? DateTime.MinValue).ThenBy(r => r.FullName, StringComparer.OrdinalIgnoreCase)
            .ToList();
        Rows = rows;
        NewCount = items.Count(GitHubUpdates.IsNew);
        CountText = rows.Count == items.Count ? (items.Count == 1 ? "1 project" : $"{items.Count:#,0} projects") : $"{rows.Count:#,0} of {items.Count:#,0}";
        // what came out lately, across them all
        Updates = items.SelectMany(f =>
            {
                var unseen = GitHubUpdates.Unseen(f).Select(u => u.Key).ToHashSet(StringComparer.Ordinal);
                return GitHubUpdates.Of(f).Where(u => u.At != null).Take(f.WatchesCommits ? 3 : 4).Select(u => new GitHubFollowUpdateRow(f, u, unseen.Contains(u.Key)));
            })
            .OrderByDescending(u => u.Update.At).Take(30).ToList();
        var rate = _github.Snapshot.RateLimit > 0 && _github.Snapshot.RateRemaining >= 0 ? $" · {_github.Snapshot.RateRemaining:#,0} of {_github.Snapshot.RateLimit:#,0} requests left this hour" : "";
        StatusText = items.Count == 0 ? "" : _github.IsCheckingFollowing ? "Checking the projects you follow…"
            : (following.CheckedAt is { } at ? "Checked " + Format.Relative(at) : "Not checked yet") + rate + (following.LastError.Length > 0 ? " · " + following.LastError : "");
        Notify = following.Notify;
        OnPropertyChanged(nameof(HasRows));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(IsChecking));
        OnPropertyChanged(nameof(CanUseStars));
        OnPropertyChanged(nameof(HintText));
        OnPropertyChanged(nameof(Every));
        Selected?.Refill();
    }

    // ----- following -----

    /// <summary>Follow what's in the box: a project at once; someone's projects or a search to pick from.</summary>
    [RelayCommand]
    private async Task Follow()
    {
        InputError = "";
        var (kind, value) = GitHubUpdates.ReadInput(Input);
        switch (kind)
        {
            case "":
                InputError = Input.Trim().Length == 0 ? "Paste a project's link, type owner/name — or a few words to search GitHub." : "That isn't a link to a project on GitHub.";
                return;
            case "repo":
                await FollowNameAsync(value);
                return;
            case "profile":
                await ShowPicksAsync("profile", value, $"{value}'s projects");
                return;
            default:
                await ShowPicksAsync("search", value, $"On GitHub for “{value}”");
                return;
        }
    }

    [RelayCommand]
    private async Task Pick(GitHubPick? pick)
    {
        if (pick == null) return;
        if (pick.IsFollowed) { await OpenAsync(pick.FullName); return; }
        await FollowNameAsync(pick.FullName);
    }

    [RelayCommand] private Task ShowStars() => ShowPicksAsync("stars", "", "Projects you starred");

    [RelayCommand]
    private void ClosePicks()
    {
        Picks = [];
        PicksTitle = "";
    }

    private async Task ShowPicksAsync(string kind, string value, string title)
    {
        IsWorking = true;
        try
        {
            var (repos, problem) = await _github.FindProjectsAsync(kind, value);
            if (problem != null) { InputError = problem; return; }
            if (repos.Count == 0) { InputError = kind == "stars" ? "You haven't starred any projects yet." : kind == "profile" ? $"{value} has no public projects." : "Nothing found on GitHub."; return; }
            PicksTitle = title;
            Picks = repos.Select(r => new GitHubPick(r, _github.FindFollowed(r.FullName) != null)).ToList();
        }
        finally { IsWorking = false; }
    }

    private async Task FollowNameAsync(string name)
    {
        IsWorking = true;
        try
        {
            var already = _github.FindFollowed(name);
            var (item, problem) = await _github.FollowAsync(name);
            if (problem != null || item == null) { InputError = problem ?? "Couldn't follow it."; return; }
            Input = "";
            if (already != null) _toasts.Info($"You follow {already.FullName} already");
            else
            {
                var latest = GitHubUpdates.Latest(item);
                _toasts.Success($"Following {item.FullName}" + (latest != null ? $" — latest {KindText(latest.Kind)} {latest.Title}" : ""));
            }
            if (HasPicks) Picks = Picks.Select(p => p with { IsFollowed = _github.FindFollowed(p.FullName) != null }).ToList();
            Fill();
            await OpenAsync(item.FullName);
        }
        finally { IsWorking = false; }
    }

    [RelayCommand]
    private async Task Unfollow(object? target)
    {
        var f = target switch { GitHubFollowRow r => r.Follow, GitHubFollowDetail d => d.Follow, GitHubFollow g => g, _ => Selected?.Follow };
        if (f == null) return;
        var index = await _github.UnfollowAsync(f);
        if (index < 0) return;
        if (ReferenceEquals(Selected?.Follow, f)) Selected = null;
        Fill();
        _toasts.Show($"Stopped following {f.FullName}", ToastKind.Info, "Undo", async () =>
        {
            try { await _github.RestoreFollowAsync(f, index); }
            catch (Exception ex) { App.Log("GitHub following: undo", ex); }
        });
    }

    // ----- one project -----

    [RelayCommand]
    private async Task Open(GitHubFollowRow? row)
    {
        if (row != null) await OpenAsync(row.FullName);
    }

    /// <summary>Opens a project you follow; what's new in it counts as seen (it stays marked while it's open).</summary>
    public async Task OpenAsync(string fullName)
    {
        var f = _github.FindFollowed(fullName);
        if (f == null) return;
        var unseen = GitHubUpdates.Unseen(f).Select(u => u.Key).ToList();
        Selected = new GitHubFollowDetail(this, f, unseen);
        if (unseen.Count > 0) await _github.MarkSeenAsync(f);
    }

    [RelayCommand] private void Close() => Selected = null;

    public Task SaveAsync() => _github.SaveFollowingAsync();

    public async Task SaveNoteAsync(GitHubFollow f, string note)
    {
        f.Note = note.Trim().Length == 0 ? "" : note;
        await _github.SaveFollowingAsync();
    }

    public async Task SetWatchAsync(GitHubFollowDetail detail, string watch)
    {
        if (detail.Follow.Watch == watch) return;
        if (!_web.IsAvailable) { _toasts.Info(_web.Enabled ? "You're offline — it's read again by the new rule at the next check" : "Online features are off (Settings → Sidebar & online)"); }
        detail.IsLoading = true;
        try { await _github.SetWatchAsync(detail.Follow, watch); }
        finally { detail.IsLoading = false; }
        detail.Refill();
        Fill();
    }

    /// <summary>Reads one project again now.</summary>
    public async Task CheckOneAsync(GitHubFollowDetail detail)
    {
        if (!_web.IsAvailable) { _toasts.Info(_web.Enabled ? "You're offline" : "Online features are off (Settings → Sidebar & online)"); return; }
        detail.IsLoading = true;
        try
        {
            var changes = await _github.CheckFollowingAsync(quiet: true, only: detail.Follow.FullName);
            if (changes.Count > 0) _toasts.Info(changes[0].Text);
            else if (detail.Follow.Error.Length > 0) _toasts.Warning(detail.Follow.Error);
        }
        finally { detail.IsLoading = false; }
        detail.Refill();
    }

    // ----- all of them -----

    [RelayCommand]
    private async Task CheckNow()
    {
        if (!_web.IsAvailable) { _toasts.Info(_web.Enabled ? "You're offline" : "Online features are off (Settings → Sidebar & online)"); return; }
        if (_github.Following.Items.Count == 0) { FocusTick++; return; }
        var changes = await _github.CheckFollowingAsync(quiet: true, force: true);
        _toasts.Info(changes.Count == 0 ? (_github.Following.LastError.Length > 0 ? _github.Following.LastError : "Nothing new") : changes.Count == 1 ? changes[0].Text : $"{changes.Count} projects have news");
    }

    [RelayCommand] private Task MarkAllSeen() => _github.MarkSeenAsync();
    [RelayCommand] private void SetEvery(string? minutes) => Every = int.TryParse(minutes, out var m) ? m : 60;
    [RelayCommand] private void ClearFilter() => Filter = "";
    [RelayCommand] private void OpenUrl(string? url) { if (!string.IsNullOrWhiteSpace(url)) UiCommands.OpenUrl.Execute(url); }

    /// <summary>An update in "Lately": opens it on GitHub (the project's news counts as seen).</summary>
    [RelayCommand]
    private async Task OpenUpdate(GitHubFollowUpdateRow? row)
    {
        if (row == null) return;
        UiCommands.OpenUrl.Execute(row.Url);
        await _github.MarkSeenAsync(row.Follow);
    }

    /// <summary>Esc: the picks, then the project open, then the filter.</summary>
    public bool OnEscape()
    {
        if (HasPicks) { ClosePicks(); return true; }
        if (Selected != null) { Selected = null; return true; }
        if (Filter.Length > 0) { Filter = ""; return true; }
        return false;
    }

    public void Stop() => Selected?.Stop();
}
