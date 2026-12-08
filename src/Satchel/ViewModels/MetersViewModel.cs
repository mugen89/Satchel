using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Controls;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels.Dialogs;

namespace Satchel.ViewModels;

/// <summary>2.0.0 Meters: a reading in the list — what it added since the one before, a day, and what it cost.</summary>
public sealed class MeterReadingRow(MeterReading reading, MeterPeriod? period, UtilityMeter meter, bool isJump)
{
    public MeterReading Reading { get; } = reading;
    public string DateText => Format.Date(Reading.Date);
    public string ValueText => meter.HasNight
        ? $"{MeterMath.Figure(Reading.Value, meter.Unit)} · night {MeterMath.Figure(Reading.NightValue ?? 0, meter.Unit)}"
        : MeterMath.Figure(Reading.Value, meter.Unit);
    /// <summary>"+123 kWh", "a new meter", "the first reading".</summary>
    public string UseText => period != null ? "+" + MeterMath.Amount(period.Use, meter.Unit) : Reading.IsNewMeter ? "a new meter" : "the first reading";
    public string PerDayText => period == null ? "" : $"{MeterMath.PerDay(period.PerDay, meter.Unit)} · {period.Days} day{(period.Days == 1 ? "" : "s")}";
    public string CostText => period?.Cost is { } c ? Subscription.FormatMoney(c, meter.Currency) : "";
    public bool IsJump { get; } = isJump;
    public bool IsNewMeter => Reading.IsNewMeter;
    public string Note => Reading.Note;
    public bool HasNote => Reading.Note.Length > 0;
}

/// <summary>2.0.0 Meters: a month of the linked bill — what was paid, and what the readings come to.</summary>
public sealed record MeterBillRow(string Month, string Paid, string FromReadings);

/// <summary>
/// 2.0.0 Meters (Keep, after Home &amp; car): electricity, water, gas and heat meters — readings, the use between them and
/// a day, months shared out by days, this month at the pace of late, this year against last, a jump that might be a leak,
/// the cost from the price and the monthly fee, the bill in Money beside it, and a reminder on the day it's read.
/// </summary>
public sealed partial class MetersViewModel : PageViewModel
{
    /// <summary>2.0.0: opened with this and a meter's id (the dashboard's Read): its reading to write down, due or not.</summary>
    public const string ReadNowPrefix = "read-now:";

    private readonly INavigator _nav;
    private readonly DataStore _store;
    private readonly DialogService _dialogs;
    private readonly ToastService _toasts;
    private readonly SettingsService _settings;
    private Dictionary<int, List<MeterReading>> _readings = [];
    private List<MeterPeriod> _periods = [];
    private int _billReads;

    public MetersViewModel(INavigator nav, DataStore store, DialogService dialogs, ToastService toasts, SettingsService settings)
    {
        _nav = nav;
        _store = store;
        _dialogs = dialogs;
        _toasts = toasts;
        _settings = settings;
    }

    public override string Title => "Meters";

    public ObservableCollection<UtilityMeter> Meters { get; } = [];
    public ObservableCollection<MeterReadingRow> Rows { get; } = [];
    public ObservableCollection<YearPair> YearMonths { get; } = [];
    public ObservableCollection<MeterBillRow> BillRows { get; } = [];
    [ObservableProperty] private UtilityMeter? _selected;
    [ObservableProperty] private int _chartYear = DateTime.Today.Year;

    public bool HasMeters => Meters.Count > 0;
    public bool HasSelection => Selected != null;
    public bool ShowPickHint => HasMeters && Selected == null;
    public bool HasReadings => Rows.Count > 0;
    public bool HasPeriods => _periods.Count > 0;
    public bool HasBillRows => BillRows.Count > 0;
    public bool HasJump => JumpText.Length > 0;

    /// <summary>"3 meters · 1 to read".</summary>
    public string Caption
    {
        get
        {
            if (Meters.Count == 0) return "None yet";
            int due = Meters.Count(m => m.IsDueToRead);
            return (Meters.Count == 1 ? "1 meter" : $"{Meters.Count} meters") + (due > 0 ? $" · {due} to read" : "");
        }
    }

