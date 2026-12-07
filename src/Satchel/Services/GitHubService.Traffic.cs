using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Satchel.Services;

/// <summary>2.0.0: a day of a repository's traffic (GitHub's days, in UTC): views and clones, and how many people.</summary>
public sealed class GitHubTrafficDay
{
    public DateTime Date { get; set; }
    public int Views { get; set; }
    public int Visitors { get; set; }
    public int Clones { get; set; }
    public int Cloners { get; set; }
}

/// <summary>
/// 2.0.0: a site visitors came from, or a page of the repository they looked at — GitHub's top ten of the last 14 days, kept:
/// <see cref="Count"/> is the last 14 days as last read (0 once it's out of the top ten), <see cref="Best"/> the most ever read.
/// </summary>
public sealed class GitHubTrafficSource
{
    public string Name { get; set; } = "";
    public string Title { get; set; } = "";
    public int Count { get; set; }
    public int Uniques { get; set; }
    public int Best { get; set; }
    public DateTime FirstSeen { get; set; }
    public DateTime LastSeen { get; set; }
    [JsonIgnore] public bool IsNow => Count > 0;
}

/// <summary>2.0.0: a repository's traffic, kept day by day past GitHub's 14 days.</summary>
public sealed class GitHubTrafficHistory
{
    public DateTime? ReadAt { get; set; }
    /// <summary>GitHub's own count of the last 14 days (there a person counts once, not once a day).</summary>
    public GitHubTraffic? Last14 { get; set; }
    /// <summary>Oldest first.</summary>
    public List<GitHubTrafficDay> Days { get; set; } = [];
    public List<GitHubTrafficSource> Referrers { get; set; } = [];
    public List<GitHubTrafficSource> Paths { get; set; } = [];
    /// <summary>Why it couldn't be read the last time ("" when it was).</summary>
    public string Problem { get; set; } = "";
}

