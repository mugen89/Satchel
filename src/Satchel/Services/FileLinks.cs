using Microsoft.EntityFrameworkCore;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;

namespace Satchel.Services;

/// <summary>What a file box is on: its name for the links, the File vault folder its files go into, and its tab.</summary>
public sealed record FileOwner(string Key, string Folder, string Tab, string Hint);

/// <summary>
/// 2.0.0: files kept with things in other tabs (<see cref="FileLink"/>) — each one in the File vault, in a folder named after
/// its tab, so it's encrypted with the rest of Satchel's data on the drive and found in the File vault too. The same file
/// again isn't stored twice: the one there is linked. Taken off a thing, a file stays in the File vault.
/// </summary>
public static class FileLinks
{
    public static readonly FileOwner Contact = new("contact", "Contacts", "Contacts", "A document, a scan, a photo — kept with this contact.");
    public static readonly FileOwner Project = new("project", "Projects", "Projects", "A plan, a contract, a sketch — kept with this project.");
    public static readonly FileOwner Task = new("task", "Tasks", "Tasks", "A form to fill in, a scan, a screenshot — kept with this task.");
    public static readonly FileOwner Home = new("home", "Home & car", "Home", "A manual, a warranty card, a photo of the label — kept with it.");
    public static readonly FileOwner Meter = new("meter", "Meters", "Meters", "A photo of the meter, the contract, a bill — kept with this meter.");
    public static readonly FileOwner License = new("license", "Licences", "Licenses", "A key file, the invoice, the licence itself — kept with this key.");
    public static readonly FileOwner Trip = new("trip", "Travel", "Travel", "A map, a guide, a list from a friend — kept with this trip.");

    public static IReadOnlyList<FileOwner> All { get; } = [Contact, Project, Task, Home, Meter, License, Trip];

    public static FileOwner? Of(string key) => All.FirstOrDefault(o => o.Key == key);

    /// <summary>The files kept with a thing, in the order they were added (none in a trash).</summary>
    public static Task<List<VaultFile>> FilesOfAsync(DataStore store, string owner, int ownerId) => store.RunAsync(db =>
    {
        var links = db.FileLinks.Where(l => l.Owner == owner && l.OwnerId == ownerId).OrderBy(l => l.SortOrder).ThenBy(l => l.Id).Select(l => l.FileId).ToList();
        if (links.Count == 0) return new List<VaultFile>();
        var files = db.VaultFiles.Where(f => links.Contains(f.Id) && f.TrashedAt == null).ToList().ToDictionary(f => f.Id);
        return links.Distinct().Where(files.ContainsKey).Select(id => files[id]).ToList();
    });

    /// <summary>How many files each of these things has (a badge on a list's rows).</summary>
    public static Task<Dictionary<int, int>> CountsAsync(DataStore store, string owner) => store.RunAsync(db =>
        db.FileLinks.Where(l => l.Owner == owner && db.VaultFiles.Any(f => f.Id == l.FileId && f.TrashedAt == null))
            .GroupBy(l => l.OwnerId).Select(g => new { g.Key, Count = g.Count() }).ToDictionary(x => x.Key, x => x.Count));

    /// <summary>
    /// Files from disk kept with a thing: into the File vault (its folder; a file there already is the one linked), then
    /// linked. Private when the thing is (the ones new to the vault). Gives the files now kept with it, and what couldn't come in.
    /// </summary>
    public static async Task<(List<VaultFile> Files, List<string> Problems)> AddAsync(DataStore store, FileVault vault, FileOwner owner, int ownerId,
        IEnumerable<string> paths, bool isPrivate)
    {
        var import = await vault.AddFilesAsync(paths, owner.Folder);
        if (isPrivate && import.Added.Count > 0)
        {
            foreach (var f in import.Added) f.IsPrivate = true;
            var ids = import.Added.Select(f => f.Id).ToList();
            await store.RunAsync(db => db.VaultFiles.IgnoreQueryFilters().Where(f => ids.Contains(f.Id)).ExecuteUpdate(s => s.SetProperty(f => f.IsPrivate, true)));
        }
        var files = import.Added.Concat(import.Duplicates).DistinctBy(f => f.Id).ToList();
        await LinkAsync(store, owner.Key, ownerId, files.Select(f => f.Id));
        return (files, import.Problems);
    }

    /// <summary>Files of the File vault kept with a thing (those kept with it already stay as they are).</summary>
    public static Task LinkAsync(DataStore store, string owner, int ownerId, IEnumerable<int> fileIds)
    {
        var ids = fileIds.Distinct().ToList();
        if (ids.Count == 0) return System.Threading.Tasks.Task.CompletedTask;
        return store.RunAsync(db =>
        {
            var have = db.FileLinks.IgnoreQueryFilters().Where(l => l.Owner == owner && l.OwnerId == ownerId).Select(l => l.FileId).ToList();
            double order = db.FileLinks.IgnoreQueryFilters().Where(l => l.Owner == owner && l.OwnerId == ownerId).Select(l => (double?)l.SortOrder).Max() ?? 0;
            foreach (var id in ids.Where(i => !have.Contains(i)))
                db.FileLinks.Add(new FileLink { Owner = owner, OwnerId = ownerId, FileId = id, SortOrder = ++order });
            db.SaveChanges();
        });
    }

    /// <summary>A file taken off a thing (it stays in the File vault).</summary>
    public static Task UnlinkAsync(DataStore store, string owner, int ownerId, int fileId) => store.RunAsync(db =>
        db.FileLinks.IgnoreQueryFilters().Where(l => l.Owner == owner && l.OwnerId == ownerId && l.FileId == fileId).ExecuteDelete());

    /// <summary>"PDF · 245 KB · 3 Dec 2026".</summary>
    public static string Detail(VaultFile f) => $"{f.Subtitle} · {Format.Date(f.CreatedAt)}";
}
