using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.EntityFrameworkCore;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;

namespace Satchel.Services;

/// <summary>
/// The tracks' pictures (1.5.15), read as they come into sight: lists of thousands of songs don't decrypt and decode
/// thousands of pictures. Asked for together, they're read together; one that isn't stored yet is fetched from YouTube and
/// kept. The last ones used stay in memory (up to about 40 MB), and all of them go when Satchel locks.
/// </summary>
public sealed class MusicCovers
{
    /// <summary>Wide enough for the largest tiles and the now-playing card.</summary>
    private const int LargeWidth = 320;
    /// <summary>Rows, the top bar.</summary>
    private const int SmallWidth = 160;
    private const long MaxBytes = 40L << 20;

    private readonly DataStore _store;
    private readonly WebService _web;
    private readonly Dictionary<string, LinkedListNode<Entry>> _cache = new(StringComparer.Ordinal);
    private readonly LinkedList<Entry> _recent = [];
    private long _bytes;
    private readonly Dictionary<string, Wanted> _wanted = new(StringComparer.Ordinal);
    /// <summary>Couldn't be had (offline, no picture): asked for again after a few minutes.</summary>
    private readonly Dictionary<string, DateTime> _missing = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim _fetching = new(3, 3);
    private readonly DispatcherTimer _timer;
    private int _round;

    private sealed record Entry(string Key, BitmapSource Image, long Bytes);

    private sealed class Wanted(MusicTrack track, bool large)
    {
        public MusicTrack Track { get; } = track;
        public bool Large { get; } = large;
        public List<Action<BitmapSource?>> Callers { get; } = [];
    }

