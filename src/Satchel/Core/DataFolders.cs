using System.Diagnostics;
using System.IO;
using System.Text.Json;

namespace Satchel.Core;

/// <summary>
/// Data folders as profiles (1.5.13): the data folder Satchel opens — the usual one next to it ("Data"), or another picked
/// with the gear on the sign-in window. Each folder is a Satchel of its own: its own password, its own everything. Which
/// one is open, and the ones used before, are kept in a small file next to Satchel.exe (<see cref="FileName"/>) — never in
/// a data folder, so every folder can be switched to from any other. A folder that isn't there (a drive not plugged in,
/// a folder moved or deleted) or can't be written to is never opened: Satchel opens the usual folder and says why on the
/// sign-in window. Folders inside Satchel's own folder (or on its flash drive) are kept as {Satchel}\… ({Drive}\…), so
/// they're found again when the drive letter changes.
/// </summary>
public static class DataFolders
{
    /// <summary>A data folder used before, with a name of your own ("Work", "Family").</summary>
    public sealed class Folder
    {
        public string Name { get; set; } = "";
        /// <summary>Kept as {Satchel}\…, {Drive}\… or a full path.</summary>
        public string Path { get; set; } = "";
    }

    /// <summary>What the file next to Satchel.exe holds.</summary>
    public sealed class Book
    {
        /// <summary>The folder to open ("" = the usual one).</summary>
        public string Current { get; set; } = "";
        public List<Folder> Folders { get; set; } = [];
    }

    public const string FileName = "Satchel.profiles.json";
    public const string DefaultName = "Default";

    /// <summary>The file of data folders (next to Satchel.exe; tests put it elsewhere).</summary>
    public static string BookPath { get; internal set; } = System.IO.Path.Combine(AppContext.BaseDirectory, FileName);

    /// <summary>The usual data folder, next to Satchel.exe (tests put it elsewhere).</summary>
    public static string DefaultFolder { get; internal set; } = System.IO.Path.Combine(AppContext.BaseDirectory, "Data");

    /// <summary>Why the folder picked last time wasn't opened this time (null: it was, or none was picked).</summary>
    public static string? Problem { get; private set; }

    /// <summary>The problem, the first time it's asked for (the first sign-in window says it; locking again doesn't).</summary>
    public static string? TakeProblem()
    {
        if (_problemTaken) return null;
        _problemTaken = true;
        return Problem;
    }

    private static bool _problemTaken;

    /// <summary>The folder was given with --data: switching is off (the command line says which folder).</summary>
    public static bool IsFixed { get; internal set; }

    /// <summary>The usual folder is open.</summary>
    public static bool IsDefault => Same(AppPaths.DataDirectory, DefaultFolder);

    /// <summary>The open folder's name: "Default", or the one you gave it.</summary>
    public static string CurrentName => IsDefault ? DefaultName : NameOf(Read(), AppPaths.DataDirectory);

    // ----- the file -----

    public static Book Read()
    {
        try
        {
            if (!File.Exists(BookPath)) return new Book();
            return JsonSerializer.Deserialize<Book>(File.ReadAllText(BookPath)) ?? new Book();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            // a broken file: as if there were none (the usual folder opens)
            return new Book();
        }
    }

    /// <summary>Keeps the file (false: it couldn't be written — a write-protected drive).</summary>
    public static bool Write(Book book)
    {
        try
        {
            File.WriteAllText(BookPath, JsonSerializer.Serialize(book, new JsonSerializerOptions { WriteIndented = true }));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    // ----- paths that keep working when the drive letter changes -----

    private static string SatchelFolder => AppPaths.AppDirectory.TrimEnd('\\', '/');
    private static string DriveRoot => (System.IO.Path.GetPathRoot(AppPaths.AppDirectory) ?? "").TrimEnd('\\', '/');

    /// <summary>A folder as it's kept: {Satchel}\… inside Satchel's folder, {Drive}\… elsewhere on its flash drive, else as it is.</summary>
    public static string Shorten(string folder)
    {
        string full;
        try { full = System.IO.Path.GetFullPath(folder.Trim().Trim('"')).TrimEnd('\\', '/'); }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) { return folder.Trim(); }
        var app = SatchelFolder + "\\";
        if (full.StartsWith(app, StringComparison.OrdinalIgnoreCase)) return "{Satchel}\\" + full[app.Length..];
        var drive = DriveRoot + "\\";
        if (AppPaths.IsRemovableDrive && drive.Length > 1 && full.StartsWith(drive, StringComparison.OrdinalIgnoreCase)) return "{Drive}\\" + full[drive.Length..];
        return full;
    }

    /// <summary>A kept folder made real ("" stays "").</summary>
    public static string Expand(string? kept)
    {
        if (string.IsNullOrWhiteSpace(kept)) return "";
        var s = kept.Trim().Trim('"')
            .Replace("{Satchel}", SatchelFolder, StringComparison.OrdinalIgnoreCase)
            .Replace("{Drive}", DriveRoot, StringComparison.OrdinalIgnoreCase);
        s = Environment.ExpandEnvironmentVariables(s);
        try { return System.IO.Path.GetFullPath(s).TrimEnd('\\', '/'); }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) { return s; }
    }

