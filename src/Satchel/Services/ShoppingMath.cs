using System.Globalization;
using System.Text.RegularExpressions;
using Satchel.Models;

namespace Satchel.Services;

/// <summary>A meal a list line is for: "Lasagne" on Wednesday.</summary>
public sealed record ShoppingSource(string Meal, DateTime Day);

/// <summary>An ingredient line of a planned recipe, and how much of the recipe is cooked (servings wanted ÷ the recipe's).</summary>
public sealed record ShoppingNeed(string Line, double Factor, ShoppingSource Source);

/// <summary>A line of a week's shopping list (2.0.0 Meals): the same ingredient from every meal, added up.</summary>
public sealed class ShoppingLine
{
    /// <summary>What ticks are kept by: the ingredient and how it's measured ("onion|count").</summary>
    public required string Key { get; init; }
    /// <summary>The ingredient ("onion", "брашно").</summary>
    public required string NameKey { get; init; }
    /// <summary>"3 onions", "1.2 kg flour", "2 cloves garlic", "salt".</summary>
    public required string Text { get; init; }
    /// <summary>What it is, without the amount ("onions"): for Money's basket.</summary>
    public required string Name { get; init; }
    public required string Aisle { get; init; }
    public bool HasAmount { get; init; }
    public IReadOnlyList<ShoppingSource> Sources { get; init; } = [];

    /// <summary>"Lasagne · Wed, Pancakes · Tue and Sat".</summary>
    public string ForText => string.Join(", ", Sources.GroupBy(s => s.Meal).Select(g => g.Key + " · " + Days(g.Select(s => s.Day.Date).Distinct().OrderBy(d => d).ToList())));

    private static string Days(List<DateTime> days)
    {
        var names = days.Select(d => d.ToString("ddd", CultureInfo.CurrentCulture)).ToList();
        return names.Count == 1 ? names[0] : string.Join(", ", names.Take(names.Count - 1)) + " and " + names[^1];
    }
}

/// <summary>
/// The shopping list of a week of meals (2.0.0): every planned recipe's ingredients, scaled to the servings, added up by
/// ingredient and unit (grams with kilos, millilitres with spoons and cups; cloves, cans and the like on their own), sorted
/// into aisles. Works with English and Bulgarian recipes.
/// </summary>
public static class ShoppingMath
{
    public const string Produce = "Fruit & vegetables";
    public const string Meat = "Meat & fish";
    public const string Dairy = "Dairy & eggs";
    public const string Bakery = "Bread & bakery";
    public const string Cupboard = "Cupboard";
    public const string Frozen = "Frozen";
    public const string Drinks = "Drinks";
    public const string Other = "Other";

    /// <summary>The aisles, in the order a shop usually has them.</summary>
    public static IReadOnlyList<string> Aisles { get; } = [Produce, Bakery, Meat, Dairy, Cupboard, Frozen, Drinks, Other];

