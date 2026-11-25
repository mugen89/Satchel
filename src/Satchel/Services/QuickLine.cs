using System.Globalization;
using System.Text.RegularExpressions;

namespace Satchel.Services;

/// <summary>What one typed line was read as. <see cref="Amount"/> is the line total; <see cref="UnitPrice"/> is set when the price was per piece.</summary>
public sealed record ParsedLine(string? ItemName, decimal Quantity, decimal? Amount, string? Group, decimal? UnitPrice = null)
{
    public bool IsUsable => !string.IsNullOrWhiteSpace(ItemName) || Amount is > 0;

    /// <summary>The echo shown live under the box, so the reading is never a guess.</summary>
    public string Describe(Func<decimal, string> money)
    {
        if (!IsUsable) return "";
        var qty = Quantity == 1 ? "" : $"{Trim(Quantity)} × ";
        var name = string.IsNullOrWhiteSpace(ItemName) ? "(no item)" : ItemName;
        var each = UnitPrice is > 0 && Quantity != 1 ? $" @ {money(UnitPrice.Value)}" : "";
        var amount = Amount is > 0 ? $" = {money(Amount.Value)}" : " = ?";
        var group = string.IsNullOrWhiteSpace(Group) ? "" : $"  [{Group}]";
        return $"{qty}{name}{each}{amount}{group}";
    }

    private static string Trim(decimal d) => d == Math.Floor(d) ? ((long)d).ToString(CultureInfo.InvariantCulture) : d.ToString("0.##", CultureInfo.InvariantCulture);
}

/// <summary>
/// Shorthand for typing a shopping trip one line at a time (from the Finance Tracker):
///   chips 1.85                          → 1 × chips, 1.85
///   2x cigarettes 7.20 / cigarettes x2 7.20 / 3 beer 5.40
///   chips 1.85 #junk                    → filed under "junk"
///   others - 2 packs of cigarettes 7.2  → filed under "others"
///   chips - junk - 1 - 1.85             → item - group - count - amount
///   2x cigarettes @3.60 / 3 beer 2.50 each → a price per piece, multiplied by the count
/// The last number is the line total (as on a receipt), unless it's marked as a price per piece. Either decimal separator works.
/// </summary>
public static partial class QuickLine
{
    [GeneratedRegex(@"#([\p{L}\p{N} _&-]+)$", RegexOptions.IgnoreCase)]
    private static partial Regex GroupTag();

    [GeneratedRegex(@"(?:^|\s)(?:x\s*(\d+(?:[.,]\d+)?)|(\d+(?:[.,]\d+)?)\s*x)(?:\s|$)", RegexOptions.IgnoreCase)]
    private static partial Regex ExplicitCount();

    [GeneratedRegex(@"\d+(?:[.,]\d+)?")]
    private static partial Regex Number();

    [GeneratedRegex(@"^([\p{L}\p{N} _&]+?)\s*[-:]\s*(.+)$")]
    private static partial Regex GroupPrefix();

    [GeneratedRegex(@"^(?:packs?|pcs?|pieces?|bottles?|boxes|box|cans?|bags?|packets?|бр\.?|броя?|кутии|кутия|бутилки?)\s+(?:of\s+)?", RegexOptions.IgnoreCase)]
    private static partial Regex CountWord();

