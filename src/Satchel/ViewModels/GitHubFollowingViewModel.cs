using System.Globalization;
using System.IO;
using System.Windows.Input;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Behaviors;
using Satchel.Controls;
using Satchel.Core;
using Satchel.Services;
using Satchel.ViewModels.Dialogs;

namespace Satchel.ViewModels;

// ===== 1.5.3: GitHub → Following — other people's projects, checked for new releases =====

/// <summary>A group to put a project in (1.5.19): in the row's menu and the project's panel. "" = no group, "+" = a new one.</summary>
public sealed class GitHubGroupOption
{
    public required string Name { get; init; }
    public required string Color { get; init; }
    public bool IsOn { get; init; }
    public required ICommand Pick { get; init; }
    public string Label => Name switch { "" => "No group", "+" => "New group…", _ => Name };
    public bool IsNone => Name.Length == 0;
    public bool IsNew => Name == "+";
    public bool IsGroup => !IsNone && !IsNew;
}

/// <summary>2.0.0: a way to snooze a project you follow (or to wake it), in its menu.</summary>
public sealed class GitHubSnoozeOption
{
    /// <summary>"week", "month", "quarter", "release" — "" wakes it.</summary>
    public required string Kind { get; init; }
    public required string Label { get; init; }
    public bool IsOn { get; init; }
    public required ICommand Pick { get; init; }
}

/// <summary>A colour for a group, in its menu.</summary>
public sealed record GitHubColorOption(string Key, string Name, bool IsOn, ICommand Pick);

/// <summary>A chip above the list (1.5.19): a group (or "no group"), or one of your tags. A click shows only those.</summary>
public sealed record GitHubFollowChip(string Kind, string Value, string Label, string Color, int Count, bool IsOn)
{
    public bool IsTag => Kind == "tag";
    public string Text => IsTag ? "#" + Label : Label;
    public string Tip => Kind switch
    {
        "tag" => IsOn ? "Showing the projects tagged #" + Label + " — click to show all" : "Only the projects tagged #" + Label,
        "none" => IsOn ? "Showing the projects in no group — click to show all" : "Only the projects in no group",
        _ => IsOn ? "Showing " + Label + " — click to show all" : "Only " + Label
    };
}

/// <summary>A group in the list of the projects you follow (1.5.19) — or the projects in no group.</summary>
public sealed class GitHubFollowGroupView
{
    public GitHubFollowGroup? Group { get; init; }
    public required IReadOnlyList<GitHubFollowRow> Rows { get; init; }
    /// <summary>With no groups at all the list is one plain list, without a header.</summary>
    public bool ShowHeader { get; init; }
    /// <summary>How many projects are in it (before the filter).</summary>
    public int Total { get; init; }
    public IReadOnlyList<GitHubColorOption> Colors { get; init; } = [];
    public ICommand? Fold { get; init; }
    public ICommand? Rename { get; init; }
    public ICommand? MoveUp { get; init; }
    public ICommand? MoveDown { get; init; }
    public ICommand? Delete { get; init; }

    public bool IsGroup => Group != null;
    public string Name => Group?.Name ?? "Not in a group";
    public string Color => Group?.Color ?? "slate";
    public bool IsCollapsed => ShowHeader && Group?.Collapsed == true;
    public bool ShowRows => !IsCollapsed;
    public int NewCount => Rows.Count(r => r.IsNew);
    public bool HasNew => NewCount > 0;
    public string NewText => NewCount == 1 ? "1 with news" : $"{NewCount} with news";
    public string CountText => Rows.Count == Total ? Total.ToString("#,0", CultureInfo.CurrentCulture) : $"{Rows.Count:#,0} of {Total:#,0}";
    public bool IsEmpty => Rows.Count == 0;
    public string EmptyText => Total == 0 ? "Empty — drag a project here, or pick this group in a project's menu." : "None of them match the filter.";
    public string FoldGlyph => IsCollapsed ? Glyphs.ChevronRight : Glyphs.ChevronDown;
}

/// <summary>A project you follow, in the list.</summary>
public sealed class GitHubFollowRow
{
    public required GitHubFollow Follow { get; init; }
    public GitHubUpdate? Latest { get; init; }
    /// <summary>Updates out since you last looked.</summary>
    public int NewCount { get; init; }
    public bool IsSelected { get; init; }
    /// <summary>The groups to move it to, from its menu (1.5.19).</summary>
    public IReadOnlyList<GitHubGroupOption> GroupOptions { get; init; } = [];
    /// <summary>2.0.0: the ways to snooze it (or wake it), from its menu.</summary>
    public IReadOnlyList<GitHubSnoozeOption> SnoozeOptions { get; init; } = [];
    /// <summary>2.0.0: "You have 1.21 — 4 newer" ("" when you haven't said which you have).</summary>
    public string HaveText { get; init; } = "";
    public bool HasHave => HaveText.Length > 0;
    /// <summary>Newer releases than yours are out.</summary>
    public bool IsBehind { get; init; }
    public string HaveTip { get; init; } = "";

    // ----- 2.0.0: snoozed -----
    public bool IsSnoozed => GitHubUpdates.IsSnoozed(Follow, DateTime.Now);
    /// <summary>"until 14 Dec", "until its next release".</summary>
    public string SnoozeText => IsSnoozed ? GitHubUpdates.SnoozeText(Follow, DateTime.Now)["Snoozed ".Length..] : "";
    /// <summary>"Snoozed until 14 Dec".</summary>
    public string SnoozeLabel => GitHubUpdates.SnoozeText(Follow, DateTime.Now);
    public string SnoozeTip
    {
        get
        {
            if (!IsSnoozed) return "";
            int waiting = GitHubUpdates.Unseen(Follow).Count;
            return GitHubUpdates.SnoozeText(Follow, DateTime.Now) + " — no toasts, and it isn't counted as new"
                   + (waiting == 0 ? "" : waiting == 1 ? " (1 new while it sleeps)" : $" ({waiting} new while it sleeps)");
        }
    }

    /// <summary>Your tags for it (1.5.19).</summary>
    public IReadOnlyList<string> Labels => Follow.Labels;
    public bool HasLabels => Follow.Labels.Count > 0;
    /// <summary>The first line of your note (1.5.19).</summary>
    public string NotePreview => GitHubUpdates.NotePreview(Follow.Note);
    public bool HasNote => NotePreview.Length > 0;
    public string NoteTip => Follow.Note.Trim();

    public string FullName => Follow.FullName;
    public string Owner => Follow.Owner;
    public string Name => Follow.Repo?.Name is { Length: > 0 } n ? n : Follow.Name;
    public byte[]? Avatar => Follow.Avatar;
    public string Description => Follow.IsIssue ? "" : Follow.Repo?.Description ?? "";
    public bool HasDescription => Description.Length > 0;

    // ----- 2.0.0: an issue or a pull request -----
    public bool IsIssue => Follow.IsIssue;
    /// <summary>" #812" after the project's name ("" for a project).</summary>
    public string NumberText => Follow.IsIssue ? $" #{Follow.Number}" : "";
    public string IssueTitle => Follow.Issue?.Title is { Length: > 0 } t ? t : "Not read yet";
    /// <summary>"open", "draft", "merged", "closed" or "declined" (for its colour).</summary>
    public string Status => Follow.Issue?.Status ?? "open";
    public string StatusText => GitHubUpdates.StatusText(Follow.Issue);
    public string StatusTip => GitHubFollowingSection.StatusTip(Follow);
    /// <summary>"pull request · 12 comments · updated 2 hours ago".</summary>
    public string IssueMeta => Follow.Issue is not { } i ? "" : string.Join(" · ", new[]
    {
        i.KindWord, i.CommentCount == 1 ? "1 comment" : i.CommentCount > 0 ? $"{i.CommentCount:#,0} comments" : "no comments",
        i.UpdatedAt is { } u ? "updated " + Format.Relative(u) : ""
    }.Where(s => s.Length > 0));
    /// <summary>For the order of the list: its newest update — an issue's last change when it has none.</summary>
    public DateTime SortAt => Latest?.At ?? Follow.Issue?.UpdatedAt ?? DateTime.MinValue;
    public string Language => Follow.Repo?.Language ?? "";
    public bool HasLanguage => Language.Length > 0;
    public string LanguageColor => GitHubViewModel.LanguageColor(Language);
    public bool HasStars => Follow.Repo is { Stars: > 0 };
    public string StarsText => (Follow.Repo?.Stars ?? 0).ToString("#,0", CultureInfo.CurrentCulture);
    public bool IsNew => NewCount > 0;
    public string NewText => Follow.IsIssue ? GitHubUpdates.IssueNewsText(GitHubUpdates.Unseen(Follow))
        : Latest?.Kind == "commit" ? (NewCount == 1 ? "1 new commit" : $"{NewCount} new commits") : NewCount == 1 ? "new" : $"{NewCount} new";
    /// <summary>The newest release (or commit, or tag) — an issue shows its state instead.</summary>
    public bool HasLatest => Latest != null && !Follow.IsIssue;
    public bool ShowEmptyText => Latest == null && !Follow.IsIssue;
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

    // ----- 2.0.0: "Is it alive?" -----
    /// <summary>"quiet" or "archived" — "" for a project that's alive, and for an issue (the pill's colour).</summary>
    public string AliveState => GitHubAlive.Mark(Follow, DateTime.Now);
    public bool HasMark => AliveState.Length > 0;
    /// <summary>"Quiet for a year", "Archived".</summary>
    public string AliveText => HasMark ? GitHubAlive.StateText(Follow, DateTime.Now) : "";
    public string AliveTip => GitHubAlive.Summary(Follow, DateTime.Now);
}

