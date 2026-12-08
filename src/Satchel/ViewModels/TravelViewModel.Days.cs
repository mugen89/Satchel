using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Core;
using Satchel.Models;
using Satchel.Security;
using Satchel.Services;
using Satchel.ViewModels.Dialogs;

namespace Satchel.ViewModels;

/// <summary>2.0.0 Travel: the open trip — its days and ideas, its bookings and their tickets.</summary>
public sealed partial class TravelViewModel
{
    private List<TripItem> _items = [];
    private Dictionary<int, VaultFile> _files = [];
    private int _building;

    public ObservableCollection<TripDayView> Days { get; } = [];
    public ObservableCollection<TripBookingRow> Bookings { get; } = [];
    public bool HasBookings => Bookings.Count > 0;
    /// <summary>"3 bookings · 2 with tickets".</summary>
    public string BookingsCaption
    {
        get
        {
            int n = Bookings.Count, withFiles = Bookings.Count(b => b.HasFiles);
            if (n == 0) return "";
            return (n == 1 ? "1 booking" : $"{n} bookings") + (withFiles > 0 ? $" · {withFiles} with tickets" : "");
        }
    }

    /// <summary>The open trip's days, bookings, packing and budget, read again.</summary>
    private async Task BuildAsync()
    {
        int build = ++_building;
        BuildHeader();
        var t = Selected;
        if (t == null)
        {
            _items = [];
            _packs = [];
            _entries = [];
            _files = [];
            Days.Clear();
            Bookings.Clear();
            PackGroups.Clear();
            Costs.Clear();
            CostGroupRows.Clear();
            RaiseTrip();
            return;
        }
        int id = t.Id;
        var items = await _store.ListAsync<TripItem>(q => q.Where(i => i.TripId == id));
        var packs = await _store.ListAsync<TripPack>(q => q.Where(p => p.TripId == id));
        var entryIds = items.Where(i => i.MoneyEntryId != null).Select(i => i.MoneyEntryId!.Value).Distinct().ToList();
        var entries = entryIds.Count == 0 ? new List<MoneyEntry>() : await _store.ListAsync<MoneyEntry>(q => q.Where(e => entryIds.Contains(e.Id)));
        var fileIds = items.SelectMany(i => i.Files).Distinct().ToList();
        var files = fileIds.Count == 0 ? new List<VaultFile>() : await _store.ListAsync<VaultFile>(q => q.Where(f => fileIds.Contains(f.Id)));
        // another trip was opened meanwhile: that one's build says what's shown
        if (build != _building || !ReferenceEquals(Selected, t)) return;
        _items = items;
        _packs = packs;
        _entries = entries.ToDictionary(e => e.Id);
        _files = files.ToDictionary(f => f.Id);
        FillDays();
        FillBookings();
        FillPacking();
        FillBudget();
        RaiseTrip();
    }

    private void RaiseTrip()
    {
        foreach (var n in new[] { nameof(HasSelection), nameof(ShowPickHint), nameof(HasNotes), nameof(HasBookings), nameof(BookingsCaption), nameof(DaysCaption),
                     nameof(PackedText), nameof(HasPacking), nameof(PackProgress), nameof(HasBudget), nameof(SpentText), nameof(BudgetText), nameof(BudgetProgress),
                     nameof(IsOverBudget), nameof(HasCosts), nameof(CanAddAllToMoney) })
            OnPropertyChanged(n);
    }

    // ----- days -----

    /// <summary>"12 plans · 4 done".</summary>
    public string DaysCaption
    {
        get
        {
            var plans = _items.Where(i => i.Kind == TripItemKind.Plan && i.Day >= 0).ToList();
            if (plans.Count == 0) return "";
            int done = plans.Count(p => p.IsDone);
            return (plans.Count == 1 ? "1 plan" : $"{plans.Count} plans") + (done > 0 ? $" · {done} done" : "");
        }
    }

