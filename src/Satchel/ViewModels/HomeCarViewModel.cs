using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Controls;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels.Dialogs;

namespace Satchel.ViewModels;

/// <summary>A job in a list: what it is, what it's for, when it's due — and Done.</summary>
public sealed class HomeJobRow
{
    public HomeJobRow(HomeJob job, HomeData data, DateTime today)
    {
        Job = job;
        Item = data.Item(job.ItemId);
        int odometer = data.OdometerOf(job.ItemId);
        Due = HomeMath.DueBy(job, today, odometer);
        DueText = HomeMath.DueText(job, today, odometer);
        EveryText = HomeMath.EveryText(job);
        _lastWhen = job.LastDoneOn is { } done ? Format.Date(done) + (job.LastDoneKm > 0 ? " at " + HomeMath.Km(job.LastDoneKm) : "") : "";
    }

    private readonly string _lastWhen;

    public HomeJob Job { get; }
    public HomeItem? Item { get; }
    public string Title => Job.DisplayTitle;
    public string ForText => Item?.DisplayName ?? "Home";
    public string ForGlyph => Item?.Glyph ?? Glyphs.Home;
    public string Glyph => Job.Glyph;
    public HomeDue Due { get; }
    public string DueText { get; }
    public string EveryText { get; }
    public string LastText => _lastWhen.Length > 0 ? "Last done " + _lastWhen : "";
    public bool HasLast => _lastWhen.Length > 0;
    /// <summary>In Coming up, what it's for comes first (a list of one thing's jobs, or a group, says it already).</summary>
    public bool ShowFor { get; init; }
    /// <summary>The line under the date: what it's for (Coming up) or when it was last done, and how often.</summary>
    public string Line => string.Join(" · ", (ShowFor ? new[] { ForText, EveryText } : [EveryText, HasLast ? "last done " + _lastWhen : ""]).Where(s => s.Length > 0));
    public bool IsLate => Due == HomeDue.Late;
    public bool IsToday => Due == HomeDue.Today;
    public bool IsSoon => Due == HomeDue.Soon;
    /// <summary>Late first, then today, soon, later and without a date; then by date.</summary>
    public static IEnumerable<HomeJobRow> Ordered(IEnumerable<HomeJobRow> rows) =>
        rows.OrderByDescending(r => (int)r.Due == 0 ? -1 : (int)r.Due).ThenBy(r => r.Job.DueOn ?? DateTime.MaxValue).ThenBy(r => r.Title, StringComparer.CurrentCultureIgnoreCase);
}

/// <summary>A thing or a vehicle on the page: its warranty, receipt, next job, and a vehicle's reading and fuel use.</summary>
public sealed class HomeItemRow
{
    public HomeItemRow(HomeItem item, HomeData data, DateTime today, VaultFile? receipt, string currency)
    {
        Item = item;
        Receipt = receipt;
        Currency = currency;
        if (item.WarrantyUntil is { } until)
        {
            int days = (until.Date - today).Days;
            (WarrantyState, WarrantyText) = days switch
            {
                < 0 => (3, "Warranty ended " + Format.Date(until)),
                0 => (2, "Warranty ends today"),
                <= 60 => (2, $"Warranty ends in {days} day{(days == 1 ? "" : "s")}"),
                _ => (1, "Under warranty until " + Format.Date(until))
            };
        }
        var jobs = HomeJobRow.Ordered(data.Jobs.Where(j => j.ItemId == item.Id).Select(j => new HomeJobRow(j, data, today))).ToList();
        NextJob = item.IsGone ? null : jobs.FirstOrDefault(j => j.Due != HomeDue.None);
        JobCount = jobs.Count;
        if (item.IsVehicle)
        {
            Odometer = data.OdometerOf(item.Id);
            var fills = data.Logs.Where(l => l.ItemId == item.Id).ToList();
            Consumption = HomeMath.Consumption(fills);
        }
    }

    public HomeItem Item { get; }
    public VaultFile? Receipt { get; }
    public string Currency { get; }
    public string Name => Item.DisplayName;
    public string Subtitle => Item.Subtitle;
    public bool HasSubtitle => Subtitle.Length > 0;
    public string Glyph => Item.Glyph;
    public bool IsVehicle => Item.IsVehicle;
    public bool IsGone => Item.IsGone;

    /// <summary>0 none, 1 under warranty, 2 ending within two months, 3 ended.</summary>
    public int WarrantyState { get; }
    public string WarrantyText { get; } = "";
    public bool HasWarranty => WarrantyState > 0;
    public bool IsWarrantyEnding => WarrantyState == 2;
    public bool IsWarrantyOver => WarrantyState == 3;

    public bool HasReceipt => Receipt != null;
    public bool IsReceiptMissing => Item.ReceiptFileId > 0 && Receipt == null;
    public string ReceiptName => Receipt == null ? "" : string.IsNullOrWhiteSpace(Receipt.Name) ? Receipt.FileName : Receipt.Name;

    public HomeJobRow? NextJob { get; }
    public int JobCount { get; }
    public string NextText => NextJob is { } j ? $"{j.Title} · {j.DueText}" : "";
    public bool HasNext => NextJob != null;
    public bool IsNextLate => NextJob?.IsLate == true;
    public bool IsNextSoon => NextJob is { Due: HomeDue.Soon or HomeDue.Today };

    public int Odometer { get; }
    public double? Consumption { get; }
    public string OdometerText => Odometer > 0 ? HomeMath.Km(Odometer) : "";
    public string ConsumptionText => Consumption is { } c ? c.ToString("0.0", CultureInfo.CurrentCulture) + " l/100 km" : "";
    public string PriceText => Item.Price is { } p ? Amounts.Format(p, Currency) : "";
}

