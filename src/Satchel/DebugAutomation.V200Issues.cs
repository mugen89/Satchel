#if DEBUG
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Windows.Controls;
using Satchel.Services;
using Satchel.ViewModels;
using Satchel.Views.Pages;

namespace Satchel;

/// <summary>
/// 2.0.0 checks for "Follow one issue or pull request" (<c>--debug-v200-only Issue</c>): links and owner/name#123 read as an issue
/// or a pull request (a project's own pages stay the project); GitHub's answers read — merged or not, why it was closed, where it is
/// now, a comment as one plain line; following one from its link — in its project's group, the project not read again when you
/// follow it, not twice, one GitHub doesn't have; the panel (follow the project too, the project here); counted, found by the
/// filter; kept and read back; Undo; a toast's Open. News: a new comment, closed, ready for review, merged (asked once when the
/// answer doesn't say), open again, closed as not planned with comments; a quiet one; one that's gone. The look, light and dark.
/// </summary>
internal static partial class DebugAutomation
{
    private const string Coral200 = "reef-tools/coral";
    private const string Drift200 = "kelp-labs/drift";
    private const string Title42 = "Crash when the tide table is empty";
    private const string Title57 = "Add a dark theme for charts";
    private static readonly string[] Labels42 = ["bug", "help wanted"];

    private static (long Id, string Author, string Body, DateTime At) C1001 => (1001, "sand-dollar", "It happens on **every** start.\r\n\r\n![shot](https://example.com/shot.png)", Base200.AddDays(-3));
    private static (long Id, string Author, string Body, DateTime At) C1002 => (1002, "reef-keeper", "> It happens on every start\r\n\r\nThanks — can you send [the log](https://example.com/log)?", Base200.AddDays(-1));
    private static (long Id, string Author, string Body, DateTime At) C1003 => (1003, "harbor-seal", "Same here on **2.1** — the table was empty again.", Base200.AddMinutes(5));

    /// <summary>An issue (or a pull request) as GitHub answers it. <paramref name="mergeSaid"/>: a pull request's answer says whether it was merged.</summary>
    private static string Issue200(string full, int number, string title, string author, int comments, DateTime updated, string state = "open", string? reason = null,
        bool pull = false, bool draft = false, bool mergeSaid = true, DateTime? mergedAt = null, DateTime? closedAt = null, string[]? labels = null)
    {
        var d = new Dictionary<string, object?>
        {
            ["number"] = number, ["title"] = title, ["state"] = state, ["state_reason"] = reason, ["user"] = new { login = author, avatar_url = "" },
            ["comments"] = comments, ["created_at"] = When200(Base200.AddDays(-30)), ["updated_at"] = When200(updated),
            ["closed_at"] = closedAt is { } c ? When200(c) : null, ["html_url"] = $"https://github.com/{full}/{(pull ? "pull" : "issues")}/{number}",
            ["repository_url"] = $"https://api.github.com/repos/{full}", ["labels"] = (labels ?? []).Select(l => new { name = l, color = "d73a4a" }).ToArray()
        };
        if (pull)
        {
            var pr = new Dictionary<string, object?> { ["url"] = $"https://api.github.com/repos/{full}/pulls/{number}" };
            if (mergeSaid) pr["merged_at"] = mergedAt is { } m ? When200(m) : null;
            d["pull_request"] = pr;
            d["draft"] = draft;
        }
        return J200(d);
    }

    private static string Comments200(string full, int number, params (long Id, string Author, string Body, DateTime At)[] list) =>
        J200(list.Select(c => new
        {
            id = c.Id, user = new { login = c.Author, avatar_url = "" }, body = c.Body, created_at = When200(c.At), updated_at = When200(c.At),
            html_url = $"https://github.com/{full}/issues/{number}#issuecomment-{c.Id}"
        }).ToArray());

    /// <summary>The same answer for every token (the parts may run with accounts connected or none).</summary>
    private static void IssueAnswer200(string path, string json)
    {
        foreach (var paths in _fake200.Answers.Values.Distinct()) paths[path] = json;
    }

    private static void IssueGone200(string path)
    {
        foreach (var paths in _fake200.Answers.Values.Distinct()) paths.Remove(path);
    }

