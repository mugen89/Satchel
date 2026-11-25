using System.Globalization;
using System.Text.Json;
using Satchel.Models;

namespace Satchel.Services.Poker;

/// <summary>
/// A chart made in the Studio: what it shows (a measure), grouped by what (and by what else, for a grid), how it's drawn
/// (bars, columns, lines, a donut, a grid, a table) and how it looks. Kept in the settings by its id; a chart pinned to
/// the Board is a tile there.
/// </summary>
public sealed class SpinChartSpec
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..10];
    public string Name { get; set; } = "";
    public string Metric { get; set; } = "winrate";
    public string GroupBy { get; set; } = "hour";
    /// <summary>The rows of a grid ("weekday" for a weekday × hour grid); "" = none.</summary>
    public string Split { get; set; } = "weekday";
    /// <summary>"bars", "columns", "hbars", "line", "area", "dots", "donut", "heat" or "table".</summary>
    public string Kind { get; set; } = "bars";
    /// <summary>The colour: a slot of the chart palette (0–6).</summary>
    public int Color { get; set; }
    /// <summary>Green above the line and red below it, instead of one colour.</summary>
    public bool ToneBySign { get; set; } = true;
    public bool Values { get; set; }
    public bool Grid { get; set; } = true;
    public bool Rounded { get; set; } = true;
    public bool SortByValue { get; set; }
    /// <summary>Groups with fewer games are left out.</summary>
    public int MinGames { get; set; }
    /// <summary>Add each group to the ones before (a running total).</summary>
    public bool Cumulative { get; set; }
    /// <summary>A moving average over this many groups (0 = none).</summary>
    public int Smooth { get; set; }
    /// <summary>The break-even line (win rate) or the zero line.</summary>
    public bool BreakEven { get; set; } = true;
    public int Height { get; set; } = 260;
    /// <summary>Only the first so many groups (after sorting); 0 = all.</summary>
    public int Top { get; set; }

    public SpinChartSpec Copy() => JsonSerializer.Deserialize<SpinChartSpec>(JsonSerializer.Serialize(this))!;

    public static List<SpinChartSpec> ReadAll(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try { return JsonSerializer.Deserialize<List<SpinChartSpec>>(json) ?? []; }
        catch (JsonException) { return []; }
    }

    public static string WriteAll(IEnumerable<SpinChartSpec> specs) => JsonSerializer.Serialize(specs.ToList());
}

/// <summary>How a measure is written and drawn.</summary>
public enum MetricUnit { Count, Money, Percent, Points, Times, Number }

/// <summary>A measure of a group of games.</summary>
public sealed record SpinMetric(string Key, string Name, MetricUnit Unit, Func<SpinGroup, SpinAnalysis, double?> Value, bool Share = false, bool Diverging = false, string Note = "");

/// <summary>A way to group games: its groups in their natural order.</summary>
public sealed record SpinDimension(string Key, string Name, Func<SpinAnalysis, IReadOnlyList<SpinGroup>> Groups, bool Ordered = true);

/// <summary>A point of a Studio chart: a group's label, its value, how much it counts (games), the text and the tooltip.</summary>
public sealed record StudioPoint(string Label, double Value, double Weight, string ValueText, string Detail);

/// <summary>A Studio chart ready to draw: points, a reference line, how to write values on the axis.</summary>
public sealed class StudioSeries
{
    public IReadOnlyList<StudioPoint> Points { get; init; } = [];
    /// <summary>A reference line (break-even, zero); null = none.</summary>
    public double? Line { get; init; }
    public string LineLabel { get; init; } = "";
    public MetricUnit Unit { get; init; }
    public string Currency { get; init; } = "USD";
    public bool Diverging { get; init; }
    public string Empty { get; init; } = "No games here yet";

    public string Tick(double v) => SpinMetrics.Format(v, Unit, Currency, compact: true);
}