/// <summary>2.0.0: an account's repositories' traffic — kept encrypted on its own, apart from what's fetched.</summary>
public sealed class GitHubTrafficBook
{
    public Dictionary<string, GitHubTrafficHistory> Repos { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>2.0.0: "Who visits your repositories" — GitHub's traffic merged into what's kept, and the words for it.</summary>
public static class GitHubTrafficKeeping
{
    /// <summary>Days kept at most (ten years).</summary>
    public const int MostDays = 3660;
    /// <summary>Sites and pages kept at most, each.</summary>
    public const int MostSources = 60;

    private static string Str(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
    private static int Int(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n) ? n : 0;

    /// <summary>
    /// GitHub's views and clones, day by day, merged in — a day read again is replaced (it was still filling); the 14 days' own
    /// count comes back. Either may be null (not read).
    /// </summary>
    public static GitHubTraffic MergeDays(GitHubTrafficHistory h, string? viewsJson, string? clonesJson)
    {
        var t = h.Last14 ?? new GitHubTraffic();
        var days = h.Days.ToDictionary(d => d.Date.Date);
        void Merge(string? json, string list, bool views)
        {
            if (string.IsNullOrWhiteSpace(json)) return;
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return;
            if (views) { t.Views = Int(root, "count"); t.Visitors = Int(root, "uniques"); }
            else { t.Clones = Int(root, "count"); t.Cloners = Int(root, "uniques"); }
            if (!root.TryGetProperty(list, out var items) || items.ValueKind != JsonValueKind.Array) return;
            foreach (var e in items.EnumerateArray())
            {
                if (!DateTimeOffset.TryParse(Str(e, "timestamp"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at)) continue;
                var u = at.UtcDateTime;
                var date = new DateTime(u.Year, u.Month, u.Day);
                if (!days.TryGetValue(date, out var d)) days[date] = d = new GitHubTrafficDay { Date = date };
                if (views) { d.Views = Int(e, "count"); d.Visitors = Int(e, "uniques"); }
                else { d.Clones = Int(e, "count"); d.Cloners = Int(e, "uniques"); }
            }
        }
        Merge(viewsJson, "views", views: true);
        Merge(clonesJson, "clones", views: false);
        h.Days = days.Values.OrderBy(d => d.Date).TakeLast(MostDays).ToList();
        h.Last14 = t;
        return t;
    }

    /// <summary>GitHub's top referring sites: "github.com", "Google", "news.ycombinator.com".</summary>
    public static List<GitHubTrafficSource> ReadReferrers(string json) => ReadSources(json, "referrer");

    /// <summary>GitHub's most looked-at pages: "/owner/name/blob/main/README.md" and their titles.</summary>
    public static List<GitHubTrafficSource> ReadPaths(string json) => ReadSources(json, "path");

    private static List<GitHubTrafficSource> ReadSources(string json, string nameField)
    {
        var list = new List<GitHubTrafficSource>();
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array) return list;
        foreach (var e in doc.RootElement.EnumerateArray())
        {
            if (e.ValueKind != JsonValueKind.Object) continue;
            var name = Str(e, nameField).Trim();
            if (name.Length == 0) continue;
            list.Add(new GitHubTrafficSource { Name = name, Title = Str(e, "title").Trim(), Count = Int(e, "count"), Uniques = Int(e, "uniques") });
        }
        return list;
    }

    /// <summary>
    /// The top ten read now merged into the ones kept: each one now gets its count (and its best), the ones that dropped out of
    /// the top ten keep their best and when they were last seen, with no count now.
    /// </summary>
    public static void MergeSources(List<GitHubTrafficSource> kept, IEnumerable<GitHubTrafficSource> now, DateTime at, bool caseless)
    {
        var comparer = caseless ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        var read = now.GroupBy(s => s.Name, comparer).Select(g => g.First()).ToList();
        var names = read.Select(s => s.Name).ToHashSet(comparer);
        foreach (var k in kept.Where(k => !names.Contains(k.Name)))
        {
            k.Count = 0;
            k.Uniques = 0;
        }
        foreach (var s in read)
        {
            var k = kept.FirstOrDefault(x => comparer.Equals(x.Name, s.Name));
            if (k == null) kept.Add(k = new GitHubTrafficSource { Name = s.Name, FirstSeen = at });
            if (s.Title.Length > 0) k.Title = s.Title;
            k.Count = s.Count;
            k.Uniques = s.Uniques;
            k.Best = Math.Max(k.Best, s.Count);
            k.LastSeen = at;
        }
        // the most kept: the ones now, then the best of the rest
        if (kept.Count > MostSources)
        {
            var keep = kept.OrderByDescending(k => k.IsNow).ThenByDescending(k => k.LastSeen).ThenByDescending(k => k.Best).Take(MostSources).ToHashSet();
            kept.RemoveAll(k => !keep.Contains(k));
        }
    }

    private static string Day(DateTime d, DateTime now) => d.ToString(d.Year == now.Year ? "d MMM" : "d MMM yyyy", CultureInfo.CurrentCulture);

    /// <summary>"Kept since 3 Oct 2026 — 65 days (GitHub keeps 14)."</summary>
    public static string KeptText(GitHubTrafficHistory h, DateTime now)
    {
        if (h.Days.Count == 0) return h.ReadAt == null ? "" : "No visits kept yet.";
        var first = h.Days[0].Date;
        int days = (int)(h.Days[^1].Date.Date - first.Date).TotalDays + 1;
        return days <= 14 ? $"Kept from {Day(first, now)} — GitHub keeps 14 days; Satchel keeps every day it reads from now on."
            : $"Kept since {Day(first, now)} — {days:#,0} days (GitHub keeps 14).";
    }

    /// <summary>Views (or clones) a day since the first kept — by the week when that's over 13 weeks.</summary>
    public static List<(DateTime Start, int Count, bool Week)> Series(GitHubTrafficHistory h, bool clones, DateTime now)
    {
        var list = new List<(DateTime, int, bool)>();
        if (h.Days.Count == 0) return list;
        var byDay = h.Days.ToDictionary(d => d.Date.Date, d => clones ? d.Clones : d.Views);
        var first = h.Days[0].Date.Date;
        var last = now.Date > h.Days[^1].Date.Date ? now.Date : h.Days[^1].Date.Date;
        if ((last - first).TotalDays < 91)
        {
            for (var d = first; d <= last; d = d.AddDays(1)) list.Add((d, byDay.GetValueOrDefault(d), false));
            return list;
        }
        // weeks from Monday
        var start = first.AddDays(-(((int)first.DayOfWeek + 6) % 7));
        for (var w = start; w <= last; w = w.AddDays(7))
        {
            int sum = 0;
            for (int i = 0; i < 7; i++) sum += byDay.GetValueOrDefault(w.AddDays(i));
            list.Add((w, sum, true));
        }
        return list;
    }

    /// <summary>The busiest day kept (by views).</summary>
    public static GitHubTrafficDay? Busiest(GitHubTrafficHistory h) => h.Days.Where(d => d.Views > 0).OrderByDescending(d => d.Views).ThenByDescending(d => d.Date).FirstOrDefault();

    /// <summary>A referring site's address to open ("github.com" → https://github.com; "Google" isn't one).</summary>
    public static string SiteUrl(string name) => name.Contains('.') && !name.Contains(' ') && !name.Contains('/') ? "https://" + name : "";
}

public sealed partial class GitHubService
{
    private const string TrafficPrefix = "github.traffic:";
    /// <summary>Repositories whose traffic is read in one check at most (four requests each).</summary>
    private const int TrafficPerCheck = 40;
    /// <summary>A repository's traffic is read again after this (GitHub keeps 14 days, so once a day loses nothing).</summary>
    private static readonly TimeSpan TrafficAge = TimeSpan.FromHours(20);

    /// <summary>Each account's repositories' traffic, by login (read with the accounts; nothing stays when Satchel locks).</summary>
    private readonly Dictionary<string, GitHubTrafficBook> _traffic = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Accounts whose traffic was read since it was last saved.</summary>
    private readonly HashSet<string> _trafficUnsaved = new(StringComparer.OrdinalIgnoreCase);

    private static string TrafficKeyOf(string login) => TrafficPrefix + login.ToLowerInvariant();

    /// <summary>2.0.0: its traffic can be read — a repository of the account's own, with the account's own token.</summary>
    internal static bool ReadsTraffic(GitHubAccount account, GitHubRepo r) => account.OwnToken && string.Equals(r.Owner, account.Login, StringComparison.OrdinalIgnoreCase);

    /// <summary>2.0.0: a repository's traffic kept so far (null: none read yet) — in the book of the account it belongs to.</summary>
    public GitHubTrafficHistory? TrafficOf(string fullName)
    {
        var owner = fullName.Split('/')[0];
        lock (_traffic)
        {
            if (_traffic.TryGetValue(owner, out var own) && own.Repos.TryGetValue(fullName, out var h)) return h;
            return _traffic.Values.Select(b => b.Repos.GetValueOrDefault(fullName)).FirstOrDefault(x => x != null);
        }
    }

    private GitHubTrafficBook BookOf(GitHubAccount a)
    {
        lock (_traffic) return _traffic.TryGetValue(a.Login, out var book) ? book : _traffic[a.Login] = new GitHubTrafficBook();
    }

    private async Task<GitHubTrafficBook> ReadTrafficBookAsync(string login)
    {
        try
        {
            var text = await _store.GetSecureAsync(TrafficKeyOf(login));
            var book = string.IsNullOrWhiteSpace(text) ? new GitHubTrafficBook() : JsonSerializer.Deserialize<GitHubTrafficBook>(text, Json) ?? new GitHubTrafficBook();
            book.Repos = new Dictionary<string, GitHubTrafficHistory>(book.Repos ?? [], StringComparer.OrdinalIgnoreCase);
            foreach (var h in book.Repos.Values)
            {
                h.Days ??= [];
                h.Referrers ??= [];
                h.Paths ??= [];
                h.Problem ??= "";
            }
            return book;
        }
        catch (JsonException) { return new GitHubTrafficBook(); }
    }

    private Task SaveTrafficAsync(GitHubAccount a)
    {
        if (!IsListed(a)) return Task.CompletedTask;
        string json;
        lock (_traffic)
        {
            json = JsonSerializer.Serialize(BookOf(a), Json);
            _trafficUnsaved.Remove(a.Login);
        }
        return _store.SetSecureAsync(TrafficKeyOf(a.Login), json);
    }

    /// <summary>
    /// 2.0.0: a repository's traffic read (four requests: views and clones day by day, the top sites and pages) and merged into
    /// what's kept — not saved here. The 14 days' count comes back (null when GitHub didn't show it); <c>Limited</c>: the hour's
    /// limit is used up.
    /// </summary>
    private async Task<(GitHubTraffic? Last14, bool Limited)> ReadTrafficAsync(GitHubAccount account, GitHubRepo r)
    {
        var token = account.Token;
        var path = "/repos/" + r.FullName + "/traffic";
        var now = DateTime.Now;
        var (sv, views, leftV) = await SendAsync(HttpMethod.Get, path + "/views", token);
        if (views == null && IsLimit(sv, leftV)) return (null, true);
        // refused (no push access): its clones would be too
        bool refused = views == null && sv is HttpStatusCode.Forbidden or HttpStatusCode.NotFound;
        var (sc, clones, leftC) = refused ? (sv, null, leftV) : await SendAsync(HttpMethod.Get, path + "/clones", token);
        if (clones == null && !refused && IsLimit(sc, leftC)) return (null, true);
        var book = BookOf(account);
        GitHubTrafficHistory h;
        lock (_traffic)
        {
            h = book.Repos.TryGetValue(r.FullName, out var old) ? old : book.Repos[r.FullName] = new GitHubTrafficHistory();
            _trafficUnsaved.Add(account.Login);
        }
        if (views == null && clones == null)
        {
            h.ReadAt = now;
            h.Problem = sv is HttpStatusCode.Forbidden or HttpStatusCode.NotFound
                ? $"GitHub didn't show its traffic to your token (it answered {(int)sv}) — that takes a token that can push to it (a fine-grained token: Administration, read-only)."
                : sv == 0 ? "Couldn't reach GitHub." : $"GitHub answered {(int)sv}.";
            return (null, false);
        }
        GitHubTraffic t;
        lock (_traffic) t = GitHubTrafficKeeping.MergeDays(h, views, clones);
        var (sr, referrers, leftR) = await SendAsync(HttpMethod.Get, path + "/popular/referrers", token);
        if (referrers != null) lock (_traffic) GitHubTrafficKeeping.MergeSources(h.Referrers, GitHubTrafficKeeping.ReadReferrers(referrers), now, caseless: true);
        else if (IsLimit(sr, leftR)) return (t, true);
        var (sp, paths, leftP) = await SendAsync(HttpMethod.Get, path + "/popular/paths", token);
        if (paths != null) lock (_traffic) GitHubTrafficKeeping.MergeSources(h.Paths, GitHubTrafficKeeping.ReadPaths(paths), now, caseless: false);
        else if (IsLimit(sp, leftP)) return (t, true);
        h.ReadAt = now;
        h.Problem = "";
        return (t, false);

        static bool IsLimit(HttpStatusCode status, int left) => status is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests && left == 0;
    }

    /// <summary>
    /// 2.0.0: the traffic of an account's own repositories (with its own token) that weren't read for 20 hours — most recently
    /// pushed first, at most 40 a check — so every day is kept even for the ones you don't open.
    /// </summary>
    private async Task SweepTrafficAsync(GitHubAccount account, GitHubSnapshot snapshot)
    {
        if (!account.OwnToken) return;
        var now = DateTime.Now;
        var book = BookOf(account);
        GitHubTrafficHistory? Kept(string fullName) { lock (_traffic) return book.Repos.GetValueOrDefault(fullName); }
        var due = snapshot.Repos.Where(r => ReadsTraffic(account, r))
            .Where(r => Kept(r.FullName) is not { ReadAt: { } at } || now - at > TrafficAge)
            .OrderByDescending(r => r.PushedAt ?? DateTime.MinValue)
            .Take(TrafficPerCheck).ToList();
        foreach (var r in due)
            if ((await ReadTrafficAsync(account, r)).Limited) break;
        // what was read here, and with the details of the repositories just read
        bool unsaved;
        lock (_traffic) unsaved = _trafficUnsaved.Contains(account.Login);
        if (unsaved) await SaveTrafficAsync(account);
    }
}
