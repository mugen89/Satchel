using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Satchel.Services.Downloads;

/// <summary>
/// Videos from other sites than YouTube (1.4.9) — Dailymotion, the Internet Archive, Bilibili and the thousand-odd more
/// yt-dlp knows: what a link is (title, who posted it, length, a picture), and a site's playlist as a list. Uses the same
/// yt-dlp as the downloads (Videos → Downloads → Set up). Videos behind a sign-in or copy protection (Netflix, Disney+, paid
/// courses) can't be read — and in November 2026 Vimeo and Reddit want a sign-in for every video (yt-dlp says so, and
/// <see cref="VideoDownloadService"/>'s error text tells the user).
/// </summary>
public static partial class OtherSites
{
    /// <summary>A video's details; <see cref="Stream"/> is how to play it right away (when yt-dlp's answer had its formats).</summary>
    public sealed record Info(string Id, string Site, string Title, string Uploader, double Duration, DateTime? Published, string Thumbnail, string Url, string Description)
    {
        public Stream? Stream { get; init; }
    }

    /// <summary>A cookie the site set for its video (kept only while Satchel runs).</summary>
    public sealed record Cookie(string Name, string Value, string Domain, string Path, bool Secure);

    /// <summary>
    /// How to play another site's video straight away, without downloading it (1.4.11): the address of its video — one
    /// file, or an HLS list the player reads in pieces — with the headers and cookies the site wants. The addresses are
    /// often signed and expire after a while, so they're read again when they get old.
    /// </summary>
    public sealed record Stream(string Url, bool IsHls, string Label, IReadOnlyDictionary<string, string> Headers, IReadOnlyList<Cookie> Cookies)
    {
        public DateTime FetchedAt { get; init; } = DateTime.Now;
        public bool IsFresh => DateTime.Now - FetchedAt < TimeSpan.FromMinutes(20);
        /// <summary>
        /// 2.0.0 (46): the sound, when it comes apart from the picture (DASH: Bilibili, Instagram, some news sites) — the
        /// player plays both, in step. Null: <see cref="Url"/> has the sound (or there's none).
        /// </summary>
        public string? AudioUrl { get; init; }
        public bool IsJoined => AudioUrl != null;
    }

    /// <summary>
    /// 2.0.0 (46): the site wants you signed in, and its browser sign-in isn't allowed (yet): the error
    /// <see cref="ReadAsync"/> and the others give then (see <see cref="SignedInAsync"/>).
    /// </summary>
    public const string SignIn = "signin";

    public sealed record Playlist(string Title, string Uploader, string Site, List<Info> Entries);

    [GeneratedRegex(@"[^A-Za-z0-9_-]+")]
    private static partial Regex Unsafe();

    /// <summary>An id of Satchel's own for a video from a site: "vimeo-76979871" (safe in file names, never a YouTube id).</summary>
    public static string LocalId(string site, string id)
    {
        var s = Unsafe().Replace(site.ToLowerInvariant(), "");
        var i = Unsafe().Replace(id, "-").Trim('-');
        if (i.Length > 40) i = i[..40];
        return $"{(s.Length > 0 ? s : "web")}-{(i.Length > 0 ? i : Guid.NewGuid().ToString("N")[..12])}";
    }

    /// <summary>A link that isn't a web address yt-dlp could read at all.</summary>
    public static bool LooksLikeLink(string text) =>
        Uri.TryCreate(text.Trim(), UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttps || u.Scheme == Uri.UriSchemeHttp);

    private static List<string> Args(DownloadTools tools, string? browser = null)
    {
        var list = new List<string> { "--no-colors", "--encoding", "utf-8", "--no-cache-dir", "--no-warnings" };
        if (tools.Js is { } js) list.AddRange(["--js-runtimes", $"{js.Name}:{js.Path}"]);
        // 2.0.0 (46): the site's sign-in, from the browser you allowed for it
        if (browser is { Length: > 0 }) list.AddRange(["--cookies-from-browser", browser]);
        return list;
    }

    /// <summary>The arguments a read gives yt-dlp (tests: the browser's sign-in only where allowed).</summary>
    internal static IReadOnlyList<string> ArgsForTest(DownloadTools tools, string? browser) => Args(tools, browser);

