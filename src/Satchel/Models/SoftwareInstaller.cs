using System.ComponentModel.DataAnnotations.Schema;
using CommunityToolkit.Mvvm.ComponentModel;
using Satchel.Core;

namespace Satchel.Models;

/// <summary>How an installer's signature stood when it was looked at (2.0.0). Append-only: the numbers are stored.</summary>
public enum InstallerSign
{
    /// <summary>Not looked at (a kind of file that isn't signed: a zip).</summary>
    Unknown = 0,
    NotSigned = 1,
    /// <summary>Signed, and Windows says the signature is right.</summary>
    Signed = 2,
    /// <summary>Signed, but the file isn't what was signed: changed since.</summary>
    Changed = 3,
    /// <summary>Signed, but with a certificate this computer doesn't trust (or couldn't check without the internet).</summary>
    NotTrusted = 4
}

/// <summary>
/// 2.0.0: a program's installer kept on the drive, in Satchel's data (<c>Data\Installers\{Id}\{FileName}</c>), so it can be
/// installed from there on any computer — with the version it installs, the switches it runs with and who signed it.
/// The file itself isn't encrypted: Windows runs it from there.
/// </summary>
public partial class SoftwareInstaller : Entity
{
    /// <summary>The program it installs (its Software entry).</summary>
    [ObservableProperty] private int _itemId;
    /// <summary>The name it's kept under, in its own folder (named after its id).</summary>
    [ObservableProperty][property: Encrypted] private string _fileName = "";
    /// <summary>The version it installs ("" = not known).</summary>
    [ObservableProperty][property: Encrypted][NotifyPropertyChangedFor(nameof(HasVersion), nameof(VersionText), nameof(Line))] private string _version = "";
    /// <summary>What it runs with — "/S" for a quiet install ("" = nothing).</summary>
    [ObservableProperty][property: Encrypted][NotifyPropertyChangedFor(nameof(HasArguments))] private string _arguments = "";
    [ObservableProperty][NotifyPropertyChangedFor(nameof(Line))] private long _size;
    /// <summary>SHA-256 of its bytes (hex) as it was kept: the same installer isn't kept twice.</summary>
    [ObservableProperty] private string _hash = "";
    /// <summary>The file's own date (when it was made or downloaded).</summary>
    [ObservableProperty] private DateTime? _fileDate;
    /// <summary>Whose signature it has ("" = none, or not known).</summary>
    [ObservableProperty][property: Encrypted][NotifyPropertyChangedFor(nameof(SignText), nameof(Line))] private string _signer = "";
    [ObservableProperty][NotifyPropertyChangedFor(nameof(SignText), nameof(IsSignWarning), nameof(IsSigned), nameof(Line))] private InstallerSign _sign;

    // ----- worked out by the page (not saved) -----

    /// <summary>Its file is where it's kept.</summary>
    [ObservableProperty][property: NotMapped][NotifyPropertyChangedFor(nameof(Line))] private bool _isHere = true;
    /// <summary>"newer than the one here (1.94.0)" — against the version installed at this place ("" = nothing to say).</summary>
    [ObservableProperty][property: NotMapped][NotifyPropertyChangedFor(nameof(HasCompare))] private string _compareText = "";
    /// <summary>The newest of its program's (the one Install runs).</summary>
    [ObservableProperty][property: NotMapped] private bool _isNewest;

    [NotMapped] public bool HasVersion => Version.Trim().Length > 0;
    [NotMapped] public bool HasArguments => Arguments.Trim().Length > 0;
    [NotMapped] public bool HasCompare => CompareText.Length > 0;
    [NotMapped] public string VersionText => HasVersion ? Version.Trim() : "Version not known";
    [NotMapped] public string Extension => System.IO.Path.GetExtension(FileName).ToLowerInvariant();
    [NotMapped] public bool IsMsi => Extension == ".msi";
    [NotMapped] public bool IsSigned => Sign == InstallerSign.Signed;
    [NotMapped] public bool IsSignWarning => Sign is InstallerSign.Changed or InstallerSign.NotTrusted;

    /// <summary>"Signed by Mozilla Corporation", "Not signed"… ("" = not looked at).</summary>
    [NotMapped]
    public string SignText => Sign switch
    {
        InstallerSign.Signed => Signer.Length > 0 ? "Signed by " + Signer : "Signed",
        InstallerSign.NotSigned => "Not signed",
        InstallerSign.Changed => "Changed since it was signed",
        InstallerSign.NotTrusted => (Signer.Length > 0 ? "Signed by " + Signer : "Signed") + " — not trusted here",
        _ => ""
    };

    /// <summary>"Installs 1.95.3 · 98.4 MB · Signed by Microsoft Corporation" — or that its file is missing.</summary>
    [NotMapped]
    public string Line
    {
        get
        {
            if (!IsHere) return "Its file isn't in Satchel's data any more";
            var parts = new List<string> { HasVersion ? "Installs " + Version.Trim() : "Version not known", Format.Bytes(Size) };
            if (SignText.Length > 0) parts.Add(SignText);
            return string.Join(" · ", parts);
        }
    }

    partial void OnFileNameChanged(string value)
    {
        OnPropertyChanged(nameof(Extension));
        OnPropertyChanged(nameof(IsMsi));
    }
}
