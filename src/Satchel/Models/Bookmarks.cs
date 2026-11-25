using System.ComponentModel.DataAnnotations.Schema;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Satchel.Models;

/// <summary>The look of a group of bookmarks (a folder shown as a group on the page): colour, icon, place, folded (1.4.9).</summary>
public sealed class BookmarkGroupStyle
{
    public string Name { get; set; } = "";
    public string Color { get; set; } = "sky";
    public string Icon { get; set; } = "";
    public double Order { get; set; }
    public bool Collapsed { get; set; }
}

/// <summary>A saved web link with its fetched title, description, icon and preview image.</summary>
public partial class Bookmark : Entity
{
    [ObservableProperty][property: Encrypted] private string _url = "";
    [ObservableProperty][property: Encrypted] private string _title = "";
    [ObservableProperty][property: Encrypted] private string _description = "";
    /// <summary>Folder path, "/" separated ("Work/Tools"). Empty = no folder.</summary>
    [ObservableProperty][property: Encrypted] private string _folder = "";
    [ObservableProperty][property: Encrypted] private string _tags = "";
    [ObservableProperty][property: Encrypted] private string _notes = "";
    [ObservableProperty][property: Encrypted] private byte[]? _icon;
    [ObservableProperty][property: Encrypted] private byte[]? _image;
    [ObservableProperty] private bool _isFavorite;
    [ObservableProperty] private bool _isReadLater;
    [ObservableProperty] private int _visits;
    [ObservableProperty] private DateTime? _lastVisitedAt;
    [ObservableProperty] private double _sortOrder;
    [ObservableProperty] private string _color = "slate";

    // ----- the card's own look (1.4.9) -----
    /// <summary>"" = the page's look; "full", "compact", "tile" (a big icon) or "image" (the picture with the title on it).</summary>
    [ObservableProperty] private string _cardStyle = "";
    /// <summary>An emoji or a few letters shown instead of the site's icon ("" = the icon, or the first letter).</summary>
    [ObservableProperty][property: Encrypted] private string _badge = "";
    [ObservableProperty] private bool _hideImage;
    [ObservableProperty] private bool _hideDescription;
    /// <summary>Your notes show on the card.</summary>
    [ObservableProperty] private bool _showNotes;
    /// <summary>The picture is one you picked: refreshing the preview keeps it.</summary>
    [ObservableProperty] private bool _customImage;

    /// <summary>The look in use: the card's own, else the page's (set by the page; not saved).</summary>
    [ObservableProperty][property: NotMapped] private string _effectiveStyle = "full";

    [NotMapped] public bool IsCompact => EffectiveStyle == "compact";
    [NotMapped] public bool IsTile => EffectiveStyle == "tile";
    [NotMapped] public bool IsImageCard => EffectiveStyle == "image" && Image != null && !HideImage;
    [NotMapped] public bool IsFull => !IsCompact && !IsTile && !IsImageCard;
    [NotMapped] public bool ShowImage => IsFull && Image != null && !HideImage;
    [NotMapped] public bool ShowDescriptionOnCard => IsFull && HasDescription && !HideDescription;
    [NotMapped] public bool ShowNotesOnCard => ShowNotes && !string.IsNullOrWhiteSpace(Notes) && !IsTile;
    [NotMapped] public bool HasBadge => !string.IsNullOrWhiteSpace(Badge);
    [NotMapped] public bool HasAccent => Color.Length > 0 && Color != "slate";

    [NotMapped] public string Domain => Uri.TryCreate(Url, UriKind.Absolute, out var u) ? u.Host.Replace("www.", "") : Url;
    [NotMapped] public string DisplayTitle => string.IsNullOrWhiteSpace(Title) ? Domain : Title;
    [NotMapped] public IReadOnlyList<string> TagList => Note.SplitTags(Tags);
    [NotMapped] public bool HasDescription => !string.IsNullOrWhiteSpace(Description);
    [NotMapped] public string Initial => DisplayTitle.Length > 0 ? char.ToUpperInvariant(DisplayTitle[0]).ToString() : "?";

    partial void OnUrlChanged(string value)
    {
        OnPropertyChanged(nameof(Domain));
        OnPropertyChanged(nameof(DisplayTitle));
    }

    partial void OnTitleChanged(string value)
    {
        OnPropertyChanged(nameof(DisplayTitle));
        OnPropertyChanged(nameof(Initial));
    }

    partial void OnTagsChanged(string value) => OnPropertyChanged(nameof(TagList));
    partial void OnDescriptionChanged(string value) { OnPropertyChanged(nameof(HasDescription)); OnPropertyChanged(nameof(ShowDescriptionOnCard)); }

    /// <summary>Every look-dependent property, after the look or the picture changed.</summary>
    private void RaiseLook()
    {
        foreach (var n in new[] { nameof(IsCompact), nameof(IsTile), nameof(IsImageCard), nameof(IsFull), nameof(ShowImage), nameof(ShowDescriptionOnCard), nameof(ShowNotesOnCard) })
            OnPropertyChanged(n);
    }

    partial void OnEffectiveStyleChanged(string value) => RaiseLook();
    partial void OnImageChanged(byte[]? value) => RaiseLook();
    partial void OnHideImageChanged(bool value) => RaiseLook();
    partial void OnHideDescriptionChanged(bool value) => RaiseLook();
    partial void OnShowNotesChanged(bool value) => RaiseLook();
    partial void OnNotesChanged(string value) => OnPropertyChanged(nameof(ShowNotesOnCard));
    partial void OnBadgeChanged(string value) => OnPropertyChanged(nameof(HasBadge));
    partial void OnColorChanged(string value) => OnPropertyChanged(nameof(HasAccent));
}
