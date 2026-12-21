using System.IO;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.EntityFrameworkCore;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;

namespace Satchel.Services;

/// <summary>
/// The videos' pictures, read as they come into sight (after 1.6.2): the Videos page keeps its list without them, so
/// thousands of videos don't hold thousands of pictures. Asked for together, they're read together and decoded off the
/// window's thread; one that isn't stored is fetched from YouTube (when online) and kept. The last ones used stay in memory
/// (up to about 48 MB), and all of them go when Satchel locks.
/// </summary>
public sealed class VideoThumbs
{
    /// <summary>Cards: the stored picture as it is (320 or 480 wide).</summary>
    private const int LargeWidth = 480;
    /// <summary>List rows, Up next.</summary>
    private const int SmallWidth = 200;
    private const long MaxBytes = 48L << 20;

    private readonly DataStore _store;
    private readonly WebService _web;
    private readonly Dictionary<(int Id, bool Large), LinkedListNode<Entry>> _cache = [];
    private readonly LinkedList<Entry> _recent = [];
    private long _bytes;
    private readonly Dictionary<(int Id, bool Large), Wanted> _wanted = [];
    /// <summary>Couldn't be had (offline, no picture): asked for again after a few minutes.</summary>
    private readonly Dictionary<int, DateTime> _missing = [];
    private readonly SemaphoreSlim _fetching = new(3, 3);
    private readonly DispatcherTimer _timer;
    private int _round;

    private sealed record Entry((int Id, bool Large) Key, BitmapSource Image, long Bytes);

    private sealed class Wanted(Video video, bool large)
    {
        public Video Video { get; } = video;
        public bool Large { get; } = large;
        public List<Action<BitmapSource?>> Callers { get; } = [];
    }

    public VideoThumbs(DataStore store, WebService web, SessionService session)
    {
        _store = store;
        _web = web;
        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(20) };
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

    /// <summary>Pictures read from the database so far, and decoded (tests: what's out of sight isn't read).</summary>
    public int Reads { get; private set; }

    /// <summary>The picture, when it's already in memory.</summary>
    public BitmapSource? TryGet(int videoId, bool large)
    {
        if (!_cache.TryGetValue((videoId, large), out var node)) return null;
        _recent.Remove(node);
        _recent.AddFirst(node);
        return node.Value.Image;
    }

    /// <summary>Asks for a video's picture; <paramref name="done"/> gets it (or null) on the UI thread.</summary>
    public void Request(Video video, bool large, Action<BitmapSource?> done)
    {
        if (!Security.Crypto.IsUnlocked) { done(null); return; }
        if (video.Id <= 0)
        {
            // not stored (yet): its own picture, if it has one
            if (video.Thumbnail is not { Length: > 0 } own) { done(null); return; }
            _ = Task.Run(() => Decode(own, large)).ContinueWith(t => done(t.Result), TaskScheduler.FromCurrentSynchronizationContext());
            return;
        }
        if (TryGet(video.Id, large) is { } ready) { done(ready); return; }
        if (video.Thumbnail == null && _missing.TryGetValue(video.Id, out var since) && DateTime.Now - since < TimeSpan.FromMinutes(5)) { done(null); return; }
        var key = (video.Id, large);
        if (!_wanted.TryGetValue(key, out var w)) _wanted[key] = w = new Wanted(video, large);
        w.Callers.Add(done);
        if (!_timer.IsEnabled) _timer.Start();
    }

    /// <summary>A video's picture changed (stored anew): it's read again next time.</summary>
    public void Forget(int videoId)
    {
        _missing.Remove(videoId);
        foreach (var large in new[] { false, true })
            if (_cache.Remove((videoId, large), out var node))
            {
                _recent.Remove(node);
                _bytes -= node.Value.Bytes;
            }
    }

    /// <summary>Pictures that couldn't be had are asked for again (the list was read again: some may be stored now).</summary>
    public void ForgetMissing() => _missing.Clear();

