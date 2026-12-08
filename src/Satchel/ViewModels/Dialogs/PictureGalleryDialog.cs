using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.DependencyInjection;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;

namespace Satchel.ViewModels.Dialogs;

/// <summary>
/// 2.0.0: Satchel's picture gallery — to choose one (wherever a picture is chosen: its latest first, or one from this
/// computer) or to look after them (Settings → Appearance: add some, rename, take one out).
/// </summary>
public sealed partial class PictureGalleryDialogViewModel : DialogViewModel
{
    /// <summary>The answer "one from this computer" (Windows' picker comes next).</summary>
    public sealed class FromThisComputer
    {
        public static readonly FromThisComputer Instance = new();
        private FromThisComputer() { }
    }

    private readonly DataStore _store;
    private readonly List<GalleryPicture> _all;

    public PictureGalleryDialogViewModel(DataStore store, IEnumerable<GalleryPicture> pictures, string usedFor = "", bool manage = false)
    {
        _store = store;
        _all = pictures.ToList();
        IsManaging = manage;
        UsedFor = usedFor;
        Filter();
    }

    public bool IsManaging { get; }
    public bool IsPicking => !IsManaging;
    public string UsedFor { get; }
    public override double DialogWidth => 720;

    public string Title => IsManaging ? "Your pictures" : "Choose a picture";

    public string Message => IsManaging
        ? "The pictures you've customised things with — covers, photos, icons, logos. They're kept in Satchel's data, and offered wherever a picture is chosen."
        : "One you've used before — or one from this computer (it's kept here too, for next time).";

    public ObservableCollection<GalleryPicture> Pictures { get; } = [];

    [ObservableProperty] private string _query = "";

    partial void OnQueryChanged(string value) => Filter();

    public bool ShowSearch => _all.Count > 12;
    public bool IsEmpty => _all.Count == 0;
    public bool HasNoMatch => _all.Count > 0 && Pictures.Count == 0;

    public string CountText => _all.Count switch
    {
        0 => "None yet — a picture you choose anywhere in Satchel comes in here.",
        1 => "1 picture",
        var n => $"{n} pictures"
    };

    private void Filter()
    {
        var q = Query.Trim();
        Pictures.Clear();
        foreach (var p in _all.Where(p => q.Length == 0 || p.DisplayName.Contains(q, StringComparison.CurrentCultureIgnoreCase)
                                          || p.UsedFor.Contains(q, StringComparison.CurrentCultureIgnoreCase)))
            Pictures.Add(p);
        OnPropertyChanged(nameof(HasNoMatch));
    }

    private void Changed()
    {
        Filter();
        OnPropertyChanged(nameof(CountText));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(ShowSearch));
    }

    [RelayCommand]
    private void Pick(GalleryPicture? picture)
    {
        if (picture != null && IsPicking) Close(picture);
    }

    [RelayCommand]
    private void PickFirst()
    {
        if (Pictures.FirstOrDefault() is { } first) Pick(first);
    }

    [RelayCommand]
    private void Computer() => Close(FromThisComputer.Instance);

#if DEBUG
    /// <summary>Tests: what Windows' picker would give for "Add pictures…" (null: nothing picked).</summary>
    public static Func<string[]?>? AddCatcher { get; set; }
#endif

    /// <summary>Several from this computer, into the gallery (the ones there already stay as they are).</summary>
    [RelayCommand]
    private async Task AddPictures()
    {
        string[]? paths;
#if DEBUG
        if (AddCatcher != null) paths = AddCatcher();
        else
#endif
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Pictures for the gallery",
                Filter = "Pictures|*.png;*.jpg;*.jpeg;*.jfif;*.bmp;*.gif;*.ico;*.tif;*.tiff;*.webp|All files|*.*",
                Multiselect = true
            };
            paths = dialog.ShowDialog() == true ? dialog.FileNames : null;
        }
        if (paths is not { Length: > 0 }) return;
        int added = 0, skipped = 0;
        foreach (var path in paths)
        {
            byte[] bytes;
            try { bytes = await System.IO.File.ReadAllBytesAsync(path); }
            catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException) { skipped++; continue; }
            var hash = PictureGallery.Hash(bytes);
            bool had = _all.Any(p => p.Hash == hash);
            var picture = await PictureGallery.AddAsync(_store, bytes, System.IO.Path.GetFileNameWithoutExtension(path));
            if (picture == null) { skipped++; continue; }
            if (had) continue;
            _all.Insert(0, picture);
            added++;
        }
        Changed();
        var toasts = App.Services?.GetService<ToastService>();
        if (added > 0) toasts?.Success((added == 1 ? "1 picture" : $"{added} pictures") + " added to the gallery" + (skipped > 0 ? $" — {skipped} weren't pictures Satchel can read" : ""));
        else if (skipped > 0) toasts?.Warning(skipped == 1 ? "That isn't a picture Satchel can read" : $"None of the {skipped} are pictures Satchel can read");
        else toasts?.Info(paths.Length == 1 ? "That picture is in the gallery already" : "They're in the gallery already");
    }

    [RelayCommand]
    private async Task Rename(GalleryPicture? picture)
    {
        if (picture == null || Host is not { } host) return;
        var name = await host.PromptAsync("Rename the picture", "Its name in the gallery (searched by it).", picture.Name, "A name", allowEmpty: true);
        if (name == null) return;
        await PictureGallery.RenameAsync(_store, picture, name);
        Filter();
    }

    /// <summary>Out of the gallery — what it was used for keeps its own copy. Undo puts it back.</summary>
    [RelayCommand]
    private async Task Remove(GalleryPicture? picture)
    {
        if (picture == null) return;
        var copy = await PictureGallery.RemoveAsync(_store, picture.Id);
        _all.Remove(picture);
        Changed();
        if (copy == null) return;
        App.Services?.GetService<ToastService>()?.Show($"{picture.DisplayName} is out of the gallery — what it's used for keeps it", ToastKind.Info, "Undo", async () =>
        {
            await PictureGallery.PutBackAsync(_store, copy);
            var back = (await PictureGallery.ListAsync(_store)).FirstOrDefault(p => p.Hash == copy.Hash);
            if (back == null || _all.Any(p => p.Hash == back.Hash)) return;
            _all.Insert(0, back);
            Changed();
        }, durationMs: 6000);
    }
}
