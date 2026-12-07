#if DEBUG
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Windows.Controls;
using Satchel.Services;
using Satchel.ViewModels;
using Satchel.ViewModels.Dialogs;
using Satchel.Views.Pages;

namespace Satchel;

/// <summary>
/// 2.0.0 checks for "Follow many at once" (<c>--debug-v200-only Many</c>): links read from pasted text (each once; people, GitHub's
/// own pages, other sites and words left out), a list's address (an awesome list, a README, a Markdown file), a list's projects
/// (what it says of each, the heading it's under, tables, HTML, code left out). Through a made-up GitHub, without a token: pasted
/// links listed and followed at once — read as far as the hour allows, the rest at the next check (first), one GitHub doesn't have
/// not followed; an awesome list's projects, found in, followed (more than 20 asks first), the list itself; a long list; a Markdown
/// file; a README naming none; one link among words. The look, light and dark.
/// </summary>
internal static partial class DebugAutomation
{
    private const string Winch200 = "harbor-tools/winch";
    private const string Capstan200 = "harbor-tools/capstan";
    private const string Brine200 = "salt-press/brine";
    private const string Tether200 = "kite-works/tether";
    private const string Pickle200 = "salt-press/pickle";
    private const string Ghost200 = "ghost-ship/nothing";
    private const string Sailing200 = "deck-hands/awesome-sailing";
    private const string Rowing200 = "deck-hands/awesome-rowing";
    private const string Bollard200 = "harbor-tools/bollard";
    private const string Cleat200 = "harbor-tools/cleat";

    private static readonly string PastedLinks200 = string.Join("\n",
        "Tools I want:",
        "https://github.com/harbor-tools/winch",
        "- harbor-tools/capstan",
        "https://github.com/salt-press/brine/releases",
        "* kite-works/tether.",
        "https://github.com/harbor-tools/winch/issues/7#issuecomment-1",
        "git@github.com:salt-press/pickle.git",
        "https://github.com/ghost-ship/nothing",
        "https://github.com/deckhand",
        "https://github.com/harbor-tools/winch");

    /// <summary>An awesome list: 28 projects under four headings — and what isn't one (people, issues, itself, code, a second mention).</summary>
    private static string SailingReadme200 => string.Join("\n", new[]
    {
        "# Awesome Sailing [![Awesome](https://awesome.re/badge.svg)](https://awesome.re)",
        "",
        "> Tools for people who sail. Made by [@deckhand](https://github.com/deckhand).",
        "",
        "## Contents",
        "",
        "- [Knots](#knots)",
        "- [Navigation](#navigation)",
        "",
        "## Knots",
        "",
        "- [Winch](https://github.com/harbor-tools/winch) - Hauls anchors without the backache.",
        "* [capstan](https://github.com/harbor-tools/capstan): Turns by hand, **turns by steam**.",
        "- [Brine](https://github.com/salt-press/brine) — Salt water, measured. [![stars](https://img.shields.io/github/stars/salt-press/brine)](https://github.com/salt-press/brine/stargazers)",
        "",
        "<h2>Navigation</h2>",
        "",
        "<a href=\"https://github.com/chart-room/astrolabe\">Astrolabe</a> – Finds your place by the stars.",
        "- [Pickle](https://pickle.example.com) - Jars for the galley. ([source](https://github.com/salt-press/pickle))",
        "- [Lantern](https://github.com/lamp-works/lantern)",
        "- [Winch again](https://github.com/harbor-tools/winch) - Listed twice.",
        "- Ask for a tool: https://github.com/deck-hands/awesome-sailing/issues/new",
        "- A bug: https://github.com/salt-press/brine/issues/12",
        "",
        "| Project | What it does | Licence |",
        "|---|---|---|",
        "| [tether](https://github.com/kite-works/tether) | Keeps kites close | MIT |",
        "",
        "```",
        "git clone https://github.com/hidden/in-code",
        "```",
        "",
        "## Boats",
        ""
    }.Concat(Enumerable.Range(1, 20).Select(i => $"- [hull-{i:00}](https://github.com/boat-yard/hull-{i:00}) - Boat number {i}.")).Concat(new[]
    {
        "",
        "## [Related lists](#related)",
        "",
        "- [awesome-rowing](https://github.com/oar-club/awesome-rowing) - Rowing, mostly.",
        "",
        "## Contributing",
        "",
        "Read the [contribution guidelines](https://github.com/deck-hands/awesome-sailing/blob/main/contributing.md) first."
    }));

