using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Satchel.Services;

/// <summary>2.0.0: a comment on an issue or a pull request you follow (the newest few are kept).</summary>
public sealed class GitHubIssueComment
{
    public long Id { get; set; }
    public string Author { get; set; } = "";
    public DateTime? At { get; set; }
    /// <summary>The start of what it says, as plain text.</summary>
    public string Text { get; set; } = "";
    public string Url { get; set; } = "";
}

/// <summary>2.0.0: what Satchel saw happen to it: "closed", "merged", "declined" (closed as not planned, or unmerged), "reopened", "ready".</summary>
public sealed class GitHubIssueEvent
{
    public string Kind { get; set; } = "";
    public DateTime? At { get; set; }
}

/// <summary>2.0.0: an issue or a pull request you follow, as last read.</summary>
public sealed class GitHubFollowedIssue
{
    public bool IsPull { get; set; }
    public string Title { get; set; } = "";
    /// <summary>"open" or "closed".</summary>
    public string State { get; set; } = "open";
    /// <summary>Why an issue was closed: "completed", "not_planned" ("" when GitHub doesn't say).</summary>
    public string StateReason { get; set; } = "";
    public bool Draft { get; set; }
    public DateTime? MergedAt { get; set; }
    public string Author { get; set; } = "";
    public string AuthorAvatarUrl { get; set; } = "";
    public int CommentCount { get; set; }
    public DateTime? CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public DateTime? ClosedAt { get; set; }
    /// <summary>GitHub's labels on it.</summary>
    public List<string> Labels { get; set; } = [];
    public string HtmlUrl { get; set; } = "";
    /// <summary>The newest comments, newest first (at most <see cref="GitHubService.CommentsKept"/>).</summary>
    public List<GitHubIssueComment> Comments { get; set; } = [];
    /// <summary>What happened to it since it was followed (and how it was then), newest first.</summary>
    public List<GitHubIssueEvent> Events { get; set; } = [];

    [JsonIgnore] public bool IsOpen => State != "closed";
    /// <summary>"open", "draft", "merged", "closed" (done) or "declined" (an issue closed as not planned, a pull request closed unmerged).</summary>
    [JsonIgnore]
    public string Status => IsOpen ? IsPull && Draft ? "draft" : "open"
        : MergedAt != null ? "merged"
        : IsPull || StateReason == "not_planned" ? "declined" : "closed";
    [JsonIgnore] public string KindWord => IsPull ? "pull request" : "issue";
}

