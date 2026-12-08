#if DEBUG
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Windows;
using Satchel.Services;
using Satchel.Services.Downloads;
using Satchel.ViewModels;
using Satchel.ViewModels.Dialogs;

namespace Satchel;

/// <summary>
/// 2.0.0 (46): videos from more sites without downloading — picture and sound as separate files (DASH: Bilibili, Instagram,
/// some news sites) played together in the player, kept in step; sites that want you signed in read with your browser's
/// sign-in, if you allow it (asked once per site, remembered, forgotten from Videos → Downloads). Nothing goes online: the
/// sites' answers are made up, the browsers are stand-ins (no browser's sign-in is ever read) and the joined playback plays
/// two silent files in a player of its own, muted.
/// </summary>
internal static partial class DebugAutomation
{
    private static OtherSites.Stream? Pick200(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return OtherSites.PickStream(doc.RootElement);
    }

    // ===== which stream: picture and sound apart =====

    private static Task SitesPick200Async(StringBuilder log)
    {
        // as Bilibili sends: pictures (one above 1080p, one HEVC) and sounds, apart
        var bili = Pick200("""
            {"formats":[
             {"format_id":"30016","protocol":"https","ext":"mp4","vcodec":"avc1.64001E","acodec":"none","height":360,"tbr":300,"url":"https://b.example/360.m4s"},
             {"format_id":"30080","protocol":"https","ext":"mp4","vcodec":"avc1.640032","acodec":"none","height":1080,"tbr":2500,"url":"https://b.example/1080-avc.m4s","http_headers":{"Referer":"https://www.bilibili.example/","User-Agent":"x"}},
             {"format_id":"30077","protocol":"https","ext":"mp4","vcodec":"hev1.1.6.L150.90","acodec":"none","height":1080,"tbr":1500,"url":"https://b.example/1080-hevc.m4s"},
             {"format_id":"30120","protocol":"https","ext":"mp4","vcodec":"avc1.640033","acodec":"none","height":2160,"tbr":9000,"url":"https://b.example/2160.m4s"},
             {"format_id":"30216","protocol":"https","ext":"m4a","vcodec":"none","acodec":"mp4a.40.2","abr":64,"url":"https://b.example/a64.m4s"},
             {"format_id":"30280","protocol":"https","ext":"m4a","vcodec":"none","acodec":"mp4a.40.2","abr":192,"url":"https://b.example/a192.m4s"}
            ]}
            """);
        Check(log, bili is { IsJoined: true, IsHls: false, Url: "https://b.example/1080-avc.m4s", AudioUrl: "https://b.example/a192.m4s", Label: "1080p" }
                   && bili.Headers.Count == 1 && bili.Headers["Referer"] == "https://www.bilibili.example/",
            $"picture and sound apart (as Bilibili sends): the best H.264 picture up to 1080p with the best sound, played together; the Referer goes along ({bili?.Url} + {bili?.AudioUrl}, {bili?.Label})");

        // the same height in other codecs: VP9 before AV1, and the better sound codec before a louder number
        var codecs = Pick200("""
            {"formats":[
             {"format_id":"av1","protocol":"https","ext":"mp4","vcodec":"av01.0.08M.08","acodec":"none","height":1080,"url":"https://c.example/av1.mp4"},
             {"format_id":"vp9","protocol":"https","ext":"webm","vcodec":"vp9","acodec":"none","height":1080,"url":"https://c.example/vp9.webm"},
             {"format_id":"avc","protocol":"https","ext":"mp4","vcodec":"avc1.4d401f","acodec":"none","height":720,"url":"https://c.example/avc720.mp4"},
             {"format_id":"opus","protocol":"https","ext":"webm","vcodec":"none","acodec":"opus","abr":128,"url":"https://c.example/opus.webm"},
             {"format_id":"ac3","protocol":"https","ext":"mp4","vcodec":"none","acodec":"ac-3","abr":384,"url":"https://c.example/ac3.mp4"}
            ]}
            """);
        Check(log, codecs is { IsJoined: true, Url: "https://c.example/vp9.webm", AudioUrl: "https://c.example/opus.webm" },
            $"the biggest picture first, then H.264, VP9, AV1; Opus or AAC before other sound ({codecs?.Url} + {codecs?.AudioUrl})");

        // a picture that's only HEVC, beside a smaller H.264 one: the H.264 (not every PC decodes HEVC)
        var hevc = Pick200("""
            {"formats":[
             {"format_id":"h","protocol":"https","ext":"mp4","vcodec":"hvc1.1.6.L120","acodec":"none","height":1080,"url":"https://h.example/hevc.mp4"},
             {"format_id":"a","protocol":"https","ext":"mp4","vcodec":"avc1.4d401e","acodec":"none","height":480,"url":"https://h.example/avc.mp4"},
             {"format_id":"s","protocol":"https","ext":"m4a","vcodec":"none","acodec":"mp4a.40.5","abr":48,"url":"https://h.example/s.m4a"}
            ]}
            """);
        Check(log, hevc is { IsJoined: true, Url: "https://h.example/avc.mp4", Label: "480p" }, $"HEVC last, even when bigger ({hevc?.Url})");

        // cookies of both: the picture's and the sound's, once each
        var cookies = Pick200("""
            {"formats":[
             {"format_id":"v","protocol":"https","ext":"mp4","vcodec":"avc1","acodec":"none","height":720,"url":"https://k.example/v.mp4","cookies":"sess=1; Domain=.k.example; Path=/"},
             {"format_id":"a","protocol":"https","ext":"m4a","vcodec":"none","acodec":"mp4a","abr":128,"url":"https://k.example/a.m4a","cookies":"sess=1; Domain=.k.example; Path=/; edge=2; Domain=.k.example; Path=/"}
            ]}
            """);
        Check(log, cookies is { IsJoined: true } && cookies.Cookies.Count == 2 && cookies.Cookies.Any(c => c.Name == "sess") && cookies.Cookies.Any(c => c.Name == "edge"),
            $"the picture's and the sound's cookies, once each ({string.Join(", ", cookies?.Cookies.Select(c => c.Name) ?? [])})");

        // a picture with no sound anywhere (a screen clip, an animation): it plays as it is
        var silent = Pick200("""{"formats":[{"format_id":"v","protocol":"https","ext":"mp4","vcodec":"avc1","acodec":"none","height":480,"url":"https://g.example/anim.mp4"}]}""");
        Check(log, silent is { IsJoined: false, AudioUrl: null, Url: "https://g.example/anim.mp4" }, $"a picture without any sound plays as it is ({silent?.Url})");

        // what comes first still does: one file with both, then HLS
        var file = Pick200("""
            {"formats":[
             {"format_id":"v","protocol":"https","ext":"mp4","vcodec":"avc1","acodec":"none","height":1080,"url":"https://f.example/v.mp4"},
             {"format_id":"a","protocol":"https","ext":"m4a","vcodec":"none","acodec":"mp4a","url":"https://f.example/a.m4a"},
             {"format_id":"both","protocol":"https","ext":"mp4","vcodec":"avc1","acodec":"mp4a","height":480,"url":"https://f.example/both.mp4"}
            ]}
            """);
        var hls = Pick200("""
            {"formats":[
             {"format_id":"v","protocol":"https","ext":"mp4","vcodec":"avc1","acodec":"none","height":1080,"url":"https://l.example/v.mp4"},
             {"format_id":"a","protocol":"https","ext":"m4a","vcodec":"none","acodec":"mp4a","url":"https://l.example/a.m4a"},
             {"format_id":"hls","protocol":"m3u8_native","ext":"mp4","vcodec":"avc1","acodec":"mp4a","height":720,"url":"https://l.example/720.m3u8","manifest_url":"https://l.example/master.m3u8"}
            ]}
            """);
        Check(log, file is { IsJoined: false, Url: "https://f.example/both.mp4" } && hls is { IsJoined: false, IsHls: true, Url: "https://l.example/master.m3u8" },
            $"one file with both still comes first, then the site's HLS list — the pieces apart only after them ({file?.Url}; {hls?.Url})");

        // pictures only above 1080p, or DASH in segments: not here (the download)
        var big = Pick200("""
            {"formats":[
             {"format_id":"v","protocol":"https","ext":"mp4","vcodec":"avc1","acodec":"none","height":2160,"url":"https://u.example/v.mp4"},
             {"format_id":"a","protocol":"https","ext":"m4a","vcodec":"none","acodec":"mp4a","url":"https://u.example/a.m4a"}
            ]}
            """);
        var segments = Pick200("""{"formats":[{"format_id":"v","protocol":"http_dash_segments","ext":"mp4","vcodec":"avc1","acodec":"none","height":720,"url":"https://d.example/v"},{"format_id":"a","protocol":"http_dash_segments","ext":"m4a","vcodec":"none","acodec":"mp4a","url":"https://d.example/a"}]}""");
        Check(log, big == null && segments == null, "a picture only above 1080p, or DASH in segments: not played this way (and not as sound alone)");
        return Task.CompletedTask;
    }

