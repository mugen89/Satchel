using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Windows;
using Microsoft.EntityFrameworkCore;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;

namespace Satchel.Services;

/// <summary>What happened to a batch of files coming into the vault.</summary>
public sealed class VaultImport
{
    public List<VaultFile> Added { get; } = [];
    /// <summary>Files already in the vault (the existing copy).</summary>
    public List<VaultFile> Duplicates { get; } = [];
    /// <summary>"name: why" for files that couldn't come in.</summary>
    public List<string> Problems { get; } = [];
}

/// <summary>
/// The File vault's storage. Files live inside the database, encrypted with the vault key like everything else, so they can
/// only be read through Satchel. Text-like files are Brotli-compressed first. Opening a file in another app writes a
/// temporary copy into <c>Data\Temp</c>, which is wiped when Satchel locks or closes (and on the next start, for anything an
/// app still held on to).
/// </summary>
public sealed class FileVault
{
    /// <summary>The biggest file the vault takes. Files sit inside the database, and every backup copies them.</summary>
    public const long MaxFileSize = 50L * 1024 * 1024;
    /// <summary>Earlier versions kept per file (older ones are removed when a file is replaced again).</summary>
    public const int KeepVersions = 10;
    /// <summary>Days a deleted file stays in "Recently deleted".</summary>
    public const int TrashDays = 30;

    private readonly DataStore _store;
    private readonly ToastService _toasts;
    private readonly Dictionary<string, OpenedCopy> _opened = new(StringComparer.OrdinalIgnoreCase);

    public FileVault(DataStore store, ToastService toasts, SessionService session)
    {
        _store = store;
        _toasts = toasts;
        // Nothing decrypted stays on the drive while Satchel is locked.
        session.Locking += () =>
        {
            StopWatching();
            CleanupTemp();
            return Task.CompletedTask;
        };
    }

    /// <summary>Something in the vault changed (added, replaced, deleted…).</summary>
    public event Action? Changed;

    /// <summary>Something else changed a file's details (1.5.19: the calendar moved an expiry or due date).</summary>
    public void NotifyChanged() => Changed?.Invoke();

    public static string TempRoot => Path.Combine(AppPaths.DataDirectory, "Temp");

#if DEBUG
    /// <summary>Tests: the copy that would open in its app (nothing is opened).</summary>
    public static Action<string>? OpenCatcher { get; set; }
#endif

    // ----- reading -----

    /// <summary>Every file (the bytes stay in the database), with how many versions each has.</summary>
    public Task<List<VaultFile>> LoadAsync() => _store.RunAsync(db =>
    {
        var files = db.VaultFiles.ToList();
        var counts = db.VaultFileVersions.GroupBy(v => v.FileId).Select(g => new { g.Key, Count = g.Count() }).ToDictionary(x => x.Key, x => x.Count);
        foreach (var f in files) f.VersionCount = Math.Max(1, counts.GetValueOrDefault(f.Id));
        return files;
    });

    /// <summary>The versions of a file, newest first (without their bytes).</summary>
    public Task<List<VaultFileVersion>> VersionsAsync(int fileId) => _store.RunAsync(db =>
        db.VaultFileVersions.Where(v => v.FileId == fileId).OrderByDescending(v => v.Number)
            .Select(v => new VaultFileVersion
            {
                Id = v.Id, FileId = v.FileId, Number = v.Number, Size = v.Size, IsCompressed = v.IsCompressed, Hash = v.Hash, FileName = v.FileName,
                Source = v.Source, CreatedAt = v.CreatedAt, UpdatedAt = v.UpdatedAt, IsPrivate = v.IsPrivate
            }).ToList());

    /// <summary>The bytes of a file (the current version unless another is asked for), decrypted and decompressed.</summary>
    public async Task<byte[]> ReadAsync(VaultFile file, int? version = null)
    {
        int number = version ?? file.Version;
        var row = await _store.RunAsync(db => db.VaultFileVersions.Where(v => v.FileId == file.Id && v.Number == number)
            .Select(v => new { v.Data, v.IsCompressed }).FirstOrDefault()
            // The current version may have been pruned by hand: fall back to the newest there is.
            ?? db.VaultFileVersions.Where(v => v.FileId == file.Id).OrderByDescending(v => v.Number).Select(v => new { v.Data, v.IsCompressed }).FirstOrDefault());
        if (row == null) throw new FileNotFoundException("This file's content is missing from the vault.");
        return row.IsCompressed ? Unpack(row.Data) : row.Data;
    }

