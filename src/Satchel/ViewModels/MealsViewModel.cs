using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Behaviors;
using Satchel.Controls;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Security;
using Satchel.Services;
using Satchel.ViewModels.Dialogs;

namespace Satchel.ViewModels;

/// <summary>A meal on the week: the recipe's picture and name, how many it's for, whether it's cooked.</summary>
public sealed class MealRow(MealEntry meal, Recipe? recipe)
{
    public MealEntry Meal { get; } = meal;
    public Recipe? Recipe { get; } = recipe;
    public string Title => Meal.DisplayTitle;
    public byte[]? Thumb => Recipe?.Thumb;
    public bool HasThumb => Recipe?.Thumb != null;
    public bool HasRecipe => Recipe != null;
    public bool IsCooked => Meal.IsCooked;
    public string Glyph => Recipe != null ? Glyphs.Food : Glyphs.Groceries;
    public string Detail => string.Join(" · ", new[] { Meal.IsCooked ? "Cooked" : "", "for " + Meal.Servings, Recipe?.TimeText ?? "" }.Where(s => s.Length > 0));
    public string Tip => string.Join("\n", new[] { $"{Meal.SlotTitle}, {Meal.Date.ToString("dddd d MMM", CultureInfo.CurrentCulture)}", Meal.Note.Trim() }.Where(s => s.Length > 0));
    public string CookedMenuText => Meal.IsCooked ? "Not cooked after all" : "Cooked it";
}

/// <summary>A meal of a day (lunch on Tuesday): what's planned there, and where meals and recipes are dropped.</summary>
public sealed class MealCell
{
    public required DateTime Day { get; init; }
    public required MealSlot Slot { get; init; }
    public required IReadOnlyList<MealRow> Meals { get; init; }
    public bool IsEmpty => Meals.Count == 0;
    public bool IsToday => Day == DateTime.Today;
    public string Tip => $"Plan {MealEntry.SlotName(Slot).ToLowerInvariant()} for {Day.ToString("dddd", CultureInfo.CurrentCulture)}";
}

/// <summary>A day of the week, with a cell for each meal of the day shown.</summary>
public sealed class MealDay
{
    public required DateTime Day { get; init; }
    public required IReadOnlyList<MealCell> Cells { get; init; }
    public string Name => Day.ToString("dddd", CultureInfo.CurrentCulture);
    public string DateText => Day.ToString("d MMM", CultureInfo.CurrentCulture);
    public bool IsToday => Day == DateTime.Today;
    public bool IsPast => Day < DateTime.Today;
}

/// <summary>A recipe to plan, on the strip under the week: why it's suggested.</summary>
public sealed class MealIdea(Recipe recipe, string why)
{
    public Recipe Recipe { get; } = recipe;
    public string Title => Recipe.DisplayTitle;
    public byte[]? Thumb => Recipe.Thumb;
    public bool HasThumb => Recipe.Thumb != null;
    public string Why { get; } = why;
    public string Glyph => Recipe.IsFavorite ? Glyphs.HeartFilled : Glyphs.Food;
}

/// <summary>Another aisle for a line (the line's menu): picked, the ingredient stays there from then on.</summary>
public sealed record AisleChoice(ShoppingRow Row, string Aisle, ICommand Command);

/// <summary>A line of the shopping list: made from the meals, or your own. A click ticks it off.</summary>
public sealed partial class ShoppingRow : ObservableObject
{
    public ShoppingRow(ShoppingLine line, string aisle, string price)
    {
        Line = line;
        Aisle = aisle;
        PriceText = price;
    }

    public ShoppingRow(MealExtra extra, string aisle)
    {
        Extra = extra;
        Aisle = aisle;
        PriceText = "";
    }

    public ShoppingLine? Line { get; }
    public MealExtra? Extra { get; }
    public string Key => Line?.Key ?? "extra:" + Extra!.Id;
    public string NameKey => Line?.NameKey ?? RecipeMath.IngredientKey(Extra!.Text);
    /// <summary>What it is, for Money's basket ("onions").</summary>
    public string Name => Line?.Name ?? Extra!.Text;
    public string Text => Line?.Text ?? Extra!.Text;
    public string ForText => Line?.ForText ?? "Added by you";
    public string PriceText { get; }
    public bool HasPrice => PriceText.Length > 0;
    public string Aisle { get; }
    public bool IsExtra => Extra != null;
    public IReadOnlyList<AisleChoice> AisleChoices { get; set; } = [];
    [ObservableProperty] private bool _isGot;
}

/// <summary>A part of the shop (Fruit &amp; vegetables): its lines, and how many are still to get.</summary>
public sealed partial class ShoppingAisle(string title, IReadOnlyList<ShoppingRow> rows) : ObservableObject
{
    public string Title { get; } = title;
    public IReadOnlyList<ShoppingRow> Rows { get; } = rows;
    public string CountText => Rows.Count(r => !r.IsGot) is var left and > 0 ? left.ToString(CultureInfo.CurrentCulture) : "✓";
    public void Refresh() => OnPropertyChanged(nameof(CountText));
}

/// <summary>A week in Baskets: its meals and what its shopping cost.</summary>
public sealed class MealWeekRow
{
    public required DateTime Start { get; init; }
    public required string Title { get; init; }
    public required string Detail { get; init; }
    public required string CostText { get; init; }
    public bool HasCost { get; init; }
    public bool IsThisWeek { get; init; }
}

/// <summary>
/// 2.0.0 Meals: the week's meals from the Recipe book (drag a recipe onto a day, or a meal to another), the shopping list made
/// from their ingredients (added up, in aisles, ticked off in the shop), and what the basket cost — saved in Money, or typed
/// here — week by week.
/// </summary>
public sealed partial class MealsViewModel : PageViewModel, IDisposable
{
    private readonly INavigator _nav;
    private readonly DataStore _store;
    private readonly DialogService _dialogs;
    private readonly ToastService _toasts;
    private readonly SettingsService _settings;
    private readonly MealService _meals;
    private readonly Ledger _ledger;
    private MealData _data = new([], [], [], []);
    private List<MoneyItem> _moneyItems = [];
    private MealWeek _week = new();
    private MealListState _list = new();
    private bool _loaded;

