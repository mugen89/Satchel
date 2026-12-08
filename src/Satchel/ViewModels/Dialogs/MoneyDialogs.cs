using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Core;
using Satchel.Models;
using Satchel.Services;

namespace Satchel.ViewModels.Dialogs;

/// <summary>A clickable chip: a category, a payee, an amount, a day.</summary>
public sealed partial class ChipItem(string title, object? value, string glyph = "", string color = "", string detail = "") : ObservableObject
{
    public string Title { get; } = title;
    public object? Value { get; } = value;
    public string Glyph { get; } = glyph;
    public string Color { get; } = color;
    public string Detail { get; } = detail;
    public bool HasGlyph => Glyph.Length > 0;
    public bool HasDetail => Detail.Length > 0;
    [ObservableProperty] private bool _isSelected;
}

internal static class MoneyChips
{
    /// <summary>Today, yesterday and the five days before, one click each (entries are often written up a few days later).</summary>
    public static List<ChipItem> Days(DateTime selected)
    {
        var list = new List<ChipItem>();
        for (int i = 0; i < 7; i++)
        {
            var d = DateTime.Today.AddDays(-i);
            var title = i switch { 0 => "Today", 1 => "Yesterday", _ => d.ToString("ddd d", CultureInfo.CurrentCulture) };
            list.Add(new ChipItem(title, d) { IsSelected = d == selected.Date });
        }
        return list;
    }

    public static void Select(IEnumerable<ChipItem> chips, ChipItem? chosen)
    {
        foreach (var c in chips) c.IsSelected = ReferenceEquals(c, chosen);
    }

    public static ChipItem Category(MoneyCategory c) => new(c.Name, c, c.Glyph, c.Color);
}

/// <summary>
/// One entry, quickly: the amount first, then a category chip, a payee with suggestions (its usual category, account and amount
/// fill in), optional item and count, the account and the day. "Save and add another" keeps the day, account and category.
/// </summary>
public sealed partial class EntryDialogViewModel : DialogViewModel
{
    private readonly LedgerData _data;
    private readonly MoneyEntry? _entry;
    private readonly Func<EntryDraft, Task> _save;
    private bool _accountTouched;
    private bool _amountFromItem;
    private bool _quiet;

    public EntryDialogViewModel(LedgerData data, EntryDirection direction, MoneyEntry? entry, Func<EntryDraft, Task> save, bool asCopy = false)
    {
        _data = data;
        _entry = asCopy ? null : entry;
        _save = save;
        IsEdit = _entry != null;
        Accounts = data.OpenAccounts.ToList();
        if (entry?.AccountId is int aid && data.AccountById.TryGetValue(aid, out var acc) && !Accounts.Contains(acc)) Accounts.Add(acc);
        _quiet = true;
        _direction = entry?.Direction ?? direction;
        _date = entry != null && !asCopy ? entry.Date : DateTime.Today;
        _account = entry?.AccountId is int a && data.AccountById.TryGetValue(a, out var ea) ? ea : data.DefaultAccount;
        if (entry != null)
        {
            _amountText = Amounts.Edit(entry.Amount);
            _payee = data.PayeeName(entry.PayeeId);
            _item = entry.ItemName;
            _quantityText = entry.Quantity is > 0 ? entry.Quantity.Value.ToString("0.##", CultureInfo.InvariantCulture) : "";
            _note = entry.Note;
            _tags = entry.Tags;
            _excludeFromTotals = entry.ExcludeFromTotals;
            _isPrivate = entry.IsPrivate;
            _showMore = entry.ItemName.Length > 0 || entry.Tags.Length > 0 || entry.ExcludeFromTotals || entry.ProjectId != null;
            _accountTouched = true;
            _vaultFileId = entry.VaultFileId;
            _projectId = entry.ProjectId ?? 0;
        }
        // 2.0.0: the project it's for (the ones not done, and its own)
        ProjectChoices = [new Choice<int>(0, "No project"), .. data.Projects.Where(p => p.IsOpen || p.Id == entry?.ProjectId).Select(p => new Choice<int>(p.Id, p.Name))];
        DayChips = MoneyChips.Days(_date);
        _quiet = false;
        FillCategories(entry?.CategoryId);
        Suggest();
        if (_vaultFileId != null) _ = LoadDocumentAsync();
    }

    // ----- 2.0.0: the project it's for (its budget counts it) -----

    /// <summary>0: none.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ProjectText), nameof(HasProject))]
    private int _projectId;
    /// <summary>"For Kitchen shelves", under the heading.</summary>
    public string ProjectText => ProjectChoices.FirstOrDefault(c => c.Value == ProjectId && ProjectId != 0) is { } c ? "For " + c.Label : "";
    public bool HasProject => ProjectText.Length > 0;
    public IReadOnlyList<Choice<int>> ProjectChoices { get; }
    public bool HasProjects => ProjectChoices.Count > 1;
    public string MoreText => HasProjects ? "Item, count, tags, project…" : "Item, count, tags…";

    /// <summary>For a project (from its page): it's picked, and shown.</summary>
    public void SelectProject(int id)
    {
        if (ProjectChoices.All(c => c.Value != id)) return;
        ProjectId = id;
        ShowMore = true;
    }

    // ----- a document from the File vault (1.5.0): the invoice or receipt behind it -----

    /// <summary>The vault file this entry points at (null: none).</summary>
    [ObservableProperty] private int? _vaultFileId;
    [ObservableProperty] private string _documentName = "";
    [ObservableProperty] private string _documentDetail = "";
    public bool HasDocument => VaultFileId != null;

    partial void OnVaultFileIdChanged(int? value)
    {
        OnPropertyChanged(nameof(HasDocument));
        _ = LoadDocumentAsync();
    }

    private static FileVault? Vault => App.Services.GetService(typeof(FileVault)) as FileVault;

    private async Task LoadDocumentAsync()
    {
        if (VaultFileId is not int id || Vault is not { } vault) { DocumentName = DocumentDetail = ""; return; }
        var (name, detail, _) = await VaultDocuments.DescribeAsync(vault, id, _data.Currency);
        if (VaultFileId != id) return;
        DocumentName = name;
        DocumentDetail = detail;
    }

    /// <summary>Filled in from an invoice in the File vault ("Record the payment in Money").</summary>
    public void Prefill(decimal? amount, string payee, string note, DateTime date, int fileId)
    {
        if (amount is { } a && a != 0) AmountText = Amounts.Edit(Math.Abs(a));
        if (payee.Length > 0) Payee = payee;
        if (note.Length > 0) Note = note;
        Date = date.Date;
        VaultFileId = fileId;
    }

    /// <summary>Picks a document from the File vault — the invoices first, newest first — or adds a new file to it.</summary>
    [RelayCommand]
    private async Task PickDocument()
    {
        if (Vault is not { } vault || App.Services.GetService(typeof(DialogService)) is not DialogService dialogs) return;
        var (id, problem) = await VaultDocuments.PickAsync(dialogs, vault, _data.Currency, "The invoice, receipt or contract behind this entry. It stays in the vault, encrypted.");
        if (id != null) VaultFileId = id;
        else if (problem != null) Error = problem;
    }

    [RelayCommand] private void RemoveDocument() => VaultFileId = null;

    /// <summary>Opens the document: a temporary copy in its own app (wiped when Satchel locks or closes).</summary>
    [RelayCommand]
    private async Task OpenDocument()
    {
        if (VaultFileId is not int id || Vault is not { } vault) return;
        var file = (await vault.LoadAsync()).FirstOrDefault(f => f.Id == id);
        if (file == null) { Error = "That document isn't in the vault any more (or it's private and hidden)"; return; }
        try { await vault.OpenAsync(file); }
        catch (Exception ex) { Error = "Couldn't open it: " + ex.Message; }
    }

    public bool IsEdit { get; }
    public string Heading => IsEdit ? "Edit entry" : IsIncome ? "Money in" : "Money out";
    public override double DialogWidth => 640;
    public List<MoneyAccount> Accounts { get; }
    public List<ChipItem> DayChips { get; }
    public ObservableCollection<ChipItem> CategoryChips { get; } = [];
    public ObservableCollection<ChipItem> PayeeChips { get; } = [];
    public ObservableCollection<ChipItem> AmountChips { get; } = [];
    public ObservableCollection<ChipItem> ItemChips { get; } = [];
    public string Currency => Amounts.Symbol(_data.Currency);
    public bool IsIncome => Direction == EntryDirection.Income;
    public int SavedCount { get; private set; }
    public bool HasPayeeChips => PayeeChips.Count > 0;
    public bool HasAmountChips => AmountChips.Count > 0;
    public bool HasItemChips => ItemChips.Count > 0;

    /// <summary>Changes after "save and add another", so the amount box takes the focus again.</summary>
    [ObservableProperty] private int _focusTick;

