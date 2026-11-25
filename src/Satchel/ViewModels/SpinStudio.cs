using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Controls;
using Satchel.Services;
using Satchel.Services.Poker;

namespace Satchel.ViewModels;

/// <summary>A colour to pick in the Studio (a slot of the chart palette).</summary>
public sealed record StudioColor(int Slot, string Name)
{
    public Brush Brush => ChartPalette.Series(Slot);
}

/// <summary>
/// Spin &amp; Go → Studio: make your own charts. Pick what to show (win rate, net, return, pools, heads-up…), grouped by
/// what (hour, weekday, buy-in, country, game by game…), how it's drawn (bars, columns, horizontal bars, a line, an area,
/// dots, a donut, a grid, a table) and how it looks (colour, results in green and red, rounded or square, grid lines,
/// values, sorting, a running total, smoothing, the break-even line, height). Save it, and pin it to the Board.
/// </summary>
public sealed partial class SpinStudioPage : SpinPage
{
    private SpinAnalysis? _analysis;
    private bool _loading;

    public SpinStudioPage(GambleSpinsViewModel owner) : base(owner)
    {
        Saved = [.. SpinChartSpec.ReadAll(owner.Owner.Settings.Current.SpinCharts)];
        var start = SpinMetrics.Starters()[0];
        _loading = true;
        Apply(start);
        _loading = false;
        Name = "";
    }

    public override string Key => "studio";
    public override string Title => "Studio";
    public override string Glyph => Glyphs.Palette;

    public IReadOnlyList<Choice<string>> MetricChoices { get; } = SpinMetrics.Metrics.Select(m => new Choice<string>(m.Key, m.Name)).ToList();
    public IReadOnlyList<Choice<string>> DimensionChoices { get; } = SpinMetrics.Dimensions.Select(d => new Choice<string>(d.Key, d.Name)).ToList();
    public IReadOnlyList<Choice<string>> SplitChoices { get; } = SpinMetrics.Dimensions.Where(d => d.Key is not "game" and not "day" and not "opponent")
        .Select(d => new Choice<string>(d.Key, d.Name)).ToList();
    public IReadOnlyList<Choice<string>> KindChoices { get; } = SpinMetrics.Kinds.Select(k => new Choice<string>(k.Key, k.Name)).ToList();
    public IReadOnlyList<StudioColor> Colors { get; } =
        [new(0, "Blue"), new(1, "Orange"), new(2, "Green"), new(3, "Amber"), new(4, "Pink"), new(5, "Deep green"), new(6, "Red")];
    public IReadOnlyList<Choice<int>> Heights { get; } = [new(200, "Small"), new(260, "Medium"), new(340, "Tall"), new(460, "Very tall")];
    public IReadOnlyList<Choice<int>> Smooths { get; } = [new(0, "No smoothing"), new(3, "Over 3"), new(5, "Over 5"), new(7, "Over 7"), new(14, "Over 14")];
    public IReadOnlyList<Choice<int>> MinGamesChoices { get; } = [new(0, "Any"), new(5, "5+"), new(10, "10+"), new(20, "20+"), new(50, "50+")];
    public IReadOnlyList<Choice<int>> TopChoices { get; } = [new(0, "All"), new(5, "Top 5"), new(10, "Top 10"), new(15, "Top 15"), new(25, "Top 25")];
    public IReadOnlyList<SpinChartSpec> Starters { get; } = SpinMetrics.Starters();

    public ObservableCollection<SpinChartSpec> Saved { get; }
    public bool HasSaved => Saved.Count > 0;

    // ----- the chart being made -----
    [ObservableProperty] private string _name = "";
    [ObservableProperty] private string _metric = "winrate";
    [ObservableProperty] private string _groupBy = "hour";
    [ObservableProperty] private string _split = "weekday";
    [ObservableProperty] private string _kind = "columns";
    [ObservableProperty] private int _color;
    [ObservableProperty] private bool _toneBySign = true;
    [ObservableProperty] private bool _values;
    [ObservableProperty] private bool _grid = true;
    [ObservableProperty] private bool _rounded = true;
    [ObservableProperty] private bool _sortByValue;
    [ObservableProperty] private bool _cumulative;
    [ObservableProperty] private bool _breakEven = true;
    [ObservableProperty] private int _smooth;
    [ObservableProperty] private int _minGames;
    [ObservableProperty] private int _height = 260;
    [ObservableProperty] private int _top;
    /// <summary>The saved chart being changed (null = a new one).</summary>
    [ObservableProperty] private SpinChartSpec? _editing;
    [ObservableProperty] private SpinTileContent? _preview;
    [ObservableProperty] private string _hint = "";
    /// <summary>The name, or what the chart would be called without one.</summary>
    [ObservableProperty] private string _previewTitle = "";

