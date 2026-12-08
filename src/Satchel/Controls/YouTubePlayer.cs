using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Satchel.Behaviors;
using Satchel.Services;
using Satchel.ViewModels;

namespace Satchel.Controls;

/// <summary>
/// The embedded YouTube player (IFrame API in WebView2) used by Videos, Music and the board's study panel.
/// It hides itself while in-app dialogs or the command palette are open, because a native window always draws on top ("airspace").
/// </summary>
public sealed class YouTubePlayer : Grid
{
    public const string PageName = "player.html";

    private readonly WebView2 _view = new() { DefaultBackgroundColor = System.Drawing.Color.Black };
    private readonly Border _fallback;
    private readonly TextBlock _fallbackText;
    private bool _ready, _failed, _initializing, _pageReady, _wanted = true, _covered;
    private (string Id, double Start, bool Autoplay, string? File, Services.Downloads.OtherSites.Stream? Stream)? _pending;
    /// <summary>The headers another site's video wants on its requests (its Referer), while it plays.</summary>
    private IReadOnlyDictionary<string, string>? _streamHeaders;
    private bool _headerFilter;
    /// <summary>The virtual host that serves the folder of a downloaded video being played.</summary>
    public const string MediaHost = "satchel.media";
    private double _rate = 1;
    /// <summary>The volume asked for (music); null = whatever the player has (videos).</summary>
    private int? _volume;
    private readonly DialogService _dialogs = App.Services.GetRequiredService<DialogService>();
    private readonly MainWindowViewModel _main = App.Services.GetRequiredService<MainWindowViewModel>();

    public YouTubePlayer()
    {
        // No background: the hidden music player must neither show a box nor swallow clicks.
        Background = null;
        _fallbackText = new TextBlock
        {
            Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Margin = new Thickness(24),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Opacity = 0.85
        };
        _fallback = new Border { Background = Brushes.Black, Child = _fallbackText, Visibility = Visibility.Collapsed };
        Children.Add(_view);
        Children.Add(_fallback);
        Loaded += (_, _) =>
        {
            _dialogs.Dialogs.CollectionChanged += OnOverlaysChanged;
            _main.PropertyChanged += OnMainChanged;
            UpdateVisibility();
        };
        Unloaded += (_, _) =>
        {
            _dialogs.Dialogs.CollectionChanged -= OnOverlaysChanged;
            _main.PropertyChanged -= OnMainChanged;
            if (StopWhenUnloaded) Stop();
        };
    }

    /// <summary>Stop the video when the control leaves the screen (off for the background music player).</summary>
    public bool StopWhenUnloaded { get; set; } = true;

    /// <summary>Hide while dialogs or the palette are open (off for the hidden music player).</summary>
    public bool HideUnderOverlays { get; set; } = true;

    /// <summary>
    /// Background mode (music): when not shown, the player shrinks to a single pixel in the corner instead of being hidden,
    /// because the browser engine won't start media in a hidden page.
    /// </summary>
    public bool KeepAlive { get; set; }

    public bool IsReady => _ready;
    public bool HasFailed => _failed;

    /// <summary>The last YouTube player state (-1 unstarted, 0 ended, 1 playing, 2 paused, 3 buffering, 5 cued).</summary>
    public int State { get; private set; } = -1;

    /// <summary>Playing (or buffering on the way to playing).</summary>
    public bool IsPlaying => State is 1 or 3;

    /// <summary>Playback position (seconds) and duration, about once a second while playing.</summary>
    public event Action<double, double>? TimeChanged;
    /// <summary>YouTube player state (-1 unstarted, 0 ended, 1 playing, 2 paused, 3 buffering, 5 cued), time, duration.</summary>
    public event Action<int, double, double>? StateChanged;
    /// <summary>The player's own full-screen button (or F inside the video) was used: true to enter, false to leave.</summary>
    public event Action<bool>? FullScreenChanged;
    /// <summary>The speed was changed in YouTube's own settings menu.</summary>
    public event Action<double>? RateChanged;
    /// <summary>The volume was changed in YouTube's own controls (1.5.15): 0 – 100, and muted there or not.</summary>
    public event Action<double, bool>? VolumeChanged;
    /// <summary>YouTube error code (2 bad id, 5 HTML5 error, 100 not found, 101/150/152/153 embedding not allowed).</summary>
    public event Action<int>? ErrorOccurred;
    /// <summary>Title and channel of the loaded video (id, title, author).</summary>
    public event Action<string, string, string>? VideoInfo;