    [ObservableProperty] private EntryDirection _direction;
    [ObservableProperty] private string _amountText = "";
    [ObservableProperty] private ChipItem? _category;
    [ObservableProperty] private string _payee = "";
    [ObservableProperty] private string _item = "";
    [ObservableProperty] private string _quantityText = "";
    [ObservableProperty] private MoneyAccount? _account;
    [ObservableProperty] private DateTime _date;
    [ObservableProperty] private string _note = "";
    [ObservableProperty] private string _tags = "";
    [ObservableProperty] private bool _excludeFromTotals;
    [ObservableProperty] private bool _isPrivate;
    [ObservableProperty] private bool _showMore;
    [ObservableProperty] private string? _error;
    [ObservableProperty] private string _savedText = "";
    [ObservableProperty] private string _guessText = "";
    [ObservableProperty] private string _unitText = "";

    public decimal? Amount => Amounts.Parse(AmountText) is { } v ? Math.Abs(v) : null;
    private decimal Count => Amounts.Parse(QuantityText) is { } q && q > 0 ? q : 1m;

    partial void OnDirectionChanged(EntryDirection value)
    {
        OnPropertyChanged(nameof(IsIncome));
        OnPropertyChanged(nameof(Heading));
        FillCategories(Category?.Value is MoneyCategory c && c.Fits(value) ? c.Id : null);
        Suggest();
    }

    partial void OnAmountTextChanged(string value)
    {
        Error = null;
        if (!_quiet) _amountFromItem = false;
        UpdateUnit();
    }

    partial void OnCategoryChanged(ChipItem? value)
    {
        MoneyChips.Select(CategoryChips, value);
        if (!_quiet) Suggest();
    }

    partial void OnPayeeChanged(string value) { if (!_quiet) Suggest(); }
    partial void OnItemChanged(string value) { if (!_quiet) Suggest(); }
    partial void OnNoteChanged(string value) { if (!_quiet) Guess(); }
    partial void OnAccountChanged(MoneyAccount? value) => _accountTouched = !_quiet;

    partial void OnQuantityTextChanged(string value)
    {
        // A price filled in from the item follows the count.
        if (_amountFromItem && _data.FindItem(Item)?.LastPrice is { } price)
        {
            _quiet = true;
            AmountText = Amounts.Edit(Math.Round(price * Count, 2));
            _quiet = false;
        }
        UpdateUnit();
    }

    partial void OnDateChanged(DateTime value)
    {
        foreach (var d in DayChips) d.IsSelected = d.Value is DateTime day && day == value.Date;
    }

    private void UpdateUnit() => UnitText = Count > 1 && Amount is > 0 ? $"{_data.Exact(Math.Round(Amount.Value / Count, 2))} each" : "";

    public void SelectCategoryById(int? id) => Category = CategoryChips.FirstOrDefault(c => c.Value is MoneyCategory m && m.Id == id) ?? Category;

    public void SelectAccountById(int? id)
    {
        if (id is int i && _data.AccountById.TryGetValue(i, out var a)) { Account = a; _accountTouched = true; }
    }

    private void FillCategories(int? selectedId)
    {
        _quiet = true;
        CategoryChips.Clear();
        foreach (var c in _data.CategoriesFor(Direction)) CategoryChips.Add(MoneyChips.Category(c));
        // A category of the other kind (or archived) that an entry already has stays pickable.
        if (selectedId is int id && CategoryChips.All(c => ((MoneyCategory)c.Value!).Id != id) && _data.CategoryById.TryGetValue(id, out var extra))
            CategoryChips.Add(MoneyChips.Category(extra));
        Category = CategoryChips.FirstOrDefault(c => ((MoneyCategory)c.Value!).Id == selectedId);
        MoneyChips.Select(CategoryChips, Category);
        _quiet = false;
    }

    private void Suggest()
    {
        var categoryId = (Category?.Value as MoneyCategory)?.Id;
        var exact = _data.FindPayee(Payee);
        PayeeChips.Clear();
        foreach (var p in _data.SuggestPayees(Payee, categoryId, 7).Where(p => !ReferenceEquals(p, exact)))
            PayeeChips.Add(new ChipItem(p.Name, p, detail: p.LastAmount is { } last ? _data.Money(last) : ""));
        AmountChips.Clear();
        foreach (var a in _data.SuggestAmounts(exact?.Id, categoryId, Direction))
            AmountChips.Add(new ChipItem(_data.Money(a), a));
        var exactItem = _data.FindItem(Item);
        ItemChips.Clear();
        if (ShowMore || Item.Length > 0)
            foreach (var i in _data.SuggestItems(Item, categoryId, 6).Where(i => !ReferenceEquals(i, exactItem)))
                ItemChips.Add(new ChipItem(i.Name, i, detail: i.LastPrice is { } p ? _data.Money(p) : ""));
        OnPropertyChanged(nameof(HasPayeeChips));
        OnPropertyChanged(nameof(HasAmountChips));
        OnPropertyChanged(nameof(HasItemChips));
        Guess();
    }

    /// <summary>With no category picked, says where the entry will be filed (the item's group, the payee's usual one, a keyword rule).</summary>
    private void Guess()
    {
        if (Category != null) { GuessText = ""; return; }
        var id = _data.FindItem(Item)?.CategoryId ?? _data.FindPayee(Payee)?.DefaultCategoryId ?? _data.GuessCategory($"{Payee} {Item} {Note}", Direction);
        GuessText = id is int c && _data.CategoryById.TryGetValue(c, out var cat) ? $"Will be filed under {cat.Name}" : "";
    }

    partial void OnShowMoreChanged(bool value) => Suggest();

    [RelayCommand] private void SetDirection(string? d) => Direction = d == "in" ? EntryDirection.Income : EntryDirection.Expense;

    [RelayCommand]
    private void PickCategory(ChipItem? chip) => Category = ReferenceEquals(Category, chip) ? null : chip;

    [RelayCommand]
    private void PickPayee(ChipItem? chip)
    {
        if (chip?.Value is not MoneyPayee p) return;
        _quiet = true;
        Payee = p.Name;
        if (Category == null && p.DefaultCategoryId is int cid) Category = CategoryChips.FirstOrDefault(c => ((MoneyCategory)c.Value!).Id == cid);
        if (!_accountTouched && p.DefaultAccountId is int aid && _data.AccountById.TryGetValue(aid, out var a) && !a.IsArchived) Account = a;
        if (Amount == null && p.LastAmount is { } last) AmountText = Amounts.Edit(last);
        _quiet = false;
        Suggest();
    }

    [RelayCommand]
    private void PickAmount(ChipItem? chip)
    {
        if (chip?.Value is decimal d) AmountText = Amounts.Edit(d);
    }

    [RelayCommand]
    private void PickItem(ChipItem? chip)
    {
        if (chip?.Value is not MoneyItem i) return;
        _quiet = true;
        Item = i.Name;
        if (Category == null && i.CategoryId is int cid) Category = CategoryChips.FirstOrDefault(c => ((MoneyCategory)c.Value!).Id == cid);
        if (QuantityText.Length == 0 && i.LastQuantity > 1) QuantityText = i.LastQuantity.ToString("0.##", CultureInfo.InvariantCulture);
        if ((Amount == null || _amountFromItem) && i.LastPrice is { } price)
        {
            AmountText = Amounts.Edit(Math.Round(price * Count, 2));
            _amountFromItem = true;
        }
        _quiet = false;
        Suggest();
        UpdateUnit();
    }

    [RelayCommand]
    private void StepQuantity(string? delta)
    {
        var next = Math.Max(1, Count + (delta == "-1" ? -1 : 1));
        QuantityText = next == 1 ? "" : next.ToString("0.##", CultureInfo.InvariantCulture);
    }

    [RelayCommand]
    private void SetDay(ChipItem? chip)
    {
        if (chip?.Value is DateTime d) Date = d;
    }

    private EntryDraft? Draft()
    {
        if (Amount is not { } amount || amount == 0) { Error = "Enter the amount"; return null; }
        if (Account == null) { Error = "Pick an account"; return null; }
        return new EntryDraft
        {
            Date = Date, Amount = amount, Direction = Direction, Kind = _entry is { Kind: not EntryKind.Transfer } en ? en.Kind : EntryKind.Regular,
            CategoryId = (Category?.Value as MoneyCategory)?.Id, AccountId = Account.Id, PayeeName = Payee.Trim(), ItemName = Item.Trim(),
            Quantity = Count == 1 ? null : (double)Count, Note = Note, Tags = Tags, ExcludeFromTotals = ExcludeFromTotals, IsPrivate = IsPrivate,
            BatchId = _entry?.BatchId ?? "", VaultFileId = VaultFileId, ProjectId = ProjectId
        };
    }

    [RelayCommand]
    private async Task Save()
    {
        if (Draft() is not { } draft) return;
        await _save(draft);
        SavedCount++;
        Close(true);
    }

    [RelayCommand]
    private async Task SaveAndNew()
    {
        if (Draft() is not { } draft) return;
        await _save(draft);
        SavedCount++;
        SavedText = $"Saved {_data.Exact(draft.Amount)}{(draft.PayeeName is { Length: > 0 } p ? " · " + p : draft.ItemName is { Length: > 0 } i ? " · " + i : "")}";
        _quiet = true;
        AmountText = "";
        Payee = "";
        Item = "";
        QuantityText = "";
        Note = "";
        Tags = "";
        VaultFileId = null;
        _quiet = false;
        _amountFromItem = false;
        Suggest();
        FocusTick++;
    }