    // ----- the open meter's figures -----
    [ObservableProperty] private string _subtitle = "";
    [ObservableProperty] private string _perDayFigure = "—";
    [ObservableProperty] private string _perDayCaption = "";
    [ObservableProperty] private string _monthFigure = "—";
    [ObservableProperty] private string _monthCaption = "";
    [ObservableProperty] private string _yearFigure = "—";
    [ObservableProperty] private string _yearCaption = "";
    [ObservableProperty] private string _jumpText = "";
    [ObservableProperty] private string _billTitle = "";
    /// <summary>Its bill, as Money shows it (none, Money hidden or the bill private: no card).</summary>
    [ObservableProperty] private bool _hasBill;
    [ObservableProperty] private string _chartCaption = "";

    partial void OnJumpTextChanged(string value) => OnPropertyChanged(nameof(HasJump));

    private bool _picking;

    partial void OnSelectedChanged(UtilityMeter? oldValue, UtilityMeter? newValue)
    {
        if (oldValue != null) oldValue.IsOpen = false;
        if (newValue != null)
        {
            newValue.IsOpen = true;
            // the chart opens on the year of its last reading (built once, below)
            _picking = true;
            try { ChartYear = LastRead(newValue)?.Year ?? DateTime.Today.Year; }
            finally { _picking = false; }
        }
        Build();
    }

    partial void OnChartYearChanged(int value)
    {
        if (!_picking) BuildChart();
    }

    public override async Task OnNavigatedToAsync(object? parameter)
    {
        await LoadAsync();
        switch (parameter)
        {
            case int id when Meters.FirstOrDefault(m => m.Id == id) is { } meter:
                Selected = meter;
                break;
            // a reminder: the meter, and its reading to write down if it's still to be read (the bell, days later: just the meter)
            case string s when s.StartsWith("read:", StringComparison.Ordinal) && int.TryParse(s[5..], out var id)
                               && Meters.FirstOrDefault(m => m.Id == id) is { } meter:
                Selected = meter;
                if (meter.IsDueToRead) await AddReading(meter);
                break;
            // Ctrl+K "Read a meter": the first one to be read, else the one open, else the first
            case "read" when (Meters.FirstOrDefault(m => m.IsDueToRead) ?? Selected ?? Meters.FirstOrDefault()) is { } meter:
                Selected = meter;
                await AddReading(meter);
                break;
            // 2.0.0, the dashboard's Read: the meter, and its reading to write down whenever
            case string s when s.StartsWith(ReadNowPrefix, StringComparison.Ordinal) && int.TryParse(s[ReadNowPrefix.Length..], out var id)
                               && Meters.FirstOrDefault(m => m.Id == id) is { } meter:
                Selected = meter;
                await AddReading(meter);
                break;
            // Recently changed or deleted: a reading opens its meter
            case string s when s.StartsWith("reading:", StringComparison.Ordinal) && int.TryParse(s[8..], out var rid)
                               && _readings.Values.SelectMany(x => x).FirstOrDefault(r => r.Id == rid) is { } reading
                               && Meters.FirstOrDefault(m => m.Id == reading.MeterId) is { } meter:
                Selected = meter;
                break;
            case "new-meter":
                await New();
                break;
        }
    }

    public override async Task<bool> RefreshInPlaceAsync()
    {
        await LoadAsync();
        return true;
    }

    /// <summary>Ctrl+N: a reading for the meter that's open; none open, a new meter.</summary>
    public override void OnNewShortcut() => _ = Selected is { } m ? AddReading(m) : New();

    public override bool OnEscape()
    {
        if (Selected == null) return false;
        Selected = null;
        return true;
    }

    public async Task LoadAsync()
    {
        var keep = Selected?.Id;
        var (meters, readings) = await _store.RunAsync(db => (db.UtilityMeters.OrderBy(m => m.SortOrder).ThenBy(m => m.CreatedAt).ToList(),
            db.MeterReadings.ToList()));
        _readings = readings.GroupBy(r => r.MeterId).ToDictionary(g => g.Key, g => g.ToList());
        Meters.Clear();
        foreach (var m in meters)
        {
            Work(m);
            Meters.Add(m);
        }
        RaiseList();
        var pick = Meters.FirstOrDefault(m => m.Id == keep) ?? Meters.FirstOrDefault();
        if (ReferenceEquals(pick, Selected)) Build();
        else Selected = pick;
    }

