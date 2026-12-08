using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using Microsoft.Win32;
using Satchel.Models;

namespace Satchel.Services;

/// <summary>2.0.0: something Windows starts as you sign in, as read from where it's set (nothing here changes it).</summary>
public sealed record StartupEntry
{
    /// <summary>Its name there: the registry value's name, the shortcut's file name without ".lnk", or the app's.</summary>
    public required string Name { get; init; }
    /// <summary>What it runs, as written there (a shortcut: its target and arguments; an app: its package and task).</summary>
    public required string Command { get; init; }
    /// <summary>"user-run", "machine-run", "machine-run32", "user-folder", "common-folder", "app".</summary>
    public required string Source { get; init; }
    /// <summary>The file it starts, with %VARIABLES% made real ("" when the command doesn't say).</summary>
    public string ExePath { get; init; } = "";
    public string Arguments { get; init; } = "";
    /// <summary>Turned off (in Task Manager, or Settings → Apps → Startup): Windows doesn't start it.</summary>
    public bool IsOff { get; init; }
    /// <summary>The file it starts isn't there any more.</summary>
    public bool FileMissing { get; init; }

    public string SourceText => Source switch
    {
        "user-run" => "Registry · your account",
        "machine-run" => "Registry · every account",
        "machine-run32" => "Registry · every account (32-bit)",
        "user-folder" => "Startup folder · your account",
        "common-folder" => "Startup folder · every account",
        "app" => "App startup task · your account",
        _ => Source
    };
}

/// <summary>A startup place as read, before it's made sense of (tests make these up).</summary>
/// <param name="Command">A registry value's command, a Startup folder file's path, an app's package and task; empty for a shortcut.</param>
/// <param name="Off">Turned off (Task Manager's StartupApproved bytes, an app task's state).</param>
/// <param name="LinkFile">A shortcut in a Startup folder: read for what it starts.</param>
public sealed record StartupRaw(string Source, string Name, string Command, bool Off, string? LinkFile = null);

/// <summary>
/// 2.0.0, Software: what starts with Windows on this PC — the Run keys (yours, every account's, 32-bit), the Startup
/// folders and apps' startup tasks, with what's turned off. Only read: nothing is changed.
/// </summary>
public static class StartupApps
{
    /// <summary>Tests: what's read instead of this PC's registry and Startup folders.</summary>
    internal static Func<IReadOnlyList<StartupRaw>>? ForTests { get; set; }

    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Run32Key = @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run";
    private const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";
    private const string AppTasksKey = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\SystemAppData";

    /// <summary>What starts with Windows here, made sense of — by name, the ones turned off last.</summary>
    public static List<StartupEntry> Read() => Build(ForTests?.Invoke() ?? ReadRaw());

