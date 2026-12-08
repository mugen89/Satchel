using System.IO;
using System.Security.Cryptography;
using System.Text;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;

namespace Satchel.Services;

/// <summary>2.0.0: a line of a comparison — the same (' '), added ('+'), taken out ('-'), or a run of the same left out ('…').</summary>
public sealed record DiffLine(char Kind, string Text, int? Old = null, int? New = null)
{
    public bool IsAdded => Kind == '+';
    public bool IsRemoved => Kind == '-';
    public bool IsGap => Kind == '…';
    public string Mark => Kind switch { '+' => "+", '-' => "−", _ => "" };
    public string Number => (New ?? Old)?.ToString() ?? "";
}

/// <summary>2.0.0: a settings file many people keep, offered when one is added.</summary>
public sealed record SettingsPreset(string Name, string Path, string Hint)
{
    public bool IsHere => File.Exists(SoftwareService.Expand(Path));
    public string Caption => (IsHere ? "Here · " : "Not on this computer · ") + Path;
}

/// <summary>2.0.0: a copy of a settings file, as the list shows it.</summary>
public sealed record SettingsCopyRow(SettingsVersion Copy, string Where, bool IsNewest, bool IsLikeHere)
{
    public string Title => $"{Where} · {Format.DateAndTime(Copy.TakenAt)}";
    public string Detail => string.Join(" · ", new[]
    {
        Format.Bytes(Copy.Size),
        Copy.Reason switch { "auto" => "kept when it changed", "before" => "the file there before a copy was put over it", _ => "" },
        IsLikeHere ? "the same as the file here" : ""
    }.Where(s => s.Length > 0));
}

/// <summary>
/// 2.0.0, Software: settings files kept with copies from each place. Reads a file (2 MB at most), tells copies apart by
/// their SHA-256, says how the file here stands against the copies, compares two line by line, and puts a copy in place.
/// </summary>
public static class SettingsFiles
{
    public const int MaxBytes = 2 * 1024 * 1024;
    /// <summary>The most lines a comparison shows.</summary>
    public const int MaxShown = 1500;

    public static IReadOnlyList<SettingsPreset> Presets { get; } = MakePresets();