/// <summary>A line of the log: fuel or a cost, and what it was for (not on that thing's own page).</summary>
public sealed class HomeLogRow(HomeLog log, HomeItem? item, string currency, bool showItem = true)
{
    public HomeLog Log { get; } = log;
    public HomeItem? Item { get; } = item;
    public string Title => Log.Note.Trim().Length > 0 && !Log.IsFuel ? Log.Note.Trim() : Log.KindTitle;
    public string Glyph => Log.Glyph;
    public string DateText => Format.FriendlyDay(Log.Date);
    public string AmountText => Log.Amount is { } a ? Amounts.Exact(a, currency) : "";
    public bool HasAmount => Log.Amount is not null;
    public string Detail => string.Join(" · ", new[]
    {
        showItem ? Item?.DisplayName ?? "" : "",
        Log.IsFuel || Log.Note.Trim().Length == 0 ? "" : Log.KindTitle,
        Log.IsFuel && Log.Litres > 0 ? Log.Litres.ToString("0.##", CultureInfo.CurrentCulture) + " l" + (Log.FullTank ? " · full" : "") : "",
        Log.Odometer > 0 ? HomeMath.Km(Log.Odometer) : "",
        Log.IsFuel ? Log.Note.Trim() : "",
    }.Where(s => s.Length > 0));
}

/// <summary>Things in a place ("Kitchen"), or a group of jobs ("Skoda Octavia").</summary>
public sealed record HomeGroup<T>(string Title, string Glyph, IReadOnlyList<T> Items)
{
    public int Count => Items.Count;
}

/// <summary>A label and a value about the thing open ("Serial number", "WAN28…").</summary>
public sealed record HomeFact(string Label, string Value);

/// <summary>
/// 2.0.0, Home &amp; car: the things you own (serial number, warranty, receipt), your vehicles (reading, fuel use, costs),
/// the jobs that come back (a service, filters, tyres, the boiler check) and the renewals (insurance, registration, the
/// inspection), with reminders before they're due and their dates on the calendar.
/// </summary>
public sealed partial class HomeCarViewModel : PageViewModel, IDisposable
{
    private readonly INavigator _nav;
    private readonly DialogService _dialogs;
    private readonly ToastService _toasts;
    private readonly SettingsService _settings;
    private readonly HomeService _home;
    private HomeData _data = new([], [], []);
    private Dictionary<int, VaultFile> _receipts = [];
    private bool _loaded;

    public HomeCarViewModel(INavigator nav, DialogService dialogs, ToastService toasts, SettingsService settings, HomeService home)
    {
        _nav = nav;
        _dialogs = dialogs;
        _toasts = toasts;
        _settings = settings;
        _home = home;
        _home.Changed += OnHomeChanged;
    }

    public override string Title => "Home & car";

    private string Currency => string.IsNullOrWhiteSpace(_settings.Current.Currency) ? "EUR" : _settings.Current.Currency;

    // ----- where you are -----

    /// <summary>Overview, Things, Item (a thing or a vehicle open), Jobs or Costs.</summary>
    [ObservableProperty] private string _section = "Overview";
    [ObservableProperty] private HomeItemRow? _current;

    public bool IsOverview => Section == "Overview";
    public bool IsThings => Section == "Things";
    public bool IsItem => Section == "Item" && Current != null;
    public bool IsJobs => Section == "Jobs";
    public bool IsCosts => Section == "Costs";
    public bool IsCurrentVehicle => IsItem && Current!.IsVehicle;
    public bool IsCurrentThing => IsItem && !Current!.IsVehicle;
    public string SectionTitle => Section switch
    {
        "Things" => "Things",
        "Item" => Current?.Name ?? "",
        "Jobs" => "Jobs",
        "Costs" => "Costs",
        _ => "Coming up"
    };

    partial void OnSectionChanged(string value) => Announce();
    partial void OnCurrentChanged(HomeItemRow? value) => Announce();

    private void Announce()
    {
        foreach (var n in new[] { nameof(IsOverview), nameof(IsThings), nameof(IsItem), nameof(IsJobs), nameof(IsCosts), nameof(IsCurrentVehicle), nameof(IsCurrentThing), nameof(SectionTitle), nameof(CurrentLogEmptyText) })
            OnPropertyChanged(n);
        foreach (var f in SideItems) f.IsSelected = f.Key == SideKey;
    }

    /// <summary>The side panel's entry for where you are: a vehicle open is its own entry; a thing open stays under Things.</summary>
    private string SideKey => Section == "Item" && Current is { IsVehicle: true } v ? "v" + v.Item.Id : Section == "Item" ? "Things" : Section;

    /// <summary>Coming up, Things, each vehicle, Jobs, Costs.</summary>
    public ObservableCollection<SideFilter> SideItems { get; } = [];

    // ----- what the page shows -----

    [ObservableProperty] private IReadOnlyList<MoneyStat> _tiles = [];
    [ObservableProperty] private IReadOnlyList<HomeJobRow> _comingUp = [];
    [ObservableProperty] private IReadOnlyList<HomeItemRow> _warranties = [];
    [ObservableProperty] private IReadOnlyList<HomeLogRow> _recent = [];
    [ObservableProperty] private IReadOnlyList<HomeGroup<HomeItemRow>> _thingGroups = [];
    [ObservableProperty] private IReadOnlyList<HomeItemRow> _vehicles = [];
    [ObservableProperty] private IReadOnlyList<string> _places = [];
    [ObservableProperty] private IReadOnlyList<HomeGroup<HomeJobRow>> _jobGroups = [];
    [ObservableProperty] private IReadOnlyList<HomeJobRow> _currentJobs = [];
    [ObservableProperty] private IReadOnlyList<HomeLogRow> _currentLogs = [];
    [ObservableProperty] private IReadOnlyList<HomeFact> _currentFacts = [];
    [ObservableProperty] private IReadOnlyList<MoneyStat> _currentTiles = [];
    [ObservableProperty] private IReadOnlyList<HomeLogRow> _costRows = [];
    [ObservableProperty] private IReadOnlyList<MoneyStat> _costTiles = [];
    [ObservableProperty] private IReadOnlyList<ChartPoint> _costMonths = [];
    [ObservableProperty] private IReadOnlyList<Choice<int>> _costItems = [];

