using System.ComponentModel.DataAnnotations.Schema;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Satchel.Core;

namespace Satchel.Models;

// The Money ledger: accounts, categories, entries and what's learned from them (payees, items), budgets, goals and loans.
// Amounts and names are encrypted like everything else, so totals are worked out in memory (see Services/Ledger.cs).

public enum EntryDirection { Expense = 0, Income = 1 }

/// <summary>What produced an entry, for filtering and so linked records can find their entries.</summary>
public enum EntryKind
{
    Regular = 0,
    /// <summary>A bill or subscription marked as paid.</summary>
    Recurring = 1,
    /// <summary>A loan repayment (or the payout of a loan, which is also <see cref="MoneyEntry.ExcludeFromTotals"/>).</summary>
    Loan = 2,
    /// <summary>Your own money moving between two of your accounts: one row, minus here, plus on <see cref="MoneyEntry.TransferAccountId"/>.</summary>
    Transfer = 3,
    /// <summary>A correction posted after checking an account's real balance.</summary>
    Adjustment = 4,
    /// <summary>A savings goal that was bought.</summary>
    Goal = 5,
    /// <summary>
    /// The result of a settled bet or session in Gamble (1.4.6): a win as money in, a loss as money out. Gamble owns the
    /// amount and the date; Money only picks the account and category (see <see cref="MoneyEntry.GambleEntryId"/>).
    /// </summary>
    Gamble = 6,
    /// <summary>
    /// A result from Stocks (1.4.6): a sale's gain or loss, a dividend, interest, a broker fee, or money already at the
    /// broker. Deposits and withdrawals are <see cref="Transfer"/>s. Stocks owns them (see <see cref="MoneyEntry.StockTradeId"/>).
    /// </summary>
    Stocks = 7
}

public enum LedgerCategoryKind { Expense = 0, Income = 1, Both = 2 }

public enum MoneyAccountType { Cash = 0, Checking = 1, Savings = 2, CreditCard = 3, Investment = 4, Other = 5 }

public enum GoalStatus { Active = 0, Bought = 1, Cancelled = 2 }

public enum LoanStatus { Active = 0, PaidOff = 1, Closed = 2 }

/// <summary>Amount text helpers: stored as invariant text (it's encrypted), typed with either decimal separator.</summary>
public static class Amounts
{
    public static decimal Read(string? text) =>
        decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var v) ? v : 0m;

    public static decimal? ReadOptional(string? text) =>
        string.IsNullOrWhiteSpace(text) ? null : decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var v) ? v : null;

    public static string Write(decimal value) => value.ToString(CultureInfo.InvariantCulture);

    public static string Write(decimal? value) => value is { } v ? Write(v) : "";

    /// <summary>
    /// Reads what someone typed, with either decimal separator: "12.50", "12,50", "€12", "1 234,50", "1,234.50".
    /// One separator is the decimal point; with both, the last one is; the same one several times groups thousands.
    /// </summary>
    public static decimal? Parse(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return null;
        var s = new string(input.Where(c => char.IsDigit(c) || c is '.' or ',' or '-').ToArray());
        bool negative = s.StartsWith('-');
        s = s.Replace("-", "");
        if (s.Length == 0 || !s.Any(char.IsDigit)) return null;
        int dots = s.Count(c => c == '.'), commas = s.Count(c => c == ',');
        if (dots > 0 && commas > 0)
        {
            char point = s.LastIndexOf('.') > s.LastIndexOf(',') ? '.' : ',';
            s = s.Replace(point == '.' ? "," : ".", "").Replace(point, '.');
        }
        else if (dots + commas > 1) s = s.Replace(".", "").Replace(",", "");
        else s = s.Replace(',', '.');
        if (!decimal.TryParse(s, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value)) return null;
        return negative ? -value : value;
    }

    /// <summary>"12.50 €", "€12.50" / "$12.50", grouped in the app's culture.</summary>
    public static string Format(decimal amount, string currency) => Subscription.FormatMoney(amount, currency);

    /// <summary>Always two decimals ("12.00 €") — for ledger rows and totals that line up.</summary>
    public static string Exact(decimal amount, string currency)
    {
        var symbol = Symbol(currency);
        var number = Math.Abs(amount).ToString("#,0.00", CultureInfo.CurrentCulture);
        var sign = amount < 0 ? "−" : "";
        return currency.ToUpperInvariant() is "USD" or "GBP" or "JPY" ? $"{sign}{symbol}{number}" : $"{sign}{number} {symbol}";
    }

    /// <summary>"−12.50 €" for money out, "+1,200.00 €" for money in.</summary>
    public static string Signed(decimal signed, string currency) => (signed > 0 ? "+" : "") + Exact(signed, currency);

    public static string Symbol(string currency) => currency.ToUpperInvariant() switch
    {
        "EUR" => "€", "USD" => "$", "GBP" => "£", "BGN" => "лв", "JPY" => "¥", "CHF" => "CHF", "PLN" => "zł", "RON" => "lei", "SEK" => "kr", "NOK" => "kr", "DKK" => "kr",
        _ => currency
    };

    /// <summary>A number as it would be typed back into a box (no grouping, invariant).</summary>
    public static string Edit(decimal? value) => value is { } v ? v.ToString(v == Math.Round(v) ? "0" : "0.00", CultureInfo.InvariantCulture) : "";
}

