using Microsoft.EntityFrameworkCore;
using Satchel.Data;
using Satchel.Models;

namespace Satchel.Services;

/// <summary>A change to a song: its name, artist or tags (null = as it is).</summary>
public sealed record SongEdit(string YoutubeId, string? Title = null, string? Artist = null, string? Tags = null);

/// <summary>What a move, a copy or a removal did — enough to put everything back.</summary>
public sealed class MusicChange
{
    /// <summary>Tracks as they were before (whole rows): taken out, or moved.</summary>
    public List<MusicTrack> Before { get; } = [];
    /// <summary>The target's own copies, with what they counted before (plays were added to them).</summary>
    public List<MusicTrack> Counts { get; } = [];
    /// <summary>Playlists deleted (whole rows).</summary>
    public List<MusicPlaylist> Playlists { get; } = [];
    /// <summary>Rows that were made (copies).</summary>
    public List<int> Added { get; } = [];
    /// <summary>What each playlist leaves out on a refresh, before.</summary>
    public Dictionary<int, string> LeftOut { get; } = [];
    /// <summary>How many songs were moved, copied or taken out.</summary>
    public int Songs { get; set; }
    /// <summary>Songs the target playlist already had.</summary>
    public int Already { get; set; }
    public bool IsEmpty => Before.Count == 0 && Added.Count == 0 && Playlists.Count == 0;
}

/// <summary>
/// The songs themselves (1.5.15): their names and tags, and which playlists they're in. A song in several playlists is one
/// song — its name and tags are the same in each. Every method writes only the columns it's about and raises
/// <see cref="LibraryChanged"/> or <see cref="SongsEdited"/>; moves, copies and removals can be undone.
/// </summary>
public sealed partial class MusicService
{
    private static readonly string[] PlaceColumns = [nameof(MusicTrack.PlaylistId), nameof(MusicTrack.SortOrder), nameof(MusicTrack.PlayCount), nameof(MusicTrack.LastPlayedAt)];

    /// <summary>Tracks were added, moved, copied or taken out.</summary>
    public event Action? LibraryChanged;

    /// <summary>Songs got other names or tags.</summary>
    public event Action<IReadOnlyList<SongEdit>>? SongsEdited;

    /// <summary>Every track you can see, without its picture (they're read as they come into sight), and the playlists.</summary>
    public Task<(List<MusicPlaylist> Playlists, List<MusicTrack> Tracks)> LoadLibraryAsync() => _store.RunAsync(db =>
    {
        var lists = db.MusicPlaylists.OrderBy(p => p.SortOrder).ToList();
        var tracks = db.MusicTracks.Select(t => new MusicTrack
        {
            Id = t.Id, PlaylistId = t.PlaylistId, YoutubeId = t.YoutubeId, Title = t.Title, Artist = t.Artist, Duration = t.Duration, SortOrder = t.SortOrder, PlayCount = t.PlayCount,
            LastPlayedAt = t.LastPlayedAt, CannotEmbed = t.CannotEmbed, CustomTitle = t.CustomTitle, CustomArtist = t.CustomArtist, Tags = t.Tags, IsPrivate = t.IsPrivate,
            CreatedAt = t.CreatedAt, UpdatedAt = t.UpdatedAt
        }).ToList();
        var counts = tracks.GroupBy(t => t.PlaylistId).ToDictionary(g => g.Key, g => g.Count());
        foreach (var p in lists) p.TrackCount = counts.GetValueOrDefault(p.Id);
        ShareLengths(tracks);
        return (lists, tracks);
    });

    /// <summary>A length learned while a song played from one playlist is its length in the others too.</summary>
    private static void ShareLengths(List<MusicTrack> tracks)
    {
        var unknown = tracks.Where(t => t.Duration <= 0).ToList();
        if (unknown.Count == 0) return;
        var known = tracks.Where(t => t.Duration > 0).GroupBy(t => t.YoutubeId).ToDictionary(g => g.Key, g => g.First().Duration, StringComparer.Ordinal);
        foreach (var t in unknown) t.Duration = known.GetValueOrDefault(t.YoutubeId);
    }

