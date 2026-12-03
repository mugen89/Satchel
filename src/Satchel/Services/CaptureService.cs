using Microsoft.EntityFrameworkCore;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.ViewModels;

namespace Satchel.Services;

/// <summary>What was typed in quick capture and not saved: it's there again next time (for ten minutes, and not after a lock).</summary>
public sealed record CaptureDraft(bool IsTask, string Text, bool AddFrom, string? From, DateTime At);

/// <summary>What quick capture saved: a note or a task, and what to say ("Saved to Notes", "Added to Inbox · due Fri").</summary>
public sealed record CaptureResult(bool IsTask, int Id, string Message);

/// <summary>
/// 2.0.0: quick capture — a note or a task from any app (the keys, the tray's menu, Ctrl+K), in a small window of its own. One
/// window at a time. Saving needs the data: while Satchel is locked the same window asks for the password, saves, and Satchel
/// stays locked.
/// </summary>
public sealed class CaptureService
{
    private readonly DataStore _store;
    private readonly SettingsService _settings;
    private readonly SessionService _session;

    public CaptureService(DataStore store, SettingsService settings, SessionService session)
    {
        _store = store;
        _settings = settings;
        _session = session;
        // what you typed doesn't outlive a lock
        session.Locked += () => Draft = null;
    }

    public SessionService Session => _session;
    public SettingsService Settings => _settings;

    /// <summary>The window, while it's open.</summary>
    public Views.CaptureWindow? Window { get; private set; }

    /// <summary>What was typed and not saved.</summary>
    public CaptureDraft? Draft { get; set; }

    /// <summary>A note or a task was saved (the tabs showing them catch up).</summary>
    public event Action<CaptureResult>? Saved;

#if DEBUG
    /// <summary>Tests: the view model of the window that opened last.</summary>
    internal CaptureViewModel? LastOpened { get; private set; }
#endif

    /// <summary>Opens quick capture: "note", "task", or null for the kind used last. From: the window that was in front.</summary>
    public void Open(string? kind = null, string? from = null)
    {
        bool isTask = (kind ?? _settings.Current.CaptureKind) == "task";
        if (Window is { } open)
        {
            if (kind != null) open.Vm.IsTask = isTask;
            open.BringForward();
            return;
        }
        var draft = Draft is { } d && DateTime.Now - d.At < TimeSpan.FromMinutes(10) ? d : null;
        Draft = null;
        var vm = new CaptureViewModel(this, kind == null && draft != null ? draft.IsTask : isTask, from ?? draft?.From, draft);
#if DEBUG
        LastOpened = vm;
#endif
        var window = new Views.CaptureWindow(vm);
        Window = window;
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(Window, window)) Window = null;
            vm.KeepDraft();
        };
        window.Show();
        window.BringForward();
    }

    /// <summary>The task lists' names, for reading "#home" in a task (none while locked: they're encrypted).</summary>
    public async Task<IReadOnlyList<string>> ListNamesAsync() =>
        Security.Crypto.IsUnlocked ? await _store.RunAsync(db => db.TaskLists.AsNoTracking().Select(l => l.Name).ToList()) : [];

    /// <summary>"📅 Fri 17:30   ⚑ High   ☰ Home   #car   🔁 every week": how a task line is read.</summary>
    public static string Preview(string line, IEnumerable<string> lists)
    {
        if (string.IsNullOrWhiteSpace(line)) return "";
        var (rule, rest, firstDue) = TaskRepeat.ParseQuickAdd(line);
        var p = TaskParser.Parse(rest, lists);
        var parts = new List<string>();
        var due = p.Due ?? firstDue;
        if (due.HasValue) parts.Add("📅 " + (p.HasTime ? $"{Format.FriendlyDay(due.Value)} {Format.Time(due.Value)}" : Format.FriendlyDay(due.Value)));
        if (p.Priority != TaskPriority.None) parts.Add("⚑ " + p.Priority);
        if (p.ListName != null) parts.Add("☰ " + p.ListName);
        parts.AddRange(p.Tags.Select(t => "#" + t));
        if (rule.Length > 0) parts.Add("🔁 " + TaskRepeat.Describe(rule));
        return string.Join("   ", parts);
    }

    /// <summary>
    /// Saves a note (the first line is its title) or a task (the first line, read as in Tasks: dates, !priority, #list, "every
    /// monday"; more lines are its notes). From: the other app's window, added at the end.
    /// </summary>
    public async Task<CaptureResult> SaveAsync(bool isTask, string text, string? from)
    {
        var lines = text.Replace("\r\n", "\n").Trim().Split('\n');
        var first = lines[0].Trim();
        var more = string.Join("\n", lines.Skip(1)).Trim();
        var fromLine = string.IsNullOrWhiteSpace(from) ? "" : "From: " + from.Trim();
        CaptureResult result;
        if (isTask)
        {
            var lists = await _store.RunAsync(db => db.TaskLists.AsNoTracking().ToList());
            var (rule, rest, firstDue) = TaskRepeat.ParseQuickAdd(first);
            var parsed = TaskParser.Parse(rest, lists.Select(l => l.Name));
            int? listId = parsed.ListName != null ? lists.First(l => l.Name == parsed.ListName).Id : null;
            var due = parsed.Due ?? firstDue;
            if (due == null && rule.Length > 0) due = DateTime.Today;
            var task = new TaskItem
            {
                Title = parsed.Title.Length > 0 ? parsed.Title : first,
                ListId = listId,
                DueDate = due,
                DueHasTime = parsed.HasTime,
                Priority = parsed.Priority,
                Tags = string.Join(", ", parsed.Tags),
                Repeat = rule,
                Notes = string.Join("\n\n", new[] { more, fromLine }.Where(s => s.Length > 0)),
                SortOrder = await _store.RunAsync(db => db.Tasks.Select(t => (double?)t.SortOrder).Min() ?? 0) - 1,
            };
            await _store.AddAsync(task);
            var list = listId == null ? "Inbox" : lists.First(l => l.Id == listId).Name;
            result = new CaptureResult(true, task.Id, $"Added to {list}" + (task.DueDate.HasValue ? $" · due {task.DueText}" : ""));
        }
        else
        {
            var title = first.Length > 60 ? first[..60].TrimEnd() + "…" : first;
            // a long first line keeps all its words in the note
            var body = string.Join("\n\n", new[] { first.Length > 60 ? first : "", more, fromLine }.Where(s => s.Length > 0));
            var note = new Note { Type = NoteType.Text, Title = title, Content = body, PlainText = body, SortOrder = -1, Tags = "quick" };
            await _store.AddAsync(note);
            result = new CaptureResult(false, note.Id, "Saved to Notes");
        }
        Saved?.Invoke(result);
        return result;
    }
}
