using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Core;
using Satchel.Models;
using Satchel.Services;

namespace Satchel.ViewModels;

/// <summary>2.0.0 Travel: a trip starting within the week, on Today — when, and what's left to pack.</summary>
public sealed record TripSoonRow(int Id, string Text, string Color);

/// <summary>
/// 2.0.0 Travel: on Today, a trip under way — that day's plan and bookings, plans ticked off here too — and the trips
/// starting within the week, with what's left to pack.
/// </summary>
public sealed partial class TodayViewModel
{
    private Trip? _tripNow;

    public ObservableCollection<TripLine> TripLines { get; } = [];
    public ObservableCollection<TripSoonRow> TripsSoon { get; } = [];
    public bool HasTravel => _tripNow != null || TripsSoon.Count > 0;
    public bool HasTripNow => _tripNow != null;
    /// <summary>The trip under way, or "Trips coming up".</summary>
    public string TravelTitle => _tripNow?.DisplayName ?? (TripsSoon.Count == 1 ? "A trip coming up" : "Trips coming up");
    /// <summary>"Day 3 of 7".</summary>
    public string TravelCaption => _tripNow != null ? TravelMath.StateText(_tripNow, _travelDate) : "";
    /// <summary>Under way, and nothing on the day.</summary>
    public bool IsFreeTripDay => _tripNow != null && TripLines.Count == 0;
    private DateTime _travelDate = DateTime.Today;

    /// <summary>The day shown: the trip under way on it (its lines), and those starting within the week after it.</summary>
    private async Task LoadTravelAsync(int version, DateTime date)
    {
        Trip? now = null;
        List<TripLine> lines = [];
        List<TripSoonRow> soon = [];
        if (!PrivacyState.IsTabHidden("Travel"))
        {
            try
            {
                var day = date.Date;
                var trips = await _store.ListAsync<Trip>(q => q.Where(t => t.StartsOn != null));
                now = trips.Where(t => TravelMath.StateOf(t, day) == TravelMath.State.Now).OrderBy(t => t.StartsOn).ThenBy(t => t.Id).FirstOrDefault();
                var coming = trips.Where(t => TravelMath.StateOf(t, day) == TravelMath.State.Coming && (t.StartsOn!.Value.Date - day).Days <= TravelMath.SoonDays)
                    .OrderBy(t => t.StartsOn).ThenBy(t => t.Id).ToList();
                if (now != null && TravelMath.DayOn(now, day) is int on)
                {
                    int id = now.Id, days = now.Days;
                    var items = await _store.ListAsync<TripItem>(q => q.Where(i => i.TripId == id));
                    lines = TravelMath.LinesOn(items, on).Select(l => new TripLine(l.Item, l.IsEnd, days)).ToList();
                }
                if (coming.Count > 0)
                {
                    var ids = coming.Select(t => t.Id).ToList();
                    var packs = await _store.ListAsync<TripPack>(q => q.Where(p => ids.Contains(p.TripId)));
                    soon = coming.Select(t => new TripSoonRow(t.Id,
                        TravelMath.SoonText(t, day, packs.Count(p => p.TripId == t.Id && p.IsPacked), packs.Count(p => p.TripId == t.Id)), t.Color)).ToList();
                }
                _travelDate = day;
            }
            catch (Exception ex)
            {
                App.Log("Today: travel", ex);
            }
        }
        if (version != _version) return;
        _tripNow = now;
        Fill(TripLines, lines);
        Fill(TripsSoon, soon);
        foreach (var n in new[] { nameof(HasTravel), nameof(HasTripNow), nameof(TravelTitle), nameof(TravelCaption), nameof(IsFreeTripDay) }) OnPropertyChanged(n);
    }

    [RelayCommand]
    private void OpenTripNow()
    {
        if (_tripNow != null) _nav.NavigateTo("Travel", _tripNow.Id);
    }

    [RelayCommand]
    private void OpenTrip(TripSoonRow? row)
    {
        if (row != null) _nav.NavigateTo("Travel", row.Id);
    }

    /// <summary>A plan of the day ticked off (or not) — as on the trip's page.</summary>
    [RelayCommand]
    private async Task TickTripPlan(TripLine? line)
    {
        if (line is not { CanTick: true }) return;
        line.Item.IsDone = !line.Item.IsDone;
        line.Item.Touch();
        await _store.UpdateAsync(line.Item);
    }
}
