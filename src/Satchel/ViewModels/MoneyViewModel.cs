using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.EntityFrameworkCore;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels.Dialogs;

namespace Satchel.ViewModels;

/// <summary>Opens Money at a section (and maybe an item in it): from search, the palette, reminders and the dashboard.</summary>
public sealed record MoneyTarget(string Section, object? Item = null);
/// <summary>2.0.0: Entries, only a project's (from its Budget).</summary>
public sealed record MoneyProjectEntries(int ProjectId, string Name);

/// <summary>A new entry for a document in the File vault (1.5.0: "Record the payment in Money" on an invoice), filled in from it.</summary>
public sealed record MoneyDocumentEntry(int FileId, decimal? Amount, DateTime Date, string Payee, string Note);

/// <summary>One part of the Money tab (Overview, Entries, Bills …), shown in the page's content area.</summary>
public abstract partial class MoneySection : ObservableObject
{
    protected MoneySection(MoneyViewModel owner) => Owner = owner;

    public MoneyViewModel Owner { get; }
    public abstract string Key { get; }
    public abstract string Title { get; }
    public abstract string Glyph { get; }
    public virtual string? Badge => null;

    [ObservableProperty] private bool _isSelected;

    protected LedgerData? Data => Owner.Data;
    protected string Money(decimal amount) => Owner.Data?.Money(amount) ?? Amounts.Format(amount, Owner.Currency);
    protected string Exact(decimal amount) => Owner.Data?.Exact(amount) ?? Amounts.Exact(amount, Owner.Currency);

    /// <summary>The ledger changed (or the section was opened): rebuild what's shown.</summary>
    public virtual void Refresh(LedgerData data) { }

    /// <summary>Opened from elsewhere with something to show.</summary>
    public virtual Task OpenAsync(object? item) => Task.CompletedTask;

    /// <summary>2.0.0: what's open in the section (for <see cref="OpenAsync"/>), so a page loaded again opens it again.</summary>
    public virtual object? OpenItem => null;

    /// <summary>Ctrl+N while this section is open.</summary>
    public virtual void OnNew() => _ = Owner.AddEntryCommand.ExecuteAsync(null);

    public virtual bool OnEscape() => false;

    public virtual Task FlushAsync() => Task.CompletedTask;

    public void RaiseBadge() => OnPropertyChanged(nameof(Badge));

    /// <summary>A row's 📎 (1.5.0): its document, open in the File vault.</summary>
    [RelayCommand]
    private void OpenDocument(EntryRow? row)
    {
        if (row?.Entry.VaultFileId is int id) Owner.Navigator.NavigateTo("Files", new VaultTarget(id, Preview: true));
    }
}

/// <summary>An account in the side panel or on the Accounts page: its balance now.</summary>
public sealed record AccountTile(MoneyAccount Account, decimal Balance, string BalanceText, string TypeText, string? LimitText, double LimitUse)
{
    public string Name => Account.Name;
    public string Glyph => Account.Glyph;
    public string Color => Account.Color;
    public bool IsNegative => Balance < 0;
    public bool IsArchived => Account.IsArchived;
    public bool HasLimit => LimitText != null;
    /// <summary>A broker account (Stocks): "worth 5,430 € today" — the balance counts the shares at what they cost.</summary>
    public string? MarketText { get; init; }
    public bool HasMarket => MarketText != null;
}

