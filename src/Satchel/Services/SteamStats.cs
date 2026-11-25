using System.Globalization;
using System.Text.Json;
using Satchel.Core;

namespace Satchel.Services;

/// <summary>What Steam says about a game right now.</summary>
public sealed class SteamGameStats
{
    public int AppId { get; init; }
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    /// <summary>Share of positive reviews (0–100), all languages.</summary>
    public int? ReviewPercent { get; init; }
    /// <summary>Steam's own words: "Overwhelmingly Positive", "Mixed"…</summary>
    public string ReviewLabel { get; init; } = "";
    public int ReviewCount { get; init; }
    public int? PlayersNow { get; init; }
    public int? Metacritic { get; init; }
    public string ReleaseDate { get; init; } = "";
    public bool ComingSoon { get; init; }
    public string Developers { get; init; } = "";
    public string Publishers { get; init; } = "";
    public bool IsFree { get; init; }
    public string Price { get; init; } = "";
    public string PriceBefore { get; init; } = "";
    public int Discount { get; init; }
    public IReadOnlyList<string> Genres { get; init; } = [];
    /// <summary>Single-player, Co-op, Steam Deck… (Steam's categories).</summary>
    public IReadOnlyList<string> Features { get; init; } = [];
    public string Platforms { get; init; } = "";
    public int AchievementCount { get; init; }
    public double? RarestAchievement { get; init; }
    public string RarestName { get; init; } = "";
    public double? CommonestAchievement { get; init; }
    /// <summary>Half the achievements are earned by more players than this.</summary>
    public double? MedianAchievement { get; init; }
    public int DlcCount { get; init; }
    public DateTime FetchedAt { get; init; } = DateTime.Now;

    public bool HasReviews => ReviewPercent != null && ReviewCount > 0;
    public string ReviewText => HasReviews ? $"{ReviewLabel} · {ReviewPercent}% of {ReviewCount:#,0}" : "No reviews yet";
    /// <summary>0 good (80 %+), 1 mixed, 2 poor (under 40 %).</summary>
    public int ReviewTone => ReviewPercent is >= 80 ? 0 : ReviewPercent is >= 40 ? 1 : 2;
    public string PlayersText => PlayersNow is { } n ? $"{n:#,0}" : "—";
    public string PriceText => IsFree ? "Free to play" : Price.Length == 0 ? (ComingSoon ? "Not out yet" : "Not sold here") : Discount > 0 ? $"{Price}  (−{Discount}%, was {PriceBefore})" : Price;
    public bool IsOnSale => Discount > 0;
    public string AchievementsText
    {
        get
        {
            if (AchievementCount == 0) return "None";
            var parts = new List<string> { $"{AchievementCount}" };
            if (RarestAchievement is { } r) parts.Add($"rarest {Pct(r)}" + (RarestName.Length > 0 ? $" ({RarestName})" : ""));
            if (MedianAchievement is { } m) parts.Add($"half are earned by more than {Pct(m)}");
            return string.Join(" · ", parts);
        }
    }
    public string MadeByText => string.Join(" · ", new[] { Developers, Publishers != Developers ? Publishers : "" }.Where(s => s.Length > 0));
    public string FetchedText => $"From Steam, {Format.Relative(FetchedAt)}";

    private static string Pct(double v) => v < 1 ? v.ToString("0.0", CultureInfo.CurrentCulture) + "%" : v.ToString("0", CultureInfo.CurrentCulture) + "%";
}

/// <summary>
/// Game numbers from Steam's own public endpoints (no key needed): the store page's details and price, the review summary,
/// how many play right now, and how rare the achievements are. SteamDB has no public API (and asks not to be scraped), so
/// for price history and player charts the Games page links to it instead.
/// </summary>
public sealed class SteamStatsService(WebService web)
{
    private readonly Dictionary<int, SteamGameStats> _cache = [];

    public bool IsAvailable => web.IsAvailable;

    public static string SteamDbUrl(int appId) => $"https://steamdb.info/app/{appId}/";
    public static string StoreUrl(int appId) => $"https://store.steampowered.com/app/{appId}";

    /// <summary>The store region for prices: the country Windows is set to (Bulgaria → euros).</summary>
    private static string Region
    {
        get
        {
            try { return new RegionInfo(App.SystemCulture.Name).TwoLetterISORegionName.ToLowerInvariant(); }
            catch (ArgumentException) { return "us"; }
        }
    }

