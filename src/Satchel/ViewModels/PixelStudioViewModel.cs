using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.EntityFrameworkCore;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;

namespace Satchel.ViewModels;

/// <summary>A layer in the side list (top first).</summary>
public sealed partial class PixelLayerRow : ObservableObject
{
    public required PixelLayer Layer { get; init; }
    public required int Index { get; init; }
    [ObservableProperty] private bool _isCurrent;
}

/// <summary>A frame in the strip along the bottom.</summary>
public sealed partial class PixelFrameRow : ObservableObject
{
    public required int Index { get; init; }
    public int Number => Index + 1;
    [ObservableProperty] private BitmapSource? _image;
    [ObservableProperty] private bool _isCurrent;
}

/// <summary>
/// Pixel studio (1.5.7): a gallery of sprites; open one to draw it pixel by pixel — tools, two colours, a palette,
/// layers, frames with onion skin and playback, undo — and save it as a PNG, a sprite sheet or an animated GIF, or put it
/// on a board. Edits save after a pause (the gallery's copies don't carry the pixels, so the open one saves its columns).
/// </summary>
public sealed partial class PixelStudioViewModel : PageViewModel, IDisposable
{
    private readonly INavigator _nav;
    private readonly DataStore _store;
    private readonly DialogService _dialogs;
    private readonly ToastService _toasts;
    private readonly DispatcherTimer _saveTimer, _playTimer, _thumbTimer;
    private bool _dirty, _loaded, _syncingColor;

    public static readonly string[] SpriteColumns =
    [
        nameof(Sprite.Name), nameof(Sprite.Width), nameof(Sprite.Height), nameof(Sprite.Fps), nameof(Sprite.FrameCount),
        nameof(Sprite.DataJson), nameof(Sprite.Thumb), nameof(Entity.UpdatedAt)
    ];

    public PixelStudioViewModel(INavigator nav, DataStore store, DialogService dialogs, ToastService toasts)
    {
        _nav = nav;
        _store = store;
        _dialogs = dialogs;
        _toasts = toasts;
        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
        _saveTimer.Tick += async (_, _) => { _saveTimer.Stop(); await SaveAsync(); };
        _thumbTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _thumbTimer.Tick += (_, _) => { _thumbTimer.Stop(); RefreshFrameImages(); };
        _playTimer = new DispatcherTimer();
        _playTimer.Tick += (_, _) => { if (Doc != null && Doc.Frames.Count > 1) Frame = (Frame + 1) % Doc.Frames.Count; };
        foreach (var hex in PixelPalettes.All[0].Colors) Palette.Add(hex);
        SyncSliders();
    }

    public override string Title => "Pixel studio";

    public ObservableCollection<Sprite> Sprites { get; } = [];
    public ObservableCollection<string> Palette { get; } = [];
    public ObservableCollection<PixelLayerRow> Layers { get; } = [];
    public ObservableCollection<PixelFrameRow> Frames { get; } = [];
    public IReadOnlyList<PixelPalettes.Palette> Presets => PixelPalettes.All;
    public static IReadOnlyList<int> Sizes { get; } = [16, 24, 32, 48, 64, 128];

    [ObservableProperty] private Sprite? _current;
    [ObservableProperty] private PixelDoc? _doc;
    /// <summary>pencil, eraser, fill, line, rect, ellipse, picker, move.</summary>
    [ObservableProperty] private string _tool = "pencil";
    [ObservableProperty] private uint _primary = 0xFF14141E;
    [ObservableProperty] private uint _secondary;
    [ObservableProperty] private string _primaryHex = "#14141E";
    [ObservableProperty] private double _hue;
    [ObservableProperty] private double _saturation;
    [ObservableProperty] private double _brightness;
    [ObservableProperty] private bool _filled;
    [ObservableProperty] private bool _mirror;
    [ObservableProperty] private bool _showGrid = true;
    [ObservableProperty] private bool _onion;
    [ObservableProperty] private double _zoom = 12;
    [ObservableProperty] private int _frame;
    [ObservableProperty] private int _layer;
    /// <summary>Bumped when the pixels changed from here (layers, frames, undo): the canvas draws again.</summary>
    [ObservableProperty] private int _revision;
    [ObservableProperty] private bool _isPlaying;
    [ObservableProperty] private string _hoverText = "";

