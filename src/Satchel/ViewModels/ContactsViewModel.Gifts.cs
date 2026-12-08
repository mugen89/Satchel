using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.DependencyInjection;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels.Dialogs;

namespace Satchel.ViewModels;

/// <summary>
/// 2.0.0: gift ideas on a contact's page — written down whenever you think of one, marked given (when, for what, what it
/// cost, added in Money if you like), and the gifts given before, newest first.
/// </summary>
public sealed partial class ContactsViewModel
{
    private static Ledger Ledger => App.Services.GetRequiredService<Ledger>();
    private static string Currency => App.Services.GetRequiredService<SettingsService>().Current.Currency;
    private int _giftsFor = -1;

    public ObservableCollection<GiftIdeaRow> GiftIdeas { get; } = [];
    public ObservableCollection<GiftGiven> GiftsGiven { get; } = [];
    [ObservableProperty] private string _newGiftText = "";

    public bool HasGiftIdeas => GiftIdeas.Count > 0;
    public bool HasGiftsGiven => GiftsGiven.Count > 0;
    public bool ShowGiftsEmpty => !HasGiftIdeas && !HasGiftsGiven;
    /// <summary>"Birthday in 12 days" — the next birthday or name day.</summary>
    public string GiftsWhenText => Selected is { } c && Gifts.Soonest(c) is { } o ? o.Text : "";
    public string GiftsEmptyText => Selected?.HasOccasion == true
        ? "Thought of something they'd like? Write it here — the ideas come up a week before their birthday or name day."
        : "Thought of something they'd like? Write it here. Add their birthday or name day (Edit) and the ideas come up a week before.";

    /// <summary>The selected contact's gifts, read again.</summary>
    public async Task LoadGiftsAsync()
    {
        var c = Selected;
        int id = c?.Id ?? 0;
        _giftsFor = id;
        if (id == 0)
        {
            GiftIdeas.Clear();
            GiftsGiven.Clear();
            RaiseGifts();
            return;
        }
        var currency = Currency;
        var (ideas, given) = await Gifts.ForContactAsync(_store, id, currency);
        if (_giftsFor != id) return; // another one was picked meanwhile
        GiftIdeas.Clear();
        foreach (var g in ideas) GiftIdeas.Add(new GiftIdeaRow(g, currency));
        GiftsGiven.Clear();
        foreach (var g in given) GiftsGiven.Add(g);
        RaiseGifts();
    }

    private void RaiseGifts()
    {
        OnPropertyChanged(nameof(HasGiftIdeas));
        OnPropertyChanged(nameof(HasGiftsGiven));
        OnPropertyChanged(nameof(ShowGiftsEmpty));
        OnPropertyChanged(nameof(GiftsWhenText));
        OnPropertyChanged(nameof(GiftsEmptyText));
    }

    [RelayCommand]
    private async Task AddGiftIdea()
    {
        var text = NewGiftText.Trim();
        if (Selected is not { } c || c.Id == 0 || text.Length == 0) return;
        await _store.AddAsync(new GiftIdea
        {
            ContactId = c.Id,
            Text = text,
            SortOrder = GiftIdeas.Count == 0 ? 1 : GiftIdeas.Max(r => r.Gift.SortOrder) + 1
        });
        NewGiftText = "";
        await LoadGiftsAsync();
    }

    [RelayCommand]
    private Task EditGift(GiftIdeaRow? row) => row != null && Selected is { } c ? OpenGiftAsync(row.Gift, c, give: false) : Task.CompletedTask;

    [RelayCommand]
    private Task GiveGift(GiftIdeaRow? row) => row != null && Selected is { } c ? OpenGiftAsync(row.Gift, c, give: true) : Task.CompletedTask;

    [RelayCommand]
    private Task OpenGiven(GiftGiven? given) => given != null && Selected is { } c ? OpenGiftAsync(given.Gift, c, give: false) : Task.CompletedTask;

    [RelayCommand]
    private Task DeleteGift(GiftIdeaRow? row) => DeleteGiftAsync(row?.Gift);

    private async Task OpenGiftAsync(GiftIdea gift, Contact contact, bool give)
    {
        LedgerData? money = null;
        MoneyEntry? paidBy = null;
        if (give || gift.IsGiven)
        {
            money = await Ledger.LoadAsync();
            if (gift.MoneyEntryId is { } entryId) paidBy = await Ledger.EntryAsync(entryId);
        }
        var dialog = new GiftDialogViewModel(gift, contact, give, money, paidBy);
        switch (await _dialogs.ShowAsync(dialog))
        {
            case "save":
            {
                var (priceBefore, givenBefore, occasionBefore) = (gift.PriceText, gift.GivenOn, gift.Occasion);
                dialog.ApplyTo(gift);
                MoneyEntry? added = null;
                if (dialog.AddToMoney && dialog.CanAddToMoney && money != null)
                {
                    added = await Ledger.AddAsync(dialog.MoneyDraft(money));
                    gift.MoneyEntryId = added.Id;
                }
                gift.Touch();
                await _store.UpdateAsync(gift);
                await LoadGiftsAsync();
                if (!dialog.Giving) break;
                _toasts.Show(added != null ? $"{gift.Text} — given, and added in Money" : $"{gift.Text} — given", ToastKind.Success, "Undo", async () =>
                {
                    (gift.PriceText, gift.GivenOn, gift.Occasion, gift.MoneyEntryId) = (priceBefore, givenBefore, occasionBefore, null);
                    await _store.UpdateAsync(gift);
                    // the expense it added is taken back (it was only just made)
                    if (added != null) await _store.DeleteForGoodAsync(added);
                    await LoadGiftsAsync();
                });
                break;
            }
            case "delete":
                await DeleteGiftAsync(gift);
                break;
            case "ungive":
                // back with the ideas: a Money entry that paid for it stays in Money
                (gift.GivenOn, gift.Occasion, gift.MoneyEntryId) = (null, "", null);
                gift.Touch();
                await _store.UpdateAsync(gift);
                await LoadGiftsAsync();
                _toasts.Info($"{gift.Text} — back with the ideas");
                break;
            case "money":
                if (gift.MoneyEntryId is { } id) _nav.NavigateTo("Money", new MoneyTarget("Entries", id));
                break;
        }
    }

    private async Task DeleteGiftAsync(GiftIdea? gift)
    {
        if (gift == null) return;
        var bin = await _store.BinAsync(gift, db =>
        {
            db.Remove(gift);
            db.SaveChanges();
        });
        await LoadGiftsAsync();
        if (bin is not { } entry) return;
        _toasts.Show($"“{gift.Text}” deleted", ToastKind.Info, "Undo", async () =>
        {
            await _store.RestoreFromBinAsync(entry);
            await LoadGiftsAsync();
        }, durationMs: 6000);
    }
}
