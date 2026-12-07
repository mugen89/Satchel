using System.Data.Common;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Threading;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Satchel.Services;

/// <summary>
/// Keeps tabs in their own windows in step with the rest of Satchel (2.0.0). It notes which tables each page reads as it
/// loads, and which tables are written and by whom: the page that was loading, or the page you clicked or typed in (what
/// follows from that — a save a moment later, an import — is still its doing). A moment after writes, the shell hears what
/// was written, and a page on screen that read any of it, written by another page, loads again. With no tab in its own
/// window, writes aren't even looked at.
/// </summary>
public static partial class DataChanges
{
    /// <summary>Written by nobody's page (before anything was clicked).</summary>
    public static readonly object Nobody = new();

    /// <summary>A page loading (what it reads is noted), what you do on a page, or quiet writes.</summary>
    private sealed class Scope(object? page, bool quiet, bool loading, bool upkeep = false, HashSet<string>? read = null)
    {
        public object? Page { get; } = page;
        public bool Quiet { get; } = quiet;
        public bool Loading { get; } = loading;
        /// <summary>2.0.0: nobody's edit (<see cref="DataChanges.Upkeep"/>).</summary>
        public bool Upkeep { get; } = upkeep;
        public HashSet<string> Read { get; } = read ?? new(StringComparer.OrdinalIgnoreCase);
    }

    private static readonly AsyncLocal<Scope?> Current = new();
    private static readonly ConditionalWeakTable<object, HashSet<string>> Reads = new();
    private static readonly object Gate = new();
    private static Dictionary<object, HashSet<string>> _pending = [];
    private static bool _kicked;
    private static long _first, _last;
    private static DispatcherTimer? _timer;
    /// <summary>The page you clicked or typed in last (for writes that come from nowhere in particular).</summary>
    private static volatile object? _lastPage;

    /// <summary>Tables nobody's page is about (settings and the like).</summary>
    private static readonly HashSet<string> Ignored = new(StringComparer.OrdinalIgnoreCase)
    {
        "KeyValues", "SecureValues", "sqlite_master", "sqlite_schema", "sqlite_sequence", "__EFMigrationsHistory", "SET"
    };

    /// <summary>A tab is in its own window, two are side by side, or something is pinned to the sidebar: writes are noted.</summary>
    public static bool Watching => _tabWindowsOpen || _sideBySide || _pinned;

    private static volatile bool _tabWindowsOpen, _sideBySide, _pinned;

    /// <summary>Tabs are in their own windows (<see cref="Services.TabWindowService"/>).</summary>
    public static bool TabWindowsOpen
    {
        get => _tabWindowsOpen;
        set => _tabWindowsOpen = value;
    }

    /// <summary>2.0.0: two tabs are side by side in the main window (the shell).</summary>
    public static bool SideBySide
    {
        get => _sideBySide;
        set => _sideBySide = value;
    }

    /// <summary>2.0.0: something is pinned to the sidebar (its title there follows a rename, the trash…).</summary>
    public static bool Pinned
    {
        get => _pinned;
        set => _pinned = value;
    }

    /// <summary>What was written, by whom (a page, or <see cref="Nobody"/>) — on the UI thread, once things have been quiet for a moment.</summary>
    public static event Action<IReadOnlyDictionary<object, HashSet<string>>>? Changed;

    /// <summary>
    /// 2.0.0: these tables were just written — always told, at once, on the database's thread (whoever did it, quiet or not;
    /// keep it quick). What keeps something read from them (the Tags tab's index) knows to read it again.
    /// </summary>
    public static event Action<IReadOnlySet<string>>? Wrote;

    /// <summary>Goes into every database context (<see cref="Data.AppDbContext"/>).</summary>
    public static IInterceptor Interceptor { get; } = new CommandWatcher();