    public bool IsGallery => Current == null;
    public bool IsEditing => Current != null;
    public bool HasSprites => Sprites.Count > 0;
    public bool CanUndo => Doc?.History.CanUndo == true;
    public bool CanRedo => Doc?.History.CanRedo == true;
    public string UndoTip => Doc?.History.UndoText is { } t ? $"Undo {t.ToLowerInvariant()} (Ctrl+Z)" : "Undo (Ctrl+Z)";
    public string RedoTip => Doc?.History.RedoText is { } t ? $"Redo {t.ToLowerInvariant()} (Ctrl+Y)" : "Redo (Ctrl+Y)";
    public SolidColorBrush PrimaryBrush => Brush(Primary);
    public SolidColorBrush SecondaryBrush => Brush(Secondary);
    public bool SecondaryIsClear => Secondary >> 24 == 0;
    public string FrameText => Doc == null ? "" : $"Frame {Frame + 1} of {Doc.Frames.Count}";
    public int Fps
    {
        get => Current?.Fps ?? 8;
        set
        {
            if (Current == null || Current.Fps == Math.Clamp(value, 1, 30)) return;
            Current.Fps = Math.Clamp(value, 1, 30);
            OnPropertyChanged();
            if (IsPlaying) _playTimer.Interval = TimeSpan.FromMilliseconds(1000.0 / Current.Fps);
            MarkDirty();
        }
    }

    /// <summary>The view fits the sprite in the window / zooms (it owns the canvas).</summary>
    public event Action<string>? ViewRequested;

    private static SolidColorBrush Brush(uint c)
    {
        var b = new SolidColorBrush(PixelRender.ToColor(c));
        b.Freeze();
        return b;
    }

    partial void OnCurrentChanged(Sprite? value)
    {
        OnPropertyChanged(nameof(IsGallery));
        OnPropertyChanged(nameof(IsEditing));
        OnPropertyChanged(nameof(Fps));
    }

    partial void OnDocChanged(PixelDoc? oldValue, PixelDoc? newValue)
    {
        if (oldValue != null) oldValue.History.Changed -= OnHistoryChanged;
        if (newValue != null) newValue.History.Changed += OnHistoryChanged;
        OnHistoryChanged();
    }

    private void OnHistoryChanged()
    {
        OnPropertyChanged(nameof(CanUndo));
        OnPropertyChanged(nameof(CanRedo));
        OnPropertyChanged(nameof(UndoTip));
        OnPropertyChanged(nameof(RedoTip));
    }

    partial void OnPrimaryChanged(uint value)
    {
        OnPropertyChanged(nameof(PrimaryBrush));
        _syncingColor = true;
        PrimaryHex = PixelRender.Hex(value);
        _syncingColor = false;
        SyncSliders();
    }

    partial void OnSecondaryChanged(uint value)
    {
        OnPropertyChanged(nameof(SecondaryBrush));
        OnPropertyChanged(nameof(SecondaryIsClear));
    }

    partial void OnPrimaryHexChanged(string value)
    {
        if (_syncingColor) return;
        var parsed = PixelRender.Parse(value, 0);
        if (parsed != 0 && parsed != Primary) Primary = parsed;
    }

    private void SyncSliders()
    {
        if (_syncingColor) return;
        _syncingColor = true;
        (Hue, Saturation, Brightness) = PixelRender.ToHsv(Primary);
        _syncingColor = false;
    }

    partial void OnHueChanged(double value) => FromSliders();
    partial void OnSaturationChanged(double value) => FromSliders();
    partial void OnBrightnessChanged(double value) => FromSliders();

    private void FromSliders()
    {
        if (_syncingColor) return;
        _syncingColor = true;
        Primary = PixelRender.FromHsv(Hue, Saturation, Brightness);
        PrimaryHex = PixelRender.Hex(Primary);
        _syncingColor = false;
    }

    partial void OnFrameChanged(int value)
    {
        foreach (var f in Frames) f.IsCurrent = f.Index == value;
        OnPropertyChanged(nameof(FrameText));
    }

    partial void OnLayerChanged(int value)
    {
        foreach (var l in Layers) l.IsCurrent = l.Index == value;
    }

    // ----- the gallery -----

