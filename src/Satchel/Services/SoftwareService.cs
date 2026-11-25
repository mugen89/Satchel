using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Satchel.Core;
using Satchel.Models;

namespace Satchel.Services;

/// <summary>A program in Windows' list of installed programs (Settings → Apps).</summary>
public sealed record InstalledProgram(string Name, string Version, string Publisher, DateTime? InstalledOn, string Location, string IconSpec)
{
    public string Line => string.Join(" · ", new[] { Version, Publisher, InstalledOn is { } d ? Format.Date(d) : "" }.Where(s => s.Length > 0));
}

/// <summary>
/// The Software tab's work with Windows (1.5.10): reading the list of installed programs (it's only read — nothing is
/// changed), a program's icon, paths that survive moving between computers, and running checks, installs and scripts.
/// </summary>
public static class SoftwareService
{
    /// <summary>This computer's name (what a place is recognised by).</summary>
    public static string ThisComputer => Environment.MachineName;

    // ----- paths that keep working on another computer -----

    private static string SatchelFolder => AppPaths.AppDirectory.TrimEnd('\\', '/');
    private static string DriveRoot => (Path.GetPathRoot(AppPaths.AppDirectory) ?? "").TrimEnd('\\', '/');

    /// <summary>A stored path made real: {Satchel} = Satchel's folder, {Drive} = its drive, %VARIABLES% from Windows.</summary>
    public static string Expand(string? stored)
    {
        if (string.IsNullOrWhiteSpace(stored)) return "";
        var s = stored.Trim().Trim('"')
            .Replace("{Satchel}", SatchelFolder, StringComparison.OrdinalIgnoreCase)
            .Replace("{Drive}", DriveRoot, StringComparison.OrdinalIgnoreCase);
        return Environment.ExpandEnvironmentVariables(s);
    }

