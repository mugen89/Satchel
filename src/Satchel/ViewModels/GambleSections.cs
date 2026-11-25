using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using Satchel.Core;
using Satchel.Models;
using Satchel.Services;

namespace Satchel.ViewModels;

/// <summary>A bet or a session as a row.</summary>
public sealed class GambleRow
{
    public GambleRow(GambleEntry e, GambleData data)
    {
        Entry = e;
        var d = e.Details;
        Glyph = GambleEntry.KindGlyph(e.Kind);
        Color = GambleEntry.KindColor(e.Kind);
        switch (e.Kind)
        {
            case GambleKind.Sports:
                Title = d.IsMultiple && d.Legs.Count > 0 ? $"{(e.Title.Length > 0 && e.Title != d.BetType ? e.Title : d.BetType)} · {d.Legs.Count} legs" : e.Title.Length > 0 ? e.Title : d.Selection;
                var pick = d.IsMultiple ? string.Join(", ", d.Legs.Select(l => l.Selection.Length > 0 ? l.Selection : l.Event).Where(s => s.Length > 0).Take(3))
                    : string.Join(" · ", new[] { d.Market, d.Selection }.Where(s => s.Length > 0 && s != Title));
                Subtitle = string.Join("  ·  ", new[] { pick, d.Odds is { } o ? "@ " + GambleDetails.Odds2(o) : "", e.Venue, d.FreeBet ? "free bet" : "" }.Where(s => s.Length > 0));
                break;
            case GambleKind.Poker:
            {
                Title = string.Join(" · ", new[] { d.Format, d.Game, d.Stakes }.Where(s => s.Length > 0)) is { Length: > 0 } p ? p : "Poker";
                var games = data.GamesOf(e.Id);
                Subtitle = string.Join("  ·  ", new[] { e.Venue, games.Count > 0 ? $"{games.Count} games · won {games.Count(g => g.IsWin)}" : "",
                    d.Tables is > 1 and { } t ? $"{t} tables" : "", e.Minutes > 0 ? GambleData.Hours(TimeSpan.FromMinutes(e.Minutes)) : "",
                    d.Position is { } pos ? $"{Ordinal(pos)}{(d.Entrants is { } n ? $" of {n}" : "")}" : "" }.Where(s => s.Length > 0));
                break;
            }
            default:
                Title = e.Title.Length > 0 ? e.Title : "Slots";
                Subtitle = string.Join("  ·  ", new[] { e.Venue, d.Provider, e.Minutes > 0 ? GambleData.Hours(TimeSpan.FromMinutes(e.Minutes)) : "",
                    d.BiggestWin is > 0 and { } bw ? "best win " + data.Money(bw) : "" }.Where(s => s.Length > 0));
                break;
        }
        IsOpen = e.IsOpen;
        IsRunning = e.Status == GambleStatus.Running;
        IsUp = !IsOpen && e.Profit > 0;
        IsDown = !IsOpen && e.Profit < 0;
        AmountText = e.Status switch
        {
            GambleStatus.Running => "Playing now",
            GambleStatus.Pending => data.Exact(e.Stake),
            _ => data.Signed(e.Profit)
        };
        StatusText = e.Status switch
        {
            GambleStatus.Pending => d.Odds is { } odds ? $"open · returns {data.Money(GambleEntry.Payout(GambleStatus.Won, e.Stake, odds, d.FreeBet) ?? 0)}" : "open",
            GambleStatus.Finished or GambleStatus.Running => $"{data.Money(e.Stake)} in",
            _ => GambleEntry.StatusName(e.Status).ToLowerInvariant()
        };
        DayText = Format.FriendlyDay(GambleData.When(e));
    }

    public GambleEntry Entry { get; }
    public string Title { get; }
    public string Subtitle { get; }
    public bool HasSubtitle => Subtitle.Length > 0;
    public string Glyph { get; }
    public string Color { get; }
    public string AmountText { get; }
    public string StatusText { get; }
    public string DayText { get; }
    public bool IsOpen { get; }
    public bool IsRunning { get; }
    public bool IsUp { get; }
    public bool IsDown { get; }
    public bool CanSettle => Entry.Kind == GambleKind.Sports && Entry.Status == GambleStatus.Pending;

