using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.EntityFrameworkCore;
using Microsoft.Win32;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels.Dialogs;

namespace Satchel.ViewModels;

/// <summary>A filter chip on the portfolio page.</summary>
public sealed partial class PortfolioChip(string key, string title) : ObservableObject
{
    public string Key { get; } = key;
    public string Title { get; } = title;
    [ObservableProperty] private bool _isSelected;
    [ObservableProperty] private int _count;
}

/// <summary>
/// Portfolio: the work you're proud of, with pictures, the story behind each piece, skills and links — exported as a small
/// website (for GitHub Pages or any host) or a PDF to send.
/// </summary>
public sealed partial class PortfolioViewModel : PageViewModel
{
    private const string ProfileKey = "portfolio.profile";
    private readonly INavigator _nav;
    private readonly DataStore _store;
    private readonly DialogService _dialogs;
    private readonly ToastService _toasts;
    private List<PortfolioItem> _all = [];
    private bool _loaded;

    public PortfolioViewModel(INavigator nav, DataStore store, DialogService dialogs, ToastService toasts)
    {
        _nav = nav;
        _store = store;
        _dialogs = dialogs;
        _toasts = toasts;
    }

    public override string Title => "Portfolio";

    public ObservableCollection<PortfolioItem> Visible { get; } = [];
    public ObservableCollection<PortfolioChip> Chips { get; } = [];
    public ObservableCollection<PortfolioImage> Images { get; } = [];

    [ObservableProperty] private PortfolioProfile _profile = new();
    [ObservableProperty] private PortfolioChip? _chip;
    [ObservableProperty] private string _search = "";
    [ObservableProperty] private PortfolioItem? _open;
    [ObservableProperty] private PortfolioImage? _viewing;
    [ObservableProperty] private BitmapSource? _viewingImage;
    [ObservableProperty] private bool _isBusy;
    /// <summary>The open piece's cover at full size.</summary>
    [ObservableProperty] private BitmapSource? _coverImage;

    public bool IsEmpty => _all.Count == 0;
    public bool IsFilterEmpty => !IsEmpty && Visible.Count == 0;
    public bool IsOpen => Open != null;
    public bool IsViewing => Viewing != null;
    public bool HasProfile => !Profile.IsEmpty;
    public bool HasImages => Images.Count > 0;
    public string ProfileName => Profile.Name.Trim().Length > 0 ? Profile.Name : "Your name";
    public string ProfileHeadline => Profile.Headline.Trim().Length > 0 ? Profile.Headline : "Add who you are and what you do — it heads the exported site.";
    public string ViewingText => Viewing == null ? "" : $"{Images.IndexOf(Viewing) + 1} of {Images.Count}";
    public List<string> Categories => _all.Select(i => i.Category.Trim()).Where(c => c.Length > 0).Distinct(StringComparer.CurrentCultureIgnoreCase).OrderBy(c => c).ToList();

    partial void OnSearchChanged(string value) => Refresh();
    partial void OnOpenChanged(PortfolioItem? value) => OnPropertyChanged(nameof(IsOpen));
    partial void OnViewingChanged(PortfolioImage? value)
    {
        OnPropertyChanged(nameof(IsViewing));
        OnPropertyChanged(nameof(ViewingText));
    }
    partial void OnProfileChanged(PortfolioProfile value)
    {
        OnPropertyChanged(nameof(HasProfile));
        OnPropertyChanged(nameof(ProfileName));
        OnPropertyChanged(nameof(ProfileHeadline));
    }

    public override async Task OnNavigatedToAsync(object? parameter)
    {
        if (!_loaded)
        {
            Profile = PortfolioProfile.Parse(await _store.GetSecureAsync(ProfileKey));
            await LoadAsync();
            _loaded = true;
        }
        if (parameter is int id && _all.FirstOrDefault(i => i.Id == id) is { } item) await OpenItem(item);
        else if (parameter is "new") await Add();
    }

    public override void OnNewShortcut() => _ = Add();

    public override bool OnEscape()
    {
        if (Viewing != null) { CloseImage(); return true; }
        if (Open != null) { CloseItem(); return true; }
        if (Search.Length > 0) { Search = ""; return true; }
        return false;
    }