    private List<MeterReading> ReadingsOf(UtilityMeter m) => _readings.TryGetValue(m.Id, out var list) ? list : [];
    private DateTime? LastRead(UtilityMeter m) => ReadingsOf(m).Count == 0 ? null : ReadingsOf(m).Max(r => r.Date).Date;

    /// <summary>The side's line: when it was last read and what it showed; time to read it; a jump.</summary>
    private void Work(UtilityMeter m)
    {
        var ordered = MeterMath.Ordered(ReadingsOf(m));
        var last = ordered.LastOrDefault();
        var today = DateTime.Today;
        m.LastText = last == null ? "not read yet"
            : $"{MeterMath.ReadAgo(last.Date, today)} · {MeterMath.Figure(last.Value, m.Unit)}" + (m.HasNight ? $" · night {MeterMath.Figure(last.NightValue ?? 0, m.Unit)}" : "");
        m.IsDueToRead = MeterMath.IsDueToRead(m, last?.Date, today);
        m.HasJump = MeterMath.Jump(MeterMath.Periods(m, ordered)) != null;
    }

    private void RaiseList()
    {
        foreach (var n in new[] { nameof(HasMeters), nameof(Caption), nameof(ShowPickHint) }) OnPropertyChanged(n);
    }

    private string Cash(decimal amount) => Subscription.FormatMoney(amount, Selected?.Currency ?? _settings.Current.Currency);

    /// <summary>The open meter: its readings, figures, chart and bill.</summary>
    private void Build()
    {
        Rows.Clear();
        var m = Selected;
        _periods = m == null ? [] : MeterMath.Periods(m, ReadingsOf(m));
        if (m != null)
        {
            var ordered = MeterMath.Ordered(ReadingsOf(m));
            var jump = MeterMath.Jump(_periods);
            var byEnd = _periods.GroupBy(p => p.To).ToDictionary(g => g.Key, g => g.Last());
            for (int i = ordered.Count - 1; i >= 0; i--)
            {
                var r = ordered[i];
                var period = i > 0 && !r.IsNewMeter && byEnd.TryGetValue(r.Date.Date, out var p) ? p : null;
                Rows.Add(new MeterReadingRow(r, period, m, jump != null && period == jump.Period));
            }
            Subtitle = string.Join(" · ", new[]
            {
                UtilityMeter.KindName(m.Kind) + (m.HasNight ? ", two rates" : ""),
                m.Number.Length > 0 ? "No. " + m.Number : "",
                m.Price is { } price ? $"{Subscription.FormatPrice(price, m.Currency)} a {m.Unit}" + (m.HasNight && m.NightPrice is { } np ? $" (night {Subscription.FormatPrice(np, m.Currency)})" : "") : "no price yet",
                m.Fee is { } fee && fee > 0 ? $"{Cash(fee)} a month" : "",
                m.RemindDay is int d ? $"read on the {Ordinal(d)}" : ""
            }.Where(s => s.Length > 0));
            Figures(m, jump);
        }
        BuildChart();
        foreach (var n in new[] { nameof(HasSelection), nameof(ShowPickHint), nameof(HasReadings), nameof(HasPeriods) }) OnPropertyChanged(n);
        _ = LoadBillAsync();
    }

