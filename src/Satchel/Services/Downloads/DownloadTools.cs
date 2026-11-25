using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using Satchel.Core;

namespace Satchel.Services.Downloads;

/// <summary>A JavaScript engine yt-dlp can use for YouTube's checks: its yt-dlp name and where it is.</summary>
public sealed record JsRuntime(string Name, string Path);

/// <summary>
/// The free helper programs video downloads use, kept in the <c>Tools</c> folder next to Satchel (so they travel with it):
/// <list type="bullet">
/// <item>yt-dlp — reads YouTube's video page and downloads the streams;</item>
/// <item>QuickJS — a 2 MB JavaScript engine yt-dlp needs to answer YouTube's checks (Deno or Node on the PC work too);</item>
/// <item>FFmpeg — optional: only for qualities above 1080p or formats Satchel can't join itself.</item>
/// </list>
/// Programs already installed on the PC (in PATH) are used when the folder has none.
/// </summary>
public sealed class DownloadTools
{
    public const string YtDlpUrl = "https://github.com/yt-dlp/yt-dlp/releases/latest/download/yt-dlp.exe";
    public const string YtDlpSumsUrl = "https://github.com/yt-dlp/yt-dlp/releases/latest/download/SHA2-256SUMS";
    public const string QuickJsUrl = "https://github.com/quickjs-ng/quickjs/releases/latest/download/qjs-windows-x86_64.exe";
    public const string FfmpegUrl = "https://github.com/yt-dlp/FFmpeg-Builds/releases/download/latest/ffmpeg-master-latest-win64-gpl-shared.zip";

    private static readonly HttpClient Http = CreateClient();
    private string? _version;
    private JsRuntime? _node;
    private bool _nodeChecked;

    public static string Folder => Path.Combine(AppPaths.AppDirectory, "Tools");

