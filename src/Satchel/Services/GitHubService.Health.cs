using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using Satchel.Core;
using Satchel.Security;

namespace Satchel.Services;

/// <summary>2.0.0: a release's tag and when it came out — to count a project's releases a year.</summary>
public sealed class GitHubReleaseStamp
{
    public string Tag { get; set; } = "";
    public DateTime? At { get; set; }
}

/// <summary>2.0.0: a project's stars on a day, kept from the day you follow it ("stars lately" for projects too big to list their newest).</summary>
public sealed class GitHubStarCount
{
    public DateTime Day { get; set; }
    public int Stars { get; set; }
}

/// <summary>
/// 2.0.0, "Is it alive?": how lively a project you follow is — its newest commit, commits a week, its releases, its open issues and
/// how they're answered, its newest stars. Read once a day with a token, every three days without.
/// </summary>
public sealed class GitHubHealth
{
    /// <summary>When it was last read in full.</summary>
    public DateTime? CheckedAt { get; set; }
    /// <summary>The newest commit on its main branch: when (GitHub's commit date), by whom, its title and its page.</summary>
    public DateTime? LastCommitAt { get; set; }
    public string LastCommitBy { get; set; } = "";
    public string LastCommitTitle { get; set; } = "";
    public string LastCommitUrl { get; set; } = "";
    /// <summary>Its main branch has no commits at all (an empty project).</summary>
    public bool NoCommits { get; set; }
    /// <summary>Commits a week over the last 52 weeks, the oldest first (GitHub's own count; empty when not known), and when they were read.</summary>
    public List<int> Weeks { get; set; } = [];
    public DateTime? WeeksAt { get; set; }
    /// <summary>GitHub was still counting them ("202 Accepted"): they're asked for again at the next check.</summary>
    public bool WeeksPending { get; set; }
    /// <summary>Its newest 30 releases' dates, the newest first — read only when the 10 that come with every check don't reach back three years.</summary>
    public List<GitHubReleaseStamp> Releases { get; set; } = [];
    /// <summary>Its open issues (GitHub's count has the open pull requests in it) and open pull requests; −1 when not known.</summary>
    public int OpenIssues { get; set; } = -1;
    public int OpenPulls { get; set; } = -1;
    /// <summary>Issues are turned off for it.</summary>
    public bool NoIssues { get; set; }
    /// <summary>
    /// Of its newest issues (among its newest 30 issues and pull requests: the ones opened at least two days and at most a year
    /// before): how many, and how many got a reply or were closed.
    /// </summary>
    public int RecentIssues { get; set; }
    public int RecentAnswered { get; set; }
    /// <summary>How long the closed ones among them were open: the median in days (null when none was closed), and how many.</summary>
    public double? CloseDays { get; set; }
    public int ClosedCounted { get; set; }
    /// <summary>When its newest stars came, the newest first (up to 200; none for a project over 40,000 stars — GitHub lists only the first 40,000).</summary>
    public List<DateTime> StarDates { get; set; } = [];
    /// <summary><see cref="StarDates"/> holds every star it has.</summary>
    public bool StarsAll { get; set; }
    /// <summary>Its stars once a day, from the day you follow it (the last 400 days).</summary>
    public List<GitHubStarCount> StarCounts { get; set; } = [];
}

/// <summary>2.0.0, "Is it alive?": what the health of a project you follow says — its state, its tiles' words, its marks.</summary>
public static class GitHubAlive
{
    /// <summary>No commit and no release for this long: quiet.</summary>
    public const int QuietDays = 365;
    /// <summary>No commit and no release for this long: slowing down.</summary>
    public const int SlowDays = 180;
    /// <summary>Releases each check reads; when those don't reach back three years, a deeper read takes 30.</summary>
    public const int CheckedReleases = 10, DeepReleases = 30;
    /// <summary>GitHub lists only a project's first 40,000 stars.</summary>
    public const int ListedStars = 40_000;
    /// <summary>The most requests a full read takes.</summary>
    public const int Cost = 7;