    /// <summary>Names and tags: on every copy of the song you can see, on the queue's entries, and on what's playing.</summary>
    public async Task EditSongsAsync(IReadOnlyList<SongEdit> edits)
    {
        if (edits.Count == 0) return;
        var byId = edits.GroupBy(e => e.YoutubeId).ToDictionary(g => g.Key, g => g.Last(), StringComparer.Ordinal);
        await _store.RunAsync(db =>
        {
            // the ids are encrypted (they differ from row to row even for one song), so they're matched here, not in the database
            var rows = db.MusicTracks.Select(t => new { t.Id, t.YoutubeId }).ToList().Where(t => byId.ContainsKey(t.YoutubeId)).ToList();
            foreach (var r in rows)
            {
                var e = byId[r.YoutubeId];
                var row = new MusicTrack { Id = r.Id };
                db.Attach(row);
                if (e.Title != null) { row.CustomTitle = e.Title; db.Entry(row).Property(x => x.CustomTitle).IsModified = true; }
                if (e.Artist != null) { row.CustomArtist = e.Artist; db.Entry(row).Property(x => x.CustomArtist).IsModified = true; }
                if (e.Tags != null) { row.Tags = e.Tags; db.Entry(row).Property(x => x.Tags).IsModified = true; }
            }
            db.SaveChanges();
        });
        foreach (var t in _queue)
            if (byId.TryGetValue(t.YoutubeId, out var e)) Apply(t, e);
        RaiseCurrent();
        SongsEdited?.Invoke(edits);
    }

    public static void Apply(MusicTrack t, SongEdit e)
    {
        if (e.Title != null) t.CustomTitle = e.Title;
        if (e.Artist != null) t.CustomArtist = e.Artist;
        if (e.Tags != null) t.Tags = e.Tags;
    }

    /// <summary>
    /// Puts tracks at the end of another playlist and takes them out of where they are (a full move). A song given more than
    /// once (it's in several playlists) ends up in the target once; one the target already has is only taken out of the
    /// others. How often it was played is kept.
    /// </summary>
    public async Task<MusicChange> MoveAsync(IReadOnlyCollection<int> trackIds, int targetId)
    {
        var change = await _store.RunAsync(db =>
        {
            var c = new MusicChange();
            var rows = Rows(db, trackIds).Where(t => t.PlaylistId != targetId).ToList();
            if (rows.Count == 0) return c;
            var there = InPlaylist(db, targetId);
            double order = there.Count == 0 ? 0 : there.Max(t => t.SortOrder) + 1;
            var known = new Dictionary<string, MusicTrack>(StringComparer.Ordinal);
            foreach (var t in there) known.TryAdd(t.YoutubeId, t);
            foreach (var song in rows.GroupBy(t => t.YoutubeId))
            {
                var copies = song.ToList();
                int plays = copies.Sum(t => t.PlayCount);
                var last = copies.Max(t => t.LastPlayedAt);
                c.Before.AddRange(copies.Select(t => t.Copy()));
                if (known.TryGetValue(song.Key, out var has))
                {
                    c.Already++;
                    // only its counts are put back by an undo (it isn't a whole row)
                    c.Counts.Add(has);
                    var stub = new MusicTrack { Id = has.Id, PlayCount = has.PlayCount + plays, LastPlayedAt = last > (has.LastPlayedAt ?? DateTime.MinValue) ? last : has.LastPlayedAt };
                    db.Attach(stub);
                    db.Entry(stub).Property(x => x.PlayCount).IsModified = true;
                    db.Entry(stub).Property(x => x.LastPlayedAt).IsModified = true;
                    db.RemoveRange(copies);
                }
                else
                {
                    var keep = copies[0];
                    db.Attach(keep);
                    keep.PlaylistId = targetId;
                    keep.SortOrder = order++;
                    keep.PlayCount = plays;
                    keep.LastPlayedAt = last;
                    foreach (var name in PlaceColumns) db.Entry(keep).Property(name).IsModified = true;
                    db.RemoveRange(copies.Skip(1));
                }
                c.Songs++;
            }
            LeaveOut(db, c, c.Before.Select(t => (t.PlaylistId, t.YoutubeId)), targetId);
            db.SaveChanges();
            return c;
        });
        if (!change.IsEmpty) LibraryChanged?.Invoke();
        return change;
    }

