#if DEBUG
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using Satchel.Behaviors;
using Satchel.Core;
using Satchel.Data;
using Satchel.Services;
using Satchel.ViewModels;

namespace Satchel;

/// <summary>
/// Version 1.5.3 checks (<c>--debug-v153-test &lt;dir&gt;</c>, <c>--debug-v153-only part,part</c>): GitHub → Following — reading what
/// you type (links, owner/name, a profile, words to search), what counts as news (releases, pre-releases too, every commit, tags
/// when there are no releases), following through a made-up GitHub (nothing goes online): "not modified" answers, a new release
/// with a toast and its Open, pre-releases, commits, tags, a project renamed or gone, GitHub's hourly limit, Undo, privacy, the
/// dashboard widget, what's kept in the vault, screenshots. <c>--debug-v153-online &lt;dir&gt;</c> reads real public projects.
/// Made-up names only in the made-up GitHub (the repo is public).
/// </summary>
internal static partial class DebugAutomation
{
    /// <summary>A made-up GitHub: answers by path with ETags ("not modified" when nothing changed), 404 for what it hasn't got, the hourly limit on demand.</summary>
    private sealed class FakeGitHub153
    {
        public readonly Dictionary<string, string> Answers = new(StringComparer.OrdinalIgnoreCase);
        public bool Limited;
        public int Requests, NotModified;
        public readonly List<string> Paths = [];

