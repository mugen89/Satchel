using System.Globalization;
using System.Text.RegularExpressions;

namespace Satchel.Services;

/// <summary>What an amount is measured in, for adding lines up: weight, volume, a count, or a unit of its own (cloves, cans).</summary>
public enum AmountFamily { None, Mass, Volume, Count, Own }

/// <summary>A unit as written ("tbsp", "ч.л."): what it is, how big (grams or millilitres), and its two forms.</summary>
public sealed record AmountUnit(string Canonical, AmountFamily Family, double Size, bool Bulgarian, string One, string Many)
{
    public string Form(bool many) => many ? Many : One;
}

/// <summary>
/// An ingredient line read into its parts (2.0.0 Meals): "2 large onions, chopped" is 2 of "large onions" (with "chopped"),
/// "500 г брашно" is 500 g of "брашно". <see cref="Key"/> is the name to add lines up by ("onion", "брашно").
/// </summary>
public sealed record IngredientParts(double? Amount, AmountUnit? Unit, string Name, string Note, string Key)
{
    public AmountFamily Family => Amount == null ? AmountFamily.None : Unit?.Family ?? AmountFamily.Count;
    /// <summary>The amount in grams, millilitres or pieces (a unit of its own: in that unit).</summary>
    public double? Base => Amount is { } a ? a * (Unit is { Family: AmountFamily.Mass or AmountFamily.Volume } u ? u.Size : 1) : null;
}

public static partial class RecipeMath
{
    private static readonly AmountUnit G = new("g", AmountFamily.Mass, 1, false, "g", "g");
    private static readonly AmountUnit Kg = new("kg", AmountFamily.Mass, 1000, false, "kg", "kg");
    private static readonly AmountUnit Ml = new("ml", AmountFamily.Volume, 1, false, "ml", "ml");
    private static readonly AmountUnit L = new("l", AmountFamily.Volume, 1000, false, "l", "l");
    private static readonly AmountUnit Vague1 = new("", AmountFamily.None, 0, false, "", "");

    /// <summary>Units by how they're written (longest first when read), English and Bulgarian.</summary>
    private static readonly (string Written, AmountUnit Unit)[] ShopUnits = BuildUnits();

