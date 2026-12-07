using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using Satchel.Security;

namespace Satchel.Services;

/// <summary>2.0.0: a list of projects on GitHub to pick from — an "awesome list"'s README, or a Markdown file of links in a project.</summary>
/// <param name="FullName">The project it's in ("owner/name").</param>
/// <param name="Path">The file ("" = the project's README).</param>
/// <param name="Ref">Its branch or tag ("" = the default branch).</param>
public sealed record GitHubListAddress(string FullName, string Path, string Ref)
{
    public bool IsReadme => Path.Length == 0;
    /// <summary>"awesome-rust", or the file's name ("TOOLS.md").</summary>
    public string Name => IsReadme ? FullName[(FullName.IndexOf('/') + 1)..] : Path[(Path.LastIndexOf('/') + 1)..];
}

/// <summary>2.0.0: a project a list names: "owner/name", what the list says of it, the heading it's under.</summary>
public sealed record GitHubListed(string Key, string Description, string Section);

/// <summary>2.0.0: what following several at once did.</summary>
public sealed class GitHubFollowMany
{
    /// <summary>The ones now followed (read now or waiting for the next check).</summary>
    public List<GitHubFollow> Added { get; } = [];
    public int Read { get; set; }
    public int Already { get; set; }
    /// <summary>GitHub doesn't have them (or not for this token): not followed.</summary>
    public List<string> Missing { get; } = [];
    public bool Limited { get; set; }
    public string? Problem { get; set; }
    public int Waiting => Added.Count(GitHubUpdates.IsWaiting);
    /// <summary>2.0.0 (a list from a file): ones you follow that got its tags, note or group.</summary>
    public int Merged { get; set; }
    /// <summary>2.0.0 (a list from a file): its groups that weren't there.</summary>
    public int GroupsAdded { get; set; }
    /// <summary>2.0.0 (a list from a file): lines that aren't a project, an issue or a pull request.</summary>
    public int Skipped { get; set; }
    /// <summary>2.0.0 (a list from a file): added while Satchel is offline — read when it's back.</summary>
    public bool Offline { get; set; }
}

public static partial class GitHubUpdates
{
    /// <summary>At most this many of a list's projects are listed.</summary>
    public const int MostListed = 1000;

    /// <summary>A link to GitHub inside other text (not "gist.github.com", "mygithub.com"); it ends where Markdown, HTML or prose would end it.</summary>
    [GeneratedRegex(@"(?<![\w.@/-])(?:https?://)?(?:www\.)?(?:api\.)?github\.com/[^\s<>""'()\[\]{}|,;*`]+|(?<![\w.-])git@github\.com:[^\s<>""'()\[\]{}|,;*`]+", RegexOptions.IgnoreCase)]
    private static partial Regex LinkInText();
    [GeneratedRegex(@"^(?:[-*+•]|\d{1,4}[.)])\s+")]
    private static partial Regex ListMarker();
    [GeneratedRegex(@"^\s{0,3}(#{1,6})\s+(.*?)\s*#*\s*$")]
    private static partial Regex Heading();
    [GeneratedRegex(@"^\s*<h([1-6])[^>]*>(.*?)</h\1>", RegexOptions.IgnoreCase)]
    private static partial Regex HtmlHeading();
    [GeneratedRegex(@"!\[[^\]]*\]\([^)]*\)")]
    private static partial Regex MarkdownImage();
    /// <summary>"([source](https://github.com/…))": a link alone in brackets says nothing of the project.</summary>
    [GeneratedRegex(@"\(\s*\[[^\]]*\]\([^)]*\)\s*\)")]
    private static partial Regex BracketedLink();
    [GeneratedRegex(@"\bhttps?://\S+", RegexOptions.IgnoreCase)]
    private static partial Regex BareUrl();
    [GeneratedRegex(@"\s[-–—]\s|:\s")]
    private static partial Regex NameCut();
    [GeneratedRegex(@"^(?:https?://)?(?:www\.)?github\.com/([^/\s]+)/([^/\s]+)/blob/([^/\s]+)/([^?#\s]+\.(?:md|markdown|mdown|mkd|txt))(?:[?#]\S*)?$", RegexOptions.IgnoreCase)]
    private static partial Regex ListFileLink();
    [GeneratedRegex(@"^(?:https?://)?raw\.githubusercontent\.com/([^/\s]+)/([^/\s]+)/(?:refs/heads/)?([^/\s]+)/([^?#\s]+\.(?:md|markdown|mdown|mkd|txt))(?:[?#]\S*)?$", RegexOptions.IgnoreCase)]
    private static partial Regex ListRawLink();

