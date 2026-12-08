using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using Satchel.Core;
using Satchel.Models;
using Satchel.Services;

namespace Satchel.ViewModels;

/// <summary>A labelled figure with a comparison line ("12 % less than October").</summary>
public sealed record MoneyStat(string Label, string Value, string Caption, int Tone = 0)
{
    /// <summary>-1 worse, 0 neutral, 1 better.</summary>
    public bool IsGood => Tone > 0;
    public bool IsBad => Tone < 0;
}

/// <summary>Money → Overview: one financial month at a glance, any month (← →, or click one on the chart).</summary>
public sealed partial class MoneyOverviewViewModel(MoneyViewModel owner) : MoneySection(owner)
{
    public override string Key => "Overview";
    public override string Title => "Overview";
    public override string Glyph => Glyphs.Home;
    public override string? Badge => null;

    [ObservableProperty] private DateTime _anchor = DateTime.Today;
    [ObservableProperty] private string _monthTitle = "";
    [ObservableProperty] private bool _isCurrent = true;
    [ObservableProperty] private string _paceText = "";
    [ObservableProperty] private string _windowText = "";
    [ObservableProperty] private bool _hasEntries;
    [ObservableProperty] private DateTime _windowStart;

    public ObservableCollection<MoneyStat> Stats { get; } = [];
    public ObservableCollection<FlowBucket> Trend { get; } = [];
    public ObservableCollection<CategoryTotal> TopCategories { get; } = [];
    public ObservableCollection<BudgetLine> BudgetLines { get; } = [];
    public ObservableCollection<DueItem> Due { get; } = [];
    public ObservableCollection<EntryRow> Recent { get; } = [];
    public ObservableCollection<AccountTile> AccountTiles => Owner.AccountTiles;

    public bool HasCategories => TopCategories.Count > 0;
    public bool HasBudgets => BudgetLines.Count > 0;
    public bool HasDue => Due.Count > 0;
    public bool HasRecent => Recent.Count > 0;
    public bool CanGoNext => !IsCurrent;
    public double TopCategoryMax => TopCategories.Count == 0 ? 1 : (double)TopCategories.Max(c => c.Amount);

    partial void OnAnchorChanged(DateTime value)
    {
        if (Data != null) Refresh(Data);
    }

