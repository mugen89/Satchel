using System.ComponentModel.DataAnnotations.Schema;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Satchel.Models;

/// <summary>
/// 2.0.0: a gift idea for a contact — and, once it's given (<see cref="GivenOn"/>), a gift given: when, for what, what it cost
/// (the Money entry that paid for it, or the price typed here). They show up before the contact's birthday or name day.
/// </summary>
public partial class GiftIdea : Entity
{
    [ObservableProperty] private int _contactId;
    [ObservableProperty][property: Encrypted] private string _text = "";
    /// <summary>What it costs, roughly (an amount, encrypted as Money's are) — what it cost, once given without a Money entry.</summary>
    [ObservableProperty][property: Encrypted] private string _priceText = "";
    [ObservableProperty][property: Encrypted] private string _link = "";
    [ObservableProperty] private DateTime? _givenOn;
    /// <summary>What it was given for: "birthday", "nameday", "christmas" or "" (another day).</summary>
    [ObservableProperty] private string _occasion = "";
    /// <summary>The Money entry that paid for it: its amount is what it cost.</summary>
    [ObservableProperty] private int? _moneyEntryId;
    [ObservableProperty] private double _sortOrder;

    [NotMapped] public decimal? Price { get => Amounts.ReadOptional(PriceText); set => PriceText = value is > 0 ? Amounts.Write(value) : ""; }
    [NotMapped] public bool IsGiven => GivenOn != null;
    [NotMapped] public bool HasLink => !string.IsNullOrWhiteSpace(Link);
}
