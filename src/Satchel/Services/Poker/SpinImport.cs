using System.IO;
using System.IO.Compression;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Satchel.Data;
using Satchel.Models;

namespace Satchel.Services.Poker;

/// <summary>
/// A batch of files as read, before anything is saved: the tournaments (one per tournament number, the most complete
/// summary of it) and the hands (one per hand number), with what's new and what's already in the database.
/// </summary>
public sealed class SpinImportBatch
{
    public List<string> Files { get; } = [];
    /// <summary>Files that aren't summaries or hand histories (skipped).</summary>
    public List<string> Unread { get; } = [];
    /// <summary>Files that couldn't be opened, with the reason.</summary>
    public List<string> Failed { get; } = [];
    public List<TournamentSummary> Summaries { get; } = [];
    public List<ParsedHand> Hands { get; } = [];
    public int SummaryFiles { get; set; }
    public int HandFiles { get; set; }
    /// <summary>The same tournament or hand more than once in this batch.</summary>
    public int RepeatsInBatch { get; set; }
    /// <summary>Tournaments that aren't a Spin &amp; Go (regular sit &amp; gos, freerolls, play money): left out for now.</summary>
    public int NotSpins { get; set; }
    /// <summary>Hands from cash games (no tournament): left out for now.</summary>
    public int CashHands { get; set; }
    /// <summary>Summaries saved while you were still in the game (no place yet): left out until they come again finished.</summary>
    public int StillRunning { get; set; }
    /// <summary>A hand the site was still writing (no summary yet): read again with the next pull.</summary>
    public int Unfinished { get; set; }

    // ----- filled in by CheckAsync -----
    public int NewGames { get; set; }
    public int KnownGames { get; set; }
    /// <summary>Games already in, for which this batch has a more complete summary (the final places).</summary>
    public int BetterGames { get; set; }
    public int NewHands { get; set; }
    public int KnownHands { get; set; }
    public int HandTournaments { get; set; }
    /// <summary>Hands of tournaments whose summary isn't in yet (they're kept; the game shows up when its summary comes).</summary>
    public int HandsWithoutGame { get; set; }
    public List<string> Heroes { get; } = [];
    public List<string> Currencies { get; } = [];
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }

    public bool IsEmpty => Summaries.Count == 0 && Hands.Count == 0;
    public bool HasNew => NewGames > 0 || BetterGames > 0 || NewHands > 0;
}

public sealed record SpinImportResult(int GamesAdded, int GamesUpdated, int GamesReplaced, int GamesSkipped, int HandsAdded, int HandsSkipped,
    int SessionsMade, int SessionsJoined, bool RatesMissing, string Currency)
{
    /// <summary>The bankroll the batch went into.</summary>
    public int BankrollId { get; init; }
}

/// <summary>
/// Brings in a site's tournament summaries and hand histories (PokerStars for now), in batches: a file or a game read
/// twice is kept once, a later and more complete summary replaces an earlier one, and a game you had logged by hand is
/// replaced by the same game from the file. Games are grouped into sessions by the time between them; a session's money
/// is its games', in the app's currency (dollars are converted with the day's rate).
/// </summary>
public sealed class SpinImportService(DataStore store, GambleService gamble, GambleFx fx)
{
    /// <summary>Files bigger than this aren't hand histories (or are too big to read at once).</summary>
    private const long MaxFile = 64L * 1024 * 1024;

    /// <summary>A file or folder that may hold summaries or hands.</summary>
    public static bool CanRead(string path) =>
        Directory.Exists(path) || (File.Exists(path) && Path.GetExtension(path).Equals(".txt", StringComparison.OrdinalIgnoreCase));

    /// <summary>The site and tournament number as one key ("pokerstars|4047257491").</summary>
    public static string Key(string site, string id) => site.Trim().ToLowerInvariant() + "|" + id.Trim();

    // ----- reading -----

    public Task<SpinImportBatch> ReadAsync(IEnumerable<string> paths, CancellationToken ct = default) => Task.Run(() => Read(paths, ct), ct);

