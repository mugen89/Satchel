using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Satchel.Models;

/// <summary>The meals of a day, in the order they come (2.0.0 Meals).</summary>
public enum MealSlot { Breakfast = 0, Lunch = 1, Dinner = 2, Snack = 3 }

/// <summary>Opens the Meals tab at a part ("Week", "List", "Baskets"), on the week of a day, with a meal open.</summary>
public sealed record MealTarget(string Section, DateTime? Day = null, int? MealId = null);

/// <summary>"Plan it" on a recipe: the Meals tab opens the plan dialog with that recipe.</summary>
public sealed record MealPlanRequest(int RecipeId);

/// <summary>
/// A planned meal (2.0.0 Meals): a recipe from the Recipe book, or just a name ("Leftovers", "Pizza out"), on a day, at a
/// meal, for so many servings. Ticked as cooked, it goes into the Recipe book's "I cooked it" log too.
/// </summary>
public partial class MealEntry : Entity
{
    [ObservableProperty] private DateTime _date = DateTime.Today;
    [ObservableProperty] private MealSlot _slot = MealSlot.Dinner;
    /// <summary>The recipe in the Recipe book (null: just a name).</summary>
    [ObservableProperty] private int? _recipeId;
    /// <summary>The name shown: the recipe's title when it was planned (kept if the recipe goes), or your own.</summary>
    [ObservableProperty][property: Encrypted] private string _title = "";
    [ObservableProperty][property: Encrypted] private string _note = "";
    [ObservableProperty] private int _servings = 2;
    [ObservableProperty] private bool _isCooked;
    /// <summary>The Recipe book's "I cooked it" entry made when it was ticked (unticking takes it back).</summary>
    [ObservableProperty] private int? _cookId;
    [ObservableProperty] private double _sortOrder;

    [NotMapped] public string DisplayTitle => string.IsNullOrWhiteSpace(Title) ? "A meal" : Title.Trim();
    [NotMapped] public bool HasRecipe => RecipeId is > 0;
    [NotMapped] public string SlotTitle => SlotName(Slot);

    public static string SlotName(MealSlot slot) => slot switch
    {
        MealSlot.Breakfast => "Breakfast",
        MealSlot.Lunch => "Lunch",
        MealSlot.Snack => "Snack",
        _ => "Dinner",
    };

    public static MealSlot? ParseSlot(string? text) => text?.Trim().ToLowerInvariant() switch
    {
        "breakfast" => MealSlot.Breakfast,
        "lunch" => MealSlot.Lunch,
        "dinner" => MealSlot.Dinner,
        "snack" => MealSlot.Snack,
        _ => null,
    };

    /// <summary>A copy to plan again (another day, another week): not cooked yet.</summary>
    public MealEntry CopyTo(DateTime date, MealSlot slot) => new()
    {
        Date = date.Date, Slot = slot, RecipeId = RecipeId, Title = Title, Note = Note, Servings = Servings, SortOrder = SortOrder, IsPrivate = IsPrivate,
    };
}

/// <summary>A week of meals (2.0.0): what its shopping list remembers, and what the basket cost.</summary>
public partial class MealWeek : Entity
{
    /// <summary>The week's first day (Monday, or Sunday when the week starts then).</summary>
    [ObservableProperty] private DateTime _start;
    /// <summary>Baskets saved into Money from this week's list: their batch ids, comma-separated.</summary>
    [ObservableProperty] private string _batchIds = "";
    /// <summary>What the shopping cost, typed here (when it isn't in Money).</summary>
    [ObservableProperty][property: Encrypted] private string _costText = "";
    /// <summary>The list's ticks and your own lines (<see cref="MealListState"/> as JSON).</summary>
    [ObservableProperty][property: Encrypted] private string _listJson = "";

    [NotMapped] public decimal? Cost { get => Amounts.ReadOptional(CostText); set => CostText = Amounts.Write(value); }
    [NotMapped] public IReadOnlyList<string> Batches => BatchIds.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    public void AddBatch(string batch)
    {
        if (string.IsNullOrWhiteSpace(batch) || Batches.Contains(batch)) return;
        BatchIds = string.Join(",", Batches.Append(batch));
    }

    public void RemoveBatch(string batch) => BatchIds = string.Join(",", Batches.Where(b => b != batch));

    public MealListState ReadList()
    {
        if (string.IsNullOrWhiteSpace(ListJson)) return new MealListState();
        try { return JsonSerializer.Deserialize<MealListState>(ListJson) ?? new MealListState(); }
        catch (JsonException) { return new MealListState(); }
    }

    public void WriteList(MealListState state) => ListJson = JsonSerializer.Serialize(state);
}

/// <summary>A week's shopping list, as far as it isn't made from the meals: what's ticked off, and your own lines.</summary>
public sealed class MealListState
{
    /// <summary>Lines you've got (their keys; your own lines keep their own tick).</summary>
    public List<string> Got { get; set; } = [];
    public List<MealExtra> Extras { get; set; } = [];
}

/// <summary>A line you added to a week's list yourself ("kitchen roll").</summary>
public sealed class MealExtra
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Text { get; set; } = "";
    public bool Got { get; set; }
}
