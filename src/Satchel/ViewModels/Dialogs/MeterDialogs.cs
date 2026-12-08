using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Core;
using Satchel.Models;
using Satchel.Services;

namespace Satchel.ViewModels.Dialogs;

/// <summary>2.0.0 Meters: a kind of meter to pick.</summary>
public sealed partial class MeterKindChoice(MeterKind kind, bool isOn) : ObservableObject
{
    public MeterKind Kind { get; } = kind;
    public string Name => UtilityMeter.KindName(Kind);
    public string Glyph => UtilityMeter.GlyphOf(Kind);
    [ObservableProperty] private bool _isOn = isOn;
}

/// <summary>2.0.0 Meters: a bill in Money a meter can go with (none: Id null).</summary>
public sealed record MeterBillChoice(int? Id, string Name);

/// <summary>
/// 2.0.0 Meters: a meter — its name, what it measures (the unit follows), two rates, the prices and the monthly fee, the
/// day it's read, its number, the bill in Money, a colour, notes.
/// </summary>
public sealed partial class MeterDialogViewModel : DialogViewModel
{
    public MeterDialogViewModel(UtilityMeter? meter, IReadOnlyList<MeterBillChoice> bills, string currency)
    {
        IsEdit = meter != null;
        var kind = meter?.Kind ?? MeterKind.Electricity;
        Kinds = Enum.GetValues<MeterKind>().Select(k => new MeterKindChoice(k, k == kind)).ToList();
        _kind = kind;
        _name = meter?.Name ?? "";
        _unit = meter?.Unit ?? UtilityMeter.UnitOf(kind);
        _hasNight = meter?.HasNight ?? false;
        _priceText = meter?.PriceText ?? "";
        _nightPriceText = meter?.NightPriceText ?? "";
        _feeText = meter?.FeeText ?? "";
        _currency = string.IsNullOrWhiteSpace(meter?.Currency) ? currency : meter.Currency;
        _remind = meter?.RemindDay != null;
        _remindDay = meter?.RemindDay ?? 1;
        _number = meter?.Number ?? "";
        _notes = meter?.Notes ?? "";
        _color = string.IsNullOrEmpty(meter?.Color) ? "amber" : meter.Color;
        Bills = [new MeterBillChoice(null, "None"), .. bills];
        _bill = Bills.FirstOrDefault(b => b.Id == meter?.SubscriptionId) ?? Bills[0];
    }

    public bool IsEdit { get; }
    public bool IsNew => !IsEdit;
    public string Heading => IsEdit ? "Meter" : "A new meter";
    public override double DialogWidth => 560;
    public IReadOnlyList<MeterKindChoice> Kinds { get; }
    public IReadOnlyList<MeterBillChoice> Bills { get; }
    public IReadOnlyList<ColorOption> Colors => Palettes.Tags;
    public bool HasBills => Bills.Count > 1;

    [ObservableProperty][NotifyPropertyChangedFor(nameof(CanHaveNight), nameof(PriceLabel))] private MeterKind _kind;
    [ObservableProperty] private string _name;
    [ObservableProperty][NotifyPropertyChangedFor(nameof(PriceLabel))] private string _unit;
    [ObservableProperty][NotifyPropertyChangedFor(nameof(ShowNight), nameof(PriceLabel))] private bool _hasNight;
    [ObservableProperty] private string _priceText;
    [ObservableProperty] private string _nightPriceText;
    [ObservableProperty] private string _feeText;
    [ObservableProperty] private string _currency;
    [ObservableProperty] private bool _remind;
    [ObservableProperty] private int _remindDay;
    [ObservableProperty] private string _number;
    [ObservableProperty] private string _notes;
    [ObservableProperty] private string _color;
    [ObservableProperty] private MeterBillChoice _bill;
    [ObservableProperty] private string? _error;

    /// <summary>Two rates are for electricity.</summary>
    public bool CanHaveNight => Kind == MeterKind.Electricity;
    public bool ShowNight => HasNight && CanHaveNight;
    public string PriceLabel => (ShowNight ? "Day price" : "Price") + (Unit.Trim().Length > 0 ? " of a " + Unit.Trim() : "");

