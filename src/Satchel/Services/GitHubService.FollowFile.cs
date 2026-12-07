using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Satchel.Security;

namespace Satchel.Services;

/// <summary>
/// 2.0.0: what you follow on GitHub, as a file (Satchel's <c>.json</c>): your groups, and each project, issue or pull request with
/// its group, tags, note, what counts as news, its toasts and the version you have. What's read from GitHub isn't in it — that's
/// read again.
/// </summary>
public sealed class GitHubFollowFile
{
    /// <summary><see cref="GitHubFollowFiles.KindName"/> — how Satchel knows its own list ("" for any other JSON).</summary>
    public string Kind { get; set; } = "";
    public int Version { get; set; } = 1;
    public DateTime? Saved { get; set; }
    public List<GitHubFollowFileGroup> Groups { get; set; } = [];
    public List<GitHubFollowFileItem> Items { get; set; } = [];
}

public sealed class GitHubFollowFileGroup
{
    public string Name { get; set; } = "";
    /// <summary>A palette key ("teal").</summary>
    public string? Color { get; set; }
    /// <summary>Folded in the list (left out when it isn't).</summary>
    public bool? Collapsed { get; set; }
}

public sealed class GitHubFollowFileItem
{
    /// <summary>"owner/name" — "owner/name#123" for an issue or a pull request.</summary>
    public string Key { get; set; } = "";
    public string? Group { get; set; }
    public List<string>? Tags { get; set; }
    public string? Note { get; set; }
    /// <summary>What counts as news (<see cref="GitHubWatch"/>) — left out for releases.</summary>
    public string? Watch { get; set; }
    /// <summary>False: no toasts (left out when it tells you).</summary>
    public bool? Notify { get; set; }
    /// <summary>The version you have.</summary>
    public string? Have { get; set; }
    public DateTime? Added { get; set; }
}

/// <summary>
/// What adding a list would do, to ask first: the ones to follow, the ones you follow that get its tags (and its note and group),
/// the ones as they are, the new groups and the lines that aren't a project.
/// </summary>
public sealed record GitHubFollowFilePlan(int Projects, int Issues, int Merged, int Already, int NewGroups, int Skipped)
{
    public int New => Projects + Issues;
    public bool Changes => New > 0 || Merged > 0 || NewGroups > 0;
}

/// <summary>2.0.0: the list as a file — written as Satchel's .json or as Markdown, and read back.</summary>
public static partial class GitHubFollowFiles
{
    public const string KindName = "satchel-github-following";
    /// <summary>How the Markdown Satchel saves begins — how it knows its own list again.</summary>
    public const string MarkdownMark = "<!-- Satchel: what I follow on GitHub";
    /// <summary>The Markdown's heading for the ones in no group (when there are groups).</summary>
    public const string LooseHeading = "Not in a group";
    /// <summary>At most this many are read from a file.</summary>
    public const int MostItems = 2000;
    private const int MostNote = 10_000;
    private const int MostTags = 30;

    private static readonly JsonSerializerOptions FileJson = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        // a file, not a web page: "—" and "é" stay as they are
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    /// <summary>The list as it is now.</summary>
    public static GitHubFollowFile From(GitHubFollowing following, DateTime now) => new()
    {
        Kind = KindName,
        Saved = Seconds(now),
        Groups = following.Groups.Select(g => new GitHubFollowFileGroup { Name = g.Name, Color = g.Color, Collapsed = g.Collapsed ? true : null }).ToList(),
        Items = following.Items.Select(f => new GitHubFollowFileItem
        {
            Key = f.Key,
            Group = f.Group.Length > 0 ? f.Group : null,
            Tags = f.Labels.Count > 0 ? [.. f.Labels] : null,
            Note = f.Note.Trim().Length > 0 ? f.Note : null,
            Watch = f.IsIssue || f.Watch == GitHubWatch.Releases ? null : f.Watch,
            Notify = f.Notify ? null : false,
            Have = f.Have.Length > 0 ? f.Have : null,
            Added = Seconds(f.AddedAt)
        }).ToList()
    };

    private static DateTime Seconds(DateTime t) => new(t.Ticks - t.Ticks % TimeSpan.TicksPerSecond, t.Kind);

    public static string ToJson(GitHubFollowFile file) => JsonSerializer.Serialize(file, FileJson);