    public static SpinImportBatch Read(IEnumerable<string> paths, CancellationToken ct = default, TimeZoneInfo? local = null)
    {
        var batch = new SpinImportBatch();
        var files = new List<string>();
        foreach (var p in paths)
        {
            if (Directory.Exists(p))
            {
                try { files.AddRange(Directory.EnumerateFiles(p, "*.txt", SearchOption.AllDirectories)); }
                catch (Exception ex) { batch.Failed.Add($"{p}: {ex.Message}"); }
            }
            else if (File.Exists(p)) files.Add(p);
        }
        var summaries = new Dictionary<string, TournamentSummary>();
        var hands = new Dictionary<string, ParsedHand>();
        foreach (var file in files.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            ct.ThrowIfCancellationRequested();
            batch.Files.Add(file);
            string text;
            try
            {
                if (new FileInfo(file).Length > MaxFile) { batch.Failed.Add($"{Path.GetFileName(file)}: too big"); continue; }
                text = ReadShared(file);
            }
            catch (Exception ex)
            {
                batch.Failed.Add($"{Path.GetFileName(file)}: {ex.Message}");
                continue;
            }
            bool any = false;
            if (PokerStarsSummaryReader.Looks(text))
            {
                var list = PokerStarsSummaryReader.Read(text, Path.GetFileName(file), local);
                if (list.Count > 0) { batch.SummaryFiles++; any = true; }
                foreach (var s in list)
                {
                    var key = Key(s.Site, s.TournamentId);
                    if (summaries.TryGetValue(key, out var had))
                    {
                        batch.RepeatsInBatch++;
                        if (Better(s, had)) summaries[key] = s;
                    }
                    else summaries[key] = s;
                }
            }
            if (PokerStarsHandReader.Looks(text))
            {
                var list = PokerStarsHandReader.Read(text, local);
                if (list.Count > 0) { batch.HandFiles++; any = true; }
                foreach (var h in list)
                {
                    if (!h.IsTournament) { batch.CashHands++; continue; }
                    if (!h.Complete) { batch.Unfinished++; continue; }
                    var key = Key(h.Site, h.HandId);
                    if (!hands.TryAdd(key, h)) batch.RepeatsInBatch++;
                }
            }
            if (!any) batch.Unread.Add(Path.GetFileName(file));
        }
        foreach (var s in summaries.Values.OrderBy(s => s.Started ?? DateTime.MaxValue))
        {
            // Spin & Go only for now; play money and freerolls never count as money.
            if (!s.IsSpin || s.Freeroll || s.Currency.Length == 0) { batch.NotSpins++; continue; }
            if (s.HeroPlace <= 0) { batch.StillRunning++; continue; }
            batch.Summaries.Add(s);
        }
        batch.Hands.AddRange(hands.Values.Where(h => h.Currency.Length > 0 || h.BuyIn > 0).OrderBy(h => h.PlayedAt));
        batch.CashHands += hands.Values.Count(h => h.Currency.Length == 0 && h.BuyIn == 0);
        foreach (var name in batch.Summaries.Select(s => s.HeroName).Concat(batch.Hands.Select(h => h.Hero)).Where(n => n.Length > 0).Distinct())
            batch.Heroes.Add(name);
        foreach (var c in batch.Summaries.Select(s => s.Currency).Concat(batch.Hands.Select(h => h.Currency)).Where(c => c.Length > 0).Distinct())
            batch.Currencies.Add(c);
        var times = batch.Summaries.Select(s => s.Started).OfType<DateTime>().Concat(batch.Hands.Select(h => h.PlayedAt)).Where(t => t > DateTime.MinValue).ToList();
        if (times.Count > 0) { batch.From = times.Min(); batch.To = times.Max(); }
        return batch;
    }

    /// <summary>
    /// A file's text even while the poker client still has it open for writing (it adds each hand as it's played).
    /// </summary>
    public static string ReadShared(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }

    // ----- pulling new files from the folders -----

    private const string IndexKey = "gamble.spinfiles";

    /// <summary>A file's size and time of the last write: a file whose signature changed is read again.</summary>
    public static string Signature(FileInfo f) => $"{f.Length}:{f.LastWriteTimeUtc.Ticks}";

