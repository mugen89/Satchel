using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Core;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels.Dialogs;

namespace Satchel.ViewModels;

/// <summary>2.0.0 Travel: the open trip's packing list and its budget.</summary>
public sealed partial class TravelViewModel
{
    private List<TripPack> _packs = [];
    private Dictionary<int, MoneyEntry> _entries = [];

    // ----- packing -----

    public ObservableCollection<TripPackGroup> PackGroups { get; } = [];
    public IReadOnlyList<string> PackGroupNames => TravelMath.PackGroups;
    [ObservableProperty] private string _newPack = "";
    [ObservableProperty] private string _newPackGroup = "Clothes";

    public bool HasPacking => _packs.Count > 0;
    public string PackedText => TravelMath.PackedText(_packs.Count(p => p.IsPacked), _packs.Count);
    public double PackProgress => _packs.Count == 0 ? 0 : 100.0 * _packs.Count(p => p.IsPacked) / _packs.Count;

    /// <summary>The groups in their order, each with what's in it in the order it was added.</summary>
    private void FillPacking()
    {
        PackGroups.Clear();
        foreach (var g in TravelMath.PackGroups)
        {
            var items = _packs.Where(p => TravelMath.GroupOf(p.Group) == g).OrderBy(p => p.SortOrder).ThenBy(p => p.Id).ToList();
            if (items.Count > 0) PackGroups.Add(new TripPackGroup(g, items));
        }
    }

    private void RaisePacking()
    {
        OnPropertyChanged(nameof(HasPacking));
        OnPropertyChanged(nameof(PackedText));
        OnPropertyChanged(nameof(PackProgress));
    }

    private int NextPackOrder() => _packs.Count == 0 ? 1 : _packs.Max(p => p.SortOrder) + 1;

    /// <summary>A thing to pack, typed ("Tech: e-reader" goes into Tech; anything else into the group picked).</summary>
    [RelayCommand]
    private async Task AddPack()
    {
        if (Selected is not { } t) return;
        var (group, text) = TravelMath.ReadPack(NewPack, NewPackGroup);
        if (text.Length == 0) return;
        var p = new TripPack { TripId = t.Id, Text = text, Group = group, SortOrder = NextPackOrder() };
        await _store.AddAsync(p);
        _packs.Add(p);
        NewPack = "";
        FillPacking();
        RaisePacking();
    }

    [RelayCommand]
    private async Task TogglePacked(TripPack? p)
    {
        if (p == null) return;
        p.IsPacked = !p.IsPacked;
        p.Touch();
        await _store.UpdateAsync(p);
        foreach (var g in PackGroups) g.Refresh();
        RaisePacking();
    }

    /// <summary>Off the list (Undo puts it back).</summary>
    [RelayCommand]
    private async Task DeletePack(TripPack? p)
    {
        if (p == null || Selected is not { } t) return;
        await _store.DeleteForGoodAsync(p);
        _packs.RemoveAll(x => x.Id == p.Id);
        FillPacking();
        RaisePacking();
        _toasts.Show($"{p.Text} is off the list", ToastKind.Info, "Undo", async () =>
        {
            var back = new TripPack { TripId = p.TripId, Text = p.Text, Group = p.Group, IsPacked = p.IsPacked, SortOrder = p.SortOrder };
            await _store.AddAsync(back);
            if (Selected?.Id == t.Id)
            {
                _packs.Add(back);
                FillPacking();
                RaisePacking();
            }
        }, durationMs: 6000);
    }

    /// <summary>The usual list — what isn't on this one yet (Undo takes them off again).</summary>
    [RelayCommand]
    private async Task StartFromUsual()
    {
        if (Selected is not { } t) return;
        var have = new HashSet<string>(_packs.Select(p => p.Text.Trim()), StringComparer.CurrentCultureIgnoreCase);
        int order = NextPackOrder();
        var added = TravelMath.UsualList.Where(u => !have.Contains(u.Text))
            .Select(u => new TripPack { TripId = t.Id, Text = u.Text, Group = u.Group, SortOrder = order++ }).ToList();
        await AddPacksAsync(t, added, "from the usual list");
    }