    public MealsViewModel(INavigator nav, DataStore store, DialogService dialogs, ToastService toasts, SettingsService settings, MealService meals, Ledger ledger)
    {
        _nav = nav;
        _store = store;
        _dialogs = dialogs;
        _toasts = toasts;
        _settings = settings;
        _meals = meals;
        _ledger = ledger;
        _weekStart = MealService.WeekStart(DateTime.Today, settings.Current.WeekStartsMonday);
        _section = settings.Current.MealsSection is "List" or "Baskets" ? settings.Current.MealsSection : "Week";
        _meals.Changed += OnOutsideChange;
        _ledger.Changed += OnOutsideChange;
    }

    public override string Title => "Meals";

    private string Currency => string.IsNullOrWhiteSpace(_settings.Current.Currency) ? "EUR" : _settings.Current.Currency;
    private string Money(decimal amount) => Amounts.Format(amount, Currency);

    // ----- where you are -----

    /// <summary>Week, List (the shopping list) or Baskets (what the weeks cost).</summary>
    [ObservableProperty] private string _section;
    [ObservableProperty] private DateTime _weekStart;

    public bool IsWeek => Section == "Week";
    public bool IsList => Section == "List";
    public bool IsBaskets => Section == "Baskets";
    public ObservableCollection<SideFilter> SideItems { get; } = [];

    partial void OnSectionChanged(string value)
    {
        foreach (var n in new[] { nameof(IsWeek), nameof(IsList), nameof(IsBaskets), nameof(SectionTitle) }) OnPropertyChanged(n);
        foreach (var f in SideItems) f.IsSelected = f.Key == value;
        _settings.Current.MealsSection = value;
    }

    partial void OnWeekStartChanged(DateTime value)
    {
        if (_loaded) Build();
    }

    public string SectionTitle => Section switch { "List" => "Shopping list", "Baskets" => "Baskets", _ => WeekTitle };
    public bool IsThisWeek => WeekStart == ThisWeek;
    private DateTime ThisWeek => MealService.WeekStart(DateTime.Today, _settings.Current.WeekStartsMonday);

    public string WeekTitle => (WeekStart - ThisWeek).Days switch
    {
        0 => "This week",
        7 => "Next week",
        -7 => "Last week",
        _ => "The week of " + WeekStart.ToString("d MMMM", CultureInfo.CurrentCulture),
    };

    public string WeekRange => Range(WeekStart);

    private static string Range(DateTime start)
    {
        var end = start.AddDays(6);
        var c = CultureInfo.CurrentCulture;
        return start.Month == end.Month ? $"{start.Day} – {end.ToString("d MMMM", c)}" : $"{start.ToString("d MMM", c)} – {end.ToString("d MMM", c)}";
    }

    private static string Count(int n, string one, string? many = null) => n == 1 ? "1 " + one : $"{n} {many ?? one + "s"}";

    // ----- the settings beside the week -----

    /// <summary>How many a new meal is for.</summary>
    public int DefaultServings
    {
        get => Math.Max(1, _settings.Current.MealServings);
        set
        {
            _settings.Current.MealServings = Math.Clamp(value, 1, 30);
            OnPropertyChanged();
            OnPropertyChanged(nameof(ServingsText));
        }
    }

    public string ServingsText => DefaultServings == 1 ? "Cooking for 1" : $"Cooking for {DefaultServings}";

    /// <summary>The meals of the day the week shows (Breakfast, Lunch, Dinner, Snack).</summary>
    public IReadOnlyList<MealSlot> Slots
    {
        get
        {
            var picked = _settings.Current.MealSlots.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(MealEntry.ParseSlot).Where(s => s != null).Select(s => s!.Value).Distinct().OrderBy(s => s).ToList();
            return picked.Count > 0 ? picked : [MealSlot.Dinner];
        }
    }

    [ObservableProperty] private IReadOnlyList<ChipItem> _slotChips = [];

    [RelayCommand] private void MoreServings() => DefaultServings++;
    [RelayCommand] private void FewerServings() => DefaultServings--;

    [RelayCommand]
    private void ToggleSlot(ChipItem? chip)
    {
        if (chip?.Value is not MealSlot slot) return;
        var slots = Slots.ToList();
        if (!slots.Remove(slot)) slots.Add(slot);
        if (slots.Count == 0) return;
        _settings.Current.MealSlots = string.Join(",", slots.OrderBy(s => s).Select(MealEntry.SlotName));
        Build();
    }

    // ----- what the page shows -----

    [ObservableProperty] private IReadOnlyList<MealDay> _days = [];
    [ObservableProperty] private IReadOnlyList<string> _slotTitles = [];
    [ObservableProperty] private IReadOnlyList<MoneyStat> _tiles = [];
    [ObservableProperty] private IReadOnlyList<MealIdea> _ideas = [];
    [ObservableProperty] private IReadOnlyList<ShoppingAisle> _aisles = [];
    [ObservableProperty] private IReadOnlyList<ShoppingRow> _staples = [];
    [ObservableProperty] private IReadOnlyList<MealWeekRow> _weekRows = [];
    [ObservableProperty] private IReadOnlyList<ChartPoint> _costPoints = [];
    [ObservableProperty] private IReadOnlyList<MoneyStat> _basketTiles = [];
    [ObservableProperty] private string _listSummary = "";
    [ObservableProperty] private string _newLine = "";