    [RelayCommand]
    private void SetKind(MeterKindChoice? choice)
    {
        if (choice == null) return;
        // the unit follows, unless one of your own was written
        if (Unit.Trim().Length == 0 || Unit == UtilityMeter.UnitOf(Kind)) Unit = UtilityMeter.UnitOf(choice.Kind);
        Kind = choice.Kind;
        foreach (var k in Kinds) k.IsOn = k.Kind == choice.Kind;
    }

    [RelayCommand] private void LaterDay() => RemindDay = RemindDay >= 28 ? 1 : RemindDay + 1;
    [RelayCommand] private void EarlierDay() => RemindDay = RemindDay <= 1 ? 28 : RemindDay - 1;

    [RelayCommand]
    private void SetColor(string? color)
    {
        if (color != null) Color = color;
    }

    partial void OnPriceTextChanged(string value) => Error = null;
    partial void OnNightPriceTextChanged(string value) => Error = null;
    partial void OnFeeTextChanged(string value) => Error = null;

    [RelayCommand]
    private void Save()
    {
        bool Bad(string text) => text.Trim().Length > 0 && UtilityMeter.ParseMoney(text) == null;
        if (Bad(PriceText) || (ShowNight && Bad(NightPriceText))) { Error = "A price is a number, such as 0.2589"; return; }
        if (Bad(FeeText)) { Error = "The monthly fee is a number, such as 4.50"; return; }
        Close("save");
    }

    [RelayCommand] private void Delete() => Close("delete");

    public void ApplyTo(UtilityMeter m)
    {
        string Clean(string text) => UtilityMeter.ParseMoney(text) is { } v ? v.ToString(CultureInfo.InvariantCulture) : "";
        m.Name = Name.Trim();
        m.Kind = Kind;
        m.Unit = Unit.Trim().Length > 0 ? Unit.Trim() : UtilityMeter.UnitOf(Kind);
        m.HasNight = ShowNight;
        m.PriceText = Clean(PriceText);
        m.NightPriceText = ShowNight ? Clean(NightPriceText) : "";
        m.FeeText = Clean(FeeText);
        m.Currency = Currency.Trim().Length > 0 ? Currency.Trim().ToUpperInvariant() : "EUR";
        m.RemindDay = Remind ? Math.Clamp(RemindDay, 1, 28) : null;
        m.Number = Number.Trim();
        m.Notes = Notes.Trim();
        m.Color = Color;
        m.SubscriptionId = Bill.Id;
    }
}

/// <summary>
/// 2.0.0 Meters: a reading — the day, the figure (and the night one, for two rates), a new meter, a note; what it adds
/// since the reading before is said as it's typed, and a figure lower than that one is asked about.
/// </summary>
public sealed partial class MeterReadingDialogViewModel : DialogViewModel
{
    private readonly UtilityMeter _meter;
    private readonly List<MeterReading> _others;

    public MeterReadingDialogViewModel(UtilityMeter meter, MeterReading? reading, IEnumerable<MeterReading> all)
    {
        _meter = meter;
        IsEdit = reading != null;
        _others = MeterMath.Ordered(all.Where(r => reading == null || r.Id != reading.Id));
        _date = reading?.Date.Date ?? DateTime.Today;
        _valueText = reading != null ? Write(reading.Value) : "";
        _nightValueText = reading?.NightValue is { } n ? Write(n) : "";
        _isNewMeter = reading?.IsNewMeter ?? false;
        _note = reading?.Note ?? "";
    }

    public bool IsEdit { get; }
    public string Heading => IsEdit ? "Reading" : "Read " + _meter.DisplayName;
    public string Unit => _meter.Unit;
    public bool HasNight => _meter.HasNight;
    public string ValueLabel => HasNight ? "Day" : "What it shows";
    public override double DialogWidth => 460;

    [ObservableProperty][NotifyPropertyChangedFor(nameof(BeforeText), nameof(UseText))] private DateTime? _date;
    [ObservableProperty][NotifyPropertyChangedFor(nameof(UseText))] private string _valueText;
    [ObservableProperty][NotifyPropertyChangedFor(nameof(UseText))] private string _nightValueText;
    [ObservableProperty][NotifyPropertyChangedFor(nameof(UseText))] private bool _isNewMeter;
    [ObservableProperty] private string _note;
    [ObservableProperty] private string? _error;