    private static HttpClient CreateClient()
    {
        var http = new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = true, MaxAutomaticRedirections = 8 }) { Timeout = Timeout.InfiniteTimeSpan };
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"Satchel/{AppInfo.Version}");
        return http;
    }

    public string? YtDlp => Existing(Path.Combine(Folder, "yt-dlp.exe")) ?? OnPath("yt-dlp.exe");

    /// <summary>yt-dlp lives in Satchel's Tools folder (so Satchel may update it).</summary>
    public bool OwnsYtDlp => Existing(Path.Combine(Folder, "yt-dlp.exe")) != null;

    public JsRuntime? Js
    {
        get
        {
            // Fastest first: Deno or Node answer YouTube's checks in a few seconds; QuickJS (2 MB, fetched by Satchel when the PC
            // has neither) takes about twice as long — fine for one look per download.
            if (Existing(Path.Combine(Folder, "deno.exe")) is { } d) return new JsRuntime("deno", d);
            if (OnPath("deno.exe") is { } pd) return new JsRuntime("deno", pd);
            if (Node() is { } node) return node;
            if (Existing(Path.Combine(Folder, "qjs.exe")) is { } q) return new JsRuntime("quickjs", q);
            return null;
        }
    }

    /// <summary>ffmpeg.exe (with ffprobe next to it), or null.</summary>
    public string? Ffmpeg =>
        Existing(Path.Combine(Folder, "ffmpeg", "ffmpeg.exe")) ?? Existing(Path.Combine(Folder, "ffmpeg.exe")) ?? OnPath("ffmpeg.exe");

    public bool IsReady => YtDlp != null && Js != null;

    /// <summary>"yt-dlp 2026.10.26 · QuickJS · FFmpeg" for the downloads page.</summary>
    public async Task<string> DescribeAsync()
    {
        if (YtDlp == null) return "Not set up yet";
        var parts = new List<string> { "yt-dlp " + (await VersionAsync() ?? "") };
        parts.Add(Js is { } js ? js.Name switch { "quickjs" => "QuickJS", "deno" => "Deno", "node" => "Node.js", _ => js.Name } : "no JavaScript engine");
        parts.Add(Ffmpeg != null ? "FFmpeg" : "no FFmpeg (optional)");
        return string.Join(" · ", parts.Select(p => p.Trim()));
    }

    public async Task<string?> VersionAsync()
    {
        if (_version != null) return _version;
        if (YtDlp is not { } exe) return null;
        var (code, output, _) = await RunAsync(exe, ["--version"], TimeSpan.FromSeconds(30));
        _version = code == 0 ? output.Trim() : null;
        return _version;
    }

    /// <summary>
    /// Downloads what's missing into the Tools folder: yt-dlp (checked against its published checksum) and QuickJS, plus
    /// FFmpeg when asked. Reports (what, fraction).
    /// </summary>
    public async Task InstallAsync(bool ffmpeg, IProgress<(string What, double Fraction)>? progress, CancellationToken ct)
    {
        Directory.CreateDirectory(Folder);
        if (Existing(Path.Combine(Folder, "yt-dlp.exe")) == null && OnPath("yt-dlp.exe") == null)
        {
            var target = Path.Combine(Folder, "yt-dlp.exe");
            await DownloadFileAsync(YtDlpUrl, target + ".download", "yt-dlp", progress, ct);
            var sums = await Http.GetStringAsync(YtDlpSumsUrl, ct);
            var expected = sums.Split('\n').Select(l => l.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries))
                .FirstOrDefault(p => p.Length == 2 && p[1] == "yt-dlp.exe")?[0];
            var actual = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(target + ".download", ct))).ToLowerInvariant();
            if (expected == null || !expected.Equals(actual, StringComparison.OrdinalIgnoreCase))
            {
                File.Delete(target + ".download");
                throw new IOException("The yt-dlp download didn't match its published checksum, so it wasn't kept.");
            }
            File.Move(target + ".download", target, overwrite: true);
            _version = null;
        }
        if (Js == null)
        {
            var target = Path.Combine(Folder, "qjs.exe");
            await DownloadFileAsync(QuickJsUrl, target + ".download", "QuickJS", progress, ct);
            File.Move(target + ".download", target, overwrite: true);
        }
        if (ffmpeg && Ffmpeg == null)
        {
            var zip = Path.Combine(Folder, "ffmpeg.zip.download");
            await DownloadFileAsync(FfmpegUrl, zip, "FFmpeg", progress, ct);
            progress?.Report(("Unpacking FFmpeg", 1));
            var dir = Path.Combine(Folder, "ffmpeg");
            await Task.Run(() =>
            {
                Directory.CreateDirectory(dir);
                using var archive = ZipFile.OpenRead(zip);
                // Only the programs and their libraries (the zip's bin folder) — not the documentation.
                foreach (var entry in archive.Entries.Where(e => e.FullName.Contains("/bin/", StringComparison.OrdinalIgnoreCase) && e.Name.Length > 0))
                {
                    if (entry.Name.Equals("ffplay.exe", StringComparison.OrdinalIgnoreCase)) continue;
                    entry.ExtractToFile(Path.Combine(dir, entry.Name), overwrite: true);
                }
            }, ct);
            File.Delete(zip);
        }
    }

    /// <summary>Asks yt-dlp to update itself (only the copy in Satchel's Tools folder). Returns its output.</summary>
    public async Task<(bool Ok, string Message)> UpdateYtDlpAsync()
    {
        if (!OwnsYtDlp) return (false, "yt-dlp isn't in Satchel's Tools folder — update it the way it was installed.");
        var (code, output, error) = await RunAsync(Path.Combine(Folder, "yt-dlp.exe"), ["-U"], TimeSpan.FromMinutes(3));
        _version = null;
        var text = (output + "\n" + error).Trim();
        var line = text.Split('\n').Select(l => l.Trim()).LastOrDefault(l => l.Length > 0) ?? "";
        return (code == 0, line);
    }

    private static async Task DownloadFileAsync(string url, string path, string what, IProgress<(string, double)>? progress, CancellationToken ct)
    {
        using var response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();
        long total = response.Content.Headers.ContentLength ?? 0;
        await using var input = await response.Content.ReadAsStreamAsync(ct);
        await using var output = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16);
        var buffer = new byte[1 << 16];
        long done = 0;
        int read;
        var last = DateTime.MinValue;
        while ((read = await input.ReadAsync(buffer, ct)) > 0)
        {
            await output.WriteAsync(buffer.AsMemory(0, read), ct);
            done += read;
            if ((DateTime.Now - last).TotalMilliseconds > 150)
            {
                last = DateTime.Now;
                progress?.Report(($"Getting {what} ({Format.Bytes(done)}{(total > 0 ? " of " + Format.Bytes(total) : "")})", total > 0 ? (double)done / total : 0));
            }
        }
        progress?.Report(($"Getting {what}", 1));
    }

    private JsRuntime? Node()
    {
        if (_nodeChecked) return _node;
        _nodeChecked = true;
        if (OnPath("node.exe") is not { } node) return null;
        try
        {
            var psi = new ProcessStartInfo(node, "--version") { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true };
            using var p = Process.Start(psi);
            if (p == null) return null;
            var v = p.StandardOutput.ReadToEnd().Trim().TrimStart('v');
            p.WaitForExit(3000);
            // yt-dlp asks for Node 22 or newer.
            if (int.TryParse(v.Split('.')[0], out var major) && major >= 22) _node = new JsRuntime("node", node);
        }
        catch { /* no node */ }
        return _node;
    }

    private static string? Existing(string path)
    {
        try { return File.Exists(path) ? path : null; }
        catch { return null; }
    }

    private static string? OnPath(string exe)
    {
        try
        {
            foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                var p = Path.Combine(dir.Trim().Trim('"'), exe);
                if (File.Exists(p)) return p;
            }
        }
        catch { /* bad PATH entry */ }
        return null;
    }

    /// <summary>Runs a helper and collects what it prints (never shows a window).</summary>
    public static async Task<(int Code, string Output, string Error)> RunAsync(string exe, IEnumerable<string> args, TimeSpan timeout, CancellationToken ct = default)
    {
        var psi = new ProcessStartInfo(exe)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = System.Text.Encoding.UTF8, StandardErrorEncoding = System.Text.Encoding.UTF8,
            WorkingDirectory = Path.GetDirectoryName(exe) ?? AppPaths.AppDirectory
        };
        psi.Environment["PYTHONIOENCODING"] = "utf-8";
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = new Process { StartInfo = psi };
        p.Start();
        ProcessJob.Add(p);
        var output = p.StandardOutput.ReadToEndAsync(ct);
        var error = p.StandardError.ReadToEndAsync(ct);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);
        try
        {
            await p.WaitForExitAsync(cts.Token);
        }
        catch (OperationCanceledException)
        {
            try { p.Kill(entireProcessTree: true); } catch { }
            throw;
        }
        return (p.ExitCode, await output, await error);
    }
}
