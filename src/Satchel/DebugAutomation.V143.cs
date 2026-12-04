#if DEBUG
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using Microsoft.Extensions.DependencyInjection;
using Satchel.Controls;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels;
using Satchel.ViewModels.Dialogs;
using Satchel.Views.Pages;

namespace Satchel;

/// <summary>
/// Version 1.4.3 checks: checklists with sub-levels (notes, text notes, board notes), the board (selecting several notes,
/// moving them together, the middle button, turning a board into a checklist), Spin &amp; Go sessions, and vault names.
/// </summary>
internal static partial class DebugAutomation
{
    private static async Task V143TestAsync(MainWindow window, MainWindowViewModel vm, string dir)
    {
        _fails = 0;
        var log = new StringBuilder();
        Directory.CreateDirectory(dir);
        window.WindowState = WindowState.Normal;
        window.Width = 1600;
        window.Height = 1000;
        await Task.Delay(500);
        log.AppendLine("Mouse: " + SimMouse.Prepare(window));
        foreach (var (name, part) in new (string, Func<Task>)[]
                 {
                     ("Checklist logic", () => { ChecklistLogic(log); return Task.CompletedTask; }),
                     ("Checklist notes", () => ChecklistNoteAsync(window, vm, dir, log)),
                     ("Checklists in text notes", () => RichChecklistAsync(window, vm, dir, log)),
                     ("Board", () => Board143Async(window, vm, dir, log)),
                     ("Spin & Go", () => SpinsAsync(window, vm, dir, log)),
                     ("Vault names", () => VaultNamesAsync(window, vm, dir, log)),
                 })
        {
            log.AppendLine($"== {name} ==");
            try { await part(); }
            catch (Exception ex) { Check(log, false, $"{name} threw: {ex}"); }
        }
        log.AppendLine(_fails == 0 ? "ALL PASSED" : $"{_fails} FAILED");
        File.WriteAllText(Path.Combine(dir, "v143.txt"), log.ToString());
    }

    private static string Shape(IEnumerable<ChecklistItem> items) =>
        string.Join(" | ", items.Select(i => $"{i.Indent}{(i.IsChecked ? "x" : "o")} {i.Text}"));

    private static string Outline(IEnumerable<ChecklistItem> items) =>
        string.Join(" | ", items.Select(i => new string('·', i.Indent) + i.Text));

    /// <summary>
    /// Typing without touching the real keyboard: the preview event goes through the app's own handlers (checklist boxes,
    /// the caret kept after a box); the character is then put where the caret is, as the text box would.
    /// </summary>
    private static void Type(RichTextBox target, string text)
    {
        foreach (var ch in text)
        {
            var preview = new TextCompositionEventArgs(Keyboard.PrimaryDevice, new TextComposition(InputManager.Current, target, ch.ToString()))
            {
                RoutedEvent = TextCompositionManager.PreviewTextInputEvent
            };
            target.RaiseEvent(preview);
            if (preview.Handled) continue;
            target.Selection.Text = ch.ToString();
            target.CaretPosition = target.Selection.End;
        }
    }