    private static List<SettingsPreset> MakePresets()
    {
        string documents = SoftwareService.Shorten(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
        return
        [
            new("PowerShell profile", documents + @"\PowerShell\Microsoft.PowerShell_profile.ps1", "PowerShell 7"),
            new("Windows PowerShell profile", documents + @"\WindowsPowerShell\Microsoft.PowerShell_profile.ps1", "Windows PowerShell 5.1"),
            new("Git", @"%USERPROFILE%\.gitconfig", "your name, email and aliases"),
            new("VS Code settings", @"%APPDATA%\Code\User\settings.json", ""),
            new("VS Code keyboard shortcuts", @"%APPDATA%\Code\User\keybindings.json", ""),
            new("Windows Terminal", @"%LOCALAPPDATA%\Packages\Microsoft.WindowsTerminal_8wekyb3d8bbwe\LocalState\settings.json", ""),
            new("SSH config", @"%USERPROFILE%\.ssh\config", "the hosts — not the keys")
        ];
    }

    /// <summary>The file's bytes — or why not: "missing", "too big", or what went wrong.</summary>
    public static (byte[]? Bytes, string? Problem) Read(string expanded)
    {
        if (string.IsNullOrWhiteSpace(expanded)) return (null, "missing");
        try
        {
            var info = new FileInfo(expanded);
            if (!info.Exists) return (null, "missing");
            if (info.Length > MaxBytes) return (null, "too big");
            using var stream = new FileStream(expanded, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            return copy.Length > MaxBytes ? (null, "too big") : (copy.ToArray(), null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return (null, ex.Message);
        }
    }

    public static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    /// <summary>Puts a copy in place (its folder made if need be), through a file beside it so a half-written file never stays.</summary>
    public static void Write(string expanded, byte[] bytes)
    {
        var folder = Path.GetDirectoryName(expanded);
        if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);
        var temp = expanded + ".satchel-new";
        File.WriteAllBytes(temp, bytes);
        File.Move(temp, expanded, overwrite: true);
    }

    /// <summary>Text, not a binary file (no NUL in its first 8000 bytes).</summary>
    public static bool IsText(byte[] bytes) => Array.IndexOf(bytes, (byte)0, 0, Math.Min(bytes.Length, 8000)) < 0;

    public static string Text(byte[] bytes)
    {
        int skip = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
        return Encoding.UTF8.GetString(bytes, skip, bytes.Length - skip);
    }

    private static string[] Lines(string text) => text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');

    /// <summary>
    /// What changed from <paramref name="before"/> to <paramref name="after"/>, line by line: what's taken out, then what's
    /// added in its place, with <paramref name="context"/> lines around each change and the rest left out ('…'). Null when
    /// the files are too long to compare that way.
    /// </summary>
    public static List<DiffLine>? Compare(string before, string after, int context = 2)
    {
        var a = Lines(before);
        var b = Lines(after);
        // both end with a line end: that isn't a line of its own (when only one does, it's a change, and shown)
        if (a.Length > 1 && b.Length > 1 && a[^1].Length == 0 && b[^1].Length == 0)
        {
            a = a[..^1];
            b = b[..^1];
        }
        int start = 0;
        while (start < a.Length && start < b.Length && a[start] == b[start]) start++;
        int endA = a.Length, endB = b.Length;
        while (endA > start && endB > start && a[endA - 1] == b[endB - 1])
        {
            endA--;
            endB--;
        }
        int n = endA - start, m = endB - start;
        if ((long)n * m > 4_000_000) return null;
        var lcs = new int[n + 1, m + 1];
        for (int i = n - 1; i >= 0; i--)
            for (int j = m - 1; j >= 0; j--)
                lcs[i, j] = a[start + i] == b[start + j] ? lcs[i + 1, j + 1] + 1 : Math.Max(lcs[i + 1, j], lcs[i, j + 1]);
        var all = new List<DiffLine>();
        for (int k = 0; k < start; k++) all.Add(new DiffLine(' ', a[k], k + 1, k + 1));
        int x = 0, y = 0;
        while (x < n || y < m)
        {
            if (x < n && y < m && a[start + x] == b[start + y])
            {
                all.Add(new DiffLine(' ', a[start + x], start + x + 1, start + y + 1));
                x++;
                y++;
            }
            else if (x < n && (y == m || lcs[x + 1, y] >= lcs[x, y + 1]))
            {
                all.Add(new DiffLine('-', a[start + x], start + x + 1));
                x++;
            }
            else
            {
                all.Add(new DiffLine('+', b[start + y], null, start + y + 1));
                y++;
            }
        }
        for (int k = 0; k < a.Length - endA; k++) all.Add(new DiffLine(' ', a[endA + k], endA + k + 1, endB + k + 1));

        // the changes, and a few lines around each
        var keep = new bool[all.Count];
        for (int i = 0; i < all.Count; i++)
        {
            if (all[i].Kind == ' ') continue;
            for (int k = Math.Max(0, i - context); k <= Math.Min(all.Count - 1, i + context); k++) keep[k] = true;
        }
        var shown = new List<DiffLine>();
        int skipped = 0;
        for (int i = 0; i < all.Count; i++)
        {
            if (keep[i])
            {
                if (skipped > 0) shown.Add(new DiffLine('…', skipped == 1 ? "1 line the same" : $"{skipped} lines the same"));
                skipped = 0;
                shown.Add(all[i]);
            }
            else skipped++;
        }
        if (skipped > 0 && shown.Count > 0) shown.Add(new DiffLine('…', skipped == 1 ? "1 line the same" : $"{skipped} lines the same"));
        // a file rewritten from top to bottom: the first lines are enough to see it
        if (shown.Count > MaxShown)
        {
            int more = shown.Count - MaxShown;
            shown.RemoveRange(MaxShown, more);
            shown.Add(new DiffLine('…', $"{more} more lines not shown"));
        }
        return shown;
    }

    /// <summary>"3 lines added, 1 taken out" — or "No change".</summary>
    public static string Summary(IReadOnlyList<DiffLine> diff)
    {
        int added = diff.Count(d => d.IsAdded), removed = diff.Count(d => d.IsRemoved);
        if (added == 0 && removed == 0) return "No change";
        var parts = new List<string>();
        if (added > 0) parts.Add(added == 1 ? "1 line added" : $"{added} lines added");
        if (removed > 0) parts.Add(removed == 1 ? "1 taken out" : $"{removed} taken out");
        return string.Join(", ", parts);
    }

    /// <summary>
    /// How the file here stands against the copies kept (newest first): "same" as the newest; "older" — like an older copy,
    /// another place has a newer one; "changed" here since the last copy from here; "different" from every copy (a computer
    /// whose copy was never kept); "missing" here, with copies to put here; "none" kept yet; "absent" (neither);
    /// "unreadable".
    /// </summary>
    public static (string State, string Text) StateOf(byte[]? here, string? problem, IReadOnlyList<SettingsVersion> copies, int placeId,
        Func<SettingsVersion, string> where)
    {
        // a copy kept only because another was put over it is a backup, not a version of the file: it's left out here
        copies = copies.Where(c => c.Reason != "before").ToList();
        var newest = copies.FirstOrDefault();
        if (problem == "missing")
            return newest == null ? ("absent", "Not on this computer, and no copy kept yet")
                : ("missing", $"Not on this computer — the newest copy is from {where(newest)}, {Format.Date(newest.TakenAt)}");
        if (problem != null || here == null)
            return ("unreadable", problem == "too big" ? "Too big to keep (more than 2 MB)" : "Couldn't be read: " + problem);
        if (newest == null) return ("none", "No copy kept yet");
        var hash = Hash(here);
        if (newest.Hash == hash) return ("same", $"The same as the newest copy ({where(newest)}, {Format.Date(newest.TakenAt)})");
        if (copies.Any(c => c.Hash == hash))
            return ("older", IsFromHere(newest, placeId) ? $"An older copy — a newer one was kept here on {Format.Date(newest.TakenAt)}"
                : $"An older copy — {where(newest)} has a newer one ({Format.Date(newest.TakenAt)})");
        if (copies.FirstOrDefault(c => IsFromHere(c, placeId)) is { } mine)
            return ("changed", $"Changed here since the copy of {Format.DateAndTime(mine.TakenAt)}");
        return ("different", "Not like any copy kept — put the newest here, or keep this one");
    }

    /// <summary>
    /// The copy to put here or compare with: the newest version of the file — not a backup kept as another was put over it
    /// (unless there's nothing else).
    /// </summary>
    public static SettingsVersion? Newest(IReadOnlyList<SettingsVersion> copies) => copies.FirstOrDefault(c => c.Reason != "before") ?? copies.FirstOrDefault();

    /// <summary>Taken at this place — or on this computer, when it had no place then (or has none now).</summary>
    public static bool IsFromHere(SettingsVersion copy, int placeId) =>
        (placeId != 0 && copy.PlaceId == placeId)
        || ((copy.PlaceId == 0 || placeId == 0) && string.Equals(copy.Computer, SoftwareService.ThisComputer, StringComparison.OrdinalIgnoreCase));

    /// <summary>The copies of every settings file, newest first, without their contents.</summary>
    public static Task<List<SettingsVersion>> CopiesAsync(DataStore store) => store.RunAsync(db => db.SettingsVersions
        .OrderByDescending(v => v.TakenAt).ThenByDescending(v => v.Id)
        .Select(v => new SettingsVersion
        {
            Id = v.Id, FileId = v.FileId, PlaceId = v.PlaceId, Computer = v.Computer, TakenAt = v.TakenAt, Hash = v.Hash, Size = v.Size, Reason = v.Reason,
            CreatedAt = v.CreatedAt, UpdatedAt = v.UpdatedAt, IsPrivate = v.IsPrivate
        })
        .ToList());

    /// <summary>One copy's contents.</summary>
    public static Task<byte[]?> ContentAsync(DataStore store, int copyId) =>
        store.RunAsync(db => db.SettingsVersions.Where(v => v.Id == copyId).Select(v => v.Content).FirstOrDefault());
}