    [GeneratedRegex(@"\s*\b(?:total|amount|for|each|cost)\b\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex TrailingFiller();

    [GeneratedRegex(@"(?:@\s*(\d+(?:[.,]\d+)?)|(\d+(?:[.,]\d+)?)\s*(?:ea|each|apiece|/\s*(?:pc|pcs|piece))\b)", RegexOptions.IgnoreCase)]
    private static partial Regex PerPiece();

    public static ParsedLine Parse(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return new ParsedLine(null, 1, null, null);
        var text = input.Trim();

        // A trailing "#group" names the category.
        string? group = null;
        var tag = GroupTag().Match(text);
        if (tag.Success)
        {
            group = tag.Groups[1].Value.Trim();
            text = text[..tag.Index].Trim();
        }

        // "item - group - count - amount": three or more fields ending in a number are read by position.
        if (Delimited(text, group) is { } dashed) return dashed;

        // A leading "group - rest", unless the rest is only a number ("milk - 2.50" keeps its item).
        if (group == null && GroupPrefix().Match(text) is { Success: true } prefix)
        {
            var rest = prefix.Groups[2].Value.Trim();
            if (Number().Replace(rest, "").Trim(' ', '-', ',', '.', 'x').Length > 0)
            {
                group = prefix.Groups[1].Value.Trim();
                text = rest;
            }
        }

        // An explicit "x2" / "2x".
        decimal quantity = 1;
        var count = ExplicitCount().Match(text);
        if (count.Success)
        {
            var raw = count.Groups[1].Success ? count.Groups[1].Value : count.Groups[2].Value;
            if (TryNumber(raw, out var q) && q > 0) quantity = q;
            text = text.Remove(count.Index, count.Length).Trim();
        }

        // A price per piece comes out first, so the last-number rule doesn't take it for the total.
        var unitPrice = TakePerPiece(ref text);

        decimal? total = null;
        if (unitPrice == null)
        {
            var numbers = Number().Matches(text);
            if (numbers.Count > 0)
            {
                var last = numbers[^1];
                if (TryNumber(last.Value, out var a)) total = a;
                text = text.Remove(last.Index, last.Length).Trim();
            }
        }

        // Without an "x", a leading whole number is the count ("3 beer 5.40"); numbers inside the name stay ("cola 500 ml 2.10").
        if (!count.Success)
        {
            var remaining = Number().Matches(text);
            if (remaining.Count > 0)
            {
                var first = remaining[0];
                if (text[..first.Index].Trim().Length == 0 && TryNumber(first.Value, out var q) && q > 0 && q == Math.Floor(q) && q <= 999)
                {
                    quantity = q;
                    text = text.Remove(first.Index, first.Length).Trim();
                }
            }
        }

        var amount = unitPrice != null ? Math.Round(unitPrice.Value * quantity, 2) : total;
        text = CountWord().Replace(text.TrimStart(), "");
        text = TrailingFiller().Replace(text, "");
        var name = text.Trim(' ', '-', ',', ':', '·', '@').Trim();
        return new ParsedLine(name.Length == 0 ? null : name, quantity, amount, group, unitPrice);
    }

    private static decimal? TakePerPiece(ref string text)
    {
        var m = PerPiece().Match(text);
        if (!m.Success) return null;
        var raw = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value;
        if (!TryNumber(raw, out var price) || price <= 0) return null;
        text = text.Remove(m.Index, m.Length).Trim();
        return price;
    }

    private static ParsedLine? Delimited(string text, string? group)
    {
        var parts = text.Split('-', StringSplitOptions.RemoveEmptyEntries).Select(p => p.Trim()).Where(p => p.Length > 0).ToList();
        if (parts.Count < 3) return null;
        var amountField = parts[^1];
        var unitPrice = TakePerPiece(ref amountField);
        decimal amount = 0;
        if (unitPrice == null)
        {
            amountField = TrailingFiller().Replace(amountField, "").Trim();
            amountField = Number().Match(amountField) is { Success: true } m ? m.Value : amountField;
            if (!TryNumber(amountField, out amount)) return null;
        }
        decimal quantity = 1;
        var groupEnd = parts.Count - 1;
        if (parts.Count >= 4)
        {
            var q = Number().Match(parts[^2]);
            if (q.Success && q.Length == parts[^2].Trim().Length && TryNumber(q.Value, out var n) && n > 0)
            {
                quantity = n;
                groupEnd = parts.Count - 2;
            }
        }
        var g = group ?? (groupEnd > 1 ? string.Join(" - ", parts.Skip(1).Take(groupEnd - 1)) : null);
        if (unitPrice != null) amount = Math.Round(unitPrice.Value * quantity, 2);
        return new ParsedLine(parts[0], quantity, amount, g, unitPrice);
    }

    private static bool TryNumber(string raw, out decimal value) =>
        decimal.TryParse(raw.Replace(',', '.'), NumberStyles.Any, CultureInfo.InvariantCulture, out value);
}
