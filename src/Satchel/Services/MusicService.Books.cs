using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Controls;
using Satchel.Models;

namespace Satchel.Services;

/// <summary>
/// 2.0.0: audiobooks in the music player. A book's files are the queue — in order, never shuffled — played from the drive
/// at the book's own speed; Next and Previous go by chapters; your place is saved as you listen (every 10 seconds, on
/// pause, at each file's end and when something else plays).
/// </summary>
public sealed partial class MusicService
{
    private readonly AudiobookService _books;
    private DateTime _bookSaved, _bookLeft;

    /// <summary>The speeds offered for books (music keeps <see cref="Speeds"/>).</summary>
    public static IReadOnlyList<double> BookSpeeds { get; } = [0.75, 1, 1.25, 1.5, 1.75, 2, 2.5, 3];

    /// <summary>The audiobook playing, or null when it's music.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBook), nameof(SpeedChoices), nameof(SleepMenu))]
    private Audiobook? _playingBook;

    public bool IsBook => PlayingBook != null;

    /// <summary>The speed menu: a book's speeds go up to 3×.</summary>
    public IReadOnlyList<double> SpeedChoices => IsBook ? BookSpeeds : Speeds;

    private static IReadOnlyList<ViewModels.Choice<string>>? _bookSleep;

    /// <summary>The sleep timer's choices for a book: "at the end of this chapter".</summary>
    public static IReadOnlyList<ViewModels.Choice<string>> BookSleepChoices =>
        _bookSleep ??= SleepChoices.Select(c => c.Value == "song" ? c with { Label = "At the end of this chapter" } : c).ToList();

    /// <summary>The sleep timer's menu (a book's or the music's).</summary>
    public IReadOnlyList<ViewModels.Choice<string>> SleepMenu => IsBook ? BookSleepChoices : SleepChoices;

