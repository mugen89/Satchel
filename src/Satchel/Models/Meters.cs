using System.ComponentModel.DataAnnotations.Schema;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Satchel.Models;

/// <summary>2.0.0 Meters: what a meter measures.</summary>
public enum MeterKind { Electricity = 0, Water = 1, Gas = 2, Heat = 3, Other = 4 }

/// <summary>
/// 2.0.0 Meters: an electricity, water, gas or heat meter — its unit, its price (a day and a night one for a two-rate
/// electricity meter), a monthly fee, the day of the month it's read, and the bill in Money it goes with.
/// </summary>
public partial class UtilityMeter : Entity
{
    [ObservableProperty][property: Encrypted] private string _name = "";
    [ObservableProperty] private MeterKind _kind;
    /// <summary>kWh, m³…</summary>
    [ObservableProperty] private string _unit = "kWh";
    /// <summary>Two rates (electricity): each reading has a day and a night figure.</summary>
    [ObservableProperty] private bool _hasNight;
    /// <summary>The price of a unit (the day one, for two rates), as written: "0.2589".</summary>
    [ObservableProperty] private string _priceText = "";
    [ObservableProperty] private string _nightPriceText = "";
    /// <summary>A fixed amount a month (a standing charge, the meter's rent).</summary>
    [ObservableProperty] private string _feeText = "";
    [ObservableProperty] private string _currency = "EUR";
    /// <summary>A reminder to read it on this day of the month (1–28); null: none.</summary>
    [ObservableProperty] private int? _remindDay;
    /// <summary>The meter's number, or the account it's billed to.</summary>
    [ObservableProperty][property: Encrypted] private string _number = "";
    [ObservableProperty][property: Encrypted] private string _notes = "";
    /// <summary>The bill in Money it goes with (its payments are shown beside what the readings cost).</summary>
    [ObservableProperty] private int? _subscriptionId;
    [ObservableProperty] private string _color = "amber";
    [ObservableProperty] private double _sortOrder;

    // ----- worked out by the page (not saved) -----
    [ObservableProperty][property: NotMapped] private bool _isOpen;
    [ObservableProperty][property: NotMapped] private string _lastText = "";
    [ObservableProperty][property: NotMapped] private bool _isDueToRead;
    [ObservableProperty][property: NotMapped] private bool _hasJump;

    [NotMapped] public string DisplayName => string.IsNullOrWhiteSpace(Name) ? KindName(Kind) : Name.Trim();
    [NotMapped] public decimal? Price => ParseMoney(PriceText);
    [NotMapped] public decimal? NightPrice => ParseMoney(NightPriceText);
    [NotMapped] public decimal? Fee => ParseMoney(FeeText);
    [NotMapped] public string Glyph => GlyphOf(Kind);

    partial void OnNameChanged(string value) => OnPropertyChanged(nameof(DisplayName));
    partial void OnKindChanged(MeterKind value)
    {
        OnPropertyChanged(nameof(DisplayName));
        OnPropertyChanged(nameof(Glyph));
    }

    public static string KindName(MeterKind kind) => kind switch
    {
        MeterKind.Electricity => "Electricity",
        MeterKind.Water => "Water",
        MeterKind.Gas => "Gas",
        MeterKind.Heat => "Heating",
        _ => "Meter"
    };

    /// <summary>The usual unit: kWh for electricity and heat, m³ for water and gas.</summary>
    public static string UnitOf(MeterKind kind) => kind is MeterKind.Water or MeterKind.Gas ? "m³" : "kWh";

    public static string GlyphOf(MeterKind kind) => kind switch
    {
        MeterKind.Electricity => Core.Glyphs.Lightning,
        MeterKind.Water => Core.Glyphs.Drop,
        MeterKind.Gas => Core.Glyphs.Flame,
        MeterKind.Heat => Core.Glyphs.Thermometer,
        _ => Core.Glyphs.Gauge
    };

    /// <summary>"0.2589", "0,2589", " 12 " → the amount; "" or not a number: none.</summary>
    public static decimal? ParseMoney(string? text)
    {
        var t = (text ?? "").Trim().Replace(" ", "");
        if (t.Length == 0) return null;
        if (t.Contains(',') && !t.Contains('.')) t = t.Replace(',', '.');
        return decimal.TryParse(t, NumberStyles.Number, CultureInfo.InvariantCulture, out var v) && v >= 0 ? v : null;
    }
}

/// <summary>2.0.0 Meters: what a meter showed on a day — the night figure too, for two rates.</summary>
public partial class MeterReading : Entity
{
    [ObservableProperty] private int _meterId;
    [ObservableProperty] private DateTime _date = DateTime.Today;
    /// <summary>The figure (the day one, for two rates).</summary>
    [ObservableProperty] private double _value;
    [ObservableProperty] private double? _nightValue;
    /// <summary>A new meter (or one set back to zero): it starts again here — nothing is worked out across it.</summary>
    [ObservableProperty] private bool _isNewMeter;
    [ObservableProperty][property: Encrypted] private string _note = "";
}