    /// <summary>Things: one place ("" = all), what's gone too, and a search.</summary>
    [ObservableProperty] private string _place = "";
    [ObservableProperty] private bool _showGone;
    [ObservableProperty] private string _search = "";
    /// <summary>Costs: this year, last year, or all; one thing or vehicle (0 = all).</summary>
    [ObservableProperty] private string _costYear = "this";
    [ObservableProperty] private Choice<int>? _costItem;

    partial void OnPlaceChanged(string value) => BuildThings();
    partial void OnShowGoneChanged(bool value) => BuildThings();
    partial void OnSearchChanged(string value) => BuildThings();
    partial void OnCostYearChanged(string value) => BuildCosts();
    partial void OnCostItemChanged(Choice<int>? value) => BuildCosts();

    public bool HasAnything => _data.Items.Count > 0 || _data.Jobs.Count > 0 || _data.Logs.Count > 0;
    public bool HasComingUp => ComingUp.Count > 0;
    public bool HasWarranties => Warranties.Count > 0;
    public bool HasRecent => Recent.Count > 0;
    public bool HasThings => ThingGroups.Count > 0;
    public bool HasAnyThing => _data.Items.Any(i => !i.IsVehicle);
    public bool HasVehicles => Vehicles.Count > 0;
    public bool HasPlaces => Places.Count > 1;
    public bool HasGone => _data.Items.Any(i => !i.IsVehicle && i.IsGone);
    public bool HasJobs => JobGroups.Count > 0;
    public bool HasCurrentJobs => CurrentJobs.Count > 0;
    public bool HasCurrentLogs => CurrentLogs.Count > 0;
    public bool HasCurrentNotes => Current is { } c && c.Item.Notes.Trim().Length > 0;
    public string CurrentLogEmptyText => IsCurrentVehicle
        ? "Nothing logged yet: fuel with the reading (that shows its fuel use), a service, a repair."
        : "Nothing logged yet: a repair, parts, a service.";
    public bool HasCosts => CostRows.Count > 0;
    public bool HasCostChart => CostMonths.Any(p => p.Value > 0);
    public string ThingsEmptyText => !HasAnyThing
        ? "Nothing here yet. Add what you'd want the serial number, the warranty or the receipt of one day: the washing machine, the boiler, a laptop, the bike."
        : "Nothing matches.";

    // ----- loading -----

    public override async Task OnNavigatedToAsync(object? parameter)
    {
        await LoadAsync();
        switch (parameter)
        {
            case HomeTarget t: await GoAsync(t); break;
            case "new-thing": await NewThing(); break;
            case "new-vehicle": await NewVehicle(); break;
            case "new-job": await NewJob(); break;
            case "fuel": await AddFuel(); break;
            case "cost": await AddCost(); break;
        }
    }

    private async Task GoAsync(HomeTarget t)
    {
        switch (t.Section)
        {
            case "Item" when t.Id is int id && _data.Item(id) is { } item:
                Open(item);
                break;
            case "Job" when t.Id is int jobId && _data.Jobs.FirstOrDefault(j => j.Id == jobId) is { } job:
                if (_data.Item(job.ItemId) is { } owner) Open(owner);
                else SetSection("Jobs");
                break;
            case "Overview" or "Things" or "Jobs" or "Costs":
                SetSection(t.Section);
                break;
            // gone since (deleted, or private now): the list it was in
            case "Item":
                SetSection("Things");
                break;
            case "Job":
                SetSection("Jobs");
                break;
        }
        await Task.CompletedTask;
    }

    public override object? ReloadParameter => new HomeTarget(Section, Section == "Item" ? Current?.Item.Id : null);

    public override async Task<bool> RefreshInPlaceAsync()
    {
        await LoadAsync();
        return true;
    }

    public override void OnNewShortcut()
    {
        _ = Section switch
        {
            "Item" when Current is { IsVehicle: true } => AddFuel(),
            "Item" => NewJob(),
            "Jobs" => NewJob(),
            "Costs" => AddCost(),
            _ => NewThing()
        };
    }

    public override bool OnEscape()
    {
        if (Section != "Item") return false;
        Back();
        return true;
    }

    /// <summary>Ctrl+F: Things, in its search box (the view focuses it).</summary>
    public override void OnSearchShortcut()
    {
        if (Section != "Things") SetSection("Things");
        base.OnSearchShortcut();
    }

    private void OnHomeChanged() => System.Windows.Application.Current?.Dispatcher.BeginInvoke(async () =>
    {
        if (_loaded) await LoadAsync();
    });

    private async Task LoadAsync()
    {
        _data = await _home.LoadAsync();
        _receipts = await _home.ReceiptsAsync(_data.Items.Select(i => i.ReceiptFileId));
        _loaded = true;
        Build();
    }

    private HomeItemRow RowOf(HomeItem item) => new(item, _data, DateTime.Today, _receipts.GetValueOrDefault(item.ReceiptFileId), Currency);