    public override void Refresh(LedgerData data)
    {
        var start = data.MonthStart(Anchor);
        var end = start.AddMonths(1).AddDays(-1);
        var today = DateTime.Today;
        IsCurrent = today >= start && today <= end;
        OnPropertyChanged(nameof(CanGoNext));
        WindowStart = start;
        MonthTitle = data.MonthTitle(start);
        WindowText = data.MonthStartDay > 1 ? $"Your month starts on the {Ordinal(data.MonthStartDay)}" : "";
        HasEntries = data.Entries.Count > 0;

        var (spent, earned) = data.Flow(start, end);
        var prevStart = start.AddMonths(-1);
        var (prevSpent, prevEarned) = data.Flow(prevStart, start.AddDays(-1));
        // A month in progress is compared with the same number of days of the month before.
        int elapsed = IsCurrent ? (today - start).Days + 1 : (end - start).Days + 1;
        var (prevSpentSoFar, _) = IsCurrent ? data.Flow(prevStart, prevStart.AddDays(elapsed - 1)) : (prevSpent, prevEarned);
        var prevName = data.MonthShort(prevStart);
        var balances = data.Balances();
        var (debt, lent) = data.LoanPosition();
        Stats.Clear();
        Stats.Add(new MoneyStat("Spent", data.Exact(spent), Compare(spent, prevSpentSoFar, prevName, IsCurrent ? "by this day of " : "", lowerIsBetter: true), Tone(spent, prevSpentSoFar, true)));
        Stats.Add(new MoneyStat("Earned", data.Exact(earned), Compare(earned, prevEarned, prevName, "", lowerIsBetter: false), 0));
        var net = earned - spent;
        Stats.Add(new MoneyStat("Net", Amounts.Signed(net, data.Currency), earned > 0 ? $"You kept {Math.Round(net / earned * 100):0} % of what came in" : net < 0 ? "More went out than came in" : "Nothing came in yet", net > 0 ? 1 : net < 0 ? -1 : 0));
        var shares = data.Portfolios.Any(p => p.IsLinked) ? data.Unrealized() : (decimal?)null;
        Stats.Add(new MoneyStat("Net worth", data.Exact(data.NetWorth(balances)), debt > 0 || lent > 0 || shares != null
            ? $"Accounts {data.Money(data.Assets(balances))}{(debt > 0 ? $" · owed {data.Money(debt)}" : "")}{(lent > 0 ? $" · lent {data.Money(lent)}" : "")}{(shares is { } u ? $" · shares {Amounts.Signed(u, data.Currency)} today" : "")}"
            : $"{data.OpenAccounts.Count()} accounts", 0));

        if (IsCurrent)
        {
            var (todaySpent, _) = data.Flow(today, today);
            var weekStart = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
            var (weekSpent, _) = data.Flow(weekStart < start ? start : weekStart, today);
            var perDay = Math.Round(spent / Math.Max(1, elapsed), 2);
            var projected = Math.Round(perDay * ((end - start).Days + 1), 0);
            PaceText = $"Today {data.Money(todaySpent)} · this week {data.Money(weekSpent)} · {data.Money(perDay)} a day so far, on course for about {data.Money(projected)} · {(end - today).Days} days left";
        }
        else
        {
            var perDay = Math.Round(spent / Math.Max(1, (end - start).Days + 1), 2);
            PaceText = $"{data.Money(perDay)} a day on average";
        }

        Trend.Clear();
        foreach (var b in data.MonthTrend(start, 6)) Trend.Add(b);
        TopCategories.Clear();
        foreach (var c in data.ByCategory(start, end, EntryDirection.Expense).Take(8)) TopCategories.Add(c);
        BudgetLines.Clear();
        foreach (var b in data.BudgetLines(start).Take(6)) BudgetLines.Add(b);
        Due.Clear();
        if (IsCurrent) foreach (var d in data.Due(30).Take(7)) Due.Add(d);
        Recent.Clear();
        foreach (var e in data.Between(start, end).Take(8)) Recent.Add(new EntryRow(e, data));
        OnPropertyChanged(nameof(HasCategories));
        OnPropertyChanged(nameof(HasBudgets));
        OnPropertyChanged(nameof(HasDue));
        OnPropertyChanged(nameof(HasRecent));
        OnPropertyChanged(nameof(TopCategoryMax));
    }