    private static string Ordinal(int n) => n + (n % 100 is 11 or 12 or 13 ? "th" : (n % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" });
}

/// <summary>A breakdown card: by game, by market, by bookmaker…</summary>
public sealed record GambleBreakdown(string Title, IReadOnlyList<GambleGroup> Rows);

/// <summary>A kind at a glance on the overview.</summary>
public sealed record GambleKindCard(GambleKind Kind, string Title, string Glyph, string Color, string NetText, string Caption, bool IsUp, bool IsDown, bool IsEmpty);

/// <summary>Shared by the overview and the three kinds: which stretch of time the numbers cover.</summary>
public static class GamblePeriods
{
    public static IReadOnlyList<Choice<string>> All { get; } = [new("month", "This month"), new("year", "This year"), new("all", "All time")];

    public static (DateTime? From, DateTime? To) Range(string period) => period switch
    {
        "month" => (GambleData.MonthStart(DateTime.Today), null),
        "year" => (new DateTime(DateTime.Today.Year, 1, 1), null),
        _ => (null, null)
    };

    public static string Name(string period) => All.FirstOrDefault(p => p.Value == period)?.Label ?? "All time";
}

/// <summary>Gamble → Overview: the three kinds together, the limit, open bets and what's running.</summary>
public sealed partial class GambleOverviewViewModel(GambleViewModel owner) : GambleSection(owner)
{
    public override string Key => "Overview";
    public override string Title => "Overview";
    public override string Glyph => Glyphs.PieChart;

    [ObservableProperty] private string _period = "month";
    [ObservableProperty] private IReadOnlyList<MoneyStat> _tiles = [];
    [ObservableProperty] private IReadOnlyList<GambleKindCard> _cards = [];
    [ObservableProperty] private IReadOnlyList<ProfitPoint> _points = [];
    [ObservableProperty] private IReadOnlyList<GambleRow> _openBets = [];
    [ObservableProperty] private IReadOnlyList<GambleRow> _recent = [];
    [ObservableProperty] private IReadOnlyList<GambleGroup> _months = [];
    [ObservableProperty] private bool _isEmpty = true;

    public IReadOnlyList<Choice<string>> Periods => GamblePeriods.All;
    public bool HasOpenBets => OpenBets.Count > 0;
    public bool HasRecent => Recent.Count > 0;
    public string PeriodName => GamblePeriods.Name(Period);

    partial void OnPeriodChanged(string value)
    {
        OnPropertyChanged(nameof(PeriodName));
        if (Owner.Data != null) Refresh(Owner.Data);
    }

    [RelayCommand] private void SetPeriod(string? p) => Period = p ?? "month";

    [RelayCommand] private void OpenKind(GambleKindCard? card) { if (card != null) Owner.Show(GambleEntry.KindName(card.Kind)); }

    public override void Refresh(GambleData data)
    {
        var (from, to) = GamblePeriods.Range(Period);
        var s = data.Stats(null, from, to);
        IsEmpty = data.All.Count == 0;
        var time = data.TimeIn(from ?? DateTime.MinValue, to);
        Tiles =
        [
            new MoneyStat("Net", data.Signed(s.Net), s.Roi is { } roi ? $"{GambleData.Pct(roi)} of what went in" : "Nothing settled yet", Math.Sign(s.Net)),
            new MoneyStat("Put in", data.Money(s.Staked), s.Open > 0 ? $"{data.Money(s.OpenStake)} more on {s.Open} open" : $"{s.Settled} settled"),
            new MoneyStat("Bets and sessions", s.Count.ToString(CultureInfo.CurrentCulture), s.Settled > 0 ? $"{s.Wins} up · {s.Losses} down" : "None yet"),
            new MoneyStat("Time at the tables and slots", GambleData.Hours(time), PeriodName.ToLowerInvariant()),
        ];
        Cards = [.. new[] { GambleKind.Poker, GambleKind.Sports, GambleKind.Slots }.Select(k =>
        {
            var ks = data.Stats(k, from, to);
            var caption = k switch
            {
                GambleKind.Poker => ks.Settled == 0 ? "No sessions" : $"{ks.Settled} session{(ks.Settled == 1 ? "" : "s")}" + (ks.Hourly is { } h ? $" · {data.Signed(Math.Round(h, 2))}/h" : ""),
                GambleKind.Sports => ks.Count == 0 ? "No bets" : $"{ks.Settled} settled" + (ks.Open > 0 ? $" · {ks.Open} open" : "") + (ks.Roi is { } r ? $" · {GambleData.Pct(r)} yield" : ""),
                _ => ks.Settled == 0 ? "No sessions" : $"{ks.Settled} session{(ks.Settled == 1 ? "" : "s")}" + (ks.Rtp is { } rtp ? $" · {(rtp * 100).ToString("0.#", CultureInfo.CurrentCulture)}% back" : "")
            };
            return new GambleKindCard(k, k == GambleKind.Sports ? "Sports bets" : GambleEntry.KindName(k), GambleEntry.KindGlyph(k), GambleEntry.KindColor(k),
                data.Signed(ks.Net), caption, ks.Net > 0, ks.Net < 0, ks.Count == 0);
        })];
        Points = data.Curve(null, from, to);
        OpenBets = [.. data.Open(GambleKind.Sports).OrderBy(e => e.Date).Select(e => new GambleRow(e, data))];
        Recent = [.. data.SettledIn(null, null, null).OrderByDescending(GambleData.When).Take(8).Select(e => new GambleRow(e, data))];
        var months = data.Months(null, 6);
        var top = months.Count == 0 ? 0 : months.Max(m => Math.Abs(m.Net));
        Months = [.. months.AsEnumerable().Reverse().Select(m =>
        {
            var parts = new[] { GambleKind.Poker, GambleKind.Sports, GambleKind.Slots }
                .Select(k => (k, net: data.SettledIn(k, m.Month, m.Month.AddMonths(1)).Sum(e => e.Profit), n: data.SettledIn(k, m.Month, m.Month.AddMonths(1)).Count()))
                .Where(x => x.n > 0).Select(x => $"{GambleEntry.KindName(x.k)} {data.Signed(x.net)}");
            var detail = string.Join(" · ", parts);
            return new GambleGroup(m.Month.ToString("MMMM yyyy", CultureInfo.CurrentCulture), 0, 0, m.Net, data.Signed(m.Net), detail.Length > 0 ? detail : "Nothing", top > 0 ? (double)(Math.Abs(m.Net) / top) : 0);
        })];
        OnPropertyChanged(nameof(HasOpenBets));
        OnPropertyChanged(nameof(HasRecent));
    }

    public override void OnNew() => _ = Owner.AddBetAsync();
}

/// <summary>Gamble → Poker, Sports or Slots: the numbers, the running total, breakdowns and every bet or session.</summary>
public sealed partial class GambleKindViewModel : GambleSection
{
    private const int PageSize = 60;
    private bool _showAll;

    public GambleKindViewModel(GambleViewModel owner, GambleKind kind) : base(owner) => Kind = kind;

    public GambleKind Kind { get; }
    public override string Key => GambleEntry.KindName(Kind);
    public override string Title => Kind switch { GambleKind.Sports => "Sports bets", _ => GambleEntry.KindName(Kind) };
    public override string Glyph => GambleEntry.KindGlyph(Kind);
    public string Color => GambleEntry.KindColor(Kind);
    public bool IsSports => Kind == GambleKind.Sports;
    public bool IsPoker => Kind == GambleKind.Poker;
    public bool IsSlots => Kind == GambleKind.Slots;
    public bool HasSessions => Kind != GambleKind.Sports;

    public override string? Badge
    {
        get
        {
            if (Owner.Data is not { } d) return null;
            int n = Kind == GambleKind.Sports ? d.Open(Kind).Count() : d.Open(Kind).Count(e => e.Status == GambleStatus.Running && !d.IsSpinSession(e));
            return n > 0 ? n.ToString(CultureInfo.CurrentCulture) : null;
        }
    }

    public string Subtitle => Kind switch
    {
        GambleKind.Poker => "Cash games and tournaments: what you bought in for, what you left with, and how long it took. Spin & Go sessions are here too, and have their own section.",
        GambleKind.Sports => "Every bet with its odds. Add your own odds to see the value you took, and the closing odds to see how good your prices were.",
        _ => "Sessions on the slots: money in, money out, and how much of what you spun came back."
    };

    public string ListTitle => Kind == GambleKind.Sports ? "Settled bets" : "Sessions";
    public string NewText => Kind == GambleKind.Sports ? "Add a bet" : "Log a session";
    public string EmptyTitle => Kind switch
    {
        GambleKind.Poker => "No poker sessions yet",
        GambleKind.Sports => "No bets yet",
        _ => "No slots sessions yet"
    };
    public string EmptyText => Kind switch
    {
        GambleKind.Poker => "Start a session when you sit down — the clock runs and rebuys add up — or log one afterwards.",
        GambleKind.Sports => "Add a bet when you place it and settle it when the result is in. Singles, accumulators and bet builders, with cash-outs and free bets.",
        _ => "Start a session when you begin playing, or log one afterwards: what you put in and what you took out."
    };

    [ObservableProperty] private string _period = "all";
    [ObservableProperty] private IReadOnlyList<MoneyStat> _tiles = [];
    [ObservableProperty] private IReadOnlyList<ProfitPoint> _points = [];
    [ObservableProperty] private IReadOnlyList<GambleBreakdown> _breakdowns = [];
    [ObservableProperty] private IReadOnlyList<GambleRow> _openRows = [];
    [ObservableProperty] private IReadOnlyList<GambleRow> _rows = [];
    [ObservableProperty] private IReadOnlyList<RunningSession> _running = [];
    [ObservableProperty] private bool _isEmpty = true;
    [ObservableProperty] private bool _hasMore;
    [ObservableProperty] private string _chartNote = "";

    public IReadOnlyList<Choice<string>> Periods => GamblePeriods.All;
    public bool HasOpen => OpenRows.Count > 0;
    public bool HasRunning => Running.Count > 0;
    public bool HasRows => Rows.Count > 0;
    public bool HasBreakdowns => Breakdowns.Count > 0;

    partial void OnPeriodChanged(string value)
    {
        _showAll = false;
        if (Owner.Data != null) Refresh(Owner.Data);
    }

    [RelayCommand] private void SetPeriod(string? p) => Period = p ?? "all";

    [RelayCommand]
    private void ShowAll()
    {
        _showAll = true;
        if (Owner.Data != null) Refresh(Owner.Data);
    }

    [RelayCommand] private Task New() => Kind == GambleKind.Sports ? Owner.AddBetAsync() : Owner.LogSessionAsync(Kind);
    [RelayCommand] private Task Start() => Owner.StartSessionAsync(Kind);

    public override void OnNew() => _ = NewCommand.ExecuteAsync(null);

    public override void Refresh(GambleData data)
    {
        var (from, to) = GamblePeriods.Range(Period);
        var s = data.Stats(Kind, from, to);
        IsEmpty = !data.Of(Kind).Any();
        Tiles = Kind switch
        {
            GambleKind.Poker =>
            [
                new MoneyStat("Net", data.Signed(s.Net), s.Settled == 0 ? "No sessions" : $"{s.Settled} session{(s.Settled == 1 ? "" : "s")} · {s.Wins} up", Math.Sign(s.Net)),
                new MoneyStat("An hour", s.Hourly is { } h ? data.Signed(Math.Round(h, 2)) : "—", $"{GambleData.Hours(s.Time)} played", s.Hourly is { } hh ? Math.Sign(hh) : 0),
                new MoneyStat(s.Tournaments > 0 ? "Tournaments" : "Bought in", s.Tournaments > 0 ? $"{s.Cashes} of {s.Tournaments} cashed" : data.Money(s.Staked),
                    s.Tournaments > 0 ? (s.Roi is { } r ? $"{GambleData.Pct(r)} return overall" : "") : s.Roi is { } r2 ? $"{GambleData.Pct(r2)} return" : ""),
                new MoneyStat(s.BbPer100 != null ? "Big blinds / 100 hands" : "Best session", s.BbPer100 is { } bb ? bb.ToString("+0.0;−0.0", CultureInfo.CurrentCulture) : data.Signed(s.BiggestWin),
                    s.BbPer100 != null ? "Sessions with hands and blinds" : s.BiggestLoss < 0 ? $"worst {data.Signed(s.BiggestLoss)}" : ""),
            ],
            GambleKind.Sports =>
            [
                new MoneyStat("Profit", data.Signed(s.Net), s.Settled == 0 ? "Nothing settled" : $"{s.Settled} settled" + (s.Open > 0 ? $" · {s.Open} open" : ""), Math.Sign(s.Net)),
                new MoneyStat("Yield", s.Roi is { } y ? GambleData.Pct(y) : "—", $"on {data.Money(s.Staked)} staked", s.Roi is { } yy ? Math.Sign(yy) : 0),
                new MoneyStat("Hit rate", s.WinRate is { } w ? (w * 100).ToString("0", CultureInfo.CurrentCulture) + "%" : "—",
                    s.AverageOdds is { } ao ? $"average odds {ao.ToString("0.00", CultureInfo.CurrentCulture)}" + (ao > 1 ? $" (break-even {(100 / ao).ToString("0", CultureInfo.CurrentCulture)}%)" : "") : ""),
                s.Clv is { } clv
                    ? new MoneyStat("Beat the closing odds", GambleData.Pct(clv), $"over {s.ClvCount} bet{(s.ClvCount == 1 ? "" : "s")} — above 0 means good prices", Math.Sign(clv))
                    : s.Expected is { } ev
                        ? new MoneyStat("Expected by your odds", data.Signed(ev), $"{s.ExpectedCount} bets · the rest is luck", Math.Sign(ev))
                        : new MoneyStat("Open bets", data.Money(s.OpenStake), s.Open == 0 ? "None" : $"{s.Open} waiting"),
            ],
            _ =>
            [
                new MoneyStat("Net", data.Signed(s.Net), s.Settled == 0 ? "No sessions" : $"{s.Settled} session{(s.Settled == 1 ? "" : "s")} · {s.Wins} up", Math.Sign(s.Net)),
                new MoneyStat("Came back", s.Rtp is { } rtp ? (rtp * 100).ToString("0.0", CultureInfo.CurrentCulture) + "%" : "—",
                    s.Rtp != null ? "of what you spun (sessions with a total wagered)" : "Add the total wagered to see it", s.Rtp is { } rr ? (rr >= 1 ? 1 : -1) : 0),
                new MoneyStat("Put in", data.Money(s.Staked), $"{GambleData.Hours(s.Time)} played"),
                new MoneyStat("Best session", data.Signed(s.BiggestWin), s.BiggestLoss < 0 ? $"worst {data.Signed(s.BiggestLoss)}" : ""),
            ]
        };
        Points = data.Curve(Kind, from, to);
        ChartNote = Kind == GambleKind.Sports && Points.Any(p => p.Expected != null)
            ? "The dashed line is where you'd be if every bet you gave your own odds had paid exactly what it was worth."
            : "";
        Breakdowns = Kind switch
        {
            GambleKind.Poker => Cards(data, from, to, ("By format", e => e.Details.Format), ("By stakes", e => e.Details.Stakes), ("By room or casino", e => e.Venue), ("By game", e => e.Details.Game)),
            GambleKind.Sports => Cards(data, from, to, ("By market", e => e.Details.IsMultiple ? e.Details.BetType : e.Details.Market), ("By sport", e => e.Details.Sport), ("By bookmaker", e => e.Venue),
                ("By competition", e => e.Details.Competition), ("By odds", GambleData.OddsBand), ("Singles and multiples", e => e.Details.IsMultiple ? e.Details.BetType : "Single")),
            _ => Cards(data, from, to, ("By game", e => e.Title), ("By provider", e => e.Details.Provider), ("By casino", e => e.Venue))
        };
        OpenRows = Kind == GambleKind.Sports ? [.. data.Open(Kind).OrderBy(e => e.Date).Select(e => new GambleRow(e, data))] : [];
        // A running Spin & Go session has its own card (with the game logger) in Spin & Go.
        Running = [.. Owner.Running.Where(r => r.Entry.Kind == Kind && !r.IsSpins)];
        var settled = data.SettledIn(Kind, from, to).OrderByDescending(GambleData.When).ToList();
        HasMore = !_showAll && settled.Count > PageSize;
        Rows = [.. settled.Take(_showAll ? int.MaxValue : PageSize).Select(e => new GambleRow(e, data))];
        OnPropertyChanged(nameof(HasOpen));
        OnPropertyChanged(nameof(HasRunning));
        OnPropertyChanged(nameof(HasRows));
        OnPropertyChanged(nameof(HasBreakdowns));
    }

    private List<GambleBreakdown> Cards(GambleData data, DateTime? from, DateTime? to, params (string Title, Func<GambleEntry, string> Key)[] cards) =>
        cards.Select(c => new GambleBreakdown(c.Title, data.By(Kind, c.Key, from, to)))
            // Only breakdowns that split things up (one group says nothing).
            .Where(b => b.Rows.Count > 1 || (b.Rows.Count == 1 && b.Rows[0].Name is not ("Not set" or "—")))
            .Take(4).ToList();
}

/// <summary>Gamble → Limits: a monthly loss limit, the time check, breaks, and the data.</summary>
public sealed partial class GambleLimitsViewModel(GambleViewModel owner) : GambleSection(owner)
{
    public override string Key => "Limits";
    public override string Title => "Limits and breaks";
    public override string Glyph => Glyphs.Shield;

    [ObservableProperty] private string _limitText = "";
    [ObservableProperty] private int _realityCheck = 60;
    [ObservableProperty] private string _breakChoice = "week";
    [ObservableProperty] private string _monthText = "";
    [ObservableProperty] private string _timeText = "";
    [ObservableProperty] private string _yearText = "";

    public IReadOnlyList<Choice<int>> RealityChecks { get; } = [new(0, "Off"), new(30, "Every 30 min"), new(60, "Every hour"), new(120, "Every 2 hours")];
    public IReadOnlyList<Choice<string>> Breaks { get; } = [new("day", "A day"), new("week", "A week"), new("month", "A month"), new("quarter", "Three months")];

    [ObservableProperty] private string _moneyText = "";

    [RelayCommand] private void OpenMoneyLinks() => Owner.Navigator.NavigateTo("Money", new MoneyTarget("Setup", "links"));

    /// <summary>Money's entries filed under Gamble's category (this month).</summary>
    [RelayCommand] private void OpenMoneyEntries() => Owner.Navigator.NavigateTo("Money", new MoneyTarget("Entries", "gamble"));

    public override void Refresh(GambleData data)
    {
        int results = data.All.Count(e => e.IsSettled && e.Profit != 0);
        MoneyText = results == 0 ? "" : $"{results} {(results == 1 ? "result is" : "results are")} in Money.";
        LimitText = Amounts.Edit(data.Settings.MonthlyLossLimit);
        RealityCheck = data.Settings.RealityCheckMinutes;
        var month = data.NetThisMonth;
        MonthText = month < 0 ? $"{data.Money(-month)} lost so far this month" : month > 0 ? $"{data.Money(month)} up this month" : "Nothing won or lost this month";
        TimeText = $"{GambleData.Hours(data.TimeIn(GambleData.MonthStart(DateTime.Today), null))} at the tables and slots this month";
        var year = data.SettledIn(null, new DateTime(DateTime.Today.Year, 1, 1), null).Sum(e => e.Profit);
        YearText = $"{data.Signed(year)} this year";
    }

    [RelayCommand]
    private async Task SaveLimit()
    {
        var s = Owner.Service.Settings;
        s.MonthlyLossLimit = Amounts.Parse(LimitText) is > 0 and { } v ? v : null;
        await Owner.Service.SaveSettingsAsync();
        Owner.Toasts.Success(s.MonthlyLossLimit is { } l ? $"Monthly limit: {Amounts.Format(l, Owner.Currency)}" : "No monthly limit");
    }

    [RelayCommand]
    private async Task SetRealityCheck(int? minutes)
    {
        RealityCheck = minutes ?? 0;
        Owner.Service.Settings.RealityCheckMinutes = RealityCheck;
        await Owner.Service.SaveSettingsAsync();
    }

    [RelayCommand] private void SetBreak(string? choice) => BreakChoice = choice ?? "week";

    [RelayCommand]
    private async Task TakeBreak()
    {
        var until = BreakChoice switch
        {
            "day" => DateTime.Now.AddDays(1),
            "month" => DateTime.Now.AddMonths(1),
            "quarter" => DateTime.Now.AddMonths(3),
            _ => DateTime.Now.AddDays(7)
        };
        if (!await Owner.Dialogs.ConfirmAsync("Take a break?", $"Gamble stays closed until {Format.DateAndTime(until)}. Ending it early needs your master password.", "Take the break")) return;
        await Owner.Service.TakeBreakAsync(until);
    }

    [RelayCommand]
    private async Task ExportCsv()
    {
        if (Owner.Data is not { } data) return;
        var dialog = new SaveFileDialog { Title = "Export bets and sessions", FileName = $"Gamble {DateTime.Today:yyyy-MM-dd}.csv", Filter = "CSV|*.csv" };
        if (dialog.ShowDialog() != true) return;
        await File.WriteAllTextAsync(dialog.FileName, GambleService.ToCsv(data), new System.Text.UTF8Encoding(true));
        Owner.Toasts.Success($"Exported {data.All.Count} rows");
    }

    /// <summary>Takes Gamble out of the sidebar again (Settings → Sidebar &amp; online brings it back).</summary>
    [RelayCommand]
    private void TurnOff()
    {
        var hidden = PrivacyState.ParseTabs(Owner.Settings.Current.HiddenTabs);
        hidden.Add("Gamble");
        Owner.Settings.Current.HiddenTabs = string.Join(",", hidden);
        Owner.Toasts.Info("Gamble is off — Settings → Sidebar & online turns it back on");
        Owner.Navigator.NavigateTo("Dashboard");
    }
}
