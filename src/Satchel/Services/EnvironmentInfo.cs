using System.IO;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Satchel.Services;

/// <summary>2.0.0: a folder on PATH, in the order Windows looks — where it's from, as written, made real, what's wrong.</summary>
public sealed record PathEntry
{
    /// <summary>1, 2… in the order Windows looks: every account's first, then yours.</summary>
    public required int Number { get; init; }
    /// <summary>"machine" (every account's) or "user" (yours).</summary>
    public required string Scope { get; init; }
    /// <summary>As written (%SystemRoot%\system32).</summary>
    public required string Written { get; init; }
    /// <summary>Made real (C:\Windows\system32); "" for an empty entry.</summary>
    public required string Folder { get; init; }
    public bool IsEmpty { get; init; }
    public bool IsMissing { get; init; }
    /// <summary>The number of the same folder earlier on (0: none) — this one is never looked in.</summary>
    public int TwiceOf { get; init; }

    public bool IsTwice => TwiceOf > 0;
    public bool HasProblem => IsEmpty || IsMissing || IsTwice;
    public bool IsMine => Scope == "user";
    public string ScopeText => IsMine ? "Yours" : "Every account";
    /// <summary>Made real, when that isn't how it's written.</summary>
    public string FolderText => !IsEmpty && !string.Equals(Written, Folder, StringComparison.OrdinalIgnoreCase) ? Folder : "";
    public string ProblemText => IsEmpty ? "An empty entry" : IsMissing ? "The folder isn't there" : IsTwice ? $"Listed twice — the same as {TwiceOf}" : "";
}

/// <summary>2.0.0: an environment variable as written (yours or every account's).</summary>
public sealed record EnvVariable(string Name, string Value, string Scope)
{
    public bool IsMine => Scope == "user";
    /// <summary>A key, a token, a password… — its value is hidden until it's asked for.</summary>
    public bool LooksSecret => EnvironmentInfo.LooksSecret(Name, Value);
}

/// <summary>2.0.0: a file a command finds on PATH — the first runs, the rest are hidden behind it.</summary>
public sealed record WhichMatch(string File, int Number, bool Runs)
{
    /// <summary>Windows' app alias (WindowsApps): opens the Store when the real program isn't installed from there.</summary>
    public bool IsStoreAlias => System.IO.Path.GetDirectoryName(File)?.EndsWith(@"\Microsoft\WindowsApps", StringComparison.OrdinalIgnoreCase) == true;
    public string Text => (Runs ? "Runs" : "Hidden by the one above") + $" · PATH {Number}" + (IsStoreAlias ? " · a Store alias" : "");
}

/// <summary>2.0.0: a variable a script needs — typed on it, or found in its file — and whether it's set here.</summary>
/// <param name="State">"set", "restart" (set since Satchel started: scripts run from Satchel get it after a restart), "missing".</param>
public sealed record VariableNeed(string Name, string State, string Where, bool Found)
{
    public bool IsSet => State == "set";
    public bool IsMissing => State == "missing";
    public string Text => State switch
    {
        "set" => $"{Name} — set ({Where})",
        "restart" => $"{Name} — set ({Where}) since Satchel started: scripts run from here get it after a restart",
        _ => $"{Name} — not set on this computer"
    } + (Found ? " · used in the file" : "");
}

/// <summary>
/// 2.0.0, Software: PATH and environment variables on this PC — PATH's folders (every account's, then yours) with the
/// ones missing, empty or listed twice; which file a command runs; the variables; what a script needs set. Only read.
/// </summary>
public static class EnvironmentInfo
{
    /// <summary>Tests: (every account's PATH, yours, the variables) instead of this PC's.</summary>
    internal static Func<(string Machine, string User, IReadOnlyList<EnvVariable> Variables)>? ForTests { get; set; }

    private const string MachineKey = @"SYSTEM\CurrentControlSet\Control\Session Manager\Environment";
    private const string UserKey = "Environment";

