using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Core;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels.Dialogs;

namespace Satchel.ViewModels;

/// <summary>An audiobook on the Audiobooks shelf: its picture, names, and how far you are.</summary>
public sealed partial class BookCard(Audiobook book) : ObservableObject
{
    public Audiobook Book { get; } = book;

    [ObservableProperty] private bool _isHere = true;
    [ObservableProperty] private bool _isPlaying;
    /// <summary>It's the book in the player (playing or paused).</summary>
    [ObservableProperty] private bool _isLoaded;
    [ObservableProperty] private double _progress;
    [ObservableProperty] private string _progressText = "";
    [ObservableProperty] private string _chapterText = "";

    public string Title => Book.DisplayTitle;
    public string Author => Book.Author.Trim();
    public bool HasAuthor => Author.Length > 0;
    public byte[]? Cover => Book.Cover;
    public bool HasCover => Book.Cover is { Length: > 0 };
    public bool IsFinished => Book.IsFinished;
    public string SpeedText => MusicService.SpeedLabel(Book.Speed is >= 0.25 and <= 3 ? Book.Speed : 1);
    public string PlayText => IsPlaying ? "Pause" : IsFinished ? "Listen again" : Book.IsStarted ? "Continue" : "Start listening";

    /// <summary>Its names, picture and place changed: everything shown is worked out again.</summary>
    public void Update(MusicService player)
    {
        var b = Book;
        var c = b.Contents;
        bool loaded = player.PlayingBook?.Id == b.Id;
        IsLoaded = loaded;
        IsPlaying = loaded && player.IsPlaying;
        int part = b.Part;
        double position = b.Position;
        if (loaded && player.Current is { IsBookPart: true } t) { part = t.BookPart; position = player.Position; }
        double length = c.Length > 0 ? c.Length : b.Length;
        double done = c.Elapsed(part, position);
        int chapter = c.ChapterAt(part, position);
        Progress = b.IsFinished ? 1 : length > 0 ? Math.Clamp(done / length, 0, 1) : 0;
        string left = length > 0 ? MusicService.LengthText(Math.Max(0, length - done)) : "";
        ProgressText = b.IsFinished ? "Finished" + (b.FinishedAt is { } at ? " · " + at.ToString("d MMM yyyy") : "")
            : !b.IsStarted ? (length > 0 ? MusicService.LengthText(length) : c.Parts.Count == 1 ? "1 file" : $"{c.Parts.Count:#,0} files")
            : left.Length > 0 ? $"{left} left" : "Started";
        ChapterText = c.Chapters.Count == 0 ? "" : b.IsStarted && !b.IsFinished && chapter >= 0
            ? $"Chapter {chapter + 1} of {c.Chapters.Count:#,0}" : c.Chapters.Count == 1 ? "1 chapter" : $"{c.Chapters.Count:#,0} chapters";
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(Author));
        OnPropertyChanged(nameof(HasAuthor));
        OnPropertyChanged(nameof(Cover));
        OnPropertyChanged(nameof(HasCover));
        OnPropertyChanged(nameof(IsFinished));
        OnPropertyChanged(nameof(SpeedText));
        OnPropertyChanged(nameof(PlayText));
    }
}

/// <summary>A chapter of the open book.</summary>
public sealed partial class ChapterRow(int index, string title, string startText, string lengthText) : ObservableObject
{
    public int Index { get; } = index;
    public string Number => (Index + 1).ToString();
    public string Title { get; } = title;
    public string StartText { get; } = startText;
    public string LengthText { get; } = lengthText;
    [ObservableProperty] private bool _isCurrent;
    /// <summary>Before your place.</summary>
    [ObservableProperty] private bool _isDone;
}

/// <summary>
/// 2.0.0: Music → Audiobooks. A shelf of books (listening, not started, finished) and one book's chapters. Playing goes
/// through Music's player (<see cref="MusicService.PlayBook"/>), so the top bar, its own window and the sleep timer work
/// for books too.
/// </summary>
public sealed partial class AudiobooksViewModel : ObservableObject, IDisposable
{
    private readonly AudiobookService _books;
    private readonly DialogService _dialogs;
    private readonly ToastService _toasts;
    private List<BookCard> _all = [];
    private bool _loaded, _disposed;
    private DateTime _ticked;