    private HomeLogRow LogRowOf(HomeLog log) => new(log, _data.Item(log.ItemId), Currency);

    private void Build()
    {
        var today = DateTime.Today;
        var allJobs = HomeJobRow.Ordered(_data.Jobs.Select(j => new HomeJobRow(j, _data, today))).ToList();
        // what's gone has no jobs due (like the reminders and the calendar); they still show on its own page
        var jobs = allJobs.Where(j => j.Item is not { IsGone: true }).ToList();

        // ----- the side panel -----
        Vehicles = _data.Items.Where(i => i.IsVehicle && !i.IsGone).Select(RowOf).ToList();
        int due = jobs.Count(j => j.Due >= HomeDue.Soon);
        var side = new List<SideFilter>
        {
            new("Overview", "Coming up", Glyphs.CalendarClock) { Count = due },
            new("Things", "Things", Glyphs.Box) { Count = _data.Items.Count(i => !i.IsVehicle && !i.IsGone) },
        };
        side.AddRange(Vehicles.Select(v => new SideFilter("v" + v.Item.Id, v.Name, Glyphs.Car, v.Item) { Count = v.NextJob is { Due: >= HomeDue.Soon } ? jobs.Count(j => j.Job.ItemId == v.Item.Id && j.Due >= HomeDue.Soon) : 0 }));
        side.Add(new SideFilter("Jobs", "Jobs", Glyphs.Repeat) { Count = jobs.Count });
        side.Add(new SideFilter("Costs", "Costs", Glyphs.Cash));
        foreach (var f in side) f.IsSelected = f.Key == SideKey;
        SideItems.Clear();
        foreach (var f in side) SideItems.Add(f);

        // ----- coming up -----
        ComingUp = jobs.Where(j => j.Due >= HomeDue.Soon || j.Job.DueOn is { } d && d.Date <= today.AddDays(60)).Take(12)
            .Select(j => new HomeJobRow(j.Job, _data, today) { ShowFor = true }).ToList();
        Warranties = _data.Items.Where(i => !i.IsGone && i.WarrantyUntil is { } w && w.Date <= today.AddDays(90) && w.Date >= today.AddDays(-30))
            .OrderBy(i => i.WarrantyUntil).Select(RowOf).ToList();
        Recent = _data.Logs.Take(6).Select(LogRowOf).ToList();
        var yearStart = new DateTime(today.Year, 1, 1);
        var thisYear = _data.Logs.Where(l => l.Date >= yearStart).ToList();
        decimal spent = thisYear.Sum(l => l.Amount ?? 0), fuel = thisYear.Where(l => l.IsFuel).Sum(l => l.Amount ?? 0);
        int late = jobs.Count(j => j.IsLate);
        var covered = _data.Items.Where(i => !i.IsGone && i.WarrantyUntil is { } w && w.Date >= today).OrderBy(i => i.WarrantyUntil).ToList();
        var tiles = new List<MoneyStat>
        {
            new("Due soon", due.ToString(CultureInfo.CurrentCulture), late > 0 ? $"{late} late" : due == 0 ? "Nothing waiting" : "In their reminder time", late > 0 ? -1 : 0),
            new($"Spent in {today.Year}", Amounts.Format(spent, Currency), fuel > 0 ? $"of which fuel {Amounts.Format(fuel, Currency)}" : "Fuel and costs from the log"),
            new("Under warranty", covered.Count.ToString(CultureInfo.CurrentCulture), covered.Count > 0 ? $"next ends {Format.Date(covered[0].WarrantyUntil!.Value)}" : "Nothing with a warranty date"),
        };
        foreach (var v in Vehicles.Take(2))
            tiles.Add(new MoneyStat(v.Name, v.Odometer > 0 ? v.OdometerText : "—", v.ConsumptionText.Length > 0 ? v.ConsumptionText + " on average" : "Log fuel to see its use"));
        Tiles = tiles;

        // ----- jobs, grouped by what they're for -----
        JobGroups = jobs.GroupBy(j => j.Job.ItemId)
            .OrderBy(g => g.Key == 0 ? 0 : 1).ThenBy(g => _data.Item(g.Key)?.IsVehicle == true ? 0 : 1).ThenBy(g => _data.Item(g.Key)?.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .Select(g => new HomeGroup<HomeJobRow>(_data.Item(g.Key)?.DisplayName ?? "Home", _data.Item(g.Key)?.Glyph ?? Glyphs.Home, g.ToList()))
            .ToList();

        // ----- the thing open -----
        if (Current != null)
            Current = _data.Item(Current.Item.Id) is { } fresh ? RowOf(fresh) : null;
        if (Section == "Item" && Current == null) Section = "Things";
        BuildCurrent(allJobs);
        BuildThings();
        CostItems = [new Choice<int>(0, "Everything"), .. _data.Items.Where(i => _data.Logs.Any(l => l.ItemId == i.Id)).OrderBy(i => i.IsVehicle ? 0 : 1)
            .ThenBy(i => i.DisplayName, StringComparer.CurrentCultureIgnoreCase).Select(i => new Choice<int>(i.Id, i.DisplayName, i.Glyph))];
        if (CostItem == null || CostItems.All(c => c.Value != CostItem.Value)) CostItem = CostItems[0];
        else CostItem = CostItems.First(c => c.Value == CostItem.Value);
        BuildCosts();

        foreach (var n in new[] { nameof(HasAnything), nameof(HasComingUp), nameof(HasWarranties), nameof(HasRecent), nameof(HasJobs), nameof(HasVehicles), nameof(HasGone), nameof(HasAnyThing), nameof(SectionTitle) })
            OnPropertyChanged(n);
    }

    private void BuildCurrent(List<HomeJobRow> jobs)
    {
        if (Current is not { } c)
        {
            CurrentJobs = [];
            CurrentLogs = [];
            CurrentFacts = [];
            CurrentTiles = [];
        }
        else
        {
            var item = c.Item;
            CurrentJobs = jobs.Where(j => j.Job.ItemId == item.Id).ToList();
            var logs = _data.Logs.Where(l => l.ItemId == item.Id).ToList();
            CurrentLogs = logs.Take(50).Select(l => new HomeLogRow(l, item, Currency, showItem: false)).ToList();
            var facts = new List<HomeFact>();
            void Fact(string label, string value)
            {
                if (!string.IsNullOrWhiteSpace(value)) facts.Add(new HomeFact(label, value.Trim()));
            }
            if (item.IsVehicle)
            {
                Fact("Plate", item.Plate);
                Fact("Make and model", $"{item.Brand} {item.Model}");
                Fact("Year", item.Year > 0 ? item.Year.ToString(CultureInfo.InvariantCulture) : "");
                Fact("VIN", item.Vin);
            }
            else
            {
                Fact("Place", item.Place);
                Fact("Brand and model", $"{item.Brand} {item.Model}");
                Fact("Serial number", item.Serial);
            }
            Fact("Bought", string.Join(" · ", new[] { item.BoughtOn is { } b ? Format.Date(b) : "", item.BoughtAt.Trim(), c.PriceText }.Where(s => s.Length > 0)));
            Fact("Warranty", c.WarrantyText);
            CurrentFacts = facts;
            if (item.IsVehicle)
            {
                var yearStart = new DateTime(DateTime.Today.Year, 1, 1);
                decimal year = HomeMath.CostIn(logs, yearStart, yearStart.AddYears(1));
                var last = HomeMath.Consumption(logs, lastOnly: true);
                var perKm = CostPerKm(logs);
                CurrentTiles =
                [
                    new("Reading", c.Odometer > 0 ? c.OdometerText : "—", logs.Where(l => l.Odometer > 0).Select(l => (DateTime?)l.Date).FirstOrDefault() is { } when ? "as of " + DayWord(when) : "Log fuel with the reading"),
                    new("Fuel use", c.Consumption is { } avg ? avg.ToString("0.0", CultureInfo.CurrentCulture) : "—",
                        last is { } l ? $"l/100 km · last fill {l.ToString("0.0", CultureInfo.CurrentCulture)}" : "After two full tanks"),
                    new($"Costs in {DateTime.Today.Year}", Amounts.Format(year, Currency), perKm is { } p ? $"{Amounts.Exact(p, Currency)} a km over the log" : "Fuel and everything else"),
                ];
            }
            else CurrentTiles = [];
        }
        foreach (var n in new[] { nameof(HasCurrentJobs), nameof(HasCurrentLogs), nameof(HasCurrentNotes), nameof(IsCurrentVehicle), nameof(IsCurrentThing) })
            OnPropertyChanged(n);
    }

    /// <summary>"today", "yesterday", "Mon, 23 Nov" — inside a sentence.</summary>
    private static string DayWord(DateTime day)
    {
        var text = Format.FriendlyDay(day);
        return text is "Today" or "Yesterday" or "Tomorrow" ? text.ToLower(CultureInfo.CurrentCulture) : text;
    }

    /// <summary>What a kilometre cost: everything in the log between the lowest and the highest reading, over the distance.</summary>
    private static decimal? CostPerKm(List<HomeLog> logs)
    {
        var read = logs.Where(l => l.Odometer > 0).ToList();
        if (read.Count < 2) return null;
        int km = read.Max(l => l.Odometer) - read.Min(l => l.Odometer);
        if (km < 100) return null;
        var from = read.Min(l => l.Date);
        decimal cost = logs.Where(l => l.Date > from).Sum(l => l.Amount ?? 0);
        return cost > 0 ? Math.Round(cost / km, 2) : null;
    }

    private void BuildThings()
    {
        var things = _data.Items.Where(i => !i.IsVehicle).ToList();
        Places = ["", .. things.Where(i => !i.IsGone).Select(i => i.Place.Trim()).Where(p => p.Length > 0).Distinct(StringComparer.CurrentCultureIgnoreCase)
            .OrderBy(p => p, StringComparer.CurrentCultureIgnoreCase)];
        if (Place.Length > 0 && !Places.Contains(Place, StringComparer.CurrentCultureIgnoreCase))
        {
#pragma warning disable MVVMTK0034 // the place is gone (its last thing moved): back to All without building the list twice
            _place = "";
#pragma warning restore MVVMTK0034
            OnPropertyChanged(nameof(Place));
        }
        var q = Search.Trim();
        var shown = things.Where(i => ShowGone || !i.IsGone)
            .Where(i => Place.Length == 0 || string.Equals(i.Place.Trim(), Place, StringComparison.CurrentCultureIgnoreCase))
            .Where(i => q.Length == 0 || $"{i.Name} {i.Brand} {i.Model} {i.Serial} {i.Place} {i.BoughtAt} {i.Notes}".Contains(q, StringComparison.CurrentCultureIgnoreCase))
            .ToList();
        ThingGroups = shown.GroupBy(i => i.Place.Trim().Length > 0 ? i.Place.Trim() : "", StringComparer.CurrentCultureIgnoreCase)
            .OrderBy(g => g.Key.Length == 0 ? 1 : 0).ThenBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase)
            .Select(g => new HomeGroup<HomeItemRow>(g.Key.Length > 0 ? g.Key : "No place", Glyphs.MapPin,
                g.OrderBy(i => i.IsGone).ThenBy(i => i.DisplayName, StringComparer.CurrentCultureIgnoreCase).Select(RowOf).ToList()))
            .ToList();
        foreach (var n in new[] { nameof(HasThings), nameof(HasPlaces), nameof(ThingsEmptyText), nameof(Place) })
            OnPropertyChanged(n);
    }

