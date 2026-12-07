using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using Satchel.Core;
using Satchel.Models;
using Satchel.Services;

namespace Satchel.ViewModels;

/// <summary>
/// 2.0.0: text from a picture — Windows reads it, on this computer (<see cref="OcrService"/>): a picture file or the one copied
/// (a screenshot: Win+Shift+S), into a new note (New note ▾) or the note that's open (its ⋯ menu).
/// </summary>
public sealed partial class NotesViewModel
{
    /// <summary>Under the kinds of note and the template in New note ▾ (items like theirs: the menu makes them the same way).</summary>
    public static IReadOnlyList<Choice<string>> FromPictureChoices { get; } =
    [
        new("picture-file", "Text from a picture…", Glyphs.Picture),
        new("picture-copied", "Text from a copied picture", Glyphs.Photo),
    ];

    /// <summary>A picture's text is being read (the commands wait).</summary>
    [ObservableProperty] private bool _isReadingPicture;

#if DEBUG
    /// <summary>Tests: the picture "copied" — the clipboard is the user's, and tests never touch it.</summary>
    internal static Func<BitmapSource?>? CopiedPictureForTests;
#endif

    /// <summary>New note ▾ → Text from a picture: a new note with what Windows reads in it ("file": one picked; "copied": the one copied).</summary>
    [RelayCommand]
    private async Task NewFromPicture(string? source)
    {
        if (PickPicture(source) is { } picture) await NewFromPictureAsync(picture.Image, picture.Name);
    }

    /// <summary>⋯ → Text from a picture: what Windows reads in it, into the note that's open.</summary>
    [RelayCommand]
    private async Task TextFromPicture(string? source)
    {
        if (Editor != null && PickPicture(source) is { } picture) await TextFromPictureAsync(picture.Image, picture.Name);
    }

    /// <summary>A picture to read: a file picked, or the one copied (a picture, or a picture file copied in Explorer).</summary>
    private (BitmapSource Image, string Name)? PickPicture(string? source)
    {
        if (IsReadingPicture) return null;
        if (source == "copied")
        {
            if (CopiedPicture() is { } copied) return copied;
            _toasts.Info("Copy a picture first — Win+Shift+S takes one of the screen");
            return null;
        }
        var dialog = new OpenFileDialog
        {
            Title = "A picture to read the text in",
            Filter = "Pictures|*.png;*.jpg;*.jpeg;*.jfif;*.bmp;*.gif;*.tif;*.tiff;*.webp;*.heic|All files|*.*"
        };
        if (dialog.ShowDialog() != true) return null;
        try { return (OcrService.Load(dialog.FileName), Path.GetFileName(dialog.FileName)); }
        catch (InvalidDataException e)
        {
            _toasts.Error(e.Message);
            return null;
        }
    }

    private static (BitmapSource Image, string Name)? CopiedPicture()
    {
        const string name = "the copied picture";
#if DEBUG
        if (CopiedPictureForTests != null) return CopiedPictureForTests() is { } test ? (test, name) : null;
#endif
        try
        {
            if (Clipboard.ContainsFileDropList()
                && Clipboard.GetFileDropList().Cast<string>().FirstOrDefault(ImageService.IsImageFile) is { } file && File.Exists(file))
                return (OcrService.Load(file), Path.GetFileName(file));
            if (Clipboard.ContainsData("PNG") && Clipboard.GetData("PNG") is MemoryStream png)
            {
                var frame = BitmapDecoder.Create(png, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad).Frames[0];
                frame.Freeze();
                return (frame, name);
            }
            if (Clipboard.ContainsImage() && Clipboard.GetImage() is { } image) return (image, name);
        }
        catch (Exception e) when (e is InvalidDataException or NotSupportedException or System.Runtime.InteropServices.ExternalException or FileFormatException)
        {
            // the clipboard was busy, or what's on it isn't a picture after all
        }
        return null;
    }