/// <summary>
/// The Studio's measures and groupings, and how a chart spec becomes something to draw from an analysis.
/// </summary>
public static class SpinMetrics
{
    public static readonly IReadOnlyList<SpinMetric> Metrics =
    [
        new("winrate", "Win rate", MetricUnit.Percent, (g, _) => g.WinRate, Note: "how often you won — the line is break-even"),
        new("edge", "Win rate vs break-even", MetricUnit.Points, (g, _) => g.WinRate is { } p && g.BreakEven is { } be ? p - be : null, Diverging: true),
        new("net", "Net", MetricUnit.Money, (g, _) => (double)g.Net, Diverging: true),
        new("roi", "Return (ROI)", MetricUnit.Percent, (g, _) => g.Roi, Diverging: true),
        new("luckfree", "Net without multiplier luck", MetricUnit.Money, (g, _) => (double)g.LuckFreeNet, Diverging: true),
        new("luckfreeroi", "Return without multiplier luck", MetricUnit.Percent, (g, _) => g.LuckFreeRoi, Diverging: true),
        new("netbi", "Net in buy-ins", MetricUnit.Number, (g, _) => g.NetBuyIns, Diverging: true),
        new("games", "Games", MetricUnit.Count, (g, _) => g.Games, Share: true),
        new("wins", "Wins", MetricUnit.Count, (g, _) => g.Wins, Share: true),
        new("buyins", "Bought in", MetricUnit.Money, (g, _) => (double)g.BuyIns, Share: true),
        new("prizes", "Prizes won", MetricUnit.Money, (g, _) => (double)g.Prizes, Share: true),
        new("avgpool", "Average prize pool", MetricUnit.Times, (g, _) => g.AverageMultiplier),
        new("avgplace", "Average place", MetricUnit.Number, (g, _) => g.AveragePlace),
        new("hureach", "Reached heads-up", MetricUnit.Percent, (g, _) => g.HeadsUpReached),
        new("huwin", "Won the heads-up", MetricUnit.Percent, (g, _) => g.HeadsUpWon),
        new("third", "Out first (3rd)", MetricUnit.Percent, (g, _) => g.Games > 0 ? (double)g.Thirds / g.Games : null),
        new("minutes", "Minutes a game", MetricUnit.Number, (g, _) => g.AverageMinutes),
        new("tables", "Tables at once", MetricUnit.Number, (g, _) => g.AverageTables),
        new("hands", "Hands a game", MetricUnit.Number, (g, _) => g.Rows.Count(r => r.Game.Hands > 0) is > 0 and var n ? (double)g.Hands / n : null),
    ];

    public static readonly IReadOnlyList<SpinDimension> Dimensions =
    [
        new("hour", "Hour of the day", a => Full(a.ByHour(), 24, i => $"{i:00}:00")),
        new("window", "Three-hour windows", a => a.ByHourWindow()),
        new("part", "Part of the day", a => a.ByPartOfDay()),
        new("weekday", "Weekday", a => Full(a.ByWeekday(), 7, SpinAnalysis.WeekdayName)),
        new("weekend", "Weekdays and weekends", a => a.ByWeekend()),
        new("day", "Day", a => a.ByDay().Reverse().ToList()),
        new("week", "Week", a => a.ByWeek().Reverse().ToList()),
        new("month", "Month", a => a.ByMonth().Reverse().ToList()),
        new("buyin", "Buy-in", a => a.ByLevel()),
        new("pool", "Prize pool", a => a.ByMultiplier()),
        new("place", "Place", a => a.ByPlace()),
        new("tables", "Tables at once", a => a.ByTables()),
        new("sessiontime", "Time into the session", a => a.BySessionTime()),
        new("gamenumber", "Game number in the session", a => a.ByGameNumber()),
        new("sessionlength", "Session length", a => a.BySessionLength()),
        new("dayvolume", "Games that day", a => a.ByDayVolume()),
        new("gameofday", "Game number in the day", a => a.ByGameOfDay()),
        new("runbefore", "After wins and losses", a => a.ByRunBefore()),
        new("prevpool", "After a big pool", a => a.ByPreviousPool()),
        new("break", "Break before the game", a => a.ByBreak()),
        new("length", "Length of the game", a => a.ByLength()),
        new("huchips", "Your chips at heads-up", HeadsUpChips),
        new("firstko", "The first knockout", FirstKnockout, Ordered: false),
        new("site", "Site", a => a.BySite()),
        new("country", "Opponents' country", Countries, Ordered: false),
        new("region", "Opponents' region", Regions, Ordered: false),
        new("opponent", "Opponent (most met)", Opponents, Ordered: false),
        new("game", "Game by game", a => a.Rows.OrderBy(r => r.End).Select((r, i) => SpinGroup.Of($"{i + 1}", [r], i)).ToList()),
    ];