    [RelayCommand] private void Delete() => Close("delete");
    [RelayCommand] private void Duplicate() => Close("duplicate");
}

/// <summary>A line in the basket.</summary>
public sealed class BasketLine(string item, decimal count, decimal amount, MoneyCategory? category, string? categoryName, string money)
{
    public string Item { get; } = item;
    public decimal Count { get; } = count;
    public decimal Amount { get; } = amount;
    public MoneyCategory? Category { get; } = category;
    public string? CategoryName { get; } = categoryName;
    public string Text => Count == 1 ? Item : $"{Count.ToString("0.##", CultureInfo.CurrentCulture)} × {Item}";
    public string GroupText => Category?.Name ?? (CategoryName is { Length: > 0 } n ? n + " (new)" : "");
    public string Color => Category?.Color ?? "slate";
    public string Glyph => Category?.Glyph ?? Glyphs.Tag;
    public string AmountText { get; } = money;
}

/// <summary>
/// Several things at once (a shopping trip): pick a group, click the things you usually buy there (the last price fills in), or
/// type lines like "2x beer 5.40 #drinks". An optional receipt total adds the part you didn't itemise as one line.
/// </summary>
public sealed partial class BasketDialogViewModel : DialogViewModel
{
    private readonly LedgerData _data;
    private bool _amountFromItem;
    private bool _quiet;

    public BasketDialogViewModel(LedgerData data)
    {
        _data = data;
        Accounts = data.OpenAccounts.ToList();
        _account = data.DefaultAccount;
        _date = DateTime.Today;
        DayChips = MoneyChips.Days(_date);
        foreach (var c in data.CategoriesFor(EntryDirection.Expense)) GroupChips.Add(MoneyChips.Category(c));
        Suggest();
    }

    public override double DialogWidth => 780;
    public override bool CloseOnBackdrop => Lines.Count == 0;
    public List<MoneyAccount> Accounts { get; }
    public List<ChipItem> DayChips { get; }
    public ObservableCollection<ChipItem> GroupChips { get; } = [];
    public ObservableCollection<ChipItem> TopItems { get; } = [];
    public ObservableCollection<ChipItem> ItemChips { get; } = [];
    public ObservableCollection<ChipItem> ShopChips { get; } = [];
    public ObservableCollection<BasketLine> Lines { get; } = [];
    public string Currency => Amounts.Symbol(_data.Currency);
    public bool HasLines => Lines.Count > 0;
    public bool HasTopItems => TopItems.Count > 0;
    public bool HasItemChips => ItemChips.Count > 0;
    public bool HasShopChips => ShopChips.Count > 0;
    public bool IsTyping => Mode == "type";
    public string TotalText => _data.Exact(Lines.Sum(l => l.Amount) + Remainder);
    public string SaveText => Lines.Count == 0 ? "Save" : $"Save {Lines.Count + (Remainder > 0 ? 1 : 0)} entries";

    /// <summary>Changes when a line is added, so the item box takes the focus again.</summary>
    [ObservableProperty] private int _focusTick;

    [ObservableProperty] private string _mode = "pick";
    [ObservableProperty] private ChipItem? _group;
    [ObservableProperty] private string _item = "";
    [ObservableProperty] private string _countText = "1";
    [ObservableProperty] private string _amountText = "";
    [ObservableProperty] private string _line = "";
    [ObservableProperty] private string _preview = "";
    [ObservableProperty] private string _shop = "";
    [ObservableProperty] private MoneyAccount? _account;
    [ObservableProperty] private DateTime _date;
    [ObservableProperty] private string _receiptText = "";
    [ObservableProperty] private string _remainderText = "";
    [ObservableProperty] private string? _error;
    [ObservableProperty] private string _unitText = "";

    private decimal Count => Amounts.Parse(CountText) is { } c && c > 0 ? c : 1m;
    private decimal? Amount => Amounts.Parse(AmountText) is { } v ? Math.Abs(v) : null;

    /// <summary>The part of a receipt's total that isn't itemised.</summary>
    private decimal Remainder => Amounts.Parse(ReceiptText) is { } total && total > Lines.Sum(l => l.Amount) ? Math.Round(total - Lines.Sum(l => l.Amount), 2) : 0;

    partial void OnModeChanged(string value) => OnPropertyChanged(nameof(IsTyping));
    partial void OnGroupChanged(ChipItem? value) { MoneyChips.Select(GroupChips, value); Suggest(); }
    partial void OnItemChanged(string value) { if (!_quiet) Suggest(); }
    partial void OnShopChanged(string value) { if (!_quiet) SuggestShops(); }
    partial void OnAmountTextChanged(string value) { Error = null; if (!_quiet) _amountFromItem = false; UpdateUnit(); }
    partial void OnDateChanged(DateTime value) { foreach (var d in DayChips) d.IsSelected = d.Value is DateTime day && day == value.Date; }
    partial void OnReceiptTextChanged(string value) => Totals();

    partial void OnCountTextChanged(string value)
    {
        if (_amountFromItem && _data.FindItem(Item)?.LastPrice is { } price)
        {
            _quiet = true;
            AmountText = Amounts.Edit(Math.Round(price * Count, 2));
            _quiet = false;
        }
        UpdateUnit();
    }

    partial void OnLineChanged(string value)
    {
        var parsed = QuickLine.Parse(value);
        Preview = parsed.IsUsable ? parsed.Describe(_data.Exact) + (parsed.Amount == null && _data.FindItem(parsed.ItemName)?.LastPrice is { } p ? $"  (last time {_data.Money(p)} each)" : "") : "";
    }

    private void UpdateUnit() => UnitText = Count > 1 && Amount is > 0 ? $"{_data.Exact(Math.Round(Amount.Value / Count, 2))} each" : "";

    private void Suggest()
    {
        var groupId = (Group?.Value as MoneyCategory)?.Id;
        TopItems.Clear();
        foreach (var i in _data.TopItems(groupId, 14)) TopItems.Add(new ChipItem(i.Name, i, detail: i.LastPrice is { } p ? _data.Money(p) : ""));
        ItemChips.Clear();
        if (Item.Trim().Length > 0)
        {
            var exact = _data.FindItem(Item);
            foreach (var i in _data.SuggestItems(Item, groupId, 6).Where(i => !ReferenceEquals(i, exact))) ItemChips.Add(new ChipItem(i.Name, i, detail: i.LastPrice is { } p ? _data.Money(p) : ""));
        }
        OnPropertyChanged(nameof(HasTopItems));
        OnPropertyChanged(nameof(HasItemChips));
        SuggestShops();
    }

    private void SuggestShops()
    {
        var exact = _data.FindPayee(Shop);
        ShopChips.Clear();
        foreach (var p in _data.SuggestPayees(Shop, (Group?.Value as MoneyCategory)?.Id, 6).Where(p => !ReferenceEquals(p, exact))) ShopChips.Add(new ChipItem(p.Name, p));
        OnPropertyChanged(nameof(HasShopChips));
    }

    [RelayCommand] private void SetMode(string? mode) => Mode = mode ?? "pick";
    [RelayCommand] private void PickGroup(ChipItem? chip) => Group = ReferenceEquals(Group, chip) ? null : chip;

    [RelayCommand]
    private void PickShop(ChipItem? chip)
    {
        if (chip?.Value is not MoneyPayee p) return;
        _quiet = true;
        Shop = p.Name;
        _quiet = false;
        if (p.DefaultAccountId is int a && _data.AccountById.TryGetValue(a, out var acc) && !acc.IsArchived) Account = acc;
        if (Group == null && p.DefaultCategoryId is int c) Group = GroupChips.FirstOrDefault(g => ((MoneyCategory)g.Value!).Id == c);
        SuggestShops();
    }

    /// <summary>A known item: fills its name and price (× the count).</summary>
    [RelayCommand]
    private void PickItem(ChipItem? chip)
    {
        if (chip?.Value is not MoneyItem i) return;
        _quiet = true;
        Item = i.Name;
        if (i.LastPrice is { } price)
        {
            AmountText = Amounts.Edit(Math.Round(price * Count, 2));
            _amountFromItem = true;
        }
        _quiet = false;
        Suggest();
        UpdateUnit();
    }

    /// <summary>One click on a usual item adds it straight to the basket at its last price.</summary>
    [RelayCommand]
    private void QuickAdd(ChipItem? chip)
    {
        if (chip?.Value is not MoneyItem i) return;
        if (i.LastPrice is not { } price) { PickItem(chip); return; }
        var category = i.CategoryId is int c && _data.CategoryById.TryGetValue(c, out var cat) ? cat : Group?.Value as MoneyCategory;
        AddLine(new BasketLine(i.Name, 1, price, category, null, _data.Exact(price)));
    }

    [RelayCommand]
    private void StepCount(string? delta) => CountText = Math.Max(1, Count + (delta == "-1" ? -1 : 1)).ToString("0.##", CultureInfo.InvariantCulture);

