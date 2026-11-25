using System.Diagnostics;
using System.IO;
using System.Text;
using Satchel.Data;
using Satchel.Models;

namespace Satchel.Services;

/// <summary>A script running (or run) inside Satchel: what it wrote, how it ended, and how to stop it.</summary>
public sealed class ScriptRun
{
    private readonly StringBuilder _output = new();
    private readonly CancellationTokenSource _stop = new();

    internal ScriptRun(int itemId, string name)
    {
        ItemId = itemId;
        Name = name;
    }

    public int ItemId { get; }
    public string Name { get; }
    public DateTime Started { get; } = DateTime.Now;
    public bool IsRunning { get; internal set; } = true;
    /// <summary>Stop was pressed.</summary>
    public bool WasStopped { get; private set; }
    /// <summary>How it ended (null while running, when it couldn't start or was stopped).</summary>
    public int? ExitCode { get; internal set; }
    /// <summary>"Running…", "Finished in 0.4 s — code 0", "Stopped after 3.1 s".</summary>
    public string Status { get; internal set; } = "Running…";

    /// <summary>What it has written so far.</summary>
    public string Output
    {
        get { lock (_output) return _output.ToString(); }
    }

    internal CancellationToken Token => _stop.Token;

    /// <summary>The process it runs in (to end it at once when Satchel closes).</summary>
    internal Process? Process { get; set; }

    internal void Append(string line)
    {
        lock (_output)
        {
            if (_output.Length < 400_000) _output.AppendLine(line);
        }
    }

    internal void Stop()
    {
        if (!IsRunning) return;
        WasStopped = true;
        try { _stop.Cancel(); } catch (ObjectDisposedException) { }
    }
}

/// <summary>
/// Runs Software's scripts (1.5.11) for the Software tab and the dashboard's Scripts widget alike, so a script started in one
/// shows as running — with its output and Stop — in the other. It checks the script's file is there at this place, asks first
/// when the script says so (naming what it needs that isn't installed here), and runs it in a window of its own or inside
/// Satchel. When it ran at a place, and how it ended, is kept with the entry.
/// </summary>
public sealed class ScriptRunner
{
    private readonly DataStore _store;
    private readonly DialogService _dialogs;
    private readonly ToastService _toasts;
    private readonly Dictionary<int, ScriptRun> _running = [];
    private readonly Dictionary<int, ScriptRun> _last = [];
    /// <summary>When each entry last ran at each place this session (a copy read from the database just before may not have it yet).</summary>
    private readonly Dictionary<(int Item, int Place), (DateTime At, int? Code)> _records = [];

    public ScriptRunner(DataStore store, DialogService dialogs, ToastService toasts)
    {
        _store = store;
        _dialogs = dialogs;
        _toasts = toasts;
    }

    /// <summary>A run inside Satchel started, wrote something or ended (on the UI thread).</summary>
    public event Action<ScriptRun>? Changed;

    /// <summary>An entry ran at a place (its id, the place's id, when, the exit code — null until it ends): copies of it take that over.</summary>
    public event Action<int, int, DateTime, int?>? Recorded;

    /// <summary>A toast's "Show": the entry in Software, with its output.</summary>
    public event Action<int>? OpenRequested;

    public ScriptRun? RunningOf(int itemId) => _running.GetValueOrDefault(itemId);

    /// <summary>The last run inside Satchel that ended (kept while Satchel is open).</summary>
    public ScriptRun? LastOf(int itemId) => _last.GetValueOrDefault(itemId);

    public bool IsRunning(int itemId) => _running.ContainsKey(itemId);

    /// <summary>When the entry last ran at the place this session, and how it ended (null: not this session).</summary>
    public (DateTime At, int? Code)? RecordOf(int itemId, int placeId) => _records.TryGetValue((itemId, placeId), out var r) ? r : null;

    public void Stop(int itemId)
    {
        if (_running.TryGetValue(itemId, out var run)) run.Stop();
    }

    /// <summary>Satchel is closing: what still runs inside it is ended at once (with what it started).</summary>
    public void StopAll()
    {
        foreach (var run in _running.Values.ToList())
        {
            run.Stop();
            try { run.Process?.Kill(entireProcessTree: true); }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { }
        }
    }

    /// <summary>Forgets a finished run's output.</summary>
    public void ClearLast(int itemId)
    {
        if (_last.Remove(itemId, out var run)) Changed?.Invoke(run);
    }