    private async Task LoadAsync()
    {
        if (_wanted.Count == 0) return;
        int round = _round;
        var batch = _wanted.ToList();
        _wanted.Clear();
        // what the videos hold already (a new one) isn't read
        var ids = batch.Where(b => b.Value.Video.Thumbnail == null && b.Key.Id > 0).Select(b => b.Key.Id).Distinct().ToList();
        Dictionary<(int, bool), BitmapSource?> found;
        try
        {
            var bytes = ids.Count == 0 ? new Dictionary<int, byte[]>() : await _store.RunAsync(db => db.Videos.IgnoreQueryFilters()
                .Where(v => ids.Contains(v.Id) && v.Thumbnail != null).Select(v => new { v.Id, v.Thumbnail }).ToList().ToDictionary(v => v.Id, v => v.Thumbnail!));
            Reads += bytes.Count;
            // decoded off the window's thread
            found = await Task.Run(() => batch.ToDictionary(b => b.Key, b =>
                (b.Value.Video.Thumbnail ?? bytes.GetValueOrDefault(b.Key.Id)) is { Length: > 0 } data ? Decode(data, b.Value.Large) : null));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // locked meanwhile (or the database busy): nothing is shown, nothing fetched; asked for again next time
            if (round != _round) return;
            foreach (var (key, w) in batch) Finish(key, w, null);
            return;
        }
        if (round != _round) return;
        foreach (var (key, w) in batch)
        {
            if (found.GetValueOrDefault(key) is { } image) Finish(key, w, image);
            else _ = FetchAsync(key, w, round);
        }
    }

    /// <summary>Not stored: from YouTube (and kept for next time), when online. Another site's video isn't fetched.</summary>
    private async Task FetchAsync((int Id, bool Large) key, Wanted w, int round)
    {
        var video = w.Video;
        byte[]? data = null;
        BitmapSource? image = null;
        if (_web.IsAvailable && !video.IsExternal && video.YoutubeId.Length > 0)
        {
            await _fetching.WaitAsync();
            try
            {
                if (round == _round && TryGet(key.Id, w.Large) is { } meanwhile) image = meanwhile;
                else if (round == _round) data = await _web.GetImageAsync(YouTube.ThumbnailUrl(video.YoutubeId), 360);
            }
            finally { _fetching.Release(); }
            if (data != null) image = await Task.Run(() => Decode(data, w.Large));
        }
        if (round != _round) return;
        if (image == null)
        {
            if (key.Id > 0) _missing[key.Id] = DateTime.Now;
            Finish(key, w, null);
            return;
        }
        Finish(key, w, image);
        if (data == null || key.Id <= 0 || !Security.Crypto.IsUnlocked) return;
        int id = key.Id;
        using var quiet = DataChanges.Quiet();
        try
        {
            await _store.RunAsync(db =>
            {
                if (!db.Videos.IgnoreQueryFilters().Any(v => v.Id == id && v.Thumbnail == null)) return;
                var row = new Video { Id = id, Thumbnail = data };
                db.Attach(row);
                db.Entry(row).Property(v => v.Thumbnail).IsModified = true;
                db.SaveChanges();
            });
        }
        catch { /* it's fetched again another time */ }
    }

    private void Finish((int Id, bool Large) key, Wanted w, BitmapSource? image)
    {
        if (image != null) Keep(key, image);
        foreach (var done in w.Callers) done(image);
    }

    private void Keep((int Id, bool Large) key, BitmapSource image)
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
            // never wider than it's stored (a small picture isn't blown up to be decoded)
            image.DecodePixelWidth = large ? 0 : SmallWidth;
            image.StreamSource = ms;
            image.EndInit();
            if (large && image.PixelWidth > LargeWidth)
            {
                var smaller = new BitmapImage();
                using var again = new MemoryStream(data);
                smaller.BeginInit();
                smaller.CacheOption = BitmapCacheOption.OnLoad;
                smaller.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                smaller.DecodePixelWidth = LargeWidth;
                smaller.StreamSource = again;
                smaller.EndInit();
                image = smaller;
            }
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