    /// <summary>Its days, then the ideas (what's typed in a day's box is kept).</summary>
    private void FillDays()
    {
        var t = Selected!;
        int? today = TravelMath.DayOn(t, DateTime.Today);
        var typed = Days.Where(d => d.NewPlan.Length > 0).ToDictionary(d => d.Day, d => d.NewPlan);
        Days.Clear();
        for (int day = 0; day < t.Days; day++) Days.Add(DayView(t, day, day == today, typed));
        Days.Add(DayView(t, TravelMath.IdeaDay, false, typed));
    }

    private TripDayView DayView(Trip t, int day, bool isToday, Dictionary<int, string> typed)
    {
        var view = new TripDayView { Day = day, Title = TravelMath.DayTitle(t, day), IsToday = isToday };
        if (typed.TryGetValue(day, out var text)) view.NewPlan = text;
        FillLines(view);
        return view;
    }

    /// <summary>A day's lines again (its box, and what's typed in it, stay as they are).</summary>
    private void FillLines(TripDayView d)
    {
        int days = Selected?.Days ?? 1;
        d.Lines.Clear();
        foreach (var (item, isEnd) in TravelMath.LinesOn(_items, d.Day)) d.Lines.Add(new TripLine(item, isEnd, days));
        d.Refresh();
    }

    private void FillLinesOf(params int[] days)
    {
        foreach (var d in Days.Where(d => days.Contains(d.Day))) FillLines(d);
        OnPropertyChanged(nameof(DaysCaption));
    }

    /// <summary>A plan typed into a day (or the ideas): a time first ("09:30 The castle") puts it at that time.</summary>
    [RelayCommand]
    private async Task AddPlan(TripDayView? d)
    {
        if (d == null || Selected is not { } t) return;
        var (minutes, text) = TravelMath.ReadPlan(d.NewPlan);
        if (text.Length == 0) return;
        var item = new TripItem
        {
            TripId = t.Id,
            Kind = TripItemKind.Plan,
            Day = d.Day,
            Minutes = minutes,
            Title = text,
            SortOrder = NextOrder()
        };
        await _store.AddAsync(item);
        _items.Add(item);
        d.NewPlan = "";
        FillLinesOf(d.Day);
    }

    private int NextOrder() => _items.Count == 0 ? 1 : _items.Max(i => i.SortOrder) + 1;

    [RelayCommand]
    private async Task ToggleDone(TripLine? line)
    {
        if (line is not { CanTick: true }) return;
        line.Item.IsDone = !line.Item.IsDone;
        line.Item.Touch();
        await _store.UpdateAsync(line.Item);
        foreach (var d in Days.Where(d => d.Day == line.Item.Day)) d.Refresh();
        OnPropertyChanged(nameof(DaysCaption));
    }

    // an arrival or a check-out moves with its start, never on its own
    [RelayCommand] private Task Earlier(TripLine? line) => line is { CanEarlier: true } ? MoveAsync(line.Item, line.Item.Day - 1) : Task.CompletedTask;
    [RelayCommand] private Task Later(TripLine? line) => line is { CanLater: true } ? MoveAsync(line.Item, line.Item.Day + 1) : Task.CompletedTask;
    [RelayCommand] private Task ToIdeas(TripLine? line) => line is { CanToIdeas: true } ? MoveAsync(line.Item, TravelMath.IdeaDay) : Task.CompletedTask;

    /// <summary>To a day asked for (1 to its last; empty: the ideas).</summary>
    [RelayCommand]
    private async Task ToDay(TripLine? line)
    {
        if (line is not { CanMove: true } || Selected is not { } t) return;
        var answer = await _dialogs.PromptAsync("Move to which day?", $"1 to {t.Days} — or nothing, for the ideas.", line.Item.Day >= 0 ? (line.Item.Day + 1).ToString() : "",
            "Day", "Move", allowEmpty: true);
        if (answer == null) return;
        if (answer.Trim().Length == 0)
        {
            await MoveAsync(line.Item, TravelMath.IdeaDay);
            return;
        }
        if (!int.TryParse(answer.Trim(), out var day) || day < 1 || day > t.Days)
        {
            _toasts.Warning($"A day from 1 to {t.Days}");
            return;
        }
        await MoveAsync(line.Item, day - 1);
    }