    /// <summary>2.0.0: followed with many at once and not read from GitHub yet (the next check reads it).</summary>
    public static bool IsWaiting(GitHubFollow f) => f.IsIssue ? f.Issue == null : f.Repo == null;

    /// <summary>
    /// 2.0.0: the projects, issues and pull requests in pasted text — every link to one, and lines that are only owner/name (or
    /// owner/name#123, a list's "- owner/name"); in order, each once ("owner/name", "owner/name#123"). Links to people, GitHub's own
    /// pages and other sites are left out, and so are words ("I/O library").
    /// </summary>
    public static List<string> ReadMany(string? text)
    {
        var keys = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in (text ?? "").Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            bool linked = false;
            foreach (Match m in LinkInText().Matches(line))
            {
                linked = true;
                Take(m.Value.TrimEnd('.', ':', '!', '?'));
            }
            if (linked) continue;
            var bare = ListMarker().Replace(line, "").Trim().TrimEnd('.', ',', ';', ':');
            if (bare.Contains('/') && !bare.Any(char.IsWhiteSpace)) Take(bare);
        }
        return keys;

        void Take(string s)
        {
            var (kind, value) = ReadInput(s);
            if (kind is "repo" or "issue" && seen.Add(value)) keys.Add(value);
        }
    }

    /// <summary>
    /// 2.0.0: a list of projects to pick from — a link to a Markdown file in a project ("…/blob/main/TOOLS.md", or GitHub's raw
    /// link), a project's README ("…#readme"), or a project called "awesome-something" (its README). Null for anything else.
    /// </summary>
    public static GitHubListAddress? ReadListAddress(string? input)
    {
        var s = (input ?? "").Trim().Trim('<', '>', '"', '\'', '(', ')').Trim();
        if (s.Length == 0 || s.Any(char.IsWhiteSpace)) return null;
        var m = ListFileLink().Match(s);
        if (!m.Success) m = ListRawLink().Match(s);
        if (m.Success)
        {
            if (ReadInput($"{m.Groups[1].Value}/{m.Groups[2].Value}") is not ("repo", var full)) return null;
            var path = Uri.UnescapeDataString(m.Groups[4].Value);
            if (path.Split('/').Any(p => p is "" or "." or "..")) return null;
            return new GitHubListAddress(full, path, Uri.UnescapeDataString(m.Groups[3].Value));
        }
        if (ReadInput(s) is not ("repo", var name)) return null;
        bool readme = s.EndsWith("#readme", StringComparison.OrdinalIgnoreCase);
        return readme || name[(name.IndexOf('/') + 1)..].Contains("awesome", StringComparison.OrdinalIgnoreCase) ? new GitHubListAddress(name, "", "") : null;
    }

    /// <summary>
    /// 2.0.0: the projects a list (Markdown) names, in order, each once: the first project linked on a line, with what the line says
    /// of it (without its name, links and markup) and the heading it's under. The list's own project, issues, people, other sites and
    /// code blocks are left out; at most <see cref="MostListed"/>.
    /// </summary>
    public static List<GitHubListed> ReadListProjects(string markdown, string self)
    {
        var found = new List<GitHubListed>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { self };
        string section = "";
        bool fenced = false;
        foreach (var raw in (markdown ?? "").Replace("\r", "", StringComparison.Ordinal).Split('\n'))
        {
            var line = raw.TrimEnd();
            var start = line.TrimStart();
            if (start.StartsWith("```", StringComparison.Ordinal) || start.StartsWith("~~~", StringComparison.Ordinal)) { fenced = !fenced; continue; }
            if (fenced) continue;
            if (Heading().Match(line) is { Success: true } h) { section = Plain(h.Groups[2].Value); continue; }
            if (HtmlHeading().Match(line) is { Success: true } hh) { section = Plain(hh.Groups[2].Value); continue; }
            string? key = null;
            foreach (Match m in LinkInText().Matches(line))
                if (ReadInput(m.Value.TrimEnd('.', ':', '!', '?')) is ("repo", var v)) { key = v; break; }
            if (key == null || !seen.Add(key)) continue;
            found.Add(new GitHubListed(key, ListedDescription(line), section));
            if (found.Count >= MostListed) break;
        }
        return found;
    }

    /// <summary>What a list's line says of its project: "- [ripgrep](…) - Searches fast." → "Searches fast."; a table's other cells.</summary>
    public static string ListedDescription(string line)
    {
        var s = line.Trim();
        string text;
        if (s.StartsWith('|'))
        {
            var cells = s.Trim('|').Split('|').Select(Plain).Where(c => c.Length > 0).ToList();
            text = string.Join(" · ", cells.Skip(1));
        }
        else
        {
            text = Plain(ListMarker().Replace(s, ""));
            // "name - what it is", "name: what it is", "name — what it is"
            if (NameCut().Match(text) is { Success: true } cut && cut.Index <= 80) text = text[(cut.Index + cut.Length)..];
            else text = "";
        }
        text = text.Trim().Trim('-', '–', '—', ':').Trim();
        return text.Length > 300 ? text[..299].TrimEnd() + "…" : text;
    }

    /// <summary>Markdown and HTML as plain words: no pictures, links as their text, no tags, bare addresses or emphasis.</summary>
    private static string Plain(string s)
    {
        s = MarkdownImage().Replace(s, "");
        s = BracketedLink().Replace(s, "");
        s = MarkdownLink().Replace(s, "$1");
        s = HtmlTag().Replace(s, "");
        s = LinkInText().Replace(s, "");
        s = BareUrl().Replace(s, "");
        s = s.Replace("**", "", StringComparison.Ordinal).Replace("__", "", StringComparison.Ordinal).Replace("`", "", StringComparison.Ordinal);
        s = WebUtility.HtmlDecode(s).Replace('\t', ' ');
        return Spaces().Replace(s, " ").Trim();
    }

    /// <summary>"GitHub doesn't have ghost-ship/hull (or it's private) — it isn't followed" — for one or several.</summary>
    public static string MissingText(IReadOnlyList<string> keys) => keys.Count == 1
        ? $"GitHub doesn't have {keys[0]} (or it's private) — it isn't followed"
        : $"GitHub doesn't have {keys.Count} of them (or they're private) — they aren't followed: {string.Join(", ", keys.Take(5))}{(keys.Count > 5 ? " …" : "")}";

    /// <summary>"3 projects", "1 project and 2 issues or pull requests".</summary>
    public static string ManyText(int projects, int issues) => string.Join(" and ", new[]
    {
        projects == 0 ? "" : projects == 1 ? "1 project" : projects.ToString("#,0", CultureInfo.CurrentCulture) + " projects",
        issues == 0 ? "" : issues == 1 ? "1 issue or pull request" : issues.ToString("#,0", CultureInfo.CurrentCulture) + " issues or pull requests"
    }.Where(x => x.Length > 0));
}

