namespace Satchel.Services;

/// <summary>
/// An amount in words, as invoices print it ("Словом: сто двадесет и три евро и четиридесет и пет цента"), in English and
/// Bulgarian (2.0.0, Invoicing).
/// <para>English uses the British "and": "one hundred and five", "one thousand and five", "two million and fifty".</para>
/// <para>Bulgarian follows the grammar of numerals: the noun's gender picks един / една / едно and два / две ("едно евро",
/// "две стотинки", "двадесет и една хиляди"); "и" goes before the last part of a group of three ("сто двадесет и три")
/// and before a last group that is one part only ("хиляда и сто", "два милиона и пет хиляди").</para>
/// </summary>
public static class AmountWords
{
    public enum Gender { Masculine, Feminine, Neuter }

    /// <summary>A currency's names: English one / many and its cents; Bulgarian the same, with the genders.</summary>
    private sealed record Names(string EnOne, string EnMany, string EnCentOne, string EnCentMany,
        string BgOne, string BgMany, Gender BgGender, string BgCentOne, string BgCentMany, Gender BgCentGender);

    // The euro's hundredth is the "цент" in Bulgarian law ("Едно евро се разделя на сто цента").
    private static readonly Dictionary<string, Names> Currencies = new(StringComparer.OrdinalIgnoreCase)
    {
        ["EUR"] = new("euro", "euros", "cent", "cents", "евро", "евро", Gender.Neuter, "цент", "цента", Gender.Masculine),
        ["BGN"] = new("lev", "leva", "stotinka", "stotinki", "лев", "лева", Gender.Masculine, "стотинка", "стотинки", Gender.Feminine),
        ["USD"] = new("US dollar", "US dollars", "cent", "cents", "щатски долар", "щатски долара", Gender.Masculine, "цент", "цента", Gender.Masculine),
        ["GBP"] = new("pound", "pounds", "penny", "pence", "британска лира", "британски лири", Gender.Feminine, "пенс", "пенса", Gender.Masculine),
        ["CHF"] = new("Swiss franc", "Swiss francs", "centime", "centimes", "швейцарски франк", "швейцарски франка", Gender.Masculine, "сантим", "сантима", Gender.Masculine),
    };

    /// <summary>Currencies written out by name; others print their code and the cents as "45/100".</summary>
    public static IReadOnlyCollection<string> Known => Currencies.Keys;

    /// <summary>The largest amount written out (larger ones are cut to it: no invoice gets there).</summary>
    private const decimal Most = 999_999_999_999.99m;

    /// <summary>"bg" = Bulgarian; anything else English.</summary>
    public static string For(string language, decimal amount, string currency, bool centsInWords = true) =>
        language == "bg" ? Bulgarian(amount, currency, centsInWords) : English(amount, currency, centsInWords);

    public static string English(decimal amount, string currency, bool centsInWords = true)
    {
        var (whole, cents) = Split(amount);
        Currencies.TryGetValue(currency ?? "", out var n);
        var text = EnglishNumber(whole) + " " + (n == null ? Code(currency) : whole == 1 ? n.EnOne : n.EnMany);
        if (n == null) text = text.TrimEnd() + $" and {cents:00}/100";
        else if (!centsInWords) text += $" and {cents:00} {(cents == 1 ? n.EnCentOne : n.EnCentMany)}";
        else if (cents > 0) text += $" and {EnglishNumber(cents)} {(cents == 1 ? n.EnCentOne : n.EnCentMany)}";
        return Capital(text.Trim());
    }

    public static string Bulgarian(decimal amount, string currency, bool centsInWords = true)
    {
        var (whole, cents) = Split(amount);
        Currencies.TryGetValue(currency ?? "", out var n);
        var text = BulgarianNumber(whole, n?.BgGender ?? Gender.Masculine) + " " + (n == null ? Code(currency) : whole == 1 ? n.BgOne : n.BgMany);
        if (n == null) text = text.TrimEnd() + $" и {cents:00}/100";
        else if (!centsInWords) text += $" и {cents:00} {(cents == 1 ? n.BgCentOne : n.BgCentMany)}";
        else if (cents > 0) text += $" и {BulgarianNumber(cents, n.BgCentGender)} {(cents == 1 ? n.BgCentOne : n.BgCentMany)}";
        return Capital(text.Trim());
    }

    private static (long Whole, int Cents) Split(decimal amount)
    {
        var a = Math.Min(Math.Round(Math.Abs(amount), 2, MidpointRounding.AwayFromZero), Most);
        var whole = decimal.Truncate(a);
        return ((long)whole, (int)((a - whole) * 100));
    }

    private static string Code(string? currency) => (currency ?? "").Trim().ToUpperInvariant();