/// <summary>Where money sits: a wallet, a current account, a card, savings.</summary>
public partial class MoneyAccount : Entity
{
    [ObservableProperty][property: Encrypted] private string _name = "";
    [ObservableProperty][property: Encrypted] private string _openingText = "0";
    [ObservableProperty][property: Encrypted] private string _creditLimitText = "";
    /// <summary>2.0.0 (43): Upcoming bills and the bell warn when a payment would take it below this ("" = below zero; a card: past its limit).</summary>
    [ObservableProperty][property: Encrypted] private string _floorText = "";
    [ObservableProperty][property: Encrypted] private string _note = "";
    [ObservableProperty] private MoneyAccountType _type = MoneyAccountType.Checking;
    [ObservableProperty] private string _color = "teal";
    [ObservableProperty] private string _icon = "";
    /// <summary>The balance before the first tracked entry is the opening balance on this date.</summary>
    [ObservableProperty] private DateTime _openingDate = DateTime.Today;
    /// <summary>Left out of net worth (a shared or business account).</summary>
    [ObservableProperty] private bool _excludeFromTotals;
    /// <summary>New entries go here unless you pick another.</summary>
    [ObservableProperty] private bool _isDefault;
    [ObservableProperty] private bool _isArchived;
    [ObservableProperty] private double _sortOrder;
    /// <summary>The Vault profile with the bank's login, IBAN or card (optional).</summary>
    [ObservableProperty] private int? _vaultProfileId;

    [NotMapped] public decimal Opening { get => Amounts.Read(OpeningText); set => OpeningText = Amounts.Write(value); }
    [NotMapped] public decimal? CreditLimit { get => Amounts.ReadOptional(CreditLimitText); set => CreditLimitText = Amounts.Write(value); }
    [NotMapped] public decimal? Floor { get => Amounts.ReadOptional(FloorText); set => FloorText = Amounts.Write(value); }
    /// <summary>2.0.0 (43): a payment that leaves it below this is short — the floor you chose, else zero; a card: its limit (without one, never).</summary>
    [NotMapped] public decimal? WarnBelow => Floor ?? (Type != MoneyAccountType.CreditCard ? 0m : CreditLimit is > 0 ? -CreditLimit : null);
    [NotMapped] public string Glyph => Icon.Length > 0 ? Icon : TypeGlyph(Type);

    public static string TypeGlyph(MoneyAccountType type) => type switch
    {
        MoneyAccountType.Cash => Glyphs.Cash,
        MoneyAccountType.Savings => Glyphs.PieChart,
        MoneyAccountType.CreditCard => Glyphs.Card,
        MoneyAccountType.Investment => Glyphs.Market,
        MoneyAccountType.Other => Glyphs.Tag,
        _ => Glyphs.Bank
    };

    public static string TypeName(MoneyAccountType type) => type switch
    {
        MoneyAccountType.Cash => "Cash",
        MoneyAccountType.Checking => "Current account",
        MoneyAccountType.Savings => "Savings",
        MoneyAccountType.CreditCard => "Credit card",
        MoneyAccountType.Investment => "Investments",
        _ => "Other"
    };
}

