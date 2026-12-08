using System.Collections.ObjectModel;
using System.ComponentModel;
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

/// <summary>A category chip on the bucket list (with how many are in it).</summary>
public sealed partial class BucketCategory(string name, int count, int done) : ObservableObject
{
    public string Name { get; } = name;
    public int Count { get; } = count;
    public int Done { get; } = done;
    public string Label => $"{Name} · {Done}/{Count}";
    [ObservableProperty] private bool _isSelected;
}

/// <summary>
/// Bucket list &amp; countdowns: the things to do once in your life (and what it was like when you did them), and the
/// dates you're counting down to. Countdowns are the same ones the Clock and the dashboard show.
/// </summary>
public sealed partial class BucketViewModel : PageViewModel, IDisposable
{
    private readonly DataStore _store;
    private readonly DialogService _dialogs;
    private readonly ToastService _toasts;
    private readonly SettingsService _settings;
    private readonly DispatcherTimer _saveTimer;
    private readonly HashSet<BucketItem> _dirty = [];
    private List<BucketItem> _all = [];

    public BucketViewModel(INavigator nav, DataStore store, DialogService dialogs, ToastService toasts, SettingsService settings)
    {
        _store = store;
        _dialogs = dialogs;
        _toasts = toasts;
        _settings = settings;
        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
        _saveTimer.Tick += async (_, _) => await FlushAsync();
    }

    public override string Title => "Bucket list";

    public ObservableCollection<BucketItem> Visible { get; } = [];
    public ObservableCollection<BucketCategory> Categories { get; } = [];
    public ObservableCollection<Countdown> Countdowns { get; } = [];
    public ObservableCollection<Countdown> PastCountdowns { get; } = [];
    public static IReadOnlyList<string> DefaultCategories { get; } = ["Travel", "Adventure", "Learn", "Create", "Experience", "Health", "Career", "Give back", "Family", "Fun"];
    public static IReadOnlyList<Choice<BucketStatus>> Statuses { get; } =
        [new(BucketStatus.Dream, "Someday"), new(BucketStatus.Planned, "Planned"), new(BucketStatus.Doing, "On it"), new(BucketStatus.Done, "Done")];

    [ObservableProperty] private string _filter = "todo";
    [ObservableProperty] private string? _category;
    [ObservableProperty] private string _search = "";
    [ObservableProperty] private string _newTitle = "";
    [ObservableProperty] private BucketItem? _selected;

    public int Total => _all.Count;
    public int DoneCount => _all.Count(i => i.IsDone);
    public double Progress => Total == 0 ? 0 : (double)DoneCount / Total;
    public string ProgressText => Total == 0 ? "Nothing on the list yet" : $"{DoneCount} of {Total} done";
    public bool HasSelection => Selected != null;
    public bool IsEmpty => Visible.Count == 0;
    public bool HasAny => _all.Count > 0;
    public bool HasCountdowns => Countdowns.Count > 0;
    public bool HasPast => PastCountdowns.Count > 0;
    public IEnumerable<string> CategoryNames => DefaultCategories.Concat(_all.Select(i => i.Category.Trim())).Where(c => c.Length > 0).Distinct(StringComparer.CurrentCultureIgnoreCase);
    public Choice<BucketStatus>? SelectedStatus
    {
        get => Selected == null ? null : Statuses.FirstOrDefault(s => s.Value == Selected.Status);
        set
        {
            if (Selected == null || value == null || value.Value == Selected.Status) return;
            if (value.Value == BucketStatus.Done) { _ = MarkDone(Selected); return; }
            Selected.Status = value.Value;
            if (Selected.DoneAt != null) Selected.DoneAt = null;
            Apply();
        }
    }

    /// <summary>Something was ticked off: the page throws confetti.</summary>
    public event Action? Celebrate;

    partial void OnFilterChanged(string value) => Apply();
    partial void OnCategoryChanged(string? value)
    {
        foreach (var c in Categories) c.IsSelected = c.Name == value;
        Apply();
    }
    partial void OnSearchChanged(string value) => Apply();

