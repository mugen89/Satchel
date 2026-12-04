using CommunityToolkit.Mvvm.ComponentModel;

namespace Satchel.Models;

/// <summary>
/// 2.0.0: something you added or changed lately, in "Recently changed": one row per thing, with the time of its last change,
/// for 30 days. Noted as it's saved (<see cref="Data.RecentInterceptor"/>), with its title as it was then; whether it's still
/// there, out of any trash and to be seen (private items, private tabs) is asked of its own table as the list is read.
/// </summary>
public partial class RecentChange : Entity
{
    [ObservableProperty] private DateTime _changedAt = DateTime.Now;
    /// <summary>The tab it's in (a key: "Notes", "Board"…).</summary>
    [ObservableProperty] private string _tab = "";
    /// <summary>What it is: its type's name ("Note", "TaskItem"…), and its id.</summary>
    [ObservableProperty] private string _itemType = "";
    [ObservableProperty] private int _itemId;
    [ObservableProperty][property: Encrypted] private string _title = "";
    /// <summary>Added lately, not only changed.</summary>
    [ObservableProperty] private bool _added;
}