    /// <summary>
    /// What yt-dlp's failure means: <see cref="SignIn"/> when the site wants a sign-in and none was given; with one, that it
    /// wasn't enough or couldn't be taken from the browser; else its own words.
    /// </summary>
    private static string Failure(string error, string? browser)
    {
        if (browser == null && SiteSignIns.NeedsSignIn(error)) return SignIn;
        if (browser != null && SiteSignIns.BrowserUnreadable(error))
            return $"couldn't take the sign-in from {SiteSignIns.NameOf(browser)} — close {SiteSignIns.NameOf(browser)} and try again; Chrome and Edge lock it while they're open";
        if (browser != null && SiteSignIns.NeedsSignIn(error))
            return $"the site still wants you signed in — sign in to it in {SiteSignIns.NameOf(browser)}, then try again";
        return VideoDownloadService.ErrorText(error);
    }

    /// <summary>Why a download from another site failed, as a sentence.</summary>
    public static string DownloadFailure(string error, string? browser)
    {
        browser = browser is { Length: > 0 } ? browser : null;
        if (browser == null && SiteSignIns.NeedsSignIn(error))
            return "The site wants you signed in for that video. Play it in Videos once: Satchel asks whether to read the site with your browser's sign-in — then download it.";
        // (the sign-in's own trouble, as a sentence; anything else in yt-dlp's words, as ever)
        if (browser != null && (SiteSignIns.BrowserUnreadable(error) || SiteSignIns.NeedsSignIn(error)))
            return Failure(error, browser) is var why && why.Length > 0 ? char.ToUpperInvariant(why[0]) + why[1..] + "." : why;
        return VideoDownloadService.ErrorText(error);
    }

    /// <summary>
    /// 2.0.0 (46): reads a link with the browser sign-in allowed for its site; a site that turns out to want one asks first
    /// (<paramref name="ask"/>: which browser, or not now) and, allowed, is read again — the answer is kept for the site.
    /// </summary>
    public static async Task<(T? Result, string Error)> SignedInAsync<T>(SiteSignIns signIns, string url, SiteSignIns.Ask? ask, Func<string?, Task<(T? Result, string Error)>> read)
        where T : class
    {
        var browser = signIns.BrowserFor(url);
        var (result, error) = await read(browser);
        if (result != null || error != SignIn || ask == null) return (result, error);
        var browsers = SiteSignIns.Installed();
        if (browsers.Count == 0) return (null, error);
        var chosen = await ask(SiteSignIns.NameOfSite(SiteSignIns.SiteOf(url)), browsers);
        if (chosen == null) return (null, error);
        signIns.Allow(url, chosen);
        return await read(chosen);
    }

    /// <summary>One video's details (null: yt-dlp isn't set up, or the site said no — <paramref name="error"/> says why).</summary>
    public static async Task<(Info? Info, string Error)> ReadAsync(DownloadTools tools, string url, CancellationToken ct = default, string? browser = null)
    {
        if (tools.YtDlp is not { } ytdlp) return (null, "tools");
        var (code, output, error) = await DownloadTools.RunAsync(ytdlp, [.. Args(tools, browser), "-J", "--no-playlist", "--skip-download", "--", url.Trim()], TimeSpan.FromMinutes(2), ct);
        if (code != 0 || output.Trim().Length == 0) return (null, Failure(error, browser));
        try
        {
            using var doc = JsonDocument.Parse(output);
            return (ReadInfo(doc.RootElement, url) with { Stream = PickStream(doc.RootElement) }, "");
        }
        catch (JsonException ex) { return (null, "yt-dlp's answer couldn't be read: " + ex.Message); }
    }

    /// <summary>
    /// Where a video is right now, to play it without downloading (null: yt-dlp isn't set up, the site said no, or it only
    /// sends a kind of stream the player can't read — <paramref name="error"/> says which).
    /// </summary>
    public static async Task<(Stream? Stream, string Error)> StreamAsync(DownloadTools tools, string url, CancellationToken ct = default, string? browser = null)
    {
        var (info, error) = await ReadAsync(tools, url, ct, browser);
        if (info == null) return (null, error);
        return info.Stream is { } s ? (s, "") : (null, "it only sends its video in a form the player can't read here");
    }