    partial void OnSelectedChanged(BucketItem? oldValue, BucketItem? newValue)
    {
        if (oldValue != null) oldValue.PropertyChanged -= OnItemChanged;
        if (newValue != null) newValue.PropertyChanged += OnItemChanged;
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(SelectedStatus));
        if (newValue != null && newValue.Photo == null && newValue.Thumb != null) _ = LoadPhotoAsync(newValue);
    }

    private void OnItemChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not BucketItem item) return;
        if (e.PropertyName == nameof(BucketItem.Status)) OnPropertyChanged(nameof(SelectedStatus));
        if (e.PropertyName is nameof(BucketItem.UpdatedAt) or nameof(BucketItem.IsDone) or nameof(BucketItem.DisplayTitle) or nameof(BucketItem.StatusText)
            or nameof(BucketItem.HasPhoto) or nameof(BucketItem.HasEmoji) or nameof(BucketItem.WhenText) or nameof(BucketItem.HasWhen) or nameof(Entity.IsPrivate)) return;
        _dirty.Add(item);
        _saveTimer.Stop();
        _saveTimer.Start();
        if (e.PropertyName == nameof(BucketItem.Category)) RefreshCategories();
    }

    public override async Task FlushAsync()
    {
        _saveTimer.Stop();
        if (_dirty.Count == 0) return;
        var batch = _dirty.ToList();
        _dirty.Clear();
        foreach (var i in batch) i.UpdatedAt = DateTime.Now;
        await _store.UpdateRangeAsync(batch);
    }

    public override async Task OnNavigatedToAsync(object? parameter)
    {
        await LoadAsync();
        switch (parameter)
        {
            case "countdown": await NewCountdown(); break;
            case "new": await AddIdea(null); break;
            case int id when _all.FirstOrDefault(i => i.Id == id) is { } item: Filter = "all"; Selected = item; break;
        }
    }

    public override void OnNewShortcut() => FocusAddRequested?.Invoke();
    public event Action? FocusAddRequested;

    public override bool OnEscape()
    {
        if (Selected != null) { Selected = null; return true; }
        if (Search.Length > 0) { Search = ""; return true; }
        return false;
    }

    private async Task LoadAsync()
    {
        await FlushAsync();
        var (items, countdowns) = await _store.RunAsync(db => (
            // The full photos load when an item opens; the list needs the thumbnails.
            db.BucketItems.Select(i => new BucketItem
            {
                Id = i.Id, Title = i.Title, Notes = i.Notes, Category = i.Category, Place = i.Place, DoneNote = i.DoneNote, Thumb = i.Thumb, Emoji = i.Emoji,
                Color = i.Color, Status = i.Status, TargetDate = i.TargetDate, TargetYear = i.TargetYear, DoneAt = i.DoneAt, SortOrder = i.SortOrder,
                CountdownId = i.CountdownId, CreatedAt = i.CreatedAt, UpdatedAt = i.UpdatedAt, IsPrivate = i.IsPrivate
            }).ToList(),
            db.Countdowns.ToList()));
        var selectedId = Selected?.Id;
        _all = items;
        Countdowns.Clear();
        foreach (var c in countdowns.Where(c => !c.IsPast).OrderBy(c => c.DaysLeft)) Countdowns.Add(c);
        PastCountdowns.Clear();
        foreach (var c in countdowns.Where(c => c.IsPast).OrderByDescending(c => c.NextDate).Take(12)) PastCountdowns.Add(c);
        OnPropertyChanged(nameof(HasCountdowns));
        OnPropertyChanged(nameof(HasPast));
        RefreshCategories();
        Apply();
        if (selectedId != null) Selected = _all.FirstOrDefault(i => i.Id == selectedId);
    }

    private async Task LoadPhotoAsync(BucketItem item)
    {
        var photo = await _store.RunAsync(db => db.BucketItems.Where(i => i.Id == item.Id).Select(i => i.Photo).FirstOrDefault());
        if (photo != null && item.Photo == null)
        {
            // Without counting it as an edit.
            item.PropertyChanged -= OnItemChanged;
            item.Photo = photo;
            if (ReferenceEquals(item, Selected)) item.PropertyChanged += OnItemChanged;
        }
    }

    private void RefreshCategories()
    {
        Categories.Clear();
        foreach (var g in _all.Where(i => i.Category.Trim().Length > 0).GroupBy(i => i.Category.Trim(), StringComparer.CurrentCultureIgnoreCase).OrderByDescending(g => g.Count()))
            Categories.Add(new BucketCategory(g.Key, g.Count(), g.Count(i => i.IsDone)) { IsSelected = g.Key == Category });
        OnPropertyChanged(nameof(CategoryNames));
    }

    private void Apply()
    {
        IEnumerable<BucketItem> items = _all;
        items = Filter switch
        {
            "done" => items.Where(i => i.IsDone),
            "todo" => items.Where(i => !i.IsDone),
            _ => items
        };
        if (Category != null) items = items.Where(i => i.Category.Trim().Equals(Category, StringComparison.CurrentCultureIgnoreCase));
        var words = Search.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length > 0)
            items = items.Where(i => words.All(w => i.Title.Contains(w, StringComparison.CurrentCultureIgnoreCase) || i.Notes.Contains(w, StringComparison.CurrentCultureIgnoreCase)
                                                    || i.Place.Contains(w, StringComparison.CurrentCultureIgnoreCase) || i.Category.Contains(w, StringComparison.CurrentCultureIgnoreCase)));
        // Done ones by when (newest first); the rest: what you're on, then planned, then someday — soonest target first.
        items = Filter == "done"
            ? items.OrderByDescending(i => i.DoneAt)
            : items.OrderBy(i => i.IsDone).ThenByDescending(i => i.Status).ThenBy(i => i.TargetDate ?? (i.TargetYear > 0 ? new DateTime(i.TargetYear, 12, 31) : DateTime.MaxValue)).ThenBy(i => i.SortOrder);
        Visible.Clear();
        foreach (var i in items) Visible.Add(i);
        foreach (var n in new[] { nameof(IsEmpty), nameof(Total), nameof(DoneCount), nameof(Progress), nameof(ProgressText), nameof(HasAny) }) OnPropertyChanged(n);
    }

    // ----- the list -----

    [RelayCommand] private void SetFilter(string? f) { if (f != null) Filter = f; }
    [RelayCommand] private void SetCategory(BucketCategory? c) => Category = c == null || c.Name == Category ? null : c.Name;
    [RelayCommand] private void Select(BucketItem? i) => Selected = i;
    [RelayCommand] private void CloseDetail() => Selected = null;

    /// <summary>The box at the top: type it, Enter.</summary>
    [RelayCommand]
    private async Task QuickAdd()
    {
        var title = NewTitle.Trim();
        if (title.Length == 0) return;
        NewTitle = "";
        await AddAsync(new BucketItem { Title = title, Category = Category ?? "" });
    }

    private async Task AddAsync(BucketItem item)
    {
        item.SortOrder = _all.Count == 0 ? 0 : _all.Max(i => i.SortOrder) + 1;
        await _store.AddAsync(item);
        _all.Add(item);
        if (Filter == "done") Filter = "todo";
        RefreshCategories();
        Apply();
        Selected = item;
    }

    /// <summary>Ideas to start from (or one of them, straight away).</summary>
    [RelayCommand]
    private async Task AddIdea(BucketIdea? idea)
    {
        if (idea == null)
        {
            var dialog = new BucketIdeasDialogViewModel(_all.Select(i => i.Title).ToHashSet(StringComparer.CurrentCultureIgnoreCase));
            if (await _dialogs.ShowAsync(dialog) is not List<BucketIdea> picked || picked.Count == 0) return;
            foreach (var p in picked) await AddAsync(new BucketItem { Title = p.Title, Emoji = p.Emoji, Category = p.Category });
            _toasts.Success(picked.Count == 1 ? "Added to your list" : $"{picked.Count} added to your list");
            return;
        }
        await AddAsync(new BucketItem { Title = idea.Title, Emoji = idea.Emoji, Category = idea.Category });
    }

    /// <summary>Ticking one off: when it was, a line about it and a photo — then a little celebration.</summary>
    [RelayCommand]
    private async Task MarkDone(BucketItem? item)
    {
        item ??= Selected;
        if (item == null) return;
        var dialog = new BucketDoneDialogViewModel(item);
        if (await _dialogs.ShowAsync(dialog) is not true) { OnPropertyChanged(nameof(SelectedStatus)); return; }
        _dirty.Add(item);
        await FlushAsync();
        if (dialog.PhotoChanged) await SavePhotoAsync(item);
        Apply();
        RefreshCategories();
        Celebrate?.Invoke();
        _toasts.Success(DoneCount == Total ? "That's the whole list — time for new ones!" : $"Done! {DoneCount} of {Total}");
    }

    [RelayCommand]
    private async Task NotDone(BucketItem? item)
    {
        item ??= Selected;
        if (item == null) return;
        item.Status = BucketStatus.Planned;
        item.DoneAt = null;
        _dirty.Add(item);
        await FlushAsync();
        Apply();
        RefreshCategories();
    }

    [RelayCommand]
    private async Task ChoosePhoto()
    {
        if (Selected is not { } item) return;
        var bytes = await PictureGallery.PickAsync(1600, true, "Bucket list");
        if (bytes == null) return;
        item.Photo = bytes;
        await SavePhotoAsync(item);
    }

    [RelayCommand]
    private async Task RemovePhoto()
    {
        if (Selected is not { } item) return;
        item.Photo = null;
        item.Thumb = null;
        await SavePhotoAsync(item);
    }

    private Task SavePhotoAsync(BucketItem item)
    {
        var photo = item.Photo == null ? null : ImageService.Resize(item.Photo, 1600, photo: true);
        var thumb = item.Photo == null ? null : ImageService.Resize(item.Photo, 420, photo: true);
        item.Thumb = thumb;
        _dirty.Remove(item);
        return _store.RunAsync(db =>
        {
            var row = db.BucketItems.AsTracking().FirstOrDefault(i => i.Id == item.Id);
            if (row == null) return;
            row.Photo = photo;
            row.Thumb = thumb;
            row.UpdatedAt = DateTime.Now;
            db.SaveChanges();
        });
    }

    [RelayCommand]
    private async Task Delete(BucketItem? item)
    {
        item ??= Selected;
        if (item == null) return;
        if (!await _dialogs.ConfirmAsync($"Remove “{item.DisplayTitle}”?", item.IsDone ? "Its memory (note and photo) goes too." : "From the list.", "Remove", danger: true)) return;
        _dirty.Remove(item);
        if (ReferenceEquals(Selected, item)) Selected = null;
        _all.Remove(item);
        await _store.DeleteAsync(item);
        RefreshCategories();
        Apply();
    }

    /// <summary>A countdown to the item's date (the countdowns strip, the dashboard and Today show it).</summary>
    [RelayCommand]
    private async Task CountDownTo(BucketItem? item)
    {
        item ??= Selected;
        if (item == null) return;
        var date = item.TargetDate ?? (item.TargetYear > 0 ? new DateTime(item.TargetYear, 1, 1) : DateTime.Today.AddMonths(3));
        var countdown = new Countdown { Title = item.DisplayTitle, Date = date, Emoji = item.Emoji, Color = item.Color };
        if (await _dialogs.ShowAsync(new CountdownDialogViewModel(countdown)) is not true) return;
        await _store.AddAsync(countdown);
        item.CountdownId = countdown.Id;
        if (item.TargetDate == null) item.TargetDate = countdown.Date;
        _dirty.Add(item);
        await FlushAsync();
        await LoadAsync();
    }

    // ----- countdowns -----

    [RelayCommand]
    private async Task NewCountdown()
    {
        var c = new Countdown();
        if (await _dialogs.ShowAsync(new CountdownDialogViewModel(c)) is not true) return;
        c.SortOrder = Countdowns.Count;
        await _store.AddAsync(c);
        await LoadAsync();
    }

    [RelayCommand]
    private async Task EditCountdown(Countdown? c)
    {
        if (c == null) return;
        var result = await _dialogs.ShowAsync(new CountdownDialogViewModel(c));
        if (result is "delete")
        {
            int cid = c.Id;
            // one entry in Recently deleted: putting it back links what counted down to it again
            await _store.BinAsync(c, db =>
            {
                db.BucketItems.IgnoreQueryFilters().Where(x => x.CountdownId == cid).ExecuteUpdate(s => s.SetProperty(x => x.CountdownId, (int?)null));
                db.Remove(c);
                db.SaveChanges();
            });
            foreach (var i in _all.Where(i => i.CountdownId == cid)) { i.CountdownId = null; _dirty.Add(i); }
            await FlushAsync();
        }
        else if (result is true) await _store.UpdateAsync(c);
        else return;
        await LoadAsync();
    }

    public void Dispose()
    {
        _saveTimer.Stop();
        if (Selected != null) Selected.PropertyChanged -= OnItemChanged;
    }
}