    /// <summary>Copies songs to the end of another playlist (one it already has stays as it is). Copies start with no plays of their own; a private song's copy is private.</summary>
    public async Task<MusicChange> CopyAsync(IReadOnlyCollection<int> trackIds, int targetId)
    {
        var change = await _store.RunAsync(db =>
        {
            var c = new MusicChange();
            var there = InPlaylist(db, targetId);
            double order = there.Count == 0 ? 0 : there.Max(t => t.SortOrder) + 1;
            var known = there.Select(t => t.YoutubeId).ToHashSet(StringComparer.Ordinal);
            var made = new List<MusicTrack>();
            foreach (var song in Rows(db, trackIds).GroupBy(t => t.YoutubeId))
            {
                if (!known.Add(song.Key)) { c.Already++; continue; }
                var copy = song.First().Copy();
                copy.Id = 0;
                copy.PlaylistId = targetId;
                copy.SortOrder = order++;
                copy.PlayCount = 0;
                copy.LastPlayedAt = null;
                copy.CreatedAt = copy.UpdatedAt = DateTime.Now;
                made.Add(copy);
            }
            if (made.Count == 0) return c;
            db.AddRange(made);
            LeaveOut(db, c, made.Select(t => (0, t.YoutubeId)), targetId);
            db.SaveChanges();
            c.Added.AddRange(made.Select(t => t.Id));
            c.Songs = made.Count;
            return c;
        });
        if (!change.IsEmpty) LibraryChanged?.Invoke();
        return change;
    }

    /// <summary>Takes tracks out of their playlists.</summary>
    public async Task<MusicChange> RemoveAsync(IReadOnlyCollection<int> trackIds)
    {
        // 2.0.0: into Recently deleted, as one entry (found first: the list shows the songs' names)
        var found = await _store.RunAsync(db => Rows(db, trackIds));
        var change = await _store.BinAsync(found, db =>
        {
            var c = new MusicChange();
            var rows = Rows(db, trackIds);
            if (rows.Count == 0) return c;
            c.Before.AddRange(rows.Select(t => t.Copy()));
            c.Songs = rows.Select(t => t.YoutubeId).Distinct().Count();
            LeaveOut(db, c, rows.Select(t => (t.PlaylistId, t.YoutubeId)), 0);
            db.RemoveRange(rows);
            db.SaveChanges();
            return c;
        });
        if (!change.IsEmpty) LibraryChanged?.Invoke();
        return change;
    }

    /// <summary>Deletes a playlist with its tracks.</summary>
    public async Task<MusicChange> DeletePlaylistAsync(MusicPlaylist playlist)
    {
        int id = playlist.Id;
        var change = await _store.BinAsync(playlist, db =>
        {
            var c = new MusicChange();
            if (db.MusicPlaylists.IgnoreQueryFilters().FirstOrDefault(p => p.Id == id) is not { } row) return c;
            var tracks = db.MusicTracks.IgnoreQueryFilters().Where(t => t.PlaylistId == id).ToList();
            c.Playlists.Add(row);
            c.Before.AddRange(tracks.Select(t => t.Copy()));
            c.Songs = tracks.Count;
            db.RemoveRange(tracks);
            db.Remove(row);
            db.SaveChanges();
            return c;
        });
        if (!change.IsEmpty) LibraryChanged?.Invoke();
        return change;
    }

    /// <summary>Puts everything back the way it was before a move, a copy or a removal.</summary>
    public async Task UndoAsync(MusicChange change)
    {
        await _store.RunAsync(db =>
        {
            foreach (var p in change.Playlists)
                if (!db.MusicPlaylists.IgnoreQueryFilters().Any(x => x.Id == p.Id)) db.Add(p);
            foreach (var (id, leftOut) in change.LeftOut)
            {
                var stub = new MusicPlaylist { Id = id, LeftOut = leftOut };
                db.Attach(stub);
                db.Entry(stub).Property(x => x.LeftOut).IsModified = true;
            }
            var ids = change.Before.Select(t => t.Id).ToList();
            var here = db.MusicTracks.IgnoreQueryFilters().Where(t => ids.Contains(t.Id)).Select(t => t.Id).ToHashSet();
            foreach (var t in change.Before)
            {
                if (!here.Contains(t.Id)) { db.Add(t); continue; }
                // it's still there, elsewhere: only where it was and what it counted — a name given to it meanwhile stays
                var stub = new MusicTrack { Id = t.Id, PlaylistId = t.PlaylistId, SortOrder = t.SortOrder, PlayCount = t.PlayCount, LastPlayedAt = t.LastPlayedAt };
                db.Attach(stub);
                foreach (var name in PlaceColumns) db.Entry(stub).Property(name).IsModified = true;
            }
            foreach (var t in change.Counts)
            {
                var stub = new MusicTrack { Id = t.Id, PlayCount = t.PlayCount, LastPlayedAt = t.LastPlayedAt };
                db.Attach(stub);
                db.Entry(stub).Property(x => x.PlayCount).IsModified = true;
                db.Entry(stub).Property(x => x.LastPlayedAt).IsModified = true;
            }
            db.SaveChanges();
            if (change.Added.Count > 0)
            {
                var added = change.Added;
                db.MusicTracks.IgnoreQueryFilters().Where(t => added.Contains(t.Id)).ExecuteDelete();
            }
        });
        LibraryChanged?.Invoke();
    }