    private void BuildCosts()
    {
        var today = DateTime.Today;
        var (from, to) = CostYear switch
        {
            "last" => (new DateTime(today.Year - 1, 1, 1), new DateTime(today.Year, 1, 1)),
            "all" => (DateTime.MinValue, DateTime.MaxValue),
            _ => (new DateTime(today.Year, 1, 1), new DateTime(today.Year + 1, 1, 1))
        };
        int itemId = CostItem?.Value ?? 0;
        var logs = _data.Logs.Where(l => l.Date >= from && l.Date < to && (itemId == 0 || l.ItemId == itemId)).ToList();
        CostRows = logs.Select(LogRowOf).ToList();
        decimal total = logs.Sum(l => l.Amount ?? 0), fuel = logs.Where(l => l.IsFuel).Sum(l => l.Amount ?? 0);
        double litres = logs.Where(l => l.IsFuel).Sum(l => l.Litres);
        var biggest = logs.Where(l => !l.IsFuel && l.Amount is > 0).GroupBy(l => l.Kind).Select(g => (g.Key, Sum: g.Sum(l => l.Amount ?? 0))).OrderByDescending(g => g.Sum).FirstOrDefault();
        CostTiles =
        [
            new("Total", Amounts.Format(total, Currency), $"{logs.Count} line{(logs.Count == 1 ? "" : "s")} in the log"),
            new("Fuel", Amounts.Format(fuel, Currency), litres > 0 ? litres.ToString("#,0.#", CultureInfo.CurrentCulture) + " l" : "No fuel logged"),
            new("Everything else", Amounts.Format(total - fuel, Currency), biggest.Sum > 0 ? $"most on {HomeMath.LogNoun(biggest.Key)}: {Amounts.Format(biggest.Sum, Currency)}" : "Service, repairs, insurance…"),
        ];
        // the last twelve months (or the year chosen), month by month
        var start = CostYear == "all" || CostYear == "this" ? new DateTime(today.Year, today.Month, 1).AddMonths(-11) : from;
        CostMonths = Enumerable.Range(0, 12).Select(i => start.AddMonths(i)).Select(m =>
        {
            var sum = _data.Logs.Where(l => l.Date >= m && l.Date < m.AddMonths(1) && (itemId == 0 || l.ItemId == itemId)).Sum(l => l.Amount ?? 0);
            return new ChartPoint(m.ToString("MMM", CultureInfo.CurrentCulture), (double)sum, m.ToString("MMMM yyyy", CultureInfo.CurrentCulture) + " · " + Amounts.Format(sum, Currency));
        }).ToList();
        OnPropertyChanged(nameof(HasCosts));
        OnPropertyChanged(nameof(HasCostChart));
    }