    private static void IssueSeed200()
    {
        IssueAnswer200($"/repos/{Coral200}", J200(Repo200(Coral200, "Rust", 310, 1)));
        IssueAnswer200($"/repos/{Coral200}/releases", J200(new[] { Release200(Coral200, "v2.1", 4, 80) }));
        IssueAnswer200($"/repos/{Coral200}/issues/42", Issue200(Coral200, 42, Title42, "sand-dollar", 2, Base200.AddDays(-1), labels: Labels42));
        IssueAnswer200($"/repos/{Coral200}/issues/42/comments", Comments200(Coral200, 42, C1001, C1002));
        IssueAnswer200($"/repos/{Coral200}/issues/57", Issue200(Coral200, 57, Title57, "sea-urchin", 0, Base200.AddDays(-2), pull: true, draft: true));
        IssueGone200($"/repos/{Coral200}/pulls/57");
        IssueAnswer200($"/repos/{Drift200}", J200(Repo200(Drift200, "Go", 44, 2)));
        IssueAnswer200($"/repos/{Drift200}/releases", J200(new[] { Release200(Drift200, "v0.4", 9, 12) }));
        IssueAnswer200($"/repos/{Drift200}/issues/3", Issue200(Drift200, 3, "Export to CSV", "tide-pool", 0, Base200.AddDays(-5)));
        IssueGone200($"/repos/{Drift200}/issues/3/comments");
    }

    /// <summary>Online, the made-up GitHub's issues, and one project followed (reef-tools/coral, in the group Tools); GitHub → Following open.</summary>
    private static async Task<(GitHubService GitHub, GitHubFollowingSection Fol)> IssueSetup200Async(MainWindowViewModel vm)
    {
        Svc<SettingsService>().Current.OnlineFeatures = true;
        var github = Svc<GitHubService>();
        await github.LoadAsync();
        await Until(() => !github.IsCheckingFollowing, 50);
        IssueSeed200();
        var coral = Follow1519(Coral200, "Reef charts for small boats", "Rust", 310);
        coral.Group = "Tools";
        SetFollowing1519(new GitHubFollowing { Notify = false, EveryMinutes = 0, Groups = [new GitHubFollowGroup { Name = "Tools", Color = "teal" }], Items = [coral] });
        github.ApplyFollowTimer();
        await github.SaveFollowingAsync();
        var (_, fol) = await Page153Async(vm);
        fol.Selected = null;
        fol.ShowAllCommand.Execute(null);
        fol.Fill();
        return (github, fol);
    }

    // ===== offline: reading =====

