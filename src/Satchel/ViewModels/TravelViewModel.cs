using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.DependencyInjection;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels.Dialogs;

namespace Satchel.ViewModels;

/// <summary>2.0.0 Travel: a line of a trip's day — what's on it, or a booking that ends on it (an arrival, a check-out).</summary>
public sealed class TripLine(TripItem item, bool isEnd, int days)
{
    public TripItem Item { get; } = item;
    /// <summary>A booking that began on an earlier day and ends on this one (it moves with its start).</summary>
    public bool IsEnd { get; } = isEnd;
    public bool CanMove => !IsEnd;
    public bool CanEarlier => !IsEnd && Item.Day > 0;
    public bool CanLater => !IsEnd && Item.Day >= 0 && Item.Day < days - 1;
    public bool CanToIdeas => !IsEnd && Item.Day >= 0;
    public string Time => (IsEnd ? Item.EndMinutes : Item.Minutes) is int m ? TravelMath.Time(m) : "";
    public bool HasTime => Time.Length > 0;
    public string Glyph => Item.Glyph;
    public string Text => IsEnd ? (Item.Kind == TripItemKind.Stay ? "Check out — " : "Arrives — ") + Item.DisplayTitle : Item.DisplayTitle;
    public string Caption => TravelMath.LineCaption(Item, IsEnd);
    public bool HasCaption => Caption.Length > 0;
    /// <summary>A plan can be ticked off.</summary>
    public bool CanTick => !IsEnd && Item.Kind == TripItemKind.Plan;
    public bool IsBooking => Item.IsBooking;
}

/// <summary>2.0.0 Travel: one of a trip's days (or its ideas), with its lines and the box to add a plan.</summary>
public sealed partial class TripDayView : ObservableObject
{
    public int Day { get; init; }
    public string Title { get; init; } = "";
    public bool IsToday { get; init; }
    public bool IsIdeas => Day < 0;
    public ObservableCollection<TripLine> Lines { get; } = [];
    /// <summary>"Today", "2 of 3 done".</summary>
    [ObservableProperty] private string _caption = "";
    [ObservableProperty] private string _newPlan = "";
    public bool IsEmpty => Lines.Count == 0;

    public void Refresh()
    {
        int plans = Lines.Count(l => l.CanTick), done = Lines.Count(l => l.CanTick && l.Item.IsDone);
        Caption = string.Join(" · ", new[] { IsToday ? "Today" : "", plans > 0 && done > 0 ? $"{done} of {plans} done" : "" }.Where(s => s.Length > 0));
        OnPropertyChanged(nameof(IsEmpty));
    }
}

/// <summary>2.0.0 Travel: a ticket or confirmation of a booking, kept in the File vault.</summary>
public sealed record TripFileRow(int Id, string Name, TripItem Item);

/// <summary>2.0.0 Travel: a booking on the Bookings list — its day and times, where, its code, its tickets.</summary>
public sealed class TripBookingRow(TripItem item, string when, IReadOnlyList<TripFileRow> files)
{
    public TripItem Item { get; } = item;
    public string When { get; } = when;
    public IReadOnlyList<TripFileRow> Files { get; } = files;
    public bool HasFiles => Files.Count > 0;
}

/// <summary>2.0.0 Travel: a group of the packing list.</summary>
public sealed partial class TripPackGroup : ObservableObject
{
    public TripPackGroup(string name, IEnumerable<TripPack> items)
    {
        Name = name;
        foreach (var p in items) Items.Add(p);
    }

    public string Name { get; }
    public ObservableCollection<TripPack> Items { get; } = [];
    public string Caption => $"{Items.Count(p => p.IsPacked)} of {Items.Count}";
    public void Refresh() => OnPropertyChanged(nameof(Caption));
}

/// <summary>2.0.0 Travel: a cost on the budget — what it is, its day, the amount (Money's, when it's there) and Money.</summary>
public sealed class TripCostRow(TripItem item, decimal amount, string amountText, string caption, bool inMoney, bool canAddToMoney)
{
    public TripItem Item { get; } = item;
    public decimal Amount { get; } = amount;
    public string AmountText { get; } = amountText;
    public string Caption { get; } = caption;
    public bool InMoney { get; } = inMoney;
    public bool CanAddToMoney { get; } = canAddToMoney;
}

/// <summary>2.0.0 Travel: a kind of cost on the budget and what it came to.</summary>
public sealed record TripCostGroupRow(string Name, string AmountText, double Share);