    // ----- moving around -----

    [RelayCommand]
    private void SetSection(string? key)
    {
        if (key == null) return;
        if (key.StartsWith('v') && int.TryParse(key[1..], out var id) && _data.Item(id) is { } vehicle) { Open(vehicle); return; }
        Current = null;
        Section = key;
    }

    [RelayCommand]
    private void SelectSide(SideFilter? filter)
    {
        if (filter != null) SetSection(filter.Key);
    }

    [RelayCommand]
    private void OpenRow(HomeItemRow? row)
    {
        if (row != null) Open(row.Item);
    }

    private void Open(HomeItem item)
    {
        Current = RowOf(item);
        Section = "Item";
        BuildCurrent(HomeJobRow.Ordered(_data.Jobs.Select(j => new HomeJobRow(j, _data, DateTime.Today))).ToList());
        OnPropertyChanged(nameof(IsItem));
    }

    [RelayCommand]
    private void Back()
    {
        var vehicle = Current?.IsVehicle == true;
        Current = null;
        Section = vehicle ? "Overview" : "Things";
    }

    [RelayCommand] private void SetPlace(string? place) => Place = place ?? "";
    [RelayCommand] private void SetCostYear(string? year) => CostYear = year is "last" or "all" ? year : "this";

    // ----- things and vehicles -----

    private IReadOnlyList<string> PlaceChoices() =>
        HomeItemDialogViewModel.DefaultPlaces.Concat(_data.Items.Select(i => i.Place.Trim())).Where(p => p.Length > 0).Distinct(StringComparer.CurrentCultureIgnoreCase).ToList();

    [RelayCommand]
    private async Task NewThing()
    {
        var item = new HomeItem { Kind = HomeItemKind.Thing, Place = Section == "Things" ? Place : "" };
        var dialog = new HomeItemDialogViewModel(item, isNew: true, PlaceChoices());
        if (await _dialogs.ShowAsync(dialog) is not true) return;
        await _home.SaveAsync(item);
        await LoadAsync();
        Open(item);
        _toasts.Success(item.WarrantyUntil != null ? $"{item.DisplayName} added — a reminder comes before the warranty ends" : $"{item.DisplayName} added");
    }

    [RelayCommand]
    private async Task NewVehicle()
    {
        var item = new HomeItem { Kind = HomeItemKind.Vehicle };
        var dialog = new HomeItemDialogViewModel(item, isNew: true, PlaceChoices());
        if (await _dialogs.ShowAsync(dialog) is not true) return;
        await _home.SaveAsync(item);
        // the renewals and the first service, from the dates given
        foreach (var job in dialog.StarterJobs(item.Id)) await _home.SaveAsync(job);
        await LoadAsync();
        Open(item);
        int jobs = _data.Jobs.Count(j => j.ItemId == item.Id);
        _toasts.Success(jobs > 0 ? $"{item.DisplayName} added, with {jobs} job{(jobs == 1 ? "" : "s")} to remind you of" : $"{item.DisplayName} added");
    }