    private static (string, AmountUnit)[] BuildUnits()
    {
        var list = new List<(string, AmountUnit)>();
        void Add(AmountUnit unit, params string[] written)
        {
            foreach (var w in written) list.Add((w, unit));
        }
        // weight
        Add(G, "g", "gr", "gram", "grams", "gramme", "grammes");
        Add(Kg, "kg", "kilo", "kilos", "kilogram", "kilograms");
        Add(new("mg", AmountFamily.Mass, 0.001, false, "mg", "mg"), "mg");
        Add(new("oz", AmountFamily.Mass, 28.35, false, "oz", "oz"), "oz", "ounce", "ounces");
        Add(new("lb", AmountFamily.Mass, 453.6, false, "lb", "lb"), "lb", "lbs", "pound", "pounds");
        Add(new("g", AmountFamily.Mass, 1, true, "г", "г"), "г", "гр", "гр.", "грам", "грама");
        Add(new("kg", AmountFamily.Mass, 1000, true, "кг", "кг"), "кг", "кг.", "килограм", "килограма");
        Add(new("mg", AmountFamily.Mass, 0.001, true, "мг", "мг"), "мг");
        // volume
        Add(Ml, "ml", "milliliter", "milliliters", "millilitre", "millilitres");
        Add(L, "l", "liter", "liters", "litre", "litres");
        Add(new("dl", AmountFamily.Volume, 100, false, "dl", "dl"), "dl");
        Add(new("cl", AmountFamily.Volume, 10, false, "cl", "cl"), "cl");
        Add(new("tsp", AmountFamily.Volume, 5, false, "tsp", "tsp"), "tsp", "tsp.", "teaspoon", "teaspoons");
        Add(new("tbsp", AmountFamily.Volume, 15, false, "tbsp", "tbsp"), "tbsp", "tbsp.", "tbs", "tablespoon", "tablespoons");
        Add(new("cup", AmountFamily.Volume, 240, false, "cup", "cups"), "cup", "cups");
        Add(new("pint", AmountFamily.Volume, 473, false, "pint", "pints"), "pint", "pints");
        Add(new("quart", AmountFamily.Volume, 946, false, "quart", "quarts"), "quart", "quarts");
        Add(new("gallon", AmountFamily.Volume, 3785, false, "gallon", "gallons"), "gallon", "gallons");
        Add(new("fl oz", AmountFamily.Volume, 29.6, false, "fl oz", "fl oz"), "fl oz", "fl. oz", "fl.oz", "floz");
        Add(new("ml", AmountFamily.Volume, 1, true, "мл", "мл"), "мл", "мл.", "милилитър", "милилитра");
        Add(new("l", AmountFamily.Volume, 1000, true, "л", "л"), "л", "л.", "литър", "литра");
        Add(new("dl", AmountFamily.Volume, 100, true, "дл", "дл"), "дл");
        Add(new("tsp", AmountFamily.Volume, 5, true, "ч.л.", "ч.л."), "ч.л.", "ч. л.", "ч.л", "чл", "ч.лж.", "чаена лъжичка", "чаени лъжички");
        Add(new("tbsp", AmountFamily.Volume, 15, true, "с.л.", "с.л."), "с.л.", "с. л.", "с.л", "сл", "с.лж.", "супена лъжица", "супени лъжици");
        Add(new("к.л.", AmountFamily.Volume, 2.5, true, "к.л.", "к.л."), "к.л.", "к. л.", "кафена лъжичка", "кафени лъжички");
        Add(new("ч.ч.", AmountFamily.Volume, 240, true, "ч.ч.", "ч.ч."), "ч.ч.", "ч. ч.", "чаена чаша", "чаени чаши");
        // counted, in a unit of their own
        Add(new("clove", AmountFamily.Own, 1, false, "clove", "cloves"), "clove", "cloves");
        Add(new("can", AmountFamily.Own, 1, false, "can", "cans"), "can", "cans", "tin", "tins");
        Add(new("slice", AmountFamily.Own, 1, false, "slice", "slices"), "slice", "slices");
        Add(new("piece", AmountFamily.Own, 1, false, "piece", "pieces"), "piece", "pieces");
        Add(new("bunch", AmountFamily.Own, 1, false, "bunch", "bunches"), "bunch", "bunches");
        Add(new("sprig", AmountFamily.Own, 1, false, "sprig", "sprigs"), "sprig", "sprigs");
        Add(new("stick", AmountFamily.Own, 1, false, "stick", "sticks"), "stick", "sticks");
        Add(new("head", AmountFamily.Own, 1, false, "head", "heads"), "head", "heads");
        Add(new("jar", AmountFamily.Own, 1, false, "jar", "jars"), "jar", "jars");
        Add(new("packet", AmountFamily.Own, 1, false, "packet", "packets"), "packet", "packets", "pack", "packs", "pkg");
        Add(new("bag", AmountFamily.Own, 1, false, "bag", "bags"), "bag", "bags");
        Add(new("bottle", AmountFamily.Own, 1, false, "bottle", "bottles"), "bottle", "bottles");
        Add(new("clove", AmountFamily.Own, 1, true, "скилидка", "скилидки"), "скилидка", "скилидки");
        Add(new("head", AmountFamily.Own, 1, true, "глава", "глави"), "глава", "глави");
        Add(new("bunch", AmountFamily.Own, 1, true, "връзка", "връзки"), "връзка", "връзки");
        Add(new("sprig", AmountFamily.Own, 1, true, "стрък", "стръка"), "стрък", "стръка", "стръкчета");
        Add(new("packet", AmountFamily.Own, 1, true, "пакет", "пакета"), "пакет", "пакета", "пакетче", "пакетчета");
        Add(new("can", AmountFamily.Own, 1, true, "кутия", "кутии"), "кутия", "кутии", "консерва", "консерви", "кенче");
        Add(new("slice", AmountFamily.Own, 1, true, "филия", "филии"), "филия", "филии");
        Add(new("piece", AmountFamily.Own, 1, true, "парче", "парчета"), "парче", "парчета");
        Add(new("jar", AmountFamily.Own, 1, true, "буркан", "буркана"), "буркан", "буркана");
        // a count said as a unit ("2 бр. яйца" = 2 eggs)
        var count = new AmountUnit("", AmountFamily.Count, 1, true, "", "");
        Add(count, "бр.", "бр", "броя", "брой");
        // vague: kept, but not counted ("a pinch", "една щипка")
        Add(Vague1, "pinch", "pinches", "dash", "dashes", "handful", "handfuls", "splash", "щипка", "щипки", "шепа", "шепи");
        return list.OrderByDescending(x => x.Item1.Length).ToArray();
    }

    [GeneratedRegex(@"^(?<w>един|една|едно|два|две|три|четири|пет|шест|седем|осем|девет|десет|половин|половинка)\s+(?=\S)", RegexOptions.IgnoreCase)]
    private static partial Regex BgWordAmountRegex();

