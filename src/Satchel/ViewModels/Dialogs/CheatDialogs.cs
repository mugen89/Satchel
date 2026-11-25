using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Core;
using Satchel.Models;
using Satchel.Services;
using Satchel.Services.Import;

namespace Satchel.ViewModels.Dialogs;

public enum CheatTargetKind { New, Replace, Append }

/// <summary>Where a sheet that's brought in goes: a sheet of its own, or one there already is.</summary>
public sealed record CheatTarget(CheatTargetKind Kind, CheatSheet? Sheet, string Label)
{
    public override string ToString() => Label;
}

/// <summary>A file (or the pasted text) in the import dialog: what it was read as, and what becomes of it.</summary>
public sealed partial class CheatImportItem : ObservableObject
{
    private readonly Func<bool, CheatDraft> _read;
    private readonly IReadOnlyList<CheatSheet> _mine;
    private readonly CheatSheet? _open;
    private bool _typedTitle, _choseText;
    private bool _filling, _deciding;
    private int _textLines;

    public CheatImportItem(string fileName, Func<bool, CheatDraft> read, IReadOnlyList<CheatSheet> mine, CheatSheet? open)
    {
        FileName = fileName;
        _read = read;
        _mine = mine;
        _open = open;
        Read();
        _isOn = IsReady || fileName.Length == 0;
    }

    /// <summary>The file's name; "" for pasted text.</summary>
    public string FileName { get; }
    public CheatDraft? Draft { get; private set; }

    /// <summary>Why it can't be brought in.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProblem), nameof(IsReady), nameof(CountText), nameof(ListText))]
    private string? _problem;