    /// <summary>Adds the needs up into list lines. <paramref name="aisles"/>: your own aisle per ingredient (learned when you move a line).</summary>
    public static List<ShoppingLine> Build(IEnumerable<ShoppingNeed> needs, IReadOnlyDictionary<string, string>? aisles = null)
    {
        var read = needs.Select(n => (Need: n, Parts: RecipeMath.ReadIngredient(n.Line))).Where(x => x.Parts.Key.Length > 0).ToList();
        // groups by ingredient and how it's measured, in the order they first appear
        var groups = new List<(string Key, string NameKey, AmountFamily Family, string Own, List<(ShoppingNeed Need, IngredientParts Parts)> Items)>();
        var bare = new List<(ShoppingNeed Need, IngredientParts Parts)>();
        foreach (var x in read)
        {
            if (x.Parts.Family == AmountFamily.None) { bare.Add(x); continue; }
            string own = x.Parts.Family == AmountFamily.Own ? x.Parts.Unit!.Canonical : "";
            string key = x.Parts.Key + "|" + (own.Length > 0 ? "own:" + own : x.Parts.Family.ToString().ToLowerInvariant());
            var found = groups.FirstOrDefault(o => o.Key == key);
            if (found.Items == null) groups.Add((key, x.Parts.Key, x.Parts.Family, own, [x]));
            else found.Items.Add(x);
        }
        // "salt to taste" beside "1 tsp salt": the same line, one more meal it's for
        foreach (var x in bare)
        {
            var counted = groups.FirstOrDefault(o => o.NameKey == x.Parts.Key && o.Family != AmountFamily.None);
            if (counted.Items != null) counted.Items.Add(x);
            else
            {
                var bareGroup = groups.FirstOrDefault(o => o.Key == x.Parts.Key + "|none");
                if (bareGroup.Items == null) groups.Add((x.Parts.Key + "|none", x.Parts.Key, AmountFamily.None, "", [x]));
                else bareGroup.Items.Add(x);
            }
        }

        var lines = new List<ShoppingLine>();
        foreach (var g in groups)
        {
            var counted = g.Items.Where(i => i.Parts.Amount != null).ToList();
            string name = g.Items.Select(i => i.Parts.Name).OrderBy(n => n.Length).First();
            string text;
            if (g.Family == AmountFamily.None || counted.Count == 0) text = Capital(name);
            else
            {
                double total = counted.Sum(i => i.Parts.Base!.Value * i.Need.Factor);
                // things bought whole (onions, eggs, cans, cloves) round up: 1½ onions is 2 at the shop
                if (g.Family is AmountFamily.Count or AmountFamily.Own) total = Math.Max(1, Math.Ceiling(total - 0.01));
                text = g.Family switch
                {
                    AmountFamily.Mass or AmountFamily.Volume => Measured(total, counted.Select(i => i.Parts.Unit!).ToList()) + " " + name,
                    AmountFamily.Own => Own(total, counted[0].Parts.Unit!) + " " + name,
                    _ => RecipeMath.FormatAmount(total, "") + RecipeMath.InflectNoun(" " + name, total > 1.0001),
                };
            }
            var sources = g.Items.Select(i => i.Need.Source).Distinct().OrderBy(s => s.Day).ToList();
            lines.Add(new ShoppingLine
            {
                Key = g.Key,
                NameKey = g.NameKey,
                Text = text,
                Name = g.Family == AmountFamily.Count ? RecipeMath.InflectNoun(" " + name, true).Trim() : name,
                Aisle = aisles != null && aisles.TryGetValue(g.NameKey, out var mine) && Aisles.Contains(mine) ? mine : AisleOf(g.NameKey, name, g.Items.Select(i => i.Need.Line)),
                HasAmount = counted.Count > 0,
                Sources = sources,
            });
        }
        return lines.OrderBy(l => Aisles.ToList().IndexOf(l.Aisle)).ThenBy(l => l.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private static string Capital(string s) => s.Length == 0 ? s : char.ToUpper(s[0], CultureInfo.CurrentCulture) + s[1..];

    /// <summary>
    /// Weight or volume: in the unit every line used ("3 tbsp"), else in grams/kilos or millilitres/litres (from a thousand grams
    /// or millilitres up, in kilos or litres either way: "1.15 l", not "1150 ml").
    /// </summary>
    private static string Measured(double total, List<AmountUnit> units)
    {
        var first = units[0];
        bool big = first.Canonical is "g" or "ml" && total >= 1000;
        if (!big && units.All(u => u.Canonical == first.Canonical && u.Bulgarian == first.Bulgarian))
        {
            double v = total / first.Size;
            return RecipeMath.FormatAmount(v, first.Canonical) + " " + first.Form(v > 1.0001);
        }
        bool bg = first.Bulgarian;
        if (first.Family == AmountFamily.Mass)
            return total >= 1000 ? RecipeMath.FormatAmount(total / 1000, "kg") + (bg ? " кг" : " kg") : RecipeMath.FormatAmount(total, "g") + (bg ? " г" : " g");
        return total >= 1000 ? RecipeMath.FormatAmount(total / 1000, "l") + (bg ? " л" : " l") : RecipeMath.FormatAmount(total, "ml") + (bg ? " мл" : " ml");
    }

    private static string Own(double total, AmountUnit unit) => RecipeMath.FormatAmount(total, "") + " " + unit.Form(total > 1.0001);

    // ----- aisles -----

    private static readonly (string Aisle, string[] Words)[] Phrases =
    [
        (Cupboard, ["tomato paste", "tomato puree", "tomato purée", "passata", "coconut milk", "peanut butter", "soy sauce", "olive oil", "sunflower oil", "vegetable oil",
            "black pepper", "chilli flake", "chili flake", "baking powder", "baking soda", "stock cube", "breadcrumb", "corn flour", "cornflour",
            "chicken stock", "beef stock", "vegetable stock", "fish sauce", "oyster sauce", "worcestershire", "canned", "tinned",
            "пилешки бульон", "зеленчуков бульон",
            "доматено пюре", "кокосово мляко", "фъстъчено масло", "соев сос", "маслиново масло", "слънчогледово масло", "черен пипер", "червен пипер",
            "бакпулвер", "сода за хляб", "бульон", "галета", "царевично нишесте"]),
        (Frozen, ["ice cream", "сладолед"]),
        (Drinks, ["orange juice", "apple juice", "tomato juice", "fruit juice", "sparkling water", "mineral water", "портокалов сок", "ябълков сок",
            "минерална вода", "газирана вода"]),
        // not food: a line of your own ("kitchen roll" isn't bread)
        (Other, ["kitchen roll", "kitchen paper", "toilet roll", "toilet paper", "paper towel", "tissues", "napkins", "foil", "cling film", "baking paper",
            "bin bag", "washing-up", "washing up", "dish soap", "dishwasher", "detergent", "soap", "shampoo", "toothpaste", "battery", "batteries",
            "кухненска ролка", "кухненски ролки", "тоалетна хартия", "салфетки", "фолио", "торби за боклук", "препарат", "сапун", "шампоан", "паста за зъби",
            "гъба за съдове", "батерии"]),
    ];

    private static readonly (string Aisle, string[] Words)[] English =
    [
        (Meat, ["chicken", "beef", "pork", "lamb", "mince", "steak", "bacon", "ham", "sausage", "salami", "turkey", "duck", "veal", "fish", "salmon", "tuna",
            "cod", "prawn", "shrimp", "mussel", "squid", "anchovy", "trout", "mackerel", "chorizo", "prosciutto", "meat", "fillet"]),
        (Dairy, ["milk", "butter", "cheese", "cream", "yogurt", "yoghurt", "egg", "feta", "mozzarella", "parmesan", "cheddar", "ricotta", "mascarpone",
            "crème fraîche", "creme fraiche", "kefir", "buttermilk", "ghee", "halloumi"]),
        (Produce, ["onion", "garlic", "tomato", "potato", "carrot", "celery", "bell pepper", "red pepper", "green pepper", "yellow pepper", "cucumber",
            "lettuce", "spinach", "kale", "cabbage", "broccoli", "cauliflower", "courgette", "zucchini", "aubergine", "eggplant", "mushroom", "leek",
            "spring onion", "scallion", "shallot", "chilli", "chili", "ginger", "lemon", "lime", "orange", "apple", "pear", "banana", "berry", "strawberry",
            "blueberry", "raspberry", "grape", "avocado", "mango", "pineapple", "peach", "plum", "cherry", "melon", "watermelon", "pumpkin", "squash",
            "sweet potato", "beetroot", "beet", "radish", "parsley", "basil", "coriander", "cilantro", "dill", "mint", "rosemary", "thyme", "chive",
            "rocket", "arugula", "salad", "asparagus", "fennel", "herb", "fruit", "vegetable"]),
        (Bakery, ["bread", "baguette", "roll", "bun", "pita", "tortilla", "wrap", "croissant", "pastry", "loaf", "sponge cake"]),
        (Cupboard, ["flour", "sugar", "salt", "oil", "vinegar", "rice", "pasta", "spaghetti", "penne", "noodle", "lentil", "chickpea", "bean", "stock",
            "broth", "bouillon", "honey", "jam", "sauce", "ketchup", "mustard", "mayonnaise", "spice", "paprika", "cumin", "cinnamon", "nutmeg",
            "oregano", "yeast", "vanilla", "cocoa", "chocolate", "nut", "almond", "walnut", "hazelnut", "peanut", "raisin", "oat", "cereal",
            "couscous", "quinoa", "bulgur", "sesame", "seed", "gelatine", "gelatin", "olive", "caper", "tin", "can", "lasagne", "lasagna", "macaroni",
            "fusilli", "tagliatelle", "linguine", "rigatoni", "farfalle", "sweetcorn", "biscuit", "cracker", "sponge finger", "ladyfinger", "savoiardi"]),
        (Drinks, ["juice", "wine", "beer", "coffee", "tea", "soda", "lemonade", "water"]),
    ];

    /// <summary>Bulgarian stems (a word starting with one counts: "домат" is in "домати").</summary>
    private static readonly (string Aisle, string[] Stems)[] Bulgarian =
    [
        (Meat, ["пиле", "пилешк", "телешк", "свинск", "агнешк", "кайма", "месо", "бекон", "шунка", "наденица", "салам", "луканка", "пуйк", "патиц",
            "риба", "сьомга", "скумрия", "пъстърва", "скариди", "миди", "калмар", "филе", "тон"]),
        (Dairy, ["мляко", "масло", "сирене", "кашкавал", "сметана", "яйц", "извара", "моцарела", "пармезан", "айран", "крема"]),
        (Produce, ["лук", "чесън", "домат", "картоф", "морков", "целина", "чушк", "краставиц", "марул", "салат", "спанак", "зеле", "броколи",
            "карфиол", "тиквичк", "патладжан", "гъб", "праз", "лимон", "лайм", "портокал", "ябълк", "круш", "банан", "ягод", "боровинк", "малин",
            "грозде", "авокадо", "манго", "ананас", "праскова", "праскови", "слив", "череш", "пъпеш", "диня", "тиква", "цвекло", "репичк",
            "магданоз", "копър", "босилек", "джоджен", "мента", "кориандър", "рукола", "аспержи", "джинджифил", "зеленчу", "плод"]),
        (Bakery, ["хляб", "питка", "франзела", "кифл", "тортила", "кори", "тесто"]),
        (Cupboard, ["брашно", "захар", "сол", "олио", "зехтин", "оцет", "ориз", "паста", "спагети", "макарони", "лазаня", "фиде", "леща", "нахут", "боб",
            "мед", "сладко", "сос", "кетчуп", "горчица", "майонеза", "подправк", "кимион", "канела", "орехче", "риган", "мая", "ванили", "какао",
            "шоколад", "ядк", "бадем", "орех", "лешник", "фъстък", "стафид", "овесен", "кус-кус", "киноа", "булгур", "сусам", "семена", "желатин",
            "маслин", "консерв"]),
        (Frozen, ["замразен"]),
        (Drinks, ["сок", "вино", "бира", "кафе", "чай", "газирана", "вода"]),
    ];

    // a tin or a jar: "1 x 400 g tin chopped tomatoes" is in the cupboard, not with the fresh ones
    private static readonly Regex Canned = new(@"(?<!\p{L})(?:tins?|cans?|canned|tinned|jars?|консерв\p{L}*|буркан\p{L}*)(?!\p{L})", RegexOptions.IgnoreCase);

    /// <summary>
    /// The aisle an ingredient is usually in (a guess from its name; "Other" when there's none). <paramref name="lines"/>: the
    /// recipe lines it comes from — tinned or jarred, it's in the cupboard.
    /// </summary>
    public static string AisleOf(string key, string name = "", IEnumerable<string>? lines = null)
    {
        var aisle = AisleByName(key, name);
        return aisle is Produce or Meat or Dairy or Other && lines != null && lines.Any(l => Canned.IsMatch(l)) ? Cupboard : aisle;
    }

    private static string AisleByName(string key, string name)
    {
        var text = (key + " " + name.ToLowerInvariant()).Trim();
        if (Regex.IsMatch(name, @"\bfrozen\b|замразен", RegexOptions.IgnoreCase)) return Frozen;
        foreach (var (aisle, words) in Phrases)
            if (words.Any(w => text.Contains(w, StringComparison.OrdinalIgnoreCase))) return aisle;
        var tokens = Regex.Split(key, @"[\s,]+").Where(t => t.Length > 0).ToList();
        foreach (var (aisle, words) in English)
            if (words.Any(w => w.Contains(' ') ? key.Contains(w, StringComparison.OrdinalIgnoreCase) : tokens.Contains(w, StringComparer.OrdinalIgnoreCase)
                                                || tokens.Contains(RecipeMath.Inflect(w, true), StringComparer.OrdinalIgnoreCase)))
                return aisle;
        foreach (var (aisle, stems) in Bulgarian)
            if (tokens.Any(t => stems.Any(s => t.StartsWith(s, StringComparison.OrdinalIgnoreCase)))) return aisle;
        return Other;
    }

    // ----- prices from Money -----

    /// <summary>
    /// The thing you buy in Money that an ingredient is most likely ("milk" → "Milk 1l", not "Oat milk"): the same name first,
    /// then a name that starts with it, then one with it inside; of those, the one bought most often.
    /// </summary>
    public static MoneyItem? MatchItem(string nameKey, IEnumerable<MoneyItem> items)
    {
        if (nameKey.Length < 2) return null;
        var word = @"(?<!\p{L})" + Regex.Escape(nameKey) + @"(?!\p{L})";
        var starts = new Regex("^" + word, RegexOptions.IgnoreCase);
        var within = new Regex(word, RegexOptions.IgnoreCase);
        MoneyItem? best = null;
        int bestScore = 0;
        foreach (var i in items)
        {
            if (i.IsArchived || string.IsNullOrWhiteSpace(i.Name)) continue;
            var key = RecipeMath.IngredientKey(i.Name);
            // "Onions 1kg" is onions too: its English words in the singular
            var loose = string.Join(' ', Regex.Split(i.Name.Trim().ToLowerInvariant(), @"[\s,]+")
                .Select(w => w.Length > 0 && w.All(c => c is >= 'a' and <= 'z') ? RecipeMath.Inflect(w, false) : w));
            int score = key == nameKey ? 3 : starts.IsMatch(key) || starts.IsMatch(loose) ? 2 : within.IsMatch(key) || within.IsMatch(loose) ? 1 : 0;
            if (score == 0) continue;
            if (score > bestScore || score == bestScore && best != null && i.UseCount > best.UseCount)
            {
                best = i;
                bestScore = score;
            }
        }
        return best;
    }
}