    /// <summary>Back or forward by some seconds (a book's ⟲10 and 30⟳ buttons).</summary>
    [RelayCommand]
    private void SkipBy(object? value)
    {
        if (value is double d) Skip(d);
        else if (value is string s && double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var p)) Skip(p);
    }

    /// <summary>The chapter playing (its index in the book's chapters); -1 for music.</summary>
    [ObservableProperty] private int _bookChapter = -1;

    /// <summary>A book came to its end (it's marked finished).</summary>
    public event Action<Audiobook>? BookFinished;

    private static double BookSpeed(Audiobook b) => b.Speed is >= 0.25 and <= 3 ? b.Speed : 1;

    /// <summary>Plays a book from a place: its files become the queue, at the book's own speed. False when it has no files.</summary>
    public bool PlayBook(Audiobook book, int part, double position)
    {
        var contents = book.Contents;
        if (contents.Parts.Count == 0) return false;
        // another book keeps where it was
        if (PlayingBook is { } other && other.Id != book.Id) SaveBookPlace();
        part = Math.Clamp(part, 0, contents.Parts.Count - 1);
        var entries = new List<MusicTrack>();
        for (int i = 0; i < contents.Parts.Count; i++)
        {
            entries.Add(new MusicTrack
            {
                Title = PartTitle(book, i, 0), Artist = book.DisplayTitle, Duration = contents.Parts[i].Length, Thumbnail = book.Cover,
                FilePath = AudiobookService.PartPath(book, i), BookPart = i
            });
        }
        SourceName = book.DisplayTitle;
        _listOrder = entries;
        _queue = [.. entries];
        PlayingBook = book;
        _failuresInRow = 0;
        _player?.SetRate(BookSpeed(book));
        RaiseSpeed();
        book.LastPlayedAt = DateTime.Now;
        PlayEntry(entries[part], Math.Max(0, position));
        SaveBookPlace();
        return true;
    }

    /// <summary>Plays one of the book's chapters from its start (the book playing; else <paramref name="book"/> from there).</summary>
    public void PlayChapter(Audiobook book, int index)
    {
        var chapters = book.Contents.Chapters;
        if (index < 0 || index >= chapters.Count) return;
        var c = chapters[index];
        if (PlayingBook?.Id == book.Id && Current is { } t && t.BookPart == c.Part)
        {
            Seek(c.Start);
            if (!IsPlaying) PlayPause();
            BookTick();
            return;
        }
        if (PlayingBook?.Id == book.Id && c.Part < _queue.Count) { PlayEntry(_queue[c.Part], c.Start); SaveBookPlace(); return; }
        PlayBook(book, c.Part, c.Start);
    }

    /// <summary>A file's name in the player: its chapter at that place, else the file's name.</summary>
    private static string PartTitle(Audiobook book, int part, double position)
    {
        var c = book.Contents;
        int at = c.ChapterAt(part, position);
        if (at >= 0 && c.Chapters[at].Part == part) return c.Chapters[at].Title;
        var file = c.Parts[part].File;
        return file.Length > 0 ? System.IO.Path.GetFileNameWithoutExtension(file) : book.DisplayTitle;
    }

    /// <summary>A file of the book starts: the chapter and the player's title follow.</summary>
    private void OnBookEntry(MusicTrack entry, double start)
    {
        if (PlayingBook is not { } book || !entry.IsBookPart) return;
        BookChapter = book.Contents.ChapterAt(entry.BookPart, start);
        var title = PartTitle(book, entry.BookPart, start);
        if (entry.Title != title) entry.Title = title;
        RaiseCurrent();
    }

    /// <summary>While a book plays: the chapter (and the player's title) follow the time, and the place is saved every 10 s.</summary>
    private void BookTick()
    {
        if (PlayingBook is not { } book || Current is not { IsBookPart: true } t) return;
        var c = book.Contents;
        int chapter = c.ChapterAt(t.BookPart, Position);
        if (chapter != BookChapter)
        {
            int was = BookChapter;
            BookChapter = chapter;
            var title = PartTitle(book, t.BookPart, Position);
            if (t.Title != title) { t.Title = title; RaiseCurrent(); }
            // the sleep timer "at the end of this chapter", for chapters inside one file
            if (_sleepMode == "song" && was >= 0 && chapter == was + 1 && was < c.Chapters.Count && c.Chapters[was].Part == t.BookPart && IsPlaying && _player != null)
            {
                _player.Pause();
                IsPlaying = false;
                SetSleep("");
                SaveBookPlace();
                _toasts.Info("Sleep timer: the book is paused at the end of the chapter");
                return;
            }
        }
        if (IsPlaying && DateTime.Now - _bookSaved > TimeSpan.FromSeconds(10)) SaveBookPlace();
    }

    /// <summary>Next and Previous by chapters while a book plays. False when it's music (or the book has no chapters).</summary>
    private bool BookStep(int delta)
    {
        if (PlayingBook is not { } book || Current is not { IsBookPart: true } t) return false;
        var c = book.Contents;
        if (c.Chapters.Count == 0) return false;
        int at = c.ChapterAt(t.BookPart, Position);
        int to = at + delta;
        // Previous a few seconds into a chapter goes back to its start first
        if (delta < 0 && at >= 0 && c.Chapters[at].Part == t.BookPart && Position - c.Chapters[at].Start > 4) to = at;
        if (to >= c.Chapters.Count) return true; // the last chapter: Next does nothing
        PlayChapter(book, Math.Max(0, to));
        return true;
    }

    /// <summary>Your place in the book playing, saved now.</summary>
    public void SaveBookPlace()
    {
        if (PlayingBook is not { } book) return;
        if (Current is { IsBookPart: true } t)
        {
            book.Part = t.BookPart;
            book.Position = Position;
        }
        _bookSaved = DateTime.Now;
        _ = _books.SavePlaceAsync(book);
    }

    /// <summary>Something else plays (or nothing does): the book keeps its place and music its own speed.</summary>
    private void LeaveBook()
    {
        if (PlayingBook == null) return;
        SaveBookPlace();
        PlayingBook = null;
        BookChapter = -1;
        _bookLeft = DateTime.Now;
        _player?.SetRate(_settings.Current.MusicSpeed);
        RaiseSpeed();
    }

    /// <summary>The last file ended: the book is finished, and starts from the beginning next time.</summary>
    private void FinishBook()
    {
        if (PlayingBook is not { } book) return;
        PlayingBook = null;
        BookChapter = -1;
        _bookLeft = DateTime.Now;
        Stop();
        _player?.SetRate(_settings.Current.MusicSpeed);
        RaiseSpeed();
        _ = _books.SetFinishedAsync(book, true, fromStart: true);
        _toasts.Success($"You've finished “{book.DisplayTitle}”");
        BookFinished?.Invoke(book);
    }

    /// <summary>The book's file can't be played: no skipping through the rest of the book.</summary>
    private bool BookError(int code)
    {
        if (PlayingBook is not { } book) return false;
        _toasts.Warning(code == YouTubePlayer.FileErrorCode
            ? $"“{book.DisplayTitle}” can't be played here — its files aren't on this computer. Is the drive plugged in?"
            : $"A file of “{book.DisplayTitle}” can't be played.");
        SaveBookPlace();
        // stopped where it was (Play tries that place again)
        IsPlaying = false;
        IsBuffering = false;
        return true;
    }

    /// <summary>To another entry without playing it (it waits, paused at its start).</summary>
    private void MoveTo(MusicTrack entry)
    {
        foreach (var t in _queue) t.IsCurrent = ReferenceEquals(t, entry);
        Current = entry;
        Position = 0;
        Duration = entry.Duration;
        OnBookEntry(entry, 0);
        LoadEntry(entry, 0, autoplay: false);
        RaiseQueue();
    }

    /// <summary>The player knows how long a book's file is (its header didn't say): kept with the book.</summary>
    private void LearnBookLength(MusicTrack entry, double duration)
    {
        entry.Duration = Math.Round(duration);
        if (PlayingBook is not { } book || !Security.Crypto.IsUnlocked) return;
        var contents = book.Contents;
        if (entry.BookPart < 0 || entry.BookPart >= contents.Parts.Count || Math.Abs(contents.Parts[entry.BookPart].Length - duration) <= 1) return;
        contents.Parts[entry.BookPart] = contents.Parts[entry.BookPart] with { Length = Math.Round(duration, 1) };
        book.ContentsJson = contents.ToJson();
        book.Length = contents.Length;
        _ = _books.SaveLengthsAsync(book);
    }

    private void RaiseSpeed()
    {
        OnPropertyChanged(nameof(Speed));
        OnPropertyChanged(nameof(SpeedText));
    }
}
