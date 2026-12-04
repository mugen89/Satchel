using Microsoft.EntityFrameworkCore;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;

namespace Satchel.Services;

/// <summary>A basket saved into Money from a week's list: what it came to, the day, how many lines.</summary>
public sealed record BasketSum(decimal Total, DateTime Date, int Lines);

/// <summary>Everything the Meals tab shows at once: the planned meals, the weeks' lists and costs, the recipes to plan from.</summary>
public sealed record MealData(List<MealEntry> Meals, List<MealWeek> Weeks, List<Recipe> Recipes, Dictionary<string, BasketSum> Baskets)
{
    public Recipe? Recipe(int? id) => id is > 0 ? Recipes.FirstOrDefault(r => r.Id == id) : null;
    public MealWeek? Week(DateTime start) => Weeks.FirstOrDefault(w => w.Start.Date == start.Date);
    public IEnumerable<MealEntry> In(DateTime start, int days = 7) => Meals.Where(m => m.Date.Date >= start.Date && m.Date.Date < start.Date.AddDays(days));

    /// <summary>What a week's shopping cost: its baskets in Money, plus what was typed here. Null when there's nothing.</summary>
    public decimal? CostOf(MealWeek? week)
    {
        if (week == null) return null;
        var sums = week.Batches.Select(b => Baskets.GetValueOrDefault(b)).Where(b => b != null).ToList();
        if (sums.Count == 0 && week.Cost == null) return null;
        return sums.Sum(b => b!.Total) + (week.Cost ?? 0);
    }

    /// <summary>The baskets of a week that are still in Money.</summary>
    public int BasketCount(MealWeek? week) => week?.Batches.Count(b => Baskets.ContainsKey(b)) ?? 0;
}

/// <summary>
/// 2.0.0 Meals: reads and writes the week's meals and each week's list and cost. Ticking a recipe's meal as cooked logs it in
/// the Recipe book too ("I cooked it"), and unticking takes that back. A basket is saved in Money (see the page), and the week
/// keeps its batch id so the cost adds up from there.
/// </summary>
public sealed class MealService
{
    private readonly DataStore _store;

    public MealService(DataStore store) => _store = store;

    /// <summary>Something changed outside the page (the calendar moved a meal).</summary>
    public event Action? Changed;
    public void RaiseChanged() => Changed?.Invoke();

    public Task<MealData> LoadAsync() => _store.RunAsync(db =>
    {
        var meals = db.MealEntries.OrderBy(m => m.Date).ThenBy(m => m.Slot).ThenBy(m => m.SortOrder).ThenBy(m => m.Id).ToList();
        var weeks = db.MealWeeks.OrderBy(w => w.Start).ToList();
        // the lists don't need the big photos: thumbnails only
        var recipes = db.Recipes.Select(r => new Recipe
        {
            Id = r.Id, Title = r.Title, Thumb = r.Thumb, Servings = r.Servings, Ingredients = r.Ingredients, IsFavorite = r.IsFavorite, Rating = r.Rating,
            CookedCount = r.CookedCount, LastCookedAt = r.LastCookedAt, Course = r.Course, Cuisine = r.Cuisine, Tags = r.Tags, PrepMinutes = r.PrepMinutes,
            CookMinutes = r.CookMinutes, Color = r.Color, IsPrivate = r.IsPrivate, CreatedAt = r.CreatedAt, UpdatedAt = r.UpdatedAt,
        }).ToList();
        var batches = weeks.SelectMany(w => w.Batches).Distinct().ToList();
        var baskets = batches.Count == 0 ? [] : db.MoneyEntries.Where(e => batches.Contains(e.BatchId)).ToList()
            .GroupBy(e => e.BatchId)
            .ToDictionary(g => g.Key, g => new BasketSum(-g.Sum(e => e.Signed), g.Min(e => e.Date), g.Count()));
        return new MealData(meals, weeks, recipes, baskets);
    });

    public async Task SaveAsync(MealEntry meal)
    {
        meal.Touch();
        if (meal.IsNew) await _store.AddAsync(meal);
        else await _store.UpdateAsync(meal);
    }

