using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Satchel.Data;
using Satchel.Models;

namespace Satchel.Services;

/// <summary>
/// Episode lists from TVmaze: fetched when a show is added, refreshed once a day for the shows you're watching (so new
/// episodes and their air dates show up on the calendar and in the new-episode alerts).
/// </summary>
public sealed class EpisodeService
{
    private readonly DataStore _store;
    private readonly WebService _web;
    private readonly SettingsService _settings;
    private bool _refreshing;

    public EpisodeService(DataStore store, WebService web, SettingsService settings)
    {
        _store = store;
        _web = web;
        _settings = settings;
    }

    /// <summary>Shows whose episode list changed (their ids): the Watching page takes the new lists.</summary>
    public event Action<IReadOnlyList<int>>? ShowsUpdated;

    public static async Task<List<Episode>> FetchAsync(WebService web, string showId, CancellationToken ct = default)
    {
        var list = new List<Episode>();
        var json = await web.GetStringAsync($"https://api.tvmaze.com/shows/{showId}/episodes", ct);
        if (json == null) return list;
        try
        {
            using var doc = JsonDocument.Parse(json);
            foreach (var e in doc.RootElement.EnumerateArray())
            {
                int I(string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : 0;
                string S(string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
                list.Add(new Episode { Season = I("season"), Number = I("number"), Title = WebUtility.HtmlDecode(S("name")), Airdate = S("airdate"), Runtime = I("runtime") });
            }
        }
        catch (JsonException) { }
        return list.Where(e => e.Number > 0).ToList();
    }

    /// <summary>A fresh list with what you'd watched carried over (by season and number).</summary>
    public static List<Episode> Merge(IEnumerable<Episode> old, List<Episode> fresh)
    {
        var watched = old.Where(e => e.Watched).GroupBy(e => (e.Season, e.Number)).ToDictionary(g => g.Key, g => g.First().WatchedAt);
        foreach (var e in fresh)
            if (watched.TryGetValue((e.Season, e.Number), out var when)) { e.Watched = true; e.WatchedAt = when; }
        return fresh;
    }

    /// <summary>Once a day (online features on): new episode lists for the shows still running on your list.</summary>
    public async Task RefreshIfDueAsync()
    {
        var s = _settings.Current;
        if (_refreshing || !_web.IsAvailable || (s.EpisodesCheckedAt is { } last && DateTime.Now - last < TimeSpan.FromHours(20))) return;
        _refreshing = true;
        try
        {
            var shows = await _store.RunAsync(db => db.WatchItems
                .Where(w => w.Kind == WatchKind.Show && (w.Status == WatchStatus.Watching || w.Status == WatchStatus.Planned || w.Status == WatchStatus.OnHold))
                .Select(w => new { w.Id, w.ExternalId, w.EpisodesJson }).ToList());
            var changed = new List<int>();
            foreach (var show in shows.Where(x => x.ExternalId.StartsWith("tvmaze:", StringComparison.Ordinal)).Take(60))
            {
                var fresh = await FetchAsync(_web, show.ExternalId[7..]);
                if (fresh.Count == 0) continue;
                var old = WatchItem.ParseEpisodes(show.EpisodesJson);
                var merged = Merge(old, fresh);
                // Only what TVmaze knows changed counts: a new episode, a title, an air date.
                bool same = merged.Count == old.Count && merged.Zip(old).All(p => p.First.Season == p.Second.Season && p.First.Number == p.Second.Number
                                                                                && p.First.Airdate == p.Second.Airdate && p.First.Title == p.Second.Title);
                if (same) continue;
                var json = JsonSerializer.Serialize(merged);
                var id = show.Id;
                // Just the episodes column (EF encrypts it through the column's converter): the rest of the show (status,
                // notes) may be being edited on its page.
                await _store.RunAsync(db => db.WatchItems.IgnoreQueryFilters().Where(w => w.Id == id)
                    .ExecuteUpdate(x => x.SetProperty(w => w.EpisodesJson, json)));
                changed.Add(id);
                await Task.Delay(400); // TVmaze allows about 20 calls every 10 seconds
            }
            s.EpisodesCheckedAt = DateTime.Now;
            _settings.ScheduleSave();
            if (changed.Count > 0) ShowsUpdated?.Invoke(changed);
        }
        catch (Exception ex)
        {
            App.Log("Episode refresh", ex);
        }
        finally
        {
            _refreshing = false;
        }
    }
}
