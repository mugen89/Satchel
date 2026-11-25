using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Satchel.Models;

namespace Satchel.Services;

/// <summary>A movie or show found online (a search result in the Watching tab).</summary>
public sealed class TitleHit
{
    public string Title { get; set; } = "";
    public WatchKind Kind { get; set; }
    public int Year { get; set; }
    public string Overview { get; set; } = "";
    public string Genres { get; set; } = "";
    public string Network { get; set; } = "";
    /// <summary>The main cast (IMDb lists two or three names).</summary>
    public string People { get; set; } = "";
    public string PosterUrl { get; set; } = "";
    public string ExternalId { get; set; } = "";
    public string ImdbId { get; set; } = "";
    public string Url { get; set; } = "";
    public int Runtime { get; set; }
    /// <summary>Where it was found: "IMDb", "TVmaze", "iTunes" (or two of them).</summary>
    public string Source { get; set; } = "";
}

/// <summary>
/// More places to find movies and shows: IMDb's title suggestions (the list its own search box shows — nearly every film and
/// series, with the year, the main cast and a poster), TVmaze matched by IMDb id (episodes), and Wikidata / Wikipedia matched
/// by IMDb id (genres, running time, a summary). All free and keyless.
/// </summary>
public static partial class MovieLookup
{
    public static string ImdbUrl(string id) => $"https://www.imdb.com/title/{id}/";

