using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Core;
using Satchel.Models;
using Satchel.Services;

namespace Satchel.ViewModels.Dialogs;

/// <summary>Whole numbers typed in a box: "15000", "15 000", "15,000", "15.000" (kilometres, a year).</summary>
internal static class HomeNumbers
{
    public static int Read(string? text)
    {
        var digits = new string((text ?? "").Where(char.IsDigit).ToArray());
        return digits.Length is > 0 and <= 9 && int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0;
    }

    public static string Edit(int value) => value > 0 ? value.ToString(CultureInfo.InvariantCulture) : "";

    public static double ReadDouble(string? text) =>
        Amounts.Parse(text) is { } v && v > 0 ? (double)v : 0;

    public static string Edit(double value) => value > 0 ? value.ToString("0.##", CultureInfo.CurrentCulture) : "";
}

/// <summary>
/// A thing you own or a vehicle (2.0.0, Home &amp; car). The values are copied back only on Save. A new vehicle can bring its
/// renewals along — the insurance, the registration, the inspection, the vignette, the next service — as jobs with reminders.
/// </summary>
public sealed partial class HomeItemDialogViewModel : DialogViewModel
{
    private readonly HomeItem _item;

    public HomeItemDialogViewModel(HomeItem item, bool isNew, IReadOnlyList<string> places)
    {
        _item = item;
        IsNew = isNew;
        Places = places;
        _name = item.Name;
        _place = item.Place;
        _brand = item.Brand;
        _model = item.Model;
        _serial = item.Serial;
        _boughtOn = item.BoughtOn;
        _boughtAt = item.BoughtAt;
        _priceText = Amounts.Edit(item.Price);
        _warrantyUntil = item.WarrantyUntil;
        _notes = item.Notes;
        _plate = item.Plate;
        _vin = item.Vin;
        _yearText = item.Year > 0 ? item.Year.ToString(CultureInfo.InvariantCulture) : "";
    }

    public static IReadOnlyList<string> DefaultPlaces { get; } = ["Kitchen", "Living room", "Bedroom", "Bathroom", "Hall", "Office", "Garage", "Garden", "Basement", "Balcony"];

    public bool IsNew { get; }
    public bool IsVehicle => _item.IsVehicle;
    public bool IsThing => !_item.IsVehicle;
    public bool IsNewVehicle => IsNew && IsVehicle;
    public IReadOnlyList<string> Places { get; }
    public string Heading => (IsNew, IsVehicle) switch
    {
        (true, true) => "New vehicle",
        (true, false) => "New thing",
        (false, true) => "Vehicle",
        _ => "Thing"
    };
    public string NamePlaceholder => IsVehicle ? "The family car, the scooter…" : "Washing machine, boiler, laptop…";
    public string NotesPlaceholder => IsVehicle ? "The tyre size, the oil it takes, the garage that services it…" : "The size, the filter it takes, who services it, the code of the alarm…";
    public override double DialogWidth => 640;
    public override bool CloseOnBackdrop => false;

    [ObservableProperty][NotifyCanExecuteChangedFor(nameof(SaveCommand))] private string _name;
    [ObservableProperty] private string _place;
    [ObservableProperty] private string _brand;
    [ObservableProperty] private string _model;
    [ObservableProperty] private string _serial;
    [ObservableProperty] private DateTime? _boughtOn;
    [ObservableProperty] private string _boughtAt;
    [ObservableProperty][NotifyPropertyChangedFor(nameof(PriceHint))] private string _priceText;
    [ObservableProperty] private DateTime? _warrantyUntil;
    [ObservableProperty] private string _notes;
    [ObservableProperty] private string _plate;
    [ObservableProperty] private string _vin;
    [ObservableProperty] private string _yearText;

    // a new vehicle's renewals and its next service (each one given becomes a job with reminders)
    [ObservableProperty] private DateTime? _insuranceUntil;
    [ObservableProperty] private DateTime? _registrationUntil;
    [ObservableProperty] private DateTime? _inspectionUntil;
    [ObservableProperty] private DateTime? _vignetteUntil;
    [ObservableProperty] private DateTime? _serviceOn;
    [ObservableProperty] private string _serviceKmText = "";