    /// <summary>This PC's startup places, as they are (read only).</summary>
    public static List<StartupRaw> ReadRaw()
    {
        var list = new List<StartupRaw>();
        using var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Default);
        ReadRun(list, Registry.CurrentUser, RunKey, "user-run", "Run");
        ReadRun(list, machine, RunKey, "machine-run", "Run");
        if (Environment.Is64BitOperatingSystem) ReadRun(list, machine, Run32Key, "machine-run32", "Run32");
        ReadFolder(list, Environment.GetFolderPath(Environment.SpecialFolder.Startup), Registry.CurrentUser, "user-folder");
        ReadFolder(list, Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), machine, "common-folder");
        ReadAppTasks(list);
        return list;
    }

    private static void ReadRun(List<StartupRaw> list, RegistryKey root, string path, string source, string approvedName)
    {
        try
        {
            using var key = root.OpenSubKey(path);
            if (key == null) return;
            foreach (var name in key.GetValueNames())
            {
                if (string.IsNullOrEmpty(name) || key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is not string command || command.Trim().Length == 0) continue;
                list.Add(new StartupRaw(source, name, command, IsTurnedOff(ApprovedBytes(root, approvedName, name))));
            }
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException) { }
    }

    private static void ReadFolder(List<StartupRaw> list, string folder, RegistryKey root, string source)
    {
        try
        {
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return;
            foreach (var file in Directory.EnumerateFiles(folder))
            {
                var name = Path.GetFileName(file);
                if (name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                bool off = IsTurnedOff(ApprovedBytes(root, "StartupFolder", name));
                if (name.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) list.Add(new StartupRaw(source, Path.GetFileNameWithoutExtension(name), "", off, file));
                else list.Add(new StartupRaw(source, name, file, off));
            }
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException) { }
    }

    /// <summary>Apps (the Store's and other app packages) that start as you sign in: each task's State — 2 or 4 on.</summary>
    private static void ReadAppTasks(List<StartupRaw> list)
    {
        try
        {
            using var apps = Registry.CurrentUser.OpenSubKey(AppTasksKey);
            if (apps == null) return;
            foreach (var package in apps.GetSubKeyNames())
            {
                using var app = apps.OpenSubKey(package);
                if (app == null) continue;
                foreach (var task in app.GetSubKeyNames())
                {
                    if (task.Equals("Schemas", StringComparison.OrdinalIgnoreCase)) continue;
                    using var t = app.OpenSubKey(task);
                    if (t?.GetValue("State") is not int state || state is < 0 or > 4) continue;
                    list.Add(new StartupRaw("app", AppName(package), package + "!" + task, state is not (2 or 4)));
                }
            }
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException) { }
    }

    /// <summary>"Microsoft.WindowsTerminal_8wekyb3d8bbwe" → "WindowsTerminal".</summary>
    public static string AppName(string package)
    {
        var name = package.Split('_')[0];
        var dot = name.LastIndexOf('.');
        return dot >= 0 && dot < name.Length - 1 ? name[(dot + 1)..] : name;
    }

    private static byte[]? ApprovedBytes(RegistryKey root, string subKey, string name)
    {
        try
        {
            using var key = root.OpenSubKey(ApprovedKey + subKey);
            return key?.GetValue(name) as byte[];
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return null;
        }
    }

    /// <summary>Task Manager's bytes: the first one odd (3, 7) is off; even (2, 6) — or none — is on.</summary>
    public static bool IsTurnedOff(byte[]? approved) => approved is { Length: > 0 } && (approved[0] & 1) == 1;

    public static List<StartupEntry> Build(IEnumerable<StartupRaw> raw)
    {
        var list = new List<StartupEntry>();
        foreach (var r in raw)
        {
            string command = r.Command, exe = "", args = "";
            if (r.LinkFile != null)
            {
                var (target, linkArgs) = ShellLinks.Read(r.LinkFile);
                exe = target.Length > 0 ? Environment.ExpandEnvironmentVariables(target) : "";
                args = linkArgs;
                command = target.Length == 0 ? r.LinkFile : (target.Contains(' ') ? $"\"{target}\"" : target) + (linkArgs.Length > 0 ? " " + linkArgs : "");
            }
            else if (r.Source is "user-folder" or "common-folder") exe = r.Command;
            else if (r.Source != "app") (exe, args) = SplitCommand(r.Command);
            list.Add(new StartupEntry
            {
                Name = r.Name, Command = command, Source = r.Source, ExePath = exe, Arguments = args, IsOff = r.Off,
                FileMissing = exe.Length > 0 && Path.IsPathRooted(exe) && !File.Exists(exe)
            });
        }
        return list.OrderBy(e => e.IsOff).ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>
    /// A command split into the file and the rest — with %VARIABLES% made real: "C:\Program Files\X\x.exe" --tray (quoted),
    /// C:\Program Files\X\x.exe -m (up to the .exe), or, like Windows, the shortest start ending at a space that's a file
    /// (else the first word).
    /// </summary>
    public static (string Exe, string Arguments) SplitCommand(string command)
    {
        var c = command.Trim();
        if (c.Length == 0) return ("", "");
        if (c[0] == '"')
        {
            int close = c.IndexOf('"', 1);
            return close > 0 ? (Expand(c[1..close]), c[(close + 1)..].Trim()) : (Expand(c[1..]), "");
        }
        int dot = c.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        int end = -1;
        if (dot > 0 && (dot + 4 == c.Length || c[dot + 4] == ' ')) end = dot + 4;
        else
        {
            for (int space = c.IndexOf(' '); space > 0 && end < 0; space = c.IndexOf(' ', space + 1))
                if (File.Exists(Expand(c[..space]))) end = space;
            if (end < 0) end = File.Exists(Expand(c)) || c.IndexOf(' ') < 0 ? c.Length : c.IndexOf(' ');
        }
        return (Expand(c[..end]), c[end..].Trim());
    }

    private static string Expand(string path) => Environment.ExpandEnvironmentVariables(path.Trim());

    /// <summary>
    /// The Software entry it is: one whose file here it starts (a script's file named in the command counts), else one by
    /// the same name — the entry's, or its name in Windows' list (one inside the other when both are 5 letters or more).
    /// </summary>
    public static SoftwareItem? MatchIn(IEnumerable<SoftwareItem> items, StartupEntry entry, Func<SoftwareItem, string> pathHere)
    {
        var list = items.Where(s => s.Kind != SoftwareKind.Library).ToList();
        // powershell -File x.ps1, wscript x.vbs…: the script is what starts, not PowerShell
        var exeName = entry.ExePath.Length > 0 ? Path.GetFileNameWithoutExtension(entry.ExePath) : "";
        bool host = Hosts.Contains(exeName);
        foreach (var s in list)
        {
            var path = pathHere(s);
            if (path.Length == 0) continue;
            if (!host && entry.ExePath.Length > 0 && string.Equals(Normal(path), Normal(entry.ExePath), StringComparison.OrdinalIgnoreCase)) return s;
            if (s.Kind == SoftwareKind.Script && entry.Arguments.Contains(path, StringComparison.OrdinalIgnoreCase)) return s;
        }
        var names = new[] { entry.Name, host ? "" : exeName }.Select(Letters).Where(n => n.Length >= 3).Distinct().ToList();
        // the same name first; then one inside the other
        foreach (var exact in new[] { true, false })
            foreach (var s in list)
            {
                var theirs = new[] { s.Name, s.DetectName }.Select(Letters).Where(n => n.Length >= 3).ToList();
                if (names.Any(n => theirs.Any(t => t == n || (!exact && Math.Min(t.Length, n.Length) >= 5 && (t.Contains(n, StringComparison.Ordinal) || n.Contains(t, StringComparison.Ordinal))))))
                    return s;
            }
        return null;
    }

    /// <summary>Programs that run something else: the something else is what starts.</summary>
    private static readonly HashSet<string> Hosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "cmd", "powershell", "pwsh", "wscript", "cscript", "rundll32", "regsvr32", "mshta", "msiexec", "explorer", "conhost",
        "python", "pythonw", "py", "pyw", "node", "java", "javaw"
    };

    private static string Normal(string path)
    {
        try { return Path.GetFullPath(Expand(path.Trim('"'))); }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) { return path.Trim(); }
    }

    private static string Letters(string? text) => new((text ?? "").Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
}

