#if DEBUG
using System.Globalization;
using System.IO;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Satchel.Behaviors;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels;
using Satchel.ViewModels.Dialogs;

namespace Satchel;

/// <summary>
/// 2.0.0 Meals, parts of <c>--debug-v200-test</c> (<c>--debug-v200-only Meal</c>): reading ingredient lines (English and
/// Bulgarian) and adding them up into a shopping list in aisles, saving and reading (encrypted on the drive; cooked into the
/// Recipe book and back; moved; deleted and back), private meals, private recipes and the private tab, the calendar (and moving
/// there), then the tab itself through its windows, the basket in Money (or the cost typed), and the pictures — light, dark and
/// narrow. Made-up names only; nothing goes online, and the list is never copied (no clipboard).
/// </summary>
internal static partial class DebugAutomation
{
    /// <summary>The recipes these parts make (and take away again).</summary>
    private static readonly string[] MealRecipes200 = ["Harbour lasagne", "Pancake stack", "Lentil soup", "Garden omelette", "Midnight cake", "Тиквена супа"];

    private const string Lasagne200 = "500 g beef mince\n2 onions, chopped\n1 x 400 g tin chopped tomatoes\n3 cloves garlic\n250 ml milk\n1 tbsp olive oil\n12 lasagne sheets\nsalt to taste";
    private const string Pancakes200 = "200 g plain flour\n2 eggs\n300 ml milk\n1 tbsp sugar\n1/2 tsp baking powder\na pinch of salt";
    private const string Soup200 = "200 g red lentils\n1 onion, chopped\n2 carrots\n1 l vegetable stock\n1 tsp cumin";

    /// <summary>Meals empty again, and the recipes of these parts gone (each part starts from nothing).</summary>
    private static async Task WipeMeals200()
    {
        await Svc<DataStore>().RunAsync(db =>
        {
            db.MealEntries.IgnoreQueryFilters().ExecuteDelete();
            db.MealWeeks.IgnoreQueryFilters().ExecuteDelete();
            // titles are encrypted: picked out here, not in SQL
            var ids = db.Recipes.IgnoreQueryFilters().Select(r => new { r.Id, r.Title }).ToList().Where(r => MealRecipes200.Contains(r.Title)).Select(r => r.Id).ToList();
            db.RecipeCooks.IgnoreQueryFilters().Where(c => ids.Contains(c.RecipeId)).ExecuteDelete();
            db.Recipes.IgnoreQueryFilters().Where(r => ids.Contains(r.Id)).ExecuteDelete();
            // what earlier runs sent to the Shopping list in Tasks
            var sent = db.Tasks.IgnoreQueryFilters().Select(t => new { t.Id, t.Notes }).ToList()
                .Where(t => t.Notes.StartsWith("For the meals of ", StringComparison.Ordinal) || t.Notes == "Meals test 200").Select(t => t.Id).ToList();
            db.Tasks.IgnoreQueryFilters().Where(t => sent.Contains(t.Id)).ExecuteDelete();
        });
        Svc<MealService>().RaiseChanged();
        await Task.Delay(200);
    }

    private static async Task<Recipe> MealRecipe200(string title, int servings, string ingredients, bool favorite = false, bool isPrivate = false, int minutes = 30)
    {
        var r = new Recipe
        {
            Title = title, Servings = servings, Ingredients = ingredients, IsFavorite = favorite, IsPrivate = isPrivate, PrepMinutes = 10, CookMinutes = minutes,
            Course = "Main", Cuisine = "Home",
        };
        r.Touch();
        await Svc<DataStore>().AddAsync(r);
        return r;
    }

    private static string MealCurrency200()
    {
        var c = Svc<SettingsService>().Current.Currency;
        return string.IsNullOrWhiteSpace(c) ? "EUR" : c;
    }

    // ===== reading ingredient lines, adding them up =====

