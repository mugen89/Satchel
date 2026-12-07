#if DEBUG
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Controls;
using Satchel.Data;
using Satchel.Services;
using Satchel.ViewModels;
using Satchel.Views.Pages;

namespace Satchel;

/// <summary>
/// 2.0.0 checks for "Who visits your repositories" (<c>--debug-v200-only Visit</c>): GitHub's days merged into what's kept (a day
/// read again replaced, the ones GitHub dropped kept), the top sites and pages (the ones that dropped out kept, faint, with their
/// best), the words, the chart by day and by week. Through a made-up GitHub (harbour-dev, its own token): an account's check reads
/// every repository of its own (four requests each) — not one of an organization, not again within 20 hours; a fork whose traffic
/// GitHub won't show says why; the next day a 15th day is kept and the sites change; the panel's Visitors (tiles, chart, sites,
/// pages); kept encrypted and read back; disconnecting takes it away. The look, light and dark.
/// </summary>
internal static partial class DebugAutomation
{
    private const string Alpha200 = "harbour-dev/alpha";
    private const string Beta200 = "harbour-dev/beta";
    private const string Gamma200 = "harbour-dev/gamma";

    private static readonly int[] AlphaViews200 = [3, 0, 5, 8, 2, 0, 0, 12, 40, 25, 7, 4, 6, 9];
    private static readonly int[] AlphaClones200 = [0, 1, 0, 0, 2, 0, 0, 0, 3, 1, 0, 0, 0, 1];

    /// <summary>GitHub's views (or clones) of 14 days, oldest first, the last one <paramref name="endDaysAgo"/> days before today (UTC).</summary>
    private static string TrafficDays200(string list, int[] counts, int total, int uniques, int endDaysAgo)
    {
        var last = DateTime.UtcNow.Date.AddDays(-endDaysAgo);
        var items = counts.Select((c, i) => new Dictionary<string, object>
        {
            ["timestamp"] = last.AddDays(i - counts.Length + 1).ToString("yyyy-MM-dd'T'00:00:00'Z'", CultureInfo.InvariantCulture), ["count"] = c, ["uniques"] = (c + 2) / 3
        }).ToArray();
        return J200(new Dictionary<string, object> { ["count"] = total, ["uniques"] = uniques, [list] = items });
    }

    private static string Referrers200(params (string Name, int Count, int Uniques)[] list) =>
        J200(list.Select(x => new { referrer = x.Name, count = x.Count, uniques = x.Uniques }).ToArray());

    private static string Paths200(params (string Path, string Title, int Count, int Uniques)[] list) =>
        J200(list.Select(x => new { path = x.Path, title = x.Title, count = x.Count, uniques = x.Uniques }).ToArray());

    /// <summary>harbour-dev's traffic as GitHub shows it on the first day (14 days to yesterday); gamma's it won't show.</summary>
    private static void VisitSeed200(int endDaysAgo = 1)
    {
        var h = _fake200.Answers["tok-harbour"];
        h[$"/repos/{Alpha200}/traffic/views"] = TrafficDays200("views", AlphaViews200, 121, 40, endDaysAgo);
        h[$"/repos/{Alpha200}/traffic/clones"] = TrafficDays200("clones", AlphaClones200, 8, 5, endDaysAgo);
        h[$"/repos/{Alpha200}/traffic/popular/referrers"] = Referrers200(("github.com", 60, 20), ("news.ycombinator.com", 35, 30), ("Google", 10, 8));
        h[$"/repos/{Alpha200}/traffic/popular/paths"] = Paths200(
            ("/harbour-dev/alpha", "harbour-dev/alpha: Small tools for small boats", 80, 35),
            ("/harbour-dev/alpha/blob/main/README.md", "alpha/README.md at main · harbour-dev/alpha", 25, 20),
            ("/harbour-dev/alpha/issues", "Issues · harbour-dev/alpha", 9, 6));
        h[$"/repos/{Beta200}/traffic/views"] = TrafficDays200("views", [0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 2, 0, 0], 3, 2, endDaysAgo);
        h[$"/repos/{Beta200}/traffic/clones"] = TrafficDays200("clones", new int[14], 0, 0, endDaysAgo);
        h[$"/repos/{Beta200}/traffic/popular/referrers"] = "[]";
        h[$"/repos/{Beta200}/traffic/popular/paths"] = "[]";
        _fake200.StatusAlways[$"/repos/{Gamma200}/traffic/views"] = System.Net.HttpStatusCode.Forbidden;
        _fake200.StatusAlways[$"/repos/{Gamma200}/traffic/clones"] = System.Net.HttpStatusCode.Forbidden;
    }