/// <summary>
/// 2.0.0 Travel (Organize, after Projects): trips — coming up (the one under way first), ideas without dates yet, and past
/// ones; each with its days (plans, and the bookings that start or end on them; a plan typed with a time first goes at
/// that time), its bookings (travel, stays, tickets — times, places, the booking code, the tickets kept in the File vault),
/// a packing list (from the usual one, or another trip's), and a budget (what was spent by kind; costs added in Money).
/// </summary>
public sealed partial class TravelViewModel : PageViewModel
{
    private readonly INavigator _nav;
    private readonly DataStore _store;
    private readonly DialogService _dialogs;
    private readonly ToastService _toasts;
    private readonly SettingsService _settings;
    private List<Trip> _all = [];
    private bool _listPicked;

#if DEBUG
    /// <summary>Tests: the files picked to attach (there's no file dialog on the hidden desktop).</summary>
    internal static Func<string[]?>? PickFilesForTests;
#endif

    public TravelViewModel(INavigator nav, DataStore store, DialogService dialogs, ToastService toasts, SettingsService settings)
    {
        _nav = nav;
        _store = store;
        _dialogs = dialogs;
        _toasts = toasts;
        _settings = settings;
    }

    private static Ledger Ledger => App.Services.GetRequiredService<Ledger>();
    private static FileVault Vault => App.Services.GetRequiredService<FileVault>();
    private string Currency => _settings.Current.Currency;

    public override string Title => "Travel";

    public ObservableCollection<Trip> Trips { get; } = [];
    [ObservableProperty] private Trip? _selected;
    /// <summary>The list on the side: "coming" (and the one under way), "ideas", "past".</summary>
    [ObservableProperty] private string _show = "coming";
    [ObservableProperty] private string _search = "";
    /// <summary>The open trip's part: "days", "bookings", "packing", "budget".</summary>
    [ObservableProperty] private string _tab = "days";

    public bool HasAny => _all.Count > 0;
    public bool HasSelection => Selected != null;
    public bool ShowPickHint => HasAny && Selected == null;
    public bool IsListEmpty => HasAny && Trips.Count == 0;
    public string EmptyListText => Search.Trim().Length > 0 ? "None of these match." : Show switch
    {
        "ideas" => "No ideas — a trip without dates waits here until it has them.",
        "past" => "None yet.",
        _ => "Nothing coming up — a new trip, or give one of your ideas its dates."
    };

    public int ComingCount => _all.Count(t => TravelMath.StateOf(t, DateTime.Today) is TravelMath.State.Coming or TravelMath.State.Now);
    public int IdeasCount => _all.Count(t => TravelMath.StateOf(t, DateTime.Today) == TravelMath.State.Idea);
    public int PastCount => _all.Count(t => TravelMath.StateOf(t, DateTime.Today) == TravelMath.State.Past);

    /// <summary>"5 trips · Lisbon in spring under way", "5 trips · the next in 23 days".</summary>
    public string Caption
    {
        get
        {
            if (_all.Count == 0) return "None yet";
            var today = DateTime.Today;
            var now = _all.Where(t => TravelMath.StateOf(t, today) == TravelMath.State.Now).OrderBy(t => t.StartsOn).FirstOrDefault();
            var next = _all.Where(t => TravelMath.StateOf(t, today) == TravelMath.State.Coming).OrderBy(t => t.StartsOn).FirstOrDefault();
            return string.Join(" · ", new[]
            {
                _all.Count == 1 ? "1 trip" : $"{_all.Count} trips",
                now != null ? now.DisplayName + " under way" : next != null ? "the next " + TravelMath.StateText(next, today).ToLowerInvariant() : ""
            }.Where(s => s.Length > 0));
        }
    }

    // ----- the open trip: its header -----
    /// <summary>"Lisbon · with Mara and Teo".</summary>
    [ObservableProperty] private string _subtitle = "";
    [ObservableProperty] private string _whenText = "";
    [ObservableProperty] private string _stateText = "";
    [ObservableProperty] private bool _isNow;
    public bool HasNotes => Selected?.Notes.Trim().Length > 0;

    partial void OnSelectedChanged(Trip? oldValue, Trip? newValue)
    {
        if (oldValue != null) oldValue.IsOpen = false;
        if (newValue != null) newValue.IsOpen = true;
        NewPack = "";
        _ = BuildAsync();
    }

    partial void OnShowChanged(string value)
    {
        _listPicked = true;
        Fill();
        Selected = Trips.FirstOrDefault();
    }

    partial void OnSearchChanged(string value)
    {
        Fill();
        if (Selected == null || !Trips.Contains(Selected)) Selected = Trips.FirstOrDefault();
    }