    // ===== sites that want you signed in =====

    private static async Task SitesSignIn200Async(MainWindowViewModel vm, StringBuilder log)
    {
        var settings = Svc<SettingsService>();
        var signIns = Svc<SiteSignIns>();
        var toasts = Svc<ToastService>();
        var before = new Dictionary<string, string>(settings.Current.SiteSignIns);
        SiteSignIns.Browser firefox = new("firefox", "Firefox"), edge = new("edge", "Edge");
        try
        {
            settings.Current.SiteSignIns = [];
            SiteSignIns.InstalledForTest = () => [firefox, edge];

            // which site a link is on
            var sites = new[]
            {
                ("https://www.vimeo.com/76979871", "vimeo.com"), ("https://player.vimeo.com/video/76979871", "vimeo.com"), ("https://old.reddit.com/r/videos/comments/abc/x/", "reddit.com"),
                ("https://v.redd.it/abc123", "reddit.com"), ("https://www.instagram.com/reel/Cx/", "instagram.com"), ("https://m.facebook.com/watch/?v=1", "facebook.com"),
                ("https://news.example.co.uk/video/1", "news.example.co.uk"), ("not a link", "")
            };
            var wrong = sites.Where(s => SiteSignIns.SiteOf(s.Item1) != s.Item2).Select(s => $"{s.Item1} → {SiteSignIns.SiteOf(s.Item1)}").ToList();
            Check(log, wrong.Count == 0 && SiteSignIns.NameOfSite("vimeo.com") == "Vimeo" && SiteSignIns.NameOfSite("news.example.co.uk") == "news.example.co.uk",
                "the site of a link: without www., m. or old.; player.vimeo.com is Vimeo, v.redd.it is Reddit" + (wrong.Count > 0 ? " — wrong: " + string.Join("; ", wrong) : ""));

            // what yt-dlp says when a site wants a sign-in (and when it isn't that)
            const string instagram = "ERROR: [Instagram] Cx: Requested content is not available, rate-limit reached or login required. Use --cookies, --cookies-from-browser, --username and --password, --netrc-cmd, or --netrc (instagram) to provide account credentials";
            const string vimeo = "ERROR: [vimeo] 76979871: This video is only available for registered users";
            const string locked = "ERROR: Could not copy Chrome cookie database. See  https://github.com/yt-dlp/yt-dlp/issues/7271  for more info";
            Check(log, SiteSignIns.NeedsSignIn(instagram) && SiteSignIns.NeedsSignIn(vimeo) && SiteSignIns.NeedsSignIn("ERROR: [reddit] abc: Account authentication is required")
                       && !SiteSignIns.NeedsSignIn("ERROR: [generic] Unsupported URL: https://x.example/") && !SiteSignIns.NeedsSignIn("ERROR: HTTP Error 404: Not Found")
                       && !SiteSignIns.NeedsSignIn("ERROR: [youtube] abc: Sign in to confirm you’re not a bot") && SiteSignIns.BrowserUnreadable(locked)
                       && SiteSignIns.BrowserUnreadable("ERROR: Failed to decrypt with DPAPI") && !SiteSignIns.BrowserUnreadable(vimeo),
                "yt-dlp's answer: a site that wants a sign-in (Instagram, Vimeo, Reddit) told from other failures — YouTube's bot check isn't one; a browser that wouldn't give it");

            // yt-dlp gets the browser only where it's allowed
            var tools = Svc<VideoDownloadService>().Tools;
            var plain = OtherSites.ArgsForTest(tools, null);
            var signed = OtherSites.ArgsForTest(tools, "firefox").ToList();
            int at = signed.IndexOf("--cookies-from-browser");
            Check(log, !plain.Contains("--cookies-from-browser") && at >= 0 && signed[at + 1] == "firefox",
                $"yt-dlp is told the browser only for a site that's allowed ({string.Join(" ", signed.Skip(Math.Max(0, at)).Take(2))})");

            // asked first — once per site; "Not now" isn't kept
            var asked = new List<(string Site, int Browsers)>();
            string? answer = null;
            SiteSignIns.Ask ask = (site, browsers) => { asked.Add((site, browsers.Count)); return Task.FromResult(answer); };
            var reads = new List<string?>();
            Func<string?, Task<(string? Result, string Error)>> Site(bool wantsSignIn) => browser =>
            {
                reads.Add(browser);
                return Task.FromResult<(string?, string)>(wantsSignIn && browser == null ? (null, OtherSites.SignIn) : ("read with " + (browser ?? "nothing"), ""));
            };
            const string v1 = "https://vimeo.com/76979871", v2 = "https://player.vimeo.com/video/1084537";
            var (r1, e1) = await OtherSites.SignedInAsync(signIns, v1, ask, Site(true));
            Check(log, r1 == null && e1 == OtherSites.SignIn && asked is [("Vimeo", 2)] && reads is [null] && signIns.BrowserFor(v1) == null && settings.Current.SiteSignIns.Count == 0,
                $"a site that wants you signed in asks first: “Vimeo”, the two browsers here — Not now: not read, nothing kept ({asked.Count} question, {reads.Count} read)");
            asked.Clear(); reads.Clear();
            answer = "firefox";
            var (r2, _) = await OtherSites.SignedInAsync(signIns, v1, ask, Site(true));
            Check(log, r2 == "read with firefox" && asked.Count == 1 && reads is [null, "firefox"] && settings.Current.SiteSignIns.GetValueOrDefault("vimeo.com") == "firefox",
                $"asked again next time; allowed: read again with that browser's sign-in, and kept for the site ({r2})");
            asked.Clear(); reads.Clear();
            var (r3, _) = await OtherSites.SignedInAsync(signIns, v2, ask, Site(true));
            Check(log, r3 == "read with firefox" && asked.Count == 0 && reads is ["firefox"], $"another of its videos (player.vimeo.com): read with the sign-in straight away, no question ({r3})");
            asked.Clear(); reads.Clear();
            answer = "edge";
            var (r4, _) = await OtherSites.SignedInAsync(signIns, "https://www.reddit.com/r/videos/comments/abc/x/", ask, Site(true));
            Check(log, r4 == "read with edge" && asked is [("Reddit", 2)] && signIns.BrowserFor("https://v.redd.it/abc") == "edge" && signIns.BrowserFor(v1) == "firefox",
                "each site is asked for itself (Reddit: Edge; Vimeo keeps Firefox)");
            asked.Clear(); reads.Clear();
            var (r5, _) = await OtherSites.SignedInAsync(signIns, "https://archive.example.org/details/film", ask, Site(false));
            Check(log, r5 == "read with nothing" && asked.Count == 0 && reads is [null], "a site that doesn't want a sign-in: read without, never asked");
            asked.Clear(); reads.Clear();
            SiteSignIns.InstalledForTest = () => [];
            var (r6, e6) = await OtherSites.SignedInAsync(signIns, "https://www.instagram.com/reel/Cx/", ask, Site(true));
            SiteSignIns.InstalledForTest = () => [firefox, edge];
            var (r7, e7) = await OtherSites.SignedInAsync(signIns, "https://www.instagram.com/reel/Cx/", null, Site(true));
            Check(log, r6 == null && e6 == OtherSites.SignIn && r7 == null && e7 == OtherSites.SignIn && asked.Count == 0 && signIns.BrowserFor("https://instagram.com/x") == null,
                "no browser here, or nobody to ask (the catalog, say): not asked, it says the site wants a sign-in");

            // what a failure says
            var d1 = OtherSites.DownloadFailure(instagram, null);
            var d2 = OtherSites.DownloadFailure(locked, "chrome");
            var d3 = OtherSites.DownloadFailure(vimeo, "firefox");
            var d4 = OtherSites.DownloadFailure("ERROR: [generic] Unsupported URL: https://x.example/", null);
            Check(log, d1.StartsWith("The site wants you signed in for that video. Play it in Videos once", StringComparison.Ordinal)
                       && d2.StartsWith("Couldn't take the sign-in from Chrome — close Chrome and try again", StringComparison.Ordinal) && d2.EndsWith('.')
                       && d3 == "The site still wants you signed in — sign in to it in Firefox, then try again." && d4 == VideoDownloadService.ErrorText("ERROR: [generic] Unsupported URL: https://x.example/"),
                $"a download's failure says why: “{d1[..Math.Min(60, d1.Length)]}…”, “{d2}”, “{d3}”");

            // Videos → Downloads lists them; ✕ forgets one
            var page = await PageAsync<VideosViewModel>(vm, "Videos", null, 1200);
            Check(log, page.SignIns.Select(l => l.Text).SequenceEqual(["Reddit · Edge", "Vimeo · Firefox"]) && page.HasSignIns,
                $"Videos → Downloads lists the sites read with a sign-in: {string.Join(", ", page.SignIns.Select(l => l.Text))}");
            toasts.Toasts.Clear();
            page.ForgetSignInCommand.Execute(page.SignIns.First(l => l.Name == "Reddit"));
            Check(log, page.SignIns.Select(l => l.Text).SequenceEqual(["Vimeo · Firefox"]) && !settings.Current.SiteSignIns.ContainsKey("reddit.com")
                       && signIns.BrowserFor("https://www.reddit.com/r/x") == null && (LastToastText200() ?? "").StartsWith("Reddit isn't read with your browser's sign-in any more", StringComparison.Ordinal),
                $"✕ forgets one: asked again next time (“{LastToastText200()}”)");

            // the question itself (the window): the browser picked, or Not now
            var dialogs = Svc<DialogService>();
            var askMethod = typeof(VideosViewModel).GetMethod("AskSignInAsync", BindingFlags.NonPublic | BindingFlags.Instance)!;
            VideosViewModel.SignInAnswerForTest = null;
            var shown = (Task<string?>)askMethod.Invoke(page, ["Vimeo", new List<SiteSignIns.Browser> { firefox, edge }])!;
            var dlg = await Dialog1411<SiteSignInDialogViewModel>();
            Check(log, dlg is { Site: "Vimeo", HasChoice: true, Title: "Read Vimeo with your browser's sign-in?" } && dlg.Browser == firefox && dlg.AllowCommand.CanExecute(null),
                $"the question: “{dlg?.Title}” — Firefox first, Edge to pick");
            if (dlg != null)
            {
                dlg.Browser = edge;
                dlg.AllowCommand.Execute(null);
            }
            var picked = await shown;
            var shown2 = (Task<string?>)askMethod.Invoke(page, ["Reddit", new List<SiteSignIns.Browser> { firefox }])!;
            var dlg2 = await Dialog1411<SiteSignInDialogViewModel>();
            bool single = dlg2 is { HasChoice: false, BrowserText: "From Firefox" };
            dlg2?.CancelCommand.Execute(null);
            var notNow = await shown2;
            Check(log, picked == "edge" && single && notNow == null, $"“Use the sign-in” gives the browser picked ({picked}); one browser isn't a choice; Not now gives none");
        }
        finally
        {
            settings.Current.SiteSignIns = before;
            settings.ScheduleSave();
            SiteSignIns.InstalledForTest = null;
            VideosViewModel.SignInAnswerForTest = null;
        }
    }

