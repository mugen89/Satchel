#if DEBUG
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.EntityFrameworkCore;
using Satchel.Behaviors;
using Satchel.Controls;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels;
using Satchel.ViewModels.Dialogs;
using Satchel.Views;
using Satchel.Views.Pages;

namespace Satchel;

internal static partial class DebugAutomation
{
    private static async Task V1515TestAsync(MainWindow window, MainWindowViewModel vm, string dir)
    {
        _fails = 0;
        var log = new StringBuilder();
        Directory.CreateDirectory(dir);
        window.WindowState = WindowState.Normal;
        window.Width = 1500;
        window.Height = 980;
        await Task.Delay(600);
        var settings = Svc<SettingsService>().Current;
        settings.OnlineFeatures = false;
        settings.HiddenTabs = "";
        settings.AutoLockMinutes = 0;
        settings.LockOnSessionLock = false;
        settings.LockOnMinimize = false;
        settings.ConfirmDeletes = true;
        settings.MusicShuffle = false;
        settings.MusicRepeat = "all";
        await Task.Delay(300);
        await Svc<DataStore>().WaitIdleAsync();
        UiCommands.LinkCatcher = _ => { };
        SimMouse.Prepare(window);
        using var fake = FakePlayer1515();
        try
        {
            foreach (var (name, part) in new (string, Func<Task>)[]
                     {
                         ("Names", () => { Names1515(log); return Task.CompletedTask; }),
                         ("Queue", () => Queue1515Async(log)),
                         ("Library", () => Library1515Async(log)),
                         ("Page", () => Page1515Async(window, vm, dir, log)),
                         ("Tags", () => Tags1515Async(window, vm, dir, log)),
                         ("Clicks", () => Clicks1515Async(window, vm, dir, log)),
                         ("Player", () => Player1515Async(window, vm, dir, log)),
                         ("Asking in Music", () => AskMusic1515Async(window, vm, dir, log)),
                         ("Asking in Videos", () => AskVideos1515Async(window, vm, dir, log)),
                         ("Privacy and locking", () => Privacy1515Async(window, vm, dir, log)),
                         ("Thousands of songs", () => Big1515Async(window, vm, dir, log)),
                     })
            {
                if (Environment.GetCommandLineArgs().SkipWhile(a => a != "--debug-v1515-only").Skip(1).FirstOrDefault() is { } only
                    && !only.Split(',').Any(o => name.Contains(o.Trim(), StringComparison.OrdinalIgnoreCase))) continue;
                log.AppendLine($"== {name} ==");
                try { await part(); }
                catch (Exception ex) { Check(log, false, $"{name} threw: {ex}"); }
                foreach (var open in Svc<DialogService>().Dialogs.ToList()) open.Cancel();
                Svc<MusicService>().Stop();
                await Task.Delay(400);
                File.WriteAllText(Path.Combine(dir, "v1515.txt"), log.ToString());
            }
        }
        finally
        {
            UiCommands.LinkCatcher = null;
        }
        log.AppendLine(_fails == 0 ? "ALL PASSED" : $"{_fails} FAILED");
        File.WriteAllText(Path.Combine(dir, "v1515.txt"), log.ToString());
    }

    private static async Task Clear1515Async()
    {
        Svc<MusicService>().Stop();
        await Svc<DataStore>().RunAsync(db =>
        {
            db.MusicTracks.IgnoreQueryFilters().ExecuteDelete();
            db.MusicPlaylists.IgnoreQueryFilters().ExecuteDelete();
        });
    }

    /// <summary>A fresh made-up library, and the Music page on it.</summary>
    private static async Task<(Library1515 Lib, MusicViewModel Page)> Fresh1515Async(MainWindowViewModel vm, object? parameter = null)
    {
        vm.Shell!.NavigateTo("Dashboard");
        await Task.Delay(300);
        await vm.Shell.ForgetPageAsync("Music");
        await Clear1515Async();
        var lib = await Seed1515Async();
        Svc<SettingsService>().Current.MusicLastView = "";
        var page = await Music1515Async(vm, parameter);
        page.ClearAllFiltersCommand.Execute(null);
        page.SetLayoutCommand.Execute("list");
        page.GroupBy = "none";
        await Task.Delay(150);
        return (lib, page);
    }

    private static List<MusicTrack> Db1515() => Svc<DataStore>().Run(db => db.MusicTracks.IgnoreQueryFilters().ToList());
    private static string Of1515(int playlistId) => string.Join(",", Db1515().Where(t => t.PlaylistId == playlistId).OrderBy(t => t.SortOrder).Select(t => int.Parse(t.YoutubeId[^4..])));
    private static string Shown1515(MusicViewModel page) => string.Join(",", page.Songs.Select(r => int.Parse(r.Track.YoutubeId[^4..])));
    private static ToastViewModel? UndoToast1515() => Svc<ToastService>().Toasts.LastOrDefault(t => t.ActionText == "Undo" && !t.IsClosing);

    private static async Task Undo1515(MusicViewModel page)
    {
        // what's to be undone says so a moment after it's in the database
        await Task.Delay(350);
        await Until(() => UndoToast1515() != null, 20);
        UndoToast1515()?.ActCommand.Execute(null);
        await Task.Delay(700);
        _ = page;
    }

    // ===== names =====

