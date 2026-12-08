using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Core;
using Satchel.Models;
using Satchel.Services;

namespace Satchel.ViewModels.Dialogs;

/// <summary>What the installer dialog gives back.</summary>
public sealed record InstallerEdit(string Version, string Arguments);

/// <summary>2.0.0: an installer kept on the drive — the version it installs and the switches it runs with (its file stays as it is).</summary>
public sealed partial class InstallerDialogViewModel : DialogViewModel
{
    public InstallerDialogViewModel(SoftwareInstaller installer, string program)
    {
        _version = installer.Version;
        _arguments = installer.Arguments;
        FileName = installer.FileName;
        Program = program;
        var parts = new List<string> { Format.Bytes(installer.Size) };
        if (installer.SignText.Length > 0) parts.Add(installer.SignText);
        parts.Add("kept " + Format.Date(installer.CreatedAt));
        Facts = string.Join(" · ", parts);
        Where = SoftwareInstallers.PathOf(installer);
        IsMsi = installer.IsMsi;
    }

    public override double DialogWidth => 500;

    public string FileName { get; }
    public string Program { get; }
    public string Facts { get; }
    /// <summary>Where it's kept on this drive.</summary>
    public string Where { get; }
    public bool IsMsi { get; }
    /// <summary>What the switches box suggests: Windows Installer's, or the usual installers' own.</summary>
    public string ArgumentsHint => IsMsi ? "e.g. /quiet /norestart — Windows Installer's" : "e.g. /S (NSIS), /VERYSILENT (Inno Setup), /quiet — its maker says which";

    [ObservableProperty] private string _version;
    [ObservableProperty] private string _arguments;

    [RelayCommand]
    private void Save() => Close(new InstallerEdit(Version.Trim(), Arguments.Trim()));
}