    public static string Ordinal(int day) => day + (day is 11 or 12 or 13 ? "th" : (day % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" });

    private void Figures(UtilityMeter m, MeterJump? jump)
    {
        var today = DateTime.Today;
        if (_periods.Count == 0)
        {
            PerDayFigure = MonthFigure = YearFigure = "—";
            PerDayCaption = Rows.Count == 0 ? "no readings yet" : "a second reading starts it";
            MonthCaption = YearCaption = "";
            JumpText = "";
            return;
        }
        var last = _periods[^1];
        PerDayFigure = MeterMath.Amount(Math.Round(last.PerDay, last.PerDay >= 10 ? 1 : 2), m.Unit);
        PerDayCaption = $"a day, from {Format.Date(last.From)} to {Format.Date(last.To)}";
        if (MeterMath.ThisMonth(m, _periods, today) is { } month)
        {
            MonthFigure = (month.Whole ? "" : "≈ ") + MeterMath.Amount(Math.Round(month.Use, month.Use >= 100 ? 0 : 1), m.Unit);
            MonthCaption = (month.Cost is { } c ? (month.Whole ? "" : "≈ ") + Cash(c) + " · " : "") + (month.Whole ? today.ToString("MMMM", CultureInfo.CurrentCulture) : "this month, at this pace");
        }
        if (MeterMath.YearAgainstLast(_periods) is { } year && year.Last > 0)
        {
            double change = (year.This - year.Last) / year.Last * 100;
            YearFigure = (change >= 0 ? "+" : "−") + Math.Abs(Math.Round(change)).ToString("0", CultureInfo.CurrentCulture) + "%";
            YearCaption = $"{MeterMath.Amount(Math.Round(year.This), m.Unit)} this year — {MeterMath.Amount(Math.Round(year.Last), m.Unit)} by this day last year";
        }
        else
        {
            YearFigure = "—";
            YearCaption = "a year of readings compares it";
        }
        JumpText = jump == null ? "" : JumpWords(m, jump);
    }

    /// <summary>"2.3 times the usual a day since 1 Dec (14.2 kWh against 6.1) — something left on?"</summary>
    public static string JumpWords(UtilityMeter m, MeterJump jump)
    {
        var why = m.Kind switch
        {
            MeterKind.Water => " — a leak, a dripping tap or a running toilet?",
            MeterKind.Gas => " — a leak, or the heating up?",
            MeterKind.Electricity => " — something left on?",
            _ => ""
        };
        var since = Format.Date(jump.Period.From);
        return jump.Times <= 0
            ? $"{MeterMath.PerDay(jump.Period.PerDay, m.Unit)} since {since}, where it's usually none{why}"
            : $"{jump.Times.ToString("0.#", CultureInfo.CurrentCulture)} times the usual a day since {since} ({MeterMath.PerDay(jump.Period.PerDay, m.Unit)} against {MeterMath.Amount(Math.Round(jump.Usual, jump.Usual >= 10 ? 1 : 2), m.Unit)}){why}";
    }

    private void BuildChart()
    {
        YearMonths.Clear();
        var m = Selected;
        if (m == null || _periods.Count == 0)
        {
            ChartCaption = "";
            return;
        }
        var months = MeterMath.Months(m, _periods).ToDictionary(x => (x.Year, x.Month));
        var culture = CultureInfo.CurrentCulture;
        for (int month = 1; month <= 12; month++)
        {
            months.TryGetValue((ChartYear, month), out var now);
            months.TryGetValue((ChartYear - 1, month), out var then);
            string Say(MeterMonth? x) => x == null ? "no readings" : MeterMath.Amount(Math.Round(x.Use, x.Use >= 100 ? 0 : 1), m.Unit) + (x.Cost is { } c ? " · " + Cash(c) : "");
            YearMonths.Add(new YearPair(new DateTime(ChartYear, month, 1).ToString("MMM", culture), now?.Use, then?.Use, Say(now), Say(then)));
        }
        double total = months.Values.Where(x => x.Year == ChartYear).Sum(x => x.Use);
        var cost = months.Values.Where(x => x.Year == ChartYear && x.Cost != null).Sum(x => x.Cost!.Value);
        ChartCaption = $"{MeterMath.Amount(Math.Round(total), m.Unit)} in {ChartYear}" + (cost > 0 ? $" · {Cash(cost)}" : "");
        OnPropertyChanged(nameof(CanNextYear));
    }

    public bool CanNextYear => ChartYear < DateTime.Today.Year;
    [RelayCommand] private void PreviousYear() => ChartYear--;
    [RelayCommand] private void NextYear() { if (CanNextYear) ChartYear++; }

    /// <summary>The linked bill's payments by month, beside what the readings come to (the last 12 months).</summary>
    private async Task LoadBillAsync()
    {
        int version = ++_billReads;
        var m = Selected;
        if (m?.SubscriptionId is not int billId)
        {
            BillRows.Clear();
            BillTitle = "";
            HasBill = false;
            OnPropertyChanged(nameof(HasBillRows));
            return;
        }
        var since = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1).AddMonths(-11);
        var (bill, payments) = await _store.RunAsync(db => (db.Subscriptions.FirstOrDefault(s => s.Id == billId),
            db.Payments.Where(p => p.SubscriptionId == billId && p.Date >= since).ToList()));
        if (version != _billReads) return;
        BillRows.Clear();
        HasBill = bill != null;
        if (bill == null)
        {
            BillTitle = "";
            OnPropertyChanged(nameof(HasBillRows));
            return;
        }
        BillTitle = bill.Name;
        var months = MeterMath.Months(m, _periods).ToDictionary(x => (x.Year, x.Month));
        for (var month = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1); month >= since; month = month.AddMonths(-1))
        {
            var paid = payments.Where(p => p.Date.Year == month.Year && p.Date.Month == month.Month).ToList();
            months.TryGetValue((month.Year, month.Month), out var used);
            if (paid.Count == 0 && used == null) continue;
            var paidText = paid.Count == 0 ? "—" : string.Join(" + ", paid.Select(p => Subscription.FormatMoney(p.Amount, p.Currency)));
            var fromReadings = used?.Cost is { } c ? Cash(c) : used != null ? MeterMath.Amount(Math.Round(used.Use), m.Unit) : "—";
            // the month the readings don't cover to its end yet
            if (used != null && used.Days < DateTime.DaysInMonth(month.Year, month.Month) && month.AddMonths(1) > DateTime.Today) fromReadings += " so far";
            BillRows.Add(new MeterBillRow(month.ToString("MMMM yyyy", CultureInfo.CurrentCulture), paidText, fromReadings));
        }
        OnPropertyChanged(nameof(HasBillRows));
    }