    /// <summary>
    /// New tracks for a playlist (pasted links, a playlist brought in), at its end. A song you already have somewhere comes
    /// with the name and tags you gave it, its picture, and its private flag.
    /// </summary>
    public async Task AddTracksAsync(IReadOnlyList<MusicTrack> tracks, MusicPlaylist playlist)
    {
        if (tracks.Count == 0) return;
        int id = playlist.Id;
        await _store.RunAsync(db =>
        {
            var wanted = tracks.Select(t => t.YoutubeId).ToHashSet(StringComparer.Ordinal);
            var mine = db.MusicTracks.Select(t => new { t.Id, t.YoutubeId, t.CustomTitle, t.CustomArtist, t.Tags, t.Duration, t.IsPrivate }).ToList().Where(t => wanted.Contains(t.YoutubeId))
                .GroupBy(t => t.YoutubeId).ToDictionary(g => g.Key, g => g.OrderByDescending(t => t.CustomTitle.Length + t.Tags.Length > 0).First(), StringComparer.Ordinal);
            var pictures = new Dictionary<int, byte[]?>();
            var from = mine.Values.Where(m => tracks.Any(t => t.YoutubeId == m.YoutubeId && t.Thumbnail == null)).Select(m => m.Id).Take(400).ToList();
            if (from.Count > 0) pictures = db.MusicTracks.Where(t => from.Contains(t.Id)).Select(t => new { t.Id, t.Thumbnail }).ToList().ToDictionary(t => t.Id, t => t.Thumbnail);
            var there = InPlaylist(db, id);
            double order = there.Count == 0 ? 0 : there.Max(t => t.SortOrder) + 1;
            foreach (var t in tracks)
            {
                t.PlaylistId = id;
                t.SortOrder = order++;
                if (!mine.TryGetValue(t.YoutubeId, out var m)) continue;
                t.CustomTitle = m.CustomTitle;
                t.CustomArtist = m.CustomArtist;
                t.Tags = m.Tags;
                t.IsPrivate |= m.IsPrivate;
                if (t.Duration <= 0) t.Duration = m.Duration;
                t.Thumbnail ??= pictures.GetValueOrDefault(m.Id);
            }
            db.AddRange(tracks);
            db.SaveChanges();
        });
        LibraryChanged?.Invoke();
    }

    private static List<MusicTrack> Rows(AppDbContext db, IReadOnlyCollection<int> ids)
    {
        var wanted = ids.ToList();
        var order = new Dictionary<int, int>();
        for (int i = 0; i < wanted.Count; i++) order.TryAdd(wanted[i], i);
        return db.MusicTracks.Where(t => wanted.Contains(t.Id)).ToList().OrderBy(t => order[t.Id]).ToList();
    }

    /// <summary>A playlist's tracks, the hidden ones too, without names and pictures.</summary>
    private static List<MusicTrack> InPlaylist(AppDbContext db, int playlistId) =>
        db.MusicTracks.IgnoreQueryFilters().Where(t => t.PlaylistId == playlistId)
            .Select(t => new MusicTrack { Id = t.Id, PlaylistId = t.PlaylistId, YoutubeId = t.YoutubeId, SortOrder = t.SortOrder, PlayCount = t.PlayCount, LastPlayedAt = t.LastPlayedAt }).ToList();

    /// <summary>
    /// Songs that left a playlist brought in from YouTube stay out of it on the next refresh; one that came (back) into the
    /// target isn't left out there any more.
    /// </summary>
    private static void LeaveOut(AppDbContext db, MusicChange change, IEnumerable<(int PlaylistId, string YoutubeId)> gone, int targetId)
    {
        var list = gone.ToList();
        var ids = list.Select(g => g.PlaylistId).Append(targetId).Where(i => i != 0).Distinct().ToList();
        foreach (var p in db.MusicPlaylists.IgnoreQueryFilters().AsTracking().Where(p => ids.Contains(p.Id)).ToList())
        {
            var before = p.LeftOut;
            bool changed = p.Id == targetId
                ? p.SetLeftOut(list.Select(g => g.YoutubeId), false)
                : PlaylistId(p.SourceUrl) != null && p.SetLeftOut(list.Where(g => g.PlaylistId == p.Id).Select(g => g.YoutubeId), true);
            if (changed) change.LeftOut[p.Id] = before;
        }
    }
}
