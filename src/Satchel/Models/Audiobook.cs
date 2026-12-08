using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Satchel.Models;

/// <summary>
/// 2.0.0: an audiobook — a folder of sound files (or one file) on the drive, with its chapters, your place in it and the
/// speed you listen at. Played in Music's player.
/// </summary>
public partial class Audiobook : Entity
{
    [ObservableProperty][property: Encrypted] private string _title = "";
    [ObservableProperty][property: Encrypted] private string _author = "";
    /// <summary>Where it is: a folder or one file, written so it works on other computers ({Drive}\…, {Satchel}\…).</summary>
    [ObservableProperty][property: Encrypted] private string _location = "";
    /// <summary>Its files and chapters as they were read (<see cref="BookContents"/> as JSON): it looks the same when the drive isn't here.</summary>
    [ObservableProperty][property: Encrypted] private string _contentsJson = "";
    /// <summary>Its picture, made small (the folder's cover, or the one inside the file).</summary>
    [ObservableProperty][property: Encrypted] private byte[]? _cover;
    /// <summary>How long it is, every file together (seconds).</summary>
    [ObservableProperty] private double _length;
    /// <summary>Your place: the file you're in…</summary>
    [ObservableProperty] private int _part;
    /// <summary>…and how far into it (seconds).</summary>
    [ObservableProperty] private double _position;
    /// <summary>The speed you listen to this book at.</summary>
    [ObservableProperty] private double _speed = 1;
    [ObservableProperty] private DateTime? _lastPlayedAt;
    [ObservableProperty] private DateTime? _finishedAt;
    [ObservableProperty] private double _sortOrder;

    [NotMapped] public string DisplayTitle => Title.Trim().Length > 0 ? Title.Trim() : "Untitled book";
    [NotMapped] public bool IsFinished => FinishedAt != null;
    [NotMapped] public bool IsStarted => LastPlayedAt != null || Part > 0 || Position > 0;

    partial void OnTitleChanged(string value) => OnPropertyChanged(nameof(DisplayTitle));
    partial void OnFinishedAtChanged(DateTime? value) => OnPropertyChanged(nameof(IsFinished));

    private BookContents? _contents;
    private string _contentsRead = "\0";

    /// <summary>The files and chapters (read from <see cref="ContentsJson"/>, kept until it changes).</summary>
    [NotMapped]
    public BookContents Contents
    {
        get
        {
            if (_contents != null && ReferenceEquals(_contentsRead, ContentsJson)) return _contents;
            _contentsRead = ContentsJson;
            _contents = BookContents.FromJson(ContentsJson);
            return _contents;
        }
    }
}

/// <summary>One file of a book: its name inside the book's folder ("" when the book is one file) and its length.</summary>
public sealed record BookPart(string File, double Length);

/// <summary>A chapter: its name, the file it's in and where it starts there (seconds).</summary>
public sealed record BookChapter(string Title, int Part, double Start);

/// <summary>What a book is made of: its files in order, and its chapters in order.</summary>
public sealed class BookContents
{
    public List<BookPart> Parts { get; set; } = [];
    public List<BookChapter> Chapters { get; set; } = [];

    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    public static BookContents FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new BookContents();
        try { return JsonSerializer.Deserialize<BookContents>(json, Json) ?? new BookContents(); }
        catch (JsonException) { return new BookContents(); }
    }

    /// <summary>Every file together (seconds).</summary>
    public double Length => Parts.Sum(p => Math.Max(0, p.Length));

    /// <summary>Where a place is from the start of the book (seconds).</summary>
    public double Elapsed(int part, double position)
    {
        if (Parts.Count == 0) return 0;
        part = Math.Clamp(part, 0, Parts.Count - 1);
        return Parts.Take(part).Sum(p => Math.Max(0, p.Length)) + Math.Max(0, position);
    }

    /// <summary>The chapter a place is in (its index), or -1 when there are none.</summary>
    public int ChapterAt(int part, double position)
    {
        int found = -1;
        for (int i = 0; i < Chapters.Count; i++)
        {
            var c = Chapters[i];
            if (c.Part < part || (c.Part == part && c.Start <= position + 0.25)) found = i;
            else break;
        }
        return found < 0 && Chapters.Count > 0 ? 0 : found;
    }

    /// <summary>How long a chapter is: to the next one in the same file, or to the end of its file.</summary>
    public double ChapterLength(int index)
    {
        if (index < 0 || index >= Chapters.Count) return 0;
        var c = Chapters[index];
        double end = index + 1 < Chapters.Count && Chapters[index + 1].Part == c.Part ? Chapters[index + 1].Start
            : c.Part < Parts.Count ? Parts[c.Part].Length : 0;
        return Math.Max(0, end - c.Start);
    }

    /// <summary>Where a chapter ends in its file (seconds), or 0 when that isn't known.</summary>
    public double ChapterEnd(int index) => index < 0 || index >= Chapters.Count ? 0 : Chapters[index].Start + ChapterLength(index);
}
