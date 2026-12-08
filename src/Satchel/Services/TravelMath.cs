using System.Globalization;
using Satchel.Core;
using Satchel.Models;

namespace Satchel.Services;

/// <summary>
/// 2.0.0 Travel: where a trip stands (an idea, coming, under way, past) and how that's said; its days and their lines; times
/// typed and shown; a booking's start and end; the usual packing list; what a cost counts as; the reminder's words.
/// </summary>
public static class TravelMath
{
    /// <summary>An item's day while it's an idea (not on a day yet).</summary>
    public const int IdeaDay = -1;
    /// <summary>The Money category costs go under (found, or made) when none fits.</summary>
    public const string CategoryName = "Travel";
    /// <summary>A trip starting within this many days is said on Today.</summary>
    public const int SoonDays = 7;

    public enum State { Idea, Coming, Now, Past }

    public static State StateOf(Trip t, DateTime today)
    {
        if (t.StartsOn is not { } start) return State.Idea;
        if (today.Date < start.Date) return State.Coming;
        return today.Date > t.LastDay!.Value ? State.Past : State.Now;
    }

    /// <summary>The date of a trip's day (null: an idea's days, the ideas, or not one of its days).</summary>
    public static DateTime? DateOf(Trip t, int day) => day >= 0 && day < t.Days && t.StartsOn is { } s ? s.Date.AddDays(day) : null;

    /// <summary>Which of its days a date is (null: not one of them).</summary>
    public static int? DayOn(Trip t, DateTime date)
    {
        if (t.StartsOn is not { } s) return null;
        int d = (date.Date - s.Date).Days;
        return d >= 0 && d < t.Days ? d : null;
    }

    // ----- words -----

    /// <summary>"12–18 May 2027 · 7 days", "30 Apr – 2 May 2027 · 3 days", "28 Dec 2026 – 3 Jan 2027 · 7 days", "Wed 12 May 2027 · 1 day"; an idea: "3 days · no dates yet".</summary>
    public static string WhenText(Trip t)
    {
        var days = t.Days == 1 ? "1 day" : $"{t.Days} days";
        if (t.StartsOn is not { } start) return days + " · no dates yet";
        var (s, e, c) = (start.Date, t.LastDay!.Value, CultureInfo.CurrentCulture);
        var range = s == e ? s.ToString("ddd d MMM yyyy", c)
            : s.Year != e.Year ? $"{s.ToString("d MMM yyyy", c)} – {e.ToString("d MMM yyyy", c)}"
            : s.Month != e.Month ? $"{s.ToString("d MMM", c)} – {e.ToString("d MMM yyyy", c)}"
            : $"{s.Day}–{e.ToString("d MMM yyyy", c)}";
        return $"{range} · {days}";
    }

    /// <summary>"In 23 days", "In 3 months", "Tomorrow", "Today", "Day 3 of 7", "Ended yesterday", "Ended 2 months ago"; an idea: "An idea — no dates yet".</summary>
    public static string StateText(Trip t, DateTime today)
    {
        today = today.Date;
        switch (StateOf(t, today))
        {
            case State.Idea:
                return "An idea — no dates yet";
            case State.Coming:
                int days = (t.StartsOn!.Value.Date - today).Days;
                return days == 1 ? "Tomorrow" : days < 60 ? $"In {days} days" : "In " + Span(days);
            case State.Now:
                return t.Days == 1 ? "Today" : $"Day {DayOn(t, today)!.Value + 1} of {t.Days}";
            default:
                int ago = (today - t.LastDay!.Value).Days;
                return ago == 1 ? "Ended yesterday" : $"Ended {Span(ago)} ago";
        }
    }

    /// <summary>"5 days", "3 weeks", "2 months", "a year", "3 years".</summary>
    public static string Span(int days) => days < 14 ? $"{days} days" : days < 60 ? $"{days / 7} weeks" : days < 365 ? $"{days / 30} months"
        : days < 730 ? "a year" : $"{days / 365} years";

    /// <summary>"Day 1 · Wed 12 May"; an idea's day: "Day 1"; the ideas: "Ideas — not on a day yet".</summary>
    public static string DayTitle(Trip t, int day) => day < 0 ? "Ideas — not on a day yet"
        : DateOf(t, day) is { } d ? $"Day {day + 1} · {d.ToString("ddd d MMM", CultureInfo.CurrentCulture)}" : $"Day {day + 1}";

    // ----- times -----