    public MusicCovers(DataStore store, WebService web, SessionService session)
    {
        _store = store;
        _web = web;
        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(25) };
        _timer.Tick += (_, _) => { _timer.Stop(); _ = LoadAsync(); };
        session.Locked += Clear;
        session.Unlocked += () =>
        {
            _missing.Clear();
            Changed?.Invoke();
        };
    }

    /// <summary>Pictures in memory, and their bytes (tests).</summary>
    public (int Count, long Bytes) InMemory => (_cache.Count, _bytes);

    private static string Key(string youtubeId, bool large) => (large ? "L" : "S") + youtubeId;

    /// <summary>The picture, when it's already in memory.</summary>
    public BitmapSource? TryGet(string youtubeId, bool large)
    {
        if (!_cache.TryGetValue(Key(youtubeId, large), out var node)) return null;
        _recent.Remove(node);
        _recent.AddFirst(node);
        return node.Value.Image;
    }

    /// <summary>Asks for a track's picture; <paramref name="done"/> gets it (or null) on the UI thread.</summary>
    public void Request(MusicTrack track, bool large, Action<BitmapSource?> done)
    {
        if (track.YoutubeId.Length == 0 || !Security.Crypto.IsUnlocked) { done(null); return; }
        if (TryGet(track.YoutubeId, large) is { } ready) { done(ready); return; }
        var key = Key(track.YoutubeId, large);
        if (_missing.TryGetValue(track.YoutubeId, out var since) && DateTime.Now - since < TimeSpan.FromMinutes(5)) { done(null); return; }
        if (!_wanted.TryGetValue(key, out var w)) _wanted[key] = w = new Wanted(track, large);
        w.Callers.Add(done);
        if (!_timer.IsEnabled) _timer.Start();
    }

    private async Task LoadAsync()
    {
        if (_wanted.Count == 0) return;
        int round = _round;
        var batch = _wanted.ToList();
        _wanted.Clear();
        var ids = batch.Select(b => b.Value.Track.Id).Where(i => i != 0).Distinct().ToList();
        var found = new Dictionary<string, BitmapSource?>(StringComparer.Ordinal);
        try
        {
            var bytes = await _store.RunAsync(db =>
            {
                var rows = db.MusicTracks.IgnoreQueryFilters().Where(t => ids.Contains(t.Id) && t.Thumbnail != null).Select(t => new { t.Id, t.Thumbnail }).ToList();
                return rows.ToDictionary(r => r.Id, r => r.Thumbnail!);
            });
            // decoded off the UI thread
            found = await Task.Run(() => batch.ToDictionary(b => b.Key, b =>
                (b.Value.Track.Thumbnail ?? bytes.GetValueOrDefault(b.Value.Track.Id)) is { Length: > 0 } data ? Decode(data, b.Value.Large) : null));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // locked meanwhile: nothing is shown
        }
        if (round != _round) return;
        foreach (var (key, w) in batch)
        {
            if (found.GetValueOrDefault(key) is { } image) Finish(key, w, image);
            else _ = FetchAsync(key, w, round);
        }
    }

    /// <summary>Not stored: from YouTube (and kept for next time), when online.</summary>
    private async Task FetchAsync(string key, Wanted w, int round)
    {
        byte[]? data = null;
        BitmapSource? image = null;
        if (_web.IsAvailable)
        {
            await _fetching.WaitAsync();
            try
            {
                if (round == _round && TryGet(w.Track.YoutubeId, w.Large) is { } meanwhile) image = meanwhile;
                else if (round == _round) data = await _web.GetImageAsync(YouTube.ThumbnailUrl(w.Track.YoutubeId), LargeWidth);
            }
            finally { _fetching.Release(); }
            if (data != null) image = await Task.Run(() => Decode(data, w.Large));
        }
        if (round != _round) return;
        if (image == null)
        {
            _missing[w.Track.YoutubeId] = DateTime.Now;
            Finish(key, w, null);
            return;
        }
        Finish(key, w, image);
        if (data == null || w.Track.Id == 0 || !Security.Crypto.IsUnlocked) return;
        int id = w.Track.Id;
        using var quiet = DataChanges.Quiet();
        try
        {
            await _store.RunAsync(db =>
            {
                if (!db.MusicTracks.IgnoreQueryFilters().Any(t => t.Id == id && t.Thumbnail == null)) return;
                var row = new MusicTrack { Id = id, Thumbnail = data };
                db.Attach(row);
                db.Entry(row).Property(t => t.Thumbnail).IsModified = true;
                db.SaveChanges();
            });
        }
        catch { /* it's fetched again another time */ }
    }

    private void Finish(string key, Wanted w, BitmapSource? image)
    {
        if (image != null) Keep(key, image);
        foreach (var done in w.Callers) done(image);
    }

    private void Keep(string key, BitmapSource image)
    {
        if (_cache.Remove(key, out var old))
        {
            _bytes -= old.Value.Bytes;
            _recent.Remove(old);
        }
        long size = (long)image.PixelWidth * image.PixelHeight * 4;
        _cache[key] = _recent.AddFirst(new Entry(key, image, size));
        _bytes += size;
        while (_bytes > MaxBytes && _recent.Last is { } last)
        {
            _recent.RemoveLast();
            _cache.Remove(last.Value.Key);
            _bytes -= last.Value.Bytes;
        }
    }

    private static BitmapSource? Decode(byte[] data, bool large)
    {
        try
        {
            var image = new BitmapImage();
            using var ms = new MemoryStream(data);
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            image.DecodePixelWidth = large ? LargeWidth : SmallWidth;
            image.StreamSource = ms;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Nothing stays in memory (Satchel locked).</summary>
    public void Clear()
    {
        _round++;
        _cache.Clear();
        _recent.Clear();
        _bytes = 0;
        var callers = _wanted.Values.SelectMany(w => w.Callers).ToList();
        _wanted.Clear();
        _missing.Clear();
        foreach (var done in callers) done(null);
        Changed?.Invoke();
    }

    /// <summary>The pictures were dropped (locked), or can be had again (unlocked): whatever shows one asks anew.</summary>
    public event Action? Changed;
}
