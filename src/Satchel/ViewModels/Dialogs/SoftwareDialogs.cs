using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using Satchel.Core;
using Satchel.Models;
using Satchel.Services;

namespace Satchel.ViewModels.Dialogs;

/// <summary>
/// An entry's icon (1.5.11): a picture of your own (any image, or the icon inside a program), one of Satchel's icons on a
/// colour — or back to the usual (the program's own icon, else its kind's). Returns true to keep it; <see cref="ApplyTo"/>.
/// </summary>
public sealed partial class SoftwareIconDialogViewModel : DialogViewModel
{
    public SoftwareIconDialogViewModel(SoftwareItem item)
    {
        Name = item.DisplayName;
        Preview = new SoftwareItem { Kind = item.Kind, Name = item.Name, Icon = item.Icon, Picture = item.Picture, Glyph = item.Glyph, Color = item.Color };
        Preview.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(SoftwareItem.Picture) or nameof(SoftwareItem.Glyph) or nameof(SoftwareItem.Color))
            {
                OnPropertyChanged(nameof(HasPicture));
                OnPropertyChanged(nameof(SelectedGlyph));
                OnPropertyChanged(nameof(SelectedColor));
                OnPropertyChanged(nameof(IsUsual));
            }
        };
    }

    public string Name { get; }
    /// <summary>The entry as it would look (not saved).</summary>
    public SoftwareItem Preview { get; }
    public override double DialogWidth => 580;
    public IReadOnlyList<ColorOption> Colors => Palettes.Tags;
    public bool HasPicture => Preview.HasPicture;
    public bool IsUsual => !Preview.HasOwnLook;
    public string UsualText => Preview.HasIcon ? "Its own icon" : "Its usual icon";
    public string SelectedGlyph => Preview.Glyph;

    /// <summary>The colour swatch picked ("" = its kind's).</summary>
    public string SelectedColor
    {
        get => Preview.Color;
        set
        {
            Preview.Color = value ?? "";
            OnPropertyChanged();
        }
    }

    [ObservableProperty] private string _problem = "";

    /// <summary>Icons that suit programs and scripts.</summary>
    public static IReadOnlyList<string> Icons { get; } =
    [
        Glyphs.Terminal, Glyphs.Code, Glyphs.Braces, Glyphs.Package, Glyphs.AppIcon, Glyphs.Puzzle, Glyphs.Database, Glyphs.Server, Glyphs.Cloud, Glyphs.Globe,
        Glyphs.Wifi, Glyphs.Vpn, Glyphs.Shield, Glyphs.Lock, Glyphs.Key, Glyphs.Lightning, Glyphs.Settings, Glyphs.Tools, Glyphs.Sliders, Glyphs.Sync,
        Glyphs.Refresh, Glyphs.Download, Glyphs.Upload, Glyphs.Archive, Glyphs.Save, Glyphs.Folder, Glyphs.Document, Glyphs.Pdf, Glyphs.Sheet, Glyphs.Photo,
        Glyphs.Camera, Glyphs.Video, Glyphs.Music, Glyphs.Game, Glyphs.Mail, Glyphs.Chat, Glyphs.Calendar, Glyphs.Clock, Glyphs.Timer, Glyphs.AreaChart,
        Glyphs.PieChart, Glyphs.Bug, Glyphs.Sparkle, Glyphs.Lightbulb, Glyphs.Calculator, Glyphs.Print, Glyphs.Usb, Glyphs.Monitor, Glyphs.Laptop, Glyphs.Phone,
        Glyphs.Power, Glyphs.Play, Glyphs.Home, Glyphs.Work, Glyphs.Flag, Glyphs.Target, Glyphs.Heart, Glyphs.Star, Glyphs.Coffee, Glyphs.Flame,
        Glyphs.Health, Glyphs.Education, Glyphs.Bank, Glyphs.Cash, Glyphs.Cart, Glyphs.Book, Glyphs.Pen, Glyphs.Palette
    ];

    [RelayCommand]
    private async Task PickPicture()
    {
        // 2.0.0: Satchel's picture gallery first; from this computer, a picture or the icon inside a program (kept there too)
        string? problem = null;
        var png = await PictureGallery.PickAsync(256, false, "Software", () =>
        {
            var dialog = new OpenFileDialog
            {
                Title = $"A picture for {Name}",
                Filter = "Pictures and programs|*.png;*.jpg;*.jpeg;*.jfif;*.bmp;*.gif;*.ico;*.tif;*.tiff;*.webp;*.exe;*.dll|All files|*.*"
            };
            if (dialog.ShowDialog() != true) return null;
            if (SoftwareService.PictureFromFile(dialog.FileName) is { } picture) return (picture, System.IO.Path.GetFileNameWithoutExtension(dialog.FileName));
            problem = "That file has no picture or icon in it.";
            return null;
        });
        if (png != null)
        {
            Preview.Picture = png;
            Problem = "";
        }
        else if (problem != null) Problem = problem;
    }

    /// <summary>A picture from a file: an image, or the icon inside a program, a .dll or an .ico.</summary>
    public bool UseFile(string path)
    {
        var png = SoftwareService.PictureFromFile(path);
        if (png == null)
        {
            Problem = "That file has no picture or icon in it.";
            return false;
        }
        Preview.Picture = png;
        Problem = "";
        return true;
    }

    [RelayCommand] private void RemovePicture() => Preview.Picture = null;

    /// <summary>One of Satchel's icons (it takes the picture's place, as in the Vault).</summary>
    [RelayCommand]
    private void SetGlyph(string? glyph)
    {
        Preview.Glyph = glyph ?? "";
        Preview.Picture = null;
    }

    [RelayCommand] private void ClearColor() => SelectedColor = "";

    /// <summary>Back to the usual: the program's own icon, else its kind's.</summary>
    [RelayCommand]
    private void Usual()
    {
        Preview.Picture = null;
        Preview.Glyph = "";
        SelectedColor = "";
    }

    [RelayCommand] private void Save() => Close(true);

    public void ApplyTo(SoftwareItem s)
    {
        s.Picture = Preview.Picture;
        s.Glyph = Preview.Glyph;
        s.Color = Preview.Color;
    }
}

