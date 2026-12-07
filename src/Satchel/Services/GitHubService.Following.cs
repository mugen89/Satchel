using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Windows.Threading;
using Satchel.Security;

namespace Satchel.Services;

/// <summary>What counts as an update of a project you follow (1.5.3).</summary>
public static class GitHubWatch
{
    /// <summary>New releases (pre-releases only when the project has nothing else); its tags when it has no releases at all.</summary>
    public const string Releases = "releases";
    /// <summary>Pre-releases count too: betas, release candidates, nightlies.</summary>
    public const string Prereleases = "prereleases";
    /// <summary>Every commit to its main branch.</summary>
    public const string Commits = "commits";
}

/// <summary>A tag of a project with no releases. GitHub's tag list has no dates, so when Satchel first saw it stands in.</summary>
public sealed class GitHubTag
{
    public string Name { get; set; } = "";
    public string Sha { get; set; } = "";
    /// <summary>When Satchel first saw it (null for the ones there when you started following).</summary>
    public DateTime? FoundAt { get; set; }
}

/// <summary>Someone else's project you follow (1.5.3): what was read of it last time, and the newest update you've seen.</summary>
public sealed class GitHubFollow
{
    /// <summary>"owner/name" as GitHub spells it (a project renamed or moved follows the new name).</summary>
    public string FullName { get; set; } = "";
    /// <summary>What counts as an update (<see cref="GitHubWatch"/>).</summary>
    public string Watch { get; set; } = GitHubWatch.Releases;
    /// <summary>A toast when it has an update.</summary>
    public bool Notify { get; set; } = true;
    /// <summary>2.0.0: snoozed — no toasts, and its news don't count as new, until then (null = not snoozed for a time).</summary>
    public DateTime? SnoozedUntil { get; set; }
    /// <summary>2.0.0: snoozed until its next release — for an issue or a pull request, until it's closed, merged or opened again.</summary>
    public bool SnoozedTillRelease { get; set; }
    /// <summary>2.0.0: the version you have ("1.21") — what's out since it is counted, and its notes are on one page.</summary>
    public string Have { get; set; } = "";
    /// <summary>2.0.0: the program it's read from (its .exe), again at each check — "" when it's typed.</summary>
    public string HaveFrom { get; set; } = "";
    public DateTime AddedAt { get; set; } = DateTime.Now;
    /// <summary>A note of your own about it.</summary>
    public string Note { get; set; } = "";
    /// <summary>The group it's in (1.5.19): a <see cref="GitHubFollowGroup"/>'s name, "" for none.</summary>
    public string Group { get; set; } = "";
    /// <summary>Your own tags for it (1.5.19) — "tags" on screen. (<see cref="Tags"/> are the project's git tags.)</summary>
    public List<string> Labels { get; set; } = [];
    /// <summary>2.0.0: an issue's or a pull request's number — 0 for the project itself.</summary>
    public int Number { get; set; }
    /// <summary>2.0.0: the issue or the pull request as last read (null for a project).</summary>
    public GitHubFollowedIssue? Issue { get; set; }
    /// <summary>2.0.0: how lively the project is ("Is it alive?"; null until read, and for an issue).</summary>
    public GitHubHealth? Health { get; set; }

    public GitHubRepo? Repo { get; set; }
    public string AvatarUrl { get; set; } = "";
    public byte[]? Avatar { get; set; }
    /// <summary>The latest releases (not drafts), newest first; the newest few keep their notes.</summary>
    public List<GitHubRelease> Releases { get; set; } = [];
    /// <summary>Its tags — read only when it has no releases.</summary>
    public List<GitHubTag> Tags { get; set; } = [];
    /// <summary>The latest commits to its main branch — read only when every commit counts.</summary>
    public List<GitHubCommit> Commits { get; set; } = [];
    public DateTime? CheckedAt { get; set; }
    public DateTime? RepoCheckedAt { get; set; }
    /// <summary>GitHub's ETags of the last answers: a project that hasn't changed answers "not modified" (free with a token).</summary>
    public Dictionary<string, string> Etags { get; set; } = new(StringComparer.Ordinal);
    /// <summary>Why the last check didn't work ("" when it did).</summary>
    public string Error { get; set; } = "";

    /// <summary>Read at least once since it was followed (or since what counts changed): later updates are news.</summary>
    public bool Primed { get; set; }
    /// <summary>The newest update at the last check (to spot a newer one).</summary>
    public string LastKey { get; set; } = "";
    /// <summary>The newest update you've seen, and when it came out (or when you looked, when there was none).</summary>
    public string SeenKey { get; set; } = "";
    public DateTime? SeenAt { get; set; }

    [JsonIgnore] public string Owner => FullName.Split('/')[0];
    [JsonIgnore] public string Name => FullName.Contains('/') ? FullName[(FullName.IndexOf('/') + 1)..] : FullName;
    /// <summary>An issue or a pull request (2.0.0), not a project.</summary>
    [JsonIgnore] public bool IsIssue => Number > 0;
    /// <summary>"owner/name" — "owner/name#123" for an issue or a pull request (2.0.0).</summary>
    [JsonIgnore] public string Key => IsIssue ? $"{FullName}#{Number}" : FullName;
    /// <summary>The project's name; "name #123" for an issue or a pull request.</summary>
    [JsonIgnore] public string ShortName => (Repo?.Name is { Length: > 0 } n ? n : Name) + (IsIssue ? $" #{Number}" : "");
    [JsonIgnore] public string ProjectUrl => Repo?.HtmlUrl is { Length: > 0 } u ? u : "https://github.com/" + FullName;
    /// <summary>The project's page — the issue's or the pull request's own for one of those.</summary>
    [JsonIgnore] public string HtmlUrl => !IsIssue ? ProjectUrl : Issue?.HtmlUrl is { Length: > 0 } i ? i : $"https://github.com/{FullName}/issues/{Number}";
    [JsonIgnore] public bool WatchesCommits => !IsIssue && Watch == GitHubWatch.Commits;
}

/// <summary>An update of a followed project: a release, a pre-release, a tag or a commit.</summary>
public sealed record GitHubUpdate(string Key, string Kind, string Title, string Subtitle, DateTime? At, string Url)
{
    public bool IsRelease => Kind is "release" or "prerelease";
}