    public override async Task OnNavigatedToAsync(object? parameter)
    {
        if (!_loaded) await LoadAsync();
        switch (parameter)
        {
            case "new": await NewSprite(32); break;
            case "example": await TryExample(); break;
            case int id when Sprites.FirstOrDefault(s => s.Id == id) is { } sprite: await OpenSprite(sprite); break;
        }
    }

    public override async Task OnNavigatedFromAsync()
    {
        Stop();
        await SaveAsync();
    }

    public override Task FlushAsync() => SaveAsync();

    public override object? ReloadParameter => Current?.Id;

    public override void OnNewShortcut()
    {
        if (IsGallery) _ = NewSprite(32);
        else AddFrameCommand.Execute(null);
    }

    public override bool OnEscape()
    {
        if (IsPlaying) { Stop(); return true; }
        if (IsEditing) { _ = CloseSprite(); return true; }
        return false;
    }

    private async Task LoadAsync()
    {
        // the gallery: everything but the pixels
        var list = await _store.RunAsync(db => db.Sprites.OrderBy(s => s.SortOrder).ThenByDescending(s => s.UpdatedAt).Select(s => new Sprite
        {
            Id = s.Id, Name = s.Name, Width = s.Width, Height = s.Height, Fps = s.Fps, FrameCount = s.FrameCount, Thumb = s.Thumb,
            SortOrder = s.SortOrder, CreatedAt = s.CreatedAt, UpdatedAt = s.UpdatedAt, IsPrivate = s.IsPrivate
        }).ToList());
        Sprites.Clear();
        foreach (var s in list) Sprites.Add(s);
        _loaded = true;
        OnPropertyChanged(nameof(HasSprites));
    }

    [RelayCommand]
    private async Task NewSprite(int size)
    {
        size = size <= 0 ? 32 : Math.Clamp(size, 4, PixelDoc.MaxSize);
        var doc = PixelDoc.Blank(size, size);
        var sprite = new Sprite { Name = "", Width = size, Height = size, DataJson = doc.ToJson(Palette), Thumb = PixelRender.Thumb(doc) };
        await _store.AddAsync(sprite);
        Sprites.Insert(0, sprite);
        OnPropertyChanged(nameof(HasSprites));
        Open(sprite, doc, [.. Palette]);
    }

    [RelayCommand]
    private async Task TryExample()
    {
        var (doc, palette) = PixelExamples.Slime();
        var sprite = new Sprite { Name = "Bouncy slime", Width = doc.Width, Height = doc.Height, Fps = 6, FrameCount = doc.Frames.Count, DataJson = doc.ToJson(palette), Thumb = PixelRender.Thumb(doc) };
        await _store.AddAsync(sprite);
        Sprites.Insert(0, sprite);
        OnPropertyChanged(nameof(HasSprites));
        Open(sprite, doc, palette);
        _toasts.Info("An example sprite: two layers and four frames — press Play");
    }

    [RelayCommand]
    private async Task OpenSprite(Sprite? sprite)
    {
        if (sprite == null) return;
        await SaveAsync();
        var json = await _store.RunAsync(db => db.Sprites.Where(s => s.Id == sprite.Id).Select(s => s.DataJson).FirstOrDefault());
        var doc = PixelDoc.FromJson(json, sprite.Width, sprite.Height, out var palette);
        sprite.DataJson = json ?? "";
        Open(sprite, doc, palette.Count > 0 ? palette : [.. PixelPalettes.All[0].Colors]);
    }

    private void Open(Sprite sprite, PixelDoc doc, IReadOnlyList<string> palette)
    {
        Stop();
        Palette.Clear();
        foreach (var hex in palette) Palette.Add(hex);
        Frame = 0;
        Layer = Math.Max(0, doc.Layers.Count - 1);
        Doc = doc;
        Current = sprite;
        RebuildLayers();
        RebuildFrames();
        Revision++;
        _dirty = false;
    }

    [RelayCommand]
    private async Task CloseSprite()
    {
        Stop();
        await SaveAsync();
        Current = null;
        Doc = null;
        Layers.Clear();
        Frames.Clear();
    }