    private static void MealMath200(StringBuilder log)
    {
        var culture = CultureInfo.CurrentCulture;
        string Dec(double v) => v.ToString("0.##", culture);

        void Read(string line, double? amount, string unit, string name, string note, string key)
        {
            var p = RecipeMath.ReadIngredient(line);
            string got = $"{(p.Amount is { } a ? a.ToString("0.###", CultureInfo.InvariantCulture) : "-")} | {p.Unit?.One ?? ""} | {p.Name} | {p.Note} | {p.Key}";
            string want = $"{(amount is { } w ? w.ToString("0.###", CultureInfo.InvariantCulture) : "-")} | {unit} | {name} | {note} | {key}";
            Same200(log, got, want, "“" + line + "”");
        }

        // ----- English -----
        Read("2 large onions, chopped", 2, "", "large onions", "chopped", "onion");
        Read("1 1/2 cups milk", 1.5, "cup", "milk", "", "milk");
        Read("1/2 tsp baking powder", 0.5, "tsp", "baking powder", "", "baking powder");
        Read("1½ tbsp olive oil", 1.5, "tbsp", "olive oil", "", "olive oil");
        Read("200g plain flour", 200, "g", "plain flour", "", "flour");
        Read("2-3 cloves garlic, crushed", 3, "clove", "garlic", "crushed", "garlic");
        Read("a pinch of salt", null, "", "salt", "", "salt");
        Read("a good pinch of salt", null, "", "salt", "", "salt");
        Read("an onion", 1, "", "onion", "", "onion");
        Read("2 x 400 g tins chopped tomatoes", 800, "g", "chopped tomatoes", "", "tomato");
        Read("1 (400 g) can chickpeas, drained", 1, "can", "chickpeas", "drained · 400 g", "chickpea");
        Read("salt and pepper to taste", null, "", "salt and pepper", "to taste", "salt and pepper");
        Read("4 chicken thighs (skin on)", 4, "", "chicken thighs", "skin on", "chicken thigh");
        Read("- 3 eggs", 3, "", "eggs", "", "egg");
        Read("1 handful spinach", null, "", "spinach", "", "spinach");
        // ----- Bulgarian -----
        Read("500 г брашно", 500, "г", "брашно", "", "брашно");
        Read("1 лук", 1, "", "лук", "", "лук");
        Read("3 гъби, нарязани", 3, "", "гъби", "нарязани", "гъби");
        Read("200 г гъби", 200, "г", "гъби", "", "гъби");
        Read("2 скилидки чесън", 2, "скилидка", "чесън", "", "чесън");
        Read("2 ч.л. сол", 2, "ч.л.", "сол", "", "сол");
        Read("една щипка сол", null, "", "сол", "", "сол");
        Read("половин ч.ч. прясно мляко", 0.5, "ч.ч.", "прясно мляко", "", "мляко");
        Read("2 бр. яйца", 2, "", "яйца", "", "яйца");
        Read("1,5 кг картофи", 1.5, "кг", "картофи", "", "картофи");
        Read("2 до 3 моркова", 3, "", "моркова", "", "моркова");
        Read("сол на вкус", null, "", "сол", "на вкус", "сол");

        // the Recipe book's scaling reads "1/2" as a half too (it read the 1 alone before)
        Same200(log, RecipeMath.Scale("1/2 cup milk", 2), "1 cup milk", "the Recipe book: “1/2 cup milk” doubled");
        Same200(log, RecipeMath.Scale("1½ cups flour", 2), "3 cups flour", "… “1½ cups flour” doubled");
        Same200(log, RecipeMath.Scale("1 1/2 cups flour", 2), "3 cups flour", "… “1 1/2 cups flour” doubled");

        // ----- a week's list: the lasagne (for 4) cooked for 2, the pancakes (for 2) cooked for 4 -----
        var wed = new DateTime(2026, 3, 4);
        var sat = new DateTime(2026, 3, 7);
        var lasagne = new ShoppingSource("Harbour lasagne", wed);
        var pancakes = new ShoppingSource("Pancake stack", sat);
        var needs = RecipeMath.Lines(Lasagne200).Where(l => !l.IsHeading).Select(l => new ShoppingNeed(l.Text, 0.5, lasagne))
            .Concat(RecipeMath.Lines(Pancakes200).Where(l => !l.IsHeading).Select(l => new ShoppingNeed(l.Text, 2, pancakes))).ToList();
        var list = ShoppingMath.Build(needs);
        log.AppendLine("  list: " + string.Join(" | ", list.Select(l => $"{l.Aisle}: {l.Text}")));
        ShoppingLine? Of(string key) => list.FirstOrDefault(l => l.NameKey == key);
        string Text(string key) => Of(key)?.Text ?? "(none)";
        Same200(log, Text("milk"), "725 ml milk", "milk from both, scaled: 125 ml and 600 ml");
        Same200(log, Text("flour"), "400 g plain flour", "flour doubled");
        Same200(log, Text("beef mince"), "250 g beef mince", "mince halved");
        Same200(log, Text("tomato"), "200 g chopped tomatoes", "a 400 g tin halved: in grams");
        Same200(log, Text("garlic"), "2 cloves garlic", "1½ cloves of garlic: 2 at the shop");
        Same200(log, Text("onion"), "1 onion", "2 onions halved");
        Same200(log, Text("egg"), "4 eggs", "eggs doubled");
        Same200(log, Text("olive oil"), "½ tbsp olive oil", "half a spoon of oil");
        Same200(log, Text("sugar"), "2 tbsp sugar", "a spoon of sugar doubled");
        Same200(log, Text("baking powder"), "1 tsp baking powder", "“1/2 tsp” doubled");
        Same200(log, Text("lasagne sheet"), "6 lasagne sheets", "sheets counted");
        Same200(log, Text("salt"), "Salt", "salt to taste and a pinch of salt: one line, no amount");
        Check(log, list.Count == 12, $"12 lines from 14 ({list.Count})");
        Check(log, Of("milk")?.ForText == $"Harbour lasagne · {wed.ToString("ddd", culture)}, Pancake stack · {sat.ToString("ddd", culture)}"
                   && Of("onion")?.ForText == $"Harbour lasagne · {wed.ToString("ddd", culture)}", $"what a line is for ({Of("milk")?.ForText})");
        // the same recipe twice in a week: one line, its days together; a thousand grams or more in kilos
        var tue = new DateTime(2026, 3, 3);
        var twice = ShoppingMath.Build(RecipeMath.Lines(Pancakes200).Where(l => !l.IsHeading).Select(l => new ShoppingNeed(l.Text, 2, new ShoppingSource("Pancake stack", tue)))
            .Concat(RecipeMath.Lines(Pancakes200).Where(l => !l.IsHeading).Select(l => new ShoppingNeed(l.Text, 3, new ShoppingSource("Pancake stack", sat)))).ToList());
        var twiceMilk = twice.FirstOrDefault(l => l.NameKey == "milk");
        Check(log, twiceMilk?.ForText == $"Pancake stack · {tue.ToString("ddd", culture)} and {sat.ToString("ddd", culture)}", $"one recipe on two days: “{twiceMilk?.ForText}”");
        Same200(log, twiceMilk?.Text ?? "", Dec(1.5) + " l milk", "1500 ml of milk: in litres");
        Same200(log, twice.FirstOrDefault(l => l.NameKey == "flour")?.Text ?? "", "1 kg plain flour", "1000 g of flour: in kilos");
        Check(log, Of("onion")?.Name == "onions" && Of("milk")?.Name == "milk" && Of("salt") is { HasAmount: false } && Of("milk") is { HasAmount: true }, "a line's name for the basket: “onions”, “milk”");
        Check(log, Of("onion")?.Aisle == ShoppingMath.Produce && Of("garlic")?.Aisle == ShoppingMath.Produce && Of("beef mince")?.Aisle == ShoppingMath.Meat
                   && Of("milk")?.Aisle == ShoppingMath.Dairy && Of("egg")?.Aisle == ShoppingMath.Dairy && Of("flour")?.Aisle == ShoppingMath.Cupboard
                   && Of("lasagne sheet")?.Aisle == ShoppingMath.Cupboard && Of("tomato")?.Aisle == ShoppingMath.Cupboard,
            $"aisles: onions with the vegetables, the tinned tomatoes in the cupboard ({Of("tomato")?.Aisle})");
        var order = ShoppingMath.Aisles.ToList();
        Check(log, list.Select(l => order.IndexOf(l.Aisle)).Zip(list.Skip(1).Select(l => order.IndexOf(l.Aisle))).All(p => p.First <= p.Second), "the list in the shop's order");
        var mine = ShoppingMath.Build(needs, new Dictionary<string, string> { ["egg"] = ShoppingMath.Cupboard, ["milk"] = "Nowhere" });
        Check(log, mine.First(l => l.NameKey == "egg").Aisle == ShoppingMath.Cupboard && mine.First(l => l.NameKey == "milk").Aisle == ShoppingMath.Dairy,
            "your own aisle for eggs is kept; an aisle that doesn't exist isn't");

        // ----- units added up -----
        var src = new ShoppingSource("Test", wed);
        ShoppingNeed N(string line, double f = 1) => new(line, f, src);
        var mixed = ShoppingMath.Build([N("1 cup milk"), N("100 ml milk"), N("1 kg potatoes"), N("500 g potatoes"), N("2 tbsp butter"), N("50 g butter"), N("3 onions", 0.5)]);
        Same200(log, mixed.First(l => l.NameKey == "milk").Text, "340 ml milk", "a cup and 100 ml: in millilitres");
        Same200(log, mixed.First(l => l.NameKey == "potato").Text, Dec(1.5) + " kg potatoes", "a kilo and 500 g: in kilos");
        Check(log, mixed.Count(l => l.NameKey == "butter") == 2, "butter in spoons and in grams: two lines (they can't be added up)");
        Same200(log, mixed.First(l => l.NameKey == "onion").Text, "2 onions", "1½ onions: 2 at the shop");

        var bg = ShoppingMath.Build([N("500 г брашно"), N("1 кг брашно"), N("2 яйца"), N("3 яйца"), N("2 скилидки чесън"), N("1 скилидка чесън"), N("1 ч.л. сол"), N("сол на вкус"), N("1 глава лук")]);
        Same200(log, bg.First(l => l.NameKey == "брашно").Text, Dec(1.5) + " кг брашно", "Bulgarian: 500 г and 1 кг of flour");
        Same200(log, bg.First(l => l.NameKey == "яйца").Text, "5 яйца", "… eggs");
        Same200(log, bg.First(l => l.NameKey == "чесън").Text, "3 скилидки чесън", "… cloves of garlic");
        Same200(log, bg.First(l => l.NameKey == "сол").Text, "1 ч.л. сол", "… a spoon of salt, and salt to taste with it");
        Same200(log, bg.First(l => l.NameKey == "лук").Text, "1 глава лук", "… a head of onion");
        Check(log, bg.First(l => l.NameKey == "лук").Aisle == ShoppingMath.Produce && bg.First(l => l.NameKey == "брашно").Aisle == ShoppingMath.Cupboard
                   && bg.First(l => l.NameKey == "яйца").Aisle == ShoppingMath.Dairy, "… in their aisles");

        // ----- aisles by name -----
        void Aisle(string key, string want, string name = "", params string[] lines) =>
            Same200(log, ShoppingMath.AisleOf(key, name, lines.Length > 0 ? lines : null), want, $"the aisle of “{(name.Length > 0 ? name : key)}”{(lines.Length > 0 ? " (" + lines[0] + ")" : "")}");
        Aisle("onion", ShoppingMath.Produce);
        Aisle("beef mince", ShoppingMath.Meat);
        Aisle("milk", ShoppingMath.Dairy);
        Aisle("coconut milk", ShoppingMath.Cupboard);
        Aisle("egg", ShoppingMath.Dairy);
        Aisle("eggplant", ShoppingMath.Produce);
        Aisle("sponge finger", ShoppingMath.Cupboard, "sponge fingers");
        Aisle("kitchen sponge", ShoppingMath.Other);
        Aisle("pea", ShoppingMath.Frozen, "frozen peas");
        Aisle("chicken stock", ShoppingMath.Cupboard);
        Aisle("tuna", ShoppingMath.Meat);
        Aisle("tuna", ShoppingMath.Cupboard, "tuna", "1 can tuna");
        Aisle("kitchen roll", ShoppingMath.Other);
        Aisle("orange juice", ShoppingMath.Drinks);
        Aisle("baguette", ShoppingMath.Bakery);
        Aisle("кашкавал", ShoppingMath.Dairy);
        Aisle("маслиново масло", ShoppingMath.Cupboard);
        Aisle("краве масло", ShoppingMath.Dairy);
        Aisle("тиквички", ShoppingMath.Produce);
        Aisle("кухненска ролка", ShoppingMath.Other);

        // ----- Money's items for the prices -----
        MoneyItem Item(string name, int uses, bool archived = false) => new() { Name = name, UseCount = uses, IsArchived = archived, LastPrice = 1m };
        var items = new List<MoneyItem> { Item("Oat milk", 9), Item("Milk 1l", 5), Item("Onions 1kg", 2), Item("Eggs L", 3), Item("Прясно мляко 3%", 4), Item("Кисело мляко", 8), Item("Butter", 1, archived: true) };
        Same200(log, ShoppingMath.MatchItem("milk", items)?.Name ?? "", "Milk 1l", "milk: “Milk 1l”, not “Oat milk” (bought more often)");
        Same200(log, ShoppingMath.MatchItem("onion", items)?.Name ?? "", "Onions 1kg", "onion: “Onions 1kg”");
        Same200(log, ShoppingMath.MatchItem("egg", items)?.Name ?? "", "Eggs L", "egg: “Eggs L”");
        Same200(log, ShoppingMath.MatchItem("мляко", items)?.Name ?? "", "Прясно мляко 3%", "мляко: fresh milk, not yoghurt");
        Check(log, ShoppingMath.MatchItem("butter", items) == null, "an archived item isn't matched");
        Check(log, ShoppingMath.MatchItem("x", items) == null, "a name too short: nothing");
        items.Add(Item("Milk", 1));
        Same200(log, ShoppingMath.MatchItem("milk", items)?.Name ?? "", "Milk", "the very name wins");

        // ----- the week's needs -----
        var r1 = new Recipe { Id = 501, Title = "Harbour lasagne", Servings = 4, Ingredients = Lasagne200 };
        var r2 = new Recipe { Id = 502, Title = "Pancake stack", Servings = 0, Ingredients = "2 eggs" };
        var data = new MealData(
        [
            new MealEntry { Id = 1, RecipeId = 501, Title = "Harbour lasagne", Servings = 2, Date = wed },
            new MealEntry { Id = 2, RecipeId = 502, Title = "Pancake stack", Servings = 6, Date = sat },
            new MealEntry { Id = 3, RecipeId = 501, Title = "Harbour lasagne", Servings = 4, Date = sat, IsCooked = true },
            new MealEntry { Id = 4, Title = "Pizza out", Servings = 2, Date = sat },
        ], [], [r1, r2], []);
        var weekNeeds = MealService.NeedsOf(data, data.Meals);
        Check(log, weekNeeds.Count == 9 && weekNeeds.Where(n => n.Source.Meal == "Harbour lasagne").All(n => Math.Abs(n.Factor - 0.5) < 1e-9)
                   && weekNeeds.Where(n => n.Source.Meal == "Pancake stack").All(n => n.Factor == 1),
            $"the week's needs: a recipe for 4 cooked for 2 is halved; one without servings as written; a cooked meal and a name alone add nothing ({weekNeeds.Count})");

        // ----- weeks -----
        var monday = new DateTime(2026, 3, 2);
        Check(log, MealService.WeekStart(wed, true) == monday && MealService.WeekStart(wed, false) == monday.AddDays(-1)
                   && MealService.WeekStart(new DateTime(2026, 3, 8), true) == monday && MealService.WeekStart(new DateTime(2026, 3, 8), false) == new DateTime(2026, 3, 8),
            "a week starts on Monday, or on Sunday");
        var week = new MealWeek { Start = monday };
        Check(log, data.CostOf(week) == null && data.CostOf(null) == null, "a week with nothing: no cost");
        week.Cost = 12.5m;
        Check(log, data.CostOf(week) == 12.5m, "the cost typed");
        week.AddBatch("b1");
        week.AddBatch("b1");
        week.AddBatch("b2");
        var withBasket = data with { Baskets = new Dictionary<string, BasketSum> { ["b1"] = new BasketSum(30m, monday, 3) } };
        Check(log, week.Batches.Count == 2 && withBasket.CostOf(week) == 42.5m && withBasket.BasketCount(week) == 1,
            "a basket in Money and what was typed, added up; a basket gone from Money doesn't count");
        week.RemoveBatch("b1");
        Same200(log, week.BatchIds, "b2", "a basket taken off the week");
        week.WriteList(new MealListState { Got = ["milk|volume"], Extras = [new MealExtra { Text = "Kitchen roll", Got = true }] });
        var state = week.ReadList();
        Check(log, state.Got.SequenceEqual(["milk|volume"]) && state.Extras is [{ Text: "Kitchen roll", Got: true }], "the list's ticks and your own lines, kept and read back");
        week.ListJson = "{broken";
        Check(log, week.ReadList().Got.Count == 0, "a broken list reads as empty");

        // ----- a meal -----
        Check(log, new MealEntry().DisplayTitle == "A meal" && MealEntry.ParseSlot(" Lunch ") == MealSlot.Lunch && MealEntry.ParseSlot("brunch") == null, "a meal's name and the meals of a day");
        var cooked = new MealEntry { Date = wed, Slot = MealSlot.Lunch, RecipeId = 501, Title = "Harbour lasagne", Note = "Freeze half", Servings = 3, IsCooked = true, CookId = 9, IsPrivate = true, SortOrder = 2 };
        var copy = cooked.CopyTo(sat.AddHours(15), MealSlot.Dinner);
        Check(log, copy is { RecipeId: 501, Title: "Harbour lasagne", Note: "Freeze half", Servings: 3, IsCooked: false, CookId: null, IsPrivate: true, Slot: MealSlot.Dinner, Id: 0 } && copy.Date == sat,
            "a copy for another day: not cooked, the rest the same");

        // ----- the meal window, without the window -----
        var recipes = new List<Recipe> { r1, new() { Id = 503, Title = "Lentil soup", Servings = 2, IsFavorite = true } };
        var dlg = new MealDialogViewModel(new MealEntry { Date = wed, Slot = MealSlot.Dinner, Servings = 2 }, true, recipes, monday);
        Check(log, dlg.Results.Count == 2 && dlg.Results[0].Title == "Lentil soup" && dlg.ResultsTitle == "From your recipes" && dlg.DayChips.Count == 7
                   && dlg.DayChips.Single(c => c.IsSelected).Value is DateTime d0 && d0 == wed, "the plan window: favourites first, Wednesday picked");
        dlg.Search = "lasa";
        Check(log, dlg.Results.Count == 1 && dlg.ResultsTitle == "Recipes that match", "typing finds recipes");
        dlg.PickRecipeCommand.Execute(dlg.Results[0]);
        Same200(log, dlg.ScaleHint, "The recipe is for 4: the shopping list scales it to 2.", "a recipe picked: what the servings do");
        Check(log, dlg.Search == "Harbour lasagne" && dlg.Results.Count == 1 && dlg.Results[0].IsSelected, "… its name in the box, ticked in the list");
        dlg.Search = "Harbour lasagne, light";
        Check(log, dlg.Selected == null && dlg.ScaleHint.StartsWith("Not a recipe", StringComparison.Ordinal), "typing something else lets go of it");
        dlg.Search = "";
        dlg.SaveCommand.Execute(null);
        Same200(log, dlg.Error ?? "", "Pick a recipe, or type what's cooking", "nothing picked or typed");
        dlg.Search = "LENTIL soup";
        dlg.SetSlotCommand.Execute(dlg.SlotChips.First(c => (MealSlot)c.Value! == MealSlot.Lunch));
        dlg.SetDayCommand.Execute(dlg.DayChips[4]);
        dlg.FewerServingsCommand.Execute(null);
        dlg.FewerServingsCommand.Execute(null);
        dlg.SaveCommand.Execute(null);
        var made = dlg.Completion.IsCompleted ? dlg.Completion.Result : null;
        Check(log, made is true && dlg.Error == null, "a recipe's name typed in full is that recipe");
        var shown = new MealEntry { Date = wed, Slot = MealSlot.Dinner, Servings = 2 };
        var again = new MealDialogViewModel(shown, true, recipes, monday) { Search = "LENTIL soup" };
        again.SetSlotCommand.Execute(again.SlotChips.First(c => (MealSlot)c.Value! == MealSlot.Lunch));
        again.SetDayCommand.Execute(again.DayChips[4]);
        again.FewerServingsCommand.Execute(null);
        again.FewerServingsCommand.Execute(null);
        again.SaveCommand.Execute(null);
        Check(log, shown is { RecipeId: 503, Title: "Lentil soup", Slot: MealSlot.Lunch, Servings: 1 } && shown.Date == monday.AddDays(4),
            "… saved on Friday's lunch, for 1 (not fewer)");
    }

