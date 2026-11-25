using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Core;
using Satchel.Models;
using Satchel.Services;

namespace Satchel.ViewModels.Dialogs;

/// <summary>
/// A bookmark card's own look (1.4.9): its style (or the page's), an accent colour, a badge instead of the site's icon, its
/// picture (the site's, one you pick, or none), what shows on it, and its group. Returns true when saved.
/// </summary>
public sealed partial class BookmarkCardDialogViewModel : DialogViewModel
{
    public BookmarkCardDialogViewModel(Bookmark b, IReadOnlyList<string> groups, string pageStyle)
    {
        Groups = groups;
        var pageName = pageStyle switch { "compact" => "compact", "tile" => "tile", "image" => "picture", _ => "full" };
        Styles =
        [
            new("", $"Like the page ({pageName})"), new("full", "Full"), new("compact", "Compact"), new("tile", "Tile"), new("image", "Picture")
        ];
        _title = b.Title;
        _style = b.CardStyle;
        _color = b.Color.Length > 0 ? b.Color : "slate";
        _badge = b.Badge;
        _hideImage = b.HideImage;
        _hideDescription = b.HideDescription;
        _showNotes = b.ShowNotes;
        _folder = b.Folder;
        _image = b.Image;
        _customImage = b.CustomImage;
        Domain = b.Domain;
    }

    public override double DialogWidth => 560;
    public IReadOnlyList<string> Groups { get; }
    public IReadOnlyList<Choice<string>> Styles { get; }
    public IReadOnlyList<ColorOption> Colors => Palettes.Tags;
    public string Domain { get; }

    /// <summary>Quick badges (simple symbols draw well; colour emoji come out in one colour).</summary>
    public IReadOnlyList<string> Badges { get; } = ["★", "♠", "♥", "♦", "♣", "✓", "⚑", "☕", "✎", "♫", "⌂", "$", "€", "1", "2", "3"];

    [ObservableProperty] private string _title;
    [ObservableProperty] private string _style;
    [ObservableProperty] private string _color;
    [ObservableProperty] private string _badge;
    [ObservableProperty] private bool _hideImage;
    [ObservableProperty] private bool _hideDescription;
    [ObservableProperty] private bool _showNotes;
    [ObservableProperty] private string _folder;
    [ObservableProperty] private byte[]? _image;
    [ObservableProperty] private bool _customImage;
    /// <summary>The site's own picture is wanted back (fetched again after saving).</summary>
    public bool RefetchImage { get; private set; }

    public bool HasImage => Image != null && !HideImage;
    public string PictureText => HideImage ? "No picture on the card" : Image == null ? "No picture yet (the site has none, or it wasn't fetched)" : CustomImage ? "Your picture" : "The site's picture";
    partial void OnImageChanged(byte[]? value) { OnPropertyChanged(nameof(HasImage)); OnPropertyChanged(nameof(PictureText)); }
    partial void OnHideImageChanged(bool value) { OnPropertyChanged(nameof(HasImage)); OnPropertyChanged(nameof(PictureText)); }
    partial void OnCustomImageChanged(bool value) => OnPropertyChanged(nameof(PictureText));

    [RelayCommand] private void SetStyle(string? s) => Style = s ?? "";
    [RelayCommand] private void SetColor(string? c) { if (c != null) Color = c; }
    [RelayCommand] private void SetBadge(string? b) => Badge = b ?? "";
    [RelayCommand] private void ClearBadge() => Badge = "";

    [RelayCommand]
    private void PickPicture()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = "A picture for the card", Filter = "Pictures|*.png;*.jpg;*.jpeg;*.gif;*.bmp;*.webp;*.tif;*.tiff|All files|*.*" };
        if (dialog.ShowDialog() != true) return;
        try
        {
            var data = File.ReadAllBytes(dialog.FileName);
            Image = ImageService.Resize(data, 640, photo: true);
            CustomImage = true;
            HideImage = false;
            RefetchImage = false;
        }
        catch (Exception ex)
        {
            App.Log("Bookmark picture", ex);
        }
    }

    [RelayCommand]
    private void SitePicture()
    {
        HideImage = false;
        CustomImage = false;
        RefetchImage = true;
    }

    [RelayCommand] private void NoPicture() => HideImage = true;

    [RelayCommand] private void Save() => Close(true);

    public void Apply(Bookmark b)
    {
        if (Title.Trim().Length > 0) b.Title = Title.Trim();
        b.CardStyle = Style;
        b.Color = Color;
        b.Badge = Badge.Trim().Length > 4 ? Badge.Trim()[..4] : Badge.Trim();
        b.HideImage = HideImage;
        b.HideDescription = HideDescription;
        b.ShowNotes = ShowNotes;
        b.Folder = Folder.Trim();
        b.CustomImage = CustomImage;
        if (CustomImage) b.Image = Image;
    }
}
