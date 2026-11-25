using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Core;
using Satchel.Services;

namespace Satchel.ViewModels.Dialogs;

/// <summary>
/// Name, icon and colour for something you group with: a channel group in Videos, a category on the Games board.
/// Returns true (saved) or "delete" (from an existing one).
/// </summary>
public sealed partial class CategoryDialogViewModel : DialogViewModel
{
    private readonly Func<string, string?>? _validate;
    private readonly string? _saveText;

    public CategoryDialogViewModel(string heading, string hint, string placeholder, IReadOnlyList<string> icons, string name = "", string icon = "", string color = "teal",
        string? deleteText = null, Func<string, string?>? validate = null, string? saveText = null)
    {
        Heading = heading;
        Hint = hint;
        Placeholder = placeholder;
        Icons = icons;
        DeleteText = deleteText;
        _saveText = saveText;
        _validate = validate;
        _name = name;
        _icon = icon.Length > 0 ? icon : icons.FirstOrDefault() ?? "";
        _color = color;
    }

    public string Heading { get; }
    public string Hint { get; }
    public string Placeholder { get; }
    public IReadOnlyList<string> Icons { get; }
    public IReadOnlyList<ColorOption> Colors => Palettes.Tags;
    public string? DeleteText { get; }
    public bool CanDelete => DeleteText != null;
    public string SaveText => _saveText ?? (CanDelete ? "Save" : "Create");
    public override double DialogWidth => 500;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    private string _name;

    [ObservableProperty] private string _icon;
    [ObservableProperty] private string _color;
    [ObservableProperty] private string? _error;

    partial void OnNameChanged(string value) => Error = null;

    [RelayCommand]
    private void SetIcon(string? icon) => Icon = icon ?? "";

    [RelayCommand]
    private void SetColor(string? color)
    {
        if (color != null) Color = color;
    }

    private bool CanSave => !string.IsNullOrWhiteSpace(Name);

    [RelayCommand(CanExecute = nameof(CanSave))]
    private void Save()
    {
        Name = Name.Trim();
        if (_validate?.Invoke(Name) is { } problem) { Error = problem; return; }
        Close(true);
    }

    [RelayCommand]
    private void Delete() => Close("delete");

    /// <summary>Icons for channel groups.</summary>
    public static IReadOnlyList<string> GroupIcons { get; } =
    [
        Glyphs.Folder, Glyphs.Education, Glyphs.Book, Glyphs.Lightbulb, Glyphs.Code, Glyphs.Work, Glyphs.Music, Glyphs.Game, Glyphs.Video, Glyphs.Camera,
        Glyphs.Palette, Glyphs.Pen, Glyphs.Health, Glyphs.Heart, Glyphs.Star, Glyphs.Globe, Glyphs.Airplane, Glyphs.Car, Glyphs.Shop, Glyphs.Pulse
    ];

    /// <summary>Icons for the File vault's sections (1.5.0).</summary>
    public static IReadOnlyList<string> VaultIcons { get; } =
    [
        Glyphs.Folder, Glyphs.Slip, Glyphs.Cash, Glyphs.Lightning, Glyphs.Drop, Glyphs.Flame, Glyphs.Home, Glyphs.Car, Glyphs.Phone, Glyphs.Globe,
        Glyphs.Code, Glyphs.Work, Glyphs.Health, Glyphs.ContactInfo, Glyphs.Shield, Glyphs.Key, Glyphs.Vpn, Glyphs.Airplane, Glyphs.Education, Glyphs.Star
    ];

    /// <summary>Icons for the sections of your own in Watching (1.5.0).</summary>
    public static IReadOnlyList<string> WatchIcons { get; } =
    [
        Glyphs.Tag, Glyphs.Pause, Glyphs.Repeat, Glyphs.People, Glyphs.Star, Glyphs.HeartFilled, Glyphs.Flag, Glyphs.Clock, Glyphs.Monitor, Glyphs.Video,
        Glyphs.View, Glyphs.Bookmark, Glyphs.Important, Glyphs.Lightning, Glyphs.Education, Glyphs.Globe, Glyphs.Archive, Glyphs.Folder, Glyphs.Music, Glyphs.Home
    ];

    /// <summary>Icons for cheat sheets (1.5.17).</summary>
    public static IReadOnlyList<string> SheetIcons { get; } =
    [
        Glyphs.CheatSheet, Glyphs.Keyboard, Glyphs.Terminal, Glyphs.Code, Glyphs.Lightbulb, Glyphs.Sparkle, Glyphs.Database, Glyphs.Server, Glyphs.Cloud, Glyphs.Box,
        Glyphs.Globe, Glyphs.Search, Glyphs.Sheet, Glyphs.Document, Glyphs.Book, Glyphs.Palette, Glyphs.Camera, Glyphs.Music, Glyphs.Video, Glyphs.Game,
        Glyphs.Calculator, Glyphs.Education, Glyphs.Health, Glyphs.Food, Glyphs.Car, Glyphs.Airplane, Glyphs.Market, Glyphs.Diamond, Glyphs.Tools, Glyphs.Star
    ];

    /// <summary>Icons for game categories.</summary>
    public static IReadOnlyList<string> GameIcons { get; } =
    [
        Glyphs.Tag, Glyphs.Pause, Glyphs.Repeat, Glyphs.People, Glyphs.Star, Glyphs.HeartFilled, Glyphs.Flag, Glyphs.Clock, Glyphs.Lightning, Glyphs.Game,
        Glyphs.Puzzle, Glyphs.Education, Glyphs.Shop, Glyphs.Archive, Glyphs.Important, Glyphs.Monitor, Glyphs.Laptop, Glyphs.Globe, Glyphs.Bookmark, Glyphs.Folder
    ];
}