    public int SlotCount => SlotTitles.Count;
    public bool HasIdeas => Ideas.Count > 0;
    public bool HasRecipes => _data.Recipes.Count > 0;
    public bool HasWeekMeals => _data.In(WeekStart).Any();
    public bool HasLastWeek => _data.In(WeekStart.AddDays(-7)).Any();
    public bool HasList => Aisles.Count > 0;
    public bool HasStaples => Staples.Count > 0;
    public bool HasWeekRows => WeekRows.Count > 0;
    public bool HasCostChart => CostPoints.Any(p => p.Value > 0);
    public string ListEmptyText => !HasWeekMeals
        ? "Nothing planned this week yet: plan meals from the Recipe book, and what they need shows up here, added up."
        : "The meals planned don't need anything — they aren't from the Recipe book, or their ingredients are usually at home. Add what you need above.";

    partial void OnSlotTitlesChanged(IReadOnlyList<string> value) => OnPropertyChanged(nameof(SlotCount));
    partial void OnIdeasChanged(IReadOnlyList<MealIdea> value) => OnPropertyChanged(nameof(HasIdeas));
    partial void OnAislesChanged(IReadOnlyList<ShoppingAisle> value) { OnPropertyChanged(nameof(HasList)); OnPropertyChanged(nameof(ListEmptyText)); }
    partial void OnStaplesChanged(IReadOnlyList<ShoppingRow> value) => OnPropertyChanged(nameof(HasStaples));
    partial void OnWeekRowsChanged(IReadOnlyList<MealWeekRow> value) => OnPropertyChanged(nameof(HasWeekRows));
    partial void OnCostPointsChanged(IReadOnlyList<ChartPoint> value) => OnPropertyChanged(nameof(HasCostChart));

    /// <summary>The list's lines that aren't usually at home.</summary>
    public IEnumerable<ShoppingRow> ListRows => Aisles.SelectMany(a => a.Rows);

    // ----- loading -----

    public override async Task OnNavigatedToAsync(object? parameter)
    {
        await LoadAsync();
        switch (parameter)
        {
            case MealTarget t:
                if (t.Day is { } day) WeekStart = MealService.WeekStart(day, _settings.Current.WeekStartsMonday);
                SetSection(t.Section is "List" or "Baskets" ? t.Section : "Week");
                if (t.MealId is int id && _data.Meals.FirstOrDefault(m => m.Id == id) is { } meal) await EditAsync(meal);
                break;
            case MealPlanRequest r:
                SetSection("Week");
                await PlanAsync(_data.Recipe(r.RecipeId), null, null);
                break;
            case "new-meal": SetSection("Week"); await PlanAsync(null, null, null); break;
            case "list": SetSection("List"); break;
            case "basket": await Basket(); break;
        }
    }

    public override object? ReloadParameter => new MealTarget(Section, WeekStart);

    public override async Task<bool> RefreshInPlaceAsync()
    {
        await LoadAsync();
        return true;
    }

    public override void OnNewShortcut()
    {
        switch (Section)
        {
            case "List": AddLineFocusRequested?.Invoke(); break;
            case "Baskets": _ = Basket(); break;
            default: _ = PlanAsync(null, null, null); break;
        }
    }

    /// <summary>Ctrl+N on the list: the view puts the cursor in the box for a line of your own.</summary>
    public event Action? AddLineFocusRequested;

    public override bool OnEscape()
    {
        if (Section == "Week") return false;
        SetSection("Week");
        return true;
    }

    private void OnOutsideChange() => System.Windows.Application.Current?.Dispatcher.BeginInvoke(async () =>
    {
        if (_loaded) await LoadAsync();
    });

    private async Task LoadAsync()
    {
        _data = await _meals.LoadAsync();
        _moneyItems = PrivacyState.IsTabHidden("Money") ? [] : await _store.RunAsync(db => db.MoneyItems.Where(i => !i.IsArchived).ToList());
        _loaded = true;
        Build();
    }

    // ----- building -----

    private void Build()
    {
        _week = MealService.WeekOf(_data, WeekStart);
        _list = _week.ReadList();
        BuildWeek();
        BuildList();
        BuildBaskets();
        BuildTiles();
        BuildSide();
        foreach (var n in new[] { nameof(WeekTitle), nameof(WeekRange), nameof(IsThisWeek), nameof(SectionTitle), nameof(HasRecipes), nameof(HasWeekMeals), nameof(HasLastWeek), nameof(ListEmptyText) })
            OnPropertyChanged(n);
    }

    private MealRow RowOf(MealEntry m) => new(m, _data.Recipe(m.RecipeId));

    private void BuildWeek()
    {
        var meals = _data.In(WeekStart).ToList();
        // a meal of the day that's switched off still shows while it has something planned
        var shown = Slots.Union(meals.Select(m => m.Slot)).Distinct().OrderBy(s => s).ToList();
        SlotTitles = shown.Select(MealEntry.SlotName).ToList();
        SlotChips = Enum.GetValues<MealSlot>().Select(s => new ChipItem(MealEntry.SlotName(s), s) { IsSelected = Slots.Contains(s) }).ToList();
        Days = Enumerable.Range(0, 7).Select(i => WeekStart.AddDays(i)).Select(d => new MealDay
        {
            Day = d,
            Cells = shown.Select(s => new MealCell
            {
                Day = d,
                Slot = s,
                Meals = meals.Where(m => m.Date.Date == d && m.Slot == s).OrderBy(m => m.SortOrder).ThenBy(m => m.Id).Select(RowOf).ToList(),
            }).ToList(),
        }).ToList();

        // ideas: favourites not cooked lately, then ones not tried yet, then the longest not cooked — none planned this week
        var planned = meals.Where(m => m.RecipeId != null).Select(m => m.RecipeId!.Value).ToHashSet();
        var lately = DateTime.Today.AddDays(-14);
        var pool = _data.Recipes.Where(r => !planned.Contains(r.Id)).ToList();
        var ideas = pool.Where(r => r.IsFavorite && (r.LastCookedAt == null || r.LastCookedAt < lately)).OrderBy(r => r.LastCookedAt ?? DateTime.MinValue)
            .Concat(pool.Where(r => r.CookedCount == 0).OrderByDescending(r => r.CreatedAt))
            .Concat(pool.OrderBy(r => r.LastCookedAt ?? DateTime.MinValue))
            .Distinct().Take(12);
        Ideas = ideas.Select(r => new MealIdea(r, WhyIdea(r))).ToList();
    }

