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
/// 2.0.0 checks for "Everything since your version" (<c>--debug-v200-only Since</c>): versions read from tags and compared (families,
/// pre-releases, "1.21" = "1.21.0"), what's out since yours, breaking changes, a program's version, the words. Through a made-up
/// GitHub: the version typed in a project's panel — the count at once, saved when typing stops, the list's line, the release that's
/// yours marked; every release since it on one page (one request, notes in full, pre-releases and the order to choose, read again only
/// when what's read doesn't go back far enough); 120 releases read two pages back; GitHub failing (the ones kept here instead); a
/// project with tags only; the version read from a program (and one with none, and one that's gone); the toast's "— you have 1.2";
/// kept and read back. The look, light and dark.
/// </summary>
internal static partial class DebugAutomation
{
    private const string Inkwell200 = "quill-house/inkwell";
    private const string Nib200 = "quill-house/nib";
    private const string Sander200 = "quill-house/sander";

    private static readonly (string Tag, double DaysAgo, bool Pre, string Body)[] InkwellReleases200 =
    [
        ("v2.0.0", 1, false, "## Breaking changes\n- The settings file moved to settings.json\n\n## Fixes\n" + string.Concat(Enumerable.Range(1, 50).Select(i => $"- Fix number {i}\n"))),
        ("v2.0.0-rc.1", 3, true, "The release candidate for 2.0."),
        ("v1.4.2", 10, false, "- Fixed a crash when saving\n\nNo breaking changes."),
        ("v1.4.1", 20, false, "- Small fixes"),
        ("v1.4.0", 30, false, "- Export to PDF"),
        ("v1.3.0", 40, false, "- Non-breaking tweaks to the toolbar"),
        ("v1.2.0", 50, false, "- Dark mode"),
        ("v1.1.0", 60, false, "- Faster start"),
        ("v1.0.1", 70, false, "- A fix"),
        ("v1.0.0", 80, false, "- The first one"),
        ("v0.9.0", 90, false, "- Almost there"),
        ("v0.8.0", 100, false, "- Early days")
    ];

    private static string SinceJson200(string full, IEnumerable<(string Tag, double DaysAgo, bool Pre, string Body)> list) => J200(list.Select(r =>
    {
        var d = JsonSerializer.Deserialize<Dictionary<string, object?>>(J200(Release200(full, r.Tag, r.DaysAgo, 12)))!;
        d["prerelease"] = r.Pre;
        d["body"] = r.Body;
        return d;
    }).ToArray());

    /// <summary>Nib: 120 releases, v1.119.0 (yesterday) back to v1.0.0.</summary>
    private static readonly (string Tag, double DaysAgo, bool Pre, string Body)[] NibReleases200 =
        Enumerable.Range(0, 120).Select(i => ($"v1.{119 - i}.0", i + 1.0, false, $"- Change {119 - i}")).ToArray();

    /// <summary>Online, health reads off; inkwell, nib and sander answered (not followed); GitHub → Following open.</summary>
    private static async Task<(GitHubService GitHub, GitHubFollowingSection Fol)> SinceSetup200Async(MainWindowViewModel vm, params string[] follow)
    {
        var (github, fol) = await ManySetup200Async(vm);
        GitHubService.HealthReads = false;
        IssueAnswer200($"/repos/{Inkwell200}", J200(Repo200(Inkwell200, "C#", 300, 1)));
        IssueAnswer200($"/repos/{Inkwell200}/releases?per_page=10", SinceJson200(Inkwell200, InkwellReleases200.Take(10)));
        IssueAnswer200($"/repos/{Inkwell200}/releases?per_page=100&page=1", SinceJson200(Inkwell200, InkwellReleases200));
        IssueAnswer200($"/repos/{Nib200}", J200(Repo200(Nib200, "Rust", 80, 1)));
        IssueAnswer200($"/repos/{Nib200}/releases?per_page=10", SinceJson200(Nib200, NibReleases200.Take(10)));
        IssueAnswer200($"/repos/{Nib200}/releases?per_page=100&page=1", SinceJson200(Nib200, NibReleases200.Take(100)));
        IssueAnswer200($"/repos/{Nib200}/releases?per_page=100&page=2", SinceJson200(Nib200, NibReleases200.Skip(100)));
        _fake200.Links[$"/repos/{Nib200}/releases?per_page=100&page=1"] = 2;
        IssueAnswer200($"/repos/{Sander200}", J200(Repo200(Sander200, "Go", 9, 3)));
        IssueAnswer200($"/repos/{Sander200}/releases", "[]");
        IssueAnswer200($"/repos/{Sander200}/tags", J200(new[] { "v0.3", "v0.2", "v0.1" }.Select(t => new { name = t, commit = new { sha = "c0ffee" + t[^1] } }).ToArray()));
        foreach (var name in follow)
        {
            fol.Input = name;
            await fol.FollowCommand.ExecuteAsync(null);
        }
        fol.Selected = null;
        fol.Fill();
        return (github, fol);
    }

