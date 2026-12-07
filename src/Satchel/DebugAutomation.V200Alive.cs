#if DEBUG
using System.Globalization;
using System.IO;
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Windows.Controls;
using Satchel.Services;
using Satchel.ViewModels;
using Satchel.Views.Pages;

namespace Satchel;

/// <summary>
/// 2.0.0 checks for "Is it alive?" (<c>--debug-v200-only Alive</c>): GitHub's answers read (the newest commit, commits a week, a
/// list's last page, the newest issues, when stars came); the words — active, slowing down, quiet for a year or more, archived, and
/// why; releases a year, stars lately (from GitHub's list, or Satchel's own count a day), open issues apart from pull requests, how
/// issues are answered; when it's read again. Through a made-up GitHub: read when followed (what's asked), the panel, GitHub still
/// counting ("202"), not read again for a day — then "not modified"; quiet, archived (news), an empty project, a big one, one followed
/// before 2.0.0; the list's marks and the filter; kept and read back. The look, light and dark.
/// </summary>
internal static partial class DebugAutomation
{
    private const string Sextant200 = "tide-works/sextant";
    private const string Wick200 = "lantern-co/wick";
    private const string Lanterns200 = "old-harbour/lanterns";
    private const string Void200 = "empty-shelf/void";
    private const string Hull200 = "big-anchor/hull";

    /// <summary>A project's answer, with what these tests change: archived, issues turned off, its main branch.</summary>
    private static string AliveRepo200(string full, string language, int stars, double pushedDaysAgo, int issues, bool archived = false, bool hasIssues = true)
    {
        var d = JsonSerializer.Deserialize<Dictionary<string, object?>>(J200(Repo200(full, language, stars, pushedDaysAgo, issues: issues)))!;
        d["archived"] = archived;
        d["has_issues"] = hasIssues;
        d["default_branch"] = "main";
        return J200(d);
    }

    /// <summary>Releases every <paramref name="every"/> days, the newest first: v50.0, v49.0… (the same tag for the same release in a shorter list).</summary>
    private static string AliveReleases200(string full, int count, double first, double every) =>
        J200(Enumerable.Range(0, count).Select(i => Release200(full, $"v{50 - i}.0", first + i * every, 10)).ToArray());

    /// <summary>A commit list of one: the author wrote it two days before it was committed (GitHub's commit date counts).</summary>
    private static string AliveCommit200(string full, string? login, double daysAgo, string message) => J200(new[]
    {
        new Dictionary<string, object?>
        {
            ["sha"] = "abc1234def", ["html_url"] = $"https://github.com/{full}/commit/abc1234def",
            ["commit"] = new { message, author = new { name = "Mira Sol", date = When200(Base200.AddDays(-daysAgo - 2)) }, committer = new { name = "GitHub", date = When200(Base200.AddDays(-daysAgo)) } },
            ["author"] = login == null ? null : new { login }
        }
    });

    private static int[] Weeks200 => Enumerable.Range(0, 52).Select(i => i % 4 + (i >= 44 ? 3 : 0)).ToArray();

    private static object AliveIssue200(int number, double createdDaysAgo, int comments, double? closedAfterDays = null, bool pull = false)
    {
        var d = new Dictionary<string, object?>
        {
            ["number"] = number, ["title"] = "Issue " + number, ["state"] = closedAfterDays == null ? "open" : "closed", ["comments"] = comments,
            ["created_at"] = When200(Base200.AddDays(-createdDaysAgo)), ["closed_at"] = closedAfterDays is { } c ? When200(Base200.AddDays(-createdDaysAgo + c)) : null,
            ["user"] = new { login = "deckhand" }
        };
        if (pull) d["pull_request"] = new { url = "https://api.github.com/made-up" };
        return d;
    }

    /// <summary>
    /// The newest issues and pull requests: 3 pull requests, one issue too new to count and one too old; of the 7 that count, 5 got a
    /// reply or were closed, and the 2 closed ones took 2 and 6 days.
    /// </summary>
    private static string SextantIssues200 => J200(new[]
    {
        AliveIssue200(120, 0.5, 0, pull: true), AliveIssue200(119, 1, 0), AliveIssue200(118, 3, 2, pull: true),
        AliveIssue200(117, 5, 2), AliveIssue200(116, 12, 0, closedAfterDays: 2), AliveIssue200(115, 20, 0), AliveIssue200(114, 30, 1),
        AliveIssue200(113, 33, 0, closedAfterDays: 1, pull: true), AliveIssue200(112, 45, 3, closedAfterDays: 6), AliveIssue200(111, 60, 0), AliveIssue200(110, 90, 4),
        AliveIssue200(50, 400, 2, closedAfterDays: 3)
    });

    /// <summary>A stargazers page in GitHub's "star" format (the oldest first, as GitHub lists them).</summary>
    private static string Stars200(IEnumerable<double> daysAgo) =>
        J200(daysAgo.OrderByDescending(d => d).Select((d, i) => new { starred_at = When200(Base200.AddDays(-d)), user = new { login = $"fan{i}" } }).ToArray());

    private static string Day200(double daysAgo) => Base200.AddDays(-daysAgo).ToLocalTime().ToString("d MMM yyyy", CultureInfo.CurrentCulture);