    private static double? BgWordValue(string word) => word.ToLowerInvariant() switch
    {
        "един" or "една" or "едно" => 1, "два" or "две" => 2, "три" => 3, "четири" => 4, "пет" => 5, "шест" => 6,
        "седем" => 7, "осем" => 8, "девет" => 9, "десет" => 10, "половин" or "половинка" => 0.5,
        _ => null
    };

    [GeneratedRegex(@"^\s*(?:x|×)\s*", RegexOptions.IgnoreCase)]
    private static partial Regex TimesRegex();

    [GeneratedRegex(@"^\s*(?:[-*•–]\s+)")]
    private static partial Regex BulletRegex();

    // where the name stops and the how-to starts: ", chopped", "(about 2)", " for the sauce", " to taste", " or butter"
    [GeneratedRegex(@"\s*(?:[,(;]|\s[-–—]\s|\s(?:for|to taste|or|optional|за|по вкус|на вкус|или|по желание)(?=\s|$)).*$", RegexOptions.IgnoreCase)]
    private static partial Regex NoteRegex();

    [GeneratedRegex(@"\([^)]*\)")]
    private static partial Regex BracketsRegex();

    [GeneratedRegex(@"^(?:of|от)\s+", RegexOptions.IgnoreCase)]
    private static partial Regex OfRegex();

    [GeneratedRegex(@"^(?:cans?|tins?|jars?|packets?|packs?|bags?|bottles?|кутия|кутии|консерва|консерви|буркан|буркана|пакет|пакета)(?:\s+(?:of|от))?\s+", RegexOptions.IgnoreCase)]
    private static partial Regex ContainerRegex();

    /// <summary>Words left out when lines are added up: "2 large onions" and "1 onion" are both onions.</summary>
    private static readonly HashSet<string> KeyFillers = new(StringComparer.OrdinalIgnoreCase)
    {
        "large", "small", "medium", "big", "fresh", "freshly", "ripe", "whole", "chopped", "diced", "sliced", "minced", "grated", "crushed", "finely",
        "roughly", "thinly", "coarsely", "ground", "peeled", "boneless", "skinless", "extra", "virgin", "organic", "free-range", "plain", "good",
        "quality", "cold", "warm", "softened", "melted", "beaten", "frozen", "dried", "cooked", "raw", "lean",
        "голям", "голяма", "голямо", "големи", "малък", "малка", "малко", "малки", "среден", "средна", "средно", "средни", "пресен", "прясна",
        "прясно", "пресни", "нарязан", "нарязана", "нарязано", "нарязани", "ситно", "едро", "настърган", "настъргана", "настъргано", "настъргани",
        "счукан", "счукана", "счукани", "смлян", "смляна", "смляно", "смлени", "обелен", "обелена", "обелено", "обелени", "зрял", "зряла", "зрели",
        "замразен", "замразена", "замразено", "замразени", "охладен", "охладена", "разтопен", "разтопено", "разтопена", "разбит", "разбити",
        "сушен", "сушена", "сушени", "варен", "варена", "варени",
    };

    /// <summary>The unit written at the start of <paramref name="rest"/> (and how long it is), or null.</summary>
    private static (AmountUnit Unit, int Length)? UnitAt(string rest)
    {
        foreach (var (written, unit) in ShopUnits)
        {
            if (!rest.StartsWith(written, StringComparison.OrdinalIgnoreCase)) continue;
            int end = written.Length;
            if (end < rest.Length && char.IsLetter(rest[end])) continue;
            // a full stop after an abbreviation goes with it ("tsp." "кг.")
            if (end < rest.Length && rest[end] == '.' && !written.EndsWith('.')) end++;
            return (unit, end);
        }
        return null;
    }