    /// <summary>
    /// Runs an entry's script at a place (null = no place said yet): checks its file, asks first when it should, then opens a
    /// window or runs it inside Satchel — that is waited for. <paramref name="all"/> are the entries it may need (null: read
    /// from the database). False when it didn't start.
    /// </summary>
    public async Task<bool> RunAsync(SoftwareItem s, SoftwarePlace? place, IReadOnlyList<SoftwareItem>? all = null)
    {
        if (_running.ContainsKey(s.Id)) { _toasts.Info($"{s.DisplayName} is running already"); return false; }
        // 1.5.14: on a drive place's drive, at the letter it has on this computer
        var places = await PlacesAsync();
        // the drives plugged in now (one may have been plugged in a moment ago), looked at out of the way
        if (place is { IsDrive: true } || places.Any(p => p.IsDrive)) await Task.Run(() => SoftwareDrives.Connected(fresh: true));
        var file = SoftwareService.FileAt(s, place, places);
        if (place is { IsDrive: true } && SoftwareDrives.HasLetter(file) && SoftwareDrives.RootOf(place) == null)
        {
            _toasts.Warning($"{place.Name} isn't plugged into this computer — plug it in, or set its drive letter here (right-click {place.Name} under Places in Software)");
            return false;
        }
        var command = SoftwareService.RunCommandAt(s, file);
        bool hasFile = file.Length > 0 && SoftwareService.Exists(file);
        var at = place != null ? " at " + place.Name : "";
        if (command.Length == 0 && !hasFile)
        {
            _toasts.Warning(file.Length == 0 ? $"{s.DisplayName} has no file yet — pick it in Software with Browse"
                : $"{s.DisplayName}'s file ({Path.GetFileName(file)}) isn't there{at} — pick where it is now in Software");
            return false;
        }
        if (file.Length > 0 && !hasFile && command.Contains(file, StringComparison.OrdinalIgnoreCase))
        {
            _toasts.Warning($"{s.DisplayName}'s file ({Path.GetFileName(file)}) isn't there{at} — pick where it is now in Software (each place can have its own)");
            return false;
        }
        var folder = SoftwareService.FolderFor(s, file);
        bool window = s.RunInWindow || s.RunAsAdmin; // as administrator, Windows only lets it run in its own window
        if (s.AskBeforeRun)
        {
            // what it needs is installed on the computer — at the place this computer is at, even when the script is on a drive
            var computerAt = place is { IsDrive: true } ? places.FirstOrDefault(p => !p.IsDrive && p.Has(SoftwareService.ThisComputer)) : place;
            List<string> missing = computerAt == null ? [] : (await NeededAsync(s, all)).Where(x => MissingAt(x, computerAt, places)).Select(x => x.DisplayName).ToList();
            var what = command.Length > 0 ? command : $"{file} (with its program)";
            var message = $"{what}\n\nIn {folder}" + (window ? ", in a window of its own" : ", here in Satchel") + (s.RunAsAdmin ? ", as administrator" : "") + "."
                          + (missing.Count > 0 ? $"\n\nNot installed here: {string.Join(", ", missing)}." : "");
            if (!await _dialogs.ConfirmAsync($"Run {s.DisplayName}?", message, "Run")) return false;
        }
        await RecordAsync(s, place, DateTime.Now, null);
        if (command.Length == 0)
        {
            if (!SoftwareService.OpenWithItsProgram(file, folder)) { _toasts.Warning($"Windows has no program to open {Path.GetFileName(file)} with"); return false; }
            return true;
        }
        if (window)
        {
            if (SoftwareService.StartWindow(command, folder, s.RunAsAdmin, s.DisplayName) is { } p) { p.Dispose(); return true; }
            _toasts.Warning(s.RunAsAdmin ? "It didn't start (Windows' administrator question was answered no?)" : "The window couldn't be opened");
            return false;
        }
        await RunInsideAsync(s, place, command, folder);
        return true;
    }

    /// <summary>What a script needs (its libraries, a program), from the list given or the database.</summary>
    private async Task<IReadOnlyList<SoftwareItem>> NeededAsync(SoftwareItem s, IReadOnlyList<SoftwareItem>? all)
    {
        var ids = s.Uses;
        if (ids.Count == 0) return [];
        if (all != null) return ids.Select(id => all.FirstOrDefault(x => x.Id == id)).OfType<SoftwareItem>().ToList();
        try { return await _store.ListAsync<SoftwareItem>(q => q.Where(x => ids.Contains(x.Id))); }
        catch (Exception ex) { App.Log("Software: what a script needs", ex); return []; }
    }

