#if DEBUG
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Windows.Controls;
using CommunityToolkit.Mvvm.Input;
using Satchel.Services;
using Satchel.ViewModels;
using Satchel.Views.Pages;

namespace Satchel;

/// <summary>
/// 2.0.0 checks for "Snooze a project" (<c>--debug-v200-only Snooze</c>): when it's snoozed and for how long, what wakes one
/// snoozed till something real happens (a release — not a pre-release, a tag or a commit; for an issue anything but a comment), its
/// news not counted, the words. Through a made-up GitHub: snoozed from the list's menu for a week — a release is quiet (no toast,
/// no badge, the row says so) — and when the time's up it counts again; till its next release — a pre-release doesn't wake it,
/// a release does (a toast); an issue till it's closed — a comment doesn't, closing does; archived wakes it; woken from the panel;
/// kept and read back. The look, light and dark.
/// </summary>
internal static partial class DebugAutomation
{
    private static string SnoozeReleases200(string full, params (string Tag, double DaysAgo, bool Pre)[] list) => J200(list.Select(r =>
    {
        var d = JsonSerializer.Deserialize<Dictionary<string, object?>>(J200(Release200(full, r.Tag, r.DaysAgo, 3)))!;
        d["prerelease"] = r.Pre;
        return d;
    }).ToArray());

    /// <summary>Online; winch, capstan and winch's issue #7 followed through the made-up GitHub; GitHub → Following open.</summary>
    private static async Task<(GitHubService GitHub, GitHubFollowingSection Fol)> SnoozeSetup200Async(MainWindowViewModel vm)
    {
        var (github, fol) = await ManySetup200Async(vm);
        IssueAnswer200($"/repos/{Winch200}/releases", SnoozeReleases200(Winch200, ("v1.0", 30, false)));
        IssueAnswer200($"/repos/{Capstan200}/releases", SnoozeReleases200(Capstan200, ("v1.0", 30, false)));
        IssueAnswer200($"/repos/{Winch200}/issues/7", Issue200(Winch200, 7, "Winch slips in the rain", "deckhand", 0, Base200.AddDays(-2)));
        foreach (var name in new[] { Winch200, Capstan200, Winch200 + "#7" })
        {
            fol.Input = name;
            await fol.FollowCommand.ExecuteAsync(null);
        }
        fol.Selected = null;
        fol.Fill();
        return (github, fol);
    }

    private static GitHubSnoozeOption? SnoozeOption200(GitHubFollowingSection fol, string key, string kind) =>
        fol.Rows.FirstOrDefault(r => r.Follow.Key == key)?.SnoozeOptions.FirstOrDefault(o => o.Kind == kind);

    // ===== offline: the rules =====

