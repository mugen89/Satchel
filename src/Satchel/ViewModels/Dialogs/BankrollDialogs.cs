using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Core;
using Satchel.Models;
using Satchel.Services;

namespace Satchel.ViewModels.Dialogs;

/// <summary>
/// A Spin &amp; Go bankroll (1.4.9): its name and site, the amount it starts with (and when), its own folders for Pull and
/// screen names, a goal and the bankroll rule. Returns true (saved), "pull" (saved, pull now) or "delete".
/// </summary>
public sealed partial class SpinBankrollDialogViewModel : DialogViewModel
{
    public SpinBankrollDialogViewModel(SpinBankroll? b, IReadOnlyList<string> sites, string currency, int games, string balanceText)
    {
        IsNew = b == null;
        Sites = sites;
        var list = new List<string> { "USD", "EUR", "GBP", "CAD", "AUD", "CHF", "SEK", "NOK", "DKK", "PLN", "RON", "BGN" };
        foreach (var c in new[] { currency, b?.Currency ?? "" }.Where(c => c.Length > 0 && !list.Contains(c.ToUpperInvariant())))
            list.Insert(0, c.ToUpperInvariant());
        Currencies = list;
        _name = b?.Name ?? "";
        _site = b?.Site ?? sites.FirstOrDefault() ?? "";
        _currency = (b?.Currency is { Length: > 0 } own ? own : currency).ToUpperInvariant();
        _startText = b == null ? "" : Amounts.Edit(b.Start);
        _startedAt = b?.StartedAt ?? DateTime.Today;
        _color = b?.Color ?? "orange";
        _heroNames = b?.HeroNames ?? "";
        _summaryFolder = b?.SummaryFolder ?? "";
        _handFolder = b?.HandFolder ?? "";
        _pullOnOpen = b?.PullOnOpen ?? false;
        _goalText = b?.Goal is { } g ? Amounts.Edit(g) : "";
        _ruleText = b?.BuyInsRule is > 0 and var r ? r.ToString(CultureInfo.InvariantCulture) : "";
        _note = b?.Note ?? "";
        _isClosed = b?.IsClosed ?? false;
        Status = b == null ? "" : games == 0 ? $"No games yet · balance {balanceText}" : $"{games:#,0} game{(games == 1 ? "" : "s")} · balance {balanceText}";
    }

    public bool IsNew { get; }
    public string Heading => IsNew ? "New bankroll" : "Bankroll";
    public string SaveText => IsNew ? "Create" : "Save";
    public string Status { get; }
    public IReadOnlyList<string> Sites { get; }
    public IReadOnlyList<string> Currencies { get; }
    public IReadOnlyList<ColorOption> Colors => Palettes.Tags;
    public override double DialogWidth => 680;

    [ObservableProperty] private string _name;
    [ObservableProperty] private string _site;
    [ObservableProperty] private string _currency;
    [ObservableProperty] private string _startText;
    [ObservableProperty] private DateTime? _startedAt;
    [ObservableProperty] private string _color;
    [ObservableProperty] private string _heroNames;
    [ObservableProperty] private string _summaryFolder;
    [ObservableProperty] private string _handFolder;
    [ObservableProperty] private bool _pullOnOpen;
    [ObservableProperty] private string _goalText;
    [ObservableProperty] private string _ruleText;
    [ObservableProperty] private string _note;
    [ObservableProperty] private bool _isClosed;
    [ObservableProperty] private string _findText = "";
    [ObservableProperty] private string _error = "";

    public string Symbol => Amounts.Symbol(Currency);
    partial void OnCurrencyChanged(string value) => OnPropertyChanged(nameof(Symbol));
    partial void OnSummaryFolderChanged(string value) => Error = "";
    partial void OnHandFolderChanged(string value) => Error = "";
    partial void OnStartTextChanged(string value) => Error = "";

    [RelayCommand] private void SetColor(string? color) { if (color != null) Color = color; }

    [RelayCommand]
    private void BrowseSummaries()
    {
        if (Pick("tournament summaries", SummaryFolder) is { } f) SummaryFolder = f;
    }

    [RelayCommand]
    private void BrowseHands()
    {
        if (Pick("hand histories", HandFolder) is { } f) HandFolder = f;
    }