    /// <summary>To another day (a booking's end moves with it, as long as it stays on the trip), or to the ideas.</summary>
    internal async Task MoveAsync(TripItem item, int day)
    {
        if (Selected is not { } t || day == item.Day || day < TravelMath.IdeaDay || day >= t.Days) return;
        int from = item.Day;
        int? endFrom = item.EndDay;
        if (day < 0) item.EndDay = null;
        else if (item.EndDay is int end && from >= 0) item.EndDay = Math.Clamp(end + (day - from), day, t.Days - 1);
        item.Day = day;
        item.Touch();
        await _store.UpdateAsync(item);
        var touched = new List<int> { from, day };
        if (endFrom is int ef) touched.Add(ef);
        if (item.EndDay is int et) touched.Add(et);
        FillLinesOf([.. touched]);
        FillBookings();
        OnPropertyChanged(nameof(BookingsCaption));
    }

    // ----- a plan, a booking or a cost -----

    [RelayCommand]
    private Task NewBooking(string? kind) =>
        NewItemAsync(Enum.TryParse<TripItemKind>(kind, true, out var k) ? k : TripItemKind.Flight, 0);

    /// <summary>A plan (or a booking) for a day, by the day's "…" button.</summary>
    [RelayCommand]
    private Task NewOnDay(TripDayView? d) => NewItemAsync(TripItemKind.Plan, d?.Day ?? 0);

    [RelayCommand]
    private Task NewCost() => NewItemAsync(TripItemKind.Cost, Selected is { } t ? TravelMath.DayOn(t, DateTime.Today) ?? TravelMath.IdeaDay : TravelMath.IdeaDay);

    private async Task NewItemAsync(TripItemKind kind, int day)
    {
        if (Selected is not { } t) return;
        var dialog = new TripItemDialogViewModel(null, t, kind, day, Currency);
        if (await _dialogs.ShowAsync(dialog) is not "save") return;
        var item = new TripItem { TripId = t.Id, SortOrder = NextOrder() };
        dialog.ApplyTo(item);
        await _store.AddAsync(item);
        await BuildAsync();
        if (dialog.AddToMoney) await AddToMoneyAsync(item);
    }

    [RelayCommand]
    private async Task EditItem(TripItem? item)
    {
        if (item == null || Selected is not { } t) return;
        var dialog = new TripItemDialogViewModel(item, t, item.Kind, item.Day, Currency, item.MoneyEntryId is int e && _entries.TryGetValue(e, out var entry) ? entry : null);
        switch (await _dialogs.ShowAsync(dialog))
        {
            case "save":
                dialog.ApplyTo(item);
                item.Touch();
                await _store.UpdateAsync(item);
                await BuildAsync();
                if (dialog.AddToMoney) await AddToMoneyAsync(item);
                break;
            case "delete":
                await DeleteItemAsync(item);
                break;
        }
    }

    [RelayCommand]
    private Task EditLine(TripLine? line) => line == null ? Task.CompletedTask : EditItem(line.Item);

    [RelayCommand]
    private Task DeleteItem(TripItem? item) => item == null ? Task.CompletedTask : DeleteItemAsync(item);

    [RelayCommand]
    private Task DeleteLine(TripLine? line) => line == null ? Task.CompletedTask : DeleteItemAsync(line.Item);