    private static string WhyIdea(Recipe r)
    {
        if (r.IsFavorite) return r.LastCookedAt is { } last ? "A favourite · " + Ago(last) : "A favourite";
        return r.CookedCount == 0 || r.LastCookedAt == null ? "Not tried yet" : "Last cooked " + Ago(r.LastCookedAt.Value);
    }

    private static string Ago(DateTime day)
    {
        int days = (DateTime.Today - day.Date).Days;
        return days switch
        {
            <= 0 => "today",
            1 => "yesterday",
            < 14 => $"{days} days ago",
            < 60 => $"{days / 7} weeks ago",
            < 365 => $"{days / 30} months ago",
            _ => days < 730 ? "a year ago" : $"{days / 365} years ago",
        };
    }

    /// <summary>What's usually at home (Settings): their names as the list adds things up.</summary>
    private HashSet<string> StapleKeys => _settings.Current.MealStaples.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Select(RecipeMath.IngredientKey).Where(k => k.Length > 0).ToHashSet(StringComparer.CurrentCultureIgnoreCase);

    private void BuildList()
    {
        var lines = ShoppingMath.Build(MealService.NeedsOf(_data, _data.In(WeekStart)), _settings.Current.MealAisles);
        var staples = StapleKeys;
        var got = _list.Got.ToHashSet();
        var rows = new List<ShoppingRow>();
        var home = new List<ShoppingRow>();
        foreach (var l in lines)
        {
            var price = ShoppingMath.MatchItem(l.NameKey, _moneyItems)?.LastPrice is { } p ? Money(p) + " last time" : "";
            var row = new ShoppingRow(l, l.Aisle, price) { IsGot = got.Contains(l.Key) };
            (staples.Contains(l.NameKey) ? home : rows).Add(row);
        }
        foreach (var x in _list.Extras)
        {
            var key = RecipeMath.IngredientKey(x.Text);
            var aisle = _settings.Current.MealAisles.TryGetValue(key, out var mine) && ShoppingMath.Aisles.Contains(mine) ? mine : ShoppingMath.AisleOf(key, x.Text);
            rows.Add(new ShoppingRow(x, aisle) { IsGot = x.Got });
        }
        foreach (var r in rows) r.AisleChoices = ShoppingMath.Aisles.Where(a => a != r.Aisle).Select(a => new AisleChoice(r, a, MoveToAisleCommand)).ToList();
        var order = ShoppingMath.Aisles.ToList();
        Aisles = rows.GroupBy(r => r.Aisle).OrderBy(g => order.IndexOf(g.Key)).Select(g => new ShoppingAisle(g.Key, g.ToList())).ToList();
        Staples = home;
        Summarize();
    }

    /// <summary>"12 to buy · 3 got · about €34 by what you paid last time".</summary>
    private void Summarize()
    {
        var rows = ListRows.ToList();
        int left = rows.Count(r => !r.IsGot), got = rows.Count - left;
        var parts = new List<string> { left == 0 && rows.Count > 0 ? "All got" : Count(left, "thing") + " to buy" };
        if (got > 0 && left > 0) parts.Add(got + " got");
        if (Estimate() is { } e) parts.Add($"about {Money(e.Total)} for {e.Known} of them, by what you paid last time");
        ListSummary = rows.Count == 0 ? "" : string.Join(" · ", parts);
        foreach (var a in Aisles) a.Refresh();
    }

    /// <summary>The lines still to buy that were bought before (in Money): their last prices added up.</summary>
    private (decimal Total, int Known)? Estimate()
    {
        var known = ListRows.Where(r => !r.IsGot && !r.IsExtra).Select(r => ShoppingMath.MatchItem(r.NameKey, _moneyItems)?.LastPrice).Where(p => p != null).ToList();
        return known.Count == 0 ? null : (known.Sum(p => p!.Value), known.Count);
    }

    private void BuildTiles()
    {
        var meals = _data.In(WeekStart).ToList();
        int planned = meals.Count, fromRecipes = meals.Count(m => m.HasRecipe), cooked = meals.Count(m => m.IsCooked);
        var rows = ListRows.ToList();
        int left = rows.Count(r => !r.IsGot);
        var cost = _data.CostOf(_week);
        int baskets = _data.BasketCount(_week);
        int servings = meals.Sum(m => Math.Max(0, m.Servings));
        var estimate = Estimate();
        Tiles =
        [
            new MoneyStat("Planned", planned == 0 ? "Nothing yet" : Count(planned, "meal"),
                planned == 0 ? (HasRecipes ? "Drag a recipe onto a day" : "Plan a meal, or add recipes to the Recipe book") : $"{fromRecipes} from recipes · {cooked} cooked"),
            new MoneyStat("To buy", rows.Count == 0 ? "—" : left == 0 ? "All got" : Count(left, "thing"),
                rows.Count == 0 ? "From the recipes' ingredients" : rows.Count - left > 0 ? $"{rows.Count - left} got already" : "Added up from the recipes"),
            new MoneyStat("The basket", cost is { } c ? Money(c) : estimate is { } e ? "about " + Money(e.Total) : "—",
                cost != null ? (baskets > 0 ? Count(baskets, "basket") + " in Money" + (_week.Cost != null ? " and what you typed" : "") : "As you typed it")
                : estimate != null ? "By what you paid last time" : "Not bought yet"),
            new MoneyStat("A serving", cost is { } c2 && servings > 0 ? Money(Math.Round(c2 / servings, 2)) : "—",
                servings > 0 ? Count(servings, "serving") + " planned" : "When there are meals and a basket"),
        ];
    }