    [RelayCommand]
    private void OpenBill()
    {
        if (Selected?.SubscriptionId is int id) _nav.NavigateTo("Money", id);
    }

    // ----- meters -----

    /// <summary>Money's bills, by name, to pick the one a meter goes with.</summary>
    private async Task<List<MeterBillChoice>> BillsAsync()
    {
        var bills = await _store.RunAsync(db => db.Subscriptions.Where(s => s.Kind == MoneyKind.Bill).ToList());
        return bills.OrderBy(b => b.Name, StringComparer.CurrentCultureIgnoreCase).Select(b => new MeterBillChoice(b.Id, b.Name)).ToList();
    }

    [RelayCommand]
    public async Task New()
    {
        var dialog = new MeterDialogViewModel(null, await BillsAsync(), _settings.Current.Currency);
        if (await _dialogs.ShowAsync(dialog) is not "save") return;
        var m = new UtilityMeter { SortOrder = Meters.Count == 0 ? 0 : Meters.Max(x => x.SortOrder) + 1 };
        dialog.ApplyTo(m);
        await _store.AddAsync(m);
        Work(m);
        Meters.Add(m);
        RaiseList();
        Selected = m;
        _toasts.Show($"{m.DisplayName} — now its first reading", ToastKind.Success, "Add a reading", () => _ = AddReading(m), durationMs: 6000);
    }

    [RelayCommand]
    private async Task Edit(UtilityMeter? m)
    {
        m ??= Selected;
        if (m == null) return;
        var dialog = new MeterDialogViewModel(m, await BillsAsync(), _settings.Current.Currency);
        switch (await _dialogs.ShowAsync(dialog))
        {
            case "save":
                dialog.ApplyTo(m);
                m.Touch();
                await _store.UpdateAsync(m);
                Work(m);
                RaiseList();
                if (ReferenceEquals(m, Selected)) Build();
                break;
            case "delete":
                await DeleteAsync(m);
                break;
        }
    }