    [RelayCommand]
    private async Task DeleteSprite(Sprite? sprite)
    {
        sprite ??= Current;
        if (sprite == null) return;
        if (ReferenceEquals(sprite, Current)) { Stop(); _dirty = false; Current = null; Doc = null; }
        var whole = await _store.RunAsync(db => db.Sprites.FirstOrDefault(s => s.Id == sprite.Id)) ?? sprite;
        await _store.BinAsync(whole, db => db.Sprites.Where(s => s.Id == sprite.Id).ExecuteDelete());
        Sprites.Remove(sprite);
        OnPropertyChanged(nameof(HasSprites));
        _toasts.Show($"Deleted {whole.DisplayName}", ToastKind.Info, "Undo", () => _ = UndoDeleteAsync(whole), 6000);
    }

    private async Task UndoDeleteAsync(Sprite sprite)
    {
        await _store.AddAsync(sprite);
        await LoadAsync();
    }

    [RelayCommand]
    private async Task DuplicateSprite()
    {
        if (Current is not { } sprite || Doc is not { } doc) return;
        await SaveAsync();
        var copy = new Sprite
        {
            Name = sprite.DisplayName + " copy", Width = sprite.Width, Height = sprite.Height, Fps = sprite.Fps, FrameCount = doc.Frames.Count,
            DataJson = doc.ToJson(Palette), Thumb = PixelRender.Thumb(doc)
        };
        await _store.AddAsync(copy);
        Sprites.Insert(0, copy);
        await OpenSprite(copy);
    }

    // ----- saving -----

    /// <summary>The pixels changed: save in a moment, and redraw the frame strip.</summary>
    public void MarkDirty()
    {
        if (Current == null) return;
        _dirty = true;
        _saveTimer.Stop();
        _saveTimer.Start();
        _thumbTimer.Stop();
        _thumbTimer.Start();
    }

    public async Task SaveAsync()
    {
        _saveTimer.Stop();
        if (!_dirty || Current is not { } sprite || Doc is not { } doc) return;
        _dirty = false;
        sprite.DataJson = doc.ToJson(Palette);
        sprite.Thumb = PixelRender.Thumb(doc);
        sprite.FrameCount = doc.Frames.Count;
        sprite.UpdatedAt = DateTime.Now;
        await _store.SaveColumnsAsync(sprite, SpriteColumns);
    }

    // ----- tools and colours -----

    [RelayCommand]
    private void SetTool(string? tool)
    {
        if (!string.IsNullOrEmpty(tool)) Tool = tool;
    }

    [RelayCommand]
    private void SwapColors() => (Primary, Secondary) = (Secondary == 0 ? 0xFFFFFFFF : Secondary, Primary);

    [RelayCommand]
    private void PickColor(string? hex)
    {
        if (!string.IsNullOrEmpty(hex)) Primary = PixelRender.Parse(hex, Primary);
    }

    [RelayCommand]
    private void PickSecondary(string? hex)
    {
        if (!string.IsNullOrEmpty(hex)) Secondary = PixelRender.Parse(hex, Secondary);
    }

    /// <summary>The second colour as "see-through" (the right button erases).</summary>
    [RelayCommand]
    private void ClearSecondary() => Secondary = 0;

    [RelayCommand]
    private void AddColor()
    {
        var hex = PixelRender.Hex(Primary);
        if (Palette.Contains(hex, StringComparer.OrdinalIgnoreCase)) return;
        Palette.Add(hex);
        MarkDirty();
    }

    [RelayCommand]
    private void RemoveColor(string? hex)
    {
        if (hex != null && Palette.Remove(hex)) MarkDirty();
    }

    [RelayCommand]
    private void UsePalette(PixelPalettes.Palette? preset)
    {
        if (preset == null) return;
        Palette.Clear();
        foreach (var c in preset.Colors) Palette.Add(c);
        MarkDirty();
    }

    /// <summary>The eyedropper took a colour.</summary>
    public void OnPicked(uint color, bool secondary)
    {
        if (secondary) Secondary = color;
        else Primary = color == 0 ? Primary : color;
        if (color != 0) Tool = "pencil";
    }

    // ----- undo -----

    [RelayCommand]
    private void Undo()
    {
        if (Doc?.History.Undo() != true) return;
        AfterStructure();
    }

    [RelayCommand]
    private void Redo()
    {
        if (Doc?.History.Redo() != true) return;
        AfterStructure();
    }