    // ===== saving and reading =====

    private static async Task MealStore200Async(StringBuilder log)
    {
        await WipeMeals200();
        var meals = Svc<MealService>();
        var store = Svc<DataStore>();
        var today = DateTime.Today;
        var lasagne = new Recipe { Title = "Harbour lasagne", Servings = 4, Ingredients = Lasagne200, Photo = [1, 2, 3], Thumb = [4, 5] };
        lasagne.Touch();
        await store.AddAsync(lasagne);

        var meal = new MealEntry { Date = today.AddDays(1), Slot = MealSlot.Dinner, RecipeId = lasagne.Id, Title = "Harbour lasagne", Note = "Make double for Thursday", Servings = 2 };
        await meals.SaveAsync(meal);
        Check(log, meal.Id > 0, "a meal saved");
        string Raw(string sql, int id) => store.Run(db => db.Database.SqlQueryRaw<string>(sql, id).ToList().FirstOrDefault()) ?? "";
        Check(log, Raw("SELECT Title AS Value FROM MealEntries WHERE Id = {0}", meal.Id) is { Length: > 0 } t && !t.Contains("lasagne", StringComparison.OrdinalIgnoreCase)
                   && !Raw("SELECT Note AS Value FROM MealEntries WHERE Id = {0}", meal.Id).Contains("Thursday", StringComparison.Ordinal),
            "the meal's name and note are encrypted on the drive");
        var data = await meals.LoadAsync();
        var back = data.Meals.FirstOrDefault(m => m.Id == meal.Id);
        Check(log, back is { Title: "Harbour lasagne", Note: "Make double for Thursday", Servings: 2, Slot: MealSlot.Dinner } && back.Date == today.AddDays(1) && back.RecipeId == lasagne.Id,
            "read back the same");
        var r = data.Recipe(lasagne.Id);
        Check(log, r is { Servings: 4, Photo: null } && r.Thumb is { Length: 2 } && r.Ingredients.Contains("beef mince", StringComparison.Ordinal),
            "the recipes to plan from: with their ingredients and thumbnails, without the big photos");

        // ----- cooked, moved, not cooked -----
        RecipeCook? Cook() => store.Run(db => db.RecipeCooks.IgnoreQueryFilters().FirstOrDefault(c => c.RecipeId == lasagne.Id));
        Recipe Book() => store.Run(db => db.Recipes.IgnoreQueryFilters().First(x => x.Id == lasagne.Id));
        MealEntry Stored(int id) => store.Run(db => db.MealEntries.IgnoreQueryFilters().First(m => m.Id == id));
        await meals.SetCookedAsync(meal, true);
        var cook = Cook();
        Check(log, meal.IsCooked && cook != null && meal.CookId == cook.Id && cook.Date == today && cook.Servings == 2,
            "planned for tomorrow, ticked as cooked: in the Recipe book's log today, for 2");
        Check(log, Book() is { CookedCount: 1 } b1 && b1.LastCookedAt == today, "the recipe: cooked once, last today");
        Check(log, Stored(meal.Id) is { IsCooked: true } s1 && s1.CookId == cook?.Id, "… and the meal remembers it");
        await meals.MoveAsync(meal, today.AddDays(-2), MealSlot.Lunch);
        Check(log, Cook()?.Date == today.AddDays(-2) && Book().LastCookedAt == today.AddDays(-2) && Stored(meal.Id) is { Slot: MealSlot.Lunch } s2 && s2.Date == today.AddDays(-2),
            "moved to the day before yesterday's lunch: the log's day goes with it");
        await meals.SetCookedAsync(meal, false);
        Check(log, Cook() == null && Book() is { CookedCount: 0, LastCookedAt: null } && !meal.IsCooked && meal.CookId == null && Stored(meal.Id) is { IsCooked: false, CookId: null },
            "not cooked after all: out of the log, the count back to none");

        // ----- a name alone; off the plan and back -----
        var pizza = new MealEntry { Date = today, Slot = MealSlot.Dinner, Title = "Pizza out", Servings = 3 };
        await meals.SaveAsync(pizza);
        await meals.SetCookedAsync(pizza, true);
        Check(log, pizza.IsCooked && pizza.CookId == null && Stored(pizza.Id).IsCooked, "a meal that's only a name, cooked: nothing for the Recipe book");
        int pizzaId = pizza.Id, mealId = meal.Id;
        var undo = await meals.DeleteAsync([pizza, meal]);
        Check(log, !store.Run(db => db.MealEntries.IgnoreQueryFilters().Any(m => m.Id == pizzaId || m.Id == mealId)), "two meals off the plan");
        await undo();
        data = await meals.LoadAsync();
        Check(log, data.Meals.Count(m => m.Id == pizzaId || m.Id == mealId) == 2 && data.Meals.First(m => m.Id == pizzaId) is { Title: "Pizza out", IsCooked: true, Servings: 3 },
            "Undo: both back, with the same ids");

        // ----- a week: its cost and list -----
        var start = MealService.WeekStart(today, true);
        var week = MealService.WeekOf(data, start);
        Check(log, week.IsNew && week.Start == start, "a week with nothing kept: not saved yet");
        week.Cost = 23.40m;
        week.WriteList(new MealListState { Got = ["onion|count"], Extras = [new MealExtra { Text = "Kitchen roll" }] });
        await meals.SaveWeekAsync(week);
        Check(log, week.Id > 0 && Raw("SELECT CostText AS Value FROM MealWeeks WHERE Id = {0}", week.Id) is { Length: > 0 } cost && !cost.Contains("23", StringComparison.Ordinal)
                   && !Raw("SELECT ListJson AS Value FROM MealWeeks WHERE Id = {0}", week.Id).Contains("onion", StringComparison.Ordinal),
            "a week's cost and list are encrypted on the drive");
        data = await meals.LoadAsync();
        Check(log, data.Week(start) is { } w && w.Cost == 23.40m && w.ReadList().Got.SequenceEqual(["onion|count"]) && w.ReadList().Extras.Count == 1 && data.CostOf(w) == 23.40m,
            "… and read back");

        // ----- the Shopping list in Tasks -----
        var stamp = DateTime.Now.Ticks % 100000;
        string[] lines = [$"2 onions ({stamp})", $"1 l milk ({stamp})"];
        var (listId, added) = await ShoppingTasks.AddAsync(store, lines, "Meals test 200", skipExisting: true);
        var (sameList, added2) = await ShoppingTasks.AddAsync(store, [$"2 ONIONS ({stamp})", $"1 l milk ({stamp})", $"Kitchen roll ({stamp})"], "Meals test 200", skipExisting: true);
        var (_, added3) = await ShoppingTasks.AddAsync(store, lines, "Meals test 200", skipExisting: false);
        var name = store.Run(db => db.TaskLists.ToList().FirstOrDefault(l => l.Id == listId)?.Name);
        Check(log, listId > 0 && sameList == listId && added == 2 && added2 == 1 && added3 == 2 && name == ShoppingTasks.ListName,
            $"the Shopping list in Tasks: made once; a line still open isn't added twice — unless asked ({added}, {added2}, {added3})");
        await store.RunAsync(db =>
        {
            var ids = db.Tasks.Where(x => x.ListId == listId).Select(x => new { x.Id, x.Notes }).ToList().Where(x => x.Notes == "Meals test 200").Select(x => x.Id).ToList();
            db.Tasks.Where(x => ids.Contains(x.Id)).ExecuteDelete();
        });
    }

