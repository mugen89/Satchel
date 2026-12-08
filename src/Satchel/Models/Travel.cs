using System.ComponentModel.DataAnnotations.Schema;
using CommunityToolkit.Mvvm.ComponentModel;
using Satchel.Core;

namespace Satchel.Models;

/// <summary>2.0.0 Travel: what a trip's line is — a plan for a day, a way to get somewhere, a stay, a ticket, or a cost.</summary>
public enum TripItemKind { Plan = 0, Flight = 1, Train = 2, Bus = 3, Car = 4, Ferry = 5, Stay = 6, Ticket = 7, Cost = 8 }

/// <summary>
/// 2.0.0 Travel: a trip — where, when (its dates; an idea without them has days to plan), with whom, a budget, a colour,
/// notes, and a reminder the evening before it starts. Its days' plans, bookings and costs are <see cref="TripItem"/>s, its
/// packing list <see cref="TripPack"/>s.
/// </summary>
public partial class Trip : Entity
{
    [ObservableProperty][property: Encrypted] private string _name = "";
    [ObservableProperty][property: Encrypted] private string _place = "";
    [ObservableProperty] private DateTime? _startsOn;
    [ObservableProperty] private DateTime? _endsOn;
    /// <summary>An idea's days to plan (a trip with dates has as many as they say).</summary>
    [ObservableProperty] private int _dayCount = 3;
    /// <summary>Who's coming along.</summary>
    [ObservableProperty][property: Encrypted] private string _with = "";
    /// <summary>What it may cost, in Satchel's currency (null: no budget).</summary>
    [ObservableProperty] private decimal? _budget;
    [ObservableProperty] private string _color = "sky";
    [ObservableProperty][property: Encrypted] private string _notes = "";
    /// <summary>A reminder the evening before it starts (from six).</summary>
    [ObservableProperty] private bool _remindBefore = true;
    /// <summary>2.0.0: its picture (from Satchel's picture gallery or this computer); none: the aeroplane in its colour.</summary>
    [ObservableProperty][property: Encrypted] private byte[]? _picture;

    [NotMapped] public bool HasPicture => Picture is { Length: > 0 };
    partial void OnPictureChanged(byte[]? value) => OnPropertyChanged(nameof(HasPicture));

    // ----- worked out by the page (not saved) -----
    [ObservableProperty][property: NotMapped] private bool _isOpen;
    /// <summary>The side's line: how far away it is, or how far in.</summary>
    [ObservableProperty][property: NotMapped] private string _sideText = "";
    /// <summary>Under way today.</summary>
    [ObservableProperty][property: NotMapped] private bool _isNow;

    [NotMapped] public string DisplayName => Name.Trim().Length > 0 ? Name.Trim() : Place.Trim().Length > 0 ? Place.Trim() : "A trip";
    [NotMapped] public bool HasDates => StartsOn != null;
    /// <summary>Its days: from its dates, or an idea's days to plan (1 to 60).</summary>
    [NotMapped] public int Days => StartsOn is { } s && EndsOn is { } e && e.Date >= s.Date ? Math.Min((e.Date - s.Date).Days + 1, 366) : Math.Clamp(DayCount, 1, 60);
    [NotMapped] public DateTime? LastDay => StartsOn?.Date.AddDays(Days - 1);

    partial void OnNameChanged(string value) => OnPropertyChanged(nameof(DisplayName));
    partial void OnPlaceChanged(string value) => OnPropertyChanged(nameof(DisplayName));
    partial void OnStartsOnChanged(DateTime? value) => RaiseDays();
    partial void OnEndsOnChanged(DateTime? value) => RaiseDays();
    partial void OnDayCountChanged(int value) => RaiseDays();
    private void RaiseDays()
    {
        OnPropertyChanged(nameof(HasDates));
        OnPropertyChanged(nameof(Days));
        OnPropertyChanged(nameof(LastDay));
    }
}

