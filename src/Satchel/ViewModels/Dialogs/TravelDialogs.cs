using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Core;
using Satchel.Models;
using Satchel.Services;

namespace Satchel.ViewModels.Dialogs;

/// <summary>
/// 2.0.0 Travel: a trip — where, its name, its days (both empty: an idea, with days to plan; a start without an end: so many
/// days from it), who's coming, a budget, a colour, notes, the reminder the evening before, private or not.
/// </summary>
public sealed partial class TripDialogViewModel : DialogViewModel
{
    public TripDialogViewModel(Trip? trip, string currency)
    {
        IsEdit = trip != null;
        _name = trip?.Name ?? "";
        _place = trip?.Place ?? "";
        _startsOn = trip?.StartsOn;
        _endsOn = trip?.EndsOn;
        _dayCount = trip == null ? 3 : Math.Clamp(trip.Days, 1, 60);
        _with = trip?.With ?? "";
        _budgetText = trip?.Budget is { } b ? b.ToString("0.##", CultureInfo.CurrentCulture) : "";
        _color = string.IsNullOrEmpty(trip?.Color) ? "sky" : trip.Color;
        _notes = trip?.Notes ?? "";
        _remindBefore = trip?.RemindBefore ?? true;
        _isPrivate = trip?.IsPrivate ?? false;
        Currency = currency;
    }

    public bool IsEdit { get; }
    public string Heading => IsEdit ? "Trip" : "A new trip";
    public override double DialogWidth => 560;
    public IReadOnlyList<ColorOption> Colors => Palettes.Tags;
    public string Currency { get; }

    [ObservableProperty] private string _name;
    [ObservableProperty] private string _place;
    [ObservableProperty][NotifyPropertyChangedFor(nameof(IsIdea), nameof(ShowDayCount), nameof(DayCountLabel), nameof(ShowRemind))] private DateTime? _startsOn;
    [ObservableProperty][NotifyPropertyChangedFor(nameof(ShowDayCount))] private DateTime? _endsOn;
    [ObservableProperty][NotifyPropertyChangedFor(nameof(DaysText))] private int _dayCount;
    [ObservableProperty] private string _with;
    [ObservableProperty] private string _budgetText;
    [ObservableProperty] private string _color;
    [ObservableProperty] private string _notes;
    [ObservableProperty] private bool _remindBefore;
    [ObservableProperty] private bool _isPrivate;
    [ObservableProperty] private string? _error;

    /// <summary>No start: an idea, with days to plan.</summary>
    public bool IsIdea => StartsOn == null;
    /// <summary>No end: so many days (an idea's, or from its start).</summary>
    public bool ShowDayCount => EndsOn == null;
    public string DayCountLabel => IsIdea ? "Days to plan" : "For";
    public string DaysText => DayCount == 1 ? "day" : "days";
    public bool ShowRemind => !IsIdea;

    partial void OnNameChanged(string value) => Error = null;
    partial void OnPlaceChanged(string value) => Error = null;
    partial void OnStartsOnChanged(DateTime? value) => Error = null;
    partial void OnEndsOnChanged(DateTime? value) => Error = null;
    partial void OnBudgetTextChanged(string value) => Error = null;

    [RelayCommand] private void FewerDays() => DayCount = Math.Max(1, DayCount - 1);
    [RelayCommand] private void MoreDays() => DayCount = Math.Min(60, DayCount + 1);

    [RelayCommand]
    private void SetColor(string? color)
    {
        if (color != null) Color = color;
    }

    [RelayCommand]
    private void Save()
    {
        if (Name.Trim().Length == 0 && Place.Trim().Length == 0) { Error = "Where to? A place, or a name for the trip"; return; }
        if (EndsOn != null && StartsOn == null) { Error = "On which day does it start? (Both days empty: an idea, without dates yet)"; return; }
        if (StartsOn is { } s && EndsOn is { } e)
        {
            if (e.Date < s.Date) { Error = "It ends before it starts"; return; }
            if ((e.Date - s.Date).Days + 1 > 366) { Error = "A trip of up to a year"; return; }
        }
        if (BudgetText.Trim().Length > 0 && Amounts.Parse(BudgetText) is null or <= 0) { Error = "The budget is a number, such as 900"; return; }
        Close("save");
    }

    [RelayCommand] private void Delete() => Close("delete");

    public void ApplyTo(Trip t)
    {
        t.Name = Name.Trim();
        t.Place = Place.Trim();
        int days = Math.Clamp(DayCount, 1, 60);
        t.StartsOn = StartsOn?.Date;
        t.EndsOn = StartsOn is { } s ? EndsOn?.Date ?? s.Date.AddDays(days - 1) : null;
        t.DayCount = t.StartsOn is { } start && t.EndsOn is { } end ? Math.Clamp((end - start).Days + 1, 1, 60) : days;
        t.With = With.Trim();
        t.Budget = BudgetText.Trim().Length > 0 ? Amounts.Parse(BudgetText) : null;
        t.Color = Color;
        t.Notes = Notes.Trim();
        t.RemindBefore = RemindBefore;
        t.IsPrivate = IsPrivate;
    }
}