public sealed partial class GitHubService
{
    private const string RawFormat = "application/vnd.github.raw+json";

    /// <summary>2.0.0: of the hour's requests without a token, what a read of many may use now: what's left less 10, at most 40.</summary>
    private int ManyBudget => HasFollowToken ? 400 : Math.Clamp((FollowRate.Remaining is var left && left >= 0 ? left : 50) - 10, 0, 40);

    /// <summary>2.0.0: a list's text (Markdown) — one request: (the text, null), or (null, what went wrong).</summary>
    public async Task<(string? Text, string? Problem)> ReadListAsync(GitHubListAddress list)
    {
        await LoadAsync();
        if (!_web.IsAvailable) return (null, _web.Enabled ? "Satchel is offline." : "Online features are off (Settings → Sidebar & online).");
        var path = list.IsReadme
            ? $"/repos/{list.FullName}/readme"
            : $"/repos/{list.FullName}/contents/{string.Join('/', list.Path.Split('/').Select(Uri.EscapeDataString))}" + (list.Ref.Length > 0 ? "?ref=" + Uri.EscapeDataString(list.Ref) : "");
        var (status, body, _, limited, _) = await SendHealthAsync(path, FollowToken, null, RawFormat);
        if (body != null) return (body, null);
        if (limited) return (null, "GitHub's limit is used up for now — try again in a while" + (HasFollowToken ? "." : " (a token raises it: connect with one under Yours)."));
        return (null, status switch
        {
            HttpStatusCode.NotFound => list.IsReadme ? $"GitHub doesn't have “{list.FullName}”, or it has no README — or it's private." : $"GitHub doesn't have “{list.Path}” in {list.FullName}.",
            0 => "Couldn't reach GitHub.",
            _ => $"GitHub answered {(int)status}."
        });
    }

