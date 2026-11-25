#if DEBUG
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Threading;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels;

namespace Satchel;

/// <summary>
/// Version 1.5.0 checks. <c>--debug-v150-perf &lt;dir&gt;</c> times what the user found slow ("i was working on a checklist and
/// it was sluggish"): typing in a long checklist note, ticking items, typing in a rich-text checklist, and what the UI thread
/// does while nothing happens. Each keystroke is timed until the UI thread is idle again (input, bindings, layout and the
/// render pass), so the numbers before and after a change can be compared. Made-up content only.
/// </summary>
internal static partial class DebugAutomation
{
    /// <summary>Time spent running dispatcher operations (the UI thread's work), counted while it's attached.</summary>
    private sealed class BusyMeter150 : IDisposable
    {
        private readonly Dispatcher _dispatcher;
        private readonly Dictionary<DispatcherOperation, long> _started = [];
        public double Ms { get; private set; }
        public int Operations { get; private set; }
        public readonly Dictionary<DispatcherPriority, (int Count, double Ms)> ByPriority = [];

        public BusyMeter150(Dispatcher dispatcher)
        {
            _dispatcher = dispatcher;
            dispatcher.Hooks.OperationStarted += OnStarted;
            dispatcher.Hooks.OperationCompleted += OnDone;
            dispatcher.Hooks.OperationAborted += OnDone;
        }

        private void OnStarted(object? sender, DispatcherHookEventArgs e) => _started[e.Operation] = Stopwatch.GetTimestamp();

        private void OnDone(object? sender, DispatcherHookEventArgs e)
        {
            if (!_started.Remove(e.Operation, out var t)) return;
            double ms = Stopwatch.GetElapsedTime(t).TotalMilliseconds;
            Ms += ms;
            Operations++;
            var had = ByPriority.GetValueOrDefault(e.Operation.Priority);
            ByPriority[e.Operation.Priority] = (had.Count + 1, had.Ms + ms);
        }

        public string Text => $"{Ms:0} ms in {Operations} operations ({string.Join(", ", ByPriority.OrderByDescending(p => p.Value.Ms).Take(4).Select(p => $"{p.Key} {p.Value.Count}× {p.Value.Ms:0} ms"))})";

        public void Dispose()
        {
            _dispatcher.Hooks.OperationStarted -= OnStarted;
            _dispatcher.Hooks.OperationCompleted -= OnDone;
            _dispatcher.Hooks.OperationAborted -= OnDone;
        }
    }