public static partial class GitHubUpdates
{
    /// <summary>"owner/name#123" → ("owner/name", 123); anything else → null.</summary>
    public static (string FullName, int Number)? ParseIssueKey(string? key)
    {
        if (string.IsNullOrEmpty(key)) return null;
        var i = key.LastIndexOf('#');
        if (i <= 0 || !int.TryParse(key[(i + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var n) || n <= 0) return null;
        var name = key[..i];
        return name.Contains('/') ? (name, n) : null;
    }

    /// <summary>Its state in words: "Open", "Draft", "Merged", "Closed", "Closed as not planned", "Closed without merging".</summary>
    public static string StatusText(GitHubFollowedIssue? i) => i?.Status switch
    {
        null => "Not read yet",
        "draft" => "Draft",
        "merged" => "Merged",
        "closed" => "Closed",
        "declined" => i.IsPull ? "Closed without merging" : "Closed as not planned",
        _ => "Open"
    };

    /// <summary>What an event says: "Closed", "Merged", "Reopened", "Ready for review"…</summary>
    public static string EventText(string kind, GitHubFollowedIssue? i) => kind switch
    {
        "merged" => "Merged",
        "closed" => "Closed",
        "declined" => i?.IsPull == true ? "Closed without merging" : "Closed as not planned",
        "reopened" => "Reopened",
        "ready" => "Ready for review",
        _ => kind
    };

    /// <summary>An issue's updates, newest first: what happened to it and its comments.</summary>
    private static List<GitHubUpdate> IssueUpdates(GitHubFollow f)
    {
        if (f.Issue is not { } i) return [];
        var url = i.HtmlUrl.Length > 0 ? i.HtmlUrl : f.HtmlUrl;
        var list = i.Events.Select(e => new GitHubUpdate($"{e.Kind}:{e.At?.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture)}", e.Kind, EventText(e.Kind, i),
            i.Title, e.At, url)).ToList();
        list.AddRange(i.Comments.Select(c => new GitHubUpdate("comment:" + c.Id.ToString(CultureInfo.InvariantCulture), "comment",
            c.Author.Length > 0 ? c.Author : "Someone", c.Text, c.At, c.Url.Length > 0 ? c.Url : url)));
        list = list.OrderByDescending(u => u.At ?? DateTime.MinValue).ToList();
        // its start, always last: the newest update seen is always one that's listed (a time from GitHub's clock is never compared with this PC's)
        list.Add(new GitHubUpdate("opened", "opened", "Opened", i.Author.Length > 0 ? "by " + i.Author : "", i.CreatedAt, url));
        return list;
    }

    /// <summary>"3 projects you follow have news" — issues and pull requests named as such (2.0.0).</summary>
    public static string NewsText(IReadOnlyCollection<GitHubChange> changes)
    {
        int issues = changes.Count(c => ParseIssueKey(c.Repo) != null);
        var what = issues == 0 ? "projects" : issues == changes.Count ? "issues and pull requests" : "projects, issues and pull requests";
        return $"{changes.Count} {what} you follow have news";
    }

    /// <summary>"12 projects" — "12 projects, 2 issues, 1 pull request" with those (2.0.0).</summary>
    public static string CountText(IReadOnlyCollection<GitHubFollow> items)
    {
        int projects = items.Count(f => !f.IsIssue), pulls = items.Count(f => f.Issue?.IsPull == true), issues = items.Count - projects - pulls;
        var parts = new List<string>();
        if (projects > 0 || items.Count == projects) parts.Add(Plural(projects, "project", "projects"));
        if (issues > 0) parts.Add(Plural(issues, "issue", "issues"));
        if (pulls > 0) parts.Add(Plural(pulls, "pull request", "pull requests"));
        return string.Join(", ", parts);
        static string Plural(int n, string one, string many) => n == 1 ? "1 " + one : $"{n:#,0} {many}";
    }

    /// <summary>What's new in an issue or a pull request, for its "new" pill: "merged", "closed · 1 new comment", "3 new comments".</summary>
    public static string IssueNewsText(List<GitHubUpdate> unseen)
    {
        var state = unseen.FirstOrDefault(u => u.Kind is not ("comment" or "opened"));
        int comments = unseen.Count(u => u.Kind == "comment");
        var words = comments == 1 ? "1 new comment" : $"{comments} new comments";
        if (state == null) return words;
        return state.Kind switch { "merged" => "merged", "reopened" => "reopened", "ready" => "ready for review", _ => "closed" } + (comments > 0 ? " · " + words : "");
    }

    /// <summary>The toast for news of an issue or a pull request: "terminal #812 is merged — Fix the cursor", "… 2 new comments".</summary>
    private static string DescribeIssue(GitHubFollow f, List<GitHubUpdate> fresh)
    {
        var where = f.ShortName;
        var title = f.Issue?.Title is { Length: > 0 } t ? " — " + t : "";
        var state = fresh.FirstOrDefault(u => u.Kind is not ("comment" or "opened"));
        int comments = fresh.Count(u => u.Kind == "comment");
        var also = comments == 0 ? "" : comments == 1 ? " (and a new comment)" : $" ({comments} new comments too)";
        if (state != null)
            return state.Kind switch
            {
                "merged" => $"{where} is merged{title}{also}",
                "closed" => $"{where} is closed{title}{also}",
                "declined" => $"{where} is {(f.Issue?.IsPull == true ? "closed without merging" : "closed as not planned")}{title}{also}",
                "reopened" => $"{where} is open again{title}{also}",
                "ready" => $"{where} is ready for review{title}{also}",
                _ => $"{where}: {state.Title}{title}{also}"
            };
        var newest = fresh.FirstOrDefault(u => u.Kind == "comment");
        if (newest == null) return $"{where} has news{title}";
        return comments == 1 ? $"{where}: a new comment from {newest.Title}{title}" : $"{where}: {comments} new comments{title}";
    }

    /// <summary>A comment's text as one plain line: no HTML, pictures, quotes' marks or runs of spaces; about 300 characters.</summary>
    public static string CommentText(string? body)
    {
        if (string.IsNullOrWhiteSpace(body)) return "";
        // line ends first: a picture's line is one only up to its end
        var text = HtmlComment().Replace(body.Replace("\r", ""), "");
        text = HtmlTag().Replace(text, " ");
        text = PictureLine().Replace(text, "");
        text = WebUtility.HtmlDecode(text);
        // quotes' marks, code fences, a heading's or a list's mark go; a link keeps its words, bold and code their text
        var lines = text.Split('\n').Select(l => LineMark().Replace(l.Trim().TrimStart('>').Trim(), "")).Where(l => l.Length > 0 && !l.StartsWith("```", StringComparison.Ordinal));
        var one = MarkdownLink().Replace(string.Join(" ", lines), "$1").Replace("**", "").Replace("`", "");
        one = Spaces().Replace(one, " ").Trim();
        return one.Length > 300 ? one[..299].TrimEnd() + "…" : one;
    }

    [GeneratedRegex(@"\s{2,}")]
    private static partial Regex Spaces();
    [GeneratedRegex(@"!?\[([^\]]*)\]\([^)\s]*\)")]
    private static partial Regex MarkdownLink();
    [GeneratedRegex(@"^(?:#{1,6}|[-*+]|\d{1,3}\.)\s+")]
    private static partial Regex LineMark();

    [GeneratedRegex(@"^([A-Za-z0-9](?:[A-Za-z0-9]|-(?=[A-Za-z0-9])){0,38})/([A-Za-z0-9._-]{1,100})\s*#(\d{1,9})$")]
    private static partial Regex IssueShorthand();
}

public sealed partial class GitHubService
{
    /// <summary>The newest comments of an issue that are kept.</summary>
    public const int CommentsKept = 10;

    /// <summary>An issue or a pull request you follow.</summary>
    public GitHubFollow? FindFollowedIssue(string fullName, int number) =>
        Following.Items.FirstOrDefault(f => f.Number == number && string.Equals(f.FullName, fullName, StringComparison.OrdinalIgnoreCase));

    /// <summary>What you follow by its key: "owner/name" (a project) or "owner/name#123" (an issue or a pull request).</summary>
    public GitHubFollow? FindFollowedKey(string key) =>
        GitHubUpdates.ParseIssueKey(key) is { } issue ? FindFollowedIssue(issue.FullName, issue.Number) : FindFollowed(key);

    /// <summary>
    /// Follows an issue or a pull request: read at once. (it, null) when it worked — or when you follow it already; else what went
    /// wrong. When you follow its project, it goes into the project's group.
    /// </summary>
    public async Task<(GitHubFollow? Item, string? Problem)> FollowIssueAsync(string fullName, int number)
    {
        await LoadAsync();
        if (FindFollowedIssue(fullName, number) is { } have) return (have, null);
        if (!_web.IsAvailable) return (null, _web.Enabled ? "Satchel is offline." : "Online features are off (Settings → Sidebar & online).");
        var item = new GitHubFollow { FullName = fullName, Number = number, AddedAt = DateTime.Now };
        var r = await CheckIssueAsync(item, force: true);
        if (r.Limited) return (null, "GitHub's limit is used up for now — try again in a while" + (HasFollowToken ? "." : " (a token raises it: connect with one under Yours)."));
        if (r.NotFound) return (null, $"GitHub doesn't have #{number} in {fullName} — or the project is private.");
        if (item.Issue == null) return (null, "Couldn't reach GitHub.");
        // moved to another project meanwhile: GitHub answers for where it is now
        if (FindFollowedIssue(item.FullName, item.Number) is { } moved) return (moved, null);
        if (FindFollowed(item.FullName) is { Group.Length: > 0 } project) item.Group = project.Group;
        Following.Items.Add(item);
        await SaveFollowingAsync();
        ApplyFollowTimer();
        RaiseFollowing();
        return (item, null);
    }

    /// <summary>
    /// Reads an issue or a pull request: one request, "not modified" when nothing changed. Its newest comments are read when their
    /// number changed; a closed pull request GitHub doesn't say was merged or not is asked about once; its project (for the owner's
    /// picture) when first followed and twice a day — or not at all, when you follow the project too. Says what's new.
    /// </summary>
    private async Task<FollowCheck> CheckIssueAsync(GitHubFollow f, bool force)
    {
        int spent = 0;
        var now = DateTime.Now;
        var token = FollowToken;
        var before = f.LastKey;
        var beforeAt = f.CheckedAt;
        var old = f.Issue;
        if (old == null) f.Etags.Remove("issue");
        var path = $"/repos/{f.FullName}/issues/{f.Number.ToString(CultureInfo.InvariantCulture)}";

        var (status, body, limited) = await GetFollowedAsync(path, token, f, "issue");
        spent++;
        if (limited) return new FollowCheck(spent, null, true, false, false);
        if (status is HttpStatusCode.NotFound or HttpStatusCode.Gone)
        {
            f.Error = "GitHub can't find it any more — deleted, or its project made private?";
            f.CheckedAt = now;
            return new FollowCheck(spent, null, false, true, false);
        }
        if (body == null && status != HttpStatusCode.NotModified)
        {
            f.Error = "Couldn't read it from GitHub just now.";
            f.CheckedAt = now;
            return new FollowCheck(spent, null, false, false, true);
        }

        if (body != null)
        {
            GitHubFollowedIssue fresh;
            bool mergeKnown;
            string? movedTo;
            int number;
            using (var doc = JsonDocument.Parse(body))
            {
                (fresh, mergeKnown, movedTo, number) = ReadIssue(doc.RootElement);
            }
            // moved to another project: GitHub answers for where it is now
            if (movedTo is { Length: > 0 } && !string.Equals(movedTo, f.FullName, StringComparison.Ordinal))
            {
                f.FullName = movedTo;
                if (number > 0) f.Number = number;
                path = $"/repos/{f.FullName}/issues/{f.Number.ToString(CultureInfo.InvariantCulture)}";
            }
            // a closed pull request: merged or not (when the answer didn't say)
            if (fresh.IsPull && !fresh.IsOpen && !mergeKnown)
            {
                if (old is { MergedAt: { } known }) fresh.MergedAt = known;
                else
                {
                    var (ps, pb, _, pl) = await SendConditionalAsync($"/repos/{f.FullName}/pulls/{f.Number.ToString(CultureInfo.InvariantCulture)}", token, null);
                    spent++;
                    if (pl) return new FollowCheck(spent, null, true, false, false);
                    if (ps == HttpStatusCode.OK && pb != null)
                    {
                        using var pdoc = JsonDocument.Parse(pb);
                        fresh.MergedAt = When(pdoc.RootElement, "merged_at");
                    }
                }
            }

            // its newest comments, when there are more or fewer than last time: the last page of them (and the one before, when the
            // last has only a few) — oldest first, a hundred a page
            fresh.Comments = old?.Comments ?? [];
            if (fresh.CommentCount == 0) fresh.Comments = [];
            else if (old == null || old.CommentCount != fresh.CommentCount || fresh.Comments.Count == 0)
            {
                const int perPage = 100;
                int last = Math.Max(1, (fresh.CommentCount + perPage - 1) / perPage);
                var read = new List<GitHubIssueComment>();
                for (int page = last; page >= Math.Max(1, last - 1); page--)
                {
                    var (cs, cb, _, cl) = await SendConditionalAsync($"{path}/comments?per_page={perPage}&page={page}", token, null);
                    spent++;
                    if (cl) return new FollowCheck(spent, null, true, false, false);
                    if (cs != HttpStatusCode.OK || cb == null) break;
                    read.AddRange(ReadIssueComments(cb));
                    if (read.Count >= CommentsKept) break;
                }
                if (read.Count > 0) fresh.Comments = read.DistinctBy(c => c.Id).OrderByDescending(c => c.At ?? DateTime.MinValue).ThenByDescending(c => c.Id).Take(CommentsKept).ToList();
                // not read just now: the old count stays, so the next check reads them
                else fresh.CommentCount = old?.CommentCount ?? 0;
            }

            // what happened to it: the state now against the state then (just followed: how it is now)
            fresh.Events = old?.Events ?? [];
            var stamp = fresh.UpdatedAt ?? now;
            if (old == null)
            {
                if (!fresh.IsOpen) fresh.Events.Insert(0, new GitHubIssueEvent { Kind = fresh.Status, At = fresh.MergedAt ?? fresh.ClosedAt ?? stamp });
            }
            else if (old.IsOpen && !fresh.IsOpen)
                fresh.Events.Insert(0, new GitHubIssueEvent { Kind = fresh.Status, At = fresh.MergedAt ?? fresh.ClosedAt ?? stamp });
            else if (!old.IsOpen && fresh.IsOpen)
                fresh.Events.Insert(0, new GitHubIssueEvent { Kind = "reopened", At = stamp });
            else if (old.IsPull && old.Draft && fresh.IsOpen && !fresh.Draft)
                fresh.Events.Insert(0, new GitHubIssueEvent { Kind = "ready", At = stamp });
            if (fresh.Events.Count > 10) fresh.Events = fresh.Events.Take(10).ToList();
            f.Issue = fresh;
        }

        // its project: the owner's picture, the project's name as GitHub spells it
        if (FindFollowed(f.FullName) is { Repo: { } shared } project)
        {
            f.Repo = shared;
            f.RepoCheckedAt = project.RepoCheckedAt;
            if (project.Avatar != null)
            {
                f.Avatar = project.Avatar;
                f.AvatarUrl = project.AvatarUrl;
            }
        }
        else if (f.Repo == null || !string.Equals(f.Repo.FullName, f.FullName, StringComparison.OrdinalIgnoreCase) || f.RepoCheckedAt is not { } rc || now - rc > TimeSpan.FromHours(12))
        {
            if (f.Repo == null) f.Etags.Remove("repo");
            var (rs, rb, rl) = await GetFollowedAsync("/repos/" + f.FullName, token, f, "repo");
            spent++;
            if (rl) return new FollowCheck(spent, null, true, false, false);
            if (rb != null)
            {
                using var rdoc = JsonDocument.Parse(rb);
                var repo = ReadRepo(rdoc.RootElement);
                if (repo.FullName.Contains('/')) f.Repo = repo;
            }
            if (rb != null || rs == HttpStatusCode.NotModified) f.RepoCheckedAt = now;
            if (f.Repo?.OwnerAvatarUrl is { Length: > 0 } url && (url != f.AvatarUrl || f.Avatar == null))
            {
                f.Avatar = await _web.GetImageAsync(url + (url.Contains('?') ? "&" : "?") + "s=96", 96) ?? f.Avatar;
                f.AvatarUrl = url;
            }
        }

        f.Error = "";
        f.CheckedAt = now;
        var updates = GitHubUpdates.Of(f);
        GitHubChange? change = null;
        if (!f.Primed)
        {
            GitHubUpdates.MarkSeen(f);
            f.Primed = true;
        }
        else
        {
            var fresh = GitHubUpdates.NewerThan(updates, before, beforeAt).Where(u => u.Kind != "opened").ToList();
            // 2.0.0: snoozed — quiet until the time's up, or (snoozed till it's closed or merged) anything but a comment wakes it
            if (f.SnoozedTillRelease && GitHubUpdates.WakesIt(f, fresh)) f.SnoozedTillRelease = false;
            if (fresh.Count > 0 && f.Notify && !GitHubUpdates.IsSnoozed(f, now)) change = new GitHubChange(f.Key, GitHubUpdates.Describe(f, fresh, updates.Count), fresh[0].Url);
        }
        if (f.SnoozedUntil is { } until && until <= now) f.SnoozedUntil = null;
        f.LastKey = updates.FirstOrDefault()?.Key ?? "";
        return new FollowCheck(spent, change, false, false, false);
    }

    /// <summary>An issue or a pull request as GitHub answers it; whether it says if a pull request was merged; the project and number it's in now.</summary>
    public static (GitHubFollowedIssue Issue, bool MergeKnown, string? Project, int Number) ReadIssue(JsonElement e)
    {
        bool isPull = e.TryGetProperty("pull_request", out var pr) && pr.ValueKind == JsonValueKind.Object;
        bool mergeKnown = isPull && pr.TryGetProperty("merged_at", out _);
        var user = e.TryGetProperty("user", out var u) && u.ValueKind == JsonValueKind.Object ? u : default;
        var issue = new GitHubFollowedIssue
        {
            IsPull = isPull,
            Title = Str(e, "title"),
            State = Str(e, "state") is { Length: > 0 } s ? s : "open",
            StateReason = Str(e, "state_reason"),
            Draft = Bool(e, "draft"),
            MergedAt = isPull ? When(pr, "merged_at") : null,
            Author = user.ValueKind == JsonValueKind.Object ? Str(user, "login") : "",
            AuthorAvatarUrl = user.ValueKind == JsonValueKind.Object ? Str(user, "avatar_url") : "",
            CommentCount = Int(e, "comments"),
            CreatedAt = When(e, "created_at"),
            UpdatedAt = When(e, "updated_at"),
            ClosedAt = When(e, "closed_at"),
            HtmlUrl = Str(e, "html_url"),
            Labels = e.TryGetProperty("labels", out var labels) && labels.ValueKind == JsonValueKind.Array
                ? labels.EnumerateArray().Select(l => l.ValueKind == JsonValueKind.Object ? Str(l, "name") : l.ValueKind == JsonValueKind.String ? l.GetString() ?? "" : "")
                    .Where(l => l.Length > 0).ToList()
                : []
        };
        // "https://api.github.com/repos/owner/name"
        var repoUrl = Str(e, "repository_url");
        var i = repoUrl.IndexOf("/repos/", StringComparison.OrdinalIgnoreCase);
        var project = i >= 0 ? repoUrl[(i + 7)..].Trim('/') : null;
        return (issue, mergeKnown, project is { } p && p.Count(c => c == '/') == 1 ? p : null, Int(e, "number"));
    }

    public static List<GitHubIssueComment> ReadIssueComments(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var list = new List<GitHubIssueComment>();
        if (doc.RootElement.ValueKind != JsonValueKind.Array) return list;
        foreach (var e in doc.RootElement.EnumerateArray())
        {
            if (e.ValueKind != JsonValueKind.Object) continue;
            list.Add(new GitHubIssueComment
            {
                Id = Long(e, "id"),
                Author = e.TryGetProperty("user", out var u) && u.ValueKind == JsonValueKind.Object ? Str(u, "login") : "",
                At = When(e, "created_at"),
                Text = GitHubUpdates.CommentText(Str(e, "body")),
                Url = Str(e, "html_url")
            });
        }
        return list;
    }
}
