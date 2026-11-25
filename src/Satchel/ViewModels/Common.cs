using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using Satchel.Services;

namespace Satchel.ViewModels;

/// <summary>An entry in a page's side panel (filter, notebook, list, category…).</summary>
public sealed partial class SideFilter : ObservableObject
{
    public SideFilter(string key, string title, string glyph, object? payload = null, string? colorKey = null)
    {
        Key = key;
        _title = title;
        Glyph = glyph;
        Payload = payload;
        _colorKey = colorKey;
    }

    public string Key { get; }
    public string Glyph { get; }
    public object? Payload { get; }

    [ObservableProperty] private string _title;
    [ObservableProperty] private bool _isSelected;
    /// <summary>Its group in the side panel is folded (1.5.4; the chosen entry stays in sight).</summary>
    [ObservableProperty] private bool _isFoldedAway;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Badge))]
    private int _count;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IconBrush))]
    private string? _colorKey;

    public string? Badge => Count > 0 ? (Count > 999 ? "999+" : Count.ToString()) : null;
    public Brush? IconBrush => ColorKey == null ? null : ThemeBrushes.Tag(ColorKey);
}

/// <summary>
/// Keeps a list of names (the suggestions of an editable box: folders, categories) up to date in place (1.5.10). Clearing it
/// and adding everything again emptied the box of the item that was open when its name was among them — and clicking into
/// the box and away then saved it empty.
/// </summary>
public static class NameList
{
    public static void Sync(System.Collections.ObjectModel.ObservableCollection<string> list, IReadOnlyList<string> wanted)
    {
        for (int i = list.Count - 1; i >= 0; i--)
            if (!wanted.Contains(list[i])) list.RemoveAt(i);
        for (int i = 0; i < wanted.Count; i++)
        {
            if (i < list.Count && list[i] == wanted[i]) continue;
            int at = list.IndexOf(wanted[i]);
            if (at >= 0) list.Move(at, i);
            else list.Insert(i, wanted[i]);
        }
    }
}

public sealed record Choice<T>(T Value, string Label, string? Glyph = null)
{
    public override string ToString() => Label;
}