    private void BuildBaskets()
    {
        var today = ThisWeek;
        var starts = _data.Weeks.Where(w => _data.CostOf(w) != null).Select(w => w.Start.Date)
            .Union(_data.Meals.Select(m => MealService.WeekStart(m.Date, _settings.Current.WeekStartsMonday)))
            .Where(s => s <= today.AddDays(7)).Distinct().OrderByDescending(s => s).Take(26).ToList();
        WeekRows = starts.Select(s =>
        {
            var week = _data.Week(s);
            var cost = _data.CostOf(week);
            int meals = _data.In(s).Count(), baskets = _data.BasketCount(week);
            return new MealWeekRow
            {
                Start = s,
                Title = Range(s),
                Detail = string.Join(" · ", new[] { meals > 0 ? Count(meals, "meal") : "", baskets > 0 ? Count(baskets, "basket") : "", s == today ? "this week" : "" }.Where(x => x.Length > 0)),
                CostText = cost is { } c ? Money(c) : "—",
                HasCost = cost != null,
                IsThisWeek = s == today,
            };
        }).ToList();

        // the last 12 weeks, oldest first
        CostPoints = Enumerable.Range(0, 12).Select(i => today.AddDays(-7 * (11 - i))).Select(s =>
        {
            var cost = _data.CostOf(_data.Week(s));
            return new ChartPoint(s.ToString("d MMM", CultureInfo.CurrentCulture), (double)(cost ?? 0), cost is { } c ? $"{Range(s)}: {Money(c)}" : Range(s));
        }).ToList();

        var costed = starts.Select(s => (Start: s, Cost: _data.CostOf(_data.Week(s)), Servings: _data.In(s).Sum(m => Math.Max(0, m.Servings)))).Where(x => x.Cost != null).ToList();
        var recent = costed.Where(x => x.Start > today.AddDays(-28) && x.Start <= today).ToList();
        var withServings = costed.Where(x => x.Servings > 0).ToList();
        BasketTiles =
        [
            new MoneyStat("4 weeks", recent.Count == 0 ? "—" : Money(recent.Sum(x => x.Cost!.Value)), "This week and the three before"),
            new MoneyStat("A week", costed.Count == 0 ? "—" : Money(Math.Round(costed.Average(x => x.Cost!.Value), 2)), costed.Count == 0 ? "On average, once there are baskets" : $"On average, over {Count(costed.Count, "week")}"),
            new MoneyStat("A serving", withServings.Count == 0 ? "—" : Money(Math.Round(withServings.Sum(x => x.Cost!.Value) / withServings.Sum(x => x.Servings), 2)), "On average, by the meals planned"),
        ];
    }

    private void BuildSide()
    {
        var keep = Section;
        SideItems.Clear();
        SideItems.Add(new SideFilter("Week", "The week", Glyphs.CalendarWeek) { Count = _data.In(WeekStart).Count(), IsSelected = keep == "Week" });
        SideItems.Add(new SideFilter("List", "Shopping list", Glyphs.Cart) { Count = ListRows.Count(r => !r.IsGot), IsSelected = keep == "List" });
        SideItems.Add(new SideFilter("Baskets", "Baskets", Glyphs.Cash) { IsSelected = keep == "Baskets" });
    }

    // ----- moving around -----

    [RelayCommand]
    private void SetSection(string? section)
    {
        if (section is not ("Week" or "List" or "Baskets")) return;
        Section = section;
    }

    [RelayCommand] private void PickSide(SideFilter? f) { if (f != null) SetSection(f.Key); }
    [RelayCommand] private void PrevWeek() => WeekStart = WeekStart.AddDays(-7);
    [RelayCommand] private void NextWeek() => WeekStart = WeekStart.AddDays(7);
    [RelayCommand] private void GoThisWeek() => WeekStart = ThisWeek;

    [RelayCommand]
    private void OpenWeek(MealWeekRow? row)
    {
        if (row == null) return;
        WeekStart = row.Start;
        SetSection("Week");
    }

    [RelayCommand] private void OpenRecipeBook() => _nav.NavigateTo("Recipes");

    [RelayCommand]
    private void OpenRecipe(MealRow? row)
    {
        if (row?.Meal.RecipeId is int id) _nav.NavigateTo("Recipes", id);
    }

    // ----- planning -----

    /// <summary>The plan dialog: a recipe (or one picked), on a day and meal (or the first free dinner of the week).</summary>
    private async Task PlanAsync(Recipe? recipe, DateTime? day, MealSlot? slot)
    {
        if (!_loaded) await LoadAsync();
        var when = day ?? FirstFreeDay(slot ?? MealSlot.Dinner);
        var meal = new MealEntry
        {
            Date = when,
            Slot = slot ?? (Slots.Contains(MealSlot.Dinner) ? MealSlot.Dinner : Slots[^1]),
            RecipeId = recipe?.Id,
            Title = recipe?.DisplayTitle ?? "",
            Servings = DefaultServings,
            IsPrivate = recipe?.IsPrivate ?? false,
        };
        var dialog = new MealDialogViewModel(meal, isNew: true, _data.Recipes, MealService.WeekStart(when, _settings.Current.WeekStartsMonday));
        if (await _dialogs.ShowAsync(dialog) is not true) return;
        meal.SortOrder = NextOrder(meal.Date, meal.Slot);
        await _meals.SaveAsync(meal);
        _data.Meals.Add(meal);
        if (dialog.IsCooked) await _meals.SetCookedAsync(meal, true);
        // planned for another week: that week shows
        WeekStart = MealService.WeekStart(meal.Date, _settings.Current.WeekStartsMonday);
        Build();
        _toasts.Show($"{meal.DisplayTitle}: {meal.SlotTitle.ToLowerInvariant()} on {meal.Date.ToString("dddd", CultureInfo.CurrentCulture)}", ToastKind.Success, "Undo", () => _ = RemoveQuietlyAsync([meal]), 5000);
    }

