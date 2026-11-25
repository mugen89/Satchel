using System.ComponentModel.DataAnnotations.Schema;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Satchel.Models;

public enum BucketStatus { Dream = 0, Planned = 1, Doing = 2, Done = 3 }

/// <summary>Something to do once in your life. Done items keep when, a note and a photo — a memory.</summary>
public partial class BucketItem : Entity
{
    [ObservableProperty][property: Encrypted] private string _title = "";
    [ObservableProperty][property: Encrypted] private string _notes = "";
    /// <summary>Travel, Adventure, Learn, Create, Experience, Health, Career, Give back… (free text).</summary>
    [ObservableProperty][property: Encrypted] private string _category = "";
    [ObservableProperty][property: Encrypted] private string _place = "";
    [ObservableProperty][property: Encrypted] private string _doneNote = "";
    [ObservableProperty][property: Encrypted] private byte[]? _photo;
    [ObservableProperty][property: Encrypted] private byte[]? _thumb;
    [ObservableProperty] private string _emoji = "";
    [ObservableProperty] private string _color = "teal";
    [ObservableProperty] private BucketStatus _status;
    /// <summary>By when (a date or just a year — <see cref="TargetYear"/>).</summary>
    [ObservableProperty] private DateTime? _targetDate;
    [ObservableProperty] private int _targetYear;
    [ObservableProperty] private DateTime? _doneAt;
    [ObservableProperty] private double _sortOrder;
    /// <summary>The countdown made for it ("Count down to it"), if any.</summary>
    [ObservableProperty] private int? _countdownId;

    [NotMapped] public bool IsDone => Status == BucketStatus.Done;
    [NotMapped] public string DisplayTitle => string.IsNullOrWhiteSpace(Title) ? "Something to do" : Title;
    [NotMapped] public string StatusText => StatusName(Status);
    [NotMapped] public bool HasPhoto => Thumb != null || Photo != null;
    [NotMapped] public bool HasEmoji => Emoji.Length > 0;
    [NotMapped] public string WhenText
    {
        get
        {
            if (IsDone && DoneAt is { } d) return "Done " + Core.Format.Date(d);
            if (TargetDate is { } t) return "By " + Core.Format.Date(t);
            if (TargetYear > 0) return "By " + TargetYear;
            return "";
        }
    }
    [NotMapped] public bool HasWhen => WhenText.Length > 0;

    public static string StatusName(BucketStatus s) => s switch
    {
        BucketStatus.Planned => "Planned",
        BucketStatus.Doing => "On it",
        BucketStatus.Done => "Done",
        _ => "Someday"
    };

    partial void OnStatusChanged(BucketStatus value) => Raise();
    partial void OnTitleChanged(string value) => OnPropertyChanged(nameof(DisplayTitle));
    partial void OnTargetDateChanged(DateTime? value) => Raise();
    partial void OnTargetYearChanged(int value) => Raise();
    partial void OnDoneAtChanged(DateTime? value) => Raise();
    partial void OnThumbChanged(byte[]? value) => OnPropertyChanged(nameof(HasPhoto));
    partial void OnPhotoChanged(byte[]? value) => OnPropertyChanged(nameof(HasPhoto));
    partial void OnEmojiChanged(string value) => OnPropertyChanged(nameof(HasEmoji));

    private void Raise()
    {
        OnPropertyChanged(nameof(IsDone));
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(WhenText));
        OnPropertyChanged(nameof(HasWhen));
    }
}