    private static List<GitHubRelease> SinceList200(params (string Tag, bool Pre)[] list) =>
        list.Select((r, i) => new GitHubRelease { Tag = r.Tag, Name = r.Tag, Prerelease = r.Pre, PublishedAt = DateTime.Now.AddDays(-i - 1) }).ToList();

    // ===== offline: the rules =====

    private static Task SinceRead200(StringBuilder log)
    {
        string P(string s) => GitHubVersions.Parse(s) is { } v ? $"{v.Family}|{string.Join('.', v.Parts)}|{v.Pre}|{v.Text}" : "none";
        var parsed = new (string In, string Out)[]
        {
            ("v1.22.3", "|1.22.3||1.22.3"), ("1.21", "|1.21||1.21"), ("release-1.2", "|1.2||1.2"), ("Version 3.1", "|3.1||3.1"),
            ("app-v2.0.0-rc.1", "app|2.0.0|rc.1|2.0.0-rc.1"), ("@scope/pkg@1.2.3", "@scope/pkg|1.2.3||1.2.3"), ("cli/v2.3.0", "cli|2.3.0||2.3.0"),
            ("win64-v1.2.3", "win64|1.2.3||1.2.3"), ("2024.05.01", "|2024.5.1||2024.05.01"), ("nightly", "none"), ("", "none"),
            ("1.6.0+3dfd27a", "|1.6.0||1.6.0"), ("1.2b3", "|1.2|b.3|1.2b3"), ("v1.2.3-windows", "|1.2.3||1.2.3"), ("5.0.0-M1", "|5.0.0|m.1|5.0.0-M1"),
            ("v2.0.0-beta", "|2.0.0|beta|2.0.0-beta"), ("r35", "r|35||35")
        };
        var wrong = parsed.Where(x => P(x.In) != x.Out).Select(x => $"{x.In} → {P(x.In)}").ToList();
        Check(log, wrong.Count == 0, "versions read from tags: “v1.22.3”, “release-1.2”, “app-v2.0.0-rc.1” (family app), “@scope/pkg@1.2.3”, “2024.05.01”, “1.6.0+3dfd27a”, “1.2b3”, “5.0.0-M1” …"
            + (wrong.Count == 0 ? "" : " — wrong: " + string.Join("; ", wrong)));

        int C(string a, string b) => Math.Sign(GitHubVersions.Compare(GitHubVersions.Parse(a)!, GitHubVersions.Parse(b)!));
        Check(log, C("1.21", "v1.21.0") == 0 && C("1.10", "1.9") == 1 && C("2.0.0-rc.1", "2.0.0") == -1 && C("2.0.0-rc.2", "2.0.0-rc.1") == 1 && C("2.0.0-beta.3", "2.0.0-rc.1") == -1
                   && C("2.0.0-alpha", "2.0.0-beta") == -1 && C("2.0.0-dev.5", "2.0.0-alpha.1") == -1 && C("2.0.0-preview.3.24172.9", "2.0.0-rc.1") == -1 && C("1.2b3", "1.2") == -1
                   && C("2024.05.01", "2024.4.30") == 1 && C("1.0.0.1", "1.0") == 1,
            "compared: 1.21 = 1.21.0, 1.10 > 1.9, a pre-release before its release (dev < alpha < beta < preview < rc), rc.2 > rc.1");

        var ink = SinceList200(("v2.0.0", false), ("v2.0.0-rc.1", true), ("v1.4.2", false), ("v1.4.1", false), ("v1.4.0", false), ("v1.3.0", false), ("v1.2.0", false), ("v1.1.0", false), ("v1.0.1", false), ("v1.0.0", false));
        var s = GitHubVersions.Since(ink, "1.2", withPre: false, allRead: false);
        Check(log, string.Join(" ", s.Newer.Select(r => r.Tag)) == "v2.0.0 v1.4.2 v1.4.1 v1.4.0 v1.3.0" && s.PreLeftOut == 1 && s.Match?.Tag == "v1.2.0" && s.Complete && s.Newest?.Tag == "v2.0.0"
                   && GitHubVersions.HaveText(s, "1.2") == "5 releases since yours — the newest is v2.0.0 (and 1 pre-release)." && GitHubVersions.RowText(s, "1.2") == "You have 1.2 — 5 newer",
            $"since 1.2: five releases newest first, the release candidate left out — “{GitHubVersions.HaveText(s, "1.2")}”");
        s = GitHubVersions.Since(ink, "1.2", withPre: true, allRead: false);
        var rc = GitHubVersions.Since(ink, "2.0.0-rc.1", withPre: false, allRead: false);
        Check(log, s.Newer.Count == 6 && s.PreLeftOut == 0 && rc.Newer.Count == 1 && rc.Newer[0].Tag == "v2.0.0",
            "pre-releases too: six — and when yours is a pre-release they count by themselves");
        var texts = new[]
        {
            GitHubVersions.HaveText(GitHubVersions.Since(ink, "2.0", false, false), "2.0"),
            GitHubVersions.HaveText(GitHubVersions.Since(ink, "9.9", false, false), "9.9"),
            GitHubVersions.HaveText(GitHubVersions.Since(ink, "abc", false, false), "abc"),
            GitHubVersions.HaveText(GitHubVersions.Since(ink, "0.5", false, false), "0.5"),
            GitHubVersions.HaveText(GitHubVersions.Since(SinceList200(("v1.1", false), ("v1.0", false), ("v1.0-beta", true)), "1.0", false, true), "1.0"),
            GitHubVersions.HaveText(GitHubVersions.Since(SinceList200(("v1.1-beta", true), ("v1.0", false)), "1.0", false, true), "1.0"),
            GitHubVersions.HaveText(GitHubVersions.Since(SinceList200(("nightly", false)), "1.0", false, true), "1.0"),
            GitHubVersions.RowText(GitHubVersions.Since(ink, "0.5", false, false), "0.5"),
            GitHubVersions.RowText(GitHubVersions.Since(ink, "2.0.0", false, false), "2.0.0"),
            GitHubVersions.RowText(GitHubVersions.Since(ink, "abc", false, false), "abc")
        };
        var expected = new[]
        {
            "You have the newest release.", "Newer than its newest release (v2.0.0).", "“abc” isn't a version — type it as it's written on GitHub, like 1.4.2.",
            "At least 9 releases since yours — the newest is v2.0.0 (and 1 pre-release).", "1 release since yours — the newest is v1.1.",
            "You have the newest release — 1 pre-release since.", "It has no releases with a version number yet.",
            "You have 0.5 — 9+ newer", "You have 2.0.0 — the newest", ""
        };
        var off = texts.Select((t, i) => t == expected[i] ? null : $"“{t}” (meant “{expected[i]}”)").Where(t => t != null).ToList();
        Check(log, off.Count == 0, "the words: the newest, newer than the newest, not a version, “at least” when what's kept doesn't go back to yours, only pre-releases since, no numbers"
            + (off.Count == 0 ? "" : " — " + string.Join("; ", off)));

        var mono = SinceList200(("cli-v2.1.0", false), ("core-v5.0.0", false), ("cli-v2.0.0", false), ("core-v4.9.0", false));
        Check(log, string.Join(" ", GitHubVersions.Since(mono, "2.0.0", false, true).Newer.Select(r => r.Tag)) == "cli-v2.1.0"
                   && string.Join(" ", GitHubVersions.Since(mono, "core-v4.9", false, true).Newer.Select(r => r.Tag)) == "core-v5.0.0",
            "a project that tags several things (cli-v…, core-v…): only the one yours is");

        Check(log, GitHubVersions.MentionsBreaking("## Breaking changes\n- moved") && GitHubVersions.MentionsBreaking("BREAKING CHANGE: the API") && GitHubVersions.MentionsBreaking("💥 Breaking: x")
                   && !GitHubVersions.MentionsBreaking("No breaking changes.") && !GitHubVersions.MentionsBreaking("Non-breaking tweaks") && !GitHubVersions.MentionsBreaking("This is not a breaking change")
                   && !GitHubVersions.MentionsBreaking("without breaking anything") && !GitHubVersions.MentionsBreaking(""),
            "breaking changes — not “no breaking changes”, “non-breaking”, “not a breaking change”, “without breaking”");

        var asm = typeof(App).Assembly.GetName().Version!;
        var mine = GitHubVersions.ProgramVersion(Environment.ProcessPath);
        var text = Path.Combine(Path.GetTempPath(), "satchel-since-200.txt");
        File.WriteAllText(text, "not a program");
        try
        {
            Check(log, mine == $"{asm.Major}.{asm.Minor}.{asm.Build}" && GitHubVersions.ProgramVersion(text) == null && GitHubVersions.ProgramVersion(Path.Combine(Path.GetTempPath(), "no-such-program-200.exe")) == null
                       && GitHubVersions.ProgramVersion("") == null,
                $"a program's version from its file: Satchel's own is {mine}; a text file, one that isn't there: none");
        }
        finally { File.Delete(text); }

        var f = new GitHubFollow { FullName = Inkwell200, Have = "1.2", Releases = ink };
        Check(log, GitHubVersions.Behind(f) == " — you have 1.2" && GitHubVersions.Behind(new GitHubFollow { FullName = Inkwell200, Releases = ink }) == ""
                   && GitHubVersions.Behind(new GitHubFollow { FullName = Inkwell200, Have = "2.0.0", Releases = ink }) == "",
            "a toast's end: “— you have 1.2” when you're behind");
        return Task.CompletedTask;
    }