    /// <summary>Today when it's this week (or the next day without that meal), else the week's first day without it.</summary>
    private DateTime FirstFreeDay(MealSlot slot)
    {
        var start = WeekStart <= DateTime.Today && DateTime.Today < WeekStart.AddDays(7) ? DateTime.Today : WeekStart;
        for (var d = start; d < WeekStart.AddDays(7); d = d.AddDays(1))
            if (!_data.Meals.Any(m => m.Date.Date == d && m.Slot == slot)) return d;
        return start;
    }

    private double NextOrder(DateTime day, MealSlot slot) =>
        _data.Meals.Where(m => m.Date.Date == day.Date && m.Slot == slot).Select(m => m.SortOrder).DefaultIfEmpty(0).Max() + 1;

    [RelayCommand] private Task PlanMeal(MealCell? cell) => PlanAsync(null, cell?.Day, cell?.Slot);
    [RelayCommand] private Task PlanIdea(MealIdea? idea) => PlanAsync(idea?.Recipe, null, null);

    [RelayCommand]
    private Task PlanAgain(MealRow? row) => row == null ? Task.CompletedTask : PlanCopyAsync(row.Meal);

    /// <summary>"Again…": the same meal on another day (the day after, to start with).</summary>
    private async Task PlanCopyAsync(MealEntry source)
    {
        var meal = source.CopyTo(source.Date.AddDays(1), source.Slot);
        var dialog = new MealDialogViewModel(meal, isNew: true, _data.Recipes, MealService.WeekStart(meal.Date, _settings.Current.WeekStartsMonday));
        if (await _dialogs.ShowAsync(dialog) is not true) return;
        meal.SortOrder = NextOrder(meal.Date, meal.Slot);
        await _meals.SaveAsync(meal);
        _data.Meals.Add(meal);
        Build();
    }

    [RelayCommand] private Task EditMeal(MealRow? row) => row == null ? Task.CompletedTask : EditAsync(row.Meal);

    private async Task EditAsync(MealEntry meal)
    {
        var (oldRecipe, oldDate, oldSlot, wasCooked) = (meal.RecipeId, meal.Date.Date, meal.Slot, meal.IsCooked);
        var copy = meal.CopyTo(meal.Date, meal.Slot);
        copy.Id = meal.Id;
        copy.IsCooked = meal.IsCooked;
        var dialog = new MealDialogViewModel(copy, isNew: false, _data.Recipes, MealService.WeekStart(meal.Date, _settings.Current.WeekStartsMonday));
        var result = await _dialogs.ShowAsync(dialog);
        switch (result)
        {
            case "delete":
                await RemoveAsync([meal]);
                return;
            case "open":
                if (meal.RecipeId is int id) _nav.NavigateTo("Recipes", id);
                return;
            case not true:
                return;
        }
        // a cooked meal that's another recipe now: the old recipe's log entry goes first
        if (wasCooked && copy.RecipeId != oldRecipe) await _meals.SetCookedAsync(meal, false);
        meal.RecipeId = copy.RecipeId;
        meal.Title = copy.Title;
        meal.Note = copy.Note;
        meal.Servings = copy.Servings;
        meal.IsPrivate = copy.IsPrivate;
        meal.Date = oldDate;
        meal.Slot = oldSlot;
        await _meals.SaveAsync(meal);
        if (copy.Date.Date != oldDate || copy.Slot != oldSlot)
        {
            meal.SortOrder = NextOrder(copy.Date, copy.Slot);
            await _meals.MoveAsync(meal, copy.Date, copy.Slot);
        }
        bool cookedNow = dialog.IsCooked && (!wasCooked || copy.RecipeId != oldRecipe);
        if (cookedNow || (!dialog.IsCooked && meal.IsCooked)) await _meals.SetCookedAsync(meal, dialog.IsCooked);
        if (meal.IsCooked != wasCooked || copy.RecipeId != oldRecipe) await AfterCookedAsync();
        WeekStart = MealService.WeekStart(meal.Date, _settings.Current.WeekStartsMonday);
        Build();
    }

    /// <summary>The Recipe book reads its counts again when it opens next; the ideas follow here.</summary>
    private async Task AfterCookedAsync()
    {
        await _nav.ForgetPageAsync("Recipes");
        _data = await _meals.LoadAsync();
    }

    [RelayCommand]
    private async Task ToggleCooked(MealRow? row)
    {
        if (row == null) return;
        var meal = row.Meal;
        bool cooked = !meal.IsCooked;
        await _meals.SetCookedAsync(meal, cooked);
        await AfterCookedAsync();
        Build();
        if (cooked)
            _toasts.Show(meal.HasRecipe ? $"Cooked: {meal.DisplayTitle} — it's in the Recipe book too" : $"Cooked: {meal.DisplayTitle}", ToastKind.Success, "Undo", async () =>
            {
                if (_data.Meals.FirstOrDefault(m => m.Id == meal.Id) is not { } current) return;
                await _meals.SetCookedAsync(current, false);
                await AfterCookedAsync();
                Build();
            }, 5000);
    }

    [RelayCommand] private Task RemoveMeal(MealRow? row) => row == null ? Task.CompletedTask : RemoveAsync([row.Meal]);

    private async Task RemoveAsync(IReadOnlyList<MealEntry> meals)
    {
        var undo = await _meals.DeleteAsync(meals);
        foreach (var m in meals) _data.Meals.Remove(m);
        Build();
        _toasts.Show(meals.Count == 1 ? $"{meals[0].DisplayTitle} is off the plan" : $"{Count(meals.Count, "meal")} off the plan", ToastKind.Info, "Undo", async () =>
        {
            await undo();
            _data.Meals.AddRange(meals);
            Build();
        }, 6000);
    }

