using System.Globalization;
using System.Text.RegularExpressions;

namespace Satchel.Services.Poker;

/// <summary>
/// Small helpers shared by the poker file readers: a site's time stamps turned into your own clock, amounts with their
/// currency, roman level numbers and cards.
/// </summary>
public static partial class PokerText
{
    private static readonly Lazy<TimeZoneInfo?> Eastern = new(() => FindZone("Eastern Standard Time", "America/New_York"));

    private static TimeZoneInfo? FindZone(params string[] ids)
    {
        foreach (var id in ids)
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
            catch (Exception) { /* next */ }
        }
        return null;
    }

    /// <summary>
    /// Fixed offsets (hours from UTC) of the zone names a poker client can write. "ET" isn't here: it follows the US
    /// daylight-saving rules and is converted with the system's Eastern zone.
    /// </summary>
    private static readonly Dictionary<string, double> Offsets = new(StringComparer.OrdinalIgnoreCase)
    {
        ["UTC"] = 0, ["GMT"] = 0, ["WET"] = 0, ["WEST"] = 1, ["BST"] = 1, ["CET"] = 1, ["CEST"] = 2, ["EET"] = 2, ["EEST"] = 3, ["MSK"] = 3,
        ["AST"] = -4, ["EST"] = -5, ["EDT"] = -4, ["CT"] = -6, ["CST"] = -6, ["CDT"] = -5, ["MT"] = -7, ["MST"] = -7, ["MDT"] = -6,
        ["PT"] = -8, ["PST"] = -8, ["PDT"] = -7, ["AKST"] = -9, ["AKDT"] = -8, ["HST"] = -10, ["BRT"] = -3, ["ART"] = -3,
        ["IST"] = 5.5, ["CCT"] = 8, ["AWST"] = 8, ["JST"] = 9, ["ACST"] = 9.5, ["AEST"] = 10, ["AET"] = 10, ["AEDT"] = 11, ["NZT"] = 12, ["NZST"] = 12, ["NZDT"] = 13
    };

    [GeneratedRegex(@"(?<d>\d{4}/\d{1,2}/\d{1,2})\s+(?<t>\d{1,2}:\d{2}:\d{2})(?:\s+(?<z>[A-Za-z]{1,5})\b)?")]
    private static partial Regex StampRegex();

    [GeneratedRegex(@"\[(?<d>\d{4}/\d{1,2}/\d{1,2})\s+(?<t>\d{1,2}:\d{2}:\d{2})\s*(?<z>[A-Za-z]{1,5})?\s*\]")]
    private static partial Regex BracketRegex();

    /// <summary>
    /// The time in a line ("2026/11/14 10:28:06 MSK [2026/11/14 2:28:06 ET]") on your own clock. The Eastern time in brackets
    /// is preferred: PokerStars always adds it, and its daylight-saving rules are known. Null when the line has no time.
    /// </summary>
    public static DateTime? SiteTime(string line, TimeZoneInfo? local = null)
    {
        var b = BracketRegex().Match(line);
        if (b.Success && Stamp(b) is { } et) return FromZone(et, b.Groups["z"].Value is { Length: > 0 } bz ? bz : "ET", local);
        var m = StampRegex().Match(line);
        if (m.Success && Stamp(m) is { } t) return FromZone(t, m.Groups["z"].Value, local);
        return null;
    }

    private static DateTime? Stamp(Match m) =>
        DateTime.TryParseExact(m.Groups["d"].Value + " " + m.Groups["t"].Value, ["yyyy/M/d H:mm:ss", "yyyy/MM/dd HH:mm:ss"], CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var t) ? t : null;

    /// <summary>A time written in <paramref name="zone"/> on <paramref name="local"/>'s clock (the PC's own by default).</summary>
    public static DateTime FromZone(DateTime written, string zone, TimeZoneInfo? local = null)
    {
        written = DateTime.SpecifyKind(written, DateTimeKind.Unspecified);
        DateTime utc;
        if (string.Equals(zone, "ET", StringComparison.OrdinalIgnoreCase) && Eastern.Value is { } eastern)
        {
            // The hour that doesn't exist when the clocks go forward: read it as the hour after.
            var t = eastern.IsInvalidTime(written) ? written.AddHours(1) : written;
            utc = TimeZoneInfo.ConvertTimeToUtc(t, eastern);
        }
        else if (zone.Length > 0 && Offsets.TryGetValue(zone, out var hours)) utc = DateTime.SpecifyKind(written.AddHours(-hours), DateTimeKind.Utc);
        else return written; // no zone (or one we don't know): as written
        var mine = TimeZoneInfo.ConvertTimeFromUtc(utc, local ?? TimeZoneInfo.Local);
        return DateTime.SpecifyKind(mine, DateTimeKind.Unspecified);
    }

    [GeneratedRegex(@"(?<sym>[$€£₹]|C\$)?\s?(?<num>\d[\d,]*(?:\.\d+)?)(?:\s?(?<code>USD|EUR|GBP|CAD|INR|CHF))?")]
    private static partial Regex MoneyRegex();

    /// <summary>The first amount in a text ("$3.00 USD", "€1.50", "1,000.00") and its currency ("" when none is written).</summary>
    public static (decimal Amount, string Currency)? Money(string text)
    {
        var m = MoneyRegex().Match(text);
        if (!m.Success) return null;
        if (!decimal.TryParse(m.Groups["num"].Value.Replace(",", ""), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var v)) return null;
        return (v, CurrencyOf(m.Groups["sym"].Value, m.Groups["code"].Value));
    }

    /// <summary>Every amount in a text, in order (a buy-in "$0.92/$0.08 USD" or "$0.92+$0.08").</summary>
    public static List<decimal> Amounts(string text)
    {
        var list = new List<decimal>();
        foreach (Match m in MoneyRegex().Matches(text))
            if (decimal.TryParse(m.Groups["num"].Value.Replace(",", ""), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var v)) list.Add(v);
        return list;
    }

    /// <summary>The currency a text is in: a code wins over a symbol; "" = none written (play money).</summary>
    public static string CurrencyIn(string text)
    {
        foreach (Match m in MoneyRegex().Matches(text))
        {
            var c = CurrencyOf(m.Groups["sym"].Value, m.Groups["code"].Value);
            if (c.Length > 0) return c;
        }
        return "";
    }

    private static string CurrencyOf(string symbol, string code) => code.Length > 0 ? code.ToUpperInvariant() : symbol switch
    {
        "$" => "USD",
        "C$" => "CAD",
        "€" => "EUR",
        "£" => "GBP",
        "₹" => "INR",
        _ => ""
    };

    /// <summary>A roman numeral (blind levels: "IV" = 4); 0 when it isn't one.</summary>
    public static int Roman(string text)
    {
        int total = 0, last = 0;
        for (int i = text.Length - 1; i >= 0; i--)
        {
            int v = char.ToUpperInvariant(text[i]) switch { 'I' => 1, 'V' => 5, 'X' => 10, 'L' => 50, 'C' => 100, 'D' => 500, 'M' => 1000, _ => 0 };
            if (v == 0) return 0;
            if (v < last) total -= v;
            else { total += v; last = v; }
        }
        return total;
    }

    /// <summary>"1st", "2nd", "3rd" → 1, 2, 3.</summary>
    public static int Ordinal(string text) => int.TryParse(new string(text.TakeWhile(char.IsDigit).ToArray()), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : 0;

    // ----- cards -----

    private const string Ranks = "23456789TJQKA";
    private const string Suits = "cdhs";

    /// <summary>A card as 0–51 (rank × 4 + suit; deuce of clubs = 0, ace of spades = 51), or −1.</summary>
    public static int Card(string text)
    {
        text = text.Trim();
        if (text.StartsWith("10", StringComparison.Ordinal)) text = "T" + text[2..];
        if (text.Length != 2) return -1;
        int r = Ranks.IndexOf(char.ToUpperInvariant(text[0])), s = Suits.IndexOf(char.ToLowerInvariant(text[1]));
        return r < 0 || s < 0 ? -1 : r * 4 + s;
    }

    /// <summary>Cards written "[Jc Ad 6c]" or "Jc Ad 6c" (the brackets are optional).</summary>
    public static int[] Cards(string text)
    {
        var parts = text.Replace("[", " ").Replace("]", " ").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var cards = parts.Select(Card).ToArray();
        return cards.Any(c => c < 0) ? [] : cards;
    }

    public static string CardText(int card) => card is < 0 or > 51 ? "?" : $"{Ranks[card >> 2]}{Suits[card & 3]}";

    public static string CardsText(IEnumerable<int> cards) => string.Join(" ", cards.Select(CardText));

    /// <summary>Two hole cards as one exact starting hand, the higher card first ("AsKh"; a pair: spades, hearts, diamonds, clubs).</summary>
    public static string ComboText(int a, int b) => a >= b ? CardText(a) + CardText(b) : CardText(b) + CardText(a);

    /// <summary>"AsKh" back into its two cards (higher first); empty when it isn't one.</summary>
    public static int[] ComboCards(string combo) => combo.Length == 4 && Card(combo[..2]) is >= 0 and var a && Card(combo[2..]) is >= 0 and var b && a != b
        ? (a > b ? [a, b] : [b, a]) : [];

    /// <summary>A card with its suit symbol: "A♠", "T♥".</summary>
    public static string Pretty(int card) => card is < 0 or > 51 ? "?" : $"{Ranks[card >> 2]}{SuitSymbols[card & 3]}";

    /// <summary>The suit symbols in the cards' order: clubs, diamonds, hearts, spades.</summary>
    public const string SuitSymbols = "♣♦♥♠";

    public static int RankOf(int card) => card >> 2;
    public static int SuitOf(int card) => card & 3;
    public static char RankChar(int rank) => Ranks[rank];

    /// <summary>
    /// The starting-hand class of two hole cards: "AA", "AKs", "T9o" — 169 of them, the higher rank first.
    /// </summary>
    public static string HandClass(int a, int b)
    {
        int ra = RankOf(a), rb = RankOf(b);
        if (ra < rb) (ra, rb) = (rb, ra);
        if (ra == rb) return $"{Ranks[ra]}{Ranks[rb]}";
        return $"{Ranks[ra]}{Ranks[rb]}{(SuitOf(a) == SuitOf(b) ? 's' : 'o')}";
    }
}
