using System.ComponentModel.DataAnnotations.Schema;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Satchel.Models;

/// <summary>
/// 2.0.0: something deleted, in "Recently deleted" for 30 days. What the delete took away is kept row by row, value by
/// value as it was stored (encrypted values stay encrypted), in the BinCells table (see <see cref="Data.Bin"/>) — this is
/// what the list shows of it. Hidden like the thing was: private, or with its tab while that tab is hidden.
/// </summary>
public partial class BinEntry : Entity
{
    [ObservableProperty] private DateTime _deletedAt = DateTime.Now;
    /// <summary>The tab it was deleted from (a key: "Board", "Tasks"…).</summary>
    [ObservableProperty] private string _tab = "";
    /// <summary>The privacy bits of the tab(s) it lives in (<see cref="Core.TabBits"/>): hidden with them.</summary>
    [ObservableProperty] private long _tabBits;
    /// <summary>What was deleted: its type's name ("Board", "TaskItem"…), and the ids, as ",5,9,".</summary>
    [ObservableProperty] private string _itemType = "";
    [ObservableProperty] private string _itemIds = "";
    /// <summary>How many things (one delete can take several: "3 tasks").</summary>
    [ObservableProperty] private int _count = 1;
    [ObservableProperty][property: Encrypted] private string _title = "";
    /// <summary>The rows deleted (the thing itself and what went with it), and about how many bytes are kept.</summary>
    [ObservableProperty] private int _rows;
    [ObservableProperty] private long _size;

    [NotMapped] public IEnumerable<int> Ids =>
        ItemIds.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(s => int.TryParse(s, out var id) ? id : 0).Where(id => id > 0);
}