    /// <summary>
    /// A path written so it still works elsewhere: inside Satchel's folder → {Satchel}\…, on Satchel's flash drive →
    /// {Drive}\…, in your user folder → %USERPROFILE%\… (another computer, another user name); otherwise as it is.
    /// </summary>
    public static string Shorten(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return "";
        string full;
        try { full = Path.GetFullPath(path.Trim().Trim('"')); }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) { return path.Trim(); }
        var app = SatchelFolder + Path.DirectorySeparatorChar;
        if (full.StartsWith(app, StringComparison.OrdinalIgnoreCase)) return "{Satchel}" + Path.DirectorySeparatorChar + full[app.Length..];
        var drive = DriveRoot + Path.DirectorySeparatorChar;
        if (AppPaths.IsRemovableDrive && drive.Length > 1 && full.StartsWith(drive, StringComparison.OrdinalIgnoreCase))
            return "{Drive}" + Path.DirectorySeparatorChar + full[drive.Length..];
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
        if (profile.Length > 3 && full.StartsWith(profile, StringComparison.OrdinalIgnoreCase)) return "%USERPROFILE%" + Path.DirectorySeparatorChar + full[profile.Length..];
        return full;
    }

    /// <summary>
    /// The places an entry is for, as tags (1.5.12) — none when it's for every place, or when there's only one place to be
    /// at (then there's nothing to tell apart).
    /// </summary>
    public static IReadOnlyList<SoftwarePlaceTag> PlaceTagsOf(SoftwareItem item, IReadOnlyList<SoftwarePlace> places)
    {
        if (places.Count < 2 || item.OnlyAt.Length == 0) return [];
        var tags = places.Where(p => item.IsFor(p.Id)).Select(p => new SoftwarePlaceTag(p.Id, p.Name, p.Icon, p.Color)).ToList();
        // every place, one by one, is every place
        return tags.Count == places.Count ? [] : tags;
    }

    /// <summary>The file an entry uses at a place: the place's own, else the usual one ("" = none set).</summary>
    public static string PathAt(SoftwareItem item, int? place)
    {
        var own = place is int p ? item.At(p)?.Path : null;
        return string.IsNullOrWhiteSpace(own) ? item.Path : own;
    }

    /// <summary>
    /// The file an entry uses at a place, filled in (1.5.14), on whatever letter a drive place's drive has on this computer:
    /// <list type="bullet">
    /// <item>at a place that is a drive, the file is on that drive wherever it's plugged in now ("E:\…" saved → "G:\…");</item>
    /// <item>at a computer place, the file as it's saved — unless it isn't there and the entry is (also) for a drive place
    /// whose drive is plugged in with the file on it: then that one.</item>
    /// </list>
    /// "" = no file set.
    /// </summary>
    public static string FileAt(SoftwareItem item, SoftwarePlace? place, IReadOnlyList<SoftwarePlace> places)
    {
        var file = Expand(PathAt(item, place?.Id));
        if (!SoftwareDrives.HasLetter(file)) return file;
        if (place is { IsDrive: true })
            return SoftwareDrives.RootOf(place) is { } root ? SoftwareDrives.OnDrive(file, root) : file;
        var drives = places.Where(p => p.IsDrive && item.IsFor(p.Id)).ToList();
        if (drives.Count == 0 || Exists(file)) return file;
        foreach (var d in drives)
        {
            if (SoftwareDrives.RootOf(d) is not { } root) continue;
            // that drive's own file, else the usual one moved onto it
            var own = item.At(d.Id)?.Path is { Length: > 0 } p ? Expand(p) : file;
            var moved = SoftwareDrives.OnDrive(own, root);
            if (Exists(moved)) return moved;
        }
        return file;
    }

    /// <summary>
    /// The drive place a script runs from at a computer place it isn't for (1.5.14): one it's for whose drive is plugged in
    /// here — the flash drive's scripts run on any computer it's in. Null = none.
    /// </summary>
    public static SoftwarePlace? PluggedDriveFor(SoftwareItem item, SoftwarePlace? here, IReadOnlyList<SoftwarePlace> places) =>
        DriveOf(item, here, places) is { } drive && SoftwareDrives.RootOf(drive) != null ? drive : null;

    /// <summary>
    /// The drive place a script belongs to at a computer place it isn't for (1.5.14): one it's for whose drive is plugged in
    /// here, else (none plugged in) the first one it's for — so it can say "Dynamic flash isn't plugged in". Null = it's for
    /// this place or every place, or for no drive.
    /// </summary>
    public static SoftwarePlace? DriveOf(SoftwareItem item, SoftwarePlace? here, IReadOnlyList<SoftwarePlace> places)
    {
        // a script for every place (or for this one) runs here, with its file found as usual
        if (item.Kind != SoftwareKind.Script || item.OnlyAt.Length == 0) return null;
        if (here != null && (here.IsDrive || item.IsFor(here.Id))) return null;
        SoftwarePlace? first = null;
        foreach (var p in places)
        {
            if (!p.IsDrive || !item.IsFor(p.Id)) continue;
            if (SoftwareDrives.RootOf(p) != null) return p;
            first ??= p;
        }
        return first;
    }

    /// <summary>Is the file (or folder) there? Unreachable network paths count as not there.</summary>
    public static bool Exists(string expanded)
    {
        if (expanded.Length == 0) return false;
        try { return File.Exists(expanded) || Directory.Exists(expanded); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return false; }
    }

    // ----- Windows' list of installed programs -----

    /// <summary>
    /// Everything Windows lists as installed (for every user and for you, 64- and 32-bit), without updates and system parts,
    /// each name once.
    /// </summary>
    public static List<InstalledProgram> ReadInstalledPrograms()
    {
        var found = new List<InstalledProgram>();
        Read(RegistryHive.LocalMachine, RegistryView.Registry64, found);
        Read(RegistryHive.LocalMachine, RegistryView.Registry32, found);
        Read(RegistryHive.CurrentUser, RegistryView.Default, found);
        return found.GroupBy(p => (p.Name.ToLowerInvariant(), p.Version)).Select(g => g.First())
            .OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private static void Read(RegistryHive hive, RegistryView view, List<InstalledProgram> into)
    {
        try
        {
            using var root = RegistryKey.OpenBaseKey(hive, view);
            using var uninstall = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
            if (uninstall == null) return;
            foreach (var name in uninstall.GetSubKeyNames())
            {
                try
                {
                    using var k = uninstall.OpenSubKey(name);
                    if (k?.GetValue("DisplayName") is not string display || string.IsNullOrWhiteSpace(display)) continue;
                    if (k.GetValue("SystemComponent") is int system && system == 1) continue;
                    if (k.GetValue("ParentKeyName") != null) continue; // an update of something else
                    if (k.GetValue("ReleaseType") is string release && release.Contains("Update", StringComparison.OrdinalIgnoreCase) || k.GetValue("ReleaseType") as string == "Hotfix") continue;
                    DateTime? on = k.GetValue("InstallDate") is string date && DateTime.TryParseExact(date.Trim(), "yyyyMMdd", null, System.Globalization.DateTimeStyles.None, out var d) ? d : null;
                    into.Add(new InstalledProgram(display.Trim(), (k.GetValue("DisplayVersion") as string ?? "").Trim(), (k.GetValue("Publisher") as string ?? "").Trim(), on,
                        (k.GetValue("InstallLocation") as string ?? "").Trim().Trim('"'), (k.GetValue("DisplayIcon") as string ?? "").Trim()));
                }
                catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException) { }
            }
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException or ArgumentException) { }
    }

    /// <summary>
    /// Is <paramref name="listed"/> (a name in Windows' list) the program called <paramref name="wanted"/>? The same name, or
    /// the name followed by more that isn't a letter: "Git" is "Git" and "Git version 2.47", not "GitHub Desktop".
    /// </summary>
    public static bool NameMatches(string listed, string wanted)
    {
        listed = listed.Trim();
        wanted = wanted.Trim();
        if (wanted.Length == 0 || listed.Length < wanted.Length) return false;
        if (!listed.StartsWith(wanted, StringComparison.CurrentCultureIgnoreCase)) return false;
        return listed.Length == wanted.Length || !char.IsLetter(listed[wanted.Length]);
    }

    /// <summary>The program in Windows' list that is this entry (by its name there, else its own name).</summary>
    public static InstalledProgram? FindIn(IEnumerable<InstalledProgram> programs, SoftwareItem item)
    {
        var wanted = string.IsNullOrWhiteSpace(item.DetectName) ? item.Name : item.DetectName;
        return programs.FirstOrDefault(p => NameMatches(p.Name, wanted));
    }

    // ----- a program's icon -----

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern uint ExtractIconEx(string file, int index, IntPtr[]? large, IntPtr[]? small, uint count);

    /// <summary>An icon at the size asked for (the closest one in the file, scaled) — sharper than ExtractIconEx's 32 px.</summary>
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHDefExtractIconW(string iconFile, int index, uint flags, out IntPtr large, out IntPtr small, uint iconSize);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr icon);

    /// <summary>
    /// A program's icon as a PNG (<paramref name="size"/> px; 64 since 1.5.11, for the tiles), from Windows' "DisplayIcon"
    /// ("C:\…\app.exe,0") or a file (.exe, .dll, .ico); null when there's none.
    /// </summary>
    public static byte[]? IconPng(string? spec, int size = 64)
    {
        if (string.IsNullOrWhiteSpace(spec)) return null;
        var s = spec.Trim();
        int index = 0;
        var comma = s.LastIndexOf(',');
        if (comma > 0 && int.TryParse(s[(comma + 1)..].Trim(), out var i)) { index = i; s = s[..comma]; }
        var file = Environment.ExpandEnvironmentVariables(s.Trim().Trim('"'));
        if (!File.Exists(file)) return null;
        IntPtr icon = IntPtr.Zero, small = IntPtr.Zero;
        try
        {
            if (SHDefExtractIconW(file, index, 0, out icon, out small, (uint)size | (16u << 16)) != 0 || icon == IntPtr.Zero)
            {
                // the older way (32 px)
                if (small != IntPtr.Zero) { DestroyIcon(small); small = IntPtr.Zero; }
                var large = new IntPtr[1];
                if (ExtractIconEx(file, index, large, null, 1) == 0 || large[0] == IntPtr.Zero) return null;
                icon = large[0];
                size = 32;
            }
            var source = Imaging.CreateBitmapSourceFromHIcon(icon, Int32Rect.Empty, BitmapSizeOptions.FromWidthAndHeight(size, size));
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(source));
            using var ms = new MemoryStream();
            encoder.Save(ms);
            return ms.ToArray();
        }
        catch (Exception ex) when (ex is COMException or ArgumentException or InvalidOperationException or ExternalException) { return null; }
        finally
        {
            if (icon != IntPtr.Zero) DestroyIcon(icon);
            if (small != IntPtr.Zero) DestroyIcon(small);
        }
    }

    /// <summary>The longest side of a stored icon in pixels (0 = none or unreadable).</summary>
    public static int IconPixels(byte[]? png) => ImageService.PixelSize(png) is { } size ? (int)Math.Max(size.Width, size.Height) : 0;

    /// <summary>
    /// A picture for an entry from a file you pick (1.5.11): an image (made at most 256 px), or the icon inside a program,
    /// a .dll or an .ico; null when the file has neither.
    /// </summary>
    public static byte[]? PictureFromFile(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;
        var ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext is ".exe" or ".dll" or ".cpl" or ".scr") return IconPng(path, 96);
        if (ImageService.IsImageFile(path)) return ImageService.FromFile(path, 256, photo: false);
        return IconPng(path, 96);
    }

    // ----- the usual commands -----

    /// <summary>The name a package (or Windows' list) knows it by.</summary>
    public static string PackageName(SoftwareItem item) => string.IsNullOrWhiteSpace(item.DetectName) ? item.Name.Trim() : item.DetectName.Trim();

    /// <summary>How it's installed: your own command, else the usual one ("" = none).</summary>
    public static string InstallCommandOf(SoftwareItem item) =>
        !string.IsNullOrWhiteSpace(item.InstallCommand) ? item.InstallCommand.Trim() : UsualInstallCommand(item);

    /// <summary>The usual install command: winget for a program with its id, its package manager's for a library ("" = none).</summary>
    public static string UsualInstallCommand(SoftwareItem item)
    {
        if (item.Kind == SoftwareKind.Program && !string.IsNullOrWhiteSpace(item.WingetId)) return $"winget install --id {item.WingetId.Trim()} -e";
        if (item.Kind == SoftwareKind.Library && SoftwareFlavors.ManagerOf(item.Flavor) is { Install.Length: > 0 } m && PackageName(item).Length > 0)
            return m.Install.Replace("{name}", PackageName(item));
        return "";
    }

    /// <summary>How it's checked (code 0 = installed): your own command, else the usual one ("" = none).</summary>
    public static string CheckCommandOf(SoftwareItem item) =>
        !string.IsNullOrWhiteSpace(item.CheckCommand) ? item.CheckCommand.Trim() : UsualCheckCommand(item);

    /// <summary>The usual check: winget's for a program with its id, its package manager's for a library ("" = none).</summary>
    public static string UsualCheckCommand(SoftwareItem item)
    {
        if (item.Kind == SoftwareKind.Program && !string.IsNullOrWhiteSpace(item.WingetId)) return $"winget list --id {item.WingetId.Trim()} -e";
        if (item.Kind == SoftwareKind.Library && SoftwareFlavors.ManagerOf(item.Flavor) is { Check.Length: > 0 } m && PackageName(item).Length > 0)
            return m.Check.Replace("{name}", PackageName(item));
        return "";
    }

    /// <summary>How it's updated (1.5.14): your own command, else the usual one ("" = none).</summary>
    public static string UpdateCommandOf(SoftwareItem item) =>
        !string.IsNullOrWhiteSpace(item.UpdateCommand) ? item.UpdateCommand.Trim() : UsualUpdateCommand(item);

    /// <summary>The usual update command: winget's for a program with its id, its package manager's for a library ("" = none).</summary>
    public static string UsualUpdateCommand(SoftwareItem item)
    {
        if (item.Kind == SoftwareKind.Program && !string.IsNullOrWhiteSpace(item.WingetId)) return $"winget upgrade --id {item.WingetId.Trim()} -e";
        if (item.Kind == SoftwareKind.Library && SoftwareFlavors.ManagerOf(item.Flavor) is { Update.Length: > 0 } m && PackageName(item).Length > 0)
            return m.Update.Replace("{name}", PackageName(item));
        return "";
    }

    /// <summary>
    /// The packages in a pip requirements file (1.5.14): "requests>=2.31", "pandas[excel]==2.2 ; python_version>'3.8'" →
    /// requests, pandas. Comments, options (-r, -e, --index-url) and links are left out; each name once.
    /// </summary>
    public static List<string> ReadRequirements(string text)
    {
        var names = new List<string>();
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            // a link with its name ("git+https://…/x.git#egg=name"): the name
            int egg = line.IndexOf("#egg=", StringComparison.OrdinalIgnoreCase);
            if (egg >= 0 && line.Contains("://", StringComparison.Ordinal)) line = line[(egg + 5)..].Split('&')[0];
            // a comment: "#" at the start, or after a space or a tab
            for (int i = 1; i < line.Length; i++)
                if (line[i] == '#' && char.IsWhiteSpace(line[i - 1])) { line = line[..i].Trim(); break; }
            // "name @ https://…" (a package from a link): its name
            int at = line.IndexOf(" @ ", StringComparison.Ordinal);
            if (at > 0) line = line[..at].Trim();
            // comments, options (-r, -e, --index-url), links, and files (a folder "./x", a wheel "C:\wheels\x.whl", an archive)
            if (line.Length == 0 || line[0] is '#' or '-' or '.' or '/' or '\\' || line.Contains("://", StringComparison.Ordinal)
                || (line.Length > 1 && line[1] == ':')
                || new[] { ".whl", ".zip", ".tar.gz", ".tgz" }.Any(ext => line.EndsWith(ext, StringComparison.OrdinalIgnoreCase))) continue;
            int end = 0;
            while (end < line.Length && (char.IsLetterOrDigit(line[end]) || line[end] is '-' or '_' or '.')) end++;
            var name = line[..end].Trim('.', '-', '_');
            if (name.Length > 0 && !names.Any(n => SamePackage(n, name))) names.Add(name);
        }
        return names;
    }

    /// <summary>The same Python package: pip doesn't tell "-", "_" and "." or capitals apart ("Pillow" = "pillow", "ruamel_yaml" = "ruamel.yaml").</summary>
    public static bool SamePackage(string a, string b)
    {
        static string Norm(string s) => new(s.Trim().ToLowerInvariant().Select(c => c is '_' or '.' ? '-' : c).ToArray());
        return Norm(a) == Norm(b);
    }

    /// <summary>The usual way to tell for a new entry of this kind.</summary>
    public static SoftwareDetect DefaultDetect(SoftwareItem item) => item.Kind switch
    {
        SoftwareKind.Program => SoftwareDetect.WindowsList,
        SoftwareKind.Script => SoftwareDetect.File,
        _ => CheckCommandOf(item).Length > 0 ? SoftwareDetect.Command : SoftwareDetect.Hand
    };

    /// <summary>
    /// The command line that runs a script (or a program's file) with its arguments: your own "run with" ({file}, {args}),
    /// else its language's; "" when the file is simply opened with its program.
    /// </summary>
    public static string RunCommandOf(SoftwareItem item, string file)
    {
        var template = !string.IsNullOrWhiteSpace(item.RunWith) ? item.RunWith.Trim()
            : SoftwareFlavors.LanguageOf(item.Flavor.Length > 0 ? item.Flavor : SoftwareFlavors.LanguageForFile(file))?.Run ?? "";
        if (template.Length == 0) return "";
        return template.Replace("{file}", file).Replace("{args}", Expand(item.Arguments)).Trim();
    }

    /// <summary>
    /// The command line a script runs with from <paramref name="file"/> (its file at a place, filled in): "" when the file
    /// simply opens with its program — or when there's no file and "run with" doesn't stand on its own.
    /// </summary>
    public static string RunCommandAt(SoftwareItem item, string file)
    {
        if (file.Length == 0 && !string.IsNullOrWhiteSpace(item.RunWith) && !item.RunWith.Contains("{file}", StringComparison.Ordinal)) return RunCommandOf(item, "");
        return file.Length == 0 ? "" : RunCommandOf(item, file);
    }

    /// <summary>Where a script runs: its own folder, unless one is set.</summary>
    public static string FolderFor(SoftwareItem item, string file)
    {
        var set = Expand(item.WorkingFolder);
        if (set.Length > 0 && Directory.Exists(set)) return set;
        var own = Path.GetDirectoryName(file);
        return !string.IsNullOrEmpty(own) && Directory.Exists(own) ? own : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    }

    // ----- running things -----