    private async Task<Dictionary<string, string>> IndexAsync()
    {
        var json = await store.GetSecureAsync(IndexKey);
        try
        {
            return string.IsNullOrWhiteSpace(json) ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, string>(System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(json) ?? [], StringComparer.OrdinalIgnoreCase);
        }
        catch (System.Text.Json.JsonException) { return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); }
    }

    /// <summary>The files in these folders (subfolders too) that are new or changed since they were last read.</summary>
    public async Task<(List<string> Fresh, int Checked)> FreshFilesAsync(IEnumerable<string> folders)
    {
        var index = await IndexAsync();
        return await Task.Run(() =>
        {
            var fresh = new List<string>();
            int seen = 0;
            foreach (var folder in folders)
            {
                IEnumerable<string> files;
                try { files = Directory.EnumerateFiles(folder, "*.txt", SearchOption.AllDirectories).ToList(); }
                catch (Exception) { continue; }
                foreach (var f in files)
                {
                    seen++;
                    try
                    {
                        var info = new FileInfo(f);
                        if (!index.TryGetValue(info.FullName, out var sig) || sig != Signature(info)) fresh.Add(info.FullName);
                    }
                    catch (Exception) { /* gone meanwhile */ }
                }
            }
            return (fresh.Distinct(StringComparer.OrdinalIgnoreCase).ToList(), seen);
        });
    }

    /// <summary>Files read (and saved): a later pull skips them until they change. Files that no longer exist are forgotten.</summary>
    public async Task RememberAsync(IEnumerable<string> files)
    {
        var index = await IndexAsync();
        await Task.Run(() =>
        {
            foreach (var f in files)
            {
                try
                {
                    var info = new FileInfo(f);
                    if (info.Exists) index[info.FullName] = Signature(info);
                }
                catch (Exception) { /* skip */ }
            }
            foreach (var gone in index.Keys.Where(k => !File.Exists(k)).ToList()) index.Remove(gone);
        });
        await store.SetSecureAsync(IndexKey, System.Text.Json.JsonSerializer.Serialize(index));
    }

    /// <summary>
    /// Hands worked out by an older version (fewer counts) are worked out again from their stored text, a few dozen
    /// tournaments at a time, on every core. Returns how many were redone. <paramref name="progress"/> runs every
    /// <paramref name="every"/> while there's more to do, so a long history fills in as it goes (1.4.10).
    /// </summary>
    public async Task<int> UpgradeHandSetsAsync(IReadOnlyCollection<int> ids, Action? progress = null, TimeSpan? every = null)
    {
        int done = 0;
        var since = System.Diagnostics.Stopwatch.StartNew();
        var gap = every ?? TimeSpan.FromSeconds(20);
        foreach (var chunk in ids.Chunk(40))
        {
            if (progress != null && done > 0 && since.Elapsed >= gap)
            {
                progress();
                since.Restart();
            }
            var sets = await store.RunAsync(db => db.PokerHandSets.IgnoreQueryFilters().Where(h => chunk.Contains(h.Id)).ToList());
            var work = await Task.Run(() => sets.AsParallel().Select(set =>
                (set, Json: System.Text.Json.JsonSerializer.Serialize(HandStats.Summarize(PokerStarsHandReader.Read(Decompress(set.RawData)).Where(h => h.IsTournament && h.Complete))))).ToList());
            var now = DateTime.Now;
            await store.RunAsync(db =>
            {
                foreach (var (set, json) in work)
                {
                    set.SummaryJson = json;
                    set.UpdatedAt = now;
                    db.Attach(set);
                    db.Entry(set).Property(x => x.SummaryJson).IsModified = true;
                    db.Entry(set).Property(x => x.UpdatedAt).IsModified = true;
                }
                db.SaveChanges();
            });
            done += work.Count;
        }
        return done;
    }

    /// <summary>How many files a pull already knows.</summary>
    public async Task<int> KnownFilesAsync() => (await IndexAsync()).Count;

    /// <summary>
    /// PokerStars' own folders on this PC (its clients save hand histories to HandHistory and tournament summaries to
    /// TournSummary, when that's switched on in the client's settings): the first of each found, or "".
    /// </summary>
    public static (string Summaries, string Hands) FindPokerStarsFolders()
    {
        var roots = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
        }.Where(r => r.Length > 0 && Directory.Exists(r)).Distinct(StringComparer.OrdinalIgnoreCase);
        string summaries = "", hands = "";
        foreach (var root in roots)
        {
            IEnumerable<string> clients;
            try { clients = Directory.EnumerateDirectories(root, "PokerStars*", SearchOption.TopDirectoryOnly).ToList(); }
            catch (Exception) { continue; }
            foreach (var client in clients)
            {
                var ts = Path.Combine(client, "TournSummary");
                var hh = Path.Combine(client, "HandHistory");
                if (summaries.Length == 0 && Directory.Exists(ts)) summaries = ts;
                if (hands.Length == 0 && Directory.Exists(hh)) hands = hh;
            }
        }
        return (summaries, hands);
    }

    /// <summary>Does <paramref name="a"/> say more than <paramref name="b"/> (later in the game, more places known)?</summary>
    public static bool Better(TournamentSummary a, TournamentSummary b)
    {
        if (a.IsComplete != b.IsComplete) return a.IsComplete;
        if ((a.Finished != null) != (b.Finished != null)) return a.Finished != null;
        return a.Places.Count(p => !p.StillPlaying) > b.Places.Count(p => !p.StillPlaying);
    }

    private static bool Better(TournamentSummary a, PokerGame stored)
    {
        var d = stored.Details;
        if (a.IsComplete && !d.Complete) return true;
        if (a.Finished != null && d.Finished == null) return true;
        return a.Places.Count(p => !p.StillPlaying) > d.Players.Count(p => p.Place > 0);
    }

    // ----- checking against what's stored -----

    public async Task CheckAsync(SpinImportBatch batch)
    {
        var (games, sets) = await store.RunAsync(db => (
            db.PokerGames.IgnoreQueryFilters().Where(g => g.Source == Spins.ImportSource).Select(g => new { g.Site, g.TournamentId, g.DetailsJson }).ToList(),
            db.PokerHandSets.IgnoreQueryFilters().Select(h => new { h.Site, h.TournamentId, h.HandIds }).ToList()));
        var stored = games.GroupBy(g => Key(g.Site, g.TournamentId)).ToDictionary(g => g.Key, g => PokerGameDetails.Parse(g.First().DetailsJson));
        batch.NewGames = batch.KnownGames = batch.BetterGames = 0;
        foreach (var s in batch.Summaries)
        {
            if (!stored.TryGetValue(Key(s.Site, s.TournamentId), out var d)) batch.NewGames++;
            else if (Better(s, new PokerGame { DetailsJson = d.Serialize() })) batch.BetterGames++;
            else batch.KnownGames++;
        }
        var knownHands = sets.GroupBy(x => Key(x.Site, x.TournamentId)).ToDictionary(g => g.Key, g => g.SelectMany(x => x.HandIds.Split(',', StringSplitOptions.RemoveEmptyEntries)).ToHashSet());
        batch.NewHands = batch.KnownHands = 0;
        foreach (var h in batch.Hands)
        {
            if (knownHands.TryGetValue(Key(h.Site, h.TournamentId), out var ids) && ids.Contains(h.HandId)) batch.KnownHands++;
            else batch.NewHands++;
        }
        var tournaments = batch.Hands.Select(h => Key(h.Site, h.TournamentId)).Distinct().ToList();
        batch.HandTournaments = tournaments.Count;
        var withGame = stored.Keys.Concat(batch.Summaries.Select(s => Key(s.Site, s.TournamentId))).ToHashSet();
        batch.HandsWithoutGame = batch.Hands.Count(h => !withGame.Contains(Key(h.Site, h.TournamentId)));
    }

    // ----- saving -----

    /// <summary>
    /// Saves a batch (checked or not) into a bankroll: games, hands, sessions. Gamble and Money follow. <paramref name="bankrollId"/>
    /// 0 = the bankroll with one of the batch's screen names, else the first open one (one is made when there's none).
    /// </summary>
    public async Task<SpinImportResult> ImportAsync(SpinImportBatch batch, int bankrollId = 0)
    {
        var app = gamble.Currency;
        bool ratesMissing = false;
        await fx.LoadAsync();
        var oldest = batch.From ?? DateTime.Today;
        foreach (var c in batch.Currencies.Where(c => !c.Equals(app, StringComparison.OrdinalIgnoreCase)))
            if (!await fx.EnsureAsync(c, app, oldest)) ratesMissing = true;
        var heroes = gamble.Settings.SpinHeroNames.Concat(batch.Heroes).Distinct(StringComparer.Ordinal).ToList();
        int gap = gamble.Settings.SpinSessionGap > 0 ? gamble.Settings.SpinSessionGap : 30;
        // The hands are worked out before the database is touched, on every core (all-in equity takes a moment).
        var handSets = await Task.Run(() => batch.Hands.GroupBy(h => Key(h.Site, h.TournamentId)).ToDictionary(g => g.Key, g => g.ToList()));
        var summaries = await Task.Run(() => handSets.AsParallel().Select(kv => (kv.Key, Summary: HandStats.Summarize(kv.Value))).ToDictionary(x => x.Key, x => x.Summary));
        var result = await store.RunAsync(db => Work(db, batch, handSets, summaries, app, gap, bankrollId));
        await RememberAsync(batch.Files);
        if (heroes.Count != gamble.Settings.SpinHeroNames.Count)
        {
            gamble.Settings.SpinHeroNames = heroes;
            await gamble.SaveSettingsAsync();
        }
        gamble.NotifyChanged();
        return result with { RatesMissing = ratesMissing };
    }

    /// <summary>The bankroll a batch goes into (see <see cref="ImportAsync"/>); it learns the batch's screen names.</summary>
    public static SpinBankroll TargetBankroll(AppDbContext db, SpinImportBatch batch, int bankrollId, DateTime now)
    {
        var all = db.SpinBankrolls.IgnoreQueryFilters().AsTracking().ToList().OrderBy(b => b.IsClosed).ThenBy(b => b.SortOrder).ThenBy(b => b.Id).ToList();
        var target = all.FirstOrDefault(b => b.Id == bankrollId && bankrollId > 0)
                     ?? all.FirstOrDefault(b => !b.IsClosed && batch.Heroes.Any(b.HasHero))
                     ?? all.FirstOrDefault(b => batch.Heroes.Any(b.HasHero))
                     ?? all.FirstOrDefault(b => !b.IsClosed);
        if (target == null)
        {
            var site = batch.Summaries.Select(x => x.Site).Concat(batch.Hands.Select(h => h.Site)).FirstOrDefault(x => x.Length > 0) ?? "";
            target = new SpinBankroll
            {
                Name = site.Length > 0 ? site : "My bankroll", Site = site, Currency = batch.Currencies.FirstOrDefault() ?? "",
                StartedAt = (batch.From ?? now).Date, SortOrder = all.Count, CreatedAt = now, UpdatedAt = now
            };
            db.SpinBankrolls.Add(target);
        }
        var before = target.HeroNames;
        target.AddHeroes(batch.Heroes);
        if (target.HeroNames != before || target.Id == 0)
        {
            target.UpdatedAt = now;
            db.SaveChanges();
        }
        return target;
    }

    private SpinImportResult Work(AppDbContext db, SpinImportBatch batch, Dictionary<string, List<ParsedHand>> handGroups,
        Dictionary<string, HandSetSummary> ready, string app, int gap, int bankrollId)
    {
        using var tx = db.Database.BeginTransaction();
        var now = DateTime.Now;
        int bankroll = TargetBankroll(db, batch, bankrollId, now).Id;
        // A session without a bankroll yet (logged before the bankroll got it) counts as this bankroll's, and joins it
        // when the import uses it.
        bool Mine(GambleEntry s) => s.BankrollId == bankroll || s.BankrollId == 0;
        var games = db.PokerGames.IgnoreQueryFilters().AsTracking().ToList();
        var sessions = db.GambleEntries.IgnoreQueryFilters().AsTracking().Where(e => e.Kind == GambleKind.Poker).ToList();
        var sessionById = sessions.ToDictionary(s => s.Id);
        var byKey = new Dictionary<string, PokerGame>();
        foreach (var g in games.Where(g => g.TournamentId.Length > 0))
            byKey.TryAdd(Key(g.Site.Length > 0 ? g.Site : sessionById.GetValueOrDefault(g.SessionId)?.Venue ?? "", g.TournamentId), g);
        var touched = new HashSet<int>();
        int added = 0, updated = 0, replaced = 0, skipped = 0;

        // ----- games -----
        var fresh = new List<PokerGame>();
        foreach (var s in batch.Summaries)
        {
            var key = Key(s.Site, s.TournamentId);
            if (byKey.TryGetValue(key, out var had))
            {
                if (Better(s, had))
                {
                    Fill(had, s, now);
                    touched.Add(had.SessionId);
                    updated++;
                }
                else skipped++;
                continue;
            }
            var game = new PokerGame { CreatedAt = now };
            Fill(game, s, now);
            fresh.Add(game);
            byKey[key] = game;
        }

        // A game logged by hand that this file has too: the file's version takes its place (same session).
        var handLogged = games.Where(g => !g.IsImported && g.TournamentId.Length == 0 && Spins.IsSpin(g.Format)
                                          && sessionById.TryGetValue(g.SessionId, out var home) && Mine(home)).ToList();
        var matched = new HashSet<PokerGame>(ReferenceEqualityComparer.Instance);
        foreach (var g in fresh.ToList())
        {
            var end = End(g);
            var twin = handLogged
                .Where(h => !matched.Contains(h) && sessionById.TryGetValue(h.SessionId, out var se) && SameSite(se.Venue, g.Site))
                .Where(h => h.Position == g.Position && (h.Multiplier == 0 || Math.Abs(h.Multiplier - g.Multiplier) < 0.01)
                            && Math.Abs(h.BuyIn - Spins.RoundBuyIn(g.BuyIn)) <= Spins.RoundBuyIn(g.BuyIn) * 0.02m
                            && Math.Abs((h.PlayedAt - end).TotalMinutes) <= 20)
                .OrderBy(h => Math.Abs((h.PlayedAt - end).TotalMinutes)).FirstOrDefault();
            if (twin == null) continue;
            matched.Add(twin);
            var keepSession = twin.SessionId;
            var keepPrivate = twin.IsPrivate;
            var keepNote = twin.Note;
            CopyInto(twin, g);
            twin.SessionId = keepSession;
            twin.IsPrivate = keepPrivate;
            twin.Note = keepNote;
            twin.UpdatedAt = now;
            touched.Add(keepSession);
            fresh.Remove(g);
            byKey[Key(g.Site, g.TournamentId)] = twin;
            replaced++;
        }

        // A game played while a session you logged by hand was on: it goes into that session.
        var handSessions = sessions.Where(s => !s.Details.Imported && Mine(s) && IsSpinSession(s, games)).ToList();
        foreach (var g in fresh)
        {
            var host = handSessions.FirstOrDefault(s => SameSite(s.Venue, g.Site) && g.PlayedAt >= s.Date.AddMinutes(-5) && g.PlayedAt <= SessionEnd(s, now).AddMinutes(5));
            if (host == null) continue;
            g.SessionId = host.Id;
            g.IsPrivate = host.IsPrivate;
            touched.Add(host.Id);
        }

        // ----- sessions for the rest: games closer than the gap belong together -----
        int made = 0, joined = 0;
        foreach (var site in fresh.Where(g => g.SessionId == 0).Select(g => g.Site).Distinct(StringComparer.OrdinalIgnoreCase).ToList())
        {
            var importedSessions = sessions.Where(s => s.Details.Imported && Mine(s) && SameSite(s.Venue, site)).Select(s => s.Id).ToHashSet();
            var pool = games.Where(g => importedSessions.Contains(g.SessionId)).Concat(fresh.Where(g => g.SessionId == 0 && SameSite(g.Site, site)))
                .OrderBy(g => g.PlayedAt).ToList();
            var clusters = new List<List<PokerGame>>();
            DateTime clusterEnd = DateTime.MinValue;
            foreach (var g in pool)
            {
                if (clusters.Count == 0 || g.PlayedAt > clusterEnd.AddMinutes(gap)) { clusters.Add([g]); clusterEnd = End(g); }
                else { clusters[^1].Add(g); if (End(g) > clusterEnd) clusterEnd = End(g); }
            }
            foreach (var cluster in clusters.Where(c => c.Any(g => g.SessionId == 0)))
            {
                var owners = cluster.Where(g => g.SessionId != 0).GroupBy(g => g.SessionId).OrderByDescending(x => x.Count()).ThenBy(x => x.Key).Select(x => x.Key).ToList();
                GambleEntry target;
                if (owners.Count > 0)
                {
                    target = sessionById[owners[0]];
                    joined++;
                }
                else
                {
                    target = new GambleEntry { Kind = GambleKind.Poker, Status = GambleStatus.Finished, Venue = site, CreatedAt = now, UpdatedAt = now, Date = cluster[0].PlayedAt, BankrollId = bankroll };
                    target.SetDetails(new GambleDetails { Format = Spins.Standard, Game = "No-limit Hold'em", Online = true, Imported = true });
                    db.GambleEntries.Add(target);
                    db.SaveChanges();
                    sessions.Add(target);
                    sessionById[target.Id] = target;
                    made++;
                }
                foreach (var g in cluster)
                {
                    if (g.SessionId == target.Id) continue;
                    if (g.SessionId != 0) touched.Add(g.SessionId);
                    g.SessionId = target.Id;
                    g.IsPrivate = target.IsPrivate;
                }
                touched.Add(target.Id);
            }
        }
        foreach (var g in fresh)
        {
            if (g.SessionId == 0) continue; // can't happen: every new game has a session by now
            db.PokerGames.Add(g);
            games.Add(g);
            added++;
        }
        foreach (var id in touched)
            if (sessionById.TryGetValue(id, out var used) && used.BankrollId == 0) used.BankrollId = bankroll;
        db.SaveChanges();

        // ----- hands -----
        int handsAdded = 0, handsSkipped = 0;
        var sets = db.PokerHandSets.IgnoreQueryFilters().Select(h => new { h.Id, h.Site, h.TournamentId, h.HandIds }).ToList()
            .GroupBy(x => Key(x.Site, x.TournamentId)).ToDictionary(g => g.Key, g => g.First());
        foreach (var (key, list) in handGroups)
        {
            var first = list[0];
            sets.TryGetValue(key, out var meta);
            var known = meta?.HandIds.Split(',', StringSplitOptions.RemoveEmptyEntries).ToHashSet() ?? [];
            var newOnes = list.Where(h => !known.Contains(h.HandId)).ToList();
            handsSkipped += list.Count - newOnes.Count;
            if (newOnes.Count == 0) continue;
            PokerHandSet set;
            List<ParsedHand> all;
            if (meta != null)
            {
                set = db.PokerHandSets.IgnoreQueryFilters().AsTracking().First(h => h.Id == meta.Id);
                var old = PokerStarsHandReader.Read(Decompress(set.RawData)).Where(h => h.IsTournament).ToList();
                all = old.Concat(newOnes).GroupBy(h => h.HandId).Select(g => g.First()).ToList();
            }
            else
            {
                set = new PokerHandSet { Site = first.Site, TournamentId = first.TournamentId, CreatedAt = now };
                db.PokerHandSets.Add(set);
                all = newOnes;
            }
            all = all.OrderBy(h => h.PlayedAt).ThenBy(h => h.HandId, StringComparer.Ordinal).ToList();
            // a new tournament's summary was worked out already; one with hands added to it is worked out again
            var summary = meta == null && ready.TryGetValue(key, out var done) ? done : HandStats.Summarize(all);
            set.Hero = summary.Hero;
            set.Hands = all.Count;
            set.FirstAt = all[0].PlayedAt;
            set.LastAt = all[^1].PlayedAt;
            set.HandIds = string.Join(",", all.Select(h => h.HandId));
            set.SummaryJson = System.Text.Json.JsonSerializer.Serialize(summary);
            set.RawData = Compress(PokerStarsHandReader.Join(all.Select(h => h.Raw)));
            set.UpdatedAt = now;
            handsAdded += newOnes.Count;
            // the game these hands belong to: its hands, and its length when the summary didn't say when you went out
            if (byKey.TryGetValue(key, out var game))
            {
                set.IsPrivate = game.IsPrivate;
                game.Hands = all.Count;
                var d = game.Details;
                d.LastHandAt = set.LastAt;
                if (d.Finished == null || !d.Complete)
                {
                    var minutes = Math.Max(0.5, (set.LastAt - game.PlayedAt).TotalMinutes + 0.25);
                    if (game.Minutes <= 0 || d.Finished == null) game.Minutes = Math.Round(minutes, 2);
                }
                game.SetDetails(d);
                game.UpdatedAt = now;
                touched.Add(game.SessionId);
            }
        }
        // hands that came before their summary (in an earlier batch, or again in this one): link them now that the game is here
        foreach (var g in fresh.Concat(games.Where(x => x.IsImported && x.Hands == 0)).Distinct())
        {
            var key = Key(g.Site, g.TournamentId);
            if (!sets.TryGetValue(key, out var meta)) continue;
            var set = db.PokerHandSets.IgnoreQueryFilters().AsTracking().First(h => h.Id == meta.Id);
            g.Hands = set.Hands;
            var d = g.Details;
            d.LastHandAt = set.LastAt;
            if (d.Finished == null) g.Minutes = Math.Round(Math.Max(0.5, (set.LastAt - g.PlayedAt).TotalMinutes + 0.25), 2);
            g.SetDetails(d);
            set.IsPrivate = g.IsPrivate;
            touched.Add(g.SessionId);
        }
        db.SaveChanges();

        // ----- the sessions' money, length and tables -----
        foreach (var id in touched.Where(id => id != 0))
        {
            if (!sessionById.TryGetValue(id, out var s)) continue;
            var mine = games.Where(g => g.SessionId == id).ToList();
            if (mine.Count == 0)
            {
                if (s.Details.Imported) db.GambleEntries.Remove(s);
                continue;
            }
            GambleService.Recompute(s, mine, (c, day) => fx.Rate(c, app, day), app);
            s.UpdatedAt = now;
        }
        db.SaveChanges();
        tx.Commit();
        return new SpinImportResult(added, updated, replaced, skipped, handsAdded, handsSkipped, made, joined, false, app) { BankrollId = bankroll };
    }

    private static bool IsSpinSession(GambleEntry e, List<PokerGame> games) =>
        e.Kind == GambleKind.Poker && (Spins.IsSpin(e.Details.Format) || games.Any(g => g.SessionId == e.Id && Spins.IsSpin(g.Format)));

    private static bool SameSite(string a, string b) => a.Trim().Length == 0 || b.Trim().Length == 0 || string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);

    private static DateTime SessionEnd(GambleEntry s, DateTime now) =>
        s.Status == GambleStatus.Running ? now : s.SettledAt ?? s.Date.AddMinutes(Math.Max(1, s.Minutes));

    /// <summary>When a game ended: the summary's end, else its length, else a few minutes after the start.</summary>
    public static DateTime End(PokerGame g) =>
        g.Details.Finished ?? (g.Minutes > 0 ? g.PlayedAt.AddMinutes(g.Minutes) : g.Details.LastHandAt?.AddSeconds(30) ?? g.PlayedAt.AddMinutes(3));

    /// <summary>A game's fields from its summary.</summary>
    private static void Fill(PokerGame g, TournamentSummary s, DateTime now)
    {
        var start = s.Started ?? s.Finished ?? now;
        g.Source = Spins.ImportSource;
        g.Site = s.Site;
        g.TournamentId = s.TournamentId;
        g.Currency = s.Currency;
        g.Format = s.Format;
        g.BuyIn = s.BuyIn;
        g.Prize = s.HeroPrize;
        g.Multiplier = s.Multiplier;
        g.Position = s.HeroPlace;
        g.Players = s.Players > 0 ? s.Players : s.Places.Count;
        g.PlayedAt = start;
        var old = g.Details;
        if (s.Finished is { } end) g.Minutes = Math.Round(Math.Max(0.5, (end - start).TotalMinutes), 2);
        else if (old.LastHandAt is { } last) g.Minutes = Math.Round(Math.Max(0.5, (last - start).TotalMinutes + 0.25), 2);
        var hero = s.HeroName;
        g.SetDetails(new PokerGameDetails
        {
            Game = s.Game,
            Contribution = s.Contribution,
            Fee = s.Fee,
            Bounty = s.Bounty,
            PrizePool = s.PrizePool,
            Hero = hero,
            Finished = s.Finished,
            Complete = s.IsComplete,
            EliminatedAtHand = s.EliminatedAtHand,
            File = s.SourceFile,
            ImportedAt = now,
            LastHandAt = old.LastHandAt,
            Players = s.Places.Select(p => new PokerGamePlayer
            {
                Name = p.Name, Country = p.Country, Place = p.Place, Prize = p.Prize, IsHero = p.Name == hero && p.Line == s.HeroPlace
            }).ToList()
        });
        g.UpdatedAt = now;
    }

    private static void CopyInto(PokerGame target, PokerGame from)
    {
        target.Source = from.Source;
        target.Site = from.Site;
        target.TournamentId = from.TournamentId;
        target.Currency = from.Currency;
        target.Format = from.Format;
        target.BuyInText = from.BuyInText;
        target.PrizeText = from.PrizeText;
        target.Multiplier = from.Multiplier;
        target.Position = from.Position;
        target.Players = from.Players;
        target.PlayedAt = from.PlayedAt;
        target.Minutes = from.Minutes;
        target.Hands = from.Hands;
        target.DetailsJson = from.DetailsJson;
    }

    public static byte[] Compress(string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        using var output = new MemoryStream();
        using (var brotli = new BrotliStream(output, CompressionLevel.Optimal, leaveOpen: true)) brotli.Write(bytes);
        return output.ToArray();
    }

    public static string Decompress(byte[] data)
    {
        if (data.Length == 0) return "";
        using var input = new MemoryStream(data);
        using var brotli = new BrotliStream(input, CompressionMode.Decompress);
        using var reader = new StreamReader(brotli, Encoding.UTF8);
        return reader.ReadToEnd();
    }
}