    // ===== private =====

    private static async Task MealPrivacy200Async(StringBuilder log)
    {
        await WipeMeals200();
        var settings = Svc<SettingsService>().Current;
        var meals = Svc<MealService>();
        var store = Svc<DataStore>();
        var today = DateTime.Today;
        bool showBefore = settings.ShowPrivate;
        var tabsBefore = settings.PrivateTabs;
        try
        {
            settings.ShowPrivate = true;
            await Task.Delay(300);
            var soup = await MealRecipe200("Lentil soup", 2, Soup200);
            var cake = await MealRecipe200("Midnight cake", 8, "250 g flour\n3 eggs", isPrivate: true);
            foreach (var m in new[]
                     {
                         new MealEntry { Date = today, Slot = MealSlot.Dinner, RecipeId = soup.Id, Title = "Lentil soup" },
                         new MealEntry { Date = today, Slot = MealSlot.Snack, RecipeId = cake.Id, Title = "Midnight cake" },
                         new MealEntry { Date = today.AddDays(1), Slot = MealSlot.Dinner, Title = "Surprise dinner", IsPrivate = true },
                         new MealEntry { Date = today.AddDays(1), Slot = MealSlot.Lunch, Title = "Leftovers" },
                     })
                await meals.SaveAsync(m);
            await meals.SaveWeekAsync(new MealWeek { Start = MealService.WeekStart(today, settings.WeekStartsMonday), Cost = 30m });
            var all = await meals.LoadAsync();
            Check(log, all.Meals.Count == 4 && all.Recipes.Count(r => r.Title is "Lentil soup" or "Midnight cake") == 2, "private items shown: all four meals");

            settings.ShowPrivate = false;
            await Task.Delay(300);
            var some = await meals.LoadAsync();
            Check(log, some.Meals.Select(m => m.Title).OrderBy(x => x, StringComparer.Ordinal).SequenceEqual(["Leftovers", "Lentil soup"]) && !some.Recipes.Any(r => r.Title == "Midnight cake"),
                $"hidden: the private meal and the private recipe's meal are out ({string.Join(", ", some.Meals.Select(m => m.Title))})");
            var layers = new HashSet<string> { "meals" };
            var cal = store.Run(db => CalendarFeed.Collect(db, today.AddDays(-3), today.AddDays(7), layers, "EUR"));
            Check(log, cal.Count == 2 && !cal.Any(c => c.Title.Contains("cake", StringComparison.OrdinalIgnoreCase) || c.Title.Contains("Surprise", StringComparison.Ordinal)),
                $"… and off the calendar ({cal.Count})");

            settings.PrivateTabs = string.Join(",", PrivacyState.ParseTabs(tabsBefore).Append("Recipes"));
            await Task.Delay(500);
            var noBook = await meals.LoadAsync();
            Check(log, noBook.Meals.Select(m => m.Title).SequenceEqual(["Leftovers"]) && noBook.Recipes.Count == 0,
                $"the Recipe book a private tab: its recipes' meals go with it, a name alone stays ({string.Join(", ", noBook.Meals.Select(m => m.Title))})");

            settings.PrivateTabs = string.Join(",", PrivacyState.ParseTabs(tabsBefore).Append("Meals"));
            await Task.Delay(500);
            var none = await meals.LoadAsync();
            Check(log, none.Meals.Count == 0 && none.Weeks.Count == 0 && (PrivacyState.HiddenTabs & TabBits.Meals) != 0 && PrivacyState.IsTabHidden("Meals"),
                "Meals as a private tab: none of it while private items are hidden");
            Check(log, store.Run(db => CalendarFeed.Collect(db, today.AddDays(-3), today.AddDays(7), layers, "EUR")).Count == 0, "… not on the calendar");
            settings.ShowPrivate = true;
            await Task.Delay(300);
            Check(log, (await meals.LoadAsync()).Meals.Count == 4, "shown again: all of it");
        }
        finally
        {
            settings.PrivateTabs = tabsBefore;
            settings.ShowPrivate = showBefore;
            await Task.Delay(500);
        }
    }

    // ===== the calendar =====

    private static async Task MealCalendar200Async(MainWindowViewModel vm, StringBuilder log)
    {
        await WipeMeals200();
        var meals = Svc<MealService>();
        var store = Svc<DataStore>();
        var today = DateTime.Today;
        var lasagne = await MealRecipe200("Harbour lasagne", 4, Lasagne200);
        var dinner = new MealEntry { Date = today.AddDays(2), Slot = MealSlot.Dinner, RecipeId = lasagne.Id, Title = "Harbour lasagne", Servings = 3 };
        var breakfast = new MealEntry { Date = today.AddDays(-1), Slot = MealSlot.Breakfast, Title = "Porridge" };
        await meals.SaveAsync(dinner);
        await meals.SaveAsync(breakfast);
        await meals.SetCookedAsync(breakfast, true);

        var items = store.Run(db => CalendarFeed.Collect(db, today.AddDays(-7), today.AddDays(14), new HashSet<string> { "meals" }, "EUR"));
        log.AppendLine("  calendar: " + string.Join(" | ", items.Select(i => $"{i.Start:MM-dd} {i.Title} ({i.Detail}{(i.IsDone ? ", done" : "")})")));
        var d = items.FirstOrDefault(i => i.Title == "Dinner: Harbour lasagne");
        Check(log, d is { Layer: "meals", Page: "Meals", IsDone: false, Detail: "For 3", Move.Kind: "meal", Parameter: MealTarget { Section: "Week" } t } && t.MealId == dinner.Id && t.Day == today.AddDays(2)
                   && d.Start.Date == today.AddDays(2),
            "the dinner on its day: to open, or to move");
        var b = items.FirstOrDefault(i => i.Title == "Breakfast: Porridge");
        Check(log, b is { IsDone: true, Detail: "Cooked", Move: null }, "a meal cooked shows as done (and stays put)");
        Check(log, CalendarFeed.Layers.Any(l => l is { Key: "meals", Tab: "Meals", Color: "lime", IsHistory: false }), "its own layer: Meals");
        Check(log, CalendarFeed.Layers.All(l => Palettes.Tags.Any(c => c.Key == l.Color)), "every layer's colour is one the calendar has");
        if (d?.Move == null) return;

        var moves = Svc<CalendarMoves>();
        var moved = await moves.MoveAsync(vm.Shell!, d.Move, d.Title, today.AddDays(4), withTime: false);
        DateTime Day() => store.Run(db => db.MealEntries.IgnoreQueryFilters().First(m => m.Id == dinner.Id)).Date;
        Same200(log, moved?.Text ?? "", $"Moved “Harbour lasagne” to {CalendarMoves.Day(today.AddDays(4))}", "dragged to another day");
        Check(log, Day() == today.AddDays(4), "… and saved");
        if (moved?.Undo != null) await moved.Undo();
        Check(log, Day() == today.AddDays(2), "Undo puts it back");
        Check(log, CalendarMoves.PagesOf("meal").SequenceEqual(["Meals"]), "a move lets the tab reload");
    }

    // ===== the tab =====