    /// <summary>Video files the player reads (Theora .ogv and Flash .flv aren't among them).</summary>
    private static readonly HashSet<string> VideoExts = new(StringComparer.OrdinalIgnoreCase) { "mp4", "m4v", "webm", "mov" };
    private static readonly HashSet<string> AudioExts = new(StringComparer.OrdinalIgnoreCase) { "m4a", "mp3", "aac", "opus", "ogg", "oga", "wav", "flac", "webm", "mp4" };

    /// <summary>
    /// The way to play a video from yt-dlp's answer: one file with picture and sound (the easiest to play and to seek; up to
    /// 1080p, H.264 before HEVC, which not every PC decodes), else the site's HLS list (the master one: the player picks
    /// the size and finds the sound), else (2.0.0) picture and sound as separate files (DASH) — the player plays them
    /// together — else sound only (a podcast, a song). A list in pieces only (DASH segments) can't be played this way: null.
    /// </summary>
    public static Stream? PickStream(JsonElement root)
    {
        var formats = new List<JsonElement>();
        if (root.TryGetProperty("formats", out var list) && list.ValueKind == JsonValueKind.Array)
            formats.AddRange(list.EnumerateArray().Where(f => f.ValueKind == JsonValueKind.Object));
        // a single file and no list of formats (a plain video on a page)
        if (formats.Count == 0 && Str(root, "url").StartsWith("http", StringComparison.OrdinalIgnoreCase)) formats.Add(root);
        static bool Http(JsonElement f) => Str(f, "protocol") is "https" or "http" or "" && Str(f, "url").StartsWith("http", StringComparison.OrdinalIgnoreCase);
        static bool Hls(JsonElement f) => Str(f, "protocol") is "m3u8" or "m3u8_native";
        static bool None(string codec) => codec == "none"; // missing = not known, may well be there
        static bool Hevc(JsonElement f) => Str(f, "vcodec") is var c && (c.StartsWith("hev", StringComparison.OrdinalIgnoreCase) || c.StartsWith("hvc", StringComparison.OrdinalIgnoreCase)
                                                                            || c.StartsWith("h265", StringComparison.OrdinalIgnoreCase) || c.StartsWith("bytevc1", StringComparison.OrdinalIgnoreCase));
        static double Height(JsonElement f) => Num(f, "height");

        var file = formats.Where(f => Http(f) && !None(Str(f, "vcodec")) && !None(Str(f, "acodec")) && VideoExts.Contains(Str(f, "ext")) && Height(f) <= 1080)
            .OrderBy(f => Hevc(f) ? 1 : 0).ThenByDescending(Height).ThenByDescending(f => Str(f, "ext") is "mp4" or "m4v" ? 1 : 0).ThenByDescending(f => Num(f, "tbr"))
            .FirstOrDefault();
        if (file.ValueKind == JsonValueKind.Object) return Make(file, Str(file, "url"), false);

        var hls = formats.Where(Hls).OrderByDescending(f => Height(f) <= 1080 ? Height(f) : -1).FirstOrDefault();
        if (hls.ValueKind == JsonValueKind.Object) return Make(hls, Str(hls, "manifest_url") is { Length: > 0 } master ? master : Str(hls, "url"), true);

        // 2.0.0 (46): picture and sound apart (DASH files: Bilibili, Instagram, some news sites) — the best picture up to
        // 1080p (H.264 before VP9 and AV1, HEVC last) and the best sound (AAC or Opus before the rest), played together.
        static int Codec(string c) => c.StartsWith("avc", StringComparison.OrdinalIgnoreCase) ? 0 : c.StartsWith("vp", StringComparison.OrdinalIgnoreCase) ? 1
            : c.StartsWith("av01", StringComparison.OrdinalIgnoreCase) ? 2 : 3;
        var picture = formats.Where(f => Http(f) && Str(f, "vcodec") is { Length: > 0 } vc && !None(vc) && None(Str(f, "acodec")) && VideoExts.Contains(Str(f, "ext")) && Height(f) is > 0 and <= 1080)
            .OrderBy(f => Hevc(f) ? 1 : 0).ThenByDescending(Height).ThenBy(f => Codec(Str(f, "vcodec"))).ThenByDescending(f => Num(f, "tbr"))
            .FirstOrDefault();
        if (picture.ValueKind == JsonValueKind.Object)
        {
            var track = formats.Where(f => Http(f) && None(Str(f, "vcodec")) && Str(f, "acodec") is { Length: > 0 } ac && !None(ac) && AudioExts.Contains(Str(f, "ext")))
                .OrderBy(f => Str(f, "acodec") is var c && (c.StartsWith("mp4a", StringComparison.OrdinalIgnoreCase) || c.StartsWith("opus", StringComparison.OrdinalIgnoreCase)) ? 0 : 1)
                .ThenByDescending(f => Num(f, "abr") > 0 ? Num(f, "abr") : Num(f, "tbr")).FirstOrDefault();
            var joined = Make(picture, Str(picture, "url"), false);
            // a video without sound at all (a clip of a screen, an animation) plays as it is
            if (track.ValueKind != JsonValueKind.Object) return joined;
            var more = ReadCookies(Str(track, "cookies")).Where(c => !joined.Cookies.Any(k => k.Name == c.Name && k.Domain == c.Domain)).ToList();
            return joined with { AudioUrl = Str(track, "url"), Cookies = [.. joined.Cookies, .. more] };
        }

        // Sound only — but only where there's no picture at all (a podcast, a song): a video whose picture can't be played
        // here (only above 1080p, or in pieces) isn't played as sound alone; the download joins them instead.
        if (formats.Any(f => Str(f, "vcodec") is { Length: > 0 } vc && !None(vc) && Height(f) > 0)) return null;
        var sound = formats.Where(f => Http(f) && None(Str(f, "vcodec")) && !None(Str(f, "acodec")) && AudioExts.Contains(Str(f, "ext")))
            .OrderByDescending(f => Num(f, "abr") > 0 ? Num(f, "abr") : Num(f, "tbr")).FirstOrDefault();
        if (sound.ValueKind == JsonValueKind.Object) return Make(sound, Str(sound, "url"), false);
        return null;

        static Stream Make(JsonElement f, string url, bool isHls)
        {
            var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (f.TryGetProperty("http_headers", out var h) && h.ValueKind == JsonValueKind.Object)
                foreach (var p in h.EnumerateObject())
                    // only what the site checks: where the request comes from (the player's own are left as they are)
                    if (p.Name is "Referer" or "Origin" && p.Value.ValueKind == JsonValueKind.String && p.Value.GetString() is { Length: > 0 } v) headers[p.Name] = v;
            var label = Num(f, "height") is > 0 and var height ? $"{height:0}p" : isHls ? "Adaptive" : Str(f, "vcodec") == "none" ? "Sound only" : "";
            return new Stream(url, isHls, label, headers, ReadCookies(Str(f, "cookies")));
        }
    }