    public async Task AddRangeAsync(IReadOnlyList<MealEntry> meals)
    {
        foreach (var m in meals) m.Touch();
        await _store.AddRangeAsync(meals);
    }

    /// <summary>A meal to another day or meal; a cooked one's entry in the Recipe book moves with it.</summary>
    public async Task MoveAsync(MealEntry meal, DateTime date, MealSlot slot)
    {
        meal.Date = date.Date;
        meal.Slot = slot;
        meal.Touch();
        await _store.RunAsync(db =>
        {
            db.MealEntries.IgnoreQueryFilters().Where(m => m.Id == meal.Id).ExecuteUpdate(s => s
                .SetProperty(m => m.Date, meal.Date).SetProperty(m => m.Slot, meal.Slot).SetProperty(m => m.SortOrder, meal.SortOrder)
                .SetProperty(m => m.UpdatedAt, meal.UpdatedAt));
            if (meal.CookId is int cook && meal.RecipeId is int recipe)
            {
                var day = CookDay(meal.Date);
                db.RecipeCooks.IgnoreQueryFilters().Where(c => c.Id == cook).ExecuteUpdate(s => s.SetProperty(c => c.Date, day));
                Recount(db, recipe);
            }
        });
    }

    /// <summary>Takes meals off the plan (the Recipe book keeps that they were cooked). Returns how to put them back.</summary>
    public async Task<Func<Task>> DeleteAsync(IReadOnlyList<MealEntry> meals, bool bin = true)
    {
        var ids = meals.Select(m => m.Id).ToList();
        Func<AppDbContext, int> work = db => db.MealEntries.IgnoreQueryFilters().Where(m => ids.Contains(m.Id)).ExecuteDelete();
        // 2.0.0: into Recently deleted, as one entry — not when it takes back what was just added
        if (bin) await _store.BinAsync(meals, work);
        else await _store.RunAsync(work);
        var copies = meals.ToList();
        return () => _store.RunAsync(db =>
        {
            foreach (var m in copies) db.Entry(m).State = EntityState.Added;
            db.SaveChanges();
            foreach (var m in copies) db.Entry(m).State = EntityState.Detached;
        });
    }

    /// <summary>
    /// Ticks a meal as cooked, or not. A recipe's meal goes into the Recipe book's log (on its day, or today when it was
    /// planned for later) and the recipe's count and last time follow; unticking takes that entry back out.
    /// </summary>
    public Task SetCookedAsync(MealEntry meal, bool cooked) => _store.RunAsync(db =>
    {
        if (cooked && meal.CookId == null && meal.RecipeId is int recipe && db.Recipes.IgnoreQueryFilters().Any(r => r.Id == recipe))
        {
            var cook = new RecipeCook { RecipeId = recipe, Date = CookDay(meal.Date), Servings = meal.Servings, IsPrivate = meal.IsPrivate };
            cook.Touch();
            db.RecipeCooks.Add(cook);
            db.SaveChanges();
            db.Entry(cook).State = EntityState.Detached;
            meal.CookId = cook.Id;
        }
        else if (!cooked && meal.CookId is int id)
        {
            db.RecipeCooks.IgnoreQueryFilters().Where(c => c.Id == id).ExecuteDelete();
            meal.CookId = null;
        }
        meal.IsCooked = cooked;
        meal.Touch();
        db.MealEntries.IgnoreQueryFilters().Where(m => m.Id == meal.Id).ExecuteUpdate(s => s
            .SetProperty(m => m.IsCooked, meal.IsCooked).SetProperty(m => m.CookId, meal.CookId).SetProperty(m => m.UpdatedAt, meal.UpdatedAt));
        if (meal.RecipeId is int r) Recount(db, r);
    });

    /// <summary>The day a cooked meal is logged on: its own, or today when it was planned for later.</summary>
    private static DateTime CookDay(DateTime date) => date.Date > DateTime.Today ? DateTime.Today : date.Date;