    public override async Task OnNavigatedToAsync(object? parameter)
    {
        await LoadAsync();
        switch (parameter)
        {
            case int id when _all.FirstOrDefault(t => t.Id == id) is { } trip:
                OpenTrip(trip);
                break;
            case "new-trip":
                await New();
                break;
            // from search or the bin: a plan, a booking or a cost — its trip, where it's shown
            case string s when s.StartsWith("item:", StringComparison.Ordinal) && int.TryParse(s[5..], out var itemId):
                await OpenItemAsync(itemId);
                break;
        }
    }

    public override async Task<bool> RefreshInPlaceAsync()
    {
        await LoadAsync();
        return true;
    }

    /// <summary>Ctrl+N: a new trip.</summary>
    public override void OnNewShortcut() => _ = New();

    public override bool OnEscape()
    {
        if (Selected == null) return false;
        Selected = null;
        return true;
    }

    public async Task LoadAsync()
    {
        var keep = Selected?.Id;
        _all = await _store.ListAsync<Trip>();
        foreach (var t in _all) Work(t);
        // the first time: the list that has something (one under way or coming, else the ideas)
        if (!_listPicked && ComingCount == 0 && IdeasCount > 0) Show = "ideas";
        Fill();
        var pick = Trips.FirstOrDefault(t => t.Id == keep) ?? Trips.FirstOrDefault();
        if (ReferenceEquals(pick, Selected)) await BuildAsync();
        else Selected = pick;
    }

    /// <summary>A trip: its list, and it open.</summary>
    private void OpenTrip(Trip trip)
    {
        if (Search.Length > 0 && !Matches(trip, Search.Trim())) Search = "";
        var list = ListOf(trip, DateTime.Today);
        if (Show != list) Show = list;
        else Fill();
        Selected = Trips.FirstOrDefault(t => t.Id == trip.Id) ?? trip;
    }

    private async Task OpenItemAsync(int itemId)
    {
        var item = (await _store.ListAsync<TripItem>(q => q.Where(i => i.Id == itemId))).FirstOrDefault();
        if (item == null || _all.FirstOrDefault(t => t.Id == item.TripId) is not { } trip) return;
        Tab = item.Kind == TripItemKind.Cost ? "budget" : item.IsBooking ? "bookings" : "days";
        OpenTrip(trip);
    }

    private static string ListOf(Trip t, DateTime today) => TravelMath.StateOf(t, today) switch
    {
        TravelMath.State.Idea => "ideas",
        TravelMath.State.Past => "past",
        _ => "coming"
    };

    /// <summary>The side's line and mark.</summary>
    private static void Work(Trip t)
    {
        var today = DateTime.Today;
        var state = TravelMath.StateOf(t, today);
        t.IsNow = state == TravelMath.State.Now;
        var place = t.Name.Trim().Length > 0 ? t.Place.Trim() : "";
        t.SideText = string.Join(" · ", new[] { TravelMath.StateText(t, today), place }.Where(s => s.Length > 0));
    }

    private static bool Matches(Trip t, string q)
    {
        bool In(string s) => s.Contains(q, StringComparison.CurrentCultureIgnoreCase);
        return In(t.Name) || In(t.Place) || In(t.With) || In(t.Notes);
    }

    /// <summary>The side's list: the trips of the list that's open — or, something typed, every trip that matches.</summary>
    private void Fill()
    {
        var today = DateTime.Today;
        var q = Search.Trim();
        var list = q.Length > 0 ? _all.Where(t => Matches(t, q)) : _all.Where(t => ListOf(t, today) == Show);
        var byName = StringComparer.CurrentCultureIgnoreCase;
        list = q.Length > 0
            ? list.OrderBy(t => t.StartsOn == null ? 1 : 0).ThenByDescending(t => t.StartsOn).ThenBy(t => t.DisplayName, byName)
            : Show switch
            {
                "past" => list.OrderByDescending(t => t.StartsOn),
                "ideas" => list.OrderBy(t => t.DisplayName, byName),
                // the one under way first (it started first), then the nearest
                _ => list.OrderBy(t => t.StartsOn).ThenBy(t => t.DisplayName, byName)
            };
        Trips.Clear();
        foreach (var t in list) Trips.Add(t);
        RaiseList();
    }

    private void RaiseList()
    {
        foreach (var n in new[] { nameof(HasAny), nameof(Caption), nameof(ShowPickHint), nameof(IsListEmpty), nameof(EmptyListText),
                     nameof(ComingCount), nameof(IdeasCount), nameof(PastCount) })
            OnPropertyChanged(n);
    }