        public Task<HttpResponseMessage> Answer(HttpRequestMessage request)
        {
            Requests++;
            var uri = request.RequestUri!;
            Paths.Add(uri.PathAndQuery);
            HttpResponseMessage r;
            if (Limited)
            {
                r = new HttpResponseMessage(HttpStatusCode.Forbidden) { Content = new StringContent("""{"message":"API rate limit exceeded"}""") };
                r.Headers.Add("X-RateLimit-Remaining", "0");
                r.Headers.Add("X-RateLimit-Limit", "60");
                return Task.FromResult(r);
            }
            if (!Answers.TryGetValue(uri.AbsolutePath, out var json))
                r = new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("""{"message":"Not Found"}""") };
            else
            {
                var etag = "W/\"" + Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(json)))[..16].ToLowerInvariant() + "\"";
                var sent = request.Headers.TryGetValues("If-None-Match", out var v) ? v.FirstOrDefault() : null;
                if (sent == etag) { NotModified++; r = new HttpResponseMessage(HttpStatusCode.NotModified); }
                else r = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
                r.Headers.ETag = EntityTagHeaderValue.Parse(etag);
            }
            r.Headers.Add("X-RateLimit-Remaining", "4321");
            r.Headers.Add("X-RateLimit-Limit", "5000");
            r.RequestMessage = request;
            return Task.FromResult(r);
        }
    }

    private static FakeGitHub153 _fake153 = new();
    private static readonly List<string> Links153 = [];
    private static readonly Dictionary<string, List<object>> Releases153 = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, List<object>> Commits153 = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, List<object>> Tags153 = new(StringComparer.OrdinalIgnoreCase);

    private static async Task V153TestAsync(MainWindow window, MainWindowViewModel vm, string dir)
    {
        _fails = 0;
        var log = new StringBuilder();
        Directory.CreateDirectory(dir);
        window.WindowState = WindowState.Normal;
        window.Width = 1900;
        window.Height = 1150;
        await Task.Delay(600);
        var settings = Svc<SettingsService>();
        settings.Current.OnlineFeatures = false;
        settings.Current.HiddenTabs = "";
        settings.Current.ConfirmDeletes = true;
        settings.Current.AutoLockMinutes = 0;
        settings.Current.LockOnSessionLock = false; // Windows locking itself mid-run must not lock the test's vault
        settings.Current.GitHubSection = "mine";
        await Task.Delay(300);
        UiCommands.LinkCatcher = url => Links153.Add(url);
        // 2.0.0's "Is it alive?" reads more of each project: its own tests count those (these count 1.5.3's)
        GitHubService.HealthReads = false;
        try
        {
            foreach (var (name, part) in new (string, Func<Task>)[]
                     {
                         ("Reading what you type, tags and notes", () => { Offline153(log); return Task.CompletedTask; }),
                         ("What counts as news", () => { Rules153(log); return Task.CompletedTask; }),
                         ("Following through a made-up GitHub", () => Follow153Async(vm, log)),
                         ("Checks: not modified, a new release, pre-releases, commits, tags", () => Checks153Async(vm, log)),
                         ("Gone, renamed, the limit, Undo, keys, privacy", () => More153Async(vm, log)),
                         ("The dashboard widget", () => Widget153Async(vm, log)),
                         ("Kept in the vault", () => Kept153Async(log)),
                         ("Screenshots", () => Shots153Async(window, vm, dir, log)),
                     })
            {
                if (Environment.GetCommandLineArgs().SkipWhile(a => a != "--debug-v153-only").Skip(1).FirstOrDefault() is { } only
                    && !only.Split(',').Any(o => name.Contains(o.Trim(), StringComparison.OrdinalIgnoreCase))) continue;
                log.AppendLine($"== {name} ==");
                try { await part(); }
                catch (Exception ex) { Check(log, false, $"{name} threw: {ex}"); }
                File.WriteAllText(Path.Combine(dir, "v153.txt"), log.ToString());
            }
        }
        finally
        {
            GitHubService.FakeApi = null;
            GitHubService.HealthReads = true;
            UiCommands.LinkCatcher = null;
            settings.Current.OnlineFeatures = false;
        }
        log.AppendLine(_fails == 0 ? "ALL PASSED" : $"{_fails} FAILED");
        File.WriteAllText(Path.Combine(dir, "v153.txt"), log.ToString());
    }

    // ===== made-up GitHub answers =====

    private static string Iso153(double daysAgo) => DateTime.UtcNow.AddDays(-daysAgo).ToString("yyyy-MM-ddTHH:mm:ssZ");

    private static string Repo153(string fullName, string description, int stars, string language = "C#", bool archived = false) => JsonSerializer.Serialize(new
    {
        id = Math.Abs(fullName.GetHashCode(StringComparison.Ordinal)), name = fullName.Split('/')[1], full_name = fullName,
        owner = new { login = fullName.Split('/')[0], avatar_url = "" }, description, html_url = "https://github.com/" + fullName, language,
        stargazers_count = stars, forks_count = stars / 10, open_issues_count = 3, archived, fork = false, default_branch = "main",
        pushed_at = Iso153(0.5), created_at = Iso153(900), license = new { spdx_id = "MIT" }
    });

    // Joined from parts: in a Release build this file is skipped, and a skipped line starting with # reads as a directive.
    private static readonly string Notes153 = string.Join("\n",
        "<!-- generated by a release tool -->",
        "## What's new",
        "- **Faster start**: the window opens in half the time",
        "- A new *Compact* layout ([docs](https://example.org/docs))",
        "  that wraps onto a second line",
        "![screenshot](https://example.org/shot.png)",
        "<details><summary>Fixes</summary>",
        "",
        "### Fixed",
        "* Crash when the folder is missing",
        "</details>");

    private static object Rel153(string fullName, string tag, double daysAgo, bool pre = false, string body = "", bool assets = true) => new
    {
        tag_name = tag, name = tag.TrimStart('v').Contains('-') ? "" : "Aurora " + tag.TrimStart('v'), draft = false, prerelease = pre, published_at = Iso153(daysAgo),
        created_at = Iso153(daysAgo), html_url = $"https://github.com/{fullName}/releases/tag/{tag}", body,
        assets = assets
            ? new object[]
            {
                new { name = $"app-{tag}-win-x64.zip", size = 12_400_000, download_count = 1234, browser_download_url = $"https://github.com/{fullName}/releases/download/{tag}/app-{tag}-win-x64.zip" },
                new { name = $"app-{tag}-win-x64.zip.sha256", size = 98, download_count = 56, browser_download_url = $"https://github.com/{fullName}/releases/download/{tag}/app-{tag}-win-x64.zip.sha256" }
            }
            : Array.Empty<object>()
    };

    private static object Commit153(string fullName, string sha, string message, string author, double daysAgo) => new
    {
        sha, html_url = $"https://github.com/{fullName}/commit/{sha}", author = new { login = author },
        commit = new { message, author = new { name = author, date = Iso153(daysAgo) } }
    };

    private static void Put153(string fullName)
    {
        if (Releases153.TryGetValue(fullName, out var rel)) _fake153.Answers[$"/repos/{fullName}/releases"] = JsonSerializer.Serialize(rel);
        if (Commits153.TryGetValue(fullName, out var com)) _fake153.Answers[$"/repos/{fullName}/commits"] = JsonSerializer.Serialize(com);
        if (Tags153.TryGetValue(fullName, out var tags)) _fake153.Answers[$"/repos/{fullName}/tags"] = JsonSerializer.Serialize(tags);
    }

    /// <summary>The made-up projects: one with releases (and a pre-release), one with only tags, one with commits, one renamed, search and profile answers.</summary>
    private static void SeedFake153()
    {
        _fake153 = new FakeGitHub153();
        Releases153.Clear();
        Commits153.Clear();
        Tags153.Clear();
        _fake153.Answers["/repos/lumen-labs/aurora"] = Repo153("lumen-labs/aurora", "A calm, fast desktop note app", 1234);
        Releases153["lumen-labs/aurora"] = [Rel153("lumen-labs/aurora", "v2.1.0", 3, body: Notes153), Rel153("lumen-labs/aurora", "v2.1.0-rc.1", 10, pre: true, body: "Release candidate"), Rel153("lumen-labs/aurora", "v2.0.0", 40, body: "First of the 2.x line")];
        _fake153.Answers["/repos/quietfox/tinykv"] = Repo153("quietfox/tinykv", "A tiny key-value store", 87, "Go");
        Releases153["quietfox/tinykv"] = [];
        Tags153["quietfox/tinykv"] = [new { name = "v0.3", commit = new { sha = "c3" } }, new { name = "v0.2", commit = new { sha = "c2" } }, new { name = "v0.1", commit = new { sha = "c1" } }];
        _fake153.Answers["/repos/north-wind/terminal-x"] = Repo153("north-wind/terminal-x", "A terminal that stays out of the way", 5321, "Rust");
        Releases153["north-wind/terminal-x"] = [Rel153("north-wind/terminal-x", "v1.0", 100)];
        Commits153["north-wind/terminal-x"] = Enumerable.Range(1, 5).Select(i => Commit153("north-wind/terminal-x", $"aaaa{i:000}0000000000", $"Change number {i}\n\nMore words", "river", 6 - i)).Reverse().ToList();
        // renamed: the old name answers with the new one
        _fake153.Answers["/repos/old-owner/old-name"] = Repo153("new-owner/renamed", "Moved here", 12, "Python");
        _fake153.Answers["/repos/new-owner/renamed"] = Repo153("new-owner/renamed", "Moved here", 12, "Python");
        Releases153["new-owner/renamed"] = [Rel153("new-owner/renamed", "v3.0", 20, assets: false)];
        // picking: a search, someone's projects
        _fake153.Answers["/search/repositories"] = "{\"total_count\":2,\"items\":[" + Repo153("lumen-labs/aurora", "A calm, fast desktop note app", 1234) + "," + Repo153("dawn-studio/aurora-ui", "Widgets in the Aurora style", 300, "TypeScript") + "]}";
        _fake153.Answers["/repos/dawn-studio/aurora-ui"] = Repo153("dawn-studio/aurora-ui", "Widgets in the Aurora style", 300, "TypeScript");
        Releases153["dawn-studio/aurora-ui"] = [Rel153("dawn-studio/aurora-ui", "v0.9.0", 6, assets: false)];
        _fake153.Answers["/users/quietfox/repos"] = "[" + Repo153("quietfox/tinykv", "A tiny key-value store", 87, "Go") + "," + Repo153("quietfox/dotfiles", "My settings", 2, "Shell") + "]";
        foreach (var name in Releases153.Keys.Concat(Commits153.Keys).Concat(Tags153.Keys).Distinct(StringComparer.OrdinalIgnoreCase)) Put153(name);
    }

    // ===== offline: reading =====

    private static void Offline153(StringBuilder log)
    {
        (string In, string Out)[] cases =
        [
            ("microsoft/terminal", "repo:microsoft/terminal"),
            ("https://github.com/lumen-labs/aurora/releases/tag/v2.0.0", "repo:lumen-labs/aurora"),
            ("github.com/lumen-labs/aurora.git", "repo:lumen-labs/aurora"),
            ("git@github.com:lumen-labs/aurora.git", "repo:lumen-labs/aurora"),
            ("https://api.github.com/repos/lumen-labs/aurora", "repo:lumen-labs/aurora"),
            ("https://www.github.com/lumen-labs/aurora/tree/main/src?tab=readme#top", "repo:lumen-labs/aurora"),
            ("  <https://github.com/lumen-labs/aurora>  ", "repo:lumen-labs/aurora"),
            ("https://github.com/quietfox", "profile:quietfox"),
            ("https://github.com/quietfox/", "profile:quietfox"),
            ("@quietfox", "profile:quietfox"),
            ("terminal emulator", "search:terminal emulator"),
            ("aurora", "search:aurora"),
            ("https://gitlab.com/a/b", ":"),
            ("https://github.com/settings/tokens", ":"),
            ("https://github.com/lumen-labs/..", ":"),
            ("", ":"),
        ];
        var wrong = cases.Select(c => (c.In, c.Out, Got: GitHubUpdates.ReadInput(c.In))).Where(c => $"{c.Got.Kind}:{c.Got.Value}" != c.Out).ToList();
        Check(log, wrong.Count == 0, $"what you type is read: a project from owner/name or any link inside it, a profile, words to search, other sites and GitHub's own pages turned down ({cases.Length} cases{(wrong.Count > 0 ? "; wrong: " + string.Join(" | ", wrong.Select(w => $"{w.In} → {w.Got.Kind}:{w.Got.Value}")) : "")})");

        var search = GitHubService.ReadRepos("""{"total_count":1,"items":[{"id":7,"name":"aurora","full_name":"lumen-labs/aurora","owner":{"login":"lumen-labs","avatar_url":"https://avatars.example/u/7?v=4"},"stargazers_count":5}]}""");
        Check(log, search.Count == 1 && search[0].FullName == "lumen-labs/aurora" && search[0].OwnerAvatarUrl.Length > 0, "a search's answer is read (its items), with the owner's picture");
        var tags = GitHubService.ReadTags("""[{"name":"v0.3","commit":{"sha":"abc"}},{"name":""},{"name":"v0.2","commit":{"sha":"def"}}]""");
        Check(log, tags.Count == 2 && tags[0].Name == "v0.3" && tags[0].Sha == "abc", "tags read (nameless ones skipped)");
        var releases = GitHubService.ReadReleases(JsonSerializer.Serialize(new[] { Rel153("lumen-labs/aurora", "v2.1.0", 3, body: Notes153) }), notes: true);
        Check(log, releases.Count == 1 && releases[0].Body.Contains("What's new", StringComparison.Ordinal) && releases[0].Assets[0].Url.EndsWith("win-x64.zip", StringComparison.Ordinal),
            "a release's notes and its files' download links are read");
        var own = GitHubService.ReadReleases(JsonSerializer.Serialize(new[] { Rel153("lumen-labs/aurora", "v2.1.0", 3, body: Notes153) }));
        Check(log, own[0].Body.Length == 0, "your own repositories' releases don't keep notes (the snapshot stays small)");
        var (lines, more) = GitHubUpdates.NoteLines(releases[0].Body, 40);
        Check(log, !more && lines.Count >= 4 && lines[0] is { Kind: ReleaseNotes.Kind.Heading, Text: "What's new" } && lines[1] is { Kind: ReleaseNotes.Kind.Bullet, Text: "Faster start: the window opens in half the time" }
                   && lines.Any(l => l.Text == "A new Compact layout (docs) that wraps onto a second line" || l.Text == "A new Compact layout docs that wraps onto a second line" || l.Text.StartsWith("A new Compact layout", StringComparison.Ordinal))
                   && lines.All(l => !l.Text.Contains('<') && !l.Text.Contains("screenshot", StringComparison.Ordinal) && !l.Text.Contains("generated", StringComparison.Ordinal))
                   && lines.Any(l => l is { Kind: ReleaseNotes.Kind.Heading, Text: "Fixed" }) && lines.Any(l => l is { Kind: ReleaseNotes.Kind.Heading, Text: "Fixes" })
                   && lines.All(l => !l.Text.EndsWith("Fixes", StringComparison.Ordinal) || l.Kind == ReleaseNotes.Kind.Heading),
            $"release notes become lines: headings and bullets, no HTML, comments or pictures ({string.Join(" | ", lines.Select(l => $"{l.Kind}:{l.Text}"))})");
        var (few, cut) = GitHubUpdates.NoteLines(releases[0].Body, 2);
        Check(log, few.Count == 2 && cut, "long notes are cut (the rest is a link away)");
    }

    // ===== offline: what counts =====

    private static GitHubRelease R153(string tag, double daysAgo, bool pre = false) => new() { Tag = tag, Name = tag, PublishedAt = DateTime.Now.AddDays(-daysAgo), Prerelease = pre, HtmlUrl = "https://github.com/a/b/releases/tag/" + tag };

    private static void Rules153(StringBuilder log)
    {
        var f = new GitHubFollow { FullName = "a/b", Releases = [R153("v2", 1), R153("v3-beta", 0.5, pre: true), R153("v1", 30)] };
        Check(log, string.Join(",", GitHubUpdates.Counted(f).Select(r => r.Tag)) == "v2,v1", "releases: the newest first, pre-releases left out");
        f.Watch = GitHubWatch.Prereleases;
        Check(log, string.Join(",", GitHubUpdates.Counted(f).Select(r => r.Tag)) == "v3-beta,v2,v1", "pre-releases too: they count");
        var onlyPre = new GitHubFollow { FullName = "a/c", Releases = [R153("v0.2-alpha", 2, pre: true)] };
        Check(log, GitHubUpdates.Latest(onlyPre)?.Title == "v0.2-alpha", "a project with only pre-releases: they count anyway");
        f.Watch = GitHubWatch.Releases;
        f.Primed = true;
        f.SeenKey = "v1";
        f.SeenAt = DateTime.Now.AddDays(-30);
        Check(log, GitHubUpdates.Unseen(f).Select(u => u.Key).SequenceEqual(["v2"]), "seen v1: v2 is new");
        f.SeenKey = "v0.9";
        f.SeenAt = DateTime.Now.AddDays(-2);
        Check(log, GitHubUpdates.Unseen(f).Select(u => u.Key).SequenceEqual(["v2"]), "the one seen isn't listed any more: what came out after it is new");
        f.SeenKey = "v2";
        Check(log, GitHubUpdates.Unseen(f).Count == 0, "seen the newest: nothing new");
        f.Primed = false;
        f.SeenKey = "v1";
        Check(log, GitHubUpdates.Unseen(f).Count == 0, "never read yet: nothing counts as new");
        f.Primed = true;
        f.SeenKey = "";
        f.SeenAt = DateTime.Now.AddDays(-5);
        Check(log, GitHubUpdates.Unseen(f).Select(u => u.Key).SequenceEqual(["v2"]), "followed when it had nothing: its first release is news");
        GitHubUpdates.MarkSeen(f);
        Check(log, f.SeenKey == "v2" && !GitHubUpdates.IsNew(f), "marked as seen");

        var updates = GitHubUpdates.Of(f);
        Check(log, GitHubUpdates.Describe(f, updates.Take(1).ToList(), updates.Count) == "b v2 is out" && GitHubUpdates.Describe(f, updates, updates.Count) == "b v2 is out (and 1 more)",
            $"the toast: \"{GitHubUpdates.Describe(f, updates.Take(1).ToList(), updates.Count)}\", \"{GitHubUpdates.Describe(f, updates, updates.Count)}\"");
        var c = new GitHubFollow
        {
            FullName = "a/term", Watch = GitHubWatch.Commits, Primed = true,
            Commits = Enumerable.Range(1, 10).Select(i => new GitHubCommit { Sha = "s" + i, Message = "Commit " + i, Author = "x", At = DateTime.Now.AddHours(-i) }).ToList()
        };
        var cu = GitHubUpdates.Of(c);
        Check(log, cu.Count == 10 && cu[0].Kind == "commit" && cu[0].Key == "s1"
                   && GitHubUpdates.Describe(c, cu.Take(3).ToList(), cu.Count) == "term: 3 new commits — Commit 1"
                   && GitHubUpdates.Describe(c, cu, cu.Count) == "term: 10+ new commits — Commit 1"
                   && GitHubUpdates.Describe(c, cu.Take(1).ToList(), cu.Count) == "term: a new commit — Commit 1",
            "every commit: commits are the news (\"3 new commits\", \"10+\" when all the latest ten are)");
        var t = new GitHubFollow { FullName = "a/kv", Primed = true, SeenKey = "tag:v0.3", Tags = [new GitHubTag { Name = "v0.3" }, new GitHubTag { Name = "v0.4", FoundAt = DateTime.Now }] };
        var tu = GitHubUpdates.Of(t);
        Check(log, tu[0].Title == "v0.4" && tu[0].Kind == "tag" && GitHubUpdates.Unseen(t).Count == 1 && GitHubUpdates.Describe(t, GitHubUpdates.Unseen(t), tu.Count) == "kv: new tag v0.4",
            "no releases: tags, the one seen first is the newest — \"kv: new tag v0.4\"");
        var pre = new GitHubFollow { FullName = "a/p", Watch = GitHubWatch.Prereleases, Releases = [R153("v5-rc.1", 0.2, pre: true)] };
        Check(log, GitHubUpdates.Describe(pre, GitHubUpdates.Of(pre), 1) == "p: pre-release v5-rc.1 is out", "a pre-release says so");
    }

    // ===== following =====

    private static async Task<(GitHubViewModel Page, GitHubFollowingSection Following)> Page153Async(MainWindowViewModel vm, object? parameter = null)
    {
        var page = await PageAsync<GitHubViewModel>(vm, "GitHub", parameter ?? "following", 900);
        // the first time the page opens it can take longer than the wait above
        if ((parameter ?? "following") is "following") await Until(() => vm.Shell!.GetPage<GitHubViewModel>("GitHub") is { IsFollowingView: true }, 50);
        page = vm.Shell!.GetPage<GitHubViewModel>("GitHub") ?? page;
        await Until(() => !Svc<GitHubService>().IsCheckingFollowing, 50);
        return (page, page.Following);
    }

    private static async Task Follow153Async(MainWindowViewModel vm, StringBuilder log)
    {
        SeedFake153();
        GitHubService.FakeApi = _fake153.Answer;
        Svc<SettingsService>().Current.OnlineFeatures = true;
        var github = Svc<GitHubService>();
        var toasts = Svc<ToastService>();
        var (page, fol) = await Page153Async(vm);
        Check(log, page.IsFollowingView && !page.ShowConnect && !page.ShowMine && fol.IsEmpty && !fol.HasRows && !github.Account.IsConnected,
            $"GitHub → Following opens without a connected profile, with the card that explains it (section {page.Section}, connect {page.ShowConnect}, mine {page.ShowMine}, empty {fol.IsEmpty}, rows {fol.HasRows}, connected {github.Account.IsConnected})");
        Check(log, Svc<SettingsService>().Current.GitHubSection == "following", $"the part shown is remembered ({Svc<SettingsService>().Current.GitHubSection})");

        fol.Input = "https://github.com/lumen-labs/aurora/releases/tag/v2.0.0";
        await fol.FollowCommand.ExecuteAsync(null);
        var aurora = github.FindFollowed("lumen-labs/aurora");
        Check(log, fol.Rows.Count == 1 && fol.Rows[0].FullName == "lumen-labs/aurora" && fol.Input.Length == 0 && fol.Selected?.FullName == "lumen-labs/aurora",
            $"a release's link follows its project, and opens it ({fol.InputError})");
        Check(log, aurora != null && aurora.Repo?.Stars == 1234 && aurora.Releases.Count == 3 && !GitHubUpdates.IsNew(aurora) && GitHubUpdates.Latest(aurora)?.Title == "v2.1.0" && _fake153.Requests == 2,
            $"read at once — the project and its releases (2 requests): nothing new yet, the latest is {GitHubUpdates.Latest(aurora!)?.Title}");
        Check(log, toasts.Toasts.Any(t => t.Message == "Following lumen-labs/aurora — latest release v2.1.0"), "a toast: Following lumen-labs/aurora — latest release v2.1.0");
        var detail = fol.Selected!;
        var top = detail.Releases.FirstOrDefault();
        Check(log, detail.Releases.Count == 3 && top != null && top.Tag == "v2.1.0" && top.Title == "Aurora 2.1.0" && top.Lines.Any(l => l.Kind == ReleaseNotes.Kind.Heading)
                   && top.Lines.All(l => !l.Text.Contains('<')) && top.Assets.Count == 2 && top.Assets[0].Label == "app-v2.1.0-win-x64.zip  ·  " + Format.Bytes(12_400_000) && top.Assets[0].Url.StartsWith("https://github.com/lumen-labs/aurora/releases/download/", StringComparison.Ordinal)
                   && top.Assets[0].SizeText.Length > 0 && detail.Releases[1].IsPrerelease && !top.IsNew,
            "its releases: notes as lines (no HTML or pictures), files with their sizes and download links, the pre-release marked");
        Check(log, detail.Tiles.Any(t => t.Label == "Latest release" && t.Value == "v2.1.0") && detail.WatchReleases && detail.Notify,
            "tiles: the latest release; what counts: releases; it tells you");
        // a file's link
        var file = top!.Assets[0];
        Links153.Clear();
        fol.OpenUrlCommand.Execute(file.Url);
        Check(log, Links153.SequenceEqual([file.Url]), "a file of the release opens its download link");

        // a project with only tags
        fol.Input = "quietfox/tinykv";
        await fol.FollowCommand.ExecuteAsync(null);
        var kv = github.FindFollowed("quietfox/tinykv");
        Check(log, kv != null && kv.Tags.Count == 3 && GitHubUpdates.Latest(kv)?.Kind == "tag" && fol.Selected?.HasTags == true && fol.Selected.WatchNote.Contains("tags", StringComparison.Ordinal),
            "a project without releases: its tags (and it says they count)");
        // not there
        fol.Input = "ghost-org/gone";
        await fol.FollowCommand.ExecuteAsync(null);
        Check(log, fol.InputError.Contains("doesn't have a project called", StringComparison.Ordinal) && github.Following.Items.Count == 2 && fol.Input == "ghost-org/gone",
            $"a project GitHub doesn't have: said in the box, nothing followed ({fol.InputError})");
        // renamed
        fol.Input = "old-owner/old-name";
        await fol.FollowCommand.ExecuteAsync(null);
        Check(log, github.FindFollowed("new-owner/renamed") != null && github.FindFollowed("old-owner/old-name") == null, "a project that moved: followed under its new name");
        // again
        int count = github.Following.Items.Count;
        fol.Input = "LUMEN-LABS/aurora";
        await fol.FollowCommand.ExecuteAsync(null);
        Check(log, github.Following.Items.Count == count && toasts.Toasts.Any(t => t.Message == "You follow lumen-labs/aurora already") && fol.Selected?.FullName == "lumen-labs/aurora",
            "following one again: \"You follow it already\" (and it's opened)");
        // not GitHub
        fol.Input = "https://gitlab.com/someone/thing";
        await fol.FollowCommand.ExecuteAsync(null);
        Check(log, fol.InputError == "That isn't a link to a project, an issue or a pull request on GitHub.", $"another site: {fol.InputError}");
        fol.Input = "";
        await fol.FollowCommand.ExecuteAsync(null);
        Check(log, fol.InputError.StartsWith("Paste a link to a project, an issue or a pull request", StringComparison.Ordinal), "nothing typed: what to type");

        // search, and following from it
        fol.Input = "aurora";
        await fol.FollowCommand.ExecuteAsync(null);
        Check(log, fol.Picks.Count == 2 && fol.Picks[0].IsFollowed && !fol.Picks[1].IsFollowed && fol.PicksTitle.Contains("aurora", StringComparison.Ordinal)
                   && _fake153.Paths.Any(p => p.StartsWith("/search/repositories?per_page=12&q=aurora", StringComparison.Ordinal)),
            "words search GitHub: the results, the ones you follow marked");
        await fol.PickCommand.ExecuteAsync(fol.Picks[1]);
        Check(log, github.FindFollowed("dawn-studio/aurora-ui") != null && fol.Picks.All(p => p.IsFollowed) && fol.HasPicks, "Follow on a result: followed, the list stays (marked)");
        await fol.PickCommand.ExecuteAsync(fol.Picks[0]);
        Check(log, fol.Selected?.FullName == "lumen-labs/aurora", "Following on one you follow opens it");
        // someone's projects
        fol.Input = "https://github.com/quietfox";
        await fol.FollowCommand.ExecuteAsync(null);
        Check(log, fol.Picks.Count == 2 && fol.PicksTitle == "quietfox's projects" && fol.Picks.Any(p => p.FullName == "quietfox/tinykv" && p.IsFollowed), "a profile's link lists their projects to pick from");
        Check(log, fol.OnEscape() && !fol.HasPicks, "Esc closes the list");
        Check(log, !fol.CanUseStars, "\"Pick from the projects you starred\" needs a connected profile (it's hidden)");
        Check(log, fol.Rows.Count == 4 && fol.CountText == "4 projects", $"four followed ({fol.CountText})");
    }

    // ===== checks =====

    private static async Task Checks153Async(MainWindowViewModel vm, StringBuilder log)
    {
        var github = Svc<GitHubService>();
        var toasts = Svc<ToastService>();
        var (page, fol) = await Page153Async(vm);
        var aurora = github.FindFollowed("lumen-labs/aurora")!;

        // nothing changed: "not modified"
        int n304 = _fake153.NotModified;
        var changes = await github.CheckFollowingAsync(quiet: true, force: true);
        Check(log, changes.Count == 0 && _fake153.NotModified - n304 >= 8 && aurora.Releases.Count == 3 && aurora.Releases[0].Body.Length > 0,
            $"nothing changed: GitHub answers \"not modified\" ({_fake153.NotModified - n304} times) and what was read stays");

        // a new release
        Releases153["lumen-labs/aurora"].Insert(0, Rel153("lumen-labs/aurora", "v2.2.0", 0.1, body: "## Highlights\n- Tabs can be pinned"));
        Put153("lumen-labs/aurora");
        changes = await github.CheckFollowingAsync(quiet: false, force: true);
        Check(log, changes.Count == 1 && changes[0].Text == "aurora v2.2.0 is out" && changes[0].Url.EndsWith("/releases/tag/v2.2.0", StringComparison.Ordinal),
            $"a new release is found: {string.Join(" | ", changes.Select(c => c.Text))}");
        var toast = toasts.Toasts.LastOrDefault(t => t.Title == "GitHub · following");
        Check(log, toast != null && toast.Message == "aurora v2.2.0 is out" && toast.ActionText == "Open", $"a toast says so, with Open ({toast?.Message})");
        await Until(() => fol.NewCount == 1, 30);
        Check(log, fol.Rows[0].FullName == "lumen-labs/aurora" && fol.Rows[0].IsNew && fol.Rows[0].NewText == "new" && fol.HasNew && fol.NewCount == 1,
            "it moves to the top marked New; the Following switch shows 1");
        Check(log, fol.Updates.FirstOrDefault() is { Title: "v2.2.0", IsNew: true, Project: "aurora" }, "Lately: v2.2.0 first, marked New");
        await Until(() => vm.Shell!.FindNav("GitHub")?.Badge == "1", 30);
        Check(log, vm.Shell!.FindNav("GitHub")?.Badge == "1", $"the sidebar's GitHub shows 1 ({vm.Shell!.FindNav("GitHub")?.Badge})");
        // the toast's Open
        page.SetSectionCommand.Execute("mine");
        fol.CloseCommand.Execute(null);
        toast?.ActCommand.Execute(null);
        await Until(() => page.IsFollowingView && fol.Selected?.FullName == "lumen-labs/aurora", 40);
        // marked seen a moment after it opens (on a busy machine more than 0.3 s): wait for it, then look (1.5.5)
        await Until(() => fol.NewCount == 0 && !GitHubUpdates.IsNew(aurora), 40);
        await Task.Delay(300);
        Check(log, page.IsFollowingView && fol.Selected?.FullName == "lumen-labs/aurora" && !GitHubUpdates.IsNew(aurora) && fol.NewCount == 0
                   && fol.Selected.Releases.FirstOrDefault() is { Tag: "v2.2.0", IsNew: true } && fol.Selected.Releases.Skip(1).All(r => !r.IsNew),
            $"Open: the project opens — seen now, and v2.2.0 stays marked New while it's open (following {page.IsFollowingView}, open {fol.Selected?.FullName}, new {GitHubUpdates.IsNew(aurora)}/{fol.NewCount}, releases {string.Join(" ", fol.Selected?.Releases.Select(r => r.Tag + (r.IsNew ? "*" : "")) ?? [])})");
        await Until(() => vm.Shell!.FindNav("GitHub")?.Badge == null, 30);
        Check(log, vm.Shell!.FindNav("GitHub")?.Badge == null, "seen: the sidebar's badge goes");

        // pre-releases
        Releases153["lumen-labs/aurora"].Insert(0, Rel153("lumen-labs/aurora", "v2.3.0-beta.1", 0.05, pre: true, body: "Try the new sync"));
        Put153("lumen-labs/aurora");
        changes = await github.CheckFollowingAsync(quiet: true, force: true);
        Check(log, changes.Count == 0 && GitHubUpdates.Latest(aurora)?.Title == "v2.2.0", "a pre-release when only releases count: not news");
        await fol.Selected!.SetWatchCommand.ExecuteAsync(GitHubWatch.Prereleases);
        Check(log, aurora.Watch == GitHubWatch.Prereleases && GitHubUpdates.Latest(aurora)?.Title == "v2.3.0-beta.1" && !GitHubUpdates.IsNew(aurora) && fol.Selected.WatchPrereleases,
            "Pre-releases too: the beta is the latest — and what's there counts as seen");
        Releases153["lumen-labs/aurora"].Insert(0, Rel153("lumen-labs/aurora", "v2.3.0-beta.2", 0.01, pre: true));
        Put153("lumen-labs/aurora");
        changes = await github.CheckFollowingAsync(quiet: true, force: true);
        Check(log, changes.Count == 1 && changes[0].Text == "aurora: pre-release v2.3.0-beta.2 is out", $"the next beta is news: {string.Join(" | ", changes.Select(c => c.Text))}");

        // every commit
        fol.Input = "north-wind/terminal-x";
        await fol.FollowCommand.ExecuteAsync(null);
        var term = github.FindFollowed("north-wind/terminal-x")!;
        Check(log, GitHubUpdates.Latest(term)?.Title == "v1.0" && term.Commits.Count == 0, "followed for its releases: its commits aren't read");
        await fol.Selected!.SetWatchCommand.ExecuteAsync(GitHubWatch.Commits);
        Check(log, term.Watch == GitHubWatch.Commits && term.Commits.Count == 5 && GitHubUpdates.Latest(term)?.Kind == "commit" && !GitHubUpdates.IsNew(term) && fol.Selected.HasCommits
                   && fol.Selected.Commits[0].Title == "Change number 5",
            "Every commit: its latest commits are read — none new yet");
        Commits153["north-wind/terminal-x"].InsertRange(0, [Commit153("north-wind/terminal-x", "bbbb0020000000000", "Make the cursor blink less", "river", 0.01), Commit153("north-wind/terminal-x", "bbbb0010000000000", "Tidy the colours", "river", 0.02)]);
        Put153("north-wind/terminal-x");
        changes = await github.CheckFollowingAsync(quiet: true, force: true);
        Check(log, changes.Count == 1 && changes[0].Text == "terminal-x: 2 new commits — Make the cursor blink less", $"two commits: {string.Join(" | ", changes.Select(c => c.Text))}");
        await Until(() => fol.Rows.Any(r => r.FullName == "north-wind/terminal-x" && r.IsNew), 30);
        var termRow = fol.Rows.First(r => r.FullName == "north-wind/terminal-x");
        Check(log, termRow.NewText == "2 new commits" && termRow.LatestIsCommit, $"the row: {termRow.NewText}");

        // tags
        Tags153["quietfox/tinykv"].Insert(0, new { name = "v0.4", commit = new { sha = "c4" } });
        Put153("quietfox/tinykv");
        changes = await github.CheckFollowingAsync(quiet: true, force: true);
        var kv = github.FindFollowed("quietfox/tinykv")!;
        Check(log, changes.Any(c => c.Text == "tinykv: new tag v0.4") && kv.Tags.First(t => t.Name == "v0.4").FoundAt != null && kv.Tags.First(t => t.Name == "v0.3").FoundAt == null,
            "a new tag: news (dated when it was first seen)");

        // a project set not to tell
        await fol.OpenAsync("lumen-labs/aurora");
        fol.Selected!.Notify = false;
        await Task.Delay(200);
        Releases153["lumen-labs/aurora"].Insert(0, Rel153("lumen-labs/aurora", "v2.3.0", 0.005, body: "Sync is here"));
        Put153("lumen-labs/aurora");
        fol.CloseCommand.Execute(null);
        changes = await github.CheckFollowingAsync(quiet: false, force: true);
        Check(log, !aurora.Notify && changes.All(c => c.Repo != "lumen-labs/aurora") && GitHubUpdates.IsNew(aurora),
            "one set not to tell: no toast, but it's still marked New");
        await Until(() => fol.Rows.Any(r => r.FullName == "lumen-labs/aurora" && r.IsQuiet), 20);
        Check(log, fol.Rows.First(r => r.FullName == "lumen-labs/aurora").IsQuiet, "its row shows it's quiet");
        aurora.Notify = true;

        // a check costs: without a token each one at most every two hours
        int before = _fake153.Requests;
        await github.CheckFollowingAsync(quiet: true);
        Check(log, _fake153.Requests == before, "a timed check right after one: nothing is read again yet (60 requests an hour without a token)");
    }

    // ===== more =====

    private static async Task More153Async(MainWindowViewModel vm, StringBuilder log)
    {
        var github = Svc<GitHubService>();
        var toasts = Svc<ToastService>();
        var (page, fol) = await Page153Async(vm);

        // GitHub's hourly limit
        _fake153.Limited = true;
        var changes = await github.CheckFollowingAsync(quiet: true, force: true);
        await Until(() => fol.StatusText.Contains("limit", StringComparison.Ordinal), 20);
        Check(log, changes.Count == 0 && github.Following.LastError.Contains("60 an hour", StringComparison.Ordinal) && fol.StatusText.Contains("limit", StringComparison.Ordinal)
                   && github.FindFollowed("lumen-labs/aurora")!.Releases.Count >= 5,
            $"GitHub's limit: said in the status line, nothing lost ({fol.StatusText})");
        _fake153.Limited = false;
        await github.CheckFollowingAsync(quiet: true, force: true);
        Check(log, github.Following.LastError.Length == 0, "the next check clears it");

        // a project that's gone since
        var moved = _fake153.Answers["/repos/new-owner/renamed"];
        _fake153.Answers.Remove("/repos/new-owner/renamed");
        await github.CheckFollowingAsync(quiet: true, force: true);
        await Until(() => fol.Rows.Any(r => r.FullName == "new-owner/renamed" && r.HasError), 20);
        var gone = fol.Rows.First(r => r.FullName == "new-owner/renamed");
        Check(log, gone.HasError && gone.Error.Contains("can't find it", StringComparison.Ordinal) && gone.HasLatest, $"a project gone from GitHub: its row says so, what was read stays ({gone.Error})");
        _fake153.Answers["/repos/new-owner/renamed"] = moved;
        await github.CheckFollowingAsync(quiet: true, force: true);
        Check(log, github.FindFollowed("new-owner/renamed")!.Error.Length == 0, "back: the warning goes");

        // letting go, and Undo
        var row = fol.Rows.First(r => r.FullName == "quietfox/tinykv");
        int index = github.Following.Items.IndexOf(row.Follow);
        await fol.UnfollowCommand.ExecuteAsync(row);
        Check(log, github.FindFollowed("quietfox/tinykv") == null && fol.Rows.All(r => r.FullName != "quietfox/tinykv"), "× on a row: not followed any more");
        var undo = toasts.Toasts.LastOrDefault(t => t.ActionText == "Undo" && t.Message == "Stopped following quietfox/tinykv");
        Check(log, undo != null, "a toast with Undo");
        undo?.ActCommand.Execute(null);
        await Until(() => github.FindFollowed("quietfox/tinykv") != null, 30);
        var back = github.FindFollowed("quietfox/tinykv");
        Check(log, back != null && github.Following.Items.IndexOf(back) == index && back.Tags.Count == 4 && back.Primed, "Undo: followed again where it was, with everything read of it");

        // mark everything as seen
        Check(log, fol.NewCount > 0, $"some have news ({fol.NewCount})");
        await fol.MarkAllSeenCommand.ExecuteAsync(null);
        await Until(() => fol.NewCount == 0, 20);
        Check(log, fol.NewCount == 0 && github.Following.Items.All(f => !GitHubUpdates.IsNew(f)) && !page.Following.HasNew, "Mark everything as seen: no New marks left");

        // filter, Ctrl+N, Esc
        fol.Filter = "tiny";
        Check(log, fol.Rows.Count == 1 && fol.CountText == "1 of 5", $"the filter ({fol.CountText})");
        Check(log, fol.OnEscape() && fol.Filter.Length == 0 && fol.Rows.Count == 5, "Esc clears it");
        int tick = fol.FocusTick;
        page.OnNewShortcut();
        Check(log, fol.FocusTick == tick + 1, "Ctrl+N on Following: the cursor goes to the box");

        // getting there by name, and the part remembered
        var shell = vm.Shell!;
        page.SetSectionCommand.Execute("mine");
        Check(log, page.ShowConnect && Svc<SettingsService>().Current.GitHubSection == "mine", "Yours without a profile: the connect card");
        shell.NavigateTo("GitHub", "north-wind/terminal-x");
        await Until(() => page.IsFollowingView && fol.Selected?.FullName == "north-wind/terminal-x", 30);
        Check(log, page.IsFollowingView && fol.Selected?.FullName == "north-wind/terminal-x", "a followed project's name opens it under Following");
        shell.NavigateTo("GitHub", "connect");
        await Until(() => page.ShowConnect, 30);
        Check(log, page.ShowConnect, "Connect GitHub (the palette) goes to Yours");
        shell.NavigateTo("GitHub", "following");
        await Until(() => page.IsFollowingView, 30);
        Check(log, page.IsFollowingView, "\"following\" opens Following");

        // privacy: GitHub private and hidden
        var privacy = Svc<PrivacyService>();
        privacy.SetTabPrivate("GitHub", true, quiet: true);
        await Task.Delay(1500);
        Releases153["lumen-labs/aurora"].Insert(0, Rel153("lumen-labs/aurora", "v2.4.0", 0.001));
        Put153("lumen-labs/aurora");
        int shown = toasts.Toasts.Count(t => t.Title == "GitHub · following");
        changes = await github.CheckFollowingAsync(quiet: false, force: true);
        Check(log, changes.Count == 1 && toasts.Toasts.Count(t => t.Title == "GitHub · following") == shown, "GitHub private and hidden: the release is found, but no toast shows it");
        privacy.SetTabPrivate("GitHub", false, quiet: true);
        await Task.Delay(1500);
    }

    // ===== the dashboard =====

    private static async Task Widget153Async(MainWindowViewModel vm, StringBuilder log)
    {
        var github = Svc<GitHubService>();
        var dash = await Dash151Async(vm);
        Check(log, dash.HiddenWidgets.Any(w => w.Key == "ghfollow") && dash.Widgets.All(w => w.Key != "ghfollow"), "Following on GitHub waits in Add widgets (not on by itself)");
        dash.ShowWidgetCommand.Execute(dash.HiddenWidgets.First(w => w.Key == "ghfollow"));
        await dash.RefreshAsync();
        await Task.Delay(600);
        var w = dash.Widgets.OfType<GitHubFollowingWidget>().FirstOrDefault();
        Check(log, w is { IsEmpty: false } && w.Items.Count == 5 && w.Caption.StartsWith("5 projects", StringComparison.Ordinal) && w.Items[0].FullName == "lumen-labs/aurora" && w.Items[0].IsNew,
            $"on the dashboard: five projects, the one with news first ({w?.Caption}; {string.Join(", ", w?.Items.Select(i => $"{i.Name} {i.LatestText}") ?? [])})");
        Check(log, w!.Items[0].LatestText == "v2.4.0" && w.Items[0].Detail.StartsWith("release · ", StringComparison.Ordinal) && w.Caption.Contains("1 with news", StringComparison.Ordinal),
            $"its newest release and when: {w.Items[0].LatestText} · {w.Items[0].Detail}");
        // the newest release on GitHub (it counts as seen)
        Links153.Clear();
        await w.OpenOnGitHubCommand.ExecuteAsync(w.Items[0]);
        await Until(() => !w.Items[0].IsNew || w.Items[0].FullName != "lumen-labs/aurora", 30);
        Check(log, Links153.SequenceEqual(["https://github.com/lumen-labs/aurora/releases/tag/v2.4.0"]) && !GitHubUpdates.IsNew(github.FindFollowed("lumen-labs/aurora")!),
            $"↗ opens the release on GitHub, and it counts as seen ({string.Join(", ", Links153)})");
        // a new one found while it's on the dashboard
        Releases153["dawn-studio/aurora-ui"].Insert(0, Rel153("dawn-studio/aurora-ui", "v1.0.0", 0.001, assets: false));
        Put153("dawn-studio/aurora-ui");
        await github.CheckFollowingAsync(quiet: true, force: true);
        await Until(() => w.Items.FirstOrDefault()?.FullName == "dawn-studio/aurora-ui", 40);
        Check(log, w.Items.FirstOrDefault() is { FullName: "dawn-studio/aurora-ui", IsNew: true, LatestText: "v1.0.0" }, "a check finds news: the widget shows it at the top by itself");
        // its name opens it in the GitHub tab
        w.OpenCommand.Execute(w.Items[0]);
        var shell = vm.Shell!;
        await Until(() => shell.GetPage<GitHubViewModel>("GitHub") is { IsFollowingView: true } p && p.Following.Selected?.FullName == "dawn-studio/aurora-ui", 40);
        Check(log, shell.GetPage<GitHubViewModel>("GitHub")?.Following.Selected?.FullName == "dawn-studio/aurora-ui", "its name opens it in GitHub → Following");
        // private GitHub: the widget steps aside
        var privacy = Svc<PrivacyService>();
        shell.NavigateTo("Dashboard");
        await Task.Delay(800);
        privacy.SetTabPrivate("GitHub", true, quiet: true);
        await Task.Delay(2000);
        dash = await Dash151Async(vm);
        Check(log, dash.Widgets.All(x => x.Key != "ghfollow") && dash.HiddenWidgets.All(x => x.Key != "ghfollow"), "GitHub private and hidden: the widget steps aside");
        privacy.SetTabPrivate("GitHub", false, quiet: true);
        await Task.Delay(2000);
        dash = await Dash151Async(vm);
        Check(log, dash.Widgets.OfType<GitHubFollowingWidget>().FirstOrDefault() is { IsEmpty: false }, "not private any more: back");
    }

    // ===== kept =====

    private static async Task Kept153Async(StringBuilder log)
    {
        var github = Svc<GitHubService>();
        var json = await Svc<DataStore>().GetSecureAsync("github.following");
        var kept = json == null ? null : JsonSerializer.Deserialize<GitHubFollowing>(json);
        Check(log, kept != null && kept.Items.Count == github.Following.Items.Count && kept.Items.Any(f => f.FullName == "north-wind/terminal-x" && f.Watch == GitHubWatch.Commits)
                   && kept.Items.Any(f => f.FullName == "lumen-labs/aurora" && f.Watch == GitHubWatch.Prereleases && f.Etags.ContainsKey("releases") && f.SeenKey == "v2.4.0"),
            $"kept in the vault (encrypted): {kept?.Items.Count} projects, what counts for each, what you've seen, GitHub's ETags");
        var size = Encoding.UTF8.GetByteCount(json ?? "");
        Check(log, size < 200_000 && kept!.Items.SelectMany(f => f.Releases).Count(r => r.Body.Length > 0) <= kept.Items.Count * 5, $"small: {size / 1024.0:0.#} KB (notes for the newest five releases of each)");
        // disconnecting your profile keeps them
        await github.DisconnectAsync();
        Check(log, github.Following.Items.Count == kept!.Items.Count, "Disconnect (your profile) keeps the projects you follow");
    }

    // ===== screenshots =====

    private static byte[] Avatar153(Color a, Color b) => Png151(96, 96, a, b);

    private static async Task Shots153Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var github = Svc<GitHubService>();
        // pictures for the made-up owners (nothing is downloaded in tests)
        var colours = new (Color, Color)[] { (Colors.SteelBlue, Colors.Teal), (Colors.DarkOrange, Colors.Goldenrod), (Colors.SeaGreen, Colors.OliveDrab), (Colors.Crimson, Colors.Coral), (Colors.SlateGray, Colors.CadetBlue) };
        int i = 0;
        foreach (var f in github.Following.Items.Where(f => f.Owner != "quietfox")) { var (a, b) = colours[i++ % colours.Length]; f.Avatar = Avatar153(a, b); }
        // news to show
        Releases153["lumen-labs/aurora"].Insert(0, Rel153("lumen-labs/aurora", "v2.5.0", 0.0005, body: Notes153));
        Put153("lumen-labs/aurora");
        await github.CheckFollowingAsync(quiet: true, force: true);
        var (page, fol) = await Page153Async(vm);
        fol.CloseCommand.Execute(null);
        await Task.Delay(700);
        Capture(window, Path.Combine(dir, "following.png"));
        await fol.OpenAsync("lumen-labs/aurora");
        await Task.Delay(700);
        Capture(window, Path.Combine(dir, "following-open.png"));
        fol.Input = "aurora";
        await fol.FollowCommand.ExecuteAsync(null);
        await Task.Delay(500);
        Capture(window, Path.Combine(dir, "following-search.png"));
        fol.ClosePicksCommand.Execute(null);
        fol.Input = "";
        await fol.OpenAsync("north-wind/terminal-x");
        await Task.Delay(500);
        Capture(window, Path.Combine(dir, "following-commits.png"));
        window.Width = 980;
        await Task.Delay(900);
        Capture(window, Path.Combine(dir, "following-narrow.png"));
        window.Width = 1900;
        page.SetSectionCommand.Execute("mine");
        await Task.Delay(600);
        Capture(window, Path.Combine(dir, "github-yours-connect.png"));
        page.SetSectionCommand.Execute("following");
        // the dashboard
        var dash = await Dash151Async(vm);
        foreach (var w in dash.Widgets.Where(w => w.Key is not ("ghfollow" or "github")).ToList()) dash.HideWidgetCommand.Execute(w);
        if (dash.HiddenWidgets.FirstOrDefault(w => w.Key == "ghfollow") is { } hidden) dash.ShowWidgetCommand.Execute(hidden);
        await dash.RefreshAsync();
        await Task.Delay(1000);
        Capture(window, Path.Combine(dir, "following-widget.png"));
        dash.ResetLayoutCommand.Execute(null);
        await Task.Delay(300);
        Check(log, dash.HiddenWidgets.Any(w => w.Key == "ghfollow"), "Reset layout: the widget goes back to Add widgets");
        // nothing followed: the empty card and the widget's invitation
        foreach (var f in github.Following.Items.ToList()) await github.UnfollowAsync(f);
        (page, fol) = await Page153Async(vm);
        await Task.Delay(600);
        Check(log, fol.IsEmpty && !fol.HasRows, "none left: the card that explains it");
        Capture(window, Path.Combine(dir, "following-empty.png"));
    }

    // ===== online: real public projects (read-only, no token) =====

    private static async Task V153OnlineAsync(MainWindow window, MainWindowViewModel vm, string dir)
    {
        _fails = 0;
        var log = new StringBuilder();
        Directory.CreateDirectory(dir);
        var settings = Svc<SettingsService>();
        settings.Current.OnlineFeatures = true;
        settings.Current.LockOnSessionLock = false;
        UiCommands.LinkCatcher = _ => { };
        var github = Svc<GitHubService>();
        try
        {
            foreach (var name in new[] { "microsoft/terminal", "BurntSushi/ripgrep" })
            {
                var (item, problem) = await github.FollowAsync(name);
                var latest = item == null ? null : GitHubUpdates.Latest(item);
                Check(log, item != null && latest != null && item.Releases.Count > 0 && item.Repo?.Stars > 1000,
                    $"{name}: followed — latest {latest?.Kind} {latest?.Title} ({latest?.At:d MMM yyyy}), {item?.Releases.Count} releases, {item?.Repo?.Stars:#,0} stars, notes {item?.Releases.FirstOrDefault()?.Body.Length} chars, {item?.Releases.FirstOrDefault()?.Assets.Count} files, avatar {item?.Avatar?.Length} bytes ({problem})");
            }
            var (linux, lp) = await github.FollowAsync("https://github.com/torvalds/linux");
            Check(log, linux != null && linux.Releases.Count == 0 && linux.Tags.Count > 0 && GitHubUpdates.Latest(linux)?.Kind == "tag",
                $"torvalds/linux (no releases): its tags — {string.Join(", ", linux?.Tags.Take(3).Select(t => t.Name) ?? [])} ({lp})");
            int before = github.Snapshot.RateRemaining;
            var changes = await github.CheckFollowingAsync(quiet: true, force: true);
            Check(log, changes.Count == 0 && github.Following.LastError.Length == 0, $"checked again at once: nothing new ({github.Snapshot.RateRemaining} of {github.Snapshot.RateLimit} left, was {before})");
            var (found, fp) = await github.FindProjectsAsync("search", "ripgrep");
            Check(log, found.Count > 0 && found.Any(r => r.FullName.Equals("BurntSushi/ripgrep", StringComparison.OrdinalIgnoreCase)), $"a search finds ripgrep ({found.Count}; {fp})");
            var (theirs, tp) = await github.FindProjectsAsync("profile", "BurntSushi");
            Check(log, theirs.Count > 5, $"someone's projects: {theirs.Count} ({tp})");
            foreach (var f in github.Following.Items.ToList()) await github.UnfollowAsync(f);
        }
        catch (Exception ex) { Check(log, false, "online threw: " + ex); }
        finally { UiCommands.LinkCatcher = null; }
        log.AppendLine($"   requests left this hour: {github.Snapshot.RateRemaining}");
        log.AppendLine(_fails == 0 ? "ALL PASSED" : $"{_fails} FAILED");
        File.WriteAllText(Path.Combine(dir, "v153-online.txt"), log.ToString());
    }
}
#endif