    public string PriceHint => PriceText.Trim().Length > 0 && Amounts.Parse(PriceText) == null ? "That isn't a number" : "";

    /// <summary>The warranty from the day it was bought (or today): 1, 2, 3 or 5 years.</summary>
    [RelayCommand]
    private void WarrantyYears(string? years)
    {
        if (!int.TryParse(years, out var n) || n <= 0) return;
        WarrantyUntil = (BoughtOn ?? DateTime.Today).Date.AddYears(n);
    }

    [RelayCommand] private void Delete() => Close("delete");

    private bool CanSave() => Name.Trim().Length > 0;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private void Save()
    {
        _item.Name = Name.Trim();
        _item.Place = Place.Trim();
        _item.Brand = Brand.Trim();
        _item.Model = Model.Trim();
        _item.Serial = Serial.Trim();
        _item.BoughtOn = BoughtOn?.Date;
        _item.BoughtAt = BoughtAt.Trim();
        _item.Price = Amounts.Parse(PriceText) is { } p && p > 0 ? p : null;
        _item.WarrantyUntil = WarrantyUntil?.Date;
        _item.Notes = Notes.Trim();
        _item.Plate = Plate.Trim().ToUpper(CultureInfo.CurrentCulture);
        _item.Vin = Vin.Trim().ToUpperInvariant();
        int year = HomeNumbers.Read(YearText);
        _item.Year = year is >= 1886 and <= 2200 ? year : 0;
        Close(true);
    }

    /// <summary>The jobs a new vehicle comes with, from the dates given (after Save, with the vehicle's id).</summary>
    public List<HomeJob> StarterJobs(int itemId)
    {
        var jobs = new List<HomeJob>();
        void Renewal(HomeJobKind kind, DateTime? until)
        {
            if (until is not { } date) return;
            var (months, _, keeps, remind) = HomeMath.Defaults(kind, vehicle: true);
            jobs.Add(new HomeJob { ItemId = itemId, Kind = kind, EveryMonths = months, KeepsDate = keeps, RemindDays = remind, DueOn = date.Date, IsPrivate = _item.IsPrivate });
        }
        Renewal(HomeJobKind.Insurance, InsuranceUntil);
        Renewal(HomeJobKind.Registration, RegistrationUntil);
        Renewal(HomeJobKind.Inspection, InspectionUntil);
        Renewal(HomeJobKind.Vignette, VignetteUntil);
        int km = HomeNumbers.Read(ServiceKmText);
        if (ServiceOn != null || km > 0)
        {
            var (months, every, keeps, remind) = HomeMath.Defaults(HomeJobKind.Service, vehicle: true);
            jobs.Add(new HomeJob
            {
                ItemId = itemId, Kind = HomeJobKind.Service, EveryMonths = months, EveryKm = every, KeepsDate = keeps, RemindDays = remind,
                DueOn = ServiceOn?.Date, DueKm = km, IsPrivate = _item.IsPrivate
            });
        }
        return jobs;
    }
}

/// <summary>
/// A job that comes back (2.0.0, Home &amp; car): what, for which thing or vehicle, how often (months, and kilometres for a
/// vehicle), when it's due next, and how early to be reminded. Choosing a kind on a new job fills in its usual rhythm.
/// </summary>
public sealed partial class HomeJobDialogViewModel : DialogViewModel
{
    private readonly HomeJob _job;
    private readonly Func<int, bool> _isVehicle;
    private readonly Func<int, int> _odometerOf;
    private (int Months, int Km, bool KeepsDate, int RemindDays) _defaults;

