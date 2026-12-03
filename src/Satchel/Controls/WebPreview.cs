using System.Collections.Specialized;
using System.ComponentModel;
using System.IO;
using System.Text;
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
/// The browser engine showing something straight from memory: a PDF or a video from the File vault, a CV being written.
/// Content is served to the page through <c>https://satchel.local/…</c> by Satchel itself, marked "no-store", so nothing
/// decrypted is written to disk or to the browser cache. Like the video player, it hides while dialogs or the palette are
/// open, because a native window always draws on top.
/// </summary>
public sealed class WebPreview : Grid
{
    public const string Origin = "https://satchel.local";

    private readonly WebView2 _view = new() { DefaultBackgroundColor = System.Drawing.Color.Transparent };
    private readonly Border _fallback;
    private readonly TextBlock _fallbackText;
    private readonly Dictionary<string, (byte[] Data, string Mime)> _resources = new(StringComparer.Ordinal);
    private readonly object _gate = new();
    private readonly DialogService _dialogs = App.Services.GetRequiredService<DialogService>();
    private readonly MainWindowViewModel _main = App.Services.GetRequiredService<MainWindowViewModel>();
    private CoreWebView2Environment? _env;
    private bool _ready, _failed, _initializing, _wanted = true;
    private string? _pending;

    public WebPreview()
    {
        _fallbackText = new TextBlock { TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Margin = new Thickness(24), VerticalAlignment = VerticalAlignment.Center };
        _fallbackText.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
        _fallback = new Border { Child = _fallbackText, Visibility = Visibility.Collapsed };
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
        };
    }

    /// <summary>The page asked to download (the PDF viewer's save button): the File vault offers "Save a copy" instead.</summary>
    public event Action? DownloadRequested;

    /// <summary>A page finished loading.</summary>
    public event Action? PageLoaded;

    public bool IsPageLoaded { get; private set; }

    /// <summary>Hide while dialogs or the palette are open.</summary>
    public bool HideUnderOverlays { get; set; } = true;

    /// <summary>Scripts may run (off for mail: set before the first page).</summary>
    public bool AllowScripts { get; set; } = true;

    /// <summary>Nothing from the internet loads (pictures, fonts, styles) — mail shows outside pictures only when you ask.</summary>
    public bool BlockRemoteContent { get; set; }

    /// <summary>A link was clicked: the host decides (mail opens "mailto:" in its own composer). Unset = the browser opens it.</summary>
    public Func<string, bool>? LinkClicked { get; set; }

    public double ZoomFactor
    {
        get => _view.ZoomFactor;
        set { if (value > 0.1 && Math.Abs(_view.ZoomFactor - value) > 0.001) _view.ZoomFactor = value; }
    }

    public CoreWebView2? Core => _ready ? _view.CoreWebView2 : null;

    /// <summary>Show or hide the surface (the page stays loaded).</summary>
    public bool IsShown
    {
        get => _wanted;
        set { _wanted = value; UpdateVisibility(); }
    }

    private void OnOverlaysChanged(object? sender, NotifyCollectionChangedEventArgs e) => UpdateVisibility();

    private void OnMainChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainWindowViewModel.Palette)) UpdateVisibility();
    }

    private void UpdateVisibility()
    {
        var window = Window.GetWindow(this);
        bool covered = HideUnderOverlays && (_dialogs.Covers(window) || (_main.Palette != null && Satchel.Core.WindowPlaces.IsMain(window)));
        _view.Visibility = _wanted && !covered && !_failed ? Visibility.Visible : Visibility.Hidden;
    }

    // ----- content -----

    /// <summary>A file as the engine shows it: PDF, SVG, or audio / video in a small player page. <paramref name="fragment"/>
    /// goes after the address ("#page=3" opens a PDF at its third page).</summary>
    public void ShowFile(byte[] data, string mime, string name, bool media = false, bool video = false, string? fragment = null)
    {
        var token = NewToken();
        lock (_gate)
        {
            _resources.Clear();
            if (media)
            {
                _resources[$"/{token}/media"] = (data, mime);
                _resources[$"/{token}/index.html"] = (Encoding.UTF8.GetBytes(MediaPage($"/{token}/media", name, video)), "text/html; charset=utf-8");
            }
            else _resources[$"/{token}/{name}"] = (data, mime);
        }
        Go((media ? $"{Origin}/{token}/index.html" : $"{Origin}/{token}/{Uri.EscapeDataString(name)}") + (fragment ?? ""));
    }

    /// <summary>An HTML page, with pictures and files it points at by relative path ("photo.jpg").</summary>
    public void ShowHtml(string html, IReadOnlyDictionary<string, (byte[] Data, string Mime)>? assets = null)
    {
        var token = NewToken();
        lock (_gate)
        {
            _resources.Clear();
            _resources[$"/{token}/index.html"] = (Encoding.UTF8.GetBytes(html), "text/html; charset=utf-8");
            if (assets != null)
                foreach (var (path, value) in assets) _resources[$"/{token}/{path.TrimStart('/')}"] = value;
        }
        Go($"{Origin}/{token}/index.html");
    }

    /// <summary>Runs a script in the loaded page (null when there's none yet).</summary>
    public async Task<string?> ScriptAsync(string script)
    {
        if (!_ready || !IsPageLoaded) return null;
        try { return await _view.CoreWebView2.ExecuteScriptAsync(script); }
        catch { return null; }
    }

    /// <summary>Forgets the content (the page goes blank), so nothing stays in memory after the preview closes.</summary>
    public void Clear()
    {
        lock (_gate) _resources.Clear();
        _pending = null;
        IsPageLoaded = false;
        if (_ready)
        {
            try { _view.CoreWebView2.Navigate("about:blank"); } catch { /* closing */ }
        }
    }

    public void ShowMessage(string message)
    {
        _fallbackText.Text = message;
        _fallback.Visibility = Visibility.Visible;
        _view.Visibility = Visibility.Hidden;
    }

    private static string NewToken() => Guid.NewGuid().ToString("N")[..12];

    /// <summary>What was opened last (its address, with any #fragment).</summary>
    public string CurrentAddress { get; private set; } = "";

    private async void Go(string url)
    {
        CurrentAddress = url;
        _pending = url;
        IsPageLoaded = false;
        if (!await EnsureAsync()) return;
        if (_pending != url) return; // something newer was asked for meanwhile
        _pending = null;
        try { _view.CoreWebView2.Navigate(url); }
        catch (Exception ex) { App.Log("Web preview", ex); }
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
            _env = await WebViewEnv.GetAsync();
            await _view.EnsureCoreWebView2Async(_env);
            var core = _view.CoreWebView2;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.IsGeneralAutofillEnabled = false;
            core.Settings.IsPasswordAutosaveEnabled = false;
            try { core.Settings.HiddenPdfToolbarItems = CoreWebView2PdfToolbarItems.Save | CoreWebView2PdfToolbarItems.SaveAs; } catch { /* older runtime */ }
            if (!AllowScripts) core.Settings.IsScriptEnabled = false;
            core.AddWebResourceRequestedFilter(Origin + "/*", CoreWebView2WebResourceContext.All);
            // Mail: every outside request comes through here too, to be refused unless pictures were allowed.
            if (BlockRemoteContent || !AllowScripts) core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
            core.WebResourceRequested += OnResourceRequested;
            core.NavigationStarting += (_, e) =>
            {
                if (e.Uri.StartsWith(Origin + "/", StringComparison.OrdinalIgnoreCase) || e.Uri == "about:blank") return;
                e.Cancel = true;
                // Only what you clicked opens elsewhere — a page can't send you away by itself (meta refresh, redirects).
                if (!e.IsUserInitiated) return;
                if (LinkClicked != null && LinkClicked(e.Uri)) return;
                if (e.Uri.StartsWith("http", StringComparison.OrdinalIgnoreCase) || e.Uri.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase)) UiCommands.OpenUrl.Execute(e.Uri);
            };
            core.NewWindowRequested += (_, e) =>
            {
                e.Handled = true;
                if (!e.IsUserInitiated) return;
                if (LinkClicked != null && LinkClicked(e.Uri)) return;
                if (e.Uri.StartsWith("http", StringComparison.OrdinalIgnoreCase) && !e.Uri.StartsWith(Origin, StringComparison.OrdinalIgnoreCase)) UiCommands.OpenUrl.Execute(e.Uri);
            };
            core.DownloadStarting += (_, e) =>
            {
                e.Cancel = true;
                Dispatcher.BeginInvoke(() => DownloadRequested?.Invoke());
            };
            core.NavigationCompleted += (_, e) =>
            {
                IsPageLoaded = e.IsSuccess && core.Source.StartsWith(Origin, StringComparison.OrdinalIgnoreCase);
                if (IsPageLoaded) PageLoaded?.Invoke();
            };
            _ready = true;
            UpdateVisibility();
            return true;
        }
        catch (WebView2RuntimeNotFoundException)
        {
            _failed = true;
            ShowMessage("This preview needs Microsoft Edge WebView2 (built into Windows 11).");
            return false;
        }
        catch (Exception ex)
        {
            App.Log("Web preview", ex);
            _failed = true;
            ShowMessage("The preview couldn't start on this PC.");
            return false;
        }
        finally
        {
            _initializing = false;
        }
    }

    private void OnResourceRequested(object? sender, CoreWebView2WebResourceRequestedEventArgs e)
    {
        if (_env == null) return;
        if (!e.Request.Uri.StartsWith(Origin + "/", StringComparison.OrdinalIgnoreCase))
        {
            // Outside content: refused while blocked (data: and blob: never come here).
            if (BlockRemoteContent) e.Response = _env.CreateWebResourceResponse(null, 403, "Blocked", "Cache-Control: no-store");
            return;
        }
        var uri = new Uri(e.Request.Uri);
        var key = Uri.UnescapeDataString(uri.AbsolutePath);
        (byte[] Data, string Mime) found;
        bool ok;
        lock (_gate) ok = _resources.TryGetValue(key, out found);
        if (!ok)
        {
            e.Response = _env.CreateWebResourceResponse(null, 404, "Not Found", "Cache-Control: no-store");
            return;
        }
        // Media players ask for byte ranges; answer them so seeking works.
        string? range = null;
        try { if (e.Request.Headers.Contains("Range")) range = e.Request.Headers.GetHeader("Range"); } catch { }
        if (range != null && range.StartsWith("bytes=", StringComparison.OrdinalIgnoreCase))
        {
            var parts = range[6..].Split('-');
            long total = found.Data.LongLength;
            if (long.TryParse(parts[0], out var start) && start < total)
            {
                long end = parts.Length > 1 && long.TryParse(parts[1], out var e2) ? Math.Min(e2, total - 1) : total - 1;
                int length = (int)(end - start + 1);
                e.Response = _env.CreateWebResourceResponse(new MemoryStream(found.Data, (int)start, length, writable: false), 206, "Partial Content",
                    $"Content-Type: {found.Mime}\r\nContent-Range: bytes {start}-{end}/{total}\r\nAccept-Ranges: bytes\r\nContent-Length: {length}\r\nCache-Control: no-store");
                return;
            }
        }
        e.Response = _env.CreateWebResourceResponse(new MemoryStream(found.Data, writable: false), 200, "OK",
            $"Content-Type: {found.Mime}\r\nAccept-Ranges: bytes\r\nContent-Length: {found.Data.LongLength}\r\nCache-Control: no-store");
    }

    private string MediaPage(string src, string name, bool video)
    {
        var title = System.Net.WebUtility.HtmlEncode(name);
        // Audio sits on the app's own surface colour; video on black.
        string bg = video ? "#111" : Hex(TryFindResource("SurfaceBrush"), "#ffffff"), fg = video ? "#ddd" : Hex(TryFindResource("TextBrush"), "#1f2328");
        var tag = video
            ? $"<video controls autoplay src=\"{src}\"></video>"
            : $"<div class=\"a\"><div class=\"n\">{title}</div><audio controls autoplay src=\"{src}\"></audio></div>";
        return $$"""
<!doctype html><html><head><meta charset="utf-8"><title>{{title}}</title><style>
html{height:100%}
body{margin:0;height:100%;background:{{bg}};color:{{fg}};font:14px "Segoe UI",sans-serif;display:flex;align-items:center;justify-content:center}
video{max-width:100%;max-height:100%;outline:none}
.a{width:min(560px,90vw);text-align:center}.n{margin-bottom:18px;font-size:16px;opacity:.85;word-break:break-word}audio{width:100%}
</style></head><body>{{tag}}</body></html>
""";
    }

    private static string Hex(object? brush, string fallback) =>
        brush is SolidColorBrush b ? $"#{b.Color.R:x2}{b.Color.G:x2}{b.Color.B:x2}" : fallback;
}