/// <summary>
/// 2.0.0 Travel: a trip's line — a plan for one of its days (or an idea, not on a day yet), a booking (a flight, a train, a
/// bus, a car, a ferry, a stay, a ticket) with when it starts and ends, where, its booking code and seat, or a cost; what it
/// cost (and the Money entry that paid for it), and the tickets and confirmations, kept in the File vault.
/// </summary>
public partial class TripItem : Entity
{
    public int TripId { get; set; }
    [ObservableProperty] private TripItemKind _kind;
    /// <summary>Its day in the trip, from 0; -1: an idea, not on a day yet.</summary>
    [ObservableProperty] private int _day;
    /// <summary>When it starts (minutes after midnight), if it has a time.</summary>
    [ObservableProperty] private int? _minutes;
    /// <summary>A booking's end: the day it arrives or checks out (null: its own day), and the time.</summary>
    [ObservableProperty] private int? _endDay;
    [ObservableProperty] private int? _endMinutes;
    [ObservableProperty][property: Encrypted] private string _title = "";
    [ObservableProperty][property: Encrypted] private string _place = "";
    /// <summary>The booking's code, a seat (never searched).</summary>
    [ObservableProperty][property: Encrypted] private string _reference = "";
    /// <summary>What it cost, in Satchel's currency (Money's entry says it when there is one).</summary>
    [ObservableProperty] private decimal? _cost;
    [ObservableProperty] private int? _moneyEntryId;
    /// <summary>The tickets and confirmations in the File vault, by id ("12,15").</summary>
    [ObservableProperty] private string _fileIds = "";
    [ObservableProperty][property: Encrypted] private string _notes = "";
    [ObservableProperty] private bool _isDone;
    [ObservableProperty] private int _sortOrder;

    [NotMapped] public string DisplayTitle => Title.Trim().Length > 0 ? Title.Trim() : Place.Trim().Length > 0 ? Place.Trim() : KindName(Kind);
    [NotMapped] public string Glyph => GlyphOf(Kind);
    /// <summary>A way of getting somewhere, a stay or a ticket (not a plan, not a cost).</summary>
    [NotMapped] public bool IsBooking => Kind is not (TripItemKind.Plan or TripItemKind.Cost);
    [NotMapped] public bool IsIdea => Day < 0;
    [NotMapped] public bool HasReference => Reference.Trim().Length > 0;
    [NotMapped] public List<int> Files => ReadIds(FileIds);
    [NotMapped] public bool HasFiles => Files.Count > 0;

    partial void OnTitleChanged(string value) => OnPropertyChanged(nameof(DisplayTitle));
    partial void OnPlaceChanged(string value) => OnPropertyChanged(nameof(DisplayTitle));
    partial void OnKindChanged(TripItemKind value)
    {
        OnPropertyChanged(nameof(Glyph));
        OnPropertyChanged(nameof(IsBooking));
        OnPropertyChanged(nameof(DisplayTitle));
    }
    partial void OnDayChanged(int value) => OnPropertyChanged(nameof(IsIdea));
    partial void OnReferenceChanged(string value) => OnPropertyChanged(nameof(HasReference));
    partial void OnFileIdsChanged(string value)
    {
        OnPropertyChanged(nameof(Files));
        OnPropertyChanged(nameof(HasFiles));
    }

    public static string KindName(TripItemKind kind) => kind switch
    {
        TripItemKind.Plan => "Plan",
        TripItemKind.Flight => "Flight",
        TripItemKind.Train => "Train",
        TripItemKind.Bus => "Bus",
        TripItemKind.Car => "Car",
        TripItemKind.Ferry => "Ferry",
        TripItemKind.Stay => "Stay",
        TripItemKind.Ticket => "Ticket",
        _ => "Cost"
    };

    public static string GlyphOf(TripItemKind kind) => kind switch
    {
        TripItemKind.Plan => Glyphs.MapPin,
        TripItemKind.Flight => Glyphs.Airplane,
        TripItemKind.Train => Glyphs.Train,
        TripItemKind.Bus => Glyphs.Bus,
        TripItemKind.Car => Glyphs.Car,
        TripItemKind.Ferry => Glyphs.Ferry,
        TripItemKind.Stay => Glyphs.Home,
        TripItemKind.Ticket => Glyphs.Ticket,
        _ => Glyphs.Cash
    };

    /// <summary>"12,15" → 12, 15 (each once; anything else left out).</summary>
    public static List<int> ReadIds(string? text) =>
        (text ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => int.TryParse(s, out var id) ? id : 0).Where(id => id > 0).Distinct().ToList();
}

/// <summary>2.0.0 Travel: a thing to pack for a trip, in its group; packed or not.</summary>
public partial class TripPack : Entity
{
    public int TripId { get; set; }
    [ObservableProperty][property: Encrypted] private string _text = "";
    [ObservableProperty] private string _group = "Other";
    [ObservableProperty] private bool _isPacked;
    [ObservableProperty] private int _sortOrder;
}
