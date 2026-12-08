using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;

namespace Satchel.Services;

/// <summary>What an installer file says about itself: the version it installs, its product's name and its signature.</summary>
public sealed record InstallerFacts(string Version, string Product, InstallerSign Sign, string Signer);

/// <summary>
/// 2.0.0: Software's installers on the drive. Each is kept in Satchel's data, in a folder named after its id
/// (<c>Data\Installers\12\VSCodeUserSetup-x64-1.95.3.exe</c>), so it goes wherever the data goes and is run from there. A
/// deleted one waits in Recently deleted with its file; the file goes when the bin lets it go (<see cref="SweepAsync"/>).
/// </summary>
public static partial class SoftwareInstallers
{
    /// <summary>Room left free on the drive after a copy (the database and its backups need some).</summary>
    public const long Margin = 64L * 1024 * 1024;

    public static string Root => Path.Combine(AppPaths.DataDirectory, "Installers");

    public static string FolderOf(int id) => Path.Combine(Root, id.ToString(System.Globalization.CultureInfo.InvariantCulture));

    public static string PathOf(SoftwareInstaller i) => Path.Combine(FolderOf(i.Id), i.FileName);

    /// <summary>The usual installers in the file picker.</summary>
    public const string PickerFilter = "Installers (*.exe, *.msi, *.msix, *.appx)|*.exe;*.msi;*.msix;*.msixbundle;*.appx;*.appxbundle|All files|*.*";

#if DEBUG
    /// <summary>Tests: the room on the drive, instead of the drive's own.</summary>
    internal static Func<long>? FreeSpaceCatcher { get; set; }
#endif