    /// <summary>IMDb's suggestions for a search, movies or shows only.</summary>
    public static async Task<List<TitleHit>> SearchImdbAsync(WebService web, string query, bool shows, CancellationToken ct = default)
    {
        var list = new List<TitleHit>();
        var q = query.Trim().ToLowerInvariant();
        if (q.Length < 2) return list;
        var json = await web.GetStringAsync($"https://v3.sg.media-imdb.com/suggestion/x/{Uri.EscapeDataString(q)}.json?includeVideos=0", ct);
        if (json == null) return list;
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("d", out var d) || d.ValueKind != JsonValueKind.Array) return list;
            foreach (var e in d.EnumerateArray())
            {
                var id = Str(e, "id");
                if (!id.StartsWith("tt", StringComparison.Ordinal)) continue; // people, lists
                var qid = Str(e, "qid");
                bool isShow = qid is "tvSeries" or "tvMiniSeries";
                bool isMovie = qid is "movie" or "tvMovie" or "video" or "short" or "tvSpecial";
                if (shows ? !isShow : !isMovie) continue;
                var poster = e.TryGetProperty("i", out var img) && img.ValueKind == JsonValueKind.Object ? Str(img, "imageUrl") : "";
                list.Add(new TitleHit
                {
                    Title = Str(e, "l"),
                    Kind = isShow ? WatchKind.Show : WatchKind.Movie,
                    Year = e.TryGetProperty("y", out var y) && y.TryGetInt32(out var yy) ? yy : 0,
                    People = Str(e, "s"),
                    PosterUrl = poster,
                    ImdbId = id,
                    ExternalId = "imdb:" + id,
                    Url = ImdbUrl(id),
                    Network = qid switch { "tvMiniSeries" => "Mini-series", "tvMovie" => "TV movie", "short" => "Short", "video" => "Video", _ => "" },
                    Source = "IMDb"
                });
            }
        }
        catch (JsonException) { }
        return list;
    }

    /// <summary>A smaller version of an IMDb (Amazon) poster for the result list.</summary>
    public static string SmallPoster(string url) =>
        url.Contains("media-amazon.com", StringComparison.OrdinalIgnoreCase) && url.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase)
            ? AmazonSize().Replace(url, "._V1_QL75_UX180_.jpg")
            : url;

    /// <summary>A bigger one for the poster that's kept.</summary>
    public static string LargePoster(string url) =>
        url.Contains("media-amazon.com", StringComparison.OrdinalIgnoreCase) && url.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase)
            ? AmazonSize().Replace(url, "._V1_QL80_UX600_.jpg")
            : url;

    [GeneratedRegex(@"\._V1_.*\.jpg$", RegexOptions.IgnoreCase)]
    private static partial Regex AmazonSize();

    /// <summary>
    /// The first source's results with IMDb's: the same title (and a year within one) becomes one result that knows its IMDb id;
    /// IMDb's ranking (by popularity) decides the order, results only the first source had come last.
    /// </summary>
    public static List<TitleHit> Merge(IReadOnlyList<TitleHit> primary, IReadOnlyList<TitleHit> imdb)
    {
        var left = primary.ToList();
        var merged = new List<TitleHit>();
        foreach (var hit in imdb)
        {
            var match = left.FirstOrDefault(p => Same(p.Title, hit.Title) && (p.Year == 0 || hit.Year == 0 || Math.Abs(p.Year - hit.Year) <= 1));
            if (match != null)
            {
                left.Remove(match);
                match.ImdbId = hit.ImdbId;
                if (match.Year == 0) match.Year = hit.Year;
                if (match.People.Length == 0) match.People = hit.People;
                if (match.PosterUrl.Length == 0) match.PosterUrl = hit.PosterUrl;
                match.Source = match.Source + " · IMDb";
                merged.Add(match);
            }
            else merged.Add(hit);
        }
        merged.AddRange(left);
        return merged;
    }

    private static bool Same(string a, string b) => Normal(a) == Normal(b);

    private static string Normal(string s) => new(s.ToLowerInvariant().Replace("&", "and").Where(char.IsLetterOrDigit).ToArray());

    /// <summary>A show found on IMDb, matched on TVmaze (which has its episodes). Null when TVmaze doesn't know it.</summary>
    public static async Task<TitleHit?> TvMazeByImdbAsync(WebService web, string imdbId, CancellationToken ct = default)
    {
        var json = await web.GetStringAsync($"https://api.tvmaze.com/lookup/shows?imdb={Uri.EscapeDataString(imdbId)}", ct);
        if (json == null) return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var s = doc.RootElement;
            int id = s.TryGetProperty("id", out var i) && i.TryGetInt32(out var v) ? v : 0;
            if (id == 0) return null;
            var network = s.TryGetProperty("network", out var n) && n.ValueKind == JsonValueKind.Object ? Str(n, "name")
                : s.TryGetProperty("webChannel", out var wc) && wc.ValueKind == JsonValueKind.Object ? Str(wc, "name") : "";
            var poster = s.TryGetProperty("image", out var img) && img.ValueKind == JsonValueKind.Object ? (Str(img, "original").Length > 0 ? Str(img, "original") : Str(img, "medium")) : "";
            return new TitleHit
            {
                Title = Str(s, "name"), Kind = WatchKind.Show, ExternalId = "tvmaze:" + id.ToString(CultureInfo.InvariantCulture), Network = network,
                Overview = FeedService.StripHtml(Str(s, "summary")),
                Genres = s.TryGetProperty("genres", out var g) && g.ValueKind == JsonValueKind.Array ? string.Join(", ", g.EnumerateArray().Select(x => x.GetString()).Take(3)) : "",
                Runtime = s.TryGetProperty("averageRuntime", out var rt) && rt.TryGetInt32(out var r) ? r : 0, PosterUrl = poster, ImdbId = imdbId, Source = "TVmaze"
            };
        }
        catch (JsonException) { return null; }
    }

    /// <summary>
    /// Fills in what a result lacks from open data, matched by its IMDb id: genres and running time from Wikidata, a summary
    /// from the English Wikipedia article.
    /// </summary>
    public static async Task EnrichAsync(WebService web, TitleHit hit, CancellationToken ct = default)
    {
        if (hit.ImdbId.Length == 0) return;
        var sparql = "SELECT ?article ?duration ?genreLabel WHERE { ?item wdt:P345 \"" + hit.ImdbId + "\" . " +
                     "OPTIONAL { ?item wdt:P2047 ?duration . } " +
                     "OPTIONAL { ?article schema:about ?item ; schema:isPartOf <https://en.wikipedia.org/> . } " +
                     "OPTIONAL { ?item wdt:P136 ?genre . ?genre rdfs:label ?genreLabel . FILTER(LANG(?genreLabel) = \"en\") } } LIMIT 30";
        var json = await web.GetStringAsync("https://query.wikidata.org/sparql?format=json&query=" + Uri.EscapeDataString(sparql), ct);
        string article = "";
        if (json != null)
        {
            try
            {
                using var doc = JsonDocument.Parse(json);
                var rows = doc.RootElement.GetProperty("results").GetProperty("bindings").EnumerateArray().ToList();
                var genres = new List<string>();
                foreach (var row in rows)
                {
                    if (article.Length == 0 && row.TryGetProperty("article", out var a)) article = Str(a, "value");
                    if (hit.Runtime == 0 && row.TryGetProperty("duration", out var du) && double.TryParse(Str(du, "value"), NumberStyles.Float, CultureInfo.InvariantCulture, out var minutes) && minutes is > 0 and < 1000)
                        hit.Runtime = (int)Math.Round(minutes);
                    if (row.TryGetProperty("genreLabel", out var gl) && Genre(Str(gl, "value")) is { Length: > 0 } genre && !genres.Contains(genre, StringComparer.OrdinalIgnoreCase))
                        genres.Add(genre);
                }
                if (hit.Genres.Length == 0 && genres.Count > 0) hit.Genres = string.Join(", ", genres.Take(3));
            }
            catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException) { }
        }
        if (hit.Overview.Length > 0 || article.Length == 0) return;
        var page = article.Split("/wiki/", 2) is [_, var title] ? title : "";
        if (page.Length == 0) return;
        var summary = await web.GetStringAsync($"https://en.wikipedia.org/api/rest_v1/page/summary/{page}", ct);
        if (summary == null) return;
        try
        {
            using var doc = JsonDocument.Parse(summary);
            hit.Overview = Str(doc.RootElement, "extract");
            if (hit.PosterUrl.Length == 0 && doc.RootElement.TryGetProperty("originalimage", out var oi)) hit.PosterUrl = Str(oi, "source");
        }
        catch (JsonException) { }
    }

    /// <summary>"comedy film" → "Comedy"; "mockumentary" → "Mockumentary".</summary>
    private static string Genre(string label)
    {
        var g = label.Trim();
        foreach (var suffix in new[] { " film", " television series", " TV series", " series" })
            if (g.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) g = g[..^suffix.Length];
        if (g.Length < 3 || g.Length > 28) return "";
        return char.ToUpperInvariant(g[0]) + g[1..];
    }

    private static string Str(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? WebUtility.HtmlDecode(v.GetString() ?? "") : "";
}