    public HomeJobDialogViewModel(HomeJob job, bool isNew, IReadOnlyList<Choice<int>> items, Func<int, bool> isVehicle, Func<int, int> odometerOf)
    {
        _job = job;
        _isVehicle = isVehicle;
        _odometerOf = odometerOf;
        IsNew = isNew;
        Items = items;
        _item = items.FirstOrDefault(i => i.Value == job.ItemId) ?? items[0];
        _kind = job.Kind;
        _title = job.Title;
        _everyMonths = job.EveryMonths;
        _everyKmText = HomeNumbers.Edit(job.EveryKm);
        _dueOn = job.DueOn;
        _dueKmText = HomeNumbers.Edit(job.DueKm);
        _keepsDate = job.KeepsDate;
        _remindDays = job.RemindDays;
        _notes = job.Notes;
        if (isNew)
        {
            _defaults = HomeMath.Defaults(job.Kind, IsVehicleSelected);
            (_everyMonths, int km, _keepsDate, _remindDays) = _defaults;
            _everyKmText = HomeNumbers.Edit(km);
        }
    }

    public bool IsNew { get; }
    public string Heading => IsNew ? "New job" : "Job";
    public override double DialogWidth => 600;
    public override bool CloseOnBackdrop => false;
    public IReadOnlyList<Choice<int>> Items { get; }

    public static IReadOnlyList<Choice<HomeJobKind>> Kinds { get; } = HomeMath.JobKinds.Select(k => new Choice<HomeJobKind>(k, HomeMath.KindTitle(k), HomeMath.KindGlyph(k))).ToList();

    public static IReadOnlyList<Choice<int>> MonthChoices { get; } =
    [
        new(0, "Once (no repeat by time)"), new(1, "Every month"), new(2, "Every 2 months"), new(3, "Every 3 months"), new(4, "Every 4 months"), new(6, "Every 6 months"),
        new(12, "Every year"), new(18, "Every 18 months"), new(24, "Every 2 years"), new(36, "Every 3 years"), new(48, "Every 4 years"), new(60, "Every 5 years"), new(120, "Every 10 years")
    ];

    public static IReadOnlyList<Choice<int>> RemindChoices { get; } =
        [new(-1, "No reminder"), new(0, "On the day"), new(7, "A week before"), new(14, "Two weeks before"), new(30, "A month before"), new(60, "Two months before")];

    [ObservableProperty][NotifyPropertyChangedFor(nameof(IsVehicleSelected), nameof(OdometerHint))] private Choice<int> _item;
    [ObservableProperty][NotifyPropertyChangedFor(nameof(TitlePlaceholder))] private HomeJobKind _kind;
    [ObservableProperty] private string _title;
    [ObservableProperty][NotifyPropertyChangedFor(nameof(RepeatHint))] private int _everyMonths;
    [ObservableProperty][NotifyPropertyChangedFor(nameof(RepeatHint))] private string _everyKmText;
    [ObservableProperty] private DateTime? _dueOn;
    [ObservableProperty] private string _dueKmText;
    [ObservableProperty][NotifyPropertyChangedFor(nameof(RepeatHint))] private bool _keepsDate;
    [ObservableProperty] private int _remindDays;
    [ObservableProperty] private string _notes;

    public bool IsVehicleSelected => _isVehicle(Item.Value);
    public string TitlePlaceholder => HomeMath.KindTitle(Kind);
    public string OdometerHint => IsVehicleSelected && _odometerOf(Item.Value) is > 0 and var km ? "The reading now: " + HomeMath.Km(km) : "";
    public string RepeatHint => EveryMonths <= 0 && HomeNumbers.Read(EveryKmText) <= 0
        ? "Once: done, it has no next date."
        : KeepsDate ? "Done, the next date keeps to the calendar — the same day the next time round, however early or late it was done."
        : "Done, the next date counts from the day it was done" + (IsVehicleSelected && HomeNumbers.Read(EveryKmText) > 0 ? ", and the distance from the reading then." : ".");

    partial void OnKindChanged(HomeJobKind value) => ApplyDefaults();
    partial void OnItemChanged(Choice<int> value) => ApplyDefaults();

    /// <summary>A new job takes the kind's usual rhythm — unless you've changed it already.</summary>
    private void ApplyDefaults()
    {
        if (!IsNew) return;
        bool untouched = EveryMonths == _defaults.Months && HomeNumbers.Read(EveryKmText) == _defaults.Km && KeepsDate == _defaults.KeepsDate && RemindDays == _defaults.RemindDays;
        var next = HomeMath.Defaults(Kind, IsVehicleSelected);
        if (untouched)
        {
            EveryMonths = next.Months;
            EveryKmText = HomeNumbers.Edit(next.Km);
            KeepsDate = next.KeepsDate;
            RemindDays = next.RemindDays;
        }
        _defaults = next;
    }

