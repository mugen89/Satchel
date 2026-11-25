using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Web.WebView2.Core;

namespace Satchel.Services;

/// <summary>
/// Prints an HTML page to a PDF with the browser engine, without showing anything: an invisible WebView2 is created for the
/// job and closed afterwards. The page and its pictures are served from memory (nothing is written but the PDF).
/// </summary>
public static class HtmlPdf
{
    private const string Origin = "https://satchel.print";

    /// <summary>Paper sizes in inches (what the engine expects).</summary>
    public static (double Width, double Height) Paper(string paper) => paper == "Letter" ? (8.5, 11) : (8.27, 11.69);

    public static async Task<bool> SaveAsync(string html, string path, string paper = "A4", IReadOnlyDictionary<string, (byte[] Data, string Mime)>? assets = null,
        bool landscape = false)
    {
        var window = Application.Current?.MainWindow ?? throw new InvalidOperationException("No window to print from.");
        var env = await WebViewEnv.GetAsync();
        var controller = await env.CreateCoreWebView2ControllerAsync(new WindowInteropHelper(window).Handle);
        try
        {
            controller.IsVisible = false;
            controller.Bounds = new System.Drawing.Rectangle(0, 0, 900, 1200);
            var core = controller.CoreWebView2;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.IsScriptEnabled = true;
            var files = new Dictionary<string, (byte[] Data, string Mime)>(StringComparer.Ordinal)
            {
                ["/index.html"] = (Encoding.UTF8.GetBytes(html), "text/html; charset=utf-8")
            };
            if (assets != null)
                foreach (var (name, value) in assets) files["/" + name.TrimStart('/')] = value;
            core.AddWebResourceRequestedFilter(Origin + "/*", CoreWebView2WebResourceContext.All);
            core.WebResourceRequested += (_, e) =>
            {
                var key = Uri.UnescapeDataString(new Uri(e.Request.Uri).AbsolutePath);
                e.Response = files.TryGetValue(key, out var f)
                    ? env.CreateWebResourceResponse(new MemoryStream(f.Data, writable: false), 200, "OK", $"Content-Type: {f.Mime}\r\nCache-Control: no-store")
                    : env.CreateWebResourceResponse(null, 404, "Not Found", "Cache-Control: no-store");
            };
            // Links in the page must not go anywhere while it prints.
            core.NavigationStarting += (_, e) => { if (!e.Uri.StartsWith(Origin, StringComparison.OrdinalIgnoreCase)) e.Cancel = true; };
            var loaded = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            core.NavigationCompleted += (_, e) => loaded.TrySetResult(e.IsSuccess);
            core.Navigate(Origin + "/index.html");
            if (await Task.WhenAny(loaded.Task, Task.Delay(15000)) != loaded.Task || !loaded.Task.Result) return false;
            // Pictures and fonts settle before printing.
            await core.ExecuteScriptAsync("document.fonts && document.fonts.ready");
            await Task.Delay(250);
            var (w, h) = Paper(paper);
            var settings = env.CreatePrintSettings();
            settings.PageWidth = w;
            settings.PageHeight = h;
            settings.MarginTop = settings.MarginBottom = settings.MarginLeft = settings.MarginRight = 0;
            settings.ShouldPrintBackgrounds = true;
            settings.ShouldPrintHeaderAndFooter = false;
            settings.ScaleFactor = 1;
            settings.Orientation = landscape ? CoreWebView2PrintOrientation.Landscape : CoreWebView2PrintOrientation.Portrait;
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            return await core.PrintToPdfAsync(path, settings);
        }
        finally
        {
            controller.Close();
        }
    }
}