    /// <summary>harbour-dev and tidewater-co connected, harbour-dev's traffic kept so far forgotten.</summary>
    private static async Task<(GitHubService GitHub, GitHubAccount Harbour)> VisitSetup200Async()
    {
        var github = await Two200Async();
        await Svc<DataStore>().SetSecureAsync("github.traffic:harbour-dev", null);
        await Svc<DataStore>().SetSecureAsync("github.traffic:tidewater-co", null);
        await github.ReloadForTestAsync();
        VisitSeed200();
        return (github, github.Find("harbour-dev")!);
    }

    private static string TrafficAsked200(int mark) => string.Join(", ", _fake200.Since(mark).Select(a => a.Path).Where(p => p.Contains("/traffic/", StringComparison.Ordinal)));

    // ===== offline =====

    private static Task VisitRead200(StringBuilder log)
    {
        var h = new GitHubTrafficHistory();
        var t = GitHubTrafficKeeping.MergeDays(h, TrafficDays200("views", AlphaViews200, 121, 40, 1), TrafficDays200("clones", AlphaClones200, 8, 5, 1));
        var yesterday = DateTime.UtcNow.Date.AddDays(-1);
        Check(log, h.Days.Count == 14 && h.Days[0].Date == yesterday.AddDays(-13) && h.Days[^1].Date == yesterday && h.Days[8].Views == 40 && h.Days[8].Clones == 3
                   && t is { Views: 121, Visitors: 40, Clones: 8, Cloners: 5 } && h.Last14 == t,
            "GitHub's 14 days, day by day (its days are UTC), with its own count of people");
        var newer = AlphaViews200.Skip(1).ToArray();
        newer[^1] = 15;
        GitHubTrafficKeeping.MergeDays(h, TrafficDays200("views", [.. newer, 2], 130, 44, 0), null);
        Check(log, h.Days.Count == 15 && h.Days[0].Views == 3 && h.Days[^2].Views == 15 && h.Days[^1].Views == 2 && h.Days[^2].Clones == 1 && h.Last14!.Views == 130 && h.Last14.Clones == 8,
            "the next day: the day GitHub dropped is kept, yesterday's count (it was still filling) replaced, today added — clones not read stay");
        var big = new GitHubTrafficHistory { Days = Enumerable.Range(0, GitHubTrafficKeeping.MostDays).Select(i => new GitHubTrafficDay { Date = yesterday.AddDays(-GitHubTrafficKeeping.MostDays + i), Views = 1 }).ToList() };
        GitHubTrafficKeeping.MergeDays(big, TrafficDays200("views", [5], 5, 5, 0), null);
        Check(log, big.Days.Count == GitHubTrafficKeeping.MostDays && big.Days[^1].Views == 5, $"at most {GitHubTrafficKeeping.MostDays} days (ten years) — the oldest go");

        var at1 = DateTime.Now.AddDays(-1);
        var sites = new List<GitHubTrafficSource>();
        GitHubTrafficKeeping.MergeSources(sites, GitHubTrafficKeeping.ReadReferrers(Referrers200(("github.com", 60, 20), ("news.ycombinator.com", 35, 30), ("Google", 10, 8))), at1, caseless: true);
        var at2 = DateTime.Now;
        GitHubTrafficKeeping.MergeSources(sites, GitHubTrafficKeeping.ReadReferrers(Referrers200(("GitHub.com", 70, 25), ("Google", 4, 3), ("dev.to", 12, 10))), at2, caseless: true);
        var hn = sites.First(s => s.Name == "news.ycombinator.com");
        var gh = sites.First(s => s.Name == "github.com");
        var g = sites.First(s => s.Name == "Google");
        Check(log, sites.Count == 4 && gh is { Count: 70, Uniques: 25, Best: 70 } && gh.LastSeen == at2 && gh.FirstSeen == at1 && hn is { Count: 0, IsNow: false, Best: 35 } && hn.LastSeen == at1
                   && g is { Count: 4, Best: 10 } && sites.Any(s => s is { Name: "dev.to", Count: 12 } && s.FirstSeen == at2),
            "sites merged: GitHub.com is github.com; one out of the top ten keeps its best and when it was last seen; a new one starts now");
        var pages = new List<GitHubTrafficSource>();
        GitHubTrafficKeeping.MergeSources(pages, GitHubTrafficKeeping.ReadPaths(Paths200(("/a/b", "A b", 3, 2), ("/a/B", "A B", 1, 1))), at2, caseless: false);
        Check(log, pages.Count == 2 && pages[0].Title == "A b", "pages are told apart by case (they're addresses)");

        var now = DateTime.Now;
        var shortH = new GitHubTrafficHistory { ReadAt = now, Days = [new GitHubTrafficDay { Date = now.Date.AddDays(-3), Views = 2 }] };
        var d0 = now.Date.AddDays(-3).ToString(now.Date.AddDays(-3).Year == now.Year ? "d MMM" : "d MMM yyyy", CultureInfo.CurrentCulture);
        var d1 = yesterday.AddDays(-13).ToString(yesterday.AddDays(-13).Year == now.Year ? "d MMM" : "d MMM yyyy", CultureInfo.CurrentCulture);
        Check(log, GitHubTrafficKeeping.KeptText(shortH, now) == $"Kept from {d0} — GitHub keeps 14 days; Satchel keeps every day it reads from now on."
                   && GitHubTrafficKeeping.KeptText(h, now) == $"Kept since {d1} — 15 days (GitHub keeps 14)." && GitHubTrafficKeeping.KeptText(new GitHubTrafficHistory { ReadAt = now }, now) == "No visits kept yet."
                   && GitHubTrafficKeeping.KeptText(new GitHubTrafficHistory(), now) == "",
            $"the words: “{GitHubTrafficKeeping.KeptText(h, now)}”");

        var daily = GitHubTrafficKeeping.Series(shortH, false, now);
        var longH = new GitHubTrafficHistory { Days = [new GitHubTrafficDay { Date = now.Date.AddDays(-120), Views = 4 }, new GitHubTrafficDay { Date = now.Date.AddDays(-1), Views = 6 }] };
        var weekly = GitHubTrafficKeeping.Series(longH, false, now);
        Check(log, daily.Count == 4 && daily.All(x => !x.Week) && daily[0].Count == 2 && daily[1].Count == 0 && weekly.All(x => x.Week) && weekly[0].Start.DayOfWeek == DayOfWeek.Monday
                   && weekly.Sum(x => x.Count) == 10 && weekly.Count is >= 17 and <= 19,
            $"the chart: a day each (missing days are 0) — a week each from Monday past 13 weeks ({weekly.Count} weeks)");
        Check(log, GitHubTrafficKeeping.Busiest(h)?.Views == 40 && GitHubTrafficKeeping.SiteUrl("github.com") == "https://github.com" && GitHubTrafficKeeping.SiteUrl("Google") == ""
                   && GitHubTrafficKeeping.SiteUrl("a b.com") == "",
            "the busiest day; a site opens when it's an address (“Google” isn't)");
        return Task.CompletedTask;
    }