    private static Task SnoozeRead200(StringBuilder log)
    {
        var now = new DateTime(2026, 12, 7, 21, 0, 0);
        var f = new GitHubFollow { FullName = Winch200 };
        var issue = new GitHubFollow { FullName = Winch200, Number = 7 };
        Check(log, !GitHubUpdates.IsSnoozed(f, now) && GitHubUpdates.SnoozeText(f, now) == "", "not snoozed");
        f.SnoozedUntil = GitHubUpdates.SnoozeEnd("week", now);
        Check(log, f.SnoozedUntil == now.AddDays(7) && GitHubUpdates.IsSnoozed(f, now) && !GitHubUpdates.IsSnoozed(f, now.AddDays(8))
                   && GitHubUpdates.SnoozeText(f, now) == "Snoozed until " + now.AddDays(7).ToString("d MMM", CultureInfo.CurrentCulture),
            $"a week: {GitHubUpdates.SnoozeText(f, now)} — over a day after");
        f.SnoozedUntil = GitHubUpdates.SnoozeEnd("quarter", now);
        Check(log, GitHubUpdates.SnoozeEnd("month", now) == now.AddMonths(1) && GitHubUpdates.SnoozeEnd("release", now) == null && GitHubUpdates.SnoozeEnd("", now) == null
                   && GitHubUpdates.SnoozeText(f, now) == "Snoozed until " + now.AddMonths(3).ToString("d MMM yyyy", CultureInfo.CurrentCulture),
            $"a month, three months (into next year, so with the year: {GitHubUpdates.SnoozeText(f, now)})");
        f.SnoozedUntil = null;
        f.SnoozedTillRelease = issue.SnoozedTillRelease = true;
        Check(log, GitHubUpdates.IsSnoozed(f, now.AddYears(3)) && GitHubUpdates.SnoozeText(f, now) == "Snoozed until its next release"
                   && GitHubUpdates.SnoozeText(issue, now) == "Snoozed until it's closed or merged",
            "till something real happens: its next release; for an issue, closed or merged");
        Check(log, string.Join(", ", GitHubUpdates.SnoozeChoices(f).Select(c => c.Label)) == "For a week, For a month, For three months, Until its next release"
                   && GitHubUpdates.SnoozeChoices(issue)[^1].Label == "Until it's closed or merged", "the choices");

        GitHubUpdate U(string kind) => new(kind + ":1", kind, "x", "", now, "");
        var tagsOnly = new GitHubFollow { FullName = Brine200 };
        f.Releases = [new GitHubRelease { Tag = "v1.0", PublishedAt = now.AddDays(-30) }];
        Check(log, GitHubUpdates.WakesIt(f, [U("release")]) && !GitHubUpdates.WakesIt(f, [U("prerelease")]) && !GitHubUpdates.WakesIt(f, [U("tag")]) && !GitHubUpdates.WakesIt(f, [U("commit")])
                   && GitHubUpdates.WakesIt(tagsOnly, [U("tag")]) && !GitHubUpdates.WakesIt(f, []),
            "what wakes a project: a release — not a pre-release, a commit or a tag (unless it has no releases: then a tag)");
        Check(log, !GitHubUpdates.WakesIt(issue, [U("comment")]) && GitHubUpdates.WakesIt(issue, [U("closed")]) && GitHubUpdates.WakesIt(issue, [U("comment"), U("merged")])
                   && GitHubUpdates.WakesIt(issue, [U("reopened")]),
            "… an issue: anything but a comment");

        // its news, counted
        var news = new GitHubFollow { FullName = Capstan200, Primed = true, SeenKey = "v1.0", Releases = [new GitHubRelease { Tag = "v1.1", PublishedAt = now.AddDays(-1) }, new GitHubRelease { Tag = "v1.0", PublishedAt = now.AddDays(-30) }] };
        Check(log, GitHubUpdates.NewsCount(news, now) == 1 && GitHubUpdates.HasNews(news, now), "news, counted");
        news.SnoozedUntil = now.AddDays(3);
        Check(log, GitHubUpdates.NewsCount(news, now) == 0 && !GitHubUpdates.HasNews(news, now) && GitHubUpdates.IsNew(news) && GitHubUpdates.Unseen(news).Count == 1,
            "snoozed: not counted — but not seen either (it's new when it wakes)");
        news.Repo = new GitHubRepo { Name = "capstan" };
        Check(log, GitHubUpdates.SnoozedNews(news, now) == $"capstan is snoozed until {now.AddDays(3).ToString("d MMM", CultureInfo.CurrentCulture)} — it stays in the list, without toasts"
                   && GitHubUpdates.SnoozedNews(new GitHubFollow { FullName = Capstan200, Repo = new GitHubRepo { Name = "capstan" } }, now) == "capstan is awake — its news are toasts again",
            $"the words: {GitHubUpdates.SnoozedNews(news, now)}");
        return Task.CompletedTask;
    }

    // ===== through the made-up GitHub =====