    /// <summary>A change to layers or frames, as one undoable step.</summary>
    private void Change(string what, Action change)
    {
        if (Doc is not { } doc) return;
        var before = doc.Snapshot();
        int frameBefore = Frame, layerBefore = Layer;
        change();
        var after = doc.Snapshot();
        int frameAfter = Frame, layerAfter = Layer;
        doc.History.Push(what,
            () => { doc.Restore(before); Frame = Math.Min(frameBefore, doc.Frames.Count - 1); Layer = Math.Min(layerBefore, doc.Layers.Count - 1); },
            () => { doc.Restore(after); Frame = Math.Min(frameAfter, doc.Frames.Count - 1); Layer = Math.Min(layerAfter, doc.Layers.Count - 1); });
        AfterStructure();
    }

    private void AfterStructure()
    {
        if (Doc is not { } doc) return;
        Frame = Math.Clamp(Frame, 0, doc.Frames.Count - 1);
        Layer = Math.Clamp(Layer, 0, doc.Layers.Count - 1);
        RebuildLayers();
        RebuildFrames();
        Revision++;
        MarkDirty();
    }

    /// <summary>A stroke on the canvas (it's in the undo list already).</summary>
    public void OnEdited()
    {
        OnHistoryChanged();
        MarkDirty();
    }

    // ----- layers -----

    private void RebuildLayers()
    {
        Layers.Clear();
        if (Doc is not { } doc) return;
        for (int i = doc.Layers.Count - 1; i >= 0; i--)
        {
            var layer = doc.Layers[i];
            layer.PropertyChanged -= OnLayerEdited;
            layer.PropertyChanged += OnLayerEdited;
            Layers.Add(new PixelLayerRow { Layer = layer, Index = i, IsCurrent = i == Layer });
        }
    }

