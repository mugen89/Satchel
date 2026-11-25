using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Satchel.Core;
using Satchel.Models;

namespace Satchel.Services;

/// <summary>A drive plugged into this computer now: "F:", its name ("DYNAMIC"), serial number, kind and size.</summary>
public sealed record DriveSeen(string Root, string Label, string Serial, DriveType Type, long Size)
{
    /// <summary>"F:  DYNAMIC".</summary>
    public string Title => Label.Length > 0 ? $"{Root}  {Label}" : Root + "  (no name)";

    /// <summary>"USB / removable · 29 GB · serial 1A2B-3C4D".</summary>
    public string Line => string.Join(" · ", new[]
    {
        Type == DriveType.Removable ? "USB / removable" : Type == DriveType.Fixed ? "Disk" : Type.ToString(),
        Size > 0 ? Format.Bytes(Size) : "",
        Serial.Length > 0 ? "serial " + Serial : ""
    }.Where(s => s.Length > 0));
}

/// <summary>
/// Places that are drives (1.5.14): a flash drive goes from computer to computer and gets another letter on each. Satchel finds
/// it by its serial number (else its name), or by the letter you set for it on a computer, and a script's file on it is used
/// at the letter the drive has here — so "E:\Scripts\backup.py", saved at home, runs from "G:\Scripts\backup.py" at work.
/// </summary>
public static class SoftwareDrives
{
    private static volatile List<DriveSeen>? _seen;
    private static DateTime _seenAt;
    private static readonly object Gate = new();
    /// <summary>1 while the drives are looked at again out of the way.</summary>
    private static int _looking;

#if DEBUG
    /// <summary>Tests: the drives "plugged in" (instead of the real ones; null = the real ones).</summary>
    public static List<DriveSeen>? TestDrives { get; set; }
#endif

    /// <summary>
    /// The drives plugged in now — USB and disks, not network or CD drives (one that doesn't answer would hold everything up) —
    /// looked at again when it's over 3 seconds since the last time. On the UI thread an older list is given back while they're
    /// looked at again out of the way (a disk waking up mustn't hold the window up); <paramref name="fresh"/> looks now.
    /// </summary>
    public static IReadOnlyList<DriveSeen> Connected(bool fresh = false)
    {
#if DEBUG
        if (TestDrives is { } test) return test;
#endif
        var seen = _seen;
        if (!fresh && seen != null)
        {
            if (DateTime.Now - _seenAt < TimeSpan.FromSeconds(3)) return seen;
            if (System.Windows.Application.Current?.Dispatcher.CheckAccess() == true)
            {
                if (Interlocked.Exchange(ref _looking, 1) == 0)
                    _ = Task.Run(() =>
                    {
                        try { Look(); }
                        finally { Volatile.Write(ref _looking, 0); }
                    });
                return seen;
            }
        }
        return Look();
    }