    private static void Names1515(StringBuilder log)
    {
        void Tidy(string title, string artist, string wantTitle, string wantArtist)
        {
            var (t, a) = MusicNames.Tidy(title, artist);
            Check(log, t == wantTitle && a == wantArtist, $"tidy: “{title}” by {artist} → “{t}” by {a}" + (t == wantTitle && a == wantArtist ? "" : $" (wanted “{wantTitle}” by {wantArtist})"));
        }
        Tidy("Nightjar - Slow Lanterns (Official Video) [4K]", "Nightjar", "Slow Lanterns", "Nightjar");
        Tidy("🌙💿 Harbour Fog | Smoky Late Night Jazz | 4K", "Quiet Harbour Radio", "Harbour Fog", "Quiet Harbour Radio");
        Tidy("Slow Lanterns - Nightjar", "NightjarVEVO", "Slow Lanterns", "Nightjar");
        Tidy("Copper Kettle", "Morning Table - Topic", "Copper Kettle", "Morning Table");
        Tidy("The Paper Boats — Kite Weather (feat. Ada Reed) (Lyric Video)", "The Paper Boats", "Kite Weather (feat. Ada Reed)", "The Paper Boats");
        Tidy("Moss Garden (Ambient Mix)", "Rainroom", "Moss Garden (Ambient Mix)", "Rainroom");
        Tidy("Undertow (Live at the Pier, 2019)", "Saltmarsh", "Undertow (Live at the Pier, 2019)", "Saltmarsh");
        Tidy("Ночна река - Тих дъжд (Official Audio)", "Ночна река", "Тих дъжд", "Ночна река");
        Tidy("\"Ferry Lights\" Official Music Video", "Low Tide Trio Official", "Ferry Lights", "Low Tide Trio");
        Tidy("[HD]", "X", "[HD]", "X");

        Check(log, MusicTrack.JoinTags(["#Night", " night ", "jazz,", "", "late  night"]) == "Night, jazz, late night", $"tags are kept once each, without # ({MusicTrack.JoinTags(["#Night", " night ", "jazz,", "", "late  night"])})");
        Check(log, MusicService.LengthText(6300) == "1 h 45 min" && MusicService.LengthText(5400) == "1 h 30 min" && MusicService.LengthText(3600) == "1 h" && MusicService.LengthText(2520) == "42 min"
                   && MusicService.LengthText(0) == "" && MusicService.LengthText(20) == "20 s",
            $"lengths: 1:45:00 is {MusicService.LengthText(6300)} (it said “2 h 45 min”)");
        var p = new MusicPlaylist();
        Check(log, p.SetLeftOut(["bb", "aa"], true) && p.LeftOut == "aa,bb" && !p.SetLeftOut(["aa"], true) && p.SetLeftOut(["aa"], false) && p.LeftOut == "bb", "what a refresh leaves out");
        var t1 = new MusicTrack { Title = "On YouTube", Artist = "Channel" };
        Check(log, t1 is { DisplayTitle: "On YouTube", DisplayArtist: "Channel", IsRenamed: false }, "no name of your own: YouTube's");
        t1.CustomTitle = "Mine";
        t1.CustomArtist = "Them";
        Check(log, t1 is { DisplayTitle: "Mine", DisplayArtist: "Them", IsRenamed: true } && t1.TitleTip.Contains("On YouTube: On YouTube"), "your own name wins; YouTube's is in the tooltip");
    }

    // ===== the queue =====

    private static string Q1515(MusicService m) => string.Join(",", m.Queue.Select(t => t.Title));

    private static async Task Queue1515Async(StringBuilder log)
    {
        var m = Svc<MusicService>();
        var settings = Svc<SettingsService>().Current;
        var toasts = Svc<ToastService>();
        var list = "ABCDE".Select(c => new MusicTrack { YoutubeId = $"queue151500{c}", Title = c.ToString(), Duration = 100 }).ToList();
        m.Shuffle = false;
        m.RepeatMode = "all";
        m.PlayList(list, list[1], "Made-up");
        Check(log, Q1515(m) == "A,B,C,D,E" && m.Title == "B" && m.IsPlaying && m.QueueCount == 5 && !m.Queue.Any(list.Contains), "a list plays from the song clicked; the queue holds copies of its own");
        Check(log, m.UpNext.Count == 3 && m.UpNext[0].Title == "C" && m.UpNextText.StartsWith("3 after this song", StringComparison.Ordinal), $"up next: {string.Join(",", m.UpNext.Select(t => t.Title))} ({m.UpNextText})");
        m.PlayNext([list[4], list[4]]);
        Check(log, Q1515(m) == "A,B,E,E,C,D,E" && m.Queue.Distinct().Count() == 7, $"the same song next, twice: {Q1515(m)} (each entry its own)");
        m.JumpToCommand.Execute(m.Queue[6]);
        Check(log, m.Title == "E" && ReferenceEquals(m.Current, m.Queue[6]) && m.UpNext.Count == 0, "jumping to the last E is that one, not the first");
        m.RemoveFromQueueCommand.Execute(m.Queue[2]);
        Check(log, Q1515(m) == "A,B,E,C,D,E" && ReferenceEquals(m.Current, m.Queue[5]), $"one of them taken out: {Q1515(m)}");
        m.JumpToCommand.Execute(m.Queue[1]);
        m.AddToQueue([list[0]]);
        Check(log, Q1515(m) == "A,B,E,C,D,E,A", $"added at the end: {Q1515(m)}");
        m.Shuffle = true;
        Check(log, m.Queue[0].Title == "B" && m.Queue.Count == 7 && ReferenceEquals(m.Current, m.Queue[0]), $"shuffle: the one playing first ({Q1515(m)})");
        m.Shuffle = false;
        Check(log, Q1515(m) == "A,B,E,C,D,E,A" && ReferenceEquals(m.Current, m.Queue[1]), $"shuffle off: the order it was put in, with what was added ({Q1515(m)})");
        var moved = m.Queue.ToList();
        (moved[0], moved[6]) = (moved[6], moved[0]);
        m.SetQueueOrder(moved);
        m.Shuffle = true;
        m.Shuffle = false;
        Check(log, m.Queue.SequenceEqual(moved), "an order of your own (dragged) is what shuffle off goes back to");

        // the end of a shuffled queue: another order, not starting with the song just heard
        m.PlayList(list, list[0], "Made-up");
        m.Shuffle = true;
        bool repeated = false;
        for (int round = 0; round < 60; round++)
        {
            m.JumpToCommand.Execute(m.Queue[^1]);
            var last = m.Current;
            Invoke1515(m, "OnState", 0, 100.0, 100.0);
            if (ReferenceEquals(m.Current, last)) repeated = true;
        }
        Check(log, !repeated && m.Queue.Count == 5, "the end of a shuffled queue never plays the last song again at once (60 rounds)");
        m.Shuffle = false;

        // repeat one: again — but a song that can't be played isn't repeated
        m.PlayList(list, list[0], "Made-up");
        m.RepeatMode = "one";
        Invoke1515(m, "OnState", 0, 100.0, 100.0);
        Check(log, m.Title == "A", "repeat one: the song again");
        Invoke1515(m, "OnError", 150);
        Check(log, m.Title == "B" && m.Queue[0].CannotEmbed, $"a song that can't be played goes on to the next, with repeat one too ({m.Title})");
        // everything fails: it stops instead of going round and round
        for (int i = 0; i < 4; i++) Invoke1515(m, "OnError", 100);
        Check(log, !m.IsPlaying, "five songs failing in a row: it stops");
        m.RepeatMode = "off";
        m.PlayList(list, list[4], "Made-up");
        Invoke1515(m, "OnState", 1, 5.0, 100.0);
        Invoke1515(m, "OnState", 0, 100.0, 100.0);
        Check(log, !m.IsPlaying && m.Title == "E" && m.HasTrack, "repeat off: it stops after the last song");
        m.NextCommand.Execute(null);
        Check(log, m.Title == "A", "Next there starts from the top");
        m.RepeatMode = "all";

        // taking out the one playing
        m.PlayList(list, list[2], "Made-up");
        m.RemoveFromQueue([m.Queue[2], m.Queue[3]]);
        Check(log, Q1515(m) == "A,B,E" && m.Title == "E" && m.IsPlaying, $"the one playing (and the next) taken out: on to {m.Title}");
        m.PlayPause();
        m.RemoveFromQueue([m.Queue[2]]);
        Check(log, Q1515(m) == "A,B" && m.Title == "A" && !m.IsPlaying, $"paused and taken out: {m.Title}, still paused");
        m.JumpToCommand.Execute(m.Queue[0]);
        m.ClearUpNextCommand.Execute(null);
        Check(log, Q1515(m) == "A" && m.UpNext.Count == 0 && m.UpNextText == "Nothing after this song", $"up next cleared ({m.UpNextText})");
        m.RemoveFromQueue([m.Queue[0]]);
        Check(log, !m.HasTrack && m.QueueCount == 0, "the last one taken out: nothing plays");

        // volume
        m.Volume = 55;
        Check(log, m is { VolumeText: "55", HeardVolume: 55, IsMuted: false } && settings.MusicVolume == 55, "volume 55");
        m.ToggleMuteCommand.Execute(null);
        Check(log, m is { IsMuted: true, HeardVolume: 0, VolumeText: "Muted", Volume: 55 } && m.VolumeGlyph == "", "muted: nothing heard, the volume kept");
        m.ToggleMuteCommand.Execute(null);
        Check(log, m is { IsMuted: false, HeardVolume: 55 }, "and back");
        m.ToggleMuteCommand.Execute(null);
        m.Volume = 30;
        Check(log, m is { IsMuted: false, HeardVolume: 30 }, "moving the volume while muted: heard again");
        m.Volume = 0;
        m.ToggleMuteCommand.Execute(null);
        Check(log, m.HeardVolume == 40, $"the speaker at volume 0 turns it up ({m.HeardVolume})");
        m.Volume = 70;
        Invoke1515(m, "OnPlayerVolume", 35.0, false);
        Check(log, m is { Volume: 35, IsMuted: false }, "changed in YouTube's own controls: the sliders follow");
        Invoke1515(m, "OnPlayerVolume", 35.0, true);
        Check(log, m is { Volume: 35, IsMuted: true }, "muted there: shown as muted");
        m.IsMuted = false;
        m.Volume = 70;

        // speed
        m.SetSpeedCommand.Execute(1.25);
        Check(log, m is { Speed: 1.25, SpeedText: "1.25×" } && settings.MusicSpeed == 1.25, $"speed {m.SpeedText}");
        m.SetSpeedCommand.Execute("1");

        // sleep timer
        m.PlayList(list, list[0], "Made-up");
        m.SleepMode = "song";
        Check(log, m.IsSleeping && m.SleepText == "Stops after this song", m.SleepText);
        Invoke1515(m, "OnState", 0, 100.0, 100.0);
        Check(log, !m.IsPlaying && m.Title == "A" && !m.IsSleeping, "sleep timer: stopped at the end of the song");
        m.PlayList(list, list[0], "Made-up");
        m.SleepMode = "30";
        Check(log, m.SleepText is "Stops in 30 min", m.SleepText);
        var at = typeof(MusicService).GetField("_sleepAt", Hidden1515)!;
        at.SetValue(m, (DateTime?)DateTime.Now.AddSeconds(5));
        Invoke1515(m, "OnSleepTick");
        double fade = (double)typeof(MusicService).GetField("_fade", Hidden1515)!.GetValue(m)!;
        Check(log, m.IsPlaying && fade is > 0.3 and < 0.7 && m.Volume == 70, $"the last seconds get quieter ({fade:0.00}), the volume itself stays {m.Volume}");
        at.SetValue(m, (DateTime?)DateTime.Now.AddSeconds(-1));
        Invoke1515(m, "OnSleepTick");
        fade = (double)typeof(MusicService).GetField("_fade", Hidden1515)!.GetValue(m)!;
        Check(log, !m.IsPlaying && !m.IsSleeping && fade == 1 && toasts.Toasts.Any(t => t.Message.StartsWith("Sleep timer", StringComparison.Ordinal)), "then it pauses, and the volume is back for the next time");

        // what's played is counted without writing over what was changed meanwhile
        await Clear1515Async();
        var store = Svc<DataStore>();
        var a = new MusicPlaylist { Name = "One" };
        var b = new MusicPlaylist { Name = "Two" };
        await store.AddRangeAsync(new[] { a, b });
        var song = new MusicTrack { YoutubeId = "stale151501", Title = "As it was", PlaylistId = a.Id, PlayCount = 4, Thumbnail = Cover1515(3) };
        await store.AddAsync(song);
        var (_, tracks) = await m.LoadLibraryAsync();
        m.PlayList(tracks, tracks[0], "One");
        await m.EditSongsAsync([new SongEdit("stale151501", "My name for it", "Someone", "late, quiet")]);
        Check(log, m.Title == "My name for it" && m.Artist == "Someone" && m.CurrentTags.Count == 2, $"renamed while it plays: the player says “{m.Title}”");
        await m.MoveAsync([song.Id], b.Id);
        Invoke1515(m, "OnState", 0, 10.0, 10.0);
        Invoke1515(m, "OnState", 1, 1.0, 222.0);
        Invoke1515(m, "OnTime", 3.0, 222.0);
        await Task.Delay(500);
        await store.WaitIdleAsync();
        var row = Db1515().Single();
        Check(log, row is { CustomTitle: "My name for it", Tags: "late, quiet", PlayCount: 5, Duration: 222, Title: "As it was" } && row.PlaylistId == b.Id && row.Thumbnail is { Length: > 100 } && row.LastPlayedAt != null,
            $"played and measured after it was renamed, tagged and moved: all of that stays ({row.DisplayTitle}, {row.Tags}, {row.PlayCount} plays, {row.Duration} s, in {(row.PlaylistId == b.Id ? "Two" : "One")})");
        m.Stop();
        await Clear1515Async();
    }

    // ===== moving and copying =====

    private static async Task Library1515Async(StringBuilder log)
    {
        var m = Svc<MusicService>();
        await Clear1515Async();
        var lib = await Seed1515Async();
        var (drive, focus, rain) = (lib.Drive, lib.Focus, lib.Rain);
        string Before() => $"{Of1515(drive.Id)} | {Of1515(focus.Id)} | {Of1515(rain.Id)}";
        var start = Before();
        Check(log, start == "0,1,7,6,9 | 3,8,10,1 | 5,2,4,11", $"to begin with: {start}");
        int Id(MusicPlaylist p, int song) => Db1515().Single(t => t.PlaylistId == p.Id && t.YoutubeId == Id1515(song)).Id;
        string Full() => string.Join("\n", Db1515().OrderBy(t => t.Id).Select(t => $"{t.Id} {t.PlaylistId} {t.YoutubeId} {t.Title} {t.Tags} {t.SortOrder} {t.PlayCount} {t.LastPlayedAt:O} {t.Thumbnail?.Length}"));
        var whole = Full();

        // full move
        var change = await m.MoveAsync([Id(drive, 9), Id(drive, 0)], rain.Id);
        Check(log, Before() == "1,7,6 | 3,8,10,1 | 5,2,4,11,9,0" && change.Songs == 2 && change.Already == 0, $"moved: {Before()}");
        var moved = Db1515().Single(t => t.YoutubeId == Id1515(0));
        Check(log, moved is { PlayCount: 7, Tags: "night, vocal" } && moved.Thumbnail?.Length == Cover1515(0).Length, "with its plays, its tags and its picture");
        await m.UndoAsync(change);
        Check(log, Full() == whole, "undone: every row as it was");

        // to a playlist that has it: taken out, its plays added there
        change = await m.MoveAsync([Id(drive, 1)], focus.Id);
        var kept = Db1515().Single(t => t.YoutubeId == Id1515(1));
        Check(log, Before() == "0,7,6,9 | 3,8,10,1 | 5,2,4,11" && change.Already == 1 && kept.PlayCount == 4 && kept.PlaylistId == focus.Id, $"moved to where it was already: once there, 3 + 1 = {kept.PlayCount} plays");
        await m.UndoAsync(change);
        Check(log, Full() == whole, "undone: both copies, each with its own plays");

        // a song from all its playlists into a third
        change = await m.MoveAsync([Id(drive, 1), Id(focus, 1)], rain.Id);
        var one = Db1515().Where(t => t.YoutubeId == Id1515(1)).ToList();
        Check(log, Before() == "0,7,6,9 | 3,8,10 | 5,2,4,11,1" && one.Count == 1 && one[0].PlayCount == 4 && change.Songs == 1, $"out of both its playlists into a third: {Before()}");
        Check(log, change.LeftOut.Count == 1 && Svc<DataStore>().Run(db => db.MusicPlaylists.First(p => p.Id == focus.Id)).LeftOutIds.SequenceEqual([Id1515(1)]),
            "the playlist from YouTube remembers it left (a refresh won't bring it back)");
        await m.UndoAsync(change);
        Check(log, Full() == whole && Svc<DataStore>().Run(db => db.MusicPlaylists.First(p => p.Id == focus.Id)).LeftOut == "", "undone, that too");

        // copy
        change = await m.CopyAsync([Id(drive, 0), Id(drive, 1), Id(drive, 7)], focus.Id);
        var copy = Db1515().Single(t => t.PlaylistId == focus.Id && t.YoutubeId == Id1515(0));
        Check(log, Before() == "0,1,7,6,9 | 3,8,10,1,0,7 | 5,2,4,11" && change.Songs == 2 && change.Already == 1, $"copied (one was there): {Before()}");
        Check(log, copy is { PlayCount: 0, LastPlayedAt: null, Tags: "night, vocal", IsPrivate: false } && copy.Thumbnail?.Length == Cover1515(0).Length && copy.Duration == 252, "the copy: its tags, picture and length, no plays of its own");
        await m.UndoAsync(change);
        Check(log, Full() == whole, "undone");

        // the same song has the same name and tags everywhere
        await m.EditSongsAsync([new SongEdit(Id1515(1), "Harbour Fog", null, "night, jazz, fog")]);
        Check(log, Db1515().Where(t => t.YoutubeId == Id1515(1)).All(t => t is { CustomTitle: "Harbour Fog", CustomArtist: "", Tags: "night, jazz, fog" }) && Db1515().Count(t => t.CustomTitle.Length > 0) == 2,
            "a name and tags go on every copy of the song, and on no other");
        // a song brought in again comes with them
        var fresh = new MusicTrack { YoutubeId = Id1515(1), Title = "Harbour Fog | Smoky Late Night Jazz" };
        await m.AddTracksAsync([fresh], rain);
        var added = Db1515().Single(t => t.PlaylistId == rain.Id && t.YoutubeId == Id1515(1));
        Check(log, added is { CustomTitle: "Harbour Fog", Tags: "night, jazz, fog", Duration: 4210, SortOrder: 4 } && added.Thumbnail != null, "added again elsewhere: it comes with its name, tags, length and picture, at the end");
        // as 1.5.14 left it: the new columns empty
        await Svc<DataStore>().RunAsync(db => db.Database.ExecuteSqlRaw("UPDATE MusicTracks SET CustomTitle = '', CustomArtist = '', Tags = ''; UPDATE MusicPlaylists SET LeftOut = ''"));
        var (_, old) = await m.LoadLibraryAsync();
        Check(log, old.Count == 14 && old.All(t => t is { CustomTitle: "", CustomArtist: "", Tags: "" } && t.DisplayTitle == t.Title), "tracks from before (the new columns empty) read as they were");
        await m.RemoveAsync([added.Id]);

        // taking out, and deleting a playlist
        whole = Full();
        change = await m.RemoveAsync([Id(focus, 3), Id(focus, 8), Id(drive, 6)]);
        Check(log, Before() == "0,1,7,9 | 10,1 | 5,2,4,11" && change.Songs == 3, $"taken out: {Before()}");
        Check(log, Svc<DataStore>().Run(db => db.MusicPlaylists.First(p => p.Id == focus.Id)).LeftOutIds.Count == 2 && Svc<DataStore>().Run(db => db.MusicPlaylists.First(p => p.Id == drive.Id)).LeftOut == "",
            "remembered only where a refresh could bring them back");
        await m.UndoAsync(change);
        Check(log, Full() == whole, "undone");
        change = await m.DeletePlaylistAsync(rain);
        Check(log, Svc<DataStore>().Run(db => db.MusicPlaylists.Count()) == 2 && Of1515(rain.Id) == "", "a playlist deleted with its tracks");
        await m.UndoAsync(change);
        Check(log, Full() == whole && Svc<DataStore>().Run(db => db.MusicPlaylists.First(p => p.Id == rain.Id)) is { Name: "Rainy café", Color: "sky" }, "undone: the playlist and its tracks");
        await Clear1515Async();
    }

    // ===== the page: every track, filters, sorting, groups, tiles =====

    private static async Task Page1515Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        var (lib, page) = await Fresh1515Async(vm);
        Check(log, page is { IsPlaylist: true } && page.Selected?.Name == "Night drive" && Shown1515(page) == "0,1,7,6,9" && page.HeaderInfo == "5 tracks · 1 h 29 min", $"a playlist: {Shown1515(page)} ({page.HeaderInfo})");
        page.OpenAllCommand.Execute(null);
        await Task.Delay(400);
        Check(log, page is { IsAll: true, IsAllOpen: true } && page.Songs.Count() == 12 && page.HeaderInfo.StartsWith("12 songs", StringComparison.Ordinal) && page.AllCountText == "12", $"All tracks: each song once ({page.HeaderInfo})");
        var both = Row1515(page, "Harbour Fog");
        Check(log, both.Lists.Select(l => l.Name).SequenceEqual(["Night drive", "Focus"]) && both.Copies.Count == 2 && both.Plays == 4, $"a song in two playlists: {both.ListsTip}, {both.Plays} plays together");
        var view = FindVisuals<MusicView>(window).First();
        var boxes = FindVisuals<ComboBox>(view).Where(b => b.IsVisible).ToDictionary(b => b.ToolTip as string ?? "");
        Check(log, boxes["Sort"].SelectedIndex == 0 && (boxes["Sort"].SelectedItem as Choice<string>)?.Label == "By playlist" && boxes["Groups"].SelectedIndex == 0, "the boxes show what's chosen (Sort: By playlist)");
        page.OpenPlaylistCommand.Execute(lib.Focus.Id == page.Playlists[1].Id ? page.Playlists[1] : null);
        await Task.Delay(200);
        Check(log, (boxes["Sort"].SelectedItem as Choice<string>)?.Label == "Your order" && page.CanReorder && page.CanRefreshFromSource, "a playlist: Your order");
        page.OpenAllCommand.Execute(null);
        await Task.Delay(200);
        Check(log, (boxes["Sort"].SelectedItem as Choice<string>)?.Label == "By playlist", "and back: By playlist");

        // sorting
        page.SortBy = "title";
        Check(log, Shown1515(page).StartsWith("3,9,1", StringComparison.Ordinal), $"by title: {Shown1515(page)}");
        page.SortBy = "longest";
        Check(log, Shown1515(page).StartsWith("5,1,8,4", StringComparison.Ordinal), $"longest first: {Shown1515(page)}");
        page.SortBy = "plays";
        Check(log, Shown1515(page).StartsWith("3,0,8", StringComparison.Ordinal), $"most played: {Shown1515(page)}");
        page.SortBy = "newest";
        Check(log, Shown1515(page).StartsWith("11,10,9", StringComparison.Ordinal), $"newest first: {Shown1515(page)}");
        page.SortBy = "artist";
        Check(log, page.Songs.First().Track.DisplayArtist == "Low Tide Trio", $"by artist: {page.Songs.First().Track.DisplayArtist}…");
        page.SortBy = "playlist";
        Check(log, Shown1515(page) == "0,1,7,6,9,3,8,10,5,2,4,11", $"by playlist: {Shown1515(page)}");

        // filters
        page.ShowFilters = true;
        await Task.Delay(300);
        boxes = FindVisuals<ComboBox>(view).Where(b => b.IsVisible).ToDictionary(b => b.ToolTip as string ?? "");
        Check(log, boxes.ContainsKey("Playlist") && boxes.ContainsKey("Artist") && boxes.ContainsKey("Length") && boxes.ContainsKey("Plays") && boxes.ContainsKey("More") && boxes.Values.All(b => b.SelectedIndex >= 0),
            "the row of filters: playlist, artist, length, plays, more — none of them empty");
        boxes["Playlist"].SelectedValue = page.Playlists[1].Id;
        Check(log, Shown1515(page) == "1,3,8,10" && page.HeaderInfo.StartsWith("4 of 12", StringComparison.Ordinal) && page.FiltersText == "Filters · 1" && Row1515(page, "Harbour Fog").Track.PlaylistId == page.Playlists[1].Id,
            $"only Focus's: {Shown1515(page)} ({page.HeaderInfo})");
        page.PlaylistFilter = 0;
        page.ArtistFilter = "Nightjar";
        Check(log, Shown1515(page) == "0,7", $"one artist: {Shown1515(page)}");
        page.ArtistFilter = "";
        page.LengthFilter = "60-";
        Check(log, Shown1515(page) == "1,5", $"over an hour: {Shown1515(page)}");
        page.LengthFilter = "0-4";
        Check(log, Shown1515(page) == "6,3,2,11", $"under 4 minutes: {Shown1515(page)}");
        page.LengthFilter = "";
        page.PlayedFilter = "never";
        Check(log, Shown1515(page) == "6,10,2,11", $"never played: {Shown1515(page)}");
        page.PlayedFilter = "rested";
        Check(log, Shown1515(page).Contains('1') && page.Songs.All(r => r.LastPlayed == null || r.LastPlayed < DateTime.Now.AddMonths(-3)), $"not played for 3 months: {Shown1515(page)}");
        page.PlayedFilter = "often";
        Check(log, Shown1515(page) == "0,3,8", $"5 times or more: {Shown1515(page)}");
        page.PlayedFilter = "";
        page.MoreFilter = "several";
        Check(log, Shown1515(page) == "1", $"in several playlists: {Shown1515(page)}");
        page.MoreFilter = "blocked";
        Check(log, Shown1515(page) == "6", $"can't be played here: {Shown1515(page)}");
        page.MoreFilter = "";
        page.Search = "rain";
        await Task.Delay(50);
        Check(log, Shown1515(page) == "8,5,2,4,11", $"search “rain”: titles, artists, tags and the playlist's name ({Shown1515(page)})");
        page.Search = "nothing like this";
        Check(log, page.IsNothingFound && !page.IsEmpty && page.Songs.Count() == 0, "nothing found says so");
        page.ClearAllFiltersCommand.Execute(null);
        Check(log, !page.IsFiltered && page.Songs.Count() == 12 && page.Search == "", "Clear filters");

        // tags
        Check(log, string.Join(" ", page.Tags.Select(t => t.Label + t.CountText)) == "#ambient2 #calm2 #jazz3 #night3 #rain2 #vocal3 No tags2", $"the tags, with their counts: {string.Join(" ", page.Tags.Select(t => t.Label + t.CountText))}");
        MusicTag Tag(string n) => page.Tags.First(t => t.Name == n);
        page.ToggleTagCommand.Execute(Tag("night"));
        Check(log, Shown1515(page) == "0,1,7" && page.SideTags.First(t => t.Name == "night").IsSelected && !page.IsAllOpen, $"#night: {Shown1515(page)} (marked in the side panel too)");
        page.ToggleTagCommand.Execute(Tag("jazz"));
        Check(log, Shown1515(page) == "0,1,7,9,4" && page.ShowTagsMode && !page.TagsAll, $"#night or #jazz: {Shown1515(page)}");
        page.ToggleTagsModeCommand.Execute(null);
        Check(log, Shown1515(page) == "1", $"#night and #jazz: {Shown1515(page)}");
        page.TagsAll = false;
        page.ToggleTagCommand.Execute(page.Tags.First(t => t.IsNone));
        Check(log, Shown1515(page) == "6,10", $"no tags: {Shown1515(page)}");
        page.OpenTagCommand.Execute(page.SideTags.First(t => t.Name == "rain"));
        Check(log, Shown1515(page) == "5,2" && page.IsAll && page.SideTags.Single(t => t.IsSelected).Name == "rain", $"a tag in the side panel: {Shown1515(page)}");
        page.OpenAllCommand.Execute(null);
        Check(log, page.Songs.Count() == 12 && page.IsAllOpen && !page.IsFiltered, "All tracks again: everything");

        // groups
        page.GroupBy = "playlist";
        await Task.Delay(200);
        var groups = page.Rows.OfType<MusicGroup>().ToList();
        Check(log, string.Join(" ", groups.Select(g => $"{g.Title}:{g.Info.Split(' ')[0]}")) == "Night drive:5 Focus:4 Rainy café:4" && page.Songs.Count() == 13, $"in groups by playlist: {string.Join(", ", groups.Select(g => g.Title + " " + g.Info))}");
        page.ToggleGroupCommand.Execute(groups[0]);
        Check(log, page.Songs.Count() == 8 && page.Rows.OfType<MusicGroup>().First().IsFolded, "a group folds");
        page.GroupBy = "tag";
        Check(log, page.Rows.OfType<MusicGroup>().Any(g => g.Title == "#jazz" && g.Info.StartsWith('3')) && page.Rows.OfType<MusicGroup>().Last().Title == "No tags", "by tag: a song with two tags under both");
        var twice = page.Songs.Where(r => r.Track.Title.Contains("Harbour Fog", StringComparison.Ordinal)).ToList();
        page.ToggleSelectCommand.Execute(twice[0]);
        Check(log, twice.Count == 2 && twice.All(r => r.IsSelected) && page.SelectedCount == 1, $"listed twice, chosen as one song ({page.SelectedCount})");
        page.SelectAll();
        Check(log, page.SelectedCount == 12, $"all of them: {page.SelectedCount} songs");
        page.ClearSelectionCommand.Execute(null);
        page.GroupBy = "artist";
        Check(log, page.Rows.OfType<MusicGroup>().First().Title == "Low Tide Trio", "by artist");
        page.GroupBy = "length";
        Check(log, page.Rows.OfType<MusicGroup>().Last().Title == "Over an hour", "by length");
        page.GroupBy = "none";

        // rows and tiles
        await Task.Delay(400);
        var panel = FindVisuals<TilePanel>(view).First();
        Check(log, panel.Columns == 1 && panel.Realized.Last >= 8, $"rows: one column, {panel.Realized.Last + 1} of them made");
        page.SetLayoutCommand.Execute("tiles");
        await Task.Delay(400);
        int medium = panel.Columns;
        Check(log, page is { IsTiles: true, TileSize: "M" } && medium is >= 3 and <= 5 && panel.TileWidth >= 190 && FindVisuals<MusicCover>(panel).Count(c => c.IsVisible && c.HasPicture) >= 8, $"tiles: {medium} columns of {panel.TileWidth:0} px, with their pictures");
        page.SetTileSizeCommand.Execute("S");
        await Task.Delay(300);
        int small = panel.Columns;
        page.SetTileSizeCommand.Execute("L");
        await Task.Delay(300);
        Check(log, small > medium && panel.Columns < medium && settings is { MusicLayout: "tiles", MusicTileSize: "L" }, $"small: {small} columns, large: {panel.Columns}");
        var tile = FindVisuals<MusicCover>(panel).First(c => c.IsVisible);
        Check(log, Math.Abs(tile.ActualHeight - tile.ActualWidth * 9 / 16) < 1.5, $"a tile's picture keeps its shape ({tile.ActualWidth:0}×{tile.ActualHeight:0})");
        page.SetTileSizeCommand.Execute("M");

        // it comes back where it was
        vm.Shell!.NavigateTo("Dashboard");
        await Task.Delay(300);
        await vm.Shell.ForgetPageAsync("Music");
        page = await Music1515Async(vm);
        Check(log, page is { IsAll: true, IsTiles: true }, "opened again: All tracks, as tiles");
        page.SetLayoutCommand.Execute("list");
        // a song from search
        var song = Db1515().First(t => t.PlaylistId == lib.Rain.Id && t.YoutubeId == Id1515(4));
        page = await Music1515Async(vm, new ItemRef(lib.Rain.Id, song.Id));
        Check(log, page.Selected?.Id == lib.Rain.Id && Svc<MusicService>().Current?.Id == song.Id, "a song from search opens its playlist and plays it");
        var results = SearchService.Filter(await Svc<SearchService>().BuildIndexAsync(), "harbour");
        Check(log, results.Any(r => r.Kind == "Song"), "songs are found by search");
        page = await Music1515Async(vm, "all");
        Check(log, page.IsAll, "the palette's All tracks");
    }