    /// <summary>A recipe's "cooked N times" and "last cooked", from its log (all of it, private entries too).</summary>
    private static void Recount(AppDbContext db, int recipeId)
    {
        var days = db.RecipeCooks.IgnoreQueryFilters().Where(c => c.RecipeId == recipeId).Select(c => c.Date).ToList();
        DateTime? last = days.Count > 0 ? days.Max() : null;
        db.Recipes.IgnoreQueryFilters().Where(r => r.Id == recipeId).ExecuteUpdate(s => s
            .SetProperty(r => r.CookedCount, days.Count).SetProperty(r => r.LastCookedAt, last).SetProperty(r => r.UpdatedAt, DateTime.Now));
    }

    public async Task SaveWeekAsync(MealWeek week)
    {
        week.Touch();
        if (week.IsNew) await _store.AddAsync(week);
        else await _store.UpdateAsync(week);
    }

    /// <summary>The week starting on <paramref name="start"/>: the stored one, or a new one (saved when it first has something to keep).</summary>
    public static MealWeek WeekOf(MealData data, DateTime start) => data.Week(start) ?? new MealWeek { Start = start.Date };

    /// <summary>The first day of the week a day is in (Monday, or Sunday when weeks start then).</summary>
    public static DateTime WeekStart(DateTime day, bool mondayFirst)
    {
        int offset = mondayFirst ? ((int)day.DayOfWeek + 6) % 7 : (int)day.DayOfWeek;
        return day.Date.AddDays(-offset);
    }

    /// <summary>
    /// The week's shopping needs: every planned recipe's ingredient lines, scaled from the recipe's servings to the meal's.
    /// Meals already cooked are left out (that shopping is done), and so are meals without a recipe.
    /// </summary>
    public static List<ShoppingNeed> NeedsOf(MealData data, IEnumerable<MealEntry> meals)
    {
        var needs = new List<ShoppingNeed>();
        foreach (var meal in meals.Where(m => !m.IsCooked).OrderBy(m => m.Date).ThenBy(m => m.Slot))
        {
            if (data.Recipe(meal.RecipeId) is not { } recipe) continue;
            double factor = recipe.Servings > 0 && meal.Servings > 0 ? (double)meal.Servings / recipe.Servings : 1;
            var source = new ShoppingSource(meal.DisplayTitle, meal.Date);
            foreach (var line in RecipeMath.Lines(recipe.Ingredients).Where(l => !l.IsHeading))
                needs.Add(new ShoppingNeed(line.Text, factor, source));
        }
        return needs;
    }
}

/// <summary>The "Shopping" list in Tasks: the Recipe book and Meals put things on it.</summary>
public static class ShoppingTasks
{
    public const string ListName = "Shopping";

    /// <summary>
    /// Adds lines to the Shopping list (made when there isn't one). With <paramref name="skipExisting"/>, a line already on it and
    /// not done yet isn't added twice. Returns the list's id and how many lines went on.
    /// </summary>
    public static Task<(int ListId, int Added)> AddAsync(DataStore store, IReadOnlyList<string> lines, string note, bool skipExisting) => store.RunAsync(db =>
    {
        // names are encrypted in the database: compared here, not in SQL
        var list = db.TaskLists.ToList().FirstOrDefault(l => string.Equals(l.Name.Trim(), ListName, StringComparison.OrdinalIgnoreCase));
        if (list == null)
        {
            list = new TaskList { Name = ListName, Color = "green", Icon = Glyphs.Cart, SortOrder = db.TaskLists.Count() };
            db.TaskLists.Add(list);
            db.SaveChanges();
        }
        var open = skipExisting
            ? db.Tasks.Where(t => t.ListId == list.Id && t.State != TaskState.Done).ToList().Select(t => t.Title.Trim()).ToHashSet(StringComparer.CurrentCultureIgnoreCase)
            : [];
        int added = 0;
        foreach (var text in lines.Select(l => l.Trim()).Where(l => l.Length > 0))
        {
            if (!open.Add(text) && skipExisting) continue;
            db.Tasks.Add(new TaskItem { ListId = list.Id, Title = text, Tags = "shopping", Notes = note });
            added++;
        }
        db.SaveChanges();
        return (list.Id, added);
    });
}