    [RelayCommand]
    private void Add()
    {
        if (Item.Trim().Length == 0 && Amount == null) return;
        if (Amount is not { } amount || amount == 0) { Error = "How much was it?"; return; }
        var known = _data.FindItem(Item);
        var category = Group?.Value as MoneyCategory ?? (known?.CategoryId is int c && _data.CategoryById.TryGetValue(c, out var cat) ? cat : null);
        AddLine(new BasketLine(Item.Trim().Length > 0 ? Item.Trim() : category?.Name ?? "Item", Count, amount, category, null, _data.Exact(amount)));
        _quiet = true;
        Item = "";
        AmountText = "";
        CountText = "1";
        _quiet = false;
        _amountFromItem = false;
        Suggest();
    }

    /// <summary>A typed line: "#group" picks (or makes) the group; without a price, the item's last price is used.</summary>
    [RelayCommand]
    private void AddTyped()
    {
        var parsed = QuickLine.Parse(Line);
        if (!parsed.IsUsable) return;
        var known = _data.FindItem(parsed.ItemName);
        var amount = parsed.Amount ?? (known?.LastPrice is { } p ? Math.Round(p * parsed.Quantity, 2) : null);
        if (amount is not > 0) { Error = "Add the price at the end of the line, e.g. “chips 1.85”"; return; }
        MoneyCategory? category = null;
        string? newGroup = null;
        if (parsed.Group is { Length: > 0 } g)
        {
            category = _data.FindCategory(g);
            if (category == null) newGroup = g;
        }
        category ??= newGroup == null ? (known?.CategoryId is int c && _data.CategoryById.TryGetValue(c, out var kc) ? kc : Group?.Value as MoneyCategory) : null;
        var name = parsed.ItemName ?? category?.Name ?? newGroup ?? "Item";
        AddLine(new BasketLine(name, parsed.Quantity, amount.Value, category, newGroup, _data.Exact(amount.Value)));
        Line = "";
    }

    private void AddLine(BasketLine line)
    {
        Lines.Add(line);
        Error = null;
        // a line from the list is in the basket now: its chip goes
        if (ListChips.FirstOrDefault(c => string.Equals(c.Title, line.Item, StringComparison.CurrentCultureIgnoreCase)) is { } done)
        {
            ListChips.Remove(done);
            OnPropertyChanged(nameof(HasListChips));
        }
        Totals();
        FocusTick++;
    }

    // ----- 2.0.0 Meals: the week's shopping list, to put prices to -----

    /// <summary>The lines of a shopping list (from Meals): a click puts one in the basket.</summary>
    public ObservableCollection<ChipItem> ListChips { get; } = [];
    public bool HasListChips => ListChips.Count > 0;
    [ObservableProperty] private string _listTitle = "";
    /// <summary>Changes when a list line waits for its price, so the amount box takes the focus.</summary>
    [ObservableProperty] private int _amountFocusTick;

    /// <summary>
    /// Fills the basket from a shopping list: the group it goes under (Groceries), and the list's lines to click. A line that's
    /// a thing you bought before (and its last price) goes straight in; any other fills the boxes, for its price.
    /// </summary>
    public void FromList(string title, IEnumerable<(string Name, MoneyItem? Known)> lines, MoneyCategory? group)
    {
        ListTitle = title;
        if (group != null) Group = GroupChips.FirstOrDefault(g => (g.Value as MoneyCategory)?.Id == group.Id);
        ListChips.Clear();
        foreach (var (name, known) in lines)
        {
            var title1 = known?.Name ?? name;
            if (ListChips.Any(c => string.Equals(c.Title, title1, StringComparison.CurrentCultureIgnoreCase))) continue;
            ListChips.Add(new ChipItem(title1, known ?? (object)title1, detail: known?.LastPrice is { } p ? _data.Money(p) : ""));
        }
        OnPropertyChanged(nameof(HasListChips));
    }

    [RelayCommand]
    private void PickListItem(ChipItem? chip)
    {
        if (chip == null) return;
        if (chip.Value is MoneyItem { LastPrice: not null } known)
        {
            QuickAdd(chip);
            return;
        }
        if (chip.Value is MoneyItem) PickItem(chip);
        else
        {
            _quiet = true;
            Item = chip.Title;
            AmountText = "";
            CountText = "1";
            _quiet = false;
            _amountFromItem = false;
            Suggest();
        }
        AmountFocusTick++;
    }

    [RelayCommand]
    private void RemoveLine(BasketLine? line)
    {
        if (line == null) return;
        Lines.Remove(line);
        Totals();
    }

    private void Totals()
    {
        var r = Remainder;
        var total = Amounts.Parse(ReceiptText);
        RemainderText = r > 0 ? $"{_data.Exact(r)} not itemised — saved as one “Other items” line"
            : total is { } t && t > 0 && t < Lines.Sum(l => l.Amount) ? $"The items add up to {_data.Exact(Lines.Sum(l => l.Amount) - t)} more than the receipt" : "";
        OnPropertyChanged(nameof(HasLines));
        OnPropertyChanged(nameof(TotalText));
        OnPropertyChanged(nameof(SaveText));
    }

    [RelayCommand]
    private void SetDay(ChipItem? chip)
    {
        if (chip?.Value is DateTime d) Date = d;
    }

    [RelayCommand]
    private void Save()
    {
        // Whatever is still in the boxes counts too.
        if (Mode == "pick" && (Item.Trim().Length > 0 || Amount != null)) Add();
        if (Mode == "type" && Line.Trim().Length > 0) AddTyped();
        if (Error != null) return;
        if (Lines.Count == 0 && Remainder == 0) { Error = "The basket is empty"; return; }
        if (Account == null) { Error = "Pick an account"; return; }
        var batch = Guid.NewGuid().ToString("N")[..12];
        var drafts = Lines.Select(l => new EntryDraft
        {
            Date = Date, Amount = l.Amount, Direction = EntryDirection.Expense, CategoryId = l.Category?.Id, CategoryName = l.CategoryName, AccountId = Account.Id,
            PayeeName = Shop.Trim(), ItemName = l.Item, Quantity = l.Count == 1 ? null : (double)l.Count, BatchId = batch
        }).ToList();
        if (Remainder > 0)
            drafts.Add(new EntryDraft
            {
                Date = Date, Amount = Remainder, Direction = EntryDirection.Expense, AccountId = Account.Id, PayeeName = Shop.Trim(), BatchId = batch,
                CategoryId = (Group?.Value as MoneyCategory)?.Id ?? Lines.Select(l => l.Category?.Id).FirstOrDefault(id => id != null), Note = "Other items"
            });
        Close(drafts);
    }
}

/// <summary>Money moved between two of your accounts (a cash withdrawal, savings): not spending unless you say so.</summary>
public sealed partial class TransferDialogViewModel : DialogViewModel
{
    private readonly LedgerData _data;
    private readonly Dictionary<int, decimal> _balances;

    public TransferDialogViewModel(LedgerData data, MoneyEntry? existing, int? fromId)
    {
        _data = data;
        _balances = data.Balances();
        IsEdit = existing != null;
        Accounts = data.OpenAccounts.ToList();
        foreach (var id in new[] { existing?.AccountId, existing?.TransferAccountId })
            if (id is int i && data.AccountById.TryGetValue(i, out var a) && !Accounts.Contains(a)) Accounts.Add(a);
        _from = Accounts.FirstOrDefault(a => a.Id == (existing?.AccountId ?? fromId)) ?? Accounts.FirstOrDefault(a => a.Type == MoneyAccountType.Checking) ?? Accounts.FirstOrDefault();
        _to = Accounts.FirstOrDefault(a => a.Id == existing?.TransferAccountId) ?? Accounts.FirstOrDefault(a => a != _from && a.Type == MoneyAccountType.Cash) ?? Accounts.FirstOrDefault(a => a != _from);
        _date = existing?.Date ?? DateTime.Today;
        _amountText = existing != null ? Amounts.Edit(existing.Amount) : "";
        _note = existing?.Note ?? "";
        _countAsSpending = existing != null && !existing.ExcludeFromTotals;
        DayChips = MoneyChips.Days(_date);
    }

    public bool IsEdit { get; }
    public List<MoneyAccount> Accounts { get; }
    public List<ChipItem> DayChips { get; }
    public string Currency => Amounts.Symbol(_data.Currency);
    public string FromBalance => From == null ? "" : $"{_data.Exact(_balances.GetValueOrDefault(From.Id))} there now";
    public string ToBalance => To == null ? "" : $"{_data.Exact(_balances.GetValueOrDefault(To.Id))} there now";

    [ObservableProperty] private MoneyAccount? _from;
    [ObservableProperty] private MoneyAccount? _to;
    [ObservableProperty] private string _amountText;
    [ObservableProperty] private DateTime _date;
    [ObservableProperty] private string _note;
    [ObservableProperty] private bool _countAsSpending;
    [ObservableProperty] private string? _error;

    public decimal? Amount => Amounts.Parse(AmountText) is { } v ? Math.Abs(v) : null;