    private static string? Pick(string what, string start)
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = $"The folder with this account's {what}" };
        if (start.Length > 0 && System.IO.Directory.Exists(start)) dialog.InitialDirectory = start;
        return dialog.ShowDialog() == true && dialog.FolderName.Length > 0 ? dialog.FolderName : null;
    }

    [RelayCommand]
    private void Find()
    {
        var (summaries, hands) = Services.Poker.SpinImportService.FindPokerStarsFolders();
        if (summaries.Length > 0) SummaryFolder = summaries;
        if (hands.Length > 0) HandFolder = hands;
        if (summaries.Length + hands.Length > 0 && Site.Trim().Length == 0) Site = "PokerStars";
        FindText = summaries.Length + hands.Length == 0
            ? "No PokerStars folders on this PC. In the PokerStars client: Settings → Playing History → Hand History, switch on saving hand histories and tournament summaries; the folder is shown there."
            : $"Found {(summaries.Length > 0 && hands.Length > 0 ? "both" : summaries.Length > 0 ? "the summaries" : "the hand histories")} — check them and save.";
    }

    private bool Valid(string folder) => folder.Trim().Length == 0 || System.IO.Directory.Exists(folder.Trim());

    private bool Check()
    {
        if (StartText.Trim().Length > 0 && Amounts.Parse(StartText) is null) { Error = "The starting amount isn't a number."; return false; }
        if (GoalText.Trim().Length > 0 && Amounts.Parse(GoalText) is not > 0) { Error = "The goal isn't an amount."; return false; }
        if (RuleText.Trim().Length > 0 && (!int.TryParse(RuleText.Trim(), out var r) || r is < 5 or > 1000)) { Error = "The rule is a number of buy-ins (5–1000)."; return false; }
        if (!Valid(SummaryFolder) || !Valid(HandFolder)) { Error = "That folder doesn't exist on this PC."; return false; }
        return true;
    }

    [RelayCommand]
    private void Save()
    {
        if (Check()) Close(true);
    }

    public bool CanPull => SummaryFolder.Trim().Length + HandFolder.Trim().Length > 0;

    [RelayCommand]
    private void SaveAndPull()
    {
        if (Check() && CanPull) Close("pull");
    }

    [RelayCommand] private void Delete() => Close("delete");

    public void Apply(SpinBankroll b)
    {
        b.Name = Name.Trim();
        b.Site = Site.Trim();
        b.Currency = Currency.Trim().ToUpperInvariant();
        b.Start = Amounts.Parse(StartText) ?? 0;
        b.StartedAt = (StartedAt ?? DateTime.Today).Date;
        b.Color = Color;
        b.HeroNames = string.Join(", ", HeroNames.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.Ordinal));
        b.SummaryFolder = SummaryFolder.Trim();
        b.HandFolder = HandFolder.Trim();
        b.PullOnOpen = PullOnOpen && b.HasFolders;
        b.Goal = Amounts.Parse(GoalText) is > 0 and var g ? g : null;
        b.BuyInsRule = int.TryParse(RuleText.Trim(), out var r) ? r : 0;
        b.Note = Note.Trim();
        if (b.IsClosed != IsClosed) b.ClosedAt = IsClosed ? DateTime.Now : null;
        b.IsClosed = IsClosed;
    }
}

/// <summary>An account in Money a deposit can come from or a withdrawal go to (0 = keep it out of Money).</summary>
public sealed record MoneyAccountChoice(int Id, string Name, string Glyph, string Color);

/// <summary>
/// Money into or out of a bankroll (1.4.9): a deposit, a withdrawal (maybe still on its way), a bonus the site gave, or a
/// correction. Optionally where it came from or went to in Money. Returns true (saved) or "delete".
/// </summary>
public sealed partial class SpinMoveDialogViewModel : DialogViewModel
{
    private readonly decimal _balance;
    private readonly SpinBankrollMove? _editing;

