using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Satchel.Services;

/// <summary>
/// Every video of a YouTube playlist (a course, an album, a mix you made), in order. The playlist's public page gives the
/// first 100; YouTube's own page then asks for the next 100 with a continuation token, and so does this — to the end of the
/// list. Both page layouts are read: the older "playlistVideoRenderer" and the "lockupViewModel" YouTube uses since 2025.
/// When the page can't be read at all, the playlist's RSS feed gives the newest 15. No account, no API key.
/// </summary>
public static partial class YouTubePlaylists
{
    [GeneratedRegex(@"[?&]list=([A-Za-z0-9_-]{10,})")]
    private static partial Regex ListRegex();

    [GeneratedRegex(@"""INNERTUBE_CLIENT_VERSION""\s*:\s*""([0-9.]+)""")]
    private static partial Regex ClientVersionRegex();

    /// <summary>The most a playlist brings in (YouTube's own limit is 5,000).</summary>
    public const int MaxVideos = 5000;

    public static string? ListId(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return null;
        var m = ListRegex().Match(url);
        if (m.Success) return m.Groups[1].Value;
        var bare = url.Trim();
        return Regex.IsMatch(bare, @"^(PL|UU|OL|FL|RD|LL|WL)[A-Za-z0-9_-]{10,}$") ? bare : null;
    }

    /// <summary>A mix ("RD…") is made up on the fly and never ends: only what the watch page shows can be read.</summary>
    public static bool IsMix(string listId) => listId.StartsWith("RD", StringComparison.Ordinal);

    /// <summary>One video of a playlist: its id, title, channel (name and id) and length in seconds (0 = not known).</summary>
    public sealed record Item(string Id, string Title, string Author, string ChannelId, double Duration);

    /// <summary>A playlist: its title and owner, and its videos in order.</summary>
    public sealed record Playlist(string Title, List<(string Id, string Title)> Videos)
    {
        public List<Item> Items { get; init; } = [];
        public string Owner { get; init; } = "";
        /// <summary>The list was cut at <see cref="MaxVideos"/>, or a page couldn't be read (some videos may be missing).</summary>
        public bool Partial { get; init; }
        /// <summary>Only the RSS feed could be read: the newest 15.</summary>
        public bool FromFeed { get; init; }
    }

    /// <summary>The whole playlist (up to <see cref="MaxVideos"/>). <paramref name="progress"/> gets the count read so far.</summary>
    public static async Task<Playlist?> FetchAsync(WebService web, string listId, CancellationToken ct = default, IProgress<int>? progress = null, int max = MaxVideos)
    {
        var html = await web.GetStringAsync("https://www.youtube.com/playlist?list=" + Uri.EscapeDataString(listId) + "&hl=en", ct);
        if (html != null && InitialData(html) is { } json)
        {
            var page = Read(json);
            var items = new List<Item>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            void Take(IEnumerable<Item> list)
            {
                foreach (var i in list)
                    if (items.Count < max && seen.Add(i.Id)) items.Add(i);
            }
            Take(page.Items);
            progress?.Report(items.Count);
            var version = ClientVersionRegex().Match(html) is { Success: true } v ? v.Groups[1].Value : "2.20251101.01.00";
            var token = page.Continuation;
            bool partial = false;
            int pages = 0;
            while (token != null && items.Count < max && pages++ < 80)
            {
                ct.ThrowIfCancellationRequested();
                var body = JsonSerializer.Serialize(new
                {
                    context = new { client = new { clientName = "WEB", clientVersion = version, hl = "en", gl = "US" } },
                    continuation = token
                });
                var more = await web.PostJsonAsync("https://www.youtube.com/youtubei/v1/browse?prettyPrint=false", body, ct);
                if (more == null) { partial = true; break; }
                Page next;
                try { next = Read(more); }
                catch (JsonException) { partial = true; break; }
                int before = items.Count;
                Take(next.Items);
                progress?.Report(items.Count);
                // A page that adds nothing new would loop forever.
                if (items.Count == before) break;
                token = next.Continuation;
            }
            if (items.Count >= max && token != null) partial = true;
            if (items.Count > 0)
            {
                var title = page.Title.Length > 0 ? page.Title : PageTitle(html);
                return new Playlist(title, items.Select(i => (i.Id, i.Title)).ToList()) { Items = items, Owner = page.Owner, Partial = partial };
            }
        }
        // Fallback: the RSS feed (newest 15).
        var xml = await web.GetStringAsync("https://www.youtube.com/feeds/videos.xml?playlist_id=" + Uri.EscapeDataString(listId), ct);
        if (xml == null) return null;
        try
        {
            XNamespace atom = "http://www.w3.org/2005/Atom", yt = "http://www.youtube.com/xml/schemas/2015";
            var doc = XDocument.Parse(xml);
            var feedTitle = doc.Root?.Element(atom + "title")?.Value ?? "";
            var entries = doc.Root?.Elements(atom + "entry").Select(e => new Item(e.Element(yt + "videoId")?.Value ?? "", e.Element(atom + "title")?.Value ?? "",
                    e.Element(atom + "author")?.Element(atom + "name")?.Value ?? "", e.Element(yt + "channelId")?.Value ?? "", 0))
                .Where(x => x.Id.Length == 11).ToList() ?? [];
            entries.Reverse(); // the feed is newest first; a playlist reads oldest first
            return entries.Count == 0 ? null : new Playlist(feedTitle, entries.Select(i => (i.Id, i.Title)).ToList()) { Items = entries, FromFeed = true, Partial = true };
        }
        catch (System.Xml.XmlException) { return null; }
    }