    private static void AliveSeed200()
    {
        string R(string full, string tail = "") => $"/repos/{full}{tail}";
        var participation = J200(new { all = Weeks200, owner = new int[52] });
        // sextant: busy — a commit 3 days ago, a release every 20 days, 8 open pull requests, 1,234 stars
        IssueAnswer200(R(Sextant200), AliveRepo200(Sextant200, "Rust", 1234, 0.5, issues: 40));
        IssueAnswer200(R(Sextant200, "/releases"), AliveReleases200(Sextant200, 10, 7, 20));
        IssueAnswer200(R(Sextant200, "/releases?per_page=30"), AliveReleases200(Sextant200, 30, 7, 20));
        IssueAnswer200(R(Sextant200, "/commits"), AliveCommit200(Sextant200, "mira-sol", 3, "Steadier compass needle\n\nIt shook in rough seas."));
        IssueAnswer200(R(Sextant200, "/stats/participation"), participation);
        IssueAnswer200(R(Sextant200, "/pulls"), J200(new[] { new { number = 120, title = "Brass fittings", state = "open" } }));
        _fake200.Links[R(Sextant200, "/pulls")] = 8;
        IssueAnswer200(R(Sextant200, "/issues"), SextantIssues200);
        IssueAnswer200(R(Sextant200, "/stargazers?per_page=100&page=13"), Stars200(Enumerable.Range(0, 34).Select(k => 1 + 2.0 * k)));
        IssueAnswer200(R(Sextant200, "/stargazers?per_page=100&page=12"), Stars200(Enumerable.Range(0, 100).Select(j => 69 + 2.0 * j)));
        // wick: quiet — its last commit 520 days ago, its last release 700, its issues unanswered, its 87 stars all old
        IssueAnswer200(R(Wick200), AliveRepo200(Wick200, "C", 87, 500, issues: 3));
        IssueAnswer200(R(Wick200, "/releases"), J200(new[] { Release200(Wick200, "v1.1", 700, 40), Release200(Wick200, "v1.0", 900, 60) }));
        IssueAnswer200(R(Wick200, "/commits"), AliveCommit200(Wick200, "wax-moth", 520, "Thicker wick"));
        IssueAnswer200(R(Wick200, "/stats/participation"), J200(new { all = new int[52], owner = new int[52] }));
        IssueAnswer200(R(Wick200, "/pulls"), "[]");
        IssueAnswer200(R(Wick200, "/issues"), J200(new[] { AliveIssue200(9, 100, 0), AliveIssue200(8, 200, 0), AliveIssue200(7, 300, 0) }));
        IssueAnswer200(R(Wick200, "/stargazers?per_page=100&page=1"), Stars200(Enumerable.Range(0, 87).Select(k => 100 + 5.0 * k)));
        // lanterns: alive — until it's archived
        IssueAnswer200(R(Lanterns200), AliveRepo200(Lanterns200, "Lua", 30, 40, issues: 2));
        IssueAnswer200(R(Lanterns200, "/releases"), J200(new[] { Release200(Lanterns200, "v3.2", 60, 5) }));
        IssueAnswer200(R(Lanterns200, "/commits"), AliveCommit200(Lanterns200, "lamp-lighter", 40, "Last polish"));
        IssueAnswer200(R(Lanterns200, "/stats/participation"), participation);
        IssueAnswer200(R(Lanterns200, "/pulls"), "[]");
        IssueAnswer200(R(Lanterns200, "/issues"), "[]");
        IssueAnswer200(R(Lanterns200, "/stargazers?per_page=100&page=1"), Stars200(Enumerable.Range(0, 30).Select(k => 3 + 7.0 * k)));
        // void: an empty project — GitHub answers "409" for its commits and "204" for commits a week; issues turned off
        IssueAnswer200(R(Void200), AliveRepo200(Void200, "", 0, 900, issues: 0, hasIssues: false));
        IssueAnswer200(R(Void200, "/releases"), "[]");
        IssueAnswer200(R(Void200, "/tags"), "[]");
        _fake200.StatusAlways[R(Void200, "/commits")] = HttpStatusCode.Conflict;
        _fake200.StatusAlways[R(Void200, "/stats/participation")] = HttpStatusCode.NoContent;
        IssueAnswer200(R(Void200, "/pulls"), "[]");
        // hull: 52,000 stars — more than GitHub lists
        IssueAnswer200(R(Hull200), AliveRepo200(Hull200, "C++", 52_000, 0.2, issues: 900));
        IssueAnswer200(R(Hull200, "/releases"), J200(new[] { Release200(Hull200, "v9.3", 5, 900), Release200(Hull200, "v9.2", 40, 800), Release200(Hull200, "v9.1", 100, 700) }));
        IssueAnswer200(R(Hull200, "/commits"), AliveCommit200(Hull200, null, 0.2, "Rivets"));
        IssueAnswer200(R(Hull200, "/stats/participation"), participation);
        IssueAnswer200(R(Hull200, "/pulls"), J200(new[] { new { number = 5000, title = "Keel", state = "open" } }));
        _fake200.Links[R(Hull200, "/pulls")] = 120;
        IssueAnswer200(R(Hull200, "/issues"), "[]");
    }

    /// <summary>Online, the made-up GitHub's projects, nothing followed yet; GitHub → Following open.</summary>
    private static async Task<(GitHubService GitHub, GitHubFollowingSection Fol)> AliveSetup200Async(MainWindowViewModel vm)
    {
        Svc<SettingsService>().Current.OnlineFeatures = true;
        var github = Svc<GitHubService>();
        await github.LoadAsync();
        await Until(() => !github.IsCheckingFollowing, 50);
        AliveSeed200();
        SetFollowing1519(new GitHubFollowing { Notify = true, EveryMinutes = 0, Items = [] });
        github.ApplyFollowTimer();
        await github.SaveFollowingAsync();
        var (_, fol) = await Page153Async(vm);
        fol.Selected = null;
        fol.ShowAllCommand.Execute(null);
        fol.Filter = "";
        fol.Fill();
        return (github, fol);
    }

