using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Core;
using Satchel.Models;
using Satchel.Services;

namespace Satchel.ViewModels.Dialogs;

/// <summary>A recipe in the meal dialog's list.</summary>
public sealed partial class MealRecipeChoice(Recipe recipe) : ObservableObject
{
    public Recipe Recipe { get; } = recipe;
    public string Title => Recipe.DisplayTitle;
    public byte[]? Thumb => Recipe.Thumb;
    public bool HasThumb => Recipe.Thumb != null;
    public string Glyph => Recipe.IsFavorite ? Glyphs.HeartFilled : Glyphs.Food;
    public string Detail => string.Join(" · ", new[] { Recipe.TimeText, Recipe.CookedText, Recipe.Servings > 0 ? "for " + Recipe.Servings : "" }.Where(s => s.Length > 0));
    [ObservableProperty] private bool _isSelected;
}

/// <summary>
/// 2.0.0 Meals: a meal on the plan — a recipe from the Recipe book (search it; favourites first) or just a name ("Leftovers",
/// "Pizza out"), the day of the week, the meal, how many it's for, and a note. An existing one can be ticked as cooked,
/// opened in the Recipe book, or taken off the plan.
/// </summary>
public sealed partial class MealDialogViewModel : DialogViewModel
{
    private readonly MealEntry _meal;
    private readonly IReadOnlyList<Recipe> _recipes;
    private bool _quiet;

    public MealDialogViewModel(MealEntry meal, bool isNew, IReadOnlyList<Recipe> recipes, DateTime weekStart)
    {
        _meal = meal;
        _recipes = recipes;
        IsNew = isNew;
        _selected = meal.RecipeId is int id ? recipes.FirstOrDefault(r => r.Id == id) : null;
        _search = meal.Title;
        _day = meal.Date.Date;
        _slot = meal.Slot;
        _servings = Math.Max(1, meal.Servings);
        _note = meal.Note;
        _isCooked = meal.IsCooked;
        _isPrivate = meal.IsPrivate;
        DayChips = Enumerable.Range(0, 7).Select(i => weekStart.Date.AddDays(i))
            .Select(d => new ChipItem(d.ToString("ddd d", CultureInfo.CurrentCulture), d) { IsSelected = d == _day }).ToList();
        SlotChips = Enum.GetValues<MealSlot>().Select(s => new ChipItem(MealEntry.SlotName(s), s) { IsSelected = s == _slot }).ToList();
        Filter();
    }

    public bool IsNew { get; }
    public string Heading => IsNew ? "Plan a meal" : "The meal";
    public override double DialogWidth => 580;
    public override bool CloseOnBackdrop => false;
    public List<ChipItem> DayChips { get; }
    public List<ChipItem> SlotChips { get; }
    public ObservableCollection<MealRecipeChoice> Results { get; } = [];
    public bool HasResults => Results.Count > 0;
    public bool HasRecipes => _recipes.Count > 0;
    public bool CanOpenRecipe => !IsNew && _meal.HasRecipe;
    public string ResultsTitle => Search.Trim().Length == 0 || Selected != null && Search.Trim() == Selected.DisplayTitle ? "From your recipes" : "Recipes that match";
    public string ServingsText => Servings == 1 ? "1 serving" : $"{Servings} servings";
    public string ScaleHint => Selected is { Servings: > 0 } r && r.Servings != Servings
        ? $"The recipe is for {r.Servings}: the shopping list scales it to {Servings}."
        : Selected == null && Search.Trim().Length > 0 ? "Not a recipe: it shows on the week, but adds nothing to the shopping list." : "";

    [ObservableProperty] private string _search;
    [ObservableProperty] private Recipe? _selected;
    [ObservableProperty] private DateTime _day;
    [ObservableProperty] private MealSlot _slot;
    [ObservableProperty] private int _servings;
    [ObservableProperty] private string _note;
    [ObservableProperty] private bool _isCooked;
    [ObservableProperty] private bool _isPrivate;
    [ObservableProperty] private string? _error;

    partial void OnSearchChanged(string value)
    {
        Error = null;
        if (_quiet) return;
        // typing something else lets go of the recipe picked
        if (Selected != null && !string.Equals(value.Trim(), Selected.DisplayTitle.Trim(), StringComparison.CurrentCultureIgnoreCase)) Selected = null;
        Filter();
    }

