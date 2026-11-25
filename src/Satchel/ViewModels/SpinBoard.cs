using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Behaviors;
using Satchel.Controls;
using Satchel.Models;
using Satchel.Services;
using Satchel.Services.Poker;
using static Satchel.ViewModels.SpinTables;

namespace Satchel.ViewModels;

// ===================== what a tile (or the Studio's preview) shows =====================

/// <summary>What a tile shows. Charts take their height from the tile (or their own, outside a tile).</summary>
public abstract partial class SpinTileContent : ObservableObject
{
    public SpinTile? Tile { get; set; }
    /// <summary>The height outside a tile.</summary>
    public double OwnHeight { get; init; } = 240;
    public double ChartHeight => Tile?.ChartHeight ?? OwnHeight;
    public void HeightChanged() => OnPropertyChanged(nameof(ChartHeight));
}

public sealed class FigureContent : SpinTileContent { public MoneyStat Stat { get; init; } = new("", "", ""); }
public sealed class FiguresContent : SpinTileContent { public IReadOnlyList<MoneyStat> Stats { get; init; } = []; }
public sealed class CurveContent : SpinTileContent
{
    public IReadOnlyList<ProfitPoint> Points { get; init; } = [];
    public string Currency { get; init; } = "USD";
    public string ExpectedLabel { get; init; } = "without multiplier luck";
}
public sealed class ChipsContent : SpinTileContent { public IReadOnlyList<ProfitPoint> Points { get; init; } = []; }
public sealed class BarsContent : SpinTileContent
{
    public IReadOnlyList<BarPoint> Points { get; init; } = [];
    public string Unit { get; init; } = "%";
    public string ZeroLabel { get; init; } = "";
}
public sealed class StudioContent : SpinTileContent
{
    public StudioSeries Series { get; init; } = new();
    public SpinChartSpec Spec { get; init; } = new();
    public bool Horizontal => Spec.Kind == "hbars";
}
public sealed class DonutContent : SpinTileContent
{
    public IReadOnlyList<ChartSlice> Slices { get; init; } = [];
    public string Center { get; init; } = "";
    public string Caption { get; init; } = "";
}
public sealed class HeatContent : SpinTileContent
{
    public IReadOnlyList<HeatCell> Cells { get; init; } = [];
    public IReadOnlyList<string> Rows { get; init; } = [];
    public IReadOnlyList<string> Columns { get; init; } = [];
    public bool Square { get; init; }
    public bool CellText { get; init; }
    public bool Sequential { get; init; }
    public double MaxCell { get; init; } = 46;
}
public sealed class TableContent : SpinTileContent { public StatTable Table { get; init; } = new(); }
public sealed class InsightsContent : SpinTileContent
{
    public IReadOnlyList<SpinInsight> Insights { get; init; } = [];
    public string Empty { get; init; } = "";
    public bool HasInsights => Insights.Count > 0;
}

// ===================== a tile =====================

/// <summary>A tile on the Board: what it is, how wide (columns) and tall (0 = as tall as its content), and what it shows.</summary>
public sealed partial class SpinTile : ObservableObject
{
    public SpinTile(SpinBoardPage owner, string key, string title, string glyph, int span, double height)
    {
        Owner = owner;
        Key = key;
        _title = title;
        Glyph = glyph;
        _span = span;
        _height = height;
    }

    public SpinBoardPage Owner { get; }
    public string Key { get; }
    public string Glyph { get; }
    [ObservableProperty] private string _title;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SizeText))]
    private int _span;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FrameHeight), nameof(ChartHeight), nameof(SizeText), nameof(IsFixedHeight))]
    private double _height;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsWiggling))]
    private bool _isResizing;

    [ObservableProperty] private SpinTileContent? _content;

    public double FrameHeight => Height > 0 ? Height : double.NaN;
    public bool IsFixedHeight => Height > 0;
    /// <summary>A chart's height in the tile: the tile's less its header, or a default while it fits its content.</summary>
    public double ChartHeight => Height > 0 ? Math.Max(80, Height - 78) : 230;
    public bool IsWiggling => Owner.IsArranging && !IsResizing;
    public string SizeText => (Span == 1 ? "1 column" : $"{Span} columns") + " · " + (Height > 0 ? $"{Height:0} px tall" : "fits the content");
    public bool IsChart => Key.StartsWith(SpinBoardPage.ChartPrefix, StringComparison.Ordinal);

    partial void OnHeightChanged(double value) => Content?.HeightChanged();

    partial void OnContentChanged(SpinTileContent? value)
    {
        if (value != null) value.Tile = this;
    }

    public void NotifyArranging() => OnPropertyChanged(nameof(IsWiggling));
}