    private void OnLayerEdited(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(PixelLayer.Visible) or nameof(PixelLayer.Opacity)) Revision++;
        MarkDirty();
    }

    [RelayCommand]
    private void SelectLayer(PixelLayerRow? row)
    {
        if (row != null) Layer = row.Index;
    }

    /// <summary>Show or hide a layer (a hidden layer can't be drawn on).</summary>
    [RelayCommand]
    private void ToggleLayer(PixelLayerRow? row)
    {
        if (row != null) row.Layer.Visible = !row.Layer.Visible;
    }

    [RelayCommand]
    private void AddLayer()
    {
        if (Doc is not { } doc || doc.Layers.Count >= PixelDoc.MaxLayers) return;
        Change("New layer", () => Layer = doc.AddLayer(Layer));
    }

    [RelayCommand]
    private void DuplicateLayer()
    {
        if (Doc is not { } doc || doc.Layers.Count >= PixelDoc.MaxLayers) return;
        Change("Copy of a layer", () => Layer = doc.DuplicateLayer(Layer));
    }

    [RelayCommand]
    private void DeleteLayer()
    {
        if (Doc is not { } doc || doc.Layers.Count <= 1) return;
        Change("Delete layer", () => { doc.DeleteLayer(Layer); Layer = Math.Max(0, Layer - 1); });
    }

    [RelayCommand]
    private void LayerUp()
    {
        if (Doc is not { } doc || Layer >= doc.Layers.Count - 1) return;
        Change("Move layer", () => { doc.MoveLayer(Layer, Layer + 1); Layer++; });
    }

    [RelayCommand]
    private void LayerDown()
    {
        if (Doc is not { } doc || Layer <= 0) return;
        Change("Move layer", () => { doc.MoveLayer(Layer, Layer - 1); Layer--; });
    }

    [RelayCommand]
    private void ClearLayer()
    {
        if (Doc is not { } doc) return;
        var cel = doc.Cel(Frame, Layer);
        var before = (uint[])cel.Clone();
        Array.Clear(cel);
        doc.History.PushCel("Clear", cel, before);
        Revision++;
        MarkDirty();
    }

    [RelayCommand]
    private void Flip(string? way)
    {
        if (Doc is not { } doc) return;
        var cel = doc.Cel(Frame, Layer);
        var before = (uint[])cel.Clone();
        if (way == "v") doc.FlipVertical(cel);
        else doc.FlipHorizontal(cel);
        doc.History.PushCel("Flip", cel, before);
        Revision++;
        MarkDirty();
    }

    // ----- frames -----

    private void RebuildFrames()
    {
        Frames.Clear();
        if (Doc is not { } doc) return;
        for (int i = 0; i < doc.Frames.Count; i++) Frames.Add(new PixelFrameRow { Index = i, IsCurrent = i == Frame });
        RefreshFrameImages();
        OnPropertyChanged(nameof(FrameText));
    }

    private void RefreshFrameImages()
    {
        if (Doc is not { } doc) return;
        int scale = Math.Max(1, 48 / Math.Max(doc.Width, doc.Height));
        foreach (var row in Frames)
            if (row.Index < doc.Frames.Count) row.Image = PixelRender.Bitmap(doc.Composite(row.Index), doc.Width, doc.Height, scale);
    }

    [RelayCommand]
    private void SelectFrame(PixelFrameRow? row)
    {
        if (row == null) return;
        Stop();
        Frame = row.Index;
    }

    [RelayCommand]
    private void AddFrame()
    {
        if (Doc is not { } doc || doc.Frames.Count >= PixelDoc.MaxFrames) return;
        Change("New frame", () => Frame = doc.AddFrame(Frame, copy: false));
    }

    [RelayCommand]
    private void DuplicateFrame()
    {
        if (Doc is not { } doc || doc.Frames.Count >= PixelDoc.MaxFrames) return;
        Change("Copy of a frame", () => Frame = doc.AddFrame(Frame, copy: true));
    }

    [RelayCommand]
    private void DeleteFrame()
    {
        if (Doc is not { } doc || doc.Frames.Count <= 1) return;
        Change("Delete frame", () => { doc.DeleteFrame(Frame); Frame = Math.Min(Frame, doc.Frames.Count - 1); });
    }

    [RelayCommand]
    private void FrameLeft()
    {
        if (Doc is not { } doc || Frame <= 0) return;
        Change("Move frame", () => { doc.MoveFrame(Frame, Frame - 1); Frame--; });
    }

    [RelayCommand]
    private void FrameRight()
    {
        if (Doc is not { } doc || Frame >= doc.Frames.Count - 1) return;
        Change("Move frame", () => { doc.MoveFrame(Frame, Frame + 1); Frame++; });
    }

    [RelayCommand]
    private void PreviousFrame()
    {
        if (Doc is { } doc) Frame = (Frame - 1 + doc.Frames.Count) % doc.Frames.Count;
    }

    [RelayCommand]
    private void NextFrame()
    {
        if (Doc is { } doc) Frame = (Frame + 1) % doc.Frames.Count;
    }

    [RelayCommand]
    private void TogglePlay()
    {
        if (IsPlaying) { Stop(); return; }
        if (Doc is not { Frames.Count: > 1 }) return;
        _playTimer.Interval = TimeSpan.FromMilliseconds(1000.0 / Math.Max(1, Fps));
        _playTimer.Start();
        IsPlaying = true;
    }

    private void Stop()
    {
        _playTimer.Stop();
        IsPlaying = false;
    }

    [RelayCommand]
    private void View(string? what)
    {
        if (!string.IsNullOrEmpty(what)) ViewRequested?.Invoke(what);
    }

    // ----- saving it as a file, or on a board -----

    /// <summary>What a file would hold (tests read it): "png" (this frame), "sheet" (all frames in a row), "gif".</summary>
    public byte[]? ExportBytes(string kind, int scale)
    {
        if (Doc is not { } doc) return null;
        return kind switch
        {
            "sheet" => PixelRender.SheetPng(doc, scale),
            "gif" => PixelRender.Gif(doc, Fps, scale),
            _ => PixelRender.FramePng(doc, Frame, scale)
        };
    }

    [RelayCommand]
    private async Task Export(string? kind)
    {
        if (Current is not { } sprite || Doc is not { } doc) return;
        kind ??= "png";
        int scale = Math.Max(1, 256 / Math.Max(doc.Width, doc.Height));
        var (filter, ext, suffix) = kind switch
        {
            "sheet" => ("PNG picture|*.png", ".png", "-sheet"),
            "gif" => ("Animated GIF|*.gif", ".gif", ""),
            _ => ("PNG picture|*.png", ".png", Doc.Frames.Count > 1 ? $"-{Frame + 1}" : "")
        };
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Filter = filter,
            FileName = Safe(sprite.DisplayName) + suffix + ext,
            Title = kind == "sheet" ? "Save the sprite sheet" : kind == "gif" ? "Save the animation" : "Save this frame"
        };
        if (dialog.ShowDialog() != true) return;
        var bytes = ExportBytes(kind, scale);
        if (bytes == null) return;
        await File.WriteAllBytesAsync(dialog.FileName, bytes);
        _toasts.Show($"Saved {Path.GetFileName(dialog.FileName)} ({doc.Width * scale} × {doc.Height * scale} a frame)", ToastKind.Success, "Open",
            () => Behaviors.UiCommands.OpenFile(dialog.FileName), 5000);
    }

    private static string Safe(string name) => string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '-' : c)).Trim();

    /// <summary>This frame on a board, as a photo note (scaled up so it stays crisp).</summary>
    [RelayCommand]
    private async Task ToBoard()
    {
        if (Current is not { } sprite || Doc is not { } doc) return;
        var png = PixelRender.FramePng(doc, Frame, Math.Max(1, 256 / Math.Max(doc.Width, doc.Height)));
        var board = (await _store.ListAsync<Board>(q => q.OrderBy(b => b.SortOrder))).FirstOrDefault();
        if (board == null)
        {
            board = new Board { Name = "My board" };
            await _store.AddAsync(board);
        }
        var maxZ = await _store.RunAsync(db => db.Stickies.Where(s => s.BoardId == board.Id).Select(s => (int?)s.ZIndex).Max() ?? 0);
        var sticky = new StickyNote
        {
            BoardId = board.Id, Kind = StickyKind.Image, Image = png, Caption = sprite.DisplayName, Color = "white",
            X = 80 + Random.Shared.Next(0, 240), Y = 80 + Random.Shared.Next(0, 160), Width = 260, Height = 300,
            Rotation = Math.Round(Random.Shared.NextDouble() * 4 - 2, 1), ZIndex = maxZ + 1
        };
        await _store.AddAsync(sticky);
        if ((_nav as ShellViewModel)?.GetPage<BoardViewModel>("Board") is { } boards) await boards.ReloadBoardsAsync(board.Id);
        var id = board.Id;
        _toasts.Show($"Added to board “{board.Name}”", ToastKind.Success, "Open", () => _nav.NavigateTo("Board", id));
    }

    public void Dispose()
    {
        _saveTimer.Stop();
        _playTimer.Stop();
        _thumbTimer.Stop();
    }
}