    // ===== picture and sound played together =====

    private static bool B200(JsonElement? e, string name) => e is { } x && x.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.True;
    private static double N200(JsonElement? e, string name) => e is { } x && x.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.Number ? p.GetDouble() : double.NaN;

    private static async Task<JsonElement?> JoinUntil200(Controls.YouTubePlayer player, Func<JsonElement?, bool> done, int tries)
    {
        JsonElement? st = null;
        for (int i = 0; i < tries; i++)
        {
            st = await Decoded1411(player);
            if (st != null && done(st)) return st;
            await Task.Delay(100);
        }
        return st;
    }

    private static string Join200(JsonElement? s) =>
        $"picture {N200(s, "t"):0.00} s{(B200(s, "paused") ? " paused" : "")}, sound {N200(s, "st"):0.00} s{(B200(s, "sp") ? " paused" : "")}, joined {B200(s, "joined")}";

    private static async Task SitesJoin200Async(string dir, StringBuilder log)
    {
        var folder = Path.Combine(dir, "join");
        Directory.CreateDirectory(folder);
        var picturePath = Path.Combine(folder, "picture.wav");
        File.WriteAllBytes(picturePath, BkWav(40));
        File.WriteAllBytes(Path.Combine(folder, "sound.wav"), BkWav(40));
        // a player of its own (not the music's), in a window on the test's desktop
        var player = new Controls.YouTubePlayer();
        var win = new Window { Title = "Joined playback (test)", Width = 520, Height = 320, Left = 60, Top = 60, Content = player, ShowActivated = false, ShowInTaskbar = false };
        int lastState = -1, error = 0;
        player.StateChanged += (state, _, _) => lastState = state;
        player.ErrorOccurred += code => error = code;
        try
        {
            win.Show();
            if (!await player.EnsureAsync()) { Check(log, false, "the test player didn't start"); return; }
            var core = player.Children.OfType<Microsoft.Web.WebView2.Wpf.WebView2>().FirstOrDefault()?.CoreWebView2;
            if (core != null) core.IsMuted = true;
            Check(log, core?.IsMuted == true, "the test player's browser is muted (and both files are silent)");
            // never anything that could be heard
            if (core?.IsMuted != true) return;

            // the folder's address, given to the page as it opens (as a downloaded video's is)
            player.LoadFile(picturePath, 0, autoplay: false);
            var st = await JoinUntil200(player, s => N200(s, "d") > 39, 100);
            var host = (string)typeof(Controls.YouTubePlayer).GetMethod("FolderHost", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, [folder])!;
            var stream = new OtherSites.Stream($"https://{host}/picture.wav", false, "Test", new Dictionary<string, string>(), []) { AudioUrl = $"https://{host}/sound.wav" };

            // 1. together, from where it was asked
            player.LoadStream(stream, 3);
            st = await JoinUntil200(player, s => B200(s, "joined") && !B200(s, "paused") && !B200(s, "sp") && N200(s, "t") > 3.6 && N200(s, "sa") > 0, 120);
            Check(log, B200(st, "joined") && B200(st, "stream") && !B200(st, "paused") && !B200(st, "sp") && N200(st, "t") >= 3 && Math.Abs(N200(st, "st") - N200(st, "t")) < 0.4 && N200(st, "sa") > 0,
                $"picture and sound play together from 3 s, in step: {Join200(st)}");

            // 2. speed, volume and mute go to the sound too
            player.SetRate(1.5);
            player.SetVolume(40);
            st = await JoinUntil200(player, s => N200(s, "sr") == 1.5 && Math.Abs(N200(s, "sv") - 0.4) < 0.01, 40);
            Check(log, N200(st, "rate") == 1.5 && N200(st, "sr") == 1.5 && Math.Abs(N200(st, "sv") - 0.4) < 0.01, $"speed and volume reach the sound (×{N200(st, "sr")}, {N200(st, "sv"):0.00})");
            player.ToggleMute();
            var muted = await JoinUntil200(player, s => B200(s, "sm"), 30);
            player.ToggleMute();
            st = await JoinUntil200(player, s => !B200(s, "sm"), 30);
            Check(log, B200(muted, "sm") && B200(muted, "vm") && !B200(st, "sm") && !B200(st, "vm"), "mute and back: the sound with the picture's controls");
            player.SetRate(1);

            // 3. a jump takes the sound along; a drift is caught up
            player.Seek(15);
            st = await JoinUntil200(player, s => N200(s, "t") >= 15.2 && !B200(s, "sp") && Math.Abs(N200(s, "st") - N200(s, "t")) < 0.4, 60);
            Check(log, N200(st, "t") >= 15 && !B200(st, "sp") && Math.Abs(N200(st, "st") - N200(st, "t")) < 0.4, $"a jump to 15 s: the sound goes too — {Join200(st)}");
            await player.EvalAsync("au.currentTime = v.currentTime + 2");
            st = await JoinUntil200(player, s => Math.Abs(N200(s, "st") - N200(s, "t")) < 0.4, 40);
            Check(log, Math.Abs(N200(st, "st") - N200(st, "t")) < 0.4, $"the sound 2 s ahead is put back in step — {Join200(st)}");

            // 4. pause and play: both
            player.Pause();
            st = await JoinUntil200(player, s => B200(s, "paused") && B200(s, "sp"), 30);
            Check(log, B200(st, "paused") && B200(st, "sp"), $"pause: both stop — {Join200(st)}");
            player.Play();
            st = await JoinUntil200(player, s => !B200(s, "paused") && !B200(s, "sp"), 30);
            Check(log, !B200(st, "paused") && !B200(st, "sp"), $"play: both go on — {Join200(st)}");

            // 5. the sound waits for more: the picture waits with it (shown as loading), and goes on when it can
            await player.EvalAsync("au.dispatchEvent(new Event('waiting'))");
            st = await JoinUntil200(player, s => B200(s, "paused"), 30);
            await Until(() => lastState == 3, 20);
            bool waited = B200(st, "paused") && lastState == 3;
            await player.EvalAsync("au.dispatchEvent(new Event('canplay'))");
            st = await JoinUntil200(player, s => !B200(s, "paused"), 30);
            await Until(() => lastState == 1, 20);
            Check(log, waited && !B200(st, "paused") && lastState == 1, $"the sound waiting: the picture waits (loading), then both go on — {Join200(st)}");
            // ... and a pause meanwhile stays a pause
            await player.EvalAsync("au.dispatchEvent(new Event('waiting'))");
            await JoinUntil200(player, s => B200(s, "paused"), 30);
            player.Pause();
            await Until(() => lastState == 2, 20);
            await player.EvalAsync("au.dispatchEvent(new Event('canplay'))");
            await Task.Delay(500);
            st = await Decoded1411(player);
            Check(log, B200(st, "paused") && lastState == 2, $"paused while the sound waited: it stays paused — {Join200(st)}");

            // 6. a sound that won't load is the site's video failing (read again, as ever)
            error = 0;
            player.LoadStream(stream with { AudioUrl = $"https://{host}/gone.wav" }, 0);
            await Until(() => error != 0, 60);
            Check(log, error == Controls.YouTubePlayer.StreamErrorCode, $"a sound that won't load: the site's video failed ({error}), so it's read again");

            // 7. opened with the page (not open yet): the sound comes in the address too
            typeof(Controls.YouTubePlayer).GetField("_pageReady", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(player, false);
            player.LoadStream(stream, 6);
            st = await JoinUntil200(player, s => B200(s, "joined") && !B200(s, "paused") && !B200(s, "sp") && N200(s, "t") > 6.3, 120);
            Check(log, B200(st, "joined") && !B200(st, "paused") && !B200(st, "sp") && N200(st, "t") >= 6, $"the page opened with it: joined from 6 s — {Join200(st)}");

            // 8. the next video, a plain file: the sound is let go
            player.LoadFile(picturePath, 1);
            st = await JoinUntil200(player, s => !B200(s, "joined") && !B200(s, "paused"), 80);
            var src = await player.EvalAsync("au.getAttribute('src')");
            Check(log, !B200(st, "joined") && !B200(st, "paused") && src == "null" && B200(st, "sp"), $"a plain file next: only the picture's element plays (the sound's: {src})");
            player.Halt();
        }
        finally
        {
            try { player.Halt(); } catch { }
            win.Close();
        }
    }

    // ===== how it looks =====

    private static async Task SitesLook200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var settings = Svc<SettingsService>();
        var signIns = Svc<SiteSignIns>();
        var before = new Dictionary<string, string>(settings.Current.SiteSignIns);
        var page = await PageAsync<VideosViewModel>(vm, "Videos", null, 1200);
        var section = page.Section;
        try
        {
            settings.Current.SiteSignIns = [];
            signIns.Allow("https://vimeo.com/76979871", "firefox");
            signIns.Allow("https://www.instagram.com/reel/Cx/", "firefox");
            signIns.Allow("https://www.reddit.com/r/videos/", "edge");
            page.Section = "Downloads";
            await Task.Delay(700);
            var chips = FindVisuals<System.Windows.Controls.TextBlock>(window).Where(t => t.IsVisible && t.Text is "Vimeo · Firefox" or "Instagram · Firefox" or "Reddit · Edge").ToList();
            Check(log, chips.Count == 3, $"Videos → Downloads shows the three sites, each with ✕ ({chips.Count} shown)");
            Capture(window, Path.Combine(dir, "videos-signins.png"));

            var shown = Svc<DialogService>().ShowAsync(new SiteSignInDialogViewModel("Vimeo", [new("firefox", "Firefox"), new("edge", "Edge"), new("chrome", "Chrome")]));
            var dlg = await Dialog1411<SiteSignInDialogViewModel>();
            await Task.Delay(500);
            Capture(window, Path.Combine(dir, "site-signin.png"));
            dlg?.CancelCommand.Execute(null);
            Check(log, dlg != null && await shown == null, "the question, as it looks (Not now: nothing)");
        }
        finally
        {
            page.Section = section;
            settings.Current.SiteSignIns = before;
            settings.ScheduleSave();
        }
    }
}
#endif
