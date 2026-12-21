using Microsoft.EntityFrameworkCore;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services.Downloads;

namespace Satchel.Services;

/// <summary>
/// After 1.6.2: the Videos tab's "Tidy up" — the videos you won't come back to go, by rules you pick: seen but never watched
/// for a while, watched long ago, new ones never opened, old Shorts, more than so many from one channel. Never the ones you
/// kept: saved, in Watch later, downloaded, in a playlist, on a board, with notes or half-watched — nor one playing or
/// downloading now. A tidy-up is one entry in Recently deleted (one Undo puts it all back), and the ids are kept as deleted,
/// so the channels' feeds don't bring them back. By hand from the tab, or on its own once a day (<see cref="VideoFeedService"/>).
/// </summary>
public static class VideoTidy
{
    /// <summary>The rules: each on or off, with its age in days (or how many videos a channel keeps).</summary>
    public sealed record Rules(bool Seen, int SeenDays, bool Watched, int WatchedDays, bool New, int NewDays,
        bool Shorts, int ShortsDays, bool PerChannel, int PerChannelKeep)
    {
        public bool Any => Seen || Watched || New || Shorts || PerChannel;

        public static Rules Of(AppSettings s) => new(s.VideoTidySeen, s.VideoTidySeenDays, s.VideoTidyWatched, s.VideoTidyWatchedDays,
            s.VideoTidyNew, s.VideoTidyNewDays, s.VideoTidyShorts, s.VideoTidyShortsDays, s.VideoTidyPerChannel, s.VideoTidyPerChannelKeep);
    }

    /// <summary>
    /// A video as the rules see it (read without its title, picture or description). <see cref="Since"/>: when it came out, or
    /// came into Satchel when that's later (a channel just followed brings old videos: they get their time here first).
    /// </summary>
    public readonly record struct Row(int Id, int? ChannelId, VideoState State, DateTime Published, DateTime Since, DateTime? WatchedAt,
        bool IsShort, bool Kept, long Bytes);

    /// <summary>What a tidy-up takes: the ids, and how many each rule finds on its own (whether it's on or not).</summary>
    public sealed class Plan
    {
        public List<int> Ids { get; } = [];
        public int Seen { get; set; }
        public int Watched { get; set; }
        public int New { get; set; }
        public int Shorts { get; set; }
        public int PerChannel { get; set; }
        /// <summary>Found by a rule that's on, but staying (saved, in Watch later, downloaded…).</summary>
        public int Kept { get; set; }
        /// <summary>About what the ones going take in the database (their pictures).</summary>
        public long Bytes { get; set; }
        /// <summary>The videos there are; the new ones, the watched ones, and the ones always kept.</summary>
        public int All { get; set; }
        public int AllNew { get; set; }
        public int AllWatched { get; set; }
        public int AllKept { get; set; }
    }

    /// <summary>What a tidy-up did: how many went, and its entry in Recently deleted (for Undo).</summary>
    public sealed record Result(int Count, int Entry, long Bytes);

    /// <summary>Videos playing just now in a Videos tab (any window): never tidied. On the UI thread.</summary>
    public static readonly HashSet<int> Playing = [];

    /// <summary>Videos in use: playing (a tab's player, the mini player) or in the downloads list. On the UI thread.</summary>
    public static HashSet<int> Busy()
    {
        var busy = new HashSet<int>(Playing);
        if (App.Services?.GetService(typeof(MiniPlayerService)) is MiniPlayerService { Video: { } mini }) busy.Add(mini.Id);
        if (App.Services?.GetService(typeof(VideoDownloadService)) is VideoDownloadService downloads)
            foreach (var job in downloads.Jobs) busy.Add(job.VideoId);
        return busy;
    }

    /// <summary>The videos there are, as the rules see them: the ones shown (hidden private ones aren't touched).</summary>
    public static List<Row> Read(AppDbContext db, IReadOnlySet<int> busy)
    {
        var inPlaylist = db.VideoPlaylistItems.IgnoreQueryFilters().Select(p => p.VideoId).Distinct().ToHashSet();
        var withNotes = db.VideoNotes.IgnoreQueryFilters().Select(n => n.VideoId).Distinct().ToHashSet();
        var bytes = PictureSizes(db);
        return db.Videos.AsNoTracking()
            .Select(v => new
            {
                v.Id, v.ChannelId, v.State, v.PublishedAt, v.CreatedAt, v.WatchedAt, v.IsShort, v.IsSaved, v.IsWatchLater, v.BoardId,
                v.DownloadFile, v.Position, v.Duration
            })
            .AsEnumerable()
            .Select(v =>
            {
                var published = v.PublishedAt ?? v.CreatedAt;
                bool halfWatched = v.State != VideoState.Watched && v.Duration > 60 && v.Position / v.Duration is > 0.02 and < 0.95;
                bool kept = v.IsSaved || v.IsWatchLater || v.BoardId != null || v.DownloadFile.Length > 0 || halfWatched
                            || inPlaylist.Contains(v.Id) || withNotes.Contains(v.Id) || busy.Contains(v.Id);
                return new Row(v.Id, v.ChannelId, v.State, published, published > v.CreatedAt ? published : v.CreatedAt, v.WatchedAt, v.IsShort, kept,
                    bytes.GetValueOrDefault(v.Id));
            })
            .ToList();
    }