    public AudiobooksViewModel(AudiobookService books, MusicService player, DialogService dialogs, ToastService toasts)
    {
        _books = books;
        _dialogs = dialogs;
        _toasts = toasts;
        Player = player;
        _books.Changed += OnBooksChanged;
        _books.PlaceChanged += OnPlaceChanged;
        Player.PropertyChanged += OnPlayerChanged;
        Player.BookFinished += OnPlaceChanged;
    }

    public MusicService Player { get; }
    public ObservableCollection<BookCard> Listening { get; } = [];
    public ObservableCollection<BookCard> NotStarted { get; } = [];
    public ObservableCollection<BookCard> Finished { get; } = [];
    public ObservableCollection<ChapterRow> Chapters { get; } = [];
    public static IReadOnlyList<double> Speeds => MusicService.BookSpeeds;

    public bool HasListening => Listening.Count > 0;
    public bool HasNotStarted => NotStarted.Count > 0;
    public bool HasFinished => Finished.Count > 0;
    public bool IsEmpty => _loaded && _all.Count == 0;
    public int Count => _all.Count;
    public IReadOnlyList<BookCard> All => _all;

    [ObservableProperty] private string _headerInfo = "";

    /// <summary>The book whose chapters are shown; null = the shelf.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsShelf), nameof(IsBookOpen))]
    private BookCard? _open;

    public bool IsShelf => Open == null;
    public bool IsBookOpen => Open != null;

    public static IReadOnlyList<Choice<double>> SpeedChoices { get; } = MusicService.BookSpeeds.Select(s => new Choice<double>(s, MusicService.SpeedLabel(s))).ToList();

    /// <summary>The open book's speed (the speed box).</summary>
    public double OpenSpeed
    {
        get => Open?.Book.Speed is double s && s >= 0.25 && s <= 3 ? s : 1;
        set
        {
            if (Open != null && Math.Abs(OpenSpeed - value) > 0.001) _ = SetSpeed(value);
        }
    }

    partial void OnOpenChanged(BookCard? value) => OnPropertyChanged(nameof(OpenSpeed));

    /// <summary>Reads the books (once; again when they change).</summary>
    public async Task EnsureLoadedAsync()
    {
        if (_loaded) return;
        await LoadAsync();
    }

    public async Task LoadAsync()
    {
        List<Audiobook> list;
        Dictionary<int, bool> here;
        for (int tries = 0; ; tries++)
        {
            int seen = _books.Version;
            list = await _books.ListAsync();
            if (_disposed) return;
            var read = list;
            here = await Task.Run(() => read.ToDictionary(b => b.Id, AudiobookService.IsHere));
            if (_disposed) return;
            // something changed while it was read (finished, a place saved): read again, never older than the books here
            if (seen == _books.Version || tries >= 5) break;
        }
        var byId = _all.ToDictionary(c => c.Book.Id);
        var playing = Player.PlayingBook;
        var cards = new List<BookCard>(list.Count);
        foreach (var b in list)
        {
            if (byId.TryGetValue(b.Id, out var card))
            {
                // a card keeps its book — the player may be playing that very one — and what's stored is copied in
                // (not the place of the book playing: the player is ahead of what's saved)
                Take(card.Book, b, place: !ReferenceEquals(card.Book, playing));
            }
            else if (playing?.Id == b.Id)
            {
                Take(playing, b, place: false);
                card = new BookCard(playing);
            }
            else card = new BookCard(b);
            card.IsHere = here.GetValueOrDefault(b.Id, true);
            card.Update(Player);
            cards.Add(card);
        }
        _all = cards;
        _loaded = true;
        Sort();
        if (Open != null) Open = _all.FirstOrDefault(c => c.Book.Id == Open.Book.Id);
        if (Open != null) BuildChapters();
    }