/// <summary>A ledger entry as a row: what it was, where from, how much.</summary>
public sealed class EntryRow
{
    public EntryRow(MoneyEntry e, LedgerData d)
    {
        Entry = e;
        var category = e.CategoryId is int c && d.CategoryById.TryGetValue(c, out var cat) ? cat : null;
        var payee = d.PayeeName(e.PayeeId);
        var item = e.ItemName.Length > 0 ? (e.Quantity is > 0 and not 1 ? $"{e.Quantity.Value.ToString("0.##", CultureInfo.CurrentCulture)} × {e.ItemName}" : e.ItemName) : "";
        if (e.IsTransfer)
        {
            Title = e.Note.Length > 0 ? e.Note : "Moved between accounts";
            Glyph = Glyphs.Transfer;
            Color = "slate";
            CategoryText = e.ExcludeFromTotals ? "Transfer" : "Transfer · counted as spending";
            AccountText = $"{d.AccountName(e.AccountId)} → {(e.TransferAccountId is int t && d.AccountById.ContainsKey(t) ? d.AccountName(t) : "hidden account")}";
            AmountText = d.Exact(e.Amount);
        }
        else
        {
            Title = item.Length > 0 ? item : payee.Length > 0 ? payee : e.Note.Length > 0 ? e.Note : category?.Name ?? (e.Direction == EntryDirection.Income ? "Income" : "Expense");
            Glyph = e.Kind switch
            {
                EntryKind.Adjustment => Glyphs.Sliders,
                EntryKind.Loan when category == null => Glyphs.Bank,
                _ => category?.Glyph ?? (e.Direction == EntryDirection.Income ? Glyphs.Add : Glyphs.Tag)
            };
            Color = category?.Color ?? "slate";
            CategoryText = e.Kind switch
            {
                EntryKind.Adjustment => "Balance correction",
                EntryKind.Loan when e.ExcludeFromTotals => "Loan payout",
                _ => category?.Name ?? "Uncategorised"
            };
            AccountText = d.AccountName(e.AccountId);
            AmountText = Amounts.Signed(e.Signed, d.Currency);
        }
        var parts = new List<string>();
        if (!e.IsTransfer)
        {
            if (payee.Length > 0 && payee != Title) parts.Add(payee);
            if (e.Note.Length > 0 && e.Note != Title) parts.Add(e.Note);
        }
        if (e.Tags.Length > 0) parts.Add("#" + e.Tags.Replace(", ", " #"));
        Detail = string.Join(" · ", parts);
        IsIncome = !e.IsTransfer && e.Direction == EntryDirection.Income;
        IsMuted = e.ExcludeFromTotals;
        KindGlyph = e.Kind switch { EntryKind.Recurring => Glyphs.Repeat, EntryKind.Loan => Glyphs.Bank, EntryKind.Goal => Glyphs.Flag, _ => "" };
        // Written by Gamble or Stocks: their mark, and no copy or delete here.
        if (e.GambleEntryId != null) { KindGlyph = Glyphs.Dice; LockText = "From Gamble — change it there; pick its account here"; }
        else if (e.SpinMoveId != null) { KindGlyph = Glyphs.Dice; LockText = "From a Spin & Go bankroll — change it there (Gamble → Spin & Go → Bankroll)"; }
        else if (e.StockTradeId != null)
        {
            KindGlyph = Glyphs.Market;
            LockText = "From Stocks — change it there; pick its account here";
            if (!e.IsTransfer && category == null) CategoryText = e.ExcludeFromTotals ? "Stocks · not counted as income or spending" : "Stocks";
        }
    }

    /// <summary>Gamble or Stocks owns it (its amount and date are changed there).</summary>
    public bool IsLocked => Entry.IsLinked;
    public string LockText { get; } = "Open";

    public MoneyEntry Entry { get; }
    public string Title { get; }
    public string Detail { get; }
    public bool HasDetail => Detail.Length > 0;
    public string Glyph { get; }
    public string Color { get; }
    public string CategoryText { get; }
    public string AccountText { get; }
    public string AmountText { get; }
    public bool IsIncome { get; }
    public bool IsMuted { get; }
    public string KindGlyph { get; }
    public bool HasKindGlyph => KindGlyph.Length > 0;
    public DateTime Date => Entry.Date;
    public string DayText => Format.FriendlyDay(Entry.Date);
}

/// <summary>A day in the ledger: its entries and what went out and came in.</summary>
public sealed class DayGroup(DateTime date, IReadOnlyList<EntryRow> rows, string totals)
{
    public DateTime Date { get; } = date;
    public string Title { get; } = TitleFor(date);
    public IReadOnlyList<EntryRow> Rows { get; } = rows;
    public string Totals { get; } = totals;

    /// <summary>"Today · 11 Nov", "Monday · 9 Nov", then "Mon, 2 Nov".</summary>
    private static string TitleFor(DateTime d)
    {
        var friendly = Format.FriendlyDay(d);
        return (d.Date - DateTime.Today).Days is <= 0 and > -7 ? $"{friendly} · {d.ToString("d MMM", CultureInfo.CurrentCulture)}" : friendly;
    }
}

/// <summary>
/// Money: a ledger of what comes in and goes out (with accounts, categories, budgets, goals and loans), next to the bills and
/// subscriptions. The side panel switches between the sections; the ledger is loaded once and shared by all of them.
/// </summary>
public sealed partial class MoneyViewModel : PageViewModel, IDisposable
{
    private readonly INavigator _nav;
    private readonly DialogService _dialogs;
    private readonly ToastService _toasts;
    private readonly SettingsService _settings;
    private readonly DispatcherTimer _reload;
    private bool _loaded;
    private bool _disposed;