    /// <summary>Show or hide the video surface (playback continues when hidden).</summary>
    public bool IsShown
    {
        get => _wanted;
        set
        {
            _wanted = value;
            UpdateVisibility();
        }
    }

    private void OnOverlaysChanged(object? sender, NotifyCollectionChangedEventArgs e) => UpdateVisibility();

    private void OnMainChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainWindowViewModel.Palette)) UpdateVisibility();
    }

    private void UpdateVisibility()
    {
        var window = Window.GetWindow(this);
        _covered = HideUnderOverlays && (_dialogs.Covers(window) || (_main.Palette != null && Core.WindowPlaces.IsMain(window)));
        bool show = _wanted && !_covered && !_failed;
        if (!KeepAlive)
        {
            _view.Visibility = show ? Visibility.Visible : Visibility.Hidden;
            return;
        }
        _view.Visibility = _failed ? Visibility.Hidden : Visibility.Visible;
        if (show)
        {
            _view.Width = _view.Height = double.NaN;
            _view.HorizontalAlignment = HorizontalAlignment.Stretch;
            _view.VerticalAlignment = VerticalAlignment.Stretch;
        }
        else
        {
            _view.Width = _view.Height = 1;
            _view.HorizontalAlignment = HorizontalAlignment.Left;
            _view.VerticalAlignment = VerticalAlignment.Top;
            Margin = new Thickness(0);
        }
    }

    public void Load(string videoId, double start = 0, bool autoplay = true)
    {
        _pending = (videoId, start, autoplay, null, null);
        IsLocal = false;
        IsStream = false;
        _ = LoadCoreAsync();
    }

    /// <summary>
    /// Plays a downloaded video file (an ordinary MP4 / M4A on disk) in the same player: same keys, speed and full screen.
    /// The file's folder is served to the page; a file that has gone missing raises <see cref="ErrorOccurred"/> with
    /// <see cref="FileErrorCode"/>.
    /// </summary>
    public void LoadFile(string path, double start = 0, bool autoplay = true)
    {
        _pending = ("", start, autoplay, path, null);
        IsLocal = true;
        IsStream = false;
        _ = LoadCoreAsync();
    }

    /// <summary>
    /// Plays another site's video straight from the site (1.4.11): one video file, or an HLS list (the browser engine
    /// plays both), in the same player as a downloaded file. The site's cookies are set for this session and its headers
    /// go with the requests; a video that can't be played raises <see cref="ErrorOccurred"/> with
    /// <see cref="StreamErrorCode"/>.
    /// </summary>
    public void LoadStream(Services.Downloads.OtherSites.Stream stream, double start = 0, bool autoplay = true)
    {
        _pending = ("", start, autoplay, null, stream);
        IsLocal = false;
        IsStream = true;
        _ = LoadCoreAsync();
    }

    /// <summary>
    /// 2.0.0: which file it is (its whole path, size and time), in its address: the address is otherwise only its name, and
    /// the browser kept what it had read under it — another folder's "01.mp3" (another audiobook) played the first one.
    /// </summary>
    /// <summary>
    /// 2.0.0: the folders' addresses given to the browser so far, and the ones the page open now can reach: those given
    /// before it opened. One given after can't be reached from it (a second audiobook's files failed to load), so a file
    /// from a new folder opens the page again, with the file.
    /// </summary>
    private readonly HashSet<string> _mappedHosts = new(StringComparer.OrdinalIgnoreCase);
    private HashSet<string> _pageHosts = new(StringComparer.OrdinalIgnoreCase);

    private static string FolderHost(string folder) =>
        "f" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(folder.TrimEnd('\\', '/').ToUpperInvariant())))[..14].ToLowerInvariant()
        + "." + MediaHost;

    /// <summary>One of the addresses files are played from (a folder's own: f….satchel.media).</summary>
    public static bool IsMediaAddress(string uri) =>
        Uri.TryCreate(uri, UriKind.Absolute, out var u) && (u.Host.Equals(MediaHost, StringComparison.OrdinalIgnoreCase) || u.Host.EndsWith("." + MediaHost, StringComparison.OrdinalIgnoreCase));

    private static string FileTag(string file)
    {
        long size = 0, time = 0;
        try
        {
            var info = new System.IO.FileInfo(file);
            if (info.Exists) { size = info.Length; time = info.LastWriteTimeUtc.Ticks; }
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or ArgumentException) { }
        var key = System.Text.Encoding.UTF8.GetBytes($"{file.ToUpperInvariant()}|{size}|{time}");
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(key))[..16].ToLowerInvariant();
    }

    /// <summary>The error code for a downloaded file that couldn't be played (missing, unreadable or not a video).</summary>
    public const int FileErrorCode = 900;

    /// <summary>The error code for another site's video that couldn't be played from the site (1.4.11).</summary>
    public const int StreamErrorCode = 901;

    /// <summary>Playing a downloaded file rather than streaming from YouTube.</summary>
    public bool IsLocal { get; private set; }

    /// <summary>Playing another site's video from the site.</summary>
    public bool IsStream { get; private set; }

    /// <summary>Requests that got a site's headers (tests).</summary>
    public int HeaderedRequests { get; private set; }

    /// <summary>Runs a script in the player page and returns its JSON result (tests).</summary>
    public async Task<string?> EvalAsync(string script)
    {
        if (!_ready || !_pageReady) return null;
        try { return await _view.CoreWebView2.ExecuteScriptAsync(script); }
        catch { return null; }
    }

    private async Task LoadCoreAsync()
    {
        if (!await EnsureAsync()) return;
        if (_pending is not { } p) return;
        _pending = null;
        _fallback.Visibility = Visibility.Collapsed;
        UpdateVisibility();
        var start = ((int)p.Start).ToString(CultureInfo.InvariantCulture);
        var rate = _rate.ToString(CultureInfo.InvariantCulture);
        _streamHeaders = null;
        if (p.Stream is { } stream)
        {
            PrepareStream(stream);
            var js = JsonSerializer.Serialize(stream.Url);
            // 2.0.0 (46): the sound apart (DASH) plays beside the picture, in step
            var sound = stream.AudioUrl is { } audio ? JsonSerializer.Serialize(audio) : "null";
            if (_pageReady) await RunAsync($"setRate({rate}); loadStream({js}, {start}, {(p.Autoplay ? "true" : "false")}, {sound})");
            else _view.CoreWebView2.Navigate($"https://{WebViewEnv.Host}/{PageName}?s={Uri.EscapeDataString(stream.Url)}&t={start}&a={(p.Autoplay ? 1 : 0)}&r={rate}"
                                             + (stream.AudioUrl is { } a ? "&sa=" + Uri.EscapeDataString(a) : ""));
            return;
        }
        if (p.File is { } file)
        {
            string url;
            bool reachable;
            try
            {
                var folder = System.IO.Path.GetDirectoryName(file)!;
                if (!System.IO.Directory.Exists(folder)) throw new System.IO.DirectoryNotFoundException(folder);
                // 2.0.0: each folder has an address of its own (moving one address to another folder didn't take: another
                // audiobook's "01.mp3" played the first book's), and the file's own tag (a file replaced isn't the old one)
                var host = FolderHost(folder);
                if (!_mappedHosts.Contains(host))
                {
                    try { _view.CoreWebView2.ClearVirtualHostNameToFolderMapping(host); } catch { /* nothing mapped yet */ }
                    _view.CoreWebView2.SetVirtualHostNameToFolderMapping(host, folder, CoreWebView2HostResourceAccessKind.Allow);
                    _mappedHosts.Add(host);
                }
                reachable = _pageHosts.Contains(host);
                url = $"https://{host}/" + Uri.EscapeDataString(System.IO.Path.GetFileName(file)) + "?v=" + FileTag(file);
            }
            catch (Exception ex)
            {
                // The folder isn't there any more (drive unplugged, moved).
                App.Log("Player: downloaded file", ex);
                ErrorOccurred?.Invoke(FileErrorCode);
                return;
            }
            var js = JsonSerializer.Serialize(url);
            // 2.0.0: a file starts where it's asked to, to the tenth of a second (an audiobook's chapter or your place)
            var at = Math.Max(0, p.Start).ToString("0.###", CultureInfo.InvariantCulture);
            if (_pageReady && reachable) await RunAsync($"setRate({rate}); loadFile({js}, {at}, {(p.Autoplay ? "true" : "false")})");
            else
            {
                _pageReady = false;
                _view.CoreWebView2.Navigate($"https://{WebViewEnv.Host}/{PageName}?f={Uri.EscapeDataString(url)}&t={at}&a={(p.Autoplay ? 1 : 0)}&r={rate}");
            }
            return;
        }
        if (_pageReady)
        {
            await RunAsync($"setRate({rate}); load('{p.Id}', {start}, {(p.Autoplay ? "true" : "false")})");
            return;
        }
        var volume = _volume is { } vol ? $"&vol={vol}" : "";
        _view.CoreWebView2.Navigate($"https://{WebViewEnv.Host}/{PageName}?v={p.Id}&t={start}&a={(p.Autoplay ? 1 : 0)}&r={rate}{volume}");
    }

    /// <summary>
    /// A stream's cookies go into this session (they end when Satchel closes), and its headers onto the page's media
    /// requests while it plays. Only the page's own requests are looked at (YouTube's frame isn't), and the ad blocker
    /// refuses only real ads among them.
    /// </summary>
    private void PrepareStream(Services.Downloads.OtherSites.Stream stream)
    {
        var core = _view.CoreWebView2;
        foreach (var c in stream.Cookies)
        {
            try
            {
                var cookie = core.CookieManager.CreateCookie(c.Name, c.Value, c.Domain, c.Path);
                cookie.IsSecure = c.Secure;
                core.CookieManager.AddOrUpdateCookie(cookie);
            }
            catch (Exception ex) { App.Log("Player: a site's cookie", ex); }
        }
        if (stream.Headers.Count == 0) return;
        _streamHeaders = stream.Headers;
        if (_headerFilter) return;
        _headerFilter = true;
        try { core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.Media); }
        catch (Exception ex) { App.Log("Player: stream headers", ex); return; }
        core.WebResourceRequested += (_, e) =>
        {
            if (_streamHeaders is not { } headers || e.Response != null) return;
            var uri = e.Request.Uri;
            if (uri.StartsWith($"https://{WebViewEnv.Host}/", StringComparison.OrdinalIgnoreCase) || IsMediaAddress(uri)) return;
            foreach (var (name, value) in headers) e.Request.Headers.SetHeader(name, value);
            HeaderedRequests++;
        };
    }

    public void Play() => _ = RunAsync("play()");
    public void Pause() => _ = RunAsync("pause()");
    /// <summary>Play when paused, pause when playing.</summary>
    public void TogglePlay() => _ = RunAsync("toggle()");
    public void Seek(double seconds) => _ = RunAsync($"seek({seconds.ToString(CultureInfo.InvariantCulture)})");
    /// <summary>Jump forward (positive) or back (negative) by some seconds.</summary>
    public void Skip(double seconds) => _ = RunAsync($"skip({seconds.ToString(CultureInfo.InvariantCulture)})");

    /// <summary>
    /// The volume, 0 – 100. Kept, so it's there from the first second of the first video too (1.5.15): a page that isn't open
    /// yet gets it as it opens — before, the first song played at YouTube's own volume whatever the slider said.
    /// </summary>
    public void SetVolume(double volume)
    {
        _volume = Math.Clamp((int)Math.Round(volume), 0, 100);
        _ = RunAsync($"vol({_volume})");
    }

    public void ToggleMute() => _ = RunAsync("mute()");

    /// <summary>Playback speed (0.25 – 2; up to 3 for an audiobook's file, 2.0.0); kept for the next video too.</summary>
    public void SetRate(double rate)
    {
        _rate = Math.Clamp(rate, 0.25, 3);
        _ = RunAsync($"setRate({_rate.ToString(CultureInfo.InvariantCulture)})");
    }

    /// <summary>Leaves the page's own full screen (when Satchel ends full screen from its side, e.g. with Esc).</summary>
    public void ExitFullScreen() => _ = RunAsync("exitFs()");

    /// <summary>Stops the video but keeps the page (and its media permission) alive.</summary>
    public void Halt() => _ = RunAsync("halt()");

    public void Stop()
    {
        State = -1;
        if (!_ready) return;
        _pageReady = false;
        try { _view.CoreWebView2.Navigate("about:blank"); } catch { /* closing */ }
    }

    private async Task RunAsync(string script)
    {
        if (!_ready || !_pageReady) return;
        try { await _view.CoreWebView2.ExecuteScriptAsync(script); }
        catch { /* page reloading */ }
    }

    public async Task<bool> EnsureAsync()
    {
        if (_ready) return true;
        if (_failed) return false;
        if (_initializing)
        {
            while (_initializing) await Task.Delay(50);
            return _ready;
        }
        _initializing = true;
        try
        {
            await WebViewEnv.WritePageAsync(PageName, PageHtml);
            var env = await WebViewEnv.GetAsync();
            await _view.EnsureCoreWebView2Async(env);
            var core = _view.CoreWebView2;
            WebViewEnv.Configure(core, env);
            core.WebMessageReceived += OnMessage;
            // YouTube's full-screen button only fills the player's own box; the page decides what full screen really means.
            core.ContainsFullScreenElementChanged += (_, _) => FullScreenChanged?.Invoke(core.ContainsFullScreenElement);
            // Anything that tries to leave the player (YouTube logo, end screens) opens in the normal browser.
            core.NewWindowRequested += (_, e) => { e.Handled = true; UiCommands.OpenUrl.Execute(e.Uri); };
            core.NavigationStarting += (_, e) =>
            {
                if (e.Uri.StartsWith($"https://{WebViewEnv.Host}/", StringComparison.OrdinalIgnoreCase) || e.Uri == "about:blank")
                {
                    // 2.0.0: the page opening reaches the folders given so far
                    _pageHosts = new HashSet<string>(_mappedHosts, StringComparer.OrdinalIgnoreCase);
                    return;
                }
                e.Cancel = true;
                UiCommands.OpenUrl.Execute(e.Uri);
            };
            _ready = true;
            return true;
        }
        catch (WebView2RuntimeNotFoundException)
        {
            Fail("The in-app player needs Microsoft Edge WebView2 (built into Windows 11).");
            return false;
        }
        catch (Exception ex)
        {
            App.Log("YouTube player", ex);
            Fail("The in-app player couldn't start on this PC.");
            return false;
        }
        finally
        {
            _initializing = false;
        }
    }

    private void Fail(string message)
    {
        _failed = true;
        ShowMessage(message);
    }

    public void ShowMessage(string message)
    {
        _fallbackText.Text = message;
        _fallback.Visibility = Visibility.Visible;
        _view.Visibility = Visibility.Hidden;
    }

    private void OnMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        try
        {
            using var doc = JsonDocument.Parse(e.WebMessageAsJson);
            var root = doc.RootElement;
            var type = root.TryGetProperty("type", out var t) ? t.GetString() : null;
            double Num(string name) => root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : 0;
            string Str(string name) => root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
            switch (type)
            {
                case "page":
                    _pageReady = true;
                    // set while the page was still opening
                    if (_volume is { } volume) _ = RunAsync($"vol({volume})");
                    break;
                case "volume":
                    _volume = (int)Num("volume");
                    VolumeChanged?.Invoke(Num("volume"), root.TryGetProperty("muted", out var muted) && muted.ValueKind == JsonValueKind.True);
                    break;
                case "ready":
                    _pageReady = true;
                    TimeChanged?.Invoke(Num("time"), Num("duration"));
                    break;
                case "time":
                    TimeChanged?.Invoke(Num("time"), Num("duration"));
                    break;
                case "state":
                    State = (int)Num("state");
                    StateChanged?.Invoke(State, Num("time"), Num("duration"));
                    break;
                case "rate":
                    if (Num("rate") is > 0 and var r && Math.Abs(r - _rate) > 0.001)
                    {
                        _rate = r;
                        RateChanged?.Invoke(r);
                    }
                    break;
                case "info":
                    VideoInfo?.Invoke(Str("id"), Str("title"), Str("author"));
                    break;
                case "error":
                    ErrorOccurred?.Invoke((int)Num("code"));
                    break;
            }
        }
        catch (JsonException) { }
    }

    public static string ErrorText(int code) => code is 101 or 150 or 152 or 153
        ? "The owner of this video doesn't allow playing it inside other apps."
        : code is 100 ? "This video isn't available any more."
        : code == FileErrorCode ? "The downloaded file couldn't be played — it was moved, deleted, or its drive isn't connected."
        : code == StreamErrorCode ? "The site's video couldn't be played here — download it to watch it in Satchel, or open it on the site."
        : "This video can't be played here.";

    private const string PageHtml = """
<!doctype html>
<html><head><meta charset="utf-8"><meta name="referrer" content="strict-origin-when-cross-origin">
<style>html,body{margin:0;height:100%;background:#000;overflow:hidden}#p,#v{position:absolute;inset:0;width:100%;height:100%}#v{display:none;background:#000;outline:none}</style></head>
<body><div id="p"></div><video id="v" controls playsinline preload="auto"></video><audio id="au" preload="auto"></audio>
<script>
const q = new URLSearchParams(location.search);
let player = null, ready = false, pending = null, lastId = '', rate = parseFloat(q.get('r') || '1') || 1;
// "yt" streams through YouTube's player; "file" plays a downloaded file — or another site's video straight from the site
// (a file or an HLS list) — in the <video> element.
let mode = q.get('f') || q.get('s') ? 'file' : 'yt';
let errCode = q.get('s') ? 901 : 900;
const v = document.getElementById('v');
// The volume asked for (-1: the player's own, for videos). Set again once a video plays: YouTube starts with the volume it remembers.
let volume = parseInt(q.get('vol') || '-1'), volAt = 0, volDue = true, volSeen = '', mutedSeen = false;
function applyVolume(){
  if (volume < 0 || !ready || !player || !player.setVolume) return;
  volAt = Date.now();
  try { player.setVolume(volume); if (volume > 0) player.unMute(); } catch (e) {}
}
// Changed in YouTube's own controls: told to Satchel, once it's the same twice in a row (and not right after a change from here).
function watchVolume(){
  if (volume < 0 || mode !== 'yt' || !ready || !player.getVolume || Date.now() - volAt < 3000) return;
  try {
    const x = Math.round(player.getVolume()), m = !!player.isMuted(), now = x + ':' + m;
    if (x === volume && m === mutedSeen) { volSeen = ''; return; }
    if (volSeen !== now) { volSeen = now; return; }
    volSeen = ''; volume = x; mutedSeen = m;
    post({ type: 'volume', volume: x, muted: m });
  } catch (e) {}
}
// YouTube's player wants to know which page it's in; another site's video server is told nothing (some refuse strangers).
function refPolicy(p){ const m = document.querySelector('meta[name=referrer]'); if (m && m.content !== p) m.content = p; }
function post(m){ try { chrome.webview.postMessage(m); } catch(e){} }
function t(){ if (mode === 'file') return v.currentTime || 0; try { return player.getCurrentTime() || 0; } catch(e){ return 0; } }
function d(){ if (mode === 'file') return isFinite(v.duration) ? v.duration : 0; try { return player.getDuration() || 0; } catch(e){ return 0; } }
function info(){
  try { const vd = player.getVideoData(); if (vd && vd.video_id) { lastId = vd.video_id; post({ type: 'info', id: vd.video_id, title: vd.title || '', author: vd.author || '' }); } } catch(e){}
}
function show(which){
  mode = which;
  document.getElementById('p').style.visibility = which === 'yt' ? 'visible' : 'hidden';
  v.style.display = which === 'file' ? 'block' : 'none';
  if (which === 'yt') { unjoin(); try { v.pause(); v.removeAttribute('src'); v.load(); } catch(e){} }
  else if (ready && player) { try { player.stopVideo(); } catch(e){} }
}
// 2.0.0 (46): a site's picture and sound as separate files (DASH): the sound plays in its own element, kept in step with
// the picture — it starts, stops, jumps and changes speed with it, takes its volume and mute (the picture has no sound of
// its own, so its controls work as ever), and the picture waits while the sound catches up.
const au = document.getElementById('au');
let joined = false, held = false;
function unjoin(){ if (!joined) return; joined = false; held = false; try { au.pause(); au.removeAttribute('src'); au.load(); } catch(e){} }
v.addEventListener('volumechange', () => { if (joined) { au.volume = v.volume; au.muted = v.muted; } });
function inStep(force){ if (joined && (force || Math.abs(au.currentTime - v.currentTime) > 0.3)) { try { au.currentTime = v.currentTime; } catch(e){} } }
function sound(){ if (!joined) return; inStep(false); if (au.paused) { const p = au.play(); if (p && p.catch) p.catch(() => {}); } }
v.addEventListener('play', sound);
v.addEventListener('playing', sound);
v.addEventListener('pause', () => { if (joined && !held) au.pause(); });
v.addEventListener('waiting', () => { if (joined) au.pause(); });
v.addEventListener('ended', () => { if (joined) au.pause(); });
v.addEventListener('seeking', () => inStep(true));
v.addEventListener('ratechange', () => { if (joined) au.playbackRate = v.playbackRate; });
v.addEventListener('timeupdate', () => { if (joined && !v.paused) inStep(false); });
au.addEventListener('waiting', () => { if (joined && !v.paused) { held = true; v.pause(); } });
au.addEventListener('canplay', () => { if (joined && held) { held = false; const p = v.play(); if (p && p.catch) p.catch(() => {}); } });
au.addEventListener('error', () => { if (joined && au.getAttribute('src')) post({ type: 'error', code: errCode }); });
// The file player reports in the YouTube player's terms: 1 playing, 2 paused, 3 buffering, 0 ended.
v.addEventListener('playing', () => post({ type: 'state', state: 1, time: t(), duration: d() }));
v.addEventListener('pause', () => { if (!v.ended) post({ type: 'state', state: held ? 3 : 2, time: t(), duration: d() }); });
v.addEventListener('waiting', () => post({ type: 'state', state: 3, time: t(), duration: d() }));
v.addEventListener('ended', () => post({ type: 'state', state: 0, time: t(), duration: d() }));
v.addEventListener('loadedmetadata', () => { v.playbackRate = rate; post({ type: 'ready', time: t(), duration: d() }); });
v.addEventListener('ratechange', () => { if (mode === 'file' && v.playbackRate !== rate) { rate = v.playbackRate; post({ type: 'rate', rate: rate }); } });
v.addEventListener('error', () => { if (mode === 'file' && v.getAttribute('src')) post({ type: 'error', code: errCode }); });
v.addEventListener('dblclick', () => { try { if (document.fullscreenElement) document.exitFullscreen(); else v.requestFullscreen(); } catch(e){} });
let lastTick = 0;
v.addEventListener('timeupdate', () => { const now = Date.now(); if (now - lastTick > 900) { lastTick = now; post({ type: 'time', time: t(), duration: d() }); } });
const tag = document.createElement('script'); tag.src = 'https://www.youtube.com/iframe_api'; document.head.appendChild(tag);
function onYouTubeIframeAPIReady(){
  const id = q.get('v') || '';
  const vars = { autoplay: q.get('a') === '0' ? 0 : 1, rel: 0, modestbranding: 1, playsinline: 1, iv_load_policy: 3, origin: location.origin };
  if (id) vars.start = parseInt(q.get('t') || '0');
  const opts = { width: '100%', height: '100%', host: 'https://www.youtube-nocookie.com', playerVars: vars,
    events: {
      onReady: () => { ready = true; applyVolume(); if (mode === 'yt') post({ type: 'ready', time: t(), duration: d() }); if (pending) { const p = pending; pending = null; p(); } },
      onStateChange: e => {
        if (mode !== 'yt') return;
        post({ type: 'state', state: e.data, time: t(), duration: d() });
        if (e.data === 1 || e.data === 5 || e.data === -1) info();
        if (e.data === 1 && volDue) { volDue = false; applyVolume(); }
        // A new video starts at normal speed: give it the chosen one.
        if (e.data === 1 && rate !== 1) { try { if (player.getPlaybackRate() !== rate) player.setPlaybackRate(rate); } catch (x) {} }
      },
      onPlaybackRateChange: e => { if (mode !== 'yt') return; rate = e.data; post({ type: 'rate', rate: e.data }); },
      onError: e => { if (mode === 'yt') post({ type: 'error', code: e.data }); }
    } };
  if (id) opts.videoId = id;
  player = new YT.Player('p', opts);
  setInterval(() => { if (mode === 'yt' && ready && player.getPlayerState && player.getPlayerState() === 1) { post({ type: 'time', time: t(), duration: d() }); watchVolume(); } }, 1000);
}
function load(id, start, autoplay){
  refPolicy('strict-origin-when-cross-origin');
  show('yt');
  volDue = true;
  const f = () => { if (autoplay === false) player.cueVideoById({ videoId: id, startSeconds: start || 0 }); else player.loadVideoById({ videoId: id, startSeconds: start || 0 }); };
  if (ready) f(); else pending = f;
}
function loadStream(url, start, autoplay, audio){ errCode = 901; refPolicy('no-referrer'); media(url, start, autoplay, audio || null); }
function loadFile(url, start, autoplay){ errCode = 900; refPolicy('strict-origin-when-cross-origin'); media(url, start, autoplay, null); }
function media(url, start, autoplay, audio){
  show('file');
  if (audio) {
    joined = true; held = false;
    au.src = audio; au.volume = v.volume; au.muted = v.muted; au.playbackRate = rate;
    try { au.currentTime = start || 0; } catch(e){}
  } else unjoin();
  v.src = url;
  v.playbackRate = rate;
  try { v.currentTime = start || 0; } catch(e){}
  if (autoplay !== false) { const p = v.play(); if (p && p.catch) p.catch(() => {}); }
  v.focus();
}
function play(){ if (mode === 'file') { const p = v.play(); if (p && p.catch) p.catch(() => {}); } else if (ready) player.playVideo(); }
function pause(){
  if (mode !== 'file') { if (ready) player.pauseVideo(); return; }
  // (paused already, waiting for the sound: it stays paused now)
  if (held) { held = false; post({ type: 'state', state: 2, time: t(), duration: d() }); }
  v.pause();
}
function seek(s){ if (mode === 'file') { v.currentTime = s; play(); } else if (ready) { player.seekTo(s, true); player.playVideo(); } }
function vol(x){ volume = x; mutedSeen = false; if (mode === 'file') { v.volume = Math.max(0, Math.min(1, x / 100)); if (x > 0) v.muted = false; } else applyVolume(); }
function halt(){ if (mode === 'file') { held = false; v.pause(); au.pause(); } else if (ready) player.stopVideo(); }
function toggle(){
  if (mode === 'file') { if (held) pause(); else if (v.paused || v.ended) play(); else v.pause(); return; }
  if (!ready) return; const s = player.getPlayerState(); if (s === 1 || s === 3) player.pauseVideo(); else player.playVideo();
}
function skip(s){
  if (mode === 'file') { const to = Math.max(0, t() + s); v.currentTime = d() > 0 ? Math.min(to, d() - 0.5) : to; return; }
  if (!ready) return; const to = Math.max(0, t() + s); player.seekTo(d() > 0 ? Math.min(to, d() - 0.5) : to, true);
}
function setRate(r){ rate = r; if (mode === 'file') { v.playbackRate = r; return; } if (ready) { try { player.setPlaybackRate(r); } catch (x) {} } }
function mute(){ if (mode === 'file') { v.muted = !v.muted; return; } if (!ready) return; if (player.isMuted()) player.unMute(); else player.mute(); }
function exitFs(){ try { if (document.fullscreenElement) document.exitFullscreen(); } catch (x) {} }
// Test hook: what the file player has decoded so far (audio and video bytes).
function decoded(){ return JSON.stringify({ mode: mode, stream: errCode === 901, t: t(), d: d(), a: v.webkitAudioDecodedByteCount || 0, vb: v.webkitVideoDecodedByteCount || 0, w: v.videoWidth, h: v.videoHeight, paused: v.paused, err: v.error ? v.error.code : 0, ref: (document.querySelector('meta[name=referrer]') || {}).content || '',
  joined: joined, sa: au.webkitAudioDecodedByteCount || 0, st: au.currentTime || 0, sp: au.paused, sr: au.playbackRate, sv: au.volume, sm: au.muted, vm: v.muted, serr: au.error ? au.error.code : 0, rate: v.playbackRate }); }
if (q.get('f')) { show('file'); loadFile(q.get('f'), parseFloat(q.get('t') || '0'), q.get('a') !== '0'); }
else if (q.get('s')) { show('file'); loadStream(q.get('s'), parseFloat(q.get('t') || '0'), q.get('a') !== '0', q.get('sa')); }
post({ type: 'page' });
</script></body></html>
""";
}