    /// <summary>PATH (both, as written) and the variables — this PC's, read from where Windows keeps them.</summary>
    public static (string Machine, string User, List<EnvVariable> Variables) Read()
    {
        if (ForTests?.Invoke() is { } t) return (t.Machine, t.User, t.Variables.ToList());
        string machinePath = "", userPath = "";
        var variables = new List<EnvVariable>();
        void From(RegistryKey root, string path, string scope, ref string pathValue)
        {
            try
            {
                using var key = root.OpenSubKey(path);
                if (key == null) return;
                foreach (var name in key.GetValueNames())
                {
                    if (string.IsNullOrEmpty(name) || key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is not string value) continue;
                    if (name.Equals("Path", StringComparison.OrdinalIgnoreCase)) pathValue = value;
                    else variables.Add(new EnvVariable(name, value, scope));
                }
            }
            catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException) { }
        }
        From(Registry.LocalMachine, MachineKey, "machine", ref machinePath);
        From(Registry.CurrentUser, UserKey, "user", ref userPath);
        return (machinePath, userPath, variables.OrderBy(v => v.IsMine ? 0 : 1).ThenBy(v => v.Name, StringComparer.OrdinalIgnoreCase).ToList());
    }

    /// <summary>PATH's folders in the order Windows looks (every account's, then yours), each made real and looked at.</summary>
    public static List<PathEntry> PathEntries(string machine, string user, Func<string, bool>? folderExists = null)
    {
        // a network folder isn't looked for: one that can't be reached keeps Windows waiting for many seconds
        folderExists ??= folder => folder.StartsWith(@"\\", StringComparison.Ordinal) || Directory.Exists(folder);
        var list = new List<PathEntry>();
        var seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var (raw, scope) in new[] { (machine, "machine"), (user, "user") })
        {
            var parts = (raw ?? "").Split(';').ToList();
            // a ; at the very end is how many write it, not an empty folder
            if (parts.Count > 0 && parts[^1].Trim().Length == 0) parts.RemoveAt(parts.Count - 1);
            foreach (var part in parts)
            {
                var written = part.Trim();
                int number = list.Count + 1;
                if (written.Trim('"').Length == 0)
                {
                    list.Add(new PathEntry { Number = number, Scope = scope, Written = written, Folder = "", IsEmpty = true });
                    continue;
                }
                var folder = Environment.ExpandEnvironmentVariables(written.Trim('"'));
                var key = Normal(folder);
                int twice = seen.TryGetValue(key, out var first) ? first : 0;
                if (twice == 0) seen[key] = number;
                list.Add(new PathEntry { Number = number, Scope = scope, Written = written, Folder = folder, IsMissing = !folderExists(folder), TwiceOf = twice });
            }
        }
        return list;
    }

    /// <summary>The same folder however it's written: C:\Tools, c:\tools\ and C:\Tools\. are one.</summary>
    private static string Normal(string folder)
    {
        var f = folder.Trim();
        try { f = Path.GetFullPath(f); }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) { }
        return f.Length > 3 ? f.TrimEnd('\\', '/') : f;
    }

    /// <summary>The files a command finds on PATH, in order (with PATHEXT when it has no extension) — the first runs.</summary>
    public static List<WhichMatch> Which(string command, IReadOnlyList<PathEntry> path, string? pathExt = null, Func<string, bool>? fileExists = null)
    {
        fileExists ??= File.Exists;
        var list = new List<WhichMatch>();
        var name = command.Trim().Trim('"');
        if (name.Length == 0 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return list;
        var exts = (pathExt ?? Environment.GetEnvironmentVariable("PATHEXT") ?? ".COM;.EXE;.BAT;.CMD")
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        List<string> tries = Path.HasExtension(name) && exts.Any(e => name.EndsWith(e, StringComparison.OrdinalIgnoreCase)) ? [name] : exts.Select(e => name + e.ToLowerInvariant()).ToList();
        foreach (var entry in path.Where(p => !p.IsEmpty && !p.IsTwice && !p.IsMissing))
            foreach (var file in tries.Select(t => Path.Combine(entry.Folder, t)))
                if (fileExists(file)) list.Add(new WhichMatch(file, entry.Number, list.Count == 0));
        return list;
    }

    private static readonly string[] SecretWords = ["KEY", "TOKEN", "SECRET", "PASSWORD", "PASSWD", "PWD", "CREDENTIAL", "AUTH", "PRIVATE", "SIGNATURE", "CONNECTIONSTRING", "CONN_STR"];
    private static readonly string[] SecretStarts = ["ghp_", "gho_", "github_pat_", "glpat-", "sk-", "xoxb-", "xoxp-", "AKIA", "AIza"];

    /// <summary>A name like a key's, a token's, a password's — or a value that starts like one.</summary>
    public static bool LooksSecret(string name, string value)
    {
        var n = name.ToUpperInvariant();
        return SecretWords.Any(w => n.Contains(w, StringComparison.Ordinal)) || SecretStarts.Any(s => value.StartsWith(s, StringComparison.Ordinal));
    }

    /// <summary>Windows' own, always set — not worth saying a script needs them.</summary>
    private static readonly HashSet<string> WindowsOwn = new(StringComparer.OrdinalIgnoreCase)
    {
        "PATH", "PATHEXT", "TEMP", "TMP", "USERPROFILE", "USERNAME", "USERDOMAIN", "APPDATA", "LOCALAPPDATA", "PROGRAMDATA", "PROGRAMFILES",
        "PROGRAMFILES(X86)", "COMMONPROGRAMFILES", "SYSTEMROOT", "SYSTEMDRIVE", "WINDIR", "COMPUTERNAME", "HOMEDRIVE", "HOMEPATH", "PUBLIC",
        "COMSPEC", "OS", "PROCESSOR_ARCHITECTURE", "NUMBER_OF_PROCESSORS", "PSMODULEPATH", "ALLUSERSPROFILE", "ONEDRIVE", "LOGONSERVER", "DATE", "TIME",
        "CD", "RANDOM", "ERRORLEVEL", "PWD", "HOME"
    };

    private static readonly Regex PowerShellVar = new(@"\$env:([A-Za-z_][A-Za-z0-9_]*)|\[(?:System\.)?Environment\]::GetEnvironmentVariable\(\s*['""]([^'""]+)['""]", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex PythonVar = new(@"(?:environ\[\s*|environ\.get\(\s*|getenv\(\s*)['""]([A-Za-z_][A-Za-z0-9_]*)['""]", RegexOptions.Compiled);
    private static readonly Regex BatchVar = new(@"(?<!%)%([A-Za-z_][A-Za-z0-9_]*)%", RegexOptions.Compiled);
    private static readonly Regex NodeVar = new(@"process\.env\.([A-Za-z_][A-Za-z0-9_]*)|process\.env\[\s*['""]([^'""]+)['""]\s*\]", RegexOptions.Compiled);

    /// <summary>The variables a script's text reads (PowerShell, Python, batch, JavaScript), Windows' own left out — in the order met.</summary>
    public static List<string> UsedIn(string text, string fileName)
    {
        var ext = Path.GetExtension(fileName).ToLowerInvariant();
        var regex = ext switch
        {
            ".ps1" or ".psm1" => PowerShellVar,
            ".py" or ".pyw" => PythonVar,
            ".bat" or ".cmd" => BatchVar,
            ".js" or ".mjs" or ".cjs" or ".ts" => NodeVar,
            _ => null
        };
        if (regex == null) return [];
        var names = new List<string>();
        foreach (Match m in regex.Matches(text))
        {
            var name = m.Groups.Cast<Group>().Skip(1).FirstOrDefault(g => g.Success)?.Value ?? "";
            if (name.Length > 0 && !WindowsOwn.Contains(name) && !names.Contains(name, StringComparer.OrdinalIgnoreCase)) names.Add(name);
        }
        return names;
    }

    /// <summary>Names typed on a script: separated by commas, semicolons or spaces ($env:NAME and %NAME% read as NAME).</summary>
    public static List<string> Names(string? typed) =>
        (typed ?? "").Split([',', ';', ' ', '\t', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(n => n.Trim('$', '%')).Select(n => n.StartsWith("env:", StringComparison.OrdinalIgnoreCase) ? n[4..] : n)
            .Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>Set or not: in Satchel's own (this session's) variables, yours, every account's.</summary>
    public static VariableNeed StateOf(string name, bool found, string? session, string? user, string? machine)
    {
        var where = user != null ? "yours" : machine != null ? "every account's" : "this session only";
        if (session != null) return new VariableNeed(name, "set", where, found);
        return user != null || machine != null ? new VariableNeed(name, "restart", where, found) : new VariableNeed(name, "missing", "", found);
    }

    /// <summary>Set or not on this PC (read now: yours and every account's from where Windows keeps them).</summary>
    public static VariableNeed StateOf(string name, bool found) =>
        StateOf(name, found, Environment.GetEnvironmentVariable(name), Safe(() => Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.User)),
            Safe(() => Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.Machine)));

    private static string? Safe(Func<string?> read)
    {
        try { return read(); }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException) { return null; }
    }
}