#if DEBUG
    /// <summary>Tests: what would have been started in a window (instead, an invisible process that ends at once).</summary>
    public static Action<string, string, bool>? WindowCatcher { get; set; }
#endif

    /// <summary>
    /// Starts a command in a console window of its own that stays open afterwards, so you can read what it said (as
    /// administrator when asked: Windows asks first). The window's process — it ends when the window is closed — or null
    /// when it couldn't start (or you said no to Windows).
    /// </summary>
    public static Process? StartWindow(string command, string folder, bool admin, string title)
    {
        var safeTitle = new string((title.Length > 0 ? title : "Satchel").Where(c => c is not ('&' or '|' or '<' or '>' or '^' or '"' or '%')).ToArray());
#if DEBUG
        if (WindowCatcher is { } catcher)
        {
            catcher(command, folder, admin);
            return Process.Start(new ProcessStartInfo("cmd.exe", "/d /c exit 0") { UseShellExecute = false, CreateNoWindow = true });
        }
#endif
        try
        {
            return Process.Start(new ProcessStartInfo("cmd.exe", $"/d /s /k \"title {safeTitle} & {command}\"")
            {
                UseShellExecute = true,
                WorkingDirectory = folder,
                Verb = admin ? "runas" : ""
            });
        }
        catch (System.ComponentModel.Win32Exception) { return null; } // e.g. "no" to Windows' administrator question
    }

    /// <summary>Opens a file with the program Windows uses for it.</summary>
    public static bool OpenWithItsProgram(string file, string folder)
    {
#if DEBUG
        if (WindowCatcher is { } catcher) { catcher("open " + file, folder, false); return true; }
#endif
        try
        {
            Process.Start(new ProcessStartInfo(file) { UseShellExecute = true, WorkingDirectory = folder });
            return true;
        }
        catch (System.ComponentModel.Win32Exception) { return false; }
    }

    /// <summary>
    /// Runs a command out of sight and hands over what it writes, line by line; the exit code at the end (null when it
    /// couldn't start, was stopped, or ran out of time).
    /// </summary>
    public static async Task<int?> RunHiddenAsync(string command, string folder, Action<string>? output, TimeSpan? timeout, CancellationToken ct,
        Action<Process>? started = null)
    {
        // UTF-8 for what the tools print (cmd's own code page would mangle names)
        var psi = new ProcessStartInfo("cmd.exe", $"/d /s /c \"chcp 65001>nul & {command}\"")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            WorkingDirectory = folder,
        };
        psi.Environment["PYTHONIOENCODING"] = "utf-8";
        psi.Environment["PYTHONUTF8"] = "1";
        using var process = new Process { StartInfo = psi, EnableRaisingEvents = true };
        if (output != null)
        {
            process.OutputDataReceived += (_, e) => { if (e.Data != null) output(e.Data); };
            process.ErrorDataReceived += (_, e) => { if (e.Data != null) output(e.Data); };
        }
        try
        {
            if (!process.Start()) return null;
        }
        catch (System.ComponentModel.Win32Exception) { return null; }
        started?.Invoke(process);
        process.StandardInput.Close(); // nothing will be typed: a script that asks gets no answer instead of waiting forever
        if (output != null)
        {
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
        }
        else
        {
            _ = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
            _ = process.StandardError.ReadToEndAsync(CancellationToken.None);
        }
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        if (timeout is { } t) limit.CancelAfter(t);
        try
        {
            await process.WaitForExitAsync(limit.Token);
            process.WaitForExit(); // the last lines of output
            return process.ExitCode;
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); } catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            return null;
        }
    }

    /// <summary>Runs a check command: true = it ended with code 0 (installed), false = another code, null = it couldn't tell.</summary>
    public static async Task<bool?> CheckAsync(string command, CancellationToken ct = default)
    {
        var code = await RunHiddenAsync(command, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), null, TimeSpan.FromSeconds(45), ct);
        return code == null ? null : code == 0;
    }
}