    private MeterReading? Before => _others.LastOrDefault(r => r.Date.Date < (Date ?? DateTime.Today).Date);
    private MeterReading? After => _others.FirstOrDefault(r => r.Date.Date > (Date ?? DateTime.Today).Date);

    /// <summary>"The last one: 12 345 kWh on 1 Dec" (the one before the day picked).</summary>
    public string BeforeText => Before is { } b ? $"The one before: {Show(b)} on {Format.Date(b.Date)}" : "Its first reading";

    /// <summary>"+123 kWh since 1 Dec · 4.1 kWh a day", as it's typed.</summary>
    public string UseText
    {
        get
        {
            if (IsNewMeter || Before is not { } b || Parse(ValueText) is not { } v) return "";
            double use = v - b.Value + (HasNight && Parse(NightValueText) is { } n ? n - (b.NightValue ?? 0) : 0);
            int days = ((Date ?? DateTime.Today).Date - b.Date.Date).Days;
            if (use < 0 || days <= 0) return "";
            return $"+{MeterMath.Amount(use, Unit)} since {Format.Date(b.Date)} · {MeterMath.PerDay(use / days, Unit)}";
        }
    }

    private string Show(MeterReading r) => HasNight ? $"{MeterMath.Figure(r.Value, Unit)} · night {MeterMath.Figure(r.NightValue ?? 0, Unit)}" : MeterMath.Figure(r.Value, Unit);

    private static string Write(double v) => v.ToString("0.###", CultureInfo.CurrentCulture);

    /// <summary>"12 345,6", "12345.6", "12,345.6" → the number (a lone comma is a decimal one); null: not a number.</summary>
    public static double? Parse(string? text)
    {
        var t = (text ?? "").Trim().Replace(" ", "").Replace(" ", "").Replace("'", "");
        if (t.Length == 0) return null;
        int comma = t.LastIndexOf(','), dot = t.LastIndexOf('.');
        if (comma >= 0 && dot >= 0) t = comma > dot ? t.Replace(".", "").Replace(',', '.') : t.Replace(",", "");
        else if (comma >= 0) t = t.Replace(',', '.');
        return double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && v >= 0 && !double.IsInfinity(v) ? v : null;
    }

    partial void OnValueTextChanged(string value) => Error = null;
    partial void OnNightValueTextChanged(string value) => Error = null;
    partial void OnIsNewMeterChanged(bool value) => Error = null;
    partial void OnDateChanged(DateTime? value) => Error = null;

    [RelayCommand]
    private void Save()
    {
        var day = (Date ?? DateTime.Today).Date;
        if (day > DateTime.Today) { Error = "That day hasn't come yet"; return; }
        if (Parse(ValueText) is not { } v) { Error = "What does it show? A number, such as 12345.6"; return; }
        double? night = HasNight ? Parse(NightValueText) : null;
        if (HasNight && night == null) { Error = "And the night figure?"; return; }
        if (!IsNewMeter && Before is { } b && (v < b.Value || (HasNight && night < (b.NightValue ?? 0))))
        {
            Error = $"Lower than the one before ({Show(b)} on {Format.Date(b.Date)}) — a new meter? Tick it below";
            return;
        }
        if (After is { IsNewMeter: false } a && (v > a.Value || (HasNight && night > (a.NightValue ?? 0))))
        {
            Error = $"Higher than the one after ({Show(a)} on {Format.Date(a.Date)})";
            return;
        }
        Close("save");
    }

    [RelayCommand] private void Delete() => Close("delete");

    public void ApplyTo(MeterReading r)
    {
        r.Date = (Date ?? DateTime.Today).Date;
        r.Value = Parse(ValueText) ?? 0;
        r.NightValue = HasNight ? Parse(NightValueText) : null;
        r.IsNewMeter = IsNewMeter;
        r.Note = Note.Trim();
    }
}