    private static readonly string[] SailingKeys200 = new[] { Winch200, Capstan200, Brine200, "chart-room/astrolabe", Pickle200, "lamp-works/lantern", Tether200 }
        .Concat(Enumerable.Range(1, 20).Select(i => $"boat-yard/hull-{i:00}")).Append("oar-club/awesome-rowing").ToArray();

    /// <summary>A project the made-up GitHub has: itself and one release.</summary>
    private static void ManyProject200(string full, int stars = 40)
    {
        IssueAnswer200("/repos/" + full, J200(Repo200(full, "Go", stars, 10)));
        IssueAnswer200($"/repos/{full}/releases", J200(new[] { Release200(full, "v1.0", 30, 5) }));
    }

    private static void ManySeed200()
    {
        foreach (var full in SailingKeys200.Append(Bollard200).Append(Cleat200)) ManyProject200(full);
        IssueAnswer200("/repos/harbor-tools/winch/issues/7", Issue200(Winch200, 7, "Winch slips in the rain", "deckhand", 0, Base200.AddDays(-2)));
        IssueGone200("/repos/" + Ghost200);
        IssueAnswer200($"/repos/{Sailing200}", J200(Repo200(Sailing200, "", 900, 1)));
        IssueAnswer200($"/repos/{Sailing200}/releases", "[]");
        IssueAnswer200($"/repos/{Sailing200}/tags", "[]");
        IssueAnswer200($"/repos/{Sailing200}/readme", SailingReadme200);
        IssueAnswer200($"/repos/{Rowing200}/readme", "## Oars\n" + string.Join("\n", Enumerable.Range(1, 1100).Select(i => $"- [oar-{i:0000}](https://github.com/oar-club/oar-{i:0000}) - Oar {i}.")));
        IssueAnswer200($"/repos/{Brine200}/contents/docs/TOOLS.md", "# Tools\n\n- [Winch](https://github.com/harbor-tools/winch) - Hauls.\n- [hemp](https://github.com/rope-walk/hemp) - Rope.\n");
        IssueGone200($"/repos/{Brine200}/contents/docs/NOPE.md");
        IssueAnswer200($"/repos/{Bollard200}/readme", "# Bollard\n\nTie up here. See [the docs](docs/README.md).\n");
        IssueAnswer200($"/repos/{Cleat200}/contents/NOTES.md", "# Notes\n\nNothing here yet.\n");
    }

    /// <summary>Without a token (60 requests an hour): the accounts' tokens put aside — given back by what's returned.</summary>
    private static Action ManyNoToken200(GitHubService github)
    {
        var kept = github.Accounts.Select(a => (Account: a, a.Token)).ToList();
        foreach (var (a, _) in kept) a.Token = "";
        return () => { foreach (var (a, t) in kept) a.Token = t; };
    }