    /// <summary>Its releases as known (the checks' newest 10 and the deeper read's 30), the newest first, and from when the list is complete — null: every release is in it.</summary>
    public static (List<DateTime> Dates, DateTime? CompleteFrom) ReleaseDates(GitHubFollow f)
    {
        var byTag = new Dictionary<string, DateTime>(StringComparer.Ordinal);
        var checkedOnes = f.Releases.Where(r => !r.Draft && r.PublishedAt != null).ToList();
        foreach (var r in checkedOnes) byTag[r.Tag] = r.PublishedAt!.Value;
        var deep = f.Health?.Releases.Where(s => s.At != null).ToList() ?? [];
        foreach (var s in deep) byTag.TryAdd(s.Tag, s.At!.Value);
        bool all = checkedOnes.Count < CheckedReleases || (deep.Count > 0 && deep.Count < DeepReleases);
        DateTime? from = null;
        if (!all)
        {
            from = checkedOnes.Min(r => r.PublishedAt!.Value);
            if (deep.Count >= DeepReleases && deep.Min(s => s.At!.Value) is var d && d < from) from = d;
        }
        return (byTag.Values.OrderByDescending(d => d).ToList(), from);
    }

    /// <summary>When it last changed: its newest commit on the main branch (its last push until that's read) or release, whichever is newer.</summary>
    public static DateTime? LastActivity(GitHubFollow f)
    {
        var h = f.Health;
        DateTime? commit = h?.LastCommitAt ?? (h is { NoCommits: true } ? null : f.Repo?.PushedAt);
        var dates = ReleaseDates(f).Dates;
        if (dates.Count == 0) return commit;
        return commit is { } c && c > dates[0] ? c : dates[0];
    }

    /// <summary>"active", "slowing" (half a year without a change), "quiet" (a year), "archived" — "" for an issue, or before it was read.</summary>
    public static string State(GitHubFollow f, DateTime now)
    {
        if (f.IsIssue || f.Repo == null) return "";
        if (f.Repo.Archived) return "archived";
        // nothing at all yet: from when it was made
        var last = LastActivity(f) ?? f.Repo.CreatedAt;
        if (last is not { } at) return "";
        var days = (now - at).TotalDays;
        return days >= QuietDays ? "quiet" : days >= SlowDays ? "slowing" : "active";
    }

    /// <summary>Whole years without a change (at least 1).</summary>
    private static int QuietYears(GitHubFollow f, DateTime now) =>
        Math.Max(1, (int)((now - (LastActivity(f) ?? f.Repo?.CreatedAt ?? now)).TotalDays / 365.25));

    /// <summary>"Active", "Slowing down", "Quiet for a year", "Quiet for 3 years", "Archived" ("" when not known).</summary>
    public static string StateText(GitHubFollow f, DateTime now) => State(f, now) switch
    {
        "active" => "Active",
        "slowing" => "Slowing down",
        "quiet" => QuietYears(f, now) is var y && y == 1 ? "Quiet for a year" : $"Quiet for {y} years",
        "archived" => "Archived",
        _ => ""
    };

    /// <summary>The list's mark: "quiet" or "archived" — "" for one that's alive.</summary>
    public static string Mark(GitHubFollow f, DateTime now) => State(f, now) is var s && s is "quiet" or "archived" ? s : "";

    private static string Day(DateTime d) => d.ToString("d MMM yyyy", CultureInfo.CurrentCulture);