    [ObservableProperty] private bool _isOn = true;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ListTitle))]
    private string _title = "";
    [ObservableProperty] private string _description = "";
    [ObservableProperty] private string _color = "teal";
    [ObservableProperty] private string _icon = "";
    [ObservableProperty] private IReadOnlyList<CheatTarget> _targets = [];
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanName), nameof(TargetNote), nameof(HasTargetNote))]
    private CheatTarget? _target;
    [ObservableProperty] private bool _keepText = true;
    [ObservableProperty] private IReadOnlyList<CheatSectionView> _preview = [];

    public bool HasProblem => Problem != null;
    public bool IsReady => Problem == null && Draft != null;
    /// <summary>Rows added to a sheet leave its name and looks alone.</summary>
    public bool CanName => Target?.Kind != CheatTargetKind.Append;
    public string ListTitle => Title.Length > 0 ? Title : FileName;
    public string DisplayIcon => Icon.Length > 0 ? Icon : Glyphs.CheatSheet;
    public bool HasText => _textLines > 0;
    public string TextLabel => $"Keep the text between the rows as notes ({_textLines:N0} {(_textLines == 1 ? "line" : "lines")})";

    public string ListText => Problem != null ? "can't be read" : CountsOf(Draft);
    public string CountText => Draft is not { } d || Problem != null ? "" : (FileName.Length > 0 ? FileName + " — read" : "Read") + $" as {d.Kind}: {CountsOf(d)}" + (d.Notes.Count > 0 ? " · " + string.Join(" ", d.Notes.Take(2)) : "");

    private static string CountsOf(CheatDraft? d) => d == null ? "" : $"{Plural(d.Sections, "section")}, {Plural(d.Rows, "row")}";
    private static string Plural(int n, string what) => $"{n:N0} {what}{(n == 1 ? "" : "s")}";

    public string TargetNote => Target switch
    {
        { Kind: CheatTargetKind.Replace, Sheet: { } s } => $"The rows of “{s.DisplayTitle}” are replaced by these. Its icon, colour and place stay; Undo brings the old rows back.",
        { Kind: CheatTargetKind.Append, Sheet: { } s } => $"The rows are added at the end of “{s.DisplayTitle}”.",
        _ => ""
    };
    public bool HasTargetNote => TargetNote.Length > 0;

    partial void OnIconChanged(string value) => OnPropertyChanged(nameof(DisplayIcon));

    partial void OnTitleChanged(string value)
    {
        if (!_filling) _typedTitle = true;
    }

    partial void OnKeepTextChanged(bool value)
    {
        if (_deciding) return;
        _choseText = true;
        Read();
    }

    private CheatTarget? _chosen;

    partial void OnTargetChanged(CheatTarget? value)
    {
        if (value == null)
        {
            // the box lets go of it while it changes over to another file: it stays chosen
            if (_chosen != null && Targets.Contains(_chosen)) Target = _chosen;
            return;
        }
        _chosen = value;
        if (_filling || Draft is not { } d) return;
        _filling = true;
        // an existing sheet keeps its name and looks
        if (value is { Kind: not CheatTargetKind.New, Sheet: { } s })
        {
            Title = s.DisplayTitle;
            Description = value.Kind == CheatTargetKind.Replace ? (d.Description.Length > 0 ? d.Description : s.Description) : s.Description;
            (Color, Icon) = (s.Color, s.Icon);
        }
        else
        {
            if (!_typedTitle) Title = d.Title;
            Description = d.Description;
            (Color, Icon) = (d.Color, d.Icon);
        }
        _filling = false;
    }

    private void Read()
    {
        ReadNow();
        // a page with more talk than rows comes without the talk, until the tick says otherwise
        if (!_choseText && Draft is { } d && (d.TextLines <= 8 || d.TextLines * 3 <= d.Rows) is var keep && keep != KeepText)
        {
            _deciding = true;
            KeepText = keep;
            ReadNow();
            _deciding = false;
        }
        if (Draft != null) _textLines = Draft.TextLines;
        Fill();
    }

    private void ReadNow()
    {
        try
        {
            Draft = _read(KeepText);
            Problem = null;
        }
        catch (InvalidDataException ex) { Draft = null; Problem = ex.Message; }
        catch (Exception ex)
        {
            App.Log("Cheat sheet import", ex);
            Draft = null;
            Problem = "It couldn't be read.";
        }
    }

    private void Fill()
    {
        _filling = true;
        Preview = Draft == null ? [] : Beginning(CheatSectionView.Of("import", CheatSheetParser.Parse(Draft.Content)));
        if (Draft is { } d)
        {
            var was = Target;
            var targets = new List<CheatTarget> { new(CheatTargetKind.New, null, "A new sheet") };
            // the same file again updates its sheet; one that only has the same name is offered
            var source = FileName.Length == 0 ? null : _mine.FirstOrDefault(s => s.Source.Equals(FileName, StringComparison.OrdinalIgnoreCase));
            var same = source ?? _mine.FirstOrDefault(s => s.DisplayTitle.Equals(d.Title, StringComparison.CurrentCultureIgnoreCase));
            if (same != null) targets.Add(new(CheatTargetKind.Replace, same, $"Update “{same.DisplayTitle}”"));
            if (_open != null && _open != same) targets.Add(new(CheatTargetKind.Replace, _open, $"Replace “{_open.DisplayTitle}”"));
            if (_open != null) targets.Add(new(CheatTargetKind.Append, _open, $"Add to “{_open.DisplayTitle}”"));
            Targets = targets;
            Target = targets.FirstOrDefault(t => was != null && t.Kind == was.Kind && t.Sheet == was.Sheet) ?? (source != null ? targets[1] : targets[0]);
            if (Target is { Kind: not CheatTargetKind.New, Sheet: { } s })
            {
                if (!_typedTitle) Title = s.DisplayTitle;
                (Color, Icon) = (s.Color, s.Icon);
                Description = Target.Kind == CheatTargetKind.Replace && d.Description.Length > 0 ? d.Description : s.Description;
            }
            else
            {
                if (!_typedTitle) Title = d.Title;
                Description = d.Description;
                (Color, Icon) = (d.Color, d.Icon);
            }
        }
        _filling = false;
        OnPropertyChanged(nameof(Draft));
        OnPropertyChanged(nameof(IsReady));
        OnPropertyChanged(nameof(HasText));
        OnPropertyChanged(nameof(TextLabel));
        OnPropertyChanged(nameof(CountText));
        OnPropertyChanged(nameof(ListText));
    }

    /// <summary>The first few hundred rows (a preview of thousands would take a moment to lay out).</summary>
    private static IReadOnlyList<CheatSectionView> Beginning(IReadOnlyList<CheatSectionView> sections)
    {
        const int most = 500;
        if (sections.Sum(s => s.Rows.Count) <= most) return sections;
        var list = new List<CheatSectionView>();
        int left = most;
        foreach (var s in sections)
        {
            var rows = s.Rows.Count <= left ? s.Rows : s.Rows.Take(left).ToList();
            list.Add(new CheatSectionView(s.Key, s.Title, rows, rows));
            if ((left -= rows.Count) <= 0) break;
        }
        return list;
    }

    /// <summary>The pasted text has changed.</summary>
    public void ReadAgain() => Read();
}

