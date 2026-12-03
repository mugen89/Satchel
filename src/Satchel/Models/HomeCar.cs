using System.ComponentModel.DataAnnotations.Schema;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Satchel.Core;

namespace Satchel.Models;

/// <summary>2.0.0, Home &amp; car: a thing you own, or a vehicle.</summary>
public enum HomeItemKind { Thing = 0, Vehicle = 1 }

/// <summary>
/// What a repeating job is: its icon, the words for it, and where its next date counts from (a renewal keeps its date every
/// year; a service counts from the day it was done).
/// </summary>
public enum HomeJobKind { Service = 0, Check = 1, Filter = 2, Tyres = 3, Clean = 4, Insurance = 10, Registration = 11, Inspection = 12, Vignette = 13, Other = 99 }

/// <summary>What a line in the log is: fuel, or a cost.</summary>
public enum HomeLogKind { Fuel = 0, Service = 1, Repair = 2, Parts = 3, Insurance = 4, Tax = 5, Parking = 6, Wash = 7, Other = 9 }

/// <summary>Opens a part of Home &amp; car ("Coming up", "Things", "Jobs", "Costs", "Item") and an item in it.</summary>
public sealed record HomeTarget(string Section, int? Id = null);

/// <summary>
/// 2.0.0: a thing you own (the washing machine, the boiler, a laptop) or a vehicle. A thing keeps its serial number, where
/// and when it was bought, the price, the warranty and its receipt (a file in the File vault); a vehicle its plate and VIN.
/// The words and the price are encrypted, like everything else.
/// </summary>
public partial class HomeItem : Entity
{
    [ObservableProperty] private HomeItemKind _kind;
    [ObservableProperty][property: Encrypted] private string _name = "";
    /// <summary>Where it is: "Kitchen", "Garage", "Garden" (things are grouped by it).</summary>
    [ObservableProperty][property: Encrypted] private string _place = "";
    [ObservableProperty][property: Encrypted] private string _brand = "";
    [ObservableProperty][property: Encrypted] private string _model = "";
    [ObservableProperty][property: Encrypted] private string _serial = "";
    [ObservableProperty] private DateTime? _boughtOn;
    [ObservableProperty][property: Encrypted] private string _boughtAt = "";
    /// <summary>What it cost, as invariant text (encrypted, like Money's amounts); "" = not given.</summary>
    [ObservableProperty][property: Encrypted] private string _priceText = "";
    [ObservableProperty] private DateTime? _warrantyUntil;
    /// <summary>The receipt or the warranty card, in the File vault (0 = none).</summary>
    [ObservableProperty] private int _receiptFileId;
    [ObservableProperty][property: Encrypted] private string _notes = "";
    /// <summary>A vehicle's registration plate and VIN, and its year.</summary>
    [ObservableProperty][property: Encrypted] private string _plate = "";
    [ObservableProperty][property: Encrypted] private string _vin = "";
    [ObservableProperty] private int _year;
    /// <summary>Sold, given away or thrown out: kept with its history, out of the way.</summary>
    [ObservableProperty] private bool _isGone;
    [ObservableProperty] private double _sortOrder;

    [NotMapped] public bool IsVehicle => Kind == HomeItemKind.Vehicle;
    [NotMapped] public decimal? Price { get => Amounts.ReadOptional(PriceText); set => PriceText = Amounts.Write(value); }
    [NotMapped] public string DisplayName => string.IsNullOrWhiteSpace(Name) ? (IsVehicle ? "A vehicle" : "A thing") : Name.Trim();
    [NotMapped] public string Glyph => IsVehicle ? Glyphs.Car : Glyphs.Box;
    /// <summary>"Bosch · WAN28" or "CA 1234 AB · 2017".</summary>
    [NotMapped] public string Subtitle => IsVehicle
        ? string.Join(" · ", new[] { Plate.Trim(), string.Join(" ", new[] { Brand.Trim(), Model.Trim() }.Where(s => s.Length > 0)), Year > 0 ? Year.ToString(CultureInfo.InvariantCulture) : "" }.Where(s => s.Length > 0))
        : string.Join(" · ", new[] { string.Join(" ", new[] { Brand.Trim(), Model.Trim() }.Where(s => s.Length > 0)), Place.Trim() }.Where(s => s.Length > 0));
}

/// <summary>
/// 2.0.0: a job that comes back — a car service every 12 months or 15,000 km, a new filter, the tyre change, the boiler
/// check, the insurance or the registration to renew. Done, it moves on to its next date (and distance).
/// </summary>
public partial class HomeJob : Entity
{
    /// <summary>The thing or vehicle it's for (0 = the home in general).</summary>
    [ObservableProperty] private int _itemId;
    [ObservableProperty] private HomeJobKind _kind;
    [ObservableProperty][property: Encrypted] private string _title = "";
    /// <summary>Every so many months (0 = not by time) and, for a vehicle, every so many km (0 = not by distance).</summary>
    [ObservableProperty] private int _everyMonths;
    [ObservableProperty] private int _everyKm;
    [ObservableProperty] private DateTime? _dueOn;
    /// <summary>Due at this odometer reading (km; 0 = not by distance).</summary>
    [ObservableProperty] private int _dueKm;
    [ObservableProperty] private DateTime? _lastDoneOn;
    [ObservableProperty] private int _lastDoneKm;
    /// <summary>The next date keeps to the calendar (a renewal: the insurance ends on the same day every year), rather than
    /// counting from the day it was done.</summary>
    [ObservableProperty] private bool _keepsDate;
    /// <summary>A reminder this many days before (also a week before and on the day).</summary>
    [ObservableProperty] private int _remindDays = 14;
    [ObservableProperty][property: Encrypted] private string _notes = "";

    [NotMapped] public string DisplayTitle => string.IsNullOrWhiteSpace(Title) ? HomeMath.KindTitle(Kind) : Title.Trim();
    [NotMapped] public string Glyph => HomeMath.KindGlyph(Kind);
    [NotMapped] public bool IsRenewal => Kind is HomeJobKind.Insurance or HomeJobKind.Registration or HomeJobKind.Inspection or HomeJobKind.Vignette;
}

/// <summary>2.0.0: a line in a thing's or a vehicle's log — fuel, or a cost (a service, a repair, parts, insurance…).</summary>
public partial class HomeLog : Entity
{
    [ObservableProperty] private int _itemId;
    /// <summary>The job this was (0 = none): marking a job done can note its cost here.</summary>
    [ObservableProperty] private int _jobId;
    [ObservableProperty] private HomeLogKind _kind;
    [ObservableProperty] private DateTime _date = DateTime.Today;
    [ObservableProperty][property: Encrypted] private string _amountText = "";
    /// <summary>Fuel: litres (or kWh for an electric car), and whether the tank was filled up (for the consumption).</summary>
    [ObservableProperty] private double _litres;
    [ObservableProperty] private bool _fullTank = true;
    /// <summary>The odometer then (km; 0 = not given).</summary>
    [ObservableProperty] private int _odometer;
    [ObservableProperty][property: Encrypted] private string _note = "";

    [NotMapped] public decimal? Amount { get => Amounts.ReadOptional(AmountText); set => AmountText = Amounts.Write(value); }
    [NotMapped] public bool IsFuel => Kind == HomeLogKind.Fuel;
    [NotMapped] public string Glyph => HomeMath.LogGlyph(Kind);
    [NotMapped] public string KindTitle => HomeMath.LogTitle(Kind);
}