    private static async Task MealPage200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        bool showBefore = settings.ShowPrivate;
        var (slots, servings, staples, section) = (settings.MealSlots, settings.MealServings, settings.MealStaples, settings.MealsSection);
        var aisles = new Dictionary<string, string>(settings.MealAisles);
        settings.ShowPrivate = false;
        try
        {
            await MealPageFlow200Async(window, vm, dir, log);
        }
        finally
        {
            settings.ShowPrivate = showBefore;
            settings.MealSlots = slots;
            settings.MealServings = servings;
            settings.MealStaples = staples;
            settings.MealsSection = section;
            settings.MealAisles.Clear();
            foreach (var kv in aisles) settings.MealAisles[kv.Key] = kv.Value;
        }
    }

    private static async Task MealPageFlow200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        await WipeMeals200();
        var store = Svc<DataStore>();
        var toasts = Svc<ToastService>();
        var settings = Svc<SettingsService>().Current;
        var today = DateTime.Today;
        settings.MealSlots = "Breakfast,Lunch,Dinner";
        settings.MealServings = 2;
        settings.MealsSection = "Week";
        settings.MealStaples = new AppSettings().MealStaples;
        settings.MealAisles.Clear();
        var lasagne = await MealRecipe200("Harbour lasagne", 4, Lasagne200, minutes: 60);
        var pancakes = await MealRecipe200("Pancake stack", 2, Pancakes200, minutes: 20);
        var soup = await MealRecipe200("Lentil soup", 2, Soup200, favorite: true, minutes: 40);
        var omelette = await MealRecipe200("Garden omelette", 1, "3 eggs\n50 g cheese\n1 handful spinach", minutes: 10);

        vm.Shell!.NavigateTo("Today");
        await Task.Delay(600);
        await vm.Shell.ForgetPageAsync("Meals");
        foreach (var earlier in toasts.Toasts.ToList()) earlier.Dismiss();
        string LastToast() => toasts.Toasts.LastOrDefault()?.Message ?? "";
        MealEntry Stored(int id) => store.Run(db => db.MealEntries.IgnoreQueryFilters().First(m => m.Id == id));
        Recipe Book(int id) => store.Run(db => db.Recipes.IgnoreQueryFilters().First(r => r.Id == id));
        MealCell Cell(MealsViewModel p, int day, MealSlot slot) => p.Days[day].Cells.First(c => c.Slot == slot);

        var page = await PageAsync<MealsViewModel>(vm, "Meals");
        await Until(() => page.HasRecipes);
        Check(log, page.IsWeek && page.IsThisWeek && page.WeekTitle == "This week" && page.Days.Count == 7 && page.SlotTitles.SequenceEqual(["Breakfast", "Lunch", "Dinner"]) && !page.HasWeekMeals,
            "the first visit: this week, three meals a day, nothing planned");
        Check(log, page.SideItems.Select(s => s.Key).SequenceEqual(["Week", "List", "Baskets"]), "the side panel: the week, the shopping list, the baskets");
        Check(log, vm.Shell.FindNav("Meals") is { Title: "Meals" }, "in the sidebar: Meals");
        Check(log, page.Ideas.FirstOrDefault(i => i.Recipe.Id == soup.Id) is { Why: "A favourite" } && page.Ideas.Any(i => i.Recipe.Id == lasagne.Id && i.Why == "Not tried yet"),
            "ideas from the Recipe book: a favourite, ones not tried yet");
        Check(log, page.Tiles.Count == 4 && page.Tiles[0].Value == "Nothing yet", "the tiles: nothing planned yet");
        Capture(window, Path.Combine(dir, "meals-first.png"));

        // ----- planning through the window -----
        var day3 = page.WeekStart.AddDays(2);
        _ = page.PlanMealCommand.ExecuteAsync(Cell(page, 2, MealSlot.Dinner));
        var plan = await Dialog1411<MealDialogViewModel>();
        if (plan == null) { Check(log, false, "the plan window didn't open"); return; }
        Check(log, plan is { IsNew: true, Heading: "Plan a meal", Slot: MealSlot.Dinner, Servings: 2 } && plan.Day == day3, "the plan window: that day's dinner, for 2");
        plan.Search = "lasag";
        await Task.Delay(100);
        Check(log, plan.Results.Count == 1 && plan.Results[0].Recipe.Id == lasagne.Id, "searching the Recipe book");
        plan.PickRecipeCommand.Execute(plan.Results[0]);
        Same200(log, plan.ScaleHint, "The recipe is for 4: the shopping list scales it to 2.", "picked: what the servings do");
        await Task.Delay(400);
        Capture(window, Path.Combine(dir, "meals-plan-dialog.png"));
        plan.SaveCommand.Execute(null);
        await Until(() => page.HasWeekMeals);
        var first = page.Data.Meals.FirstOrDefault(m => m.RecipeId == lasagne.Id);
        Check(log, first is { Slot: MealSlot.Dinner, Servings: 2, Title: "Harbour lasagne" } && first.Date == day3 && Cell(page, 2, MealSlot.Dinner).Meals.Count == 1, "planned: the lasagne on that dinner");
        Same200(log, LastToast(), $"Harbour lasagne: dinner on {day3.ToString("dddd", CultureInfo.CurrentCulture)}", "the toast");
        Undo200()?.ActCommand.Execute(null);
        await Until(() => !page.HasWeekMeals);
        Check(log, !page.HasWeekMeals && !store.Run(db => db.MealEntries.Any()), "Undo: off the plan again");

        // dropped: a recipe (no window), then an idea
        var lasagneMeal = await page.PlanDroppedAsync(lasagne, day3, MealSlot.Dinner);
        var sat = page.WeekStart.AddDays(5);
        var idea = page.Ideas.First(i => i.Recipe.Id == pancakes.Id);
        await page.DropMealCommand.ExecuteAsync(new DropEventArgs { Data = idea, Target = Cell(page, 5, MealSlot.Breakfast) });
        var pancakeMeal = page.Data.Meals.FirstOrDefault(m => m.RecipeId == pancakes.Id);
        Check(log, lasagneMeal.Id > 0 && pancakeMeal is { Slot: MealSlot.Breakfast, Servings: 2 } && pancakeMeal.Date == sat && !page.Ideas.Any(i => i.Recipe.Id == pancakes.Id),
            "an idea dropped on Saturday's breakfast: planned there for 2, and no longer an idea");
        if (pancakeMeal == null) return;

        // opened, for 4 and a note
        _ = page.EditMealCommand.ExecuteAsync(Cell(page, 5, MealSlot.Breakfast).Meals.First());
        var edit = await Dialog1411<MealDialogViewModel>();
        Check(log, edit is { IsNew: false, Heading: "The meal", CanOpenRecipe: true } && edit.Selected?.Id == pancakes.Id, "a meal opened: its recipe picked");
        if (edit != null)
        {
            edit.MoreServingsCommand.Execute(null);
            edit.MoreServingsCommand.Execute(null);
            edit.Note = "Blueberries on top";
            await Task.Delay(400);
            Capture(window, Path.Combine(dir, "meals-edit-dialog.png"));
            edit.SaveCommand.Execute(null);
        }
        await Until(() => Stored(pancakeMeal.Id).Servings == 4);
        Check(log, Stored(pancakeMeal.Id) is { Servings: 4, Note: "Blueberries on top" }, "… now for 4, with a note");

        // a recipe's name typed in full; a name alone
        _ = page.PlanMealCommand.ExecuteAsync(Cell(page, 0, MealSlot.Lunch));
        var typed = await Dialog1411<MealDialogViewModel>();
        if (typed != null)
        {
            typed.Search = "lentil SOUP";
            typed.SaveCommand.Execute(null);
        }
        await Until(() => page.Data.Meals.Any(m => m.RecipeId == soup.Id));
        var soupMeal = page.Data.Meals.FirstOrDefault(m => m.RecipeId == soup.Id);
        Check(log, soupMeal is { Slot: MealSlot.Lunch } && soupMeal.Date == page.WeekStart, "a recipe's name typed in full: Monday's lunch is that recipe");
        _ = page.PlanMealCommand.ExecuteAsync(Cell(page, 3, MealSlot.Dinner));
        var free = await Dialog1411<MealDialogViewModel>();
        if (free != null)
        {
            free.SaveCommand.Execute(null);
            Same200(log, free.Error ?? "", "Pick a recipe, or type what's cooking", "nothing picked or typed");
            free.Search = "Pizza out";
            Check(log, free.Selected == null && free.ScaleHint.StartsWith("Not a recipe", StringComparison.Ordinal) && free.Error == null, "a name alone: it says it adds nothing to the list");
            free.SaveCommand.Execute(null);
        }
        await Until(() => page.Data.Meals.Any(m => m.Title == "Pizza out"));
        var pizza = page.Data.Meals.FirstOrDefault(m => m.Title == "Pizza out");
        Check(log, pizza is { RecipeId: null } && pizza.Date == page.WeekStart.AddDays(3) && Cell(page, 3, MealSlot.Dinner).Meals.FirstOrDefault() is { HasRecipe: false },
            "planned: Pizza out, without a recipe");

        // ----- moved by dragging, and back -----
        var fri = page.WeekStart.AddDays(4);
        var lasagneRow = Cell(page, 2, MealSlot.Dinner).Meals.First(m => m.Meal.Id == lasagneMeal.Id);
        await page.DropMealCommand.ExecuteAsync(new DropEventArgs { Data = lasagneRow, Target = Cell(page, 4, MealSlot.Dinner) });
        Check(log, Stored(lasagneMeal.Id).Date == fri && Cell(page, 4, MealSlot.Dinner).Meals.Any(m => m.Meal.Id == lasagneMeal.Id) && Cell(page, 2, MealSlot.Dinner).IsEmpty,
            "a meal dragged to Friday's dinner: moved");
        Same200(log, LastToast(), $"Harbour lasagne: dinner on {fri.ToString("dddd", CultureInfo.CurrentCulture)}", "… the toast");
        Undo200()?.ActCommand.Execute(null);
        // the page draws again once the database has it: wait for both
        await Until(() => Stored(lasagneMeal.Id).Date == day3 && Cell(page, 2, MealSlot.Dinner).Meals.Count == 1);
        Check(log, Stored(lasagneMeal.Id).Date == day3 && Cell(page, 2, MealSlot.Dinner).Meals.Count == 1, "Undo: back on its day");

        // ----- cooked: in the Recipe book too, and off the list -----
        await page.ToggleCookedCommand.ExecuteAsync(Cell(page, 5, MealSlot.Breakfast).Meals.First());
        Check(log, Stored(pancakeMeal.Id).IsCooked && Book(pancakes.Id).CookedCount == 1 && Cell(page, 5, MealSlot.Breakfast).Meals.First().IsCooked, "ticked as cooked: the Recipe book counts it");
        Same200(log, LastToast(), "Cooked: Pancake stack — it's in the Recipe book too", "… the toast");
        Check(log, !page.ListRows.Any(r => r.NameKey == "baking powder"), "a cooked meal's shopping is done: off the list");
        Undo200()?.ActCommand.Execute(null);
        await Until(() => !Stored(pancakeMeal.Id).IsCooked);
        await Until(() => page.ListRows.Any(r => r.NameKey == "baking powder"));
        Check(log, !Stored(pancakeMeal.Id).IsCooked && Book(pancakes.Id).CookedCount == 0 && page.ListRows.Any(r => r.NameKey == "baking powder"),
            "Undo: not cooked, out of the Recipe book, back on the list");

        // ----- the meals of a day, how many it's for -----
        page.ToggleSlotCommand.Execute(page.SlotChips.First(c => (MealSlot)c.Value! == MealSlot.Snack));
        Check(log, page.SlotTitles.SequenceEqual(["Breakfast", "Lunch", "Dinner", "Snack"]) && settings.MealSlots == "Breakfast,Lunch,Dinner,Snack", "a snack too");
        page.ToggleSlotCommand.Execute(page.SlotChips.First(c => (MealSlot)c.Value! == MealSlot.Breakfast));
        Check(log, page.SlotTitles.Contains("Breakfast") && !settings.MealSlots.Contains("Breakfast", StringComparison.Ordinal),
            "breakfast switched off: it still shows while something is planned for it");
        page.ToggleSlotCommand.Execute(page.SlotChips.First(c => (MealSlot)c.Value! == MealSlot.Breakfast));
        page.ToggleSlotCommand.Execute(page.SlotChips.First(c => (MealSlot)c.Value! == MealSlot.Snack));
        Check(log, settings.MealSlots == "Breakfast,Lunch,Dinner" && page.SlotTitles.Count == 3, "… as it was");
        page.MoreServingsCommand.Execute(null);
        Check(log, page.DefaultServings == 3 && page.ServingsText == "Cooking for 3" && settings.MealServings == 3, "cooking for 3 from now on");
        page.FewerServingsCommand.Execute(null);

        // ----- the shopping list -----
        page.SetSectionCommand.Execute("List");
        Check(log, page.IsList && page.SectionTitle == "Shopping list" && page.HasList, "the shopping list");
        string Line(string key) => page.ListRows.FirstOrDefault(r => r.NameKey == key)?.Text ?? "(none)";
        log.AppendLine("  list: " + string.Join(" | ", page.Aisles.Select(a => a.Title + ": " + string.Join(", ", a.Rows.Select(r => r.Text)))));
        Same200(log, Line("milk"), "725 ml milk", "milk for the lasagne (for 2) and the pancakes (for 4)");
        Same200(log, Line("onion"), "2 onions", "an onion for the lasagne, one for the soup");
        Same200(log, Line("egg"), "4 eggs", "eggs for the pancakes, doubled");
        var ci = CultureInfo.CurrentCulture;
        Same200(log, page.ListRows.FirstOrDefault(r => r.NameKey == "onion")?.ForText ?? "", $"Lentil soup · {page.WeekStart.ToString("ddd", ci)}, Harbour lasagne · {day3.ToString("ddd", ci)}", "what the onions are for");
        Check(log, page.Staples.Any(r => r.NameKey == "salt") && !page.ListRows.Any(r => r.NameKey == "salt"), "salt is usually at home: under the list");

        var milkRow = page.ListRows.First(r => r.NameKey == "milk");
        await page.ToggleGotCommand.ExecuteAsync(milkRow);
        var savedWeek = (await Svc<MealService>().LoadAsync()).Week(page.WeekStart);
        Check(log, milkRow.IsGot && savedWeek?.ReadList().Got.Contains(milkRow.Key) == true && page.ListSummary.Contains("1 got", StringComparison.Ordinal),
            $"milk ticked: kept with the week ({page.ListSummary})");

        page.NewLine = "Kitchen roll";
        await page.AddLineCommand.ExecuteAsync(null);
        var roll = page.ListRows.FirstOrDefault(r => r.IsExtra && r.Text == "Kitchen roll");
        Check(log, roll != null && roll.Aisle == ShoppingMath.Other && page.NewLine == "" && roll.ForText == "Added by you", "a line of your own: Kitchen roll, under Other");

        var eggs = page.ListRows.First(r => r.NameKey == "egg");
        page.MoveToAisleCommand.Execute(eggs.AisleChoices.First(a => a.Aisle == ShoppingMath.Cupboard));
        Check(log, page.Aisles.First(a => a.Title == ShoppingMath.Cupboard).Rows.Any(r => r.NameKey == "egg") && settings.MealAisles.GetValueOrDefault("egg") == ShoppingMath.Cupboard,
            "eggs moved to the cupboard: they stay there");
        Check(log, page.ListRows.First(r => r.NameKey == "milk").IsGot, "… and the ticks stay");

        _ = page.EditStaplesCommand.ExecuteAsync(null);
        var prompt = await Dialog1411<PromptDialogViewModel>();
        if (prompt != null)
        {
            prompt.Value = "salt, olive oil,  sugar ";
            prompt.ConfirmCommand.Execute(null);
        }
        await Until(() => page.Staples.Any(r => r.NameKey == "olive oil"));
        Check(log, page.Staples.Select(r => r.NameKey).OrderBy(k => k, StringComparer.Ordinal).SequenceEqual(["olive oil", "salt", "sugar"]) && settings.MealStaples == "salt, olive oil, sugar",
            "usually at home: olive oil and sugar too — they move under the list");

        int ShoppingCount() => store.Run(db =>
        {
            var list = db.TaskLists.ToList().FirstOrDefault(l => string.Equals(l.Name.Trim(), ShoppingTasks.ListName, StringComparison.OrdinalIgnoreCase));
            return list == null ? 0 : db.Tasks.Count(t => t.ListId == list.Id && t.State != TaskState.Done);
        });
        int beforeTasks = ShoppingCount();
        int toBuy = page.ListRows.Count(r => !r.IsGot);
        await page.SendToTasksCommand.ExecuteAsync(null);
        Check(log, ShoppingCount() == beforeTasks + toBuy && LastToast() == $"{toBuy} things on the Shopping list in Tasks", $"what's left to buy onto the Shopping list in Tasks ({LastToast()})");
        await page.SendToTasksCommand.ExecuteAsync(null);
        Check(log, ShoppingCount() == beforeTasks + toBuy && LastToast() == "All of it is on the Shopping list in Tasks already", "again: nothing twice");

        var text = page.ListAsText();
        Check(log, text.StartsWith("Shopping list · ", StringComparison.Ordinal) && !text.Contains("milk", StringComparison.Ordinal) && text.Contains("- 2 onions", StringComparison.Ordinal)
                   && text.Contains(ShoppingMath.Produce, StringComparison.Ordinal), "the list as text, aisle by aisle, without what's got (to send to a phone)");
        await page.UntickAllCommand.ExecuteAsync(null);
        Check(log, page.ListRows.All(r => !r.IsGot), "untick all");
        await page.RemoveLineCommand.ExecuteAsync(page.ListRows.First(r => r.IsExtra));
        Check(log, !page.ListRows.Any(r => r.IsExtra), "your own line taken off again");

        // ----- shortcuts and Esc -----
        bool focusAsked = false;
        void OnFocus() => focusAsked = true;
        page.AddLineFocusRequested += OnFocus;
        page.OnNewShortcut();
        page.AddLineFocusRequested -= OnFocus;
        bool Focused() => FindVisuals<System.Windows.Controls.TextBox>(window).Any(t => t.Name == "AddLineBox" && t.IsVisible && t.IsKeyboardFocusWithin);
        await Until(Focused, 20);
        Check(log, focusAsked && Focused(), "Ctrl+N on the list: the cursor in the box for a line of your own");
        Check(log, page.OnEscape() && page.IsWeek, "Esc on the list: back to the week");
        Check(log, !page.OnEscape(), "Esc on the week: not for the page");
        page.OnNewShortcut();
        var viaKey = await Dialog1411<MealDialogViewModel>();
        Check(log, viaKey is { IsNew: true }, "Ctrl+N on the week: plan a meal");
        viaKey?.Cancel();
        await Task.Delay(300);

        // ----- next week: last week's meals again -----
        page.NextWeekCommand.Execute(null);
        Check(log, !page.IsThisWeek && page.WeekTitle == "Next week" && !page.HasWeekMeals && page.HasLastWeek, "next week: empty, and last week has meals");
        await page.CopyLastWeekCommand.ExecuteAsync(null);
        Check(log, page.Data.In(page.WeekStart).Count() == 4 && page.Data.In(page.WeekStart).All(m => !m.IsCooked), "last week's meals again, on the same days");
        Same200(log, LastToast(), "4 meals from last week", "… the toast");
        Undo200()?.ActCommand.Execute(null);
        await Until(() => !page.HasWeekMeals);
        Check(log, !page.HasWeekMeals && store.Run(db => db.MealEntries.Count()) == 4, "Undo: next week empty again");
        page.GoThisWeekCommand.Execute(null);
        Check(log, page.IsThisWeek && page.HasWeekMeals, "back to this week");

        _ = page.ClearWeekCommand.ExecuteAsync(null);
        await Confirm200();
        await Until(() => !page.HasWeekMeals);
        Check(log, !page.HasWeekMeals && store.Run(db => db.MealEntries.Count()) == 0, "this week cleared (asked first)");
        Same200(log, LastToast(), "4 meals off the plan", "… the toast");
        Undo200()?.ActCommand.Execute(null);
        await Until(() => page.HasWeekMeals);
        Check(log, store.Run(db => db.MealEntries.Count()) == 4 && page.Data.In(page.WeekStart).Count() == 4, "Undo: all four back");

        // ----- ways in: the calendar, the Recipe book, the palette -----
        vm.Shell.NavigateTo("Meals", new MealTarget("List"));
        await Until(() => page.IsList);
        Check(log, page.IsList, "opened at the shopping list");
        vm.Shell.NavigateTo("Meals", new MealTarget("Week", day3.AddDays(7)));
        await Until(() => !page.IsThisWeek);
        Check(log, page.IsWeek && page.WeekTitle == "Next week", "opened on another week");
        vm.Shell.NavigateTo("Meals", new MealTarget("Week", day3, lasagneMeal.Id));
        var opened = await Dialog1411<MealDialogViewModel>();
        Check(log, opened is { IsNew: false } && opened.Selected?.Id == lasagne.Id && page.IsThisWeek, "a meal from the calendar: its week, its window");
        opened?.Cancel();
        await Task.Delay(300);
        vm.Shell.NavigateTo("Meals", new MealPlanRequest(soup.Id));
        var fromBook = await Dialog1411<MealDialogViewModel>();
        Check(log, fromBook is { IsNew: true } && fromBook.Selected?.Id == soup.Id, "“Plan it” from a recipe: the window with that recipe");
        fromBook?.Cancel();
        await Task.Delay(300);
        vm.Shell.NavigateTo("Meals", "list");
        await Until(() => page.IsList);
        Check(log, page.IsList, "the palette's “Shopping list for the week's meals”");
        vm.Shell.NavigateTo("Meals", "new-meal");
        var fromPalette = await Dialog1411<MealDialogViewModel>();
        Check(log, fromPalette is { IsNew: true } && page.IsWeek, "the palette's “Plan a meal”");
        fromPalette?.Cancel();
        await Task.Delay(300);
        var palette = ActivatorUtilities.CreateInstance<CommandPaletteViewModel>(App.Services, vm.Shell, vm);
        palette.Query = "plan a meal";
        await Task.Delay(500);
        bool planFound = palette.Results.Any(r => r.Title == "Plan a meal");
        palette.Query = "basket";
        await Task.Delay(500);
        Check(log, planFound && palette.Results.Any(r => r.Title == "What the basket cost"), "the command palette knows Plan a meal and What the basket cost");

        var book = await PageAsync<RecipesViewModel>(vm, "Recipes", pancakes.Id);
        await Until(() => book.Current?.Id == pancakes.Id);
        book.PlanItCommand.Execute(null);
        var viaBook = await Dialog1411<MealDialogViewModel>();
        Check(log, viaBook is { IsNew: true } && viaBook.Selected?.Id == pancakes.Id, "the Recipe book's “Plan it in Meals…”");
        viaBook?.Cancel();
        await Task.Delay(300);

        // ----- a recipe deleted: its meals keep their name -----
        var omeletteMeal = await page.PlanDroppedAsync(omelette, page.WeekStart.AddDays(6), MealSlot.Lunch);
        await page.ToggleCookedCommand.ExecuteAsync(Cell(page, 6, MealSlot.Lunch).Meals.First(m => m.Meal.Id == omeletteMeal.Id));
        Check(log, Stored(omeletteMeal.Id).CookId != null, "the omelette planned and cooked");
        book = await PageAsync<RecipesViewModel>(vm, "Recipes", omelette.Id);
        await Until(() => book.Current?.Id == omelette.Id);
        _ = book.DeleteCommand.ExecuteAsync(book.Current);
        await Confirm200();
        await Until(() => !store.Run(db => db.Recipes.IgnoreQueryFilters().Any(r => r.Id == omelette.Id)));
        Check(log, Stored(omeletteMeal.Id) is { RecipeId: null, CookId: null, Title: "Garden omelette", IsCooked: true }, "the omelette's recipe deleted: the meal stays, under its name");
        // the Recipe book lets go of the Meals tab just after the database (a person can't click back that quickly)
        await Until(() => vm.Shell.GetPage<MealsViewModel>("Meals") == null);
        var again = await PageAsync<MealsViewModel>(vm, "Meals");
        await Until(() => again.HasWeekMeals);
        Check(log, !ReferenceEquals(again, page) && Cell(again, 6, MealSlot.Lunch).Meals.FirstOrDefault() is { HasRecipe: false, Title: "Garden omelette" },
            "… and the tab shows it so (it read everything again)");
        Capture(window, Path.Combine(dir, "meals-week-1.png"));
    }

    // ===== the basket =====

    private static async Task MealBasket200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        bool showBefore = settings.ShowPrivate;
        var tabsBefore = settings.PrivateTabs;
        int groupBefore = settings.MealBasketCategoryId;
        try
        {
            settings.ShowPrivate = true;
            await Task.Delay(300);
            await MealBasketFlow200Async(window, vm, dir, log);
        }
        finally
        {
            settings.PrivateTabs = tabsBefore;
            settings.ShowPrivate = showBefore;
            settings.MealBasketCategoryId = groupBefore;
            await Task.Delay(500);
        }
    }

    private static async Task MealBasketFlow200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        await WipeMeals200();
        var settings = Svc<SettingsService>().Current;
        var store = Svc<DataStore>();
        var ledger = Svc<Ledger>();
        var toasts = Svc<ToastService>();
        var today = DateTime.Today;
        await ledger.SeedAsync();
        var data = await ledger.LoadAsync();
        var account = data.OpenAccounts.FirstOrDefault();
        if (account == null)
        {
            account = new MoneyAccount { Name = "Everyday", Type = MoneyAccountType.Checking, Opening = 500, OpeningDate = today.AddDays(-90), IsDefault = true, SortOrder = 0, Color = "teal" };
            await ledger.SaveAsync(account);
            data = await ledger.LoadAsync();
        }
        var groceries = data.FindCategory("Groceries") ?? data.CategoriesFor(EntryDirection.Expense).First();
        // milk was bought before, at 1.29
        await ledger.AddAsync([new EntryDraft { Date = today.AddDays(-20), Amount = 1.29m, Direction = EntryDirection.Expense, CategoryId = groceries.Id, AccountId = account.Id, ItemName = "Milk" }]);
        data = await ledger.LoadAsync();
        settings.MealBasketCategoryId = 0;

        var lasagne = await MealRecipe200("Harbour lasagne", 4, Lasagne200);
        var start = MealService.WeekStart(today, settings.WeekStartsMonday);
        await Svc<MealService>().SaveAsync(new MealEntry { Date = start.AddDays(1), Slot = MealSlot.Dinner, RecipeId = lasagne.Id, Title = lasagne.Title, Servings = 4 });
        vm.Shell!.NavigateTo("Today");
        await Task.Delay(600);
        await vm.Shell.ForgetPageAsync("Meals");
        foreach (var earlier in toasts.Toasts.ToList()) earlier.Dismiss();
        var page = await PageAsync<MealsViewModel>(vm, "Meals", new MealTarget("List"));
        await Until(() => page.HasList);
        var milkRow = page.ListRows.FirstOrDefault(r => r.NameKey == "milk");
        Check(log, milkRow is { HasPrice: true } && milkRow.PriceText == Amounts.Format(1.29m, MealCurrency200()) + " last time", $"milk on the list, with what it cost last time ({milkRow?.PriceText})");
        Check(log, page.ListSummary.Contains("about", StringComparison.Ordinal), $"the list's estimate ({page.ListSummary})");
        Check(log, page.Tiles[2].Value.StartsWith("about", StringComparison.Ordinal), $"the basket tile: about so much ({page.Tiles[2].Value})");

        _ = page.BasketCommand.ExecuteAsync(null);
        var basket = await Dialog1411<BasketDialogViewModel>();
        if (basket == null) { Check(log, false, "the basket didn't open"); return; }
        Check(log, basket.HasListChips && basket.ListTitle.StartsWith("From this week's list", StringComparison.Ordinal) && (basket.Group?.Value as MoneyCategory)?.Id == groceries.Id,
            $"the basket: the week's list to click, under {groceries.Name} ({basket.ListChips.Count} lines)");
        var milkChip = basket.ListChips.FirstOrDefault(x => x.Value is MoneyItem { Name: "Milk" });
        var minceChip = basket.ListChips.FirstOrDefault(x => x.Title == "Beef mince");
        Check(log, milkChip != null && minceChip?.Value is string, "milk is a thing bought before; the mince isn't yet");
        await Task.Delay(400);
        Capture(window, Path.Combine(dir, "meals-basket-dialog.png"));
        if (milkChip == null || minceChip == null) { basket.Cancel(); return; }
        basket.PickListItemCommand.Execute(milkChip);
        Check(log, basket.Lines.Count == 1 && basket.Lines[0].Amount == 1.29m && !basket.ListChips.Contains(milkChip), "a click: milk in the basket at 1.29, its chip gone");
        int tick = basket.AmountFocusTick;
        basket.PickListItemCommand.Execute(minceChip);
        Check(log, basket.Item == "Beef mince" && basket.AmountFocusTick == tick + 1 && basket.Lines.Count == 1, "the mince: its name in the box, the cursor to its price");
        basket.AmountText = "4.50";
        basket.AddCommand.Execute(null);
        Check(log, basket.Lines.Count == 2 && !basket.ListChips.Contains(minceChip), "… added at 4.50");
        basket.Account ??= basket.Accounts.FirstOrDefault();
        basket.SaveCommand.Execute(null);
        await Until(() => page.Data.CostOf(page.CurrentWeek) != null);
        var week = page.CurrentWeek;
        var batch = week.Batches.FirstOrDefault() ?? "";
        Check(log, week.Batches.Count == 1 && page.Data.CostOf(week) == 5.79m && page.Data.BasketCount(week) == 1 && store.Run(db => db.MoneyEntries.Count(e => e.BatchId == batch)) == 2,
            $"saved in Money and kept with the week ({page.Data.CostOf(week)})");
        Same200(log, toasts.Toasts.LastOrDefault()?.Message ?? "", $"The basket is in Money · {data.Exact(5.79m)}", "the toast");
        Check(log, settings.MealBasketCategoryId == groceries.Id, "the group remembered for next time");
        Same200(log, page.Tiles[2].Value, Amounts.Format(5.79m, MealCurrency200()), "the basket tile");
        Undo200()?.ActCommand.Execute(null);
        await Until(() => page.Data.CostOf(page.CurrentWeek) == null);
        Check(log, page.Data.CostOf(page.CurrentWeek) == null && store.Run(db => db.MoneyEntries.Count(e => e.BatchId == batch)) == 0 && page.CurrentWeek.Batches.Count == 0,
            "Undo: out of Money and off the week");

        // without Money: the cost typed
        settings.PrivateTabs = string.Join(",", PrivacyState.ParseTabs(settings.PrivateTabs).Append("Money"));
        settings.ShowPrivate = false;
        await Task.Delay(500);
        _ = page.BasketCommand.ExecuteAsync(null);
        var prompt = await Dialog1411<PromptDialogViewModel>();
        Check(log, prompt != null && !Svc<DialogService>().Dialogs.OfType<BasketDialogViewModel>().Any(d => !d.IsClosing), "Money private and hidden: what it cost is asked here instead");
        if (prompt != null)
        {
            prompt.Value = "42.50";
            prompt.ConfirmCommand.Execute(null);
        }
        await Until(() => page.Data.CostOf(page.CurrentWeek) != null);
        Check(log, page.Data.CostOf(page.CurrentWeek) == 42.50m && page.CurrentWeek.Cost == 42.50m, "typed: 42.50 for the week");
        settings.ShowPrivate = true;
        await Task.Delay(500);

        // ----- the baskets -----
        await Svc<MealService>().SaveWeekAsync(new MealWeek { Start = start.AddDays(-7), Cost = 37.50m });
        await Svc<MealService>().SaveWeekAsync(new MealWeek { Start = start.AddDays(-14), Cost = 51m });
        await page.RefreshInPlaceAsync();
        page.SetSectionCommand.Execute("Baskets");
        Check(log, page.IsBaskets && page.SectionTitle == "Baskets", "the baskets");
        var currency = MealCurrency200();
        var row = page.WeekRows.FirstOrDefault(w => w.IsThisWeek);
        Check(log, row is { HasCost: true } && row.CostText == Amounts.Format(42.50m, currency) && page.WeekRows.Count == 3, $"each week's cost ({page.WeekRows.Count} weeks)");
        Check(log, page.CostPoints.Count == 12 && page.CostPoints[^1].Value == 42.5 && page.CostPoints[^2].Value == 37.5 && page.HasCostChart, "the chart: the last 12 weeks");
        Same200(log, page.BasketTiles[0].Value, Amounts.Format(42.50m + 37.50m + 51m, currency), "the last 4 weeks together");
        Same200(log, page.BasketTiles[1].Value, Amounts.Format(Math.Round((42.50m + 37.50m + 51m) / 3, 2), currency), "a week on average");
        if (row != null)
        {
            page.OpenWeekCommand.Execute(page.WeekRows.Last());
            Check(log, page.IsWeek && page.WeekStart == start.AddDays(-14) && page.WeekTitle != "Last week", "a week opened from the list");
            page.GoThisWeekCommand.Execute(null);
        }
    }

    // ===== the pictures =====

    /// <summary>A week to look at: four recipes (one Bulgarian), meals on most days, one cooked, a name alone, costs in past weeks.</summary>
    private static async Task<MealsViewModel> MealLookWeek200(MainWindowViewModel vm)
    {
        await WipeMeals200();
        var meals = Svc<MealService>();
        var lasagne = await MealRecipe200("Harbour lasagne", 4, Lasagne200, minutes: 60);
        var pancakes = await MealRecipe200("Pancake stack", 2, Pancakes200, minutes: 20);
        var soup = await MealRecipe200("Lentil soup", 2, Soup200, favorite: true, minutes: 40);
        var omelette = await MealRecipe200("Garden omelette", 1, "3 eggs\n50 g cheese\n1 handful spinach", minutes: 10);
        var bg = await MealRecipe200("Тиквена супа", 4, "1 кг тиква\n1 глава лук\n2 скилидки чесън\n500 мл зеленчуков бульон\n100 мл сметана\nсол на вкус", minutes: 45);
        var start = MealService.WeekStart(DateTime.Today, Svc<SettingsService>().Current.WeekStartsMonday);
        var plan = new List<MealEntry>
        {
            new() { Date = start, Slot = MealSlot.Lunch, RecipeId = soup.Id, Title = soup.Title, Servings = 2 },
            new() { Date = start, Slot = MealSlot.Dinner, RecipeId = omelette.Id, Title = omelette.Title, Servings = 2 },
            new() { Date = start.AddDays(1), Slot = MealSlot.Breakfast, RecipeId = pancakes.Id, Title = pancakes.Title, Servings = 2 },
            new() { Date = start.AddDays(1), Slot = MealSlot.Dinner, RecipeId = bg.Id, Title = bg.Title, Servings = 4, Note = "Take the cream out early" },
            new() { Date = start.AddDays(2), Slot = MealSlot.Dinner, RecipeId = lasagne.Id, Title = lasagne.Title, Servings = 4 },
            new() { Date = start.AddDays(3), Slot = MealSlot.Lunch, Title = "Leftovers", Servings = 2 },
            new() { Date = start.AddDays(4), Slot = MealSlot.Dinner, Title = "Pizza out", Servings = 2 },
            new() { Date = start.AddDays(5), Slot = MealSlot.Breakfast, RecipeId = pancakes.Id, Title = pancakes.Title, Servings = 4 },
            new() { Date = start.AddDays(6), Slot = MealSlot.Lunch, RecipeId = soup.Id, Title = soup.Title, Servings = 2 },
        };
        foreach (var m in plan) await meals.SaveAsync(m);
        await meals.SetCookedAsync(plan[0], true);
        await meals.SaveWeekAsync(new MealWeek { Start = start.AddDays(-7), Cost = 37.50m });
        await meals.SaveWeekAsync(new MealWeek { Start = start.AddDays(-14), Cost = 51m });
        await meals.SaveWeekAsync(new MealWeek { Start = start.AddDays(-28), Cost = 44.20m });
        vm.Shell!.NavigateTo("Today");
        await Task.Delay(600);
        await vm.Shell.ForgetPageAsync("Meals");
        var page = await PageAsync<MealsViewModel>(vm, "Meals", new MealTarget("Week", start));
        await Until(() => page.HasWeekMeals);
        return page;
    }

    private static async Task MealLook200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        bool showBefore = settings.ShowPrivate;
        var (slots, staples) = (settings.MealSlots, settings.MealStaples);
        settings.ShowPrivate = false;
        settings.MealSlots = "Breakfast,Lunch,Dinner";
        settings.MealStaples = new AppSettings().MealStaples;
        try
        {
            var page = await MealLookWeek200(vm);
            async Task Shot(string name, int wait = 700)
            {
                await Task.Delay(wait);
                Capture(window, Path.Combine(dir, name + ".png"));
            }
            async Task Open(Action go, string name)
            {
                go();
                await Shot(name);
            }
            void Cancel()
            {
                foreach (var open in Svc<DialogService>().Dialogs.ToList()) open.Cancel();
            }

            await Open(() => page.SetSectionCommand.Execute("Week"), "meals-week");
            var header = FindVisuals<Controls.HeaderBar>(window).FirstOrDefault(h => h.Name == "Header" && h.IsVisible);
            Check(log, header != null && header.ActualHeight < 70, $"the week's header on one line at 1600 px ({header?.ActualHeight:0})");
            var grid = FindVisuals<System.Windows.FrameworkElement>(window).FirstOrDefault(e => e.Name == "WeekGrid" && e.IsVisible);
            var scroller = FindVisuals<System.Windows.Controls.ScrollViewer>(window).FirstOrDefault(s => s.Name == "Scroller" && s.IsVisible);
            Check(log, grid != null && scroller != null && grid.ActualWidth <= scroller.ViewportWidth + 1, $"the week fits the page's width ({grid?.ActualWidth:0} of {scroller?.ViewportWidth:0})");
            await Open(() => page.SetSectionCommand.Execute("List"), "meals-list");
            await Open(() => page.SetSectionCommand.Execute("Baskets"), "meals-baskets");
            page.SetSectionCommand.Execute("Week");
            await Task.Delay(300);
            _ = page.PlanMealCommand.ExecuteAsync(page.Days[3].Cells.First(c => c.Slot == MealSlot.Dinner));
            await Dialog1411<MealDialogViewModel>();
            await Shot("meals-dialog");
            Cancel();
            await Task.Delay(300);

            var theme = settings.Theme;
            settings.Theme = "graphite";
            await Task.Delay(1500);
            try
            {
                await Open(() => page.SetSectionCommand.Execute("Week"), "meals-week-dark");
                await Open(() => page.SetSectionCommand.Execute("List"), "meals-list-dark");
                await Open(() => page.SetSectionCommand.Execute("Baskets"), "meals-baskets-dark");
                page.SetSectionCommand.Execute("Week");
                await Task.Delay(300);
                _ = page.EditMealCommand.ExecuteAsync(page.Days[1].Cells.First(c => c.Slot == MealSlot.Dinner).Meals.First());
                await Dialog1411<MealDialogViewModel>();
                await Shot("meals-dialog-dark");
                Cancel();
                await Task.Delay(300);
            }
            finally
            {
                settings.Theme = theme;
                await Task.Delay(1000);
            }

            // a narrow window
            window.Width = 1180;
            try
            {
                await Open(() => page.SetSectionCommand.Execute("Week"), "meals-week-narrow");
                await Open(() => page.SetSectionCommand.Execute("List"), "meals-list-narrow");
            }
            finally
            {
                window.Width = 1600;
                await Task.Delay(800);
            }
            page.SetSectionCommand.Execute("Week");
        }
        finally
        {
            settings.ShowPrivate = showBefore;
            settings.MealSlots = slots;
            settings.MealStaples = staples;
        }
        var shots = new[] { "meals-first", "meals-plan-dialog", "meals-edit-dialog", "meals-week-1", "meals-basket-dialog", "meals-week", "meals-list", "meals-baskets", "meals-dialog",
            "meals-week-dark", "meals-list-dark", "meals-baskets-dark", "meals-dialog-dark", "meals-week-narrow", "meals-list-narrow" };
        var missing = shots.Where(n => !File.Exists(Path.Combine(dir, n + ".png"))).ToList();
        Check(log, missing.Count == 0, $"pictures taken{(missing.Count > 0 ? "; missing: " + string.Join(", ", missing) : "")}");
    }
}
#endif