    /// <summary>What one page (the first, or a continuation) holds.</summary>
    public sealed record Page(List<Item> Items, string? Continuation, string Title, string Owner);

    /// <summary>The ytInitialData JSON of a YouTube page (null when it isn't there).</summary>
    public static string? InitialData(string html)
    {
        var start = html.IndexOf("ytInitialData", StringComparison.Ordinal);
        if (start < 0) return null;
        start = html.IndexOf('{', start);
        if (start < 0) return null;
        var end = html.IndexOf(";</script>", start, StringComparison.Ordinal);
        return end < 0 ? null : html[start..end];
    }

    /// <summary>Reads a page of a playlist (the first page's data or a continuation answer): videos, the next token, the title.</summary>
    public static Page Read(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var items = new List<Item>();
        string? token = null;
        string title = "", owner = "";
        Walk(doc.RootElement, el =>
        {
            if (el.TryGetProperty("playlistVideoRenderer", out var r) && Old(r) is { } old) items.Add(old);
            else if (el.TryGetProperty("lockupViewModel", out var l) && Lockup(l) is { } item) items.Add(item);
            // The token that asks for the next 100 sits in the list's last item: a continuationItemRenderer, or (YouTube's
            // pages since November 2026) a continuationItemViewModel with the command one level deeper.
            foreach (var key in ContinuationKeys)
                if (el.TryGetProperty(key, out var cont) && TokenIn(cont) is { } tok)
                    token = tok;
            if (title.Length == 0 && el.TryGetProperty("playlistMetadataRenderer", out var meta) && meta.TryGetProperty("title", out var mt))
                title = mt.GetString() ?? "";
            if (owner.Length == 0 && el.TryGetProperty("playlistHeaderRenderer", out var header) && header.TryGetProperty("ownerText", out var ot))
                owner = Runs(ot);
        });
        return new Page(items, token, title.Trim(), owner.Trim());
    }

    private static Item? Old(JsonElement r)
    {
        if (!r.TryGetProperty("videoId", out var id) || id.GetString() is not { Length: 11 } vid) return null;
        if (r.TryGetProperty("isPlayable", out var playable) && playable.ValueKind == JsonValueKind.False) return null;
        var title = r.TryGetProperty("title", out var t) ? Runs(t) : "";
        if (IsGone(title)) return null;
        var author = r.TryGetProperty("shortBylineText", out var by) ? Runs(by) : "";
        var channel = r.TryGetProperty("shortBylineText", out var by2) && Find(by2, "browseEndpoint") is { } be && be.TryGetProperty("browseId", out var bid) ? bid.GetString() ?? "" : "";
        double seconds = r.TryGetProperty("lengthSeconds", out var len) && double.TryParse(len.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var s) ? s : 0;
        return new Item(vid, title, author, channel, seconds);
    }