    /// <summary>A sentence: why it's active, slowing down, quiet or archived.</summary>
    public static string Summary(GitHubFollow f, DateTime now)
    {
        var state = State(f, now);
        if (state.Length == 0) return "";
        var h = f.Health;
        var (dates, from) = ReleaseDates(f);
        if (state == "archived")
            return "Archived on GitHub: it's read-only — no more commits, releases or answers to issues."
                   + (h?.LastCommitAt is { } lc ? $" Its last commit: {Day(lc)}." : "");
        if (state == "quiet")
        {
            var parts = new List<string>
            {
                h?.LastCommitAt is { } c ? $"no commit since {Day(c)}" : h is { NoCommits: true } ? "no commits at all" : f.Repo?.PushedAt is { } p ? $"nothing pushed since {Day(p)}" : "",
                dates.Count > 0 ? $"no release since {Day(dates[0])}" : "no releases"
            };
            return Sentence(parts.Where(s => s.Length > 0), " and ");
        }
        var bits = new List<string>
        {
            h?.LastCommitAt is { } commit ? "the last commit " + Format.Relative(commit) : h is { NoCommits: true } ? "no commits yet" : f.Repo?.PushedAt is { } pushed ? "the last push " + Format.Relative(pushed) : ""
        };
        int year = dates.Count(d => d >= now.AddYears(-1));
        bool atLeast = from is { } cf && cf > now.AddYears(-1);
        bits.Add(year > 0 ? (atLeast ? $"{year}+ releases" : year == 1 ? "1 release" : $"{year} releases") + " in the last year"
            : dates.Count > 0 ? $"no release since {Day(dates[0])}" : "no releases");
        if (h is { NoIssues: false, RecentIssues: >= 3 })
        {
            double share = (double)h.RecentAnswered / h.RecentIssues;
            bits.Add(share >= 0.7 ? "most new issues get a reply" : share >= 0.35 ? "some new issues get a reply" : "few new issues get a reply");
        }
        return Sentence(bits.Where(s => s.Length > 0), "; ");
    }

    private static string Sentence(IEnumerable<string> parts, string glue)
    {
        var s = string.Join(glue, parts);
        return s.Length == 0 ? "" : char.ToUpper(s[0], CultureInfo.CurrentCulture) + s[1..] + ".";
    }

    /// <summary>"Releases a year": the last twelve months ("12", "30+") and the two calendar years before ("9 in 2025 · 14 in 2024"); null with no releases.</summary>
    public static (string Value, string Caption)? ReleasesAYear(GitHubFollow f, DateTime now)
    {
        var (dates, from) = ReleaseDates(f);
        if (dates.Count == 0) return null;
        var yearAgo = now.AddYears(-1);
        int last = dates.Count(d => d >= yearAgo);
        var value = from is { } cf && cf > yearAgo ? $"{last}+" : last.ToString(CultureInfo.CurrentCulture);
        var years = new List<string>();
        for (int y = now.Year - 1; y >= now.Year - 2; y--)
        {
            if (f.Repo?.CreatedAt is { } made && made.Year > y) break;
            var start = new DateTime(y, 1, 1);
            int n = dates.Count(d => d.Year == y);
            bool partial = from is { } c && c > start;
            if (partial && n == 0) break;
            years.Add($"{n}{(partial ? "+" : "")} in {y}");
        }
        return (value, years.Count > 0 ? string.Join(" · ", years) : "in the last twelve months");
    }

    /// <summary>
    /// Stars that came in the last <paramref name="days"/> days: (how many, at least that many, since when — when Satchel's own counts
    /// don't reach back that far); null when not known.
    /// </summary>
    public static (int Count, bool AtLeast, DateTime? Since)? StarsLately(GitHubFollow f, DateTime now, int days)
    {
        var h = f.Health;
        if (h == null || f.Repo == null) return null;
        var from = now.AddDays(-days);
        (int, bool, DateTime?)? listed = null;
        if (h.StarDates.Count > 0 || h.StarsAll)
        {
            int n = h.StarDates.Count(d => d >= from);
            if (h.StarsAll || h.StarDates[^1] < from) return (n, false, null);
            listed = (n, true, null);
        }
        // Satchel's own count a day (from the day you followed it)
        if (h.StarCounts.Count > 0)
        {
            var past = h.StarCounts.Where(s => s.Day <= from.Date).OrderByDescending(s => s.Day).FirstOrDefault();
            if (past != null) return (Math.Max(0, f.Repo.Stars - past.Stars), false, null);
            if (listed == null && h.StarCounts.MinBy(s => s.Day) is { } first && first.Day < now.Date)
                return (Math.Max(0, f.Repo.Stars - first.Stars), false, first.Day);
        }
        return listed;
    }