    /// <summary>The kinds of chart: key, name.</summary>
    public static readonly IReadOnlyList<(string Key, string Name)> Kinds =
        [("bars", "Bars"), ("columns", "Columns"), ("hbars", "Horizontal bars"), ("line", "Line"), ("area", "Area"), ("dots", "Dots"), ("donut", "Donut"), ("heat", "Grid"), ("table", "Table")];

    public static SpinMetric Metric(string key) => Metrics.FirstOrDefault(m => m.Key == key) ?? Metrics[0];
    public static SpinDimension Dimension(string key) => Dimensions.FirstOrDefault(d => d.Key == key) ?? Dimensions[0];

    /// <summary>Every slot 0…n−1 (hours, weekdays) even without games, so the chart keeps its shape.</summary>
    private static IReadOnlyList<SpinGroup> Full(IReadOnlyList<SpinGroup> groups, int n, Func<int, string> name) =>
        Enumerable.Range(0, n).Select(i => groups.FirstOrDefault(g => (int)g.Order == i) ?? SpinGroup.Of(name(i), [], i)).ToList();

    private static IReadOnlyList<SpinGroup> Countries(SpinAnalysis a) =>
        SpinPeople.CountriesOf(a).Select(c => SpinGroup.Of(c.Country, c.Games)).ToList();

    private static IReadOnlyList<SpinGroup> Regions(SpinAnalysis a) =>
        SpinPeople.Regions(a).Select(c => SpinGroup.Of(c.Country, c.Games)).ToList();

    /// <summary>Heads-ups by your share of the chips when they began (1.4.10 hand summaries).</summary>
    private static IReadOnlyList<SpinGroup> HeadsUpChips(SpinAnalysis a)
    {
        var bins = new (string Name, double From, double To)[] { ("Under 25%", 0, 0.25), ("25–40%", 0.25, 0.4), ("40–60%", 0.4, 0.6), ("60–75%", 0.6, 0.75), ("75%+", 0.75, 1.01) };
        var rows = a.Rows.Where(r => r.Place is 1 or 2 && r.Hands?.Summary is { Version: >= 5, HeadsUpShare: >= 0 }).ToList();
        return bins.Select((b, i) => SpinGroup.Of(b.Name, rows.Where(r => r.Hands!.Summary.HeadsUpShare >= b.From && r.Hands!.Summary.HeadsUpShare < b.To), i)).ToList();
    }

    /// <summary>Games by who made the first knockout: you, someone else, or you went out first (1.4.10 hand summaries).</summary>
    private static IReadOnlyList<SpinGroup> FirstKnockout(SpinAnalysis a)
    {
        var rows = a.Rows.Where(r => r.Hands?.Summary is { Version: >= 5, FirstOut.Length: > 0 } s && s.Hero.Length > 0).ToList();
        return
        [
            SpinGroup.Of("You made it", rows.Where(r => r.Hands!.Summary is var s && s.FirstOut != s.Hero && s.FirstOutBy == s.Hero), 0),
            SpinGroup.Of("Someone else made it", rows.Where(r => r.Hands!.Summary is var s && s.FirstOut != s.Hero && s.FirstOutBy != s.Hero), 1),
            SpinGroup.Of("You went out first", rows.Where(r => r.Hands!.Summary.FirstOut == r.Hands.Summary.Hero), 2),
        ];
    }

