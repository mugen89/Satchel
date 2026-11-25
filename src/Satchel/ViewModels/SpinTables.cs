using System.Globalization;
using Satchel.Controls;
using Satchel.Models;
using Satchel.Services;
using Satchel.Services.Poker;

namespace Satchel.ViewModels;

/// <summary>Number formats and the common tables of the Spin &amp; Go statistics.</summary>
public static class SpinTables
{
    /// <summary>Groups with fewer games than this are drawn faint (too few to say much).</summary>
    public const int FewGames = 10;

    public static string Pct(double? v, string none = "—") => v is { } x ? x.ToString(Math.Abs(x) < 0.1 && x != 0 ? "0.0%" : "0%", CultureInfo.CurrentCulture) : none;
    public static string SignedPct(double? v) => v is { } x ? (x > 0 ? "+" : x < 0 ? "−" : "") + Math.Abs(x).ToString(Math.Abs(x) < 0.1 && x != 0 ? "0.0%" : "0%", CultureInfo.CurrentCulture) : "—";
    public static string Points(double? v) => v is { } x ? (x > 0 ? "+" : x < 0 ? "−" : "") + Math.Abs(x * 100).ToString("0.0", CultureInfo.CurrentCulture) + " pts" : "—";
    public static string Mult(double? v) => v is > 0 and { } x ? x.ToString(x >= 10 ? "0" : "0.0#", CultureInfo.CurrentCulture) + "×" : "—";
    public static string Num(double v, string format = "0.#") => v.ToString(format, CultureInfo.CurrentCulture);
    public static string Minutes(double? m) => m is { } x ? x < 1 ? $"{x * 60:0} s" : x < 90 ? $"{x.ToString("0.#", CultureInfo.CurrentCulture)} min" : $"{(x / 60).ToString("0.#", CultureInfo.CurrentCulture)} h" : "—";
    public static string Hours(double minutes) => minutes < 60 ? $"{minutes:0} min" : $"{(minutes / 60).ToString("0.#", CultureInfo.CurrentCulture)} h";
    public static string Tables(double average) => Math.Abs(average - 1) < 0.05 ? "1 table" : $"{average.ToString("0.#", CultureInfo.CurrentCulture)} tables";
    public static string Plural(int n, string one, string many) => $"{n.ToString("#,0", CultureInfo.CurrentCulture)} {(n == 1 ? one : many)}";
    public static string Day(DateTime d) => d.ToString("d MMM yyyy", CultureInfo.CurrentCulture);
    public static string DayTime(DateTime d) => d.ToString("ddd d MMM, HH:mm", CultureInfo.CurrentCulture);
    public static int Tone(decimal v) => Math.Sign(v);
    public static int Tone(double? v) => v is { } x ? Math.Sign(Math.Round(x, 4)) : 0;

    /// <summary>The tone of a win rate: green above break-even, red below; muted with few games.</summary>
    public static int WinTone(SpinGroup g) => g.Games < FewGames || g.WinRate is not { } p || g.BreakEven is not { } be ? 0 : Math.Sign(Math.Round(p - be, 3));

    /// <summary>
    /// The standard table of groups (an hour, a day, a buy-in…): games, wins, how often you won against break-even, the
    /// net and the return, the return without the multiplier luck, and the average prize pool.
    /// </summary>
    public static StatTable Groups(string title, string firstColumn, IReadOnlyList<SpinGroup> groups, SpinAnalysis a, string note = "", int limit = 0, bool total = false, string empty = "No games here yet")
    {
        int most = groups.Count == 0 ? 0 : groups.Max(g => g.Games);
        var rows = groups.Select(g => GroupRow(g, a, most)).ToList();
        if (total && groups.Count > 1) rows.Add(GroupRow(a.All, a, 0, bold: true));
        return new StatTable
        {
            Title = title,
            Note = note,
            Limit = limit,
            Empty = empty,
            Columns =
            [
                new StatColumn(firstColumn),
                new StatColumn("Games"),
                new StatColumn("Won", "Games won (1st place)"),
                new StatColumn("Win %", "How often you won — the bar's green above break-even"),
                new StatColumn("vs break-even", "Your win rate minus the one you need at the average pool"),
                new StatColumn("Net"),
                new StatColumn("Return", "Net ÷ buy-ins"),
                new StatColumn("Luck-free", "The return if every win had paid the average pool: the multiplier luck taken out"),
                new StatColumn("Avg pool")
            ],
            Rows = rows
        };
    }

