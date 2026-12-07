using CommunityToolkit.Mvvm.ComponentModel;

namespace Satchel.Models;

/// <summary>
/// 2.0.0: a tag as a thing of its own, for what needs one: a pin in the sidebar keeps its id (the settings can be read before
/// Satchel is unlocked, so they never hold a tag's name), and "Recently deleted" keeps it when it's taken off everything, to
/// put it back. Made only then. The tags themselves stay where they've always been: in each thing's own Tags.
/// </summary>
public partial class TagInfo : Entity
{
    /// <summary>As it's spelled, without the #.</summary>
    [ObservableProperty][property: Encrypted] private string _name = "";
}