    private static IReadOnlyList<SpinGroup> Opponents(SpinAnalysis a) =>
        SpinPeople.Opponents(a).Take(20).Select(o => SpinGroup.Of(o.Name, o.Games)).ToList();

    public static string Format(double v, MetricUnit unit, string currency, bool compact = false, bool signed = false)
    {
        string sign = signed && v > 0 ? "+" : "";
        return unit switch
        {
            MetricUnit.Money => compact ? (v < 0 ? "−" : sign) + Amounts.Symbol(currency) + Math.Abs(v).ToString(Math.Abs(v) >= 1000 ? "#,0" : "#,0.##", CultureInfo.CurrentCulture)
                : (v == 0 ? Amounts.Exact(0, currency) : signed ? Amounts.Signed((decimal)v, currency) : Amounts.Exact((decimal)v, currency)),
            MetricUnit.Percent => (v < 0 ? "−" : sign) + Math.Abs(v * 100).ToString(compact ? "0" : "0.#", CultureInfo.CurrentCulture) + "%",
            MetricUnit.Points => (v < 0 ? "−" : v > 0 ? "+" : "") + Math.Abs(v * 100).ToString("0.#", CultureInfo.CurrentCulture) + " pts",
            MetricUnit.Times => v.ToString(v >= 10 ? "0" : "0.0#", CultureInfo.CurrentCulture) + "×",
            MetricUnit.Count => v.ToString("#,0", CultureInfo.CurrentCulture),
            _ => (v < 0 ? "−" : sign) + Math.Abs(v).ToString(compact ? "0.#" : "0.##", CultureInfo.CurrentCulture)
        };
    }

    /// <summary>The groups of a spec with their values, sorted, filtered and cut as the spec says.</summary>
    public static List<(SpinGroup Group, double Value)> Values(SpinChartSpec spec, SpinAnalysis a)
    {
        var metric = Metric(spec.Metric);
        var dimension = Dimension(spec.GroupBy);
        var list = dimension.Groups(a).Where(g => g.Games >= Math.Max(spec.MinGames, 0) || (g.Games == 0 && spec.MinGames <= 0))
            .Select(g => (Group: g, Value: metric.Value(g, a))).ToList();
        // a value that isn't there (no games) draws as nothing, except in a running total
        var values = list.Select(x => (x.Group, Value: x.Value ?? (spec.Cumulative ? 0 : double.NaN))).ToList();
        if (spec.SortByValue) values = values.Where(v => !double.IsNaN(v.Value)).OrderByDescending(v => v.Value).ToList();
        if (spec.Top > 0) values = values.Take(spec.Top).ToList();
        if (spec.Cumulative)
        {
            double run = 0;
            for (int i = 0; i < values.Count; i++)
            {
                if (!double.IsNaN(values[i].Value)) run += values[i].Value;
                values[i] = (values[i].Group, run);
            }
        }
        if (spec.Smooth > 1)
        {
            var raw = values.Select(v => v.Value).ToList();
            for (int i = 0; i < values.Count; i++)
            {
                var window = raw.Skip(Math.Max(0, i - spec.Smooth + 1)).Take(Math.Min(spec.Smooth, i + 1)).Where(x => !double.IsNaN(x)).ToList();
                values[i] = (values[i].Group, window.Count > 0 ? window.Average() : double.NaN);
            }
        }
        return values;
    }