    private static async Task SnoozeFollow200Async(MainWindowViewModel vm, StringBuilder log)
    {
        var (github, fol) = await SnoozeSetup200Async(vm);
        var toasts = Svc<ToastService>();
        var winch = github.FindFollowed(Winch200);
        var capstan = github.FindFollowed(Capstan200);
        var w7 = github.FindFollowedKey(Winch200 + "#7");
        Check(log, winch != null && capstan != null && w7 != null && fol.Rows.Count == 3 && fol.Rows.All(r => !r.IsSnoozed), "three followed, none snoozed");
        if (winch == null || capstan == null || w7 == null) return;
        string Day(DateTime d) => d.ToString("d MMM", CultureInfo.CurrentCulture);

        // a week, from the list's menu
        var week = SnoozeOption200(fol, Winch200, "week");
        Check(log, string.Join(", ", fol.Rows.First(r => r.Follow == winch).SnoozeOptions.Select(o => o.Label)) == "For a week, For a month, For three months, Until its next release",
            "its menu: Snooze → a week, a month, three months, until its next release");
        await ((IAsyncRelayCommand)week!.Pick).ExecuteAsync(null);
        var until = winch.SnoozedUntil ?? default;
        var row = fol.Rows.First(r => r.Follow == winch);
        Check(log, Math.Abs((until - DateTime.Now.AddDays(7)).TotalMinutes) < 2 && row is { IsSnoozed: true } && row.SnoozeText == "until " + Day(until)
                   && toasts.Toasts.Any(t => t.Message == $"winch is snoozed until {Day(until)} — it stays in the list, without toasts")
                   && row.SnoozeOptions[^1] is { Kind: "", Label: "Wake it up" },
            $"snoozed for a week: “Snoozed {row.SnoozeText}” in the list, a toast — and its menu can wake it");

        // a release while it sleeps: quiet
        IssueAnswer200($"/repos/{Winch200}/releases", SnoozeReleases200(Winch200, ("v1.1", 0.1, false), ("v1.0", 30, false)));
        var changes = await github.CheckFollowingAsync(quiet: false, only: Winch200);
        fol.Fill();
        row = fol.Rows.First(r => r.Follow == winch);
        await Until(() => vm.Shell!.FindNav("GitHub")?.Badge == null, 20);
        Check(log, changes.Count == 0 && GitHubUpdates.Unseen(winch).Count == 1 && row is { IsNew: false, IsSnoozed: true } && fol.NewCount == 0 && vm.Shell!.FindNav("GitHub")?.Badge == null
                   && row.SnoozeTip.EndsWith("(1 new while it sleeps)", StringComparison.Ordinal),
            $"a release while it's snoozed: no toast, not counted — the sidebar shows nothing ({row.SnoozeTip})");

        // the time's up: its news count again; the snooze goes at the next check
        winch.SnoozedUntil = DateTime.Now.AddMinutes(-1);
        await github.SaveFollowingAsync();
        await github.CheckFollowingAsync(quiet: true, only: Winch200);
        fol.Fill();
        await Until(() => vm.Shell!.FindNav("GitHub")?.Badge == "1", 30);
        Check(log, winch.SnoozedUntil == null && fol.Rows.First(r => r.Follow == winch) is { IsNew: true, IsSnoozed: false } && fol.NewCount == 1 && vm.Shell!.FindNav("GitHub")?.Badge == "1",
            "the week's up: awake — its news are new again (the sidebar shows 1), and the snooze is gone");
        await github.MarkSeenAsync(winch);

        // till its next release (pre-releases too count as news for it): a pre-release doesn't wake it, a release does
        await github.SetWatchAsync(capstan, GitHubWatch.Prereleases);
        await fol.OpenAsync(Capstan200);
        var d = fol.Selected!;
        Check(log, d is { NotSnoozed: true, SnoozeRealText: "Until its next release" }, "its panel: snooze a week, a month, three months — or until its next release");
        await d.SnoozeCommand.ExecuteAsync("release");
        Check(log, capstan.SnoozedTillRelease && capstan.SnoozedUntil == null && d is { IsSnoozed: true, SnoozeText: "Snoozed until its next release" }
                   && toasts.Toasts.Any(t => t.Message == "capstan is snoozed until its next release — it stays in the list, without toasts"),
            $"snoozed from its panel: “{d.SnoozeText}”");
        IssueAnswer200($"/repos/{Capstan200}/releases", SnoozeReleases200(Capstan200, ("v2.0-rc1", 0.2, true), ("v1.0", 30, false)));
        changes = await github.CheckFollowingAsync(quiet: false, only: Capstan200);
        Check(log, changes.Count == 0 && capstan.SnoozedTillRelease && GitHubUpdates.Unseen(capstan).Count == 1, "a pre-release: still asleep, no toast");
        IssueAnswer200($"/repos/{Capstan200}/releases", SnoozeReleases200(Capstan200, ("v2.0", 0.05, false), ("v2.0-rc1", 0.2, true), ("v1.0", 30, false)));
        changes = await github.CheckFollowingAsync(quiet: false, only: Capstan200);
        Check(log, changes.Count == 1 && changes[0].Text.StartsWith("capstan v2.0 is out", StringComparison.Ordinal) && !capstan.SnoozedTillRelease
                   && toasts.Toasts.Any(t => t.Message == changes[0].Text) && d is { NotSnoozed: true },
            $"its next release wakes it — and is news: “{changes.FirstOrDefault()?.Text}”");

        // an issue till it's closed: a comment doesn't wake it, closing does
        await ((IAsyncRelayCommand)SnoozeOption200(fol, Winch200 + "#7", "release")!.Pick).ExecuteAsync(null);
        Check(log, w7.SnoozedTillRelease && fol.Rows.First(r => r.Follow == w7).SnoozeText == "until it's closed or merged", "an issue, snoozed until it's closed or merged");
        IssueAnswer200($"/repos/{Winch200}/issues/7", Issue200(Winch200, 7, "Winch slips in the rain", "deckhand", 1, Base200.AddMinutes(5)));
        IssueAnswer200($"/repos/{Winch200}/issues/7/comments", Comments200(Winch200, 7, (7001, "net-mender", "Same here, in fog too.", Base200.AddMinutes(5))));
        changes = await github.CheckFollowingAsync(quiet: false, only: Winch200 + "#7");
        Check(log, changes.Count == 0 && w7.SnoozedTillRelease && w7.Issue?.CommentCount == 1, "a comment: still asleep");
        IssueAnswer200($"/repos/{Winch200}/issues/7", Issue200(Winch200, 7, "Winch slips in the rain", "deckhand", 1, Base200.AddMinutes(9), state: "closed", reason: "completed", closedAt: Base200.AddMinutes(9)));
        changes = await github.CheckFollowingAsync(quiet: false, only: Winch200 + "#7");
        Check(log, changes.Count == 1 && !w7.SnoozedTillRelease, $"closed: awake, and news — “{changes.FirstOrDefault()?.Text}”");

        // archived wakes it: nothing more is coming
        await fol.SnoozeAsync(winch, "month");
        IssueAnswer200($"/repos/{Winch200}", AliveRepo200(Winch200, "Go", 40, 10, issues: 0, archived: true));
        winch.RepoCheckedAt = DateTime.Now.AddHours(-13);
        changes = await github.CheckFollowingAsync(quiet: false, only: Winch200);
        Check(log, changes.Count == 1 && changes[0].Text == "winch was archived — it's read-only on GitHub now" && winch.SnoozedUntil == null, "archived: news even while snoozed, and awake");

        // kept, read back; woken from the panel
        await fol.SnoozeAsync(capstan, "quarter");
        await fol.SnoozeAsync(w7, "release");
        await Svc<Data.DataStore>().WaitIdleAsync();
        var json = await Svc<Data.DataStore>().GetSecureAsync("github.following");
        var kept = json == null ? null : JsonSerializer.Deserialize<GitHubFollowing>(json);
        Check(log, kept?.Items.FirstOrDefault(x => x.Key == Capstan200)?.SnoozedUntil is { } q && Math.Abs((q - DateTime.Now.AddMonths(3)).TotalMinutes) < 2
                   && kept.Items.First(x => x.Key == Winch200 + "#7").SnoozedTillRelease, "kept (encrypted)");
        await (Task)typeof(GitHubService).GetMethod("LoadFollowingAsync", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(github, null)!;
        capstan = github.FindFollowed(Capstan200)!;
        Check(log, GitHubUpdates.IsSnoozed(capstan, DateTime.Now) && github.FindFollowedKey(Winch200 + "#7")!.SnoozedTillRelease, "read back: still snoozed");
        fol.Fill();
        await fol.OpenAsync(Capstan200);
        await fol.Selected!.SnoozeCommand.ExecuteAsync("");
        Check(log, !GitHubUpdates.IsSnoozed(capstan, DateTime.Now) && fol.Selected is { NotSnoozed: true } && toasts.Toasts.Any(t => t.Message == "capstan is awake — its news are toasts again"),
            "woken up from its panel");
        fol.Selected = null;
    }

    // ===== the look =====

    private static async Task SnoozeLook200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        var theme = settings.Theme;
        try
        {
            await SplitReset200(vm);
            var (github, fol) = await SnoozeSetup200Async(vm);
            await fol.SnoozeAsync(github.FindFollowed(Capstan200)!, "month");
            await fol.SnoozeAsync(github.FindFollowedKey(Winch200 + "#7")!, "release");
            await fol.OpenAsync(Capstan200);
            await Task.Delay(800);
            Capture(window, Path.Combine(dir, "snooze.png"));
            var view = FindVisuals<GitHubView>(window).FirstOrDefault(x => x.IsVisible);
            var texts = view == null ? [] : FindVisuals<TextBlock>(view).Where(x => x.IsVisible).Select(x => x.Text).ToList();
            var month = GitHubUpdates.SnoozeText(github.FindFollowed(Capstan200)!, DateTime.Now);
            Check(log, texts.Count(t => t == month) == 2 && texts.Contains("Snoozed until it's closed or merged") && texts.Contains("Snooze") && texts.Contains("Wake it up"),
                $"the list's “Snoozed until …” and the panel's snooze line ({texts.Count} texts: {string.Join(" | ", texts.Where(t => t.Contains("nooz", StringComparison.Ordinal) || t.Contains("Wake", StringComparison.Ordinal)))})");
            await fol.OpenAsync(Winch200);
            await Task.Delay(500);
            texts = view == null ? [] : FindVisuals<TextBlock>(view).Where(x => x.IsVisible).Select(x => x.Text).ToList();
            Check(log, texts.Contains("A week") && texts.Contains("Three months") && texts.Contains("Until its next release"), "one not snoozed: the ways to snooze it");
            settings.Theme = "graphite";
            await fol.OpenAsync(Capstan200);
            await Task.Delay(900);
            Capture(window, Path.Combine(dir, "snooze-dark.png"));
            settings.Theme = theme;
            await Task.Delay(400);
            fol.Selected = null;
        }
        finally { settings.Theme = theme; }
    }
}
#endif