    /// <summary>
    /// Reads an ingredient line: the amount (a range counts its upper end), the unit (English or Bulgarian), the name and the
    /// how-to after it. "2 x 400 g tins of tomatoes" is 800 g of tomatoes. A vague amount ("a pinch of salt") counts as none.
    /// </summary>
    public static IngredientParts ReadIngredient(string line)
    {
        var text = BulletRegex().Replace(line.Trim(), "");
        double? amount = null;
        AmountUnit? unit = null;
        string rest = text;
        var m = AmountRegex().Match(text);
        if (m.Success)
        {
            var b = m.Groups["b"].Success ? ParseNumber(m.Groups["b"].Value) : null;
            amount = b ?? ParseNumber(m.Groups["a"].Value);
            rest = text[m.Length..];
        }
        else if (WordAmountRegex().Match(text) is { Success: true } w)
        {
            // "a pinch of salt", "a good pinch of salt": vague, so no amount
            var after = text[w.Length..].TrimStart();
            var first = FirstWord(after);
            string? vagueRest = null;
            if (Vague.Contains(first)) vagueRest = after[first.Length..];
            else if (first.Length > 0 && FirstWord(after[first.Length..]) is { Length: > 0 } second && Vague.Contains(second))
                vagueRest = after[first.Length..].TrimStart()[second.Length..];
            if (vagueRest != null) return Finish(null, null, OfRegex().Replace(vagueRest.TrimStart(), ""));
            amount = WordValue(w.Groups["w"].Value);
            rest = after;
        }
        else if (BgWordAmountRegex().Match(text) is { Success: true } bw)
        {
            amount = BgWordValue(bw.Groups["w"].Value);
            rest = text[bw.Length..];
        }
        if (amount == null) return Finish(null, null, rest);

        rest = rest.TrimStart();
        // "1 (400 g) can of chickpeas", "2 (5 oz) salmon fillets": the brackets are an aside, what's bought comes after them
        string lead = "";
        if (LeadBracketRegex().Match(rest) is { Success: true } lb)
        {
            lead = lb.Value.Trim();
            rest = rest[lb.Length..].TrimStart();
        }
        string WithLead(string r) => lead.Length > 0 ? r + " " + lead : r;

        // "2 x 400 g …", "1 400 g can of …": the second amount is the size of each
        bool times = TimesRegex().Match(rest) is { Success: true, Length: > 0 } t && char.IsDigit(rest[t.Length..].TrimStart().FirstOrDefault());
        if (times) rest = TimesRegex().Replace(rest, "");
        if ((times || char.IsDigit(rest.FirstOrDefault())) && AmountRegex().Match(rest) is { Success: true } size && ParseNumber(size.Groups["a"].Value) is { } each)
        {
            var afterSize = rest[size.Length..].TrimStart();
            if (UnitAt(afterSize) is { } su && su.Unit.Family is AmountFamily.Mass or AmountFamily.Volume)
            {
                amount *= each;
                unit = su.Unit;
                rest = ContainerRegex().Replace(OfRegex().Replace(afterSize[su.Length..].TrimStart(), ""), "");
                return Finish(amount, unit, WithLead(rest));
            }
        }
        if (UnitAt(rest) is { } u)
        {
            unit = u.Unit;
            rest = rest[u.Length..].TrimStart();
            if (unit.Family == AmountFamily.None) return Finish(null, null, WithLead(OfRegex().Replace(rest, "")));
            if (unit.Family == AmountFamily.Count) unit = null;
            else if (unit.Family is AmountFamily.Mass or AmountFamily.Volume) rest = ContainerRegex().Replace(OfRegex().Replace(rest, ""), "");
            else rest = OfRegex().Replace(rest, "");
        }
        return Finish(amount, unit, WithLead(rest));
    }

    [GeneratedRegex(@"^\([^)]*\)\s*")]
    private static partial Regex LeadBracketRegex();

    private static IngredientParts Finish(double? amount, AmountUnit? unit, string rest)
    {
        // "(240 ml) milk", "milk (whole)": the brackets are an aside
        var aside = string.Join(" ", BracketsRegex().Matches(rest).Select(b => b.Value.Trim('(', ')').Trim()));
        rest = Regex.Replace(BracketsRegex().Replace(rest, " "), @"\s{2,}", " ").Trim();
        var note = NoteRegex().Match(rest);
        string name = (note.Success ? rest[..note.Index] : rest).Trim().TrimEnd('.', ':').Trim();
        string how = note.Success ? note.Value.Trim().TrimStart(',', ';', '-', '–', '—').Trim() : "";
        if (aside.Length > 0) how = how.Length > 0 ? how + " · " + aside : aside;
        if (name.Length == 0) { name = rest.Trim(); how = aside; }
        return new IngredientParts(amount, unit, name, how, IngredientKey(name));
    }

    /// <summary>The name to add lines up by: lower case, without "large", "fresh", "chopped"…, an English last word in the singular.</summary>
    public static string IngredientKey(string name)
    {
        var words = Regex.Split(name.ToLowerInvariant(), @"[\s,]+").Where(w => w.Length > 0).ToList();
        var kept = words.Where(w => !KeyFillers.Contains(w)).ToList();
        if (kept.Count == 0) kept = words;
        if (kept.Count > 0 && kept[^1].All(c => c is >= 'a' and <= 'z')) kept[^1] = Inflect(kept[^1], plural: false);
        return string.Join(' ', kept);
    }
}