/// <summary>2.0.0 Travel: what a trip's line is, to pick.</summary>
public sealed partial class TripKindChoice(TripItemKind kind, bool isOn) : ObservableObject
{
    public TripItemKind Kind { get; } = kind;
    public string Name => TripItem.KindName(Kind);
    public string Glyph => TripItem.GlyphOf(Kind);
    [ObservableProperty] private bool _isOn = isOn;
}

/// <summary>2.0.0 Travel: one of a trip's days, to pick (-1: not on a day yet; -2: the same day, for an end).</summary>
public sealed record TripDayChoice(int Day, string Label);

/// <summary>
/// 2.0.0 Travel: a trip's line — a plan, a way of getting somewhere (when it leaves and arrives), a stay (check-in, the
/// day it ends), a ticket or a cost — its day, where, the booking's code or seat, what it cost (and Money), notes.
/// </summary>
public sealed partial class TripItemDialogViewModel : DialogViewModel
{
    public const int SameDay = -2;

    public TripItemDialogViewModel(TripItem? item, Trip trip, TripItemKind kind, int day, string currency, MoneyEntry? paidBy = null)
    {
        IsEdit = item != null;
        var k = item?.Kind ?? kind;
        _kind = k;
        Kinds = Enum.GetValues<TripItemKind>().Select(x => new TripKindChoice(x, x == k)).ToList();
        DayChoices = [.. Enumerable.Range(0, trip.Days).Select(d => new TripDayChoice(d, TravelMath.DayTitle(trip, d))), new TripDayChoice(TravelMath.IdeaDay, "Not on a day yet")];
        _dayChoice = DayChoices.FirstOrDefault(c => c.Day == (item?.Day ?? day)) ?? DayChoices[0];
        EndDayChoices = [new TripDayChoice(SameDay, "The same day"), .. Enumerable.Range(0, trip.Days).Select(d => new TripDayChoice(d, TravelMath.DayTitle(trip, d)))];
        _endDayChoice = item?.EndDay is int e ? EndDayChoices.FirstOrDefault(c => c.Day == e) ?? EndDayChoices[0] : EndDayChoices[0];
        _title = item?.Title ?? "";
        _place = item?.Place ?? "";
        _timeText = item?.Minutes is int m ? TravelMath.Time(m) : "";
        _endTimeText = item?.EndMinutes is int em ? TravelMath.Time(em) : "";
        _reference = item?.Reference ?? "";
        _costText = item?.Cost is { } c ? c.ToString("0.##", CultureInfo.CurrentCulture) : "";
        _notes = item?.Notes ?? "";
        Currency = currency;
        PaidBy = paidBy;
    }