    [RelayCommand] private void Delete() => Close("delete");

    [RelayCommand]
    private void Save()
    {
        bool vehicle = IsVehicleSelected;
        _job.ItemId = Item.Value;
        _job.Kind = Kind;
        _job.Title = Title.Trim();
        _job.EveryMonths = Math.Max(0, EveryMonths);
        _job.EveryKm = vehicle ? HomeNumbers.Read(EveryKmText) : 0;
        _job.DueOn = DueOn?.Date;
        _job.DueKm = vehicle ? HomeNumbers.Read(DueKmText) : 0;
        _job.KeepsDate = KeepsDate;
        _job.RemindDays = RemindDays;
        _job.Notes = Notes.Trim();
        Close(true);
    }
}

/// <summary>
/// A line of the log (2.0.0, Home &amp; car): fuel (litres, a full tank or not, the reading) or a cost (a service, a repair,
/// parts, insurance, tax…) for a thing or a vehicle.
/// </summary>
public sealed partial class HomeLogDialogViewModel : DialogViewModel
{
    private readonly HomeLog _log;
    private readonly Func<int, bool> _isVehicle;
    private readonly Func<int, int> _odometerOf;
    private readonly string _currency;

    public HomeLogDialogViewModel(HomeLog log, bool isNew, IReadOnlyList<Choice<int>> items, Func<int, bool> isVehicle, Func<int, int> odometerOf, string currency, double usualLitres)
    {
        _log = log;
        _isVehicle = isVehicle;
        _odometerOf = odometerOf;
        _currency = currency;
        IsNew = isNew;
        Items = items;
        _item = items.FirstOrDefault(i => i.Value == log.ItemId) ?? items[0];
        _kind = log.Kind;
        _date = log.Date;
        _amountText = Amounts.Edit(log.Amount);
        _litresText = HomeNumbers.Edit(log.Litres > 0 ? log.Litres : 0);
        _fullTank = log.FullTank;
        _odometerText = HomeNumbers.Edit(log.Odometer);
        _note = log.Note;
        UsualLitres = usualLitres;
    }

    public bool IsNew { get; }
    public string Heading => (IsNew, Kind == HomeLogKind.Fuel) switch
    {
        (true, true) => "Fuel",
        (true, false) => "New cost",
        (false, true) => "Fuel",
        _ => "Cost"
    };
    public override double DialogWidth => 560;
    public IReadOnlyList<Choice<int>> Items { get; }
    public double UsualLitres { get; }

    public static IReadOnlyList<Choice<HomeLogKind>> Kinds { get; } = HomeMath.LogKinds.Select(k => new Choice<HomeLogKind>(k, HomeMath.LogTitle(k), HomeMath.LogGlyph(k))).ToList();

    [ObservableProperty][NotifyPropertyChangedFor(nameof(IsVehicleSelected), nameof(OdometerHint))] private Choice<int> _item;
    [ObservableProperty][NotifyPropertyChangedFor(nameof(IsFuel), nameof(Heading), nameof(NotePlaceholder))] private HomeLogKind _kind;
    [ObservableProperty] private DateTime? _date;
    [ObservableProperty][NotifyPropertyChangedFor(nameof(PerLitre), nameof(AmountHint))][NotifyCanExecuteChangedFor(nameof(SaveCommand))] private string _amountText;
    [ObservableProperty][NotifyPropertyChangedFor(nameof(PerLitre))][NotifyCanExecuteChangedFor(nameof(SaveCommand))] private string _litresText;
    [ObservableProperty] private bool _fullTank;
    [ObservableProperty][NotifyPropertyChangedFor(nameof(OdometerHint))] private string _odometerText;
    [ObservableProperty][NotifyCanExecuteChangedFor(nameof(SaveCommand))] private string _note;