    /// <summary>The stars tile's words: "+57 in 30 days · +140 in 90", "200+ in 30 days", "+12 since 3 Dec", "none in 30 days" ("" when not known).</summary>
    public static string StarsText(GitHubFollow f, DateTime now)
    {
        if (StarsLately(f, now, 30) is not { } month) return "";
        if (month.Since is { } since) return $"{Plus(month.Count)} since {since.ToString("d MMM", CultureInfo.CurrentCulture)}";
        var text = month.AtLeast ? $"{month.Count.ToString("#,0", CultureInfo.CurrentCulture)}+ in 30 days" : $"{Plus(month.Count)} in 30 days";
        if (!month.AtLeast && StarsLately(f, now, 90) is { Since: null } quarter)
            text += quarter.AtLeast ? $" · {quarter.Count.ToString("#,0", CultureInfo.CurrentCulture)}+ in 90" : $" · {Plus(quarter.Count)} in 90";
        return text;

        static string Plus(int n) => n == 0 ? "none" : "+" + n.ToString("#,0", CultureInfo.CurrentCulture);
    }

    /// <summary>The open-issues tile: (label, value, caption) — issues apart from pull requests when those were counted.</summary>
    public static (string Label, string Value, string Caption) IssuesTile(GitHubFollow f)
    {
        var r = f.Repo;
        var h = f.Health;
        if (r != null && !r.HasIssues || h is { NoIssues: true })
            return ("Open issues", "—", h is { OpenPulls: >= 0 } ? $"issues are off · {Pulls(h.OpenPulls)}" : "issues are turned off");
        if (h is { OpenIssues: >= 0, OpenPulls: >= 0 })
            return ("Open issues", h.OpenIssues.ToString("#,0", CultureInfo.CurrentCulture), "and " + Pulls(h.OpenPulls));
        return ("Open issues and pull requests", (r?.OpenIssues ?? 0).ToString("#,0", CultureInfo.CurrentCulture), "GitHub counts them together");

        static string Pulls(int n) => n == 1 ? "1 open pull request" : $"{n:#,0} open pull requests";
    }

    /// <summary>How its newest issues are answered: ("9 of 12", "of its newest issues got a reply or were closed · the closed ones took about 4 days"); null when not known.</summary>
    public static (string Value, string Caption)? AnswersTile(GitHubFollow f)
    {
        if (f.Health is not { NoIssues: false, CheckedAt: not null } h) return null;
        if (h.RecentIssues == 0) return ("—", "no new issues in the last year");
        var caption = "of its newest issues got a reply or were closed";
        if (h.CloseDays is { } d) caption += " · the closed ones took " + DaysText(d);
        return ($"{h.RecentAnswered} of {h.RecentIssues}", caption);
    }

    /// <summary>"under a day", "about a day", "about 4 days", "about 3 weeks", "about 5 months".</summary>
    public static string DaysText(double days) => days switch
    {
        < 1 => "under a day",
        < 1.5 => "about a day",
        < 14 => $"about {Math.Round(days):0} days",
        < 60 => $"about {Math.Round(days / 7):0} weeks",
        < 548 => $"about {Math.Max(2, Math.Round(days / 30.4)):0} months",
        _ => $"about {Math.Round(days / 365.25):0} years"
    };

    /// <summary>The weeks GitHub counted commits for: (when each began, how many), the oldest first.</summary>
    public static List<(DateTime Start, int Count)> CommitWeeks(GitHubHealth h)
    {
        if (h.Weeks.Count == 0) return [];
        // GitHub's last week ends on the day it counted
        var end = (h.WeeksAt ?? DateTime.Now).Date;
        return h.Weeks.Select((n, i) => (end.AddDays(-7 * (h.Weeks.Count - i)), n)).ToList();
    }

