using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Core;
using Satchel.Models;
using Satchel.Services;

namespace Satchel.ViewModels.Dialogs;

public sealed partial class LinkRow : ObservableObject
{
    [ObservableProperty] private string _label = "";
    [ObservableProperty] private string _url = "";
}

/// <summary>A piece of work: what it is, who for, when, the story, skills and links. Returns true when saved, "delete" to delete.</summary>
public sealed partial class PortfolioItemDialogViewModel : DialogViewModel
{
    private readonly PortfolioItem? _existing;

    public PortfolioItemDialogViewModel(PortfolioItem? existing, IReadOnlyList<string> categories, PortfolioItem? template = null)
    {
        _existing = existing;
        Categories = categories.Count > 0 ? categories : ["Web", "App", "Design", "Photography", "Writing", "Video", "Data"];
        var src = existing ?? template;
        if (src != null)
        {
            _title = src.Title;
            _subtitle = src.Subtitle;
            _client = src.Client;
            _category = src.Category;
            _description = src.Description;
            _skills = src.Skills;
            _startDate = src.StartDate;
            _endDate = src.EndDate;
            _status = src.Status;
            _isFeatured = src.IsFeatured;
            foreach (var l in src.Links) Links.Add(new LinkRow { Label = l.Label, Url = l.Url });
        }
        if (Links.Count == 0) Links.Add(new LinkRow());
    }

    public string Heading => _existing == null ? "Add work" : "Edit work";
    public bool CanDelete => _existing != null;
    public override double DialogWidth => 640;
    public IReadOnlyList<string> Categories { get; }
    public static IReadOnlyList<Choice<PortfolioStatus>> Statuses { get; } =
        [new(PortfolioStatus.Published, "Show it"), new(PortfolioStatus.Draft, "Draft"), new(PortfolioStatus.Archived, "Archived")];

    public ObservableCollection<LinkRow> Links { get; } = [];

    [ObservableProperty] private string _title = "";
    [ObservableProperty] private string _subtitle = "";
    [ObservableProperty] private string _client = "";
    [ObservableProperty] private string _category = "";
    [ObservableProperty] private string _description = "";
    [ObservableProperty] private string _skills = "";
    [ObservableProperty] private DateTime? _startDate;
    [ObservableProperty] private DateTime? _endDate;
    [ObservableProperty] private PortfolioStatus _status;
    [ObservableProperty] private bool _isFeatured;
    [ObservableProperty] private string? _error;

    partial void OnTitleChanged(string value) => Error = null;

    [RelayCommand] private void SetStatus(PortfolioStatus? s) { if (s != null) Status = s.Value; }
    [RelayCommand] private void AddLink() => Links.Add(new LinkRow());
    [RelayCommand] private void RemoveLink(LinkRow? row) { if (row != null) Links.Remove(row); }

    [RelayCommand]
    private void Save()
    {
        if (Title.Trim().Length == 0) { Error = "Give it a title."; return; }
        Close(true);
    }

    [RelayCommand] private void Delete() => Close("delete");

    public PortfolioItem Apply(PortfolioItem? target = null)
    {
        var i = target ?? _existing ?? new PortfolioItem();
        i.Title = Title.Trim();
        i.Subtitle = Subtitle.Trim();
        i.Client = Client.Trim();
        i.Category = Category.Trim();
        i.Description = Description.Trim();
        i.Skills = string.Join(", ", Note.SplitTags(Skills));
        i.StartDate = StartDate;
        i.EndDate = EndDate;
        i.Status = Status;
        i.IsFeatured = IsFeatured;
        i.LinksJson = PortfolioLink.Serialize(Links.Select(l => new PortfolioLink { Label = l.Label.Trim(), Url = l.Url.Trim() }));
        return i;
    }
}

/// <summary>Who the portfolio belongs to and how the exported site looks.</summary>
public sealed partial class PortfolioProfileDialogViewModel : DialogViewModel
{
    private readonly Func<Task<CvPerson?>>? _fromCv;

    public PortfolioProfileDialogViewModel(PortfolioProfile profile, Func<Task<CvPerson?>>? fromCv)
    {
        Profile = PortfolioProfile.Parse(profile.Serialize());
        _fromCv = fromCv;
    }

    public PortfolioProfile Profile { get; }
    public override double DialogWidth => 600;
    public IReadOnlyList<ColorOption> Accents => CvRenderer.Accents;
    public bool CanUseCv => _fromCv != null;

    [RelayCommand] private void SetAccent(string? key) { if (key != null) Profile.Accent = key; }
    [RelayCommand] private void SetTheme(string? theme) { Profile.SiteTheme = theme == "dark" ? "dark" : "light"; }

    [RelayCommand]
    private async Task ChoosePhoto()
    {
        if (await PictureGallery.PickAsync(480, true, "Portfolio") is { } bytes) Profile.PhotoBytes = bytes;
    }

    [RelayCommand] private void RemovePhoto() => Profile.PhotoBytes = null;

    /// <summary>Fills in what's empty from your latest CV.</summary>
    [RelayCommand]
    private async Task UseCv()
    {
        if (_fromCv == null || await _fromCv() is not { } p) return;
        if (Profile.Name.Trim().Length == 0) Profile.Name = p.FullName;
        if (Profile.Headline.Trim().Length == 0) Profile.Headline = p.Headline;
        if (Profile.Email.Trim().Length == 0) Profile.Email = p.Email;
        if (Profile.Location.Trim().Length == 0) Profile.Location = p.Location;
        if (Profile.Website.Trim().Length == 0) Profile.Website = p.Website;
        if (Profile.LinkedIn.Trim().Length == 0) Profile.LinkedIn = p.LinkedIn;
        if (Profile.GitHub.Trim().Length == 0) Profile.GitHub = p.GitHub;
    }

    [RelayCommand] private void Save() => Close(true);
}