/// <summary>An entry with a tick, in <see cref="SoftwarePickDialogViewModel"/>.</summary>
public sealed partial class SoftwarePickRow : ObservableObject
{
    public SoftwarePickRow(SoftwareItem item, bool isChecked)
    {
        Item = item;
        _isChecked = isChecked;
    }

    public SoftwareItem Item { get; }
    public string Name => Item.DisplayName;
    /// <summary>"Script · PowerShell · Backups · For Home · Ready" (1.5.12: the places it's for, when it isn't for every place).</summary>
    public string Line => string.Join(" · ", new[] { Item.KindName, Item.FlavorName, Item.Category.Trim(),
            Item.HasPlaceTags ? "For " + string.Join(", ", Item.PlaceTags.Select(t => t.Name)) : "", Item.HereText }
        .Where(t => t.Length > 0).Distinct());

    [ObservableProperty] private bool _isChecked;
    /// <summary>It can move up or down among the ticked ones (when the order counts).</summary>
    [ObservableProperty] private bool _canMove;
}

/// <summary>
/// Ticks for Software entries (1.5.11): what's on a list — or the scripts on the dashboard, in their order, shown as tiles or
/// rows. Returns the ticked entries' ids, in order.
/// </summary>
public sealed partial class SoftwarePickDialogViewModel : DialogViewModel
{
    private readonly List<SoftwarePickRow> _all;

    public SoftwarePickDialogViewModel(string heading, string hint, IEnumerable<SoftwareItem> items, IEnumerable<int> chosen, string saveText,
        bool canOrder = false, string? layout = null)
    {
        Heading = heading;
        Hint = hint;
        SaveText = saveText;
        CanOrder = canOrder;
        _layout = layout ?? "";
        var list = items.ToList();
        var ids = chosen.ToList();
        // the ticked ones first, in their order; then the rest by kind and name
        _all = ids.Select(id => list.FirstOrDefault(s => s.Id == id)).OfType<SoftwareItem>().Select(s => new SoftwarePickRow(s, true))
            .Concat(list.Where(s => !ids.Contains(s.Id)).OrderBy(s => s.Kind).ThenBy(s => s.DisplayName, StringComparer.CurrentCultureIgnoreCase)
                .Select(s => new SoftwarePickRow(s, false)))
            .ToList();
        foreach (var row in _all) row.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(SoftwarePickRow.IsChecked)) Count(); };
        Filter();
        Count();
    }

    public string Heading { get; }
    public string Hint { get; }
    public string SaveText { get; }
    /// <summary>The ticked ones' order counts (the dashboard's scripts).</summary>
    public bool CanOrder { get; }
    public ObservableCollection<SoftwarePickRow> Rows { get; } = [];
    public override double DialogWidth => 640;
    public bool ShowLayout => Layout.Length > 0;
    public bool IsTiles => Layout == "tiles";
    public bool IsRows => Layout == "list";
    public bool IsEmpty => Rows.Count == 0;
    public bool ShowSearch => _all.Count > 8;

    [ObservableProperty] private string _query = "";
    [ObservableProperty] private int _checkedCount;
    [ObservableProperty] private string _layout;

    public string CountText => CheckedCount switch { 0 => "Nothing ticked", 1 => "1 ticked", var n => $"{n} ticked" };

    partial void OnQueryChanged(string value) => Filter();
    partial void OnCheckedCountChanged(int value) => OnPropertyChanged(nameof(CountText));

    partial void OnLayoutChanged(string value)
    {
        OnPropertyChanged(nameof(IsTiles));
        OnPropertyChanged(nameof(IsRows));
    }

    private void Count()
    {
        CheckedCount = _all.Count(r => r.IsChecked);
        foreach (var r in _all) r.CanMove = CanOrder && r.IsChecked && Query.Length == 0;
    }

    private void Filter()
    {
        var words = Query.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        Rows.Clear();
        foreach (var r in _all.Where(r => words.All(w => r.Name.Contains(w, StringComparison.CurrentCultureIgnoreCase) || r.Line.Contains(w, StringComparison.CurrentCultureIgnoreCase))))
            Rows.Add(r);
        foreach (var r in _all) r.CanMove = CanOrder && r.IsChecked && Query.Length == 0;
        OnPropertyChanged(nameof(IsEmpty));
    }

    /// <summary>Moves a ticked one before the ticked one above it.</summary>
    [RelayCommand]
    private void MoveUp(SoftwarePickRow? row) => Move(row, -1);

    [RelayCommand]
    private void MoveDown(SoftwarePickRow? row) => Move(row, 1);

    private void Move(SoftwarePickRow? row, int by)
    {
        if (row is not { IsChecked: true }) return;
        var ticked = _all.Where(r => r.IsChecked).ToList();
        int i = ticked.IndexOf(row), j = i + by;
        if (i < 0 || j < 0 || j >= ticked.Count) return;
        int a = _all.IndexOf(row), b = _all.IndexOf(ticked[j]);
        (_all[a], _all[b]) = (_all[b], _all[a]);
        Filter();
    }

    [RelayCommand] private void SetLayout(string? layout) => Layout = layout == "list" ? "list" : "tiles";

    [RelayCommand] private void Save() => Close(_all.Where(r => r.IsChecked).Select(r => r.Item.Id).ToList());

    /// <summary>The rows (for tests).</summary>
    public IReadOnlyList<SoftwarePickRow> AllRows => _all;
}