    // ===== names and tags =====

    private static async Task Tags1515Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var m = Svc<MusicService>();
        var (lib, page) = await Fresh1515Async(vm, "all");
        page.PlayRowCommand.Execute(Row1515(page, "Harbour Fog"));
        var edit = page.EditCommand.ExecuteAsync(Row1515(page, "Harbour Fog"));
        var dialog = (await Dialog1411<MusicTrackDialogViewModel>())!;
        Check(log, dialog.OnYouTube.Contains("Smoky Late Night Jazz") && dialog.Playlists == "It's in Night drive and Focus — its name and tags are the same in each." && dialog.CanTidy && !dialog.IsChanged, dialog.Playlists);
        dialog.TidyCommand.Execute(null);
        Check(log, dialog is { Name: "Harbour Fog", Artist: "Quiet Harbour Radio", IsChanged: true, CanTidy: false }, $"Tidy up: “{dialog.Name}” by {dialog.Artist}");
        dialog.UseYouTubesCommand.Execute(null);
        Check(log, !dialog.IsChanged && dialog.Name.Contains('|'), "YouTube's name again");
        dialog.Name = "  Harbour Fog  ";
        dialog.ToggleTagCommand.Execute(dialog.Picks.First(p => p.Name == "calm"));
        dialog.Tags += ", #Late Night, night";
        Check(log, dialog.Picks.First(p => p.Name == "calm").IsOn && dialog.Picks.First(p => p.Name == "night").IsOn, "ticks and the box follow each other");
        dialog.SaveCommand.Execute(null);
        await edit;
        await Until(() => Row1515(page, "Harbour Fog").Track.CustomTitle == "Harbour Fog", 20);
        var rows = Db1515().Where(t => t.YoutubeId == Id1515(1)).ToList();
        Check(log, rows.Count == 2 && rows.All(t => t is { CustomTitle: "Harbour Fog", CustomArtist: "", Tags: "night, jazz, calm, Late Night" }), $"saved on both copies: {rows[0].CustomTitle} — {rows[0].Tags}");
        Check(log, m.Title == "Harbour Fog" && page.SideTags.Any(t => t.Name == "Late Night") && FindVisuals<TextBlock>(window).Any(t => t.IsVisible && t.Text == "Harbour Fog"), "the player, the side panel and the page follow at once");
        // YouTube's own name isn't a name of your own
        edit = page.EditCommand.ExecuteAsync(Row1515(page, "Harbour Fog"));
        dialog = (await Dialog1411<MusicTrackDialogViewModel>())!;
        dialog.UseYouTubesCommand.Execute(null);
        dialog.SaveCommand.Execute(null);
        await edit;
        await Task.Delay(200);
        Check(log, Db1515().Where(t => t.YoutubeId == Id1515(1)).All(t => t.CustomTitle == "") && Row1515(page, "Harbour Fog").Track is { IsRenamed: false }, "back to YouTube's name");

        // several at once
        foreach (var t in new[] { "Copper Kettle", "Small Hours", "Undertow" }) page.ToggleSelectCommand.Execute(Row1515(page, t));
        Check(log, page is { SelectedCount: 3, HasSelection: true } && page.SelectionText.StartsWith("3 selected", StringComparison.Ordinal) && page.MoveText == "Move 3 songs to", $"{page.SelectionText}; {page.MoveText}");
        edit = page.EditTagsCommand.ExecuteAsync(null);
        var several = (await Dialog1411<MusicTagsDialogViewModel>())!;
        var calm = several.Picks.First(p => p.Name == "calm");
        Check(log, several.Heading == "Tags for 3 songs" && calm is { IsSome: true, Note: "1 of 3" }, $"{several.Heading}: #calm is on {calm.Note}");
        several.ToggleTagCommand.Execute(calm);
        several.NewTags = "#tea, quiet";
        several.SaveCommand.Execute(null);
        await edit;
        await Task.Delay(300);
        Check(log, new[] { 3, 10, 6 }.All(i => Db1515().Where(t => t.YoutubeId == Id1515(i)).All(t => t.TagList.SequenceEqual(["calm", "tea", "quiet"]))), "#calm, #tea and #quiet are on all three");
        await Undo1515(page);
        Check(log, Db1515().Single(t => t.YoutubeId == Id1515(3)).Tags == "calm" && Db1515().Single(t => t.YoutubeId == Id1515(6)).Tags == "", "Undo: as they were");
        page.ClearSelectionCommand.Execute(null);