    [RelayCommand]
    private async Task EditItem(HomeItemRow? row)
    {
        var item = (row ?? Current)?.Item;
        if (item == null) return;
        var result = await _dialogs.ShowAsync(new HomeItemDialogViewModel(item, isNew: false, PlaceChoices()));
        if (result is "delete") { await DeleteItem(row ?? Current); return; }
        if (result is true) await _home.SaveAsync(item);
        await LoadAsync();
    }

    [RelayCommand]
    private async Task DeleteItem(HomeItemRow? row)
    {
        var item = (row ?? Current)?.Item;
        if (item == null) return;
        int jobs = _data.Jobs.Count(j => j.ItemId == item.Id), logs = _data.Logs.Count(l => l.ItemId == item.Id);
        var with = new List<string>();
        if (jobs > 0) with.Add($"{jobs} job{(jobs == 1 ? "" : "s")}");
        if (logs > 0) with.Add($"{logs} line{(logs == 1 ? "" : "s")} of its log");
        var message = (with.Count > 0 ? $"With its {string.Join(" and ", with)}. " : "") + "A receipt in the File vault stays there."
            + (item.IsVehicle || item.IsGone ? "" : " Sold it or thrown it out? “Gone” keeps it out of the way instead.");
        if (!await _dialogs.ConfirmAsync($"Delete {item.DisplayName}?", message, "Delete", danger: true)) return;
        await _home.DeleteAsync(item);
        if (Current?.Item.Id == item.Id) Back();
        await LoadAsync();
        _toasts.Info($"{item.DisplayName} deleted");
    }

    [RelayCommand]
    private async Task ToggleGone(HomeItemRow? row)
    {
        var item = (row ?? Current)?.Item;
        if (item == null) return;
        item.IsGone = !item.IsGone;
        await _home.SaveAsync(item);
        await LoadAsync();
        if (item.IsGone)
            _toasts.Show($"{item.DisplayName} is gone — its reminders stop", ToastKind.Info, "Undo", async () =>
            {
                item.IsGone = false;
                await _home.SaveAsync(item);
                await LoadAsync();
            }, durationMs: 6000);
    }

    // ----- receipts -----