    public bool IsEdit { get; }
    public string Heading => IsEdit ? TripItem.KindName(Kind) : Kind switch
    {
        TripItemKind.Plan => "A plan",
        TripItemKind.Stay => "A stay",
        TripItemKind.Ticket => "A ticket",
        TripItemKind.Cost => "A cost",
        _ => "A " + TripItem.KindName(Kind).ToLowerInvariant()
    };
    public override double DialogWidth => 580;
    public IReadOnlyList<TripKindChoice> Kinds { get; }
    public IReadOnlyList<TripDayChoice> DayChoices { get; }
    public IReadOnlyList<TripDayChoice> EndDayChoices { get; }
    public string Currency { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Heading), nameof(TitlePlaceholder), nameof(PlacePlaceholder), nameof(TimeLabel), nameof(ShowEnd), nameof(EndLabel),
        nameof(ShowReference), nameof(ShowTime))]
    private TripItemKind _kind;
    [ObservableProperty][NotifyPropertyChangedFor(nameof(ShowEnd), nameof(ShowTime))] private TripDayChoice _dayChoice;
    [ObservableProperty] private TripDayChoice _endDayChoice;
    [ObservableProperty] private string _title;
    [ObservableProperty] private string _place;
    [ObservableProperty] private string _timeText;
    [ObservableProperty] private string _endTimeText;
    [ObservableProperty] private string _reference;
    [ObservableProperty] private string _costText;
    [ObservableProperty] private string _notes;
    [ObservableProperty] private bool _addToMoney;
    [ObservableProperty] private string? _error;

    public string TitlePlaceholder => Kind switch
    {
        TripItemKind.Plan => "What — the castle, a walk by the river",
        TripItemKind.Flight => "The flight — TP 1335 to Lisbon",
        TripItemKind.Train => "The train — the night train to Vienna",
        TripItemKind.Bus => "The bus — the airport shuttle",
        TripItemKind.Car => "The car — a hire car from the airport",
        TripItemKind.Ferry => "The ferry — to the island",
        TripItemKind.Stay => "Where you stay — Casa Azul",
        TripItemKind.Ticket => "What it's for — the aquarium, a concert",
        _ => "What it was — dinner, a taxi, a museum"
    };
    public string PlacePlaceholder => Kind switch
    {
        TripItemKind.Stay => "The address",
        TripItemKind.Car => "Where it's picked up",
        _ when TravelMath.IsTravel(Kind) => "From — and to",
        _ => "Where — optional"
    };
    public bool ShowTime => Kind != TripItemKind.Cost && DayChoice.Day >= 0;
    public string TimeLabel => Kind switch
    {
        TripItemKind.Stay => "Check-in",
        TripItemKind.Car => "Picked up at",
        TripItemKind.Plan or TripItemKind.Ticket => "At (if it's at a time)",
        _ => "Leaves at"
    };
    /// <summary>A way of getting somewhere arrives, a stay ends — on its day, or a later one.</summary>
    public bool ShowEnd => TravelMath.HasEnd(Kind) && DayChoice.Day >= 0;
    public string EndLabel => Kind == TripItemKind.Stay ? "Check-out" : Kind == TripItemKind.Car ? "Brought back" : "Arrives";
    public bool ShowReference => Kind is not (TripItemKind.Plan or TripItemKind.Cost);

    /// <summary>The Money entry that paid for it: what it cost comes from there.</summary>
    public MoneyEntry? PaidBy { get; }
    public bool IsPaidInMoney => PaidBy != null;
    public bool ShowCost => !IsPaidInMoney;
    public string PaidText => PaidBy is { } e ? $"{Amounts.Exact(Math.Abs(e.Amount), Currency)} · {Format.Date(e.Date)} — in Money" : "";
    public bool CanAddToMoney => PaidBy == null;

    partial void OnTitleChanged(string value) => Error = null;
    partial void OnPlaceChanged(string value) => Error = null;
    partial void OnTimeTextChanged(string value) => Error = null;
    partial void OnEndTimeTextChanged(string value) => Error = null;
    partial void OnCostTextChanged(string value) => Error = null;

    [RelayCommand]
    private void SetKind(TripKindChoice? choice)
    {
        if (choice == null) return;
        Kind = choice.Kind;
        foreach (var k in Kinds) k.IsOn = k.Kind == choice.Kind;
    }

    [RelayCommand]
    private void Save()
    {
        if (Title.Trim().Length == 0 && Place.Trim().Length == 0) { Error = Kind == TripItemKind.Cost ? "What was it? A word or two" : "What is it? A name, or where"; return; }
        if (ShowTime && TimeText.Trim().Length > 0 && TravelMath.ReadTime(TimeText) == null) { Error = "The time is like 07:40"; return; }
        if (ShowEnd && EndTimeText.Trim().Length > 0 && TravelMath.ReadTime(EndTimeText) == null) { Error = "The time is like 10:15"; return; }
        if (ShowEnd && EndDayChoice.Day != SameDay && EndDayChoice.Day < DayChoice.Day) { Error = "It ends before it starts"; return; }
        if (ShowCost && CostText.Trim().Length > 0 && Amounts.Parse(CostText) is null or < 0) { Error = "What it cost is a number, such as 89.90"; return; }
        if (Kind == TripItemKind.Cost && ShowCost && Amounts.Parse(CostText) is not > 0) { Error = "How much was it?"; return; }
        if (AddToMoney && CanAddToMoney && Amounts.Parse(CostText) is not > 0) { Error = "What did it cost? Money needs an amount"; return; }
        Close("save");
    }

    [RelayCommand] private void Delete() => Close("delete");

    public void ApplyTo(TripItem i)
    {
        i.Kind = Kind;
        i.Day = DayChoice.Day;
        i.Title = Title.Trim();
        i.Place = Place.Trim();
        i.Minutes = ShowTime ? TravelMath.ReadTime(TimeText) : null;
        if (ShowEnd)
        {
            i.EndDay = EndDayChoice.Day == SameDay || EndDayChoice.Day == DayChoice.Day ? null : EndDayChoice.Day;
            i.EndMinutes = TravelMath.ReadTime(EndTimeText);
        }
        else
        {
            i.EndDay = null;
            i.EndMinutes = null;
        }
        i.Reference = ShowReference ? Reference.Trim() : "";
        if (ShowCost) i.Cost = Amounts.Parse(CostText) is { } c and > 0 ? c : null;
        i.Notes = Notes.Trim();
    }
}