    /// <summary>"Commits a week, the last year — 312 in all, 18 in the last 4 weeks" (or why there's no chart).</summary>
    public static string CommitWeeksText(GitHubHealth? h)
    {
        if (h == null) return "";
        if (h.Weeks.Count == 0) return h.WeeksPending ? "GitHub is still counting its commits — they show after the next check." : "";
        int all = h.Weeks.Sum(), month = h.Weeks.TakeLast(4).Sum();
        if (all == 0) return "No commits in the last year.";
        return $"Commits a week, the last year — {all:#,0} in all, {month:#,0} in the last 4 weeks";
    }

    /// <summary>Notes its stars today (once a day; the last 400 days are kept).</summary>
    public static void CountStars(GitHubFollow f, DateTime now)
    {
        if (f.IsIssue || f.Repo == null) return;
        var h = f.Health ??= new GitHubHealth();
        var today = now.Date;
        h.StarCounts.RemoveAll(s => s.Day == today);
        h.StarCounts.Add(new GitHubStarCount { Day = today, Stars = f.Repo.Stars });
        if (h.StarCounts.Count > 400) h.StarCounts = h.StarCounts.OrderBy(s => s.Day).Skip(h.StarCounts.Count - 400).ToList();
    }

    /// <summary>The news when a project you follow is archived.</summary>
    public static string ArchivedNews(GitHubFollow f) => $"{f.ShortName} was archived — it's read-only on GitHub now";
}

public sealed partial class GitHubService
{
    /// <summary>The older tests turn it off (they count requests); on in Satchel.</summary>
    internal static bool HealthReads { get; set; } = true;
    /// <summary>GitHub's answer format with when each star came.</summary>
    private const string StarFormat = "application/vnd.github.star+json";
    private GitHubFollow? _healthReading;

    /// <summary>2.0.0: it's being read right now (its panel says so).</summary>
    public bool IsReadingHealth(GitHubFollow f) => ReferenceEquals(_healthReading, f);

    /// <summary>2.0.0: its "Is it alive?" is due — never read, or a day old (three days without a token; checked by hand: an hour).</summary>
    public static bool HealthDue(GitHubFollow f, DateTime now, bool token, bool byHand) =>
        !f.IsIssue && f.Repo != null && (f.Health?.CheckedAt is not { } at || now - at >= (byHand ? TimeSpan.FromHours(1) : TimeSpan.FromHours(token ? 24 : 72)));

    /// <summary>2.0.0: reads how lively it is now — after following it, or opening one that was never read.</summary>
    public async Task ReadHealthAsync(GitHubFollow f)
    {
        if (!HealthReads || f.IsIssue) return;
        for (int i = 0; i < 600 && _followBusy; i++) await Task.Delay(100);
        if (_followBusy || !Crypto.IsUnlocked || !_web.IsAvailable || f.Repo == null || !Following.Items.Contains(f)) return;
        if (f.Health?.CheckedAt is { } at && DateTime.Now - at < TimeSpan.FromHours(1)) return;
        _followBusy = true;
        _healthReading = f;
        RaiseFollowing();
        try
        {
            var (_, limited) = await CheckHealthAsync(f, FollowToken, weeksOnly: false);
            if (limited) Following.LastError = HasFollowToken ? "GitHub's hourly limit is used up — the rest at the next check." : "GitHub's limit for requests without a token is used up for now (60 an hour) — the rest at the next check. A token raises it.";
            await SaveFollowingAsync();
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            // the next check tries again
        }
        finally
        {
            _followBusy = false;
            _healthReading = null;
            RaiseFollowing();
        }
    }