    partial void OnFromChanged(MoneyAccount? value) { Error = null; OnPropertyChanged(nameof(FromBalance)); }
    partial void OnToChanged(MoneyAccount? value) { Error = null; OnPropertyChanged(nameof(ToBalance)); }
    partial void OnAmountTextChanged(string value) => Error = null;
    partial void OnDateChanged(DateTime value) { foreach (var d in DayChips) d.IsSelected = d.Value is DateTime day && day == value.Date; }

    [RelayCommand] private void Swap() => (From, To) = (To, From);

    [RelayCommand]
    private void SetDay(ChipItem? chip)
    {
        if (chip?.Value is DateTime d) Date = d;
    }

    [RelayCommand]
    private void Save()
    {
        if (From == null || To == null || From == To) { Error = "Pick two different accounts"; return; }
        if (Amount is not > 0) { Error = "Enter the amount to move"; return; }
        Close(true);
    }

    [RelayCommand] private void Delete() => Close("delete");
}

/// <summary>A new account or changes to one: its kind, colour, opening balance, credit limit and the Vault entry with its details.</summary>
public sealed partial class AccountDialogViewModel : DialogViewModel
{
    public AccountDialogViewModel(MoneyAccount? account, List<VaultProfile> vault, LedgerData? data)
    {
        IsEdit = account != null;
        _name = account?.Name ?? "";
        _type = account?.Type ?? MoneyAccountType.Checking;
        _color = account?.Color ?? Palettes.Tags[(data?.Accounts.Count ?? 0) % 10].Key;
        _openingText = account != null ? Amounts.Edit(account.Opening) : "";
        _openingDate = account?.OpeningDate ?? DateTime.Today;
        _creditLimitText = Amounts.Edit(account?.CreditLimit);
        _floorText = Amounts.Edit(account?.Floor);
        _isDefault = account?.IsDefault ?? data?.OpenAccounts.Any() != true;
        _excludeFromTotals = account?.ExcludeFromTotals ?? false;
        _note = account?.Note ?? "";
        _isPrivate = account?.IsPrivate ?? false;
        VaultChoices = [new Choice<int>(0, "None")];
        foreach (var p in vault) VaultChoices.Add(new Choice<int>(p.Id, p.Name, p.Icon));
        _vaultProfileId = account?.VaultProfileId ?? 0;
        if (account != null && data != null) BalanceText = $"Balance now: {data.Exact(data.Balance(account))}";
        Currency = Amounts.Symbol(data?.Currency ?? "EUR");
    }

    public bool IsEdit { get; }
    public string Heading => IsEdit ? "Edit account" : "New account";
    public override double DialogWidth => 540;
    public string BalanceText { get; } = "";
    public string Currency { get; }
    public List<Choice<int>> VaultChoices { get; }
    public IReadOnlyList<ColorOption> Colors => Palettes.Tags;
    public bool IsCredit => Type == MoneyAccountType.CreditCard;
    /// <summary>2.0.0 (43): under "Warn me below".</summary>
    public string FloorHint => "Upcoming bills and the bell warn when a payment would take it below this — empty: "
                               + (IsCredit ? "past its credit limit." : "below zero.");

    public static IReadOnlyList<Choice<MoneyAccountType>> Types { get; } =
        Enum.GetValues<MoneyAccountType>().Select(t => new Choice<MoneyAccountType>(t, MoneyAccount.TypeName(t), MoneyAccount.TypeGlyph(t))).ToList();

    [ObservableProperty][NotifyCanExecuteChangedFor(nameof(SaveCommand))] private string _name;
    [ObservableProperty] private MoneyAccountType _type;
    [ObservableProperty] private string _color;
    [ObservableProperty] private string _openingText;
    [ObservableProperty] private DateTime _openingDate;
    [ObservableProperty] private string _creditLimitText;
    [ObservableProperty] private string _floorText;
    [ObservableProperty] private bool _isDefault;
    [ObservableProperty] private bool _excludeFromTotals;
    [ObservableProperty] private string _note;
    [ObservableProperty] private int _vaultProfileId;
    [ObservableProperty] private bool _isPrivate;

    partial void OnTypeChanged(MoneyAccountType value)
    {
        OnPropertyChanged(nameof(IsCredit));
        OnPropertyChanged(nameof(FloorHint));
    }

    [RelayCommand] private void SetType(MoneyAccountType t) => Type = t;
    [RelayCommand] private void SetColor(string? c) { if (c != null) Color = c; }

    private bool CanSave => !string.IsNullOrWhiteSpace(Name);
    [RelayCommand(CanExecute = nameof(CanSave))] private void Save() => Close(true);
    [RelayCommand] private void Archive() => Close("archive");
    [RelayCommand] private void Delete() => Close("delete");

    public void ApplyTo(MoneyAccount a)
    {
        a.Name = Name.Trim();
        a.Type = Type;
        a.Color = Color;
        a.Icon = "";
        a.Opening = Amounts.Parse(OpeningText) ?? 0;
        a.OpeningDate = OpeningDate.Date;
        a.CreditLimit = IsCredit ? Amounts.Parse(CreditLimitText) : null;
        a.Floor = Amounts.Parse(FloorText);
        a.IsDefault = IsDefault;
        a.ExcludeFromTotals = ExcludeFromTotals;
        a.Note = Note.Trim();
        a.VaultProfileId = VaultProfileId == 0 ? null : VaultProfileId;
        a.IsPrivate = IsPrivate;
    }
}

/// <summary>A ledger category: name, money out / in / both, icon and colour.</summary>
public sealed partial class LedgerCategoryDialogViewModel : DialogViewModel
{
    private readonly Func<string, string?> _validate;

    public LedgerCategoryDialogViewModel(MoneyCategory? category, Func<string, string?> validate)
    {
        _validate = validate;
        IsEdit = category != null;
        _name = category?.Name ?? "";
        _kind = category?.Kind ?? LedgerCategoryKind.Expense;
        _icon = category?.Icon is { Length: > 0 } i ? i : Glyphs.Tag;
        _color = category?.Color ?? "teal";
    }

    public bool IsEdit { get; }
    public string Heading => IsEdit ? "Edit category" : "New category";
    public override double DialogWidth => 520;
    public IReadOnlyList<ColorOption> Colors => Palettes.Tags;

    public static IReadOnlyList<Choice<LedgerCategoryKind>> Kinds { get; } =
        [new(LedgerCategoryKind.Expense, "Money out"), new(LedgerCategoryKind.Income, "Money in"), new(LedgerCategoryKind.Both, "Both")];

    public static IReadOnlyList<string> Icons { get; } =
    [
        Glyphs.Cart, Glyphs.Coffee, Glyphs.Shop, Glyphs.Box, Glyphs.Bus, Glyphs.Train, Glyphs.Car, Glyphs.Airplane, Glyphs.Home, Glyphs.Lightning,
        Glyphs.Drop, Glyphs.Flame, Glyphs.Wifi, Glyphs.Phone, Glyphs.Health, Glyphs.Heart, Glyphs.Charity, Glyphs.Education, Glyphs.Book, Glyphs.Game,
        Glyphs.Music, Glyphs.Video, Glyphs.Repeat, Glyphs.Shield, Glyphs.Calculator, Glyphs.Work, Glyphs.Laptop, Glyphs.Market, Glyphs.Bank, Glyphs.Card,
        Glyphs.Cash, Glyphs.People, Glyphs.Star, Glyphs.Flag, Glyphs.Undo, Glyphs.Tag
    ];

    [ObservableProperty][NotifyCanExecuteChangedFor(nameof(SaveCommand))] private string _name;
    [ObservableProperty] private LedgerCategoryKind _kind;
    [ObservableProperty] private string _icon;
    [ObservableProperty] private string _color;
    [ObservableProperty] private string? _error;

    partial void OnNameChanged(string value) => Error = null;

    [RelayCommand] private void SetIcon(string? i) => Icon = i ?? Glyphs.Tag;
    [RelayCommand] private void SetColor(string? c) { if (c != null) Color = c; }
    [RelayCommand] private void SetKind(LedgerCategoryKind k) => Kind = k;

    private bool CanSave => !string.IsNullOrWhiteSpace(Name);

    [RelayCommand(CanExecute = nameof(CanSave))]
    private void Save()
    {
        if (_validate(Name.Trim()) is { } problem) { Error = problem; return; }
        Close(true);
    }

    [RelayCommand] private void Archive() => Close("archive");
    [RelayCommand] private void Delete() => Close("delete");
}

/// <summary>A monthly budget for a category (or for all spending).</summary>
public sealed partial class BudgetDialogViewModel : DialogViewModel
{
    private readonly LedgerData _data;

    public BudgetDialogViewModel(LedgerData data, MoneyBudget? budget)
    {
        _data = data;
        IsEdit = budget is { Id: > 0 };
        Choices = [new Choice<int>(0, "All spending", Glyphs.PieChart)];
        foreach (var c in data.CategoriesFor(EntryDirection.Expense)) Choices.Add(new Choice<int>(c.Id, c.Name, c.Glyph));
        _categoryChoice = budget?.CategoryId ?? (Choices.Count > 1 ? Choices[1].Value : 0);
        _amountText = budget != null ? Amounts.Edit(budget.Amount) : "";
        _rollsOver = budget?.RollsOver ?? false;
        Currency = Amounts.Symbol(data.Currency);
        UpdateHint();
    }