    /// <summary>What the rules take of these videos (as of <paramref name="now"/>).</summary>
    public static Plan Make(IReadOnlyList<Row> rows, Rules rules, DateTime now)
    {
        var plan = new Plan { All = rows.Count };
        // a channel's newest stay (the kept ones count among them)
        var beyond = rows.Where(r => r.ChannelId != null).GroupBy(r => r.ChannelId)
            .SelectMany(g => g.OrderByDescending(r => r.Published).ThenByDescending(r => r.Id).Skip(Math.Max(1, rules.PerChannelKeep)))
            .Select(r => r.Id).ToHashSet();
        DateTime seenBefore = now.AddDays(-rules.SeenDays), watchedBefore = now.AddDays(-rules.WatchedDays),
            newBefore = now.AddDays(-rules.NewDays), shortsBefore = now.AddDays(-rules.ShortsDays);
        foreach (var r in rows)
        {
            if (r.State == VideoState.New) plan.AllNew++;
            if (r.State == VideoState.Watched) plan.AllWatched++;
            if (r.Kept) plan.AllKept++;
            bool seen = r.State == VideoState.Seen && r.Since < seenBefore;
            bool watched = r.State == VideoState.Watched && (r.WatchedAt ?? r.Since) < watchedBefore;
            bool fresh = r.State == VideoState.New && r.Since < newBefore;
            bool shorts = r.IsShort && r.Since < shortsBefore;
            bool many = beyond.Contains(r.Id);
            if (!r.Kept)
            {
                if (seen) plan.Seen++;
                if (watched) plan.Watched++;
                if (fresh) plan.New++;
                if (shorts) plan.Shorts++;
                if (many) plan.PerChannel++;
            }
            if (!(rules.Seen && seen || rules.Watched && watched || rules.New && fresh || rules.Shorts && shorts || rules.PerChannel && many)) continue;
            if (r.Kept) plan.Kept++;
            else
            {
                plan.Ids.Add(r.Id);
                plan.Bytes += r.Bytes;
            }
        }
        return plan;
    }

    /// <summary>
    /// Tidies up: what the rules take as things are now (read again: something may have been saved meanwhile) goes into one
    /// entry of Recently deleted. Null when nothing went.
    /// </summary>
    public static async Task<Result?> RunAsync(DataStore store, Rules rules, IReadOnlySet<int> busy, DateTime now)
    {
        if (!rules.Any) return null;
        var plan = Make(await store.RunAsync(db => Read(db, busy)), rules, now);
        if (plan.Ids.Count == 0) return null;
        var ids = plan.Ids;
        // what the entry and the marks need of them (not their pictures)
        var videos = await store.RunAsync(db => db.Videos.AsNoTracking().Where(v => ids.Contains(v.Id))
            .Select(v => new { v.Id, v.YoutubeId, v.Title, v.ChannelId, v.TabId, v.IsPrivate }).ToList()
            .Select(v => new Video { Id = v.Id, YoutubeId = v.YoutubeId, Title = v.Title, ChannelId = v.ChannelId, TabId = v.TabId, IsPrivate = v.IsPrivate })
            .ToList());
        if (videos.Count == 0) return null;
        var gone = videos.Select(v => v.Id).ToList();
        var marks = videos.Select(v => new VideoDeleted { YoutubeId = v.YoutubeId, ChannelId = v.ChannelId, IsPrivate = v.IsPrivate }).ToList();
        var entry = await store.BinAsync(videos, db =>
        {
            // (none should have any: they'd be kept)
            db.RemoveRange(db.VideoNotes.IgnoreQueryFilters().AsTracking().Where(x => gone.Contains(x.VideoId)).ToList());
            db.RemoveRange(db.VideoPlaylistItems.IgnoreQueryFilters().AsTracking().Where(x => gone.Contains(x.VideoId)).ToList());
            db.RemoveRange(videos);
            db.AddRange(marks);
            db.SaveChanges();
        }, title: $"Tidy-up: {(videos.Count == 1 ? "1 video" : $"{videos.Count:#,0} videos")}");
        return entry is int id ? new Result(videos.Count, id, plan.Bytes) : null;
    }

    /// <summary>What each video's picture takes, as stored (the sizes only: the pictures aren't read).</summary>
    private static Dictionary<int, long> PictureSizes(AppDbContext db)
    {
        var sizes = new Dictionary<int, long>();
        db.Database.OpenConnection();
        try
        {
            var type = db.Model.FindEntityType(typeof(Video))!;
            string table = type.GetTableName()!, id = type.FindProperty(nameof(Video.Id))!.GetColumnName(),
                picture = type.FindProperty(nameof(Video.Thumbnail))!.GetColumnName();
            using var command = db.Database.GetDbConnection().CreateCommand();
            command.CommandText = $"SELECT \"{id}\", length(\"{picture}\") FROM \"{table}\" WHERE \"{picture}\" IS NOT NULL";
            using var reader = command.ExecuteReader();
            while (reader.Read()) sizes[reader.GetInt32(0)] = reader.GetInt64(1);
        }
        finally { db.Database.CloseConnection(); }
        return sizes;
    }
}
