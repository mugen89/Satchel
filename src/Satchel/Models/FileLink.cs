using CommunityToolkit.Mvvm.ComponentModel;

namespace Satchel.Models;

/// <summary>
/// 2.0.0: a File vault file kept with something in another tab — a contact's document, a project's plan, a task's scan, a
/// meter's photo, a licence's key file, a trip's map, a Home &amp; car thing's manual. The file lives in the File vault
/// (encrypted, in Satchel's data on the drive); this is only the link. What it's kept with is named, not tied: deleted and
/// put back from Recently deleted with its own id, a thing finds its files again.
/// </summary>
public partial class FileLink : Entity
{
    /// <summary>What it's kept with (<see cref="Services.FileLinks"/> names them): "contact", "project", "task"…</summary>
    [ObservableProperty] private string _owner = "";
    [ObservableProperty] private int _ownerId;
    [ObservableProperty] private int _fileId;
    [ObservableProperty] private double _sortOrder;
}
