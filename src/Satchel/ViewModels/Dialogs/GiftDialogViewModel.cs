using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Models;
using Satchel.Services;

namespace Satchel.ViewModels.Dialogs;

/// <summary>
/// 2.0.0: a gift idea for a contact — what, about what it costs, a link — or a gift given: when, for what, what it cost, and
/// (once) added in Money as an expense from an account. Results: "save", "delete", "ungive" (back to the ideas), "money"
/// (open the entry that paid for it).
/// </summary>
public sealed partial class GiftDialogViewModel : DialogViewModel
{
    private readonly Contact _contact;
    private bool _occasionPicked, _quiet;

    public GiftDialogViewModel(GiftIdea gift, Contact contact, bool give, LedgerData? money = null, MoneyEntry? paidBy = null)
    {
        _contact = contact;
        _occasionPicked = gift.IsGiven;
        IsEdit = gift.Id != 0;
        Giving = give && !gift.IsGiven;
        IsGiven = give || gift.IsGiven;
        ContactName = contact.FullName;
        _text = gift.Text;
        _priceText = Amounts.Edit(gift.Price);
        _link = gift.Link;
        _givenOn = gift.GivenOn ?? DateTime.Today;
        _occasion = gift.IsGiven && gift.Occasion.Length > 0 ? gift.Occasion : Gifts.GuessOccasion(contact, DateTime.Today);
        PaidBy = paidBy;
        Currency = money?.Currency ?? "";
        Accounts = money?.OpenAccounts.ToList() ?? [];
        _account = money?.DefaultAccount;
    }

    public bool IsEdit { get; }
    /// <summary>Marking an idea given now.</summary>
    public bool Giving { get; }
    public bool IsGiven { get; }
    public bool IsIdea => !IsGiven;
    /// <summary>A gift given, opened again: it can go back with the ideas.</summary>
    public bool CanUngive => IsEdit && IsGiven && !Giving;
    /// <summary>Not while marking it given.</summary>
    public bool CanDelete => IsEdit && !Giving;
    public string ContactName { get; }
    public string Heading => Giving ? "Given" : IsGiven ? "A gift given" : IsEdit ? "Gift idea" : "A gift idea";
    public string ForText => "For " + ContactName;
    public override double DialogWidth => 520;

    /// <summary>The Money entry that paid for it: what it cost comes from there.</summary>
    public MoneyEntry? PaidBy { get; }
    public bool IsPaidInMoney => PaidBy != null;
    public string Currency { get; }
    public string PaidText => PaidBy is { } e ? $"{Amounts.Exact(e.Amount, Currency)} · {Core.Format.Date(e.Date)} — in Money" : "";
    public List<MoneyAccount> Accounts { get; }
    /// <summary>A gift given that Money doesn't have yet, and Money has an account to add it from.</summary>
    public bool CanAddToMoney => IsGiven && PaidBy == null && Accounts.Count > 0;
    public bool ShowPrice => !IsPaidInMoney;
    public string PriceLabel => IsGiven ? "What it cost" : "About what it costs";
    public IReadOnlyList<Choice<string>> OccasionChoices => Gifts.OccasionChoices;

    [ObservableProperty] private string _text;
    [ObservableProperty] private string _priceText;
    [ObservableProperty] private string _link;
    [ObservableProperty] private DateTime _givenOn;
    [ObservableProperty] private string _occasion;
    [ObservableProperty] private bool _addToMoney;
    [ObservableProperty] private MoneyAccount? _account;
    [ObservableProperty] private string? _error;

    partial void OnOccasionChanged(string value)
    {
        if (!_quiet) _occasionPicked = true;
    }

    /// <summary>Another day: what it was for is guessed again (until one is picked).</summary>
    partial void OnGivenOnChanged(DateTime value)
    {
        if (_occasionPicked) return;
        _quiet = true;
        Occasion = Gifts.GuessOccasion(_contact, value);
        _quiet = false;
    }

    partial void OnTextChanged(string value) => Error = null;
    partial void OnPriceTextChanged(string value) => Error = null;

    [RelayCommand]
    private void Save()
    {
        if (string.IsNullOrWhiteSpace(Text))
        {
            Error = "What is it?";
            return;
        }
        if (ShowPrice && !string.IsNullOrWhiteSpace(PriceText) && Amounts.Parse(PriceText) is null or < 0)
        {
            Error = "The price isn't a number.";
            return;
        }
        if (AddToMoney && CanAddToMoney && Amounts.Parse(PriceText) is not > 0)
        {
            Error = "What did it cost? Money needs an amount.";
            return;
        }
        Close("save");
    }

    [RelayCommand] private void Delete() => Close("delete");
    [RelayCommand] private void NotGiven() => Close("ungive");
    [RelayCommand] private void OpenInMoney() => Close("money");

    /// <summary>What it is, and when given: when and for what (what it cost when Money doesn't say).</summary>
    public void ApplyTo(GiftIdea gift)
    {
        gift.Text = Text.Trim();
        if (ShowPrice) gift.Price = Amounts.Parse(PriceText) is { } p and > 0 ? p : null;
        gift.Link = Link.Trim();
        if (IsGiven)
        {
            gift.GivenOn = GivenOn.Date;
            gift.Occasion = Occasion;
        }
    }

    /// <summary>The expense Money gets ("Add it in Money"): the gifts category when there is one.</summary>
    public EntryDraft MoneyDraft(LedgerData money) => new()
    {
        Date = GivenOn.Date,
        Amount = Amounts.Parse(PriceText) ?? 0,
        Direction = EntryDirection.Expense,
        AccountId = Account?.Id ?? money.DefaultAccount?.Id,
        CategoryId = money.Categories.FirstOrDefault(c => c.Kind != LedgerCategoryKind.Income && c.Name.Contains("gift", StringComparison.OrdinalIgnoreCase))?.Id,
        Note = $"A gift for {ContactName}: {Text.Trim()}"
    };
}