    // ----- adding -----

    public static bool CanAdd(string path)
    {
        try { return File.Exists(path); }
        catch { return false; }
    }

    /// <summary>Adds files from disk (folders are skipped). Duplicates of files already in the vault aren't added twice.</summary>
    public async Task<VaultImport> AddFilesAsync(IEnumerable<string> paths, string folder = "")
    {
        var result = new VaultImport();
        var known = await KnownHashesAsync();
        foreach (var path in paths)
        {
            var name = Path.GetFileName(path.TrimEnd('\\', '/'));
            try
            {
                if (Directory.Exists(path)) { result.Problems.Add($"{name}: folders can't be added — drop the files inside it"); continue; }
                var info = new FileInfo(path);
                if (!info.Exists) { result.Problems.Add($"{name}: the file isn't there any more"); continue; }
                if (info.Length > MaxFileSize) { result.Problems.Add($"{name}: too big ({Format.Bytes(info.Length)}; the vault takes files up to {Format.Bytes(MaxFileSize)})"); continue; }
                var bytes = await File.ReadAllBytesAsync(path);
                var hash = Hash(bytes);
                if (known.TryGetValue(hash, out var existing)) { result.Duplicates.Add(existing); continue; }
                var file = await AddCoreAsync(bytes, info.Name, info.LastWriteTime, folder, hash);
                known[hash] = file;
                result.Added.Add(file);
            }
            catch (IOException ex) { result.Problems.Add($"{name}: {ex.Message}"); }
            catch (UnauthorizedAccessException) { result.Problems.Add($"{name}: Windows didn't allow reading it"); }
        }
        if (result.Added.Count > 0) Changed?.Invoke();
        return result;
    }

    /// <summary>Adds a file from memory (a pasted picture, a new text file). Returns the existing file when it's already there.</summary>
    public async Task<(VaultFile File, bool IsNew)> AddBytesAsync(byte[] bytes, string fileName, string folder = "")
    {
        if (bytes.Length > MaxFileSize) throw new InvalidDataException($"Too big: the vault takes files up to {Format.Bytes(MaxFileSize)}.");
        var hash = Hash(bytes);
        var known = await KnownHashesAsync();
        if (known.TryGetValue(hash, out var existing)) return (existing, false);
        var file = await AddCoreAsync(bytes, fileName, DateTime.Now, folder, hash);
        Changed?.Invoke();
        return (file, true);
    }