    private static string Capital(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

    // ----- English -----

    private static readonly string[] EnSmall =
    [
        "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve", "thirteen", "fourteen",
        "fifteen", "sixteen", "seventeen", "eighteen", "nineteen"
    ];

    private static readonly string[] EnTens = ["", "", "twenty", "thirty", "forty", "fifty", "sixty", "seventy", "eighty", "ninety"];

    /// <summary>1..999: "one hundred and twenty-three".</summary>
    private static string EnglishGroup(int n)
    {
        int h = n / 100, r = n % 100;
        var tail = r == 0 ? "" : r < 20 ? EnSmall[r] : EnTens[r / 10] + (r % 10 > 0 ? "-" + EnSmall[r % 10] : "");
        if (h == 0) return tail;
        return EnSmall[h] + " hundred" + (tail.Length > 0 ? " and " + tail : "");
    }

    /// <summary>A whole number in English words ("one thousand and five").</summary>
    public static string EnglishNumber(long n)
    {
        if (n == 0) return "zero";
        if (n < 0) return "minus " + EnglishNumber(-n);
        var parts = new List<string>();
        long rest = n;
        foreach (var (size, name) in new[] { (1_000_000_000L, "billion"), (1_000_000L, "million"), (1_000L, "thousand") })
        {
            if (rest < size) continue;
            parts.Add(EnglishGroup((int)(rest / size)) + " " + name);
            rest %= size;
        }
        if (rest > 0) parts.Add((parts.Count > 0 && rest < 100 ? "and " : "") + EnglishGroup((int)rest));
        return string.Join(" ", parts);
    }

    // ----- Bulgarian -----

    private static readonly string[] BgSmall =
    [
        "нула", "един", "два", "три", "четири", "пет", "шест", "седем", "осем", "девет", "десет", "единадесет", "дванадесет", "тринадесет",
        "четиринадесет", "петнадесет", "шестнадесет", "седемнадесет", "осемнадесет", "деветнадесет"
    ];

    private static readonly string[] BgTens = ["", "", "двадесет", "тридесет", "четиридесет", "петдесет", "шестдесет", "седемдесет", "осемдесет", "деветдесет"];

    private static readonly string[] BgHundreds = ["", "сто", "двеста", "триста", "четиристотин", "петстотин", "шестстотин", "седемстотин", "осемстотин", "деветстотин"];

    private static string BgUnit(int n, Gender g) => n switch
    {
        1 => g switch { Gender.Feminine => "една", Gender.Neuter => "едно", _ => "един" },
        2 => g == Gender.Masculine ? "два" : "две",
        _ => BgSmall[n]
    };

    /// <summary>The parts of 1..999 ("сто", "двадесет", "три").</summary>
    private static List<string> BgParts(int n, Gender g)
    {
        var parts = new List<string>();
        int h = n / 100, r = n % 100;
        if (h > 0) parts.Add(BgHundreds[h]);
        if (r == 0) return parts;
        if (r < 20) parts.Add(BgUnit(r, g));
        else
        {
            parts.Add(BgTens[r / 10]);
            if (r % 10 > 0) parts.Add(BgUnit(r % 10, g));
        }
        return parts;
    }

    /// <summary>"сто двадесет и три": "и" before the last part.</summary>
    private static string BgJoin(List<string> parts) =>
        parts.Count < 2 ? string.Join(" ", parts) : string.Join(" ", parts.Take(parts.Count - 1)) + " и " + parts[^1];

    /// <summary>A whole number in Bulgarian words, agreeing with a noun of this gender ("двадесет и едно" евро).</summary>
    public static string BulgarianNumber(long n, Gender gender = Gender.Masculine)
    {
        if (n == 0) return "нула";
        if (n < 0) return "минус " + BulgarianNumber(-n, gender);
        var groups = new List<(string Text, int Parts)>();

        void Scale(long value, string one, string many)
        {
            if (value == 0) return;
            if (value == 1) { groups.Add(("един " + one, 1)); return; }
            var p = BgParts((int)value, Gender.Masculine);
            groups.Add((BgJoin(p) + " " + many, p.Count));
        }

        Scale(n / 1_000_000_000 % 1000, "милиард", "милиарда");
        Scale(n / 1_000_000 % 1000, "милион", "милиона");
        long thousands = n / 1000 % 1000, units = n % 1000;
        if (thousands == 1) groups.Add(("хиляда", 1));
        else if (thousands > 1)
        {
            var p = BgParts((int)thousands, Gender.Feminine);
            groups.Add((BgJoin(p) + " хиляди", p.Count));
        }
        if (units > 0)
        {
            var p = BgParts((int)units, gender);
            groups.Add((BgJoin(p), p.Count));
        }
        // "хиляда и сто", "два милиона и пет хиляди": a last group of one part takes the "и".
        if (groups.Count > 1 && groups[^1].Parts == 1) groups[^1] = ("и " + groups[^1].Text, 1);
        return string.Join(" ", groups.Select(x => x.Text));
    }
}
