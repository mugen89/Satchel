using CommunityToolkit.Mvvm.ComponentModel;

namespace Satchel.Models;

/// <summary>
/// 2.0.0: something the clean-up pass asked about and you kept: it isn't asked about again for a while
/// (<see cref="Services.CleanupService.KeepFor"/>). Only its kind and id, never a title.
/// </summary>
public partial class CleanupMark : Entity
{
    /// <summary>The kind of thing: "task", "feed", "channel", "bookmark" or "note" (<see cref="Services.StaleKind"/>).</summary>
    [ObservableProperty] private string _kind = "";
    [ObservableProperty] private int _itemId;
    [ObservableProperty] private DateTime _keptAt = DateTime.Now;
}