    /// <summary>The numbers for a game (from the cache for 10 minutes unless <paramref name="refresh"/>). Null when Steam can't be reached.</summary>
    public async Task<SteamGameStats?> GetAsync(int appId, bool refresh = false, CancellationToken ct = default)
    {
        if (appId <= 0) return null;
        if (!refresh && _cache.TryGetValue(appId, out var cached) && DateTime.Now - cached.FetchedAt < TimeSpan.FromMinutes(10)) return cached;
        if (!web.IsAvailable) return _cache.GetValueOrDefault(appId);
        var detailsTask = web.GetStringAsync($"https://store.steampowered.com/api/appdetails?appids={appId}&l=english&cc={Region}", ct);
        // The store page's own review histogram (monthly thumbs up / down) — the review summary endpoint now redirects to the front page.
        var reviewsTask = web.GetStringAsync($"https://store.steampowered.com/appreviewhistogram/{appId}?l=english&review_score_preference=0", ct);
        var playersTask = web.GetStringAsync($"https://api.steampowered.com/ISteamUserStats/GetNumberOfCurrentPlayers/v1/?appid={appId}", ct);
        var achievementsTask = web.GetStringAsync($"https://api.steampowered.com/ISteamUserStats/GetGlobalAchievementPercentagesForApp/v2/?gameid={appId}", ct);
        await Task.WhenAll(detailsTask, reviewsTask, playersTask, achievementsTask);
        var details = detailsTask.Result;
        if (details == null && reviewsTask.Result == null && playersTask.Result == null) return _cache.GetValueOrDefault(appId);
        var stats = Parse(appId, details, reviewsTask.Result, playersTask.Result, achievementsTask.Result);
        _cache[appId] = stats;
        return stats;
    }

    /// <summary>Reads the four answers (any of them may be missing).</summary>
    public static SteamGameStats Parse(int appId, string? details, string? reviews, string? players, string? achievements)
    {
        string name = "", description = "", release = "", developers = "", publishers = "", price = "", before = "", platforms = "";
        bool comingSoon = false, free = false;
        int discount = 0, achievementCount = 0, dlc = 0;
        int? metacritic = null;
        var genres = new List<string>();
        var features = new List<string>();
        if (details != null)
        {
            try
            {
                using var doc = JsonDocument.Parse(details);
                if (doc.RootElement.TryGetProperty(appId.ToString(CultureInfo.InvariantCulture), out var app) && app.TryGetProperty("data", out var d))
                {
                    name = Str(d, "name");
                    description = System.Net.WebUtility.HtmlDecode(Str(d, "short_description"));
                    free = d.TryGetProperty("is_free", out var f) && f.ValueKind == JsonValueKind.True;
                    developers = Join(d, "developers");
                    publishers = Join(d, "publishers");
                    if (d.TryGetProperty("release_date", out var rd))
                    {
                        release = Str(rd, "date");
                        comingSoon = rd.TryGetProperty("coming_soon", out var cs) && cs.ValueKind == JsonValueKind.True;
                    }
                    if (d.TryGetProperty("price_overview", out var p))
                    {
                        price = Str(p, "final_formatted");
                        before = Str(p, "initial_formatted");
                        discount = p.TryGetProperty("discount_percent", out var dp) && dp.TryGetInt32(out var x) ? x : 0;
                    }
                    if (d.TryGetProperty("metacritic", out var mc) && mc.TryGetProperty("score", out var score) && score.TryGetInt32(out var ms)) metacritic = ms;
                    if (d.TryGetProperty("genres", out var g) && g.ValueKind == JsonValueKind.Array)
                        genres.AddRange(g.EnumerateArray().Select(e => Str(e, "description")).Where(s => s.Length > 0));
                    if (d.TryGetProperty("categories", out var c) && c.ValueKind == JsonValueKind.Array)
                        features.AddRange(c.EnumerateArray().Select(e => Str(e, "description")).Where(s => s.Length > 0).Take(8));
                    if (d.TryGetProperty("platforms", out var pl))
                        platforms = string.Join(", ", new[] { ("windows", "Windows"), ("mac", "macOS"), ("linux", "Linux") }
                            .Where(t => pl.TryGetProperty(t.Item1, out var v) && v.ValueKind == JsonValueKind.True).Select(t => t.Item2));
                    if (d.TryGetProperty("achievements", out var ach) && ach.TryGetProperty("total", out var tot) && tot.TryGetInt32(out var at)) achievementCount = at;
                    if (d.TryGetProperty("dlc", out var dl) && dl.ValueKind == JsonValueKind.Array) dlc = dl.GetArrayLength();
                }
            }
            catch (JsonException) { }
        }
        int? percent = null;
        int reviewCount = 0;
        string label = "";
        if (reviews != null)
        {
            try
            {
                using var doc = JsonDocument.Parse(reviews);
                if (doc.RootElement.TryGetProperty("query_summary", out var q))
                {
                    int pos = Int(q, "total_positive"), neg = Int(q, "total_negative");
                    reviewCount = Int(q, "total_reviews");
                    if (reviewCount == 0) reviewCount = pos + neg;
                    if (pos + neg > 0) percent = (int)Math.Round(100.0 * pos / (pos + neg));
                    label = Str(q, "review_score_desc");
                }
                else if (doc.RootElement.TryGetProperty("results", out var res) && res.TryGetProperty("rollups", out var rollups) && rollups.ValueKind == JsonValueKind.Array)
                {
                    long up = 0, down = 0;
                    foreach (var r in rollups.EnumerateArray())
                    {
                        up += Int(r, "recommendations_up");
                        down += Int(r, "recommendations_down");
                    }
                    reviewCount = (int)Math.Min(int.MaxValue, up + down);
                    if (up + down > 0) percent = (int)Math.Round(100.0 * up / (up + down));
                    label = Label(percent ?? 0, reviewCount);
                }
            }
            catch (JsonException) { }
        }
        int? playersNow = null;
        if (players != null)
        {
            try
            {
                using var doc = JsonDocument.Parse(players);
                if (doc.RootElement.TryGetProperty("response", out var r) && r.TryGetProperty("player_count", out var pc) && pc.TryGetInt32(out var n)) playersNow = n;
            }
            catch (JsonException) { }
        }
        double? rarest = null, commonest = null, median = null;
        string rarestName = "";
        if (achievements != null)
        {
            try
            {
                using var doc = JsonDocument.Parse(achievements);
                if (doc.RootElement.TryGetProperty("achievementpercentages", out var ap) && ap.TryGetProperty("achievements", out var list) && list.ValueKind == JsonValueKind.Array)
                {
                    var all = list.EnumerateArray().Select(a => (Name: Str(a, "name"), Percent: Num(a, "percent"))).Where(a => a.Percent != null).Select(a => (a.Name, P: a.Percent!.Value)).ToList();
                    if (all.Count > 0)
                    {
                        var sorted = all.OrderBy(a => a.P).ToList();
                        rarest = sorted[0].P;
                        rarestName = Pretty(sorted[0].Name);
                        commonest = sorted[^1].P;
                        median = sorted[sorted.Count / 2].P;
                        if (achievementCount == 0) achievementCount = all.Count;
                    }
                }
            }
            catch (JsonException) { }
        }
        return new SteamGameStats
        {
            AppId = appId, Name = name, Description = description, ReviewPercent = percent, ReviewLabel = label, ReviewCount = reviewCount, PlayersNow = playersNow,
            Metacritic = metacritic, ReleaseDate = release, ComingSoon = comingSoon, Developers = developers, Publishers = publishers, IsFree = free, Price = price,
            PriceBefore = before, Discount = discount, Genres = genres, Features = features, Platforms = platforms, AchievementCount = achievementCount,
            RarestAchievement = rarest, RarestName = rarestName, CommonestAchievement = commonest, MedianAchievement = median, DlcCount = dlc
        };
    }