    /// <summary>Undo of a plan: gone again, without a toast of its own.</summary>
    private async Task RemoveQuietlyAsync(IReadOnlyList<MealEntry> meals)
    {
        await _meals.DeleteAsync(meals, bin: false);
        foreach (var m in meals) _data.Meals.Remove(m);
        Build();
    }

    /// <summary>A meal dropped on another day or meal, or a recipe dropped from the ideas.</summary>
    [RelayCommand]
    private async Task DropMeal(DropEventArgs? e)
    {
        if (e?.Target is not MealCell cell) return;
        switch (e.Data)
        {
            case MealRow row:
                await MoveAsync(row.Meal, cell.Day, cell.Slot);
                break;
            case MealIdea idea:
                await PlanDroppedAsync(idea.Recipe, cell.Day, cell.Slot);
                break;
            case Recipe recipe:
                await PlanDroppedAsync(recipe, cell.Day, cell.Slot);
                break;
        }
    }

    public async Task MoveAsync(MealEntry meal, DateTime day, MealSlot slot)
    {
        if (meal.Date.Date == day.Date && meal.Slot == slot) return;
        var (oldDay, oldSlot, oldOrder) = (meal.Date.Date, meal.Slot, meal.SortOrder);
        meal.SortOrder = NextOrder(day, slot);
        await _meals.MoveAsync(meal, day, slot);
        if (meal.IsCooked) await AfterCookedAsync();
        Build();
        _toasts.Show($"{meal.DisplayTitle}: {meal.SlotTitle.ToLowerInvariant()} on {day.ToString("dddd", CultureInfo.CurrentCulture)}", ToastKind.Success, "Undo", async () =>
        {
            meal.SortOrder = oldOrder;
            await _meals.MoveAsync(meal, oldDay, oldSlot);
            Build();
        }, 5000);
    }

    /// <summary>A recipe dropped on a day: planned there for as many as you cook for (no dialog).</summary>
    public async Task<MealEntry> PlanDroppedAsync(Recipe recipe, DateTime day, MealSlot slot)
    {
        var meal = new MealEntry
        {
            Date = day.Date, Slot = slot, RecipeId = recipe.Id, Title = recipe.DisplayTitle, Servings = DefaultServings, IsPrivate = recipe.IsPrivate,
            SortOrder = NextOrder(day, slot),
        };
        await _meals.SaveAsync(meal);
        _data.Meals.Add(meal);
        Build();
        _toasts.Show($"{meal.DisplayTitle}: {meal.SlotTitle.ToLowerInvariant()} on {day.ToString("dddd", CultureInfo.CurrentCulture)}", ToastKind.Success, "Undo", () => _ = RemoveQuietlyAsync([meal]), 5000);
        return meal;
    }

    /// <summary>Last week's meals again, on the same days and meals.</summary>
    [RelayCommand]
    private async Task CopyLastWeek()
    {
        var last = _data.In(WeekStart.AddDays(-7)).ToList();
        if (last.Count == 0) { _toasts.Info("Last week has nothing planned"); return; }
        var copies = last.Select(m => m.CopyTo(m.Date.AddDays(7), m.Slot)).ToList();
        await _meals.AddRangeAsync(copies);
        _data.Meals.AddRange(copies);
        Build();
        _toasts.Show($"{Count(copies.Count, "meal")} from last week", ToastKind.Success, "Undo", () => _ = RemoveQuietlyAsync(copies), 6000);
    }

    [RelayCommand]
    private async Task ClearWeek()
    {
        var meals = _data.In(WeekStart).ToList();
        if (meals.Count == 0) return;
        if (!await _dialogs.ConfirmAsync($"Clear {WeekTitle.ToLowerInvariant()}?", $"{Count(meals.Count, "meal")} come off the plan. What was cooked stays in the Recipe book.", "Clear", danger: true)) return;
        await RemoveAsync(meals);
    }

    // ----- the shopping list -----

    private async Task SaveListAsync()
    {
        _week.WriteList(_list);
        bool isNew = _week.IsNew;
        await _meals.SaveWeekAsync(_week);
        if (isNew) _data.Weeks.Add(_week);
    }

    [RelayCommand]
    private async Task ToggleGot(ShoppingRow? row)
    {
        if (row == null) return;
        row.IsGot = !row.IsGot;
        if (row.Extra is { } x) x.Got = row.IsGot;
        else if (row.IsGot) { if (!_list.Got.Contains(row.Key)) _list.Got.Add(row.Key); }
        else _list.Got.Remove(row.Key);
        await SaveListAsync();
        Summarize();
        BuildTiles();
        BuildSide();
    }

    /// <summary>A line of your own ("kitchen roll"): Enter in the box.</summary>
    [RelayCommand]
    private async Task AddLine()
    {
        var text = NewLine.Trim();
        if (text.Length == 0) return;
        _list.Extras.Add(new MealExtra { Text = text });
        NewLine = "";
        await SaveListAsync();
        BuildList();
        BuildTiles();
        BuildSide();
    }

    [RelayCommand]
    private async Task RemoveLine(ShoppingRow? row)
    {
        if (row?.Extra is not { } x) return;
        _list.Extras.Remove(x);
        await SaveListAsync();
        BuildList();
        BuildTiles();
        BuildSide();
    }

    /// <summary>Another aisle for an ingredient: it stays there, this week and after.</summary>
    [RelayCommand]
    private void MoveToAisle(AisleChoice? choice)
    {
        if (choice == null) return;
        _settings.Current.MealAisles[choice.Row.NameKey] = choice.Aisle;
        _settings.ScheduleSave();
        BuildList();
    }

    [RelayCommand]
    private async Task UntickAll()
    {
        if (_list.Got.Count == 0 && !_list.Extras.Any(x => x.Got)) return;
        _list.Got.Clear();
        foreach (var x in _list.Extras) x.Got = false;
        await SaveListAsync();
        BuildList();
        BuildTiles();
        BuildSide();
    }