    /// <summary>What's left of the hour without a token, as GitHub would say it.</summary>
    private static void ManyLeft200(GitHubService github, int left)
    {
        _fake200.SetLeft("", left);
        typeof(GitHubService).GetMethod("NoteRate", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(github, ["", 60, left, (DateTime?)DateTime.Now.AddMinutes(40)]);
    }

    /// <summary>Online, the made-up GitHub's projects, nothing followed; GitHub → Following open, no list showing.</summary>
    private static async Task<(GitHubService GitHub, GitHubFollowingSection Fol)> ManySetup200Async(MainWindowViewModel vm)
    {
        Svc<SettingsService>().Current.OnlineFeatures = true;
        var github = Svc<GitHubService>();
        await github.LoadAsync();
        await Until(() => !github.IsCheckingFollowing, 50);
        ManySeed200();
        SetFollowing1519(new GitHubFollowing { Notify = true, EveryMinutes = 0, Items = [] });
        github.ApplyFollowTimer();
        await github.SaveFollowingAsync();
        var (_, fol) = await Page153Async(vm);
        fol.ClosePicksCommand.Execute(null);
        fol.Selected = null;
        fol.Filter = "";
        fol.Input = "";
        fol.InputError = "";
        fol.Fill();
        return (github, fol);
    }

    private static string Asked200(int mark) => string.Join(", ", _fake200.Since(mark).Select(a => a.Path));

    // ===== offline: reading what's pasted and what a list names =====

    private static Task ManyRead200(StringBuilder log)
    {
        // pasted links
        var many = GitHubUpdates.ReadMany(PastedLinks200);
        Check(log, many.SequenceEqual([Winch200, Capstan200, Brine200, Tether200, Winch200 + "#7", Pickle200, Ghost200]),
            $"pasted lines: links (a release's, an issue's comment, the clone address), a list's “- owner/name” — each once, not a person ({string.Join(", ", many)})");
        var prose = GitHubUpdates.ReadMany("See [Winch](https://github.com/harbor-tools/winch) and <https://github.com/salt-press/brine>, or https://github.com/kite-works/tether.");
        Check(log, prose.SequenceEqual([Winch200, Brine200, Tether200]), $"links inside Markdown, <…> and a sentence ({string.Join(", ", prose)})");
        Check(log, GitHubUpdates.ReadMany("https://gist.github.com/someone/abc123 and mygithub.com/a/b").Count == 0 && GitHubUpdates.ReadMany("I/O library").Count == 0
                   && GitHubUpdates.ReadMany("https://github.com/about https://github.com/deckhand https://example.com/a/b").Count == 0
                   && GitHubUpdates.ReadMany("rust-lang/rust").SequenceEqual(["rust-lang/rust"])
                   && GitHubUpdates.ReadMany("https://api.github.com/repos/harbor-tools/winch").SequenceEqual([Winch200]) && GitHubUpdates.ReadMany("").Count == 0,
            "not gists, other sites, GitHub's own pages, people or words (“I/O library”); owner/name alone, api.github.com");

        // a list's address
        GitHubListAddress? A(string s) => GitHubUpdates.ReadListAddress(s);
        Check(log, A("https://github.com/deck-hands/awesome-sailing") == new GitHubListAddress(Sailing200, "", "") && A(Sailing200)?.Name == "awesome-sailing"
                   && A("https://github.com/salt-press/brine#readme") == new GitHubListAddress(Brine200, "", "") && A("https://github.com/salt-press/brine") == null
                   && A("https://github.com/salt-press/brine/blob/main/docs/TOOLS.md") is { FullName: Brine200, Path: "docs/TOOLS.md", Ref: "main", Name: "TOOLS.md", IsReadme: false }
                   && A("https://raw.githubusercontent.com/salt-press/brine/main/LIST.md") is { Path: "LIST.md", Ref: "main" }
                   && A("https://github.com/salt-press/brine/blob/main/src/app.cs") == null && A("https://github.com/deck-hands/awesome-sailing/issues/3") == null
                   && A("https://github.com/salt-press/brine/blob/main/../x.md") == null && A("two words") == null,
            "a list's address: a project called awesome-…, a README (“#readme”), a Markdown file (GitHub's page or raw) — not a project, an issue or code");

        // what a list names
        var listed = GitHubUpdates.ReadListProjects(SailingReadme200, Sailing200);
        Check(log, listed.Select(p => p.Key).SequenceEqual(SailingKeys200),
            $"a list's projects, in order, each once — not itself, people, issues or code ({listed.Count}: {string.Join(", ", listed.Take(8).Select(p => p.Key))} …)");
        var by = listed.ToDictionary(p => p.Key);
        Check(log, by[Winch200] is { Description: "Hauls anchors without the backache.", Section: "Knots" } && by[Capstan200].Description == "Turns by hand, turns by steam."
                   && by[Brine200].Description == "Salt water, measured." && by["chart-room/astrolabe"] is { Description: "Finds your place by the stars.", Section: "Navigation" }
                   && by[Pickle200].Description == "Jars for the galley." && by["lamp-works/lantern"].Description == "" && by[Tether200] is { Description: "Keeps kites close · MIT", Section: "Navigation" }
                   && by["boat-yard/hull-07"] is { Description: "Boat number 7.", Section: "Boats" } && by["oar-club/awesome-rowing"] is { Description: "Rowing, mostly.", Section: "Related lists" },
            $"what it says of each (“-”, “:”, “—”, “–”, a table, HTML; no badges or “(source)”) and the heading it's under: {string.Join(" | ", listed.Take(7).Select(p => $"{p.Section}: {p.Description}"))}");
        var big = GitHubUpdates.ReadListProjects(string.Join("\n", Enumerable.Range(1, 1100).Select(i => $"- https://github.com/oar-club/oar-{i:0000}")), Rowing200);
        var longText = GitHubUpdates.ListedDescription("- [seine](https://github.com/net-menders/seine) - " + new string('x', 400));
        Check(log, big.Count == GitHubUpdates.MostListed && longText.Length == 300 && longText.EndsWith('…')
                   && GitHubUpdates.ListedDescription("- [seine](https://github.com/net-menders/seine) - Searches &amp; finds `fast`.") == "Searches & finds fast.",
            "at most 1,000 listed; what it says, at most 300 characters, as plain text");

        // the words
        Check(log, GitHubUpdates.ManyText(3, 0) == "3 projects" && GitHubUpdates.ManyText(1, 2) == "1 project and 2 issues or pull requests" && GitHubUpdates.ManyText(0, 1) == "1 issue or pull request"
                   && GitHubUpdates.MissingText([Ghost200]) == "GitHub doesn't have ghost-ship/nothing (or it's private) — it isn't followed"
                   && GitHubUpdates.MissingText(["a/b", "c/d", "e/f", "g/h", "i/j", "k/l"]) == "GitHub doesn't have 6 of them (or they're private) — they aren't followed: a/b, c/d, e/f, g/h, i/j …",
            "the words: what's followed, what GitHub doesn't have");
        Check(log, GitHubUpdates.IsWaiting(new GitHubFollow { FullName = Winch200 }) && !GitHubUpdates.IsWaiting(new GitHubFollow { FullName = Winch200, Repo = new GitHubRepo() })
                   && GitHubUpdates.IsWaiting(new GitHubFollow { FullName = Winch200, Number = 7, Repo = new GitHubRepo() })
                   && new GitHubPick(new GitHubRepo { FullName = Winch200, Name = "winch" }, false, Known: false, Section: "Knots", Number: 7) is { Key: "harbor-tools/winch#7", Name: "winch #7", SectionText: "under Knots" },
            "not read yet (a project, an issue); a pick of an issue, under its heading");
        return Task.CompletedTask;
    }

    // ===== pasted links, followed at once =====

    private static async Task ManyFollow200Async(MainWindowViewModel vm, StringBuilder log)
    {
        var github = Svc<GitHubService>();
        var giveBack = ManyNoToken200(github);
        try
        {
            var (_, fol) = await ManySetup200Async(vm);
            var toasts = Svc<ToastService>();
            fol.Input = Brine200;
            await fol.FollowCommand.ExecuteAsync(null);
            Check(log, !github.HasFollowToken && github.FindFollowed(Brine200) != null, "without a token; one of them followed already");

            // pasted: listed, nothing asked yet
            int mark = _fake200.Count;
            fol.Input = PastedLinks200;
            await fol.FollowCommand.ExecuteAsync(null);
            Check(log, fol is { PicksKind: "paste", PicksTitle: "In what you pasted", IsBatch: true, ShowPicksFilter: false, CanFollowAll: true, FollowAllText: "Follow all 6" }
                       && fol.Picks.Select(p => p.Key).SequenceEqual([Winch200, Capstan200, Brine200, Tether200, Winch200 + "#7", Pickle200, Ghost200])
                       && fol.PicksCountText == "7 found · you follow 1 already" && fol.Picks.Single(p => p.IsFollowed).Key == Brine200 && _fake200.Count == mark
                       && fol.Picks.First(p => p.Number == 7) is { Name: "winch #7", Description: "An issue or a pull request", Known: false },
                $"pasted links listed ({fol.PicksCountText}) — nothing asked of GitHub yet");

            // followed at once: read as far as the hour allows (17 left: 7 may be used), the rest at the next check
            ManyLeft200(github, 17);
            mark = _fake200.Count;
            await fol.FollowAllCommand.ExecuteAsync(null);
            var asked = _fake200.Since(mark).Select(a => a.Path).ToList();
            var waiting = github.Following.Items.Where(GitHubUpdates.IsWaiting).Select(f => f.Key).ToList();
            var said = toasts.Toasts.Select(t => t.Message).ToList();
            Check(log, asked.SequenceEqual([$"/repos/{Winch200}", $"/repos/{Winch200}/releases?per_page=10", $"/repos/{Capstan200}", $"/repos/{Capstan200}/releases?per_page=10",
                           $"/repos/{Tether200}", $"/repos/{Tether200}/releases?per_page=10", $"/repos/{Winch200}/issues/7"])
                       && waiting.SequenceEqual([Pickle200, Ghost200]) && github.Following.Items.Count == 7,
                $"followed at once: 4 read now (7 of the hour's 17 left used), 2 waiting ({Asked200(mark)})");
            Check(log, said.Contains("Following 5 projects and 1 issue or pull request — 4 read now, the other 2 at the next check") && fol.Input == ""
                       && fol is { CanFollowAll: false, PicksCountText: "7 found · you follow 7 already" } && fol.Picks.All(p => p.IsFollowed),
                $"said so — “{said.LastOrDefault(t => t.StartsWith("Following", StringComparison.Ordinal))}”; the box empties, the list shows them followed");
            fol.Fill();
            var ghostRow = fol.Rows.FirstOrDefault(r => r.FullName == Ghost200);
            await fol.OpenAsync(Ghost200);
            Check(log, ghostRow is { ShowEmptyText: true, EmptyText: "not checked yet" } && fol.Selected?.Description == "Not read from GitHub yet — it's read at the next check.",
                $"one not read yet: listed and opened ({fol.Selected?.Description})");
            await Svc<Data.DataStore>().WaitIdleAsync();
            var json = await Svc<Data.DataStore>().GetSecureAsync("github.following");
            var kept = json == null ? null : JsonSerializer.Deserialize<GitHubFollowing>(json);
            Check(log, kept?.Items.FirstOrDefault(x => x.FullName == Ghost200) is { Repo: null } && kept.Items.Count == 7, "kept (encrypted), the ones waiting too");

            // the next check reads them first; the one GitHub doesn't have isn't followed
            fol.Selected = null;
            mark = _fake200.Count;
            await github.CheckFollowingAsync(quiet: true);
            asked = _fake200.Since(mark).Select(a => a.Path).ToList();
            Check(log, asked.SequenceEqual([$"/repos/{Pickle200}", $"/repos/{Pickle200}/releases?per_page=10", $"/repos/{Ghost200}"])
                       && github.FindFollowed(Pickle200)?.Repo != null && github.FindFollowed(Ghost200) == null && !github.Following.Items.Any(GitHubUpdates.IsWaiting)
                       && toasts.Toasts.Any(t => t.Message == "GitHub doesn't have ghost-ship/nothing (or it's private) — it isn't followed"),
                $"the next check: the two waiting first — one read, one GitHub doesn't have: not followed, and said even in a quiet check ({Asked200(mark)})");
            fol.Fill();
            Check(log, fol.Rows.Count(r => r.FullName.StartsWith("harbor-tools/", StringComparison.Ordinal)) == 3 && fol.Rows.All(r => r.FullName != Ghost200),
                "the list: the new ones with the rest");

            // one link among words
            fol.Input = "have a look at https://github.com/harbor-tools/cleat.";
            await fol.FollowCommand.ExecuteAsync(null);
            Check(log, github.FindFollowed(Cleat200) != null && fol.Selected?.FullName == Cleat200 && fol.Input == "", "one link among other words: followed");
            fol.ClosePicksCommand.Execute(null);
            Check(log, fol is { HasPicks: false, PicksKind: "", IsBatch: false }, "the list closes");
        }
        finally { giveBack(); }
    }

    // ===== an awesome list =====

    private static async Task ManyList200Async(MainWindowViewModel vm, StringBuilder log)
    {
        var github = Svc<GitHubService>();
        var giveBack = ManyNoToken200(github);
        try
        {
            var (_, fol) = await ManySetup200Async(vm);
            var toasts = Svc<ToastService>();

            // its projects listed: one request
            int mark = _fake200.Count;
            fol.Input = "https://github.com/deck-hands/awesome-sailing";
            await fol.FollowCommand.ExecuteAsync(null);
            var accept = _fake200.AcceptOf.TryGetValue($"/repos/{Sailing200}/readme", out var a) ? a : "";
            Check(log, _fake200.Since(mark).Select(x => x.Path).SequenceEqual([$"/repos/{Sailing200}/readme"]) && accept == "application/vnd.github.raw+json"
                       && fol is { PicksKind: "list", PicksTitle: "Listed in awesome-sailing", ShowPicksFilter: true, CanFollowList: true, FollowListText: "Follow awesome-sailing itself", FollowAllText: "Follow all 28", PicksCountText: "28 projects" }
                       && fol.Picks.Select(p => p.Key).SequenceEqual(SailingKeys200) && fol.ShownPicks.Count == 28 && github.Following.Items.Count == 0,
                $"an awesome list's projects listed — its README, one request ({accept}): {fol.PicksCountText}");
            Check(log, fol.Picks[0] is { Description: "Hauls anchors without the backache.", SectionText: "under Knots", Known: false, IsFollowed: false }, "with what the list says and its heading");

            // found in: a heading
            fol.PicksFilter = "knot";
            Check(log, fol.ShownPicks.Select(p => p.Key).SequenceEqual([Winch200, Capstan200, Brine200]) && fol is { FollowAllText: "Follow these 3", PicksCountText: "3 of 28 found" },
                $"found in the list (a heading): {fol.PicksCountText}, “{fol.FollowAllText}”");
            fol.PicksFilter = "boat 1";
            Check(log, fol.ShownPicks.Count == 11, $"every word counts: “boat 1” finds {fol.ShownPicks.Count} (1, 10-19)");
            fol.PicksFilter = "knot";
            ManyLeft200(github, 59);
            await fol.FollowAllCommand.ExecuteAsync(null);
            Check(log, toasts.Toasts.Any(t => t.Message == "Following 3 projects") && fol.ShownPicks.All(p => p.IsFollowed) && fol is { CanFollowAll: false, PicksCountText: "3 of 28 found · you follow 3 already" },
                "the three followed");

            // all of them: more than 20 asks first
            fol.PicksFilter = "";
            Check(log, fol.FollowAllText == "Follow all 25", fol.FollowAllText);
            var running = fol.FollowAllCommand.ExecuteAsync(null);
            var ask = await Dialog1411<ConfirmDialogViewModel>();
            Check(log, ask is { Title: "Follow 25 at once?" } && ask.Message.StartsWith("Without a token GitHub allows 60 requests an hour", StringComparison.Ordinal), $"asked first: “{ask?.Title}” — {ask?.Message}");
            ask?.Cancel();
            await running;
            Check(log, github.Following.Items.Count == 3, "Cancel: none followed");
            ManyLeft200(github, 59);
            int before = _fake200.Count;
            running = fol.FollowAllCommand.ExecuteAsync(null);
            ask = await Dialog1411<ConfirmDialogViewModel>();
            ask?.ConfirmCommand.Execute(null);
            await running;
            int read = (_fake200.Count - before) / 2;
            Check(log, github.Following.Items.Count == 28 && read == 20 && github.Following.Items.Count(GitHubUpdates.IsWaiting) == 5
                       && toasts.Toasts.Any(t => t.Message == "Following 25 projects — 20 read now, the other 5 at the next check"),
                $"followed: 20 read now (40 of the hour's 59 left), 5 at the next check");
            ManyLeft200(github, 59);
            mark = _fake200.Count;
            await github.CheckFollowingAsync(quiet: true);
            Check(log, !github.Following.Items.Any(GitHubUpdates.IsWaiting) && _fake200.Count - mark == 10, $"the next check reads the five, first ({_fake200.Count - mark} asked)");

            // the list itself
            await fol.FollowListCommand.ExecuteAsync(null);
            Check(log, github.FindFollowed(Sailing200) != null && !fol.CanFollowList && toasts.Toasts.Any(t => t.Message.StartsWith($"Following {Sailing200}", StringComparison.Ordinal)),
                "the list itself followed too");

            // a long list: the first 100 shown
            var thousand = 1000.ToString("#,0", CultureInfo.CurrentCulture);
            fol.Input = Rowing200;
            await fol.FollowCommand.ExecuteAsync(null);
            Check(log, fol.Picks.Count == 1000 && fol.ShownPicks.Count == GitHubFollowingSection.MostShownPicks && fol.PicksCountText == $"{thousand} projects · the first 100 shown — find to narrow it"
                       && fol.FollowAllText == $"Follow all {thousand}",
                $"a long list (typed owner/name): {fol.PicksCountText}");
            fol.PicksFilter = "oar-0999";
            Check(log, fol.ShownPicks.Count == 1 && fol.FollowAllText == "Follow it" && fol.PicksCountText == $"1 of {thousand} found", "found in it");

            // a Markdown file in a project; one that isn't there
            mark = _fake200.Count;
            fol.Input = "https://github.com/salt-press/brine/blob/main/docs/TOOLS.md";
            await fol.FollowCommand.ExecuteAsync(null);
            Check(log, _fake200.Since(mark).Select(x => x.Path).SequenceEqual([$"/repos/{Brine200}/contents/docs/TOOLS.md?ref=main"])
                       && fol is { PicksTitle: "Listed in TOOLS.md", CanFollowList: false, PicksCountText: "2 projects · you follow 1 already", PicksFilter: "" } && fol.Picks.Select(p => p.Key).SequenceEqual([Winch200, "rope-walk/hemp"]),
                $"a Markdown file in a project ({Asked200(mark)}): {fol.PicksCountText}");
            fol.Input = "https://github.com/salt-press/brine/blob/main/docs/NOPE.md";
            await fol.FollowCommand.ExecuteAsync(null);
            Check(log, fol.InputError == "GitHub doesn't have “docs/NOPE.md” in salt-press/brine.", fol.InputError);

            // a README naming no projects: that project is followed
            fol.Input = "https://github.com/harbor-tools/bollard#readme";
            await fol.FollowCommand.ExecuteAsync(null);
            Check(log, github.FindFollowed(Bollard200) != null && fol.Selected?.FullName == Bollard200, "a README that names no other projects: its project is followed");
            fol.Input = "https://github.com/harbor-tools/cleat/blob/main/NOTES.md";
            await fol.FollowCommand.ExecuteAsync(null);
            Check(log, github.FindFollowed(Cleat200) != null && fol.Selected?.FullName == Cleat200, "… and a file that names none: as a link inside a project always did");
            fol.ClosePicksCommand.Execute(null);
        }
        finally { giveBack(); }
    }

    // ===== the look =====

    private static async Task ManyLook200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        var theme = settings.Theme;
        var github = Svc<GitHubService>();
        var giveBack = ManyNoToken200(github);
        try
        {
            await SplitReset200(vm);
            var (_, fol) = await ManySetup200Async(vm);
            fol.Input = Brine200;
            await fol.FollowCommand.ExecuteAsync(null);
            fol.Input = Sailing200;
            await fol.FollowCommand.ExecuteAsync(null);
            await Until(() => fol.IsBatch, 30);
            await Task.Delay(800);
            Capture(window, Path.Combine(dir, "many-list.png"));
            var view = FindVisuals<GitHubView>(window).FirstOrDefault(x => x.IsVisible);
            var texts = view == null ? [] : FindVisuals<TextBlock>(view).Where(x => x.IsVisible).Select(x => x.Text).ToList();
            var box = view == null ? null : FindVisuals<TextBox>(view).FirstOrDefault(x => x.Name == "FollowBox");
            Check(log, texts.Contains("Listed in awesome-sailing") && texts.Contains("28 projects · you follow 1 already") && texts.Contains("under Knots") && texts.Contains("Hauls anchors without the backache.")
                       && texts.Contains("Follow all 27") && texts.Contains("Follow awesome-sailing itself") && box is { AcceptsReturn: true },
                $"the list: its title, count, headings, what it says, Follow all, the list itself; the box takes several lines ({texts.Count} texts)");
            fol.PicksFilter = "knot";
            await Task.Delay(500);
            settings.Theme = "graphite";
            await Task.Delay(900);
            Capture(window, Path.Combine(dir, "many-list-dark.png"));
            settings.Theme = theme;
            await Task.Delay(400);
            fol.ClosePicksCommand.Execute(null);
        }
        finally
        {
            settings.Theme = theme;
            giveBack();
        }
    }
}
#endif