    /// <summary>Free room on the drive Satchel's data is on (null = can't tell: a network folder).</summary>
    public static long? FreeSpace()
    {
#if DEBUG
        if (FreeSpaceCatcher is { } catcher) return catcher();
#endif
        try
        {
            var root = Path.GetPathRoot(Path.GetFullPath(AppPaths.DataDirectory));
            return string.IsNullOrEmpty(root) || root.StartsWith(@"\\", StringComparison.Ordinal) ? null : new DriveInfo(root).AvailableFreeSpace;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>
    /// The name it's kept under: a downloaded name's %20 and the like as the characters they stand for, and what a command line
    /// or Windows wouldn't take left out.
    /// </summary>
    public static string KeptName(string fileName)
    {
        var name = Path.GetFileName(fileName.Trim());
        if (name.Contains('%'))
        {
            try { name = Uri.UnescapeDataString(name); }
            catch (UriFormatException) { }
        }
        var bad = Path.GetInvalidFileNameChars();
        name = new string(name.Select(c => bad.Contains(c) || c == '%' ? '_' : c).ToArray()).Trim(' ', '.');
        return name.Length > 0 ? name : "installer.exe";
    }

    // ----- the version it installs -----

    [GeneratedRegex(@"(?<!\d)(\d+(?:\.\d+){1,3})(?!\.?\d)", RegexOptions.CultureInvariant)]
    private static partial Regex VersionInName();

    [GeneratedRegex(@"^\d+(?:\.\d+)*", RegexOptions.CultureInvariant)]
    private static partial Regex LeadingVersion();

    /// <summary>"python-3.12.7-amd64.exe" → 3.12.7; "Git-2.47.0-64-bit.exe" → 2.47.0 ("" = none in its name).</summary>
    public static string VersionFromName(string fileName)
    {
        var m = VersionInName().Match(Path.GetFileNameWithoutExtension(fileName));
        return m.Success ? m.Groups[1].Value : "";
    }

    /// <summary>A version as a file's details give it, made plain: "1, 2, 3, 0" → 1.2.3; "0.0.0.0" → "".</summary>
    public static string Plain(string? version)
    {
        if (string.IsNullOrWhiteSpace(version)) return "";
        var v = version.Trim().Replace(", ", ".").Replace(',', '.');
        var m = LeadingVersion().Match(v);
        if (!m.Success) return "";
        var parts = m.Value.Split('.').ToList();
        if (parts.All(p => p.Trim('0').Length == 0)) return "";
        if (parts.Count == 4 && parts[3] == "0") parts.RemoveAt(3);
        return string.Join('.', parts);
    }

    /// <summary>Which is newer (−1, 0, 1), or null when they can't be told apart as versions ("beta" against "2.0").</summary>
    public static int? CompareVersions(string a, string b)
    {
        var x = Plain(a);
        var y = Plain(b);
        if (x.Length == 0 || y.Length == 0) return null;
        var xs = x.Split('.').Select(s => long.TryParse(s, out var n) ? n : -1).ToList();
        var ys = y.Split('.').Select(s => long.TryParse(s, out var n) ? n : -1).ToList();
        for (int i = 0; i < Math.Max(xs.Count, ys.Count); i++)
        {
            long p = i < xs.Count ? xs[i] : 0, q = i < ys.Count ? ys[i] : 0;
            if (p != q) return p < q ? -1 : 1;
        }
        return 0;
    }

    /// <summary>
    /// What the file says about itself: the version it installs (an MSI's own; else the one in its name — installers' own
    /// details often give their maker's version instead —, else its details'), its product's name, and its signature.
    /// </summary>
    public static InstallerFacts Read(string path)
    {
        string version = "", product = "";
        var ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext == ".msi")
        {
            version = Plain(MsiProperty(path, "ProductVersion"));
            product = MsiProperty(path, "ProductName");
        }
        if (version.Length == 0) version = VersionFromName(path);
        if (ext == ".exe")
        {
            try
            {
                var info = FileVersionInfo.GetVersionInfo(path);
                if (version.Length == 0) version = Plain(info.ProductVersion) is { Length: > 0 } pv ? pv : Plain(info.FileVersion);
                if (product.Length == 0) product = (info.ProductName ?? "").Trim();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { }
        }
        var (sign, signer) = ext is ".exe" or ".msi" or ".msix" or ".msixbundle" or ".appx" or ".appxbundle" ? Verify(path) : (InstallerSign.Unknown, "");
        return new InstallerFacts(version, product, sign, signer);
    }

    // ----- an MSI's own details (msi.dll: read-only, nothing runs) -----

    [DllImport("msi.dll", CharSet = CharSet.Unicode)] private static extern uint MsiOpenDatabase(string path, IntPtr persist, out IntPtr database);
    [DllImport("msi.dll", CharSet = CharSet.Unicode)] private static extern uint MsiDatabaseOpenView(IntPtr database, string query, out IntPtr view);
    [DllImport("msi.dll")] private static extern uint MsiViewExecute(IntPtr view, IntPtr record);
    [DllImport("msi.dll")] private static extern uint MsiViewFetch(IntPtr view, out IntPtr record);
    [DllImport("msi.dll", CharSet = CharSet.Unicode)] private static extern uint MsiRecordGetString(IntPtr record, uint field, StringBuilder? value, ref uint length);
    [DllImport("msi.dll")] private static extern uint MsiCloseHandle(IntPtr handle);
    [DllImport("msi.dll")] private static extern uint MsiDatabaseCommit(IntPtr database);
    [DllImport("msi.dll")] private static extern IntPtr MsiCreateRecord(uint fields);
    [DllImport("msi.dll", CharSet = CharSet.Unicode)] private static extern uint MsiRecordSetString(IntPtr record, uint field, string value);

    /// <summary>A value from an MSI's Property table ("" = none, or not an MSI).</summary>
    public static string MsiProperty(string path, string name)
    {
        IntPtr db = IntPtr.Zero, view = IntPtr.Zero, record = IntPtr.Zero;
        try
        {
            if (MsiOpenDatabase(path, IntPtr.Zero, out db) != 0) return "";
            if (MsiDatabaseOpenView(db, "SELECT `Value` FROM `Property` WHERE `Property` = '" + name.Replace("'", "") + "'", out view) != 0) return "";
            if (MsiViewExecute(view, IntPtr.Zero) != 0 || MsiViewFetch(view, out record) != 0) return "";
            uint length = 0;
            MsiRecordGetString(record, 1, null, ref length);
            var sb = new StringBuilder((int)length + 1);
            length++;
            return MsiRecordGetString(record, 1, sb, ref length) == 0 ? sb.ToString().Trim() : "";
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or SEHException) { return ""; }
        finally
        {
            if (record != IntPtr.Zero) MsiCloseHandle(record);
            if (view != IntPtr.Zero) MsiCloseHandle(view);
            if (db != IntPtr.Zero) MsiCloseHandle(db);
        }
    }

#if DEBUG
    /// <summary>Tests: an MSI database with only a Property table — enough to be read as an installer (never run).</summary>
    internal static bool MakeMsi(string path, params (string Name, string Value)[] properties)
    {
        IntPtr db = IntPtr.Zero;
        try
        {
            if (MsiOpenDatabase(path, (IntPtr)3, out db) != 0) return false;
            if (!Exec(db, "CREATE TABLE `Property` (`Property` CHAR(72) NOT NULL, `Value` LONGCHAR NOT NULL LOCALIZABLE PRIMARY KEY `Property`)", null)) return false;
            foreach (var (name, value) in properties)
                if (!Exec(db, "INSERT INTO `Property` (`Property`, `Value`) VALUES (?, ?)", [name, value])) return false;
            return MsiDatabaseCommit(db) == 0;
        }
        finally { if (db != IntPtr.Zero) MsiCloseHandle(db); }

        static bool Exec(IntPtr db, string sql, string[]? values)
        {
            IntPtr view = IntPtr.Zero, record = IntPtr.Zero;
            try
            {
                if (MsiDatabaseOpenView(db, sql, out view) != 0) return false;
                if (values != null)
                {
                    record = MsiCreateRecord((uint)values.Length);
                    for (int i = 0; i < values.Length; i++) MsiRecordSetString(record, (uint)i + 1, values[i]);
                }
                return MsiViewExecute(view, record) == 0;
            }
            finally
            {
                if (record != IntPtr.Zero) MsiCloseHandle(record);
                if (view != IntPtr.Zero) MsiCloseHandle(view);
            }
        }
    }
#endif

    // ----- its signature (Windows' own check, offline: nothing is fetched) -----

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WinTrustFileInfo
    {
        public uint StructSize;
        [MarshalAs(UnmanagedType.LPWStr)] public string FilePath;
        public IntPtr File;
        public IntPtr KnownSubject;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WinTrustData
    {
        public uint StructSize;
        public IntPtr PolicyCallbackData;
        public IntPtr SipClientData;
        public uint UiChoice;
        public uint RevocationChecks;
        public uint UnionChoice;
        public IntPtr FileInfo;
        public uint StateAction;
        public IntPtr StateData;
        public IntPtr UrlReference;
        public uint ProvFlags;
        public uint UiContext;
        public IntPtr SignatureSettings;
    }

    [DllImport("wintrust.dll", CharSet = CharSet.Unicode)]
    private static extern int WinVerifyTrust(IntPtr window, [MarshalAs(UnmanagedType.LPStruct)] Guid action, ref WinTrustData data);

    private static readonly Guid GenericVerifyV2 = new("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");

    /// <summary>Whether it's signed, and by whom — Windows' check, without the internet (revocation isn't looked up).</summary>
    public static (InstallerSign Sign, string Signer) Verify(string path)
    {
        int result;
        var file = new WinTrustFileInfo { StructSize = (uint)Marshal.SizeOf<WinTrustFileInfo>(), FilePath = path };
        var filePtr = Marshal.AllocHGlobal(Marshal.SizeOf<WinTrustFileInfo>());
        try
        {
            Marshal.StructureToPtr(file, filePtr, false);
            var data = new WinTrustData
            {
                StructSize = (uint)Marshal.SizeOf<WinTrustData>(),
                UiChoice = 2,            // no UI
                RevocationChecks = 0,    // none
                UnionChoice = 1,         // a file
                FileInfo = filePtr,
                StateAction = 1,         // verify
                ProvFlags = 0x10 | 0x1000 // no revocation check; only what's cached (nothing fetched)
            };
            result = WinVerifyTrust(new IntPtr(-1), GenericVerifyV2, ref data);
            data.StateAction = 2; // close
            WinVerifyTrust(new IntPtr(-1), GenericVerifyV2, ref data);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { return (InstallerSign.Unknown, ""); }
        finally
        {
            Marshal.DestroyStructure<WinTrustFileInfo>(filePtr);
            Marshal.FreeHGlobal(filePtr);
        }
        var code = unchecked((uint)result);
        if (code == 0) return (InstallerSign.Signed, SignerOf(path));
        // the file isn't what was signed (a bad digest or signature)
        if (code is 0x80096010 or 0x80096019) return (InstallerSign.Changed, SignerOf(path));
        // anything else: a certificate this computer doesn't trust — or, with none in it, not signed (no signature, a form
        // that can't be signed, not a program at all)
        var signer = SignerOf(path);
        return signer.Length > 0 ? (InstallerSign.NotTrusted, signer) : (InstallerSign.NotSigned, "");
    }

    /// <summary>The name on the certificate it's signed with ("" = none).</summary>
    private static string SignerOf(string path)
    {
        try
        {
#pragma warning disable SYSLIB0057 // the signer's certificate from the file's signature: there's no loader for that
            using var cert = new X509Certificate2(X509Certificate.CreateFromSignedFile(path));
#pragma warning restore SYSLIB0057
            return cert.GetNameInfo(X509NameType.SimpleName, false).Trim();
        }
        catch (CryptographicException) { return ""; }
    }

    // ----- copying one in -----

    /// <summary>
    /// Copies a file and works out its SHA-256 on the way (hex); <paramref name="progress"/> hears how far it is (0 to 1).
    /// A copy stopped half-way is deleted.
    /// </summary>
    public static async Task<string> CopyAsync(string source, string target, IProgress<double>? progress, CancellationToken ct)
    {
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        try
        {
            await using (var from = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, useAsync: true))
            await using (var to = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 16, useAsync: true))
            {
                var buffer = new byte[1 << 20];
                long total = Math.Max(1, from.Length), done = 0;
                int read;
                double told = -1;
                while ((read = await from.ReadAsync(buffer, ct)) > 0)
                {
                    await to.WriteAsync(buffer.AsMemory(0, read), ct);
                    sha.AppendData(buffer, 0, read);
                    done += read;
                    var part = (double)done / total;
                    if (part - told >= 0.01) { progress?.Report(part); told = part; }
                }
            }
            progress?.Report(1);
            return Convert.ToHexString(sha.GetHashAndReset());
        }
        catch
        {
            try { File.Delete(target); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            throw;
        }
    }

    /// <summary>A file's SHA-256 (hex).</summary>
    public static async Task<string> HashAsync(string path, CancellationToken ct = default)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, useAsync: true);
        return Convert.ToHexString(await SHA256.HashDataAsync(stream, ct));
    }

    /// <summary>A folder to copy into first (in the same place, so it moves in at once when it's whole).</summary>
    public static string IncomingFolder()
    {
        var folder = Path.Combine(Root, "~incoming-" + Guid.NewGuid().ToString("N")[..12]);
        Directory.CreateDirectory(folder);
        return folder;
    }

    /// <summary>The copied file's folder becomes the installer's own (one left there by an older database moves aside).</summary>
    public static void Settle(string incoming, int id)
    {
        var folder = FolderOf(id);
        if (Directory.Exists(folder)) Directory.Move(folder, Path.Combine(Root, "~older-" + id + "-" + Guid.NewGuid().ToString("N")[..8]));
        Directory.Move(incoming, folder);
    }

    /// <summary>A folder that wasn't needed after all (the copy failed, or the installer couldn't be saved).</summary>
    public static void Drop(string? folder)
    {
        if (string.IsNullOrEmpty(folder)) return;
        try { if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { App.Log("Installers: a folder that wasn't needed", ex); }
    }

    // ----- tidying up -----

    /// <summary>
    /// The files of installers that are gone for good — not in the database and not in Recently deleted — go too. A folder
    /// with a higher id than the database has ever given out is left alone (an older copy of the database is open: those
    /// are a newer one's), and so is a copy still under way (less than a day old). Gives how many went.
    /// </summary>
    public static async Task<int> SweepAsync(DataStore store)
    {
        if (!Directory.Exists(Root)) return 0;
        var (live, binned, highest) = await store.RunAsync(db =>
        {
            var ids = db.SoftwareInstallers.IgnoreQueryFilters().Select(i => i.Id).ToList();
            // the bin's notes are made with the first delete into it: none yet, nothing waits there
            var tables = db.Database.SqlQueryRaw<string>("""SELECT "name" AS "Value" FROM "sqlite_master" WHERE "type" = 'table' AND "name" IN ('BinCells', 'sqlite_sequence')""").ToList();
            var gone = tables.Contains("BinCells")
                ? db.Database.SqlQueryRaw<long>("""SELECT "Old" AS "Value" FROM "BinCells" WHERE "Tbl" = 'SoftwareInstallers' AND "Op" = 'D' AND "Col" = 'Id' AND "Old" IS NOT NULL""").ToList()
                : [];
            var seq = tables.Contains("sqlite_sequence")
                ? db.Database.SqlQueryRaw<long>("""SELECT "seq" AS "Value" FROM "sqlite_sequence" WHERE "name" = 'SoftwareInstallers'""").ToList()
                : [];
            return (ids, gone, seq.Count > 0 ? seq[0] : ids.DefaultIfEmpty(0).Max());
        });
        var keep = new HashSet<long>(live.Select(i => (long)i).Concat(binned));
        int removed = 0;
        foreach (var dir in Directory.EnumerateDirectories(Root))
        {
            var name = Path.GetFileName(dir);
            bool go;
            if (long.TryParse(name, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var id)) go = !keep.Contains(id) && id <= highest;
            else if (name.StartsWith("~incoming-", StringComparison.Ordinal)) go = Directory.GetLastWriteTime(dir) < DateTime.Now.AddDays(-1);
            else continue;
            if (!go) continue;
            try { Directory.Delete(dir, recursive: true); removed++; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { App.Log("Installers: an old one's file", ex); }
        }
        return removed;
    }

    // ----- installing from it -----

    /// <summary>
    /// The command that runs it and waits for it (so several run one after the other in one window): an .exe itself, an MSI
    /// through Windows Installer, anything else as Windows opens it.
    /// </summary>
    public static string CommandFor(SoftwareInstaller i)
    {
        var path = PathOf(i);
        var args = i.Arguments.Trim();
        var tail = args.Length > 0 ? " " + args : "";
        return i.Extension switch
        {
            ".exe" => $"start \"\" /wait \"{path}\"{tail}",
            ".msi" => $"start \"\" /wait msiexec /i \"{path}\"{tail}",
            _ => $"start \"\" /wait \"{path}\""
        };
    }

#if DEBUG
    /// <summary>Tests: what Show in its folder would have shown (nothing opens on the desktop).</summary>
    internal static Action<string>? ShowCatcher { get; set; }
#endif

    /// <summary>File Explorer, with the file picked.</summary>
    public static void ShowInFolder(string path)
    {
#if DEBUG
        if (ShowCatcher is { } catcher) { catcher(path); return; }
#endif
        try { Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true }); }
        catch (System.ComponentModel.Win32Exception) { }
    }
}