    /// <summary>Follows it from the box, and waits for how lively it is to be read.</summary>
    private static async Task<GitHubFollow?> AliveFollow200(GitHubService github, GitHubFollowingSection fol, string name)
    {
        fol.Input = name;
        await fol.FollowCommand.ExecuteAsync(null);
        var f = github.FindFollowed(name);
        await Until(() => f?.Health?.CheckedAt != null && !github.IsCheckingFollowing, 60);
        await Task.Delay(100);
        return f;
    }

    // ===== offline: reading and the words =====

    private static Task AliveRead200(StringBuilder log)
    {
        var now = DateTime.Now;
        string D(double daysAgo) => now.AddDays(-daysAgo).ToString("d MMM yyyy", CultureInfo.CurrentCulture);
        string N(int n) => n.ToString("#,0", CultureInfo.CurrentCulture);

        // GitHub's answers
        var c = GitHubService.ReadNewestCommit(AliveCommit200(Sextant200, "mira-sol", 3, "Steadier compass needle\n\nIt shook in rough seas."));
        var nameless = GitHubService.ReadNewestCommit(AliveCommit200(Sextant200, null, 3, "x"));
        Check(log, c != null && c.Value.By == "mira-sol" && c.Value.Title == "Steadier compass needle" && c.Value.Url == "https://github.com/tide-works/sextant/commit/abc1234def"
                   && c.Value.At is { } cAt && Math.Abs((cAt - Base200.AddDays(-3).ToLocalTime()).TotalSeconds) < 2
                   && nameless != null && nameless.Value.By == "Mira Sol" && GitHubService.ReadNewestCommit("[]") == null,
            "the newest commit: when GitHub committed it (not when it was written), who (their name when GitHub doesn't know them), its first line");
        var weeks = GitHubService.ReadWeeks(J200(new { all = Weeks200, owner = new int[52] }));
        Check(log, weeks.SequenceEqual(Weeks200) && GitHubService.ReadWeeks("{}").Count == 0 && GitHubService.ReadWeeks("[]").Count == 0
                   && GitHubService.ReadWeeks(J200(new { all = Enumerable.Range(1, 60).ToArray() })).First() == 9, "commits a week: GitHub's 52 (everyone's), the oldest first");
        Check(log, GitHubService.LastPage("<https://api.github.com/repositories/9/pulls?state=open&per_page=1&page=2>; rel=\"next\", <https://api.github.com/repositories/9/pulls?state=open&per_page=1&page=57>; rel=\"last\"") == 57
                   && GitHubService.LastPage("") == -1 && GitHubService.LastPage("<https://api.github.com/x?per_page=1&page=3>; rel=\"prev\"") == -1,
            "a list's last page, from GitHub's Link header (not the per_page)");
        var speed = GitHubService.ReadIssueSpeed(SextantIssues200, now);
        Check(log, speed == (7, 5, 4.0, 2), $"the newest issues: 7 count (not pull requests, nor a day old or a year), 5 got a reply or were closed, the closed took 4 days in the middle ({speed})");
        var stars = GitHubService.ReadStarDates(J200(new object[] { new { starred_at = When200(Base200.AddDays(-9)) }, new { user = new { login = "x" } }, new { starred_at = When200(Base200.AddDays(-2)) } }));
        Check(log, stars.Count == 2 && stars[0] > stars[1], "when stars came, the newest first");

        GitHubFollow Project(Action<GitHubFollow>? more = null)
        {
            var f = new GitHubFollow
            {
                FullName = Sextant200,
                Repo = new GitHubRepo { FullName = Sextant200, Name = "sextant", Owner = "tide-works", Stars = 1234, Forks = 246, OpenIssues = 40, CreatedAt = now.AddYears(-5), PushedAt = now.AddHours(-2), DefaultBranch = "main" }
            };
            more?.Invoke(f);
            return f;
        }
        List<GitHubRelease> Rel(int count, double first, double every) =>
            Enumerable.Range(0, count).Select(i => new GitHubRelease { Tag = $"v{100 - i}", PublishedAt = now.AddDays(-(first + i * every)) }).ToList();
        GitHubHealth Read(Action<GitHubHealth>? more = null)
        {
            var h = new GitHubHealth { CheckedAt = now };
            more?.Invoke(h);
            return h;
        }

        // releases a year
        var few = Project(f => f.Releases = Rel(4, 10, 100));
        var ten = Project(f => f.Releases = Rel(10, 5, 20));
        var deep = Project(f =>
        {
            f.Releases = Rel(10, 7, 20);
            f.Health = Read(h => h.Releases = Rel(30, 7, 20).Select(r => new GitHubReleaseStamp { Tag = r.Tag, At = r.PublishedAt }).ToList());
        });
        var fewYear = GitHubAlive.ReleasesAYear(few, now);
        var tenYear = GitHubAlive.ReleasesAYear(ten, now);
        var deepYear = GitHubAlive.ReleasesAYear(deep, now);
        Check(log, fewYear is { } fy && fy.Value == "4" && tenYear is { } ty && ty.Value == "10+" && deepYear is { } dy && dy.Value == "18"
                   && dy.Caption.Contains($"in {now.Year - 1}", StringComparison.Ordinal) && GitHubAlive.ReleasesAYear(Project(), now) == null,
            $"releases a year: all of them known (4); the newest 10 inside a year (10+); with the 30 read further back (18 — {(deepYear is { } shown ? shown.Caption : "")}); none");

        // the state and why
        var active = Project(f => { f.Health = Read(h => { h.LastCommitAt = now.AddDays(-3); h.RecentIssues = 7; h.RecentAnswered = 5; }); f.Releases = Rel(4, 10, 100); });
        Check(log, GitHubAlive.State(active, now) == "active" && GitHubAlive.StateText(active, now) == "Active" && GitHubAlive.Mark(active, now) == ""
                   && GitHubAlive.Summary(active, now) == "The last commit 3 days ago; 4 releases in the last year; most new issues get a reply.",
            $"active: {GitHubAlive.Summary(active, now)}");
        var some = Project(f => { f.Health = Read(h => { h.LastCommitAt = now.AddDays(-3); h.RecentIssues = 5; h.RecentAnswered = 2; }); f.Releases = Rel(10, 5, 20); });
        var few2 = Project(f => { f.Health = Read(h => { h.LastCommitAt = now.AddDays(-5); h.RecentIssues = 5; h.RecentAnswered = 1; }); f.Releases = Rel(2, 400, 30); });
        var one = Project(f => { f.Health = Read(h => { h.LastCommitAt = now.AddDays(-3); h.RecentIssues = 2; }); f.Releases = Rel(1, 20, 0); });
        Check(log, GitHubAlive.Summary(some, now) == "The last commit 3 days ago; 10+ releases in the last year; some new issues get a reply."
                   && GitHubAlive.Summary(few2, now) == $"The last commit 5 days ago; no release since {D(400)}; few new issues get a reply."
                   && GitHubAlive.Summary(one, now) == "The last commit 3 days ago; 1 release in the last year.",
            $"… with 10+ releases, none lately, one; some or few issues answered (and nothing said for fewer than 3): {GitHubAlive.Summary(some, now)} | {GitHubAlive.Summary(few2, now)} | {GitHubAlive.Summary(one, now)}");
        var slowing = Project(f => { f.Health = Read(h => h.LastCommitAt = now.AddDays(-200)); f.Releases = Rel(1, 250, 0); });
        Check(log, GitHubAlive.State(slowing, now) == "slowing" && GitHubAlive.StateText(slowing, now) == "Slowing down" && GitHubAlive.Mark(slowing, now) == "",
            "slowing down: nothing for half a year (not marked in the list)");
        var quiet = Project(f => f.Health = Read(h => h.LastCommitAt = now.AddDays(-400)));
        var quiet3 = Project(f => f.Health = Read(h => h.LastCommitAt = now.AddDays(-1100)));
        Check(log, GitHubAlive.StateText(quiet, now) == "Quiet for a year" && GitHubAlive.Mark(quiet, now) == "quiet" && GitHubAlive.Summary(quiet, now) == $"No commit since {D(400)} and no releases."
                   && GitHubAlive.StateText(quiet3, now) == "Quiet for 3 years",
            $"quiet: no commit and no release for a year — {GitHubAlive.Summary(quiet, now)}; for 3 years");
        var pushedOnly = Project(f => f.Repo!.PushedAt = now.AddDays(-800));
        var botBranch = Project(f => f.Health = Read(h => h.LastCommitAt = now.AddDays(-500)));
        var released = Project(f => { f.Health = Read(h => h.LastCommitAt = now.AddDays(-500)); f.Releases = Rel(1, 30, 0); });
        Check(log, GitHubAlive.StateText(pushedOnly, now) == "Quiet for 2 years" && GitHubAlive.Summary(pushedOnly, now) == $"Nothing pushed since {D(800)} and no releases."
                   && GitHubAlive.State(botBranch, now) == "quiet" && GitHubAlive.State(released, now) == "active",
            "before its commits are read: its last push; a push elsewhere (a bot's branch) doesn't count once its main branch is known; a release does");
        var archived = Project(f => { f.Repo!.Archived = true; f.Health = Read(h => h.LastCommitAt = now.AddDays(-30)); });
        var empty = Project(f => { f.Repo!.CreatedAt = now.AddDays(-800); f.Repo.PushedAt = null; f.Health = Read(h => h.NoCommits = true); });
        Check(log, GitHubAlive.StateText(archived, now) == "Archived" && GitHubAlive.Mark(archived, now) == "archived"
                   && GitHubAlive.Summary(archived, now) == $"Archived on GitHub: it's read-only — no more commits, releases or answers to issues. Its last commit: {D(30)}."
                   && GitHubAlive.StateText(empty, now) == "Quiet for 2 years" && GitHubAlive.Summary(empty, now) == "No commits at all and no releases."
                   && GitHubAlive.State(new GitHubFollow { FullName = Sextant200 }, now) == "" && GitHubAlive.State(new GitHubFollow { FullName = Sextant200, Number = 4, Repo = new GitHubRepo() }, now) == "",
            "archived (whatever else); an empty project, from when it was made; nothing before it's read, nor for an issue");

        // stars lately
        var listed = Project(f => f.Health = Read(h => h.StarDates = Enumerable.Range(0, 100).Select(k => now.AddDays(-(1 + 2.0 * k))).ToList()));
        var burst = Project(f => f.Health = Read(h => h.StarDates = Enumerable.Range(0, 150).Select(k => now.AddHours(-3 * k - 1)).ToList()));
        var oldStars = Project(f => f.Health = Read(h => { h.StarDates = [now.AddDays(-100), now.AddDays(-200), now.AddDays(-300)]; h.StarsAll = true; }));
        Check(log, GitHubAlive.StarsText(listed, now) == "+15 in 30 days · +45 in 90" && GitHubAlive.StarsText(burst, now) == "150+ in 30 days"
                   && GitHubAlive.StarsText(oldStars, now) == "none in 30 days · none in 90",
            $"stars lately from GitHub's list: {GitHubAlive.StarsText(listed, now)}; all 150 listed inside a month: {GitHubAlive.StarsText(burst, now)}; none");
        var big = Project(f => { f.Repo!.Stars = 52_000; f.Health = Read(h => h.StarCounts = [new GitHubStarCount { Day = now.Date.AddDays(-31), Stars = 51_000 }, new GitHubStarCount { Day = now.Date, Stars = 52_000 }]); });
        var lately = Project(f => { f.Repo!.Stars = 52_000; f.Health = Read(h => h.StarCounts = [new GitHubStarCount { Day = now.Date.AddDays(-5), Stars = 51_900 }]); });
        var today = Project(f => { f.Repo!.Stars = 52_000; f.Health = Read(h => h.StarCounts = [new GitHubStarCount { Day = now.Date, Stars = 52_000 }]); });
        Check(log, GitHubAlive.StarsText(big, now) == $"+{N(1000)} in 30 days" && GitHubAlive.StarsText(lately, now) == $"+100 since {now.Date.AddDays(-5).ToString("d MMM", CultureInfo.CurrentCulture)}"
                   && GitHubAlive.StarsText(today, now) == "" && GitHubAlive.StarsText(Project(), now) == "",
            $"… and from Satchel's own count a day (projects too big for the list): {GitHubAlive.StarsText(big, now)}; since following it: {GitHubAlive.StarsText(lately, now)}; nothing to say yet");
        var counts = new GitHubFollow { FullName = Hull200, Repo = new GitHubRepo { Stars = 7 } };
        GitHubAlive.CountStars(counts, now);
        counts.Repo.Stars = 9;
        GitHubAlive.CountStars(counts, now.AddMinutes(1));
        counts.Health!.StarCounts.AddRange(Enumerable.Range(1, 405).Select(i => new GitHubStarCount { Day = now.Date.AddDays(-i), Stars = 1 }));
        GitHubAlive.CountStars(counts, now);
        Check(log, counts.Health.StarCounts.Count(s => s.Day == now.Date) == 1 && counts.Health.StarCounts.First(s => s.Day == now.Date).Stars == 9 && counts.Health.StarCounts.Count == 400,
            "Satchel's own count: once a day (the day's last), the last 400 days");

        // open issues and how they're answered
        var issues = Project(f => f.Health = Read(h => { h.OpenIssues = 32; h.OpenPulls = 8; h.RecentIssues = 7; h.RecentAnswered = 5; h.CloseDays = 4.2; h.ClosedCounted = 2; }));
        var off = Project(f => { f.Repo!.HasIssues = false; f.Health = Read(h => { h.NoIssues = true; h.OpenPulls = 1; }); });
        Check(log, GitHubAlive.IssuesTile(issues) == ("Open issues", "32", "and 8 open pull requests") && GitHubAlive.IssuesTile(Project()) == ("Open issues and pull requests", "40", "GitHub counts them together")
                   && GitHubAlive.IssuesTile(off) == ("Open issues", "—", "issues are off · 1 open pull request"),
            "open issues apart from pull requests (GitHub counts them together); issues turned off");
        Check(log, GitHubAlive.AnswersTile(issues) == ("5 of 7", "of its newest issues got a reply or were closed · the closed ones took about 4 days") && GitHubAlive.AnswersTile(off) == null
                   && GitHubAlive.AnswersTile(Project(f => f.Health = Read())) == ("—", "no new issues in the last year") && GitHubAlive.AnswersTile(Project()) == null,
            "how its newest issues are answered");
        Check(log, string.Join(" | ", new[] { 0.4, 1.2, 4.2, 20, 95, 800 }.Select(GitHubAlive.DaysText)) == "under a day | about a day | about 4 days | about 3 weeks | about 3 months | about 2 years",
            "how long, in words");

        // commits a week
        var counted = new GitHubHealth { Weeks = [.. Weeks200], WeeksAt = new DateTime(2026, 12, 7, 10, 0, 0) };
        var cw = GitHubAlive.CommitWeeks(counted);
        Check(log, cw.Count == 52 && cw[0].Start == new DateTime(2025, 12, 8) && cw[^1].Start == new DateTime(2026, 11, 30) && cw[^1].Count == Weeks200[^1]
                   && GitHubAlive.CommitWeeksText(counted) == $"Commits a week, the last year — {N(Weeks200.Sum())} in all, {Weeks200.TakeLast(4).Sum()} in the last 4 weeks"
                   && GitHubAlive.CommitWeeksText(new GitHubHealth { Weeks = [.. new int[52]] }) == "No commits in the last year."
                   && GitHubAlive.CommitWeeksText(new GitHubHealth { WeeksPending = true }) == "GitHub is still counting its commits — they show after the next check."
                   && GitHubAlive.CommitWeeksText(new GitHubHealth()) == "",
            $"commits a week: the last ends on the day GitHub counted — {GitHubAlive.CommitWeeksText(counted)}");

        // when it's read again
        var due = Project();
        bool Due(double hoursAgo, bool token, bool byHand = false)
        {
            due.Health = Read(h => h.CheckedAt = now.AddHours(-hoursAgo));
            return GitHubService.HealthDue(due, now, token, byHand);
        }
        Check(log, GitHubService.HealthDue(Project(), now, true, false) && !Due(2, true) && Due(25, true) && !Due(25, false) && Due(73, false) && Due(2, false, byHand: true) && !Due(0.5, true, byHand: true)
                   && !GitHubService.HealthDue(new GitHubFollow { FullName = Sextant200, Number = 3, Repo = new GitHubRepo() }, now, true, false)
                   && !GitHubService.HealthDue(new GitHubFollow { FullName = Sextant200 }, now, true, false),
            "read again: never read; a day later with a token, three days without; by hand, after an hour; never for an issue, nor before the project is read");

        // the dashboard widget and the picks say so too
        var wickLine = new FollowLine(quiet, null, 0);
        Check(log, wickLine.MarkText == " · quiet for a year" && new FollowLine(archived, null, 0).MarkText == " · archived" && new FollowLine(active, null, 0).MarkText == "",
            "the dashboard widget: “· quiet for a year”, “· archived”");
        Check(log, new GitHubPick(new GitHubRepo { PushedAt = now.AddDays(-400) }, false).QuietText == "quiet for a year" && new GitHubPick(new GitHubRepo { PushedAt = now.AddDays(-800) }, false).QuietText == "quiet for 2 years"
                   && new GitHubPick(new GitHubRepo { PushedAt = now.AddDays(-800), Archived = true }, false).QuietText == "" && new GitHubPick(new GitHubRepo { PushedAt = now.AddDays(-3) }, false).QuietText == "",
            "a search's or a profile's projects: nothing pushed for a year says so");
        Check(log, GitHubAlive.ArchivedNews(Project(f => f.Repo!.Name = "lanterns")) == "lanterns was archived — it's read-only on GitHub now", "the news when one is archived");
        return Task.CompletedTask;
    }