/// <summary>What money is for. The order you give them is the order of the chips when you enter something.</summary>
public partial class MoneyCategory : Entity
{
    [ObservableProperty][property: Encrypted] private string _name = "";
    [ObservableProperty] private LedgerCategoryKind _kind;
    [ObservableProperty] private string _color = "slate";
    [ObservableProperty] private string _icon = "";
    [ObservableProperty] private double _sortOrder;
    [ObservableProperty] private bool _isArchived;

    [NotMapped] public string Glyph => Icon.Length > 0 ? Icon : Glyphs.Tag;
    public bool Fits(EntryDirection direction) => Kind == LedgerCategoryKind.Both || (Kind == LedgerCategoryKind.Income) == (direction == EntryDirection.Income);
}

/// <summary>Who you paid or who paid you. Learned from entries: its usual category, account and amount.</summary>
public partial class MoneyPayee : Entity
{
    [ObservableProperty][property: Encrypted] private string _name = "";
    [ObservableProperty][property: Encrypted] private string _lastAmountText = "";
    [ObservableProperty][property: Encrypted] private string _averageText = "";
    [ObservableProperty] private int? _defaultCategoryId;
    [ObservableProperty] private int? _defaultAccountId;
    [ObservableProperty] private int _useCount;
    [ObservableProperty] private DateTime? _lastUsedAt;
    [ObservableProperty] private bool _isArchived;

    [NotMapped] public decimal? LastAmount { get => Amounts.ReadOptional(LastAmountText); set => LastAmountText = Amounts.Write(value); }
    [NotMapped] public decimal? Average { get => Amounts.ReadOptional(AverageText); set => AverageText = Amounts.Write(value); }
}

/// <summary>A thing you buy ("coffee", "bus ticket"): its group and what one usually costs, so the next entry fills itself in.</summary>
public partial class MoneyItem : Entity
{
    [ObservableProperty][property: Encrypted] private string _name = "";
    [ObservableProperty][property: Encrypted] private string _lastPriceText = "";
    [ObservableProperty][property: Encrypted] private string _averagePriceText = "";
    [ObservableProperty] private int? _categoryId;
    [ObservableProperty] private double _lastQuantity = 1;
    [ObservableProperty] private int _useCount;
    [ObservableProperty] private DateTime? _lastUsedAt;
    [ObservableProperty] private bool _isArchived;

    /// <summary>Price of one (the amount ÷ the count of the last purchase).</summary>
    [NotMapped] public decimal? LastPrice { get => Amounts.ReadOptional(LastPriceText); set => LastPriceText = Amounts.Write(value); }
    [NotMapped] public decimal? AveragePrice { get => Amounts.ReadOptional(AveragePriceText); set => AveragePriceText = Amounts.Write(value); }
}

/// <summary>One line in the ledger. <see cref="Amount"/> is always positive; <see cref="Direction"/> carries the sign.</summary>
public partial class MoneyEntry : Entity
{
    [ObservableProperty] private DateTime _date = DateTime.Today;
    [ObservableProperty][property: Encrypted] private string _amountText = "0";
    [ObservableProperty] private EntryDirection _direction;
    [ObservableProperty] private EntryKind _kind;
    [ObservableProperty] private int? _categoryId;
    [ObservableProperty] private int? _accountId;
    /// <summary>The other account of a transfer (money arrives there).</summary>
    [ObservableProperty] private int? _transferAccountId;
    [ObservableProperty] private int? _payeeId;
    [ObservableProperty] private int? _itemId;
    /// <summary>What was bought, kept as text too so history survives renaming the item.</summary>
    [ObservableProperty][property: Encrypted] private string _itemName = "";
    /// <summary>How many (null = one). The amount is the total, never per piece.</summary>
    [ObservableProperty] private double? _quantity;
    [ObservableProperty][property: Encrypted] private string _note = "";
    /// <summary>Comma-separated tags.</summary>
    [ObservableProperty][property: Encrypted] private string _tags = "";
    /// <summary>Kept out of spending and income figures (transfers, loan payouts) while still moving balances.</summary>
    [ObservableProperty] private bool _excludeFromTotals;
    [ObservableProperty] private int? _subscriptionId;
    [ObservableProperty] private int? _paymentId;
    [ObservableProperty] private int? _loanId;
    [ObservableProperty] private int? _goalId;
    /// <summary>Entries saved together (a basket or a receipt) share this.</summary>
    [ObservableProperty] private string _batchId = "";
    /// <summary>The bet or session in Gamble this is the result of (1.4.6). Kept in step by <c>LedgerLinks</c>; locked here.</summary>
    [ObservableProperty] private int? _gambleEntryId;
    /// <summary>The trade in Stocks this comes from (1.4.6). Kept in step by <c>LedgerLinks</c>; locked here.</summary>
    [ObservableProperty] private int? _stockTradeId;
    /// <summary>The Spin &amp; Go deposit, withdrawal or bonus this comes from (1.4.9). Kept in step by <c>LedgerLinks</c>; locked here.</summary>
    [ObservableProperty] private int? _spinMoveId;
    /// <summary>A document in the File vault (1.5.0): the invoice or receipt behind it.</summary>
    [ObservableProperty] private int? _vaultFileId;
    /// <summary>2.0.0: the project it's for — the project's budget counts it.</summary>
    [ObservableProperty] private int? _projectId;

