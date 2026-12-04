using Microsoft.EntityFrameworkCore;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;

namespace Satchel.Services;

/// <summary>Everything in Home &amp; car at once: things and vehicles, their jobs, their log.</summary>
public sealed record HomeData(List<HomeItem> Items, List<HomeJob> Jobs, List<HomeLog> Logs)
{
    public HomeItem? Item(int id) => id == 0 ? null : Items.FirstOrDefault(i => i.Id == id);

    /// <summary>A vehicle's reading now (the highest known), 0 for a thing or none yet.</summary>
    public int OdometerOf(int itemId) => Item(itemId) is { IsVehicle: true } ? HomeMath.Odometer(itemId, Logs, Jobs) : 0;

    /// <summary>"Service · Skoda Octavia" — a job and what it's for.</summary>
    public string WhatFor(HomeJob job) => Item(job.ItemId)?.DisplayName ?? "Home";
}

/// <summary>A job marked done, and how to take it back.</summary>
public sealed record HomeDone(HomeJob Job, HomeLog? Log, Func<Task> Undo);

/// <summary>
/// 2.0.0, Home &amp; car: reads and writes things, vehicles, their repeating jobs and their log, for the page, the reminders
/// and the calendar. A receipt goes into the File vault ("Receipts") and the thing keeps a link to it.
/// </summary>
public sealed class HomeService
{
    public const string ReceiptsFolder = "Receipts";

    private readonly DataStore _store;
    private readonly FileVault _files;

    public HomeService(DataStore store, FileVault files)
    {
        _store = store;
        _files = files;
    }

    /// <summary>Something changed outside the page (the calendar moved a date, a job was done from elsewhere).</summary>
    public event Action? Changed;
    public void RaiseChanged() => Changed?.Invoke();

    public Task<HomeData> LoadAsync() => _store.RunAsync(db => new HomeData(
        db.HomeItems.OrderBy(i => i.SortOrder).ThenBy(i => i.Id).ToList(),
        db.HomeJobs.OrderBy(j => j.Id).ToList(),
        db.HomeLogs.OrderByDescending(l => l.Date).ThenByDescending(l => l.Id).ToList()));

    public async Task SaveAsync(HomeItem item)
    {
        item.Touch();
        if (item.IsNew)
        {
            if (item.SortOrder == 0) item.SortOrder = DateTime.Now.Ticks / 1e7;
            await _store.AddAsync(item);
        }
        else await _store.UpdateAsync(item);
    }

    public async Task SaveAsync(HomeJob job)
    {
        job.Touch();
        if (job.IsNew) await _store.AddAsync(job);
        else await _store.UpdateAsync(job);
    }

    public async Task SaveAsync(HomeLog log)
    {
        log.Touch();
        if (log.IsNew) await _store.AddAsync(log);
        else await _store.UpdateAsync(log);
    }

    /// <summary>A thing or a vehicle, with its jobs and its log (all of them, a private one too: nothing is left without its thing).</summary>
    public Task DeleteAsync(HomeItem item) => _store.BinAsync(item, db =>
    {
        // 2.0.0: one entry in Recently deleted (its transaction is the bin's)
        db.HomeLogs.RemoveRange(db.HomeLogs.IgnoreQueryFilters().Where(l => l.ItemId == item.Id).ToList());
        db.HomeJobs.RemoveRange(db.HomeJobs.IgnoreQueryFilters().Where(j => j.ItemId == item.Id).ToList());
        db.HomeItems.Remove(item);
        db.SaveChanges();
    });

    public Task DeleteAsync(HomeJob job) => _store.DeleteAsync(job);
    public Task DeleteAsync(HomeLog log) => _store.DeleteAsync(log);

    /// <summary>A job deleted a moment ago, back: the lines of the log it was done in point to it again (the calendar's "done" marks).</summary>
    public async Task RestoreAsync(HomeJob job)
    {
        int oldId = job.Id;
        job.Id = 0;
        await SaveAsync(job);
        if (oldId > 0 && oldId != job.Id)
            await _store.RunAsync(db => db.HomeLogs.IgnoreQueryFilters().Where(l => l.JobId == oldId).ExecuteUpdate(s => s.SetProperty(l => l.JobId, job.Id)));
    }

    /// <summary>
    /// Done on <paramref name="doneOn"/> (at <paramref name="doneKm"/>): the job moves on to its next date and distance, and a
    /// line goes in the log when there's a cost, a reading or a note to keep. The result can undo both.
    /// </summary>
    public async Task<HomeDone> MarkDoneAsync(HomeJob job, DateTime doneOn, int doneKm, decimal? cost, string note)
    {
        var before = (job.DueOn, job.DueKm, job.LastDoneOn, job.LastDoneKm);
        var (due, km) = HomeMath.NextAfter(job, doneOn, doneKm);
        job.LastDoneOn = doneOn.Date;
        job.LastDoneKm = doneKm;
        job.DueOn = due;
        job.DueKm = km;
        await SaveAsync(job);
        HomeLog? log = null;
        note = note.Trim();
        if (cost is > 0 || doneKm > 0 || note.Length > 0)
        {
            log = new HomeLog
            {
                ItemId = job.ItemId, JobId = job.Id, Kind = HomeMath.LogKindOf(job.Kind), Date = doneOn.Date, Amount = cost is > 0 ? cost : null,
                Odometer = doneKm, Note = note.Length > 0 ? note : job.DisplayTitle, IsPrivate = job.IsPrivate
            };
            await SaveAsync(log);
        }
        return new HomeDone(job, log, async () =>
        {
            (job.DueOn, job.DueKm, job.LastDoneOn, job.LastDoneKm) = before;
            await SaveAsync(job);
            if (log != null) await DeleteAsync(log);
        });
    }

    // ----- receipts (in the File vault) -----

    /// <summary>Adds a file from disk to the File vault ("Receipts"), or finds the copy already there; null with the reason when it can't.</summary>
    public async Task<(VaultFile? File, string? Problem)> AddReceiptAsync(string path)
    {
        var import = await _files.AddFilesAsync([path], ReceiptsFolder);
        if ((import.Added.FirstOrDefault() ?? import.Duplicates.FirstOrDefault()) is { } file) return (file, null);
        return (null, import.Problems.FirstOrDefault() ?? "It couldn't be added");
    }

    /// <summary>The files a set of things link to (a private one stays out while private items are hidden).</summary>
    public Task<Dictionary<int, VaultFile>> ReceiptsAsync(IEnumerable<int> ids)
    {
        var wanted = ids.Where(id => id > 0).Distinct().ToList();
        if (wanted.Count == 0) return Task.FromResult(new Dictionary<int, VaultFile>());
        return _store.RunAsync(db => db.VaultFiles.Where(f => wanted.Contains(f.Id) && f.TrashedAt == null).ToList().ToDictionary(f => f.Id));
    }

    /// <summary>The files in the vault to pick a receipt from (Receipts first, then the newest).</summary>
    public Task<List<VaultFile>> VaultFilesAsync() => _store.RunAsync(db => db.VaultFiles.Where(f => f.TrashedAt == null).ToList()
        .OrderByDescending(f => string.Equals(f.Folder.Trim(), ReceiptsFolder, StringComparison.CurrentCultureIgnoreCase))
        .ThenByDescending(f => f.CreatedAt).ToList());

    public Task<bool> OpenAsync(VaultFile file) => _files.OpenAsync(file);
}