    /// <summary>"07:40" (as Satchel shows times).</summary>
    public static string Time(int minutes) => Format.Time(DateTime.Today.AddMinutes(Math.Clamp(minutes, 0, 24 * 60 - 1)));

    /// <summary>
    /// A time typed — "7:40", "07.40", "740", "0740", "7", "19:05", "7:40 pm", "7pm" (and the language's own words for
    /// morning and afternoon) — as minutes after midnight; null: not a time.
    /// </summary>
    public static int? ReadTime(string? text)
    {
        var s = (text ?? "").Trim().ToLowerInvariant().Replace("a.m.", "am").Replace("p.m.", "pm").Replace("a.m", "am").Replace("p.m", "pm");
        bool? pm = null;
        var format = CultureInfo.CurrentCulture.DateTimeFormat;
        foreach (var (word, isPm) in new[] { ("am", false), ("pm", true), (format.AMDesignator.ToLowerInvariant(), false), (format.PMDesignator.ToLowerInvariant(), true) })
        {
            if (word.Length == 0 || !s.EndsWith(word, StringComparison.Ordinal) || s.Length == word.Length) continue;
            pm = isPm;
            s = s[..^word.Length].Trim();
            break;
        }
        s = s.Replace('.', ':');
        if (s.Length == 0) return null;
        int h, m = 0;
        if (s.Contains(':'))
        {
            var parts = s.Split(':');
            if (parts.Length != 2 || parts[0].Length is 0 or > 2 || parts[1].Length is 1 or > 2 || !parts[0].All(char.IsDigit) || !parts[1].All(char.IsDigit)) return null;
            h = int.Parse(parts[0], CultureInfo.InvariantCulture);
            if (parts[1].Length > 0) m = int.Parse(parts[1], CultureInfo.InvariantCulture);
        }
        else if (s.Length <= 4 && s.All(char.IsDigit))
        {
            int n = int.Parse(s, CultureInfo.InvariantCulture);
            (h, m) = s.Length <= 2 ? (n, 0) : (n / 100, n % 100);
        }
        else return null;
        if (pm is bool afternoon)
        {
            // "12 am" is midnight, "12 pm" noon
            if (h is < 1 or > 12) return null;
            h = afternoon ? h % 12 + 12 : h % 12;
        }
        return h is >= 0 and <= 23 && m is >= 0 and <= 59 ? h * 60 + m : null;
    }

    /// <summary>
    /// A plan typed into a day: a time first ("09:30 Tram 28 to the castle", "7:40 pm Dinner", "7pm Dinner") puts it at that
    /// time; a number alone first ("3 museums") isn't a time.
    /// </summary>
    public static (int? Minutes, string Text) ReadPlan(string? text)
    {
        var s = (text ?? "").Trim();
        var words = s.Split(' ', 3, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length >= 2)
        {
            bool looksLikeTime = words[0].Contains(':') || words[0].Contains('.') || words[0].EndsWith("am", StringComparison.OrdinalIgnoreCase)
                                 || words[0].EndsWith("pm", StringComparison.OrdinalIgnoreCase);
            // "7:40 pm Dinner", "9 am Breakfast": the time is two words (it reads only when the second is am or pm)
            if (words.Length == 3 && (words[0].Contains(':') || words[0].Contains('.') || words[0].All(char.IsDigit)) && !words[1].All(char.IsDigit)
                && ReadTime(words[0] + " " + words[1]) is { } two)
                return (two, words[2].Trim());
            if (looksLikeTime && ReadTime(words[0]) is { } at) return (at, s[(s.IndexOf(' ') + 1)..].Trim());
        }
        return (null, s);
    }

    // ----- bookings -----

    public static bool IsTravel(TripItemKind k) => k is TripItemKind.Flight or TripItemKind.Train or TripItemKind.Bus or TripItemKind.Car or TripItemKind.Ferry;

    /// <summary>A booking that has an end of its own: a way of getting somewhere (it arrives) or a stay (it checks out).</summary>
    public static bool HasEnd(TripItemKind k) => IsTravel(k) || k == TripItemKind.Stay;

    /// <summary>A stay's nights (0: not said).</summary>
    public static int Nights(TripItem i) => i.EndDay is int e && i.Day >= 0 && e > i.Day ? e - i.Day : 0;