/// <summary>A program in Windows' list, in the scan: tick it to add it to Software.</summary>
public sealed partial class SoftwareScanRow : ObservableObject
{
    public SoftwareScanRow(InstalledProgram program, bool isTracked)
    {
        Program = program;
        IsTracked = isTracked;
    }

    public InstalledProgram Program { get; }
    /// <summary>Software has it already.</summary>
    public bool IsTracked { get; }
    public string Name => Program.Name;
    public string Line => Program.Line;

    [ObservableProperty] private bool _isChecked;
}

/// <summary>
/// "Scan this PC" (1.5.10): what Windows lists as installed on this computer — nothing is changed, only read. Tick what you
/// want to keep track of; it comes into Software as installed at this place. Returns the ticked programs.
/// </summary>
public sealed partial class SoftwareScanDialogViewModel : DialogViewModel
{
    private readonly List<SoftwareScanRow> _all;

    public SoftwareScanDialogViewModel(IEnumerable<InstalledProgram> programs, Func<InstalledProgram, bool> isTracked, string? place, string computer)
    {
        _all = programs.Select(p => new SoftwareScanRow(p, isTracked(p))).ToList();
        foreach (var row in _all) row.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(SoftwareScanRow.IsChecked)) Count(); };
        Subtitle = $"{_all.Count} programs on {computer}" + (place != null ? $" ({place})" : "") + $" · {_all.Count(r => r.IsTracked)} in Software already. Nothing is changed — Satchel only reads Windows' list.";
        Filter();
    }

    public string Subtitle { get; }
    public ObservableCollection<SoftwareScanRow> Rows { get; } = [];
    public override double DialogWidth => 680;

    [ObservableProperty] private string _query = "";
    [ObservableProperty] private bool _hideTracked = true;
    [ObservableProperty] private int _checkedCount;

    public string AddText => CheckedCount switch { 0 => "Add", 1 => "Add 1 program", _ => $"Add {CheckedCount} programs" };
    public bool CanAdd => CheckedCount > 0;
    public bool IsEmpty => Rows.Count == 0;

    partial void OnQueryChanged(string value) => Filter();
    partial void OnHideTrackedChanged(bool value) => Filter();

    partial void OnCheckedCountChanged(int value)
    {
        OnPropertyChanged(nameof(AddText));
        OnPropertyChanged(nameof(CanAdd));
        AddCommand.NotifyCanExecuteChanged();
    }

    private void Count() => CheckedCount = _all.Count(r => r.IsChecked);

    private void Filter()
    {
        var words = Query.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        Rows.Clear();
        foreach (var r in _all.Where(r => (!HideTracked || !r.IsTracked) && words.All(w => r.Name.Contains(w, StringComparison.CurrentCultureIgnoreCase)
                                                                                         || r.Program.Publisher.Contains(w, StringComparison.CurrentCultureIgnoreCase))))
            Rows.Add(r);
        OnPropertyChanged(nameof(IsEmpty));
    }

    /// <summary>Ticks (or unticks) everything shown.</summary>
    [RelayCommand]
    private void TickShown()
    {
        bool tick = Rows.Any(r => !r.IsChecked && !r.IsTracked);
        foreach (var r in Rows.Where(r => !r.IsTracked)) r.IsChecked = tick;
    }

    [RelayCommand(CanExecute = nameof(CanAdd))]
    private void Add() => Close(_all.Where(r => r.IsChecked).Select(r => r.Program).ToList());

    /// <summary>The rows (for tests).</summary>
    public IReadOnlyList<SoftwareScanRow> AllRows => _all;
}