/// <summary>A group of the projects you follow (1.5.19): tools, libraries, games… Each project is in one group or none.</summary>
public sealed class GitHubFollowGroup
{
    public string Name { get; set; } = "";
    /// <summary>A palette key (<see cref="Core.Palettes.Tags"/>).</summary>
    public string Color { get; set; } = "teal";
    /// <summary>Folded in the list: only its header shows.</summary>
    public bool Collapsed { get; set; }
}

/// <summary>The projects you follow and how they're checked (kept encrypted, apart from the account: disconnecting keeps them).</summary>
public sealed class GitHubFollowing
{
    public List<GitHubFollow> Items { get; set; } = [];
    /// <summary>Your groups, in the order they're listed (1.5.19).</summary>
    public List<GitHubFollowGroup> Groups { get; set; } = [];
    /// <summary>Toasts for updates (each project can be quiet on its own too).</summary>
    public bool Notify { get; set; } = true;
    /// <summary>Minutes between checks while Satchel is open (0 = only by hand).</summary>
    public int EveryMinutes { get; set; } = 60;
    public DateTime? CheckedAt { get; set; }
    public string LastError { get; set; } = "";
}

/// <summary>What's new in a followed project, by what counts for it — and reading what you type to follow one.</summary>
public static partial class GitHubUpdates
{
    /// <summary>The releases that count (newest first): no drafts; pre-releases when they count — or when the project has nothing else.</summary>
    public static List<GitHubRelease> Counted(GitHubFollow f)
    {
        var all = f.Releases.Where(r => !r.Draft).OrderByDescending(r => r.PublishedAt ?? DateTime.MinValue).ToList();
        if (f.Watch == GitHubWatch.Prereleases) return all;
        var stable = all.Where(r => !r.Prerelease).ToList();
        return stable.Count > 0 ? stable : all;
    }

    /// <summary>Its updates, newest first: commits when every commit counts, else releases, else tags.</summary>
    public static List<GitHubUpdate> Of(GitHubFollow f)
    {
        if (f.IsIssue) return IssueUpdates(f);
        if (f.WatchesCommits)
            return f.Commits.Select(c => new GitHubUpdate(c.Sha, "commit", c.Title, string.Join(" · ", new[] { c.Short, c.Author }.Where(x => x.Length > 0)), c.At,
                c.HtmlUrl.Length > 0 ? c.HtmlUrl : f.HtmlUrl + "/commit/" + c.Sha)).ToList();
        var releases = Counted(f);
        if (releases.Count > 0)
            return releases.Select(r => new GitHubUpdate(r.Tag, r.Prerelease ? "prerelease" : "release", r.Tag,
                r.Name.Length > 0 && r.Name != r.Tag ? r.Name : "", r.PublishedAt, r.HtmlUrl.Length > 0 ? r.HtmlUrl : f.HtmlUrl + "/releases")).ToList();
        return f.Tags.OrderByDescending(t => t.FoundAt ?? DateTime.MinValue)
            .Select(t => new GitHubUpdate("tag:" + t.Name, "tag", t.Name, "", t.FoundAt, f.HtmlUrl + "/releases/tag/" + Uri.EscapeDataString(t.Name))).ToList();
    }

    public static GitHubUpdate? Latest(GitHubFollow f) => Of(f).FirstOrDefault();

    /// <summary>The updates out since the newest one you saw.</summary>
    public static List<GitHubUpdate> Unseen(GitHubFollow f) => f.Primed ? NewerThan(Of(f), f.SeenKey, f.SeenAt) : [];

    public static bool IsNew(GitHubFollow f) => Unseen(f).Count > 0;

    /// <summary>The ones above <paramref name="key"/> in the list; when it isn't listed (gone, or older than the latest few), the ones out after <paramref name="since"/>.</summary>
    public static List<GitHubUpdate> NewerThan(List<GitHubUpdate> list, string key, DateTime? since)
    {
        if (list.Count == 0) return [];
        if (key.Length > 0)
        {
            var i = list.FindIndex(u => u.Key == key);
            if (i >= 0) return list.Take(i).ToList();
        }
        return since is { } s ? list.Where(u => u.At is { } at && at > s).ToList() : [];
    }

    /// <summary>You've seen everything it has now.</summary>
    public static void MarkSeen(GitHubFollow f)
    {
        var latest = Latest(f);
        f.SeenKey = latest?.Key ?? "";
        f.SeenAt = latest?.At is { } at && at < DateTime.Now ? at : DateTime.Now;
    }

    /// <summary>The toast for updates found by a check: "terminal v1.22.3 is out", "linux: 4 new commits — …".</summary>
    public static string Describe(GitHubFollow f, List<GitHubUpdate> fresh, int listed)
    {
        if (f.IsIssue) return DescribeIssue(f, fresh);
        var name = f.Repo?.Name is { Length: > 0 } n ? n : f.Name;
        var top = fresh[0];
        return top.Kind switch
        {
            "commit" => $"{name}: {(fresh.Count >= listed ? $"{fresh.Count}+ new commits" : fresh.Count == 1 ? "a new commit" : $"{fresh.Count} new commits")} — {top.Title}",
            "tag" => $"{name}: new tag {top.Title}",
            // 2.0.0: " — you have 1.21", when you said which you have
            "prerelease" => $"{name}: pre-release {top.Title} is out" + More(fresh.Count) + GitHubVersions.Behind(f),
            _ => $"{name} {top.Title} is out" + More(fresh.Count) + GitHubVersions.Behind(f)
        };
        static string More(int count) => count > 1 ? $" (and {count - 1} more)" : "";
    }

    // ----- reading what you type -----

    [GeneratedRegex(@"^[A-Za-z0-9](?:[A-Za-z0-9]|-(?=[A-Za-z0-9])){0,38}$")]
    private static partial Regex OwnerPattern();
    [GeneratedRegex(@"^[A-Za-z0-9._-]{1,100}$")]
    private static partial Regex NamePattern();
    [GeneratedRegex(@"^(?:(?:https?|git|ssh)://)?(?:[^@/\s]+@)?(?:www\.)?(api\.)?github\.com(?::\d+)?[:/]+(.*)$", RegexOptions.IgnoreCase)]
    private static partial Regex GitHubUrl();