    /// <summary>When a booking is: "07:40 → 10:15", "22:10 → 06:30 the next day", "Check-in 15:00 · 3 nights", "07:40"; nothing said: "".</summary>
    public static string WhenText(TripItem i)
    {
        string? start = i.Minutes is int m ? Time(m) : null, end = i.EndMinutes is int em ? Time(em) : null;
        if (i.Kind == TripItemKind.Stay)
        {
            int nights = Nights(i);
            return string.Join(" · ", new[] { start != null ? "Check-in " + start : "", nights == 1 ? "1 night" : nights > 1 ? $"{nights} nights" : "" }.Where(s => s.Length > 0));
        }
        if (end == null) return start ?? "";
        var arrives = end + Later(i);
        return start == null ? "Arrives " + arrives : $"{start} → {arrives}";
    }

    /// <summary>" the next day", " on day 4" — when it ends on a later day than it starts.</summary>
    private static string Later(TripItem i)
    {
        int later = i.EndDay is int ed && i.Day >= 0 ? ed - i.Day : 0;
        return later == 1 ? " the next day" : later > 1 ? $" on day {i.EndDay!.Value + 1}" : "";
    }

    /// <summary>
    /// A day's lines: what's on it — by time, those without one after — and the bookings that end on it (an arrival on a
    /// later day, a check-out). Costs aren't on a day (they're in the budget).
    /// </summary>
    public static List<(TripItem Item, bool IsEnd)> LinesOn(IEnumerable<TripItem> items, int day)
    {
        var lines = new List<(TripItem Item, bool IsEnd)>();
        foreach (var i in items)
        {
            if (i.Kind == TripItemKind.Cost) continue;
            if (i.Day == day) lines.Add((i, false));
            else if (day >= 0 && HasEnd(i.Kind) && i.EndDay == day && i.Day >= 0 && i.Day < day) lines.Add((i, true));
        }
        return lines.OrderBy(l => (l.IsEnd ? l.Item.EndMinutes : l.Item.Minutes) ?? 24 * 60).ThenBy(l => l.Item.SortOrder).ThenBy(l => l.Item.Id).ToList();
    }

    /// <summary>
    /// The words under a day's line: a plan's place; a booking's kind, when it arrives (or its nights) and place; for one
    /// ending that day, what it was and when it began.
    /// </summary>
    public static string LineCaption(TripItem i, bool isEnd)
    {
        if (i.Kind == TripItemKind.Plan) return i.Place.Trim();
        var parts = new List<string>();
        if (isEnd)
            parts.Add(i.Kind == TripItemKind.Stay ? "Stay" + (Nights(i) is > 0 and var n ? $" · {n} night{(n == 1 ? "" : "s")}" : "")
                : TripItem.KindName(i.Kind) + (i.Minutes is int m ? $" from {Time(m)}" : "") + (i.Day >= 0 ? $" on day {i.Day + 1}" : ""));
        else
        {
            parts.Add(TripItem.KindName(i.Kind));
            if (i.Kind == TripItemKind.Stay)
            {
                int nights = Nights(i);
                if (nights > 0) parts.Add(nights == 1 ? "1 night" : $"{nights} nights");
            }
            else if (i.EndMinutes is int em) parts.Add("arrives " + Time(em) + Later(i));
        }
        if (i.Place.Trim().Length > 0) parts.Add(i.Place.Trim());
        return string.Join(" · ", parts);
    }

    /// <summary>The first booking of a trip's first day (by time).</summary>
    public static TripItem? FirstBooking(IEnumerable<TripItem> items) =>
        items.Where(i => i.IsBooking && i.Day == 0).OrderBy(i => i.Minutes ?? 24 * 60).ThenBy(i => i.Id).FirstOrDefault();

    // ----- packing -----

    public static IReadOnlyList<string> PackGroups { get; } = ["Documents", "Clothes", "Toiletries", "Tech", "Health", "Other"];

    /// <summary>The usual list, to start a trip's packing from (it isn't changed itself: start from another trip instead).</summary>
    public static IReadOnlyList<(string Group, string Text)> UsualList { get; } =
    [
        ("Documents", "Passport or ID card"), ("Documents", "Tickets and bookings"), ("Documents", "Bank cards and some cash"),
        ("Documents", "Travel insurance"), ("Documents", "Driving licence"),
        ("Clothes", "Underwear"), ("Clothes", "Socks"), ("Clothes", "T-shirts"), ("Clothes", "Trousers or skirts"), ("Clothes", "A warm layer"),
        ("Clothes", "A rain jacket"), ("Clothes", "Sleepwear"), ("Clothes", "Comfortable shoes"),
        ("Toiletries", "Toothbrush and toothpaste"), ("Toiletries", "Deodorant"), ("Toiletries", "Shampoo"), ("Toiletries", "Sun cream"), ("Toiletries", "Razor"),
        ("Tech", "Phone charger"), ("Tech", "Power bank"), ("Tech", "Plug adapter"), ("Tech", "Headphones"),
        ("Health", "Medicines"), ("Health", "Plasters and painkillers"), ("Health", "Glasses or contact lenses"),
        ("Other", "Keys"), ("Other", "Water bottle"), ("Other", "A book"), ("Other", "Sunglasses"), ("Other", "A day bag")
    ];

