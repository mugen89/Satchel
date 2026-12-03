using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Satchel.Core;
using Satchel.Models;

namespace Satchel.ViewModels;

public enum OccurrenceKind { Event, Task, Birthday, Item, Holiday }

/// <summary>A concrete appearance of an event / task / birthday — or a date from another tab — on the calendar.</summary>
public sealed partial class Occurrence : ObservableObject
{
    public OccurrenceKind Kind { get; init; }
    public CalendarEvent? Event { get; init; }
    public TaskItem? Task { get; init; }
    public Contact? Contact { get; init; }
    /// <summary>A bill, a loan payment, an episode, an expiring file… (<see cref="Services.CalendarFeed"/>).</summary>
    public Services.DatedItem? Item { get; init; }
    /// <summary>A holiday, in the agenda and "Coming up" (1.5.19).</summary>
    public Services.HolidayDay? Holiday { get; init; }
    public DateTime Start { get; init; }
    public DateTime End { get; init; }
    public bool IsAllDay { get; init; }
    public string Title { get; init; } = "";
    public string ColorKey { get; init; } = "teal";
    public string Location { get; init; } = "";

    // Week-view layout (pixels / fractions), filled in by the page.
    public double Top { get; set; }
    public double Height { get; set; }
    public double Left { get; set; }
    public double Width { get; set; } = 1;

    public bool IsRecurring => Event?.IsRecurring == true;
    public bool IsDone => Task?.IsDone == true || Item?.IsDone == true;
    /// <summary>What you did (a journal entry, a workout): it happened, rather than being done with.</summary>
    public bool IsHistory => Item != null && Services.CalendarFeed.Layer(Item.Layer)?.IsHistory == true;
    /// <summary>Crossed out: a task done, a bill paid, a milestone reached (not history, which is never "done with").</summary>
    public bool IsStruck => IsDone && !IsHistory;
    /// <summary>Your events and tasks — and since 1.5.19 the dates from the other tabs that can change (not what's done or past history).</summary>
    public bool IsDraggable => Kind is OccurrenceKind.Event or OccurrenceKind.Task || (Kind == OccurrenceKind.Item && Item?.Move != null);
    public bool IsResizable => Kind == OccurrenceKind.Event;
    public object? DragPayload => IsDraggable ? this : null;
    public bool IsSolid => IsAllDay && Kind == OccurrenceKind.Event;
    public string Tooltip => Holiday is { } h ? h.Tip
        : $"{Title}\n{(Item is { Detail.Length: > 0 } i ? i.Detail + "\n" : "")}{RangeText}{(HasLocation ? "\n" + Location : "")}"
          + (Kind == OccurrenceKind.Item && IsDraggable ? "\nDrag it to another day to change its date" : "");
    public bool HasLocation => !string.IsNullOrWhiteSpace(Location);

    public string TimeText => IsAllDay ? "All day" : Format.Time(Start);
    public string RangeText => IsAllDay
        ? (End.Date > Start.Date ? $"{Format.FriendlyDay(Start)} – {Format.FriendlyDay(End)}" : "All day")
        : $"{Format.Time(Start)} – {Format.Time(End)}";

    public string Glyph => Kind switch
    {
        OccurrenceKind.Task => IsDone ? Glyphs.CheckboxChecked : Glyphs.Checkbox,
        OccurrenceKind.Birthday => Glyphs.Heart,
        OccurrenceKind.Holiday => Glyphs.Star,
        OccurrenceKind.Item => IsStruck ? Glyphs.Check : Item!.Glyph,
        _ => IsRecurring ? Glyphs.Repeat : ""
    };

    public bool HasGlyph => Glyph.Length > 0;
    public string ChipText => IsAllDay || Kind != OccurrenceKind.Event ? Title : $"{Format.Time(Start)} {Title}";
    public bool IsShort => (End - Start).TotalMinutes <= 40;
}

public sealed partial class MonthDay : ObservableObject
{
    public DateTime Date { get; init; }
    public bool IsCurrentMonth { get; init; }
    public bool IsToday { get; init; }
    public bool IsWeekend { get; init; }
    /// <summary>The day's holiday (1.5.19): a day off is coloured, the others only named.</summary>
    public Services.HolidayMark? Holiday { get; init; }
    public bool HasHoliday => Holiday != null;
    public bool IsHoliday => Holiday?.IsDayOff == true;
    public string HolidayName => Holiday?.Name ?? "";
    public string HolidayColor => Holiday?.Color ?? "red";
    public string? DayTip => Holiday?.Tip;
    public string DayText => Date.Day == 1 ? Date.ToString("d MMM") : Date.Day.ToString();
    public ObservableCollection<Occurrence> Items { get; } = [];
    [ObservableProperty] private int _more;
    public string MoreText => $"+{More} more";
    partial void OnMoreChanged(int value) => OnPropertyChanged(nameof(MoreText));
}

public sealed class WeekColumn
{
    public DateTime Date { get; init; }
    public bool IsToday { get; init; }
    public bool IsWeekend { get; init; }
    public Services.HolidayMark? Holiday { get; init; }
    public bool HasHoliday => Holiday != null;
    public bool IsHoliday => Holiday?.IsDayOff == true;
    public string HolidayName => Holiday?.Name ?? "";
    public string HolidayColor => Holiday?.Color ?? "red";
    public string? DayTip => Holiday?.Tip;
    public string DayName => Date.ToString("ddd");
    public string DayNumber => Date.Day.ToString();
    public List<Occurrence> AllDay { get; } = [];
    public List<Occurrence> Timed { get; } = [];
}

public sealed class AgendaGroup
{
    public DateTime Date { get; init; }
    /// <summary>"Today", "Friday" in the week to come, else "Fri, 1 Jan" — next year's days too (the year is in the line below).</summary>
    public string Title => (Date - DateTime.Today).Days is >= -1 and < 7 ? Format.FriendlyDay(Date) : Date.ToString("ddd, d MMM");
    public string Subtitle => Date.ToString("dddd, d MMMM yyyy");
    public bool IsToday => Date == DateTime.Today;
    public bool IsWeekend => Date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
    public Services.HolidayMark? Holiday { get; init; }
    public bool HasHoliday => Holiday != null;
    public bool IsHoliday => Holiday?.IsDayOff == true;
    public string HolidayName => Holiday?.Name ?? "";
    public string HolidayColor => Holiday?.Color ?? "red";
    public List<Occurrence> Items { get; } = [];
}

/// <summary>A day's name above the month's columns; the weekend's stand out (1.5.19).</summary>
public sealed record WeekdayHeader(string Name, bool IsWeekend);

/// <summary>A layer from another tab in the calendar's side panel (bills, loans, episodes…), shown or hidden.</summary>
public sealed partial class LayerFilter(Services.CalendarLayer layer, bool visible) : ObservableObject
{
    public Services.CalendarLayer Layer { get; } = layer;
    public string Key => Layer.Key;
    public string Title => Layer.Title;
    public string ColorKey => Layer.Color;
    public string Glyph => Layer.Glyph;
    public string Description => Layer.Description;
    [ObservableProperty] private bool _isVisible = visible;
}

public sealed partial class CalendarFilter : ObservableObject
{
    public CalendarFilter(CalendarCategory? category, string title, string colorKey, bool visible)
    {
        Category = category;
        _title = title;
        _colorKey = colorKey;
        _isVisible = visible;
    }

    public CalendarCategory? Category { get; }
    [ObservableProperty] private string _title;
    [ObservableProperty] private string _colorKey;
    [ObservableProperty] private bool _isVisible;
}
