using System.IO;
using Microsoft.EntityFrameworkCore;
using Satchel.Data;
using Satchel.Models;

namespace Satchel.Services;

/// <summary>
/// 2.0.0: audiobooks — a folder of sound files or one file, found again on any computer the way Software's paths are
/// ({Drive}\…, {Satchel}\…). Your place and speed are saved as plain numbers, so they're kept even while Satchel is locked
/// (the music goes on playing on the lock screen).
/// </summary>
public sealed class AudiobookService
{
    private readonly DataStore _store;

    public AudiobookService(DataStore store)
    {
        _store = store;
    }

    /// <summary>Books were added, read again, renamed or deleted.</summary>
    public event Action? Changed;

    /// <summary>A book's place, speed or "finished" changed (its card follows).</summary>
    public event Action<Audiobook>? PlaceChanged;

    /// <summary>Tests: what "Add a book" picks instead of opening a window (true = a folder).</summary>
    public static Func<bool, string?>? PickCatcher { get; set; }

    /// <summary>Goes up with every change: a list read while something changed is read again (it may be older than the change).</summary>
    public int Version { get; private set; }

    private void Bump() => Version++;

    public Task<List<Audiobook>> ListAsync() => _store.ListAsync<Audiobook>(q => q.OrderBy(b => b.SortOrder).ThenBy(b => b.Id));

    /// <summary>The book's folder or file on this computer.</summary>
    public static string FullPath(Audiobook b) => SoftwareService.Expand(b.Location);

    /// <summary>The book can be played here: its folder or file is on this computer (the drive is plugged in).</summary>
    public static bool IsHere(Audiobook b)
    {
        var p = FullPath(b);
        try { return p.Length > 0 && (File.Exists(p) || Directory.Exists(p)); }
        catch { return false; }
    }

    /// <summary>A file of the book, as a whole path ("" when there's no such part).</summary>
    public static string PartPath(Audiobook b, int part)
    {
        var parts = b.Contents.Parts;
        if (part < 0 || part >= parts.Count) return "";
        var root = FullPath(b);
        return parts[part].File.Length == 0 ? root : Path.Combine(root, parts[part].File);
    }

    /// <summary>Reads a folder or a file and keeps it as a book; null when it has no sound files.</summary>
    public async Task<Audiobook?> AddAsync(string path)
    {
        Bump();
        var read = await Task.Run(() => AudiobookFiles.ReadBook(path));
        if (read == null) return null;
        byte[]? cover = null;
        if (read.Cover is { } picture) cover = await Task.Run(() => { try { return ImageService.Resize(picture, 480, photo: true); } catch { return null; } });
        double order = await _store.RunAsync(db => db.Audiobooks.IgnoreQueryFilters().Select(b => (double?)b.SortOrder).Max() ?? 0);
        var book = new Audiobook
        {
            Title = read.Title, Author = read.Author, Location = SoftwareService.Shorten(path), ContentsJson = read.Contents.ToJson(), Cover = cover,
            Length = read.Contents.Length, SortOrder = order + 1
        };
        await _store.AddAsync(book);
        Changed?.Invoke();
        return book;
    }

    /// <summary>
    /// Reads the book's files again (added, renamed, longer). Your place stays in the same file when it's still there.
    /// False when the folder or file isn't here.
    /// </summary>
    public async Task<bool> LookAgainAsync(Audiobook book)
    {
        var path = FullPath(book);
        var read = await Task.Run(() => AudiobookFiles.ReadBook(path));
        if (read == null) return false;
        Bump();
        var oldFile = book.Contents.Parts.ElementAtOrDefault(book.Part)?.File;
        int part = oldFile == null ? -1 : read.Contents.Parts.FindIndex(p => string.Equals(p.File, oldFile, StringComparison.OrdinalIgnoreCase));
        // the same file (wherever it is now): the same place in it; it's gone: the start of the file now in its place
        if (part < 0)
        {
            part = Math.Min(book.Part, Math.Max(0, read.Contents.Parts.Count - 1));
            book.Position = 0;
        }
        book.ContentsJson = read.Contents.ToJson();
        book.Length = read.Contents.Length;
        book.Part = part;
        if (book.Cover == null && read.Cover is { } picture)
            book.Cover = await Task.Run(() => { try { return ImageService.Resize(picture, 480, photo: true); } catch { return null; } });
        await _store.SaveColumnsAsync(book, [nameof(Audiobook.ContentsJson), nameof(Audiobook.Length), nameof(Audiobook.Part), nameof(Audiobook.Position), nameof(Audiobook.Cover)]);
        Changed?.Invoke();
        return true;
    }

    /// <summary>Its name, author or privacy (a real edit: it's in Recently changed).</summary>
    public async Task SaveAsync(Audiobook book)
    {
        Bump();
        book.UpdatedAt = DateTime.Now;
        await _store.SaveColumnsAsync(book, [nameof(Audiobook.Title), nameof(Audiobook.Author), nameof(Audiobook.IsPrivate), nameof(Audiobook.UpdatedAt)]);
        Changed?.Invoke();
    }