    private static Task IssueRead200(StringBuilder log)
    {
        (string In, string Out)[] cases =
        [
            ("reef-tools/coral#42", "issue:reef-tools/coral#42"),
            ("reef-tools/coral #42", "issue:reef-tools/coral#42"),
            ("https://github.com/reef-tools/coral/issues/42", "issue:reef-tools/coral#42"),
            ("https://github.com/reef-tools/coral/issues/42#issuecomment-1001", "issue:reef-tools/coral#42"),
            ("github.com/reef-tools/coral/pull/57/files", "issue:reef-tools/coral#57"),
            ("<https://github.com/reef-tools/coral/pull/57#discussion_r9>", "issue:reef-tools/coral#57"),
            ("https://api.github.com/repos/reef-tools/coral/pulls/57", "issue:reef-tools/coral#57"),
            ("https://api.github.com/repos/reef-tools/coral/issues/42/comments", "issue:reef-tools/coral#42"),
            ("https://github.com/reef-tools/coral/issues", "repo:reef-tools/coral"),
            ("https://github.com/reef-tools/coral/issues/new", "repo:reef-tools/coral"),
            ("https://github.com/reef-tools/coral/pulls", "repo:reef-tools/coral"),
            ("https://github.com/reef-tools/coral/releases/tag/v2.1", "repo:reef-tools/coral"),
            ("reef-tools/coral#0", "repo:reef-tools/coral"),
            ("issues/coral#5", ":"),
            ("https://gitlab.com/reef-tools/coral/-/issues/42", ":"),
        ];
        var wrong = cases.Select(c => (c.In, c.Out, Got: GitHubUpdates.ReadInput(c.In))).Where(c => $"{c.Got.Kind}:{c.Got.Value}" != c.Out).ToList();
        Check(log, wrong.Count == 0, $"links and owner/name#123 read as an issue or a pull request; a project's own pages stay the project ({cases.Length} cases{(wrong.Count > 0 ? "; wrong: " + string.Join(" | ", wrong.Select(w => $"{w.In} → {w.Got.Kind}:{w.Got.Value}")) : "")})");
        Check(log, GitHubUpdates.ParseIssueKey("reef-tools/coral#42") == ("reef-tools/coral", 42) && GitHubUpdates.ParseIssueKey("reef-tools/coral") == null
                   && GitHubUpdates.ParseIssueKey("coral#4") == null && GitHubUpdates.ParseIssueKey("reef-tools/coral#x") == null && GitHubUpdates.ParseIssueKey("reef-tools/coral#0") == null,
            "a key: owner/name#number");
        Check(log, GitHubUpdates.ParseRepo("https://github.com/reef-tools/coral/pull/57") == Coral200, "… and its project, where a project is asked for");

        static (GitHubFollowedIssue Issue, bool MergeKnown, string? Project, int Number) Read(string json)
        {
            using var doc = JsonDocument.Parse(json);
            return GitHubService.ReadIssue(doc.RootElement);
        }
        var merged = Read(Issue200(Coral200, 57, Title57, "sea-urchin", 4, Base200, state: "closed", pull: true, mergedAt: Base200, closedAt: Base200, labels: ["ui"]));
        Check(log, merged.Issue is { IsPull: true, Status: "merged", CommentCount: 4, Author: "sea-urchin", IsOpen: false } && merged.MergeKnown && merged.Project == Coral200
                   && merged.Number == 57 && merged.Issue.Labels.SequenceEqual(["ui"]) && GitHubUpdates.StatusText(merged.Issue) == "Merged", "a merged pull request");
        var unmerged = Read(Issue200(Coral200, 58, "Try a new font", "sea-urchin", 0, Base200, state: "closed", pull: true, closedAt: Base200));
        Check(log, unmerged.Issue.Status == "declined" && unmerged.MergeKnown && GitHubUpdates.StatusText(unmerged.Issue) == "Closed without merging", "one closed without merging");
        var unsaid = Read(Issue200(Coral200, 59, "Faster charts", "sea-urchin", 0, Base200, state: "closed", pull: true, mergeSaid: false, closedAt: Base200));
        Check(log, !unsaid.MergeKnown, "an answer that doesn't say whether it was merged is noticed (then it's asked)");
        var notPlanned = Read(Issue200(Drift200, 3, "Export to CSV", "tide-pool", 0, Base200, state: "closed", reason: "not_planned", closedAt: Base200));
        Check(log, notPlanned.Issue is { IsPull: false, Status: "declined" } && GitHubUpdates.StatusText(notPlanned.Issue) == "Closed as not planned", "an issue closed as not planned");
        var done = Read(Issue200(Drift200, 4, "Dark mode", "tide-pool", 1, Base200, state: "closed", reason: "completed", closedAt: Base200));
        Check(log, done.Issue.Status == "closed" && GitHubUpdates.StatusText(done.Issue) == "Closed", "… and one closed as done");
        var draft = Read(Issue200(Coral200, 57, Title57, "sea-urchin", 0, Base200, pull: true, draft: true));
        Check(log, draft.Issue is { Status: "draft", IsOpen: true } && GitHubUpdates.StatusText(draft.Issue) == "Draft" && GitHubUpdates.StatusText(null) == "Not read yet", "a draft");
        var moved = Read(Issue200("reef-tools/coral-charts", 7, Title42, "sand-dollar", 0, Base200));
        Check(log, moved.Project == "reef-tools/coral-charts" && moved.Number == 7, "where it is now (one moved to another project: GitHub answers for the new place)");

        var text = GitHubUpdates.CommentText("<!-- a template -->\r\n> It happens on every start\r\n\r\nThanks <b>for</b> this &amp; [the log](https://example.com/log).\r\n"
                                             + "![shot](https://example.com/shot.png)\r\n## Steps\r\n- Open it\r\n```\r\nat Coral.Tide()\r\n```\r\nSee `tide.json`, **twice**.");
        Check(log, text == "It happens on every start Thanks for this & the log. Steps Open it at Coral.Tide() See tide.json, twice.", $"a comment as one plain line: “{text}”");
        var longText = GitHubUpdates.CommentText(string.Join(" ", Enumerable.Repeat("waves", 80)));
        Check(log, longText.Length == 300 && longText.EndsWith('…'), $"… at most about 300 characters ({longText.Length})");

        var project = new GitHubFollow { FullName = Coral200 };
        var issue = new GitHubFollow { FullName = Coral200, Number = 42, Issue = new GitHubFollowedIssue { Title = Title42 } };
        var pull = new GitHubFollow { FullName = Coral200, Number = 57, Issue = new GitHubFollowedIssue { Title = Title57, IsPull = true } };
        Check(log, issue is { Key: "reef-tools/coral#42", ShortName: "coral #42", HtmlUrl: "https://github.com/reef-tools/coral/issues/42", IsIssue: true, WatchesCommits: false }
                   && project is { Key: Coral200, HtmlUrl: "https://github.com/reef-tools/coral", IsIssue: false }, "an issue's key, name and page");
        Check(log, GitHubUpdates.CountText([project, issue, pull]) == "1 project, 1 issue, 1 pull request" && GitHubUpdates.CountText([issue]) == "1 issue"
                   && GitHubUpdates.CountText([project, project]) == "2 projects" && GitHubUpdates.CountText([]) == "0 projects", "counted: projects, issues, pull requests");
        GitHubChange a = new(Coral200, "a", ""), b = new("reef-tools/coral#42", "b", ""), c = new("kelp-labs/drift#3", "c", "");
        Check(log, GitHubUpdates.NewsText([a, b]) == "2 projects, issues and pull requests you follow have news" && GitHubUpdates.NewsText([b, c]) == "2 issues and pull requests you follow have news"
                   && GitHubUpdates.NewsText([a, a]) == "2 projects you follow have news", "several at once: who has news");

        var f = new GitHubFollow
        {
            FullName = Coral200, Number = 42,
            Issue = new GitHubFollowedIssue
            {
                Title = Title42, Author = "sand-dollar", CreatedAt = new DateTime(2026, 11, 1, 9, 0, 0), HtmlUrl = "https://github.com/reef-tools/coral/issues/42",
                State = "closed", StateReason = "completed", ClosedAt = new DateTime(2026, 12, 2, 10, 5, 0), CommentCount = 2,
                Comments =
                [
                    new GitHubIssueComment { Id = 2, Author = "reef-keeper", Text = "Fixed in 2.2", At = new DateTime(2026, 12, 2, 10, 0, 0), Url = "https://github.com/reef-tools/coral/issues/42#issuecomment-2" },
                    new GitHubIssueComment { Id = 1, Author = "sand-dollar", Text = "Me too", At = new DateTime(2026, 11, 20, 10, 0, 0) }
                ],
                Events = [new GitHubIssueEvent { Kind = "closed", At = new DateTime(2026, 12, 2, 10, 5, 0) }]
            }
        };
        var updates = GitHubUpdates.Of(f);
        Check(log, string.Join(",", updates.Select(u => u.Key)) == "closed:20261202100500,comment:2,comment:1,opened" && updates[^1] is { Title: "Opened", Subtitle: "by sand-dollar" }
                   && updates[1].Url.EndsWith("#issuecomment-2", StringComparison.Ordinal) && updates[2].Url == f.HtmlUrl,
            $"an issue's updates: what happened and its comments, newest first — how it started last ({string.Join(",", updates.Select(u => u.Key))})");
        Check(log, GitHubUpdates.IssueNewsText(updates.Take(2).ToList()) == "closed · 1 new comment" && GitHubUpdates.IssueNewsText([updates[1], updates[2]]) == "2 new comments",
            "its “new” pill");
        var said = GitHubUpdates.Describe(f, updates.Take(2).ToList(), updates.Count);
        var saidComments = GitHubUpdates.Describe(f, [updates[1], updates[2]], updates.Count);
        Check(log, said == "coral #42 is closed — " + Title42 + " (and a new comment)" && saidComments == "coral #42: 2 new comments — " + Title42, $"its toasts: “{said}”, “{saidComments}”");
        return Task.CompletedTask;
    }

