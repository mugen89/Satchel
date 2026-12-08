using Microsoft.EntityFrameworkCore;
using Satchel.Data;
using Satchel.Models;

namespace Satchel.Services;

/// <summary>2.0.0 Habits: the days each habit was done, read and written — from the tab, Today or a reminder.</summary>
public sealed class HabitService(DataStore store)
{
    /// <summary>A day was ticked or unticked (the habit's id): the pages that show it catch up.</summary>
    public event Action<int>? Changed;

    /// <summary>Each habit's days done: day → times.</summary>
    public Task<Dictionary<int, Dictionary<DateTime, int>>> CountsAsync(IReadOnlyCollection<int> habitIds) => store.RunAsync(db =>
        db.HabitChecks.AsNoTracking().Where(c => habitIds.Contains(c.HabitId)).Select(c => new { c.HabitId, c.Day, c.Count }).ToList()
            .GroupBy(c => c.HabitId)
            .ToDictionary(g => g.Key, g => g.GroupBy(c => c.Day.Date).ToDictionary(d => d.Key, d => d.Sum(c => c.Count))));

    /// <summary>The times done on a day, changed by <paramref name="delta"/> (none left: the day's check goes). Gives how many now.</summary>
    public async Task<int> AddAsync(int habitId, DateTime day, int delta)
    {
        day = day.Date;
        var now = await store.RunAsync(db =>
        {
            // tracked: the context reads without tracking by default, and the count is changed in place
            var rows = db.HabitChecks.AsTracking().Where(c => c.HabitId == habitId && c.Day == day).ToList();
            int count = Math.Max(0, rows.Sum(c => c.Count) + delta);
            if (rows.Count == 1 && count > 0) rows[0].Count = count;
            else
            {
                db.HabitChecks.RemoveRange(rows);
                if (count > 0) db.HabitChecks.Add(new HabitCheck { HabitId = habitId, Day = day, Count = count });
            }
            db.SaveChanges();
            return count;
        });
        Changed?.Invoke(habitId);
        return now;
    }

    /// <summary>
    /// The one tap: a once-a-day habit's day (or a weekly one's) ticked or unticked; a counted one gets one more (its minus
    /// takes one off).
    /// </summary>
    public Task<int> TapAsync(Habit h, DateTime day, int countThatDay) =>
        AddAsync(h.Id, day, h.IsCounted && !h.IsWeekly ? 1 : countThatDay > 0 ? -countThatDay : 1);

    /// <summary>
    /// Done, from a reminder: a counted habit once more; any other the day ticked — already ticked (in the tab meanwhile), it's
    /// left as it is. Gives how many times that day now.
    /// </summary>
    public async Task<int> DoneAsync(Habit h, DateTime day)
    {
        day = day.Date;
        var counts = await CountsAsync([h.Id]);
        int now = counts.TryGetValue(h.Id, out var c) && c.TryGetValue(day, out var n) ? n : 0;
        if (!(h.IsCounted && !h.IsWeekly) && now > 0) return now;
        return await AddAsync(h.Id, day, 1);
    }
}