    /// <summary>A spec drawn as a series (bars, columns, lines).</summary>
    public static StudioSeries Series(SpinChartSpec spec, SpinAnalysis a)
    {
        var metric = Metric(spec.Metric);
        var values = Values(spec, a);
        int most = values.Count == 0 ? 1 : Math.Max(1, values.Max(v => v.Group.Games));
        var points = values.Select(v => new StudioPoint(Short(v.Group.Name, spec.GroupBy), double.IsNaN(v.Value) ? 0 : v.Value,
            v.Group.Games == 0 ? 0 : Math.Min(1, Math.Sqrt((double)v.Group.Games / most)),
            double.IsNaN(v.Value) ? "—" : Format(v.Value, metric.Unit, a.Currency, signed: metric.Diverging),
            $"{v.Group.Name} · {SpinTablesText.Games(v.Group.Games)}" + (v.Group.Games > 0 ? $" · won {v.Group.WinRate:P0}" : ""))).ToList();
        double? line = null;
        string label = "";
        if (spec.BreakEven)
        {
            if (metric.Key == "winrate" && a.All.BreakEven is { } be) { line = be; label = "break-even"; }
            else if (metric.Diverging || spec.Cumulative) { line = 0; label = ""; }
        }
        return new StudioSeries
        {
            Points = points,
            Line = line,
            LineLabel = label,
            Unit = metric.Unit,
            Currency = a.Currency,
            Diverging = metric.Diverging || spec.Cumulative && metric.Diverging,
            Empty = a.Rows.Count == 0 ? "No games in this view yet" : "Nothing to show with these settings"
        };
    }

    /// <summary>Axis labels short enough to fit: "09:00" → "09", "Monday" → "Mon".</summary>
    private static string Short(string name, string dimension) => dimension switch
    {
        "hour" => name.Length >= 2 ? name[..2] : name,
        "weekday" => name.Length > 3 ? name[..3] : name,
        _ => name
    };

    /// <summary>A grid: the spec's Split down the side, its GroupBy across.</summary>
    public static (List<Controls.HeatCell> Cells, List<string> Rows, List<string> Columns) Heat(SpinChartSpec spec, SpinAnalysis a)
    {
        var metric = Metric(spec.Metric);
        var across = Dimension(spec.GroupBy).Groups(a);
        var down = Dimension(spec.Split.Length > 0 ? spec.Split : "weekday").Groups(a);
        var cells = new List<Controls.HeatCell>();
        var values = new double?[down.Count, across.Count];
        var games = new int[down.Count, across.Count];
        for (int r = 0; r < down.Count; r++)
        {
            var rowSet = down[r].Rows.ToHashSet();
            for (int c = 0; c < across.Count; c++)
            {
                var both = SpinGroup.Of("", across[c].Rows.Where(rowSet.Contains));
                games[r, c] = both.Games;
                values[r, c] = both.Games >= Math.Max(1, spec.MinGames) ? metric.Value(both, a) : null;
            }
        }
        // centred on break-even (win rate) or zero (results); otherwise from the smallest to the biggest
        double centre = metric.Key == "winrate" ? a.All.BreakEven ?? 0 : 0;
        bool around = metric.Key == "winrate" || metric.Diverging;
        var present = values.Cast<double?>().Where(v => v != null).Select(v => v!.Value).ToList();
        double spread = present.Count == 0 ? 1 : around ? Math.Max(1e-9, present.Max(v => Math.Abs(v - centre))) : Math.Max(1e-9, present.Max());
        int mostGames = Math.Max(1, games.Cast<int>().DefaultIfEmpty(1).Max());
        for (int r = 0; r < down.Count; r++)
            for (int c = 0; c < across.Count; c++)
            {
                var v = values[r, c];
                double? shade = v is { } x ? (around ? (x - centre) / spread : x / spread) : null;
                var tip = $"{down[r].Name} · {across[c].Name}\n" + (v is { } y ? $"{Format(y, metric.Unit, a.Currency, signed: metric.Diverging)} · {SpinTablesText.Games(games[r, c])}" : "no games");
                cells.Add(new Controls.HeatCell(r, c, shade, Math.Sqrt((double)games[r, c] / mostGames), "", tip));
            }
        return (cells, down.Select(g => Short(g.Name, spec.Split)).ToList(), across.Select(g => Short(g.Name, spec.GroupBy)).ToList());
    }