    /// <summary>
    /// yt-dlp's cookies for a format: "name=value; Domain=…; Path=/; Secure; Expires=…; name2=value2; …" — each cookie's
    /// name and value first, then its attributes.
    /// </summary>
    public static List<Cookie> ReadCookies(string text)
    {
        var cookies = new List<Cookie>();
        if (string.IsNullOrWhiteSpace(text)) return cookies;
        string? name = null, value = null;
        string domain = "", path = "/";
        bool secure = false;
        void Flush()
        {
            if (name is { Length: > 0 } && value != null && domain.Length > 0) cookies.Add(new Cookie(name, value, domain, path.Length > 0 ? path : "/", secure));
            name = null;
            value = null;
            domain = "";
            path = "/";
            secure = false;
        }
        foreach (var part in text.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            int eq = part.IndexOf('=');
            var key = eq < 0 ? part : part[..eq];
            var val = eq < 0 ? "" : part[(eq + 1)..];
            switch (key.ToLowerInvariant())
            {
                case "domain": domain = val; break;
                case "path": path = val; break;
                case "secure": secure = true; break;
                case "expires" or "max-age" or "samesite" or "httponly" or "version" or "comment": break;
                default:
                    if (eq <= 0) break;
                    Flush();
                    name = key;
                    value = val;
                    break;
            }
        }
        Flush();
        return cookies;
    }