    /// <summary>Your place in it (the player saves it as you listen): numbers only, so it works while locked too.</summary>
    public async Task SavePlaceAsync(Audiobook book)
    {
        Bump();
        int id = book.Id, part = book.Part;
        double position = Math.Round(book.Position, 1);
        var at = book.LastPlayedAt;
        if (id == 0) return;
        using var quiet = DataChanges.Quiet();
        try
        {
            await _store.RunAsync(db => db.Audiobooks.IgnoreQueryFilters().Where(b => b.Id == id)
                .ExecuteUpdate(s => s.SetProperty(b => b.Part, part).SetProperty(b => b.Position, position).SetProperty(b => b.LastPlayedAt, at)));
        }
        catch (Exception ex) { App.Log("Audiobooks: saving the place", ex); }
        PlaceChanged?.Invoke(book);
    }

    /// <summary>The lengths the player learned (a file whose header didn't say).</summary>
    public async Task SaveLengthsAsync(Audiobook book)
    {
        Bump();
        using var quiet = DataChanges.Quiet();
        try { await _store.SaveColumnsAsync(book, [nameof(Audiobook.ContentsJson), nameof(Audiobook.Length)]); }
        catch (Exception ex) { App.Log("Audiobooks: saving the lengths", ex); }
        PlaceChanged?.Invoke(book);
    }

    public async Task SaveSpeedAsync(Audiobook book)
    {
        Bump();
        int id = book.Id;
        double speed = book.Speed;
        if (id == 0) return;
        using var quiet = DataChanges.Quiet();
        try { await _store.RunAsync(db => db.Audiobooks.IgnoreQueryFilters().Where(b => b.Id == id).ExecuteUpdate(s => s.SetProperty(b => b.Speed, speed))); }
        catch (Exception ex) { App.Log("Audiobooks: saving the speed", ex); }
        PlaceChanged?.Invoke(book);
    }

    /// <summary>Finished (with the date), or not: "Start again" also puts your place back at the start.</summary>
    public async Task SetFinishedAsync(Audiobook book, bool finished, bool fromStart = false)
    {
        Bump();
        int id = book.Id;
        book.FinishedAt = finished ? DateTime.Now : null;
        if (fromStart) { book.Part = 0; book.Position = 0; }
        var (at, part, position) = (book.FinishedAt, book.Part, book.Position);
        using var quiet = DataChanges.Quiet();
        await _store.RunAsync(db => db.Audiobooks.IgnoreQueryFilters().Where(b => b.Id == id)
            .ExecuteUpdate(s => s.SetProperty(b => b.FinishedAt, at).SetProperty(b => b.Part, part).SetProperty(b => b.Position, position)));
        PlaceChanged?.Invoke(book);
    }

    /// <summary>"Start again": not finished, not started, your place at the very start.</summary>
    public async Task StartAgainAsync(Audiobook book)
    {
        Bump();
        int id = book.Id;
        book.FinishedAt = null;
        book.LastPlayedAt = null;
        book.Part = 0;
        book.Position = 0;
        using var quiet = DataChanges.Quiet();
        await _store.RunAsync(db => db.Audiobooks.IgnoreQueryFilters().Where(b => b.Id == id)
            .ExecuteUpdate(s => s.SetProperty(b => b.FinishedAt, (DateTime?)null).SetProperty(b => b.LastPlayedAt, (DateTime?)null)
                .SetProperty(b => b.Part, 0).SetProperty(b => b.Position, 0.0)));
        PlaceChanged?.Invoke(book);
    }

    /// <summary>Into Recently deleted (the files on the drive aren't touched). The bin entry's id, for Undo.</summary>
    public async Task<int?> DeleteAsync(Audiobook book)
    {
        Bump();
        var entry = await _store.BinAsync(book, db =>
        {
            db.Remove(book);
            db.SaveChanges();
        });
        Changed?.Invoke();
        return entry;
    }

    public async Task RestoreAsync(int entry)
    {
        Bump();
        await _store.RestoreFromBinAsync(entry);
        Changed?.Invoke();
    }

    /// <summary>Asks for a folder (or a file) the way Windows does; tests answer through <see cref="PickCatcher"/>.</summary>
    public static string? Pick(bool folder)
    {
        if (PickCatcher is { } catcher) return catcher(folder);
        if (folder)
        {
            var dlg = new Microsoft.Win32.OpenFolderDialog { Title = "The folder of an audiobook" };
            return dlg.ShowDialog() == true ? dlg.FolderName : null;
        }
        var file = new Microsoft.Win32.OpenFileDialog
        {
            Title = "An audiobook file",
            Filter = "Audiobooks|" + string.Join(";", AudiobookFiles.Extensions.Select(e => "*" + e)) + "|All files|*.*"
        };
        return file.ShowDialog() == true ? file.FileName : null;
    }
}