    /// <summary>A donut: each group's share of the measure (games, wins, money in…), the biggest six and the rest.</summary>
    public static List<Controls.ChartSlice> Donut(SpinChartSpec spec, SpinAnalysis a)
    {
        var metric = Metric(spec.Metric);
        var values = Values(spec, a).Where(v => !double.IsNaN(v.Value) && v.Value > 0).OrderByDescending(v => v.Value).ToList();
        var slices = values.Take(6).Select((v, i) => new Controls.ChartSlice(v.Group.Name, v.Value, (spec.Color + i) % Controls.ChartPalette.Slots, Format(v.Value, metric.Unit, a.Currency))).ToList();
        if (values.Count > 6)
        {
            double rest = values.Skip(6).Sum(v => v.Value);
            slices.Add(new Controls.ChartSlice("Other", rest, -1, Format(rest, metric.Unit, a.Currency)));
        }
        return slices;
    }

    /// <summary>A table: each group with its games, wins and the measure.</summary>
    public static Controls.StatTable Table(SpinChartSpec spec, SpinAnalysis a)
    {
        var metric = Metric(spec.Metric);
        var values = Values(spec, a);
        int most = values.Count == 0 ? 1 : Math.Max(1, values.Max(v => v.Group.Games));
        return new Controls.StatTable
        {
            Title = spec.Name,
            Columns = [new Controls.StatColumn(Dimension(spec.GroupBy).Name), new Controls.StatColumn("Games"), new Controls.StatColumn("Won"), new Controls.StatColumn(metric.Name)],
            Rows = values.Select(v => new Controls.StatRow(
            [
                new Controls.StatCell(v.Group.Name, Bar: (double)v.Group.Games / most, BarTone: 2),
                new Controls.StatCell(v.Group.Games.ToString("#,0", CultureInfo.CurrentCulture), Sort: v.Group.Games),
                new Controls.StatCell(v.Group.Wins.ToString("#,0", CultureInfo.CurrentCulture), Sort: v.Group.Wins),
                new Controls.StatCell(double.IsNaN(v.Value) ? "—" : Format(v.Value, metric.Unit, a.Currency, signed: metric.Diverging),
                    metric.Diverging && !double.IsNaN(v.Value) ? Math.Sign(Math.Round(v.Value, 6)) : 0, Sort: double.IsNaN(v.Value) ? double.MinValue : v.Value)
            ], null, "", Faint: v.Group.Games < 10)).ToList()
        };
    }

    /// <summary>Starter charts for the Studio (and the Board).</summary>
    public static List<SpinChartSpec> Starters() =>
    [
        new() { Id = "s-hour", Name = "Win rate by hour", Metric = "winrate", GroupBy = "hour", Kind = "columns", Color = 0, ToneBySign = true },
        new() { Id = "s-weekday", Name = "Net by weekday", Metric = "net", GroupBy = "weekday", Kind = "bars" },
        new() { Id = "s-running", Name = "Running total, day by day", Metric = "net", GroupBy = "day", Kind = "area", Cumulative = true, Color = 0, ToneBySign = false },
        new() { Id = "s-pools", Name = "The pools you drew", Metric = "games", GroupBy = "pool", Kind = "donut", Color = 0 },
        new() { Id = "s-heat", Name = "Win rate, day × hour", Metric = "winrate", GroupBy = "hour", Split = "weekday", Kind = "heat" },
        new() { Id = "s-country", Name = "Win rate against each country", Metric = "winrate", GroupBy = "country", Kind = "hbars", SortByValue = true, MinGames = 3, Top = 12 },
    ];
}

/// <summary>Small words shared with the tables.</summary>
public static class SpinTablesText
{
    public static string Games(int n) => n == 1 ? "1 game" : $"{n.ToString("#,0", CultureInfo.CurrentCulture)} games";
}