    /// <summary>
    /// Reads how lively it is: its newest commit, GitHub's commits a week, its releases further back (when the newest 10 don't reach
    /// back three years), its open pull requests (to tell its open issues), its newest issues and its newest stars — only the commits a
    /// week when GitHub was still counting them last time (<paramref name="weeksOnly"/>). (requests spent, whether the limit stopped it)
    /// </summary>
    private async Task<(int Spent, bool Limited)> CheckHealthAsync(GitHubFollow f, string token, bool weeksOnly)
    {
        // never read in full: nothing kept to stand for "not modified"
        if (f.Health?.CheckedAt == null)
            foreach (var key in f.Etags.Keys.Where(k => k.StartsWith("health.", StringComparison.Ordinal)).ToList()) f.Etags.Remove(key);
        var h = f.Health ??= new GitHubHealth();
        var now = DateTime.Now;
        var path = "/repos/" + f.FullName;
        int spent = 0;
        HealthAnswer a;

        if (!weeksOnly)
        {
            // the newest commit on its main branch
            a = await GetHealthAsync(path + "/commits?per_page=1", token, f, "health.commit");
            spent++;
            if (a.Limited) return (spent, true);
            if (a.Body != null || a.Status == HttpStatusCode.Conflict)
            {
                // GitHub answers "409 Conflict" for an empty project
                var c = a.Body != null ? ReadNewestCommit(a.Body) : null;
                h.NoCommits = c == null;
                h.LastCommitAt = c?.At;
                h.LastCommitBy = c?.By ?? "";
                h.LastCommitTitle = c?.Title ?? "";
                h.LastCommitUrl = c?.Url ?? "";
            }
        }

        // commits a week: GitHub counts them for itself, and may answer "202 Accepted" while it does — asked again at the next check
        a = await GetHealthAsync(path + "/stats/participation", token, f, "health.weeks");
        spent++;
        if (a.Limited) return (spent, true);
        if (a.Status == HttpStatusCode.Accepted) h.WeeksPending = true;
        else if (a.Status is HttpStatusCode.OK or HttpStatusCode.NoContent or HttpStatusCode.NotModified)
        {
            if (a.Body != null || a.Status == HttpStatusCode.NoContent)
            {
                h.Weeks = a.Body != null ? ReadWeeks(a.Body) : [];
                h.WeeksAt = now;
            }
            h.WeeksPending = false;
        }
        if (weeksOnly) return (spent, false);

        // its releases further back, when the newest 10 don't reach back three years
        var checkedOnes = f.Releases.Where(r => !r.Draft && r.PublishedAt != null).ToList();
        if (checkedOnes.Count >= GitHubAlive.CheckedReleases && checkedOnes.Min(r => r.PublishedAt!.Value) > now.AddYears(-3))
        {
            a = await GetHealthAsync(path + $"/releases?per_page={GitHubAlive.DeepReleases}", token, f, "health.releases");
            spent++;
            if (a.Limited) return (spent, true);
            if (a.Body != null) h.Releases = ReadReleases(a.Body).Where(r => !r.Draft).Select(r => new GitHubReleaseStamp { Tag = r.Tag, At = r.PublishedAt }).ToList();
        }
        else
        {
            h.Releases = [];
            f.Etags.Remove("health.releases");
        }

        // its open pull requests (GitHub's count of open issues has them in it): one to a page, so the last page is how many
        if (f.Repo is { } repo)
        {
            a = await GetHealthAsync(path + "/pulls?state=open&per_page=1", token, f, null);
            spent++;
            if (a.Limited) return (spent, true);
            if (a.Body != null)
            {
                h.OpenPulls = a.LastPage > 0 ? a.LastPage : CountItems(a.Body);
                h.OpenIssues = repo.HasIssues ? Math.Max(0, repo.OpenIssues - h.OpenPulls) : 0;
            }
        }

        // its newest issues: how many got a reply, how long the closed ones took
        if (f.Repo is { HasIssues: false })
        {
            h.NoIssues = true;
            h.RecentIssues = h.RecentAnswered = h.ClosedCounted = 0;
            h.CloseDays = null;
            f.Etags.Remove("health.issues");
        }
        else
        {
            a = await GetHealthAsync(path + "/issues?state=all&per_page=30", token, f, "health.issues");
            spent++;
            if (a.Limited) return (spent, true);
            if (a.Body != null)
            {
                (h.RecentIssues, h.RecentAnswered, h.CloseDays, h.ClosedCounted) = ReadIssueSpeed(a.Body, now);
                h.NoIssues = false;
            }
            else if (a.Status == HttpStatusCode.Gone)
            {
                h.NoIssues = true;
                h.RecentIssues = h.RecentAnswered = h.ClosedCounted = 0;
                h.CloseDays = null;
            }
        }

        // its newest stars, with when they came: the last page of the list, and the one before when that has few
        // (GitHub lists only the first 40,000 — past that, Satchel's own count a day tells)
        int stars = f.Repo?.Stars ?? 0;
        if (stars == 0)
        {
            h.StarDates = [];
            h.StarsAll = true;
        }
        else if (stars <= GitHubAlive.ListedStars)
        {
            var dates = new List<DateTime>();
            bool all = false, failed = false;
            for (int page = (stars + 99) / 100, read = 0; page >= 1 && read < 2; page--, read++)
            {
                a = await GetHealthAsync(path + $"/stargazers?per_page=100&page={page}", token, f, null, StarFormat);
                spent++;
                if (a.Limited) return (spent, true);
                if (a.Body == null) { failed = true; break; }
                dates.AddRange(ReadStarDates(a.Body));
                if (page == 1) all = true;
                if (dates.Count >= 50) break;
            }
            if (!failed)
            {
                h.StarDates = dates.OrderByDescending(d => d).ToList();
                h.StarsAll = all;
            }
        }
        else
        {
            h.StarDates = [];
            h.StarsAll = false;
        }

        h.CheckedAt = now;
        return (spent, false);
    }