        // a tag renamed, taken off every song
        var rename = page.RenameTagCommand.ExecuteAsync(page.SideTags.First(t => t.Name == "vocal"));
        var prompt = (await Dialog1411<PromptDialogViewModel>())!;
        prompt.Value = "#singing";
        prompt.ConfirmCommand.Execute(null);
        await rename;
        await Task.Delay(200);
        Check(log, !page.SideTags.Any(t => t.Name == "vocal") && page.SideTags.First(t => t.Name == "singing").Count == 3, "a tag renamed on every song");
        var take = page.RemoveTagCommand.ExecuteAsync(page.SideTags.First(t => t.Name == "singing"));
        var ask = (await Dialog1411<ConfirmDialogViewModel>())!;
        Check(log, ask.Message == "It's taken off 3 songs. The songs stay." && ask.DontAskText == "Don't ask again in Music", ask.Message);
        ask.ConfirmCommand.Execute(null);
        await take;
        await Task.Delay(200);
        Check(log, !page.SideTags.Any(t => t.Name == "singing") && Db1515().Count == 13, "taken off every song; the songs stay");
        await Undo1515(page);
        Check(log, page.SideTags.First(t => t.Name == "singing").Count == 3, "Undo");
        page.PlayTagCommand.Execute(page.SideTags.First(t => t.Name == "ambient"));
        Check(log, m.SourceName == "#ambient" && m.Queue.Count == 2, "a tag's songs play");
        // everything of a playlist
        edit = page.TagPlaylistCommand.ExecuteAsync(page.Playlists[2]);
        several = (await Dialog1411<MusicTagsDialogViewModel>())!;
        Check(log, several.Heading == "Tags for 4 songs", "tags for a playlist's songs");
        several.CancelCommand.Execute(null);
        await edit;
        // playlists: renamed, coloured
        rename = page.RenamePlaylistCommand.ExecuteAsync(page.Playlists[2]);
        prompt = (await Dialog1411<PromptDialogViewModel>())!;
        prompt.Value = "Rain and tea";
        prompt.ConfirmCommand.Execute(null);
        await rename;
        await page.SetPlaylistColorCommand.ExecuteAsync(new object[] { page.Playlists[2], "rose" });
        var saved = Svc<DataStore>().Run(db => db.MusicPlaylists.First(p => p.Id == lib.Rain.Id));
        Check(log, saved is { Name: "Rain and tea", Color: "rose" } && page.Targets.Any(t => t.Title == "Rain and tea") && Row1515(page, "Copper").Lists.Count == 1, "a playlist renamed and coloured (its songs' chips follow)");
        // in search, by your own name and by tag
        await m.EditSongsAsync([new SongEdit(Id1515(9), "The lights of the ferry", "Someone else", "harbour lights")]);
        var index = await Svc<SearchService>().BuildIndexAsync();
        Check(log, SearchService.Filter(index, "lights of the ferry").Any(r => r.Title == "The lights of the ferry") && SearchService.Filter(index, "harbour lights").Any(r => r.Kind == "Song")
                   && SearchService.Filter(index, "low tide trio ferry").Any(r => r.Kind == "Song"),
            "search finds a song by your name for it, by its tags, and by YouTube's name");
    }

    // ===== with the mouse and the keys =====

    private static FrameworkElement Element1515(MainWindow window, MusicRow row)
    {
        var list = FindVisuals<ItemsControl>(window).First(i => i.Name == "SongList" && i.IsVisible);
        return (FrameworkElement)list.ItemContainerGenerator.ContainerFromItem(row);
    }

    /// <summary>A row's title part (not its tick, not its menu).</summary>
    private static Point Spot1515(MainWindow window, MusicRow row)
    {
        var e = Element1515(window, row);
        return SimMouse.At(window, e, Math.Min(260, e.ActualWidth * 0.6), e.ActualHeight * 0.5);
    }

    private static FrameworkElement Side1515(MainWindow window, string name) =>
        FindVisuals<RadioButton>(window).First(r => r.IsVisible && r.GroupName == "musicside" && (r.Content as string) == name);

    private static void Shift1515(bool down)
    {
        SimMouse.Key(0x10, down);
        SimMouse.Key(0xA0, down);
    }

    private static async Task Clicks1515Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var m = Svc<MusicService>();
        var (lib, page) = await Fresh1515Async(vm);
        await Task.Delay(400);
        await SimMouse.ClickAsync(window, Spot1515(window, Row1515(page, "Fireflies")));
        Check(log, m.Title.Contains("Fireflies") && m.Queue.Count == 5, $"a click plays the song, in its playlist ({m.Title})");
        SimMouse.Ctrl(true);
        try
        {
            await SimMouse.ClickAsync(window, Spot1515(window, Row1515(page, "Slow Lanterns")));
            await SimMouse.ClickAsync(window, Spot1515(window, Row1515(page, "Undertow")));
        }
        finally { SimMouse.Ctrl(false); }
        Check(log, page.SelectedCount == 2 && m.Title.Contains("Fireflies"), $"Ctrl+click selects ({page.SelectedCount})");
        await SimMouse.ClickAsync(window, Spot1515(window, Row1515(page, "Ferry Lights")));
        Check(log, page.SelectedCount == 3 && m.Title.Contains("Fireflies"), "while songs are selected a click selects too");
        await Shot1515(window, dir, "clicks-selected");
        var bar = FindVisuals<Border>(window).First(b => b.Name == "SelectionBar");
        double barEnd = bar.TranslatePoint(new Point(bar.ActualWidth, 0), window).X;
        Check(log, bar.IsVisible && barEnd < window.ActualWidth - 345, $"the bar for the songs selected leaves room for a message at the right (it ends at {barEnd:0} of {window.ActualWidth:0})");
        Press(FindVisuals<MusicView>(window).First(), Key.Escape);
        page.OnEscape();
        Check(log, page.SelectedCount == 0, "Esc: none selected");
        SimMouse.Ctrl(true);
        try { await SimMouse.ClickAsync(window, Spot1515(window, Row1515(page, "Harbour Fog"))); }
        finally { SimMouse.Ctrl(false); }
        Shift1515(true);
        try { await SimMouse.ClickAsync(window, Spot1515(window, Row1515(page, "Ferry Lights"))); }
        finally { Shift1515(false); }
        Check(log, page.SelectedCount == 4, $"Shift+click selects up to there ({page.SelectedCount})");
        // the tick
        page.ClearSelectionCommand.Execute(null);
        SimMouse.MoveTo(window, Spot1515(window, Row1515(page, "Undertow")));
        await Task.Delay(150);
        var tick = FindVisuals<ToggleButton>(Element1515(window, Row1515(page, "Undertow"))).First(t => t.Name == "tick");
        Check(log, tick.IsVisible, "the tick shows under the mouse");
        await SimMouse.ClickAsync(window, SimMouse.Center(window, tick));
        Check(log, page.SelectedCount == 1 && Row1515(page, "Undertow").IsSelected, "and selects");
        SimMouse.Ctrl(true);
        try { Press(FindVisuals<MusicView>(window).First(), Key.A); }
        finally { SimMouse.Ctrl(false); }
        Check(log, page.SelectedCount == 5, "Ctrl+A: all of them");
        page.ClearSelectionCommand.Execute(null);

        // the menu
        await SimMouse.ClickAsync(window, Spot1515(window, Row1515(page, "Ferry Lights")), right: true);
        await Task.Delay(400);
        var view = FindVisuals<MusicView>(window).First();
        var menu = (ContextMenu)view.FindResource("SongMenu");
        var items = menu.Items.OfType<MenuItem>().ToList();
        Check(log, menu.IsOpen && ReferenceEquals(menu.DataContext, Row1515(page, "Ferry Lights")) && ReferenceEquals(page.MenuRow, menu.DataContext)
                   && items.Any(i => i.Header as string == "Move to" && i.Items.Count == 4) && items.Any(i => i.Header as string == "Copy to" && i.Items.Count == 4) && items.All(i => i.Header != null),
            $"a right click: {string.Join(" · ", items.Where(i => i.Visibility == Visibility.Visible).Select(i => i.Header))}");
        Check(log, items.Where(i => i.Command != null).All(i => i.Command!.CanExecute(i.CommandParameter) && ReferenceEquals(i.CommandParameter, menu.DataContext)), "its commands are about that song");
        menu.IsOpen = false;
        await page.MoveToCommand.ExecuteAsync(page.Targets.First(t => t.Title == "Focus"));
        await Until(() => page.Songs.Count() == 4, 20);
        Check(log, Of1515(lib.Drive.Id) == "0,1,7,6" && Of1515(lib.Focus.Id) == "3,8,10,1,9" && page.Songs.Count() == 4 && page.Playlists[1].TrackCount == 5 && UndoToast1515()?.Message == "“Ferry Lights” moved to Focus",
            $"Move to → Focus: {UndoToast1515()?.Message}");
        await Undo1515(page);
        Check(log, Of1515(lib.Drive.Id) == "0,1,7,6,9" && page.Songs.Count() == 5 && page.Playlists[0].TrackCount == 5, "Undo brings it back to its place");
        page.MenuRow = Row1515(page, "Ferry Lights");
        await page.CopyToCommand.ExecuteAsync(page.Targets.First(t => t.Title == "Focus"));
        await Task.Delay(300);
        Check(log, Of1515(lib.Drive.Id) == "0,1,7,6,9" && Of1515(lib.Focus.Id) == "3,8,10,1,9", $"Copy to → Focus: {UndoToast1515()?.Message}");
        page.MenuRow = Row1515(page, "Ferry Lights");
        await page.CopyToCommand.ExecuteAsync(page.Targets.First(t => t.Title == "Focus"));
        Check(log, Svc<ToastService>().Toasts.Any(t => t.Message == "“Ferry Lights” is in Focus already"), "copied again: it says it's there already");
        var made = page.MoveToCommand.ExecuteAsync(page.Targets.Last());
        page.MenuRow = null;
        await Task.Delay(100);
        await made;
        page.MenuRow = Row1515(page, "Undertow");
        made = page.MoveToCommand.ExecuteAsync(page.Targets.Last());
        var prompt = (await Dialog1411<PromptDialogViewModel>())!;
        prompt.Value = "Made on the way";
        prompt.ConfirmCommand.Execute(null);
        await made;
        await Task.Delay(400);
        var fourth = page.Playlists.FirstOrDefault(p => p.Name == "Made on the way");
        Check(log, fourth is { TrackCount: 1 } && Of1515(fourth!.Id) == "6" && Of1515(lib.Drive.Id) == "0,1,7,9", "Move to → New playlist…");

        // dragging onto a playlist: a move; with Ctrl a copy; several at once
        await Task.Delay(300);
        await SimMouse.DragAsync(window, () => Spot1515(window, Row1515(page, "Slow Lanterns")), () => SimMouse.Center(window, Side1515(window, "Rainy café")));
        await Until(() => Of1515(lib.Drive.Id) == "1,7,9", 30);
        Check(log, Of1515(lib.Drive.Id) == "1,7,9" && Of1515(lib.Rain.Id) == "5,2,4,11,0", $"dragged onto Rainy café: moved ({Of1515(lib.Drive.Id)} → {Of1515(lib.Rain.Id)})");
        await Undo1515(page);
        Check(log, Of1515(lib.Drive.Id) == "0,1,7,9", $"Undo: {Of1515(lib.Drive.Id)}");
        await Task.Delay(500);
        SimMouse.Ctrl(true);
        try { await SimMouse.DragAsync(window, () => Spot1515(window, Row1515(page, "Slow Lanterns")), () => SimMouse.Center(window, Side1515(window, "Rainy café"))); }
        finally { SimMouse.Ctrl(false); }
        await Until(() => Of1515(lib.Rain.Id) == "5,2,4,11,0", 30);
        Check(log, Of1515(lib.Drive.Id) == "0,1,7,9" && Of1515(lib.Rain.Id) == "5,2,4,11,0" && page.SelectedCount == 0, "with Ctrl held: copied");
        page.ToggleSelectCommand.Execute(Row1515(page, "Harbour Fog"));
        page.ToggleSelectCommand.Execute(Row1515(page, "Ferry Lights"));
        await Task.Delay(300);
        await SimMouse.DragAsync(window, () => Spot1515(window, Row1515(page, "Ferry Lights")), () => SimMouse.Center(window, Side1515(window, "Made on the way")),
            beforeRelease: async () => { await Task.Delay(150); CaptureAdorner1515(window, Path.Combine(dir, "clicks-drag.png")); });
        await Until(() => Of1515(fourth!.Id) == "6,1,9", 30);
        Check(log, Of1515(fourth!.Id) == "6,1,9" && Of1515(lib.Drive.Id) == "0,7" && page.SelectedCount == 0, $"two selected, one of them dragged: both move ({Of1515(fourth.Id)})");
        // onto a tag, onto the queue
        await Task.Delay(400);
        await SimMouse.DragAsync(window, () => Spot1515(window, Row1515(page, "Fireflies")), () => SimMouse.Center(window, Side1515(window, "calm")));
        await Until(() => Db1515().First(t => t.YoutubeId == Id1515(7)).TagList.Contains("calm"), 30);
        Check(log, Db1515().First(t => t.YoutubeId == Id1515(7)).Tags == "night, calm", "dropped on a tag: tagged");
        int queued = m.Queue.Count;
        await SimMouse.DragAsync(window, () => Spot1515(window, Row1515(page, "Slow Lanterns")), () => SimMouse.Center(window, Side1515(window, "Playing queue")));
        await Task.Delay(200);
        Check(log, m.Queue.Count == queued + 1 && m.Queue[^1].Title.Contains("Slow Lanterns"), "dropped on the queue: added");

        // another order: a playlist, the queue, tiles
        page.OpenPlaylistCommand.Execute(page.Playlists.First(p => p.Id == lib.Rain.Id));
        await Task.Delay(400);
        var first = page.Songs.First();
        await SimMouse.DragAsync(window, () => Spot1515(window, first), () => { var e = Element1515(window, page.Songs.ElementAt(3)); return SimMouse.At(window, e, 260, e.ActualHeight * 0.9); });
        await Task.Delay(600);
        Check(log, Of1515(lib.Rain.Id) == "2,4,11,5,0" && Shown1515(page) == "2,4,11,5,0", $"dragged down three places: {Of1515(lib.Rain.Id)}");
        page.SetLayoutCommand.Execute("tiles");
        await Task.Delay(600);
        first = page.Songs.First();
        await SimMouse.DragAsync(window, () => Spot1515(window, first), () => { var e = Element1515(window, page.Songs.ElementAt(2)); return SimMouse.Center(window, e); });
        await Task.Delay(600);
        Check(log, Of1515(lib.Rain.Id) == "4,11,2,5,0", $"as tiles: {Of1515(lib.Rain.Id)}");
        // a tile onto a playlist
        await SimMouse.DragAsync(window, () => Spot1515(window, page.Songs.First()), () => SimMouse.Center(window, Side1515(window, "Night drive")));
        await Until(() => Of1515(lib.Rain.Id) == "11,2,5,0", 30);
        Check(log, Of1515(lib.Rain.Id) == "11,2,5,0" && Of1515(lib.Drive.Id).EndsWith(",4", StringComparison.Ordinal), "a tile dragged onto a playlist moves");
        page.SetLayoutCommand.Execute("list");
        page.SortBy = "title";
        Check(log, !page.CanReorder, "sorted: no order of your own to change");
        page.SortBy = "custom";
        page.PlayAllCommand.Execute(null);
        page.OpenQueueCommand.Execute(null);
        await Task.Delay(500);
        Check(log, page is { IsQueue: true, CanReorder: true } && page.Songs.First().IsCurrent && page.Songs.Count() == 4, "the queue");
        var last = page.Songs.Last();
        await SimMouse.DragAsync(window, () => Spot1515(window, last), () => { var e = Element1515(window, page.Songs.ElementAt(1)); return SimMouse.At(window, e, 260, 4); });
        await Task.Delay(500);
        Check(log, ReferenceEquals(m.Queue[1], last.Track) && Shown1515(page) == "11,0,2,5", $"dragged up in the queue: {Shown1515(page)}");
        var entry = page.Songs.ElementAt(2);
        page.RemoveCommand.Execute(entry);
        await Task.Delay(200);
        Check(log, m.Queue.Count == 3 && Of1515(lib.Rain.Id) == "11,2,5,0", "taken out of the queue only");
        page.MenuRow = page.Songs.ElementAt(1);
        await page.CopyToCommand.ExecuteAsync(page.Targets.First(t => t.Title == "Focus"));
        await Task.Delay(200);
        Check(log, Of1515(lib.Focus.Id).EndsWith(",0", StringComparison.Ordinal) && m.Queue.Count == 3, "from the queue to a playlist: a copy");

        // keys
        page.OpenPlaylistCommand.Execute(page.Playlists.First(p => p.Id == lib.Rain.Id));
        await Task.Delay(300);
        page.ToggleSelectCommand.Execute(page.Songs.First());
        Press(view, Key.F2);
        Check(log, await Dialog1411<MusicTrackDialogViewModel>() != null, "F2: the selected song's name");
        foreach (var d in Svc<DialogService>().Dialogs.ToList()) d.Cancel();
        await Task.Delay(400);
        Press(view, Key.Delete);
        await Until(() => page.Songs.Count() == 3, 20);
        Check(log, page.Songs.Count() == 3 && Of1515(lib.Rain.Id) == "2,5,0", "Delete: it leaves the playlist, with Undo");
        await Undo1515(page);
        Check(log, Of1515(lib.Rain.Id) == "11,2,5,0", "Undo");

        // All tracks: a full move is out of every playlist it's in; with one playlist chosen, out of that one
        page.OpenAllCommand.Execute(null);
        await Task.Delay(300);
        page.MenuRow = Row1515(page, "Slow Lanterns");
        int before = Db1515().Count(t => t.YoutubeId == Id1515(0));
        await page.MoveToCommand.ExecuteAsync(page.Targets.First(t => t.Title == "Made on the way"));
        await Task.Delay(300);
        Check(log, before == 3 && Db1515().Where(t => t.YoutubeId == Id1515(0)).Select(t => t.PlaylistId).SequenceEqual([fourth.Id]), $"All tracks, moved: out of {before} playlists, into the one");
        await Undo1515(page);
        page.PlaylistFilter = lib.Focus.Id;
        page.MenuRow = Row1515(page, "Slow Lanterns");
        await page.MoveToCommand.ExecuteAsync(page.Targets.First(t => t.Title == "Made on the way"));
        await Task.Delay(300);
        Check(log, Db1515().Where(t => t.YoutubeId == Id1515(0)).Select(t => t.PlaylistId).Order().SequenceEqual(new[] { lib.Drive.Id, lib.Rain.Id, fourth.Id }.Order()), "with Focus chosen in the filter: only out of Focus");
        page.ClearAllFiltersCommand.Execute(null);
    }

    private static void CaptureAdorner1515(MainWindow window, string path) => Capture(window, path);

    // ===== the player: in the top bar, its panel, its own window =====

    private static async Task Player1515Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var m = Svc<MusicService>();
        var popout = Svc<MusicWindowService>();
        var settings = Svc<SettingsService>().Current;
        settings.MusicWindow = null;
        settings.MusicDetached = settings.MusicWindowQueue = settings.MusicWindowOptions = false;
        settings.MusicOnTop = true;
        var (_, page) = await Fresh1515Async(vm);
        m.Volume = 60;
        page.PlayAllCommand.Execute(null);
        Invoke1515(m, "OnState", 1, 60.0, 252.0);
        vm.Shell!.NavigateTo("Dashboard");
        await Task.Delay(900);
        var shell = FindVisuals<ShellView>(window).First();
        T Named<T>(string name) where T : FrameworkElement => FindVisuals<T>(shell).First(e => e.Name == name);
        var pill = Named<Border>("MusicPill");
        var bar = FindVisuals<VolumeBar>(pill).First(v => v.Name == "PillVolume");
        Check(log, pill.IsVisible && bar.IsVisible && bar.Level.ActualWidth > 50 && Math.Abs(bar.Level.Value - 0.6) < 0.001, $"the top bar has the volume in sight ({bar.Level.ActualWidth:0} px, at {bar.Level.Value:0.00})");
        // set it there: click, drag, wheel, speaker
        await SimMouse.ClickAsync(window, SimMouse.At(window, bar.Level, bar.Level.ActualWidth * 0.25, bar.Level.ActualHeight / 2));
        Check(log, m.Volume is >= 18 and <= 26, $"a click on it sets it ({m.Volume})");
        await SimMouse.DragAsync(window, () => SimMouse.At(window, bar.Level, bar.Level.ActualWidth * 0.3, bar.Level.ActualHeight / 2), () => SimMouse.At(window, bar.Level, bar.Level.ActualWidth * 0.9, bar.Level.ActualHeight / 2), steps: 10);
        Check(log, m.Volume is >= 88 and <= 98, $"dragging too ({m.Volume})");
        double at = m.Volume;
        pill.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, -120) { RoutedEvent = UIElement.PreviewMouseWheelEvent });
        Check(log, m.Volume == at - 5, $"the wheel over the player: {at} → {m.Volume}");
        var speaker = FindVisuals<Button>(bar).First();
        await SimMouse.ClickAsync(window, SimMouse.Center(window, speaker));
        Check(log, m.IsMuted && bar.Level.Opacity < 0.5, "the speaker mutes (the bar goes pale)");
        await SimMouse.ClickAsync(window, SimMouse.Center(window, speaker));
        Check(log, !m.IsMuted, "and back");
        m.Volume = 60;

        // narrower: the volume stays in sight, a little shorter
        window.Width = 980;
        await Task.Delay(700);
        Check(log, pill.IsVisible && bar.IsVisible && bar.Level.ActualWidth > 45, $"a narrow window: the volume is still there ({bar.Level.ActualWidth:0} px)");
        await Shot1515(window, dir, "player-narrow");
        window.Width = 760;
        await Task.Delay(700);
        var edge = pill.TranslatePoint(new Point(pill.ActualWidth, 0), window).X;
        var first = FindVisuals<Button>(shell).Where(b => b.IsVisible && b.ToolTip as string == "Refresh (F5)" || b.IsVisible && (b.ToolTip as string)?.StartsWith("Refresh", StringComparison.Ordinal) == true)
            .Select(b => b.TranslatePoint(new Point(b.ActualWidth, 0), window).X).DefaultIfEmpty(0).Max();
        double start = pill.TranslatePoint(new Point(0, 0), window).X;
        Check(log, pill.IsVisible && bar.IsVisible && bar.Level.ActualWidth > 45 && edge < window.ActualWidth - 130 && start > first && !FindVisuals<Button>(pill).First(b => b.Name == "MusicDetach").IsVisible,
            $"the narrowest window: the volume is still there ({bar.Level.ActualWidth:0} px), the player ends at {edge:0} of {window.ActualWidth:0}, starts at {start:0} (after {first:0})");
        await Shot1515(window, dir, "player-narrowest");
        window.Width = 1500;
        await Task.Delay(600);

        // the panel
        var more = Named<ToggleButton>("MusicMore");
        var panel = Named<Popup>("MusicPanel");
        more.IsChecked = true;
        await Task.Delay(700);
        var content = (FrameworkElement)panel.Child;
        var volume = FindVisuals<VolumeBar>(content).FirstOrDefault();
        Check(log, panel.IsOpen && volume is { IsVisible: true } && volume.Level.ActualWidth > 60 && FindVisuals<MusicOptions>(content).Any(o => o.IsVisible) && FindVisuals<MusicUpNext>(content).Any(u => u.IsVisible) && !more.IsHitTestVisible,
            "⌄ opens the panel: song, seek bar, volume, speed, sleep timer, up next");
        var speed = FindVisuals<RadioButton>(content).First(r => r.IsVisible && (r.CommandParameter as double?) == 1.5);
        Click152(speed);
        Check(log, m.Speed == 1.5 && speed.IsChecked == true, "speed, from the panel");
        m.SetSpeedCommand.Execute(1.0);
        var sleep = FindVisuals<ComboBox>(content).First();
        sleep.SelectedIndex = 3;
        Check(log, m.SleepMode == "30" && m.IsSleeping, $"sleep timer, from the panel ({m.SleepText})");
        await Task.Delay(200);
        CaptureWithPopup155(window, panel, Path.Combine(dir, "player-panel.png"));
        m.SleepMode = "";
        Check(log, sleep.SelectedIndex == 0, "off again: the box says so");
        var seek = FindVisuals<SeekBar>(content).First(s => !s.IsLevel);
        Check(log, Math.Abs(seek.Value - 60.0 / 252) < 0.01 && seek.Duration == 252, "the seek bar is where the song is");
        seek.Command!.Execute(0.5);
        Check(log, Math.Abs(m.Position - 126) < 0.5, $"seeking to the middle: {m.PositionText}");
        panel.IsOpen = false;
        await Task.Delay(200);
        Check(log, more.IsChecked == false, "closed");

        // detached
        string playing = m.Title;
        Click152(Named<Button>("MusicDetach"));
        await Until(() => popout.Window is { IsLoaded: true }, 30);
        await Task.Delay(600);
        var w = popout.Window!;
        Check(log, popout.IsOpen && w.IsVisible && w.Topmost && !w.ShowInTaskbar && !pill.IsVisible && Named<Button>("MusicDock").IsVisible && settings.MusicDetached && m.Title == playing && m.IsPlaying,
            "detached: its own window, on top; the top bar has a button instead; the music goes on");
        volume = FindVisuals<VolumeBar>(w).First();
        Check(log, volume is { IsVisible: true, ShowNumber: true } && volume.Level.ActualWidth > 70 && FindVisuals<TextBlock>(volume).Any(t => t.Text == "60"), $"the volume is in sight there too ({volume.Level.ActualWidth:0} px, {m.VolumeText})");
        double collapsed = w.ActualHeight;
        Check(log, collapsed is > 130 and < 230 && w.MinHeight == w.MaxHeight, $"as tall as it needs to be ({collapsed:0} px), not more");
        popout.ShowOptions = true;
        await Task.Delay(500);
        double options = w.ActualHeight;
        popout.ShowQueue = true;
        await Task.Delay(500);
        double all = w.ActualHeight;
        Check(log, options > collapsed + 80 && all > options + 200 && FindVisuals<MusicUpNext>(w).Any(u => u.IsVisible) && volume.IsVisible, $"settings fold out ({options:0} px), and what's next ({all:0} px); the volume stays");
        Capture(w, Path.Combine(dir, "player-window.png"));
        w.Height = all + 90;
        await Task.Delay(300);
        popout.ShowQueue = false;
        popout.ShowOptions = false;
        await Task.Delay(500);
        Check(log, Math.Abs(w.ActualHeight - collapsed) < 2, $"folded again: {w.ActualHeight:0} px");
        popout.ShowQueue = true;
        await Task.Delay(500);
        Check(log, Math.Abs(w.ActualHeight - (all - options + 90 + collapsed)) < 3, $"the list keeps the height you gave it ({w.ActualHeight:0} px)");
        // keys
        Press(w, Key.Up);
        Check(log, m.Volume == 65, "↑ the volume");
        Press(w, Key.M);
        Check(log, m.IsMuted, "M mutes");
        Press(w, Key.M);
        SimMouse.Ctrl(true);
        Shift1515(true);
        try { Press(w, Key.Down); }
        finally { Shift1515(false); SimMouse.Ctrl(false); }
        Check(log, m.Volume == 60, $"Ctrl+Shift+↓ as in Satchel ({m.Volume})");
        Press(w, Key.Up);
        Press(w, Key.N);
        Check(log, m.Title != playing, $"N the next song ({m.Title})");
        Press(w, Key.P);
        Check(log, m.Title == playing, "P the one before");
        Invoke1515(m, "OnState", 1, 60.0, 252.0);
        Press(w, Key.Right);
        Check(log, Math.Abs(m.Position - 65) < 0.5, "→ five seconds on");
        Press(w, Key.Space);
        Check(log, !m.IsPlaying, "Space pauses");
        Press(w, Key.Space);
        Press(w, Key.Q);
        Check(log, !popout.ShowQueue, "Q folds what's next away");
        Press(w, Key.O);
        Check(log, popout.ShowOptions, "O the settings");
        Press(w, Key.Escape);
        Check(log, !popout.ShowOptions, "Esc folds everything");
        popout.ToggleOnTopCommand.Execute(null);
        Check(log, !w.Topmost && w.ShowInTaskbar && !settings.MusicOnTop, "not on top: it gets a taskbar button");
        popout.ToggleOnTopCommand.Execute(null);
        await SimMouse.ClickAsync(window, new Point(-5, -5));
        var wheel = new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, 120) { RoutedEvent = UIElement.PreviewMouseWheelEvent };
        FindVisuals<MusicNow>(w).First().RaiseEvent(wheel);
        Check(log, m.Volume == 70, $"the wheel over it: {m.Volume}");
        // up next: a click jumps
        popout.ShowQueue = true;
        await Task.Delay(400);
        var jump = FindVisuals<Button>(FindVisuals<MusicUpNext>(w).First()).First(b => b.IsVisible && b.CommandParameter is MusicTrack);
        var target = (MusicTrack)jump.CommandParameter;
        Click152(jump);
        Check(log, ReferenceEquals(m.Current, target), $"a click in Up next plays it ({m.Title})");
        // a narrow one
        w.Width = 310;
        await Task.Delay(400);
        Check(log, volume.Level.ActualWidth > 20 && volume.IsVisible, $"at its narrowest the volume is still there ({volume.Level.ActualWidth:0} px)");
        Capture(w, Path.Combine(dir, "player-window-narrow.png"));
        w.Width = 420;
        w.Left = 200;
        w.Top = 150;
        await Task.Delay(300);

        // back, and where it was
        Click152((Button)w.FindName("AttachButton"));
        await Task.Delay(500);
        Check(log, !popout.IsOpen && pill.IsVisible && !Named<Button>("MusicDock").IsVisible && !settings.MusicDetached && m.HasTrack && settings.MusicWindow is { Width: > 415 and < 425, Left: 200, Top: 150 }, "back into the top bar; its place is remembered");
        popout.DetachCommand.Execute(null);
        await Task.Delay(700);
        w = popout.Window!;
        Check(log, Math.Abs(w.Left - 200) < 2 && Math.Abs(w.Top - 150) < 2 && Math.Abs(w.ActualWidth - 420) < 2 && popout.ShowQueue, "detached again: where it was, as it was");
        // it follows the music
        m.Stop();
        await Task.Delay(300);
        Check(log, !popout.IsOpen && settings.MusicDetached, "stopped: the window goes (it's still detached)");
        page = await Music1515Async(vm);
        page.PlayAllCommand.Execute(null);
        await Task.Delay(500);
        Check(log, popout.IsOpen, "something plays: it's there again");
        popout.Window!.Left = 260;
        await Task.Delay(100);
        popout.Window!.Close();
        await Task.Delay(300);
        Check(log, !popout.IsOpen && !settings.MusicDetached && m.HasTrack && settings.MusicWindow is { Left: 260 }, "closed (Alt+F4): back in the top bar, the music goes on; its place is kept");
        // the Music page's own buttons, the folded card
        var detach = FindVisuals<Button>(window).First(b => b.Name == "DetachButton");
        Click152(detach);
        await Task.Delay(500);
        Check(log, popout.IsOpen, "from the Music page");
        popout.AttachCommand.Execute(null);
        page.ToggleCardCommand.Execute(null);
        await Task.Delay(300);
        var slim = FindVisuals<Border>(window).First(b => b.Name == "SlimCard");
        Check(log, page.IsCardSlim && slim.IsVisible && slim.ActualHeight < 70 && FindVisuals<VolumeBar>(slim).First().IsVisible, $"the card folded to one line ({slim.ActualHeight:0} px), with the volume");
        page.ToggleCardCommand.Execute(null);
        window.Height = 640;
        await Task.Delay(500);
        Check(log, page is { IsShort: true, IsCardSlim: true }, "a short window folds it by itself");
        window.Height = 980;
        await Task.Delay(400);
        Check(log, page is { IsShort: false, IsCardSlim: false }, "and a tall one unfolds it");
        vm.OpenPalette();
        await Task.Delay(400);
        var palette = vm.Palette!;
        palette.Query = "own window";
        await Task.Delay(300);
        Check(log, palette.Results.Any(r => r.Title == "Music player in its own window"), "the palette has it");
        vm.Palette = null;
    }

    // ===== asking before deleting =====

    private static async Task AskMusic1515Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        var dialogs = Svc<DialogService>();
        settings.MusicConfirmDeletes = true;
        var (lib, page) = await Fresh1515Async(vm);
        var view = FindVisuals<MusicView>(window).First();
        var sw = FindVisuals<CheckBox>(view).First(c => c.Name == "AskSwitch");
        Check(log, sw is { IsVisible: true, IsChecked: true }, "the switch is at the bottom of the side panel, on");
        // one song from its playlist: never asked (there's Undo)
        await page.RemoveCommand.ExecuteAsync(page.Songs.First());
        Check(log, !dialogs.Dialogs.Any(d => !d.IsClosing) && Of1515(lib.Drive.Id) == "1,7,6,9", "one song: just removed");
        await Undo1515(page);
        // a playlist: asked; cancelled; "Don't ask again"
        var delete = page.DeletePlaylistCommand.ExecuteAsync(page.Playlists[2]);
        var ask = (await Dialog1411<ConfirmDialogViewModel>())!;
        Check(log, ask is { HasDontAsk: true, DontAskText: "Don't ask again in Music", DontAsk: false } && ask.Message.Contains("“Rainy café” and its 4 tracks"), $"a playlist: asked ({ask.Message})");
        await Task.Delay(400);
        var tick = FindVisuals<CheckBox>(window).FirstOrDefault(c => c.IsVisible && c.Content as string == "Don't ask again in Music");
        Check(log, tick != null, "with “Don't ask again in Music” to tick");
        Capture(window, Path.Combine(dir, "ask-music.png"));
        ask.DontAsk = true;
        ask.CancelCommand.Execute(null);
        await delete;
        Check(log, settings.MusicConfirmDeletes && page.Playlists.Count == 3, "Cancel: nothing deleted, the tick doesn't count");
        delete = page.DeletePlaylistCommand.ExecuteAsync(page.Playlists[2]);
        ask = (await Dialog1411<ConfirmDialogViewModel>())!;
        ask.DontAsk = true;
        ask.ConfirmCommand.Execute(null);
        await delete;
        await Until(() => page.Playlists.Count == 2, 20);
        Check(log, !settings.MusicConfirmDeletes && sw.IsChecked == false && page.Playlists.Count == 2, "ticked and deleted: the switch is off now");
        await Undo1515(page);
        Check(log, page.Playlists.Count == 3 && Of1515(lib.Rain.Id) == "5,2,4,11", "Undo brings the playlist back");
        // off: nothing asks
        await page.DeletePlaylistCommand.ExecuteAsync(page.Playlists[1]);
        await Task.Delay(200);
        Check(log, !dialogs.Dialogs.Any(d => !d.IsClosing) && page.Playlists.Count == 2, "off: a playlist goes without a window");
        await Undo1515(page);
        page.OpenAllCommand.Execute(null);
        await Task.Delay(200);
        page.SelectAll();
        await page.RemoveCommand.ExecuteAsync(null);
        await Task.Delay(300);
        Check(log, !dialogs.Dialogs.Any(d => !d.IsClosing) && Db1515().Count == 0 && page.IsFirstTime, "off: every song deleted at once, no window");
        await Undo1515(page);
        Check(log, Db1515().Count == 13 && page.Songs.Count() == 12, "Undo brings them all back");
        await page.RemoveTagCommand.ExecuteAsync(page.SideTags.First());
        Check(log, !dialogs.Dialogs.Any(d => !d.IsClosing), "off: a tag too");
        await Undo1515(page);
        // on again
        sw.IsChecked = true;
        Check(log, settings.MusicConfirmDeletes, "the switch turns it on again");
        page.ToggleSelectCommand.Execute(page.Songs.First());
        page.ToggleSelectCommand.Execute(page.Songs.ElementAt(1));
        delete = page.RemoveCommand.ExecuteAsync(null);
        ask = (await Dialog1411<ConfirmDialogViewModel>())!;
        Check(log, ask.Title == "Delete 2 songs?", $"on: several songs are asked about ({ask.Title} {ask.Message})");
        ask.CancelCommand.Execute(null);
        await delete;
        Check(log, Db1515().Count == 13 && page.SelectedCount == 2, "Cancel keeps them, and the selection");
        // a refresh leaves out what was moved away
        var focus = page.Playlists.First(p => p.Id == lib.Focus.Id);
        page.ClearSelectionCommand.Execute(null);
        page.OpenPlaylistCommand.Execute(focus);
        await Task.Delay(200);
        page.MenuRow = Row1515(page, "Copper Kettle");
        await page.MoveToCommand.ExecuteAsync(page.Targets.First(t => t.Title == "Night drive"));
        await Task.Delay(300);
        List<MusicTrack> Remote() => new[] { 3, 8, 10, 1, 2 }.Select(i => new MusicTrack { YoutubeId = Id1515(i), Title = Songs1515[i].Title }).ToList();
        var merge = typeof(MusicViewModel).GetMethod("MergeAsync", Hidden1515)!;
        await (Task)merge.Invoke(page, [focus, Remote()])!;
        await Task.Delay(300);
        var toast = Svc<ToastService>().Toasts.LastOrDefault(t => !t.IsClosing);
        Check(log, Of1515(lib.Focus.Id) == "8,10,1,2" && toast?.Message == "1 new track — 1 you moved or took out was left out" && toast.ActionText == "Bring them in", $"refreshed from YouTube: {toast?.Message}");
        toast?.ActCommand.Execute(null);
        await Task.Delay(700);
        Check(log, Of1515(lib.Focus.Id) == "8,10,1,2,3" && focus.LeftOut == "", $"Bring them in: {Of1515(lib.Focus.Id)}");
    }

    private static async Task AskVideos1515Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        var dialogs = Svc<DialogService>();
        var store = Svc<DataStore>();
        var downloads = Svc<VideoDownloadService>();
        settings.VideoConfirmDeletes = true;
        settings.ConfirmDeletes = true;
        var folder = Path.Combine(dir, "video files");
        Directory.CreateDirectory(folder);
        downloads.SetFolder(folder);
        bool Asking() => dialogs.Dialogs.Any(d => !d.IsClosing);
        var group = new VideoGroup { Name = "Made-up group 1515" };
        await store.AddAsync(group);
        var channel = new VideoChannel { YoutubeId = "UCmadeup1515", Title = "Made-up Channel 1515", Handle = "@madeup1515", GroupId = group.Id };
        await store.AddAsync(channel);
        var news = Enumerable.Range(1, 4).Select(i => new Video { YoutubeId = $"ch1515{i:00000}", ChannelId = channel.Id, Title = $"Made-up upload 1515-{i}", Author = channel.Title, PublishedAt = DateTime.Today.AddDays(-i), State = VideoState.New }).ToList();
        news[3].IsSaved = true;
        await store.AddRangeAsync(news);
        var file = new Video { YoutubeId = "dl151500001", Title = "A made-up film 1515", Author = "Someone", IsSaved = true, State = VideoState.Seen };
        var path = File1411(file, 60);
        var file2 = new Video { YoutubeId = "dl151500002", Title = "Another made-up film 1515", Author = "Someone", IsSaved = true, State = VideoState.Seen };
        var path2 = File1411(file2, 40);
        var only = new Video { YoutubeId = "pl151500001", Title = "Only in the playlist 1515", Author = "Someone", State = VideoState.Seen };
        await store.AddRangeAsync(new[] { file, file2, only });
        await store.AddAsync(new VideoNote { VideoId = only.Id, Seconds = 30, Text = "a made-up note" });
        await store.AddAsync(new VideoNote { VideoId = news[0].Id, Seconds = 30, Text = "a made-up note too" });
        var playlist = new VideoPlaylist { Name = "Made-up playlist 1515" };
        await store.AddAsync(playlist);
        await store.AddRangeAsync(new[] { new VideoPlaylistItem { PlaylistId = playlist.Id, VideoId = only.Id, SortOrder = 0 }, new VideoPlaylistItem { PlaylistId = playlist.Id, VideoId = news[1].Id, SortOrder = 1 } });
        var page = await PageAsync<VideosViewModel>(vm, "Videos", null, 1200);
        await Reload1411(page);
        page.SelectSectionCommand.Execute("All");
        await Until(() => Card1411(page, file.Id)?.IsDownloaded == true, 40);
        var sw = FindVisuals<CheckBox>(window).First(c => c.Name == "AskSwitch" && c.IsVisible);
        Check(log, sw.IsChecked == true, "Videos has the switch too, on");
        // asked, and turned off there
        var delete = page.DeleteVideoCommand.ExecuteAsync(Card1411(page, news[2].Id));
        var ask = (await Dialog1411<ConfirmDialogViewModel>())!;
        Check(log, ask.DontAskText == "Don't ask again in Videos", $"asked: {ask.Title}");
        await Task.Delay(400);
        Capture(window, Path.Combine(dir, "ask-videos.png"));
        ask.DontAsk = true;
        ask.ConfirmCommand.Execute(null);
        await delete;
        Check(log, !settings.VideoConfirmDeletes && settings.MusicConfirmDeletes && sw.IsChecked == false && !Exists1411(news[2].Id), "“Don't ask again”: off for Videos (Music keeps its own)");
        // off: a video with a file — no window; the file waits, Undo brings both back
        VideoDownloadService.AsideTime = TimeSpan.FromSeconds(60);
        await page.DeleteVideoCommand.ExecuteAsync(Card1411(page, file.Id));
        var waiting = Directory.GetFiles(downloads.Folder, "satchel-deleted-*.tmp");
        Check(log, !Asking() && !Exists1411(file.Id) && !File.Exists(path) && waiting.Length == 1 && VideoDownloadService.FindById(downloads.Folder, file.YoutubeId) == null, "off: a video and its file go without a window (the file is set aside)");
        UndoToast1515()?.ActCommand.Execute(null);
        await Until(() => Exists1411(file.Id) && File.Exists(path), 40);
        await Task.Delay(500);
        Check(log, Exists1411(file.Id) && File.Exists(path) && Directory.GetFiles(downloads.Folder, "satchel-deleted-*.tmp").Length == 0 && Card1411(page, file.Id)?.IsDownloaded == true, "Undo: the video and its file are back, downloaded as before");
        // only the file
        await page.DeleteDownloadCommand.ExecuteAsync(Card1411(page, file2.Id));
        Check(log, !Asking() && !File.Exists(path2) && Exists1411(file2.Id) && Card1411(page, file2.Id)?.HasDownload == false, "off: a downloaded copy goes without a window; the video stays");
        UndoToast1515()?.ActCommand.Execute(null);
        await Until(() => File.Exists(path2), 40);
        await Task.Delay(300);
        Check(log, File.Exists(path2) && Card1411(page, file2.Id) is { HasDownload: true, DownloadQuality: "480p" } && store.Run(db => db.Videos.First(v => v.Id == file2.Id)).DownloadFile.Length > 0, "Undo: the copy is back");
        // gone for good after a while
        VideoDownloadService.AsideTime = TimeSpan.FromMilliseconds(400);
        await page.DeleteDownloadCommand.ExecuteAsync(Card1411(page, file2.Id));
        await Until(() => Directory.GetFiles(downloads.Folder, "satchel-deleted-*.tmp").Length == 0, 30);
        Check(log, !File.Exists(path2) && Directory.GetFiles(downloads.Folder, "satchel-deleted-*.tmp").Length == 0, "without Undo the file is deleted for good a moment later");
        UndoToast1515()?.ActCommand.Execute(null);
        await Task.Delay(300);
        Check(log, Card1411(page, file2.Id)?.HasDownload == false, "Undo too late: it says so, nothing is claimed back");
        // left over by a Satchel that crashed
        var left = Path.Combine(downloads.Folder, "satchel-deleted-" + Guid.NewGuid().ToString("N") + ".tmp");
        File.WriteAllText(left, "x");
        File.SetCreationTimeUtc(left, DateTime.UtcNow.AddHours(-1));
        File.SetLastAccessTimeUtc(left, DateTime.UtcNow.AddHours(-1));
        await downloads.CleanAsideAsync();
        Check(log, !File.Exists(left), "a file left set aside by a crash is cleaned up");
        VideoDownloadService.AsideTime = TimeSpan.FromSeconds(60);
        await page.DeleteVideoCommand.ExecuteAsync(Card1411(page, file.Id));
        downloads.PurgeAside();
        Check(log, Directory.GetFiles(downloads.Folder, "satchel-deleted-*.tmp").Length == 0, "closing Satchel deletes what's set aside");
        VideoDownloadService.AsideTime = TimeSpan.FromSeconds(10);

        // a playlist, a group, a channel, a tab: without a window, each with Undo
        page.SelectPlaylistCommand.Execute(page.Playlists.First(p => p.Id == playlist.Id));
        await Task.Delay(300);
        await page.DeletePlaylistCommand.ExecuteAsync(null);
        Check(log, !Asking() && !store.Run(db => db.VideoPlaylists.Any(p => p.Id == playlist.Id)) && !Exists1411(only.Id) && Exists1411(news[1].Id), "off: a playlist (and the video that was only in it)");
        UndoToast1515()?.ActCommand.Execute(null);
        await Until(() => store.Run(db => db.VideoPlaylists.Any(p => p.Id == playlist.Id)), 40);
        await Task.Delay(400);
        Check(log, store.Run(db => db.VideoPlaylistItems.Count(i => i.PlaylistId == playlist.Id)) == 2 && Exists1411(only.Id) && store.Run(db => db.VideoNotes.Count(n => n.VideoId == only.Id)) == 1, "Undo: the playlist, its places, its video and the note");
        await page.DeleteGroupCommand.ExecuteAsync(page.ChannelGroups.First(g => g.Group?.Id == group.Id));
        Check(log, !Asking() && !store.Run(db => db.VideoGroups.Any(g => g.Id == group.Id)) && store.Run(db => db.VideoChannels.First(c => c.Id == channel.Id)).GroupId == null, "off: a group");
        UndoToast1515()?.ActCommand.Execute(null);
        await Until(() => store.Run(db => db.VideoGroups.Any(g => g.Id == group.Id)), 40);
        await Task.Delay(400);
        Check(log, store.Run(db => db.VideoChannels.First(c => c.Id == channel.Id)).GroupId == group.Id, "Undo: the group, with its channel");
        await page.UnfollowCommand.ExecuteAsync(page.Channels.First(c => c.Id == channel.Id));
        Check(log, !Asking() && !store.Run(db => db.VideoChannels.Any(c => c.Id == channel.Id)) && !Exists1411(news[0].Id) && Exists1411(news[1].Id) && Exists1411(news[3].Id)
                   && store.Run(db => db.VideoPlaylistItems.Count(i => i.PlaylistId == playlist.Id)) == 2,
            "off: a channel — its saved video and the one in a playlist stay");
        UndoToast1515()?.ActCommand.Execute(null);
        await Until(() => store.Run(db => db.VideoChannels.Any(c => c.Id == channel.Id)), 40);
        await Task.Delay(500);
        Check(log, Exists1411(news[0].Id) && store.Run(db => db.Videos.Count(v => v.ChannelId == channel.Id)) == 3 && store.Run(db => db.VideoNotes.Count(n => n.VideoId == news[0].Id)) == 1, "Undo: the channel, its videos and their notes");
        var tab = new VideoTab { Name = "Made-up tab 1515" };
        await store.AddAsync(tab);
        await store.RunAsync(db => db.VideoChannels.Where(c => c.Id == channel.Id).ExecuteUpdate(s => s.SetProperty(c => c.TabId, tab.Id)));
        await Reload1411(page);
        var delTab = typeof(VideosViewModel).GetMethod("DeleteTabAsync", Hidden1515)!;
        await (Task)delTab.Invoke(page, [tab])!;
        Check(log, !Asking() && !store.Run(db => db.VideoTabs.Any(t => t.Id == tab.Id)) && store.Run(db => db.VideoChannels.First(c => c.Id == channel.Id)).TabId == null, "off: a tab (what's in it moves to the first)");
        UndoToast1515()?.ActCommand.Execute(null);
        await Until(() => store.Run(db => db.VideoTabs.Any(t => t.Id == tab.Id)), 40);
        Check(log, store.Run(db => db.VideoChannels.First(c => c.Id == channel.Id)).TabId == tab.Id, "Undo: the tab, with what was in it");
        // on again: everything asks
        sw.IsChecked = true;
        delete = page.UnfollowCommand.ExecuteAsync(page.Channels.FirstOrDefault(c => c.Id == channel.Id) ?? store.Run(db => db.VideoChannels.First(c => c.Id == channel.Id)));
        ask = (await Dialog1411<ConfirmDialogViewModel>())!;
        Check(log, settings.VideoConfirmDeletes && ask.Title == "Unfollow channel?", "on again: it asks");
        ask.CancelCommand.Execute(null);
        await delete;
        // and in Settings
        vm.Shell!.NavigateTo("Settings", "Online");
        await Task.Delay(1200);
        var titles = FindVisuals<TextBlock>(window).Where(t => t.IsVisible).Select(t => t.Text).ToList();
        Check(log, titles.Contains("Videos: ask before deleting") && titles.Contains("Music: ask before deleting"), "both are in Settings → Sidebar & online");
    }

    // ===== private songs, the lock =====

    private static async Task Privacy1515Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var m = Svc<MusicService>();
        var popout = Svc<MusicWindowService>();
        var privacy = Svc<PrivacyService>();
        var settings = Svc<SettingsService>().Current;
        var session = Svc<SessionService>();
        settings.HidePrivateOnUnlock = false;
        settings.PrivateNeedsPassword = false;
        await privacy.SetVisibleAsync(true);
        var (lib, page) = await Fresh1515Async(vm);
        // a private playlist's song is playing when private things are hidden
        await privacy.SetAsync(page.Playlists.First(p => p.Id == lib.Rain.Id), true, quiet: true);
        page.OpenAllCommand.Execute(null);
        await Task.Delay(200);
        var private_ = Row1515(page, "Three Hours of Rain");
        page.PlayRowCommand.Execute(private_);
        int all = m.Queue.Count;
        await privacy.SetVisibleAsync(false);
        await Until(() => !m.HasTrack, 30);
        await Task.Delay(500);
        Check(log, !m.HasTrack && !m.IsPlaying && m.Queue.Count == all - 4 && m.Queue.All(t => t.PlaylistId != lib.Rain.Id), $"hidden: its song stops and leaves the queue, with the playlist's others ({all} → {m.Queue.Count})");
        page = vm.Shell!.GetPage<MusicViewModel>("Music")!;
        await Until(() => page.Songs.Any(), 30);
        Check(log, page.IsAll && page.Songs.Count() == 8 && !page.Playlists.Any(p => p.Id == lib.Rain.Id) && page.SideTags.All(t => t.Name != "rain"), $"and All tracks ({page.Songs.Count()} songs) and the tags leave it out");
        // edits don't reach what's hidden
        await m.EditSongsAsync([new SongEdit(Id1515(5), "Seen?", null, null)]);
        Check(log, Db1515().Single(t => t.YoutubeId == Id1515(5)).CustomTitle == "", "a hidden song can't be changed");
        await privacy.SetVisibleAsync(true);
        await Task.Delay(600);
        page = vm.Shell!.GetPage<MusicViewModel>("Music")!;
        await Until(() => page.Songs.Count() == 12, 30);
        Check(log, page.Songs.Count() == 12, "shown again: back");
        // one song marked private
        page.PlayRowCommand.Execute(Row1515(page, "Copper Kettle"));
        await privacy.SetVisibleAsync(false);
        await Task.Delay(700);
        page = vm.Shell!.GetPage<MusicViewModel>("Music")!;
        await Until(() => page.Songs.Any(), 30);
        Check(log, m.HasTrack && m.Title == "Copper Kettle", "a song that isn't hidden goes on");
        await page.TogglePrivateCommand.ExecuteAsync(Row1515(page, "Copper Kettle"));
        await Until(() => !m.HasTrack, 30);
        Check(log, !m.HasTrack, "marked private while it's hidden: it stops");
        await privacy.SetVisibleAsync(true);
        await Task.Delay(600);

        // a song in two playlists is one song: private in both, and so is a copy of it
        page = vm.Shell!.GetPage<MusicViewModel>("Music")!;
        await Until(() => page.Songs.Any(), 30);
        page.OpenPlaylistCommand.Execute(page.Playlists.First(p => p.Id == lib.Drive.Id));
        await page.TogglePrivateCommand.ExecuteAsync(Row1515(page, "Harbour Fog"));
        Check(log, Db1515().Where(t => t.YoutubeId == Id1515(1)).All(t => t.IsPrivate) && Db1515().Count(t => t.IsPrivate) == 3, "a song marked private is private in every playlist it's in");
        await m.CopyAsync([Db1515().First(t => t.YoutubeId == Id1515(1)).Id], lib.Rain.Id);
        Check(log, Db1515().Single(t => t.YoutubeId == Id1515(1) && t.PlaylistId == lib.Rain.Id).IsPrivate, "and so is a copy of it");
        await Task.Delay(500);
        page = vm.Shell!.GetPage<MusicViewModel>("Music")!;
        await Until(() => page.Songs.Any(r => r.Track.Title.Contains("Harbour Fog", StringComparison.Ordinal)), 30);
        await page.TogglePrivateCommand.ExecuteAsync(Row1515(page, "Harbour Fog"));
        Check(log, Db1515().Where(t => t.YoutubeId == Id1515(1)).All(t => !t.IsPrivate), "not private any more: in all three");
        await Task.Delay(600);

        // locked: the window stays, without titles
        page = vm.Shell!.GetPage<MusicViewModel>("Music")!;
        await Until(() => page.Songs.Any(), 30);
        page.OpenAllCommand.Execute(null);
        page.PlayRowCommand.Execute(Row1515(page, "Ferry Lights"));
        popout.ShowQueue = true;
        popout.DetachCommand.Execute(null);
        await Task.Delay(800);
        var w = popout.Window!;
        double open = w.ActualHeight;
        var covers = Svc<MusicCovers>();
        Check(log, covers.InMemory.Count > 0 && w.Title.Contains("Ferry Lights"), $"before: “{w.Title}”, {covers.InMemory.Count} pictures in memory");
        Svc<ToastService>().Show("“Ferry Lights” moved to Focus", ToastKind.Success, "Undo", () => { });
        await vm.LockAsync();
        await Task.Delay(900);
        Check(log, Svc<ToastService>().Toasts.Count == 0, "messages (with titles in them) go when it locks");
        var texts = FindVisuals<TextBlock>(w).Where(t => t.IsVisible).Select(t => t.Text).ToList();
        Check(log, popout is { IsOpen: true, IsLocked: true } && w.Title == "Music" && !texts.Any(t => t.Contains("Ferry", StringComparison.Ordinal) || t.Contains("Low Tide", StringComparison.Ordinal)) && texts.Contains("Satchel is locked — the music goes on"),
            "locked: the window stays, with no title, artist, cover or queue");
        Check(log, FindVisuals<VolumeBar>(w).First().IsVisible && w.ActualHeight < open - 100 && covers.InMemory.Count == 0 && m.HasTrack && FindVisuals<MusicCover>(w).All(c => !c.IsVisible), $"the buttons and the volume work; it's smaller ({w.ActualHeight:0} px); no pictures in memory");
        Capture(w, Path.Combine(dir, "locked-window.png"));
        Press(w, Key.Q);
        Check(log, !popout.IsQueueOpen, "the queue can't be opened while locked");
        m.Volume = 45;
        Press(w, Key.N);
        Invoke1515(m, "OnState", 0, 10.0, 10.0);
        Capture(window, Path.Combine(dir, "locked-main.png"));
        Check(log, FindVisuals<VolumeBar>(window).Any(v => v.IsVisible), "the lock screen's controls have the volume too");
        var lockVm = (LockViewModel)vm.CurrentView!;
        lockVm.Password = Environment.GetCommandLineArgs().SkipWhile(a => a != "--debug-password").Skip(1).First();
        await lockVm.UnlockCommand.ExecuteAsync(null);
        await Until(() => vm.Shell != null, 50);
        await Task.Delay(900);
        Check(log, popout is { IsOpen: true, IsLocked: false, IsQueueOpen: true } && w.Title.Contains(m.Title) && FindVisuals<MusicCover>(w).Any(c => c.IsVisible && c.HasPicture), $"unlocked: “{w.Title}” again, with its picture");
        popout.AttachCommand.Execute(null);
        // Music a private tab, hidden
        popout.DetachCommand.Execute(null);
        await Task.Delay(400);
        privacy.SetTabPrivate("Music", true, quiet: true);
        await privacy.SetVisibleAsync(false);
        await Task.Delay(600);
        Check(log, !popout.IsOpen && !m.IsPlaying, "Music a hidden private tab: paused, and its window is gone");
        privacy.SetTabPrivate("Music", false, quiet: true);
        await privacy.SetVisibleAsync(true);
        await Task.Delay(500);
        Check(log, popout.IsOpen, "shown again: the window too");
        popout.AttachCommand.Execute(null);
        await privacy.SetVisibleAsync(false);
        await Task.Delay(400);
    }

    // ===== a big library =====

    private static async Task Big1515Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        vm.Shell!.NavigateTo("Dashboard");
        await Task.Delay(300);
        await vm.Shell.ForgetPageAsync("Music");
        await Clear1515Async();
        var store = Svc<DataStore>();
        var pictures = Enumerable.Range(0, 24).Select(Cover1515).ToList();
        var lists = Enumerable.Range(0, 10).Select(i => new MusicPlaylist { Name = $"Made-up list {i + 1}", SortOrder = i, Color = Palettes.Tags[i % 10].Key }).ToList();
        await store.AddRangeAsync(lists);
        string[] words = ["Lantern", "Harbour", "Moss", "Copper", "Ferry", "Kite", "Salt", "Rain", "Night", "Small"];
        await store.AddRangeAsync(Enumerable.Range(0, 3000).Select(i => new MusicTrack
        {
            YoutubeId = $"big{i:00000000}", Title = $"{words[i % 10]} {words[i / 10 % 10]} {i}", Artist = $"Made-up artist {i % 60}", Duration = 90 + i % 900, PlaylistId = lists[i % 10].Id, SortOrder = i / 10,
            Tags = i % 3 == 0 ? words[i % 7].ToLowerInvariant() : "", Thumbnail = pictures[i % 24], PlayCount = i % 11, CreatedAt = DateTime.Now.AddMinutes(-i)
        }));
        await store.WaitIdleAsync();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        vm.Shell.NavigateTo("Music", "all");
        MusicViewModel? page = null;
        await Until(() => (page = vm.Shell.GetPage<MusicViewModel>("Music"))?.Songs.Any() == true, 100);
        window.UpdateLayout();
        double opened = clock.Elapsed.TotalMilliseconds;
        var panel = FindVisuals<TilePanel>(window).First();
        Check(log, page!.Songs.Count() == 3000 && panel.InternalCount1515() < 60, $"3,000 songs: opened in {opened:0} ms, {panel.InternalCount1515()} rows made");
        Check(log, opened < 4000, $"quickly enough ({opened:0} ms)");
        async Task<double> Timed(Action act)
        {
            var c = System.Diagnostics.Stopwatch.StartNew();
            act();
            window.UpdateLayout();
            await window.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Loaded);
            return c.Elapsed.TotalMilliseconds;
        }
        await Task.Delay(700);
        double search = await Timed(() => page.Search = "harbour kite");
        int expected = Db1515().Count(t => new[] { "harbour", "kite" }.All(w => (t.Title + " " + t.Tags).Contains(w, StringComparison.OrdinalIgnoreCase)));
        Check(log, page.Songs.Count() == expected && expected > 50 && search < 400, $"searched in {search:0} ms ({page.Songs.Count()} of {expected} songs)");
        double clear = await Timed(() => page.ClearAllFiltersCommand.Execute(null));
        double tag = await Timed(() => page.ToggleTagCommand.Execute(page.Tags.First()));
        await Timed(() => page.ClearAllFiltersCommand.Execute(null));
        double sort = await Timed(() => page.SortBy = "title");
        double tiles = await Timed(() => page.SetLayoutCommand.Execute("tiles"));
        Check(log, new[] { clear, tag, sort, tiles }.All(x => x < 600), $"cleared {clear:0} ms, a tag {tag:0} ms, sorted {sort:0} ms, tiles {tiles:0} ms");
        var scroll = FindVisuals<ScrollViewer>(window).First(s => s.Name == "Scroll" && s.IsVisible);
        double worst = 0;
        for (int i = 1; i <= 20; i++)
        {
            double ms = await Timed(() => scroll.ScrollToVerticalOffset(scroll.ScrollableHeight * i / 20));
            worst = Math.Max(worst, ms);
            await Task.Delay(40);
        }
        await Task.Delay(1500);
        var (count, bytes) = Svc<MusicCovers>().InMemory;
        Check(log, panel.Realized.Last == 2999 && panel.InternalCount1515() is > 8 and < 110 && bytes <= 40L << 20, $"to the end: {panel.InternalCount1515()} tiles made, the slowest step {worst:0} ms, {count} pictures ({bytes / 1048576.0:0.0} MB) in memory");
        Check(log, FindVisuals<MusicCover>(panel).Where(c => c.IsVisible).Count(c => c.HasPicture) >= 8, "with their pictures");
        await Shot1515(window, dir, "big-tiles");
        // and what's made is what's in sight, all the way back up, in both looks
        foreach (var look in new[] { "tiles", "list" })
        {
            page.SetLayoutCommand.Execute(look);
            await Task.Delay(300);
            bool right = true;
            string wrong = "";
            foreach (var part in new[] { 1.0, 0.83, 0.5, 0.51, 0.2, 0.0, 0.03, 0.9 })
            {
                scroll.ScrollToVerticalOffset(scroll.ScrollableHeight * part);
                await Task.Delay(120);
                var songs = page.Songs.ToList();
                var shownNow = VisibleRows1515(panel);
                var (top, end) = (songs.IndexOf(shownNow.FirstOrDefault()!), songs.IndexOf(shownNow.LastOrDefault()!));
                bool ok = shownNow.Count > 8 && top >= 0 && end - top + 1 == shownNow.Count && (part < 1 || end == 2999) && (part > 0 || top == 0);
                if (!ok) { right = false; wrong = $"at {part:0%}: {shownNow.Count} shown, {top}–{end}"; }
            }
            Check(log, right, $"{look}: scrolled up and down, every place shows the songs that belong there{(wrong.Length > 0 ? " — " + wrong : "")}");
        }
        page.SetLayoutCommand.Execute("tiles");
        await Task.Delay(200);
        page.SetLayoutCommand.Execute("list");
        page.SortBy = "playlist";
        double group = await Timed(() => page.GroupBy = "artist");
        Check(log, page.Rows.OfType<MusicGroup>().Count() == 60 && group < 800, $"in groups by artist: {group:0} ms");
        page.GroupBy = "none";
        // a long playlist, scrolled down, dragged: the places above count
        var first = page.Playlists[0];
        page.OpenPlaylistCommand.Execute(first);
        await Task.Delay(500);
        // (1.5.19) opening a list scrolls it to the top once it's laid out, at Loaded priority — which can come after 500 ms
        // and undo a scroll made before it (seen on 2026-12-03, on old builds too): let the page finish opening first
        await window.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Loaded);
        scroll.ScrollToVerticalOffset(58 * 150);
        await Task.Delay(400);
        var shown = page.Songs.ToList();
        int from = panel.Realized.First + (panel.Realized.Last - panel.Realized.First) / 2;
        var moved = shown[from];
        await SimMouse.DragAsync(window, () => Spot1515(window, moved), () => { var e = Element1515(window, shown[from + 3]); return SimMouse.At(window, e, 260, e.ActualHeight * 0.9); });
        await Task.Delay(700);
        int now = page.Songs.ToList().IndexOf(moved);
        // (when it isn't in the middle: where the list and the panel were, and whether the panel held is the one in sight)
        string seen = from > 130 ? "" : $" — scroll {scroll.VerticalOffset:0} of {scroll.ExtentHeight:0} in {scroll.ViewportHeight:0} (in sight {scroll.IsVisible}),"
            + $" panel {panel.VerticalOffset:0} of {panel.ExtentHeight:0} (in sight {panel.IsVisible}, the one shown {ReferenceEquals(panel, FindVisuals<TilePanel>(window).FirstOrDefault(x => x.IsVisible))}), {shown.Count} songs";
        Check(log, from > 130 && now == from + 3, $"dragged in the middle of a long list: from place {from} to {now}{seen}");
        // everything at once
        page.SelectAll();
        Check(log, page.SelectedCount == 300, "300 selected");
        var target = page.Targets.First(t => t.Title == "Made-up list 2");
        clock.Restart();
        await page.MoveSelectedToCommand.ExecuteAsync(target);
        await Until(() => page.IsEmpty, 60);
        Check(log, page.IsEmpty && first.TrackCount == 0 && target.Playlist!.TrackCount == 600, $"300 songs moved in {clock.Elapsed.TotalMilliseconds:0} ms");
        clock.Restart();
        await Undo1515(page);
        await Until(() => page.Songs.Count() == 300, 60);
        Check(log, page.Songs.Count() == 300 && target.Playlist!.TrackCount == 300, $"and back in {clock.Elapsed.TotalMilliseconds:0} ms");
        page.PlayAllCommand.Execute(null);
        Check(log, Svc<MusicService>().Queue.Count == 300, "they all play");
        await vm.Shell.ForgetPageAsync("Music");
        vm.Shell.NavigateTo("Dashboard");
        await Task.Delay(300);
        await Clear1515Async();
    }

    /// <summary>The songs whose rows (or tiles) are in sight, in reading order — each checked to show its own title.</summary>
    private static List<MusicRow> VisibleRows1515(TilePanel panel) =>
        Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(panel)).Select(i => (FrameworkElement)VisualTreeHelper.GetChild(panel, i))
            .Select(e => (Element: e, At: e.TranslatePoint(new Point(), panel), Row: (e as ContentPresenter)?.Content as MusicRow))
            .Where(x => x.Row != null && x.At.Y + x.Element.ActualHeight > 0 && x.At.Y < panel.ActualHeight && FindVisuals<TextBlock>(x.Element).Any(t => t.Text == x.Row!.Track.DisplayTitle))
            .OrderBy(x => x.At.Y).ThenBy(x => x.At.X).Select(x => x.Row!).ToList();

    private static int InternalCount1515(this TilePanel panel) => VisualTreeHelper.GetChildrenCount(panel);

    // ===== online: two real videos, with the sound off at the browser =====

    private static async Task V1515OnlineAsync(MainWindow window, MainWindowViewModel vm, string dir)
    {
        _fails = 0;
        var log = new StringBuilder();
        Directory.CreateDirectory(dir);
        var settings = Svc<SettingsService>().Current;
        settings.LockOnSessionLock = false;
        settings.LockOnMinimize = false;
        settings.AutoLockMinutes = 0;
        settings.OnlineFeatures = true;
        settings.HiddenTabs = "";
        settings.MusicDetached = false;
        var m = Svc<MusicService>();
        var popout = Svc<MusicWindowService>();
        var host = MainWindow.MusicHost!;
        async Task<string?> Ask(string js) => await host.EvalAsync(js);
        try
        {
            var core = await Muted1515Async();
            Check(log, core?.IsMuted == true, "the sound is off at the browser");
            await Clear1515Async();
            var store = Svc<DataStore>();
            var list = new MusicPlaylist { Name = "Probe" };
            await store.AddAsync(list);
            // the two used by earlier checks: Blender's Big Buck Bunny, and YouTube's first video (19 seconds)
            await store.AddRangeAsync(new[] { new MusicTrack { YoutubeId = "aqz-KE-bpKQ", Title = "YouTube track", PlaylistId = list.Id, SortOrder = 0 }, new MusicTrack { YoutubeId = "jNQXAC9IVRw", Title = "YouTube track", PlaylistId = list.Id, SortOrder = 1 } });
            m.Volume = 23;
            m.Shuffle = false;
            m.RepeatMode = "all";
            var page = await Music1515Async(vm);
            page.PlayAllCommand.Execute(null);
            await Until(() => m.IsPlaying && m.Position > 2, 200);
            await Task.Delay(1500);
            var v = await Ask("player.getVolume()");
            Check(log, m.Position > 2 && v == "23", $"the first song plays at the volume that was set: 23 → {v}");
            Check(log, m.Title.Contains("Bunny", StringComparison.OrdinalIgnoreCase) && Db1515().First().Title.Contains("Bunny", StringComparison.OrdinalIgnoreCase), $"its title came in: {m.Title}");
            m.Volume = 41;
            await Task.Delay(700);
            Check(log, await Ask("player.getVolume()") == "41", "the bar moves it");
            m.ToggleMuteCommand.Execute(null);
            await Task.Delay(700);
            Check(log, await Ask("player.getVolume()") == "0", "muted: 0");
            m.ToggleMuteCommand.Execute(null);
            await Task.Delay(700);
            Check(log, await Ask("player.getVolume()") == "41", "and back to 41");
            // changed in YouTube's own controls
            await Task.Delay(3500);
            await Ask("player.setVolume(66)");
            await Until(() => Math.Abs(m.Volume - 66) < 1, 80);
            Check(log, Math.Abs(m.Volume - 66) < 1 && !m.IsMuted, $"changed inside YouTube's player: the bars follow ({m.Volume})");
            m.SetSpeedCommand.Execute(1.5);
            await Task.Delay(900);
            Check(log, await Ask("player.getPlaybackRate()") == "1.5", "speed 1.5×");
            m.SetSpeedCommand.Execute(1.0);
            m.SeekFraction(0.5);
            await Task.Delay(2500);
            Check(log, m.Position > m.Duration * 0.45, $"seeking: {m.PositionText} of {m.DurationText}");

            // detaching doesn't interrupt; the main window minimized, the next song starts
            double before = m.Position;
            popout.DetachCommand.Execute(null);
            await Task.Delay(3000);
            Check(log, popout.IsOpen && m.IsPlaying && m.Position > before + 1.5, $"detached while it plays: {before:0.0} → {m.Position:0.0} s, no gap");
            if (popout.Window is { } w) Capture(w, Path.Combine(dir, "online-window.png"));
            window.WindowState = WindowState.Minimized;
            await Task.Delay(1500);
            m.Next();
            await Until(() => m.IsPlaying && m.Position > 2 && m.Duration is > 10 and < 40, 150);
            Check(log, m.Position > 2 && popout.Window!.IsVisible, $"Satchel minimized: the next song plays ({m.Title}, {m.PositionText}), the window stays");
            await Task.Delay(700);
            Check(log, await Ask("player.getVolume()") == "66", "at the same volume");
            // the short one ends by itself: counted, and on to the next
            await Until(() => m.Title.Contains("Bunny", StringComparison.OrdinalIgnoreCase) && m.IsPlaying && m.Position > 1, 300);
            await Task.Delay(500);
            var zoo = Db1515().First(t => t.YoutubeId == "jNQXAC9IVRw");
            Check(log, m.Title.Contains("Bunny", StringComparison.OrdinalIgnoreCase) && zoo.PlayCount == 1 && zoo.Duration is > 10 and < 40, $"it ended: counted ({zoo.PlayCount}), {zoo.Duration} s, and on to {m.Title}");
            window.WindowState = WindowState.Normal;
            await Task.Delay(800);
            // the covers come from YouTube, and are kept
            await Until(() => Db1515().All(t => t.Thumbnail != null), 100);
            Check(log, Db1515().All(t => t.Thumbnail is { Length: > 1000 }), "the pictures were fetched and kept");
            // the video over the cover, and back
            popout.AttachCommand.Execute(null);
            page.ShowVideo = true;
            await Task.Delay(1500);
            Check(log, host.IsShown, "the video shows over the cover");
            page.IsCardFolded = true;
            await Task.Delay(700);
            Check(log, !host.IsShown && m.IsPlaying, "the card folded: the video steps aside, the music goes on");
            page.IsCardFolded = false;
            await Task.Delay(700);
            Check(log, host.IsShown, "unfolded: it's back");
            var add = page.OpenAddCommand.ExecuteAsync(null);
            await Task.Delay(900);
            var web = host.Children.OfType<Microsoft.Web.WebView2.Wpf.WebView2>().First();
            Check(log, web.ActualWidth <= 1.5, $"Add music open: the video doesn't cover it ({web.ActualWidth:0} px)");
            (await Dialog1411<MusicAddDialogViewModel>())?.DoneCommand.Execute(null);
            await add;
            page.ShowVideo = false;
            // a whole playlist, and one song of it already there
            page.AddText = "https://www.youtube.com/playlist?list=PL8dPuuaLjXtPAJr1ysd5yGIyiSFuh0mIL";
            await page.AddLinksCommand.ExecuteAsync(null);
            var made = page.Playlists.Last();
            Check(log, made.TrackCount > 10 && page.Selected?.Id == made.Id && page.Songs.Count() == made.TrackCount, $"a whole playlist: “{made.Name}”, {made.TrackCount} tracks");
            page.MenuRow = page.Songs.First();
            await page.MoveToCommand.ExecuteAsync(page.Targets.First(t => t.Title == "Probe"));
            await Task.Delay(500);
            int left = made.TrackCount;
            await page.RefreshFromSourceCommand.ExecuteAsync(made);
            await Task.Delay(700);
            Check(log, made.TrackCount == left, $"one moved away, then refreshed from YouTube: it stays away ({left} tracks)");
        }
        catch (Exception ex) { Check(log, false, "threw: " + ex); }
        finally
        {
            window.WindowState = WindowState.Normal;
            popout.AttachCommand.Execute(null);
            m.Stop();
        }
        log.AppendLine(_fails == 0 ? "ALL PASSED" : $"{_fails} FAILED");
        File.WriteAllText(Path.Combine(dir, "v1515-online.txt"), log.ToString());
    }

    // ===== opened on data made by 1.5.14 =====

    /// <summary>Data as 1.5.14 leaves it: made-up songs, in tables without the new columns (run before --debug-v1515-upgrade, on the same folder).</summary>
    private static async Task V1515BeforeAsync(MainWindow window, MainWindowViewModel vm, string dir)
    {
        Directory.CreateDirectory(dir);
        Svc<SettingsService>().Current.OnlineFeatures = false;
        vm.Shell!.NavigateTo("Dashboard");
        await Clear1515Async();
        await Seed1515Async();
        await Svc<DataStore>().WaitIdleAsync();
        await Svc<DataStore>().RunAsync(db =>
        {
            foreach (var (table, column) in new[] { ("MusicPlaylists", "LeftOut"), ("MusicTracks", "CustomTitle"), ("MusicTracks", "CustomArtist"), ("MusicTracks", "Tags") })
                db.Database.ExecuteSqlRaw("ALTER TABLE \"" + table + "\" DROP COLUMN \"" + column + "\"");
        });
        File.WriteAllText(Path.Combine(dir, "before.txt"), "made");
        // at once: nothing may read those tables any more
        Environment.Exit(0);
    }

    private static async Task V1515UpgradeAsync(MainWindow window, MainWindowViewModel vm, string dir)
    {
        _fails = 0;
        var log = new StringBuilder();
        Directory.CreateDirectory(dir);
        var applied = DatabaseInitializer.AppliedChanges;
        string[] columns = ["\"CustomTitle\"", "\"CustomArtist\"", "\"Tags\"", "\"LeftOut\""];
        Check(log, columns.All(c => applied.Any(a => a.Contains("\"Music", StringComparison.Ordinal) && a.Contains(c, StringComparison.Ordinal)))
                   && applied.All(a => a.StartsWith("ALTER TABLE \"Music", StringComparison.OrdinalIgnoreCase) && a.Contains("ADD COLUMN", StringComparison.OrdinalIgnoreCase)) && applied.Count == 4,
            $"the database gets the new columns, and only those ({applied.Count}: {string.Join(" | ", applied)})");
        var settings = Svc<SettingsService>().Current;
        Check(log, settings is { MusicConfirmDeletes: true, VideoConfirmDeletes: true, MusicDetached: false, MusicLayout: "list", MusicSort: "custom" }, "the new settings start as they should");
        try
        {
            settings.OnlineFeatures = false;
            settings.LockOnSessionLock = false;
            var rows = Db1515();
            Check(log, rows.Count >= 2 && rows.All(t => t.Title.Length > 3 && t is { CustomTitle: "", CustomArtist: "", Tags: "" } && t.DisplayTitle == t.Title), $"the songs from 1.5.14 are there as they were: {string.Join(" · ", rows.Select(t => t.DisplayTitle))}");
            var page = await Music1515Async(vm);
            Check(log, page.IsPlaylist && page.Songs.Count() == rows.Count(t => t.PlaylistId == page.Selected?.Id) && page.Songs.Any(), $"Music opens at the first playlist: {page.Selected?.Name}, {page.HeaderInfo}");
            await Svc<MusicService>().EditSongsAsync([new SongEdit(rows[0].YoutubeId, "A name of my own", null, "old, kept")]);
            await Task.Delay(300);
            Check(log, page.Songs.First(r => r.Track.YoutubeId == rows[0].YoutubeId).Track is { DisplayTitle: "A name of my own" } && page.SideTags.Count == 2, "and can be renamed and tagged");
            page.OpenAllCommand.Execute(null);
            page.SetLayoutCommand.Execute("tiles");
            await Task.Delay(900);
            Check(log, page.Songs.Any() && FindVisuals<MusicCover>(FindVisuals<TilePanel>(window).First()).Any(c => c.HasPicture), "All tracks, as tiles, with the pictures 1.5.14 kept");
            await Shot1515(window, dir, "upgrade");
        }
        catch (Exception ex) { Check(log, false, "threw: " + ex); }
        log.AppendLine(_fails == 0 ? "ALL PASSED" : $"{_fails} FAILED");
        File.WriteAllText(Path.Combine(dir, "v1515-upgrade.txt"), log.ToString());
    }
}
#endif
