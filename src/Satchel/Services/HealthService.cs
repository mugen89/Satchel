using Microsoft.EntityFrameworkCore;
using Satchel.Data;
using Satchel.Models;

namespace Satchel.Services;

/// <summary>A dose planned for a time of day, and whether it was taken (or skipped).</summary>
public sealed record PlannedDose(Medication Medication, DateTime At, MedicationDose? Log)
{
    public bool IsTaken => Log?.TakenAt != null;
    public bool IsSkipped => Log?.Skipped == true && Log.TakenAt == null;
    public bool IsOpen => Log == null || (Log.TakenAt == null && !Log.Skipped);
    public bool IsLate => IsOpen && At < DateTime.Now.AddMinutes(-30);
    public string TimeText => Core.Format.Time(At);
    public string StateText => IsTaken ? "Taken " + Core.Format.Time(Log!.TakenAt!.Value) : IsSkipped ? "Skipped" : IsLate ? "Not taken yet" : "Due " + TimeText;
}

/// <summary>
/// Doses taken from anywhere (the Health page, a reminder's "Taken" button): one place writes them, counts the stock down,
/// and tells the page to reload.
/// </summary>
public sealed class HealthService
{
    private readonly DataStore _store;

    public HealthService(DataStore store) => _store = store;

    /// <summary>A dose was taken or skipped, or the stock changed (the Health page reloads).</summary>
    public event Action? Changed;

    public void RaiseChanged() => Changed?.Invoke();

    /// <summary>The day's planned doses of every active medicine, with what was logged for them.</summary>
    public static List<PlannedDose> Plan(IEnumerable<Medication> meds, IEnumerable<MedicationDose> logs, DateTime day)
    {
        day = day.Date;
        var byKey = logs.GroupBy(d => (d.MedicationId, d.ScheduledAt)).ToDictionary(g => g.Key, g => g.OrderByDescending(d => d.TakenAt != null).First());
        var list = new List<PlannedDose>();
        foreach (var m in meds.Where(m => m.IsDueOn(day)))
            foreach (var t in m.TimeList)
            {
                var at = day + t;
                list.Add(new PlannedDose(m, at, byKey.GetValueOrDefault((m.Id, at))));
            }
        return list.OrderBy(d => d.At).ThenBy(d => d.Medication.SortOrder).ToList();
    }

    /// <summary>Logs a dose as taken now (a planned one, or one taken when needed with <paramref name="scheduledAt"/> null).</summary>
    public async Task TakeAsync(int medicationId, DateTime? scheduledAt)
    {
        var now = DateTime.Now;
        await _store.RunAsync(db =>
        {
            var at = scheduledAt ?? now;
            var existing = scheduledAt == null ? null : db.MedicationDoses.FirstOrDefault(d => d.MedicationId == medicationId && d.ScheduledAt == at);
            if (existing != null)
            {
                if (existing.TakenAt != null) return; // already taken: don't count the stock down twice
                existing.TakenAt = now;
                existing.Skipped = false;
                db.Update(existing);
            }
            else db.Add(new MedicationDose { MedicationId = medicationId, ScheduledAt = at, TakenAt = now });
            db.SaveChanges();
            db.Medications.Where(m => m.Id == medicationId && m.Stock != null && m.Stock > 0).ExecuteUpdate(s => s.SetProperty(m => m.Stock, m => m.Stock - 1));
        });
        Changed?.Invoke();
    }

    public async Task SkipAsync(int medicationId, DateTime scheduledAt)
    {
        await _store.RunAsync(db =>
        {
            var existing = db.MedicationDoses.FirstOrDefault(d => d.MedicationId == medicationId && d.ScheduledAt == scheduledAt);
            if (existing != null)
            {
                if (existing.TakenAt != null) return;
                existing.Skipped = true;
                db.Update(existing);
            }
            else db.Add(new MedicationDose { MedicationId = medicationId, ScheduledAt = scheduledAt, Skipped = true });
            db.SaveChanges();
        });
        Changed?.Invoke();
    }

    /// <summary>Takes back a dose logged by mistake (the stock goes back up if it was counted).</summary>
    public async Task UndoAsync(MedicationDose dose)
    {
        var id = dose.Id;
        var medicationId = dose.MedicationId;
        bool wasTaken = dose.TakenAt != null;
        await _store.RunAsync(db =>
        {
            db.MedicationDoses.Where(d => d.Id == id).ExecuteDelete();
            if (wasTaken) db.Medications.Where(m => m.Id == medicationId && m.Stock != null).ExecuteUpdate(s => s.SetProperty(m => m.Stock, m => m.Stock + 1));
        });
        Changed?.Invoke();
    }
}