    /// <summary>Another trip's list (all of it unpacked) — what isn't on this one yet.</summary>
    [RelayCommand]
    private async Task StartFromTrip()
    {
        if (Selected is not { } t) return;
        var all = await _store.ListAsync<TripPack>(q => q.Where(p => p.TripId != t.Id));
        var byTrip = all.GroupBy(p => p.TripId).ToDictionary(g => g.Key, g => g.ToList());
        var options = _all.Where(x => x.Id != t.Id && byTrip.ContainsKey(x.Id)).OrderByDescending(x => x.StartsOn ?? DateTime.MaxValue)
            .Select(x => new PickOption(x.DisplayName, $"{byTrip[x.Id].Count} things · {TravelMath.WhenText(x)}", Glyphs.Airplane, x.Id, x.Color)).ToList();
        if (options.Count == 0)
        {
            _toasts.Info("No other trip has a packing list yet");
            return;
        }
        var pick = await _dialogs.ShowAsync<PickOption>(new PickDialogViewModel("From another trip", "Its packing list comes over, all of it unpacked — what's on this one already isn't added twice.", options));
        if (pick?.Value is not int from) return;
        var have = new HashSet<string>(_packs.Select(p => p.Text.Trim()), StringComparer.CurrentCultureIgnoreCase);
        int order = NextPackOrder();
        var added = byTrip[from].OrderBy(p => p.SortOrder).ThenBy(p => p.Id).Where(p => have.Add(p.Text.Trim()))
            .Select(p => new TripPack { TripId = t.Id, Text = p.Text.Trim(), Group = TravelMath.GroupOf(p.Group), SortOrder = order++ }).ToList();
        await AddPacksAsync(t, added, "from " + pick.Title);
    }

    private async Task AddPacksAsync(Trip t, List<TripPack> added, string from)
    {
        if (added.Count == 0)
        {
            _toasts.Info("All of it is on the list already");
            return;
        }
        await _store.AddRangeAsync(added);
        _packs.AddRange(added);
        FillPacking();
        RaisePacking();
        _toasts.Show(added.Count == 1 ? $"One thing {from}" : $"{added.Count} things {from}", ToastKind.Success, "Undo", async () =>
        {
            await _store.DeleteRangeForGoodAsync(added);
            if (Selected?.Id == t.Id)
            {
                var gone = added.Select(a => a.Id).ToHashSet();
                _packs.RemoveAll(p => gone.Contains(p.Id));
                FillPacking();
                RaisePacking();
            }
        }, durationMs: 6000);
    }

    /// <summary>Everything unpacked again — back home, or the next trip on the same list (Undo packs them again).</summary>
    [RelayCommand]
    private async Task UnpackAll()
    {
        var packed = _packs.Where(p => p.IsPacked).ToList();
        if (packed.Count == 0) return;
        foreach (var p in packed)
        {
            p.IsPacked = false;
            p.Touch();
        }
        await _store.UpdateRangeAsync(packed);
        foreach (var g in PackGroups) g.Refresh();
        RaisePacking();
        _toasts.Show(packed.Count == 1 ? "Unpacked" : $"{packed.Count} things unpacked", ToastKind.Info, "Undo", async () =>
        {
            foreach (var p in packed) p.IsPacked = true;
            await _store.UpdateRangeAsync(packed);
            foreach (var g in PackGroups) g.Refresh();
            RaisePacking();
        }, durationMs: 6000);
    }

    // ----- the budget -----

    public ObservableCollection<TripCostRow> Costs { get; } = [];
    public ObservableCollection<TripCostGroupRow> CostGroupRows { get; } = [];
    public bool HasCosts => Costs.Count > 0;
    public bool HasBudget => Selected?.Budget is > 0;
    private decimal Spent => Costs.Sum(c => c.Amount);
    private decimal BudgetOf => Selected?.Budget ?? 0;
    public bool IsOverBudget => HasBudget && Spent > BudgetOf;
    public double BudgetProgress => HasBudget ? (double)Math.Min(100m, Spent * 100m / BudgetOf) : 0;
    /// <summary>"€420 spent".</summary>
    public string SpentText => Amounts.Exact(Spent, Currency) + " spent";
    /// <summary>"Of €900 — €480 left", "€120 over the €900", "No budget set".</summary>
    public string BudgetText => !HasBudget ? "No budget set"
        : IsOverBudget ? $"{Amounts.Exact(Spent - BudgetOf, Currency)} over the {Amounts.Exact(BudgetOf, Currency)}"
        : $"Of {Amounts.Exact(BudgetOf, Currency)} — {Amounts.Exact(BudgetOf - Spent, Currency)} left";
    /// <summary>A cost Money hasn't got yet.</summary>
    public bool CanAddAllToMoney => Costs.Count(c => c.CanAddToMoney) > 1;

    /// <summary>What it cost: Money's entry, when it's there (it may have been changed there), else what was written.</summary>
    private decimal? CostOf(TripItem i) => i.MoneyEntryId is int e && _entries.TryGetValue(e, out var entry) ? Math.Abs(entry.Amount) : i.Cost;