    /// <summary>The same folder (any case, a trailing \ or not).</summary>
    public static bool Same(string? a, string? b)
    {
        if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b)) return false;
        try
        {
            return string.Equals(System.IO.Path.GetFullPath(a).TrimEnd('\\', '/'), System.IO.Path.GetFullPath(b).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) { return false; }
    }

    /// <summary>The name you gave a folder (its own folder name when it has none).</summary>
    public static string NameOf(Book book, string folder)
    {
        if (Same(folder, DefaultFolder)) return DefaultName;
        var known = book.Folders.FirstOrDefault(f => Same(Expand(f.Path), folder));
        if (known is { Name.Length: > 0 }) return known.Name.Trim();
        var name = System.IO.Path.GetFileName(folder.TrimEnd('\\', '/'));
        return string.IsNullOrEmpty(name) ? folder : name;
    }

    // ----- is a folder usable -----

    /// <summary>Why a folder can't be opened ("isn't there", "can't be written to"; null: it can).</summary>
    public static string? ProblemWith(string folder)
    {
        if (string.IsNullOrWhiteSpace(folder)) return "isn't set";
        try
        {
            if (!Directory.Exists(folder)) return "isn't there";
            var probe = System.IO.Path.Combine(folder, $".satchel-check-{Environment.ProcessId}");
            File.WriteAllText(probe, "");
            File.Delete(probe);
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return "can't be written to";
        }
    }

    /// <summary>Satchel's data is in it already (its database).</summary>
    public static bool HasData(string folder)
    {
        try { return File.Exists(System.IO.Path.Combine(folder, "satchel.db")); }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException) { return false; }
    }

    // ----- at start -----

    /// <summary>
    /// The folder to open at start: the one picked last time — or the usual one when none was picked, or the one picked
    /// isn't there or can't be written to (then <see cref="Problem"/> says why, and the usual one is kept as picked: it
    /// stays in the list for when it's back).
    /// </summary>
    public static string Resolve()
    {
        Problem = null;
        var book = Read();
        if (string.IsNullOrWhiteSpace(book.Current)) return DefaultFolder;
        var folder = Expand(book.Current);
        if (Same(folder, DefaultFolder)) return DefaultFolder;
        if (ProblemWith(folder) is { } why)
        {
            Problem = $"The data folder “{NameOf(book, folder)}” {why} ({folder}) — Satchel opened the default one. When it's back, pick it with the gear.";
            // back to the default; the folder stays in the list
            if (!book.Folders.Any(f => Same(Expand(f.Path), folder))) book.Folders.Add(new Folder { Name = NameOf(book, folder), Path = book.Current });
            book.Current = "";
            Write(book);
            return DefaultFolder;
        }
        return folder;
    }

    // ----- switching -----

    /// <summary>Tests: what would be opened (no restart happens).</summary>
    public static Action<string>? RestartCatcher { get; set; }

    /// <summary>
    /// Opens Satchel again on another data folder ("" or the usual folder: the default). It's kept for next time first;
    /// null when that worked, else what went wrong (nothing changes then).
    /// </summary>
    public static string? SwitchTo(string folder, string? name = null)
    {
        if (IsFixed) return "This Satchel was started with --data, so its data folder can't be changed here";
        bool toDefault = string.IsNullOrWhiteSpace(folder) || Same(folder, DefaultFolder);
        if (!toDefault && ProblemWith(folder) is { } why) return $"That folder {why}";
        var book = Read();
        if (toDefault) book.Current = "";
        else
        {
            var kept = Shorten(folder);
            book.Current = kept;
            var known = book.Folders.FirstOrDefault(f => Same(Expand(f.Path), folder));
            if (known == null) book.Folders.Add(new Folder { Name = string.IsNullOrWhiteSpace(name) ? NameOf(book, folder) : name.Trim(), Path = kept });
            else if (!string.IsNullOrWhiteSpace(name)) known.Name = name.Trim();
        }
        if (!Write(book)) return "The list of data folders next to Satchel.exe couldn't be saved (is the drive write-protected?)";
        Restart(toDefault ? DefaultFolder : folder);
        return null;
    }

    /// <summary>Forgets a folder in the list (its files stay where they are).</summary>
    public static void Forget(string folder)
    {
        var book = Read();
        book.Folders.RemoveAll(f => Same(Expand(f.Path), folder));
        if (Same(Expand(book.Current), folder)) book.Current = "";
        Write(book);
    }

    /// <summary>Gives a folder in the list another name.</summary>
    public static void Rename(string folder, string name)
    {
        var book = Read();
        var known = book.Folders.FirstOrDefault(f => Same(Expand(f.Path), folder));
        if (known == null) book.Folders.Add(known = new Folder { Path = Shorten(folder) });
        known.Name = name.Trim();
        Write(book);
    }

    /// <summary>Satchel closes and opens again (on the folder now kept); it waits for this one to close first.</summary>
    private static void Restart(string folder)
    {
        if (RestartCatcher is { } catcher)
        {
            catcher(folder);
            return;
        }
        var exe = Environment.ProcessPath;
        if (string.IsNullOrEmpty(exe)) return;
        var start = new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = AppPaths.AppDirectory };
#if DEBUG
        // tests start again with their own list of folders, their own usual folder and what they check afterwards
        var args = Environment.GetCommandLineArgs();
        for (int i = 1; i < args.Length; i++)
        {
            if (args[i] is "--debug-data-book" or "--debug-default-data" or "--debug-password" or "--debug-theme" && i + 1 < args.Length)
            {
                start.ArgumentList.Add(args[i]);
                start.ArgumentList.Add(args[++i]);
            }
            // what the Satchel opened again checks (never the check that switched: it would switch again)
            else if (args[i] is "--debug-v1513-then" && i + 1 < args.Length)
            {
                start.ArgumentList.Add("--debug-v1513-after");
                start.ArgumentList.Add(args[++i]);
            }
            else if (args[i] is "--debug-exit") start.ArgumentList.Add(args[i]);
        }
#endif
        start.ArgumentList.Add("--wait-for");
        start.ArgumentList.Add(Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Process.Start(start);
        App.Quitting = true;
        System.Windows.Application.Current?.Shutdown();
    }
}