/// <summary>A tile that can be added: built in, or a chart from the Studio.</summary>
public sealed record SpinTileChoice(string Key, string Title, string Glyph, string Group);

/// <summary>Where a tile sits and its size (saved in the settings).</summary>
public sealed class SpinTileState
{
    public string Key { get; set; } = "";
    public int Span { get; set; } = 1;
    public double Height { get; set; }
}

// ===================== the Board =====================

/// <summary>
/// Spin &amp; Go → Board: your own page of tiles — figures, charts, tables, findings and the Studio's charts — moved by
/// dragging, sized from the corner, added and hidden as you like. Kept in the settings.
/// </summary>
public sealed partial class SpinBoardPage(GambleSpinsViewModel owner) : SpinPage(owner)
{
    public const string ChartPrefix = "chart:";
    public const double MinHeight = 120, MaxHeight = 1400;
    private SpinAnalysis? _analysis;
    private GambleData? _data;
    private HeroHandStats? _hero;
    private SpinEndings? _endings;
    private SpinCards? _cards;

    public override string Key => "board";
    public override string Title => "Board";
    public override string Glyph => Glyphs.Tiles;

    public ObservableCollection<SpinTile> Tiles { get; } = [];
    [ObservableProperty] private bool _isArranging;
    [ObservableProperty] private IReadOnlyList<SpinTileChoice> _available = [];

    public bool HasAvailable => Available.Count > 0;
    partial void OnAvailableChanged(IReadOnlyList<SpinTileChoice> value) => OnPropertyChanged(nameof(HasAvailable));

    partial void OnIsArrangingChanged(bool value)
    {
        foreach (var t in Tiles) t.NotifyArranging();
    }

    // ----- the tiles there are -----

    private sealed record Def(string Key, string Title, string Glyph, string Group, int Span, double Height);

    private static readonly Def[] Builtins =
    [
        new("net", "Net", Glyphs.Cash, "Figures", 1, 0),
        new("won", "Games won", Glyphs.Target, "Figures", 1, 0),
        new("luckfree", "Without the multiplier luck", Glyphs.Lightning, "Figures", 1, 0),
        new("pools", "Prize pools", Glyphs.Diamond, "Figures", 1, 0),
        new("pace", "Pace", Glyphs.Clock, "Figures", 1, 0),
        new("headsup", "Heads-up", Glyphs.People, "Figures", 1, 0),
        new("sure", "How sure", Glyphs.Info, "Figures", 1, 0),
        new("streak", "Streak now", Glyphs.Repeat, "Figures", 1, 0),
        new("fees", "Fees paid", Glyphs.Cash, "Figures", 1, 0),
        new("allinluck", "All-in luck", Glyphs.Diamond, "Figures", 1, 0),
        new("vpip", "VPIP / PFR", Glyphs.Diamond, "Figures", 1, 0),
        new("huedge", "Heads-up beyond your chips", Glyphs.People, "Figures", 1, 0),
        new("knockouts", "Knockouts", Glyphs.People, "Figures", 1, 0),
        new("cardluck", "Your cards", Glyphs.Card, "Figures", 1, 0),
        new("combos", "Every starting hand", Glyphs.Checklist, "Figures", 1, 0),
        new("curve", "Running total", Glyphs.Market, "Charts", 2, 320),
        new("hourbars", "By hour of the day", Glyphs.Clock, "Charts", 2, 280),
        new("weekbars", "By weekday", Glyphs.Calendar, "Charts", 2, 280),
        new("heat", "Day and hour", Glyphs.Grid, "Charts", 4, 0),
        new("daybars", "Day by day", Glyphs.Calendar, "Charts", 2, 260),
        new("poolsdonut", "Pools you drew", Glyphs.PieChart, "Charts", 1, 0),
        new("placesdonut", "Where you finished", Glyphs.PieChart, "Charts", 1, 0),
        new("countriesdonut", "Opponents' countries", Glyphs.Globe, "Charts", 1, 0),
        new("chips", "Chips hand by hand", Glyphs.Market, "Charts", 2, 300),
        new("handgrid", "Starting hands", Glyphs.Grid, "Charts", 2, 0),
        new("rangegrid", "Your shoving range", Glyphs.Grid, "Charts", 2, 0),
        new("findings", "When you play best", Glyphs.Lightning, "Lists", 2, 0),
        new("buyins", "Every buy-in", Glyphs.List, "Tables", 4, 0),
        new("opponents", "Opponents met most", Glyphs.People, "Tables", 2, 0),
        new("countries", "Countries", Glyphs.Globe, "Tables", 2, 0),
        new("recent", "Latest games", Glyphs.List, "Tables", 2, 0),
        new("allinbuckets", "All-ins by equity", Glyphs.Diamond, "Tables", 2, 0),
        new("streets", "Street by street", Glyphs.List, "Tables", 2, 0),
        new("hushare", "Heads-up by your chips", Glyphs.People, "Tables", 2, 0),
        new("dealt", "What you were dealt", Glyphs.Card, "Tables", 2, 0),
    ];