    public SpinMoveDialogViewModel(SpinBankroll bankroll, string currency, decimal balance, SpinBankrollMove? move, BankrollMoveKind kind,
        IReadOnlyList<MoneyAccountChoice> accounts, string siteAccountName, IReadOnlyList<string> methods)
    {
        Bankroll = bankroll;
        Currency = currency;
        _editing = move;
        _balance = move == null ? balance : balance - move.Change;
        Accounts = [new MoneyAccountChoice(0, "Not in Money", Glyphs.Remove, "slate"), .. accounts];
        SiteAccountName = siteAccountName;
        Methods = methods;
        _kind = move?.Kind ?? kind;
        _amountText = move == null ? "" : Amounts.Edit(move.Kind == BankrollMoveKind.Adjustment ? move.Amount : Math.Abs(move.Amount));
        _feeText = move?.Fee is > 0 and var f ? Amounts.Edit(f) : "";
        _date = move?.Date ?? DateTime.Now;
        _method = move?.Method ?? "";
        _note = move?.Note ?? "";
        _isPending = move?.IsPending ?? false;
        _accountId = move?.MoneyAccountId is int id && accounts.Any(a => a.Id == id) ? id : 0;
    }

    public SpinBankroll Bankroll { get; }
    public string Currency { get; }
    public string Symbol => Amounts.Symbol(Currency);
    public bool IsNew => _editing == null;
    public IReadOnlyList<MoneyAccountChoice> Accounts { get; }
    /// <summary>The Money account of the bankroll's site ("" = the site has none of its own).</summary>
    public string SiteAccountName { get; }
    public IReadOnlyList<string> Methods { get; }
    public override double DialogWidth => 560;

    public IReadOnlyList<Choice<BankrollMoveKind>> Kinds { get; } =
    [
        new(BankrollMoveKind.Deposit, "Deposit"), new(BankrollMoveKind.Withdrawal, "Withdrawal"), new(BankrollMoveKind.Bonus, "Bonus"), new(BankrollMoveKind.Adjustment, "Correction")
    ];

    [ObservableProperty] private BankrollMoveKind _kind;
    [ObservableProperty] private string _amountText;
    [ObservableProperty] private string _feeText;
    [ObservableProperty] private DateTime? _date;
    [ObservableProperty] private string _method;
    [ObservableProperty] private string _note;
    [ObservableProperty] private bool _isPending;
    [ObservableProperty] private int _accountId;
    [ObservableProperty] private string _error = "";

    public string Heading => (IsNew ? "" : "Change: ") + Kind switch
    {
        BankrollMoveKind.Deposit => $"Money into {Bankroll.DisplayName}",
        BankrollMoveKind.Withdrawal => $"A withdrawal from {Bankroll.DisplayName}",
        BankrollMoveKind.Bonus => $"A bonus at {Bankroll.DisplayName}",
        _ => $"A correction to {Bankroll.DisplayName}"
    };

    public string KindHint => Kind switch
    {
        BankrollMoveKind.Deposit => "What arrived in the bankroll. A fee you paid on top goes in Fee.",
        BankrollMoveKind.Withdrawal => "What left the bankroll. If moving it cost something, put that in Fee — you received the amount less the fee.",
        BankrollMoveKind.Bonus => "Money the site gave you: rewards, a chest, rakeback, a bonus. It counts like a win.",
        _ => "Below zero takes money off. Use it when the site's balance and Satchel's differ (games played elsewhere, a refund). It stays in Spin & Go — Money isn't changed."
    };

    public bool IsWithdrawal => Kind == BankrollMoveKind.Withdrawal;
    public bool HasFee => Kind is BankrollMoveKind.Deposit or BankrollMoveKind.Withdrawal;
    public bool HasAccount => Kind is BankrollMoveKind.Deposit or BankrollMoveKind.Withdrawal;
    public string AccountLabel => Kind == BankrollMoveKind.Deposit ? "From (in Money)" : "To (in Money)";

    public string BalanceText
    {
        get
        {
            var amount = Amounts.Parse(AmountText);
            if (amount is not { } a || (a == 0 && Kind != BankrollMoveKind.Adjustment)) return $"Balance now {Amounts.Exact(_balance, Currency)}";
            decimal change = Kind switch { BankrollMoveKind.Withdrawal => -Math.Abs(a), BankrollMoveKind.Adjustment => a, _ => Math.Abs(a) };
            return $"Balance {Amounts.Exact(_balance, Currency)} → {Amounts.Exact(_balance + change, Currency)}";
        }
    }