    // ===== through the made-up GitHub =====

    private static async Task SinceFollow200Async(MainWindowViewModel vm, StringBuilder log)
    {
        bool health = GitHubService.HealthReads;
        try
        {
            var (github, fol) = await SinceSetup200Async(vm, Inkwell200, Nib200, Sander200);
            var ink = github.FindFollowed(Inkwell200);
            Check(log, ink is { Primed: true, Releases.Count: 10 } && fol.Rows.All(r => !r.HasHave), "inkwell followed: its newest 10 releases read; no version said, nothing in the list");
            if (ink == null) return;
            await fol.OpenAsync(Inkwell200);
            var d = fol.Selected!;
            Check(log, d is { HaveText: "", CanShowSince: false, IsHaveTyped: true, ShowingSince: false }, "its panel: “Your version”, empty");

            // typed: the count at once, saved when typing stops
            d.Have = "1.2";
            Check(log, d.HaveText == "5 releases since yours — the newest is v2.0.0 (and 1 pre-release)." && ink.Have == "", $"typed 1.2: “{d.HaveText}” at once (saved a moment later)");
            await Until(() => ink.Have == "1.2" && fol.Rows.FirstOrDefault(r => r.Follow == ink)?.HasHave == true && d.Releases.Any(c => c.IsYours), 40);
            var row = fol.Rows.First(r => r.Follow == ink);
            var cards = d.Releases;
            Check(log, ink.Have == "1.2" && d.CanShowSince && row is { HaveText: "You have 1.2 — 5 newer", IsBehind: true }
                       && cards.Single(c => c.IsYours).Tag == "v1.2.0" && cards.First(c => c.Tag == "v2.0.0") is { Breaking: true, MoreNotes: true }
                       && !cards.First(c => c.Tag == "v1.4.2").Breaking && !cards.First(c => c.Tag == "v1.3.0").Breaking,
                "saved: the list says “You have 1.2 — 5 newer”; v1.2.0 is marked Yours, v2.0.0 “breaking changes” (and its notes cut short here)");

            // everything since: one request, notes in full
            int mark = _fake200.Count;
            await d.ShowSinceCommand.ExecuteAsync(null);
            var since = d.SinceReleases;
            Check(log, Asked200(mark) == $"/repos/{Inkwell200}/releases?per_page=100&page=1" && d is { ShowingSince: true, SinceLoading: false, HasSinceProblem: false, HasSincePre: true, SinceTitle: "Everything since 1.2" }
                       && string.Join(" ", since.Select(c => c.Tag)) == "v2.0.0 v1.4.2 v1.4.1 v1.4.0 v1.3.0"
                       && d.SinceSummary == "5 releases, newest first · 1 speaks of breaking changes · 1 pre-release left out",
                $"everything since 1.2: one request (100 at a time), five releases — “{d.SinceSummary}”");
            Check(log, since[0] is { MoreNotes: false, Breaking: true } && since[0].Lines.Count == 53 && since[0].Lines[^1].Text == "Fix number 50" && since.All(c => !c.IsYours),
                $"v2.0.0's notes in full on the page ({since[0].Lines.Count} lines)");
            d.SinceWithPre = true;
            Check(log, d.SinceReleases.Count == 6 && d.SinceReleases[1].Tag == "v2.0.0-rc.1" && d.SinceSummary == "6 releases, newest first · 1 speaks of breaking changes",
                "pre-releases too: the release candidate comes in");
            d.SinceOldestFirst = true;
            Check(log, d.SinceReleases[0].Tag == "v1.3.0" && d.SinceReleases[^1].Tag == "v2.0.0" && d.SinceSummary.StartsWith("6 releases, oldest first", StringComparison.Ordinal),
                "oldest first: v1.3.0 … v2.0.0");
            d.CloseSinceCommand.Execute(null);
            Check(log, d is { ShowingSince: false, SinceReleases.Count: 0 } && d.Releases.Count == 8, "back to the latest");
            mark = _fake200.Count;
            await d.ShowSinceCommand.ExecuteAsync(null);
            Check(log, _fake200.Count == mark && d.SinceReleases.Count == 5 && !d.SinceWithPre && !d.SinceOldestFirst, "opened again: nothing asked (read a moment ago); as it was at first");
            d.CloseSinceCommand.Execute(null);

            // older than what's kept: "at least", and the page has them all (from what's read)
            d.Have = "0.8";
            await d.FlushHaveAsync();
            row = fol.Rows.First(r => r.Follow == ink);
            Check(log, d.HaveText == "At least 9 releases since yours — the newest is v2.0.0 (and 1 pre-release)." && row.HaveText == "You have 0.8 — 9+ newer",
                $"0.8, older than the 10 kept: “{d.HaveText}” — “{row.HaveText}”");
            mark = _fake200.Count;
            await d.ShowSinceCommand.ExecuteAsync(null);
            Check(log, _fake200.Count == mark && d.SinceReleases.Count == 10 && d.SinceReleases[^1].Tag == "v0.9.0" && d.SinceSummary.StartsWith("10 releases, newest first", StringComparison.Ordinal),
                "its page: all ten since 0.8 (what was read covers it — nothing asked)");
            d.CloseSinceCommand.Execute(null);

            // from the program: Satchel's own (its version), one with none, one that's gone
            var asm = typeof(App).Assembly.GetName().Version!;
            var own = $"{asm.Major}.{asm.Minor}.{asm.Build}";
            bool used = await d.UseProgramAsync(Environment.ProcessPath!);
            Check(log, used && ink.Have == own && ink.HaveFrom == Environment.ProcessPath && d is { IsHaveTyped: false, HasHaveFrom: true } && d.Have == own
                       && d.HaveFromText == $"Read from {Path.GetFileName(Environment.ProcessPath)}, each time it's checked",
                $"read from the program: {own} — “{d.HaveFromText}”, the box can't be typed in");
            var text = Path.Combine(Path.GetTempPath(), "satchel-since-200.txt");
            File.WriteAllText(text, "not a program");
            try
            {
                used = await d.UseProgramAsync(text);
                Check(log, !used && d.HaveProblem == "satchel-since-200.txt has no version in it — type yours instead." && ink.Have == own, $"a file with no version: “{d.HaveProblem}”");
            }
            finally { File.Delete(text); }
            await fol.SetHaveAsync(ink, "1.4.0", Path.Combine(Path.GetTempPath(), "gone-200", "inkwell.exe"));
            d.Refill();
            Check(log, ink.Have == "1.4.0" && d.HaveFromText == "Read from inkwell.exe — it isn't there now, so the last version read stays"
                       && d.HaveText == "3 releases since yours — the newest is v2.0.0 (and 1 pre-release).",
                "its program isn't there now: the last version read stays");
            await d.ForgetProgramCommand.ExecuteAsync(null);
            Check(log, ink is { Have: "1.4.0", HaveFrom: "" } && d.IsHaveTyped, "“Type it instead”: the version stays, to type over");

            // the toast says how far behind you are
            await fol.SetHaveAsync(ink, "1.2", "");
            IssueAnswer200($"/repos/{Inkwell200}/releases?per_page=10", SinceJson200(Inkwell200, InkwellReleases200.Take(9).Prepend(("v2.1.0", 0.1, false, "- Tabs"))));
            var changes = await github.CheckFollowingAsync(quiet: false, only: Inkwell200);
            Check(log, changes.Count == 1 && changes[0].Text == "inkwell v2.1.0 is out — you have 1.2", $"a new release: “{changes.FirstOrDefault()?.Text}”");
            await fol.SetHaveAsync(ink, "9.0", "");
            IssueAnswer200($"/repos/{Inkwell200}/releases?per_page=10", SinceJson200(Inkwell200, InkwellReleases200.Take(8).Prepend(("v2.1.0", 0.1, false, "- Tabs")).Prepend(("v2.2.0", 0.05, false, "- Panes"))));
            changes = await github.CheckFollowingAsync(quiet: false, only: Inkwell200);
            Check(log, changes.Count == 1 && changes[0].Text == "inkwell v2.2.0 is out", $"… and when yours is newer, just “{changes.FirstOrDefault()?.Text}”");
            await fol.SetHaveAsync(ink, "1.2", "");

            // nib: GitHub failing — the ones kept here; then 120 releases, read back as far as needed
            var nib = github.FindFollowed(Nib200)!;
            await fol.OpenAsync(Nib200);
            d = fol.Selected!;
            d.Have = "1.100";
            await d.FlushHaveAsync();
            _fake200.StatusOnce[$"/repos/{Nib200}/releases?per_page=100&page=1"] = new Queue<System.Net.HttpStatusCode>([System.Net.HttpStatusCode.InternalServerError]);
            await d.ShowSinceCommand.ExecuteAsync(null);
            Check(log, d.SinceProblem == "GitHub answered 500 — these are the ones kept here (notes for the newest 5)." && d.SinceReleases.Count == 10
                       && d.SinceSummary.StartsWith("At least 10 releases, newest first", StringComparison.Ordinal),
                $"GitHub failing: “{d.SinceProblem}” — the 10 kept, “{d.SinceSummary}”");
            mark = _fake200.Count;
            await d.ShowSinceCommand.ExecuteAsync(null);
            Check(log, Asked200(mark) == $"/repos/{Nib200}/releases?per_page=100&page=1" && d.SinceReleases.Count == 19 && !d.HasSinceProblem && d.SinceSummary == "19 releases, newest first",
                "again: one page reaches back to 1.100 — 19 releases");
            d.Have = "1.5";
            await d.FlushHaveAsync();
            mark = _fake200.Count;
            await d.ShowSinceCommand.ExecuteAsync(null);
            Check(log, Asked200(mark) == $"/repos/{Nib200}/releases?per_page=100&page=1, /repos/{Nib200}/releases?per_page=100&page=2" && d.SinceReleases.Count == 114
                       && d.SinceReleases[^1].Tag == "v1.6.0" && nib.Releases.Count == 10,
                $"1.5: two pages read (114 releases) — what's kept stays the newest 10 ({_fake200.Count - mark} asked)");
            d.CloseSinceCommand.Execute(null);

            // a project with tags only: counted, no page
            await fol.OpenAsync(Sander200);
            d = fol.Selected!;
            d.Have = "v0.1";
            await d.FlushHaveAsync();
            Check(log, d.HaveText == "2 tags since yours — the newest is v0.3 (it has no releases, so no notes)." && !d.CanShowSince
                       && fol.Rows.First(r => r.Follow.Key == Sander200).HaveText == "You have v0.1 — 2 newer",
                $"tags only: “{d.HaveText}”");

            // an issue has no version
            fol.Selected = null;

            // kept, read back
            await fol.SetHaveAsync(nib, "1.5", Environment.ProcessPath!);
            await Svc<Data.DataStore>().WaitIdleAsync();
            var json = await Svc<Data.DataStore>().GetSecureAsync("github.following");
            var kept = json == null ? null : JsonSerializer.Deserialize<GitHubFollowing>(json);
            Check(log, kept?.Items.FirstOrDefault(x => x.Key == Inkwell200)?.Have == "1.2" && kept.Items.First(x => x.Key == Nib200).HaveFrom == Environment.ProcessPath,
                "kept (encrypted): the version, and the program it's read from");
            await (Task)typeof(GitHubService).GetMethod("LoadFollowingAsync", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(github, null)!;
            Check(log, github.FindFollowed(Inkwell200)?.Have == "1.2" && github.FindFollowed(Nib200)?.HaveFrom == Environment.ProcessPath, "read back");
            fol.Fill();
        }
        finally { GitHubService.HealthReads = health; }
    }

    // ===== the look =====

    private static async Task SinceLook200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        var theme = settings.Theme;
        bool health = GitHubService.HealthReads;
        try
        {
            await SplitReset200(vm);
            var (github, fol) = await SinceSetup200Async(vm, Inkwell200);
            await fol.SetHaveAsync(github.FindFollowed(Inkwell200)!, "1.2", "");
            await fol.OpenAsync(Inkwell200);
            await Task.Delay(800);
            Capture(window, Path.Combine(dir, "since-have.png"));
            var view = FindVisuals<GitHubView>(window).FirstOrDefault(x => x.IsVisible);
            List<string> Texts() => view == null ? [] : FindVisuals<TextBlock>(view).Where(x => x.IsVisible).Select(x => x.Text).ToList();
            var texts = Texts();
            int releaseWords = texts.Count(t => t == "Releases");
            Check(log, texts.Contains("Your version") && texts.Contains("From the program…") && texts.Contains("5 releases since yours — the newest is v2.0.0 (and 1 pre-release).")
                       && texts.Contains("Everything since 1.2") && texts.Contains("You have 1.2 — 5 newer") && texts.Contains("Yours") && texts.Contains("breaking changes"),
                $"the panel's “Your version”, the list's line, Yours and breaking changes on the releases ({texts.Count} texts)");
            await fol.Selected!.ShowSinceCommand.ExecuteAsync(null);
            await Task.Delay(900);
            Capture(window, Path.Combine(dir, "since.png"));
            texts = Texts();
            Check(log, texts.Count(t => t == "Everything since 1.2") >= 2 && texts.Contains("5 releases, newest first · 1 speaks of breaking changes · 1 pre-release left out")
                       && texts.Contains("Oldest first") && texts.Contains("Pre-releases too") && texts.Contains("Back to the latest") && texts.Contains("Fix number 50")
                       && texts.Count(t => t == "Releases") == releaseWords - 1,
                "everything since 1.2: its title, what's on it, the order and pre-releases, every line of v2.0.0's notes — in place of the latest releases");
            settings.Theme = "graphite";
            await Task.Delay(900);
            Capture(window, Path.Combine(dir, "since-dark.png"));
            settings.Theme = theme;
            await Task.Delay(400);
            fol.Selected = null;
        }
        finally
        {
            settings.Theme = theme;
            GitHubService.HealthReads = health;
        }
    }
}
#endif