    [NotMapped] public decimal Amount { get => Amounts.Read(AmountText); set => AmountText = Amounts.Write(Math.Abs(value)); }
    /// <summary>Negative for money out.</summary>
    [NotMapped] public decimal Signed => Direction == EntryDirection.Income ? Amount : -Amount;
    [NotMapped] public bool IsTransfer => Kind == EntryKind.Transfer && TransferAccountId != null;
    [NotMapped] public decimal Count => Quantity is > 0 ? (decimal)Quantity.Value : 1m;
    /// <summary>Written by another tab (Gamble, Stocks): its amount and date are changed there, not here.</summary>
    [NotMapped] public bool IsLinked => GambleEntryId != null || StockTradeId != null || SpinMoveId != null;
    /// <summary>"Gamble", "Stocks" or "" — the tab that owns it.</summary>
    [NotMapped] public string LinkedTab => GambleEntryId != null || SpinMoveId != null ? "Gamble" : StockTradeId != null ? "Stocks" : "";
}

/// <summary>A monthly cap on what a category costs (money coming back counts); no category = an overall cap.</summary>
public partial class MoneyBudget : Entity
{
    [ObservableProperty] private int? _categoryId;
    [ObservableProperty][property: Encrypted] private string _amountText = "0";
    /// <summary>What wasn't used last month is added to this month (never a debt when it's overspent).</summary>
    [ObservableProperty] private bool _rollsOver;
    [ObservableProperty] private bool _isActive = true;
    [ObservableProperty][property: Encrypted] private string _note = "";

    [NotMapped] public decimal Amount { get => Amounts.Read(AmountText); set => AmountText = Amounts.Write(value); }
}

/// <summary>A keyword that files an entry under a category when you didn't pick one ("lidl" → Groceries).</summary>
public partial class MoneyRule : Entity
{
    [ObservableProperty][property: Encrypted] private string _keyword = "";
    [ObservableProperty] private int _categoryId;
    [ObservableProperty] private int _weight = 10;
}

/// <summary>Something you're saving for: a target, what's put aside, maybe a date.</summary>
public partial class MoneyGoal : Entity
{
    [ObservableProperty][property: Encrypted] private string _name = "";
    [ObservableProperty][property: Encrypted] private string _targetText = "0";
    [ObservableProperty][property: Encrypted] private string _savedText = "0";
    [ObservableProperty][property: Encrypted] private string _url = "";
    [ObservableProperty][property: Encrypted] private string _note = "";
    [ObservableProperty] private DateTime? _targetDate;
    [ObservableProperty] private GoalStatus _status;
    [ObservableProperty] private int? _categoryId;
    [ObservableProperty] private string _color = "teal";
    [ObservableProperty] private string _icon = "";
    [ObservableProperty] private double _sortOrder;

    [NotMapped] public decimal Target { get => Amounts.Read(TargetText); set => TargetText = Amounts.Write(value); }
    [NotMapped] public decimal Saved { get => Amounts.Read(SavedText); set => SavedText = Amounts.Write(value); }
    [NotMapped] public decimal Remaining => Math.Max(0, Target - Saved);
    [NotMapped] public double Progress => Target <= 0 ? 0 : (double)Math.Min(1m, Saved / Target);

