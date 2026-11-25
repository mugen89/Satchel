using System.ComponentModel.DataAnnotations.Schema;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Satchel.Models;

public enum GameStatus { Playing = 0, Backlog = 1, Wishlist = 2, Completed = 3, Dropped = 4 }

public partial class Game : Entity
{
    [ObservableProperty][property: Encrypted] private string _title = "";
    [ObservableProperty][property: Encrypted] private string _platform = "";
    [ObservableProperty][property: Encrypted] private string _genre = "";
    [ObservableProperty][property: Encrypted] private string _notes = "";
    [ObservableProperty][property: Encrypted] private string _tags = "";
    [ObservableProperty][property: Encrypted] private string _storeUrl = "";
    [ObservableProperty][property: Encrypted] private byte[]? _cover;
    [ObservableProperty] private GameStatus _status = GameStatus.Backlog;
    [ObservableProperty] private double _hours;
    [ObservableProperty] private int _rating;
    [ObservableProperty] private int _completion;
    [ObservableProperty] private DateTime? _startedAt;
    [ObservableProperty] private DateTime? _finishedAt;
    [ObservableProperty] private DateTime? _lastPlayedAt;
    [ObservableProperty] private double _sortOrder;
    [ObservableProperty] private bool _isFavorite;
    [ObservableProperty] private int _steamAppId;
    [ObservableProperty] private string _color = "sky";
    /// <summary>
    /// A category of your own (an extra board column such as "On hold" or "Co-op"). Null = the column of its status.
    /// The status is kept, so stats and the diary still know whether it was finished.
    /// </summary>
    [ObservableProperty] private int? _categoryId;

    [NotMapped] public string HoursText => Hours <= 0 ? "Not played" : Hours < 1 ? $"{Math.Round(Hours * 60)} min" : $"{Hours:0.#} h";
    [NotMapped] public string StatusText => Status switch
    {
        GameStatus.Playing => "Playing",
        GameStatus.Backlog => "Backlog",
        GameStatus.Wishlist => "Wishlist",
        GameStatus.Completed => "Completed",
        _ => "Dropped"
    };

    /// <summary>The board column it's in: a status name, or "cat:&lt;id&gt;" for a category of your own.</summary>
    [NotMapped] public string ColumnKey => CategoryId is int id ? GameCategory.KeyOf(id) : Status.ToString();

    /// <summary>The name of its column (set by the Games page, since categories live there).</summary>
    [ObservableProperty][property: NotMapped] private string _columnTitle = "";

    partial void OnHoursChanged(double value) => OnPropertyChanged(nameof(HoursText));

    partial void OnStatusChanged(GameStatus value)
    {
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(ColumnKey));
    }

    partial void OnCategoryIdChanged(int? value) => OnPropertyChanged(nameof(ColumnKey));
}

/// <summary>A category of your own on the Games board (an extra column). A private category hides its games.</summary>
public partial class GameCategory : Entity
{
    [ObservableProperty][property: Encrypted] private string _name = "";
    [ObservableProperty] private string _icon = "";
    [ObservableProperty] private string _color = "teal";
    [ObservableProperty] private double _sortOrder;

    [NotMapped] public string Key => KeyOf(Id);
    public static string KeyOf(int id) => $"cat:{id}";

    public static int? IdOf(string? key) => key != null && key.StartsWith("cat:", StringComparison.Ordinal) && int.TryParse(key[4..], out var id) ? id : null;
}

public partial class PlaySession : Entity
{
    [ObservableProperty] private int _gameId;
    [ObservableProperty] private DateTime _date = DateTime.Now;
    [ObservableProperty] private int _minutes;
    [ObservableProperty][property: Encrypted] private string _note = "";

    [NotMapped] public string DurationText => Minutes < 60 ? $"{Minutes} min" : $"{Minutes / 60} h {Minutes % 60:00} min";
}