    /// <summary>What's stored, into the book the shelf (and maybe the player) holds.</summary>
    private static void Take(Audiobook into, Audiobook from, bool place)
    {
        if (ReferenceEquals(into, from)) return;
        into.Title = from.Title;
        into.Author = from.Author;
        into.Location = from.Location;
        if (into.ContentsJson != from.ContentsJson) into.ContentsJson = from.ContentsJson;
        if (!(into.Cover ?? []).AsSpan().SequenceEqual(from.Cover ?? [])) into.Cover = from.Cover;
        into.Length = from.Length;
        into.SortOrder = from.SortOrder;
        into.IsPrivate = from.IsPrivate;
        into.UpdatedAt = from.UpdatedAt;
        into.FinishedAt = from.FinishedAt;
        if (!place) return;
        into.Part = from.Part;
        into.Position = from.Position;
        into.LastPlayedAt = from.LastPlayedAt;
        into.Speed = from.Speed;
    }

    /// <summary>Listening (the last played first), then not started (in the order added), then finished (the last first).</summary>
    private void Sort()
    {
        Fill(Listening, _all.Where(c => !c.Book.IsFinished && c.Book.IsStarted).OrderByDescending(c => c.Book.LastPlayedAt ?? DateTime.MinValue));
        Fill(NotStarted, _all.Where(c => !c.Book.IsFinished && !c.Book.IsStarted).OrderBy(c => c.Book.SortOrder));
        Fill(Finished, _all.Where(c => c.Book.IsFinished).OrderByDescending(c => c.Book.FinishedAt));
        double total = _all.Sum(c => c.Book.Length);
        HeaderInfo = _all.Count == 0 ? "Books to listen to, from your drive" : $"{_all.Count:#,0} book{(_all.Count == 1 ? "" : "s")}" + (total > 0 ? " · " + MusicService.LengthText(total) : "");
        OnPropertyChanged(nameof(HasListening));
        OnPropertyChanged(nameof(HasNotStarted));
        OnPropertyChanged(nameof(HasFinished));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(Count));
        CountChanged?.Invoke();
    }

    /// <summary>The number of books changed (the side panel's badge).</summary>
    public event Action? CountChanged;

    private static void Fill(ObservableCollection<BookCard> target, IEnumerable<BookCard> items)
    {
        var list = items.ToList();
        if (list.SequenceEqual(target)) return;
        target.Clear();
        foreach (var c in list) target.Add(c);
    }

    private async void OnBooksChanged()
    {
        if (_disposed || !_loaded) return;
        try { await LoadAsync(); }
        catch (Exception ex) { App.Log("Audiobooks: reading again", ex); }
    }

    private void OnPlaceChanged(Audiobook book)
    {
        if (_disposed) return;
        var card = _all.FirstOrDefault(c => c.Book.Id == book.Id);
        if (card == null) return;
        // the player's object and the shelf's may be two: the shelf takes the numbers
        if (!ReferenceEquals(card.Book, book))
        {
            card.Book.Part = book.Part;
            card.Book.Position = book.Position;
            card.Book.Speed = book.Speed;
            card.Book.LastPlayedAt = book.LastPlayedAt;
            card.Book.FinishedAt = book.FinishedAt;
            card.Book.ContentsJson = book.ContentsJson;
            card.Book.Length = book.Length;
        }
        card.Update(Player);
        Sort();
        if (ReferenceEquals(Open, card)) MarkChapters();
    }

    private void OnPlayerChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_disposed) return;
        switch (e.PropertyName)
        {
            case nameof(MusicService.PlayingBook):
            case nameof(MusicService.IsPlaying):
            case nameof(MusicService.BookChapter):
            case nameof(MusicService.Speed):
                Refresh();
                break;
            case nameof(MusicService.Position):
                // the card of the book playing follows, once a second
                if (Player.PlayingBook != null && DateTime.Now - _ticked > TimeSpan.FromSeconds(1)) Refresh();
                break;
        }
    }

    private void Refresh()
    {
        _ticked = DateTime.Now;
        foreach (var c in _all) c.Update(Player);
        if (Open != null) MarkChapters();
        OnPropertyChanged(nameof(OpenSpeed));
    }

    // ----- one book -----

    [RelayCommand]
    private void OpenBook(BookCard? card)
    {
        if (card == null) return;
        Open = card;
        BuildChapters();
    }

    /// <summary>Opens a book by its id (search, Recently deleted's Put back); false when it isn't on the shelf.</summary>
    public bool OpenBook(int id)
    {
        if (_all.FirstOrDefault(c => c.Book.Id == id) is not { } card) return false;
        OpenBook(card);
        return true;
    }

    [RelayCommand]
    private void Back() => Open = null;

    private void BuildChapters()
    {
        Chapters.Clear();
        if (Open == null) return;
        var c = Open.Book.Contents;
        for (int i = 0; i < c.Chapters.Count; i++)
        {
            var ch = c.Chapters[i];
            double at = c.Elapsed(ch.Part, ch.Start);
            double length = c.ChapterLength(i);
            Chapters.Add(new ChapterRow(i, ch.Title, YouTube.FormatTime(at), length > 0 ? MusicService.LengthText(length) : ""));
        }
        MarkChapters();
    }

    private void MarkChapters()
    {
        if (Open == null) return;
        var b = Open.Book;
        int part = b.Part;
        double position = b.Position;
        if (Player.PlayingBook?.Id == b.Id && Player.Current is { IsBookPart: true } t) { part = t.BookPart; position = Player.Position; }
        int current = b.IsFinished ? Chapters.Count : b.Contents.ChapterAt(part, position);
        foreach (var r in Chapters)
        {
            r.IsCurrent = r.Index == current && !b.IsFinished && (b.IsStarted || Open.IsLoaded);
            r.IsDone = r.Index < current;
        }
    }

    // ----- playing -----

    [RelayCommand]
    private async Task Play(BookCard? card)
    {
        card ??= Open;
        if (card == null) return;
        if (Player.PlayingBook?.Id == card.Book.Id && Player.HasTrack)
        {
            Player.PlayPause();
            return;
        }
        if (!AudiobookService.IsHere(card.Book))
        {
            card.IsHere = false;
            _toasts.Warning($"“{card.Title}” isn't on this computer — is the drive plugged in?");
            return;
        }
        card.IsHere = true;
        if (card.Book.IsFinished) await _books.SetFinishedAsync(card.Book, false, fromStart: true);
        if (!Player.PlayBook(card.Book, card.Book.Part, card.Book.Position)) _toasts.Warning($"“{card.Title}” has no files to play");
        Refresh();
        Sort();
    }

    [RelayCommand]
    private async Task PlayChapter(ChapterRow? row)
    {
        if (row == null || Open == null) return;
        var card = Open;
        if (Player.PlayingBook?.Id != card.Book.Id && !AudiobookService.IsHere(card.Book))
        {
            card.IsHere = false;
            _toasts.Warning($"“{card.Title}” isn't on this computer — is the drive plugged in?");
            return;
        }
        if (card.Book.IsFinished) await _books.SetFinishedAsync(card.Book, false);
        Player.PlayChapter(card.Book, row.Index);
        Refresh();
        Sort();
    }

    [RelayCommand]
    private void SkipBack() => Player.Skip(-10);

    [RelayCommand]
    private void SkipForward() => Player.Skip(30);

    /// <summary>The open book's speed (the player's too, while it plays).</summary>
    [RelayCommand]
    private async Task SetSpeed(object? value)
    {
        if (Open == null) return;
        double speed = value switch
        {
            double d => d,
            string s when double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var p) => p,
            _ => 0
        };
        if (speed <= 0) return;
        if (Player.PlayingBook?.Id == Open.Book.Id)
        {
            if (!ReferenceEquals(Player.PlayingBook, Open.Book)) Open.Book.Speed = speed;
            Player.Speed = speed;
        }
        else
        {
            Open.Book.Speed = speed;
            await _books.SaveSpeedAsync(Open.Book);
        }
        Open.Update(Player);
        OnPropertyChanged(nameof(OpenSpeed));
    }

    // ----- adding, changing, deleting -----

    [RelayCommand]
    private Task AddFolder() => AddAsync(folder: true);

    [RelayCommand]
    private Task AddFile() => AddAsync(folder: false);

    private async Task AddAsync(bool folder)
    {
        var path = AudiobookService.Pick(folder);
        if (string.IsNullOrWhiteSpace(path)) return;
        await AddPathAsync(path);
    }

    /// <summary>Adds a book from a folder or a file (also when dropped on the shelf).</summary>
    public async Task<Audiobook?> AddPathAsync(string path)
    {
        var known = _all.FirstOrDefault(c => string.Equals(AudiobookService.FullPath(c.Book).TrimEnd('\\'), path.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase));
        if (known != null)
        {
            _toasts.Info($"“{known.Title}” is already here");
            OpenBook(known);
            return known.Book;
        }
        var book = await _books.AddAsync(path);
        if (book == null)
        {
            _toasts.Warning(folder(path) ? "There are no sound files in that folder (MP3, M4B, M4A, FLAC, Ogg, Opus or WAV)" : "That isn't a sound file Satchel can play");
            return null;
        }
        await LoadAsync();
        var c = book.Contents;
        _toasts.Success($"Added “{book.DisplayTitle}” — {(c.Chapters.Count == 1 ? "1 chapter" : $"{c.Chapters.Count:#,0} chapters")}" + (book.Length > 0 ? ", " + MusicService.LengthText(book.Length) : ""));
        return book;

        static bool folder(string p) => System.IO.Directory.Exists(p);
    }

    [RelayCommand]
    private async Task LookAgain(BookCard? card)
    {
        card ??= Open;
        if (card == null) return;
        if (Player.PlayingBook?.Id == card.Book.Id) Player.SaveBookPlace();
        if (await _books.LookAgainAsync(card.Book))
        {
            _toasts.Success($"Read “{card.Title}” again — {card.Book.Contents.Chapters.Count:#,0} chapters");
            if (ReferenceEquals(Open, card)) BuildChapters();
        }
        else
        {
            card.IsHere = false;
            _toasts.Warning($"“{card.Title}” isn't on this computer — is the drive plugged in?");
        }
    }

    [RelayCommand]
    private async Task Edit(BookCard? card)
    {
        card ??= Open;
        if (card == null) return;
        var result = await _dialogs.ShowAsync<AudiobookEdit>(new AudiobookDialogViewModel(card.Book, AudiobookService.FullPath(card.Book)));
        if (result == null) return;
        bool hidden = result.IsPrivate && !card.Book.IsPrivate;
        card.Book.Title = result.Title;
        card.Book.Author = result.Author;
        card.Book.IsPrivate = result.IsPrivate;
        await _books.SaveAsync(card.Book);
        // made private while private items are hidden: the player lets it go (its name mustn't stay on screen)
        if (hidden && Player.PlayingBook?.Id == card.Book.Id) await Player.DropHiddenAsync();
        if (Player.PlayingBook?.Id == card.Book.Id && Player.PlayingBook is { } playing && !ReferenceEquals(playing, card.Book))
        {
            playing.Title = result.Title;
            playing.Author = result.Author;
        }
    }

    [RelayCommand]
    private async Task MarkFinished(BookCard? card)
    {
        card ??= Open;
        if (card == null) return;
        if (Player.PlayingBook?.Id == card.Book.Id) Player.Stop();
        var book = card.Book;
        var (part, position) = (book.Part, book.Position);
        await _books.SetFinishedAsync(book, true, fromStart: true);
        // Undo: not finished, and your place back where it was
        _toasts.Show($"“{card.Title}” is finished", ToastKind.Success, "Undo", async () =>
        {
            book.Part = part;
            book.Position = position;
            await _books.SetFinishedAsync(book, false);
        }, durationMs: 5000);
    }

    [RelayCommand]
    private async Task StartAgain(BookCard? card)
    {
        card ??= Open;
        if (card == null) return;
        if (Player.PlayingBook?.Id == card.Book.Id) Player.Stop();
        await _books.StartAgainAsync(card.Book);
    }

    [RelayCommand]
    private async Task Delete(BookCard? card)
    {
        card ??= Open;
        if (card == null) return;
        if (Player.PlayingBook?.Id == card.Book.Id) Player.Stop();
        if (ReferenceEquals(Open, card)) Open = null;
        var entry = await _books.DeleteAsync(card.Book);
        if (entry is { } id)
            _toasts.Show($"“{card.Title}” deleted — its files are still on the drive", ToastKind.Info, "Undo", async () =>
            {
                await _books.RestoreAsync(id);
            }, durationMs: 6000);
    }

    public void Dispose()
    {
        _disposed = true;
        _books.Changed -= OnBooksChanged;
        _books.PlaceChanged -= OnPlaceChanged;
        Player.PropertyChanged -= OnPlayerChanged;
        Player.BookFinished -= OnPlaceChanged;
    }
}