    // ===== following one =====

    private static async Task IssueFollow200Async(MainWindowViewModel vm, StringBuilder log)
    {
        var (github, fol) = await IssueSetup200Async(vm);
        var toasts = Svc<ToastService>();
        string? Last() => toasts.Toasts.LastOrDefault()?.Message;

        int mark = _fake200.Count;
        fol.Input = "https://github.com/reef-tools/coral/issues/42#issuecomment-1001";
        await fol.FollowCommand.ExecuteAsync(null);
        var f42 = github.FindFollowedIssue(Coral200, 42);
        var asked = _fake200.Since(mark).Select(a => a.Path).ToList();
        Check(log, f42 is { Primed: true, Group: "Tools", Issue: { Title: Title42, CommentCount: 2, IsPull: false } } && f42.Issue.Comments.Select(c => c.Id).SequenceEqual([1002L, 1001L])
                   && fol.Input.Length == 0 && f42.Repo?.FullName == Coral200,
            $"followed from its link (a comment's): its two comments, newest first; in its project's group ({f42?.Group})");
        Check(log, asked.SequenceEqual([$"/repos/{Coral200}/issues/42", $"/repos/{Coral200}/issues/42/comments?per_page=100&page=1"]),
            $"two requests — not the project: you follow it ({string.Join(", ", asked)})");
        Check(log, Last() == "Following coral #42 — an issue, open, 2 comments", $"it says so: {Last()}");
        var d = fol.Selected;
        Check(log, d is { IsIssue: true, IsProject: false, Heading: Title42, StatusText: "Open", Status: "open", CanFollowProject: false, ProjectFollowed: true, IssueLabels: "bug · help wanted", NoTimeline: false }
                   && d.Timeline.Count == 3 && d.Timeline.All(t => !t.IsNew) && d.Timeline[0] is { Title: "reef-keeper", IsEvent: false } && d.Timeline[^1] is { Title: "Opened", IsEvent: true }
                   && d.Tiles.Count == 3 && d.Tiles[0].Value == "Open" && d.Tiles[1].Value == "2" && !d.IsEmpty && d.Releases.Count == 0,
            $"its panel: the title, open, GitHub's labels, its comments (none new), how it started — {d?.Heading} · {d?.StatusText} · {d?.Timeline.Count}");
        Check(log, d?.Description.StartsWith("reef-tools/coral #42 · issue by sand-dollar · opened ", StringComparison.Ordinal) == true
                   && d.Timeline[0].Text == "It happens on every start Thanks — can you send the log?" && d.Timeline[1].Text == "It happens on every start.",
            $"… under the title: {d?.Description}; comments as plain lines: “{d?.Timeline[0].Text}”, “{d?.Timeline[1].Text}”");

        var tools = fol.Sections.FirstOrDefault(s => s.Name == "Tools");
        var row = tools?.Rows.FirstOrDefault(r => r.IsIssue);
        Check(log, tools?.Rows.Count == 2 && row is { NumberText: " #42", IssueTitle: Title42, StatusText: "Open", Status: "open", HasLatest: false, ShowEmptyText: false, IsNew: false, HasDescription: false }
                   && row.IssueMeta.StartsWith("issue · 2 comments · updated ", StringComparison.Ordinal) && fol.Sections.Count == 1,
            $"listed in Tools with its project: #42, its title, open — {row?.IssueMeta}");

        // owner/name#3, of a project you don't follow
        mark = _fake200.Count;
        fol.Input = "kelp-labs/drift#3";
        await fol.FollowCommand.ExecuteAsync(null);
        var f3 = github.FindFollowedIssue(Drift200, 3);
        asked = _fake200.Since(mark).Select(a => a.Path).ToList();
        Check(log, f3 is { Group: "", Issue.CommentCount: 0 } && f3.Repo?.FullName == Drift200 && asked.SequenceEqual([$"/repos/{Drift200}/issues/3", $"/repos/{Drift200}"])
                   && github.FindFollowed(Drift200) == null, $"owner/name#3: followed, in no group; its project read once, for its owner's picture ({string.Join(", ", asked)})");
        d = fol.Selected;
        Check(log, d is { IsIssue: true, CanFollowProject: true, ProjectFollowed: false, NoTimeline: true } && d.Timeline.Count == 1 && d.Tiles[1].Caption == "none yet"
                   && d.WatchNote == "Closing it counts, reopening — and every new comment.", "its panel offers to follow the project; no comments yet");
        await d!.FollowProjectCommand.ExecuteAsync(null);
        Check(log, github.FindFollowed(Drift200) is { Repo: not null, IsIssue: false } && ReferenceEquals(fol.Selected, d) && d is { CanFollowProject: false, ProjectFollowed: true }
                   && Last() == "Following kelp-labs/drift — latest release v0.4", $"Follow the project too: followed ({Last()}), and the issue stays open");
        await d.ShowProjectCommand.ExecuteAsync(null);
        Check(log, fol.Selected is { IsIssue: false, FullName: Drift200, IsProject: true }, "The project here: opens it");

        // a pull request's link (its files)
        fol.Input = "https://github.com/reef-tools/coral/pull/57/files";
        await fol.FollowCommand.ExecuteAsync(null);
        var f57 = github.FindFollowedIssue(Coral200, 57);
        Check(log, f57 is { Issue: { IsPull: true, Status: "draft" }, Group: "Tools" } && fol.Selected is { StatusText: "Draft" }
                   && fol.Selected.WatchNote.StartsWith("Merging or closing it counts", StringComparison.Ordinal) && fol.Selected.Description.Contains("pull request by sea-urchin", StringComparison.Ordinal),
            $"a pull request from its files' link: a draft, in Tools — {fol.Selected?.Description}");

        // again, and one GitHub doesn't have
        fol.Input = "reef-tools/coral#42";
        await fol.FollowCommand.ExecuteAsync(null);
        Check(log, github.Following.Items.Count(x => x.Key == "reef-tools/coral#42") == 1 && Last() == "You follow reef-tools/coral #42 already", $"not twice: {Last()}");
        fol.Input = "reef-tools/coral#999";
        await fol.FollowCommand.ExecuteAsync(null);
        Check(log, fol.InputError == "GitHub doesn't have #999 in reef-tools/coral — or the project is private." && github.FindFollowedIssue(Coral200, 999) == null, $"one GitHub doesn't have: {fol.InputError}");
        fol.Input = "https://github.com/reef-tools/coral/issues/new";
        await fol.FollowCommand.ExecuteAsync(null);
        Check(log, github.Following.Items.Count == 5 && github.FindFollowed(Coral200) is { IsIssue: false }, "a link to “new issue” is the project (followed already)");
        fol.Input = "";

        // counted, found by the filter
        fol.Fill();
        Check(log, fol.CountText == "2 projects, 2 issues, 1 pull request", $"counted: {fol.CountText}");
        fol.Filter = "#57";
        Check(log, fol.Rows.Count == 1 && fol.Rows[0].Follow.Number == 57, "the filter finds #57");
        fol.Filter = "tide table";
        Check(log, fol.Rows.Count == 1 && fol.Rows[0].Follow.Number == 42, "… an issue by its title");
        fol.Filter = "sea-urchin";
        Check(log, fol.Rows.Count == 1 && fol.Rows[0].Follow.Number == 57, "… or by who opened it");
        fol.Filter = "help wanted";
        Check(log, fol.Rows.Count == 1 && fol.Rows[0].Follow.Number == 42, "… or by GitHub's labels");
        fol.Filter = "";

        // kept, and read back: the project is the project, the issue the issue
        await Task.Delay(300);
        await Svc<Data.DataStore>().WaitIdleAsync();
        var json = await Svc<Data.DataStore>().GetSecureAsync("github.following");
        var kept = json == null ? null : JsonSerializer.Deserialize<GitHubFollowing>(json);
        var k42 = kept?.Items.FirstOrDefault(x => x.Number == 42);
        Check(log, k42 is { FullName: Coral200, Primed: true, Issue: { Title: Title42, Comments.Count: 2, State: "open" } } && kept!.Items.Count == 5, "kept (encrypted): its number, state and comments");
        await (Task)typeof(GitHubService).GetMethod("LoadFollowingAsync", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(github, null)!;
        fol.Selected = null;
        fol.Fill();
        Check(log, github.FindFollowed(Coral200) is { IsIssue: false } && github.FindFollowedKey("reef-tools/coral#42") is { Number: 42, Issue.Comments.Count: 2 }
                   && github.FindFollowedKey(Coral200) is { IsIssue: false } && github.Following.Items.Count == 5 && fol.Rows.Count == 5,
            "read back: the project and its issues apart");

        // stop following, Undo
        var row3 = fol.Rows.First(r => r.Follow.Number == 3);
        await fol.UnfollowCommand.ExecuteAsync(row3);
        var undo = Undo1517();
        Check(log, github.FindFollowedIssue(Drift200, 3) == null && undo?.Message == "Stopped following kelp-labs/drift #3", $"stopped following #3 — {undo?.Message}");
        undo?.ActCommand.Execute(null);
        await Until(() => github.FindFollowedIssue(Drift200, 3) != null);
        Check(log, github.FindFollowedIssue(Drift200, 3) != null, "Undo: followed again");

        // a toast's Open, with or without "following:"
        var page = await GitHubPage200Async(vm, "following:reef-tools/coral#57");
        await Until(() => page.Following.Selected != null, 30);
        Check(log, page.IsFollowingView && page.Following.Selected?.Follow.Number == 57, "a toast's Open (following:reef-tools/coral#57) opens the pull request");
        page = await GitHubPage200Async(vm, "reef-tools/coral#42");
        await Until(() => page.Following.Selected?.Follow.Number == 42, 30);
        Check(log, page.IsFollowingView && page.Following.Selected?.Follow.Number == 42, "… and reef-tools/coral#42 the issue");
        page.Following.Selected = null;
    }

    // ===== news =====

    private static async Task IssueNews200Async(MainWindowViewModel vm, StringBuilder log)
    {
        var (github, fol) = await IssueSetup200Async(vm);
        foreach (var (name, n) in new[] { (Coral200, 42), (Coral200, 57), (Drift200, 3) })
        {
            var (_, problem) = await github.FollowIssueAsync(name, n);
            if (problem != null) Check(log, false, $"follow {name}#{n}: {problem}");
        }
        fol.Fill();
        GitHubFollow F(int n) => github.Following.Items.First(x => x.Number == n);
        var t0 = Base200;
        var path42 = $"/repos/{Coral200}/issues/42";
        var path57 = $"/repos/{Coral200}/issues/57";
        var path3 = $"/repos/{Drift200}/issues/3";
        Task<List<GitHubChange>> CheckNowAsync() => github.CheckFollowingAsync(quiet: true, force: true);
        string Said(List<GitHubChange> list) => string.Join(" | ", list.Select(c => c.Repo + ": " + c.Text));
        Check(log, github.Following.Items.Where(x => x.IsIssue).All(x => x.Primed && !GitHubUpdates.IsNew(x)), "just followed: nothing is news");
        var quietly = await CheckNowAsync();
        Check(log, quietly.Count == 0, $"checked again with nothing new: nothing said ({Said(quietly)})");

        // a new comment
        IssueAnswer200(path42, Issue200(Coral200, 42, Title42, "sand-dollar", 3, t0.AddMinutes(5), labels: Labels42));
        IssueAnswer200(path42 + "/comments", Comments200(Coral200, 42, C1001, C1002, C1003));
        var changes = await CheckNowAsync();
        Check(log, changes.Count == 1 && changes[0] is { Repo: "reef-tools/coral#42", Text: "coral #42: a new comment from harbor-seal — " + Title42 }
                   && changes[0].Url.EndsWith("#issuecomment-1003", StringComparison.Ordinal), $"a new comment: {Said(changes)}");
        fol.Fill();
        var row = fol.Rows.First(r => r.Follow.Number == 42);
        Check(log, row is { IsNew: true, NewText: "1 new comment" } && ReferenceEquals(fol.Rows[0], row) && fol.NewCount == 1, $"its row says so, at the top ({row.NewText})");
        var line = new FollowLine(F(42), GitHubUpdates.Latest(F(42)), GitHubUpdates.Unseen(F(42)).Count);
        Check(log, line is { Name: "coral #42", LatestText: "Open", NewText: "1 new comment", Detail: Title42, IsNew: true, OpenTip: "Open it on GitHub" },
            $"on the dashboard: {line.Name} · {line.LatestText} · {line.NewText}");
        var lately = fol.Updates.FirstOrDefault(u => u.Follow == F(42));
        Check(log, lately is { Headline: "comment", IsNew: true, Project: "coral #42" } && lately.Detail == "harbor-seal: Same here on 2.1 — the table was empty again."
                   && fol.Updates.All(u => u.Update.Kind != "opened"), $"in Lately: {lately?.Project} {lately?.Headline} — {lately?.Detail}");
        await fol.OpenAsync("reef-tools/coral#42");
        var d = fol.Selected!;
        Check(log, d.Timeline[0] is { Title: "harbor-seal", IsNew: true } && d.Timeline.Count(t => t.IsNew) == 1 && !GitHubUpdates.IsNew(F(42)) && d.Tiles[1].Value == "3",
            "opened: seen — the new comment stays marked while it's open");

        // closed (its comments not read again: no new ones)
        IssueAnswer200(path42, Issue200(Coral200, 42, Title42, "sand-dollar", 3, t0.AddMinutes(10), state: "closed", reason: "completed", closedAt: t0.AddMinutes(10), labels: Labels42));
        int mark = _fake200.Count;
        changes = await CheckNowAsync();
        var asked = _fake200.Since(mark).Select(a => a.Path).ToList();
        Check(log, changes.Count == 1 && changes[0].Text == "coral #42 is closed — " + Title42 && !asked.Any(p => p.StartsWith(path42 + "/comments", StringComparison.Ordinal)),
            $"closed: {Said(changes)}");
        fol.Fill();
        Check(log, F(42).Issue!.Status == "closed" && fol.Rows.First(r => r.Follow.Number == 42) is { StatusText: "Closed", NewText: "closed" } && fol.Selected?.Tiles[0].Value == "Closed"
                   && fol.Selected.Timeline[0] is { Title: "Closed", IsEvent: true, IsNew: true }, "… closed in its row and its panel");

        // ready for review, then merged — the answer not saying whether: asked, once
        IssueAnswer200(path57, Issue200(Coral200, 57, Title57, "sea-urchin", 0, t0.AddMinutes(12), pull: true, draft: false));
        changes = await CheckNowAsync();
        Check(log, changes.Count == 1 && changes[0].Text == "coral #57 is ready for review — " + Title57, $"ready for review: {Said(changes)}");
        IssueAnswer200(path57, Issue200(Coral200, 57, Title57, "sea-urchin", 0, t0.AddMinutes(14), state: "closed", pull: true, mergeSaid: false, closedAt: t0.AddMinutes(14)));
        IssueAnswer200($"/repos/{Coral200}/pulls/57", J200(new { number = 57, state = "closed", merged_at = When200(t0.AddMinutes(14)) }));
        mark = _fake200.Count;
        changes = await CheckNowAsync();
        asked = _fake200.Since(mark).Select(a => a.Path).ToList();
        Check(log, changes.Count == 1 && changes[0].Text == "coral #57 is merged — " + Title57 && asked.Count(p => p == $"/repos/{Coral200}/pulls/57") == 1 && F(57).Issue!.Status == "merged",
            $"merged — GitHub's answer didn't say, so it was asked: {Said(changes)}");
        mark = _fake200.Count;
        changes = await CheckNowAsync();
        asked = _fake200.Since(mark).Select(a => a.Path).ToList();
        Check(log, changes.Count == 0 && !asked.Contains($"/repos/{Coral200}/pulls/57"), "… once: the next check knows");
        fol.Fill();
        Check(log, fol.Rows.First(r => r.Follow.Number == 57) is { StatusText: "Merged", Status: "merged", NewText: "merged" }, "merged, in its row");

        // open again
        IssueAnswer200(path42, Issue200(Coral200, 42, Title42, "sand-dollar", 3, t0.AddMinutes(16), labels: Labels42));
        changes = await CheckNowAsync();
        Check(log, changes.Count == 1 && changes[0].Text == "coral #42 is open again — " + Title42, $"open again: {Said(changes)}");

        // closed as not planned, with two comments
        IssueAnswer200(path3, Issue200(Drift200, 3, "Export to CSV", "tide-pool", 2, t0.AddMinutes(19), state: "closed", reason: "not_planned", closedAt: t0.AddMinutes(18)));
        IssueAnswer200(path3 + "/comments", Comments200(Drift200, 3, (3001, "kelp-keeper", "Out of scope for now, sorry.", t0.AddMinutes(17)), (3002, "tide-pool", "Fair enough.", t0.AddMinutes(19))));
        changes = await CheckNowAsync();
        Check(log, changes.Count == 1 && changes[0].Text == "drift #3 is closed as not planned — Export to CSV (2 new comments too)", $"closed as not planned, with comments: {Said(changes)}");
        fol.Fill();
        Check(log, fol.Rows.First(r => r.Follow.Number == 3) is { StatusText: "Closed as not planned", Status: "declined", NewText: "closed · 2 new comments" }, "… in its row");

        // a quiet one: no toast, still news in the list
        F(42).Notify = false;
        IssueAnswer200(path42, Issue200(Coral200, 42, Title42, "sand-dollar", 4, t0.AddMinutes(20), labels: Labels42));
        IssueAnswer200(path42 + "/comments", Comments200(Coral200, 42, C1001, C1002, C1003, (1004, "reef-keeper", "Fixed in 2.2.", t0.AddMinutes(20))));
        changes = await CheckNowAsync();
        fol.Fill();
        Check(log, changes.Count == 0 && fol.Rows.First(r => r.Follow.Number == 42).IsNew && F(42).Issue!.Comments[0].Id == 1004, $"a quiet one: nothing said, still new in the list ({Said(changes)})");
        F(42).Notify = true;

        // gone
        IssueGone200(path3);
        changes = await CheckNowAsync();
        fol.Fill();
        Check(log, changes.Count == 0 && F(3).Error.Length > 0 && fol.Rows.First(r => r.Follow.Number == 3).HasError, $"gone from GitHub: said in its row ({F(3).Error})");
        Check(log, github.Following.Items.Count(x => x.Error.Length > 0) == 1, "(the rest read fine)");
        IssueSeed200();
        fol.Selected = null;
    }

    // ===== the look =====

    private static async Task IssueLook200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        var theme = settings.Theme;
        try
        {
            await SplitReset200(vm);
            var (github, fol) = await IssueSetup200Async(vm);
            foreach (var (name, n) in new[] { (Coral200, 42), (Coral200, 57), (Drift200, 3) }) await github.FollowIssueAsync(name, n);
            // news for the pictures: a new comment on #42, #3 closed as not planned
            IssueAnswer200($"/repos/{Coral200}/issues/42", Issue200(Coral200, 42, Title42, "sand-dollar", 3, Base200.AddMinutes(5), labels: Labels42));
            IssueAnswer200($"/repos/{Coral200}/issues/42/comments", Comments200(Coral200, 42, C1001, C1002, C1003));
            IssueAnswer200($"/repos/{Drift200}/issues/3", Issue200(Drift200, 3, "Export to CSV", "tide-pool", 0, Base200.AddMinutes(8), state: "closed", reason: "not_planned", closedAt: Base200.AddMinutes(8)));
            await github.CheckFollowingAsync(quiet: true, force: true);
            var page = await GitHubPage200Async(vm, "following:reef-tools/coral#42");
            await Until(() => page.Following.Selected?.Follow.Number == 42, 30);
            await Task.Delay(700);
            Capture(window, Path.Combine(dir, "issues.png"));
            var view = FindVisuals<GitHubView>(window).FirstOrDefault(v => v.IsVisible);
            var texts = view == null ? [] : FindVisuals<TextBlock>(view).Where(t => t.IsVisible).Select(t => t.Text).ToList();
            Check(log, texts.Contains(Title42) && texts.Contains("Draft") && texts.Contains("Closed as not planned") && texts.Contains("Latest") && texts.Contains("harbor-seal"),
                $"the list and the panel show the issues' state and comments ({texts.Count} texts)");
            settings.Theme = "graphite";
            await Task.Delay(900);
            Capture(window, Path.Combine(dir, "issues-dark.png"));
            settings.Theme = theme;
            await Task.Delay(500);
            // the pull request's panel
            await page.Following.OpenAsync("reef-tools/coral#57");
            await Task.Delay(600);
            Capture(window, Path.Combine(dir, "issues-pull.png"));
            page.Following.Selected = null;
            IssueSeed200();
        }
        finally { settings.Theme = theme; }
    }
}
#endif