/// <summary>
/// Cheat sheets about to be brought in (1.5.17): what each file was read as, how it will look, its name and colour, and whether
/// it's a new sheet, an update of one there is, or rows for the open one. The same dialog takes pasted text.
/// </summary>
public sealed partial class CheatImportDialogViewModel : DialogViewModel
{
    private readonly DispatcherTimer? _typing;

    public CheatImportDialogViewModel(IReadOnlyList<CheatImportItem> items)
    {
        foreach (var i in items) Add(i);
        Selected = Items.FirstOrDefault(i => i.IsReady) ?? Items.FirstOrDefault();
    }

    /// <summary>Text to paste.</summary>
    public CheatImportDialogViewModel(IReadOnlyList<CheatSheet> mine, CheatSheet? open)
    {
        IsPaste = true;
        _typing = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) };
        _typing.Tick += (_, _) => ReadPasted();
        var item = new CheatImportItem("", keep => Text.Trim().Length == 0 ? throw new InvalidDataException("Paste the text on the left — here you see the sheet it makes.") : CheatSheetImport.ReadText(Text, "Pasted sheet", keep), mine, open);
        Add(item);
        Selected = item;
    }

    public bool IsPaste { get; }
    public ObservableCollection<CheatImportItem> Items { get; } = [];
    public IReadOnlyList<ColorOption> Colors => Palettes.Tags;
    public bool HasSeveral => Items.Count > 1;

    public override double DialogWidth => 1080;
    public override bool CloseOnBackdrop => false;
    /// <summary>Pasted text isn't lost with one key.</summary>
    public override bool CloseOnEscape => !IsPaste || Text.Trim().Length == 0;

    [ObservableProperty] private CheatImportItem? _selected;
    [ObservableProperty] private string _text = "";

    public string Heading => IsPaste ? "Paste a cheat sheet" : Items.Count == 1 ? "Import a cheat sheet" : $"Import {Items.Count} cheat sheets";
    public string Hint => IsPaste
        ? "Text from a web page, a document, a spreadsheet or an AI's answer: headings become sections; tables, lists and “left | right” lines become rows."
        : "This is how it will look. Everything can be changed later with Edit.";

    private List<CheatImportItem> Chosen => Items.Where(i => i.IsOn && i.IsReady).ToList();
    public bool CanImport => Chosen.Count > 0 && Chosen.All(i => !string.IsNullOrWhiteSpace(i.Title));

    public string ImportLabel
    {
        get
        {
            var on = Chosen;
            if (on.Count > 1) return $"Import {on.Count} sheets";
            return on.FirstOrDefault()?.Target?.Kind switch
            {
                CheatTargetKind.Replace => "Update the sheet",
                CheatTargetKind.Append => "Add the rows",
                _ => "Import"
            };
        }
    }

    private void Add(CheatImportItem item)
    {
        item.PropertyChanged += OnItemChanged;
        Items.Add(item);
    }

    private void OnItemChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(CheatImportItem.IsOn) or nameof(CheatImportItem.Target) or nameof(CheatImportItem.Title) or nameof(CheatImportItem.IsReady))
        {
            OnPropertyChanged(nameof(ImportLabel));
            ImportCommand.NotifyCanExecuteChanged();
        }
    }

    partial void OnTextChanged(string value)
    {
        _typing?.Stop();
        _typing?.Start();
    }

    private void ReadPasted()
    {
        _typing?.Stop();
        Selected?.ReadAgain();
    }

    [RelayCommand]
    private void Pick(CheatImportItem? item)
    {
        if (item != null) Selected = item;
    }

    [RelayCommand]
    private void SetColor(string? color)
    {
        if (color != null && Selected != null) Selected.Color = color;
    }

    [RelayCommand(CanExecute = nameof(CanImport))]
    private void Import()
    {
        // a paste made the moment before the button was pressed
        if (_typing?.IsEnabled == true) ReadPasted();
        if (CanImport) Close(Chosen);
    }

    protected override void OnClosing(object? result) => _typing?.Stop();
}