    public bool IsEdit { get; }
    public string Heading => IsEdit ? "Edit budget" : "New budget";
    public string Currency { get; }
    public List<Choice<int>> Choices { get; }
    public int? CategoryId => CategoryChoice == 0 ? null : CategoryChoice;
    public decimal? Amount => Amounts.Parse(AmountText) is { } v && v > 0 ? v : null;

    [ObservableProperty] private int _categoryChoice;
    [ObservableProperty] private string _amountText;
    [ObservableProperty] private bool _rollsOver;
    [ObservableProperty] private string _hint = "";
    [ObservableProperty] private string? _error;

    partial void OnCategoryChoiceChanged(int value) => UpdateHint();
    partial void OnAmountTextChanged(string value) => Error = null;

    /// <summary>What the category has cost in each of the last three months, to set a realistic cap.</summary>
    private void UpdateHint()
    {
        var start = _data.MonthStart(DateTime.Today);
        var months = Enumerable.Range(1, 3).Select(i => start.AddMonths(-i)).ToList();
        var costs = months.Select(m => CategoryId == null ? _data.Flow(m, m.AddMonths(1).AddDays(-1)).Out : _data.Cost(CategoryId, m, m.AddMonths(1).AddDays(-1))).ToList();
        Hint = costs.All(c => c == 0) ? "No spending here in the last three months." : $"The last three months: {string.Join(", ", costs.Select((c, i) => $"{_data.MonthShort(months[i])} {_data.Money(c)}"))}";
    }

    [RelayCommand]
    private void Save()
    {
        if (Amount == null) { Error = "Enter the monthly amount"; return; }
        Close(true);
    }

    [RelayCommand] private void Delete() => Close("delete");
}

/// <summary>A savings goal.</summary>
public sealed partial class GoalDialogViewModel : DialogViewModel
{
    private readonly LedgerData _data;

    public GoalDialogViewModel(LedgerData data, MoneyGoal? goal)
    {
        _data = data;
        IsEdit = goal != null;
        _name = goal?.Name ?? "";
        _targetText = goal != null ? Amounts.Edit(goal.Target) : "";
        _savedText = goal != null && goal.Saved != 0 ? Amounts.Edit(goal.Saved) : "";
        _targetDate = goal?.TargetDate;
        _url = goal?.Url ?? "";
        _note = goal?.Note ?? "";
        _color = goal?.Color ?? Palettes.Tags[data.Goals.Count % 10].Key;
        _icon = goal?.Icon is { Length: > 0 } i ? i : Glyphs.Flag;
        Currency = Amounts.Symbol(data.Currency);
        UpdateHint();
    }

    public bool IsEdit { get; }
    public string Heading => IsEdit ? "Edit goal" : "New goal";
    public override double DialogWidth => 540;
    public string Currency { get; }
    public IReadOnlyList<ColorOption> Colors => Palettes.Tags;
    public static IReadOnlyList<string> Icons { get; } =
        [Glyphs.Flag, Glyphs.Star, Glyphs.Airplane, Glyphs.Car, Glyphs.Home, Glyphs.Laptop, Glyphs.Phone, Glyphs.Game, Glyphs.Camera, Glyphs.Music, Glyphs.Education, Glyphs.Heart, Glyphs.Shield, Glyphs.Shop];

    [ObservableProperty][NotifyCanExecuteChangedFor(nameof(SaveCommand))] private string _name;
    [ObservableProperty] private string _targetText;
    [ObservableProperty] private string _savedText;
    [ObservableProperty] private DateTime? _targetDate;
    [ObservableProperty] private string _url;
    [ObservableProperty] private string _note;
    [ObservableProperty] private string _color;
    [ObservableProperty] private string _icon;
    [ObservableProperty] private string _hint = "";

    partial void OnTargetTextChanged(string value) => UpdateHint();
    partial void OnSavedTextChanged(string value) => UpdateHint();
    partial void OnTargetDateChanged(DateTime? value) => UpdateHint();

    private void UpdateHint()
    {
        var g = new MoneyGoal { Target = Amounts.Parse(TargetText) ?? 0, Saved = Amounts.Parse(SavedText) ?? 0, TargetDate = TargetDate };
        Hint = g.Target <= 0 ? "" : g.MonthlyNeeded is { } m ? $"{_data.Money(m)} a month gets you there by {Format.Date(TargetDate!.Value)}" : g.Remaining > 0 ? $"{_data.Money(g.Remaining)} to go" : "Already saved up";
    }

    [RelayCommand] private void SetIcon(string? i) => Icon = i ?? Glyphs.Flag;
    [RelayCommand] private void SetColor(string? c) { if (c != null) Color = c; }

    private bool CanSave => !string.IsNullOrWhiteSpace(Name);
    [RelayCommand(CanExecute = nameof(CanSave))] private void Save() => Close(true);
    [RelayCommand] private void Delete() => Close("delete");

    public void ApplyTo(MoneyGoal g)
    {
        g.Name = Name.Trim();
        g.Target = Amounts.Parse(TargetText) is { } t ? Math.Abs(t) : 0;
        g.Saved = Amounts.Parse(SavedText) is { } s ? Math.Max(0, s) : 0;
        g.TargetDate = TargetDate?.Date;
        g.Url = Url.Trim();
        g.Note = Note.Trim();
        g.Color = Color;
        g.Icon = Icon;
    }
}

/// <summary>A goal was bought: record what it cost in the ledger (or not).</summary>
public sealed partial class GoalBoughtDialogViewModel : DialogViewModel
{
    public GoalBoughtDialogViewModel(LedgerData data, MoneyGoal goal)
    {
        Name = goal.Name;
        Accounts = data.OpenAccounts.ToList();
        _account = data.DefaultAccount;
        Categories = data.CategoriesFor(EntryDirection.Expense).ToList();
        _category = goal.CategoryId is int id ? Categories.FirstOrDefault(c => c.Id == id) : data.FindCategory("Shopping") ?? Categories.FirstOrDefault();
        _amountText = Amounts.Edit(goal.Target > 0 ? goal.Target : goal.Saved);
        Currency = Amounts.Symbol(data.Currency);
    }

    public string Name { get; }
    public string Currency { get; }
    public List<MoneyAccount> Accounts { get; }
    public List<MoneyCategory> Categories { get; }
    public decimal? Amount => Amounts.Parse(AmountText) is { } v ? Math.Abs(v) : null;

    [ObservableProperty] private bool _record = true;
    [ObservableProperty] private string _amountText;
    [ObservableProperty] private DateTime _date = DateTime.Today;
    [ObservableProperty] private MoneyAccount? _account;
    [ObservableProperty] private MoneyCategory? _category;

    [RelayCommand] private void Save() => Close(true);
}

/// <summary>A loan (or money lent out): its terms, where the money landed and where repayments come from.</summary>
public sealed partial class LoanDialogViewModel : DialogViewModel
{
    private readonly LedgerData _data;

    public LoanDialogViewModel(LedgerData data, MoneyLoan? loan)
    {
        _data = data;
        IsEdit = loan != null;
        _name = loan?.Name ?? "";
        _lender = loan?.Lender ?? "";
        _isLentOut = loan?.IsLentOut ?? false;
        _principalText = loan != null ? Amounts.Edit(loan.Principal) : "";
        _rateText = loan != null ? loan.Rate.ToString("0.##", CultureInfo.InvariantCulture) : "";
        _termText = (loan?.TermMonths ?? 12).ToString(CultureInfo.InvariantCulture);
        _startDate = loan?.StartDate ?? DateTime.Today;
        _paymentDay = loan?.PaymentDay ?? Math.Min(28, DateTime.Today.Day);
        _paymentText = Amounts.Edit(loan?.Payment);
        _repaidText = loan != null && loan.RepaidBefore > 0 ? Amounts.Edit(loan.RepaidBefore) : "";
        _color = loan?.Color ?? "slate";
        _remindDays = loan?.RemindDays ?? 3;
        _vaultFileId = loan?.VaultFileId;
        if (_vaultFileId != null) _ = LoadDocumentAsync();
        AccountChoices = [new Choice<int>(0, "Don't record it")];
        foreach (var a in data.OpenAccounts) AccountChoices.Add(new Choice<int>(a.Id, a.Name, a.Glyph));
        RepayChoices = data.OpenAccounts.Select(a => new Choice<int>(a.Id, a.Name, a.Glyph)).ToList();
        CategoryChoices = [new Choice<int>(0, "None")];
        foreach (var c in data.OpenCategories) CategoryChoices.Add(new Choice<int>(c.Id, c.Name, c.Glyph));
        _payoutAccount = loan == null ? data.DefaultAccount?.Id ?? 0 : loan.PayoutAccountId ?? 0;
        _repayAccount = loan?.AccountId ?? data.DefaultAccount?.Id ?? 0;
        _categoryChoice = loan?.CategoryId ?? data.FindCategory("Loan payments")?.Id ?? data.FindCategory("Taxes & fees")?.Id ?? 0;
        Currency = Amounts.Symbol(data.Currency);
        Recalc();
    }