    public MoneyViewModel(INavigator nav, DataStore store, DialogService dialogs, ToastService toasts, SettingsService settings, Ledger ledger, LedgerLinks links)
    {
        _nav = nav;
        _dialogs = dialogs;
        _toasts = toasts;
        _settings = settings;
        Store = store;
        Ledger = ledger;
        Links = links;
        Overview = new MoneyOverviewViewModel(this);
        Entries = new MoneyEntriesViewModel(this);
        Bills = new MoneyBillsViewModel(this, nav, store, dialogs, toasts, settings);
        Budgets = new MoneyBudgetsViewModel(this);
        Accounts = new MoneyAccountsViewModel(this);
        Goals = new MoneyGoalsViewModel(this);
        Loans = new MoneyLoansViewModel(this);
        Reports = new MoneyReportsViewModel(this);
        Setup = new MoneySetupViewModel(this);
        Sections = [Overview, Entries, Bills, Budgets, Accounts, Goals, Loans, Reports, Setup];
        _reload = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) };
        _reload.Tick += async (_, _) => { _reload.Stop(); await ReloadAsync(); };
        Ledger.Changed += OnLedgerChanged;
    }

    public override string Title => "Money";
    public Ledger Ledger { get; }
    /// <summary>Gamble's and Stocks' results in the ledger (1.4.6).</summary>
    public LedgerLinks Links { get; }
    public DataStore Store { get; }
    public DialogService Dialogs => _dialogs;
    public ToastService Toasts => _toasts;
    public SettingsService Settings => _settings;
    public INavigator Navigator => _nav;

    public MoneyOverviewViewModel Overview { get; }
    public MoneyEntriesViewModel Entries { get; }
    public MoneyBillsViewModel Bills { get; }
    public MoneyBudgetsViewModel Budgets { get; }
    public MoneyAccountsViewModel Accounts { get; }
    public MoneyGoalsViewModel Goals { get; }
    public MoneyLoansViewModel Loans { get; }
    public MoneyReportsViewModel Reports { get; }
    public MoneySetupViewModel Setup { get; }
    public IReadOnlyList<MoneySection> Sections { get; }

    [ObservableProperty] private MoneySection? _current;
    [ObservableProperty] private LedgerData? _data;
    [ObservableProperty] private string _netWorthText = "";
    [ObservableProperty] private string _monthText = "";
    [ObservableProperty] private string _monthSpentText = "";

    public ObservableCollection<AccountTile> AccountTiles { get; } = [];
    public string Currency => _settings.Current.Currency;
    public bool HasAccounts => AccountTiles.Count > 0;

    partial void OnCurrentChanged(MoneySection? oldValue, MoneySection? newValue)
    {
        if (oldValue != null) { oldValue.IsSelected = false; _ = oldValue.FlushAsync(); }
        if (newValue == null) return;
        newValue.IsSelected = true;
        _settings.Current.MoneySection = newValue.Key;
        if (Data != null) newValue.Refresh(Data);
    }

    public override object? ReloadParameter => Current == null ? null : new MoneyTarget(Current.Key, Current.OpenItem);

    public override async Task OnNavigatedToAsync(object? parameter)
    {
        if (!_loaded)
        {
            await Ledger.SeedAsync();
            await ReloadAsync();
            await Bills.LoadAsync();
            _loaded = true;
        }
        switch (parameter)
        {
            case MoneyTarget t:
                // 2.0.0: an entry it hasn't read yet (added elsewhere a moment ago): read them again first
                if (t.Item is int wanted && string.Equals(t.Section, "Entries", StringComparison.OrdinalIgnoreCase) && Data?.Entries.All(e => e.Id != wanted) == true)
                    await ReloadAsync();
                Show(t.Section);
                if (t.Item != null && Current != null) await Current.OpenAsync(t.Item);
                break;
            case int id: // a bill or subscription (search, reminders)
                Show("Bills");
                await Bills.OpenAsync(id);
                break;
            case "new":
                Show("Bills");
                await Bills.AddCommand.ExecuteAsync(null);
                break;
            case MoneyDocumentEntry doc: await AddEntryForDocumentAsync(doc); break;
            case "expense": await AddEntryAsync(EntryDirection.Expense); break;
            case "income": await AddEntryAsync(EntryDirection.Income); break;
            case "basket": await BasketCommand.ExecuteAsync(null); break;
            case "transfer": await TransferCommand.ExecuteAsync(null); break;
            case string section when Sections.Any(s => s.Key == section): Show(section); break;
            default:
                if (Current == null) Show(_settings.Current.MoneySection);
                break;
        }
    }

    public override void OnNewShortcut() => (Current ?? Overview).OnNew();

    public override bool OnEscape() => Current?.OnEscape() == true;

    public override Task FlushAsync() => Current?.FlushAsync() ?? Task.CompletedTask;

    public void Show(string key) => Current = Sections.FirstOrDefault(s => string.Equals(s.Key, key, StringComparison.OrdinalIgnoreCase)) ?? Overview;

    [RelayCommand] private void SelectSection(string? key) => Show(key ?? "Overview");

    private void OnLedgerChanged()
    {
        if (_disposed) return;
        _reload.Stop();
        _reload.Start();
    }

    /// <summary>Loads the ledger again and refreshes the side panel and the open section.</summary>
    public async Task ReloadAsync()
    {
        var data = await Ledger.LoadAsync();
        if (_disposed) return;
        Data = data;
        var balances = data.Balances();
        AccountTiles.Clear();
        foreach (var a in data.OpenAccounts) AccountTiles.Add(Tile(a, balances.GetValueOrDefault(a.Id), data));
        NetWorthText = data.Money(data.NetWorth(balances));
        var start = data.MonthStart(DateTime.Today);
        var (spent, _) = data.Flow(start, data.MonthEnd(DateTime.Today));
        MonthText = data.MonthStartDay <= 1 ? start.ToString("MMM", CultureInfo.CurrentCulture) : "this month";
        MonthSpentText = data.Money(spent);
        OnPropertyChanged(nameof(HasAccounts));
        Bills.SyncLedger(data);
        if (Current == null) Show(_settings.Current.MoneySection);
        else Current.Refresh(data);
        foreach (var s in Sections) s.RaiseBadge();
    }

    public static AccountTile Tile(MoneyAccount a, decimal balance, LedgerData data)
    {
        string? limitText = null;
        double use = 0;
        if (a.Type == MoneyAccountType.CreditCard && a.CreditLimit is > 0 && a.CreditLimit is { } limit)
        {
            var used = Math.Max(0, -balance);
            use = (double)Math.Clamp(used / limit, 0, 1);
            limitText = $"{data.Money(used)} of {data.Money(limit)} used";
        }
        var market = data.MarketValue(a, balance) is { } worth ? $"worth {data.Exact(worth)} today" : null;
        return new AccountTile(a, balance, data.Exact(balance), MoneyAccount.TypeName(a.Type), limitText, use) { MarketText = market };
    }

    // ----- adding to the ledger (from any section) -----

    [RelayCommand] private Task AddEntry() => AddEntryAsync(EntryDirection.Expense);
    [RelayCommand] private Task AddIncome() => AddEntryAsync(EntryDirection.Income);

    public async Task AddEntryAsync(EntryDirection direction, int? categoryId = null, int? accountId = null)
    {
        if (await ReadyAsync() is not { } data) return;
        var dialog = new EntryDialogViewModel(data, direction, null, SaveDraftAsync);
        if (categoryId != null) dialog.SelectCategoryById(categoryId);
        if (accountId != null) dialog.SelectAccountById(accountId);
        await _dialogs.ShowAsync(dialog);
        if (dialog.SavedCount > 0) _toasts.Success(dialog.SavedCount == 1 ? "Saved" : $"Saved {dialog.SavedCount} entries");
    }

    private async Task SaveDraftAsync(EntryDraft draft) => await Ledger.AddAsync(draft);

    /// <summary>"Record the payment in Money" from an invoice in the File vault: money out, filled in from it, linked to it.</summary>
    private async Task AddEntryForDocumentAsync(MoneyDocumentEntry doc)
    {
        if (await ReadyAsync() is not { } data) return;
        Show("Entries");
        var dialog = new EntryDialogViewModel(data, EntryDirection.Expense, null, SaveDraftAsync);
        dialog.Prefill(doc.Amount, doc.Payee, doc.Note, doc.Date, doc.FileId);
        await _dialogs.ShowAsync(dialog);
        if (dialog.SavedCount > 0) _toasts.Success("Saved — the entry is linked to the invoice (📎)");
    }

    /// <summary>Opens an entry to change it (a transfer opens the transfer dialog; one from Gamble or Stocks its own, locked one).</summary>
    public async Task EditEntryAsync(MoneyEntry entry)
    {
        if (await ReadyAsync() is not { } data) return;
        if (entry.IsLinked)
        {
            await OpenLinkedAsync(entry, data);
            return;
        }
        if (entry.IsTransfer)
        {
            await TransferAsync(entry);
            return;
        }
        var dialog = new EntryDialogViewModel(data, entry.Direction, entry, d => Ledger.UpdateAsync(entry, d));
        var result = await _dialogs.ShowAsync(dialog);
        if (result is "delete") await DeleteEntriesAsync([entry]);
        else if (result is "duplicate") await CopyEntryAsync(entry);
    }

    /// <summary>
    /// An entry from Gamble or Stocks: its amount and date are locked (they're changed there). Picking an account or a category
    /// here is for every result of that site, or every entry of that portfolio, before and after.
    /// </summary>
    private async Task OpenLinkedAsync(MoneyEntry entry, LedgerData data)
    {
        // A bankroll's deposit, withdrawal or bonus (1.4.9): everything about it is set in Spin & Go.
        if (entry.SpinMoveId is int move)
        {
            var bankroll = await Store.RunAsync(db => db.SpinBankrollMoves.IgnoreQueryFilters().Where(m => m.Id == Math.Abs(move)).Select(m => (int?)m.BankrollId).FirstOrDefault());
            _nav.NavigateTo("Gamble", new GambleTarget("Spins", View: "bankroll", BankrollId: bankroll));
            return;
        }
        var settings = await Links.GetSettingsAsync();
        bool gamble = entry.GambleEntryId != null;
        string site = gamble ? data.PayeeName(entry.PayeeId) : "";
        int? portfolioId = null;
        string portfolioName = "";
        string gambleSection = "Overview";
        if (gamble)
            gambleSection = await Store.RunAsync(db => db.GambleEntries.IgnoreQueryFilters().Where(g => g.Id == entry.GambleEntryId).Select(g => (GambleKind?)g.Kind).FirstOrDefault())
                is { } kind ? GambleEntry.KindName(kind) : "Overview";
        else
        {
            var link = await Store.RunAsync(db => db.StockTrades.IgnoreQueryFilters().Where(t => t.Id == entry.StockTradeId)
                .Select(t => new { t.PortfolioId }).FirstOrDefault());
            portfolioId = link?.PortfolioId;
            if (portfolioId is int pid)
                portfolioName = await Store.RunAsync(db => db.StockPortfolios.IgnoreQueryFilters().Where(p => p.Id == pid).ToList().Select(p => p.DisplayName).FirstOrDefault() ?? "");
        }
        int? category = gamble ? settings.GambleCategoryId : settings.StocksCategoryId;
        var dialog = new LinkedEntryDialogViewModel(data, entry, gamble, site, portfolioName, category is > 0 ? category : entry.CategoryId);
        var result = await _dialogs.ShowAsync(dialog);
        if (result is "open")
        {
            if (gamble) _nav.NavigateTo("Gamble", new GambleTarget(gambleSection, entry.GambleEntryId));
            else _nav.NavigateTo("Stocks", new StockTarget("Trades", TradeId: entry.StockTradeId));
            return;
        }
        if (result is not true) return;
        // Tags are this entry's own: only that column is written (the rest belongs to the other tab and may have just moved).
        if (dialog.TagsChanged)
        {
            var tags = string.Join(", ", dialog.Tags.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.CurrentCultureIgnoreCase));
            await Store.RunAsync(db =>
            {
                if (db.MoneyEntries.IgnoreQueryFilters().AsTracking().FirstOrDefault(e => e.Id == entry.Id) is not { } tracked) return;
                tracked.Tags = tags;
                tracked.UpdatedAt = DateTime.Now;
                db.SaveChanges();
            });
            Ledger.NotifyChanged();
        }
        var said = new List<string>();
        if (dialog.AccountChanged && dialog.Account is { } account)
        {
            if (gamble)
            {
                await Links.SetGambleSiteAccountAsync(site, account.Id);
                said.Add(site.Length > 0 ? $"Every result from {site} goes to {account.Name}" : $"Gamble's results without a site go to {account.Name}");
            }
            else if (portfolioId is int pid)
            {
                await Links.SetPortfolioAccountAsync(pid, account.Id);
                said.Add($"Everything from {portfolioName} goes to {account.Name}");
            }
        }
        if (dialog.CategoryChanged && dialog.Category is { } chosen)
        {
            if (gamble) await Links.SetGambleCategoryAsync(chosen.Id);
            else await Links.SetStocksCategoryAsync(chosen.Id);
            said.Add($"filed under {chosen.Name}");
        }
        if (said.Count > 0) _toasts.Success(string.Join(", ", said));
    }

    /// <summary>A new entry with the details of another (dated today).</summary>
    public async Task CopyEntryAsync(MoneyEntry entry)
    {
        if (await ReadyAsync() is not { } data) return;
        if (entry.IsLinked) { _toasts.Info($"This one comes from {entry.LinkedTab} — add the next one there"); return; }
        if (entry.IsTransfer) { await TransferAsync(null, entry.AccountId); return; }
        var copy = new EntryDialogViewModel(data, entry.Direction, entry, SaveDraftAsync, asCopy: true);
        await _dialogs.ShowAsync(copy);
        if (copy.SavedCount > 0) _toasts.Success("Saved");
    }

    public async Task DeleteEntriesAsync(IReadOnlyList<MoneyEntry> entries)
    {
        // Results from Gamble and Stocks are deleted there (they'd come back on the next pass).
        if (entries.FirstOrDefault(e => e.IsLinked) is { } linked)
        {
            _toasts.Info($"Entries from {linked.LinkedTab} are deleted in {linked.LinkedTab}");
            entries = entries.Where(e => !e.IsLinked).ToList();
        }
        if (entries.Count == 0) return;
        var undo = await Ledger.DeleteAsync(entries);
        _toasts.Show(entries.Count == 1 ? "Entry deleted" : $"{entries.Count} entries deleted", ToastKind.Info, "Undo", async () => await undo());
    }

    [RelayCommand]
    private async Task Basket()
    {
        if (await ReadyAsync() is not { } data) return;
        var dialog = new BasketDialogViewModel(data);
        if (await _dialogs.ShowAsync(dialog) is not List<EntryDraft> drafts || drafts.Count == 0) return;
        var saved = await Ledger.AddAsync(drafts);
        _toasts.Show($"Saved {saved.Count} {(saved.Count == 1 ? "entry" : "entries")} · {data.Exact(saved.Sum(e => e.Amount))}", ToastKind.Success, "Undo", async () =>
        {
            await Ledger.DeleteAsync(saved, bin: false);
        });
    }

    [RelayCommand] private Task Transfer() => TransferAsync(null);

    public async Task TransferAsync(MoneyEntry? existing, int? fromId = null)
    {
        if (await ReadyAsync() is not { } data) return;
        if (data.OpenAccounts.Count() < 2 && existing == null)
        {
            _toasts.Info("Moving money needs two accounts — add another in Accounts");
            Show("Accounts");
            return;
        }
        var dialog = new TransferDialogViewModel(data, existing, fromId);
        var result = await _dialogs.ShowAsync(dialog);
        if (result is "delete" && existing != null) { await DeleteEntriesAsync([existing]); return; }
        if (result is not true || dialog.From == null || dialog.To == null || dialog.Amount is not { } amount) return;
        await Ledger.TransferAsync(dialog.Date, amount, dialog.From.Id, dialog.To.Id, dialog.Note, dialog.CountAsSpending, existing);
        if (existing == null) _toasts.Success($"Moved {data.Exact(amount)} from {dialog.From.Name} to {dialog.To.Name}");
    }

    /// <summary>The ledger with at least one account (an entry needs somewhere to come from).</summary>
    public async Task<LedgerData?> ReadyAsync()
    {
        if (Data == null) await ReloadAsync();
        if (Data == null) return null;
        if (!Data.OpenAccounts.Any())
        {
            _toasts.Info("Add an account first — cash, a bank card, savings");
            Show("Accounts");
            await Accounts.AddAccountCommand.ExecuteAsync(null);
            if (Data == null || !Data.OpenAccounts.Any()) return null;
        }
        return Data;
    }

    [RelayCommand]
    private void OpenAccount(AccountTile? tile)
    {
        if (tile == null) return;
        Show("Entries");
        Entries.FilterByAccount(tile.Account.Id);
    }

    public void Dispose()
    {
        _disposed = true;
        _reload.Stop();
        Ledger.Changed -= OnLedgerChanged;
        Bills.Dispose();
    }
}