/// <summary>A line of "Lately": an update of a project you follow (2.0.0: or of an issue or a pull request).</summary>
public sealed record GitHubFollowUpdateRow(GitHubFollow Follow, GitHubUpdate Update, bool IsNew)
{
    /// <summary>"terminal", "terminal #812".</summary>
    public string Project => Follow.ShortName;
    public string FullName => Follow.FullName;
    public byte[]? Avatar => Follow.Avatar;
    public string Owner => Follow.Owner;
    public string Title => Update.Title;
    public string Subtitle => Update.Subtitle;
    public bool HasSubtitle => Update.Subtitle.Length > 0;
    public string KindText => GitHubFollowingSection.KindText(Update.Kind);
    public bool IsPrerelease => Update.Kind == "prerelease";
    /// <summary>The tag (a commit: "commit"; an issue's: "comment", "Merged"…), beside the project's name.</summary>
    public string Headline => Update.Kind switch { "commit" => "commit", "comment" => "comment", _ => Update.Title };
    /// <summary>"release · Its name", a commit's title and who made it, a comment's author and its start, or the issue's title.</summary>
    public string Detail => Update.Kind switch
    {
        "commit" => Update.Title + (Update.Subtitle.Length > 0 ? " · " + Update.Subtitle : ""),
        "comment" => Update.Title + ": " + Update.Subtitle,
        _ when Follow.IsIssue => Update.Subtitle,
        _ => KindText + (Update.Subtitle.Length > 0 ? " · " + Update.Subtitle : "")
    };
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
public sealed record GitHubReleaseCard(GitHubRelease Release, bool IsNew, IReadOnlyList<ReleaseNotes.Line> Lines, bool MoreNotes, IReadOnlyList<GitHubAssetLine> Assets,
    bool IsYours = false, bool Breaking = false)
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

/// <summary>2.0.0: a comment on an issue or a pull request you follow — or what happened to it ("Merged", "Reopened").</summary>
public sealed record GitHubIssueLine(string Title, string Text, string When, string Url, bool IsNew, bool IsEvent)
{
    public bool HasText => Text.Length > 0;
}

/// <summary>A project to pick from: a search result, someone's project or one you starred.</summary>
/// <param name="Known">Read from GitHub (stars, language, the last push) — 2.0.0: not for pasted links and a list's projects.</param>
/// <param name="Section">2.0.0: the list's heading it's under.</param>
/// <param name="Number">2.0.0: an issue's or a pull request's number (0 = the project).</param>
public sealed record GitHubPick(GitHubRepo Repo, bool IsFollowed, bool Known = true, string Section = "", int Number = 0)
{
    public string FullName => Repo.FullName;
    /// <summary>"owner/name", or "owner/name#123".</summary>
    public string Key => Number > 0 ? $"{Repo.FullName}#{Number}" : Repo.FullName;
    public string Owner => Repo.Owner;
    public string Name => Number > 0 ? $"{Repo.Name} #{Number}" : Repo.Name;
    public bool HasSection => Section.Length > 0;
    public string SectionText => Section.Length > 0 ? "under " + Section : "";
    public string Description => Repo.Description;
    public bool HasDescription => Repo.Description.Length > 0;
    public string Language => Repo.Language;
    public bool HasLanguage => Repo.Language.Length > 0;
    public string LanguageColor => GitHubViewModel.LanguageColor(Repo.Language);
    public string StarsText => Repo.Stars.ToString("#,0", CultureInfo.CurrentCulture);
    public string PushedText => Repo.PushedAt is { } p ? "pushed " + Format.Relative(p) : "";
    public bool IsArchived => Repo.Archived;
    /// <summary>2.0.0: nothing pushed for a year or more — "quiet for a year" ("" otherwise).</summary>
    public string QuietText => Repo.Archived || Repo.PushedAt is not { } p || (DateTime.Now - p).TotalDays < GitHubAlive.QuietDays ? ""
        : (int)((DateTime.Now - p).TotalDays / 365.25) is var y && y <= 1 ? "quiet for a year" : $"quiet for {y} years";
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
        // 2.0.0: the version you have — read again from its program when it's opened
        if (GitHubService.ReadHave(follow)) _ = owner.SaveAsync();
        _have = follow.Have;
        _haveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
        _haveTimer.Tick += async (_, _) => await FlushHaveAsync();
        Refill();
    }

    public GitHubFollow Follow { get; }
    public string FullName => Follow.FullName;
    /// <summary>The project's name — an issue's or a pull request's title (2.0.0).</summary>
    public string Heading => Follow.IsIssue ? Follow.Issue?.Title is { Length: > 0 } t ? t : $"#{Follow.Number}" : Follow.FullName;
    /// <summary>The project's description — "microsoft/terminal #812 · pull request by someone · opened 3 Mar 2026" for an issue.</summary>
    // ----- 2.0.0: snoozed -----
    public bool IsSnoozed => GitHubUpdates.IsSnoozed(Follow, DateTime.Now);
    public bool NotSnoozed => !IsSnoozed;
    public string SnoozeText => GitHubUpdates.SnoozeText(Follow, DateTime.Now);
    // ----- 2.0.0: the version you have, and everything since it -----
    /// <summary>The version you have, as typed (saved a moment after typing stops).</summary>
    [ObservableProperty] private string _have;
    /// <summary>"4 releases since yours — the newest is v1.22.3."</summary>
    [ObservableProperty] private string _haveText = "";
    /// <summary>Releases newer than yours are out (and there are notes to read).</summary>
    [ObservableProperty] private bool _canShowSince;
    [ObservableProperty] private string _haveProblem = "";
    /// <summary>"Everything since 1.21" is showing in place of the latest releases.</summary>
    [ObservableProperty] private bool _showingSince;
    [ObservableProperty] private bool _sinceLoading;
    [ObservableProperty] private string _sinceProblem = "";
    [ObservableProperty] private string _sinceSummary = "";
    [ObservableProperty] private IReadOnlyList<GitHubReleaseCard> _sinceReleases = [];
    /// <summary>Pre-releases too (at first: when they're news for it, or yours is one).</summary>
    [ObservableProperty] private bool _sinceWithPre;
    [ObservableProperty] private bool _sinceOldestFirst;
    [ObservableProperty] private bool _hasSincePre;
    /// <summary>Every release read for the page (null: only the ones kept here), and whether that's all of them.</summary>
    private List<GitHubRelease>? _sinceList;
    private bool _sinceAllRead;
    private readonly DispatcherTimer _haveTimer;

    public bool IsHaveTyped => Follow.HaveFrom.Length == 0;
    public bool HasHaveFrom => Follow.HaveFrom.Length > 0;
    /// <summary>"Read from wick.exe" — "… (it isn't there now: the last version read stays)".</summary>
    public string HaveFromText => !HasHaveFrom ? ""
        : $"Read from {Path.GetFileName(Follow.HaveFrom)}" + (File.Exists(Follow.HaveFrom) ? ", each time it's checked" : " — it isn't there now, so the last version read stays");
    public string HaveFromTip => Follow.HaveFrom;
    public bool HasHaveText => HaveText.Length > 0;
    public bool HasHaveProblem => HaveProblem.Length > 0;
    public bool HasSinceProblem => SinceProblem.Length > 0;
    public bool HasSinceReleases => SinceReleases.Count > 0;
    public string SinceTitle => $"Everything since {Follow.Have}";
    public bool ShowingLatest => !ShowingSince;
    partial void OnHaveTextChanged(string value) => OnPropertyChanged(nameof(HasHaveText));
    partial void OnHaveProblemChanged(string value) => OnPropertyChanged(nameof(HasHaveProblem));
    partial void OnSinceProblemChanged(string value) => OnPropertyChanged(nameof(HasSinceProblem));
    partial void OnSinceReleasesChanged(IReadOnlyList<GitHubReleaseCard> value) => OnPropertyChanged(nameof(HasSinceReleases));
    partial void OnShowingSinceChanged(bool value) => OnPropertyChanged(nameof(ShowingLatest));
    partial void OnSinceWithPreChanged(bool value) => FillSince();
    partial void OnSinceOldestFirstChanged(bool value) => FillSince();

    partial void OnHaveChanged(string value)
    {
        HaveProblem = "";
        // what it says changes at once; it's saved (and the list told) when typing stops
        var since = GitHubVersions.Since(Follow.Releases.Count > 0 ? Follow.Releases : Follow.Tags.Select(t => new GitHubRelease { Tag = t.Name }), value,
            Follow.Watch == GitHubWatch.Prereleases, Follow.Releases.Count > 0 ? Follow.Releases.Count < 10 : Follow.Tags.Count < 10);
        HaveText = GitHubVersions.HaveText(since, value, Follow.Releases.Count == 0);
        if (value.Trim() == Follow.Have) { _haveTimer.Stop(); return; }
        _haveTimer.Stop();
        _haveTimer.Start();
    }

    /// <summary>The version typed, now (the pause after typing, or the project closing).</summary>
    public async Task FlushHaveAsync()
    {
        if (!_haveTimer.IsEnabled) return;
        _haveTimer.Stop();
        await _owner.SetHaveAsync(Follow, Have, "");
        Refill();
    }