    private void FillBudget()
    {
        var t = Selected!;
        Costs.Clear();
        CostGroupRows.Clear();
        foreach (var i in _items.Where(i => CostOf(i) is > 0).OrderBy(i => i.Day < 0 ? int.MaxValue : i.Day).ThenBy(i => i.Minutes ?? 24 * 60).ThenBy(i => i.Id))
        {
            decimal amount = CostOf(i)!.Value;
            bool inMoney = i.MoneyEntryId is int e && _entries.ContainsKey(e);
            var caption = string.Join(" · ", new[]
            {
                i.Kind == TripItemKind.Cost ? "" : TripItem.KindName(i.Kind),
                i.Day < 0 ? "" : TravelMath.DayTitle(t, i.Day),
                inMoney ? "in Money" : ""
            }.Where(s => s.Length > 0));
            Costs.Add(new TripCostRow(i, amount, Amounts.Exact(amount, Currency), caption, inMoney, !inMoney));
        }
        var groups = TravelMath.CostGroups.Select(g => (Name: g, Sum: Costs.Where(c => TravelMath.CostGroup(c.Item.Kind) == g).Sum(c => c.Amount)))
            .Where(g => g.Sum > 0).ToList();
        decimal most = groups.Count == 0 ? 1 : groups.Max(g => g.Sum);
        foreach (var (name, sum) in groups) CostGroupRows.Add(new TripCostGroupRow(name, Amounts.Exact(sum, Currency), (double)(sum / most)));
    }

    /// <summary>The budget, asked for (nothing: none).</summary>
    [RelayCommand]
    private async Task EditBudget()
    {
        if (Selected is not { } t) return;
        var answer = await _dialogs.PromptAsync("The budget", "What the whole trip may cost — nothing, for no budget.", t.Budget is { } b ? b.ToString("0.##") : "",
            "e.g. 900", "Save", allowEmpty: true);
        if (answer == null) return;
        decimal? budget = null;
        if (answer.Trim().Length > 0)
        {
            if (Amounts.Parse(answer) is not { } value || value <= 0)
            {
                _toasts.Warning("The budget is a number, such as 900");
                return;
            }
            budget = value;
        }
        t.Budget = budget;
        t.Touch();
        await _store.UpdateAsync(t);
        RaiseTrip();
    }

    [RelayCommand]
    private Task AddToMoney(TripCostRow? row) => row == null ? Task.CompletedTask : AddToMoneyAsync(row.Item);

    /// <summary>Every cost Money hasn't got yet, as expenses.</summary>
    [RelayCommand]
    private async Task AddAllToMoney()
    {
        var items = Costs.Where(c => c.CanAddToMoney).Select(c => c.Item).ToList();
        if (items.Count == 0 || Selected is not { } t) return;
        var money = await Ledger.LoadAsync();
        if (money.DefaultAccount == null)
        {
            _toasts.Warning("Money has no account to take it from yet");
            return;
        }
        var entries = await Ledger.AddAsync(items.Select(i => Draft(t, i, money)).ToList());
        for (int n = 0; n < items.Count && n < entries.Count; n++)
        {
            items[n].MoneyEntryId = entries[n].Id;
            items[n].Touch();
        }
        await _store.UpdateRangeAsync(items);
        await BuildAsync();
        _toasts.Success(items.Count == 1 ? "Added in Money" : $"{items.Count} costs added in Money");
    }

    /// <summary>A cost as an expense in Money (from the default account, under Travel — found or made).</summary>
    private async Task AddToMoneyAsync(TripItem item)
    {
        if (item.Cost is not > 0 || Selected is not { } t) return;
        var money = await Ledger.LoadAsync();
        if (money.DefaultAccount == null)
        {
            _toasts.Warning("Money has no account to take it from yet");
            return;
        }
        var entry = await Ledger.AddAsync(Draft(t, item, money));
        item.MoneyEntryId = entry.Id;
        item.Touch();
        await _store.UpdateAsync(item);
        await BuildAsync();
        _toasts.Show("Added in Money", ToastKind.Success, "Open", () => _nav.NavigateTo("Money", new MoneyTarget("Entries", entry.Id)), durationMs: 5000);
    }

    private static EntryDraft Draft(Trip t, TripItem i, LedgerData money)
    {
        var category = TravelMath.CategoryFor(money.Categories);
        return new EntryDraft
        {
            Date = TravelMath.MoneyDate(t, i, DateTime.Today),
            Amount = i.Cost ?? 0,
            Direction = EntryDirection.Expense,
            AccountId = money.DefaultAccount?.Id,
            CategoryId = category,
            CategoryName = category == null ? TravelMath.CategoryName : null,
            Note = $"{t.DisplayName}: {i.DisplayTitle}",
            IsPrivate = t.IsPrivate
        };
    }

    [RelayCommand]
    private void OpenInMoney(TripCostRow? row)
    {
        if (row?.Item.MoneyEntryId is int id) _nav.NavigateTo("Money", new MoneyTarget("Entries", id));
    }
}