    private static Item? Lockup(JsonElement l)
    {
        if (!l.TryGetProperty("contentId", out var id) || id.GetString() is not { Length: 11 } vid) return null;
        if (l.TryGetProperty("contentType", out var type) && type.GetString() is { } kind && kind != "LOCKUP_CONTENT_TYPE_VIDEO") return null;
        string title = "", author = "", channel = "";
        if (l.TryGetProperty("metadata", out var md) && md.TryGetProperty("lockupMetadataViewModel", out var lm))
        {
            if (lm.TryGetProperty("title", out var t) && t.TryGetProperty("content", out var c)) title = c.GetString() ?? "";
            // The first metadata row is the channel (with a link to it); the next ones are views and age.
            if (Find(lm, "metadataRows") is { ValueKind: JsonValueKind.Array } rows && rows.GetArrayLength() > 0
                && rows[0].TryGetProperty("metadataParts", out var parts) && parts.ValueKind == JsonValueKind.Array && parts.GetArrayLength() > 0
                && parts[0].TryGetProperty("text", out var text))
            {
                if (text.TryGetProperty("content", out var a)) author = a.GetString() ?? "";
                if (Find(text, "browseEndpoint") is { } be && be.TryGetProperty("browseId", out var bid)) channel = bid.GetString() ?? "";
            }
        }
        if (IsGone(title)) return null;
        double seconds = 0;
        if (l.TryGetProperty("contentImage", out var img) && Find(img, "thumbnailBadgeViewModel") is { } badge && badge.TryGetProperty("text", out var bt))
            seconds = Clock(bt.GetString() ?? "");
        return new Item(vid, title, author, channel, seconds);
    }

    /// <summary>"Private video", "Deleted video" and the like: a slot in the list with nothing to play.</summary>
    private static bool IsGone(string title) =>
        title is "[Private video]" or "[Deleted video]" or "Private video" or "Deleted video" or "[Unavailable video]";

    /// <summary>"11:16" or "1:02:03" in seconds (0 for "LIVE", "SHORTS"…).</summary>
    public static double Clock(string text)
    {
        var parts = text.Trim().Split(':');
        if (parts.Length is < 2 or > 3) return 0;
        double total = 0;
        foreach (var p in parts)
        {
            if (!int.TryParse(p, NumberStyles.None, CultureInfo.InvariantCulture, out var n)) return 0;
            total = total * 60 + n;
        }
        return total;
    }

    private static string Runs(JsonElement node)
    {
        if (node.ValueKind != JsonValueKind.Object) return "";
        if (node.TryGetProperty("simpleText", out var s)) return s.GetString() ?? "";
        if (node.TryGetProperty("runs", out var runs) && runs.ValueKind == JsonValueKind.Array)
            return string.Concat(runs.EnumerateArray().Select(x => x.TryGetProperty("text", out var tx) ? tx.GetString() : ""));
        if (node.TryGetProperty("content", out var c)) return c.GetString() ?? "";
        return "";
    }

    /// <summary>The first property with this name anywhere under <paramref name="el"/>.</summary>
    private static readonly string[] ContinuationKeys = ["continuationItemRenderer", "continuationItemViewModel"];

    /// <summary>The first continuation token inside: a "continuationCommand" holding a "token", however deep.</summary>
    private static string? TokenIn(JsonElement el)
    {
        switch (el.ValueKind)
        {
            case JsonValueKind.Object:
                if (el.TryGetProperty("continuationCommand", out var cmd) && cmd.ValueKind == JsonValueKind.Object
                    && cmd.TryGetProperty("token", out var t) && t.ValueKind == JsonValueKind.String && t.GetString() is { Length: > 0 } tok)
                    return tok;
                foreach (var p in el.EnumerateObject())
                    if (TokenIn(p.Value) is { } inner) return inner;
                break;
            case JsonValueKind.Array:
                foreach (var x in el.EnumerateArray())
                    if (TokenIn(x) is { } inner) return inner;
                break;
        }
        return null;
    }

    private static JsonElement? Find(JsonElement el, string name)
    {
        switch (el.ValueKind)
        {
            case JsonValueKind.Object:
                if (el.TryGetProperty(name, out var hit)) return hit;
                foreach (var p in el.EnumerateObject())
                    if (Find(p.Value, name) is { } found) return found;
                break;
            case JsonValueKind.Array:
                foreach (var x in el.EnumerateArray())
                    if (Find(x, name) is { } found) return found;
                break;
        }
        return null;
    }

    private static void Walk(JsonElement el, Action<JsonElement> visit)
    {
        switch (el.ValueKind)
        {
            case JsonValueKind.Object:
                visit(el);
                foreach (var p in el.EnumerateObject()) Walk(p.Value, visit);
                break;
            case JsonValueKind.Array:
                foreach (var x in el.EnumerateArray()) Walk(x, visit);
                break;
        }
    }

    private static string PageTitle(string html)
    {
        var m = Regex.Match(html, @"<meta\s+property=""og:title""\s+content=""([^""]*)""", RegexOptions.IgnoreCase);
        var title = m.Success ? m.Groups[1].Value : Regex.Match(html, @"<title>(.*?)</title>", RegexOptions.Singleline).Groups[1].Value;
        title = WebUtility.HtmlDecode(title).Trim();
        return title.EndsWith(" - YouTube", StringComparison.Ordinal) ? title[..^10] : title;
    }
}