    private static readonly SpinTileState[] DefaultLayout =
    [
        new() { Key = "net" }, new() { Key = "won" }, new() { Key = "luckfree" }, new() { Key = "pools" },
        new() { Key = "curve", Span = 2, Height = 320 }, new() { Key = "findings", Span = 2 },
        new() { Key = "hourbars", Span = 2, Height = 280 }, new() { Key = "weekbars", Span = 2, Height = 280 },
        new() { Key = "heat", Span = 4 }, new() { Key = "buyins", Span = 4 },
        new() { Key = "opponents", Span = 2 }, new() { Key = "countriesdonut" }, new() { Key = "poolsdonut" },
    ];

    private List<SpinChartSpec> Charts => SpinChartSpec.ReadAll(Owner.Owner.Settings.Current.SpinCharts);

    private SpinTile? Make(string key, int span, double height)
    {
        if (Builtins.FirstOrDefault(d => d.Key == key) is { } def)
            return new SpinTile(this, key, def.Title, def.Glyph, Math.Clamp(span > 0 ? span : def.Span, 1, 4), height);
        if (key.StartsWith(ChartPrefix, StringComparison.Ordinal) && Charts.FirstOrDefault(c => ChartPrefix + c.Id == key) is { } spec)
            return new SpinTile(this, key, spec.Name.Length > 0 ? spec.Name : "Chart", Glyphs.Palette, Math.Clamp(span > 0 ? span : 2, 1, 4), height);
        return null;
    }

    private void Load()
    {
        var json = Owner.Owner.Settings.Current.SpinBoard;
        List<SpinTileState> states;
        try { states = string.IsNullOrWhiteSpace(json) ? [.. DefaultLayout] : JsonSerializer.Deserialize<List<SpinTileState>>(json) ?? [.. DefaultLayout]; }
        catch (JsonException) { states = [.. DefaultLayout]; }
        Tiles.Clear();
        foreach (var s in states)
        {
            var def = Builtins.FirstOrDefault(d => d.Key == s.Key);
            if (Make(s.Key, s.Span > 0 ? s.Span : def?.Span ?? 1, s.Height > 0 ? Math.Clamp(s.Height, MinHeight, MaxHeight) : 0) is { } t && Tiles.All(x => x.Key != t.Key))
                Tiles.Add(t);
        }
    }

    public void Save()
    {
        var states = Tiles.Select(t => new SpinTileState { Key = t.Key, Span = t.Span, Height = t.Height }).ToList();
        Owner.Owner.Settings.Current.SpinBoard = JsonSerializer.Serialize(states);
    }

    private void FillAvailable()
    {
        var on = Tiles.Select(t => t.Key).ToHashSet();
        Available = Builtins.Where(d => !on.Contains(d.Key)).Select(d => new SpinTileChoice(d.Key, d.Title, d.Glyph, d.Group))
            .Concat(Charts.Where(c => !on.Contains(ChartPrefix + c.Id)).Select(c => new SpinTileChoice(ChartPrefix + c.Id, c.Name.Length > 0 ? c.Name : "Chart", Glyphs.Palette, "Your charts")))
            .ToList();
    }

    // ----- arranging -----

    [RelayCommand] private void ToggleArrange() => IsArranging = !IsArranging;

    [RelayCommand]
    private void Add(SpinTileChoice? choice)
    {
        if (choice == null || Tiles.Any(t => t.Key == choice.Key)) return;
        var def = Builtins.FirstOrDefault(d => d.Key == choice.Key);
        if (Make(choice.Key, def?.Span ?? 2, def?.Height ?? 0) is not { } tile) return;
        Tiles.Add(tile);
        Fill(tile);
        Save();
        FillAvailable();
    }

