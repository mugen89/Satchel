using System.Globalization;

namespace Satchel.Services;

/// <summary>2.0.0: snoozing a project you follow — no toasts for a while, or until its next real release; it stays in the list.</summary>
public static partial class GitHubUpdates
{
    /// <summary>Snoozed now: still in the list and still checked, but no toasts, and its news don't count as new (the badge, the widget).</summary>
    public static bool IsSnoozed(GitHubFollow f, DateTime now) => f.SnoozedTillRelease || f.SnoozedUntil is { } until && until > now;

    /// <summary>Its news as they're counted: none while it's snoozed.</summary>
    public static int NewsCount(GitHubFollow f, DateTime now) => IsSnoozed(f, now) ? 0 : Unseen(f).Count;

    public static bool HasNews(GitHubFollow f, DateTime now) => !IsSnoozed(f, now) && IsNew(f);

    /// <summary>"Snoozed until 14 Dec", "Snoozed until its next release", "Snoozed until it's closed or merged" — "" when it isn't.</summary>
    public static string SnoozeText(GitHubFollow f, DateTime now) =>
        f.SnoozedTillRelease ? f.IsIssue ? "Snoozed until it's closed or merged" : "Snoozed until its next release"
        : f.SnoozedUntil is { } until && until > now ? "Snoozed until " + until.ToString(until.Year == now.Year ? "d MMM" : "d MMM yyyy", CultureInfo.CurrentCulture)
        : "";

    /// <summary>The ways to snooze it: a week, a month, three months, or until something real happens.</summary>
    public static IReadOnlyList<(string Kind, string Label)> SnoozeChoices(GitHubFollow f) =>
    [
        ("week", "For a week"),
        ("month", "For a month"),
        ("quarter", "For three months"),
        ("release", f.IsIssue ? "Until it's closed or merged" : "Until its next release")
    ];

    /// <summary>When a snooze of that kind ends ("week", "month", "quarter"); null for "release" and for waking it.</summary>
    public static DateTime? SnoozeEnd(string kind, DateTime now) => kind switch
    {
        "week" => now.AddDays(7),
        "month" => now.AddMonths(1),
        "quarter" => now.AddMonths(3),
        _ => null
    };

    /// <summary>
    /// What ends a snooze till something real happens: a release — not a pre-release, a commit, or a tag (unless it has no
    /// releases, when its tags are its releases); for an issue or a pull request anything but a comment (closed, merged, opened
    /// again, ready for review).
    /// </summary>
    public static bool WakesIt(GitHubFollow f, IEnumerable<GitHubUpdate> fresh) => f.IsIssue
        ? fresh.Any(u => u.Kind != "comment")
        : fresh.Any(u => u.Kind == "release" || u.Kind == "tag" && f.Releases.Count == 0);

    /// <summary>The toast when it's snoozed (or woken up).</summary>
    public static string SnoozedNews(GitHubFollow f, DateTime now) => IsSnoozed(f, now)
        ? $"{f.ShortName} is s{SnoozeText(f, now)[1..]} — it stays in the list, without toasts"
        : $"{f.ShortName} is awake — its news are toasts again";
}

public sealed partial class GitHubService
{
    /// <summary>2.0.0: snoozes it — "week", "month", "quarter" or "release" (until something real happens) — or wakes it ("").</summary>
    public async Task SnoozeAsync(GitHubFollow f, string kind)
    {
        f.SnoozedTillRelease = kind == "release";
        f.SnoozedUntil = GitHubUpdates.SnoozeEnd(kind, DateTime.Now);
        await SaveFollowingAsync();
        RaiseFollowing();
    }
}