    private static string Ordinal(int n) => n + (n % 100 is 11 or 12 or 13 ? "th" : (n % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" });

    private static string Compare(decimal now, decimal before, string month, string prefix, bool lowerIsBetter)
    {
        if (before <= 0) return now > 0 ? $"Nothing {prefix}{month} to compare" : "";
        var change = (now - before) / before * 100;
        if (Math.Abs(change) < 1) return $"About the same as {prefix}{month}";
        return $"{Math.Abs(change):0} % {(change < 0 ? "less" : "more")} than {prefix}{month}";
    }

    private static int Tone(decimal now, decimal before, bool lowerIsBetter)
    {
        if (before <= 0 || Math.Abs(now - before) / before < 0.05m) return 0;
        return (now < before) == lowerIsBetter ? 1 : -1;
    }

    [RelayCommand] private void PrevMonth() => Anchor = (Data?.MonthStart(Anchor) ?? Anchor).AddMonths(-1);

    [RelayCommand]
    private void NextMonth()
    {
        if (!IsCurrent) Anchor = (Data?.MonthStart(Anchor) ?? Anchor).AddMonths(1);
    }

    [RelayCommand] private void ThisMonth() => Anchor = DateTime.Today;

    [RelayCommand]
    private void PickBucket(FlowBucket? b)
    {
        if (b != null) Anchor = b.Start;
    }

    [RelayCommand]
    private void OpenCategory(CategoryTotal? c)
    {
        if (c == null || Data == null) return;
        var start = Data.MonthStart(Anchor);
        Owner.Show("Entries");
        Owner.Entries.ShowWindow(start, start.AddMonths(1).AddDays(-1), c.CategoryId ?? -1, "out");
    }

    [RelayCommand]
    private void OpenFlow(string? direction)
    {
        if (Data == null) return;
        var start = Data.MonthStart(Anchor);
        Owner.Show("Entries");
        Owner.Entries.ShowWindow(start, start.AddMonths(1).AddDays(-1), 0, direction ?? "all");
    }

    /// <summary>A figure at the top: its entries (net worth: the accounts).</summary>
    [RelayCommand]
    private void OpenStat(string? label)
    {
        switch (label)
        {
            case "Spent": OpenFlow("out"); break;
            case "Earned": OpenFlow("in"); break;
            case "Net worth": Owner.Show("Accounts"); break;
            default: OpenFlow("all"); break;
        }
    }

    [RelayCommand]
    private async Task OpenDue(DueItem? d)
    {
        if (d == null) return;
        Owner.Show(d.Page);
        await (Owner.Current?.OpenAsync(d.Target) ?? Task.CompletedTask);
    }

    [RelayCommand]
    private async Task OpenRow(EntryRow? row)
    {
        if (row != null) await Owner.EditEntryAsync(row.Entry);
    }

    [RelayCommand]
    private async Task OpenBudget(BudgetLine? line)
    {
        Owner.Show("Budgets");
        if (line != null) await Owner.Budgets.OpenAsync(line.Budget);
    }
}

/// <summary>Money → Entries: the ledger, filtered by period, direction, category, account and text, grouped by day.</summary>
public sealed partial class MoneyEntriesViewModel(MoneyViewModel owner) : MoneySection(owner)
{
    private const int Page = 400;
    private List<MoneyEntry> _matches = [];
    private int _limit = Page;
    private bool _quiet;

    public override string Key => "Entries";
    public override string Title => "Entries";
    public override string Glyph => Glyphs.List;

    /// <summary>month, lastmonth, 30, year, all, custom.</summary>
    [ObservableProperty] private string _period = "month";
    [ObservableProperty] private DateTime _anchor = DateTime.Today;
    [ObservableProperty] private DateTime? _from;
    [ObservableProperty] private DateTime? _to;
    /// <summary>all, out, in, transfers.</summary>
    [ObservableProperty] private string _direction = "all";
    /// <summary>0 = every category, -1 = uncategorised.</summary>
    [ObservableProperty] private int _categoryId;
    [ObservableProperty] private int _accountId;
    [ObservableProperty] private string _query = "";
    [ObservableProperty] private string _periodTitle = "";
    [ObservableProperty] private string _summaryText = "";
    [ObservableProperty] private string _outText = "";
    [ObservableProperty] private string _inText = "";
    [ObservableProperty] private string _netText = "";

    public ObservableCollection<DayGroup> Days { get; } = [];
    public ObservableCollection<Choice<int>> CategoryChoices { get; } = [];
    public ObservableCollection<Choice<int>> AccountChoices { get; } = [];
    public bool HasMore => _matches.Count > _limit;
    public bool IsEmpty => _matches.Count == 0;
    public bool IsLedgerEmpty => Data?.Entries.Count == 0;
    public bool IsCustom => Period == "custom";
    public bool CanStep => Period is "month";
    public bool IsFiltered => CategoryId != 0 || AccountId != 0 || Direction != "all" || Query.Trim().Length > 0 || ProjectFilterId != 0;

    // ----- 2.0.0: one project's entries (from the project's Budget) -----

    [ObservableProperty] private int _projectFilterId;
    [ObservableProperty] private string _projectFilterName = "";
    public bool HasProjectFilter => ProjectFilterId != 0;
    public string ProjectFilterText => "For " + ProjectFilterName;

    partial void OnProjectFilterIdChanged(int value)
    {
        OnPropertyChanged(nameof(HasProjectFilter));
        OnPropertyChanged(nameof(ProjectFilterText));
        Apply();
    }

    [RelayCommand] private void ClearProjectFilter() => ProjectFilterId = 0;

    public static IReadOnlyList<Choice<string>> Periods { get; } =
        [new("month", "Month"), new("30", "Last 30 days"), new("year", "This year"), new("all", "Everything"), new("custom", "From … to …")];

    partial void OnPeriodChanged(string value)
    {
        if (value == "month") Anchor = DateTime.Today;
        if (value == "custom" && From == null && Data != null) { From = Data.MonthStart(DateTime.Today); To = DateTime.Today; }
        OnPropertyChanged(nameof(IsCustom));
        OnPropertyChanged(nameof(CanStep));
        Apply();
    }

    partial void OnAnchorChanged(DateTime value) => Apply();
    partial void OnFromChanged(DateTime? value) => Apply();
    partial void OnToChanged(DateTime? value) => Apply();
    partial void OnDirectionChanged(string value) => Apply();
    partial void OnCategoryIdChanged(int value) => Apply();
    partial void OnAccountIdChanged(int value) => Apply();
    partial void OnQueryChanged(string value) => Apply();

    public override void Refresh(LedgerData data)
    {
        _quiet = true;
        CategoryChoices.Clear();
        CategoryChoices.Add(new Choice<int>(0, "All categories"));
        foreach (var c in data.OpenCategories) CategoryChoices.Add(new Choice<int>(c.Id, c.Name, c.Glyph));
        CategoryChoices.Add(new Choice<int>(-1, "Uncategorised"));
        AccountChoices.Clear();
        AccountChoices.Add(new Choice<int>(0, "All accounts"));
        foreach (var a in data.Accounts.OrderBy(a => a.IsArchived).ThenBy(a => a.SortOrder)) AccountChoices.Add(new Choice<int>(a.Id, a.IsArchived ? a.Name + " (archived)" : a.Name, a.Glyph));
        // The combo boxes lose their selection when their lists are rebuilt.
        OnPropertyChanged(nameof(CategoryId));
        OnPropertyChanged(nameof(AccountId));
        _quiet = false;
        Apply();
    }

    /// <summary>The window being shown (null ends = open).</summary>
    private (DateTime? From, DateTime? To) Window(LedgerData data) => Period switch
    {
        "month" => (data.MonthStart(Anchor), data.MonthEnd(Anchor)),
        "30" => (DateTime.Today.AddDays(-29), DateTime.Today),
        "year" => (new DateTime(DateTime.Today.Year, 1, 1), new DateTime(DateTime.Today.Year, 12, 31)),
        "custom" => (From, To),
        _ => (null, null)
    };

    private void Apply()
    {
        if (_quiet || Data is not { } data) return;
        var (from, to) = Window(data);
        PeriodTitle = Period switch
        {
            "month" => data.MonthTitle(data.MonthStart(Anchor)),
            "30" => "Last 30 days",
            "year" => DateTime.Today.Year.ToString(CultureInfo.CurrentCulture),
            "custom" => from != null && to != null ? $"{Format.Date(from.Value)} – {Format.Date(to.Value)}" : "Pick the dates",
            _ => "Everything"
        };
        var q = Query.Trim();
        IEnumerable<MoneyEntry> list = data.Entries;
        if (from is { } f) list = list.Where(e => e.Date.Date >= f.Date);
        if (to is { } t) list = list.Where(e => e.Date.Date <= t.Date);
        list = Direction switch
        {
            "out" => list.Where(e => !e.IsTransfer && e.Direction == EntryDirection.Expense),
            "in" => list.Where(e => !e.IsTransfer && e.Direction == EntryDirection.Income),
            "transfers" => list.Where(e => e.IsTransfer),
            _ => list
        };
        if (CategoryId == -1) list = list.Where(e => e.CategoryId == null && !e.IsTransfer);
        else if (CategoryId != 0) list = list.Where(e => e.CategoryId == CategoryId);
        if (AccountId != 0) list = list.Where(e => e.AccountId == AccountId || e.TransferAccountId == AccountId);
        if (ProjectFilterId != 0) list = list.Where(e => e.ProjectId == ProjectFilterId);
        if (q.Length > 0)
        {
            var amount = Amounts.Parse(q);
            list = list.Where(e => e.ItemName.Contains(q, StringComparison.CurrentCultureIgnoreCase) || e.Note.Contains(q, StringComparison.CurrentCultureIgnoreCase)
                                   || e.Tags.Contains(q, StringComparison.CurrentCultureIgnoreCase) || data.PayeeName(e.PayeeId).Contains(q, StringComparison.CurrentCultureIgnoreCase)
                                   || data.CategoryName(e.CategoryId).Contains(q, StringComparison.CurrentCultureIgnoreCase) || (amount != null && e.Amount == Math.Abs(amount.Value)));
        }
        _matches = list.ToList();
        _limit = Page;
        decimal o = 0, i = 0;
        foreach (var e in _matches.Where(e => !e.ExcludeFromTotals || (AccountId != 0 && e.IsTransfer)))
        {
            // Filtered to one account, a transfer is money out of it or into it.
            var signed = e.IsTransfer && AccountId != 0 ? (e.TransferAccountId == AccountId ? e.Amount : -e.Amount) : e.Signed;
            if (signed >= 0) i += signed; else o -= signed;
        }
        OutText = data.Exact(o);
        InText = data.Exact(i);
        NetText = Amounts.Signed(i - o, data.Currency);
        SummaryText = _matches.Count == 1 ? "1 entry" : $"{_matches.Count:#,0} entries";
        Build();
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(IsLedgerEmpty));
        OnPropertyChanged(nameof(IsFiltered));
    }

    private void Build()
    {
        if (Data is not { } data) return;
        Days.Clear();
        foreach (var day in _matches.Take(_limit).GroupBy(e => e.Date.Date))
        {
            var rows = day.Select(e => new EntryRow(e, data)).ToList();
            decimal o = day.Where(e => !e.ExcludeFromTotals && e.Direction == EntryDirection.Expense).Sum(e => e.Amount);
            decimal i = day.Where(e => !e.ExcludeFromTotals && e.Direction == EntryDirection.Income).Sum(e => e.Amount);
            var totals = (o > 0 ? "−" + data.Exact(o) : "") + (o > 0 && i > 0 ? "  ·  " : "") + (i > 0 ? "+" + data.Exact(i) : "");
            Days.Add(new DayGroup(day.Key, rows, totals));
        }
        OnPropertyChanged(nameof(HasMore));
    }

    [RelayCommand]
    private void ShowMore()
    {
        _limit += Page;
        Build();
    }

    [RelayCommand] private void SetPeriod(string? p) => Period = p ?? "month";
    [RelayCommand] private void SetDirection(string? d) => Direction = d ?? "all";

    [RelayCommand]
    private void Step(string? delta)
    {
        if (Period == "month" && Data != null && int.TryParse(delta, out var n))
        {
            var next = Data.MonthStart(Anchor).AddMonths(n);
            if (next <= DateTime.Today) Anchor = next;
        }
    }

    [RelayCommand]
    private void ClearFilters()
    {
        _quiet = true;
        Direction = "all";
        CategoryId = 0;
        AccountId = 0;
        Query = "";
        ProjectFilterId = 0;
        _quiet = false;
        Apply();
    }

    public void FilterByAccount(int accountId)
    {
        _quiet = true;
        Period = "all";
        CategoryId = 0;
        Direction = "all";
        Query = "";
        AccountId = accountId;
        _quiet = false;
        Apply();
    }

    public void ShowTransfers()
    {
        _quiet = true;
        Period = "all";
        CategoryId = 0;
        AccountId = 0;
        Query = "";
        Direction = "transfers";
        _quiet = false;
        Apply();
    }

    /// <summary>A window and a category or direction, from the overview or reports.</summary>
    public void ShowWindow(DateTime from, DateTime to, int categoryId, string direction)
    {
        _quiet = true;
        if (Data != null && from == Data.MonthStart(from) && to == Data.MonthEnd(from)) { Period = "month"; Anchor = from; }
        else { Period = "custom"; From = from; To = to; }
        CategoryId = categoryId;
        AccountId = 0;
        Direction = direction;
        Query = "";
        _quiet = false;
        OnPropertyChanged(nameof(IsCustom));
        OnPropertyChanged(nameof(CanStep));
        Apply();
    }

    public override async Task OpenAsync(object? item)
    {
        if (item is int id && Data?.Entries.FirstOrDefault(e => e.Id == id) is { } entry)
        {
            ShowWindow(Data.MonthStart(entry.Date), Data.MonthEnd(entry.Date), 0, "all");
            await Owner.EditEntryAsync(entry);
        }
        // From Gamble or Stocks: everything in their category.
        else if (item is "gamble" or "stocks")
        {
            var links = await Owner.Links.GetSettingsAsync();
            var category = item is "gamble" ? links.GambleCategoryId : links.StocksCategoryId;
            _quiet = true;
            Period = "all";
            AccountId = 0;
            Direction = "all";
            Query = "";
            CategoryId = category > 0 && Data?.CategoryById.ContainsKey(category) == true ? category : 0;
            ProjectFilterId = 0;
            _quiet = false;
            Apply();
        }
        // 2.0.0: from a project's Budget — every entry for it
        else if (item is MoneyProjectEntries project)
        {
            _quiet = true;
            Period = "all";
            AccountId = 0;
            Direction = "all";
            Query = "";
            CategoryId = 0;
            ProjectFilterName = project.Name;
            ProjectFilterId = project.ProjectId;
            _quiet = false;
            OnPropertyChanged(nameof(ProjectFilterText));
            Apply();
        }
    }

    public override bool OnEscape()
    {
        if (!IsFiltered) return false;
        ClearFilters();
        return true;
    }

    [RelayCommand]
    private async Task OpenRow(EntryRow? row)
    {
        if (row != null) await Owner.EditEntryAsync(row.Entry);
    }

    [RelayCommand]
    private async Task DeleteRow(EntryRow? row)
    {
        if (row != null) await Owner.DeleteEntriesAsync([row.Entry]);
    }

    /// <summary>A new entry with the same details (today's date): a repeat purchase in two clicks.</summary>
    [RelayCommand]
    private async Task DuplicateRow(EntryRow? row)
    {
        if (row != null) await Owner.CopyEntryAsync(row.Entry);
    }

    [RelayCommand]
    private async Task Export()
    {
        if (Data is not { } data) return;
        var dialog = new SaveFileDialog { Filter = "CSV file|*.csv", FileName = $"Money {DateTime.Today:yyyy-MM-dd}.csv" };
        if (dialog.ShowDialog() != true) return;
        var csv = Ledger.ExportCsv(data, _matches);
        await File.WriteAllTextAsync(dialog.FileName, csv, new UTF8Encoding(true));
        Owner.Toasts.Success($"Exported {_matches.Count} entries");
    }

    [RelayCommand] private Task Import() => Owner.Setup.ImportCommand.ExecuteAsync(null);
}

/// <summary>A line of the comparison table: this period, the one before, the change.</summary>
public sealed record CompareRow(string Label, string Now, string Before, string Change, int Tone);

/// <summary>A category in the report, with the change from the period before.</summary>
public sealed record ReportCategory(CategoryTotal Total, string AmountText, string ShareText, string ChangeText, int Tone, double Fill);

public sealed record RankedName(string Name, string AmountText, string Detail, double Fill);

/// <summary>Money → Reports: any range, compared with the equally long range before it.</summary>
public sealed partial class MoneyReportsViewModel(MoneyViewModel owner) : MoneySection(owner)
{
    public override string Key => "Reports";
    public override string Title => "Reports";
    public override string Glyph => Glyphs.AreaChart;