    /// <summary>A Studio chart onto the Board (if it isn't there yet).</summary>
    public void Pin(SpinChartSpec spec)
    {
        var key = ChartPrefix + spec.Id;
        if (Tiles.FirstOrDefault(t => t.Key == key) is { } there)
        {
            there.Title = spec.Name;
            Fill(there);
            Save();
            return;
        }
        if (Make(key, spec.Kind is "heat" or "table" ? 4 : 2, 0) is not { } tile) return;
        Tiles.Add(tile);
        Fill(tile);
        Save();
        FillAvailable();
    }

    /// <summary>A Studio chart was changed or deleted: its tile follows.</summary>
    public void ChartsChanged()
    {
        var ids = Charts.Select(c => ChartPrefix + c.Id).ToHashSet();
        foreach (var gone in Tiles.Where(t => t.IsChart && !ids.Contains(t.Key)).ToList()) Tiles.Remove(gone);
        foreach (var t in Tiles.Where(t => t.IsChart))
        {
            if (Charts.FirstOrDefault(c => ChartPrefix + c.Id == t.Key) is { } spec) t.Title = spec.Name;
            Fill(t);
        }
        Save();
        FillAvailable();
    }

    [RelayCommand]
    private void Remove(SpinTile? tile)
    {
        if (tile == null) return;
        Tiles.Remove(tile);
        Save();
        FillAvailable();
    }

    [RelayCommand]
    private void Reset()
    {
        Owner.Owner.Settings.Current.SpinBoard = "";
        Load();
        foreach (var t in Tiles) Fill(t);
        FillAvailable();
    }

    [RelayCommand] private void Reorder(ReorderEventArgs? args) => Save();

    [RelayCommand]
    private void FitHeight(SpinTile? tile)
    {
        if (tile == null) return;
        tile.Height = 0;
        Save();
    }

    public void BeginResize(SpinTile tile) => tile.IsResizing = true;

    public void EndResize(SpinTile tile)
    {
        tile.IsResizing = false;
        Save();
    }

    // ----- filling -----

    public override void Refresh(SpinAnalysis a, GambleData data)
    {
        _analysis = a;
        _data = data;
        _hero = null;
        _endings = null;
        _cards = null;
        if (Tiles.Count == 0) Load();
        IsEmpty = a.Rows.Count == 0;
        foreach (var t in Tiles) Fill(t);
        FillAvailable();
    }

    private HeroHandStats Hero()
    {
        if (_hero != null) return _hero;
        var orphans = Owner.Filtered || _data == null ? [] : _data.HandSets.Where(h => !h.HasGame).ToList();
        return _hero = SpinPeople.Hero(_analysis!, orphans);
    }

    private void Fill(SpinTile tile)
    {
        if (_analysis is not { } a) return;
        try { tile.Content = Build(tile.Key, a); }
        catch (Exception ex)
        {
            App.Log("Spin & Go board tile " + tile.Key, ex);
            tile.Content = new FigureContent { Stat = new MoneyStat(tile.Title, "—", "couldn't be worked out") };
        }
    }