    private void BuildHeader()
    {
        var t = Selected;
        var today = DateTime.Today;
        if (t == null)
        {
            Subtitle = WhenText = StateText = "";
            IsNow = false;
            return;
        }
        Subtitle = string.Join(" · ", new[] { t.Name.Trim().Length > 0 ? t.Place.Trim() : "", t.With.Trim().Length > 0 ? "with " + t.With.Trim() : "" }.Where(s => s.Length > 0));
        WhenText = TravelMath.WhenText(t);
        StateText = TravelMath.StateText(t, today);
        IsNow = TravelMath.StateOf(t, today) == TravelMath.State.Now;
    }

    // ----- trips -----

    [RelayCommand]
    public async Task New()
    {
        var dialog = new TripDialogViewModel(null, Currency);
        if (await _dialogs.ShowAsync(dialog) is not "save") return;
        var t = new Trip();
        dialog.ApplyTo(t);
        await _store.AddAsync(t);
        _all.Add(t);
        Work(t);
        Tab = "days";
        OpenTrip(t);
        RaiseList();
        _toasts.Show($"{t.DisplayName} — kept", ToastKind.Success, "Undo", async () =>
        {
            await _store.DeleteForGoodAsync(t);
            await LoadAsync();
        }, durationMs: 6000);
    }

    [RelayCommand]
    private void SetShow(string? list)
    {
        if (list is "coming" or "ideas" or "past")
        {
            Search = "";
            Show = list;
        }
    }

    [RelayCommand]
    private void Open(Trip? t)
    {
        if (t != null) Selected = t;
    }

    /// <summary>2.0.0: a picture for the trip — Satchel's picture gallery first, or one from this computer (kept there too).</summary>
    [RelayCommand]
    private async Task ChoosePicture(Trip? t)
    {
        t ??= Selected;
        if (t == null) return;
        var picture = await PictureGallery.PickAsync(600, true, "Travel");
        if (picture == null) return;
        t.Picture = picture;
        t.Touch();
        await _store.UpdateAsync(t);
    }

    [RelayCommand]
    private async Task RemovePicture(Trip? t)
    {
        t ??= Selected;
        if (t?.Picture == null) return;
        t.Picture = null;
        t.Touch();
        await _store.UpdateAsync(t);
    }

    [RelayCommand]
    private async Task Edit(Trip? t)
    {
        t ??= Selected;
        if (t == null) return;
        var dialog = new TripDialogViewModel(t, Currency);
        switch (await _dialogs.ShowAsync(dialog))
        {
            case "save":
                int daysBefore = t.Days;
                dialog.ApplyTo(t);
                t.Touch();
                await _store.UpdateAsync(t);
                // shorter now: what was on the days it hasn't any more goes to the ideas; what ended on one ends on its last day
                int moved = 0;
                if (t.Days < daysBefore)
                {
                    var items = await _store.ListAsync<TripItem>(q => q.Where(i => i.TripId == t.Id));
                    foreach (var i in items.Where(i => i.Day >= t.Days || i.EndDay >= t.Days))
                    {
                        if (i.Day >= t.Days)
                        {
                            i.Day = TravelMath.IdeaDay;
                            i.EndDay = null;
                            moved++;
                        }
                        else i.EndDay = t.Days - 1 > i.Day ? t.Days - 1 : null;
                        await _store.UpdateAsync(i);
                    }
                }
                Work(t);
                OpenTrip(t);
                await BuildAsync();
                if (moved > 0) _toasts.Show(moved == 1 ? "One thing was on a day it hasn't any more — it's with the ideas now"
                    : $"{moved} things were on days it hasn't any more — they're with the ideas now", ToastKind.Info, durationMs: 6000);
                break;
            case "delete":
                await DeleteAsync(t);
                break;
        }
    }

    [RelayCommand]
    private Task Delete(Trip? t) => (t ?? Selected) is { } trip ? DeleteAsync(trip) : Task.CompletedTask;

    private async Task DeleteAsync(Trip t)
    {
        // its plans, bookings and packing go with it (and come back with it)
        var bin = await _store.BinAsync(t, db =>
        {
            db.Remove(t);
            db.SaveChanges();
        });
        _all.RemoveAll(x => x.Id == t.Id);
        var at = Trips.IndexOf(t);
        Fill();
        if (Selected == null || !Trips.Contains(Selected)) Selected = Trips.Count == 0 ? null : Trips[Math.Clamp(at, 0, Trips.Count - 1)];
        if (bin is { } entry)
            _toasts.Show($"{t.DisplayName} deleted", ToastKind.Info, "Undo", async () =>
            {
                await _store.RestoreFromBinAsync(entry);
                await LoadAsync();
                if (_all.FirstOrDefault(x => x.Id == t.Id) is { } back) OpenTrip(back);
            }, durationMs: 6000);
    }

    [RelayCommand]
    private void SetTab(string? tab)
    {
        if (tab is "days" or "bookings" or "packing" or "budget") Tab = tab;
    }
}