    [RelayCommand]
    private Task Delete(UtilityMeter? m) => (m ?? Selected) is { } meter ? DeleteAsync(meter) : Task.CompletedTask;

    private async Task DeleteAsync(UtilityMeter m)
    {
        var bin = await _store.BinAsync(m, db =>
        {
            db.Remove(m);
            db.SaveChanges();
        });
        Meters.Remove(m);
        _readings.Remove(m.Id);
        RaiseList();
        if (ReferenceEquals(Selected, m)) Selected = Meters.FirstOrDefault();
        if (bin is { } entry)
            _toasts.Show($"{m.DisplayName} deleted, with its readings", ToastKind.Info, "Undo", async () =>
            {
                await _store.RestoreFromBinAsync(entry);
                await LoadAsync();
                if (Meters.FirstOrDefault(x => x.Id == m.Id) is { } back) Selected = back;
            }, durationMs: 6000);
    }

    [RelayCommand]
    private void Open(UtilityMeter? m)
    {
        if (m != null) Selected = m;
    }

    // ----- readings -----

    [RelayCommand]
    private async Task AddReading(UtilityMeter? m)
    {
        m ??= Selected;
        if (m == null) return;
        var dialog = new MeterReadingDialogViewModel(m, null, ReadingsOf(m));
        if (await _dialogs.ShowAsync(dialog) is not "save") return;
        var r = new MeterReading { MeterId = m.Id };
        dialog.ApplyTo(r);
        await _store.AddAsync(r);
        await ReadAgainAsync(m);
        // what it added since the one before — or a jump (a new meter adds nothing)
        var periods = MeterMath.Periods(m, ReadingsOf(m));
        var period = r.IsNewMeter ? null : periods.LastOrDefault(p => p.To == r.Date.Date);
        var jump = period != null && MeterMath.Jump(periods) is { } j && j.Period == period ? j : null;
        if (jump != null) _toasts.Show(JumpWords(m, jump), ToastKind.Warning, durationMs: 9000, title: m.DisplayName + " — a jump");
        else _toasts.Success(period != null ? $"{m.DisplayName}: +{MeterMath.Amount(period.Use, m.Unit)} since {Format.Date(period.From)} · {MeterMath.PerDay(period.PerDay, m.Unit)}"
            : r.IsNewMeter ? $"{m.DisplayName}: a new meter, from {MeterMath.Figure(r.Value, m.Unit)}" : $"{m.DisplayName}: read");
    }

    [RelayCommand]
    private async Task EditReading(MeterReadingRow? row)
    {
        if (row == null || Selected is not { } m) return;
        var dialog = new MeterReadingDialogViewModel(m, row.Reading, ReadingsOf(m));
        switch (await _dialogs.ShowAsync(dialog))
        {
            case "save":
                dialog.ApplyTo(row.Reading);
                row.Reading.Touch();
                await _store.UpdateAsync(row.Reading);
                await ReadAgainAsync(m);
                break;
            case "delete":
                await DeleteReadingAsync(m, row.Reading);
                break;
        }
    }

    [RelayCommand]
    private Task DeleteReading(MeterReadingRow? row) => row != null && Selected is { } m ? DeleteReadingAsync(m, row.Reading) : Task.CompletedTask;

    private async Task DeleteReadingAsync(UtilityMeter m, MeterReading r)
    {
        var bin = await _store.BinAsync(r, db =>
        {
            db.Remove(r);
            db.SaveChanges();
        });
        await ReadAgainAsync(m);
        if (bin is { } entry)
            _toasts.Show($"The reading of {Format.Date(r.Date)} deleted", ToastKind.Info, "Undo", async () =>
            {
                await _store.RestoreFromBinAsync(entry);
                await ReadAgainAsync(m);
            }, durationMs: 6000);
    }

    /// <summary>One meter's readings read again, and shown.</summary>
    private async Task ReadAgainAsync(UtilityMeter m)
    {
        int id = m.Id;
        _readings[id] = await _store.RunAsync(db => db.MeterReadings.Where(r => r.MeterId == id).ToList());
        Work(m);
        RaiseList();
        if (ReferenceEquals(m, Selected)) Build();
    }
}