    private SpinTileContent? Build(string key, SpinAnalysis a)
    {
        var g = a.All;
        if (key.StartsWith(ChartPrefix, StringComparison.Ordinal))
            return Charts.FirstOrDefault(c => ChartPrefix + c.Id == key) is { } spec ? SpinStudioPage.Content(spec, a) : null;
        switch (key)
        {
            case "net": return Figure("Net", a.Signed(g.Net), $"{Plural(g.Games, "game", "games")} · {SignedPct(g.Roi)} return", Tone(g.Net));
            case "won": return Figure("Games won", Pct(g.WinRate), g.BreakEven is { } be ? $"{g.Wins} of {g.Games} · break-even {Pct(be)}" : $"{g.Wins} of {g.Games}", WinTone(g));
            case "luckfree": return Figure("Without the multiplier luck", a.Signed(g.LuckFreeNet), $"{SignedPct(g.LuckFreeRoi)} if wins paid the average {Mult(g.ExpectedMultiplier)}", Tone(g.LuckFreeNet));
            case "pools": return Figure("Prize pools", Mult(g.AverageMultiplier), $"wins drew {Mult(g.AverageWonMultiplier)} · biggest {Mult(g.BiggestMultiplier)}");
            case "pace":
            {
                var minutes = a.Rows.GroupBy(r => r.SessionId).Sum(s => (s.Max(r => r.End) - s.Min(r => r.Start)).TotalMinutes);
                return Figure("Pace", minutes >= 15 && g.Games > 0 ? $"{Num(g.Games / (minutes / 60), "0")} an hour" : "—", $"{Hours(minutes)} played · {Minutes(g.AverageMinutes)} a game");
            }
            case "headsup": return Figure("Heads-up", Pct(g.HeadsUpWon), $"won of those reached · reached in {Pct(g.HeadsUpReached)} of games");
            case "sure": return Figure("How sure", g.WinRange is { } range ? $"{range.Low:P0}–{range.High:P0}" : "—", "your true win rate, 95%");
            case "streak":
            {
                var sw = SpinBuyInsPage.Swings(a.Rows);
                return Figure("Swings", a.Signed(-sw.Drawdown), $"best run {sw.Best} won · worst {sw.Worst} without a win", sw.Drawdown > 0 ? -1 : 0);
            }
            case "fees":
            {
                decimal fees = a.Rows.Sum(r => r.Game.Details.Fee);
                return Figure("Fees paid", fees > 0 ? a.Money(fees) : "—", g.BuyIns > 0 && fees > 0 ? $"{Pct((double)(fees / g.BuyIns))} of the buy-ins" : "");
            }
            case "allinluck":
            {
                var h = Hero();
                double luck = h.AllIns.Sum(x => x.Luck);
                return Figure("All-in luck", h.AllIns.Count > 0 ? (luck > 0 ? "+" : "") + luck.ToString("#,0", CultureInfo.CurrentCulture) + " chips" : "—",
                    h.AllIns.Count > 0 ? $"won {h.AllIns.Count(x => x.Won)} of {h.AllIns.Count} · the cards said {h.AllIns.Sum(x => x.Equity):0.#}" : "needs hand histories", Math.Sign(luck));
            }
            case "vpip":
            {
                var t = Hero().Total;
                return Figure("VPIP / PFR", t.Hands > 0 ? $"{Pct(t.VpipRate)} / {Pct(t.PfrRate)}" : "—", t.Hands > 0 ? $"{Plural(t.Hands, "hand", "hands")} · shove first in {Pct(t.OpenShoveRate)}" : "needs hand histories");
            }
            case "huedge":
            {
                var e = _endings ??= SpinEndings.Of(a.Rows);
                return Figure("Heads-up beyond your chips", Points(e.HeadsUpEdge), e.Shares.Count > 0
                    ? $"won {e.SharesWon:#,0} of {e.Shares.Count:#,0} heads-ups · your chips said {Num(e.ExpectedFromShares, "0.#")}" : "needs hand histories worked out by 1.4.10", Tone(e.HeadsUpEdge));
            }
            case "knockouts":
            {
                var e = _endings ??= SpinEndings.Of(a.Rows);
                return Figure("Knockouts", e.KnockoutsPerGame is { } k ? Num(k, "0.00") + " a game" : "—",
                    e.WithHands.Count > 0 ? $"{e.Knockouts:#,0} in {Plural(e.WithHands.Count, "game", "games")} · the first one yours {Pct(e.FirstKnockoutYours)}" : "needs hand histories worked out by 1.4.10");
            }
            case "cardluck":
            {
                var c = _cards ??= SpinCards.Of(a.Rows);
                double? edge = c.AverageEquity - SpinCards.ExpectedEquity;
                return Figure("Your cards", c.AverageEquity is { } eq ? Pct(eq) : "—", c.Hands > 0 ? $"against a random hand · average {Pct(SpinCards.ExpectedEquity)} · {Plural(c.Hands, "hand", "hands")}" : "needs hand histories worked out by 1.4.10",
                    edge is { } d && Math.Abs(d) > c.NormalRange ? Math.Sign(d) : 0);
            }
            case "combos":
            {
                var hands = Services.Poker.SpinBucket.Combos(a.Rows);
                int won = hands.Sum(h => h.WonCombos), complete = hands.Count(h => h.Complete);
                return Figure("Every starting hand", $"{won:#,0} / 1,326", $"won with, suits and all · {hands.Count(h => h.WonCombos > 0)} of 169 hands · {complete} in every suit");
            }
            case "hushare": return new TableContent { Table = SpinHeadsUpPage.ShareTable(_endings ??= SpinEndings.Of(a.Rows)) };
            case "dealt": return new TableContent { Table = SpinCardsPage.DealtTable(_cards ??= SpinCards.Of(a.Rows)) };
            case "curve": return new CurveContent { Points = SpinBuyInsPage.Curve(a.Rows, a), Currency = a.Currency };
            case "hourbars":
            {
                var byHour = a.ByHour();
                var day = Enumerable.Range(0, 24).Select(hh => byHour.FirstOrDefault(x => (int)x.Order == hh) ?? SpinGroup.Of($"{hh:00}:00", [], hh)).ToList();
                return new BarsContent { Points = EdgeBars(day, x => x.Name[..2], g.BreakEven), ZeroLabel = "break-even" };
            }
            case "weekbars":
            {
                var byDay = a.ByWeekday();
                var week = Enumerable.Range(0, 7).Select(d => byDay.FirstOrDefault(x => (int)x.Order == d) ?? SpinGroup.Of(SpinAnalysis.WeekdayName(d), [], d)).ToList();
                return new BarsContent { Points = EdgeBars(week, x => x.Name.Length > 3 ? x.Name[..3] : x.Name, g.BreakEven), ZeroLabel = "break-even" };
            }
            case "daybars":
            {
                var days = a.ByDay().Take(60).Reverse().ToList();
                return new BarsContent
                {
                    Unit = "",
                    Points = days.Select(d => new BarPoint(d.Rows[0].Start.ToString("d/M", CultureInfo.CurrentCulture), (double)d.Net, Math.Min(1, d.Games / 20.0),
                        $"{d.Name} · {Plural(d.Games, "game", "games")}", a.Signed(d.Net))).ToList()
                };
            }
            case "heat":
            {
                var cells = a.Heat();
                int most = 1;
                foreach (var c in cells) most = Math.Max(most, c.Games);
                var list = new List<HeatCell>();
                foreach (var c in cells) list.Add(new HeatCell(c.Row, c.Column, c.Value is { } v ? Math.Clamp(v / 0.3, -1, 1) : null, Math.Sqrt((double)c.Games / most), "", c.Tip));
                return new HeatContent
                {
                    Cells = list, Rows = Enumerable.Range(0, 7).Select(SpinAnalysis.WeekdayShort).ToList(),
                    Columns = Enumerable.Range(0, 24).Select(hh => hh.ToString("00", CultureInfo.InvariantCulture)).ToList()
                };
            }
            case "poolsdonut": return Donut(a.ByMultiplier(), "pools");
            case "placesdonut": return Donut(a.ByPlace(), "places");
            case "countriesdonut":
            {
                var list = SpinPeople.CountriesOf(a);
                var slices = list.Take(6).Select((c, i) => new ChartSlice(c.Country, c.Seats, i, Plural(c.Seats, "seat", "seats"))).ToList();
                if (list.Count > 6) slices.Add(new ChartSlice("Other", list.Skip(6).Sum(c => c.Seats), -1, Plural(list.Skip(6).Sum(c => c.Seats), "seat", "seats")));
                return new DonutContent { Slices = slices, Center = list.Count.ToString(CultureInfo.CurrentCulture), Caption = "countries" };
            }
            case "chips":
            {
                var h = Hero();
                var pts = new List<ProfitPoint>();
                if (h.Chips.Count > 0)
                {
                    double total = 0, adjusted = 0;
                    pts.Add(new ProfitPoint(h.Chips[0].At, 0, 0, "Start"));
                    int i = 0;
                    foreach (var (at, net, luck) in h.Chips)
                    {
                        total += net;
                        adjusted += net - luck;
                        pts.Add(new ProfitPoint(at, total, adjusted, $"Hand {++i:#,0}"));
                    }
                }
                return new ChipsContent { Points = pts };
            }
            case "handgrid":
            {
                var h = Hero();
                const string ranks = "AKQJT98765432";
                double maxBb = h.ByCards.Values.Where(c => c.Dealt > 0).Select(c => Math.Abs(c.NetBb / c.Dealt)).DefaultIfEmpty(1).Max();
                int maxDealt = h.ByCards.Values.Select(c => c.Dealt).DefaultIfEmpty(1).Max();
                var cells = new List<HeatCell>();
                for (int r = 0; r < 13; r++)
                    for (int c = 0; c < 13; c++)
                    {
                        string label = r == c ? $"{ranks[r]}{ranks[c]}" : r < c ? $"{ranks[r]}{ranks[c]}s" : $"{ranks[c]}{ranks[r]}o";
                        h.ByCards.TryGetValue(label, out var cc);
                        cells.Add(new HeatCell(r, c, cc is { Dealt: > 0 } ? Math.Clamp(cc.NetBb / cc.Dealt / Math.Max(1, maxBb), -1, 1) : null,
                            cc is { Dealt: > 0 } ? Math.Sqrt((double)cc.Dealt / Math.Max(1, maxDealt)) : 0, label,
                            cc is { Dealt: > 0 } ? $"{label} · dealt {cc.Dealt}\n{(cc.NetBb > 0 ? "+" : "")}{cc.NetBb:0.#} bb" : $"{label} · not dealt yet"));
                    }
                return new HeatContent { Cells = cells, Rows = ranks.Select(x => x.ToString()).ToList(), Columns = ranks.Select(x => x.ToString()).ToList(), Square = true, CellText = true, MaxCell = 38 };
            }
            case "rangegrid":
            {
                var h = Hero();
                const string ranks = "AKQJT98765432";
                var counts = new Dictionary<string, (int Opp, int Did)>(StringComparer.Ordinal);
                foreach (var (k, v) in h.Opens)
                {
                    var cls = k.Split('|')[^1];
                    var had = counts.GetValueOrDefault(cls);
                    counts[cls] = (had.Opp + v.Opp, had.Did + v.Shove);
                }
                int most = Math.Max(1, counts.Values.Select(v => v.Opp).DefaultIfEmpty(1).Max());
                var cells = new List<HeatCell>();
                for (int r = 0; r < 13; r++)
                    for (int c = 0; c < 13; c++)
                    {
                        string label = r == c ? $"{ranks[r]}{ranks[c]}" : r < c ? $"{ranks[r]}{ranks[c]}s" : $"{ranks[c]}{ranks[r]}o";
                        counts.TryGetValue(label, out var n);
                        cells.Add(new HeatCell(r, c, n.Opp > 0 ? (double)n.Did / n.Opp : null, n.Opp > 0 ? Math.Sqrt((double)n.Opp / most) : 0, label,
                            n.Opp > 0 ? $"{label} · shoved {n.Did} of {n.Opp}" : $"{label} · not first in yet"));
                    }
                return new HeatContent { Cells = cells, Rows = ranks.Select(x => x.ToString()).ToList(), Columns = ranks.Select(x => x.ToString()).ToList(), Square = true, CellText = true, Sequential = true, MaxCell = 38 };
            }
            case "findings":
                return new InsightsContent
                {
                    Insights = a.Insights().Take(6).ToList(),
                    Empty = a.Rows.Count < 60 ? $"Findings need more games (about 20 in a group and 20 outside it); {Plural(a.Rows.Count, "game", "games")} so far." : "No clear differences yet."
                };
            case "buyins": return new TableContent { Table = Groups("", "Buy-in", a.ByLevel(), a, total: true) };
            case "opponents":
            {
                var list = SpinPeople.Opponents(a).Take(10).ToList();
                return new TableContent
                {
                    Table = new StatTable
                    {
                        Empty = "No opponents yet",
                        Columns = [new StatColumn("Player"), new StatColumn("Games"), new StatColumn("Your win %"), new StatColumn("Their win %"), new StatColumn("Your net")],
                        Rows = list.Select(o => new StatRow([new StatCell(o.Name), new StatCell(o.Count.ToString(CultureInfo.CurrentCulture), Sort: o.Count),
                            new StatCell(Pct(o.YourWinRate), Sort: o.YourWinRate ?? -1), new StatCell(Pct(o.TheirWinRate), Sort: o.TheirWinRate ?? -1),
                            new StatCell(a.Signed(o.YourNet), Tone(o.YourNet), Sort: (double)o.YourNet)], o.Name)).ToList()
                    }
                };
            }
            case "countries":
            {
                var list = SpinPeople.CountriesOf(a).Take(10).ToList();
                return new TableContent
                {
                    Table = new StatTable
                    {
                        Empty = "No countries yet",
                        Columns = [new StatColumn("Country"), new StatColumn("Games"), new StatColumn("Your win %"), new StatColumn("Their win %"), new StatColumn("Your net")],
                        Rows = list.Select(c => new StatRow([new StatCell(c.Code.Length > 0 ? $"{c.Code}  {c.Country}" : c.Country), new StatCell(c.Count.ToString(CultureInfo.CurrentCulture), Sort: c.Count),
                            new StatCell(Pct(c.YourWinRate), Sort: c.YourWinRate ?? -1), new StatCell(Pct(c.TheirWinRate), Sort: c.TheirWinRate ?? -1),
                            new StatCell(a.Signed(c.YourNet), Tone(c.YourNet), Sort: (double)c.YourNet)], c.Country)).ToList()
                    }
                };
            }
            case "recent":
                return new TableContent
                {
                    Table = new StatTable
                    {
                        Empty = "No games yet",
                        Columns = [new StatColumn("Played"), new StatColumn("Buy-in"), new StatColumn("Pool"), new StatColumn("Place"), new StatColumn("Net")],
                        Rows = a.Rows.OrderByDescending(r => r.Start).Take(10).Select(r => new StatRow([new StatCell(DayTime(r.Start), Sort: r.Start.Ticks),
                            new StatCell(a.Level(r.Level), Sort: (double)r.Level), new StatCell(Spins.Multiplier(r.Multiplier), Sort: r.Multiplier),
                            new StatCell(Spins.Place(r.Place), r.IsWin ? 1 : 0, Sort: r.Place), new StatCell(a.Signed(r.Profit), Tone(r.Profit), Sort: (double)r.Profit)], r)).ToList()
                    }
                };
            case "allinbuckets":
            {
                var h = Hero();
                var buckets = new (string Name, double From, double To)[] { ("Under 30%", 0, 0.3), ("30–45%", 0.3, 0.45), ("45–55%", 0.45, 0.55), ("55–70%", 0.55, 0.7), ("70%+", 0.7, 1.01) };
                return new TableContent
                {
                    Table = new StatTable
                    {
                        Empty = "No all-ins with every hand shown yet",
                        Columns = [new StatColumn("Your equity"), new StatColumn("All-ins"), new StatColumn("Won"), new StatColumn("Expected"), new StatColumn("Luck")],
                        Rows = buckets.Select(b => (b.Name, List: h.AllIns.Where(x => x.Equity >= b.From && x.Equity < b.To).ToList())).Where(x => x.List.Count > 0)
                            .Select(x => new StatRow([new StatCell(x.Name), new StatCell(x.List.Count.ToString(CultureInfo.CurrentCulture), Sort: x.List.Count),
                                new StatCell(x.List.Count(y => y.Won).ToString(CultureInfo.CurrentCulture)), new StatCell(x.List.Sum(y => y.Equity).ToString("0.#", CultureInfo.CurrentCulture)),
                                new StatCell((x.List.Sum(y => y.Luck) > 0 ? "+" : "") + x.List.Sum(y => y.Luck).ToString("#,0", CultureInfo.CurrentCulture), Math.Sign(x.List.Sum(y => y.Luck)))])).ToList()
                    }
                };
            }
            case "streets":
            {
                var t = Hero().Total;
                return new TableContent
                {
                    Table = new StatTable
                    {
                        Empty = "Needs hand histories",
                        Columns = [new StatColumn("Street"), new StatColumn("Played"), new StatColumn("Aggression"), new StatColumn("Fold to a bet")],
                        Rows = t.Hands == 0 ? [] : new[] { (Services.Poker.Street.Flop, "Flop"), (Services.Poker.Street.Turn, "Turn"), (Services.Poker.Street.River, "River") }.Select(x =>
                        {
                            var st = t.OnStreet(x.Item1);
                            return new StatRow([new StatCell(x.Item2), new StatCell(st.Seen.ToString(CultureInfo.CurrentCulture)), new StatCell(Pct(st.Aggression)), new StatCell(Pct(st.FoldToBet))]);
                        }).ToList()
                    }
                };
            }
        }
        return null;
    }

    private static FigureContent Figure(string label, string value, string caption, int tone = 0) => new() { Stat = new MoneyStat(label, value, caption, tone) };

    private static DonutContent Donut(IReadOnlyList<SpinGroup> groups, string caption)
    {
        var list = groups.Where(x => x.Games > 0).OrderByDescending(x => x.Games).ToList();
        var slices = list.Take(6).Select((x, i) => new ChartSlice(x.Name, x.Games, i, Plural(x.Games, "game", "games"))).ToList();
        if (list.Count > 6) slices.Add(new ChartSlice("Other", list.Skip(6).Sum(x => x.Games), -1, Plural(list.Skip(6).Sum(x => x.Games), "game", "games")));
        return new DonutContent { Slices = slices, Center = list.Sum(x => x.Games).ToString("#,0", CultureInfo.CurrentCulture), Caption = "games" };
    }

    /// <summary>A row of a table on the Board: a player opens in Opponents, a game in Games.</summary>
    [RelayCommand]
    private void Open(object? tag)
    {
        switch (tag)
        {
            case SpinRow row: Owner.ShowGame(row); break;
            case string name when SpinPeople.Opponents(_analysis!).Any(o => o.Name == name): Owner.ShowOpponent(name); break;
            case string country: Owner.ShowOpponents(country); break;
        }
    }
}