    /// <summary>month, lastmonth, 3m, year, lastyear, 12m, custom.</summary>
    [ObservableProperty] private string _preset = "month";
    [ObservableProperty] private DateTime _from = DateTime.Today;
    [ObservableProperty] private DateTime _to = DateTime.Today;
    [ObservableProperty] private string _rangeText = "";
    [ObservableProperty] private string _previousText = "";
    private bool _quiet;

    public ObservableCollection<CompareRow> Compare { get; } = [];
    public ObservableCollection<FlowBucket> Trend { get; } = [];
    public ObservableCollection<ReportCategory> OutCategories { get; } = [];
    public ObservableCollection<ReportCategory> InCategories { get; } = [];
    public ObservableCollection<RankedName> TopPayees { get; } = [];
    public ObservableCollection<RankedName> TopItems { get; } = [];
    public bool HasIn => InCategories.Count > 0;
    public bool HasPayees => TopPayees.Count > 0;
    public bool HasItems => TopItems.Count > 0;
    public bool IsCustom => Preset == "custom";

    public static IReadOnlyList<Choice<string>> Presets { get; } =
    [
        new("month", "This month"), new("lastmonth", "Last month"), new("3m", "Last 3 months"), new("year", "This year"), new("lastyear", "Last year"),
        new("12m", "Last 12 months"), new("custom", "From … to …")
    ];