    public override object? ReloadParameter => Open?.Id;

    public async Task LoadAsync()
    {
        var items = await _store.RunAsync(db => db.PortfolioItems.OrderBy(i => i.SortOrder).ThenByDescending(i => i.CreatedAt).ToList());
        // Cover thumbnails and picture counts only (the pictures themselves load when a piece opens).
        var thumbs = await _store.RunAsync(db => db.PortfolioImages.Select(i => new { i.Id, i.ItemId, i.SortOrder }).ToList());
        var coverIds = items.Select(i => i.CoverId ?? thumbs.Where(t => t.ItemId == i.Id).OrderBy(t => t.SortOrder).Select(t => (int?)t.Id).FirstOrDefault())
            .Where(x => x != null).Select(x => x!.Value).ToList();
        var covers = await _store.RunAsync(db => db.PortfolioImages.Where(i => coverIds.Contains(i.Id)).Select(i => new { i.Id, i.Thumb }).ToList());
        foreach (var item in items)
        {
            item.ImageCount = thumbs.Count(t => t.ItemId == item.Id);
            var coverId = item.CoverId ?? thumbs.Where(t => t.ItemId == item.Id).OrderBy(t => t.SortOrder).Select(t => (int?)t.Id).FirstOrDefault();
            item.CoverThumb = covers.FirstOrDefault(c => c.Id == coverId)?.Thumb;
        }
        _all = items;
        BuildChips();
        Refresh();
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(Categories));
        if (Open != null) Open = _all.FirstOrDefault(i => i.Id == Open.Id);
    }

    private void BuildChips()
    {
        var selected = Chip?.Key ?? "all";
        Chips.Clear();
        var live = _all.Where(i => i.Status != PortfolioStatus.Archived).ToList();
        Chips.Add(new PortfolioChip("all", "All") { Count = live.Count });
        if (live.Any(i => i.IsFeatured)) Chips.Add(new PortfolioChip("featured", "Featured") { Count = live.Count(i => i.IsFeatured) });
        foreach (var c in Categories) Chips.Add(new PortfolioChip("cat:" + c, c) { Count = live.Count(i => string.Equals(i.Category.Trim(), c, StringComparison.CurrentCultureIgnoreCase)) });
        if (live.Any(i => i.IsDraft)) Chips.Add(new PortfolioChip("drafts", "Drafts") { Count = live.Count(i => i.IsDraft) });
        if (_all.Any(i => i.IsArchived)) Chips.Add(new PortfolioChip("archived", "Archived") { Count = _all.Count(i => i.IsArchived) });
        Chip = Chips.FirstOrDefault(c => c.Key == selected) ?? Chips[0];
        foreach (var c in Chips) c.IsSelected = ReferenceEquals(c, Chip);
    }

    [RelayCommand]
    private void SelectChip(PortfolioChip? chip)
    {
        if (chip == null) return;
        Chip = chip;
        foreach (var c in Chips) c.IsSelected = ReferenceEquals(c, chip);
        Refresh();
    }

    private void Refresh()
    {
        var key = Chip?.Key ?? "all";
        IEnumerable<PortfolioItem> q = key switch
        {
            "archived" => _all.Where(i => i.IsArchived),
            "drafts" => _all.Where(i => i.IsDraft),
            "featured" => _all.Where(i => i.IsFeatured && !i.IsArchived),
            var k when k.StartsWith("cat:") => _all.Where(i => !i.IsArchived && string.Equals(i.Category.Trim(), k[4..], StringComparison.CurrentCultureIgnoreCase)),
            _ => _all.Where(i => !i.IsArchived)
        };
        var terms = Search.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (terms.Length > 0)
            q = q.Where(i => terms.All(t => $"{i.Title} {i.Subtitle} {i.Client} {i.Category} {i.Skills} {i.Description}".Contains(t, StringComparison.CurrentCultureIgnoreCase)));
        Visible.Clear();
        foreach (var i in q.OrderByDescending(i => i.IsFeatured).ThenBy(i => i.SortOrder)) Visible.Add(i);
        OnPropertyChanged(nameof(IsFilterEmpty));
    }

    // ----- pieces -----

    [RelayCommand]
    private async Task Add()
    {
        var dialog = new PortfolioItemDialogViewModel(null, Categories);
        if (await _dialogs.ShowAsync(dialog) is not true) return;
        var item = dialog.Apply();
        item.SortOrder = _all.Count == 0 ? 0 : _all.Min(i => i.SortOrder) - 1;
        await _store.AddAsync(item);
        await LoadAsync();
        await OpenItem(_all.FirstOrDefault(i => i.Id == item.Id));
        _toasts.Success("Added — drop pictures on it to fill the gallery");
    }

    /// <summary>A piece from a project in the Projects tab: its name, description, dates and tags come along.</summary>
    [RelayCommand]
    private async Task FromProject()
    {
        var projects = await _store.RunAsync(db => db.Projects.OrderByDescending(p => p.UpdatedAt).ToList());
        if (projects.Count == 0) { _toasts.Info("No projects yet — the Projects tab holds them"); return; }
        var options = projects.Select(p => new PickOption(p.Name, p.Status.ToString(), Glyphs.Projects, p, p.Color)).ToList();
        if (await _dialogs.ShowAsync(new PickDialogViewModel("Add work from a project", null, options, "Search projects")) is not PickOption { Value: Project project }) return;
        var template = new PortfolioItem
        {
            Title = project.Name, Description = project.Description, Skills = project.Tags, StartDate = project.StartDate, EndDate = project.CompletedAt ?? project.DueDate,
            Status = PortfolioStatus.Draft
        };
        var dialog = new PortfolioItemDialogViewModel(null, Categories, template);
        if (await _dialogs.ShowAsync(dialog) is not true) return;
        var item = dialog.Apply();
        item.ProjectId = project.Id;
        item.Color = project.Color;
        if (project.Cover is { Length: > 0 } cover)
        {
            await _store.AddAsync(item);
            await AddImageBytesAsync(item, cover, project.Name);
        }
        else await _store.AddAsync(item);
        await LoadAsync();
        await OpenItem(_all.FirstOrDefault(i => i.Id == item.Id));
    }

    [RelayCommand]
    private async Task Edit(PortfolioItem? item)
    {
        item ??= Open;
        if (item == null) return;
        var dialog = new PortfolioItemDialogViewModel(item, Categories);
        var result = await _dialogs.ShowAsync(dialog);
        if (result is "delete") { await Delete(item); return; }
        if (result is not true) return;
        dialog.Apply(item);
        item.Touch();
        await _store.UpdateAsync(item);
        await LoadAsync();
    }

    [RelayCommand]
    private async Task Delete(PortfolioItem? item)
    {
        item ??= Open;
        if (item == null) return;
        if (!await _dialogs.ConfirmAsync("Delete this work?", $"“{item.DisplayTitle}” and its {item.ImageCount} picture{(item.ImageCount == 1 ? "" : "s")} will be deleted.", "Delete", danger: true)) return;
        if (ReferenceEquals(Open, item)) CloseItem();
        await _store.BinAsync(item, db =>
        {
            db.PortfolioImages.Where(i => i.ItemId == item.Id).ExecuteDeleteSafe();
            db.PortfolioItems.Where(i => i.Id == item.Id).ExecuteDeleteSafe();
        });
        await LoadAsync();
        _toasts.Info("Deleted");
    }

    [RelayCommand]
    private async Task ToggleFeatured(PortfolioItem? item)
    {
        item ??= Open;
        if (item == null) return;
        item.IsFeatured = !item.IsFeatured;
        await _store.UpdateAsync(item);
        BuildChips();
        Refresh();
    }

    [RelayCommand] private Task MoveEarlier(PortfolioItem? item) => Move(item, -1);
    [RelayCommand] private Task MoveLater(PortfolioItem? item) => Move(item, 1);

    private async Task Move(PortfolioItem? item, int delta)
    {
        if (item == null) return;
        var ordered = _all.OrderBy(i => i.SortOrder).ToList();
        int at = ordered.IndexOf(item), to = at + delta;
        if (at < 0 || to < 0 || to >= ordered.Count) return;
        (ordered[at], ordered[to]) = (ordered[to], ordered[at]);
        for (int i = 0; i < ordered.Count; i++) ordered[i].SortOrder = i;
        await _store.SaveOrderAsync(ordered, i => i.SortOrder);
        Refresh();
    }

    // ----- one piece open -----

    [RelayCommand]
    private async Task OpenItem(PortfolioItem? item)
    {
        if (item == null) return;
        Open = item;
        await LoadImagesAsync(item);
    }

    [RelayCommand] private void CloseItem() { Open = null; Images.Clear(); CoverImage = null; CloseImage(); }

    private async Task LoadImagesAsync(PortfolioItem item)
    {
        var list = await _store.RunAsync(db => db.PortfolioImages.Where(i => i.ItemId == item.Id).OrderBy(i => i.SortOrder)
            .Select(i => new PortfolioImage { Id = i.Id, ItemId = i.ItemId, Thumb = i.Thumb, Caption = i.Caption, Width = i.Width, Height = i.Height, SortOrder = i.SortOrder, IsPrivate = i.IsPrivate, CreatedAt = i.CreatedAt })
            .ToList());
        if (!ReferenceEquals(Open, item)) return;
        int? cover = item.CoverId ?? list.FirstOrDefault()?.Id;
        foreach (var i in list) i.IsCover = i.Id == cover;
        Images.Clear();
        foreach (var i in list) Images.Add(i);
        OnPropertyChanged(nameof(HasImages));
        var data = cover is int c ? await _store.RunAsync(db => db.PortfolioImages.Where(i => i.Id == c).Select(i => i.Data).FirstOrDefault()) : null;
        if (ReferenceEquals(Open, item)) CoverImage = ImageService.ToBitmap(data);
    }

    /// <summary>Pictures dropped on the page: into the open piece, or a new piece when none is open.</summary>
    public async Task DropImagesAsync(IReadOnlyList<string> paths)
    {
        if (Open is { } item) { await AddImageFilesAsync(item, paths); return; }
        var dialog = new PortfolioItemDialogViewModel(null, Categories, new PortfolioItem { Title = Path.GetFileNameWithoutExtension(paths[0]).Replace('-', ' ').Replace('_', ' ') });
        if (await _dialogs.ShowAsync(dialog) is not true) return;
        var created = dialog.Apply();
        created.SortOrder = _all.Count == 0 ? 0 : _all.Min(i => i.SortOrder) - 1;
        await _store.AddAsync(created);
        await LoadAsync();
        Open = _all.FirstOrDefault(i => i.Id == created.Id);
        if (Open != null) await AddImageFilesAsync(Open, paths);
    }

    [RelayCommand]
    private async Task AddImages(PortfolioItem? item)
    {
        item ??= Open;
        if (item == null) return;
        var dialog = new OpenFileDialog { Title = "Add pictures", Multiselect = true, Filter = "Pictures|*.png;*.jpg;*.jpeg;*.jfif;*.webp;*.gif;*.bmp;*.tif;*.tiff|All files|*.*" };
        if (dialog.ShowDialog() != true) return;
        await AddImageFilesAsync(item, dialog.FileNames);
    }

    /// <summary>Pictures dropped on an open piece (or chosen in the dialog).</summary>
    public async Task AddImageFilesAsync(PortfolioItem item, IReadOnlyList<string> paths)
    {
        IsBusy = true;
        int added = 0;
        try
        {
            foreach (var path in paths.Where(ImageService.IsImageFile))
            {
                var bytes = await File.ReadAllBytesAsync(path);
                if (await AddImageBytesAsync(item, bytes, Path.GetFileNameWithoutExtension(path))) added++;
            }
        }
        finally { IsBusy = false; }
        if (added == 0) { _toasts.Warning("Those files aren't pictures Satchel can read"); return; }
        await LoadAsync();
        if (Open != null) await LoadImagesAsync(Open);
        _toasts.Success(added == 1 ? "Picture added" : $"{added} pictures added");
    }

    private async Task<bool> AddImageBytesAsync(PortfolioItem item, byte[] bytes, string caption)
    {
        var (full, thumb, size) = await Task.Run(() =>
        {
            var f = ImageService.Resize(bytes, 1800, photo: true);
            var t = ImageService.Resize(bytes, 640, photo: true);
            return (f, t, ImageService.PixelSize(f));
        });
        if (full == null || thumb == null) return false;
        double order = await _store.RunAsync(db => db.PortfolioImages.Where(i => i.ItemId == item.Id).Max(i => (double?)i.SortOrder) ?? 0) + 1;
        await _store.AddAsync(new PortfolioImage
        {
            ItemId = item.Id, Data = full, Thumb = thumb, Caption = "", Width = (int)(size?.Width ?? 0), Height = (int)(size?.Height ?? 0), SortOrder = order, IsPrivate = item.IsPrivate
        });
        return true;
    }

    [RelayCommand]
    private async Task SetCover(PortfolioImage? image)
    {
        if (image == null || Open is not { } item) return;
        item.CoverId = image.Id;
        await _store.UpdateAsync(item);
        foreach (var i in Images) i.IsCover = ReferenceEquals(i, image);
        item.CoverThumb = image.Thumb;
        var data = await _store.RunAsync(db => db.PortfolioImages.Where(i => i.Id == image.Id).Select(i => i.Data).FirstOrDefault());
        CoverImage = ImageService.ToBitmap(data);
    }

    [RelayCommand]
    private async Task DeleteImage(PortfolioImage? image)
    {
        if (image == null || Open is not { } item) return;
        bool cover = item.CoverId == image.Id;
        // one entry in Recently deleted: putting the picture back makes it the cover again, if it was
        await _store.BinAsync(image, db =>
        {
            db.PortfolioImages.Where(i => i.Id == image.Id).ExecuteDeleteSafe();
            if (cover) db.PortfolioItems.Where(i => i.Id == item.Id).ExecuteUpdate(s => s.SetProperty(i => i.CoverId, (int?)null));
        });
        if (cover) { item.CoverId = null; await _store.UpdateAsync(item); }
        if (ReferenceEquals(Viewing, image)) CloseImage();
        await LoadAsync();
        await LoadImagesAsync(item);
    }

    [RelayCommand]
    private async Task Caption(PortfolioImage? image)
    {
        if (image == null) return;
        var text = await _dialogs.PromptAsync("Caption", "A line under the picture on the exported site.", image.Caption, "What it shows", "Save");
        if (text == null) return;
        image.Caption = text.Trim();
        var caption = image.Caption;
        await _store.RunAsync(db =>
        {
            // Only the caption is written (the picture's bytes stay as they are).
            var row = new PortfolioImage { Id = image.Id, Caption = caption };
            db.Attach(row);
            db.Entry(row).Property(nameof(PortfolioImage.Caption)).IsModified = true;
            db.SaveChanges();
        });
    }

    [RelayCommand] private Task MoveImageEarlier(PortfolioImage? image) => MoveImage(image, -1);
    [RelayCommand] private Task MoveImageLater(PortfolioImage? image) => MoveImage(image, 1);

    private async Task MoveImage(PortfolioImage? image, int delta)
    {
        if (image == null) return;
        int at = Images.IndexOf(image), to = at + delta;
        if (at < 0 || to < 0 || to >= Images.Count) return;
        Images.Move(at, to);
        for (int i = 0; i < Images.Count; i++) Images[i].SortOrder = i;
        await _store.SaveOrderAsync(Images, i => i.SortOrder);
    }

    // ----- the picture viewer -----

    [RelayCommand]
    private async Task ViewImage(PortfolioImage? image)
    {
        if (image == null) return;
        Viewing = image;
        ViewingImage = ImageService.ToBitmap(image.Thumb);
        var data = await _store.RunAsync(db => db.PortfolioImages.Where(i => i.Id == image.Id).Select(i => i.Data).FirstOrDefault());
        if (ReferenceEquals(Viewing, image) && data != null) ViewingImage = ImageService.ToBitmap(data);
    }

    [RelayCommand] private Task NextImage() => StepImage(1);
    [RelayCommand] private Task PreviousImage() => StepImage(-1);

    private async Task StepImage(int delta)
    {
        if (Viewing == null || Images.Count == 0) return;
        int i = (Images.IndexOf(Viewing) + delta + Images.Count) % Images.Count;
        await ViewImage(Images[i]);
    }

    [RelayCommand] private void CloseImage() { Viewing = null; ViewingImage = null; }

    // ----- you and the exports -----

    [RelayCommand]
    private async Task EditProfile()
    {
        var dialog = new PortfolioProfileDialogViewModel(Profile, async () =>
        {
            var cv = await _store.RunAsync(db => db.Resumes.OrderByDescending(r => r.UpdatedAt).FirstOrDefault());
            return cv == null ? null : CvContent.Parse(cv.ContentJson).Person;
        });
        if (await _dialogs.ShowAsync(dialog) is not true) return;
        Profile = dialog.Profile;
        await _store.SetSecureAsync(ProfileKey, Profile.Serialize());
    }

    /// <summary>Published pieces (not drafts or archived), with all their pictures.</summary>
    private async Task<List<PortfolioPiece>> PiecesAsync()
    {
        var items = _all.Where(i => i.Status == PortfolioStatus.Published).OrderByDescending(i => i.IsFeatured).ThenBy(i => i.SortOrder).ToList();
        var ids = items.Select(i => i.Id).ToList();
        var images = await _store.RunAsync(db => db.PortfolioImages.Where(i => ids.Contains(i.ItemId)).OrderBy(i => i.SortOrder).ToList());
        return items.Select(i => new PortfolioPiece(i, images.Where(x => x.ItemId == i.Id).ToList())).ToList();
    }

    [RelayCommand]
    private async Task ExportSite()
    {
        var pieces = await PiecesAsync();
        if (pieces.Count == 0) { _toasts.Info("Nothing to export yet — drafts and archived work stay out of it"); return; }
        var dialog = new OpenFolderDialog { Title = "Choose a folder for the website" };
        if (dialog.ShowDialog() != true) return;
        var folder = Path.Combine(dialog.FolderName, PortfolioSite.Slug(Profile.Name.Trim().Length > 0 ? Profile.Name + " portfolio" : "portfolio"));
        IsBusy = true;
        try
        {
            await ExportSiteToAsync(folder, pieces);
            var index = Path.Combine(folder, "index.html");
            _toasts.Show($"The website is in {Path.GetFileName(folder)} — {pieces.Count} pieces", ToastKind.Success, "Open it", () =>
            {
                try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(index) { UseShellExecute = true }); } catch { }
            }, durationMs: 8000);
        }
        catch (Exception ex) { _toasts.Error("Couldn't write the website: " + ex.Message); }
        finally { IsBusy = false; }
    }

    public async Task<int> ExportSiteToAsync(string folder, List<PortfolioPiece>? pieces = null) =>
        await PortfolioSite.SaveAsync(Profile, pieces ?? await PiecesAsync(), folder);

    [RelayCommand]
    private async Task ExportPdf()
    {
        var pieces = await PiecesAsync();
        if (pieces.Count == 0) { _toasts.Info("Nothing to export yet — drafts and archived work stay out of it"); return; }
        var dialog = new SaveFileDialog { Title = "Save the portfolio as a PDF", FileName = FileVault.SafeFileName((Profile.Name.Trim().Length > 0 ? Profile.Name + " " : "") + "portfolio.pdf"), Filter = "PDF|*.pdf" };
        if (dialog.ShowDialog() != true) return;
        IsBusy = true;
        try
        {
            if (await ExportPdfToAsync(dialog.FileName, pieces))
                _toasts.Show("Saved the PDF", ToastKind.Success, "Open it", () =>
                {
                    try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(dialog.FileName) { UseShellExecute = true }); } catch { }
                });
            else _toasts.Error("The PDF couldn't be made");
        }
        finally { IsBusy = false; }
    }

    public async Task<bool> ExportPdfToAsync(string path, List<PortfolioPiece>? pieces = null)
    {
        var (html, assets) = PortfolioSite.Printable(Profile, pieces ?? await PiecesAsync());
        return await HtmlPdf.SaveAsync(html, path, "A4", assets);
    }
}

internal static class DeleteExtensions
{
    /// <summary>Deletes the rows a query finds, private or not (the row was visible to whoever asked).</summary>
    public static int ExecuteDeleteSafe<T>(this IQueryable<T> query) where T : class => query.IgnoreQueryFilters().ExecuteDelete();
}