/// <summary>2.0.0: Windows shortcuts (.lnk) — what one points at, and (for tests) one made.</summary>
public static class ShellLinks
{
    /// <summary>A shortcut's target (%VARIABLES% as written) and arguments — "" and "" when it can't be read.</summary>
    public static (string Target, string Arguments) Read(string lnk)
    {
        object? link = null;
        try
        {
            link = new ShellLinkObject();
            ((IPersistFile)link).Load(lnk, 0);
            var shell = (IShellLinkW)link;
            var target = new StringBuilder(1024);
            shell.GetPath(target, target.Capacity, IntPtr.Zero, 0x4); // SLGP_RAWPATH
            var args = new StringBuilder(4096);
            shell.GetArguments(args, args.Capacity);
            return (target.ToString(), args.ToString());
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or FileNotFoundException or UnauthorizedAccessException or ArgumentException)
        {
            return ("", "");
        }
        finally
        {
            if (link != null) Marshal.FinalReleaseComObject(link);
        }
    }

    /// <summary>Makes a shortcut (the tests' own, in their folder).</summary>
    public static void Write(string lnk, string target, string arguments = "")
    {
        object? link = null;
        try
        {
            link = new ShellLinkObject();
            var shell = (IShellLinkW)link;
            shell.SetPath(target);
            if (arguments.Length > 0) shell.SetArguments(arguments);
            ((IPersistFile)link).Save(lnk, true);
        }
        finally
        {
            if (link != null) Marshal.FinalReleaseComObject(link);
        }
    }

    [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLinkObject;

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
    private interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cch, IntPtr pfd, uint fFlags);
        void GetIDList(out IntPtr ppidl);
        void SetIDList(IntPtr pidl);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cch);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cch);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cch);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
        void GetHotkey(out short pwHotkey);
        void SetHotkey(short wHotkey);
        void GetShowCmd(out int piShowCmd);
        void SetShowCmd(int iShowCmd);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cch, out int piIcon);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, uint dwReserved);
        void Resolve(IntPtr hwnd, uint fFlags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
    }
}