    // ===== through the made-up GitHub =====

    private static async Task VisitCheck200Async(MainWindowViewModel vm, StringBuilder log)
    {
        var (github, harbour) = await VisitSetup200Async();
        Check(log, harbour.OwnToken && github.TrafficOf(Alpha200) == null, "harbour-dev, with its own token: nothing kept yet");
        int mark = _fake200.Count;
        await github.CheckAccountAsync(harbour, quiet: true);
        var asked = _fake200.Since(mark).Select(a => a.Path).Where(p => p.Contains("/traffic/", StringComparison.Ordinal)).ToList();
        string[] four = ["views", "clones", "popular/referrers", "popular/paths"];
        Check(log, four.All(w => asked.Count(p => p == $"/repos/{Alpha200}/traffic/{w}") == 1) && four.All(w => asked.Count(p => p == $"/repos/{Beta200}/traffic/{w}") == 1)
                   && asked.Count(p => p.StartsWith($"/repos/{Gamma200}/", StringComparison.Ordinal)) == 1 && !asked.Any(p => p.Contains("tide-collective", StringComparison.Ordinal)) && asked.Count == 9,
            $"the check read each of its own repositories' traffic once — four requests (the fork GitHub refuses: one), none of the organization's ({asked.Count})");
        var a = github.TrafficOf(Alpha200);
        var gamma = github.TrafficOf(Gamma200);
        Check(log, a is { Days.Count: 14, Referrers.Count: 3, Paths.Count: 3, Problem: "" } && a.Last14 is { Views: 121, Visitors: 40, Clones: 8, Cloners: 5 } && github.TrafficOf(Beta200) is { Days.Count: 14 }
                   && github.TrafficOf("tide-collective/charts") == null,
            "alpha: 14 days, three sites and three pages kept; beta too; the organization's none");
        Check(log, gamma is { Days.Count: 0 } && gamma.Problem == "GitHub didn't show its traffic to your token (it answered 403) — that takes a token that can push to it (a fine-grained token: Administration, read-only).",
            $"the fork: “{gamma?.Problem}”");

        mark = _fake200.Count;
        await github.CheckAccountAsync(harbour, quiet: true);
        Check(log, TrafficAsked200(mark) == "", "checked again: not read again within 20 hours");

        // the next day
        a!.ReadAt = DateTime.Now.AddHours(-21);
        var newer = AlphaViews200.Skip(1).ToArray();
        newer[^1] = 15;
        var hb = _fake200.Answers["tok-harbour"];
        hb[$"/repos/{Alpha200}/traffic/views"] = TrafficDays200("views", [.. newer, 2], 130, 44, 0);
        hb[$"/repos/{Alpha200}/traffic/clones"] = TrafficDays200("clones", [.. AlphaClones200.Skip(1), 0], 8, 5, 0);
        hb[$"/repos/{Alpha200}/traffic/popular/referrers"] = Referrers200(("github.com", 70, 25), ("Google", 4, 3), ("dev.to", 12, 10));
        mark = _fake200.Count;
        await github.CheckAccountAsync(harbour, quiet: true);
        a = github.TrafficOf(Alpha200)!;
        Check(log, TrafficAsked200(mark).Split(", ").Length == 4 && TrafficAsked200(mark).Contains(Alpha200, StringComparison.Ordinal) && a.Days.Count == 15 && a.Days[0].Views == 3 && a.Days[^2].Views == 15 && a.Days[^1].Views == 2
                   && a.Referrers.First(s => s.Name == "news.ycombinator.com") is { IsNow: false, Best: 35 } && a.Referrers.Any(s => s.Name == "dev.to"),
            "the next day: only alpha read; 15 days kept (the one GitHub dropped too), Hacker News out of the top ten (kept), dev.to new");

        // its panel
        mark = _fake200.Count;
        var page = await GitHubPage200Async(vm, Alpha200);
        await Until(() => page.Selected?.FullName == Alpha200, 40);
        var d = page.Selected!;
        await Until(() => !d.IsLoading, 40);
        Check(log, d is { HasVisitors: true, HasVisitorDays: true, HasVisitorsProblem: false } && d.VisitorsKept.StartsWith("Kept since ", StringComparison.Ordinal) && d.VisitorsKept.Contains("15 days (GitHub keeps 14).", StringComparison.Ordinal)
                   && string.Join(", ", d.VisitorTiles.Select(x => x.Label)) == "Views, 14 days, Clones, 14 days, Views kept, Busiest day"
                   && d.VisitorTiles[0].Value == "130" && d.VisitorTiles[0].Caption == "by 44 people" && d.VisitorTiles[2].Value == (3 + newer.Sum() + 2).ToString("#,0", CultureInfo.CurrentCulture)
                   && d.VisitorTiles[3].Value == "40",
            $"alpha's panel: Visitors — “{d.VisitorsKept}”; {string.Join(" · ", d.VisitorTiles.Select(x => x.Label + " " + x.Value))}");
        Check(log, d.VisitorPoints.Count >= 15 && d.VisitorPoints.Sum(p => p.Value) == 3 + newer.Sum() + 2 && d.VisitorChartText.StartsWith("Views a day since ", StringComparison.Ordinal) && d.ShowViews,
            $"the chart: a day each — “{d.VisitorChartText}”");
        d.ShowTrafficCommand.Execute("clones");
        Check(log, d.ShowClones && d.VisitorChartText.StartsWith("Clones a day since ", StringComparison.Ordinal) && d.VisitorChartText.EndsWith("— 8 clones in all", StringComparison.Ordinal),
            $"clones: “{d.VisitorChartText}”");
        d.ShowTrafficCommand.Execute("views");
        var sites = d.Referrers.Rows;
        Check(log, string.Join(", ", sites.Select(r => r.Cells[0].Text)) == "github.com, dev.to, Google, news.ycombinator.com" && sites[3].Faint && !sites[0].Faint
                   && sites[0].Tag as string == "https://github.com" && sites[2].Tag == null && sites[3].Cells[1].Text == "—" && sites[3].Tip.StartsWith("Up to 35 views in two weeks", StringComparison.Ordinal),
            "where they came from: the last 14 days first — the one from before faint, with its best");
        var pages = d.Pages.Rows;
        Check(log, string.Join(", ", pages.Select(r => r.Cells[0].Text)) == "Its page, README.md, Issues" && pages[2].Tag as string == "https://github.com/harbour-dev/alpha/issues",
            $"what they looked at: {string.Join(", ", pages.Select(r => r.Cells[0].Text))} — each opens on GitHub");
        Check(log, TrafficAsked200(mark) == "", "opening it didn't read its traffic again (read a moment ago)");

        await page.OpenRepoAsync(Gamma200);
        d = page.Selected!;
        await Until(() => !d.IsLoading, 40);
        Check(log, d is { HasVisitors: true, HasVisitorDays: false, HasVisitorsProblem: true, VisitorTiles.Count: 0 }, "the fork's panel says why there's nothing");
        await page.OpenRepoAsync("tide-collective/charts");
        Check(log, page.Selected is { HasVisitors: false }, "an organization's repository: no Visitors");
        page.Selected = null;

        // kept, read back; disconnecting takes it
        var store = Svc<DataStore>();
        await store.WaitIdleAsync();
        var json = await store.GetSecureAsync("github.traffic:harbour-dev") ?? "";
        await github.ReloadForTestAsync();
        Check(log, json.Contains("news.ycombinator.com", StringComparison.Ordinal) && github.TrafficOf(Alpha200) is { Days.Count: 15, Referrers.Count: 4 },
            $"kept (encrypted, {json.Length:#,0} characters) and read back");
        await github.DisconnectAsync(github.Find("harbour-dev")!);
        Check(log, string.IsNullOrEmpty(await store.GetSecureAsync("github.traffic:harbour-dev")) && github.TrafficOf(Alpha200) == null, "disconnecting harbour-dev takes its visitors away");
        await Two200Async();
        _fake200.StatusAlways.Remove($"/repos/{Gamma200}/traffic/views");
        _fake200.StatusAlways.Remove($"/repos/{Gamma200}/traffic/clones");
    }