    /// <summary>Steam's own words for a review score (the thresholds its store uses).</summary>
    public static string Label(int percent, int count)
    {
        if (count < 10) return count == 1 ? "1 review" : $"{count} reviews";
        return percent switch
        {
            >= 95 when count >= 500 => "Overwhelmingly Positive",
            >= 80 when count >= 50 => "Very Positive",
            >= 80 => "Positive",
            >= 70 => "Mostly Positive",
            >= 40 => "Mixed",
            >= 20 => "Mostly Negative",
            _ when count >= 500 => "Overwhelmingly Negative",
            _ when count >= 50 => "Very Negative",
            _ => "Negative"
        };
    }

    private static string Str(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    private static int Int(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.TryGetInt32(out var n) ? n : 0;

    /// <summary>A number that may come as a number or as text ("64.5").</summary>
    private static double? Num(JsonElement e, string name)
    {
        if (!e.TryGetProperty(name, out var v)) return null;
        if (v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d)) return d;
        if (v.ValueKind == JsonValueKind.String && double.TryParse(v.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var s)) return s;
        return null;
    }

    private static string Join(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array ? string.Join(", ", v.EnumerateArray().Select(x => x.GetString()).Where(s => !string.IsNullOrEmpty(s)).Take(3)) : "";

    /// <summary>"ACH_WIN_100_GAMES" → "Win 100 games" (the public list only has the internal names).</summary>
    public static string Pretty(string apiName)
    {
        var s = apiName.Trim().Replace('.', '_');
        foreach (var prefix in new[] { "NEW_ACHIEVEMENT_", "ACHIEVEMENT_", "ACHIEVE_", "ACH_" })
            if (s.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) { s = s[prefix.Length..]; break; }
        s = s.Replace('_', ' ').Trim();
        if (s.Length == 0 || s.All(ch => char.IsDigit(ch) || ch == ' ')) return "";
        // CamelCase → words
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < s.Length; i++)
        {
            if (i > 0 && char.IsUpper(s[i]) && char.IsLower(s[i - 1])) sb.Append(' ');
            sb.Append(s[i]);
        }
        var text = sb.ToString().ToLowerInvariant();
        return text.Length > 32 ? "" : char.ToUpperInvariant(text[0]) + text[1..];
    }
}