    private async Task<Dictionary<string, VaultFile>> KnownHashesAsync()
    {
        var all = await _store.RunAsync(db => db.VaultFiles.ToList());
        var map = new Dictionary<string, VaultFile>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in all.Where(f => f.Hash.Length > 0)) map.TryAdd(f.Hash, f);
        return map;
    }

    private async Task<VaultFile> AddCoreAsync(byte[] bytes, string fileName, DateTime? modified, string folder, string hash)
    {
        var kind = FileKinds.Detect(fileName, bytes.AsSpan(0, Math.Min(bytes.Length, 8192)));
        var (stored, compressed) = await Task.Run(() => Pack(bytes, kind, fileName));
        byte[]? thumb = kind == FileKind.Image ? await Task.Run(() => Thumb(bytes)) : null;
        var file = new VaultFile
        {
            Name = "", // a name of your own is optional (1.4.3); the card shows the file name until you give one
            FileName = fileName,
            Folder = folder.Trim(),
            Hash = hash,
            Thumb = thumb,
            Kind = kind,
            Size = bytes.LongLength,
            Version = 1,
            VersionCount = 1,
            FileModifiedAt = modified,
            SortOrder = DateTime.Now.Ticks / 1e7
        };
        await _store.RunAsync(db =>
        {
            using var tx = db.Database.BeginTransaction();
            db.VaultFiles.Add(file);
            db.SaveChanges();
            db.VaultFileVersions.Add(new VaultFileVersion
            {
                FileId = file.Id, Number = 1, Size = bytes.LongLength, IsCompressed = compressed, Hash = hash, FileName = fileName, Source = "Added", Data = stored
            });
            db.SaveChanges();
            tx.Commit();
        });
        return file;
    }

    // ----- versions -----

    /// <summary>Puts new content in as the next version (the old one stays in the version list).</summary>
    public async Task ReplaceAsync(VaultFile file, byte[] bytes, string fileName, string source)
    {
        if (bytes.Length > MaxFileSize) throw new InvalidDataException($"Too big: the vault takes files up to {Format.Bytes(MaxFileSize)}.");
        var hash = Hash(bytes);
        var kind = FileKinds.Detect(fileName, bytes.AsSpan(0, Math.Min(bytes.Length, 8192)));
        var (stored, compressed) = await Task.Run(() => Pack(bytes, kind, fileName));
        byte[]? thumb = kind == FileKind.Image ? await Task.Run(() => Thumb(bytes)) : null;
        int count = 0;
        await _store.RunAsync(db =>
        {
            using var tx = db.Database.BeginTransaction();
            int next = (db.VaultFileVersions.Where(v => v.FileId == file.Id).Max(v => (int?)v.Number) ?? 0) + 1;
            db.VaultFileVersions.Add(new VaultFileVersion
            {
                FileId = file.Id, Number = next, Size = bytes.LongLength, IsCompressed = compressed, Hash = hash, FileName = fileName, Source = source, Data = stored,
                IsPrivate = file.IsPrivate
            });
            db.SaveChanges();
            // Keep the newest versions only.
            var old = db.VaultFileVersions.Where(v => v.FileId == file.Id).OrderByDescending(v => v.Number).Select(v => v.Id).Skip(KeepVersions).ToList();
            if (old.Count > 0) db.VaultFileVersions.Where(v => old.Contains(v.Id)).ExecuteDelete();
            db.VaultFiles.Where(f => f.Id == file.Id).ExecuteUpdate(s => s
                .SetProperty(f => f.Version, next).SetProperty(f => f.Size, bytes.LongLength).SetProperty(f => f.Kind, kind)
                .SetProperty(f => f.UpdatedAt, DateTime.Now));
            tx.Commit();
            count = db.VaultFileVersions.Count(v => v.FileId == file.Id);
            file.Version = next;
        });
        // Encrypted columns are written through the entity (the converter encrypts them).
        file.Hash = hash;
        file.FileName = fileName;
        file.Thumb = thumb;
        file.Kind = kind;
        file.Size = bytes.LongLength;
        file.VersionCount = Math.Max(1, count);
        file.Touch();
        await SaveAsync([file]);
        Changed?.Invoke();
    }

    /// <summary>Makes an earlier version the current one again (as a new version, so nothing is lost).</summary>
    public async Task RestoreVersionAsync(VaultFile file, VaultFileVersion version)
    {
        var bytes = await ReadAsync(file, version.Number);
        await ReplaceAsync(file, bytes, version.FileName.Length > 0 ? version.FileName : file.FileName, $"Restored version {version.Number}");
    }

    public async Task DeleteVersionAsync(VaultFile file, VaultFileVersion version)
    {
        if (version.Number == file.Version) return;
        await _store.RunAsync(db => db.VaultFileVersions.Where(v => v.Id == version.Id).ExecuteDelete());
        file.VersionCount = Math.Max(1, file.VersionCount - 1);
        Changed?.Invoke();
    }

    // ----- sections (1.5.0) -----

    /// <summary>The sections you made, in their order.</summary>
    public Task<List<VaultSection>> SectionsAsync() => _store.RunAsync(db => db.VaultSections.OrderBy(s => s.SortOrder).ThenBy(s => s.Id).ToList());

    public async Task SaveSectionAsync(VaultSection section)
    {
        if (section.Id == 0) await _store.AddAsync(section);
        else await _store.UpdateAsync(section);
    }

    /// <summary>
    /// A section renamed: its files move with it (a file's section is the name it keeps). Only the folder of those files is
    /// written, so nothing else about them can be undone by an older copy.
    /// </summary>
    public async Task RenameSectionAsync(VaultSection section, string oldName, IReadOnlyCollection<VaultFile> files)
    {
        foreach (var f in files) f.Folder = section.Name;
        await SetFolderAsync(files.Select(f => f.Id).ToList(), section.Name);
        await _store.UpdateAsync(section);
        Changed?.Invoke();
    }

    /// <summary>
    /// The section of these files, written from fresh copies read by their ids — never from the page's own objects, which a
    /// reload on the screen can change while this runs on the database's thread (that put the old name back once).
    /// </summary>
    private Task SetFolderAsync(List<int> ids, string folder) => ids.Count == 0 ? Task.CompletedTask : _store.RunAsync(db =>
    {
        foreach (var f in db.VaultFiles.IgnoreQueryFilters().AsTracking().Where(f => ids.Contains(f.Id)).ToList()) f.Folder = folder;
        db.SaveChanges();
    });

    /// <summary>A section deleted: its files stay in the vault, in no section.</summary>
    public async Task DeleteSectionAsync(VaultSection section, IReadOnlyCollection<VaultFile> files)
    {
        foreach (var f in files) f.Folder = "";
        var ids = files.Select(f => f.Id).ToList();
        // one entry in Recently deleted: putting the section back puts its files back in it
        await _store.BinAsync(section, db =>
        {
            if (ids.Count > 0)
                foreach (var f in db.VaultFiles.IgnoreQueryFilters().AsTracking().Where(f => ids.Contains(f.Id)).ToList()) f.Folder = "";
            db.Remove(section);
            db.SaveChanges();
        });
        Changed?.Invoke();
    }

    // ----- saving details -----

    /// <summary>Saves what you can change on a file (name, note, folder, tags, expiry, favourite, deleted).</summary>
    public Task SaveAsync(IReadOnlyCollection<VaultFile> files) => files.Count == 0 ? Task.CompletedTask : _store.RunAsync(db =>
    {
        foreach (var f in files)
        {
            db.Attach(f);
            var e = db.Entry(f);
            foreach (var p in new[]
                     {
                         nameof(VaultFile.Name), nameof(VaultFile.FileName), nameof(VaultFile.Note), nameof(VaultFile.Tags), nameof(VaultFile.Folder), nameof(VaultFile.Hash),
                         nameof(VaultFile.Thumb), nameof(VaultFile.ExpiresAt), nameof(VaultFile.OpenedAt), nameof(VaultFile.IsFavorite), nameof(VaultFile.TrashedAt),
                         nameof(VaultFile.SortOrder), nameof(VaultFile.UpdatedAt), nameof(VaultFile.InvoiceJson), nameof(VaultFile.DocumentJson)
                     })
                e.Property(p).IsModified = true;
        }
        db.SaveChanges();
    });

    // ----- deleting -----

    /// <summary>Moves files to "Recently deleted".</summary>
    public async Task TrashAsync(IReadOnlyCollection<VaultFile> files, bool trashed = true)
    {
        foreach (var f in files) f.TrashedAt = trashed ? DateTime.Now : null;
        await SaveAsync(files);
        Changed?.Invoke();
    }

    /// <summary>Removes files and all their versions for good.</summary>
    public async Task DeleteForeverAsync(IReadOnlyCollection<VaultFile> files)
    {
        var ids = files.Select(f => f.Id).ToList();
        await _store.RunAsync(db =>
        {
            db.VaultFileVersions.IgnoreQueryFilters().Where(v => ids.Contains(v.FileId)).ExecuteDelete();
            db.VaultFiles.IgnoreQueryFilters().Where(f => ids.Contains(f.Id)).ExecuteDelete();
            // 2.0.0: kept with a contact, a project… — not any more
            db.FileLinks.IgnoreQueryFilters().Where(l => ids.Contains(l.FileId)).ExecuteDelete();
        });
        Changed?.Invoke();
    }

    /// <summary>Files deleted more than <see cref="TrashDays"/> days ago go for good (runs when the vault opens).</summary>
    public async Task<int> PurgeTrashAsync()
    {
        var all = await _store.RunAsync(db => db.VaultFiles.IgnoreQueryFilters().Where(f => f.TrashedAt != null).Select(f => new { f.Id, f.TrashedAt }).ToList());
        var limit = DateTime.Now.AddDays(-TrashDays);
        var old = all.Where(x => x.TrashedAt < limit).Select(x => x.Id).ToList();
        if (old.Count == 0) return 0;
        await _store.RunAsync(db =>
        {
            db.VaultFileVersions.IgnoreQueryFilters().Where(v => old.Contains(v.FileId)).ExecuteDelete();
            db.VaultFiles.IgnoreQueryFilters().Where(f => old.Contains(f.Id)).ExecuteDelete();
            db.FileLinks.IgnoreQueryFilters().Where(l => old.Contains(l.FileId)).ExecuteDelete();
        });
        return old.Count;
    }

    // ----- taking files out -----

    /// <summary>Writes a copy where you chose.</summary>
    public async Task SaveCopyAsync(VaultFile file, string path, int? version = null)
    {
        var bytes = await ReadAsync(file, version);
        await File.WriteAllBytesAsync(path, bytes);
    }

    /// <summary>A temporary decrypted copy in <c>Data\Temp</c> (for opening in another app or dragging out).</summary>
    public async Task<string> TempCopyAsync(VaultFile file)
    {
        var bytes = await ReadAsync(file);
        var dir = Path.Combine(TempRoot, Guid.NewGuid().ToString("N")[..10]);
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, SafeFileName(file.FileName.Length > 0 ? file.FileName : file.DisplayName));
        await File.WriteAllBytesAsync(path, bytes);
        return path;
    }

    /// <summary>
    /// Opens a temporary copy with the app Windows uses for it. If that app saves changes into the copy, Satchel offers to
    /// keep them as a new version.
    /// </summary>
    public async Task<bool> OpenAsync(VaultFile file)
    {
        var path = await TempCopyAsync(file);
        try
        {
#if DEBUG
            if (OpenCatcher != null) OpenCatcher(path);
            else
#endif
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            _toasts.Warning(ex is System.ComponentModel.Win32Exception { NativeErrorCode: 1155 }
                ? "There's no app on this PC for this kind of file — use Save a copy instead"
                : "Couldn't open it: " + ex.Message);
            Wipe(path);
            return false;
        }
        Watch(file, path);
        file.OpenedAt = DateTime.Now;
        await SaveAsync([file]);
        return true;
    }

    private sealed class OpenedCopy(int fileId, string name, string hash, FileSystemWatcher watcher)
    {
        public int FileId { get; } = fileId;
        public string Name { get; } = name;
        public string Hash { get; set; } = hash;
        public FileSystemWatcher Watcher { get; } = watcher;
        public Timer? Debounce { get; set; }
    }

    private void Watch(VaultFile file, string path)
    {
        try
        {
            var watcher = new FileSystemWatcher(Path.GetDirectoryName(path)!)
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
                IncludeSubdirectories = false
            };
            var copy = new OpenedCopy(file.Id, file.DisplayName, file.Hash, watcher);
            void Changed(object? _, FileSystemEventArgs e)
            {
                if (!string.Equals(e.FullPath, path, StringComparison.OrdinalIgnoreCase) && e is not RenamedEventArgs) return;
                copy.Debounce?.Dispose();
                copy.Debounce = new Timer(_ => Application.Current?.Dispatcher.BeginInvoke(() => _ = CheckCopyAsync(path)), null, 1500, Timeout.Infinite);
            }
            watcher.Changed += Changed;
            watcher.Created += Changed;
            watcher.Renamed += (s, e) => Changed(s, e);
            watcher.EnableRaisingEvents = true;
            lock (_opened) _opened[path] = copy;
        }
        catch
        {
            // Watching is a nicety: the copy still opens.
        }
    }

    /// <summary>The opened copy was saved by its app: offer to keep the change.</summary>
    private async Task CheckCopyAsync(string path)
    {
        OpenedCopy? copy;
        lock (_opened) _opened.TryGetValue(path, out copy);
        if (copy == null || !File.Exists(path)) return;
        byte[] bytes;
        try { bytes = await File.ReadAllBytesAsync(path); }
        catch (IOException) { return; } // still being written: the next change event comes
        var hash = Hash(bytes);
        if (hash.Equals(copy.Hash, StringComparison.OrdinalIgnoreCase)) return;
        copy.Hash = hash;
        _toasts.Show($"“{copy.Name}” was changed in its app", ToastKind.Info, "Keep the changes", async () =>
        {
            var file = await _store.RunAsync(db => db.VaultFiles.FirstOrDefault(f => f.Id == copy.FileId));
            if (file == null) { _toasts.Warning("That file isn't in the vault any more"); return; }
            try
            {
                await ReplaceAsync(file, bytes, file.FileName, "Changes from the opened copy");
                _toasts.Success($"Saved as version {file.Version}");
            }
            catch (Exception ex) { _toasts.Error("Couldn't save the changes: " + ex.Message); }
        }, durationMs: 12000, title: "Save into the vault?");
    }

    /// <summary>
    /// Wipes the temporary copies: each is overwritten before it's deleted. Files another app still holds open stay until the
    /// next time (startup, lock or exit).
    /// </summary>
    public static void CleanupTemp()
    {
        try
        {
            if (!Directory.Exists(TempRoot)) return;
            foreach (var file in Directory.EnumerateFiles(TempRoot, "*", SearchOption.AllDirectories)) Wipe(file);
            foreach (var dir in Directory.EnumerateDirectories(TempRoot).ToList())
            {
                try { Directory.Delete(dir, recursive: true); } catch { /* still in use */ }
            }
            if (!Directory.EnumerateFileSystemEntries(TempRoot).Any()) Directory.Delete(TempRoot);
        }
        catch
        {
            // best effort
        }
    }

    /// <summary>Stops watching opened copies (they're about to be wiped).</summary>
    public void StopWatching()
    {
        lock (_opened)
        {
            foreach (var copy in _opened.Values)
            {
                copy.Debounce?.Dispose();
                copy.Watcher.Dispose();
            }
            _opened.Clear();
        }
    }

    private static void Wipe(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists) return;
            if (info.IsReadOnly) info.IsReadOnly = false;
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.None))
            {
                var zeros = new byte[64 * 1024];
                long left = fs.Length;
                while (left > 0)
                {
                    int n = (int)Math.Min(zeros.Length, left);
                    fs.Write(zeros, 0, n);
                    left -= n;
                }
                fs.Flush(true);
            }
            File.Delete(path);
        }
        catch
        {
            // in use by its app: removed next time
        }
    }

    // ----- helpers -----

    public static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    public static string SafeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var clean = new string(name.Select(c => invalid.Contains(c) ? '_' : c).ToArray()).Trim();
        return clean.Length == 0 ? "file" : clean;
    }

    private static readonly HashSet<string> Compressed = new(StringComparer.OrdinalIgnoreCase)
    {
        ".zip", ".7z", ".rar", ".gz", ".tgz", ".bz2", ".xz", ".cab", ".jpg", ".jpeg", ".jfif", ".png", ".gif", ".webp", ".heic", ".mp3", ".m4a", ".aac", ".ogg",
        ".opus", ".mp4", ".mkv", ".mov", ".webm", ".m4v", ".docx", ".docm", ".xlsx", ".xlsm", ".pptx", ".odt", ".ods", ".odp", ".epub", ".pdf", ".kdbx", ".gpg"
    };

    /// <summary>Compresses text-like files when that saves at least a tenth (already-compressed formats are kept as they are).</summary>
    private static (byte[] Data, bool Compressed) Pack(byte[] bytes, FileKind kind, string fileName)
    {
        if (bytes.Length < 256 || Compressed.Contains(Path.GetExtension(fileName)) || kind is FileKind.Audio or FileKind.Video or FileKind.Archive) return (bytes, false);
        using var output = new MemoryStream();
        using (var brotli = new BrotliStream(output, CompressionLevel.Optimal, leaveOpen: true)) brotli.Write(bytes);
        var packed = output.ToArray();
        return packed.Length < bytes.Length * 0.9 ? (packed, true) : (bytes, false);
    }

    private static byte[] Unpack(byte[] data)
    {
        using var input = new MemoryStream(data);
        using var brotli = new BrotliStream(input, CompressionMode.Decompress);
        using var output = new MemoryStream();
        brotli.CopyTo(output);
        return output.ToArray();
    }

    private static byte[]? Thumb(byte[] bytes)
    {
        try { return ImageService.Resize(bytes, 360, photo: true); }
        catch { return null; }
    }
}