    /// <summary>A picture file read into a new note (New note ▾, and tests).</summary>
    public async Task<Note?> NewFromPictureFileAsync(string path)
    {
        BitmapSource image;
        try { image = await Task.Run(() => OcrService.Load(path)); }
        catch (InvalidDataException e)
        {
            _toasts.Error(e.Message);
            return null;
        }
        return await NewFromPictureAsync(image, Path.GetFileName(path));
    }

    /// <summary>A new note with the text in the picture — its first line the title, when it reads like one.</summary>
    public async Task<Note?> NewFromPictureAsync(BitmapSource image, string name)
    {
        var text = await ReadPictureAsync(image);
        if (text == null) return null;
        var (content, plain) = RichTextUtil.Append(null, text.Lines);
        var note = new Note
        {
            Type = NoteType.Text,
            Title = PictureTitle(text.Lines, name),
            Content = content,
            PlainText = plain,
            NotebookId = SelectedFilter.Payload is Notebook nb ? nb.Id : null,
            SortOrder = (_all.Count == 0 ? 0 : _all.Min(n => n.SortOrder)) - 1,
            Tags = SelectedFilter.Payload is string tag ? tag : ""
        };
        if (IsTrashView || IsArchiveView || SelectedFilter == JournalFilter) SelectedFilter = AllFilter;
        await _store.AddAsync(note);
        _all.Add(note);
        if (!string.IsNullOrWhiteSpace(SearchText)) SearchText = "";
        ApplyFilter();
        await OpenAsync(note);
        _toasts.Success($"Read {LinesText(text.Lines.Count)} from {name}{LanguageText(text)}");
        return note;
    }

    /// <summary>A picture file read into the note that's open (tests).</summary>
    public async Task<bool> TextFromPictureFileAsync(string path)
    {
        BitmapSource image;
        try { image = await Task.Run(() => OcrService.Load(path)); }
        catch (InvalidDataException e)
        {
            _toasts.Error(e.Message);
            return false;
        }
        return await TextFromPictureAsync(image, Path.GetFileName(path));
    }

    /// <summary>The text in the picture into the note that's open: at the caret in a text note, items in a list, lines at the end of code.</summary>
    public async Task<bool> TextFromPictureAsync(BitmapSource image, string name)
    {
        var editor = Editor;
        if (editor == null) return false;
        var text = await ReadPictureAsync(image);
        if (text == null || Editor != editor) return false;
        var where = editor.AddLines(text.Lines);
        _toasts.Success($"Read {LinesText(text.Lines.Count)} from {name} — {where}{LanguageText(text)}");
        return true;
    }

    private async Task<OcrText?> ReadPictureAsync(BitmapSource image)
    {
        if (IsReadingPicture) return null;
        IsReadingPicture = true;
        try
        {
            var text = await OcrService.ReadAsync(image);
            if (text == null)
            {
                _toasts.Error("Windows can't read text here: it needs a language with text recognition — Windows Settings → Time & language → "
                              + "Language & region → a language's ⋯ → Language options → Optical character recognition.");
                return null;
            }
            if (text.Lines.Count == 0)
            {
                _toasts.Info("Windows found no text in that picture");
                return null;
            }
            return text;
        }
        catch (Exception ex)
        {
            App.Log("Notes: text from a picture", ex);
            _toasts.Error("Windows couldn't read that picture.");
            return null;
        }
        finally
        {
            IsReadingPicture = false;
        }
    }

    /// <summary>The first line when it reads like a title (3+ letters, not too long); else "Text from …".</summary>
    internal static string PictureTitle(IReadOnlyList<string> lines, string name)
    {
        var first = lines.Count > 0 ? lines[0].Trim() : "";
        if (first.Count(char.IsLetter) >= 3 && first.Length <= 60) return first;
        return name == "the copied picture" ? "Text from a copied picture" : $"Text from {Path.GetFileNameWithoutExtension(name)}";
    }

    private static string LinesText(int n) => n == 1 ? "1 line" : $"{n:#,0} lines";

    /// <summary>" (in Bulgarian)" — when Windows can read more than one language here, which one it read in.</summary>
    private static string LanguageText(OcrText text) =>
        OcrService.Languages.Count > 1 && text.Language.Length > 0 ? $" (read as {text.Language})" : "";
}