    public string MoneyText
    {
        get
        {
            if (Kind == BankrollMoveKind.Bonus) return "In Money: income of the site's results" + (SiteAccountName.Length > 0 ? $" ({SiteAccountName})." : ".");
            if (Kind == BankrollMoveKind.Adjustment) return "";
            if (AccountId == 0) return "Not in Money.";
            var name = Accounts.FirstOrDefault(a => a.Id == AccountId)?.Name ?? "";
            var fee = Amounts.Parse(FeeText) is > 0 ? " The fee is money out." : "";
            if (SiteAccountName.Length == 0)
                return $"The site's results go straight to your account in Money, so moving money there and back changes nothing — only a fee shows.{fee} (Give the site an account of its own in Money → Setup → From other tabs.)";
            if (string.Equals(name, SiteAccountName, StringComparison.CurrentCulture)) return "That's the site's own account — pick where the money came from or went to.";
            if (Kind == BankrollMoveKind.Withdrawal && IsPending) return "In Money once it arrives (untick “On its way”).";
            return Kind == BankrollMoveKind.Deposit ? $"In Money: a transfer from {name} to {SiteAccountName}.{fee}" : $"In Money: a transfer from {SiteAccountName} to {name}.{fee}";
        }
    }

    partial void OnKindChanged(BankrollMoveKind value)
    {
        foreach (var n in new[] { nameof(Heading), nameof(KindHint), nameof(IsWithdrawal), nameof(HasFee), nameof(HasAccount), nameof(AccountLabel), nameof(BalanceText), nameof(MoneyText) })
            OnPropertyChanged(n);
        Error = "";
    }

    partial void OnAmountTextChanged(string value) { OnPropertyChanged(nameof(BalanceText)); Error = ""; }
    partial void OnFeeTextChanged(string value) { OnPropertyChanged(nameof(MoneyText)); Error = ""; }
    partial void OnAccountIdChanged(int value) => OnPropertyChanged(nameof(MoneyText));
    partial void OnIsPendingChanged(bool value) => OnPropertyChanged(nameof(MoneyText));

    [RelayCommand] private void SetKind(BankrollMoveKind kind) => Kind = kind;
    [RelayCommand] private void SetMethod(string? m) => Method = m ?? "";

    [RelayCommand]
    private void Save()
    {
        var amount = Amounts.Parse(AmountText);
        if (amount is not { } a || a == 0 || (Kind != BankrollMoveKind.Adjustment && a < 0)) { Error = Kind == BankrollMoveKind.Adjustment ? "Type how much to add (or below zero, take off)." : "Type the amount."; return; }
        if (FeeText.Trim().Length > 0 && Amounts.Parse(FeeText) is not >= 0) { Error = "The fee isn't an amount."; return; }
        if (Kind == BankrollMoveKind.Withdrawal && Amounts.Parse(FeeText) is { } fee && fee >= a) { Error = "The fee is as big as the withdrawal."; return; }
        Close(true);
    }

    [RelayCommand] private void Delete() => Close("delete");

    public void Apply(SpinBankrollMove m)
    {
        m.BankrollId = Bankroll.Id;
        m.Kind = Kind;
        var a = Amounts.Parse(AmountText) ?? 0;
        m.Amount = Kind == BankrollMoveKind.Adjustment ? a : Math.Abs(a);
        m.Fee = HasFee ? Math.Abs(Amounts.Parse(FeeText) ?? 0) : 0;
        var day = (Date ?? DateTime.Now).Date;
        // Today: now (it sorts after the games already played); another day: its end (after that day's games).
        m.Date = day == DateTime.Today ? DateTime.Now : _editing?.Date.Date == day ? _editing.Date : day.AddHours(23).AddMinutes(59);
        m.Method = HasFee ? Method.Trim() : "";
        m.Note = Note.Trim();
        m.IsPending = Kind == BankrollMoveKind.Withdrawal && IsPending;
        m.MoneyAccountId = HasAccount && AccountId > 0 ? AccountId : null;
    }
}
