using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Services;

namespace Satchel.ViewModels.Dialogs;

/// <summary>
/// The tags of a project you follow (1.5.19): every tag you use, the project's ticked — click to tick or untick, or type new
/// ones. Returns the ticked tags (a <see cref="List{T}"/> of strings), or null when cancelled.
/// </summary>
public sealed partial class FollowTagsDialogViewModel : DialogViewModel
{
    public FollowTagsDialogViewModel(string project, IEnumerable<string> current, IEnumerable<string> known)
    {
        Project = project;
        var have = current.ToList();
        foreach (var name in have.Concat(known).Distinct(StringComparer.CurrentCultureIgnoreCase))
            Picks.Add(new TagPick(name, have.Contains(name, StringComparer.CurrentCultureIgnoreCase)));
    }

    public string Project { get; }
    public override double DialogWidth => 520;
    public ObservableCollection<TagPick> Picks { get; } = [];
    public bool HasPicks => Picks.Count > 0;

    [ObservableProperty] private string _newTags = "";

    [RelayCommand]
    private void ToggleTag(TagPick? pick)
    {
        if (pick != null) pick.State = !pick.IsOn;
    }

    /// <summary>The tags typed in the box: ticked (new ones join the list).</summary>
    [RelayCommand]
    private void AddNew()
    {
        foreach (var t in GitHubUpdates.SplitLabels(NewTags))
        {
            if (Picks.FirstOrDefault(p => p.Name.Equals(t, StringComparison.CurrentCultureIgnoreCase)) is { } have) have.State = true;
            else Picks.Add(new TagPick(t, true));
        }
        NewTags = "";
        OnPropertyChanged(nameof(HasPicks));
    }

    [RelayCommand]
    private void Save()
    {
        AddNew();
        Close(Picks.Where(p => p.IsOn).Select(p => p.Name).ToList());
    }
}