    /// <summary>
    /// A page loads: its reads are noted, and what it writes meanwhile is its own doing. Quiet: what it writes is no news to
    /// anybody (a page loading again because of a change must never set off another page, which could set it off again).
    /// Gives the tables it read.
    /// </summary>
    public static async Task<IReadOnlySet<string>> LoadAsync(object page, bool quiet, Func<Task> load)
    {
        var scope = new Scope(page, quiet, loading: true);
        Current.Value = scope;
        await load();
        lock (Gate) return new HashSet<string>(scope.Read, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// You clicked or typed in a window showing this page: what follows from it is its doing — even a save a moment later, or
    /// an import that runs on while you're in another window. (Set as the input arrives; it stays until the next.)
    /// </summary>
    public static void Input(object? page)
    {
        if (page == null || !Watching) return;
        _lastPage = page;
        if (Current.Value is { Loading: false, Quiet: false } scope && ReferenceEquals(scope.Page, page)) return;
        Current.Value = new Scope(page, quiet: false, loading: false);
    }

    /// <summary>Writes that change nothing a page shows (a song's play count, where a video or a podcast got to): <c>using var _ = DataChanges.Quiet();</c></summary>
    public static IDisposable Quiet()
    {
        var before = Current.Value;
        Current.Value = new Scope(null, quiet: true, loading: false);
        return new Restore(before);
    }

    /// <summary>
    /// 2.0.0: writes that aren't anybody's edit — a refresh, a sync, the schedule a study session sets: <c>using var _ =
    /// DataChanges.Upkeep();</c>. "Recently changed" leaves them out; other windows hear of them as before (whose doing they
    /// are, and what a loading page reads, stay as they were).
    /// </summary>
    public static IDisposable Upkeep()
    {
        var before = Current.Value;
        Current.Value = new Scope(before?.Page, before?.Quiet ?? false, before?.Loading ?? false, upkeep: true, before?.Read);
        return new Restore(before);
    }

    /// <summary>2.0.0: what's written just now isn't anybody's edit: upkeep, quiet writes, or a page tidying up as it loads.</summary>
    public static bool IsUpkeep => Current.Value is { } scope && (scope.Upkeep || scope.Quiet || scope.Loading);

    private sealed class Restore(Scope? before) : IDisposable
    {
        public void Dispose() => Current.Value = before;
    }

    /// <summary>
    /// 2.0.0: the page shows what these tables hold, though it may not have read them itself as it loaded (the Tags tab reads
    /// through an index others share): a change to them brings it up to date as one to what it read would.
    /// </summary>
    public static void AlsoReads(object page, IEnumerable<string> tables)
    {
        lock (Gate)
        {
            var set = Reads.GetOrCreateValue(page);
            foreach (var table in tables) set.Add(table);
            if (Current.Value is { Loading: true } scope && ReferenceEquals(scope.Page, page)) scope.Read.UnionWith(tables);
        }
    }

    /// <summary>The tables the page has read as it loaded.</summary>
    public static IReadOnlySet<string> ReadsOf(object page)
    {
        lock (Gate) return Reads.TryGetValue(page, out var set) ? new HashSet<string>(set, StringComparer.OrdinalIgnoreCase) : [];
    }

    [GeneratedRegex(@"\b(?:INSERT\s+(?:OR\s+\w+\s+)?INTO|UPDATE|DELETE\s+FROM)\s+[""\[`]?(\w+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex WriteRx();

    [GeneratedRegex(@"\b(?:FROM|JOIN)\s+[""\[`]?(\w+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ReadRx();

    private static HashSet<string>? Tables(Regex rx, string sql)
    {
        HashSet<string>? found = null;
        foreach (Match m in rx.Matches(sql))
            if (!Ignored.Contains(m.Groups[1].Value)) (found ??= new(StringComparer.OrdinalIgnoreCase)).Add(m.Groups[1].Value);
        return found;
    }

    /// <summary>A command ran (on the database's thread).</summary>
    private static void Note(DbCommand command)
    {
        var scope = Current.Value;
        bool loading = scope is { Loading: true, Page: not null };
        bool writes = Watching && scope?.Quiet != true;
        bool told = Wrote != null;
        if (!loading && !writes && !told) return;
        string sql;
        try { sql = command.CommandText; }
        catch { return; }
        if (string.IsNullOrEmpty(sql)) return;
        if (loading && Tables(ReadRx(), sql) is { } read)
        {
            lock (Gate)
            {
                Reads.GetOrCreateValue(scope!.Page!).UnionWith(read);
                scope.Read.UnionWith(read);
            }
        }
        if (!writes && !told || IsRead(sql) || Tables(WriteRx(), sql) is not { } written) return;
        if (told)
        {
            try { Wrote?.Invoke(written); }
            catch (Exception ex) { App.Log("Telling of writes", ex); }
        }
        if (!writes) return;
        object by = scope?.Page ?? _lastPage ?? Nobody;
        bool kick;
        lock (Gate)
        {
            if (!_pending.TryGetValue(by, out var set)) _pending[by] = set = new(StringComparer.OrdinalIgnoreCase);
            set.UnionWith(written);
            _last = Environment.TickCount64;
            kick = !_kicked;
            if (kick) { _kicked = true; _first = _last; }
        }
        if (kick) Application.Current?.Dispatcher.BeginInvoke(DispatcherPriority.Background, StartTimer);
    }

    /// <summary>A plain read (most commands): no need to look for writes in it.</summary>
    private static bool IsRead(string sql) => sql.AsSpan().TrimStart().StartsWith("SELECT", StringComparison.OrdinalIgnoreCase);

    private static void StartTimer()
    {
        _timer ??= CreateTimer();
        _timer.Start();
    }

    private static DispatcherTimer CreateTimer()
    {
        var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(150) };
        timer.Tick += (_, _) => Tick();
        return timer;
    }

    /// <summary>Quiet for 500 ms (or busy for 3 s, as an import is): what was written is told.</summary>
    private static void Tick()
    {
        Dictionary<object, HashSet<string>> changes;
        lock (Gate)
        {
            long now = Environment.TickCount64;
            if (now - _last < 500 && now - _first < 3000) return;
            changes = _pending;
            _pending = [];
            _kicked = false;
        }
        _timer?.Stop();
        if (changes.Count == 0) return;
        try { Changed?.Invoke(changes); }
        catch (Exception ex) { App.Log("Tab windows in step", ex); }
    }

#if DEBUG
    /// <summary>Tests: what's waiting to be told is told now.</summary>
    internal static void FlushNow()
    {
        lock (Gate) _first = _last = 0;
        Tick();
    }
#endif

    private sealed class CommandWatcher : DbCommandInterceptor
    {
        public override DbDataReader ReaderExecuted(DbCommand command, CommandExecutedEventData eventData, DbDataReader result)
        {
            Note(command);
            return result;
        }

        public override ValueTask<DbDataReader> ReaderExecutedAsync(DbCommand command, CommandExecutedEventData eventData, DbDataReader result,
            CancellationToken cancellationToken = default)
        {
            Note(command);
            return ValueTask.FromResult(result);
        }

        public override int NonQueryExecuted(DbCommand command, CommandExecutedEventData eventData, int result)
        {
            Note(command);
            return result;
        }

        public override ValueTask<int> NonQueryExecutedAsync(DbCommand command, CommandExecutedEventData eventData, int result,
            CancellationToken cancellationToken = default)
        {
            Note(command);
            return ValueTask.FromResult(result);
        }

        public override object? ScalarExecuted(DbCommand command, CommandExecutedEventData eventData, object? result)
        {
            Note(command);
            return result;
        }

        public override ValueTask<object?> ScalarExecutedAsync(DbCommand command, CommandExecutedEventData eventData, object? result,
            CancellationToken cancellationToken = default)
        {
            Note(command);
            return ValueTask.FromResult(result);
        }
    }
}