    /// <summary>Reads the version from the program's file (an .exe) — and again at each check, so it follows your updates.</summary>
    [RelayCommand]
    private async Task PickProgram()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = $"Your copy of {Follow.ShortName} — its version is read from the program",
            Filter = "Programs (*.exe;*.dll)|*.exe;*.dll|All files|*.*"
        };
        if (dialog.ShowDialog() == true) await UseProgramAsync(dialog.FileName);
    }

    /// <summary>The version of the program at <paramref name="path"/> is yours (false when it has none).</summary>
    public async Task<bool> UseProgramAsync(string path)
    {
        var v = GitHubVersions.ProgramVersion(path);
        if (v == null)
        {
            HaveProblem = $"{Path.GetFileName(path)} has no version in it — type yours instead.";
            return false;
        }
        _haveTimer.Stop();
        await _owner.SetHaveAsync(Follow, v, path);
        Refill();
        return true;
    }

    /// <summary>Stops reading it from the program; the version read stays, to type over.</summary>
    [RelayCommand]
    private async Task ForgetProgram()
    {
        await _owner.SetHaveAsync(Follow, Follow.Have, "");
        Refill();
    }

    /// <summary>Every release since yours, with its notes in full — read from GitHub back to yours (what's kept here at once).</summary>
    [RelayCommand]
    private async Task ShowSince()
    {
        await FlushHaveAsync();
        if (GitHubVersions.Parse(Follow.Have) is not { } yours) return;
        _sinceList = null;
        _sinceAllRead = false;
        SinceProblem = "";
        // at first, pre-releases when they're news for it (or yours is one)
        _sinceFilling = true;
        SinceWithPre = Follow.Watch == GitHubWatch.Prereleases || yours.IsPre;
        SinceOldestFirst = false;
        _sinceFilling = false;
        ShowingSince = true;
        FillSince();
        SinceLoading = true;
        var (list, allRead, problem) = await _owner.ReadSinceAsync(Follow, yours);
        SinceLoading = false;
        if (!ShowingSince) return;
        if (list != null)
        {
            _sinceList = list;
            _sinceAllRead = allRead;
        }
        SinceProblem = problem == null ? "" : problem + (list == null ? " — these are the ones kept here (notes for the newest 5)." : " — the rest aren't read.");
        FillSince();
    }

    [RelayCommand]
    private void CloseSince()
    {
        ShowingSince = false;
        SinceReleases = [];
        SinceProblem = SinceSummary = "";
    }

    private bool _sinceFilling;

    /// <summary>The page from what's read (or kept): newest first unless asked, pre-releases when ticked.</summary>
    private void FillSince()
    {
        if (_sinceFilling || !ShowingSince) return;
        var list = _sinceList ?? Follow.Releases;
        bool allRead = _sinceList != null ? _sinceAllRead : Follow.Releases.Count < 10;
        var s = GitHubVersions.Since(list, Follow.Have, SinceWithPre, allRead);
        var shown = SinceOldestFirst ? s.Newer.Reverse().ToList() : s.Newer.ToList();
        SinceReleases = shown.Select(x => Card(x, 600, isYours: false)).ToList();
        HasSincePre = SinceWithPre || s.PreLeftOut > 0;
        int breaking = s.Newer.Count(r => GitHubVersions.MentionsBreaking(r.Body));
        if (s.Yours == null) { SinceSummary = GitHubVersions.HaveText(s, Follow.Have); return; }
        if (s.Newer.Count == 0)
        {
            SinceSummary = SinceLoading ? "Reading its releases from GitHub…"
                : s.PreLeftOut > 0 ? $"Only pre-releases since yours ({s.PreLeftOut}) — tick “Pre-releases too” to read them." : "Nothing since yours.";
            return;
        }
        var bits = new[]
        {
            (s.Complete ? "" : "at least ") + (s.Newer.Count == 1 ? "1 release" : $"{s.Newer.Count} releases") + (shown.Count > 1 ? SinceOldestFirst ? ", oldest first" : ", newest first" : ""),
            breaking == 0 ? "" : breaking == 1 ? "1 speaks of breaking changes" : $"{breaking} speak of breaking changes",
            s.PreLeftOut == 0 ? "" : s.PreLeftOut == 1 ? "1 pre-release left out" : $"{s.PreLeftOut} pre-releases left out",
            SinceLoading ? "reading the rest from GitHub…" : !s.Complete && _sinceList != null ? $"only the newest {list.Count} read" : ""
        };
        var text = string.Join(" · ", bits.Where(x => x.Length > 0));
        SinceSummary = text.Length > 0 ? char.ToUpper(text[0], CultureInfo.CurrentCulture) + text[1..] : "";
    }

    partial void OnSinceLoadingChanged(bool value) => FillSince();

    /// <summary>A release's card: its notes (at most <paramref name="limit"/> lines), its files, "Yours", "breaking changes".</summary>
    private GitHubReleaseCard Card(GitHubRelease x, int limit, bool isYours, bool cutShort = false)
    {
        var (lines, more) = GitHubUpdates.NoteLines(x.Body, limit);
        return new GitHubReleaseCard(x, _newKeys.Contains(x.Tag), lines, more || cutShort,
            x.Assets.Select(a => new GitHubAssetLine(a.Name, Format.Bytes(a.Size), a.Downloads == 1 ? "1 download" : $"{a.Downloads:#,0} downloads", a.Url))
                .Where(a => a.Url.Length > 0).Take(12).ToList(),
            isYours, GitHubVersions.MentionsBreaking(x.Body));
    }

    public string SnoozeRealText => Follow.IsIssue ? "Until it's closed or merged" : "Until its next release";
    public string SnoozeRealTip => Follow.IsIssue
        ? "Quiet until it's closed, merged, opened again or ready for review — comments don't wake it"
        : "Quiet until a release comes out (and that's a toast) — pre-releases, tags and commits don't wake it";

    /// <summary>Snoozes it ("week", "month", "quarter", "release") — or wakes it ("").</summary>
    [RelayCommand]
    private Task Snooze(string? kind) => _owner.SnoozeAsync(Follow, kind ?? "");

    public string Description => Follow.IsIssue ? IssueLine()
        : Follow.Repo == null ? "Not read from GitHub yet — it's read at the next check."
        : Follow.Repo.Description is { Length: > 0 } d ? d : "No description";
    /// <summary>2.0.0: "C# · MIT licence · on GitHub since 2019" — a project's language and licence (they were a tile before).</summary>
    public string Identity => Follow.IsIssue || Follow.Repo is not { } r ? "" : string.Join(" · ", new[]
    {
        r.Language, r.License.Length > 0 && r.License != "NOASSERTION" ? r.License + " licence" : "",
        r.CreatedAt is { } c ? "on GitHub since " + c.Year.ToString(CultureInfo.InvariantCulture) : ""
    }.Where(s => s.Length > 0));
    public string Url => Follow.HtmlUrl;

    // ----- 2.0.0: "Is it alive?" -----
    /// <summary>"active", "slowing", "quiet" or "archived" (the pill's colour; "" for an issue).</summary>
    [ObservableProperty] private string _aliveState = "";
    /// <summary>"Active", "Slowing down", "Quiet for a year", "Archived".</summary>
    [ObservableProperty] private string _aliveText = "";
    /// <summary>Why: "The last commit 3 days ago; 12 releases in the last year; most new issues get a reply."</summary>
    [ObservableProperty] private string _aliveSummary = "";
    /// <summary>Commits a week over the last year (GitHub's count).</summary>
    [ObservableProperty] private IReadOnlyList<ChartPoint> _commitWeeks = [];
    [ObservableProperty] private string _commitWeeksText = "";
    public bool HasAlive => AliveText.Length > 0 || AliveSummary.Length > 0;
    public bool HasAliveText => AliveText.Length > 0;
    public bool HasCommitWeeks => CommitWeeks.Count > 0;
    public string AliveTip => "Active: a commit or a release in the last half year · Slowing down: none for half a year · Quiet: none for a year";
    partial void OnAliveTextChanged(string value) { OnPropertyChanged(nameof(HasAlive)); OnPropertyChanged(nameof(HasAliveText)); }
    partial void OnAliveSummaryChanged(string value) => OnPropertyChanged(nameof(HasAlive));
    partial void OnCommitWeeksChanged(IReadOnlyList<ChartPoint> value) => OnPropertyChanged(nameof(HasCommitWeeks));

    // ----- 2.0.0: an issue or a pull request -----
    public bool IsIssue => Follow.IsIssue;
    public bool IsProject => !Follow.IsIssue;
    public string Status => Follow.Issue?.Status ?? "open";
    public string StatusText => GitHubUpdates.StatusText(Follow.Issue);
    public string StatusTip => GitHubFollowingSection.StatusTip(Follow);
    /// <summary>GitHub's labels on it: "bug · help wanted".</summary>
    public string IssueLabels => Follow.Issue is { Labels.Count: > 0 } i ? string.Join(" · ", i.Labels) : "";
    public bool HasIssueLabels => IssueLabels.Length > 0;
    /// <summary>You don't follow its project: "Follow the project too".</summary>
    public bool CanFollowProject => Follow.IsIssue && !_owner.FollowsProject(Follow.FullName);
    /// <summary>You follow its project: a link opens it here.</summary>
    public bool ProjectFollowed => Follow.IsIssue && _owner.FollowsProject(Follow.FullName);
    public string ProjectName => Follow.FullName;
    [ObservableProperty] private IReadOnlyList<GitHubIssueLine> _timeline = [];
    public bool HasTimeline => Timeline.Count > 0;
    /// <summary>An issue with no comments yet (its timeline shows how it started).</summary>
    public bool NoTimeline => Follow.IsIssue && (Follow.Issue?.Comments.Count ?? 0) == 0;
    partial void OnTimelineChanged(IReadOnlyList<GitHubIssueLine> value) { OnPropertyChanged(nameof(HasTimeline)); OnPropertyChanged(nameof(NoTimeline)); }

    private string IssueLine()
    {
        var i = Follow.Issue;
        return string.Join(" · ", new[]
        {
            $"{Follow.FullName} #{Follow.Number}",
            i == null ? "" : i.Author.Length > 0 ? $"{i.KindWord} by {i.Author}" : i.KindWord,
            i?.CreatedAt is { } c ? "opened " + c.ToString("d MMM yyyy", CultureInfo.CurrentCulture) : ""
        }.Where(s => s.Length > 0));
    }
    public byte[]? Avatar => Follow.Avatar;
    public string Owner => Follow.Owner;
    public bool WatchReleases => Follow.Watch == GitHubWatch.Releases;
    public bool WatchPrereleases => Follow.Watch == GitHubWatch.Prereleases;
    public bool WatchCommits => Follow.Watch == GitHubWatch.Commits;

    [ObservableProperty] private string _note;
    /// <summary>Goes up to put the cursor in the note (the row menu's "Note…", 1.5.19).</summary>
    [ObservableProperty] private int _noteFocusTick;
    /// <summary>Its tags (1.5.19).</summary>
    [ObservableProperty] private IReadOnlyList<string> _labels = [];
    /// <summary>The groups to pick from, with "no group" and a new one (1.5.19).</summary>
    [ObservableProperty] private IReadOnlyList<GitHubGroupOption> _groupOptions = [];
    /// <summary>Tags typed to add (Enter).</summary>
    [ObservableProperty] private string _newLabel = "";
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
    public bool HasLabels => Labels.Count > 0;
    public bool HasError => ErrorText.Length > 0;
    public bool IsEmpty => !Follow.IsIssue && Releases.Count == 0 && Commits.Count == 0 && Tags.Count == 0;
    partial void OnLabelsChanged(IReadOnlyList<string> value) => OnPropertyChanged(nameof(HasLabels));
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
        if (!Labels.SequenceEqual(f.Labels)) Labels = f.Labels.ToList();
        GroupOptions = _owner.GroupOptionsFor(f);
        OnPropertyChanged(nameof(Avatar));
        OnPropertyChanged(nameof(FullName));
        OnPropertyChanged(nameof(Heading));
        OnPropertyChanged(nameof(Description));
        OnPropertyChanged(nameof(WatchReleases));
        OnPropertyChanged(nameof(WatchPrereleases));
        OnPropertyChanged(nameof(WatchCommits));
        OnPropertyChanged(nameof(IsSnoozed));
        OnPropertyChanged(nameof(NotSnoozed));
        OnPropertyChanged(nameof(SnoozeText));
        CheckedText = f.CheckedAt is { } at ? "Checked " + Format.Relative(at) : "Not checked yet";
        ErrorText = f.Error;
        OnPropertyChanged(nameof(Identity));
        if (f.IsIssue)
        {
            AliveState = AliveText = AliveSummary = CommitWeeksText = "";
            CommitWeeks = [];
            RefillIssue();
            return;
        }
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
        // 2.0.0, "Is it alive?": its newest commit (its last push until that's read), its latest release and releases a year, its
        // stars lately, its open issues and how they're answered
        var now = DateTime.Now;
        var h = f.Health;
        var tiles = new List<MoneyStat>();
        if (h?.LastCommitAt is { } lc)
            tiles.Add(new MoneyStat("Last commit", Format.Relative(lc), string.Join(" · ", new[] { h.LastCommitBy, r is { DefaultBranch.Length: > 0 } ? "on " + r.DefaultBranch : "" }.Where(s => s.Length > 0))));
        else if (h is { NoCommits: true, CheckedAt: not null })
            tiles.Add(new MoneyStat("Last commit", "none", "its main branch is empty"));
        else
            tiles.Add(new MoneyStat("Last push", r?.PushedAt is { } p ? Format.Relative(p) : "—", r is { DefaultBranch.Length: > 0 } ? "branch " + r.DefaultBranch : ""));
        tiles.Add(new MoneyStat(newest?.Prerelease == true ? "Latest pre-release" : "Latest release", newest?.Tag ?? "—",
            newest?.PublishedAt is { } pa ? $"{pa.ToString("d MMM yyyy", CultureInfo.CurrentCulture)} · {Format.Relative(pa)}" : f.Tags.Count > 0 ? $"no releases · {f.Tags.Count} tags" : "no releases yet", newest != null ? 1 : 0));
        if (GitHubAlive.ReleasesAYear(f, now) is { } ry) tiles.Add(new MoneyStat("Releases a year", ry.Value, ry.Caption));
        tiles.Add(new MoneyStat("Stars", (r?.Stars ?? 0).ToString("#,0", CultureInfo.CurrentCulture),
            string.Join(" · ", new[] { GitHubAlive.StarsText(f, now), r == null ? "" : r.Forks == 1 ? "1 fork" : $"{r.Forks:#,0} forks" }.Where(s => s.Length > 0))));
        var (issuesLabel, issuesValue, issuesCaption) = GitHubAlive.IssuesTile(f);
        tiles.Add(new MoneyStat(issuesLabel, issuesValue, issuesCaption));
        if (GitHubAlive.AnswersTile(f) is { } answered) tiles.Add(new MoneyStat("Issues answered", answered.Value, answered.Caption));
        Tiles = tiles;
        bool reading = _owner.IsReadingHealth(f) && h?.CheckedAt == null;
        AliveState = GitHubAlive.State(f, now);
        AliveText = GitHubAlive.StateText(f, now);
        AliveSummary = reading ? "Reading how lively it is…" : GitHubAlive.Summary(f, now);
        CommitWeeksText = reading ? "" : GitHubAlive.CommitWeeksText(h);
        CommitWeeks = !reading && h is { Weeks.Count: > 0 } && h.Weeks.Sum() > 0
            ? GitHubAlive.CommitWeeks(h).Select(w => new ChartPoint(w.Start.ToString("d MMM", CultureInfo.CurrentCulture), w.Count,
                "Week of " + w.Start.ToString("d MMM yyyy", CultureInfo.CurrentCulture))).ToList()
            : [];
        // releases (the ones that count first, then the rest as they came), notes for the newest; 2.0.0: the one you have says so
        var shown = f.Releases.Where(x => !x.Draft).OrderByDescending(x => x.PublishedAt ?? DateTime.MinValue).Take(8).ToList();
        if (f.WatchesCommits) shown = shown.Take(3).ToList();
        var since = GitHubVersions.Since(f);
        Releases = shown.Select((x, i) => Card(x, i == 0 ? 40 : 14, ReferenceEquals(x, since.Match), cutShort: x.Body.Length == 0 && i >= 5)).ToList();
        // 2.0.0: the version you have — and what's out since it
        if (Have.Trim() != f.Have) Have = f.Have;
        HaveText = GitHubVersions.HaveText(since, f.Have, f.Releases.Count == 0);
        CanShowSince = f.Releases.Count > 0 && since.Yours != null && (since.IsBehind || since.PreLeftOut > 0);
        foreach (var name in new[] { nameof(IsHaveTyped), nameof(HasHaveFrom), nameof(HaveFromText), nameof(HaveFromTip), nameof(SinceTitle) }) OnPropertyChanged(name);
        if (ShowingSince && (since.Yours == null || !CanShowSince)) CloseSince();
        else if (ShowingSince) FillSince();
        Commits = f.WatchesCommits
            ? f.Commits.Select(c => new GitHubCommitLine(c.Title, string.Join(" · ", new[] { c.Short, c.Author }.Where(x => x.Length > 0)), c.At is { } ca ? Format.Relative(ca) : "",
                c.HtmlUrl.Length > 0 ? c.HtmlUrl : f.HtmlUrl + "/commit/" + c.Sha, _newKeys.Contains(c.Sha))).ToList()
            : [];
        Tags = !f.WatchesCommits && f.Releases.Count == 0
            ? f.Tags.Select(t => new GitHubTagLine(t.Name, t.FoundAt is { } fa ? "seen " + Format.Relative(fa) : "", f.HtmlUrl + "/releases/tag/" + Uri.EscapeDataString(t.Name), _newKeys.Contains("tag:" + t.Name))).ToList()
            : [];
        MoreText = f.Releases.Count >= 10 ? "Older releases on GitHub" : "";
    }

    /// <summary>2.0.0: an issue or a pull request — its state, comments, what happened to it.</summary>
    private void RefillIssue()
    {
        var f = Follow;
        var i = f.Issue;
        foreach (var name in new[] { nameof(Status), nameof(StatusText), nameof(StatusTip), nameof(IssueLabels), nameof(HasIssueLabels), nameof(CanFollowProject), nameof(ProjectFollowed), nameof(ProjectName), nameof(IsEmpty) })
            OnPropertyChanged(name);
        WatchNote = i?.IsPull == true
            ? "Merging or closing it counts, reopening, being marked ready for review — and every new comment."
            : "Closing it counts, reopening — and every new comment.";
        LatestText = "";
        var newest = i?.Comments.FirstOrDefault();
        var done = i?.MergedAt ?? i?.ClosedAt;
        Tiles = i == null ? [] :
        [
            new("State", GitHubUpdates.StatusText(i), i.IsOpen
                ? i.CreatedAt is { } c ? "open since " + c.ToString("d MMM yyyy", CultureInfo.CurrentCulture) : ""
                : done is { } d ? $"{d.ToString("d MMM yyyy", CultureInfo.CurrentCulture)} · {Format.Relative(d)}" : "", i.IsOpen ? 0 : 1),
            new("Comments", i.CommentCount.ToString("#,0", CultureInfo.CurrentCulture), newest?.At is { } na ? $"the last {Format.Relative(na)}" + (newest.Author.Length > 0 ? " · " + newest.Author : "") : "none yet"),
            new("Last change", i.UpdatedAt is { } u ? Format.Relative(u) : "—", i.UpdatedAt is { } u2 ? u2.ToString("d MMM yyyy, HH:mm", CultureInfo.CurrentCulture) : "")
        ];
        // its comments and what happened to it, newest first ("new" stays on while it's open)
        Timeline = GitHubUpdates.Of(f).Select(u => new GitHubIssueLine(u.Title, u.Kind == "comment" ? u.Subtitle : "", u.At is { } at ? Format.Relative(at) : "", u.Url,
            _newKeys.Contains(u.Key), u.Kind != "comment")).ToList();
        Releases = [];
        Commits = [];
        Tags = [];
        MoreText = "";
    }

    [RelayCommand] private void OpenOnGitHub() => UiCommands.OpenUrl.Execute(Url);
    [RelayCommand] private void OpenPath(string? path) => UiCommands.OpenUrl.Execute(Follow.ProjectUrl + (path ?? ""));
    /// <summary>2.0.0: follow the project of the issue too (it stays open here).</summary>
    [RelayCommand] private Task FollowProject() => _owner.FollowProjectOfAsync(this);
    /// <summary>2.0.0: the project of the issue, opened here (you follow it).</summary>
    [RelayCommand] private Task ShowProject() => _owner.OpenAsync(Follow.FullName);
    [RelayCommand] private void OpenLink(string? url) { if (!string.IsNullOrWhiteSpace(url)) UiCommands.OpenUrl.Execute(url); }
    [RelayCommand] private Task SetWatch(string? watch) => _owner.SetWatchAsync(this, watch ?? GitHubWatch.Releases);
    [RelayCommand] private Task Refresh() => _owner.CheckOneAsync(this);

    /// <summary>The tags typed in the box join its tags (1.5.19).</summary>
    [RelayCommand]
    private async Task AddLabel()
    {
        var add = GitHubUpdates.SplitLabels(NewLabel);
        NewLabel = "";
        if (add.Count > 0) await _owner.SetLabelsAsync(Follow, Follow.Labels.Concat(add));
    }

    [RelayCommand]
    private async Task RemoveLabel(string? label)
    {
        if (string.IsNullOrEmpty(label)) return;
        await _owner.SetLabelsAsync(Follow, Follow.Labels.Where(t => !string.Equals(t, label, StringComparison.CurrentCultureIgnoreCase)));
    }

    /// <summary>Its tags, ticked among every tag you use.</summary>
    [RelayCommand] private Task EditTags() => _owner.EditTagsAsync(Follow);

    /// <summary>The note now, without waiting for the pause after typing (closing the project, say).</summary>
    public async Task FlushNoteAsync()
    {
        if (!_noteTimer.IsEnabled) return;
        _noteTimer.Stop();
        await _owner.SaveNoteAsync(Follow, Note);
    }

    public void Stop()
    {
        // a note typed a moment ago isn't lost when the project closes (nor the version you have)
        if (_noteTimer.IsEnabled) _ = FlushNoteAsync();
        _noteTimer.Stop();
        if (_haveTimer.IsEnabled) _ = FlushHaveAsync();
        _haveTimer.Stop();
    }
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
    private readonly DialogService _dialogs;

    public GitHubFollowingSection(GitHubService github, ToastService toasts, WebService web, DialogService dialogs)
    {
        _github = github;
        _toasts = toasts;
        _web = web;
        _dialogs = dialogs;
    }

    [ObservableProperty] private string _input = "";
    [ObservableProperty] private string _inputError = "";
    [ObservableProperty] private bool _isWorking;
    [ObservableProperty] private IReadOnlyList<GitHubPick> _picks = [];
    [ObservableProperty] private string _picksTitle = "";
    /// <summary>Where the picks came from: "search", "profile", "stars" — 2.0.0: "paste" (links pasted), "list" (an awesome list).</summary>
    [ObservableProperty] private string _picksKind = "";
    /// <summary>2.0.0: finds in a long list of picks (a name, a word, a heading).</summary>
    [ObservableProperty] private string _picksFilter = "";
    /// <summary>The picks the filter finds — at most <see cref="MostShownPicks"/>.</summary>
    [ObservableProperty] private IReadOnlyList<GitHubPick> _shownPicks = [];
    /// <summary>2.0.0: the list the picks came from.</summary>
    private GitHubListAddress? _list;
    public const int MostShownPicks = 100;
    /// <summary>2.0.0: following more than this many at once asks first.</summary>
    public const int ManyAsk = 20;
    [ObservableProperty] private IReadOnlyList<GitHubFollowRow> _rows = [];
    /// <summary>The list in its groups (1.5.19); one plain section while there are no groups.</summary>
    [ObservableProperty] private IReadOnlyList<GitHubFollowGroupView> _sections = [];
    /// <summary>The groups and tags to show only some by (1.5.19).</summary>
    [ObservableProperty] private IReadOnlyList<GitHubFollowChip> _chips = [];
    /// <summary>Only one group: null = every group, "" = the projects in no group.</summary>
    [ObservableProperty] private string? _groupFilter;
    /// <summary>Only the projects with this tag (null = any).</summary>
    [ObservableProperty] private string? _tagFilter;
    /// <summary>"Lately", or "Lately · Tools" while a chip is on.</summary>
    [ObservableProperty] private string _latelyTitle = "Lately";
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
    /// <summary>2.0.0: many to follow at once — pasted links, a list or a file.</summary>
    public bool IsBatch => PicksKind is "paste" or "list" or "file";
    public bool ShowPicksFilter => IsBatch && Picks.Count > 8;
    /// <summary>Not followed yet, of the ones the filter finds.</summary>
    public int ToFollowCount => MatchingPicks().Count(p => !p.IsFollowed);
    public bool CanFollowAll => IsBatch && ToFollowCount > 0;
    public string FollowAllText => ToFollowCount == 1 ? "Follow it" : PicksFilter.Trim().Length > 0 ? $"Follow these {ToFollowCount:#,0}" : $"Follow all {ToFollowCount:#,0}";
    public string PicksCountText
    {
        get
        {
            if (!IsBatch) return "";
            var matching = MatchingPicks().Count();
            int followed = Picks.Count(p => p.IsFollowed);
            var parts = new List<string>
            {
                PicksFilter.Trim().Length > 0 ? $"{matching:#,0} of {Picks.Count:#,0} found"
                : PicksKind == "list" ? (Picks.Count == 1 ? "1 project" : $"{Picks.Count:#,0} projects") : $"{Picks.Count:#,0} found"
            };
            if (matching > ShownPicks.Count) parts.Add($"the first {ShownPicks.Count:#,0} shown — find to narrow it");
            if (followed > 0) parts.Add($"you follow {followed:#,0} already");
            return string.Join(" · ", parts);
        }
    }
    /// <summary>2.0.0: the awesome list itself can be followed too (its README's project).</summary>
    public bool CanFollowList => PicksKind == "list" && _list is { IsReadme: true } l && _github.FindFollowed(l.FullName) == null;
    public string FollowListText => _list == null ? "" : $"Follow {_list.Name} itself";
    public bool HasRows => _total > 0;
    public bool IsEmpty => _total == 0;
    public bool HasChips => Chips.Count > 0;
    public bool IsChipOn => GroupFilter != null || TagFilter != null;
    /// <summary>Nothing matches the filter or the chips (1.5.19).</summary>
    public bool NoMatches => _total > 0 && Rows.Count == 0;
    public bool HasUpdates => Updates.Count > 0;
    public bool HasSelected => Selected != null;
    public bool HasNew => NewCount > 0;
    public bool IsChecking => _github.IsCheckingFollowing;
    /// <summary>"Pick from your stars" needs a connected profile.</summary>
    public bool CanUseStars => _github.Account.IsConnected;
    public string HintText => _github.HasFollowToken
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

    partial void OnPicksChanged(IReadOnlyList<GitHubPick> value) => PicksChanged();
    partial void OnPicksFilterChanged(string value) => PicksChanged();
    partial void OnPicksKindChanged(string value) => PicksChanged();

    private void PicksChanged()
    {
        ShownPicks = MatchingPicks().Take(MostShownPicks).ToList();
        OnPropertyChanged(nameof(HasPicks));
        OnPropertyChanged(nameof(IsBatch));
        OnPropertyChanged(nameof(ShowPicksFilter));
        OnPropertyChanged(nameof(ToFollowCount));
        OnPropertyChanged(nameof(CanFollowAll));
        OnPropertyChanged(nameof(FollowAllText));
        OnPropertyChanged(nameof(PicksCountText));
        OnPropertyChanged(nameof(CanFollowList));
        OnPropertyChanged(nameof(FollowListText));
    }

    /// <summary>The picks the filter finds: every word in the name, what the list says of it or its heading.</summary>
    private IEnumerable<GitHubPick> MatchingPicks()
    {
        var words = PicksFilter.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return words.Length == 0 ? Picks : Picks.Where(p => words.All(w => p.Key.Contains(w, StringComparison.CurrentCultureIgnoreCase)
            || p.Description.Contains(w, StringComparison.CurrentCultureIgnoreCase) || p.Section.Contains(w, StringComparison.CurrentCultureIgnoreCase)));
    }

    /// <summary>Which picks you follow now.</summary>
    private void RefreshPicks()
    {
        if (HasPicks) Picks = Picks.Select(p => p with { IsFollowed = _github.FindFollowedKey(p.Key) != null }).ToList();
    }
    partial void OnUpdatesChanged(IReadOnlyList<GitHubFollowUpdateRow> value) => OnPropertyChanged(nameof(HasUpdates));
    partial void OnNewCountChanged(int value) => OnPropertyChanged(nameof(HasNew));
    partial void OnFilterChanged(string value) => Fill();
    partial void OnGroupFilterChanged(string? value) { if (!_quietChips) Fill(); }
    partial void OnTagFilterChanged(string? value) { if (!_quietChips) Fill(); }

    /// <summary>Set while a chip changes without filling the list again (Fill itself, renames).</summary>
    private bool _quietChips;

    private void SetChipsQuietly(string? group, string? tag)
    {
        _quietChips = true;
        try { GroupFilter = group; TagFilter = tag; }
        finally { _quietChips = false; }
    }
    partial void OnChipsChanged(IReadOnlyList<GitHubFollowChip> value) => OnPropertyChanged(nameof(HasChips));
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

    public static string KindText(string kind) => kind switch
    {
        "prerelease" => "pre-release", "tag" => "tag", "commit" => "commit",
        // 2.0.0: an issue's or a pull request's
        "comment" => "comment", "merged" => "merge", "closed" or "declined" => "closing", "reopened" => "reopening", "ready" => "change",
        _ => "release"
    };

    /// <summary>2.0.0: an issue's state with when: "Merged 2 days ago", "Open since 3 Mar 2026".</summary>
    public static string StatusTip(GitHubFollow f)
    {
        if (f.Issue is not { } i) return "Not read yet";
        var text = GitHubUpdates.StatusText(i);
        if (i.IsOpen) return i.CreatedAt is { } c ? $"{text} since {c.ToString("d MMM yyyy", CultureInfo.CurrentCulture)}" : text;
        return (i.MergedAt ?? i.ClosedAt) is { } d ? $"{text} {Format.Relative(d)}" : text;
    }

    /// <summary>"microsoft/terminal", "microsoft/terminal #812" — in toasts and dialogs.</summary>
    private static string Shown(GitHubFollow f) => f.IsIssue ? $"{f.FullName} #{f.Number}" : f.FullName;

    /// <summary>You follow the project itself (2.0.0: an issue's panel offers to follow it).</summary>
    public bool FollowsProject(string fullName) => _github.FindFollowed(fullName) != null;

    public static string WatchText(string watch) => watch switch
    {
        GitHubWatch.Prereleases => "releases and pre-releases",
        GitHubWatch.Commits => "every commit",
        _ => "releases"
    };

    // ----- the list -----

    private static bool Same(string? a, string? b) => string.Equals(a ?? "", b ?? "", StringComparison.CurrentCultureIgnoreCase);

    private static bool HasLabel(GitHubFollow f, string label) => f.Labels.Any(t => Same(t, label));

    /// <summary>The text filter: name, description, language, your note, its group and tags ("#cli" looks at the tags only).</summary>
    private static bool Matches(GitHubFollow f, string q)
    {
        if (q.Length == 0) return true;
        if (q.Length > 1 && q[0] == '#')
        {
            var tag = q[1..].Trim();
            // 2.0.0: "#812" finds the issue or pull request too
            return tag.Length == 0 || f.Labels.Any(t => t.Contains(tag, StringComparison.CurrentCultureIgnoreCase))
                   || (f.IsIssue && int.TryParse(tag, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n == f.Number);
        }
        if (f.Issue is { } i && (i.Title.Contains(q, StringComparison.CurrentCultureIgnoreCase) || i.Author.Contains(q, StringComparison.OrdinalIgnoreCase)
                                 || i.Labels.Any(l => l.Contains(q, StringComparison.CurrentCultureIgnoreCase))))
            return true;
        // 2.0.0: "quiet", "archived", "active", "slowing"
        if (q.Length >= 4 && GitHubAlive.StateText(f, DateTime.Now).Contains(q, StringComparison.CurrentCultureIgnoreCase)) return true;
        return f.FullName.Contains(q, StringComparison.OrdinalIgnoreCase) || (f.Repo?.Description ?? "").Contains(q, StringComparison.OrdinalIgnoreCase)
               || (f.Repo?.Language ?? "").Contains(q, StringComparison.OrdinalIgnoreCase) || f.Note.Contains(q, StringComparison.CurrentCultureIgnoreCase)
               || f.Group.Contains(q, StringComparison.CurrentCultureIgnoreCase) || f.Labels.Any(t => t.Contains(q, StringComparison.CurrentCultureIgnoreCase));
    }

    /// <summary>What the chips let through: one group (or none), one tag.</summary>
    private bool PassesChips(GitHubFollow f) =>
        (GroupFilter == null || Same(f.Group, GroupFilter)) && (TagFilter == null || HasLabel(f, TagFilter));

    public void Fill()
    {
        var following = _github.Following;
        var items = following.Items;
        _total = items.Count;
        // a chip for a group or a tag that's gone lets go (quietly, so this doesn't fill again)
        var groupGone = GroupFilter != null
            && (GroupFilter.Length > 0 ? _github.FindGroup(GroupFilter) == null : following.Groups.Count == 0 || items.All(f => f.Group.Length > 0));
        var tagGone = TagFilter != null && !items.Any(f => HasLabel(f, TagFilter));
        if (groupGone || tagGone) SetChipsQuietly(groupGone ? null : GroupFilter, tagGone ? null : TagFilter);

        var chipped = items.Where(PassesChips).ToList();
        var q = Filter.Trim();
        var now = DateTime.Now;
        var rows = chipped.Where(f => Matches(f, q))
            .Select(f =>
            {
                // 2.0.0: the version you have, and how far behind it is
                var since = f.IsIssue || f.Have.Length == 0 ? null : GitHubVersions.Since(f);
                return new GitHubFollowRow
                {
                    // 2.0.0: a snoozed one's news don't count as new
                    Follow = f, Latest = GitHubUpdates.Latest(f), NewCount = GitHubUpdates.NewsCount(f, now), IsSelected = ReferenceEquals(Selected?.Follow, f),
                    GroupOptions = GroupOptionsFor(f), SnoozeOptions = SnoozeOptionsFor(f),
                    HaveText = since == null ? "" : GitHubVersions.RowText(since, f.Have), IsBehind = since?.IsBehind == true,
                    HaveTip = since == null ? "" : GitHubVersions.HaveText(since, f.Have, f.Releases.Count == 0)
                };
            })
            .OrderByDescending(r => r.IsNew).ThenByDescending(r => r.SortAt).ThenBy(r => r.Follow.Key, StringComparer.OrdinalIgnoreCase)
            .ToList();
        Rows = rows;

        // 1.5.19: in their groups (in the groups' order), then the ones in no group
        var sections = new List<GitHubFollowGroupView>();
        if (following.Groups.Count == 0)
            sections.Add(new GitHubFollowGroupView { Rows = rows, Total = items.Count });
        else
        {
            bool narrowed = q.Length > 0 || TagFilter != null;
            foreach (var g in following.Groups)
            {
                if (GroupFilter != null && !(GroupFilter.Length > 0 && Same(g.Name, GroupFilter))) continue;
                var members = rows.Where(r => Same(r.Follow.Group, g.Name)).ToList();
                // while a filter narrows the list a group with no match is left out; otherwise an empty group shows, to drag into
                if (members.Count == 0 && narrowed) continue;
                sections.Add(SectionFor(g, members, items.Count(f => Same(f.Group, g.Name))));
            }
            if (GroupFilter is null or "")
            {
                var loose = rows.Where(r => r.Follow.Group.Length == 0).ToList();
                if (loose.Count > 0) sections.Add(SectionFor(null, loose, items.Count(f => f.Group.Length == 0)));
            }
        }
        Sections = sections;
        Chips = BuildChips(items);

        NewCount = items.Count(f => GitHubUpdates.HasNews(f, now));
        CountText = rows.Count == items.Count ? GitHubUpdates.CountText(items) : $"{rows.Count:#,0} of {items.Count:#,0}";
        // what came out lately, across them all (the ones the chips show; a snoozed one's aren't marked new)
        Updates = chipped.SelectMany(f =>
            {
                var unseen = GitHubUpdates.IsSnoozed(f, now) ? new HashSet<string>() : GitHubUpdates.Unseen(f).Select(u => u.Key).ToHashSet(StringComparer.Ordinal);
                // (an issue's start isn't news)
                return GitHubUpdates.Of(f).Where(u => u.At != null && u.Kind != "opened").Take(f.WatchesCommits ? 3 : 4).Select(u => new GitHubFollowUpdateRow(f, u, unseen.Contains(u.Key)));
            })
            .OrderByDescending(u => u.Update.At).Take(30).ToList();
        LatelyTitle = string.Join(" · ", new[]
        {
            "Lately", GroupFilter == null ? "" : GroupFilter.Length == 0 ? "no group" : _github.FindGroup(GroupFilter)?.Name ?? GroupFilter,
            TagFilter == null ? "" : "#" + TagFilter
        }.Where(s => s.Length > 0));
        OnPropertyChanged(nameof(IsChipOn));
        OnPropertyChanged(nameof(NoMatches));
        // 2.0.0: the limit of the token these are read with (each account has its own)
        var r = _github.FollowRate;
        var rate = r.Limit > 0 && r.Remaining >= 0 ? $" · {r.Remaining:#,0} of {r.Limit:#,0} requests left this hour" : "";
        StatusText = items.Count == 0 ? "" : _github.IsCheckingFollowing ? (items.All(f => !f.IsIssue) ? "Checking the projects you follow…" : "Checking what you follow…")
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
        // 2.0.0: several links at once — listed, to follow all of them or some
        var many = GitHubUpdates.ReadMany(Input);
        if (many.Count > 1) { ShowPasted(many); return; }
        // 2.0.0: an awesome list (or a Markdown file of links) — its projects, to pick from
        if (GitHubUpdates.ReadListAddress(Input) is { } list) { await ShowListAsync(list); return; }
        var (kind, value) = GitHubUpdates.ReadInput(Input);
        // 2.0.0: one link among other words
        if (kind is "" or "search" && many.Count == 1) (kind, value) = (many[0].Contains('#', StringComparison.Ordinal) ? "issue" : "repo", many[0]);
        switch (kind)
        {
            case "":
                InputError = Input.Trim().Length == 0
                    ? "Paste a link to a project, an issue or a pull request (or several, or an awesome list's), type owner/name — or a few words to search GitHub."
                    : "That isn't a link to a project, an issue or a pull request on GitHub.";
                return;
            case "repo":
                await FollowNameAsync(value);
                return;
            case "issue":
                await FollowIssueKeyAsync(value);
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
        if (pick.IsFollowed) { await OpenAsync(pick.Key); return; }
        if (pick.Number > 0) await FollowIssueKeyAsync(pick.Key);
        else await FollowNameAsync(pick.FullName);
        RefreshPicks();
    }

    /// <summary>2.0.0: the links pasted, listed.</summary>
    private void ShowPasted(List<string> keys)
    {
        _list = null;
        PicksFilter = "";
        PicksKind = "paste";
        PicksTitle = "In what you pasted";
        Picks = keys.Select(k => PickOf(k, "", "")).ToList();
    }

    /// <summary>2.0.0: an awesome list's projects (or a Markdown file's), listed — one request.</summary>
    private async Task ShowListAsync(GitHubListAddress list)
    {
        IsWorking = true;
        try
        {
            var (text, problem) = await _github.ReadListAsync(list);
            if (problem != null || text == null) { InputError = problem ?? "Couldn't read the list."; return; }
            var found = GitHubUpdates.ReadListProjects(text, list.FullName);
            // a README or a file that names no other projects: its project is followed, as a link inside a project always was
            if (found.Count == 0) { await FollowNameAsync(list.FullName); return; }
            _list = list;
            PicksFilter = "";
            PicksKind = "list";
            PicksTitle = $"Listed in {list.Name}";
            Picks = found.Select(p => PickOf(p.Key, p.Description, p.Section)).ToList();
        }
        finally { IsWorking = false; }
    }

    /// <summary>A pick from a name alone (and what a list says of it): not read from GitHub.</summary>
    private GitHubPick PickOf(string key, string description, string section)
    {
        var issue = GitHubUpdates.ParseIssueKey(key);
        var full = issue?.FullName ?? key;
        var slash = full.IndexOf('/');
        var repo = new GitHubRepo
        {
            FullName = full, Owner = full[..slash], Name = full[(slash + 1)..],
            HtmlUrl = issue is { } i ? $"https://github.com/{full}/issues/{i.Number}" : "https://github.com/" + full,
            Description = issue != null && description.Length == 0 ? "An issue or a pull request" : description
        };
        return new GitHubPick(repo, _github.FindFollowedKey(key) != null, Known: false, Section: section, Number: issue?.Number ?? 0);
    }

    /// <summary>2.0.0: follows every one listed (that the filter finds) you don't follow yet — more than <see cref="ManyAsk"/> asks first.</summary>
    [RelayCommand]
    private async Task FollowAll()
    {
        var keys = MatchingPicks().Where(p => !p.IsFollowed).Select(p => p.Key).ToList();
        if (keys.Count == 0) return;
        if (keys.Count > ManyAsk && !await _dialogs.ConfirmAsync($"Follow {keys.Count:#,0} at once?",
                _github.HasFollowToken
                    ? "They're listed now and read from GitHub straight away — the rest of them at the next check, if there are very many."
                    : "Without a token GitHub allows 60 requests an hour, so they're listed now and read a few at a time, over the next checks. A token (under Yours) reads them all at once.",
                "Follow them"))
            return;
        IsWorking = true;
        try
        {
            var r = await _github.FollowManyAsync(keys);
            if (r.Problem != null) { InputError = r.Problem; return; }
            if (PicksKind == "paste") Input = "";
            if (r.Added.Count > 0)
            {
                var text = "Following " + GitHubUpdates.ManyText(r.Added.Count(f => !f.IsIssue), r.Added.Count(f => f.IsIssue));
                if (r.Waiting > 0) text += r.Read == 0 ? " — they're read at the next check" : $" — {r.Read:#,0} read now, the other {r.Waiting:#,0} at the next check";
                if (r.Already > 0) text += r.Already == 1 ? " (one you followed already)" : $" ({r.Already:#,0} you followed already)";
                _toasts.Success(text);
            }
            else if (r.Missing.Count == 0) _toasts.Info("You follow them all already");
            if (r.Missing.Count > 0) _toasts.Warning(GitHubUpdates.MissingText(r.Missing));
            RefreshPicks();
            Fill();
        }
        finally { IsWorking = false; }
    }

    /// <summary>2.0.0: the awesome list's own project, followed too.</summary>
    [RelayCommand]
    private async Task FollowList()
    {
        if (_list is not { IsReadme: true } list) return;
        await FollowNameAsync(list.FullName, open: false);
        PicksChanged();
    }

    // ----- 2.0.0: the list as a file -----

    /// <summary>A list bigger than this isn't read (a list of 2,000 with long notes is about 2 MB).</summary>
    private const long MostFileBytes = 8L * 1024 * 1024;

    /// <summary>What you follow, saved as a file: Satchel's .json (everything, to add back) or Markdown (to read or share).</summary>
    [RelayCommand]
    private async Task SaveList()
    {
        if (_github.Following.Items.Count == 0 && _github.Following.Groups.Count == 0) { _toasts.Info("You don't follow anything yet"); return; }
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Save what you follow as a file",
            Filter = "Satchel's list — everything, to add back (*.json)|*.json|Markdown — to read or share (*.md)|*.md",
            FileName = $"Following on GitHub {DateTime.Now:yyyy-MM-dd}",
            DefaultExt = ".json",
            AddExtension = true
        };
        if (dialog.ShowDialog() == true) await SaveListAsync(dialog.FileName);
    }

    /// <summary>Writes what you follow to <paramref name="path"/>: Markdown for a .md (.markdown, .txt), Satchel's .json for anything else.</summary>
    public async Task<bool> SaveListAsync(string path)
    {
        var now = DateTime.Now;
        var following = _github.Following;
        var markdown = Path.GetExtension(path).ToLowerInvariant() is ".md" or ".markdown" or ".txt";
        var text = markdown ? GitHubFollowFiles.ToMarkdown(following, now) : GitHubFollowFiles.ToJson(GitHubFollowFiles.From(following, now));
        try
        {
            await File.WriteAllTextAsync(path, text, new System.Text.UTF8Encoding(false));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _toasts.Warning($"Couldn't save {Path.GetFileName(path)}: {ex.Message}");
            return false;
        }
        int issues = following.Items.Count(f => f.IsIssue);
        _toasts.Success($"Saved {GitHubFollowFiles.CountText(following.Items.Count - issues, issues, following.Groups.Count)} — {Path.GetFileName(path)}");
        return true;
    }

    /// <summary>Adds what's in a file: a list Satchel saved, or any with links to GitHub (listed, to follow all or some).</summary>
    [RelayCommand]
    private async Task AddFromFile()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Add what's in a list — one Satchel saved, or any with links to GitHub",
            Filter = "Lists (*.json;*.md;*.markdown;*.txt)|*.json;*.md;*.markdown;*.txt|All files|*.*"
        };
        if (dialog.ShowDialog() == true) await AddFromFileAsync(dialog.FileName);
    }

    /// <summary>
    /// Adds what's in the file at <paramref name="path"/>. A list Satchel saved (its .json or its Markdown) is added after asking
    /// first, groups, tags and notes and all; any other text with links to GitHub is listed, to follow all or some (as a pasted list).
    /// </summary>
    public async Task AddFromFileAsync(string path)
    {
        var name = Path.GetFileName(path);
        string text;
        try
        {
            var size = new FileInfo(path).Length;
            if (size > MostFileBytes) { _toasts.Warning($"{name} is too big for a list ({size / 1048576.0:0.#} MB)"); return; }
            text = await File.ReadAllTextAsync(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _toasts.Warning($"Couldn't read {name}: {ex.Message}");
            return;
        }
        var file = GitHubFollowFiles.Read(text, out var problem);
        if (problem != null) { _toasts.Warning(problem); return; }
        if (file == null)
        {
            // another list: its projects (with what it says of them and their headings), and the issues it links to
            var picks = GitHubUpdates.ReadListProjects(text, "").Select(p => PickOf(p.Key, p.Description, p.Section)).ToList();
            var keys = picks.Select(p => p.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
            picks.AddRange(GitHubUpdates.ReadMany(text).Where(keys.Add).Take(Math.Max(0, GitHubUpdates.MostListed - picks.Count)).Select(k => PickOf(k, "", "")).ToList());
            if (picks.Count == 0) { _toasts.Warning($"There are no GitHub projects in {name}"); return; }
            _list = null;
            PicksFilter = "";
            PicksKind = "file";
            PicksTitle = $"In {name}";
            Picks = picks;
            return;
        }
        var plan = _github.PlanFollowFile(file);
        if (!plan.Changes)
        {
            if (plan.Already > 0) _toasts.Info($"You follow everything in {name} already");
            else _toasts.Warning($"There's nothing to follow in {name}");
            return;
        }
        if (!await _dialogs.ConfirmAsync($"Add what's in {name}?", PlanText(plan), "Add")) return;
        IsWorking = true;
        try
        {
            var r = await _github.AddFollowFileAsync(file);
            if (r.Problem != null) { _toasts.Warning(r.Problem); return; }
            if (AddedText(r, name) is { Length: > 0 } done) _toasts.Success(done);
            if (r.Missing.Count > 0) _toasts.Warning(GitHubUpdates.MissingText(r.Missing));
            RefreshPicks();
            Fill();
        }
        finally { IsWorking = false; }
    }

    /// <summary>What adding a list will do, in words — asked first.</summary>
    private string PlanText(GitHubFollowFilePlan p)
    {
        var parts = new List<string>();
        if (p.New > 0) parts.Add($"It follows {GitHubUpdates.ManyText(p.Projects, p.Issues)}, with their groups, tags and notes.");
        if (p.NewGroups > 0) parts.Add(p.NewGroups == 1 ? "It adds a group." : $"It adds {p.NewGroups:#,0} groups.");
        if (p.Merged > 0) parts.Add((p.Merged == 1 ? "One you follow already gets" : $"{p.Merged:#,0} you follow already get") + " its tags — and its note and group where they have none.");
        if (p.Already > 0) parts.Add(p.Already == 1 ? "One you follow already stays as it is." : $"{p.Already:#,0} you follow already stay as they are.");
        if (p.Skipped > 0) parts.Add(p.Skipped == 1 ? "One line isn't a project and is left out." : $"{p.Skipped:#,0} lines aren't projects and are left out.");
        if (p.New > 0 && !_github.HasFollowToken) parts.Add("Without a token GitHub allows 60 requests an hour, so they're read a few at a time, over the next checks.");
        return string.Join(" ", parts);
    }

    /// <summary>"Following 12 projects from list.json — 5 read now, the other 7 at the next check; 2 you followed already got its tags and notes".</summary>
    private static string AddedText(GitHubFollowMany r, string name)
    {
        var parts = new List<string>();
        if (r.Added.Count > 0)
        {
            var s = $"Following {GitHubUpdates.ManyText(r.Added.Count(f => !f.IsIssue), r.Added.Count(f => f.IsIssue))} from {name}";
            if (r.Offline) s += " — they're read when Satchel is online again";
            else if (r.Waiting > 0) s += r.Read == 0 ? " — they're read at the next check" : $" — {r.Read:#,0} read now, the other {r.Waiting:#,0} at the next check";
            parts.Add(s);
        }
        if (r.Merged > 0) parts.Add((r.Merged == 1 ? "one you followed already got" : $"{r.Merged:#,0} you followed already got") + " its tags and notes");
        if (parts.Count == 0 && r.GroupsAdded > 0) parts.Add(r.GroupsAdded == 1 ? $"A group added from {name}" : $"{r.GroupsAdded:#,0} groups added from {name}");
        var text = string.Join("; ", parts);
        return text.Length > 0 ? char.ToUpper(text[0], CultureInfo.CurrentCulture) + text[1..] : "";
    }

    [RelayCommand] private Task ShowStars() => ShowPicksAsync("stars", "", "Projects you starred");

    [RelayCommand]
    private void ClosePicks()
    {
        _list = null;
        Picks = [];
        PicksTitle = "";
        PicksKind = "";
        PicksFilter = "";
    }

    private async Task ShowPicksAsync(string kind, string value, string title)
    {
        IsWorking = true;
        try
        {
            var (repos, problem) = await _github.FindProjectsAsync(kind, value);
            if (problem != null) { InputError = problem; return; }
            if (repos.Count == 0) { InputError = kind == "stars" ? "You haven't starred any projects yet." : kind == "profile" ? $"{value} has no public projects." : "Nothing found on GitHub."; return; }
            _list = null;
            PicksFilter = "";
            PicksKind = kind;
            PicksTitle = title;
            Picks = repos.Select(r => new GitHubPick(r, _github.FindFollowed(r.FullName) != null)).ToList();
        }
        finally { IsWorking = false; }
    }

    /// <param name="open">Open it once it's followed (else what's open stays: an issue's "Follow the project too").</param>
    private async Task<bool> FollowNameAsync(string name, bool open = true)
    {
        IsWorking = true;
        try
        {
            var already = _github.FindFollowed(name);
            var (item, problem) = await _github.FollowAsync(name);
            if (problem != null || item == null)
            {
                if (open) InputError = problem ?? "Couldn't follow it.";
                else _toasts.Warning(problem ?? "Couldn't follow it.");
                return false;
            }
            if (open) Input = "";
            if (already != null) _toasts.Info($"You follow {already.FullName} already");
            else
            {
                var latest = GitHubUpdates.Latest(item);
                _toasts.Success($"Following {item.FullName}" + (latest != null ? $" — latest {KindText(latest.Kind)} {latest.Title}" : ""));
                // 2.0.0: how lively it is, read now
                _ = _github.ReadHealthAsync(item);
            }
            RefreshPicks();
            Fill();
            if (open) await OpenAsync(item.Key);
            return true;
        }
        finally { IsWorking = false; }
    }

    /// <summary>2.0.0: follows an issue or a pull request ("owner/name#123"), and opens it.</summary>
    private async Task FollowIssueKeyAsync(string key)
    {
        if (GitHubUpdates.ParseIssueKey(key) is not { } k) return;
        IsWorking = true;
        try
        {
            var already = _github.FindFollowedIssue(k.FullName, k.Number);
            var (item, problem) = await _github.FollowIssueAsync(k.FullName, k.Number);
            if (problem != null || item == null) { InputError = problem ?? "Couldn't follow it."; return; }
            Input = "";
            if (already != null) _toasts.Info($"You follow {Shown(already)} already");
            else if (item.Issue is { } i)
                _toasts.Success($"Following {item.ShortName} — {(i.IsPull ? "a pull request" : "an issue")}, {GitHubUpdates.StatusText(i).ToLowerInvariant()}"
                                + (i.CommentCount == 1 ? ", 1 comment" : i.CommentCount > 0 ? $", {i.CommentCount:#,0} comments" : ""));
            Fill();
            await OpenAsync(item.Key);
        }
        finally { IsWorking = false; }
    }

    /// <summary>2.0.0: an issue's project, followed too (the issue stays open).</summary>
    public async Task FollowProjectOfAsync(GitHubFollowDetail detail)
    {
        if (await FollowNameAsync(detail.Follow.FullName, open: false)) detail.Refill();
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
        _toasts.Show($"Stopped following {Shown(f)}", ToastKind.Info, "Undo", async () =>
        {
            try { await _github.RestoreFollowAsync(f, index); }
            catch (Exception ex) { App.Log("GitHub following: undo", ex); }
        });
    }

    // ----- one project -----

    [RelayCommand]
    private async Task Open(GitHubFollowRow? row)
    {
        if (row != null) await OpenAsync(row.Follow.Key);
    }

    /// <summary>
    /// Opens a project you follow — "owner/name", or "owner/name#123" for an issue or a pull request (2.0.0); what's new in it
    /// counts as seen (it stays marked while it's open).
    /// </summary>
    public async Task OpenAsync(string key)
    {
        var f = _github.FindFollowedKey(key);
        if (f == null) return;
        var unseen = GitHubUpdates.Unseen(f).Select(u => u.Key).ToList();
        Selected = new GitHubFollowDetail(this, f, unseen);
        if (unseen.Count > 0) await _github.MarkSeenAsync(f);
        // 2.0.0: never read how lively it is (followed before 2.0.0, say): read it now
        if (!f.IsIssue && f.Health?.CheckedAt == null) _ = _github.ReadHealthAsync(f);
    }

    /// <summary>2.0.0: its "Is it alive?" is being read right now.</summary>
    public bool IsReadingHealth(GitHubFollow f) => _github.IsReadingHealth(f);

    [RelayCommand] private void Close() => Selected = null;

    public Task SaveAsync() => _github.SaveFollowingAsync();

    /// <summary>The note (the list shows its first line, 1.5.19).</summary>
    public Task SaveNoteAsync(GitHubFollow f, string note) => _github.SetNoteAsync(f, note);

    // ----- 2.0.0: the version you have, and everything since it -----

    /// <summary>Releases read for "everything since" — for a quarter of an hour, so opening it again costs nothing.</summary>
    private readonly Dictionary<string, (DateTime At, List<GitHubRelease> List, bool AllRead)> _since = new(StringComparer.OrdinalIgnoreCase);

    public async Task SetHaveAsync(GitHubFollow f, string have, string from)
    {
        await _github.SetHaveAsync(f, have, from);
        Fill();
    }

    /// <summary>Every release since yours with its notes in full (read again only when what's read doesn't go back to yours).</summary>
    public async Task<(List<GitHubRelease>? List, bool AllRead, string? Problem)> ReadSinceAsync(GitHubFollow f, GitHubVersion yours)
    {
        if (_since.TryGetValue(f.Key, out var c) && DateTime.Now - c.At < TimeSpan.FromMinutes(15)
            && GitHubVersions.Since(c.List, f.Have, true, c.AllRead).Complete)
            return (c.List, c.AllRead, null);
        var (list, allRead, problem) = await _github.ReadReleasesSinceAsync(f, yours);
        if (list != null && problem == null) _since[f.Key] = (DateTime.Now, list, allRead);
        return (list, allRead, problem);
    }

    // ----- groups, tags and notes (1.5.19) -----

    private GitHubFollowGroupView SectionFor(GitHubFollowGroup? g, List<GitHubFollowRow> rows, int total)
    {
        if (g == null) return new GitHubFollowGroupView { Rows = rows, Total = total, ShowHeader = true };
        return new GitHubFollowGroupView
        {
            Group = g, Rows = rows, Total = total, ShowHeader = true,
            Colors = Palettes.Tags.Select(c => new GitHubColorOption(c.Key, c.Name, c.Key == g.Color, new AsyncRelayCommand(() => _github.SetGroupColorAsync(g, c.Key)))).ToList(),
            Fold = new AsyncRelayCommand(() => _github.SetGroupCollapsedAsync(g, !g.Collapsed)),
            Rename = new AsyncRelayCommand(() => RenameGroupAsync(g)),
            MoveUp = new AsyncRelayCommand(() => _github.MoveGroupAsync(g, -1)),
            MoveDown = new AsyncRelayCommand(() => _github.MoveGroupAsync(g, 1)),
            Delete = new AsyncRelayCommand(() => DeleteGroupAsync(g))
        };
    }

    private List<GitHubFollowChip> BuildChips(List<GitHubFollow> items)
    {
        var chips = new List<GitHubFollowChip>();
        if (_github.Following.Groups.Count > 0)
        {
            foreach (var g in _github.Following.Groups)
                chips.Add(new GitHubFollowChip("group", g.Name, g.Name, g.Color, items.Count(f => Same(f.Group, g.Name)), GroupFilter is { Length: > 0 } on && Same(on, g.Name)));
            var loose = items.Count(f => f.Group.Length == 0);
            if (loose > 0) chips.Add(new GitHubFollowChip("none", "", "No group", "slate", loose, GroupFilter == ""));
        }
        foreach (var t in _github.AllLabels())
            chips.Add(new GitHubFollowChip("tag", t, t, "slate", items.Count(f => HasLabel(f, t)), TagFilter != null && Same(TagFilter, t)));
        return chips;
    }

    /// <summary>Where a project can go: every group, no group, a new one.</summary>
    public IReadOnlyList<GitHubGroupOption> GroupOptionsFor(GitHubFollow f)
    {
        var list = _github.Following.Groups
            .Select(g => new GitHubGroupOption { Name = g.Name, Color = g.Color, IsOn = Same(f.Group, g.Name), Pick = new AsyncRelayCommand(() => MoveToGroupAsync(f, g.Name)) })
            .ToList();
        list.Add(new GitHubGroupOption { Name = "", Color = "slate", IsOn = f.Group.Length == 0, Pick = new AsyncRelayCommand(() => MoveToGroupAsync(f, "")) });
        list.Add(new GitHubGroupOption { Name = "+", Color = "slate", Pick = new AsyncRelayCommand(() => MoveToNewGroupAsync(f)) });
        return list;
    }

    /// <summary>2.0.0: a week, a month, three months, until its next release — and, when it's snoozed, waking it.</summary>
    public IReadOnlyList<GitHubSnoozeOption> SnoozeOptionsFor(GitHubFollow f)
    {
        var list = GitHubUpdates.SnoozeChoices(f)
            .Select(c => new GitHubSnoozeOption { Kind = c.Kind, Label = c.Label, IsOn = c.Kind == "release" && f.SnoozedTillRelease, Pick = new AsyncRelayCommand(() => SnoozeAsync(f, c.Kind)) })
            .ToList();
        if (GitHubUpdates.IsSnoozed(f, DateTime.Now)) list.Add(new GitHubSnoozeOption { Kind = "", Label = "Wake it up", Pick = new AsyncRelayCommand(() => SnoozeAsync(f, "")) });
        return list;
    }

    /// <summary>2.0.0: snoozes it ("week", "month", "quarter", "release") or wakes it (""); a toast says until when.</summary>
    public async Task SnoozeAsync(GitHubFollow f, string kind)
    {
        await _github.SnoozeAsync(f, kind);
        _toasts.Info(GitHubUpdates.SnoozedNews(f, DateTime.Now));
        Fill();
        if (ReferenceEquals(Selected?.Follow, f)) Selected.Refill();
    }

    private static string GroupText(string group) => group.Length == 0 ? "no group" : group;

    /// <summary>Into a group ("" = none). A toast says where it went, with Undo (a folded group hides it).</summary>
    public async Task MoveToGroupAsync(GitHubFollow f, string group)
    {
        var before = f.Group;
        var name = GitHubUpdates.CleanGroup(group);
        if (Same(before, name)) return;
        await _github.SetGroupAsync([f], name);
        _toasts.Show($"{f.ShortName} → {GroupText(f.Group)}", ToastKind.Info, "Undo", async () =>
        {
            try { await _github.SetGroupAsync([f], before); }
            catch (Exception ex) { App.Log("GitHub following: undo the group", ex); }
        });
    }

    private async Task MoveToNewGroupAsync(GitHubFollow f)
    {
        var name = await _dialogs.PromptAsync("New group", $"A group for {Shown(f)} — and for others you'll add to it.", "", "e.g. Tools, Libraries, Games", "Create");
        if (string.IsNullOrWhiteSpace(name)) return;
        await MoveToGroupAsync(f, name);
    }

    /// <summary>A new, empty group (drag projects into it, or pick it in a project's menu).</summary>
    [RelayCommand]
    private async Task NewGroup()
    {
        var name = await _dialogs.PromptAsync("New group", "Groups sort the projects you follow: tools, libraries, games… Drag a project onto a group to put it there.", "",
            "e.g. Tools, Libraries, Games", "Create");
        if (string.IsNullOrWhiteSpace(name)) return;
        var have = _github.FindGroup(name);
        var group = await _github.AddGroupAsync(name);
        if (group != null && have != null) _toasts.Info($"You have a group called {group.Name} already");
    }

    private async Task RenameGroupAsync(GitHubFollowGroup g)
    {
        var name = await _dialogs.PromptAsync("Rename the group", "Another group's name puts the two together.", g.Name, "Group name", "Rename");
        if (string.IsNullOrWhiteSpace(name)) return;
        if (GroupFilter != null && Same(GroupFilter, g.Name)) SetChipsQuietly(GitHubUpdates.CleanGroup(name), TagFilter);
        await _github.RenameGroupAsync(g, name);
    }

    private async Task DeleteGroupAsync(GitHubFollowGroup g)
    {
        var (index, members) = await _github.DeleteGroupAsync(g);
        if (index < 0) return;
        _toasts.Show(members.Count == 0 ? $"Deleted the group {g.Name}" : $"Deleted the group {g.Name} — its {(members.Count == 1 ? "project is" : $"{members.Count} projects are")} in no group now",
            ToastKind.Info, "Undo", async () =>
            {
                try { await _github.RestoreGroupAsync(g, index, members); }
                catch (Exception ex) { App.Log("GitHub following: undo deleting a group", ex); }
            });
    }

    /// <summary>A project dropped on a group (or on the projects in no group).</summary>
    [RelayCommand]
    private async Task DropOnGroup(DropEventArgs? args)
    {
        if (args?.Data is not GitHubFollowRow row || args.Target is not GitHubFollowGroupView section) return;
        await MoveToGroupAsync(row.Follow, section.Group?.Name ?? "");
    }

    [RelayCommand]
    private void ToggleChip(GitHubFollowChip? chip)
    {
        if (chip == null) return;
        if (chip.IsTag) TagFilter = chip.IsOn ? null : chip.Value;
        else GroupFilter = chip.IsOn ? null : chip.Kind == "none" ? "" : chip.Value;
    }

    /// <summary>Every project again: no chip, no filter.</summary>
    [RelayCommand]
    private void ShowAll()
    {
        SetChipsQuietly(null, null);
        if (Filter.Length > 0) Filter = "";
        else Fill();
    }

    public Task SetLabelsAsync(GitHubFollow f, IEnumerable<string> labels) => _github.SetLabelsAsync(f, labels);

    /// <summary>A project's tags: tick among every tag you use, or add new ones.</summary>
    public async Task EditTagsAsync(GitHubFollow f)
    {
        var dialog = new FollowTagsDialogViewModel(Shown(f), f.Labels, _github.AllLabels());
        if (await _dialogs.ShowAsync(dialog) is not List<string> labels) return;
        await _github.SetLabelsAsync(f, labels);
    }

    [RelayCommand]
    private async Task EditTags(object? target)
    {
        if (FollowOf(target) is { } f) await EditTagsAsync(f);
    }

    /// <summary>Opens the project with the cursor in its note.</summary>
    [RelayCommand]
    private async Task EditNote(object? target)
    {
        if (FollowOf(target) is not { } f) return;
        if (!ReferenceEquals(Selected?.Follow, f)) await OpenAsync(f.Key);
        if (Selected != null) Selected.NoteFocusTick++;
    }

    /// <summary>Renames a tag on every project that has it.</summary>
    [RelayCommand]
    private async Task RenameTag(GitHubFollowChip? chip)
    {
        if (chip is not { IsTag: true }) return;
        var name = await _dialogs.PromptAsync("Rename the tag", $"On every project tagged #{chip.Value}.", chip.Value, "Tag", "Rename");
        if (string.IsNullOrWhiteSpace(name) || GitHubUpdates.CleanLabel(name) == chip.Value) return;
        if (TagFilter != null && Same(TagFilter, chip.Value)) SetChipsQuietly(GroupFilter, GitHubUpdates.CleanLabel(name));
        await _github.RenameLabelAsync(chip.Value, name);
    }

    /// <summary>Takes a tag off every project (Undo puts it back).</summary>
    [RelayCommand]
    private async Task RemoveTag(GitHubFollowChip? chip)
    {
        if (chip is not { IsTag: true }) return;
        var had = _github.Following.Items.Where(f => HasLabel(f, chip.Value)).ToList();
        var count = await _github.RenameLabelAsync(chip.Value, "");
        if (count == 0) return;
        _toasts.Show($"Took #{chip.Value} off {(count == 1 ? "1 project" : $"{count} projects")}", ToastKind.Info, "Undo", async () =>
        {
            try
            {
                foreach (var f in had.Where(f => _github.Following.Items.Contains(f))) await _github.SetLabelsAsync(f, f.Labels.Append(chip.Value));
            }
            catch (Exception ex) { App.Log("GitHub following: undo taking a tag off", ex); }
        });
    }

    private GitHubFollow? FollowOf(object? target) => target switch
    {
        GitHubFollowRow r => r.Follow,
        GitHubFollowDetail d => d.Follow,
        GitHubFollow g => g,
        _ => Selected?.Follow
    };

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
            var changes = await _github.CheckFollowingAsync(quiet: true, only: detail.Follow.Key);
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
        _toasts.Info(changes.Count == 0 ? (_github.Following.LastError.Length > 0 ? _github.Following.LastError : "Nothing new") : changes.Count == 1 ? changes[0].Text : GitHubUpdates.NewsText(changes));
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

    /// <summary>Esc: the picks, then the project open, then the filter, then the chips.</summary>
    public bool OnEscape()
    {
        if (HasPicks) { ClosePicks(); return true; }
        if (Selected != null) { Selected = null; return true; }
        if (Filter.Length > 0) { Filter = ""; return true; }
        if (IsChipOn) { ShowAll(); return true; }
        return false;
    }

    public void Stop() => Selected?.Stop();
}
