using System.ComponentModel.DataAnnotations.Schema;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Satchel.Models;

/// <summary>
/// 2.0.0, Software: a settings file you care about — a PowerShell profile, .gitconfig, VS Code's or Windows Terminal's
/// settings, a tool's config — kept with copies from each place (<see cref="SettingsVersion"/>), so a change on one computer
/// can be seen, put on another, or taken back.
/// </summary>
public partial class SettingsFile : Entity
{
    [ObservableProperty][property: Encrypted] private string _name = "";
    /// <summary>Where it is, written so it works on any computer (%USERPROFILE%\.gitconfig, %APPDATA%\Code\User\settings.json).</summary>
    [ObservableProperty][property: Encrypted] private string _path = "";
    [ObservableProperty][property: Encrypted] private string _notes = "";
    /// <summary>A copy is kept by itself when the file changes at a place it's kept from.</summary>
    [ObservableProperty] private bool _autoKeep = true;
    [ObservableProperty] private double _sortOrder;

    // ----- shown by the page (not saved) -----

    /// <summary>"same", "changed", "older", "different", "missing", "none" (no copy yet), "absent" (neither), "unreadable".</summary>
    [ObservableProperty][property: NotMapped] private string _hereState = "";
    [ObservableProperty][property: NotMapped] private string _hereText = "";
    [ObservableProperty][property: NotMapped] private string _herePath = "";
    [ObservableProperty][property: NotMapped] private string _copiesText = "";
    [ObservableProperty][property: NotMapped] private bool _isOpen;

    [NotMapped] public string DisplayName => string.IsNullOrWhiteSpace(Name) ? System.IO.Path.GetFileName(Path.TrimEnd('\\', '/')) : Name.Trim();
    /// <summary>Something to do here: put a copy here, or keep the change.</summary>
    [NotMapped] public bool NeedsAttention => HereState is "changed" or "older" or "different" or "missing";

    partial void OnNameChanged(string value) => OnPropertyChanged(nameof(DisplayName));
    partial void OnPathChanged(string value) => OnPropertyChanged(nameof(DisplayName));
    partial void OnHereStateChanged(string value) => OnPropertyChanged(nameof(NeedsAttention));
}

/// <summary>2.0.0: a copy of a settings file as it was at a place, on a day — its bytes kept encrypted.</summary>
public partial class SettingsVersion : Entity
{
    [ObservableProperty] private int _fileId;
    /// <summary>The Software place it was taken at (0 = none set up then).</summary>
    [ObservableProperty] private int _placeId;
    /// <summary>The computer it was taken on (its Windows name).</summary>
    [ObservableProperty][property: Encrypted] private string _computer = "";
    [ObservableProperty] private DateTime _takenAt = DateTime.Now;
    [ObservableProperty][property: Encrypted] private byte[]? _content;
    /// <summary>The content's SHA-256, to tell copies apart without reading them.</summary>
    [ObservableProperty][property: Encrypted] private string _hash = "";
    [ObservableProperty] private int _size;
    /// <summary>Why it was kept: "" (you), "auto" (it changed), "before" (the file there before a copy was put over it).</summary>
    [ObservableProperty] private string _reason = "";

    /// <summary>The file's name, for Recently deleted (set as it's deleted; not saved).</summary>
    [NotMapped] public string FileName { get; set; } = "";
}