    partial void OnPresetChanged(string value)
    {
        OnPropertyChanged(nameof(IsCustom));
        if (Data is not { } data) return;
        var today = DateTime.Today;
        var ms = data.MonthStart(today);
        (DateTime f, DateTime t) = value switch
        {
            "lastmonth" => (ms.AddMonths(-1), ms.AddDays(-1)),
            "3m" => (ms.AddMonths(-2), today),
            "year" => (new DateTime(today.Year, 1, 1), today),
            "lastyear" => (new DateTime(today.Year - 1, 1, 1), new DateTime(today.Year - 1, 12, 31)),
            "12m" => (ms.AddMonths(-11), today),
            "custom" => (From, To),
            _ => (ms, today)
        };
        _quiet = true;
        From = f;
        To = t;
        _quiet = false;
        Build();
    }

    partial void OnFromChanged(DateTime value) { if (!_quiet) Build(); }
    partial void OnToChanged(DateTime value) { if (!_quiet) Build(); }

    public override void Refresh(LedgerData data)
    {
        if (RangeText.Length == 0) OnPresetChanged(Preset);
        else Build();
    }

    /// <summary>Moves the range by its own length (a 9-day range steps 9 days).</summary>
    [RelayCommand]
    private void Step(string? delta)
    {
        if (!int.TryParse(delta, out var n) || Data is not { } data) return;
        _quiet = true;
        // Whole financial months (the current one may end today) step by months.
        if (From == data.MonthStart(From) && (To == data.MonthEnd(To) || To == DateTime.Today))
        {
            var lastStart = data.MonthStart(To);
            int months = Math.Max(1, (lastStart.Year - From.Year) * 12 + lastStart.Month - From.Month + 1);
            From = From.AddMonths(n * months);
            To = From.AddMonths(months).AddDays(-1);
            if (To > DateTime.Today && From <= DateTime.Today) To = DateTime.Today;
        }
        else
        {
            int days = (To - From).Days + 1;
            From = From.AddDays(n * days);
            To = To.AddDays(n * days);
        }
        _quiet = false;
        Preset = "custom";
        Build();
    }