    /// <summary>"12 projects and 2 issues or pull requests, in 3 groups".</summary>
    public static string CountText(int projects, int issues, int groups)
    {
        var s = projects + issues == 0 ? "nothing followed" : GitHubUpdates.ManyText(projects, issues);
        return groups switch { 0 => s, 1 => s + ", in 1 group", _ => $"{s}, in {groups.ToString("#,0", CultureInfo.CurrentCulture)} groups" };
    }

    /// <summary>
    /// The list in Markdown, to read or share: a heading for each group, a line for each (its link, what it is, your tags) and your
    /// note under it. Satchel reads it back with its groups, tags and notes — how each is checked stays in the .json.
    /// </summary>
    public static string ToMarkdown(GitHubFollowing following, DateTime now)
    {
        var sb = new StringBuilder();
        sb.Append(MarkdownMark).Append(" — Satchel adds it back with its groups, tags and notes: GitHub → Following → ⋯ → Add from a file. -->\n");
        sb.Append("# Following on GitHub\n\n");
        int issues = following.Items.Count(f => f.IsIssue);
        sb.Append("Saved from Satchel on ").Append(now.ToString("d MMMM yyyy", CultureInfo.CurrentCulture)).Append(": ")
            .Append(CountText(following.Items.Count - issues, issues, following.Groups.Count)).Append(".\n");
        foreach (var g in following.Groups)
            Section(g.Name, following.Items.Where(f => string.Equals(f.Group, g.Name, StringComparison.CurrentCultureIgnoreCase)));
        var loose = following.Items.Where(f => !following.Groups.Any(g => string.Equals(f.Group, g.Name, StringComparison.CurrentCultureIgnoreCase))).ToList();
        if (loose.Count > 0) Section(following.Groups.Count > 0 ? LooseHeading : null, loose);
        return sb.ToString();

        void Section(string? heading, IEnumerable<GitHubFollow> items)
        {
            sb.Append('\n');
            if (heading != null) sb.Append("## ").Append(OneLine(heading)).Append("\n\n");
            foreach (var f in items.OrderBy(f => f.Key, StringComparer.OrdinalIgnoreCase))
            {
                sb.Append("- [").Append(f.Key).Append("](").Append(UrlOf(f)).Append(')');
                var about = OneLine(f.IsIssue ? f.Issue?.Title : f.Repo?.Description).Replace('`', '\'');
                if (about.Length > 0) sb.Append(" — ").Append(about);
                foreach (var t in f.Labels) sb.Append(" `#").Append(t.Replace('`', '\'')).Append('`');
                sb.Append('\n');
                var note = f.Note.Replace("\r", "", StringComparison.Ordinal).TrimEnd();
                if (note.Trim().Length == 0) continue;
                // the note: a paragraph of its own under its line (indented, so it stays with it)
                sb.Append('\n');
                foreach (var line in note.Split('\n')) sb.Append("  ").Append(line.TrimEnd()).Append('\n');
                sb.Append('\n');
            }
        }
    }

    private static string UrlOf(GitHubFollow f) => f.IsIssue
        ? $"https://github.com/{f.FullName}/{(f.Issue?.IsPull == true ? "pull" : "issues")}/{f.Number}"
        : "https://github.com/" + f.FullName;

    private static string OneLine(string? s) => string.Join(' ', (s ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>
    /// A list Satchel saved — its .json or its Markdown. Null when the text is something else; then <paramref name="problem"/> says
    /// when it's one of Satchel's that can't be read.
    /// </summary>
    public static GitHubFollowFile? Read(string? text, out string? problem)
    {
        problem = null;
        var s = (text ?? "").TrimStart('﻿', ' ', '\t', '\r', '\n');
        if (s.StartsWith(MarkdownMark, StringComparison.Ordinal)) return ReadMarkdown(s);
        if (!s.StartsWith('{')) return null;
        try
        {
            var file = JsonSerializer.Deserialize<GitHubFollowFile>(s, FileJson);
            if (file == null || !string.Equals(file.Kind, KindName, StringComparison.OrdinalIgnoreCase)) return null;
            file.Groups = (file.Groups ?? []).Where(g => g != null).ToList();
            file.Items = (file.Items ?? []).Where(i => i != null).Take(MostItems).ToList();
            return file;
        }
        catch (JsonException ex)
        {
            if (s.Contains(KindName, StringComparison.OrdinalIgnoreCase))
                problem = "It's a list Satchel saved, but it's damaged" + (ex.LineNumber is { } line ? $" (line {line + 1})" : "") + " — nothing was added.";
            return null;
        }
    }

    /// <summary>The Markdown Satchel saves: "## group" headings, "- [owner/name](link) — what it is `#tag`" lines, notes indented under them.</summary>
    private static GitHubFollowFile ReadMarkdown(string text)
    {
        var file = new GitHubFollowFile { Kind = KindName };
        string group = "";
        GitHubFollowFileItem? item = null;
        var note = new List<string>();
        foreach (var raw in text.Replace("\r", "", StringComparison.Ordinal).Split('\n'))
        {
            if (raw.StartsWith("## ", StringComparison.Ordinal))
            {
                Finish();
                group = GitHubUpdates.CleanGroup(raw[3..]);
                if (string.Equals(group, LooseHeading, StringComparison.CurrentCultureIgnoreCase)) group = "";
                else if (group.Length > 0 && !file.Groups.Any(g => string.Equals(g.Name, group, StringComparison.CurrentCultureIgnoreCase)))
                    file.Groups.Add(new GitHubFollowFileGroup { Name = group });
                continue;
            }
            if (ItemLine().Match(raw) is { Success: true } m)
            {
                Finish();
                if (file.Items.Count >= MostItems) break;
                var key = GitHubUpdates.ReadInput(m.Groups["text"].Value) is ("repo" or "issue", var k) ? k
                    : GitHubUpdates.ReadInput(m.Groups["url"].Value) is ("repo" or "issue", var u) ? u : m.Groups["text"].Value;
                var tags = TagInLine().Matches(m.Groups["rest"].Value).Select(t => t.Groups[1].Value).ToList();
                item = new GitHubFollowFileItem { Key = key, Group = group.Length > 0 ? group : null, Tags = tags.Count > 0 ? tags : null };
                continue;
            }
            // under a line: its note (indented), blank lines inside it too
            if (item != null && (raw.Trim().Length == 0 || raw.StartsWith("  ", StringComparison.Ordinal) || raw.StartsWith('\t')))
            {
                note.Add(raw.StartsWith("  ", StringComparison.Ordinal) ? raw[2..] : raw.TrimStart('\t'));
                continue;
            }
            Finish();
        }
        Finish();
        return file;

        void Finish()
        {
            if (item == null) return;
            var n = string.Join('\n', note).Trim('\n').TrimEnd();
            if (n.Trim().Length > 0) item.Note = n;
            file.Items.Add(item);
            item = null;
            note.Clear();
        }
    }

    // ----- tidying what a file says -----

    public static List<string> CleanTags(IEnumerable<string?>? tags) => (tags ?? []).Select(GitHubUpdates.CleanLabel).Where(t => t.Length > 0)
        .Distinct(StringComparer.CurrentCultureIgnoreCase).Take(MostTags).ToList();

    public static string CleanNote(string? note)
    {
        var s = (note ?? "").Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').TrimEnd();
        if (s.Trim().Length == 0) return "";
        return s.Length > MostNote ? s[..MostNote].TrimEnd() : s;
    }

    public static string CleanHave(string? have)
    {
        var s = OneLine(have);
        return s.Length > 60 ? s[..60].TrimEnd() : s;
    }

    public static bool IsGroupColor(string? color) => color != null && Core.Palettes.Tags.Any(t => t.Key == color);

    /// <summary>"owner/name" or "owner/name#123" from what a file says (a link works too); null when it's neither.</summary>
    public static string? KeyOf(string? text) => GitHubUpdates.ReadInput(text) is ("repo" or "issue", var key) ? key : null;

    /// <summary>"- [owner/name](https://github.com/owner/name) — what it is `#tag`" (or "* […](…)").</summary>
    [GeneratedRegex(@"^[-*] \[(?<text>[^\]]+)\]\((?<url>[^)\s]+)\)(?<rest>.*)$")]
    private static partial Regex ItemLine();

    [GeneratedRegex(@"`#([^`]+)`")]
    private static partial Regex TagInLine();
}

public sealed partial class GitHubService
{
    /// <summary>2.0.0: what adding a list would do (nothing changes) — see <see cref="AddFollowFileAsync"/>.</summary>
    public GitHubFollowFilePlan PlanFollowFile(GitHubFollowFile file)
    {
        int projects = 0, issues = 0, merged = 0, already = 0, skipped = 0;
        var groups = new HashSet<string>(StringComparer.CurrentCultureIgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var g in file.Groups) Group(g.Name);
        foreach (var x in file.Items)
        {
            if (GitHubFollowFiles.KeyOf(x.Key) is not { } key) { skipped++; continue; }
            if (!seen.Add(key)) continue;
            if (FindFollowedKey(key) is { } f)
            {
                bool tags = GitHubFollowFiles.CleanTags(x.Tags).Any(t => !f.Labels.Contains(t, StringComparer.CurrentCultureIgnoreCase));
                bool note = f.Note.Trim().Length == 0 && GitHubFollowFiles.CleanNote(x.Note).Length > 0;
                bool group = f.Group.Length == 0 && GitHubUpdates.CleanGroup(x.Group).Length > 0;
                if (group) Group(x.Group);
                if (tags || note || group) merged++;
                else already++;
                continue;
            }
            Group(x.Group);
            if (key.Contains('#')) issues++;
            else projects++;
        }
        return new GitHubFollowFilePlan(projects, issues, merged, already, groups.Count, skipped);

        void Group(string? name)
        {
            var n = GitHubUpdates.CleanGroup(name);
            if (n.Length > 0 && FindGroup(n) == null) groups.Add(n);
        }
    }

    /// <summary>
    /// 2.0.0: adds a list (a file): its groups, and the ones you don't follow yet with their group, tags, note, what counts as news,
    /// their toasts and your version — read now as far as the hour allows, the rest by the next checks (offline: all of them then);
    /// one GitHub doesn't have isn't followed. One you follow already keeps its own, and gets the list's tags — and its note and
    /// group when it has none.
    /// </summary>
    public async Task<GitHubFollowMany> AddFollowFileAsync(GitHubFollowFile file)
    {
        var result = new GitHubFollowMany();
        await LoadAsync();
        for (int i = 0; i < 600 && _followBusy; i++) await Task.Delay(100);
        if (_followBusy || !Crypto.IsUnlocked) { result.Problem = "A check of the projects you follow is still under way — try again in a moment."; return result; }
        var now = DateTime.Now;
        // a tag you've used before keeps the way it was spelled
        var known = AllLabels().ToDictionary(t => t, t => t, StringComparer.CurrentCultureIgnoreCase);
        string Spelled(string t) => known.TryGetValue(t, out var k) ? k : known[t] = t;
        foreach (var g in file.Groups) GroupOf(g.Name, g.Color, g.Collapsed == true);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var x in file.Items)
        {
            if (GitHubFollowFiles.KeyOf(x.Key) is not { } key) { result.Skipped++; continue; }
            if (!seen.Add(key)) continue;
            var tags = GitHubFollowFiles.CleanTags(x.Tags).Select(Spelled).ToList();
            var note = GitHubFollowFiles.CleanNote(x.Note);
            if (FindFollowedKey(key) is { } f)
            {
                bool changed = false;
                foreach (var t in tags.Where(t => !f.Labels.Contains(t, StringComparer.CurrentCultureIgnoreCase)))
                {
                    f.Labels.Add(t);
                    changed = true;
                }
                if (f.Note.Trim().Length == 0 && note.Length > 0) { f.Note = note; changed = true; }
                if (f.Group.Length == 0 && GroupOf(x.Group) is { Length: > 0 } g) { f.Group = g; changed = true; }
                if (changed) result.Merged++;
                else result.Already++;
                continue;
            }
            var item = GitHubUpdates.ParseIssueKey(key) is { } k ? new GitHubFollow { FullName = k.FullName, Number = k.Number } : new GitHubFollow { FullName = key };
            item.AddedAt = x.Added is { } at && at <= now ? at : now;
            item.Group = GroupOf(x.Group);
            item.Labels = tags;
            item.Note = note;
            item.Watch = !item.IsIssue && x.Watch is GitHubWatch.Prereleases or GitHubWatch.Commits ? x.Watch : GitHubWatch.Releases;
            item.Notify = x.Notify ?? true;
            item.Have = GitHubFollowFiles.CleanHave(x.Have);
            // an issue of a project in a group goes with it (as when it's followed by hand)
            if (item.IsIssue && item.Group.Length == 0 && FindFollowed(item.FullName) is { Group.Length: > 0 } project) item.Group = project.Group;
            Following.Items.Add(item);
            result.Added.Add(item);
        }
        if (result.Added.Count == 0)
        {
            if (result.Merged > 0 || result.GroupsAdded > 0) await SaveAndRaiseAsync();
            return result;
        }
        if (!_web.IsAvailable)
        {
            // kept, and read when Satchel is online again (the ones waiting come first)
            result.Offline = true;
            await SaveFollowingAsync();
            ApplyFollowTimer();
            RaiseFollowing();
            return result;
        }
        await ReadAddedAsync(result);
        return result;

        string GroupOf(string? name, string? color = null, bool collapsed = false)
        {
            var n = GitHubUpdates.CleanGroup(name);
            if (n.Length == 0) return "";
            if (FindGroup(n) is { } have) return have.Name;
            Following.Groups.Add(new GitHubFollowGroup { Name = n, Color = GitHubFollowFiles.IsGroupColor(color) ? color! : NextGroupColor(), Collapsed = collapsed });
            result.GroupsAdded++;
            return n;
        }
    }
}