    /// <summary>GitHub's own pages, not people.</summary>
    private static readonly HashSet<string> NotOwners = new(StringComparer.OrdinalIgnoreCase)
    {
        "about", "apps", "codespaces", "collections", "contact", "customer-stories", "dashboard", "enterprise", "events", "explore", "features", "join",
        "login", "marketplace", "new", "notifications", "orgs", "organizations", "pricing", "pulls", "issues", "readme", "search", "security", "settings",
        "site", "sponsors", "team", "topics", "trending", "users", "repos", "logout", "signup", "watching", "stars", "gist", "copilot", "models"
    };

    /// <summary>
    /// What was typed: ("repo", "owner/name") from "owner/name" or any link inside a project (a release, a file, the clone address);
    /// ("issue", "owner/name#123") from "owner/name#123" or a link to an issue or a pull request (2.0.0); ("profile", "owner") from a
    /// link to someone's profile or "@owner"; ("search", words) for anything else; ("", "") for nothing.
    /// </summary>
    public static (string Kind, string Value) ReadInput(string? input)
    {
        var s = (input ?? "").Trim().Trim('<', '>', '"', '\'', '(', ')').Trim();
        if (s.Length == 0) return ("", "");
        // 2.0.0: "owner/name#123", as GitHub writes it
        if (IssueShorthand().Match(s) is { Success: true } sh && !NotOwners.Contains(sh.Groups[1].Value) && sh.Groups[2].Value is not ("." or "..")
            && int.TryParse(sh.Groups[3].Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var shortNumber) && shortNumber > 0)
            return ("issue", $"{sh.Groups[1].Value}/{sh.Groups[2].Value}#{shortNumber}");
        bool link = false;
        if (s.StartsWith("git@github.com:", StringComparison.OrdinalIgnoreCase)) { s = s["git@github.com:".Length..]; link = true; }
        else if (GitHubUrl().Match(s) is { Success: true } m)
        {
            s = m.Groups[2].Value;
            link = true;
            // api.github.com/repos/owner/name, api.github.com/users/owner
            if (m.Groups[1].Length > 0 && (s.StartsWith("repos/", StringComparison.OrdinalIgnoreCase) || s.StartsWith("users/", StringComparison.OrdinalIgnoreCase))) s = s[6..];
        }
        else if (s.Contains("://", StringComparison.Ordinal) || s.Contains(' ', StringComparison.Ordinal)) return s.Contains("://", StringComparison.Ordinal) ? ("", "") : ("search", s);
        s = s.Split('?', '#')[0].Trim('/');
        var parts = s.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return link ? ("", "") : ("search", s);
        var owner = parts[0];
        bool at = owner.StartsWith('@');
        owner = owner.TrimStart('@');
        if (!OwnerPattern().IsMatch(owner) || NotOwners.Contains(owner)) return link || parts.Length > 1 ? ("", "") : ("search", s);
        if (parts.Length == 1) return link || at ? ("profile", owner) : ("search", owner);
        var name = parts[1];
        if (name.EndsWith(".git", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
        if (!NamePattern().IsMatch(name) || name is "." or "..") return ("", "");
        // 2.0.0: an issue or a pull request (its comments, files or commits too; api.github.com's "pulls" as well)
        if (parts.Length >= 4 && parts[2].ToLowerInvariant() is "issues" or "pull" or "pulls"
            && int.TryParse(parts[3], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var number) && number > 0)
            return ("issue", $"{owner}/{name}#{number}");
        return ("repo", owner + "/" + name);
    }

    /// <summary>"owner/name" when the text is a project (or an issue or a pull request in one), else null.</summary>
    public static string? ParseRepo(string? input) => ReadInput(input) switch
    {
        ("repo", var v) => v,
        ("issue", var key) => ParseIssueKey(key)?.FullName,
        _ => null
    };

    // ----- groups and tags (1.5.19) -----

    /// <summary>A tag as it's kept: no "#" in front, spaces tidied, at most 40 characters ("" when nothing's left).</summary>
    public static string CleanLabel(string? text)
    {
        var s = string.Join(' ', (text ?? "").Trim().TrimStart('#').Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return s.Length > 40 ? s[..40].TrimEnd() : s;
    }

    /// <summary>Tags typed in a box: "cli, #windows; rust" → cli, windows, rust (each once).</summary>
    public static List<string> SplitLabels(string? text) =>
        (text ?? "").Split([',', ';', '\n'], StringSplitOptions.RemoveEmptyEntries).Select(CleanLabel).Where(t => t.Length > 0)
            .Distinct(StringComparer.CurrentCultureIgnoreCase).ToList();

    /// <summary>A group's name as it's kept ("" for none): spaces tidied, at most 40 characters.</summary>
    public static string CleanGroup(string? text)
    {
        var s = string.Join(' ', (text ?? "").Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return s.Length > 40 ? s[..40].TrimEnd() : s;
    }

    /// <summary>The first line of a note, for the list (at most about 140 characters).</summary>
    public static string NotePreview(string? note)
    {
        var line = (note ?? "").Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0) ?? "";
        return line.Length > 140 ? line[..139].TrimEnd() + "…" : line;
    }

    /// <summary>Release notes as simple lines: HTML and pictures go, at most <paramref name="limit"/> lines.</summary>
    public static (List<ReleaseNotes.Line> Lines, bool More) NoteLines(string body, int limit)
    {
        if (string.IsNullOrWhiteSpace(body)) return ([], false);
        var text = HtmlComment().Replace(body, "");
        // a collapsed part's summary becomes a heading; block tags break lines (so they don't run into the line before); the rest go
        text = HtmlSummary().Replace(text, m => "\n\n### " + m.Groups[1].Value.Trim() + "\n\n");
        text = HtmlBlock().Replace(text, "\n\n");
        text = HtmlTag().Replace(text, "");
        text = PictureLine().Replace(text, "");
        text = WebUtility.HtmlDecode(text);
        var lines = ReleaseNotes.Parse(text).Where(l => l.Text.Length > 0).ToList();
        return lines.Count > limit ? (lines.Take(limit).ToList(), true) : (lines, false);
    }

    [GeneratedRegex(@"<!--.*?-->", RegexOptions.Singleline)]
    private static partial Regex HtmlComment();
    [GeneratedRegex(@"</?[A-Za-z][^>]*>")]
    private static partial Regex HtmlTag();
    [GeneratedRegex(@"<summary[^>]*>(.*?)</summary>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex HtmlSummary();
    [GeneratedRegex(@"</?(?:details|summary|p|div|br|hr|h[1-6]|ul|ol|li|table|thead|tbody|tr|td|th|blockquote|pre|picture|source|video|img|section|article)\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex HtmlBlock();
    [GeneratedRegex(@"^[ \t]*(?:!\[[^\]]*\]\([^)]*\)[ \t]*)+$", RegexOptions.Multiline)]
    private static partial Regex PictureLine();
}

/// <summary>A followed project checked: requests spent, what's new, and how it went.</summary>
internal readonly record struct FollowCheck(int Spent, GitHubChange? Change, bool Limited, bool NotFound, bool Failed);

public sealed partial class GitHubService
{
    private const string FollowingKey = "github.following";
    /// <summary>A toast's Open for a followed project asks for the GitHub tab with this before its name.</summary>
    public const string FollowPrefix = "following:";
    /// <summary>The newest releases that keep their notes.</summary>
    private const int NotesKept = 5;

    private readonly DispatcherTimer _followTimer;
    private bool _followBusy;

    /// <summary>Other people's projects you follow (1.5.3).</summary>
    public GitHubFollowing Following { get; private set; } = new();
    /// <summary>The projects you follow changed, or a check of them started or finished.</summary>
    public event Action? FollowingChanged;
    public bool IsCheckingFollowing => _followBusy;

    /// <summary>A project you follow (2.0.0: not an issue or a pull request of it — <see cref="FindFollowedKey"/>).</summary>
    public GitHubFollow? FindFollowed(string fullName) =>
        Following.Items.FirstOrDefault(f => !f.IsIssue && string.Equals(f.FullName, fullName, StringComparison.OrdinalIgnoreCase));

    private async Task LoadFollowingAsync()
    {
        try
        {
            var json = await _store.GetSecureAsync(FollowingKey);
            Following = string.IsNullOrWhiteSpace(json) ? new GitHubFollowing() : JsonSerializer.Deserialize<GitHubFollowing>(json, Json) ?? new GitHubFollowing();
            Following.Items ??= [];
            Following.Items.RemoveAll(f => f == null || string.IsNullOrWhiteSpace(f.FullName));
            foreach (var f in Following.Items)
            {
                f.Etags = new Dictionary<string, string>(f.Etags ?? [], StringComparer.Ordinal);
                f.Releases ??= [];
                f.Tags ??= [];
                f.Commits ??= [];
                f.Note ??= "";
                if (f.Number < 0) f.Number = 0;
                if (f.Issue != null)
                {
                    f.Issue.Comments ??= [];
                    f.Issue.Events ??= [];
                    f.Issue.Labels ??= [];
                }
                if (f.Health != null)
                {
                    f.Health.Weeks ??= [];
                    f.Health.Releases ??= [];
                    f.Health.StarDates ??= [];
                    f.Health.StarCounts ??= [];
                    f.Health.LastCommitBy ??= "";
                    f.Health.LastCommitTitle ??= "";
                    f.Health.LastCommitUrl ??= "";
                }
                f.Group = GitHubUpdates.CleanGroup(f.Group);
                f.Labels = (f.Labels ?? []).Select(GitHubUpdates.CleanLabel).Where(t => t.Length > 0).Distinct(StringComparer.CurrentCultureIgnoreCase).ToList();
            }
            // 1.5.19: groups — one per name; a project's group that isn't listed (a copy from before, say) is listed again
            Following.Groups = (Following.Groups ?? []).Where(g => g != null && GitHubUpdates.CleanGroup(g.Name).Length > 0)
                .Select(g => { g.Name = GitHubUpdates.CleanGroup(g.Name); g.Color = string.IsNullOrWhiteSpace(g.Color) ? "teal" : g.Color; return g; })
                .DistinctBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            foreach (var f in Following.Items.Where(f => f.Group.Length > 0))
            {
                if (FindGroup(f.Group) is { } g) f.Group = g.Name;
                else Following.Groups.Add(new GitHubFollowGroup { Name = f.Group, Color = NextGroupColor() });
            }
        }
        catch (JsonException) { Following = new GitHubFollowing(); }
    }

    // ----- groups, tags and notes (1.5.19) -----

    public GitHubFollowGroup? FindGroup(string? name)
    {
        var n = GitHubUpdates.CleanGroup(name);
        return n.Length == 0 ? null : Following.Groups.FirstOrDefault(g => string.Equals(g.Name, n, StringComparison.CurrentCultureIgnoreCase));
    }

    /// <summary>The projects in a group (none given: those in no group).</summary>
    public List<GitHubFollow> MembersOf(GitHubFollowGroup? group) =>
        Following.Items.Where(f => group == null ? f.Group.Length == 0 : string.Equals(f.Group, group.Name, StringComparison.CurrentCultureIgnoreCase)).ToList();

    /// <summary>A colour the groups don't use yet (they take turns once all are used).</summary>
    private string NextGroupColor()
    {
        var keys = Core.Palettes.Tags.Select(t => t.Key).Where(k => k != "slate").ToList();
        var used = Following.Groups.Select(g => g.Color).ToHashSet();
        return keys.FirstOrDefault(k => !used.Contains(k)) ?? keys[Following.Groups.Count % keys.Count];
    }

    /// <summary>Every tag you've used, the most used first (then A–Z).</summary>
    public List<string> AllLabels() => Following.Items.SelectMany(f => f.Labels)
        .GroupBy(t => t, StringComparer.CurrentCultureIgnoreCase)
        .OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase).Select(g => g.First()).ToList();

    private async Task SaveAndRaiseAsync()
    {
        await SaveFollowingAsync();
        RaiseFollowing();
    }

    /// <summary>A new group at the end of the list (the one with that name when there is one); null for an empty name.</summary>
    public async Task<GitHubFollowGroup?> AddGroupAsync(string? name, string? color = null)
    {
        var n = GitHubUpdates.CleanGroup(name);
        if (n.Length == 0) return null;
        if (FindGroup(n) is { } have) return have;
        var group = new GitHubFollowGroup { Name = n, Color = string.IsNullOrWhiteSpace(color) ? NextGroupColor() : color };
        Following.Groups.Add(group);
        await SaveAndRaiseAsync();
        return group;
    }

    /// <summary>Puts projects into a group ("" = none); a name that isn't a group yet makes one.</summary>
    public async Task SetGroupAsync(IReadOnlyCollection<GitHubFollow> items, string? group)
    {
        var n = GitHubUpdates.CleanGroup(group);
        if (n.Length > 0)
        {
            if (FindGroup(n) is { } g) n = g.Name;
            else Following.Groups.Add(new GitHubFollowGroup { Name = n, Color = NextGroupColor() });
        }
        foreach (var f in items) f.Group = n;
        await SaveAndRaiseAsync();
    }

    /// <summary>Renames a group (its projects follow). The name of another group joins the two.</summary>
    public async Task RenameGroupAsync(GitHubFollowGroup group, string? name)
    {
        var n = GitHubUpdates.CleanGroup(name);
        if (n.Length == 0 || n == group.Name) return;
        var members = MembersOf(group);
        if (FindGroup(n) is { } other && !ReferenceEquals(other, group))
        {
            Following.Groups.Remove(group);
            n = other.Name;
        }
        else group.Name = n;
        foreach (var f in members) f.Group = n;
        await SaveAndRaiseAsync();
    }

    public async Task SetGroupColorAsync(GitHubFollowGroup group, string color)
    {
        if (group.Color == color) return;
        group.Color = color;
        await SaveAndRaiseAsync();
    }

    public async Task SetGroupCollapsedAsync(GitHubFollowGroup group, bool collapsed)
    {
        if (group.Collapsed == collapsed) return;
        group.Collapsed = collapsed;
        await SaveAndRaiseAsync();
    }

    /// <summary>Up (−1) or down (+1) in the list.</summary>
    public async Task MoveGroupAsync(GitHubFollowGroup group, int delta)
    {
        var i = Following.Groups.IndexOf(group);
        var j = i + delta;
        if (i < 0 || j < 0 || j >= Following.Groups.Count) return;
        Following.Groups.RemoveAt(i);
        Following.Groups.Insert(j, group);
        await SaveAndRaiseAsync();
    }

    /// <summary>Deletes a group; its projects stay, in no group. Where it was and who was in it (for Undo).</summary>
    public async Task<(int Index, List<GitHubFollow> Members)> DeleteGroupAsync(GitHubFollowGroup group)
    {
        var index = Following.Groups.IndexOf(group);
        var members = MembersOf(group);
        if (index < 0) return (-1, members);
        Following.Groups.RemoveAt(index);
        foreach (var f in members) f.Group = "";
        await SaveAndRaiseAsync();
        return (index, members);
    }

    /// <summary>Undo: the group again, where it was, with the projects that were in it (those still followed and in no group since).</summary>
    public async Task RestoreGroupAsync(GitHubFollowGroup group, int index, IEnumerable<GitHubFollow> members)
    {
        if (FindGroup(group.Name) == null) Following.Groups.Insert(Math.Clamp(index, 0, Following.Groups.Count), group);
        var name = FindGroup(group.Name)!.Name;
        foreach (var f in members.Where(m => Following.Items.Contains(m) && m.Group.Length == 0)) f.Group = name;
        await SaveAndRaiseAsync();
    }

    /// <summary>A project's tags, all at once (tidied, each once).</summary>
    public async Task SetLabelsAsync(GitHubFollow f, IEnumerable<string> labels)
    {
        var clean = labels.Select(GitHubUpdates.CleanLabel).Where(t => t.Length > 0).Distinct(StringComparer.CurrentCultureIgnoreCase).ToList();
        // a tag you've used before keeps the way it was spelled
        var known = AllLabels().ToDictionary(t => t, t => t, StringComparer.CurrentCultureIgnoreCase);
        clean = clean.Select(t => known.TryGetValue(t, out var k) && !f.Labels.Contains(t, StringComparer.CurrentCultureIgnoreCase) ? k : t).ToList();
        if (clean.SequenceEqual(f.Labels)) return;
        f.Labels = clean;
        await SaveAndRaiseAsync();
    }

    /// <summary>Renames a tag on every project that has it ("" takes it off them all). How many had it.</summary>
    public async Task<int> RenameLabelAsync(string label, string? name)
    {
        var n = GitHubUpdates.CleanLabel(name);
        int count = 0;
        foreach (var f in Following.Items)
        {
            var i = f.Labels.FindIndex(t => string.Equals(t, label, StringComparison.CurrentCultureIgnoreCase));
            if (i < 0) continue;
            count++;
            f.Labels.RemoveAt(i);
            if (n.Length > 0 && !f.Labels.Contains(n, StringComparer.CurrentCultureIgnoreCase)) f.Labels.Insert(i, n);
        }
        if (count > 0) await SaveAndRaiseAsync();
        return count;
    }

    /// <summary>A project's note ("" when it's only spaces).</summary>
    public async Task SetNoteAsync(GitHubFollow f, string? note)
    {
        var n = string.IsNullOrWhiteSpace(note) ? "" : note!;
        if (n == f.Note) return;
        f.Note = n;
        await SaveAndRaiseAsync();
    }

    public Task SaveFollowingAsync() => _store.SetSecureAsync(FollowingKey, JsonSerializer.Serialize(Following, Json));

    private void RaiseFollowing() => FollowingChanged?.Invoke();

    /// <summary>The timer for the projects you follow (none while there are none, or when they're checked only by hand).</summary>
    public void ApplyFollowTimer()
    {
        _followTimer.Stop();
        if (Following.Items.Count == 0 || Following.EveryMinutes <= 0) return;
        _followTimer.Interval = TimeSpan.FromMinutes(Math.Max(10, Following.EveryMinutes));
        _followTimer.Start();
    }

    /// <summary>On unlock: the timer, and a check a little later when the last one was a while ago.</summary>
    private async Task StartFollowingAsync()
    {
        ApplyFollowTimer();
        if (Following.Items.Count == 0 || Following.EveryMinutes <= 0) return;
        if (Following.CheckedAt is { } at && DateTime.Now - at < _followTimer.Interval) return;
        await Task.Delay(TimeSpan.FromSeconds(20));
        if (Crypto.IsUnlocked) await CheckFollowingAsync(quiet: false);
    }

    // ----- following and letting go -----

    /// <summary>Follows a project ("owner/name"): it's read at once. (the project, null) when it worked — or when you follow it already; else what went wrong.</summary>
    public async Task<(GitHubFollow? Item, string? Problem)> FollowAsync(string fullName)
    {
        await LoadAsync();
        if (GitHubUpdates.ParseRepo(fullName) is not { } name) return (null, "That doesn't look like a GitHub project — paste its link, or type owner/name.");
        if (FindFollowed(name) is { } have) return (have, null);
        if (!_web.IsAvailable) return (null, _web.Enabled ? "Satchel is offline." : "Online features are off (Settings → Sidebar & online).");
        var item = new GitHubFollow { FullName = name, AddedAt = DateTime.Now };
        var r = await CheckOneAsync(item, force: true);
        if (r.Limited) return (null, "GitHub's limit is used up for now — try again in a while" + (HasFollowToken ? "." : " (a token raises it: connect with one under Yours)."));
        if (r.NotFound) return (null, $"GitHub doesn't have a project called “{name}” — or it's private.");
        if (item.Repo == null) return (null, "Couldn't reach GitHub.");
        if (FindFollowed(item.FullName) is { } renamed) return (renamed, null);
        Following.Items.Add(item);
        await SaveFollowingAsync();
        ApplyFollowTimer();
        RaiseFollowing();
        return (item, null);
    }

    /// <summary>Stops following it; where it was (for Undo), −1 when it wasn't followed.</summary>
    public async Task<int> UnfollowAsync(GitHubFollow item)
    {
        var i = Following.Items.IndexOf(item);
        if (i < 0) return -1;
        Following.Items.RemoveAt(i);
        await SaveFollowingAsync();
        ApplyFollowTimer();
        RaiseFollowing();
        return i;
    }

    /// <summary>Undo: follows it again where it was, with everything read of it.</summary>
    public async Task RestoreFollowAsync(GitHubFollow item, int index)
    {
        if (FindFollowedKey(item.Key) != null) return;
        Following.Items.Insert(Math.Clamp(index, 0, Following.Items.Count), item);
        await SaveFollowingAsync();
        ApplyFollowTimer();
        RaiseFollowing();
    }

    /// <summary>You've seen its updates (or every project's, with none given).</summary>
    public async Task MarkSeenAsync(GitHubFollow? only = null)
    {
        IEnumerable<GitHubFollow> list = only != null ? new[] { only } : Following.Items;
        if (!list.Any(GitHubUpdates.IsNew)) return;
        foreach (var f in list) GitHubUpdates.MarkSeen(f);
        await SaveFollowingAsync();
        RaiseFollowing();
    }

    /// <summary>What counts as an update changes: read again by the new rule, and what it has then counts as seen.</summary>
    public async Task SetWatchAsync(GitHubFollow f, string watch)
    {
        // an issue or a pull request: closing, merging, reopening and its comments count, always
        if (f.IsIssue || f.Watch == watch) return;
        f.Watch = watch;
        f.Primed = false;
        f.LastKey = "";
        f.SeenKey = "";
        f.SeenAt = null;
        if (watch == GitHubWatch.Commits) f.Etags.Remove("commits");
        await SaveFollowingAsync();
        RaiseFollowing();
        await CheckFollowingAsync(quiet: true, only: f.Key);
    }

    // ----- checking -----

    /// <summary>
    /// Checks the projects you follow — the ones checked longest ago first. Without a token GitHub allows 60 requests an hour, shared
    /// with your own repositories: a few projects per check, each at most every two hours. With one: all of them, each time. An
    /// unchanged project answers "not modified". Unless <paramref name="quiet"/>, says what's new. <paramref name="only"/> checks one
    /// (its <see cref="GitHubFollow.Key"/>: "owner/name", or "owner/name#123" for an issue or a pull request).
    /// </summary>
    public async Task<List<GitHubChange>> CheckFollowingAsync(bool quiet, bool force = false, string? only = null)
    {
        var changes = new List<GitHubChange>();
        // a check under way (the timer's, say): this one waits for it, then goes
        for (int i = 0; i < 600 && _followBusy; i++) await Task.Delay(100);
        if (_followBusy || !Crypto.IsUnlocked) return changes;
        await LoadAsync();
        var following = Following;
        if (following.Items.Count == 0 || !_web.IsAvailable) return changes;
        _followBusy = true;
        RaiseFollowing();
        bool limited = false;
        try
        {
            var now = DateTime.Now;
            int budget = HasFollowToken ? 400 : force || only != null ? 24 : 10;
            // 2.0.0: ones followed with many at once and not read yet go first (never checked), with more of the hour
            if (only == null && following.Items.Any(GitHubUpdates.IsWaiting)) budget = Math.Max(budget, ManyBudget);
            var minAge = HasFollowToken ? TimeSpan.FromMinutes(5) : TimeSpan.FromHours(2);
            var due = following.Items
                .Where(f => only != null ? string.Equals(f.Key, only, StringComparison.OrdinalIgnoreCase) : force || f.CheckedAt is not { } at || now - at >= minAge)
                .OrderBy(f => f.CheckedAt ?? DateTime.MinValue).ToList();
            var missing = new List<string>();
            foreach (var f in due)
            {
                if (budget <= 0) break;
                bool waiting = GitHubUpdates.IsWaiting(f);
                var r = await CheckOneAsync(f, force: force || only != null);
                budget -= r.Spent;
                if (r.Change != null) changes.Add(r.Change);
                if (r.Limited) { limited = true; break; }
                // 2.0.0: one followed with many at once that GitHub doesn't have (or not for this token) isn't followed after all —
                // nor one that turns out to be renamed to one you follow
                if (waiting && (r.NotFound || following.Items.Any(x => x != f && string.Equals(x.Key, f.Key, StringComparison.OrdinalIgnoreCase))))
                {
                    following.Items.Remove(f);
                    if (r.NotFound) missing.Add(f.Key);
                    continue;
                }
                // 2.0.0: how lively it is — once a day with a token, every three days without (and only with enough of the budget left;
                // not yet for one just read for the first time without a token: the others waiting go first)
                if (HealthReads && !r.Failed && !r.NotFound && !f.IsIssue && (HasFollowToken || !waiting))
                {
                    bool full = HealthDue(f, now, HasFollowToken, byHand: only != null) && (HasFollowToken || budget >= GitHubAlive.Cost);
                    bool weeks = !full && f.Health is { WeeksPending: true } && budget > 0;
                    if (full || weeks)
                    {
                        var (spent, healthLimited) = await CheckHealthAsync(f, FollowToken, weeksOnly: !full);
                        budget -= spent;
                        if (healthLimited) { limited = true; break; }
                    }
                }
            }
            if (only == null) following.CheckedAt = now;
            following.LastError = limited
                ? HasFollowToken ? "GitHub's hourly limit is used up — the rest at the next check." : "GitHub's limit for requests without a token is used up for now (60 an hour) — the rest at the next check. A token raises it."
                : "";
            await SaveFollowingAsync();
            if (!quiet && following.Notify) AnnounceFollowing(changes);
            // 2.0.0: said even in a quiet check — you asked for them a moment ago (a hidden private tab says nothing)
            if (missing.Count > 0 && !Core.PrivacyState.IsTabHidden("GitHub")) _toasts.Warning(GitHubUpdates.MissingText(missing));
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            following.LastError = "The check stopped: " + ex.Message;
        }
        catch (Exception ex)
        {
            App.Log("GitHub following check", ex);
            following.LastError = "The check stopped: " + ex.Message;
        }
        finally
        {
            _followBusy = false;
            RaiseFollowing();
        }
        return changes;
    }

    /// <summary>
    /// Reads one project: the project itself when first followed and twice a day (stars, description, a new name), its releases, its
    /// tags when it has no releases, its latest commits when every commit counts. Says what came out since the last check.
    /// </summary>
    private async Task<FollowCheck> CheckOneAsync(GitHubFollow f, bool force)
    {
        // 2.0.0: an issue or a pull request
        if (f.IsIssue) return await CheckIssueAsync(f, force);
        int spent = 0;
        var now = DateTime.Now;
        // 2.0.0: read with the token of the account shown, else of any account that has one
        var token = FollowToken;
        var before = f.LastKey;
        var beforeAt = f.CheckedAt;
        // 2.0.0: archived since the last check is news (not on the first read)
        bool wasPrimed = f.Primed, wasArchived = f.Repo?.Archived ?? true;
        var path = "/repos/" + f.FullName;
        // 2.0.0: the version you have, read again from its program
        ReadHave(f);

        // the project itself (nothing read of it yet: no "not modified" either)
        if (f.Repo == null) f.Etags.Remove("repo");
        if (f.Repo == null || force || f.RepoCheckedAt is not { } rc || now - rc > TimeSpan.FromHours(12))
        {
            var (status, body, isLimited) = await GetFollowedAsync(path, token, f, "repo");
            spent++;
            if (isLimited) return new FollowCheck(spent, null, true, false, false);
            if (status == HttpStatusCode.NotFound)
            {
                f.Error = "GitHub can't find it any more — deleted, renamed away or made private?";
                f.CheckedAt = now;
                return new FollowCheck(spent, null, false, true, false);
            }
            if (body != null)
            {
                using var doc = JsonDocument.Parse(body);
                var repo = ReadRepo(doc.RootElement);
                if (repo.FullName.Contains('/'))
                {
                    // renamed or moved: GitHub answers for the new name
                    if (!string.Equals(repo.FullName, f.FullName, StringComparison.Ordinal)) { f.FullName = repo.FullName; path = "/repos/" + f.FullName; }
                    f.Repo = repo;
                }
            }
            else if (status != HttpStatusCode.NotModified) return Failed();
            f.RepoCheckedAt = now;
            // 2.0.0: its stars today ("stars lately" for the biggest projects)
            GitHubAlive.CountStars(f, now);
            if (f.Repo?.OwnerAvatarUrl is { Length: > 0 } url && (url != f.AvatarUrl || f.Avatar == null))
            {
                f.Avatar = await _web.GetImageAsync(url + (url.Contains('?') ? "&" : "?") + "s=96", 96) ?? f.Avatar;
                f.AvatarUrl = url;
            }
        }

        // its releases
        {
            var (status, body, isLimited) = await GetFollowedAsync(path + "/releases?per_page=10", token, f, "releases");
            spent++;
            if (isLimited) return new FollowCheck(spent, null, true, false, false);
            if (body != null)
            {
                var list = ReadReleases(body, notes: true).Where(r => !r.Draft).OrderByDescending(r => r.PublishedAt ?? DateTime.MinValue).ToList();
                foreach (var r in list.Skip(NotesKept)) r.Body = "";
                f.Releases = list;
            }
            else if (status != HttpStatusCode.NotModified) return Failed();
        }

        // tags, for a project with no releases
        if (!f.WatchesCommits && f.Releases.Count == 0)
        {
            var (status, body, isLimited) = await GetFollowedAsync(path + "/tags?per_page=10", token, f, "tags");
            spent++;
            if (isLimited) return new FollowCheck(spent, null, true, false, false);
            if (body != null) f.Tags = MergeTags(f.Tags, ReadTags(body), f.Primed ? now : null);
            else if (status != HttpStatusCode.NotModified) return Failed();
        }

        // every commit, when every commit counts
        if (f.WatchesCommits)
        {
            var (status, body, isLimited) = await GetFollowedAsync(path + "/commits?per_page=10", token, f, "commits");
            spent++;
            if (isLimited) return new FollowCheck(spent, null, true, false, false);
            if (body != null) f.Commits = ReadCommits(body);
            else if (status != HttpStatusCode.NotModified) return Failed();
        }

        f.Error = "";
        f.CheckedAt = now;
        var updates = GitHubUpdates.Of(f);
        GitHubChange? change = null;
        if (!f.Primed)
        {
            // just followed (or what counts changed): what it has now is known; later ones are news
            GitHubUpdates.MarkSeen(f);
            f.Primed = true;
        }
        else
        {
            var fresh = GitHubUpdates.NewerThan(updates, before, beforeAt);
            // 2.0.0: snoozed — quiet until the time's up, or (snoozed till its next release) a release wakes it, and is news
            if (f.SnoozedTillRelease && GitHubUpdates.WakesIt(f, fresh)) f.SnoozedTillRelease = false;
            if (fresh.Count > 0 && f.Notify && !GitHubUpdates.IsSnoozed(f, now)) change = new GitHubChange(f.FullName, GitHubUpdates.Describe(f, fresh, updates.Count), fresh[0].Url);
        }
        // 2.0.0: archived — read-only from now on (that wakes one snoozed: nothing more is coming)
        if (wasPrimed && !wasArchived && f.Repo?.Archived == true)
        {
            f.SnoozedTillRelease = false;
            f.SnoozedUntil = null;
            if (f.Notify)
                change = change == null ? new GitHubChange(f.FullName, GitHubAlive.ArchivedNews(f), f.HtmlUrl) : change with { Text = change.Text + " — and it was archived" };
        }
        // 2.0.0: a snooze whose time is up goes
        if (f.SnoozedUntil is { } until && until <= now) f.SnoozedUntil = null;
        f.LastKey = updates.FirstOrDefault()?.Key ?? "";
        return new FollowCheck(spent, change, false, false, false);

        FollowCheck Failed()
        {
            f.Error = "Couldn't read it from GitHub just now.";
            f.CheckedAt = now;
            return new FollowCheck(spent, null, false, false, true);
        }
    }

    /// <summary>Tags as read now, keeping when each was first seen; new ones are dated <paramref name="foundAt"/> (none on a first read).</summary>
    private static List<GitHubTag> MergeTags(List<GitHubTag> old, List<GitHubTag> now, DateTime? foundAt)
    {
        var known = old.GroupBy(t => t.Name, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        foreach (var t in now) t.FoundAt = known.TryGetValue(t.Name, out var k) ? k.FoundAt : foundAt;
        return now;
    }

    public static List<GitHubTag> ReadTags(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var list = new List<GitHubTag>();
        if (doc.RootElement.ValueKind != JsonValueKind.Array) return list;
        foreach (var e in doc.RootElement.EnumerateArray())
        {
            if (e.ValueKind != JsonValueKind.Object) continue;
            var name = Str(e, "name");
            if (name.Length == 0) continue;
            list.Add(new GitHubTag { Name = name, Sha = e.TryGetProperty("commit", out var c) ? Str(c, "sha") : "" });
        }
        return list;
    }

    /// <summary>A request for a followed project that sends back GitHub's last ETag: (status, the body when it changed, whether the limit stopped it).</summary>
    private async Task<(HttpStatusCode Status, string? Body, bool Limited)> GetFollowedAsync(string path, string token, GitHubFollow f, string what)
    {
        f.Etags.TryGetValue(what, out var etag);
        var (status, body, newTag, limited) = await SendConditionalAsync(path, token, etag);
        if (status == HttpStatusCode.OK && body != null)
        {
            if (newTag is { Length: > 0 }) f.Etags[what] = newTag;
            else f.Etags.Remove(what);
        }
        return (status, status == HttpStatusCode.OK ? body : null, limited);
    }

    private async Task<(HttpStatusCode Status, string? Body, string? Etag, bool Limited)> SendConditionalAsync(string path, string token, string? etag)
    {
        if (!_web.IsAvailable) return (0, null, null, false);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, Api + path);
            if (token.Length > 0) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            if (!string.IsNullOrEmpty(etag)) request.Headers.TryAddWithoutValidation("If-None-Match", etag);
            using var response = await SendRawAsync(request).ConfigureAwait(false);
            int remaining = ReadRate(response, token);
            var tag = response.Headers.ETag?.ToString();
            if (response.StatusCode == HttpStatusCode.NotModified) return (response.StatusCode, null, etag, false);
            if (!response.IsSuccessStatusCode)
            {
                bool limited = (int)response.StatusCode == 429
                               || (response.StatusCode == HttpStatusCode.Forbidden && (remaining == 0 || response.Headers.RetryAfter != null));
                return (response.StatusCode, null, null, limited);
            }
            return (response.StatusCode, await response.Content.ReadAsStringAsync().ConfigureAwait(false), tag, false);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException)
        {
            return (0, null, null, false);
        }
    }

    private void AnnounceFollowing(List<GitHubChange> changes)
    {
        // a private tab that's hidden says nothing (the toasts would show what you follow)
        if (changes.Count == 0 || Core.PrivacyState.IsTabHidden("GitHub")) return;
        const string title = "GitHub · following";
        if (changes.Count <= 3)
            foreach (var c in changes)
                _notifications.Notify(NotificationSort.News, c.Text, title, page: "GitHub", parameter: FollowPrefix + c.Repo, durationMs: 9000);
        else
            _notifications.Notify(NotificationSort.News, GitHubUpdates.NewsText(changes) + ": " + string.Join(" · ", changes.Take(3).Select(c => c.Text)) + " …",
                title, page: "GitHub", parameter: FollowPrefix, durationMs: 12000);
    }

    // ----- finding projects to follow -----

    /// <summary>
    /// Projects to pick from: a search ("search", words), someone's own projects ("profile", their username) or the ones you starred
    /// ("stars"). (the projects, null) — or ([], what went wrong).
    /// </summary>
    public async Task<(List<GitHubRepo> Repos, string? Problem)> FindProjectsAsync(string kind, string value)
    {
        await LoadAsync();
        if (!_web.IsAvailable) return ([], _web.Enabled ? "Satchel is offline." : "Online features are off (Settings → Sidebar & online).");
        string path = kind switch
        {
            "search" => "/search/repositories?per_page=12&q=" + Uri.EscapeDataString(value),
            "profile" => $"/users/{Uri.EscapeDataString(value)}/repos?per_page=100&sort=pushed&type=owner",
            "stars" when Account.OwnToken => "/user/starred?per_page=100",
            "stars" when Account.IsConnected => $"/users/{Uri.EscapeDataString(Account.Login)}/starred?per_page=100",
            _ => ""
        };
        if (path.Length == 0) return ([], kind == "stars" ? "Connect your GitHub profile first (under Yours)." : "Type a project's link or owner/name.");
        var (status, body, _) = await SendAsync(HttpMethod.Get, path, Account.Token);
        if (body == null)
            return ([], status switch
            {
                HttpStatusCode.NotFound => kind == "profile" ? $"There's no GitHub user called “{value}”." : "Nothing found.",
                HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests => "GitHub's limit for searches is used up for a minute — try again shortly.",
                HttpStatusCode.UnprocessableEntity => "GitHub couldn't search for that.",
                0 => "Couldn't reach GitHub.",
                _ => $"GitHub answered {(int)status}."
            });
        try { return (ReadRepos(body), null); }
        catch (JsonException) { return ([], "GitHub's answer couldn't be read."); }
    }
}