    /// <summary>What's left to buy onto the "Shopping" list in Tasks (lines already there aren't added twice).</summary>
    [RelayCommand]
    private async Task SendToTasks()
    {
        var lines = ListRows.Where(r => !r.IsGot).Select(r => r.Text).ToList();
        if (lines.Count == 0) { _toasts.Info("Nothing left to buy"); return; }
        var (listId, added) = await ShoppingTasks.AddAsync(_store, lines, "For the meals of " + WeekRange, skipExisting: true);
        _toasts.Show(added == 0 ? "All of it is on the Shopping list in Tasks already" : $"{Count(added, "thing")} on the Shopping list in Tasks", ToastKind.Success, "Open",
            () => _nav.NavigateTo("Tasks", $"list:{listId}"), 5000);
    }

    /// <summary>The list as text, aisle by aisle (to send to a phone).</summary>
    public string ListAsText()
    {
        var sb = new StringBuilder();
        sb.Append("Shopping list · ").AppendLine(WeekRange);
        foreach (var a in Aisles)
        {
            var left = a.Rows.Where(r => !r.IsGot).ToList();
            if (left.Count == 0) continue;
            sb.AppendLine().AppendLine(a.Title);
            foreach (var r in left) sb.Append("- ").AppendLine(r.Text);
        }
        return sb.ToString().TrimEnd();
    }

    [RelayCommand]
    private void CopyList()
    {
        if (!ListRows.Any(r => !r.IsGot)) { _toasts.Info("Nothing left to buy"); return; }
        SecureClipboard.Copy(ListAsText(), sensitive: false, "The shopping list is on the clipboard");
    }

    [RelayCommand]
    private async Task EditStaples()
    {
        var text = await _dialogs.PromptAsync("Usually at home", "Left off the shopping list (they show apart, under it). Separated by commas.",
            _settings.Current.MealStaples, "salt, pepper, olive oil", "Save", allowEmpty: true);
        if (text == null) return;
        _settings.Current.MealStaples = string.Join(", ", text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        BuildList();
        BuildTiles();
        BuildSide();
    }

    // ----- the basket -----

    /// <summary>The lines to price in Money's basket: still to get first, then what's got.</summary>
    private List<(string Name, string NameKey)> BasketLines() =>
        ListRows.OrderBy(r => r.IsGot ? 1 : 0).Select(r => (r.Name.Length > 0 ? char.ToUpper(r.Name[0], CultureInfo.CurrentCulture) + r.Name[1..] : r.Name, r.NameKey)).ToList();

    /// <summary>
    /// What the shopping cost: a basket in Money (the list's lines to click, at their last prices; or just the receipt's
    /// total), or — without Money — the amount typed here.
    /// </summary>
    [RelayCommand]
    private async Task Basket()
    {
        if (!_loaded) await LoadAsync();
        var week = _week;
        if (!PrivacyState.IsTabHidden("Money") && await _ledger.LoadAsync() is { } money && money.OpenAccounts.Any())
        {
            var dialog = new BasketDialogViewModel(money);
            var groups = money.CategoriesFor(EntryDirection.Expense).ToList();
            var group = groups.FirstOrDefault(c => c.Id == _settings.Current.MealBasketCategoryId)
                        ?? groups.FirstOrDefault(c => string.Equals(c.Name.Trim(), "Groceries", StringComparison.OrdinalIgnoreCase));
            dialog.FromList("From this week's list — a click puts it in the basket", BasketLines().Select(l => (l.Name, ShoppingMath.MatchItem(l.NameKey, money.Items))), group);
            if (await _dialogs.ShowAsync(dialog) is not List<EntryDraft> drafts || drafts.Count == 0) return;
            await SaveBasketAsync(week, drafts, money);
            return;
        }
        var text = await _dialogs.PromptAsync("What did the shopping cost?", $"The food shopping for {WeekRange}, all together.",
            week.Cost is { } c ? Amounts.Edit(c) : "", Amounts.Symbol(Currency), "Save", allowEmpty: true);
        if (text == null) return;
        await SetTypedCostAsync(week, Amounts.Parse(text) is { } v ? Math.Abs(v) : null);
    }

    /// <summary>Saves a basket into Money and keeps it with the week (Undo takes it out of both).</summary>
    public async Task SaveBasketAsync(MealWeek week, List<EntryDraft> drafts, LedgerData money)
    {
        var saved = await _ledger.AddAsync(drafts);
        var batch = drafts[0].BatchId ?? "";
        if (drafts.Select(d => d.CategoryId).FirstOrDefault(id => id != null) is int group) _settings.Current.MealBasketCategoryId = group;
        week.AddBatch(batch);
        bool isNew = week.IsNew;
        await _meals.SaveWeekAsync(week);
        if (isNew) _data.Weeks.Add(week);
        await LoadAsync();
        _toasts.Show($"The basket is in Money · {money.Exact(saved.Sum(e => e.Amount))}", ToastKind.Success, "Undo", async () =>
        {
            await _ledger.DeleteAsync(saved, bin: false);
            week.RemoveBatch(batch);
            await _meals.SaveWeekAsync(week);
            await LoadAsync();
        }, 6000);
    }

    /// <summary>The week's cost typed here (null: none).</summary>
    public async Task SetTypedCostAsync(MealWeek week, decimal? cost)
    {
        week.Cost = cost;
        bool isNew = week.IsNew;
        await _meals.SaveWeekAsync(week);
        if (isNew) _data.Weeks.Add(week);
        Build();
    }

    // ----- for the tests -----

    public MealData Data => _data;
    public MealWeek CurrentWeek => _week;

    public void Dispose()
    {
        _meals.Changed -= OnOutsideChange;
        _ledger.Changed -= OnOutsideChange;
    }
}
