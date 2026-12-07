using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Services;

namespace Satchel.ViewModels.Dialogs;

/// <summary>2.0.0: a template in the picker.</summary>
public sealed partial class TemplateRow(TemplateChoice choice) : ObservableObject
{
    public TemplateChoice Choice { get; } = choice;
    public string Name => Choice.Name;
    public string Summary => Choice.Summary;
    public string Glyph => Choice.Glyph;
    public bool IsYours => Choice.IsYours;
}

/// <summary>
/// 2.0.0: "New … from a template": the ready-made ones and yours; a click makes one (the dialog gives the
/// <see cref="TemplateChoice"/>). Yours can be renamed or deleted here (Recently deleted keeps them, with Undo).
/// </summary>
public sealed partial class TemplatePickerDialogViewModel : DialogViewModel
{
    private readonly TemplateService _templates;
    private readonly DialogService _dialogs;
    private readonly ToastService _toasts;

    public TemplatePickerDialogViewModel(TemplateService templates, DialogService dialogs, ToastService toasts, string kind)
    {
        _templates = templates;
        _dialogs = dialogs;
        _toasts = toasts;
        Kind = kind;
        _ = LoadAsync();
    }

    public string Kind { get; }
    public override double DialogWidth => 760;
    public ObservableCollection<TemplateRow> ReadyMade { get; } = [];
    public ObservableCollection<TemplateRow> Yours { get; } = [];
    [ObservableProperty] private bool _hasYours;
    [ObservableProperty] private bool _isLoaded;

    public string Title => Kind switch
    {
        TemplateService.ProjectKind => "New project from a template",
        TemplateService.BoardKind => "New board from a template",
        _ => "New note from a template"
    };

    public string Subtitle => Kind switch
    {
        TemplateService.ProjectKind => "Its milestones and tasks get their dates from today; its notes and board come too.",
        TemplateService.BoardKind => "Its notes and the lines between them, ready to fill in.",
        _ => "In a template, {date}, {weekday}, {week}, {month} and {year} become today's."
    };

    public string YoursHint => Kind switch
    {
        TemplateService.ProjectKind => "Save a project as one of yours: open it, then … → Save as a template.",
        TemplateService.BoardKind => "Save a board as one of yours: Board options (…) → Save as a template.",
        _ => "Save a note as one of yours: right-click it, or … in an open note → Save as a template."
    };

    public async Task LoadAsync()
    {
        try
        {
            var all = await _templates.ListAsync(Kind);
            ReadyMade.Clear();
            Yours.Clear();
            foreach (var c in all) (c.IsYours ? Yours : ReadyMade).Add(new TemplateRow(c));
            HasYours = Yours.Count > 0;
        }
        catch (Exception ex)
        {
            App.Log("Templates", ex);
        }
        finally
        {
            IsLoaded = true;
        }
    }

    [RelayCommand]
    private void Use(TemplateRow? row)
    {
        if (row != null) Close(row.Choice);
    }

    [RelayCommand]
    private async Task Rename(TemplateRow? row)
    {
        if (row?.Choice.Item is not { } item) return;
        var name = await _dialogs.PromptAsync("Rename the template", null, row.Name, "Template name", "Rename");
        if (string.IsNullOrWhiteSpace(name)) return;
        await _templates.RenameAsync(item, name);
        await LoadAsync();
    }

    [RelayCommand]
    private async Task Delete(TemplateRow? row)
    {
        if (row?.Choice.Item is not { } item) return;
        var undo = await _templates.DeleteAsync(item);
        Yours.Remove(row);
        HasYours = Yours.Count > 0;
        _toasts.Show($"“{row.Name}” is in Recently deleted", ToastKind.Success, undo == null ? null : "Undo", undo == null ? null : () => _ = UndoAsync(undo), 7000);
    }

    private async Task UndoAsync(Func<Task> undo)
    {
        try
        {
            await undo();
            if (!IsClosing) await LoadAsync();
        }
        catch (Exception ex)
        {
            App.Log("Templates: undo", ex);
            _toasts.Error("That couldn't be undone.");
        }
    }
}