    // ===== the look =====

    private static async Task VisitLook200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        var theme = settings.Theme;
        try
        {
            await SplitReset200(vm);
            var (github, harbour) = await VisitSetup200Async();
            await github.CheckAccountAsync(harbour, quiet: true);
            var page = await GitHubPage200Async(vm, Alpha200);
            await Until(() => page.Selected?.FullName == Alpha200, 40);
            await Until(() => page.Selected?.IsLoading == false, 40);
            await Task.Delay(800);
            Capture(window, Path.Combine(dir, "visitors.png"));
            var view = FindVisuals<GitHubView>(window).FirstOrDefault(x => x.IsVisible);
            var texts = view == null ? [] : FindVisuals<TextBlock>(view).Where(x => x.IsVisible).Select(x => x.Text).ToList();
            string[] wanted = ["Visitors", "Views, 14 days", "Clones, 14 days", "Views kept", "Busiest day", "Where they came from", "What they looked at"];
            var missing = wanted.Where(w => !texts.Contains(w)).ToList();
            if (!texts.Any(t => t.StartsWith("Views a day since ", StringComparison.Ordinal))) missing.Add("Views a day since …");
            if (!texts.Any(t => t.StartsWith("Kept from ", StringComparison.Ordinal))) missing.Add("Kept from …");
            // the sites and pages are drawn by the table itself
            var grids = view == null ? [] : FindVisuals<Satchel.Controls.StatGrid>(view).Where(x => x.IsVisible && x.ActualHeight > 0).Select(x => x.Table).ToList();
            bool tables = grids.Any(t => t is { Title: "Where they came from", Rows.Count: 3 }) && grids.Any(t => t is { Title: "What they looked at", Rows.Count: 3 });
            Check(log, missing.Count == 0 && tables,
                $"alpha's Visitors: tiles, the chart, the sites and the pages drawn ({texts.Count} texts" + (missing.Count == 0 ? "" : "; missing " + string.Join(", ", missing)) + (tables ? "" : "; tables not drawn") + ")");
            settings.Theme = "graphite";
            await Task.Delay(900);
            Capture(window, Path.Combine(dir, "visitors-dark.png"));
            settings.Theme = theme;
            await Task.Delay(400);
            page.Selected = null;
        }
        finally
        {
            settings.Theme = theme;
            _fake200.StatusAlways.Remove($"/repos/{Gamma200}/traffic/views");
            _fake200.StatusAlways.Remove($"/repos/{Gamma200}/traffic/clones");
        }
    }
}
#endif