    public bool IsFuel => Kind == HomeLogKind.Fuel;
    public bool IsVehicleSelected => _isVehicle(Item.Value);
    public string NotePlaceholder => IsFuel ? "Where, which fuel…" : "What it was: oil change, new brakes, the plumber…";
    public string AmountHint => AmountText.Trim().Length > 0 && Amounts.Parse(AmountText) == null ? "That isn't a number" : "";

    /// <summary>"1.62 € a litre", from the amount and the litres.</summary>
    public string PerLitre => IsFuel && Amounts.Parse(AmountText) is { } a && a > 0 && HomeNumbers.ReadDouble(LitresText) is > 0 and var l
        ? Amounts.Exact(Math.Round(a / (decimal)l, 3), _currency) + " a litre" : "";

    /// <summary>The last reading, and a word if the one typed is lower.</summary>
    public string OdometerHint
    {
        get
        {
            if (!IsVehicleSelected) return "";
            int last = _odometerOf(Item.Value), typed = HomeNumbers.Read(OdometerText);
            if (last <= 0) return "";
            if (typed > 0 && typed < last && (IsNew || typed != _log.Odometer)) return $"Lower than the last reading ({HomeMath.Km(last)}) — a typo?";
            return "Last reading: " + HomeMath.Km(last);
        }
    }

    [RelayCommand] private void Delete() => Close("delete");

    private bool CanSave() => Amounts.Parse(AmountText) is > 0 || HomeNumbers.ReadDouble(LitresText) > 0 || Note.Trim().Length > 0;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private void Save()
    {
        bool vehicle = IsVehicleSelected;
        _log.ItemId = Item.Value;
        _log.Kind = Kind;
        _log.Date = (Date ?? DateTime.Today).Date;
        _log.Amount = Amounts.Parse(AmountText) is { } a && a > 0 ? a : null;
        _log.Litres = IsFuel ? HomeNumbers.ReadDouble(LitresText) : 0;
        _log.FullTank = !IsFuel || FullTank;
        _log.Odometer = vehicle ? HomeNumbers.Read(OdometerText) : 0;
        _log.Note = Note.Trim();
        Close(true);
    }
}

/// <summary>
/// A job done (2.0.0, Home &amp; car): the day, the reading (a vehicle), what it cost and a note. It shows where the job moves
/// next before you say so.
/// </summary>
public sealed partial class HomeDoneDialogViewModel : DialogViewModel
{
    private readonly HomeJob _job;

    public HomeDoneDialogViewModel(HomeJob job, string forText, bool vehicle, int odometer, string currency)
    {
        _job = job;
        ForText = forText;
        IsVehicle = vehicle;
        Currency = currency;
        _doneOn = DateTime.Today;
        _kmText = vehicle && odometer > 0 ? HomeNumbers.Edit(odometer) : "";
    }

    public string Heading => _job.DisplayTitle + " done";
    public string ForText { get; }
    public bool IsVehicle { get; }
    public string Currency { get; }
    public override double DialogWidth => 480;

    [ObservableProperty][NotifyPropertyChangedFor(nameof(NextText))] private DateTime? _doneOn;
    [ObservableProperty][NotifyPropertyChangedFor(nameof(NextText))] private string _kmText;
    [ObservableProperty] private string _costText = "";
    [ObservableProperty] private string _note = "";

    public DateTime DoneDate => (DoneOn ?? DateTime.Today).Date;
    public int Km => IsVehicle ? HomeNumbers.Read(KmText) : 0;
    public decimal? Cost => Amounts.Parse(CostText) is { } c && c > 0 ? c : null;

    /// <summary>"Next: in 12 months, 12 Dec 2027 · at 135,300 km" — or that it has no next date.</summary>
    public string NextText
    {
        get
        {
            var (due, km) = HomeMath.NextAfter(_job, DoneDate, Km);
            var parts = new List<string>();
            if (due is { } d) parts.Add(Format.Date(d));
            if (km > 0) parts.Add("at " + HomeMath.Km(km));
            return parts.Count == 0 ? "It has no next date: it was a one-off." : "Next: " + string.Join(" or ", parts);
        }
    }

    [RelayCommand]
    private void Save() => Close(true);
}
