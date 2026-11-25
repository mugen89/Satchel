using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.ViewModels;

namespace Satchel.Services;

/// <summary>Timestamped video notes, shared by the Videos page and the mini player.</summary>
public static class VideoNotes
{
    private static readonly string[] Colors = ["yellow", "pink", "green", "blue", "orange", "teal"];

    /// <summary>"1:23 text" sets the time explicitly; otherwise the note is at the current moment.</summary>
    public static (double Seconds, string Text) Parse(string input, double current)
    {
        var text = input.Trim();
        var parts = text.Split(' ', 2);
        if (parts.Length == 2 && parts[0].Contains(':') && YouTube.ParseTime(parts[0]) is { } explicitTime) return (explicitTime, parts[1].Trim());
        return (current, text);
    }

    /// <summary>Saves a note on a video; it also lands on the video's notes board (if it has one), strung to the video card.</summary>
    public static async Task<VideoNote> AddAsync(DataStore store, Video video, double seconds, string text)
    {
        var note = new VideoNote { VideoId = video.Id, Seconds = Math.Floor(Math.Max(0, seconds)), Text = text };
        await store.AddAsync(note);
        if (video.BoardId is int boardId && await AddToBoardAsync(store, video, note, boardId))
            App.Services.GetService<MainWindowViewModel>()?.Shell?.GetPage<BoardViewModel>("Board")?.MarkChanged(boardId);
        return note;
    }

    private static Task<bool> AddToBoardAsync(DataStore store, Video v, VideoNote note, int boardId) => store.RunAsync(db =>
    {
        var stickies = db.Stickies.Where(s => s.BoardId == boardId).ToList();
        if (stickies.Count == 0 && !db.Boards.Any(b => b.Id == boardId)) return false;
        var card = stickies.FirstOrDefault(s => s.Kind == StickyKind.Link && YouTube.VideoId(s.Url) == v.YoutubeId);
        int index = stickies.Count(s => s.Kind == StickyKind.Text && YouTube.VideoId(s.Url) == v.YoutubeId);
        var sticky = new StickyNote
        {
            BoardId = boardId, Color = Colors[index % Colors.Length], Text = $"{note.TimeText} — {note.Text}", Content = BoardViewModel.PlainToRich(note.Text),
            Url = YouTube.WatchUrl(v.YoutubeId, note.Seconds), Width = 220, Height = 170,
            X = card != null ? card.X + card.Width + 60 + (index / 5) * 250 : 440 + (index % 4) * 250,
            Y = card != null ? card.Y + (index % 5) * 215 : 70 + (index / 4) * 230,
            Rotation = Math.Round(Random.Shared.NextDouble() * 5 - 2.5, 1),
            ZIndex = stickies.Count == 0 ? 1 : stickies.Max(s => s.ZIndex) + 1
        };
        db.Stickies.Add(sticky);
        db.SaveChanges();
        if (card != null)
        {
            db.BoardLinks.Add(new BoardLink { BoardId = boardId, FromId = card.Id, ToId = sticky.Id });
            db.SaveChanges();
        }
        return true;
    });

    /// <summary>Whether a board exists at all — also a private one that's hidden right now (so a hidden board is never replaced by a new one).</summary>
    public static Task<bool> BoardExistsAsync(DataStore store, int boardId) =>
        store.RunAsync(db => db.Boards.IgnoreQueryFilters().Any(b => b.Id == boardId));
}