    private static void Press(UIElement target, Key key)
    {
        var source = PresentationSource.FromVisual(target) ?? throw new InvalidOperationException("not on screen");
        var preview = new KeyEventArgs(Keyboard.PrimaryDevice, source, Environment.TickCount, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
        target.RaiseEvent(preview);
        if (!preview.Handled) target.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, Environment.TickCount, key) { RoutedEvent = Keyboard.KeyDownEvent });
    }

    private static async Task<T?> WaitDialog<T>(DialogService dialogs) where T : DialogViewModel
    {
        for (int i = 0; i < 40; i++)
        {
            if (dialogs.Dialogs.OfType<T>().LastOrDefault() is { } d) return d;
            await Task.Delay(100);
        }
        return null;
    }

    private static async Task Until(Func<bool> done, int tries = 50)
    {
        for (int i = 0; i < tries && !done(); i++) await Task.Delay(100);
    }

    // ===== checklists: the rules =====

    private static void ChecklistLogic(StringBuilder log)
    {
        var items = ChecklistTree.Parse("- [ ] Groceries\n  - [x] Milk\n  - [ ] Eggs\n    - [ ] Free range\n- [ ] Hardware\n\t☑ Nails\n1. Call mum\n[x] Done thing\n\n");
        var shape = Shape(items);
        Check(log, shape == "0o Groceries | 1x Milk | 1o Eggs | 2o Free range | 0o Hardware | 1x Nails | 0o Call mum | 0x Done thing", $"a pasted list → {shape}");
        var list = new System.Collections.ObjectModel.ObservableCollection<ChecklistItem>(items.Take(4));
        list[0].IsChecked = true;
        ChecklistTree.Cascade(list, list[0]);
        Check(log, list.All(i => i.IsChecked), "ticking a parent ticks everything under it");
        list[3].IsChecked = false;
        ChecklistTree.Cascade(list, list[3]);
        Check(log, !list[2].IsChecked && !list[0].IsChecked && list[1].IsChecked, $"unticking a sub-item unticks the items above it, nothing else → {Shape(list)}");
        list[3].IsChecked = true;
        ChecklistTree.Cascade(list, list[3]);
        Check(log, list.All(i => i.IsChecked), "ticking the last open sub-item ticks its parents");
        list[1].IsChecked = false;
        ChecklistTree.Cascade(list, list[1]);
        ChecklistTree.UpdateProgress(list);
        Check(log, list[0].SubProgress == "1/2" && list[2].SubProgress == "1/1" && list[1].SubProgress == "", $"sub-item counts: {list[0].SubProgress}, {list[2].SubProgress}");
        var jumpy = new List<ChecklistItem> { new() { Text = "a", Indent = 2 }, new() { Text = "b", Indent = 4 }, new() { Text = "c", Indent = 1 } };
        ChecklistTree.Normalize(jumpy);
        Check(log, string.Join(",", jumpy.Select(i => i.Indent)) == "0,1,1", "levels never jump by more than one");
        var spaced = ChecklistTree.Parse("Top\n    Four spaces\n        Eight");
        Check(log, Shape(spaced) == "0o Top | 1o Four spaces | 2o Eight", $"4-space indents → {Shape(spaced)}");
        var under = ChecklistTree.Parse("x\ny", 1);
        Check(log, under.All(i => i.Indent == 1), "a base level puts pasted items a level in");
        var fresh = ChecklistTree.Parse("- [ ] Groceries\n  - [x] Milk");
        Check(log, ChecklistTree.ToText(fresh, true) == "- [ ] Groceries" + Environment.NewLine + "  - [x] Milk", "copied as indented text with boxes");
    }

    // ===== checklist notes =====

    private static async Task ChecklistNoteAsync(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var shell = vm.Shell!;
        shell.NavigateTo("Notes");
        await Task.Delay(1500);
        var notes = shell.GetPage<NotesViewModel>("Notes")!;
        await notes.NewNoteCommand.ExecuteAsync(NoteType.Checklist);
        await Task.Delay(600);
        var ed = notes.Editor!;
        Check(log, ed.IsChecklist, "New checklist opens a checklist note");
        ed.Note.Title = "Trip";
        ed.NewItemText = "Passports\n  Mine\n  Kids'\n    Renew Mia's\nBook the flights\n- [x] Pick dates";
        ed.AddItemCommand.Execute(null);
        Check(log, Shape(ed.Items) == "0o Passports | 1o Mine | 1o Kids' | 2o Renew Mia's | 0o Book the flights | 0x Pick dates", $"a pasted list keeps its levels → {Shape(ed.Items)}");
        Check(log, ed.NewItemText == "", "the add box is empty again");

        ed.Items[0].IsChecked = true;
        Check(log, Shape(ed.Items) == "0o Book the flights | 0x Pick dates | 0x Passports | 1x Mine | 1x Kids' | 2x Renew Mia's",
            $"ticking a parent ticks its sub-items, and the whole group moves down → {Shape(ed.Items)}");
        ed.Items.First(i => i.Text == "Renew Mia's").IsChecked = false;
        Check(log, Shape(ed.Items) == "0o Book the flights | 0o Passports | 1x Mine | 1o Kids' | 2o Renew Mia's | 0x Pick dates",
            $"unticking a sub-item re-opens its parents and the group comes back up → {Shape(ed.Items)}");
        var passports = ed.Items.First(i => i.Text == "Passports");
        Check(log, passports.SubProgress == "1/2" && ed.Items.First(i => i.Text == "Kids'").SubProgress == "0/1", $"parents count their sub-items: {passports.SubProgress}");

        ed.Indent(passports, 1);
        Check(log, Shape(ed.Items) == "0o Book the flights | 1o Passports | 2x Mine | 2o Kids' | 3o Renew Mia's | 0x Pick dates", $"Tab moves an item with everything under it → {Shape(ed.Items)}");
        ed.Indent(passports, 1);
        Check(log, passports.Indent == 1, "but never more than one level under the item above");
        ed.Indent(passports, -1);
        ed.RemoveItemCommand.Execute(ed.Items.First(i => i.Text == "Kids'"));
        Check(log, Shape(ed.Items) == "0o Book the flights | 0o Passports | 1x Mine | 1o Renew Mia's | 0x Pick dates", $"removing an item moves its sub-items up a level → {Shape(ed.Items)}");

        var made = ed.InsertAfter(passports);
        Check(log, ed.Items.IndexOf(made) == 2 && made.Indent == 1, "Enter on an item with sub-items starts a new first sub-item");
        ed.RemoveAndFocusPrevious(made);

        ed.ShiftNewItemIndent(1);
        ed.ShiftNewItemIndent(1);
        Check(log, ed.NewItemIndent == 1, "Tab in the add box: one level under the last item, at most");
        ed.NewItemText = "Choose seats";
        ed.AddItemCommand.Execute(null);
        var seats = ed.Items.Last();
        Check(log, seats.Text == "Choose seats" && seats.Indent == 1 && !ed.Items.First(i => i.Text == "Pick dates").IsChecked,
            "a new open sub-item under a done item re-opens it");
        Check(log, ed.NewItemIndent == 1, "the add box stays at that level for the next one");
        ed.UncheckAllCommand.Execute(null);
        Check(log, ed.Items.All(i => !i.IsChecked), "Uncheck all");
        await notes.FlushAsync();
        await Task.Delay(400);
        var saved = Note.ParseItems(ed.Note.Content);
        Check(log, Shape(saved) == Shape(ed.Items), $"saved with its levels → {Shape(saved)}");
        Check(log, !ed.Note.Content.Contains("SubProgress"), "the sub-item counts aren't saved");
        await Task.Delay(300);
        Capture(window, Path.Combine(dir, "1-checklist-note.png"));
    }

    // ===== checklists in rich text (text notes and board notes) =====

    private static async Task RichChecklistAsync(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var notes = vm.Shell!.GetPage<NotesViewModel>("Notes")!;
        await notes.NewNoteCommand.ExecuteAsync(NoteType.Text);
        await Task.Delay(800);
        notes.Editor!.Note.Title = "Packing";
        var rte = FindVisuals<RichTextEditor>(window).FirstOrDefault(r => r.IsVisible && r.ShowToolbar);
        Check(log, rte != null, "the text note's editor is there");
        if (rte == null) return;
        var doc = new FlowDocument();
        foreach (var (t, level) in new[] { ("Pack", 0), ("Clothes", 1), ("Shoes", 1), ("Socks", 2), ("Book", 0) }) doc.Blocks.Add(RichTextEditor.CheckItem(t, false, level));
        rte.ContentText = RichTextEditor.SerializeDocument(doc).Content;
        await Task.Delay(200);
        List<Paragraph> Paras() => rte.Editor.Document.Blocks.OfType<Paragraph>().ToList();
        string Done() => string.Join("", rte.ChecklistItems().Select(i => i.Done ? "x" : "o"));
        rte.ToggleCheck(Paras()[0]);
        Check(log, Done() == "xxxxo", $"ticking Pack ticks the lines under it → {Done()}");
        rte.ToggleCheck(Paras()[3]);
        Check(log, Done() == "oxooo", $"unticking Socks re-opens Shoes and Pack, not Clothes → {Done()}");
        rte.ToggleCheck(Paras()[3]);
        Check(log, Done() == "xxxxo", $"ticking it again ticks them back → {Done()}");

        // "[] " and "[x] " at the start of a line
        foreach (var start in new[] { "[]", "[x]" })
        {
            var p = new Paragraph(new Run(start));
            rte.Editor.Document.Blocks.Add(p);
            rte.Editor.CaretPosition = p.ContentEnd.GetInsertionPosition(LogicalDirection.Backward);
            Type(rte.Editor, " ");
        }
        var lines = rte.ChecklistItems();
        Check(log, lines.Count == 7 && !lines[5].Done && lines[6].Done && lines[5].Text == "" , $"typing [] or [x] and a space starts a checklist line ({lines.Count} lines)");
        Type(rte.Editor, "Charger");
        Check(log, rte.ChecklistItems()[6].Text == "Charger", $"and typing goes after the box: “{rte.ChecklistItems()[6].Text}”");

        // Tab: Book goes under Pack (one level under the line above at most), and Pack is open again
        var book = Paras()[4];
        string Levels() => string.Join(" | ", RichTextEditor.Outline(RichTextEditor.SerializeDocument(rte.Editor.Document).Content, "")
            .Select(l => $"{l.Level}{(l.Done ? "x" : "o")} {l.Text}"));
        rte.Editor.CaretPosition = book.ContentEnd.GetInsertionPosition(LogicalDirection.Backward);
        Press(rte.Editor, Key.Tab);
        Check(log, Levels().StartsWith("0o Pack | 1x Clothes | 1x Shoes | 2x Socks | 1o Book"), $"Tab puts Book under Pack, which is open again → {Levels()}");
        Press(rte.Editor, Key.Tab);
        Press(rte.Editor, Key.Tab);
        Press(rte.Editor, Key.Tab); // no deeper than one under the line above
        Check(log, Math.Abs(book.Margin.Left - 72) < 0.1, $"never more than one level under the line above ({book.Margin.Left})");
        Check(log, Levels().StartsWith("0o Pack | 1x Clothes | 1o Shoes | 2o Socks | 3o Book"), $"under Socks now: Socks and Shoes are open again → {Levels()}");
        book.Margin = new Thickness(0, 0, 0, 3); // back to the top (Shift+Tab would need the Shift key held)

        // Enter at the end of a line with sub-items: a new first sub-item
        var pack = Paras()[0];
        rte.Editor.CaretPosition = pack.ContentEnd.GetInsertionPosition(LogicalDirection.Backward);
        Press(rte.Editor, Key.Enter);
        Check(log, Paras()[1].Margin.Left > 20 && Paras()[1] != pack, "Enter after a parent starts its first sub-item");
        rte.Editor.Document.Blocks.Remove(Paras()[1]);

        var plain = RichTextEditor.Outline(BoardViewModel.PlainToRich("WEB Scheti Convert\nMicroInvest\nCash\nDiary Check"), "");
        Check(log, string.Join(",", plain.Select(l => l.Text)) == "WEB Scheti Convert,MicroInvest,Cash,Diary Check" && plain.All(l => l.Level == 0 && !l.IsItem),
            "a note with lines reads as one line each");
        rte.Flush();
        await Task.Delay(300);
        Capture(window, Path.Combine(dir, "2-text-note-checklist.png"));
    }

    // ===== the board =====

    private static async Task Board143Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var store = App.Services.GetRequiredService<DataStore>();
        var toasts = App.Services.GetRequiredService<ToastService>();
        var dialogs = App.Services.GetRequiredService<DialogService>();
        var shell = vm.Shell!;
        shell.NavigateTo("Board");
        await Task.Delay(1500);
        var board = shell.GetPage<BoardViewModel>("Board")!;

        // The two boards from the screenshots: a hub with spokes, and a grid of one-line reminders.
        var hub = new Board { Name = "Organaizer Upgrade", SortOrder = 100 };
        var grid = new Board { Name = "Reminders", SortOrder = 101 };
        await store.AddAsync(hub);
        await store.AddAsync(grid);
        StickyNote S(Board b, string text, double x, double y, double w, double h, string color) =>
            new() { BoardId = b.Id, Kind = StickyKind.Text, Text = text, Content = BoardViewModel.PlainToRich(text), X = x, Y = y, Width = w, Height = h, Color = color, ZIndex = 1 };
        var niso = S(hub, "Niso", 24, 37, 154, 140, "pink");
        var random = S(hub, "Random Spinner", 346, 293, 155, 140, "blue");
        var poker = S(hub, "Poker", 126, 400, 150, 78, "green");
        var slots = S(hub, "8888 Slots", 114, 510, 150, 76, "orange");
        var bets = S(hub, "Bets", 135, 615, 150, 78, "pink");
        var gamble = S(hub, "Gamble", 360, 510, 150, 78, "yellow");
        var org = S(hub, "Organaizer Upgrade", 640, 496, 170, 140, "orange");
        var api = S(hub, "API in and out", 1150, 134, 150, 78, "teal");
        var trade = S(hub, "Trade", 1148, 263, 150, 78, "blue");
        var mail = S(hub, "mail Connect", 1010, 397, 154, 140, "yellow");
        await store.AddRangeAsync(new[] { niso, random, poker, slots, bets, gamble, org, api, trade, mail });
        BoardLink L(StickyNote a, StickyNote b) => new() { BoardId = hub.Id, FromId = a.Id, ToId = b.Id };
        await store.AddRangeAsync(new[] { L(org, random), L(gamble, org), L(org, api), L(org, mail), L(mail, trade), L(poker, gamble), L(slots, gamble), L(bets, gamble) });
        await store.AddRangeAsync(new[]
        {
            S(grid, "WEB Scheti Convert\nMicroInvest\nCash\nDiary Check", 50, 45, 225, 340, "orange"), S(grid, "QCS Convertor", 337, 40, 155, 140, "yellow"),
            S(grid, "Planirane Update", 663, 48, 155, 140, "blue"), S(grid, "Tools Website", 871, 48, 155, 140, "teal"), S(grid, "Acc Calc", 667, 212, 155, 140, "green"),
            S(grid, "Harvest", 874, 210, 155, 140, "pink"), S(grid, "Notifications", 668, 372, 155, 140, "yellow"), S(grid, "N8n", 881, 368, 155, 140, "orange"),
            S(grid, "Niso", 665, 538, 155, 140, "green"), S(grid, "Balance Generator", 884, 537, 155, 140, "teal")
        });

        log.AppendLine("-- turning a board into a checklist --");
        await board.ReloadBoardsAsync(hub.Id);
        await Task.Delay(1200);
        // on a busy machine the board can take longer than that to come in: wait for it and its notes (1.5.4, 1.5.7)
        await Until(() => board.SelectedBoard?.Id == hub.Id && board.Stickies.Count >= 10, 50);
        var hubOutline = Outline(BoardOutline.Build(board.Stickies.ToList(), board.Links.ToList(), false, false));
        Check(log, hubOutline == "Niso | Organaizer Upgrade | ·API in and out | ·Random Spinner | ·mail Connect | ··Trade | ·Gamble | ··Poker | ··8888 Slots | ··Bets",
            $"the hub board: the hub first, the notes connected to it under it → {hubOutline}");

        await board.ReloadBoardsAsync(grid.Id);
        await Task.Delay(1200);
        await Until(() => board.SelectedBoard?.Id == grid.Id && board.Stickies.Count >= 13, 50);
        var turn = board.TurnIntoNoteCommand.ExecuteAsync(null);
        var dlg = await WaitDialog<BoardToNoteDialogViewModel>(dialogs);
        Check(log, dlg != null, "Turn into a checklist opens its dialog");
        if (dlg != null)
        {
            Check(log, Outline(dlg.Items) == "WEB Scheti Convert | MicroInvest | Cash | Diary Check | QCS Convertor | Planirane Update | Tools Website | Acc Calc | Harvest | Notifications | N8n | Niso | Balance Generator",
                $"the reminders, row by row, a line each → {Outline(dlg.Items)}");
            dlg.Lines = "under";
            Check(log, Outline(dlg.Items).StartsWith("WEB Scheti Convert | ·MicroInvest | ·Cash | ·Diary Check | QCS Convertor"), $"first line, the rest under it → {Outline(dlg.Items)}");
            dlg.Lines = "items";
            dlg.Order = "columns";
            Check(log, Outline(dlg.Items) == "WEB Scheti Convert | MicroInvest | Cash | Diary Check | QCS Convertor | Planirane Update | Acc Calc | Notifications | Niso | Tools Website | Harvest | N8n | Balance Generator",
                $"column by column → {Outline(dlg.Items)}");
            dlg.Order = "rows";
            Check(log, dlg.Preview.Count == 13 && dlg.Summary.StartsWith("13 items from 10 notes"), $"preview and summary: {dlg.Summary}");
            await Task.Delay(400);
            Capture(window, Path.Combine(dir, "3-board-to-checklist.png"));
            dlg.CreateCommand.Execute(null);
            await turn;
            var made = (await store.ListAsync<Note>()).Where(n => n.Title == "Reminders").OrderByDescending(n => n.Id).FirstOrDefault();
            Check(log, made is { Type: NoteType.Checklist } && made.Items.Count == 13 && made.PlainText.Contains("Diary Check"), $"the checklist is in Notes ({made?.Items.Count} items)");
            Check(log, toasts.Toasts.Any(t => t.Message.Contains("is in Notes")), "a toast offers to open it");
        }

        log.AppendLine("-- selecting and moving several notes --");
        await board.ReloadBoardsAsync(hub.Id);
        await Task.Delay(1200);
        var view = FindVisuals<BoardView>(window).First(v => v.IsVisible);
        board.Zoom = 1;
        await Task.Delay(300);
        view.Scroll.ScrollToHome();
        await Task.Delay(300);
        StickyNote N(string text) => board.Stickies.First(s => s.Text == text);
        Point At(double x, double y) => view.Surface.TranslatePoint(new Point(x, y), window);

        var boxFrom = At(95, 385);
        var boxTo = At(290, 660);
        await SimMouse.DragAsync(window, () => boxFrom, () => boxTo, beforeRelease: async () =>
        {
            await Task.Delay(150);
            Capture(window, Path.Combine(dir, "4-board-select-box.png"));
        });
        var picked = string.Join(",", board.SelectedStickies.Select(s => s.Text).OrderBy(t => t));
        Check(log, picked == "8888 Slots,Bets,Poker", $"dragging a box on empty canvas selects the notes it touches: {picked}");
        Check(log, view.SelectionBar.Visibility == Visibility.Visible && board.SelectionText == "3 notes selected", $"the selection bar: “{board.SelectionText}”");

        var before = board.SelectedStickies.ToDictionary(s => s, s => new Point(s.X, s.Y));
        var gambleBefore = new Point(N("Gamble").X, N("Gamble").Y);
        var grab = At(N("Poker").X + 18, N("Poker").Y + 14);
        var drop = new Point(grab.X + 60, grab.Y + 40);
        await SimMouse.DragAsync(window, () => grab, () => drop);
        var moves = before.Select(kv => new Vector(kv.Key.X - kv.Value.X, kv.Key.Y - kv.Value.Y)).ToList();
        Check(log, moves.All(m => Math.Abs(m.X - moves[0].X) < 0.5 && Math.Abs(m.Y - moves[0].Y) < 0.5) && moves[0].X is > 45 and < 75 && moves[0].Y is > 25 and < 55,
            $"dragging one of them moves all three together: {string.Join(" ", moves.Select(m => $"({m.X:0},{m.Y:0})"))}");
        Check(log, N("Gamble").X == gambleBefore.X && N("Gamble").Y == gambleBefore.Y, "the others stay where they are");

        SimMouse.Ctrl(true);
        var gambleBody = At(N("Gamble").X + N("Gamble").Width / 2, N("Gamble").Y + 50);
        await SimMouse.DragAsync(window, () => gambleBody, () => gambleBody, steps: 1, holdMs: 50);
        SimMouse.Ctrl(false);
        Check(log, N("Gamble").IsSelected && board.SelectionCount == 4, $"Ctrl+click adds a note ({board.SelectionCount} selected)");
        SimMouse.Ctrl(true);
        await SimMouse.DragAsync(window, () => gambleBody, () => gambleBody, steps: 1, holdMs: 50);
        SimMouse.Ctrl(false);
        Check(log, !N("Gamble").IsSelected && board.SelectionCount == 3, "and Ctrl+click again takes it out");
        await Task.Delay(300);
        Capture(window, Path.Combine(dir, "5-board-selection.png"));

        view.Focus();
        Press(view, Key.Right);
        Check(log, before.All(kv => Math.Abs(kv.Key.X - kv.Value.X - moves[0].X - 2) < 0.5), "arrow keys nudge the selected notes");
        Press(view, Key.Escape);
        Check(log, board.SelectionCount == 0, "Esc deselects");
        SimMouse.Ctrl(true);
        Press(view, Key.A);
        SimMouse.Ctrl(false);
        Check(log, board.SelectionCount == board.Stickies.Count, "Ctrl+A selects every note");
        var empty = At(60, 300);
        await SimMouse.DragAsync(window, () => empty, () => empty, steps: 1, holdMs: 50);
        Check(log, board.SelectionCount == 0, "a click on empty canvas deselects");

        board.Select(new[] { N("Niso"), N("API in and out") });
        board.MoveSelected(-5000, 0);
        Check(log, N("Niso").X == 0 && Math.Abs(N("API in and out").X - (1150 - 24)) < 0.01, "a group stops at the board's edge and keeps its shape");
        board.MoveSelected(24, 0);
        board.ColorSelectedCommand.Execute("gray");
        Check(log, N("Niso").Color == "gray" && N("API in and out").Color == "gray", "colour for all the selected notes");
        board.ColorSelectedCommand.Execute("pink");

        int stickies0 = board.Stickies.Count, links0 = board.Links.Count;
        board.Select(new[] { N("Poker"), N("Bets") });
        view.Focus();
        Press(view, Key.Delete);
        await Task.Delay(800);
        Check(log, board.Stickies.Count == stickies0 - 2 && board.Links.Count == links0 - 2, "Delete removes the selected notes and their strings");
        toasts.Toasts.LastOrDefault(t => t.Message.Contains("notes removed"))?.ActCommand.Execute(null);
        await Task.Delay(1000);
        Check(log, board.Stickies.Count == stickies0 && board.Links.Count == links0 && board.Links.Count(l => l.ToId == N("Gamble").Id || l.FromId == N("Gamble").Id) == 4,
            "one Undo brings them back with their strings");

        log.AppendLine("-- the middle button --");
        view.Scroll.ScrollToHome();
        await Task.Delay(300);
        double h0 = view.Scroll.HorizontalOffset, v0 = view.Scroll.VerticalOffset;
        var orgSticky = N("Organaizer Upgrade");
        var p0 = At(orgSticky.X + 60, orgSticky.Y + 80); // over a note
        var p1 = new Point(p0.X - 220, p0.Y - 120);
        await SimMouse.DragAsync(window, () => p0, () => p1, middle: true);
        await Task.Delay(300);
        double dh = view.Scroll.HorizontalOffset - h0, dv = view.Scroll.VerticalOffset - v0;
        Check(log, Math.Abs(dh - 220) < 8 && Math.Abs(dv - 120) < 8 && !view.IsPanning, $"dragging with the middle button moves around the board, over a note too: {dh:0}, {dv:0}");
        Check(log, Math.Abs(orgSticky.X - 640) < 0.01, "and moves no note");
        view.Scroll.ScrollToHome();

        log.AppendLine("-- checklists on the board --");
        int count0 = board.Stickies.Count;
        await board.AddChecklistCommand.ExecuteAsync(null);
        await Task.Delay(700);
        var list = board.Stickies.Last();
        var listDoc = RichTextEditor.LoadDocument(list.Content);
        Check(log, board.Stickies.Count == count0 + 1 && new TextRange(listDoc.ContentStart, listDoc.ContentEnd).Text.Contains('☐'), "Add → Checklist puts a note with a box on the board");
        var editor = FindVisuals<RichTextEditor>(view).FirstOrDefault(r => ReferenceEquals(r.DataContext, list));
        Check(log, editor != null, "its editor is there");
        if (editor != null)
        {
            editor.FocusEditor();
            Type(editor.Editor, "Buy milk");
            Press(editor.Editor, Key.Enter);
            Type(editor.Editor, "Oat");
            Press(editor.Editor, Key.Tab);
            Press(editor.Editor, Key.Enter);
            Type(editor.Editor, "Lactose free");
            var lines = editor.ChecklistItems();
            Check(log, string.Join(",", lines.Select(l => l.Text)) == "Buy milk,Oat,Lactose free", $"typing, Enter and Tab: {string.Join(",", lines.Select(l => l.Text))}");
            editor.ToggleCheck(editor.Editor.Document.Blocks.OfType<Paragraph>().First());
            Check(log, editor.ChecklistItems().All(l => l.Done), "ticking the first line ticks its sub-items");
            editor.Flush();
            await Task.Delay(200);
            var outline = Outline(BoardOutline.Build([list], [], false, false));
            Check(log, outline == "Buy milk | ·Oat | ·Lactose free", $"and it turns into a checklist with its levels → {outline}");
            Check(log, BoardOutline.Build([list], [], false, false).All(i => i.IsChecked), "ticked items stay ticked");
            await Task.Delay(300);
            Capture(window, Path.Combine(dir, "6-board-checklist-note.png"));
        }
        board.ClearSelection();
    }

    // ===== Spin & Go =====

    private static async Task SpinsAsync(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var settings = App.Services.GetRequiredService<SettingsService>();
        var toasts = App.Services.GetRequiredService<ToastService>();
        var dialogs = App.Services.GetRequiredService<DialogService>();
        var shell = vm.Shell!;
        settings.Current.HiddenTabs = ""; // Gamble is off by default
        await Task.Delay(300);
        shell.NavigateTo("Gamble");
        await Task.Delay(1500);
        var page = shell.GetPage<GambleViewModel>("Gamble")!;
        Check(log, page.Sections.Select(s => s.Key).SequenceEqual(["Overview", "Poker", "Spins", "Sports", "Slots", "Limits"]), "Spin & Go has its own section, after Poker");

        await page.StartSpinsAsync();
        await Until(() => page.SpinAndGo.Live != null);
        var spins = page.SpinAndGo;
        Check(log, spins.Live != null && page.Current == spins, "Start: the session card opens in Spin & Go");
        if (spins.Live == null) return;
        int id = spins.Live.Id;
        GambleEntry Session() => page.Data!.All.First(e => e.Id == id);
        var logger = spins.Logger!;
        logger.PickBuyInCommand.Execute(logger.BuyIns.First(c => c.Value == 5));
        Check(log, logger.BuyIn == 5 && logger.Multiplier == 2 && logger.Places.Count == 3 && logger.Multipliers.First(c => c.Value == 2).IsSelected,
            "the logger: buy-in picked, 2× ready, three places");

        async Task Play(double pool, int place, string prize = "")
        {
            int before = page.Data!.Games.Count;
            if (pool != 2) logger.PickMultiplierCommand.Execute(logger.Multipliers.First(c => (double)c.Value == pool));
            logger.PrizeText = prize;
            await logger.LogCommand.ExecuteAsync(logger.Places[place - 1]);
            await Until(() => page.Data!.Games.Count == before + 1);
        }
        await Play(2, 1);
        await Play(2, 3);
        await Play(2, 2);
        await Play(3, 1);
        await Play(10, 1);
        Check(log, logger.Multiplier == 2, "after each game the pool goes back to 2×");
        await Play(2, 1);
        await Play(100, 2, "60");
        await Play(2, 3);
        await Until(() => spins.Live?.GamesText == "8 games");
        Check(log, page.Data!.GamesOf(id).Count == 8 && Session().Stake == 40 && Session().Return == null && Session().Status == GambleStatus.Running,
            $"8 games logged: {Session().Stake} in so far, nothing out until it ends");
        Check(log, spins.Live!.GamesText == "8 games" && spins.Live.NetText.Contains("105"), $"the card: {spins.Live.GamesText} · {spins.Live.NetText} · {spins.Live.DetailText}");
        Check(log, logger.LastText.Contains("3rd"), $"it says what was logged: {logger.LastText}");
        var shared = page.Data!.GamesOf(id)[6];
        Check(log, shared.Multiplier == 100 && shared.Position == 2 && shared.Prize == 60, "a shared big pool: the prize typed in for 2nd");

        var spinsView = FindVisuals<GambleSpinsView>(window).FirstOrDefault(v => v.IsVisible);
        Check(log, spinsView != null, "the Spin & Go page is on screen");
        if (spinsView != null)
        {
            spinsView.Focus();
            int n0 = page.Data!.Games.Count;
            Press(spinsView, Key.D1);
            await Until(() => page.Data!.Games.Count == n0 + 1);
            var keyed = page.Data!.GamesOf(id).Last();
            Check(log, keyed.Position == 1 && keyed.BuyIn == 5 && keyed.Multiplier == 2, "key 1 logs a win with what's picked");
            await page.DeleteSpinGameAsync(Session(), keyed);
            await Until(() => page.Data!.Games.Count == n0);
            toasts.Toasts.LastOrDefault(t => t.Message.StartsWith("Game removed"))?.ActCommand.Execute(null);
            await Until(() => page.Data!.Games.Count == n0 + 1);
            Check(log, page.Data!.Games.Count == n0 + 1, "a removed game comes back with Undo");
            await page.DeleteSpinGameAsync(Session(), page.Data!.GamesOf(id).Last());
            await Until(() => page.Data!.Games.Count == n0);
        }

        for (int i = 0; i < 3; i++)
        {
            spins.Live!.MoreTablesCommand.Execute(null);
            await Task.Delay(150);
        }
        spins.Live!.Venue = "PokerStars";
        await Until(() => Session().Details.Tables == 4 && Session().Venue == "PokerStars");
        Check(log, Session().Details.Tables == 4 && Session().Venue == "PokerStars" && spins.Live!.Tables == 4,
            $"tables at once and the site are saved on the session ({Session().Details.Tables} tables, “{Session().Venue}”, card {spins.Live!.Tables})");
        spins.Live!.IsMax = true;
        await Task.Delay(200);
        logger.PickPlayersCommand.Execute(logger.PlayerCounts.First(c => c.Value == 6));
        Check(log, logger.IsMax && logger.Places.Count == 6, "Spin & Go Max: up to eight players, so more places");
        spins.Live!.IsMax = false;
        await Until(() => Session().Details.Format == Spins.Standard);
        Check(log, logger.Places.Count == 3, "back to three");
        await Task.Delay(500);
        Capture(window, Path.Combine(dir, "7-spins-live.png"));

        var poker = page.Poker;
        page.Show("Poker");
        await Task.Delay(500);
        Check(log, poker.Running.Count == 0, "the Poker section doesn't show the spins session's card (it lives in Spin & Go)");
        page.Show("Spins");

        await page.EndSpinSessionAsync(Session());
        await Until(() => Session().Status == GambleStatus.Finished && spins.Live == null);
        var ended = Session();
        Check(log, ended.Status == GambleStatus.Finished && ended.Return == 145 && ended.Profit == 105 && ended.Minutes >= 1 && spins.Live == null,
            $"End: what came out is what the games paid ({ended.Return} back, {ended.Profit:+0} net)");

        var s = SpinStats.From(page.Data!, null, null);
        Check(log, s.Count == 8 && s.Wins == 4 && s.Net == 105 && Math.Abs(s.AverageMultiplier!.Value - 15.375) < 1e-9 && Math.Abs(s.BreakEven!.Value - 1 / 15.375) < 1e-9,
            $"stats: {s.Count} games, {s.Wins} won, net {s.Net}, average pool {s.AverageMultiplier}");
        // 1.4.8: the 2nd place typed in for the shared 100× pool is multiplier luck too (no shared pools in the files: its usual share is ~0),
        // so without the luck it's the 4 wins at the average pool: 4 × 76.88 − 40
        Check(log, s.LuckFreeNet == 267.52m && s.NetWithoutBigPools == 5, $"without the multiplier luck {s.LuckFreeNet}, under 10× {s.NetWithoutBigPools}");
        Check(log, s.BestRun == 3 && s.WorstRun == 2 && s.CurrentRun == -2, $"streaks: best {s.BestRun}, worst {s.WorstRun}, now {s.CurrentRun}");
        var pools = s.ByMultiplier(page.Data!);
        Check(log, string.Join(",", pools.Select(p => $"{p.Name}:{p.Count}")) == "2×:5,3×:1,10×:1,100×:1", $"prize pools: {string.Join(", ", pools.Select(p => $"{p.Name} {p.Count}"))}");
        var finishes = s.ByFinish(page.Data!);
        Check(log, string.Join(",", finishes.Select(p => $"{p.Name}:{p.Count}")) == "1st:4,2nd:2,3rd:2", "where you finished");
        // 1.4.9 puts the bankroll's Balance (and Today, when there are games today) in front of the 1.4.3 figures
        var figures = spins.Tiles.Where(t => t.Label is not ("Balance" or "Today")).ToList();
        Check(log, figures.Count == 8 && figures[0].Label == "Net" && figures[0].Value.Contains("105") && spins.Tiles.Any(t => t.Label == "Balance")
                   && spins.Breakdowns.Count >= 2 && spins.Points.Count == 9,
            $"the page: {figures.Count} figures (+ {string.Join(", ", spins.Tiles.Select(t => t.Label).Except(figures.Select(f => f.Label)))}), {spins.Breakdowns.Count} breakdowns, {spins.Points.Count} chart points");
        await Task.Delay(500);
        Capture(window, Path.Combine(dir, "8-spins-stats.png"));
        if (spinsView != null && FindVisuals<ScrollViewer>(spinsView).FirstOrDefault() is { } scroller)
        {
            scroller.ScrollToVerticalOffset(520);
            await Task.Delay(400);
            Capture(window, Path.Combine(dir, "9-spins-stats-lower.png"));
            scroller.ScrollToHome();
        }

        log.AppendLine("-- a past session, game by game --");
        var open = page.OpenSpinSessionAsync(null);
        var dlg = await WaitDialog<SpinSessionDialogViewModel>(dialogs);
        Check(log, dlg != null && dlg.IsNew && !dlg.SaveCommand.CanExecute(null), "Log a past session opens the dialog (nothing to save yet)");
        if (dlg != null)
        {
            dlg.Venue = "GGPoker";
            dlg.StartText = "10:00";
            dlg.DurationText = "1:00";
            dlg.Tables = 2;
            dlg.Logger.OtherBuyIn = "2";
            await dlg.Logger.LogCommand.ExecuteAsync(dlg.Logger.Places[0]);
            await dlg.Logger.LogCommand.ExecuteAsync(dlg.Logger.Places[2]);
            dlg.Logger.PickMultiplierCommand.Execute(dlg.Logger.Multipliers.First(c => c.Value == 5));
            await dlg.Logger.LogCommand.ExecuteAsync(dlg.Logger.Places[0]);
            await dlg.Logger.LogCommand.ExecuteAsync(dlg.Logger.Places[1]);
            Check(log, dlg.Games.Count == 4 && dlg.NetText.Contains("6") && dlg.SaveCommand.CanExecute(null), $"four games: {dlg.Summary} · {dlg.NetText}");
            dlg.Games[3].PrizeEdit = "1";
            Check(log, dlg.NetText.Contains("7"), $"a prize typed in for 2nd: {dlg.NetText}");
            await Task.Delay(400);
            Capture(window, Path.Combine(dir, "10-spins-dialog.png"));
            dlg.SaveCommand.Execute(null);
            await open;
            await Until(() => page.Data!.All.Any(e => e.Venue == "GGPoker" && e.Stake == 8));
            var past = page.Data!.All.First(e => e.Venue == "GGPoker");
            var games = page.Data!.GamesOf(past.Id);
            Check(log, past.Status == GambleStatus.Finished && past.Date == DateTime.Today.AddHours(10) && past.Minutes == 60 && past.Details.Tables == 2,
                "the session: today at 10:00, an hour, two tables");
            Check(log, games.Count == 4 && past.Stake == 8 && past.Return == 15 && past.Profit == 7, $"its games add up: {past.Stake} in, {past.Return} back");
            Check(log, string.Join(",", games.Select(g => g.PlayedAt.ToString("HH:mm"))) == "10:15,10:30,10:45,11:00", "the games are spread over the session in order");

            var row = spins.Sessions.First(r => r.Entry.Id == past.Id);
            Check(log, row.Subtitle.Contains("4 games") && row.Subtitle.Contains("2 tables"), $"its row: {row.Title} · {row.Subtitle}");
            var reopen = spins.OpenSessionCommand.ExecuteAsync(row);
            var edit = await WaitDialog<SpinSessionDialogViewModel>(dialogs);
            Check(log, edit is { IsNew: false } && edit.Games.Count == 4 && edit.Venue == "GGPoker", "opening it shows its games");
            if (edit != null)
            {
                edit.DeleteGameCommand.Execute(edit.Games[1]);
                edit.SaveCommand.Execute(null);
                await reopen;
                await Until(() => page.Data!.GamesOf(past.Id).Count == 3 && page.Data!.All.First(e => e.Id == past.Id).Stake == 6);
                var fixedSession = page.Data!.All.First(e => e.Id == past.Id);
                Check(log, page.Data!.GamesOf(past.Id).Count == 3 && fixedSession.Stake == 6 && fixedSession.Return == 15, "a game removed there: the session adds up again");
            }

            var gamesBefore = page.Data!.Games.Count;
            await page.DeleteAsync(page.Data!.All.First(e => e.Id == past.Id));
            await Until(() => page.Data!.Games.Count == gamesBefore - 3);
            Check(log, page.Data!.Games.Count == gamesBefore - 3, "deleting a session deletes its games");
            toasts.Toasts.LastOrDefault(t => t.Message == "Session deleted")?.ActCommand.Execute(null);
            await Until(() => page.Data!.Games.Count == gamesBefore);
            Check(log, page.Data!.Games.Count == gamesBefore && page.Data!.All.Any(e => e.Venue == "GGPoker" && page.Data!.GameCount(e.Id) == 3), "Undo brings it back with its games");
        }

        page.Show("Poker");
        await Task.Delay(400);
        Check(log, page.Poker.Rows.Any(r => r.Subtitle.Contains("games")), "Poker's list shows how many games a spins session had");
        var csv = GambleService.GamesCsv(page.Data!);
        Check(log, csv.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length == page.Data!.Games.Count + 1, "the games export as CSV, a row each");
        page.Show("Spins");
        await Task.Delay(300);
    }

    // ===== File vault: a name of your own =====

    private static async Task VaultNamesAsync(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var vault = App.Services.GetRequiredService<FileVault>();
        var settings = App.Services.GetRequiredService<SettingsService>();
        var dialogs = App.Services.GetRequiredService<DialogService>();
        var shell = vm.Shell!;
        shell.NavigateTo("Files");
        await Task.Delay(1500);
        var files = shell.GetPage<FilesViewModel>("Files")!;
        var (a, _) = await vault.AddBytesAsync(Encoding.UTF8.GetBytes("client\ndev tun\nproto udp\nremote vpn.example.com 1194\n"), "office-vpn.ovpn");
        Check(log, a.Name == "" && a.DisplayName == "office-vpn.ovpn" && !a.HasCustomName, "a new file has no name of its own: the card shows the file name");
        var (b, _) = await vault.AddBytesAsync(Encoding.UTF8.GetBytes("hello"), "old-default.txt");
        b.Name = "old-default"; // what 1.4.2 put there
        await vault.SaveAsync([b]);
        settings.Current.VaultNamesCleared = false;
        await files.LoadAsync();
        var old = files.Visible.First(f => f.FileName == "old-default.txt");
        Check(log, old.Name == "" && settings.Current.VaultNamesCleared, "names that were only the file name (the old default) are cleared once");
        var vpn = files.Visible.First(f => f.FileName == "office-vpn.ovpn");
        // (opened first, as in the vault: the page saves what's typed for the file it shows — 2.0.0: a reload after an
        // edit to a file nobody had opened put it back, as it was never saved)
        files.Selected = vpn;
        vpn.Name = "Home VPN — work laptop";
        vpn.Note = "OpenVPN profile for the office. Import it in OpenVPN Connect; the password is in the Vault.";
        vpn.Tags = "vpn, work";
        vpn.Folder = "Network";
        vpn.ExpiresAt = DateTime.Today.AddDays(20);
        await files.FlushAsync();
        Check(log, vpn.HasCustomName && vpn.DisplayName == "Home VPN — work laptop" && vpn.SecondLine == "office-vpn.ovpn" && vpn.NotePreview.StartsWith("OpenVPN profile"),
            "a name of your own goes on top, the file name under it");
        var kept = (await vault.LoadAsync()).FirstOrDefault(f => f.Id == vpn.Id);
        Check(log, kept is { Name: "Home VPN — work laptop", Folder: "Network", Tags: "vpn, work" }, $"saved with its folder and tags (“{kept?.Name}”, {kept?.Folder})");
        files.IsGrid = true;
        await Task.Delay(700);
        Capture(window, Path.Combine(dir, "11-vault-cards.png"));
        files.IsGrid = false;
        await Task.Delay(500);
        Capture(window, Path.Combine(dir, "12-vault-list.png"));
        files.IsGrid = true;

        var rename = files.RenameCommand.ExecuteAsync(vpn);
        var prompt = await WaitDialog<PromptDialogViewModel>(dialogs);
        Check(log, prompt != null && prompt.Value == "Home VPN — work laptop", $"Rename offers the name of your own (“{prompt?.Value}”)");
        if (prompt != null)
        {
            prompt.Value = "";
            Check(log, prompt.ConfirmCommand.CanExecute(null), "an empty name can be saved (it clears the name)");
            prompt.ConfirmCommand.Execute(null);
            await rename;
            Check(log, vpn.Name == "" && vpn.DisplayName == "office-vpn.ovpn", "cleared: the card shows the file name again");
        }
        vpn.Name = "Home VPN — work laptop";
        await files.FlushAsync();
    }
}
#endif