    // ===== through the made-up GitHub =====

    private static async Task AliveFollow200Async(MainWindowViewModel vm, StringBuilder log)
    {
        GitHubService.HealthReads = true;
        _fake200.Etags = true;
        try
        {
            var (github, fol) = await AliveSetup200Async(vm);
            var toasts = Svc<ToastService>();
            string N(int n) => n.ToString("#,0", CultureInfo.CurrentCulture);
            string P(string full, string tail = "") => $"/repos/{full}{tail}";

            // followed: how lively it is, read at once — GitHub still counting its commits a week
            _fake200.StatusOnce[P(Sextant200, "/stats/participation")] = new Queue<HttpStatusCode>([HttpStatusCode.Accepted]);
            int mark = _fake200.Count;
            var s = await AliveFollow200(github, fol, Sextant200);
            var asked = _fake200.Since(mark).Select(a => a.Path).ToList();
            Check(log, s?.Health?.CheckedAt != null && asked.SequenceEqual([P(Sextant200), P(Sextant200, "/releases?per_page=10"), P(Sextant200, "/commits?per_page=1"), P(Sextant200, "/stats/participation"),
                    P(Sextant200, "/releases?per_page=30"), P(Sextant200, "/pulls?state=open&per_page=1"), P(Sextant200, "/issues?state=all&per_page=30"),
                    P(Sextant200, "/stargazers?per_page=100&page=13"), P(Sextant200, "/stargazers?per_page=100&page=12")]),
                $"followed: how lively it is read at once — its newest commit, commits a week, 30 releases, its open pull requests, newest issues and newest stars ({string.Join(", ", asked.Select(a => a.Replace(P(Sextant200), "")))})");
            Check(log, _fake200.AcceptOf.TryGetValue(P(Sextant200, "/stargazers?per_page=100&page=13"), out var accept) && accept == "application/vnd.github.star+json",
                $"its stars asked for with when each came ({accept})");
            if (s == null) return;
            var d = fol.Selected;
            Check(log, d is { FullName: Sextant200, AliveState: "active", AliveText: "Active", HasAlive: true, HasCommitWeeks: false, Identity: "Rust · on GitHub since 2021" }
                       && d.AliveSummary == "The last commit 3 days ago; 18 releases in the last year; most new issues get a reply."
                       && d.CommitWeeksText == "GitHub is still counting its commits — they show after the next check." && s.Health!.WeeksPending,
                $"its panel: Active — {d?.AliveSummary} (GitHub still counting: {d?.CommitWeeksText})");
            var t = d!.Tiles.ToDictionary(x => x.Label);
            Check(log, d.Tiles.Select(x => x.Label).SequenceEqual(["Last commit", "Latest release", "Releases a year", "Stars", "Open issues", "Issues answered"])
                       && t["Last commit"] is { Value: "3 days ago", Caption: "mira-sol · on main" } && t["Latest release"].Value == "v50.0" && t["Releases a year"].Value == "18"
                       && t["Stars"].Value == N(1234) && t["Stars"].Caption == "+15 in 30 days · +45 in 90 · 246 forks" && t["Open issues"] is { Value: "32", Caption: "and 8 open pull requests" }
                       && t["Issues answered"] is { Value: "5 of 7", Caption: "of its newest issues got a reply or were closed · the closed ones took about 4 days" },
                $"its tiles: {string.Join(" | ", d.Tiles.Select(x => $"{x.Label}: {x.Value} ({x.Caption})"))}");

            // by hand: only what GitHub was still counting is asked again
            mark = _fake200.Count;
            await github.CheckFollowingAsync(quiet: true, only: Sextant200);
            asked = _fake200.Since(mark).Select(a => a.Path).ToList();
            int sum = Weeks200.Sum(), month = Weeks200.TakeLast(4).Sum();
            Check(log, asked.SequenceEqual([P(Sextant200), P(Sextant200, "/releases?per_page=10"), P(Sextant200, "/stats/participation")]) && s.Health is { WeeksPending: false }
                       && d.CommitWeeks.Count == 52 && d.CommitWeeks.Sum(p => p.Value) == sum && d.CommitWeeksText == $"Commits a week, the last year — {N(sum)} in all, {month} in the last 4 weeks",
                $"the next check asks for commits a week again, and only that: {d.CommitWeeksText} ({string.Join(", ", asked.Select(a => a.Replace(P(Sextant200), "")))})");

            // not again for a day (three without a token)
            mark = _fake200.Count;
            await github.CheckFollowingAsync(quiet: true);
            Check(log, _fake200.Count == mark, "a timed check right after: nothing asked");
            s.CheckedAt = DateTime.Now.AddHours(-3);
            await github.CheckFollowingAsync(quiet: true);
            asked = _fake200.Since(mark).Select(a => a.Path).ToList();
            Check(log, asked.SequenceEqual([P(Sextant200, "/releases?per_page=10")]), $"hours later: its releases, not how lively it is ({string.Join(", ", asked)})");
            s.CheckedAt = DateTime.Now.AddHours(-3);
            s.Health!.CheckedAt = DateTime.Now.AddHours(-73);
            mark = _fake200.Count;
            int n304 = _fake200.NotModified;
            await github.CheckFollowingAsync(quiet: true);
            asked = _fake200.Since(mark).Select(a => a.Path).ToList();
            Check(log, asked.Count == 8 && asked.Contains(P(Sextant200, "/commits?per_page=1")) && _fake200.NotModified - n304 >= 5 && s.Health.CheckedAt > DateTime.Now.AddMinutes(-5)
                       && s.Health is { LastCommitBy: "mira-sol", Weeks.Count: 52, Releases.Count: 30, OpenPulls: 8, RecentIssues: 7, StarDates.Count: 134 },
                $"days later: read again — what hasn't changed answers “not modified” ({_fake200.NotModified - n304} of {asked.Count}) and what was read stays");

            // quiet
            mark = _fake200.Count;
            var w = await AliveFollow200(github, fol, Wick200);
            fol.Fill();
            var wrow = fol.Rows.FirstOrDefault(r => r.FullName == Wick200);
            var wd = fol.Selected;
            var wt = wd?.Tiles.ToDictionary(x => x.Label);
            Check(log, w != null && wrow is { HasMark: true, AliveState: "quiet", AliveText: "Quiet for a year" } && fol.Rows.First(r => r.FullName == Sextant200).HasMark == false
                       && wd is { AliveState: "quiet" } && wd.AliveSummary == $"No commit since {Day200(520)} and no release since {Day200(700)}." && wd.CommitWeeksText == "No commits in the last year." && !wd.HasCommitWeeks
                       && wt!["Issues answered"].Value == "0 of 3" && wt["Stars"].Caption == "none in 30 days · none in 90 · 17 forks" && wt["Releases a year"].Value == "0" && wt["Open issues"] is { Value: "3", Caption: "and 0 open pull requests" },
                $"quiet: marked in the list; {wd?.AliveSummary} {wd?.CommitWeeksText} {(wt == null ? "" : string.Join(" | ", wt.Values.Select(x => $"{x.Label}: {x.Value} ({x.Caption})")))}");
            Check(log, _fake200.Since(mark).Count(a => a.Path.StartsWith(P(Wick200, "/stargazers"), StringComparison.Ordinal)) == 1 && w?.Health?.StarsAll == true,
                "a small project: its one page of stars is all of them");
            fol.Filter = "quiet";
            Check(log, fol.Rows.Count == 1 && fol.Rows[0].FullName == Wick200, "the filter: “quiet” finds it");
            fol.Filter = "";

            // archived: news
            var l = await AliveFollow200(github, fol, Lanterns200);
            Check(log, l != null && GitHubAlive.State(l, DateTime.Now) == "active", "another, alive");
            IssueAnswer200(P(Lanterns200), AliveRepo200(Lanterns200, "Lua", 30, 40, issues: 2, archived: true));
            var changes = await github.CheckFollowingAsync(quiet: false, only: Lanterns200);
            fol.Fill();
            var lrow = fol.Rows.FirstOrDefault(r => r.FullName == Lanterns200);
            Check(log, changes.Count == 1 && changes[0].Text == "lanterns was archived — it's read-only on GitHub now" && toasts.Toasts.Any(x => x.Message == changes[0].Text)
                       && lrow is { HasMark: true, AliveState: "archived", AliveText: "Archived" },
                $"archived: news — “{changes.FirstOrDefault()?.Text}” — and marked in the list");
            await fol.OpenAsync(Lanterns200);
            Check(log, fol.Selected is { AliveState: "archived" } ld && ld.AliveSummary.StartsWith("Archived on GitHub: it's read-only", StringComparison.Ordinal), $"its panel: {fol.Selected?.AliveSummary}");
            changes = await github.CheckFollowingAsync(quiet: true, only: Lanterns200);
            Check(log, changes.Count == 0, "… once");
            fol.Filter = "archived";
            Check(log, fol.Rows.Count == 1 && fol.Rows[0].FullName == Lanterns200, "the filter: “archived” finds it");
            fol.Filter = "";

            // an empty project, issues turned off
            mark = _fake200.Count;
            var v = await AliveFollow200(github, fol, Void200);
            asked = _fake200.Since(mark).Select(a => a.Path).ToList();
            var vd = fol.Selected;
            var vt = vd?.Tiles.ToDictionary(x => x.Label);
            int years = (int)((DateTime.Now - new DateTime(2021, 5, 1, 9, 0, 0, DateTimeKind.Utc).ToLocalTime()).TotalDays / 365.25);
            Check(log, v?.Health is { NoCommits: true, Weeks.Count: 0, WeeksPending: false, NoIssues: true, StarsAll: true }
                       && asked.SequenceEqual([P(Void200), P(Void200, "/releases?per_page=10"), P(Void200, "/tags?per_page=10"), P(Void200, "/commits?per_page=1"), P(Void200, "/stats/participation"), P(Void200, "/pulls?state=open&per_page=1")])
                       && vt!["Last commit"] is { Value: "none", Caption: "its main branch is empty" } && vt["Open issues"] is { Value: "—", Caption: "issues are off · 0 open pull requests" } && !vt.ContainsKey("Issues answered")
                       && !vt.ContainsKey("Releases a year") && vd!.AliveText == (years == 1 ? "Quiet for a year" : $"Quiet for {years} years") && vd.AliveSummary == "No commits at all and no releases." && vd.CommitWeeksText == "",
                $"an empty project (GitHub's “409” and “204”), issues off — not asked: {vd?.AliveText}, {vd?.AliveSummary} ({string.Join(", ", asked.Skip(3).Select(a => a.Replace(P(Void200), "")))})");

            // a big one: GitHub lists only its first 40,000 stars — Satchel's own count a day tells
            mark = _fake200.Count;
            var hull = await AliveFollow200(github, fol, Hull200);
            asked = _fake200.Since(mark).Select(a => a.Path).ToList();
            Check(log, hull?.Health is { CheckedAt: not null, StarDates.Count: 0, StarsAll: false, OpenPulls: 120, OpenIssues: 780, RecentIssues: 0 } && !asked.Any(a => a.Contains("/stargazers", StringComparison.Ordinal))
                       && hull.Health.StarCounts.Count == 1 && fol.Selected?.Tiles.FirstOrDefault(x => x.Label == "Last commit")?.Caption == "Mira Sol · on main",
                $"52,000 stars: its stars aren't listed ({asked.Count} asked); 780 open issues and 120 pull requests");
            hull!.Health!.StarCounts.Insert(0, new GitHubStarCount { Day = DateTime.Today.AddDays(-31), Stars = 51_000 });
            fol.Selected!.Refill();
            Check(log, fol.Selected.Tiles.First(x => x.Label == "Stars").Caption == $"+{N(1000)} in 30 days · {N(10_400)} forks", $"… a month of its own counts later: {fol.Selected.Tiles.First(x => x.Label == "Stars").Caption}");

            // followed before 2.0.0: read when opened
            hull.Health = null;
            fol.Selected = null;
            mark = _fake200.Count;
            await fol.OpenAsync(Hull200);
            await Until(() => hull.Health?.CheckedAt != null && !github.IsCheckingFollowing, 60);
            Check(log, hull.Health?.CheckedAt != null && _fake200.Since(mark).Any(a => a.Path == P(Hull200, "/commits?per_page=1")) && fol.Selected?.AliveText == "Active",
                "one followed before 2.0.0: read when its panel opens");

            // kept, and read back
            await Task.Delay(300);
            await Svc<Data.DataStore>().WaitIdleAsync();
            var json = await Svc<Data.DataStore>().GetSecureAsync("github.following");
            var kept = json == null ? null : JsonSerializer.Deserialize<GitHubFollowing>(json);
            Check(log, kept?.Items.FirstOrDefault(x => x.FullName == Sextant200)?.Health is { LastCommitBy: "mira-sol", Weeks.Count: 52, StarDates.Count: 134, Releases.Count: 30, OpenIssues: 32 },
                "kept (encrypted) with the project");
            await (Task)typeof(GitHubService).GetMethod("LoadFollowingAsync", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(github, null)!;
            fol.Selected = null;
            fol.Fill();
            Check(log, github.FindFollowed(Sextant200)?.Health is { RecentAnswered: 5, CloseDays: 4.0 } && github.FindFollowed(Wick200) is { } wk && GitHubAlive.Mark(wk, DateTime.Now) == "quiet"
                       && fol.Rows.Count(r => r.HasMark) == 3,
                $"read back: as it was ({fol.Rows.Count(r => r.HasMark)} marked: quiet, archived, empty)");
        }
        finally
        {
            _fake200.Etags = false;
            GitHubService.HealthReads = false;
        }
    }

    // ===== the look =====

    private static async Task AliveLook200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        var theme = settings.Theme;
        GitHubService.HealthReads = true;
        try
        {
            await SplitReset200(vm);
            var (github, fol) = await AliveSetup200Async(vm);
            foreach (var name in new[] { Sextant200, Wick200, Lanterns200, Hull200 }) await AliveFollow200(github, fol, name);
            IssueAnswer200($"/repos/{Lanterns200}", AliveRepo200(Lanterns200, "Lua", 30, 40, issues: 2, archived: true));
            await github.CheckFollowingAsync(quiet: true, only: Lanterns200);
            var page = await GitHubPage200Async(vm, "following:" + Sextant200);
            await Until(() => page.Following.Selected?.FullName == Sextant200, 30);
            await Task.Delay(800);
            Capture(window, Path.Combine(dir, "alive.png"));
            var view = FindVisuals<GitHubView>(window).FirstOrDefault(x => x.IsVisible);
            var texts = view == null ? [] : FindVisuals<TextBlock>(view).Where(x => x.IsVisible).Select(x => x.Text).ToList();
            Check(log, texts.Contains("Active") && texts.Contains("Quiet for a year") && texts.Contains("Archived") && texts.Contains("Releases a year") && texts.Contains("Issues answered")
                       && texts.Any(x => x.StartsWith("Commits a week", StringComparison.Ordinal)) && FindVisuals<Satchel.Controls.ColumnChart>(view!).Any(x => x.IsVisible),
                $"the list's marks and the panel: active, its tiles, commits a week ({texts.Count} texts)");
            await page.Following.OpenAsync(Wick200);
            await Task.Delay(600);
            Capture(window, Path.Combine(dir, "alive-quiet.png"));
            settings.Theme = "graphite";
            await page.Following.OpenAsync(Lanterns200);
            await Task.Delay(900);
            Capture(window, Path.Combine(dir, "alive-archived-dark.png"));
            settings.Theme = theme;
            await Task.Delay(500);
            page.Following.Selected = null;
        }
        finally
        {
            settings.Theme = theme;
            GitHubService.HealthReads = false;
        }
    }
}
#endif