    public bool IsHeat => Kind == "heat";
    public bool IsSeries => Kind is "bars" or "columns" or "hbars" or "line" or "area" or "dots";
    public bool IsEditing => Editing != null;
    public string SaveText => Editing != null ? "Save changes" : "Save chart";

    partial void OnNameChanged(string value) => Rebuild();
    partial void OnMetricChanged(string value) => Rebuild();
    partial void OnGroupByChanged(string value) => Rebuild();
    partial void OnSplitChanged(string value) => Rebuild();
    partial void OnKindChanged(string value)
    {
        OnPropertyChanged(nameof(IsHeat));
        OnPropertyChanged(nameof(IsSeries));
        Rebuild();
    }
    partial void OnColorChanged(int value) => Rebuild();
    partial void OnToneBySignChanged(bool value) => Rebuild();
    partial void OnValuesChanged(bool value) => Rebuild();
    partial void OnGridChanged(bool value) => Rebuild();
    partial void OnRoundedChanged(bool value) => Rebuild();
    partial void OnSortByValueChanged(bool value) => Rebuild();
    partial void OnCumulativeChanged(bool value) => Rebuild();
    partial void OnBreakEvenChanged(bool value) => Rebuild();
    partial void OnSmoothChanged(int value) => Rebuild();
    partial void OnMinGamesChanged(int value) => Rebuild();
    partial void OnHeightChanged(int value) => Rebuild();
    partial void OnTopChanged(int value) => Rebuild();
    partial void OnEditingChanged(SpinChartSpec? value)
    {
        OnPropertyChanged(nameof(IsEditing));
        OnPropertyChanged(nameof(SaveText));
    }

    [RelayCommand] private void SetKind(string? k) => Kind = k ?? "bars";
    [RelayCommand] private void SetColor(StudioColor? c) { if (c != null) { Color = c.Slot; ToneBySign = false; } }
    [RelayCommand] private void SetHeight(int h) => Height = h;

    /// <summary>The chart as set now.</summary>
    public SpinChartSpec Spec() => new()
    {
        Id = Editing?.Id ?? Guid.NewGuid().ToString("N")[..10],
        Name = Name.Trim().Length > 0 ? Name.Trim() : AutoName(),
        Metric = Metric, GroupBy = GroupBy, Split = Split, Kind = Kind, Color = Color, ToneBySign = ToneBySign, Values = Values, Grid = Grid,
        Rounded = Rounded, SortByValue = SortByValue, Cumulative = Cumulative, BreakEven = BreakEven, Smooth = Smooth, MinGames = MinGames, Height = Height, Top = Top
    };

    private string AutoName()
    {
        var m = SpinMetrics.Metric(Metric).Name;
        var d = SpinMetrics.Dimension(GroupBy).Name.ToLowerInvariant();
        // "game by game" already says how: no "by" in front of it
        var by = d.Contains(" by ", StringComparison.Ordinal) ? d : "by " + d;
        return Kind == "heat" ? $"{m}, {SpinMetrics.Dimension(Split).Name.ToLowerInvariant()} × {d}" : Cumulative ? $"{m} added up, {by}" : $"{m} {by}";
    }

    private void Apply(SpinChartSpec s)
    {
        bool was = _loading;
        _loading = true;
        try
        {
            Name = s.Name; Metric = s.Metric; GroupBy = s.GroupBy; Split = s.Split.Length > 0 ? s.Split : "weekday"; Kind = s.Kind; Color = s.Color;
            ToneBySign = s.ToneBySign; Values = s.Values; Grid = s.Grid; Rounded = s.Rounded; SortByValue = s.SortByValue; Cumulative = s.Cumulative;
            BreakEven = s.BreakEven; Smooth = s.Smooth; MinGames = s.MinGames; Height = s.Height > 0 ? s.Height : 260; Top = s.Top;
        }
        finally { _loading = was; }
        Rebuild();
    }