    private readonly record struct HealthAnswer(HttpStatusCode Status, string? Body, bool Limited, int LastPage);

    /// <summary>A request for "Is it alive?": GitHub's last ETag goes back when <paramref name="what"/> names one to keep.</summary>
    private async Task<HealthAnswer> GetHealthAsync(string path, string token, GitHubFollow f, string? what, string? accept = null)
    {
        string? etag = null;
        if (what != null) f.Etags.TryGetValue(what, out etag);
        var (status, body, newTag, limited, last) = await SendHealthAsync(path, token, etag, accept);
        if (what != null && status == HttpStatusCode.OK && body != null)
        {
            if (newTag is { Length: > 0 }) f.Etags[what] = newTag;
            else f.Etags.Remove(what);
        }
        return new HealthAnswer(status, status == HttpStatusCode.OK ? body : null, limited, last);
    }

    private async Task<(HttpStatusCode Status, string? Body, string? Etag, bool Limited, int LastPage)> SendHealthAsync(string path, string token, string? etag, string? accept)
    {
        if (!_web.IsAvailable) return (0, null, null, false, -1);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, Api + path);
            if (token.Length > 0) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            if (!string.IsNullOrEmpty(etag)) request.Headers.TryAddWithoutValidation("If-None-Match", etag);
            if (accept != null) request.Headers.Accept.ParseAdd(accept);
            using var response = await SendRawAsync(request).ConfigureAwait(false);
            int remaining = ReadRate(response, token);
            if (response.StatusCode == HttpStatusCode.NotModified) return (response.StatusCode, null, etag, false, -1);
            if (!response.IsSuccessStatusCode)
            {
                bool limited = (int)response.StatusCode == 429
                               || (response.StatusCode == HttpStatusCode.Forbidden && (remaining == 0 || response.Headers.RetryAfter != null));
                return (response.StatusCode, null, null, limited, -1);
            }
            if (response.StatusCode is HttpStatusCode.Accepted or HttpStatusCode.NoContent) return (response.StatusCode, null, null, false, -1);
            int last = response.Headers.TryGetValues("Link", out var links) ? LastPage(string.Join(",", links)) : -1;
            return (response.StatusCode, await response.Content.ReadAsStringAsync().ConfigureAwait(false), response.Headers.ETag?.ToString(), false, last);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException)
        {
            return (0, null, null, false, -1);
        }
    }

    // ----- reading GitHub's answers -----

    /// <summary>The newest commit of a list: (when — GitHub's commit date, else the author's —, who, its title, its page); null for none.</summary>
    public static (DateTime? At, string By, string Title, string Url)? ReadNewestCommit(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array) return null;
        foreach (var e in doc.RootElement.EnumerateArray())
        {
            if (e.ValueKind != JsonValueKind.Object) continue;
            var c = e.TryGetProperty("commit", out var cc) && cc.ValueKind == JsonValueKind.Object ? cc : default;
            DateTime? at = null;
            string name = "", message = "";
            if (c.ValueKind == JsonValueKind.Object)
            {
                if (c.TryGetProperty("committer", out var cm)) at = When(cm, "date");
                if (c.TryGetProperty("author", out var ca))
                {
                    at ??= When(ca, "date");
                    name = Str(ca, "name");
                }
                message = Str(c, "message");
            }
            var login = e.TryGetProperty("author", out var a) && a.ValueKind == JsonValueKind.Object ? Str(a, "login") : "";
            return (at, login.Length > 0 ? login : name, message.Split('\n', 2)[0].Trim(), Str(e, "html_url"));
        }
        return null;
    }

    /// <summary>GitHub's commits a week for the last 52 weeks (everyone's), the oldest first; empty when it isn't that.</summary>
    public static List<int> ReadWeeks(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("all", out var all) || all.ValueKind != JsonValueKind.Array) return [];
        var list = all.EnumerateArray().Select(x => x.ValueKind == JsonValueKind.Number && x.TryGetInt32(out var n) ? Math.Max(0, n) : 0).ToList();
        return list.Count > 52 ? list.Skip(list.Count - 52).ToList() : list;
    }

    /// <summary>
    /// From the newest issues and pull requests: the issues opened at least two days and at most a year before <paramref name="now"/>,
    /// how many of them got a reply (a comment) or were closed, how long the closed ones were open (the median in days) and how many.
    /// </summary>
    public static (int Issues, int Answered, double? CloseDays, int Closed) ReadIssueSpeed(string json, DateTime now)
    {
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array) return (0, 0, null, 0);
        int issues = 0, answered = 0;
        var days = new List<double>();
        foreach (var e in doc.RootElement.EnumerateArray())
        {
            if (e.ValueKind != JsonValueKind.Object || e.TryGetProperty("pull_request", out _)) continue;
            if (When(e, "created_at") is not { } created || now - created < TimeSpan.FromDays(2) || now - created > TimeSpan.FromDays(365)) continue;
            issues++;
            var closed = When(e, "closed_at");
            if (Int(e, "comments") > 0 || closed != null) answered++;
            // in UTC: a change to or from summer time in between would make it an hour off
            if (closed is { } c && c >= created) days.Add((c.ToUniversalTime() - created.ToUniversalTime()).TotalDays);
        }
        double? median = null;
        if (days.Count > 0)
        {
            days.Sort();
            median = days.Count % 2 == 1 ? days[days.Count / 2] : (days[days.Count / 2 - 1] + days[days.Count / 2]) / 2;
        }
        return (issues, answered, median, days.Count);
    }

    /// <summary>When each star of a stargazers page came (asked for in GitHub's "star" format), the newest first.</summary>
    public static List<DateTime> ReadStarDates(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array) return [];
        return doc.RootElement.EnumerateArray().Select(e => When(e, "starred_at")).OfType<DateTime>().OrderByDescending(d => d).ToList();
    }

    /// <summary>The last page of a list, from GitHub's Link header (−1 without a "last" one: a single page).</summary>
    public static int LastPage(string? link)
    {
        if (string.IsNullOrEmpty(link)) return -1;
        foreach (var part in link.Split(','))
            if (part.Contains("rel=\"last\"", StringComparison.Ordinal) && PageParam().Match(part) is { Success: true } m
                && int.TryParse(m.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var n))
                return n;
        return -1;
    }

    private static int CountItems(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.ValueKind == JsonValueKind.Array ? doc.RootElement.GetArrayLength() : 0;
    }

    [GeneratedRegex(@"[?&]page=(\d{1,9})(?=[&>]|$)")]
    private static partial Regex PageParam();
}