    [RelayCommand]
    private async Task AddReceipt()
    {
        if (Current?.Item is not { } item) return;
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = "The receipt or the warranty card", Filter = "Receipts|*.pdf;*.png;*.jpg;*.jpeg;*.webp;*.heic|All files|*.*" };
        if (dialog.ShowDialog() != true) return;
        await AttachReceiptAsync(item, dialog.FileName);
    }

    /// <summary>A file from disk into the File vault (Receipts), linked to the thing.</summary>
    public async Task AttachReceiptAsync(HomeItem item, string path)
    {
        var (file, problem) = await _home.AddReceiptAsync(path);
        if (file == null) { _toasts.Warning(problem ?? "The file couldn't be added"); return; }
        item.ReceiptFileId = file.Id;
        await _home.SaveAsync(item);
        await LoadAsync();
        _toasts.Success($"The receipt is in the File vault ({HomeService.ReceiptsFolder})");
    }

    [RelayCommand]
    private async Task PickReceipt()
    {
        if (Current?.Item is not { } item) return;
        var files = await _home.VaultFilesAsync();
        if (files.Count == 0) { _toasts.Info("The File vault is empty — “Add a receipt” takes a file from your PC"); return; }
        var options = files.Select(f => new PickOption(string.IsNullOrWhiteSpace(f.Name) ? f.FileName : f.Name,
            string.Join(" · ", new[] { f.Folder.Trim(), Format.Date(f.CreatedAt) }.Where(s => s.Length > 0)), Glyphs.Document, f)).ToList();
        if (await _dialogs.ShowAsync(new PickDialogViewModel("A receipt from the File vault", $"For {item.DisplayName}.", options, "Search the File vault"))
            is not PickOption { Value: VaultFile file }) return;
        item.ReceiptFileId = file.Id;
        await _home.SaveAsync(item);
        await LoadAsync();
    }

    [RelayCommand]
    private void OpenReceipt()
    {
        if (Current?.Receipt is { } file) _nav.NavigateTo("Files", file.Id);
    }

    [RelayCommand]
    private async Task RemoveReceipt()
    {
        if (Current?.Item is not { } item || item.ReceiptFileId == 0) return;
        item.ReceiptFileId = 0;
        await _home.SaveAsync(item);
        await LoadAsync();
        _toasts.Info("The link is gone; the file stays in the File vault");
    }

    // ----- jobs -----

    private IReadOnlyList<Choice<int>> ItemChoices() =>
        [new Choice<int>(0, "The home", Glyphs.Home), .. _data.Items.Where(i => !i.IsGone).OrderBy(i => i.IsVehicle ? 0 : 1).ThenBy(i => i.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .Select(i => new Choice<int>(i.Id, i.DisplayName, i.Glyph))];

    private bool IsVehicle(int itemId) => _data.Item(itemId)?.IsVehicle == true;

    [RelayCommand]
    private async Task NewJob(HomeItemRow? row = null)
    {
        int itemId = (row ?? (Section == "Item" ? Current : null))?.Item.Id ?? 0;
        var job = new HomeJob { ItemId = itemId };
        var dialog = new HomeJobDialogViewModel(job, isNew: true, ItemChoices(), IsVehicle, _data.OdometerOf);
        if (await _dialogs.ShowAsync(dialog) is not true) return;
        await _home.SaveAsync(job);
        await LoadAsync();
        var odometer = _data.OdometerOf(job.ItemId);
        _toasts.Success($"{job.DisplayTitle} · {HomeMath.DueText(job, DateTime.Today, odometer)}" + (job.RemindDays >= 0 && (job.DueOn != null || job.DueKm > 0) ? " — with a reminder" : ""));
    }

    [RelayCommand]
    private async Task EditJob(HomeJobRow? row)
    {
        if (row?.Job is not { } job) return;
        var result = await _dialogs.ShowAsync(new HomeJobDialogViewModel(job, isNew: false, ItemChoices(), IsVehicle, _data.OdometerOf));
        if (result is "delete") { await DeleteJob(row); return; }
        if (result is true) await _home.SaveAsync(job);
        await LoadAsync();
    }

    [RelayCommand]
    private async Task DeleteJob(HomeJobRow? row)
    {
        if (row?.Job is not { } job) return;
        await _home.DeleteAsync(job);
        await LoadAsync();
        _toasts.Show($"{job.DisplayTitle} deleted", ToastKind.Info, "Undo", async () =>
        {
            await _home.RestoreAsync(job);
            await LoadAsync();
        }, durationMs: 5000);
    }

    [RelayCommand]
    private async Task MarkDone(HomeJobRow? row)
    {
        if (row?.Job is not { } job) return;
        bool vehicle = IsVehicle(job.ItemId);
        var dialog = new HomeDoneDialogViewModel(job, row.ForText, vehicle, _data.OdometerOf(job.ItemId), Currency);
        if (await _dialogs.ShowAsync(dialog) is not true) return;
        var done = await _home.MarkDoneAsync(job, dialog.DoneDate, dialog.Km, dialog.Cost, dialog.Note);
        await LoadAsync();
        var next = job.DueOn != null || job.DueKm > 0 ? "next " + HomeMath.DueText(job, DateTime.Today, _data.OdometerOf(job.ItemId)) : "no next date";
        _toasts.Show($"{job.DisplayTitle} done — {next}", ToastKind.Success, "Undo", async () =>
        {
            await done.Undo();
            await LoadAsync();
        }, durationMs: 8000);
    }

    // ----- the log: fuel and costs -----

    /// <summary>The vehicle fuel goes to: the one open, else the only one (or the first).</summary>
    private HomeItem? FuelVehicle() => Current is { IsVehicle: true } c ? c.Item : _data.Items.FirstOrDefault(i => i.IsVehicle && !i.IsGone);

    [RelayCommand]
    private async Task AddFuel()
    {
        if (FuelVehicle() is not { } vehicle) { _toasts.Info("Add a vehicle first — then its fuel, costs and jobs have a home"); return; }
        var last = _data.Logs.FirstOrDefault(l => l.ItemId == vehicle.Id && l.IsFuel);
        var log = new HomeLog { ItemId = vehicle.Id, Kind = HomeLogKind.Fuel, Date = DateTime.Today, IsPrivate = vehicle.IsPrivate };
        await EditNewLog(log, last?.Litres ?? 0);
    }

    [RelayCommand]
    private async Task AddCost()
    {
        int itemId = Section == "Item" ? Current?.Item.Id ?? 0 : CostItem?.Value ?? 0;
        var log = new HomeLog { ItemId = itemId, Kind = HomeLogKind.Repair, Date = DateTime.Today };
        if (itemId == 0 && FuelVehicle() is { } v && _data.Items.All(i => i.IsVehicle)) log.ItemId = v.Id;
        await EditNewLog(log, 0);
    }

    private async Task EditNewLog(HomeLog log, double usualLitres)
    {
        var dialog = new HomeLogDialogViewModel(log, isNew: true, ItemChoices(), IsVehicle, _data.OdometerOf, Currency, usualLitres);
        if (await _dialogs.ShowAsync(dialog) is not true) return;
        await _home.SaveAsync(log);
        await LoadAsync();
        var row = LogRowOf(log);
        if (log.IsFuel && _data.Item(log.ItemId) is { } v && HomeMath.Consumption(_data.Logs.Where(l => l.ItemId == v.Id), lastOnly: true) is { } use && log.FullTank && log.Odometer > 0)
            _toasts.Success($"Fuel logged · {row.AmountText} · {use.ToString("0.0", CultureInfo.CurrentCulture)} l/100 km since the last full tank".Replace(" ·  ·", " ·"));
        else _toasts.Success($"{log.KindTitle} logged" + (row.HasAmount ? " · " + row.AmountText : ""));
    }

    [RelayCommand]
    private async Task EditLog(HomeLogRow? row)
    {
        if (row?.Log is not { } log) return;
        var result = await _dialogs.ShowAsync(new HomeLogDialogViewModel(log, isNew: false, ItemChoices(), IsVehicle, _data.OdometerOf, Currency, 0));
        if (result is "delete") { await DeleteLog(row); return; }
        if (result is true) await _home.SaveAsync(log);
        await LoadAsync();
    }

    [RelayCommand]
    private async Task DeleteLog(HomeLogRow? row)
    {
        if (row?.Log is not { } log) return;
        await _home.DeleteAsync(log);
        await LoadAsync();
        _toasts.Show($"{log.KindTitle} of {Format.FriendlyDay(log.Date)} deleted", ToastKind.Info, "Undo", async () =>
        {
            log.Id = 0;
            await _home.SaveAsync(log);
            await LoadAsync();
        }, durationMs: 5000);
    }

    public void Dispose() => _home.Changed -= OnHomeChanged;
}