    private async Task DeleteItemAsync(TripItem item)
    {
        var bin = await _store.BinAsync(item, db =>
        {
            db.Remove(item);
            db.SaveChanges();
        });
        await BuildAsync();
        if (bin is { } entry)
            _toasts.Show(item.MoneyEntryId != null ? $"{item.DisplayTitle} deleted — Money keeps what it cost" : $"{item.DisplayTitle} deleted", ToastKind.Info, "Undo", async () =>
            {
                await _store.RestoreFromBinAsync(entry);
                await BuildAsync();
            }, durationMs: 6000);
    }

    // ----- bookings -----

    private void FillBookings()
    {
        var t = Selected!;
        Bookings.Clear();
        foreach (var i in _items.Where(i => i.IsBooking).OrderBy(i => i.Day < 0 ? int.MaxValue : i.Day).ThenBy(i => i.Minutes ?? 24 * 60).ThenBy(i => i.SortOrder).ThenBy(i => i.Id))
        {
            var files = i.Files.Where(_files.ContainsKey).Select(id => new TripFileRow(id, _files[id].DisplayName, i)).ToList();
            var when = TravelMath.WhenText(i);
            var day = i.Day < 0 ? "Not on a day yet" : TravelMath.DayTitle(t, i.Day);
            Bookings.Add(new TripBookingRow(i, when.Length > 0 ? $"{day} · {when}" : day, files));
        }
    }

    /// <summary>A booking's code (or seat), copied: out of Windows' clipboard history, cleared after a while.</summary>
    [RelayCommand]
    private void CopyReference(TripItem? item)
    {
        if (item is not { HasReference: true }) return;
        if (SecureClipboard.Copy(item.Reference.Trim(), sensitive: true, "the booking code")) _toasts.Success("The booking code is copied");
    }

    /// <summary>A ticket or a confirmation (a PDF, a picture) into the File vault (folder Travel), kept with the booking.</summary>
    [RelayCommand]
    private async Task AttachFile(TripItem? item)
    {
        if (item == null) return;
        string[]? paths;
#if DEBUG
        if (PickFilesForTests != null) paths = PickFilesForTests();
        else
#endif
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "The ticket or the confirmation",
                Filter = "Tickets and confirmations|*.pdf;*.png;*.jpg;*.jpeg;*.webp;*.heic;*.pkpass;*.eml;*.txt|All files|*.*",
                Multiselect = true
            };
            paths = dialog.ShowDialog() == true ? dialog.FileNames : null;
        }
        if (paths is not { Length: > 0 }) return;
        var import = await Vault.AddFilesAsync(paths, "Travel");
        var files = import.Added.Concat(import.Duplicates).ToList();
        if (files.Count == 0)
        {
            _toasts.Warning(import.Problems.FirstOrDefault() ?? "The file couldn't be added");
            return;
        }
        item.FileIds = string.Join(",", item.Files.Concat(files.Select(f => f.Id)).Distinct());
        item.Touch();
        await _store.UpdateAsync(item);
        await BuildAsync();
        _toasts.Success(files.Count == 1 ? "Kept in the File vault (folder Travel)" : $"{files.Count} files kept in the File vault (folder Travel)");
    }

    [RelayCommand]
    private void OpenFile(TripFileRow? file)
    {
        if (file != null) _nav.NavigateTo("Files", file.Id);
    }

    /// <summary>Not with the booking any more (it stays in the File vault).</summary>
    [RelayCommand]
    private async Task RemoveFile(TripFileRow? file)
    {
        if (file == null) return;
        var item = file.Item;
        item.FileIds = string.Join(",", item.Files.Where(id => id != file.Id));
        item.Touch();
        await _store.UpdateAsync(item);
        await BuildAsync();
        _toasts.Show($"{file.Name} isn't with the booking any more — it's still in the File vault", ToastKind.Info, "Undo", async () =>
        {
            item.FileIds = string.Join(",", item.Files.Append(file.Id).Distinct());
            await _store.UpdateAsync(item);
            await BuildAsync();
        }, durationMs: 6000);
    }
}