    /// <summary>A group typed or picked: one of the groups (case aside), else Other.</summary>
    public static string GroupOf(string? name) =>
        PackGroups.FirstOrDefault(g => string.Equals(g, (name ?? "").Trim(), StringComparison.OrdinalIgnoreCase)) ?? "Other";

    /// <summary>A thing typed for the packing list: "Tech: e-reader" goes into Tech; anything else into the group picked.</summary>
    public static (string Group, string Text) ReadPack(string? text, string? picked)
    {
        var s = (text ?? "").Trim();
        int colon = s.IndexOf(':');
        if (colon > 0 && s[(colon + 1)..].Trim().Length > 0
            && PackGroups.FirstOrDefault(g => string.Equals(g, s[..colon].Trim(), StringComparison.OrdinalIgnoreCase)) is { } named)
            return (named, s[(colon + 1)..].Trim());
        return (GroupOf(picked), s);
    }

    /// <summary>"12 of 30 packed", "All 30 packed", "Nothing on the list yet".</summary>
    public static string PackedText(int packed, int all) =>
        all == 0 ? "Nothing on the list yet" : packed >= all ? (all == 1 ? "Packed" : $"All {all} packed") : $"{packed} of {all} packed";

    // ----- money -----

    public static IReadOnlyList<string> CostGroups { get; } = ["Getting there and around", "Stays", "Tickets", "Other"];

    /// <summary>What a cost counts as in the budget.</summary>
    public static string CostGroup(TripItemKind k) => IsTravel(k) ? CostGroups[0] : k switch
    {
        TripItemKind.Stay => CostGroups[1],
        TripItemKind.Ticket => CostGroups[2],
        _ => CostGroups[3]
    };

    /// <summary>
    /// The day Money gets a cost on: a cost on one of the trip's days that has come, that day; anything else — a booking,
    /// usually paid when it was booked, or a day still to come — today.
    /// </summary>
    public static DateTime MoneyDate(Trip t, TripItem i, DateTime today) =>
        i.Kind == TripItemKind.Cost && DateOf(t, i.Day) is { } d && d <= today.Date ? d : today.Date;

    /// <summary>An expense category that fits ("Travel", "Trips", "Holidays"…); none: null (and Money makes "Travel").</summary>
    public static int? CategoryFor(IEnumerable<MoneyCategory> categories)
    {
        string[] words = ["travel", "trip", "holiday", "vacation"];
        return categories.Where(c => c.Kind != LedgerCategoryKind.Income && !c.IsArchived)
            .FirstOrDefault(c => words.Any(w => c.Name.Contains(w, StringComparison.OrdinalIgnoreCase)))?.Id;
    }

    // ----- Today, the reminder -----

    /// <summary>The evening before: "Tomorrow — 4 left to pack · Flight to Lisbon at 07:40", "Tomorrow — all packed", "It starts tomorrow".</summary>
    public static string RemindText(int packed, int all, TripItem? first)
    {
        var parts = new List<string>();
        if (all > 0) parts.Add(packed >= all ? "all packed" : $"{all - packed} left to pack");
        if (first != null) parts.Add(first.Minutes is int m ? $"{first.DisplayTitle} at {Time(m)}" : first.DisplayTitle);
        return parts.Count == 0 ? "It starts tomorrow" : "Tomorrow — " + string.Join(" · ", parts);
    }

    /// <summary>A trip starting soon, on Today: "In 5 days: Lisbon in spring — 12 left to pack", "Tomorrow: Lisbon in spring — all packed".</summary>
    public static string SoonText(Trip t, DateTime today, int packed, int all)
    {
        int days = (t.StartsOn!.Value.Date - today.Date).Days;
        var pack = all == 0 ? "" : packed >= all ? " — all packed" : $" — {all - packed} left to pack";
        return $"{(days == 1 ? "Tomorrow" : $"In {days} days")}: {t.DisplayName}{pack}";
    }
}
