using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Satchel.Services;

/// <summary>An ingredient or step line: a heading ("## For the sauce") or an item.</summary>
public sealed record RecipeLine(string Text, bool IsHeading);

/// <summary>A cooking time found in a step ("bake for 25 minutes"): what it says and how long (the shorter end of a range).</summary>
public sealed record StepTimer(string Text, int Seconds);

/// <summary>
/// Reading amounts out of ingredient lines and scaling them ("1 1/2 cups flour" × 2 → "3 cups flour"), converting between
/// metric and US units, and finding times in steps for one-click timers.
/// </summary>
public static partial class RecipeMath
{
    public static string Minutes(int minutes)
    {
        if (minutes <= 0) return "";
        if (minutes < 60) return $"{minutes} min";
        int h = minutes / 60, m = minutes % 60;
        return m == 0 ? $"{h} h" : $"{h} h {m} min";
    }

    /// <summary>Lines of an ingredient or step list; "## Title" (or a line ending in ":") makes a heading.</summary>
    public static List<RecipeLine> Lines(string? text)
    {
        var list = new List<RecipeLine>();
        foreach (var raw in (text ?? "").Replace("\r", "").Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            if (line.StartsWith('#')) { list.Add(new RecipeLine(line.TrimStart('#').Trim(), true)); continue; }
            if (line.EndsWith(':') && line.Length < 60 && !AmountRegex().IsMatch(line)) { list.Add(new RecipeLine(line.TrimEnd(':').Trim(), true)); continue; }
            // "1." / "Step 2:" / "- " prefixes from pasted recipes.
            line = StepPrefixRegex().Replace(line, "");
            list.Add(new RecipeLine(line, false));
        }
        return list;
    }

    private static readonly Dictionary<char, double> UnicodeFractions = new()
    {
        ['½'] = 0.5, ['⅓'] = 1.0 / 3, ['⅔'] = 2.0 / 3, ['¼'] = 0.25, ['¾'] = 0.75, ['⅕'] = 0.2, ['⅖'] = 0.4, ['⅗'] = 0.6, ['⅘'] = 0.8,
        ['⅙'] = 1.0 / 6, ['⅚'] = 5.0 / 6, ['⅛'] = 0.125, ['⅜'] = 0.375, ['⅝'] = 0.625, ['⅞'] = 0.875
    };

    // "1", "1.5", "1,5", "1/2", "1 1/2", "½", "1½", "2-3", "2–3", "2 to 3", "2 до 3" (a fraction is tried before a whole number,
    // or "1/2" would read as 1)
    [GeneratedRegex(@"^(?<a>\d+\s+\d+/\d+|\d+/\d+|\d*[½⅓⅔¼¾⅕⅖⅗⅘⅙⅚⅛⅜⅝⅞]|\d+(?:[.,]\d+)?)(?:\s*(?:-|–|to|до)\s*(?<b>\d+\s+\d+/\d+|\d+/\d+|\d*[½⅓⅔¼¾⅕⅖⅗⅘⅙⅚⅛⅜⅝⅞]|\d+(?:[.,]\d+)?))?")]
    private static partial Regex AmountRegex();

    [GeneratedRegex(@"^(?:step\s*\d+\s*[:.)-]?\s*|\d+[.)]\s+|[-*•]\s+)", RegexOptions.IgnoreCase)]
    private static partial Regex StepPrefixRegex();

    // The unit right after the amount (with or without a space: "200g", "2 tbsp").
    [GeneratedRegex(@"^\s*(?<u>kg|g|mg|lb|lbs|oz|ml|l|dl|cl|tsp|tbsp|teaspoons?|tablespoons?|cups?|pints?|quarts?|gallons?|fl\.?\s?oz|pinch(?:es)?|cloves?|cans?|slices?|pieces?|bunch(?:es)?|sprigs?|sticks?|grams?|kilograms?|millilit(?:er|re)s?|lit(?:er|re)s?|pounds?|ounces?)\b\.?", RegexOptions.IgnoreCase)]
    private static partial Regex UnitRegex();

