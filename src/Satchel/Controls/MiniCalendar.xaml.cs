using System.Collections;
using System.Collections.Specialized;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using Satchel.Core;
using Satchel.Services;

namespace Satchel.Controls;

public sealed partial class MiniDay : ObservableObject
{
    public DateTime Date { get; init; }
    public int Day => Date.Day;
    public bool IsCurrentMonth { get; init; }
    public bool IsToday { get; init; }
    /// <summary>Saturday or Sunday (1.5.19: their numbers in a soft red).</summary>
    public bool IsWeekend => Date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
    [ObservableProperty] private bool _isSelected;
    [ObservableProperty] private bool _isMarked;

    /// <summary>A holiday that day (1.5.19): a day off gets a coloured circle, the others their colour; the name is the tooltip.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasHoliday), nameof(IsHoliday), nameof(HolidayColor), nameof(Tip))]
    private HolidayMark? _holiday;

    public bool HasHoliday => Holiday != null;
    public bool IsHoliday => Holiday?.IsDayOff == true;
    public string? HolidayColor => Holiday?.Color;
    public string? Tip => Holiday?.Tip;
}

/// <summary>A weekday's initial over the little calendar; the weekend's in a soft red.</summary>
public sealed record MiniWeekday(string Name, bool IsWeekend);

public partial class MiniCalendar : UserControl
{
    private readonly List<MiniDay> _days = [];

    public static readonly DependencyProperty SelectedDateProperty = DependencyProperty.Register(
        nameof(SelectedDate), typeof(DateTime?), typeof(MiniCalendar),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (d, e) => ((MiniCalendar)d).OnSelectedChanged()));
    public DateTime? SelectedDate { get => (DateTime?)GetValue(SelectedDateProperty); set => SetValue(SelectedDateProperty, value); }

    public static readonly DependencyProperty DisplayMonthProperty = DependencyProperty.Register(
        nameof(DisplayMonth), typeof(DateTime), typeof(MiniCalendar),
        new FrameworkPropertyMetadata(DateTime.Today, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (d, e) => ((MiniCalendar)d).Rebuild()));
    public DateTime DisplayMonth { get => (DateTime)GetValue(DisplayMonthProperty); set => SetValue(DisplayMonthProperty, value); }

    public static readonly DependencyProperty MarkedDatesProperty = DependencyProperty.Register(
        nameof(MarkedDates), typeof(IEnumerable), typeof(MiniCalendar), new PropertyMetadata(null, OnMarkedDatesChanged));
    public IEnumerable? MarkedDates { get => (IEnumerable?)GetValue(MarkedDatesProperty); set => SetValue(MarkedDatesProperty, value); }

    public event EventHandler<DateTime>? DateClicked;

    public MiniCalendar()
    {
        InitializeComponent();
        WeekdayHeader.ItemsSource = Weekdays();
        Rebuild();
        Loaded += (_, _) =>
        {
            if (_holidays != null) return;
            _holidays = App.Services?.GetService(typeof(HolidayService)) as HolidayService;
            if (_holidays == null) return;
            _holidays.Changed += OnHolidaysChanged;
            ApplyHolidays();
        };
        Unloaded += (_, _) =>
        {
            if (_holidays != null) _holidays.Changed -= OnHolidaysChanged;
            _holidays = null;
        };
    }

    private HolidayService? _holidays;

    private void OnHolidaysChanged() => Dispatcher.BeginInvoke(ApplyHolidays);

    private static List<MiniWeekday> Weekdays() => Format.WeekdayInitials()
        .Select((name, i) => new MiniWeekday(name, (DayOfWeek)(((int)Format.FirstDayOfWeek + i) % 7) is DayOfWeek.Saturday or DayOfWeek.Sunday))
        .ToList();

    /// <summary>The holidays of the six weeks shown (none while "Show holidays" is off).</summary>
    private void ApplyHolidays()
    {
        if (_days.Count == 0) return;
        var marks = _holidays?.Marks(_days[0].Date, _days[^1].Date.AddDays(1));
        foreach (var d in _days) d.Holiday = marks != null && marks.TryGetValue(d.Date, out var m) ? m : null;
    }

    private static void OnMarkedDatesChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var c = (MiniCalendar)d;
        if (e.OldValue is INotifyCollectionChanged oldCol) oldCol.CollectionChanged -= c.OnMarksChanged;
        if (e.NewValue is INotifyCollectionChanged newCol) newCol.CollectionChanged += c.OnMarksChanged;
        c.ApplyMarks();
    }

    private void OnMarksChanged(object? sender, NotifyCollectionChangedEventArgs e) => ApplyMarks();

    public void Rebuild()
    {
        if (WeekdayHeader == null) return;
        WeekdayHeader.ItemsSource = Weekdays();
        var month = new DateTime(DisplayMonth.Year, DisplayMonth.Month, 1);
        TitleText.Text = month.ToString("MMMM yyyy", CultureInfo.CurrentCulture);
        var start = Format.StartOfWeek(month);
        _days.Clear();
        for (int i = 0; i < 42; i++)
        {
            var date = start.AddDays(i);
            _days.Add(new MiniDay
            {
                Date = date,
                IsCurrentMonth = date.Month == month.Month,
                IsToday = date == DateTime.Today,
                IsSelected = SelectedDate?.Date == date
            });
        }
        DaysGrid.ItemsSource = _days.ToList();
        ApplyMarks();
        ApplyHolidays();
    }

    private void ApplyMarks()
    {
        var marks = new HashSet<DateTime>();
        if (MarkedDates != null)
            foreach (var o in MarkedDates)
                if (o is DateTime dt) marks.Add(dt.Date);
        foreach (var d in _days) d.IsMarked = marks.Contains(d.Date);
    }

    private void OnSelectedChanged()
    {
        if (SelectedDate is { } sel && (sel.Year != DisplayMonth.Year || sel.Month != DisplayMonth.Month))
        {
            DisplayMonth = new DateTime(sel.Year, sel.Month, 1);
            return;
        }
        foreach (var d in _days) d.IsSelected = SelectedDate?.Date == d.Date;
    }

    private void OnPrev(object sender, RoutedEventArgs e) => DisplayMonth = new DateTime(DisplayMonth.Year, DisplayMonth.Month, 1).AddMonths(-1);
    private void OnNext(object sender, RoutedEventArgs e) => DisplayMonth = new DateTime(DisplayMonth.Year, DisplayMonth.Month, 1).AddMonths(1);

    private void OnDayClick(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not MiniDay day) return;
        SelectedDate = day.Date;
        foreach (var d in _days) d.IsSelected = d.Date == day.Date;
        DateClicked?.Invoke(this, day.Date);
    }
}