    /// <summary>Looks at the drives plugged in now and keeps what it saw.</summary>
    private static List<DriveSeen> Look()
    {
        lock (Gate)
        {
            var list = new List<DriveSeen>();
            DriveInfo[] drives;
            try { drives = DriveInfo.GetDrives(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { drives = []; }
            foreach (var d in drives)
            {
                try
                {
                    if (d.DriveType is not (DriveType.Removable or DriveType.Fixed) || !d.IsReady) continue;
                    var root = d.Name.TrimEnd('\\', '/');
                    list.Add(new DriveSeen(root, d.VolumeLabel.Trim(), SerialOf(d.Name), d.DriveType, d.TotalSize));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
            _seen = list;
            _seenAt = DateTime.Now;
            return list;
        }
    }

    /// <summary>Drives you could pick for a place: every one plugged in but the one Windows is on.</summary>
    public static IReadOnlyList<DriveSeen> Pickable()
    {
#if DEBUG
        // tests: the stand-ins are the drives plugged in, whichever drive they're really on
        if (TestDrives is { } test) return test;
#endif
        var windows = (Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows)) ?? "C:\\").TrimEnd('\\');
        return Connected(fresh: true).Where(d => !d.Root.Equals(windows, StringComparison.OrdinalIgnoreCase))
            .OrderBy(d => d.Type == DriveType.Removable ? 0 : 1).ThenBy(d => d.Root).ToList();
    }

    /// <summary>
    /// Where a drive place's drive is on this computer ("F:"; null = not plugged in): the letter set for this computer when
    /// there's a drive at it, else the drive with its serial number, else the one with its name.
    /// </summary>
    public static string? RootOf(SoftwarePlace place) => FindIn(place, Connected(), SoftwareService.ThisComputer);

    /// <summary><see cref="RootOf"/> among the drives given (so it can be tested).</summary>
    public static string? FindIn(SoftwarePlace place, IReadOnlyList<DriveSeen> drives, string computer)
    {
        if (!place.IsDrive) return null;
        var letter = Letter(place.LetterOn(computer));
        if (letter.Length > 0) return drives.FirstOrDefault(d => d.Root.Equals(letter, StringComparison.OrdinalIgnoreCase))?.Root;
        if (place.DriveSerial.Length > 0 && drives.FirstOrDefault(d => d.Serial.Equals(place.DriveSerial, StringComparison.OrdinalIgnoreCase)) is { } bySerial)
            return bySerial.Root;
        var label = place.DriveLabel.Trim();
        return label.Length == 0 ? null : drives.FirstOrDefault(d => d.Label.Equals(label, StringComparison.CurrentCultureIgnoreCase))?.Root;
    }

    /// <summary>"f", "F:", "F:\" → "F:" ("" = not a drive letter).</summary>
    public static string Letter(string? text)
    {
        var t = (text ?? "").Trim().TrimEnd('\\', '/').TrimEnd(':');
        return t.Length == 1 && char.IsAsciiLetter(t[0]) ? char.ToUpperInvariant(t[0]) + ":" : "";
    }

    /// <summary>"F: · plugged in", "F: (set here) · plugged in", "Not plugged in".</summary>
    public static string Describe(SoftwarePlace place)
    {
        if (!place.IsDrive) return "";
        var root = RootOf(place);
        var own = place.LetterOn(SoftwareService.ThisComputer).Length > 0;
        if (root == null) return own ? $"Not at {Letter(place.LetterOn(SoftwareService.ThisComputer))}" : "Not plugged in";
        return own ? $"{root} (set here)" : root;
    }

    /// <summary>
    /// A path moved onto the drive at <paramref name="root"/>: "E:\Scripts\x.py" → "G:\Scripts\x.py". Paths that don't start
    /// with a drive letter (a network path, a relative one) stay as they are.
    /// </summary>
    public static string OnDrive(string path, string root)
    {
        if (!HasLetter(path) || Letter(root).Length == 0) return path;
        return Letter(root) + path[2..];
    }

    /// <summary>"E:\…" (a drive letter, a colon and a backslash).</summary>
    public static bool HasLetter(string path) => path.Length >= 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] is '\\' or '/';

    // ----- the serial number -----

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool GetVolumeInformationW(string rootPathName, StringBuilder? volumeNameBuffer, int volumeNameSize, out uint volumeSerialNumber,
        out uint maximumComponentLength, out uint fileSystemFlags, StringBuilder? fileSystemNameBuffer, int nFileSystemNameSize);

    /// <summary>The volume's serial number as Windows shows it ("1A2B-3C4D"; "" = couldn't read it).</summary>
    private static string SerialOf(string root)
    {
        try
        {
            if (!GetVolumeInformationW(root.EndsWith('\\') ? root : root + "\\", null, 0, out var serial, out _, out _, null, 0)) return "";
            return $"{serial >> 16:X4}-{serial & 0xFFFF:X4}";
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { return ""; }
    }
}