    /// <summary>Not installed at the place (a script: its file isn't there).</summary>
    private static bool MissingAt(SoftwareItem x, SoftwarePlace place, IReadOnlyList<SoftwarePlace> places) => x.Kind == SoftwareKind.Script
        ? SoftwareService.FileAt(x, place, places) is { Length: > 0 } path && !SoftwareService.Exists(path)
        : x.IsFor(place.Id) && x.At(place.Id)?.Installed == false;

    /// <summary>The places (1.5.14: to find a drive place's drive); none when they can't be read.</summary>
    private async Task<IReadOnlyList<SoftwarePlace>> PlacesAsync()
    {
        try { return await _store.ListAsync<SoftwarePlace>(q => q.OrderBy(p => p.SortOrder)); }
        catch (Exception ex) { App.Log("Software: the places", ex); return []; }
    }

    /// <summary>A script run out of sight, its output kept as it comes; the exit code kept for the place.</summary>
    private async Task RunInsideAsync(SoftwareItem s, SoftwarePlace? place, string command, string folder)
    {
        var run = new ScriptRun(s.Id, s.DisplayName);
        _running[s.Id] = run;
        _last.Remove(s.Id);
        s.IsRunning = true;
        Changed?.Invoke(run);
        var dispatcher = System.Windows.Application.Current.Dispatcher;
        int pending = 0;
        void Line(string text)
        {
            run.Append(text);
            // what it writes is shown a few times a second at most, not once a line
            if (Interlocked.Exchange(ref pending, 1) == 0)
                dispatcher.BeginInvoke(() =>
                {
                    Interlocked.Exchange(ref pending, 0);
                    Changed?.Invoke(run);
                }, System.Windows.Threading.DispatcherPriority.Background);
        }
        var sw = Stopwatch.StartNew();
        int? code = await SoftwareService.RunHiddenAsync(command, folder, Line, null, run.Token, p => run.Process = p);
        sw.Stop();
        run.Process = null;
        _running.Remove(s.Id);
        run.IsRunning = false;
        run.ExitCode = run.WasStopped ? null : code;
        run.Status = run.WasStopped ? $"Stopped after {Seconds(sw.Elapsed)}"
            : code == null ? "Couldn't start" : $"Finished in {Seconds(sw.Elapsed)} — code {code}" + (code == 0 ? "" : " (something went wrong)");
        _last[s.Id] = run;
        s.IsRunning = false;
        if (run.ExitCode is int exit) await RecordAsync(s, place, DateTime.Now, exit);
        Changed?.Invoke(run);
        if (!run.WasStopped)
            _toasts.Show($"{s.DisplayName}: {run.Status.ToLowerInvariant()}", code == 0 ? ToastKind.Success : ToastKind.Warning, "Show", () => OpenRequested?.Invoke(s.Id), durationMs: 5000);
    }

    /// <summary>
    /// When it ran at the place and how it ended: on the copy given (its page saves it), then on the saved entry — the copy
    /// may be one nothing saves (the dashboard's) — and to the other copies (the Software tab's).
    /// </summary>
    private async Task RecordAsync(SoftwareItem s, SoftwarePlace? place, DateTime at, int? code)
    {
        if (place == null) return;
        _records[(s.Id, place.Id)] = (at, code);
        s.SetAt(place.Id, a => { a.RanAt = at; a.ExitCode = code; });
        Recorded?.Invoke(s.Id, place.Id, at, code);
        if (s.Id == 0) return;
        try
        {
            if (await _store.FindAsync<SoftwareItem>(s.Id) is not { } saved) return;
            saved.SetAt(place.Id, a => { a.RanAt = at; a.ExitCode = code; });
            await _store.SaveColumnsAsync(saved, [nameof(SoftwareItem.PlacesJson)]);
        }
        catch (Exception ex) { App.Log("Software: keeping a run", ex); }
    }

    public static string Seconds(TimeSpan t) => t.TotalSeconds < 60 ? $"{t.TotalSeconds:0.0} s" : $"{(int)t.TotalMinutes} min {t.Seconds} s";
}