    private void Build()
    {
        if (Data is not { } data) return;
        if (To < From)
        {
            _quiet = true;
            (From, To) = (To, From);
            _quiet = false;
        }
        int days = (To - From).Days + 1;
        var prevTo = From.AddDays(-1);
        var prevFrom = prevTo.AddDays(-(days - 1));
        RangeText = $"{Format.Date(From)} – {Format.Date(To)} · {days} days";
        PreviousText = $"Compared with {Format.Date(prevFrom)} – {Format.Date(prevTo)}";
        var (o, i) = data.Flow(From, To);
        var (po, pi) = data.Flow(prevFrom, prevTo);
        Compare.Clear();
        Compare.Add(Row("Spent", o, po, true));
        Compare.Add(Row("Earned", i, pi, false));
        Compare.Add(Row("Net", i - o, pi - po, false, signed: true));
        Compare.Add(Row("Per day", Math.Round(o / days, 2), Math.Round(po / days, 2), true));
        Compare.Add(new CompareRow("Entries", data.Counted(From, To).Count().ToString("#,0", CultureInfo.CurrentCulture), data.Counted(prevFrom, prevTo).Count().ToString("#,0", CultureInfo.CurrentCulture), "", 0));

        Trend.Clear();
        foreach (var b in data.Trend(From, To)) Trend.Add(b);

        Fill(OutCategories, data, data.ByCategory(From, To, EntryDirection.Expense), data.ByCategory(prevFrom, prevTo, EntryDirection.Expense), lowerIsBetter: true);
        Fill(InCategories, data, data.ByCategory(From, To, EntryDirection.Income), data.ByCategory(prevFrom, prevTo, EntryDirection.Income), lowerIsBetter: false);

        var spending = data.Counted(From, To).Where(e => e.Direction == EntryDirection.Expense).ToList();
        TopPayees.Clear();
        var payees = spending.Where(e => e.PayeeId != null).GroupBy(e => e.PayeeId!.Value).Select(g => (Name: data.PayeeName(g.Key), Sum: g.Sum(e => e.Amount), Count: g.Count()))
            .OrderByDescending(x => x.Sum).Take(8).ToList();
        foreach (var p in payees) TopPayees.Add(new RankedName(p.Name, data.Exact(p.Sum), p.Count == 1 ? "once" : $"{p.Count} times", (double)(p.Sum / payees[0].Sum)));
        TopItems.Clear();
        var items = spending.Where(e => e.ItemName.Length > 0).GroupBy(e => e.ItemName.Trim().ToLowerInvariant())
            .Select(g => (Name: g.First().ItemName, Sum: g.Sum(e => e.Amount), Count: g.Sum(e => e.Count))).OrderByDescending(x => x.Count).ThenByDescending(x => x.Sum).Take(8).ToList();
        foreach (var it in items) TopItems.Add(new RankedName(it.Name, data.Exact(it.Sum), $"{it.Count.ToString("0.##", CultureInfo.CurrentCulture)} bought", (double)(it.Count / items[0].Count)));
        OnPropertyChanged(nameof(HasIn));
        OnPropertyChanged(nameof(HasPayees));
        OnPropertyChanged(nameof(HasItems));

        CompareRow Row(string label, decimal now, decimal before, bool lowerIsBetter, bool signed = false)
        {
            string change = "";
            int tone = 0;
            if (before != 0)
            {
                var pct = (now - before) / Math.Abs(before) * 100;
                change = Math.Abs(pct) < 0.5m ? "same" : $"{(pct > 0 ? "+" : "−")}{Math.Abs(pct):0} %";
                if (Math.Abs(pct) >= 5) tone = (now < before) == lowerIsBetter ? 1 : -1;
            }
            return new CompareRow(label, signed ? Amounts.Signed(now, data.Currency) : data.Exact(now), signed ? Amounts.Signed(before, data.Currency) : data.Exact(before), change, tone);
        }
    }

    private static void Fill(ObservableCollection<ReportCategory> target, LedgerData data, List<CategoryTotal> now, List<CategoryTotal> before, bool lowerIsBetter)
    {
        target.Clear();
        if (now.Count == 0) return;
        var max = (double)now.Max(c => c.Amount);
        foreach (var c in now.Take(12))
        {
            var prev = before.FirstOrDefault(b => b.CategoryId == c.CategoryId)?.Amount ?? 0;
            string change = prev <= 0 ? "new" : Math.Abs((c.Amount - prev) / prev) < 0.01m ? "same" : $"{(c.Amount > prev ? "+" : "−")}{Math.Abs((c.Amount - prev) / prev * 100):0} %";
            int tone = prev <= 0 || Math.Abs((c.Amount - prev) / prev) < 0.05m ? 0 : (c.Amount < prev) == lowerIsBetter ? 1 : -1;
            target.Add(new ReportCategory(c, data.Exact(c.Amount), $"{c.Share * 100:0} %", change, tone, max <= 0 ? 0 : (double)c.Amount / max));
        }
    }

    [RelayCommand] private void SetPreset(string? p) => Preset = p ?? "month";

    [RelayCommand]
    private void PickBucket(FlowBucket? b)
    {
        if (b == null) return;
        Owner.Show("Entries");
        Owner.Entries.ShowWindow(b.Start, b.End, 0, "all");
    }

    [RelayCommand]
    private void OpenCategory(ReportCategory? c)
    {
        if (c == null) return;
        Owner.Show("Entries");
        Owner.Entries.ShowWindow(From, To, c.Total.CategoryId ?? -1, OutCategories.Contains(c) ? "out" : "in");
    }
}