    /// <summary>Until the UI thread has nothing left to do above idle (bindings, layout and rendering included).</summary>
    private static async Task Idle150()
    {
        var idle = Application.Current.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle).Task;
        if (await Task.WhenAny(idle, Task.Delay(4000)) != idle) _idleTimeouts150++;
    }

    private static int _idleTimeouts150;

    /// <summary>
    /// The work a change causes on the UI thread: layout now, then until the next frame's render pass has run (Loaded comes
    /// right after Render). Waiting for "idle" instead measured ~220 ms even with no change on the hidden desktop (idle work
    /// goes one item per timer tick there), which hid the real costs.
    /// </summary>
    private static async Task Frame150(Window window)
    {
        window.UpdateLayout();
        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Loaded);
        window.UpdateLayout();
        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Loaded);
    }

    private static string Stats150(List<double> ms) =>
        ms.Count == 0 ? "no samples" : $"median {Pct150(ms, 0.5):0.0} ms · p90 {Pct150(ms, 0.9):0.0} · max {ms.Max():0.0} · total {ms.Sum():0} ms for {ms.Count}";

    private static double Pct150(List<double> ms, double p)
    {
        var sorted = ms.OrderBy(x => x).ToList();
        return sorted[Math.Clamp((int)Math.Ceiling(p * sorted.Count) - 1, 0, sorted.Count - 1)];
    }

    /// <summary>A checklist of <paramref name="tops"/> top items, each with a few sub-items (some of those with their own).</summary>
    private static List<ChecklistItem> BigChecklist150(int tops)
    {
        var words = "Buy check call fix book plan pack clean order send renew pay sort write read file print move test back".Split(' ');
        var things = "winter tyres|the boiler|insurance papers|a new router|dentist visit|train tickets|the garage|gift for Ana|tax return|passport photos|old laptop|garden tools|bike lights|team notes|photo backup|car service"
            .Split('|');
        var list = new List<ChecklistItem>();
        var rng = new Random(150);
        for (int i = 0; i < tops; i++)
        {
            list.Add(new ChecklistItem { Text = $"{words[rng.Next(words.Length)]} {things[rng.Next(things.Length)]} ({i + 1})", IsChecked = i % 7 == 6 });
            int subs = rng.Next(0, 4);
            for (int s = 0; s < subs; s++)
            {
                list.Add(new ChecklistItem { Text = $"{words[rng.Next(words.Length)]} {things[rng.Next(things.Length)]}", Indent = 1, IsChecked = rng.Next(4) == 0 });
                if (rng.Next(3) == 0) list.Add(new ChecklistItem { Text = $"detail {s + 1} of {things[rng.Next(things.Length)]}", Indent = 2 });
            }
        }
        return list;
    }

    /// <summary>Elements (or their transforms, brushes and effects) with an animation running, as "Type 'name' ← parents".</summary>
    private static IEnumerable<string> Animated150(DependencyObject root)
    {
        static string Path(DependencyObject d)
        {
            var parts = new List<string>();
            for (var p = d; p != null && parts.Count < 7; p = System.Windows.Media.VisualTreeHelper.GetParent(p))
                parts.Add(p is FrameworkElement { Name.Length: > 0 } f ? $"{p.GetType().Name}'{f.Name}'" : p.GetType().Name);
            return string.Join(" ← ", parts);
        }
        static bool Moving(object? o) => o is System.Windows.Media.Animation.IAnimatable a && a.HasAnimatedProperties;
        foreach (var d in FindVisuals<DependencyObject>(root))
        {
            if (d is not UIElement el || !el.IsVisible) continue;
            bool moving = el.HasAnimatedProperties || Moving(el.RenderTransform) || (el is FrameworkElement fe && Moving(fe.LayoutTransform))
                          || Moving(el.Effect) || (el is System.Windows.Shapes.Shape sh && (Moving(sh.Fill) || Moving(sh.Stroke)))
                          || (el is Border b && (Moving(b.Background) || Moving(b.BorderBrush))) || (el is Panel pn && Moving(pn.Background))
                          || (el.RenderTransform is System.Windows.Media.TransformGroup g && g.Children.Any(Moving));
            if (moving) yield return Path(d);
        }
    }

    private static async Task V150PerfAsync(MainWindow window, MainWindowViewModel vm, string dir)
    {
        var log = new StringBuilder();
        Directory.CreateDirectory(dir);
        window.WindowState = WindowState.Normal;
        window.Width = 1600;
        window.Height = 1000;
        var settings = Svc<SettingsService>();
        settings.Current.OnlineFeatures = false;
        settings.Current.NotesView = "Grid";
        settings.Current.AutoLockMinutes = 0; // a slow run must not lock the vault half way
        await Task.Delay(500);
        var store = Svc<DataStore>();
        void Save() => File.WriteAllText(Path.Combine(dir, "perf.txt"), log.ToString());

        // ----- notes: 150 made-up notes, some checklists, and one long checklist to work in -----
        var rng = new Random(15);
        var notes = new List<Note>();
        for (int i = 0; i < 150; i++)
        {
            if (i % 3 == 0)
            {
                var items = BigChecklist150(rng.Next(3, 9));
                notes.Add(new Note { Type = NoteType.Checklist, Title = $"Checklist {i}", Content = Note.SerializeItems(items), PlainText = string.Join("\n", items.Select(x => x.Text)), SortOrder = i });
            }
            else
            {
                var text = string.Join(" ", Enumerable.Range(0, rng.Next(20, 120)).Select(k => "lorem ipsum dolor sit amet consectetur".Split(' ')[k % 6]));
                notes.Add(new Note { Type = NoteType.Text, Title = $"Note {i}", PlainText = text, Content = text, SortOrder = i });
            }
        }
        var bigItems = BigChecklist150(90);
        var big = new Note { Type = NoteType.Checklist, Title = "Winter list", Content = Note.SerializeItems(bigItems), PlainText = string.Join("\n", bigItems.Select(x => x.Text)), SortOrder = -10 };
        notes.Insert(0, big);
        await store.AddRangeAsync(notes);
        log.AppendLine($"seeded {notes.Count} notes; the long checklist has {bigItems.Count} items");
        Save();

        foreach (var view in new[] { "Grid", "List" })
        {
            settings.Current.NotesView = view;
            var page = await PageAsync<NotesViewModel>(vm, "Notes", wait: 1200);
            page.IsGridView = view == "Grid";
            await page.LoadAsync();
            await Idle150();
            var note = page.PinnedNotes.Concat(page.OtherNotes).First(n => n.Title == "Winter list");
            await page.OpenAsync(note);
            await Task.Delay(800);
            await Idle150();
            var list = FindVisuals<ItemsControl>(window).FirstOrDefault(i => i.Name == "ItemsList" && i.IsVisible);
            if (list == null) { log.AppendLine("the checklist editor didn't open"); Save(); return; }
            var editor = page.Editor!;
            log.AppendLine($"== checklist note, notes list as {view} ({editor.Items.Count} items) ==");
            Save();

            // typing in the 4th item
            var item = editor.Items[3];
            var tb = list.ItemContainerGenerator.ContainerFromItem(item) is DependencyObject c ? FindVisuals<TextBox>(c).FirstOrDefault(t => t.Name == "text") : null;
            if (tb == null) { log.AppendLine("no text box for the item"); Save(); return; }
            tb.Focus();
            // where a keystroke's time goes: the item's text alone, saving the list as text, the note's content alone, a layout pass
            {
                var probe = new List<double>();
                for (int k = 0; k < 8; k++)
                {
                    var sw = Stopwatch.StartNew();
                    editor.Items[5].Text += "x";
                    await Frame150(window);
                    probe.Add(sw.Elapsed.TotalMilliseconds);
                }
                log.AppendLine($"  probe, an item's text set in code: {Stats150(probe)}");
                var sw2 = Stopwatch.StartNew();
                for (int k = 0; k < 20; k++) _ = Note.SerializeItems(editor.Items);
                log.AppendLine($"  probe, the list as JSON: {sw2.Elapsed.TotalMilliseconds / 20:0.00} ms");
                probe.Clear();
                var content = note.Content;
                for (int k = 0; k < 8; k++)
                {
                    var sw = Stopwatch.StartNew();
                    note.RefreshComputed();
                    await Frame150(window);
                    probe.Add(sw.Elapsed.TotalMilliseconds);
                }
                log.AppendLine($"  probe, the note's card refreshed (preview items): {Stats150(probe)}");
                probe.Clear();
                for (int k = 0; k < 8; k++)
                {
                    var sw = Stopwatch.StartNew();
                    editor.Items[5].SubProgress = k % 2 == 0 ? "1/2" : "";
                    await Frame150(window);
                    probe.Add(sw.Elapsed.TotalMilliseconds);
                }
                log.AppendLine($"  probe, a small change on one row (its counter): {Stats150(probe)}");
                // the same change split up: the change itself, a layout pass of the whole window, then until idle; and idle with no change
                {
                    var split = new List<string>();
                    for (int k = 0; k < 6; k++)
                    {
                        var sw = Stopwatch.StartNew();
                        editor.Items[5].SubProgress = k % 2 == 0 ? "1/2" : "";
                        double t1 = sw.Elapsed.TotalMilliseconds;
                        window.UpdateLayout();
                        double t2 = sw.Elapsed.TotalMilliseconds;
                        await Idle150();
                        double t3 = sw.Elapsed.TotalMilliseconds;
                        split.Add($"{t1:0.0}/{t2 - t1:0.0}/{t3 - t2:0.0}");
                    }
                    log.AppendLine($"  probe, change / window layout / until idle (ms): {string.Join("  ", split)}");
                    var none = new List<double>();
                    for (int k = 0; k < 6; k++)
                    {
                        var sw = Stopwatch.StartNew();
                        await Frame150(window);
                        none.Add(sw.Elapsed.TotalMilliseconds);
                    }
                    log.AppendLine($"  probe, a frame with no change: {Stats150(none)}");
                    // the editor hidden: is it the list of notes behind it?
                    var host = FindVisuals<ContentControl>(window).FirstOrDefault(cc => cc.Content is NoteEditorViewModel);
                    var notesList = FindVisuals<Controls.MasonryPanel>(window).FirstOrDefault(m => m.IsVisible);
                    if (notesList != null)
                    {
                        var vis = notesList.Visibility;
                        notesList.Visibility = Visibility.Collapsed;
                        await Idle150();
                        var hidden = new List<double>();
                        for (int k = 0; k < 6; k++)
                        {
                            var sw = Stopwatch.StartNew();
                            editor.Items[5].SubProgress = k % 2 == 0 ? "1/2" : "";
                            await Frame150(window);
                            hidden.Add(sw.Elapsed.TotalMilliseconds);
                        }
                        log.AppendLine($"  probe, the same change with the list of notes collapsed: {Stats150(hidden)}");
                        notesList.Visibility = vis;
                        await Idle150();
                    }
                }
                // who listens to a row, and what each one costs
                var field = typeof(CommunityToolkit.Mvvm.ComponentModel.ObservableObject).GetField("PropertyChanged", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                if (field?.GetValue(editor.Items[5]) is MulticastDelegate handlers)
                    foreach (var h in handlers.GetInvocationList())
                    {
                        var sw = Stopwatch.StartNew();
                        for (int k = 0; k < 4; k++) h.DynamicInvoke(editor.Items[5], new System.ComponentModel.PropertyChangedEventArgs(nameof(ChecklistItem.SubProgress)));
                        log.AppendLine($"    listener {h.Target?.GetType().FullName}.{h.Method.Name}: {sw.Elapsed.TotalMilliseconds / 4:0.00} ms");
                    }
                // the same for the note (the card in the list and the editor listen to it)
                if (field?.GetValue(note) is MulticastDelegate noteHandlers)
                    foreach (var h in noteHandlers.GetInvocationList())
                    {
                        var sw = Stopwatch.StartNew();
                        for (int k = 0; k < 4; k++) h.DynamicInvoke(note, new System.ComponentModel.PropertyChangedEventArgs(nameof(Note.PreviewItems)));
                        log.AppendLine($"    note listener {h.Target?.GetType().FullName}.{h.Method.Name}: {sw.Elapsed.TotalMilliseconds / 4:0.00} ms");
                    }
                // a property change nobody binds to
                {
                    var sw = Stopwatch.StartNew();
                    if (field?.GetValue(editor.Items[5]) is MulticastDelegate all)
                        for (int k = 0; k < 4; k++) all.DynamicInvoke(editor.Items[5], new System.ComponentModel.PropertyChangedEventArgs("NobodyListens"));
                    log.AppendLine($"    a change nobody binds to: {sw.Elapsed.TotalMilliseconds / 4:0.00} ms");
                }
                Save();
                probe.Clear();
                for (int k = 0; k < 8; k++)
                {
                    var sw = Stopwatch.StartNew();
                    list.InvalidateMeasure();
                    list.UpdateLayout();
                    probe.Add(sw.Elapsed.TotalMilliseconds);
                }
                log.AppendLine($"  probe, a layout pass of the list: {Stats150(probe)}");
                Save();
                if (Environment.GetCommandLineArgs().Contains("--debug-probe-only")) return;
            }
            var keys = new List<double>();
            using (var meter = new BusyMeter150(window.Dispatcher))
            {
                foreach (var ch in " and the spare wheel too, before the first snow")
                {
                    var sw = Stopwatch.StartNew();
                    tb.CaretIndex = tb.Text.Length;
                    tb.SelectedText = ch.ToString();
                    tb.CaretIndex = tb.Text.Length;
                    await Frame150(window);
                    keys.Add(sw.Elapsed.TotalMilliseconds);
                    await Task.Delay(60);
                }
                log.AppendLine($"  typing, per key: {Stats150(keys)}");
                log.AppendLine($"  UI thread while typing: {meter.Text}");
            }
            Save();
            // the save after the pause
            using (var meter = new BusyMeter150(window.Dispatcher))
            {
                var sw = Stopwatch.StartNew();
                bool saved = false;
                editor.Saved += () => saved = true;
                await Until(() => saved, 40);
                await Idle150();
                log.AppendLine($"  the save after the pause: {(saved ? "saved" : "NOT saved")} {sw.Elapsed.TotalMilliseconds:0} ms after; UI thread {meter.Text}");
            }
            // ticking ten items (everything under them follows; done ones move down)
            var ticks = new List<double>();
            using (var meter = new BusyMeter150(window.Dispatcher))
            {
                for (int k = 0; k < 3; k++)
                {
                    var target = editor.Items.Where(x => x.Indent == 0 && !x.IsChecked).Skip(2).FirstOrDefault();
                    if (target == null) break;
                    var sw = Stopwatch.StartNew();
                    target.IsChecked = true;
                    await Frame150(window);
                    ticks.Add(sw.Elapsed.TotalMilliseconds);
                    await Task.Delay(500);
                }
                log.AppendLine($"  ticking a top item: {Stats150(ticks)}");
                log.AppendLine($"  UI thread while ticking: {meter.Text}");
            }
            Save();
            // Enter: a new item, then type in it
            var enter = new List<double>();
            for (int k = 0; k < 5; k++)
            {
                var sw = Stopwatch.StartNew();
                var made = editor.InsertAfter(editor.Items[10 + k]);
                await Frame150(window);
                enter.Add(sw.Elapsed.TotalMilliseconds);
                await Task.Delay(100);
                made.Text = "new item " + k;
            }
            log.AppendLine($"  Enter (a new item): {Stats150(enter)}");
            // the same without the glide of the rows below (how much of it is the animation)
            {
                bool was = Core.Anim.Enabled;
                Core.Anim.Enabled = false;
                var still = new List<double>();
                for (int k = 0; k < 5; k++)
                {
                    var sw = Stopwatch.StartNew();
                    var made = editor.InsertAfter(editor.Items[20 + k]);
                    await Frame150(window);
                    still.Add(sw.Elapsed.TotalMilliseconds);
                    made.Text = "still item " + k;
                    await Task.Delay(100);
                }
                Core.Anim.Enabled = was;
                log.AppendLine($"  Enter with animations off: {Stats150(still)}");
            }
            await Idle150();
            await page.CloseEditorCommand.ExecuteAsync(null);
            await Task.Delay(900);
            Save();
        }

        // ----- a rich-text note with 200 checklist lines -----
        {
            var page = await PageAsync<NotesViewModel>(vm, "Notes", wait: 800);
            var text = new Note { Type = NoteType.Text, Title = "Rich checklist", SortOrder = -20 };
            await store.AddAsync(text);
            await page.LoadAsync();
            await page.OpenAsync(page.PinnedNotes.Concat(page.OtherNotes).First(n => n.Title == "Rich checklist"));
            await Task.Delay(900);
            var rich = FindVisuals<Controls.RichTextEditor>(window).FirstOrDefault(r => r.IsVisible);
            if (rich != null)
            {
                rich.Editor.Document.Blocks.Clear();
                foreach (var it in BigChecklist150(90)) rich.Editor.Document.Blocks.Add(Controls.RichTextEditor.CheckItem(it.Text, it.IsChecked, it.Indent));
                rich.Flush();
                await Task.Delay(1200);
                await Idle150();
                var para = rich.Editor.Document.Blocks.OfType<Paragraph>().Skip(3).First();
                rich.Editor.Focus();
                rich.Editor.CaretPosition = para.ContentEnd;
                var keys = new List<double>();
                using (var meter = new BusyMeter150(window.Dispatcher))
                {
                    foreach (var ch in " and the spare wheel too, before the first snow")
                    {
                        var sw = Stopwatch.StartNew();
                        rich.Editor.CaretPosition = para.ContentEnd;
                        rich.Editor.Selection.Text = ch.ToString();
                        await Frame150(window);
                        keys.Add(sw.Elapsed.TotalMilliseconds);
                        await Task.Delay(60);
                    }
                    log.AppendLine($"== rich-text checklist ({rich.Editor.Document.Blocks.Count} lines) ==");
                    log.AppendLine($"  typing, per key: {Stats150(keys)}");
                    log.AppendLine($"  UI thread while typing: {meter.Text}");
                }
                using (var meter = new BusyMeter150(window.Dispatcher))
                {
                    await Task.Delay(1500);
                    await Idle150();
                    log.AppendLine($"  the save after the pause: UI thread {meter.Text}");
                }
            }
            await page.CloseEditorCommand.ExecuteAsync(null);
            Save();
        }

        // ----- doing nothing, after a walk through the tabs -----
        foreach (var key in new[] { "Dashboard", "Today", "Videos", "Mail", "Money", "Calendar", "Tasks", "Board", "Notes" })
        {
            var sw = Stopwatch.StartNew();
            vm.Shell!.NavigateTo(key);
            await Task.Delay(100);
            await Idle150();
            log.AppendLine($"  open {key}: {sw.Elapsed.TotalMilliseconds:0} ms");
            await Task.Delay(400);
        }
        using (var meter = new BusyMeter150(window.Dispatcher))
        {
            await Task.Delay(15000);
            log.AppendLine($"== 15 s doing nothing on Notes: UI thread {meter.Text}");
        }
        // what's moving while nothing happens (an animation running somewhere keeps the window redrawing)
        foreach (var line in Animated150(window).Take(25)) log.AppendLine("  animating: " + line);
        log.AppendLine($"done ({_idleTimeouts150} waits for idle gave up after 4 s)");
        Save();
    }

    /// <summary>
    /// <c>--debug-v150-money-probe &lt;dir&gt;</c>: Money opened first thing after unlocking. When do the ledger and the bills
    /// arrive, is the database or the UI thread what's slow, and are the bill rows visible once they're there?
    /// </summary>
    private static async Task MoneyProbe150Async(MainWindow window, MainWindowViewModel vm, string dir)
    {
        var log = new StringBuilder();
        var sw = Stopwatch.StartNew();
        void Save() => File.WriteAllText(Path.Combine(dir, "money-probe.txt"), log.ToString());
        var links = Svc<LedgerLinks>();
        // how quickly the database and the UI thread answer right now
        var t = Stopwatch.StartNew();
        int subs = await Svc<DataStore>().RunAsync(db => db.Subscriptions.Count());
        log.AppendLine($"{sw.ElapsedMilliseconds,6} ms: a database count took {t.ElapsedMilliseconds} ms ({subs} bills); links busy={links.IsBusy}");
        t.Restart();
        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Normal);
        log.AppendLine($"{sw.ElapsedMilliseconds,6} ms: the UI thread answered in {t.ElapsedMilliseconds} ms");
        var shell = vm.Shell!;
        shell.NavigateTo("Money");
        await Until(() => shell.GetPage<MoneyViewModel>("Money") != null, 100);
        var money = shell.GetPage<MoneyViewModel>("Money")!;
        log.AppendLine($"{sw.ElapsedMilliseconds,6} ms: page made, showing {money.Current?.Key ?? "(nothing yet)"}");
        bool data = false, bills = false;
        for (int i = 0; i < 600 && !(data && bills); i++)
        {
            if (!data && money.Data != null) { data = true; log.AppendLine($"{sw.ElapsedMilliseconds,6} ms: ledger loaded; links busy={links.IsBusy}"); }
            if (!bills && money.Bills.ActiveCount > 0) { bills = true; log.AppendLine($"{sw.ElapsedMilliseconds,6} ms: bills loaded ({money.Bills.Items.Count} rows)"); }
            await Task.Delay(100);
        }
        if (!(data && bills)) log.AppendLine($"{sw.ElapsedMilliseconds,6} ms: GAVE UP (ledger {data}, bills {bills})");
        money.Show("Bills");
        await Task.Delay(1500);
        var rows = FindVisuals<Satchel.Controls.AnimatedStackPanel>(window).Where(p => p.IsVisible && p.Children.Count > 0).ToList();
        foreach (var p in rows)
            log.AppendLine($"  a visible list of {p.Children.Count}: opacity {string.Join(" ", p.Children.Cast<UIElement>().Select(c => c.Opacity.ToString("0.##")))}");
        Capture(window, Path.Combine(dir, "money-probe.png"));
        log.AppendLine($"{sw.ElapsedMilliseconds,6} ms: done");
        Save();
    }

    /// <summary>
    /// <c>--debug-v150-db-probe &lt;dir&gt;</c>: the pages pass's order (a page every 1.4 s, twice round) while a watcher notes
    /// whoever holds the database for more than 300 ms, and how late each step of the UI thread's loop runs.
    /// </summary>
    private static async Task DbProbe150Async(MainWindow window, MainWindowViewModel vm, string dir)
    {
        var log = new StringBuilder();
        var sw = Stopwatch.StartNew();
        void Line(string text) { lock (log) log.AppendLine($"{sw.ElapsedMilliseconds,6} ms: {text}"); }
        void Save() { lock (log) File.WriteAllText(Path.Combine(dir, "db-probe.txt"), log.ToString()); }
        static string Short(string stack) => string.Join(" < ", stack.Split('\n').Select(l => l.Trim())
            .Where(l => l.Contains("Satchel.") && !l.Contains("Satchel.Data.DataStore") && !l.Contains("DebugAutomation"))
            .Select(l => l.Replace("at ", "").Split('(')[0]).Distinct().Take(5));
        var store = Svc<DataStore>();
        var links = Svc<LedgerLinks>();
        long probeStart = Stopwatch.GetTimestamp();
        DataStore.TraceHolders = true;
        bool stop = false;
        var seen = new Dictionary<string, double>();
        var watcher = Task.Run(async () =>
        {
            string? last = null;
            while (!Volatile.Read(ref stop))
            {
                var (who, ms) = store.CurrentHolder;
                if (who != null && ms > 300)
                {
                    var key = Short(who);
                    if (key != last) Line($"database held {ms:0} ms so far by: {key}");
                    last = key;
                    lock (seen) seen[key] = Math.Max(seen.GetValueOrDefault(key), ms);
                }
                else if (last != null) { last = null; }
                await Task.Delay(50);
            }
        });
        var shell = vm.Shell!;
        Line($"start; links busy={links.IsBusy}");
        foreach (var round in new[] { 1, 2 })
            foreach (var page in new[] { "Dashboard", "Notes", "Calendar", "Files", "Money", "Watching" })
            {
                var step = Stopwatch.StartNew();
                shell.NavigateTo(page);
                await Task.Delay(1400);
                var money = shell.GetPage<MoneyViewModel>("Money");
                var notes = shell.GetPage<NotesViewModel>("Notes");
                Line($"round {round} {page,-9} step {step.ElapsedMilliseconds} ms; links busy={links.IsBusy}; money ledger={(money?.Data != null)} bills={money?.Bills.ActiveCount}; notes={(notes == null ? -1 : notes.PinnedNotes.Count + notes.OtherNotes.Count)}");
                Save();
            }
        Volatile.Write(ref stop, true);
        await watcher;
        DataStore.TraceHolders = false;
        lock (seen) foreach (var (who, ms) in seen.OrderByDescending(kv => kv.Value)) log.AppendLine($"  longest hold {ms:0} ms: {who}");
        // every database call since tracing began (at start-up): when it asked, how long it waited, how long it held it
        long origin = probeStart;
        double Ms(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;
        var calls = DataStore.Calls.ToArray().OrderBy(c => c.Acquired).ToList();
        log.AppendLine($"== {calls.Count} database calls (times from the probe's start; negative = before it)");
        foreach (var c in calls)
        {
            double held = Ms(c.Released - c.Acquired), waited = Ms(c.Acquired - c.Called);
            if (held >= 40 || waited >= 400)
                log.AppendLine($"  {Ms(c.Acquired - origin),8:0} ms  held {held,6:0}  waited {waited,6:0}  {Short(c.Who)}");
        }
        log.AppendLine("== held in total, by caller");
        foreach (var g in calls.GroupBy(c => Short(c.Who)).Select(g => (Who: g.Key, N: g.Count(), Held: g.Sum(c => Ms(c.Released - c.Acquired)), Waited: g.Max(c => Ms(c.Acquired - c.Called))))
                     .OrderByDescending(x => x.Held).Take(25))
            log.AppendLine($"  {g.Held,7:0} ms in {g.N,3} calls (longest wait {g.Waited:0} ms): {g.Who}");
        Line("done");
        Save();
    }
}
#endif