    public static double? ParseNumber(string s)
    {
        s = s.Trim();
        if (s.Length == 0) return null;
        double total = 0;
        // "1½" → 1 + ½
        var last = s[^1];
        if (UnicodeFractions.TryGetValue(last, out var frac))
        {
            var whole = s[..^1].Trim();
            return (whole.Length > 0 && double.TryParse(whole, NumberStyles.Float, CultureInfo.InvariantCulture, out var w) ? w : 0) + frac;
        }
        foreach (var part in s.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (part.Contains('/'))
            {
                var bits = part.Split('/');
                if (bits.Length == 2 && double.TryParse(bits[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var n) && double.TryParse(bits[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && d != 0)
                    total += n / d;
                else return null;
            }
            else if (double.TryParse(part.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var v)) total += v;
            else return null;
        }
        return total;
    }

    /// <summary>
    /// An ingredient line with its amount multiplied by <paramref name="factor"/> and, when asked, converted to metric or US
    /// units ("" keeps them as written). Lines without an amount ("salt to taste") come back unchanged.
    /// </summary>
    public static string Scale(string line, double factor, string units = "")
    {
        double? a, b = null;
        string rest;
        var m = AmountRegex().Match(line);
        if (m.Success)
        {
            a = ParseNumber(m.Groups["a"].Value);
            if (a == null) return line;
            b = m.Groups["b"].Success ? ParseNumber(m.Groups["b"].Value) : null;
            rest = line[m.Length..];
        }
        else
        {
            // Amounts in words: "an onion", "two eggs", "half a lemon", "a dozen eggs". A vague amount ("a pinch of salt",
            // "a handful of nuts") is kept as it's written, whatever the servings.
            var w = WordAmountRegex().Match(line);
            if (!w.Success) return line;
            var next = line[w.Length..];
            var first = FirstWord(next);
            if (Vague.Contains(first) || (first.Length > 0 && Vague.Contains(FirstWord(next.TrimStart()[first.Length..])))) return line; // "a pinch", "a good pinch"
            a = WordValue(w.Groups["w"].Value);
            if (a == null) return line;
            rest = " " + line[w.Length..];
        }
        var unitMatch = UnitRegex().Match(rest);
        string unit = unitMatch.Success ? unitMatch.Groups["u"].Value : "";
        string after = unitMatch.Success ? rest[unitMatch.Length..] : rest;
        double va = a.Value * factor;
        double? vb = b * factor;
        // One or more: "1 cucumber" doubled is "2 cucumbers", "2 cups" halved is "1 cup".
        bool wasPlural = IsPlural(b ?? a.Value);

        if (units.Length > 0 && unit.Length > 0 && Convert(va, unit, units) is { } converted)
        {
            va = converted.Value;
            if (vb != null) vb = Convert(vb.Value, unit, units)?.Value;
            unit = Inflect(converted.Unit, IsPlural(vb ?? va));
            // A space between the number and the unit, the rest unchanged.
            return FormatAmount(va, unit) + (vb != null ? "–" + FormatAmount(vb.Value, unit) : "") + " " + unit + after;
        }
        if (Math.Abs(factor - 1) < 0.0001 && units.Length == 0) return line;
        var amount = FormatAmount(va, unit) + (vb != null ? "–" + FormatAmount(vb.Value, unit) : "");
        bool plural = IsPlural(vb ?? va);
        bool spaced = rest.StartsWith(' ');
        if (unit.Length > 0)
        {
            var unitText = unitMatch.Value.Trim();
            if (plural != wasPlural && WordUnits.Contains(unitText.TrimEnd('.'))) unitText = Inflect(unitText, plural);
            return amount + (spaced ? " " : "") + unitText + after;
        }
        // "1 400 g can of tomatoes" doubled: "2 × 400 g cans", not "2 400 g".
        if (after.TrimStart().Length > 0 && char.IsDigit(after.TrimStart()[0])) amount += " ×";
        return amount + (plural != wasPlural ? InflectNoun(after, plural) : after);
    }

    private static bool IsPlural(double v) => Math.Round(v, 2) > 1.0001;

    // ----- amounts in words, plurals -----

    [GeneratedRegex(@"^(?<w>an?\s+dozen|a\s+couple(?:\s+of)?|half\s+an?|a\s+half|an?|one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve)\s+(?=\S)", RegexOptions.IgnoreCase)]
    private static partial Regex WordAmountRegex();

    private static double? WordValue(string words) => Regex.Replace(words.ToLowerInvariant(), @"\s+", " ") switch
    {
        "a" or "an" or "one" => 1,
        "half a" or "half an" or "a half" => 0.5,
        "a dozen" or "an dozen" => 12,
        "a couple" or "a couple of" => 2,
        "two" => 2, "three" => 3, "four" => 4, "five" => 5, "six" => 6, "seven" => 7, "eight" => 8, "nine" => 9, "ten" => 10, "eleven" => 11, "twelve" => 12,
        _ => null
    };

    /// <summary>Amounts that aren't counted: "a pinch", "a handful", "a dash"… (kept as written).</summary>
    private static readonly HashSet<string> Vague = new(StringComparer.OrdinalIgnoreCase)
    {
        "pinch", "dash", "handful", "splash", "drizzle", "sprinkle", "sprinkling", "knob", "bit", "little", "few", "touch", "squeeze", "glug", "smidgen",
        "drop", "dollop", "spoonful", "sprinkles", "shake", "grating", "twist"
    };

    /// <summary>Units written as words that take a plural (abbreviations like tsp, g, ml don't).</summary>
    private static readonly HashSet<string> WordUnits = new(StringComparer.OrdinalIgnoreCase)
    {
        "cup", "cups", "pint", "pints", "quart", "quarts", "gallon", "gallons", "pinch", "pinches", "clove", "cloves", "can", "cans", "slice", "slices",
        "piece", "pieces", "bunch", "bunches", "sprig", "sprigs", "stick", "sticks", "gram", "grams", "kilogram", "kilograms", "milliliter", "milliliters",
        "millilitre", "millilitres", "liter", "liters", "litre", "litres", "pound", "pounds", "ounce", "ounces", "teaspoon", "teaspoons", "tablespoon", "tablespoons"
    };

    private static string FirstWord(string s)
    {
        var t = s.TrimStart();
        int i = 0;
        while (i < t.Length && char.IsLetter(t[i])) i++;
        return t[..i];
    }

    private static readonly Dictionary<string, string> Irregular = new(StringComparer.OrdinalIgnoreCase)
    {
        ["leaf"] = "leaves", ["loaf"] = "loaves", ["knife"] = "knives", ["half"] = "halves", ["calf"] = "calves", ["shelf"] = "shelves",
        ["potato"] = "potatoes", ["tomato"] = "tomatoes", ["mango"] = "mangoes", ["echo"] = "echoes", ["hero"] = "heroes",
        ["child"] = "children", ["person"] = "people", ["mouse"] = "mice", ["goose"] = "geese", ["tooth"] = "teeth", ["foot"] = "feet"
    };

    /// <summary>Words that are the same in the plural (or aren't counted).</summary>
    private static readonly HashSet<string> Invariant = new(StringComparer.OrdinalIgnoreCase)
    {
        "fish", "sheep", "deer", "shrimp", "salmon", "squid", "tuna", "cod", "trout", "rice", "celery", "bread", "garlic", "spinach", "lettuce", "broccoli", "asparagus",
        "tsp", "tbsp", "g", "kg", "mg", "ml", "l", "dl", "cl", "oz", "lb", "lbs", "fl"
    };

    /// <summary>A word in the singular or the plural, keeping its capital letter: "cucumber" ⇄ "cucumbers", "cherry" ⇄ "cherries".</summary>
    public static string Inflect(string word, bool plural)
    {
        if (word.Length < 2 || Invariant.Contains(word) || word.Any(c => !char.IsLetter(c))) return word;
        string lower = word.ToLowerInvariant();
        string result;
        if (plural)
        {
            if (Irregular.TryGetValue(lower, out var irr)) result = irr;
            else if (Irregular.ContainsValue(lower)) return word; // already plural
            else if (lower.EndsWith('y') && lower.Length > 2 && !"aeiou".Contains(lower[^2])) result = lower[..^1] + "ies";
            else if (lower.EndsWith("ss") || lower.EndsWith('x') || lower.EndsWith('z') || lower.EndsWith("ch") || lower.EndsWith("sh")) result = lower + "es";
            else if (lower.EndsWith('s')) return word; // already plural ("peas", "oats")
            else result = lower + "s";
        }
        else
        {
            var back = Irregular.FirstOrDefault(p => p.Value.Equals(lower, StringComparison.OrdinalIgnoreCase)).Key;
            if (back != null) result = back;
            else if (lower.EndsWith("ies") && lower.Length > 4) result = lower[..^3] + "y";
            else if (lower.EndsWith("sses") || lower.EndsWith("xes") || lower.EndsWith("zes") || lower.EndsWith("ches") || lower.EndsWith("shes")) result = lower[..^2];
            else if (lower.EndsWith('s') && !lower.EndsWith("ss") && !lower.EndsWith("us")) result = lower[..^1];
            else return word;
        }
        return char.IsUpper(word[0]) ? char.ToUpperInvariant(result[0]) + result[1..] : result;
    }

    [GeneratedRegex(@"[,(;:]|\s(?:of|for|to|or|and|in|with|from|plus|at|into)\s|\s[-–]\s", RegexOptions.IgnoreCase)]
    private static partial Regex PhraseEndRegex();

    /// <summary>
    /// The thing counted in an ingredient line without a unit — the last word before a comma, "of", "for"… — in the singular or
    /// plural: " large egg, beaten" → " large eggs, beaten", " bay leaf" → " bay leaves". Long descriptions are left alone.
    /// </summary>
    public static string InflectNoun(string after, bool plural)
    {
        var end = PhraseEndRegex().Match(after);
        int stop = end.Success ? end.Index : after.Length;
        var phrase = after[..stop];
        var words = Regex.Matches(phrase, @"[A-Za-z]+");
        if (words.Count == 0 || words.Count > 4) return after;
        var last = words[^1];
        // Only a word that ends the phrase (not "2 eggs beaten" … "beaten" isn't the noun): nothing but spaces may follow it.
        if (phrase[(last.Index + last.Length)..].Trim().Length > 0) return after;
        var inflected = Inflect(last.Value, plural);
        return inflected == last.Value ? after : after[..last.Index] + inflected + after[(last.Index + last.Length)..];
    }

    private static readonly HashSet<string> Metric = new(StringComparer.OrdinalIgnoreCase) { "g", "kg", "mg", "ml", "l", "dl", "cl", "gram", "grams", "kilogram", "kilograms" };

    /// <summary>Numbers that read naturally: fractions for cups and spoons and counts, whole grams, one decimal for kilos and litres.</summary>
    public static string FormatAmount(double v, string unit)
    {
        if (v <= 0) return "0";
        if (Metric.Contains(unit) || unit.StartsWith("millilit", StringComparison.OrdinalIgnoreCase) || unit.StartsWith("lit", StringComparison.OrdinalIgnoreCase))
        {
            if (unit is "kg" or "l" || unit.StartsWith("kilo", StringComparison.OrdinalIgnoreCase) || unit.StartsWith("lit", StringComparison.OrdinalIgnoreCase))
                return v < 10 ? v.ToString("0.##", CultureInfo.CurrentCulture) : v.ToString("0.#", CultureInfo.CurrentCulture);
            return v >= 100 ? (Math.Round(v / 5) * 5).ToString("0", CultureInfo.CurrentCulture) : v >= 10 ? Math.Round(v).ToString("0", CultureInfo.CurrentCulture) : v.ToString("0.#", CultureInfo.CurrentCulture);
        }
        // Fractions: nearest eighth / third.
        double whole = Math.Floor(v);
        double rest = v - whole;
        (double Value, string Text)[] fractions = [(0, ""), (0.125, "⅛"), (0.25, "¼"), (1.0 / 3, "⅓"), (0.5, "½"), (2.0 / 3, "⅔"), (0.75, "¾"), (1, "")];
        var best = fractions.OrderBy(f => Math.Abs(f.Value - rest)).First();
        if (best.Value == 1) { whole += 1; best = (0, ""); }
        if (Math.Abs(best.Value - rest) > 0.07 && v < 10) return v.ToString("0.##", CultureInfo.CurrentCulture);
        if (whole == 0 && best.Text.Length > 0) return best.Text;
        return whole.ToString("0", CultureInfo.CurrentCulture) + best.Text;
    }

    /// <summary>Converts between metric and US kitchen units (volume and weight; spoons stay spoons).</summary>
    private static (double Value, string Unit)? Convert(double v, string unit, string target)
    {
        var u = unit.ToLowerInvariant().TrimEnd('.');
        if (target == "metric")
        {
            return u switch
            {
                "cup" or "cups" => (v * 240, "ml"),
                "pint" or "pints" => (v * 473, "ml"),
                "quart" or "quarts" => (v * 0.946, "l"),
                "gallon" or "gallons" => (v * 3.785, "l"),
                "fl oz" or "floz" or "fl. oz" => (v * 29.6, "ml"),
                "oz" or "ounce" or "ounces" => (v * 28.35, "g"),
                "lb" or "lbs" or "pound" or "pounds" => v * 0.4536 >= 1 ? (v * 0.4536, "kg") : (v * 453.6, "g"),
                _ => null
            };
        }
        if (target == "us")
        {
            return u switch
            {
                "ml" or "milliliter" or "milliliters" or "millilitre" or "millilitres" => v >= 60 ? (v / 240, "cups") : (v / 14.8, "tbsp"),
                "dl" => (v * 100 / 240, "cups"),
                "cl" => (v * 10 / 29.6, "fl oz"),
                "l" or "liter" or "liters" or "litre" or "litres" => (v * 1000 / 240, "cups"),
                "g" or "gram" or "grams" => v >= 454 ? (v / 453.6, "lb") : (v / 28.35, "oz"),
                "kg" or "kilogram" or "kilograms" => (v / 0.4536, "lb"),
                _ => null
            };
        }
        return null;
    }

    // "25 minutes", "1 hour", "1½ hours", "10-15 min", "45 sec", "1 hr 20 min", "2 hours 30 minutes"
    [GeneratedRegex(@"(?<a>\d+(?:[.,]\d+)?|\d*[½¼¾])\s*(?:(?:-|–|to)\s*(?<b>\d+(?:[.,]\d+)?))?\s*(?<u>hours?|hrs?|h\b|minutes?|mins?|m\b|seconds?|secs?)(?:\s*(?:and\s*)?(?<a2>\d+)\s*(?<u2>minutes?|mins?|seconds?|secs?))?", RegexOptions.IgnoreCase)]
    private static partial Regex DurationRegex();

    /// <summary>Times written in a step, for timer buttons (at most three per step).</summary>
    public static List<StepTimer> Timers(string step)
    {
        var list = new List<StepTimer>();
        foreach (Match m in DurationRegex().Matches(step))
        {
            var a = ParseNumber(m.Groups["a"].Value);
            if (a == null || a <= 0) continue;
            var u = m.Groups["u"].Value.ToLowerInvariant();
            // "m" alone is too often metres; take it only straight after a number with nothing else ("5m").
            if (u == "m" && m.Value.Contains(' ')) continue;
            double unitSeconds = u.StartsWith('h') ? 3600 : u.StartsWith('s') ? 1 : 60;
            double seconds = a.Value * unitSeconds;
            if (m.Groups["a2"].Success && int.TryParse(m.Groups["a2"].Value, out var a2))
                seconds += a2 * (m.Groups["u2"].Value.StartsWith("s", StringComparison.OrdinalIgnoreCase) ? 1 : 60);
            if (seconds < 10 || seconds > 48 * 3600) continue;
            list.Add(new StepTimer(m.Value.Trim(), (int)Math.Round(seconds)));
            if (list.Count == 3) break;
        }
        return list;
    }

    /// <summary>ISO 8601 durations from recipe pages ("PT1H30M") in minutes.</summary>
    public static int IsoMinutes(string? iso)
    {
        if (string.IsNullOrWhiteSpace(iso)) return 0;
        try { return (int)Math.Round(System.Xml.XmlConvert.ToTimeSpan(iso.Trim()).TotalMinutes); }
        catch { return 0; }
    }

    /// <summary>A recipe as plain text (to copy or share).</summary>
    public static string AsText(Models.Recipe r, int servings, string units)
    {
        double factor = r.Servings > 0 ? (double)servings / r.Servings : 1;
        var sb = new StringBuilder();
        sb.AppendLine(r.DisplayTitle);
        if (!string.IsNullOrWhiteSpace(r.Description)) sb.AppendLine(r.Description.Trim());
        var facts = new List<string>();
        if (servings > 0) facts.Add($"Serves {servings}");
        if (r.PrepMinutes > 0) facts.Add("Prep " + Minutes(r.PrepMinutes));
        if (r.CookMinutes > 0) facts.Add("Cook " + Minutes(r.CookMinutes));
        if (facts.Count > 0) sb.AppendLine(string.Join(" · ", facts));
        sb.AppendLine().AppendLine("Ingredients");
        foreach (var l in Lines(r.Ingredients)) sb.AppendLine(l.IsHeading ? "\n" + l.Text : "• " + Scale(l.Text, factor, units));
        sb.AppendLine().AppendLine("Method");
        int n = 0;
        foreach (var l in Lines(r.Steps)) sb.AppendLine(l.IsHeading ? "\n" + l.Text : $"{++n}. {l.Text}");
        if (!string.IsNullOrWhiteSpace(r.Notes)) sb.AppendLine().AppendLine("Notes").AppendLine(r.Notes.Trim());
        if (!string.IsNullOrWhiteSpace(r.SourceUrl)) sb.AppendLine().AppendLine(r.SourceUrl);
        return sb.ToString().Replace("\n\n\n", "\n\n");
    }
}
