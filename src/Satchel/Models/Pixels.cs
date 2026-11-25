using System.ComponentModel.DataAnnotations.Schema;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Satchel.Models;

/// <summary>
/// A sprite in the Pixel studio (1.5.7): a small picture drawn pixel by pixel, in layers, with frames for animation. The
/// pixels are kept in <see cref="DataJson"/> (<see cref="SpriteData"/>: each layer of each frame compressed), the first frame
/// as a small picture in <see cref="Thumb"/> for the gallery.
/// </summary>
public partial class Sprite : Entity
{
    [ObservableProperty][property: Encrypted] private string _name = "";
    [ObservableProperty] private int _width = 32;
    [ObservableProperty] private int _height = 32;
    /// <summary>Frames a second when it plays.</summary>
    [ObservableProperty] private int _fps = 8;
    [ObservableProperty] private int _frameCount = 1;
    /// <summary>The layers, frames and palette — read when the sprite opens (the gallery doesn't need it).</summary>
    [ObservableProperty][property: Encrypted] private string _dataJson = "";
    [ObservableProperty][property: Encrypted] private byte[]? _thumb;
    [ObservableProperty] private double _sortOrder;

    [NotMapped] public string DisplayName => string.IsNullOrWhiteSpace(Name) ? "Untitled sprite" : Name;
    [NotMapped] public string SizeText => $"{Width} × {Height} · {FrameCount} frame{(FrameCount == 1 ? "" : "s")}";

    partial void OnNameChanged(string value) => OnPropertyChanged(nameof(DisplayName));
    partial void OnWidthChanged(int value) => OnPropertyChanged(nameof(SizeText));
    partial void OnHeightChanged(int value) => OnPropertyChanged(nameof(SizeText));
    partial void OnFrameCountChanged(int value) => OnPropertyChanged(nameof(SizeText));
}

/// <summary>What <see cref="Sprite.DataJson"/> holds.</summary>
public sealed class SpriteData
{
    public List<string> Palette { get; set; } = [];
    /// <summary>Bottom first.</summary>
    public List<SpriteLayerData> Layers { get; set; } = [];
    public List<SpriteFrameData> Frames { get; set; } = [];
}

public sealed class SpriteLayerData
{
    public string Name { get; set; } = "";
    public bool Visible { get; set; } = true;
    public double Opacity { get; set; } = 1;
}

public sealed class SpriteFrameData
{
    /// <summary>One per layer, in the layers' order: the pixels (BGRA) compressed, as base64; "" = empty.</summary>
    public List<string> Cels { get; set; } = [];
}

/// <summary>Colour sets to start from (any colour can be added).</summary>
public static class PixelPalettes
{
    public sealed record Palette(string Name, string[] Colors);

    public static readonly IReadOnlyList<Palette> All =
    [
        new("Satchel 16", ["#14141E", "#2B3A67", "#3E7CB1", "#7BC4E8", "#2F6B3A", "#5DBB63", "#C9E265", "#F4E285",
                           "#F2A541", "#D9573B", "#8C3B4A", "#6B4A3A", "#B58B6B", "#8A8F98", "#D7D9DE", "#FFFFFF"]),
        new("Handheld 4", ["#0F380F", "#306230", "#8BAC0F", "#9BBC0F"]),
        new("Grey 8", ["#000000", "#242424", "#494949", "#6D6D6D", "#929292", "#B6B6B6", "#DBDBDB", "#FFFFFF"]),
        new("Warm 8", ["#2B1B17", "#5C2E1F", "#9A3F22", "#D9612E", "#F29B4A", "#F7C873", "#FBE7B5", "#FFF8EC"]),
        new("Cool 8", ["#0B132B", "#1C2541", "#3A506B", "#2E8A99", "#5BC0BE", "#A2E3F3", "#D6F3FF", "#FFFFFF"]),
        new("Forest 8", ["#1B2614", "#2F4A22", "#4E7A33", "#7FA846", "#B8CF6A", "#6B4F2C", "#A27B4C", "#E8DCB5"]),
    ];
}
