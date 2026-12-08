using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using Satchel.Models;
using Satchel.Services;

namespace Satchel.ViewModels.Dialogs;

/// <summary>2.0.0, Software: a settings file to keep — its name, where it is (one of the usual ones, or any file), notes.</summary>
public sealed partial class SettingsFileDialogViewModel : DialogViewModel
{
    public SettingsFileDialogViewModel(SettingsFile? file)
    {
        IsEdit = file != null;
        _name = file?.Name ?? "";
        _path = file?.Path ?? "";
        _notes = file?.Notes ?? "";
        _autoKeep = file?.AutoKeep ?? true;
    }

    public bool IsEdit { get; }
    public bool IsNew => !IsEdit;
    public string Heading => IsEdit ? "Settings file" : "Keep a settings file";
    public override double DialogWidth => 600;
    public IReadOnlyList<SettingsPreset> Presets => SettingsFiles.Presets;

    [ObservableProperty] private string _name;
    [ObservableProperty] private string _path;
    [ObservableProperty] private string _notes;
    [ObservableProperty] private bool _autoKeep;
    [ObservableProperty] private string? _error;

    /// <summary>"Here: C:\Users\…\.gitconfig" / "Not on this computer".</summary>
    public string HereText => SoftwareService.Expand(Path) is { Length: > 0 } full ? (System.IO.File.Exists(full) ? "Here: " + full : "Not on this computer: " + full) : "";

    partial void OnPathChanged(string value)
    {
        Error = null;
        OnPropertyChanged(nameof(HereText));
    }

    [RelayCommand]
    private void UsePreset(SettingsPreset? preset)
    {
        if (preset == null) return;
        Name = preset.Name;
        Path = preset.Path;
    }

    [RelayCommand]
    private void Browse()
    {
        var dialog = new OpenFileDialog { Title = "A settings file", Filter = "All files|*.*" };
        if (SoftwareService.Expand(Path) is { Length: > 0 } full && System.IO.Path.GetDirectoryName(full) is { } folder && System.IO.Directory.Exists(folder))
            dialog.InitialDirectory = folder;
        if (dialog.ShowDialog() != true) return;
        Path = SoftwareService.Shorten(dialog.FileName);
        if (string.IsNullOrWhiteSpace(Name)) Name = System.IO.Path.GetFileName(dialog.FileName);
    }

    [RelayCommand]
    private void Save()
    {
        if (string.IsNullOrWhiteSpace(Path))
        {
            Error = "Where is it? Pick one of the usual ones, or Browse…";
            return;
        }
        Close("save");
    }

    [RelayCommand] private void Delete() => Close("delete");

    public void ApplyTo(SettingsFile file)
    {
        var path = Path.Trim().Trim('"');
        // a file in your user folder is kept as %USERPROFILE%\… so it's found on another computer
        file.Path = path.Contains('%') || path.StartsWith('{') ? path : SoftwareService.Shorten(path);
        file.Name = string.IsNullOrWhiteSpace(Name) ? System.IO.Path.GetFileName(path.TrimEnd('\\', '/')) : Name.Trim();
        file.Notes = Notes.Trim();
        file.AutoKeep = AutoKeep;
    }
}

/// <summary>2.0.0: what changed in a settings file, line by line (read only).</summary>
public sealed class SettingsCompareDialogViewModel(string heading, string from, IReadOnlyList<DiffLine>? lines, string summary) : DialogViewModel
{
    public string Heading { get; } = heading;
    public string From { get; } = from;
    public IReadOnlyList<DiffLine> Lines { get; } = lines ?? [];
    public bool HasLines => Lines.Count > 0;
    public string Summary { get; } = summary;
    public override double DialogWidth => 760;
}

/// <summary>2.0.0: a copy of a settings file — its text; put it here, compare it with the file here, or delete it.</summary>
public sealed partial class SettingsCopyDialogViewModel(string heading, string when, string detail, string text, bool canCompare, bool canPut) : DialogViewModel
{
    public string Heading { get; } = heading;
    /// <summary>"Home · 8/12/2026 02:30".</summary>
    public string When { get; } = when;
    public string Detail { get; } = detail;
    public string Text { get; } = text;
    public bool CanCompare { get; } = canCompare;
    public bool CanPut { get; } = canPut;
    public override double DialogWidth => 760;

    [RelayCommand] private void Put() => Close("put");
    [RelayCommand] private void Compare() => Close("compare");
    [RelayCommand] private void Delete() => Close("delete");
}