/// <summary>A sprite to look at first.</summary>
public static class PixelExamples
{
    /// <summary>A 16 × 16 slime, bouncing in four frames: its body on one layer, its face on another.</summary>
    public static (PixelDoc Doc, List<string> Palette) Slime()
    {
        var palette = PixelPalettes.All[0].Colors.ToList();
        var doc = new PixelDoc(16, 16);
        doc.Layers.Add(new PixelLayer { Name = "Body" });
        doc.Layers.Add(new PixelLayer { Name = "Face" });
        uint outline = PixelRender.Parse("#2F6B3A"), body = PixelRender.Parse("#5DBB63"), shine = PixelRender.Parse("#C9E265"), eye = PixelRender.Parse("#14141E");
        // (left, top, right) of the body each frame — it squashes, then stretches
        var shapes = new (int L, int T, int R)[] { (3, 7, 12), (2, 9, 13), (3, 7, 12), (4, 5, 11) };
        foreach (var (l, t, r) in shapes)
        {
            int at = doc.AddFrame(doc.Frames.Count - 1, copy: false);
            var b = doc.Cel(at, 0);
            doc.Ellipse(b, l, t, r, 14, body, filled: true);
            doc.Ellipse(b, l, t, r, 14, outline, filled: false);
            doc.Plot(b, l + 2, t + 2, shine);
            doc.Plot(b, l + 3, t + 2, shine);
            var face = doc.Cel(at, 1);
            int eyeY = t + (14 - t) / 2;
            int mid = (l + r) / 2;
            doc.Plot(face, mid - 2, eyeY, eye);
            doc.Plot(face, mid + 2, eyeY, eye);
            doc.Plot(face, mid - 1, eyeY + 2, eye);
            doc.Plot(face, mid, eyeY + 2, eye);
            doc.Plot(face, mid + 1, eyeY + 2, eye);
        }
        return (doc, palette);
    }
}