    // ----- saved charts -----

    [RelayCommand]
    private void New()
    {
        Editing = null;
        Apply(new SpinChartSpec { Kind = "columns", Metric = "winrate", GroupBy = "hour" });
        Name = "";
    }

    [RelayCommand]
    private void UseStarter(SpinChartSpec? s)
    {
        if (s == null) return;
        Editing = null;
        var copy = s.Copy();
        Apply(copy);
    }

    [RelayCommand]
    private void Open(object? tag)
    {
        if (tag is SpinChartSpec s)
        {
            Editing = s;
            Apply(s);
        }
    }

    [RelayCommand]
    private void Save()
    {
        var spec = Spec();
        if (Editing != null && Saved.IndexOf(Editing) is >= 0 and var i) Saved[i] = spec;
        else Saved.Add(spec);
        Editing = spec;
        Name = spec.Name;
        Persist();
        Owner.Owner.Toasts.Success($"Saved “{spec.Name}”");
    }

    [RelayCommand]
    private void SaveAsNew()
    {
        Editing = null;
        Save();
    }

    [RelayCommand]
    private void Delete(SpinChartSpec? s)
    {
        s ??= Editing;
        if (s == null) return;
        Saved.Remove(s);
        if (ReferenceEquals(Editing, s) || Editing?.Id == s.Id) Editing = null;
        Persist();
    }

    [RelayCommand]
    private void Pin(SpinChartSpec? s)
    {
        if (s == null)
        {
            Save();
            s = Editing;
        }
        if (s == null) return;
        Owner.BoardPage.Pin(s);
        Owner.Owner.Toasts.Show($"“{s.Name}” is on the Board", ToastKind.Success, "Open the Board", () => Owner.View = "board", durationMs: 4000);
    }

    private void Persist()
    {
        Owner.Owner.Settings.Current.SpinCharts = SpinChartSpec.WriteAll(Saved);
        OnPropertyChanged(nameof(HasSaved));
        Owner.BoardPage.ChartsChanged();
    }

    // ----- the preview -----

    public override void Refresh(SpinAnalysis a, GambleData data)
    {
        _analysis = a;
        IsEmpty = a.Rows.Count == 0;
        Rebuild();
    }

    private void Rebuild()
    {
        if (_loading || _analysis is not { } a) return;
        var spec = Spec();
        Preview = Content(spec, a);
        PreviewTitle = spec.Name;
        var metric = SpinMetrics.Metric(spec.Metric);
        Hint = spec.Kind switch
        {
            "donut" when !metric.Share => $"A donut shows shares: pick games, wins or money for it ({metric.Name} doesn't add up to a whole).",
            "heat" => "A grid: the rows are the second grouping, the columns the first. Green above break-even (win rate) or zero; red below.",
            _ when spec.GroupBy == "game" && spec.Kind is "bars" or "columns" && a.Rows.Count > 300 => "Game by game has many points: a line or an area reads better.",
            _ => metric.Note.Length > 0 ? metric.Name + ": " + metric.Note + "." : ""
        };
    }

    /// <summary>A chart spec as something to draw (the Studio's preview and the Board's tiles share this).</summary>
    public static SpinTileContent Content(SpinChartSpec spec, SpinAnalysis a)
    {
        switch (spec.Kind)
        {
            case "donut":
            {
                var slices = SpinMetrics.Donut(spec, a);
                return new DonutContent
                {
                    Slices = slices,
                    Center = SpinMetrics.Format(slices.Sum(s => s.Value), SpinMetrics.Metric(spec.Metric).Unit, a.Currency, compact: true),
                    Caption = SpinMetrics.Metric(spec.Metric).Name.ToLowerInvariant(),
                    OwnHeight = spec.Height
                };
            }
            case "heat":
            {
                var (cells, rows, columns) = SpinMetrics.Heat(spec, a);
                return new HeatContent { Cells = cells, Rows = rows, Columns = columns, OwnHeight = spec.Height, MaxCell = 54 };
            }
            case "table":
                return new TableContent { Table = SpinMetrics.Table(spec, a), OwnHeight = spec.Height };
            default:
                return new StudioContent { Series = SpinMetrics.Series(spec, a), Spec = spec, OwnHeight = spec.Height };
        }
    }
}
