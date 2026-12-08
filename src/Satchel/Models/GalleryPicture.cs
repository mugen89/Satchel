using System.ComponentModel.DataAnnotations.Schema;
using CommunityToolkit.Mvvm.ComponentModel;


namespace Satchel.Models;

/// <summary>
/// 2.0.0: a picture of Satchel's own gallery — one you customised something with (a cover, a contact's photo, an icon, a
/// logo…), kept in Satchel's data (encrypted, like the rest) and offered again wherever a picture is chosen.
/// </summary>
public partial class GalleryPicture : Entity
{
    [ObservableProperty][property: Encrypted] private string _name = "";

    /// <summary>The picture, up to <see cref="Services.PictureGallery.ImageSize"/> pixels on its longer side.</summary>
    [ObservableProperty][property: Encrypted] private byte[] _image = [];

    /// <summary>A small one for the gallery's grid.</summary>
    [ObservableProperty][property: Encrypted] private byte[] _thumb = [];

    [ObservableProperty] private int _width;
    [ObservableProperty] private int _height;

    /// <summary>SHA-256 of what came in: the same picture again is the one there.</summary>
    [ObservableProperty] private string _hash = "";

    /// <summary>When it was last used for something (the gallery shows the latest first).</summary>
    [ObservableProperty] private DateTime? _usedAt;

    /// <summary>Where it was last used: "Games", "Contacts"…</summary>
    [ObservableProperty][property: Encrypted] private string _usedFor = "";

    [NotMapped] public string DisplayName => Name.Trim().Length > 0 ? Name.Trim() : "A picture";

    [NotMapped] public string Line => string.Join(" · ", new[] { Width > 0 ? $"{Width} × {Height}" : "", UsedFor.Trim() }.Where(s => s.Length > 0));

    partial void OnNameChanged(string value) => OnPropertyChanged(nameof(DisplayName));
    partial void OnUsedForChanged(string value) => OnPropertyChanged(nameof(Line));
}
