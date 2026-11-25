using Satchel.Data;
using Satchel.Models;

namespace Satchel.Services;

/// <summary>Where a skill's hours come from, and how a parent adds up its sub-skills.</summary>
public static class SkillMath
{
    /// <summary>A course's share of a skill: the time studied on it — or, once finished, at least what the course says it takes.</summary>
    public static int CourseMinutes(int studied, CourseStatus status, double hoursEstimate) =>
        status == CourseStatus.Done ? Math.Max(studied, (int)Math.Round(hoursEstimate * 60)) : studied;

    /// <summary>
    /// Each skill's own minutes: what you had before you started, your practice, and the linked courses (from Learning).
    /// Sub-skills aren't included here (see <see cref="Totals"/>).
    /// </summary>
    public static Dictionary<int, int> MinutesBySkill(AppDbContext db)
    {
        var result = db.Skills.Select(s => new { s.Id, s.StartingMinutes }).ToList().ToDictionary(s => s.Id, s => s.StartingMinutes);
        foreach (var g in db.SkillPractices.GroupBy(p => p.SkillId).Select(g => new { g.Key, Minutes = g.Sum(p => p.Minutes) }).ToList())
            if (result.ContainsKey(g.Key)) result[g.Key] += g.Minutes;
        var courses = db.Courses.Where(c => c.SkillId != null).Select(c => new { c.Id, c.SkillId, c.Status, c.HoursEstimate }).ToList();
        if (courses.Count > 0)
        {
            var ids = courses.Select(c => c.Id).ToList();
            var studied = db.StudySessions.Where(s => ids.Contains(s.CourseId)).GroupBy(s => s.CourseId).Select(g => new { g.Key, Minutes = g.Sum(s => s.Minutes) }).ToList()
                .ToDictionary(x => x.Key, x => x.Minutes);
            foreach (var c in courses)
                if (c.SkillId is int sid && result.ContainsKey(sid))
                    result[sid] += CourseMinutes(studied.GetValueOrDefault(c.Id), c.Status, c.HoursEstimate);
        }
        return result;
    }

    /// <summary>Each skill's minutes with everything under it (a parent's level grows with its sub-skills).</summary>
    public static Dictionary<int, int> Totals(IReadOnlyCollection<Skill> skills, IReadOnlyDictionary<int, int> own)
    {
        var children = skills.Where(s => s.ParentId != null).ToLookup(s => s.ParentId!.Value);
        var totals = new Dictionary<int, int>();
        int Sum(Skill s, int depth)
        {
            if (totals.TryGetValue(s.Id, out var known)) return known;
            int total = own.GetValueOrDefault(s.Id);
            if (depth < 20) foreach (var c in children[s.Id]) total += Sum(c, depth + 1);
            totals[s.Id] = total;
            return total;
        }
        foreach (var s in skills) Sum(s, 0);
        return totals;
    }
}