    public static StatRow GroupRow(SpinGroup g, SpinAnalysis a, int most, bool bold = false)
    {
        var edge = g.WinRate is { } p && g.BreakEven is { } be ? p - be : (double?)null;
        int winTone = WinTone(g);
        var range = g.WinRange is { } r ? $" · 95% range {r.Low:P0}–{r.High:P0}" : "";
        var tip = $"{g.Name}\n{Plural(g.Games, "game", "games")} · won {g.Wins} ({Pct(g.WinRate)}){range} · net {a.Signed(g.Net)} · luck-free {a.Signed(g.LuckFreeNet)}";
        return new StatRow(
        [
            new StatCell(g.Name, Bar: most > 0 ? (double)g.Games / most : null, BarTone: 2),
            new StatCell(g.Games.ToString("#,0", CultureInfo.CurrentCulture), Sort: g.Games),
            new StatCell(g.Wins.ToString("#,0", CultureInfo.CurrentCulture), Sort: g.Wins),
            new StatCell(Pct(g.WinRate), winTone == 0 ? 0 : winTone, g.WinRate, g.WinRate ?? -1, winTone == 0 ? 2 : winTone),
            new StatCell(Points(edge), winTone, Sort: edge ?? -9),
            new StatCell(a.Signed(g.Net), Tone(g.Net), Sort: (double)g.Net),
            new StatCell(SignedPct(g.Roi), Tone(g.Roi), Sort: g.Roi ?? -9),
            new StatCell(SignedPct(g.LuckFreeRoi), Tone(g.LuckFreeRoi), Sort: g.LuckFreeRoi ?? -9),
            new StatCell(Mult(g.AverageMultiplier), Sort: g.AverageMultiplier ?? 0)
        ], g, tip, Faint: !bold && g.Games < FewGames, Bold: bold);
    }

    /// <summary>Bars of your win rate against break-even for each group (an hour, a weekday).</summary>
    public static List<BarPoint> EdgeBars(IReadOnlyList<SpinGroup> groups, Func<SpinGroup, string> label, double? breakEven)
    {
        int most = groups.Count == 0 ? 1 : Math.Max(1, groups.Max(g => g.Games));
        var be = breakEven ?? 1 / 2.76;
        return groups.Select(g =>
        {
            double edge = (g.WinRate ?? be) - be;
            var detail = $"{g.Name} · {Plural(g.Games, "game", "games")} · won {Pct(g.WinRate)}";
            return new BarPoint(label(g), g.Games == 0 ? 0 : edge, Math.Min(1, Math.Sqrt((double)g.Games / most)), detail, $"{Points(edge)} vs break-even {Pct(be)}");
        }).ToList();
    }

    /// <summary>A small table of counts from the hand histories (VPIP, PFR…) for some groups (positions, stack depths).</summary>
    public static StatTable HandGroups(string title, string firstColumn, IEnumerable<(string Name, PlayerCounts Counts)> groups, string note = "")
    {
        var list = groups.ToList();
        int most = list.Count == 0 ? 0 : list.Max(x => x.Counts.Hands);
        return new StatTable
        {
            Title = title,
            Note = note,
            Columns =
            [
                new StatColumn(firstColumn), new StatColumn("Hands"), new StatColumn("VPIP", "Put chips in on purpose before the flop"),
                new StatColumn("PFR", "Raised before the flop"), new StatColumn("Shove", "Opened all-in when first in"), new StatColumn("Call shove", "Called an all-in before the flop"),
                new StatColumn("Steal", "Opened from the button or small blind"), new StatColumn("bb/100", "Big blinds won per 100 hands")
            ],
            Rows = list.Select(x =>
            {
                var c = x.Counts;
                return new StatRow(
                [
                    new StatCell(x.Name, Bar: most > 0 ? (double)c.Hands / most : null, BarTone: 2),
                    new StatCell(c.Hands.ToString("#,0", CultureInfo.CurrentCulture), Sort: c.Hands),
                    new StatCell(Pct(c.VpipRate), Sort: c.VpipRate ?? -1),
                    new StatCell(Pct(c.PfrRate), Sort: c.PfrRate ?? -1),
                    new StatCell(Pct(c.OpenShoveRate), Sort: c.OpenShoveRate ?? -1),
                    new StatCell(Pct(c.CallShoveRate), Sort: c.CallShoveRate ?? -1),
                    new StatCell(Pct(c.StealRate), Sort: c.StealRate ?? -1),
                    new StatCell(c.BbPer100 is { } bb ? (bb > 0 ? "+" : "") + bb.ToString("0", CultureInfo.CurrentCulture) : "—", Tone(c.BbPer100), Sort: c.BbPer100 ?? -9999)
                ], null, $"{x.Name}\n{Plural(c.Hands, "hand", "hands")} · {(c.NetChips > 0 ? "+" : "")}{c.NetChips:#,0} chips", Faint: c.Hands < 20);
            }).ToList()
        };
    }

    public static string PositionName(string key) => key switch
    {
        "3-BTN" => "Button (3 players)",
        "3-SB" => "Small blind (3 players)",
        "3-BB" => "Big blind (3 players)",
        "2-SB" => "Heads-up: button / small blind",
        "2-BB" => "Heads-up: big blind",
        _ => key.Replace("-", " players · ")
    };

    public static readonly string[] PositionOrder = ["3-BTN", "3-SB", "3-BB", "2-SB", "2-BB"];

    public static string DepthName(string key) => key switch
    {
        "<6" => "Under 6 big blinds",
        "6-10" => "6–10 big blinds",
        "10-15" => "10–15 big blinds",
        "15-20" => "15–20 big blinds",
        _ => "20 big blinds or more"
    };
}