    /// <summary>What to put aside each month to make the date (null without a date or once it's saved).</summary>
    [NotMapped]
    public decimal? MonthlyNeeded
    {
        get
        {
            if (TargetDate is not { } date || Remaining <= 0) return null;
            int months = (date.Year - DateTime.Today.Year) * 12 + date.Month - DateTime.Today.Month;
            return months <= 0 ? Remaining : Math.Round(Remaining / months, 2);
        }
    }
}

/// <summary>Money borrowed (or lent out). Payments split into interest and principal against what's still owed.</summary>
public partial class MoneyLoan : Entity
{
    [ObservableProperty][property: Encrypted] private string _name = "";
    [ObservableProperty][property: Encrypted] private string _lender = "";
    [ObservableProperty][property: Encrypted] private string _principalText = "0";
    /// <summary>Nominal yearly interest in percent ("5.75").</summary>
    [ObservableProperty][property: Encrypted] private string _rateText = "0";
    /// <summary>The monthly instalment; empty = worked out from the terms.</summary>
    [ObservableProperty][property: Encrypted] private string _paymentText = "";
    /// <summary>Principal already repaid before you started tracking it here.</summary>
    [ObservableProperty][property: Encrypted] private string _repaidBeforeText = "0";
    [ObservableProperty][property: Encrypted] private string _note = "";
    [ObservableProperty] private int _termMonths = 12;
    [ObservableProperty] private DateTime _startDate = DateTime.Today;
    [ObservableProperty] private int _paymentDay = 1;
    /// <summary>Repayments are paid from (or, lent out, arrive in) this account.</summary>
    [ObservableProperty] private int? _accountId;
    [ObservableProperty] private int? _categoryId;
    [ObservableProperty] private bool _isLentOut;
    /// <summary>Where the borrowed money landed (or left from, lent out). Recorded so net worth doesn't drop by the whole loan.</summary>
    [ObservableProperty] private int? _payoutAccountId;
    [ObservableProperty] private int? _payoutEntryId;
    [ObservableProperty] private LoanStatus _status;
    [ObservableProperty] private string _color = "slate";
    /// <summary>Remind me this many days before an instalment (1.4.5); null = 3 days (the default for loans made before), 0 = never.</summary>
    [ObservableProperty] private int? _remindDays;
    /// <summary>A document in the File vault (1.5.0): the loan agreement.</summary>
    [ObservableProperty] private int? _vaultFileId;

    [NotMapped] public decimal Principal { get => Amounts.Read(PrincipalText); set => PrincipalText = Amounts.Write(value); }
    [NotMapped] public decimal Rate { get => Amounts.Read(RateText); set => RateText = Amounts.Write(value); }
    [NotMapped] public decimal? Payment { get => Amounts.ReadOptional(PaymentText); set => PaymentText = Amounts.Write(value); }
    [NotMapped] public decimal RepaidBefore { get => Amounts.Read(RepaidBeforeText); set => RepaidBeforeText = Amounts.Write(value); }
}

public partial class LoanPayment : Entity
{
    [ObservableProperty] private int _loanId;
    [ObservableProperty] private DateTime _date = DateTime.Today;
    [ObservableProperty][property: Encrypted] private string _amountText = "0";
    [ObservableProperty][property: Encrypted] private string _principalText = "0";
    [ObservableProperty][property: Encrypted] private string _interestText = "0";
    [ObservableProperty][property: Encrypted] private string _note = "";
    /// <summary>Above the instalment: all of it goes to the principal.</summary>
    [ObservableProperty] private bool _isExtra;
    [ObservableProperty] private int? _entryId;
    /// <summary>
    /// 2.0.0 (44): the instalment it paid (its due date) — paid a few days early, the next one due is the one after. Payments
    /// from before 2.0.0 have none: their date counts.
    /// </summary>
    [ObservableProperty] private DateTime? _forDate;

    [NotMapped] public decimal Amount { get => Amounts.Read(AmountText); set => AmountText = Amounts.Write(value); }
    [NotMapped] public decimal Principal { get => Amounts.Read(PrincipalText); set => PrincipalText = Amounts.Write(value); }
    [NotMapped] public decimal Interest { get => Amounts.Read(InterestText); set => InterestText = Amounts.Write(value); }
}