    /// <summary>
    /// 2.0.0: follows several at once ("owner/name", "owner/name#123"): they're listed at once, and read now as far as the hour
    /// allows (without a token: what's left of it less 10, at most 40 requests) — the rest by the next checks, first. One GitHub
    /// doesn't have isn't followed. How lively each is waits for the checks.
    /// </summary>
    public async Task<GitHubFollowMany> FollowManyAsync(IEnumerable<string> keys)
    {
        var result = new GitHubFollowMany();
        await LoadAsync();
        if (!_web.IsAvailable) { result.Problem = _web.Enabled ? "Satchel is offline." : "Online features are off (Settings → Sidebar & online)."; return result; }
        // a check under way (the timer's, say): this waits for it
        for (int i = 0; i < 600 && _followBusy; i++) await Task.Delay(100);
        if (_followBusy || !Crypto.IsUnlocked) { result.Problem = "A check of the projects you follow is still under way — try again in a moment."; return result; }
        var now = DateTime.Now;
        foreach (var key in keys)
        {
            if (FindFollowedKey(key) != null || result.Added.Any(a => string.Equals(a.Key, key, StringComparison.OrdinalIgnoreCase))) { result.Already++; continue; }
            GitHubFollow item;
            if (GitHubUpdates.ParseIssueKey(key) is { } k) item = new GitHubFollow { FullName = k.FullName, Number = k.Number, AddedAt = now };
            else if (GitHubUpdates.ParseRepo(key) is { } name) item = new GitHubFollow { FullName = name, AddedAt = now };
            else continue;
            if (item.IsIssue && FindFollowed(item.FullName) is { Group.Length: > 0 } project) item.Group = project.Group;
            Following.Items.Add(item);
            result.Added.Add(item);
        }
        if (result.Added.Count == 0) return result;
        await ReadAddedAsync(result);
        return result;
    }

    /// <summary>
    /// The ones just listed, read now as far as the hour allows (without a token: what's left of it less 10, at most 40 requests) —
    /// the rest by the next checks, first. One GitHub doesn't have isn't followed; one renamed to one you follow joins it.
    /// </summary>
    private async Task ReadAddedAsync(GitHubFollowMany result)
    {
        _followBusy = true;
        RaiseFollowing();
        try
        {
            int budget = ManyBudget;
            foreach (var f in result.Added.ToList())
            {
                if (budget <= 0) break;
                var r = await CheckOneAsync(f, force: true);
                budget -= r.Spent;
                if (r.Limited) { result.Limited = true; break; }
                if (r.NotFound)
                {
                    Following.Items.Remove(f);
                    result.Added.Remove(f);
                    result.Missing.Add(f.Key);
                    continue;
                }
                // renamed or moved to one you follow already
                if (Following.Items.Any(x => x != f && string.Equals(x.Key, f.Key, StringComparison.OrdinalIgnoreCase)))
                {
                    Following.Items.Remove(f);
                    result.Added.Remove(f);
                    result.Already++;
                    continue;
                }
                if (!GitHubUpdates.IsWaiting(f)) result.Read++;
            }
            if (result.Limited)
                Following.LastError = HasFollowToken ? "GitHub's hourly limit is used up — the rest at the next check." : "GitHub's limit for requests without a token is used up for now (60 an hour) — the rest at the next check. A token raises it.";
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            Following.LastError = "The check stopped: " + ex.Message;
        }
        finally
        {
            await SaveFollowingAsync();
            ApplyFollowTimer();
            _followBusy = false;
            RaiseFollowing();
        }
    }
}
