using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Models;
using Satchel.Services;

namespace Satchel.ViewModels.Dialogs;

/// <summary>What the audiobook dialog gives back.</summary>
public sealed record AudiobookEdit(string Title, string Author, bool IsPrivate);

/// <summary>2.0.0: an audiobook's name, author and privacy (its files stay as they are).</summary>
public sealed partial class AudiobookDialogViewModel : DialogViewModel
{
    public AudiobookDialogViewModel(Audiobook book, string where)
    {
        _title = book.Title;
        _author = book.Author;
        _isPrivate = book.IsPrivate;
        Where = where;
        var c = book.Contents;
        Facts = (c.Parts.Count == 1 ? "1 file" : $"{c.Parts.Count:#,0} files") + " · " + (c.Chapters.Count == 1 ? "1 chapter" : $"{c.Chapters.Count:#,0} chapters")
            + (book.Length > 0 ? " · " + MusicService.LengthText(book.Length) : "");
    }

    public override double DialogWidth => 480;

    /// <summary>Where its files are on this computer.</summary>
    public string Where { get; }
    public string Facts { get; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    private string _title;

    [ObservableProperty] private string _author;
    [ObservableProperty] private bool _isPrivate;

    private bool CanSave => !string.IsNullOrWhiteSpace(Title);

    [RelayCommand(CanExecute = nameof(CanSave))]
    private void Save() => Close(new AudiobookEdit(Title.Trim(), Author.Trim(), IsPrivate));
}
