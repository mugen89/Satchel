using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.ViewModels;

namespace Satchel.Services;

/// <summary>2.0.0: a contact's birthday or name day, the next one.</summary>
public sealed record Occasion(Contact Contact, string Kind, DateTime Date)
{
    public int Days => (Date - DateTime.Today).Days;
    public string Name => Gifts.OccasionName(Kind);
    /// <summary>"Birthday in 12 days", "Name day tomorrow", "Birthday today".</summary>
    public string Text => Days switch { 0 => $"{Name} today", 1 => $"{Name} tomorrow", _ => $"{Name} in {Days} days" };
}

/// <summary>2.0.0: a gift idea, as a contact's page lists it.</summary>
public sealed record GiftIdeaRow(GiftIdea Gift, string Currency)
{
    public string Title => Gift.Text;
    /// <summary>"about 35.00 € · shop.example".</summary>
    public string Detail => string.Join(" · ", new[]
    {
        Gift.Price is { } p ? "about " + Amounts.Exact(p, Currency) : "",
        Gift.HasLink ? (Uri.TryCreate(Gift.Link, UriKind.Absolute, out var u) ? u.Host.Replace("www.", "") : Gift.Link) : ""
    }.Where(s => s.Length > 0));
    public bool HasDetail => Detail.Length > 0;
    public bool HasLink => Gift.HasLink && Uri.TryCreate(Gift.Link, UriKind.Absolute, out var u) && u.Scheme is "http" or "https";
}

/// <summary>2.0.0: a gift given, as a contact's page lists it — what it cost from its Money entry when it has one.</summary>
public sealed record GiftGiven(GiftIdea Gift, decimal? Cost, bool FromMoney, string Currency)
{
    public string Title => Gift.Text;
    /// <summary>"Birthday 2025 · 35.00 €".</summary>
    public string Detail => string.Join(" · ", new[]
    {
        Gift.GivenOn is { } on ? (Gift.Occasion is "birthday" or "nameday" or "christmas" ? $"{Gifts.OccasionName(Gift.Occasion)} {on.Year}" : Format.Date(on)) : "",
        Cost is { } c ? Amounts.Exact(c, Currency) : ""
    }.Where(s => s.Length > 0));
    /// <summary>"a scarf (35.00 €)", for the reminder.</summary>
    public string Short => Cost is { } c ? $"{Gift.Text} ({Amounts.Exact(c, Currency)})" : Gift.Text;
}

/// <summary>
/// 2.0.0: gift ideas for contacts. The ideas wait on the contact's page; a week before their birthday or name day a
/// reminder says what's coming, the ideas and what was given before. A gift given keeps when, for what and what it cost —
/// from the Money entry that paid for it, when it was added there.
/// </summary>
public static class Gifts
{
    /// <summary>The reminder comes this many days before (or later, up to the day, if Satchel wasn't open).</summary>
    public const int AheadDays = 7;

    public static IReadOnlyList<Choice<string>> OccasionChoices { get; } =
        [new("birthday", "Birthday"), new("nameday", "Name day"), new("christmas", "Christmas"), new("other", "Another day")];

    public static string OccasionName(string kind) => kind switch
    {
        "birthday" => "Birthday",
        "nameday" => "Name day",
        "christmas" => "Christmas",
        _ => "Another day"
    };

    /// <summary>The contact's next birthday and next name day (those it has).</summary>
    public static IEnumerable<Occasion> Next(Contact c)
    {
        if (c.Birthday.HasValue) yield return new Occasion(c, "birthday", c.NextBirthday);
        if (c.HasNameDay) yield return new Occasion(c, "nameday", c.NextNameDay);
    }

    public static Occasion? Soonest(Contact c) => Next(c).OrderBy(o => o.Date).FirstOrDefault();

    /// <summary>
    /// What a gift given on <paramref name="day"/> was most likely for: the birthday or name day within two weeks of it (the
    /// nearer one), Christmas from 15 to 31 December, otherwise another day.
    /// </summary>
    public static string GuessOccasion(Contact c, DateTime day)
    {
        string best = "";
        int bestGap = int.MaxValue;
        void Try(string kind, int month, int dayOfMonth)
        {
            foreach (var year in new[] { day.Year - 1, day.Year, day.Year + 1 })
            {
                var d = new DateTime(year, month, Math.Min(dayOfMonth, DateTime.DaysInMonth(year, month)));
                int gap = Math.Abs((d - day.Date).Days);
                if (gap <= 14 && gap < bestGap) (best, bestGap) = (kind, gap);
            }
        }
        if (c.Birthday is { } b) Try("birthday", b.Month, b.Day);
        if (c.HasNameDay) Try("nameday", c.NameDayMonth, c.NameDayOfMonth);
        if (best.Length > 0) return best;
        return day is { Month: 12, Day: >= 15 } ? "christmas" : "other";
    }

    /// <summary>A contact's ideas (in their order) and the gifts given (newest first), with what each cost.</summary>
    public static async Task<(List<GiftIdea> Ideas, List<GiftGiven> Given)> ForContactAsync(DataStore store, int contactId, string currency)
    {
        var (gifts, paid) = await store.RunAsync(db =>
        {
            var list = db.GiftIdeas.Where(g => g.ContactId == contactId).ToList();
            var ids = list.Where(g => g.MoneyEntryId != null).Select(g => g.MoneyEntryId!.Value).ToList();
            var entries = ids.Count == 0 ? [] : db.MoneyEntries.Where(e => ids.Contains(e.Id)).ToList();
            return (list, entries);
        });
        var ideas = gifts.Where(g => !g.IsGiven).OrderBy(g => g.SortOrder).ThenBy(g => g.CreatedAt).ToList();
        var given = gifts.Where(g => g.IsGiven).OrderByDescending(g => g.GivenOn).ThenByDescending(g => g.Id)
            .Select(g => paid.FirstOrDefault(e => e.Id == g.MoneyEntryId) is { } e
                ? new GiftGiven(g, e.Amount, true, currency)
                : new GiftGiven(g, g.Price, false, currency))
            .ToList();
        return (ideas, given);
    }

    /// <summary>
    /// The reminder's text: "3 gift ideas: a scarf, a book, tickets… · Given before: a mug (12.00 €), a plant" — or what
    /// was given before alone. Empty when there's neither (then there's no reminder).
    /// </summary>
    public static string Summary(IReadOnlyList<GiftIdea> ideas, IReadOnlyList<GiftGiven> given)
    {
        var parts = new List<string>();
        if (ideas.Count > 0)
            parts.Add((ideas.Count == 1 ? "A gift idea: " : $"{ideas.Count} gift ideas: ") + string.Join(", ", ideas.Take(3).Select(i => i.Text)) + (ideas.Count > 3 ? "…" : ""));
        if (given.Count > 0)
            parts.Add("Given before: " + string.Join(", ", given.Take(2).Select(g => g.Short)));
        return string.Join(" · ", parts);
    }
}
