using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Models;
using Satchel.Services;

namespace Satchel.ViewModels.Dialogs;

/// <summary>An idea for the bucket list.</summary>
public sealed partial class BucketIdea(string emoji, string title, string category) : ObservableObject
{
    public string Emoji { get; } = emoji;
    public string Title { get; } = title;
    public string Category { get; } = category;
    [ObservableProperty] private bool _isPicked;
    public bool IsAlreadyThere { get; init; }

    public static IReadOnlyList<BucketIdea> All() =>
    [
        new("🌌", "See the northern lights", "Travel"), new("🗼", "Visit Japan", "Travel"), new("🏝️", "Swim in a tropical lagoon", "Travel"),
        new("🚂", "Take a long train journey across a country", "Travel"), new("🏔️", "Climb a mountain over 3000 m", "Adventure"),
        new("🪂", "Go skydiving or paragliding", "Adventure"), new("🤿", "Learn to scuba dive", "Adventure"), new("⛺", "Camp under the stars, far from any town", "Adventure"),
        new("🚗", "Do a road trip with no fixed plan", "Adventure"), new("🎈", "Fly in a hot-air balloon", "Experience"), new("🎤", "Sing on a stage", "Experience"),
        new("🏟️", "Watch a final live in the stadium", "Experience"), new("🎶", "See a favourite band in concert", "Experience"), new("🍣", "Eat at a starred restaurant", "Experience"),
        new("🗣️", "Learn to hold a conversation in a new language", "Learn"), new("🎹", "Learn to play an instrument", "Learn"), new("🧑‍🍳", "Take a cooking class abroad", "Learn"),
        new("💻", "Build and ship your own app or game", "Create"), new("📖", "Write a book (or a short story) and finish it", "Create"), new("🎨", "Paint something worth framing", "Create"),
        new("📸", "Make a photo book of a year", "Create"), new("🏃", "Run a half marathon", "Health"), new("🧘", "Do a week-long retreat", "Health"),
        new("🚴", "Ride a long-distance cycling route", "Health"), new("🤝", "Volunteer for a cause you care about", "Give back"), new("🩸", "Give blood regularly", "Give back"),
        new("🌳", "Plant a tree and watch it grow", "Give back"), new("👨‍👩‍👧", "Take a trip with the whole family", "Family"), new("🧬", "Trace your family history", "Family"),
        new("🏡", "Live abroad for a while", "Experience"), new("💼", "Start something of your own", "Career"), new("🎓", "Earn a certificate you're proud of", "Career"),
        new("🎰", "Play a live poker tournament", "Fun"), new("🎢", "Ride the world's fastest roller coaster", "Fun"), new("🎮", "Finish your gaming backlog's big one", "Fun"),
        new("🌅", "Watch the sunrise from a mountain top", "Adventure"),
    ];
}

/// <summary>Ideas to pick from (several at once). Returns the picked ideas.</summary>
public sealed partial class BucketIdeasDialogViewModel : DialogViewModel
{
    public BucketIdeasDialogViewModel(ISet<string> existing)
    {
        Ideas = BucketIdea.All().Select(i => new BucketIdea(i.Emoji, i.Title, i.Category) { IsAlreadyThere = existing.Contains(i.Title) }).ToList();
        foreach (var i in Ideas) i.PropertyChanged += (_, _) => OnPropertyChanged(nameof(PickedText));
    }

    public IReadOnlyList<BucketIdea> Ideas { get; }
    public override double DialogWidth => 640;
    public string PickedText => Ideas.Count(i => i.IsPicked) is var n && n > 0 ? $"Add {n}" : "Add";

    [RelayCommand]
    private void Toggle(BucketIdea? idea)
    {
        if (idea != null && !idea.IsAlreadyThere) idea.IsPicked = !idea.IsPicked;
    }

    [RelayCommand]
    private void Add() => Close(Ideas.Where(i => i.IsPicked).ToList());
}

/// <summary>Ticking one off: the day, what it was like, a photo. Returns true when saved.</summary>
public sealed partial class BucketDoneDialogViewModel : DialogViewModel
{
    private readonly BucketItem _item;

    public BucketDoneDialogViewModel(BucketItem item)
    {
        _item = item;
        Title = item.DisplayTitle;
        _date = item.DoneAt ?? DateTime.Today;
        _note = item.DoneNote;
        _photo = item.Photo ?? item.Thumb;
    }

    public string Title { get; }
    public override double DialogWidth => 480;
    public bool PhotoChanged { get; private set; }

    [ObservableProperty] private DateTime? _date;
    [ObservableProperty] private string _note;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPhoto))]
    private byte[]? _photo;

    public bool HasPhoto => Photo != null;

    [RelayCommand]
    private async Task ChoosePhoto()
    {
        var bytes = await PictureGallery.PickAsync(1600, true, "Bucket list");
        if (bytes == null) return;
        Photo = bytes;
        PhotoChanged = true;
    }

    [RelayCommand]
    private void Save()
    {
        _item.Status = BucketStatus.Done;
        _item.DoneAt = Date ?? DateTime.Today;
        _item.DoneNote = Note.Trim();
        if (PhotoChanged) _item.Photo = Photo;
        Close(true);
    }
}