    /// <summary>A site's playlist (a Vimeo showcase, a Dailymotion playlist, a SoundCloud set…), each entry as listed.</summary>
    public static async Task<(Playlist? List, string Error)> ReadPlaylistAsync(DownloadTools tools, string url, CancellationToken ct = default, string? browser = null)
    {
        if (tools.YtDlp is not { } ytdlp) return (null, "tools");
        var (code, output, error) = await DownloadTools.RunAsync(ytdlp, [.. Args(tools, browser), "-J", "--flat-playlist", "--", url.Trim()], TimeSpan.FromMinutes(4), ct);
        if (code != 0 || output.Trim().Length == 0) return (null, Failure(error, browser));
        try
        {
            using var doc = JsonDocument.Parse(output);
            var root = doc.RootElement;
            var site = SiteName(root);
            var entries = new List<Info>();
            if (root.TryGetProperty("entries", out var list) && list.ValueKind == JsonValueKind.Array)
                foreach (var e in list.EnumerateArray())
                    if (e.ValueKind == JsonValueKind.Object && ReadInfo(e, "", site) is { Url.Length: > 0 } info) entries.Add(info);
            return (new Playlist(Str(root, "title"), Str(root, "uploader") is { Length: > 0 } u ? u : Str(root, "channel"), site, entries), "");
        }
        catch (JsonException ex) { return (null, "yt-dlp's answer couldn't be read: " + ex.Message); }
    }

    private static string Str(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
    private static double Num(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : 0;

    /// <summary>The site's own name as yt-dlp knows it ("Vimeo"; "Generic" for a plain video file on a page).</summary>
    private static string SiteName(JsonElement e)
    {
        var key = Str(e, "extractor_key");
        if (key.Length == 0) key = Str(e, "ie_key");
        if (key.Length == 0) key = Str(e, "extractor");
        key = key.Split(':')[0];
        if (key.EndsWith("Playlist", StringComparison.Ordinal) && key.Length > 8) key = key[..^8];
        if (key.EndsWith("Album", StringComparison.Ordinal) && key.Length > 5) key = key[..^5];
        if (key.Length == 0 || key == "Generic") return "Web";
        return Names.TryGetValue(key, out var name) ? name : key;
    }

    /// <summary>yt-dlp's names for a few sites, as people write them (the rest are yt-dlp's own: "Dailymotion", "Rumble"…).</summary>
    private static readonly Dictionary<string, string> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ArchiveOrg"] = "Internet Archive", ["BiliBili"] = "Bilibili", ["TwitchVod"] = "Twitch", ["TwitchClips"] = "Twitch",
        ["TwitchStream"] = "Twitch", ["Twitter"] = "X", ["Soundcloud"] = "SoundCloud", ["SoundcloudSet"] = "SoundCloud",
        ["Youtube"] = "YouTube", ["Vimeo"] = "Vimeo", ["Reddit"] = "Reddit", ["TikTok"] = "TikTok", ["Facebook"] = "Facebook", ["Instagram"] = "Instagram"
    };

    public static Info ReadInfo(JsonElement e, string url, string site = "")
    {
        var s = SiteName(e) is { } own && own != "Web" ? own : site.Length > 0 ? site : "Web";
        var link = Str(e, "webpage_url") is { Length: > 0 } w ? w : Str(e, "url") is { Length: > 0 } u && u.StartsWith("http", StringComparison.Ordinal) ? u : url;
        DateTime? published = null;
        if (Str(e, "upload_date") is { Length: 8 } d && DateTime.TryParseExact(d, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)) published = day;
        else if (Num(e, "timestamp") is > 0 and var ts) published = DateTimeOffset.FromUnixTimeSeconds((long)ts).LocalDateTime;
        var thumb = Str(e, "thumbnail");
        if (thumb.Length == 0 && e.TryGetProperty("thumbnails", out var thumbs) && thumbs.ValueKind == JsonValueKind.Array && thumbs.GetArrayLength() > 0)
            thumb = Str(thumbs[thumbs.GetArrayLength() - 1], "url");
        var uploader = Str(e, "uploader") is { Length: > 0 } up ? up : Str(e, "channel");
        var description = Str(e, "description");
        if (description.Length > 4000) description = description[..4000];
        return new Info(Str(e, "id"), s, Str(e, "title"), uploader, Num(e, "duration"), published, thumb, link, description);
    }
}