    public bool IsEdit { get; }
    public string Heading => IsEdit ? "Edit loan" : "New loan";
    public override double DialogWidth => 600;
    public string Currency { get; }
    public List<Choice<int>> AccountChoices { get; }
    public List<Choice<int>> RepayChoices { get; }
    public List<Choice<int>> CategoryChoices { get; }
    public static IReadOnlyList<int> Days { get; } = Enumerable.Range(1, 28).ToList();
    public static IReadOnlyList<Choice<int>> RemindChoices { get; } =
        [new(0, "Never"), new(1, "A day before"), new(3, "3 days before"), new(7, "A week before")];
    [ObservableProperty] private int _remindDays;
    public string PayoutLabel => IsLentOut ? "The money left from" : "The money was paid into";
    public string RepayLabel => IsLentOut ? "Repayments arrive in" : "Repayments are paid from";
    public string LenderLabel => IsLentOut ? "Lent to" : "Lender";

    [ObservableProperty][NotifyCanExecuteChangedFor(nameof(SaveCommand))] private string _name;
    [ObservableProperty] private string _lender;
    [ObservableProperty] private bool _isLentOut;
    [ObservableProperty] private string _principalText;
    [ObservableProperty] private string _rateText;
    [ObservableProperty] private string _termText;
    [ObservableProperty] private DateTime _startDate;
    [ObservableProperty] private int _paymentDay;
    [ObservableProperty] private string _paymentText;
    [ObservableProperty] private string _repaidText;
    [ObservableProperty] private int _payoutAccount;
    [ObservableProperty] private int _repayAccount;
    [ObservableProperty] private int _categoryChoice;
    [ObservableProperty] private string _color;
    [ObservableProperty] private string _computedText = "";
    [ObservableProperty] private string _payoutHint = "";

    partial void OnIsLentOutChanged(bool value)
    {
        OnPropertyChanged(nameof(PayoutLabel));
        OnPropertyChanged(nameof(RepayLabel));
        OnPropertyChanged(nameof(LenderLabel));
        Recalc();
    }

    partial void OnPrincipalTextChanged(string value) => Recalc();
    partial void OnRateTextChanged(string value) => Recalc();
    partial void OnTermTextChanged(string value) => Recalc();
    partial void OnPaymentTextChanged(string value) => Recalc();
    partial void OnPayoutAccountChanged(int value) => Recalc();

    private int Term => int.TryParse(TermText, out var t) && t > 0 ? Math.Min(t, 600) : 0;

    private void Recalc()
    {
        var principal = Amounts.Parse(PrincipalText) ?? 0;
        var rate = Amounts.Parse(RateText) ?? 0;
        var probe = new MoneyLoan { Principal = principal, Rate = rate, TermMonths = Term, Payment = Amounts.Parse(PaymentText), StartDate = StartDate, PaymentDay = PaymentDay };
        var rows = LedgerData.Schedule(probe);
        ComputedText = principal <= 0 || Term == 0 ? "" : $"{_data.Money(LedgerData.InstalmentOf(probe))} a month · {_data.Money(rows.Sum(r => r.Interest))} interest over {rows.Count} payments";
        PayoutHint = PayoutAccount == 0
            ? (IsLentOut ? "Only the money owed to you is tracked." : "Only the debt is tracked — right for a loan spent long before you started here; otherwise net worth drops by the whole loan.")
            : (IsLentOut ? "Recorded as money leaving that account; what you're owed counts in your net worth." : "Recorded as money arriving there, left out of income: borrowing doesn't change your net worth.");
    }

    [RelayCommand] private void SetLentOut(string? v) => IsLentOut = v == "lent";

    // ----- the agreement, from the File vault (1.5.0) -----

    [ObservableProperty] private int? _vaultFileId;
    [ObservableProperty] private string _documentName = "";
    [ObservableProperty] private string _documentDetail = "";
    [ObservableProperty] private string? _error;
    public bool HasDocument => VaultFileId != null;

    partial void OnVaultFileIdChanged(int? value)
    {
        OnPropertyChanged(nameof(HasDocument));
        _ = LoadDocumentAsync();
    }

    private async Task LoadDocumentAsync()
    {
        if (VaultFileId is not int id || App.Services.GetService(typeof(FileVault)) is not FileVault vault) { DocumentName = DocumentDetail = ""; return; }
        var (name, detail, _) = await VaultDocuments.DescribeAsync(vault, id, _data.Currency);
        if (VaultFileId != id) return;
        DocumentName = name;
        DocumentDetail = detail;
    }

    [RelayCommand]
    private async Task PickDocument()
    {
        if (App.Services.GetService(typeof(FileVault)) is not FileVault vault || App.Services.GetService(typeof(DialogService)) is not DialogService dialogs) return;
        var (id, problem) = await VaultDocuments.PickAsync(dialogs, vault, _data.Currency, "The loan agreement, or another paper about it. It stays in the vault, encrypted.");
        if (id != null) VaultFileId = id;
        else if (problem != null) Error = problem;
    }

    [RelayCommand] private void RemoveDocument() => VaultFileId = null;

    private bool CanSave => !string.IsNullOrWhiteSpace(Name);
    [RelayCommand(CanExecute = nameof(CanSave))] private void Save() => Close(true);
    [RelayCommand] private void Delete() => Close("delete");

    public void ApplyTo(MoneyLoan l)
    {
        l.Name = Name.Trim();
        l.Lender = Lender.Trim();
        l.IsLentOut = IsLentOut;
        l.Principal = Math.Abs(Amounts.Parse(PrincipalText) ?? 0);
        l.Rate = Math.Abs(Amounts.Parse(RateText) ?? 0);
        l.TermMonths = Math.Max(1, Term);
        l.StartDate = StartDate.Date;
        l.PaymentDay = Math.Clamp(PaymentDay, 1, 28);
        l.Payment = Amounts.Parse(PaymentText) is { } p && p > 0 ? p : null;
        l.RepaidBefore = Math.Abs(Amounts.Parse(RepaidText) ?? 0);
        l.PayoutAccountId = PayoutAccount == 0 ? null : PayoutAccount;
        l.AccountId = RepayAccount == 0 ? null : RepayAccount;
        l.CategoryId = CategoryChoice == 0 ? null : CategoryChoice;
        l.Color = Color;
        l.RemindDays = RemindDays;
        l.VaultFileId = VaultFileId;
    }
}

/// <summary>A loan repayment: the instalment by default; "extra" goes all to the principal.</summary>
public sealed partial class LoanPayDialogViewModel : DialogViewModel
{
    private readonly LedgerData _data;
    private readonly LoanState _state;

    public LoanPayDialogViewModel(LedgerData data, LoanState state)
    {
        _data = data;
        _state = state;
        Name = state.Loan.Name;
        var interest = Math.Round(state.Remaining * state.Loan.Rate / 1200m, 2);
        _amountText = Amounts.Edit(Math.Min(state.Instalment, state.Remaining + interest));
        _date = state.NextDue is { } d && d <= DateTime.Today ? d : DateTime.Today;
        Currency = Amounts.Symbol(data.Currency);
        Split();
    }

    public string Name { get; }
    public string Currency { get; }
    public string RemainingText => $"{_data.Exact(_state.Remaining)} still {( _state.Loan.IsLentOut ? "owed to you" : "owed")}";
    public decimal? Amount => Amounts.Parse(AmountText) is { } v && v > 0 ? v : null;

    [ObservableProperty] private string _amountText;
    [ObservableProperty] private DateTime _date;
    [ObservableProperty] private bool _isExtra;
    [ObservableProperty] private string _note = "";
    [ObservableProperty] private string _splitText = "";

    partial void OnAmountTextChanged(string value) => Split();
    partial void OnIsExtraChanged(bool value) => Split();

    private void Split()
    {
        if (Amount is not { } a) { SplitText = ""; return; }
        var interest = IsExtra ? 0 : Math.Min(a, Math.Round(_state.Remaining * _state.Loan.Rate / 1200m, 2));
        var principal = Math.Min(a - interest, _state.Remaining);
        SplitText = IsExtra ? $"All {_data.Money(principal)} comes off the loan" : $"{_data.Money(interest)} interest · {_data.Money(principal)} off the loan";
    }

    [RelayCommand]
    private void Save()
    {
        if (Amount != null) Close(true);
    }
}

/// <summary>What an account really holds on a day, compared with the books.</summary>
public sealed partial class BalanceCheckDialogViewModel : DialogViewModel
{
    private readonly LedgerData _data;
    private readonly MoneyAccount _account;

    public BalanceCheckDialogViewModel(LedgerData data, MoneyAccount account)
    {
        _data = data;
        _account = account;
        Name = account.Name;
        Currency = Amounts.Symbol(data.Currency);
        Update();
    }

