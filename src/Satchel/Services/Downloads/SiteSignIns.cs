using System.IO;

namespace Satchel.Services.Downloads;

/// <summary>
/// 2.0.0 (46): sites that want you signed in (Vimeo, Reddit, Instagram…) read with your browser's sign-in, if you allow it —
/// asked first, once per site; the answer is kept (Videos → Downloads lists them, to forget one). yt-dlp then takes the site's
/// sign-in from that browser (its cookies) each time it reads one of the site's videos; Satchel itself never reads the
/// browser. Apart from Videos' screens: the video catalog uses it too, with a question of its own (<see cref="Ask"/>).
/// </summary>
public sealed class SiteSignIns
{
    /// <summary>A browser yt-dlp can take a sign-in from: its name for yt-dlp ("firefox") and as people write it.</summary>
    public sealed record Browser(string Key, string Name);

    /// <summary>
    /// Which browser to take a site's sign-in from (null: don't — not now). <paramref name="siteName"/> as people write it
    /// ("Vimeo"); the browsers on this PC.
    /// </summary>
    public delegate Task<string?> Ask(string siteName, IReadOnlyList<Browser> browsers);

    private readonly SettingsService _settings;

    public SiteSignIns(SettingsService settings) => _settings = settings;

    /// <summary>Allowed or forgotten.</summary>
    public event Action? Changed;

    /// <summary>The browser a link's site is read with, if you allowed it.</summary>
    public string? BrowserFor(string url) => _settings.Current.SiteSignIns.GetValueOrDefault(SiteOf(url));

    public void Allow(string url, string browser)
    {
        var site = SiteOf(url);
        if (site.Length == 0) return;
        _settings.Current.SiteSignIns = new Dictionary<string, string>(_settings.Current.SiteSignIns) { [site] = browser };
        _settings.ScheduleSave();
        Changed?.Invoke();
    }

    public void Forget(string site)
    {
        if (!_settings.Current.SiteSignIns.ContainsKey(site)) return;
        var kept = new Dictionary<string, string>(_settings.Current.SiteSignIns);
        kept.Remove(site);
        _settings.Current.SiteSignIns = kept;
        _settings.ScheduleSave();
        Changed?.Invoke();
    }

    /// <summary>The sites allowed so far: "vimeo.com", "Vimeo", "Firefox".</summary>
    public IReadOnlyList<(string Site, string Name, string Browser)> All =>
        [.. _settings.Current.SiteSignIns.OrderBy(p => NameOfSite(p.Key), StringComparer.CurrentCultureIgnoreCase).Select(p => (p.Key, NameOfSite(p.Key), NameOf(p.Value)))];

    // ----- what's on this PC, and which site a link is on -----

    /// <summary>yt-dlp's browsers, in the order offered (Firefox first: the others keep their sign-ins locked while open).</summary>
    private static readonly (string Key, string Name, Environment.SpecialFolder Root, string[] Path)[] Known =
    [
        ("firefox", "Firefox", Environment.SpecialFolder.ApplicationData, ["Mozilla", "Firefox", "Profiles"]),
        ("edge", "Edge", Environment.SpecialFolder.LocalApplicationData, ["Microsoft", "Edge", "User Data"]),
        ("chrome", "Chrome", Environment.SpecialFolder.LocalApplicationData, ["Google", "Chrome", "User Data"]),
        ("brave", "Brave", Environment.SpecialFolder.LocalApplicationData, ["BraveSoftware", "Brave-Browser", "User Data"]),
        ("vivaldi", "Vivaldi", Environment.SpecialFolder.LocalApplicationData, ["Vivaldi", "User Data"]),
        ("opera", "Opera", Environment.SpecialFolder.ApplicationData, ["Opera Software", "Opera Stable"]),
    ];

    /// <summary>Tests: the browsers to offer, instead of looking at this PC.</summary>
    internal static Func<IReadOnlyList<Browser>>? InstalledForTest { get; set; }

    /// <summary>The browsers on this PC: those whose profile folder is there (only that it's there — nothing in it is read).</summary>
    public static IReadOnlyList<Browser> Installed()
    {
        if (InstalledForTest is { } test) return test();
        var list = new List<Browser>();
        foreach (var (key, name, root, path) in Known)
        {
            try
            {
                if (Directory.Exists(Path.Combine([Environment.GetFolderPath(root), .. path]))) list.Add(new Browser(key, name));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { }
        }
        return list;
    }

    public static string NameOf(string browser) => Known.FirstOrDefault(k => k.Key == browser).Name ?? browser;

    /// <summary>The site a link is on, as kept: "vimeo.com" (without www. or m.; v.redd.it and redd.it are reddit.com).</summary>
    public static string SiteOf(string url)
    {
        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var u) || u.Host.Length == 0) return "";
        var host = u.Host.ToLowerInvariant();
        foreach (var prefix in new[] { "www.", "m.", "mobile.", "old.", "new." })
            if (host.StartsWith(prefix, StringComparison.Ordinal) && host.Count(c => c == '.') >= 2) host = host[prefix.Length..];
        if (host is "redd.it" || host.EndsWith(".redd.it", StringComparison.Ordinal)) return "reddit.com";
        if (host.EndsWith(".vimeo.com", StringComparison.Ordinal)) return "vimeo.com";
        if (host.EndsWith(".instagram.com", StringComparison.Ordinal)) return "instagram.com";
        return host;
    }

    private static readonly Dictionary<string, string> SiteNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["vimeo.com"] = "Vimeo", ["reddit.com"] = "Reddit", ["instagram.com"] = "Instagram", ["facebook.com"] = "Facebook", ["x.com"] = "X",
        ["twitter.com"] = "X", ["tiktok.com"] = "TikTok", ["bilibili.com"] = "Bilibili", ["dailymotion.com"] = "Dailymotion", ["twitch.tv"] = "Twitch",
        ["patreon.com"] = "Patreon", ["nebula.tv"] = "Nebula"
    };

    /// <summary>"Vimeo" for vimeo.com; another site: its address.</summary>
    public static string NameOfSite(string site) => SiteNames.TryGetValue(site, out var name) ? name : site;

    /// <summary>
    /// yt-dlp's answer says the site wants a sign-in: it suggests passing cookies, or says to log in (YouTube's "not a bot"
    /// check isn't one: YouTube plays in its own player).
    /// </summary>
    public static bool NeedsSignIn(string stderr)
    {
        if (string.IsNullOrWhiteSpace(stderr) || stderr.Contains("not a bot", StringComparison.OrdinalIgnoreCase)) return false;
        return new[]
        {
            "--cookies", "cookies-from-browser", "login required", "log in", "logged in", "logged-in", "sign in", "signed in", "authentication",
            "registered users", "requires an account", "account required", "HTTP Error 401"
        }.Any(m => stderr.Contains(m, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// yt-dlp couldn't take the sign-in from the browser: Chrome and Edge keep it locked (and newer ones encrypted for
    /// themselves) while open.
    /// </summary>
    public static bool BrowserUnreadable(string stderr) => new[]
    {
        "could not copy", "cookie database", "cookies database", "failed to decrypt", "dpapi", "database is locked", "app-bound"
    }.Any(m => stderr.Contains(m, StringComparison.OrdinalIgnoreCase));
}