    partial void OnSelectedChanged(Recipe? value)
    {
        foreach (var c in Results) c.IsSelected = ReferenceEquals(c.Recipe, value);
        OnPropertyChanged(nameof(ScaleHint));
        OnPropertyChanged(nameof(ResultsTitle));
    }

    partial void OnServingsChanged(int value)
    {
        OnPropertyChanged(nameof(ServingsText));
        OnPropertyChanged(nameof(ScaleHint));
    }

    partial void OnDayChanged(DateTime value) { foreach (var c in DayChips) c.IsSelected = c.Value is DateTime d && d == value.Date; }
    partial void OnSlotChanged(MealSlot value) { foreach (var c in SlotChips) c.IsSelected = c.Value is MealSlot s && s == value; }

    /// <summary>Favourites first (the longest not cooked), or the recipes whose name, course, cuisine or tags match.</summary>
    private void Filter()
    {
        var q = Search.Trim();
        bool showAll = q.Length == 0 || Selected != null && string.Equals(q, Selected.DisplayTitle.Trim(), StringComparison.CurrentCultureIgnoreCase);
        IEnumerable<Recipe> list = showAll
            ? _recipes.OrderByDescending(r => r.IsFavorite).ThenBy(r => r.LastCookedAt ?? DateTime.MinValue).ThenBy(r => r.DisplayTitle, StringComparer.CurrentCultureIgnoreCase)
            : _recipes.Where(r => Matches(r, q))
                .OrderByDescending(r => r.DisplayTitle.StartsWith(q, StringComparison.CurrentCultureIgnoreCase))
                .ThenByDescending(r => r.IsFavorite).ThenBy(r => r.DisplayTitle, StringComparer.CurrentCultureIgnoreCase);
        var shown = list.Take(7).ToList();
        if (Selected != null && !shown.Contains(Selected)) shown.Insert(0, Selected);
        Results.Clear();
        foreach (var r in shown) Results.Add(new MealRecipeChoice(r) { IsSelected = ReferenceEquals(r, Selected) });
        OnPropertyChanged(nameof(HasResults));
        OnPropertyChanged(nameof(ResultsTitle));
        OnPropertyChanged(nameof(ScaleHint));
    }

    private static bool Matches(Recipe r, string q) =>
        r.DisplayTitle.Contains(q, StringComparison.CurrentCultureIgnoreCase) || r.Course.Contains(q, StringComparison.CurrentCultureIgnoreCase)
        || r.Cuisine.Contains(q, StringComparison.CurrentCultureIgnoreCase) || r.Tags.Contains(q, StringComparison.CurrentCultureIgnoreCase);

    /// <summary>A recipe from the list (again: let go of it).</summary>
    [RelayCommand]
    private void PickRecipe(MealRecipeChoice? choice)
    {
        if (choice == null) return;
        if (ReferenceEquals(Selected, choice.Recipe))
        {
            Selected = null;
            return;
        }
        Selected = choice.Recipe;
        _quiet = true;
        Search = choice.Recipe.DisplayTitle;
        _quiet = false;
        Error = null;
    }

    [RelayCommand] private void SetDay(ChipItem? chip) { if (chip?.Value is DateTime d) Day = d; }
    [RelayCommand] private void SetSlot(ChipItem? chip) { if (chip?.Value is MealSlot s) Slot = s; }
    [RelayCommand] private void MoreServings() => Servings = Math.Min(30, Servings + 1);
    [RelayCommand] private void FewerServings() => Servings = Math.Max(1, Servings - 1);
    [RelayCommand] private void Delete() => Close("delete");
    [RelayCommand] private void OpenRecipe() => Close("open");

    [RelayCommand]
    private void Save()
    {
        var name = Search.Trim();
        // a name typed that is a recipe's counts as that recipe
        var recipe = Selected ?? _recipes.FirstOrDefault(r => string.Equals(r.DisplayTitle.Trim(), name, StringComparison.CurrentCultureIgnoreCase));
        if (recipe == null && name.Length == 0)
        {
            Error = HasRecipes ? "Pick a recipe, or type what's cooking" : "What's cooking?";
            return;
        }
        _meal.RecipeId = recipe?.Id;
        _meal.Title = recipe?.DisplayTitle ?? name;
        _meal.Date = Day.Date;
        _meal.Slot = Slot;
        _meal.Servings = Math.Max(1, Servings);
        _meal.Note = Note.Trim();
        _meal.IsPrivate = IsPrivate || recipe?.IsPrivate == true;
        Close(true);
    }
}