    public string Name { get; }
    public string Currency { get; }
    public ObservableCollection<MoneyCategory> Categories { get; } = [];
    public decimal? Stated => Amounts.Parse(StatedText);
    public decimal? Difference => Stated is { } s ? Math.Round(s - _data.Balance(_account, Date), 2) : null;
    public bool HasDifference => Difference is { } d && d != 0;
    public bool Matches => Difference == 0;

    [ObservableProperty] private DateTime _date = DateTime.Today;
    [ObservableProperty] private string _statedText = "";
    [ObservableProperty] private string _booksText = "";
    [ObservableProperty] private string _differenceText = "";
    [ObservableProperty] private MoneyCategory? _category;
    [ObservableProperty] private string _note = "";

    partial void OnDateChanged(DateTime value) => Update();
    partial void OnStatedTextChanged(string value) => Update();

    private void Update()
    {
        BooksText = $"The books say {_data.Exact(_data.Balance(_account, Date))} at the end of {Format.FriendlyDay(Date).ToLowerInvariant()}";
        var d = Difference;
        DifferenceText = d switch
        {
            null => "",
            0 => "That matches the books.",
            > 0 => $"{_data.Exact(d.Value)} more than the books — money in that wasn't entered (interest, a refund…)",
            _ => $"{_data.Exact(-d.Value)} less than the books — spending that wasn't entered (a fee, a forgotten receipt…)"
        };
        var direction = d is > 0 ? EntryDirection.Income : EntryDirection.Expense;
        if (Categories.FirstOrDefault()?.Fits(direction) != true || Categories.Count == 0)
        {
            var keep = Category;
            Categories.Clear();
            foreach (var c in _data.CategoriesFor(direction)) Categories.Add(c);
            Category = keep != null && Categories.Contains(keep) ? keep
                : direction == EntryDirection.Expense ? _data.FindCategory("Taxes & fees") ?? _data.FindCategory("Other") ?? Categories.FirstOrDefault()
                : _data.FindCategory("Other income") ?? Categories.FirstOrDefault();
        }
        OnPropertyChanged(nameof(HasDifference));
        OnPropertyChanged(nameof(Matches));
    }

    [RelayCommand] private void Save() => Close(HasDifference ? true : null);
}

/// <summary>Paying a bill (its real amount), or a subscription in another currency (what it cost in yours).</summary>
public sealed partial class PayBillDialogViewModel : DialogViewModel
{
    public PayBillDialogViewModel(Subscription s, string mainCurrency, LedgerData? data)
    {
        Name = s.Name;
        Currency = Amounts.Symbol(s.Currency);
        MainCurrency = Amounts.Symbol(mainCurrency);
        IsForeign = !string.Equals(s.Currency, mainCurrency, StringComparison.OrdinalIgnoreCase);
        Accounts = data?.OpenAccounts.ToList() ?? [];
        InLedger = s.AccountId != null && Accounts.Count > 0;
        _account = Accounts.FirstOrDefault(a => a.Id == s.AccountId) ?? data?.DefaultAccount;
        _amountText = Amounts.Edit(s.Amount);
        _date = DateTime.Today;
        Hint = s.Kind == MoneyKind.Bill ? $"The amount changes — enter what this one came to (estimate {s.AmountDisplay})." : "";
    }

    public string Name { get; }
    public string Currency { get; }
    public string MainCurrency { get; }
    public bool IsForeign { get; }
    public bool InLedger { get; }
    public bool AskConverted => IsForeign && InLedger;
    public string Hint { get; }
    public List<MoneyAccount> Accounts { get; }
    public decimal? Amount => Amounts.Parse(AmountText) is { } v && v > 0 ? v : null;
    public decimal? LedgerAmount => AskConverted ? Amounts.Parse(ConvertedText) is { } v && v > 0 ? v : null : Amount;

    [ObservableProperty] private string _amountText;
    [ObservableProperty] private string _convertedText = "";
    [ObservableProperty] private DateTime _date;
    [ObservableProperty] private MoneyAccount? _account;
    [ObservableProperty] private string? _error;

    [RelayCommand]
    private void Save()
    {
        if (Amount == null) { Error = "Enter the amount paid"; return; }
        if (AskConverted && LedgerAmount == null) { Error = $"Enter what it cost in {MainCurrency}"; return; }
        Close(true);
    }
}

/// <summary>
/// An entry Gamble or Stocks wrote (1.4.6). Its amount, date and description belong to that tab — "Open in …" goes there to
/// change them. Here you pick the account and the category, for every result of that site (or portfolio) at once, and tags.
/// Returns true when saved, "open" to go to the tab.
/// </summary>
public sealed partial class LinkedEntryDialogViewModel : DialogViewModel
{
    private readonly MoneyEntry _entry;
    private readonly int? _categoryId;

    public LinkedEntryDialogViewModel(LedgerData data, MoneyEntry entry, bool fromGamble, string site, string portfolio, int? categoryId)
    {
        _entry = entry;
        _categoryId = categoryId;
        IsGamble = fromGamble;
        Accounts = data.OpenAccounts.ToList();
        if (entry.AccountId is int aid && data.AccountById.TryGetValue(aid, out var current) && !Accounts.Contains(current)) Accounts.Add(current);
        _account = entry.AccountId is int a && data.AccountById.TryGetValue(a, out var acc) ? acc : null;
        Categories = data.OpenCategories.ToList();
        if (categoryId is int cid && data.CategoryById.TryGetValue(cid, out var cat) && !Categories.Contains(cat)) Categories.Add(cat);
        _category = categoryId is int c && data.CategoryById.TryGetValue(c, out var ec) ? ec : null;
        _tags = entry.Tags;
        AmountText = entry.IsTransfer ? data.Exact(entry.Amount) : Amounts.Signed(entry.Signed, data.Currency);
        IsIncome = !entry.IsTransfer && entry.Direction == EntryDirection.Income;
        IsLoss = !entry.IsTransfer && entry.Direction == EntryDirection.Expense && !entry.ExcludeFromTotals;
        DateText = Format.FriendlyDay(entry.Date) + (entry.Date.Date == DateTime.Today ? "" : " · " + Format.Date(entry.Date));
        Description = entry.Note;
        IsTransfer = entry.IsTransfer;
        Where = fromGamble ? (site.Length > 0 ? site : "Gamble") : portfolio.Length > 0 ? portfolio : "Stocks";
        if (entry.IsTransfer)
            AccountHint = $"Money moved from {data.AccountName(entry.AccountId)} to {data.AccountName(entry.TransferAccountId)}. Which accounts is chosen in Stocks, on the trade.";
        else if (fromGamble)
            AccountHint = site.Length > 0 ? $"Every result from {site} goes to the account you pick — the ones before and the ones to come." : "Every result without a site goes here.";
        else
            AccountHint = $"Everything from {Where} goes to this account: gains and losses on sales, dividends, fees, money in and out.";
        CategoryHint = fromGamble ? "Every result from Gamble is filed here." : "Every gain, loss, dividend and fee from Stocks is filed here.";
        CanPickCategory = !entry.IsTransfer && (fromGamble || !entry.ExcludeFromTotals);
        Hint = fromGamble
            ? "Gamble keeps the amount and the date: each settled bet or session is one entry — a win as money in, a loss as money out. Change them in Gamble."
            : entry.Kind == EntryKind.Stocks && entry.ExcludeFromTotals
                ? "Money that came in from (or went out to) outside Satchel: it changes the account's balance but isn't counted as income or spending."
                : "Stocks keeps the amount and the date. Buying shares isn't spending (they're still yours), so only what a sale made or lost, dividends, interest and fees are entries.";
    }

    public bool IsGamble { get; }
    public string Heading => IsGamble ? "A result from Gamble" : "From Stocks";
    public string SourceGlyph => IsGamble ? Glyphs.Dice : Glyphs.Market;
    public string SourceColor => IsGamble ? "red" : "blue";
    public string OpenText => IsGamble ? "Open in Gamble" : "Open in Stocks";
    public override double DialogWidth => 540;
    public string AmountText { get; }
    public bool IsIncome { get; }
    public bool IsLoss { get; }
    public string DateText { get; }
    public string Description { get; }
    public string Where { get; }
    public string Hint { get; }
    public string AccountHint { get; }
    public string CategoryHint { get; }
    public bool IsTransfer { get; }
    public bool CanPickAccount => !IsTransfer;
    public bool CanPickCategory { get; }
    public List<MoneyAccount> Accounts { get; }
    public List<MoneyCategory> Categories { get; }

    [ObservableProperty] private MoneyAccount? _account;
    [ObservableProperty] private MoneyCategory? _category;
    [ObservableProperty] private string _tags;

    public bool AccountChanged => CanPickAccount && Account != null && Account.Id != _entry.AccountId;
    public bool CategoryChanged => CanPickCategory && Category != null && Category.Id != _categoryId;
    public bool TagsChanged => Tags.Trim() != _entry.Tags.Trim();

    [RelayCommand] private void Save() => Close(true);
    [RelayCommand] private void Open() => Close("open");
}
