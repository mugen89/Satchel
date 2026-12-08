using System.Windows.Input;

namespace Satchel.Core;

public sealed record ShortcutEntry(string Keys, string Action);

public sealed record ShortcutGroup(string Title, string Glyph, IReadOnlyList<ShortcutEntry> Items);

/// <summary>Every keyboard shortcut — shown in the cheat sheet (F1 or Ctrl+/) and in Settings → Keyboard shortcuts.</summary>
public static class Shortcuts
{
    /// <summary>The keys picked for showing / hiding private items (null = none). Set by the key-binding service.</summary>
    public static Func<string?>? PrivacyKeys { get; set; }

    /// <summary>The keys picked for folding a tab's side panel (1.5.9; null = none). Set by the key-binding service.</summary>
    public static Func<string?>? SidePaneKeys { get; set; }

    /// <summary>2.0.0: the keys picked for quick capture, which work in any app (null = none). Set by the key-binding service.</summary>
    public static Func<string?>? CaptureKeys { get; set; }

    /// <summary>Your own tab shortcuts (Settings → Key bindings). Set by the key-binding service.</summary>
    public static Func<IReadOnlyList<ShortcutEntry>>? CustomPages { get; set; }

    /// <summary>The built-in shortcuts plus the keys you picked yourself.</summary>
    public static IReadOnlyList<ShortcutGroup> All
    {
        get
        {
            var privacy = PrivacyKeys?.Invoke();
            var sidePane = SidePaneKeys?.Invoke();
            var capture = CaptureKeys?.Invoke();
            var groups = Fixed.Select(g => g.Title != "Everywhere" ? g : new ShortcutGroup(g.Title, g.Glyph,
                g.Items.Select(i => i.Action switch
                {
                    PrivacyActionText => new ShortcutEntry(privacy ?? "Not set", i.Action),
                    SidePaneActionText => new ShortcutEntry(sidePane ?? "Not set", i.Action),
                    CaptureActionText => new ShortcutEntry(capture ?? "Not set", i.Action),
                    _ => i
                }).ToList())).ToList();
            var mine = CustomPages?.Invoke() ?? [];
            groups.Insert(1, new ShortcutGroup("Your key bindings", Glyphs.Keyboard, mine.Count > 0
                ? mine
                : [new ShortcutEntry("Settings → Key bindings", "Pick your own keys for any tab, for showing private items and for folding side panels")]));
            return groups;
        }
    }

    private const string PrivacyActionText = "Show or hide private items (change it in Settings → Key bindings)";
    private const string SidePaneActionText = "Fold or unfold the tab's own side panel — its filters, folders or list (the panel button at the left of the top bar too; change the keys in Settings → Key bindings)";

    private const string CaptureActionText = "Quick capture: a note or a task, from any app while Satchel runs — Enter saves it, even while Satchel is locked (change the keys in Settings → Key bindings)";

    /// <summary>Lines whose keys you can change: they don't reserve their default keys.</summary>
    private static bool IsRebindable(ShortcutEntry e) => e.Action is PrivacyActionText or SidePaneActionText or CaptureActionText;

    private static Dictionary<KeyChord, string>? _used;

    /// <summary>
    /// What these keys already do, from the list below (null when nothing), so your own key bindings can't take them.
    /// Ctrl+1…9 aren't counted: they follow the sidebar until you give one of them to a tab yourself.
    /// </summary>
    public static string? UsedBy(KeyChord chord)
    {
        if (_used == null)
        {
            var map = new Dictionary<KeyChord, string>();
            foreach (var group in Fixed)
                foreach (var entry in group.Items.Where(e => !IsRebindable(e)))
                    foreach (var c in ChordsIn(entry.Keys))
                        if (!(c.Modifiers == ModifierKeys.Control && c.Key is >= Key.D1 and <= Key.D9)) map.TryAdd(c, entry.Action);
            _used = map;
        }
        return _used.TryGetValue(chord, out var action) ? action : null;
    }

    /// <summary>The key combinations in a cheat-sheet line such as "Ctrl+K or Ctrl+P", "Ctrl+B / I / U" or "Alt+1 … 9".</summary>
    public static IEnumerable<KeyChord> ChordsIn(string keys)
    {
        var parts = keys.Split([" or ", " / ", " · "], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        string prefix = "";
        for (int i = 0; i < parts.Length; i++)
        {
            var part = parts[i];
            if (i == 0) prefix = part.LastIndexOf('+') is > 0 and var cut ? part[..(cut + 1)] : "";
            else if (!part.Contains('+')) part = prefix + part; // "Ctrl+B / I / U": I and U keep the Ctrl
            if (part.Split('…', StringSplitOptions.TrimEntries) is [var from, var to])
            {
                // "Alt+1 … 9": every digit from the first to the last
                if (KeyChord.Parse(from) is { Key: >= Key.D0 and <= Key.D9 } first && to.Length == 1 && char.IsAsciiDigit(to[0]))
                    for (var k = first.Key; k <= Key.D0 + (to[0] - '0'); k++) yield return first with { Key = k };
                continue;
            }
            if (KeyChord.Parse(part) is { } chord) yield return chord;
        }
    }

    private static IReadOnlyList<ShortcutGroup> Fixed { get; } =
    [
        new("Everywhere", Glyphs.Home,
        [
            new("Ctrl+K or Ctrl+P", "Search everything and run commands"),
            new("Ctrl+1 … 9", "Go to a page (sidebar order — or the tab you gave the keys in Settings → Key bindings)"),
            new("Ctrl+Tab / Ctrl+Shift+Tab", "Next / previous page"),
            new("Alt+← / Alt+→", "Back / forward (the mouse side buttons too)"),
            new("Ctrl+N", "New item on the current page"),
            new("Ctrl+F", "Search or find on the current page"),
            new("Ctrl+Shift+D", "Today"),
            new("Ctrl+T", "Clock: timers and stopwatch"),
            new("Ctrl+Shift+T", "Start a timer"),
            new("Ctrl+Shift+H", PrivacyActionText),
            new("Ctrl+` or Ctrl+\\", "Collapse or expand the sidebar — Ctrl + the key under Esc, whatever it types on your keyboard (drag a tab onto another tab or a group's name to move it; right-click a group name for its icon and colour)"),
            new("Ctrl+Q", SidePaneActionText),
            new("Ctrl+= / Ctrl+− / Ctrl+0", "Interface size bigger / smaller / reset"),
            new("Ctrl+,", "Settings"),
            new("Ctrl+L", "Lock"),
            new("Ctrl+Alt+Space", CaptureActionText),
            new("F5", "Refresh every tab: read them all again and check mail, videos, feeds, stocks and GitHub now (also the ↻ button in the top bar)"),
            new("F1 or Ctrl+/", "Keyboard cheat sheet"),
            new("Esc", "Close a dialog, the palette or a preview"),
        ]),
        new("Two tabs side by side", Glyphs.SideBySide,
        [
            new("Ctrl+click a tab", "Open it beside the open one — or drag it from the sidebar onto the right of the page (the top bar's side-by-side button picks one)"),
            new("F6", "The keys go to the other side"),
            new("Ctrl+W", "One tab again: the tab beside goes back to the sidebar (in a tab's own window: back into the main window)"),
        ]),
        new("Mail", Glyphs.Mail,
        [
            new("R", "Reply"),
            new("A", "Reply to everyone"),
            new("F", "Forward"),
            new("E", "Archive"),
            new("Delete", "Move to the trash"),
            new("S", "Star"),
            new("U", "Mark unread"),
            new("J / K", "Next / previous conversation (↓ / ↑ too)"),
            new("Ctrl+Enter", "Send (while writing)"),
        ]),
        new("Recipe book: cook mode", Glyphs.Food,
        [
            new("→ or Space", "Next step"),
            new("←", "Previous step"),
            new("Esc", "Leave cook mode"),
        ]),
        new("Search palette (Ctrl+K)", Glyphs.Search,
        [
            new("↑ / ↓", "Choose a result"),
            new("Enter", "Open it or run the command"),
            new("Shift+Enter", "Open it beside the open tab (two tabs side by side)"),
            new("Esc", "Close the palette"),
        ]),
        new("Dashboard", Glyphs.Grid,
        [
            new("Alt+1 … 9", "Switch to a dashboard profile (opens the dashboard)"),
            new("Esc", "Finish customizing"),
            new("Ctrl+Enter", "Save the quick capture note"),
        ]),
        new("Music", Glyphs.Music,
        [
            new("Ctrl+Shift+Space", "Play / pause"),
            new("Ctrl+Shift+→ / ←", "Next / previous track"),
            new("Ctrl+Shift+↑ / ↓", "Volume up / down"),
            new("Media keys", "Play/pause, next, previous and stop"),
            new("Mouse wheel over the player", "Volume"),
            new("Ctrl+click · Shift+click", "Select songs (Esc: none)"),
            new("Ctrl+A", "Select every song listed"),
            new("F2", "Name, artist and tags of the selected song"),
            new("Delete", "Take the selected songs out"),
            new("Drag onto a playlist", "Move there (with Ctrl: copy)"),
        ]),
        new("Music player in its own window", Glyphs.Music,
        [
            new("Space or K", "Play / pause"),
            new("N / P", "Next / previous song"),
            new("J / L · ← / →", "Back / forward 10 · 5 seconds"),
            new("↑ / ↓ · M", "Volume · mute"),
            new("S / R", "Shuffle / repeat"),
            new("Q / O", "The queue / settings"),
            new("H", "The songs before this one in the queue, or not"),
            new("V", "Another look: the player, a slim bar, a pocket player"),
            new("Esc", "Fold the queue and the settings away"),
            new("Double-click the title", "Back into Satchel's top bar (the slim bar: the whole player)"),
            new("Pocket player: ↑ / ↓ · Enter · Esc", "Through its menus · choose · back (MENU)"),
        ]),
        new("Videos (while a video is open)", Glyphs.Video,
        [
            new("Space or K", "Play / pause"),
            new("J / L", "Back / forward 10 seconds"),
            new("← / →", "Back / forward 5 seconds"),
            new("F", "Full screen (Esc to leave)"),
            new("T", "Theater mode: the video takes the whole width"),
            new("I", "Mini player: keep watching in a small window"),
            new("N", "Write a note at the current moment"),
            new("M", "Mute / unmute"),
            new("Shift+. / Shift+,", "Faster / slower"),
            new("Esc", "Leave full screen, then back to the videos"),
            new("Ctrl+F", "Search the videos (in the list)"),
        ]),
        new("Money (when you're not typing)", Glyphs.Card,
        [
            new("N or Ctrl+N", "Money out — an expense"),
            new("I", "Money in — salary, a refund"),
            new("B", "A basket: several things at once (Pick, or Type it: “2x beer 5.40 #drinks”)"),
            new("W", "Move money between your accounts"),
            new("← / →", "The month before / after (Overview and Budgets)"),
            new("Enter", "Save, in the entry boxes"),
            new("Esc", "Clear the Entries filters, close a detail panel"),
        ]),
        new("Invoicing", Glyphs.Invoice,
        [
            new("Ctrl+N", "A new invoice: the next number, today's date and your details already in"),
            new("Ctrl+F", "Search the invoices (in the list)"),
            new("Esc", "Back to the list from the invoice that's open"),
        ]),
        new("Home & car", Glyphs.Repair,
        [
            new("Ctrl+N", "A new thing (in Things), job (in Jobs), cost (in Costs), or fuel (on a vehicle)"),
            new("Ctrl+F", "Search your things: a name, a brand, a serial number"),
            new("Esc", "Back from the thing or vehicle that's open"),
        ]),
        new("Meters", Glyphs.Gauge,
        [
            new("Ctrl+N", "A reading for the meter that's open — or, with none open, a new meter"),
            new("Esc", "Close the meter that's open"),
        ]),
        new("Meals", Glyphs.Groceries,
        [
            new("Ctrl+N", "Plan a meal (in the week), or add a line (on the shopping list)"),
            new("Drag", "A meal to another day or meal, or a recipe from the ideas onto a day"),
            new("Esc", "Back to the week from the shopping list or the baskets"),
        ]),
        new("Mini player", Glyphs.Video,
        [
            new("Space or K", "Play / pause"),
            new("J / L · ← / →", "Back / forward 10 · 5 seconds"),
            new("N", "A note at the current moment (Enter adds it)"),
            new("Double-click the title", "Back to the Videos page"),
        ]),
        new("Text and notes", Glyphs.Font,
        [
            new("Ctrl+B / I / U", "Bold, italic, underline"),
            new("Ctrl+Shift+X", "Strikethrough"),
            new("Ctrl+Shift+C", "Checklist: put a box you can tick in front of the line"),
            new("Ctrl+1 / Ctrl+2", "Heading / subheading"),
            new("Ctrl+0", "Normal text"),
            new("Enter", "Add in quick-add boxes (tasks, links, cards…)"),
            new("Ctrl+Enter", "Save or add in multi-line boxes"),
        ]),
        new("Checklists", Glyphs.Checklist,
        [
            new("Click the box", "Tick or untick an item"),
            new("Enter", "New item below (on an empty item: end the list)"),
            new("Backspace at the start", "Remove the box (an empty checklist-note item is deleted)"),
            new("Tab / Shift+Tab", "Make it a sub-item / move it back out (with everything under it)"),
            new("Tick a parent", "Ticks everything under it; a parent is ticked when all its sub-items are"),
            new("[] or [x] then Space", "Start a checklist line in a text or board note"),
            new("Tab in the add box", "The next item goes under the last one (checklist notes)"),
            new("↑ / ↓", "Previous / next item (checklist notes)"),
        ]),
        new("Worlds", Glyphs.World,
        [
            new("Ctrl+N", "In a world: a new page of the kind you're looking at; on the shelf: a new world"),
            new("[[", "In a page or the design document: link to another page, a note, a project…"),
            new("Esc", "Close the page, then back to the pages, then back to the shelf"),
        ]),
        new("Board", Glyphs.Tiles,
        [
            new("Double-click", "New note on the canvas"),
            new("Double-click a note's top bar", "Open the note large, with the full toolbar"),
            new("Ctrl+V", "Paste an image, link or text as a note"),
            new("Ctrl+wheel", "Zoom"),
            new("Middle mouse button + drag", "Move around the board (over notes too)"),
            new("Drag on empty canvas", "Select the notes inside the box (Ctrl: add to the selection)"),
            new("Ctrl+click a note", "Add it to the selection, or take it out"),
            new("Ctrl+A", "Select every note"),
            new("Drag a selected note", "Move all the selected notes together"),
            new("Arrow keys", "Nudge the selected notes (Shift: further)"),
            new("Delete / Backspace", "Remove the selected connection, or the selected notes"),
            new("Esc", "Close a preview, stop connecting, deselect"),
            new("Enter (study panel)", "Add a note at the video's current time"),
        ]),
        new("Sheets", Glyphs.Sheet,
        [
            new("Type · F2 · double-click", "Edit a cell (Enter saves, Esc cancels)"),
            new("= then click cells", "Build a formula from cell references"),
            new("Enter / Tab", "Next cell down / right (Shift: back)"),
            new("Ctrl+arrows", "Jump to the edge of the data (add Shift to select)"),
            new("Ctrl+C / X / V", "Copy, cut, paste (also to and from Excel)"),
            new("Ctrl+D / Ctrl+R", "Fill down / right"),
            new("Ctrl+B / I", "Bold, italic"),
            new("Alt+=", "AutoSum"),
            new("Ctrl+; / Ctrl+Shift+;", "Today's date / the time"),
            new("Alt+Enter", "New line inside a cell"),
            new("Ctrl+Space / Shift+Space", "Select the column / row"),
            new("Delete", "Clear the selected cells"),
            new("Ctrl+F", "Find in the sheet (or the whole workbook)"),
            new("Ctrl+H", "Find and replace"),
            new("Enter / Shift+Enter (find)", "Next / previous match"),
        ]),
        new("Cheat sheets", Glyphs.CheatSheet,
        [
            new("Enter", "In the search box: copy the first match"),
            new("↓", "In the search box: go to the rows (↑ from the first one: back)"),
            new("↑ / ↓ / ← / →", "Walk through the rows"),
            new("Enter or Space", "Copy the row (a click does too)"),
            new("Esc", "Stop editing, clear the search"),
        ]),
        new("Pixel studio", Glyphs.Grid,
        [
            new("B / E / G / I / M", "Pencil, eraser, fill, colour picker, move"),
            new("L / R / O", "Line, rectangle, ellipse (F: filled or not)"),
            new("X", "Swap the two colours (the right mouse button draws with the second)"),
            new("H", "Mirror: draw on both sides of the middle"),
            new(", / .", "Previous / next frame"),
            new("P", "Play / stop"),
            new("Ctrl+Z / Ctrl+Y", "Undo / redo"),
            new("Space+drag, middle button", "Look around; the wheel zooms"),
        ]),
        new("Sketch", Glyphs.Pen,
        [
            new("P / M / E / S", "Pen, marker, eraser, select"),
            new("Delete", "Remove the selection"),
            new("Ctrl+Z / Ctrl+Y", "Undo / redo"),
        ]),
        new("Library", Glyphs.Library,
        [
            new("Ctrl+F", "Find in the document"),
            new("Enter / Shift+Enter", "Next / previous match"),
            new("Esc", "Close find"),
            new("→ · ↓ · PgDn · Space", "Next page (page view)"),
            new("← · ↑ · PgUp", "Previous page (page view)"),
            new("Home / End", "First / last page"),
        ]),
        new("Flashcards", Glyphs.Education,
        [
            new("Space or Enter", "Show the answer — press again for Good"),
            new("1 / 2 / 3 / 4", "Again, hard, good, easy"),
            new("Esc", "End the session"),
            new("Ctrl+Enter", "Add the card you're typing"),
        ]),
        new("Highlights", Glyphs.Highlight,
        [
            new("Ctrl+F", "Find one"),
            new("Esc", "Clear what's typed in the search"),
        ]),
        new("Travel", Glyphs.Airplane,
        [
            new("Ctrl+N", "A new trip"),
            new("Enter", "Add what's typed: a plan in a day's box (a time first puts it at that time — 09:30 The castle), a thing to pack (Tech: e-reader goes into Tech)"),
            new("Esc", "Close the trip that's open"),
        ]),
        new("Clock", Glyphs.Timer,
        [
            new("Space", "Start / stop the stopwatch"),
            new("L", "Lap"),
            new("R", "Reset the stopwatch"),
        ]),
        new("File vault (when you're not typing)", Glyphs.ProtectedDocument,
        [
            new("Ctrl+N", "Add files"),
            new("Ctrl+V", "Paste files copied in Explorer, a picture, or text (kept as a file)"),
            new("Space or Enter", "Preview the selected file"),
            new("← / →", "Previous / next file in the preview"),
            new("Delete", "Move the selected file to Recently deleted"),
            new("F2", "Give it a name of your own — or click the name of the selected card (Enter keeps it, Esc cancels)"),
            new("Esc", "Close the preview, then the details"),
        ]),
        new("Health", Glyphs.Health,
        [
            new("Ctrl+N", "Log something for the part you're in (weight, a night, a workout, blood pressure, a medicine, a visit)"),
        ]),
        new("Habits", Glyphs.Habit,
        [
            new("Ctrl+N", "A new habit"),
            new("Click a square", "Tick or untick that day of the habit's year (a day you missed ticking)"),
            new("Esc", "Close the habit that's open"),
        ]),
        new("Skills", Glyphs.Target,
        [
            new("Ctrl+N", "A new skill — or, with a skill open, log practice"),
            new("Esc", "Back to all skills"),
        ]),
        new("Links", Glyphs.Link,
        [
            new("[[", "In a note or a board note: link to a note, a task, a project, a book, a board, a document, a contact, a video, a bill, a vault account, a file or software"),
            new("Ctrl+Click", "Open a link in a note (a plain click where the text is read-only)"),
            new("Ctrl+N", "Read the links again"),
            new("Esc", "Let go of the item that's chosen"),
        ]),
        new("Tags", Glyphs.Tag,
        [
            new("↓ in a tag box", "The tags in use in every tab — as you type, the ones that fit: ↑ ↓ choose, Enter or Tab takes one, Esc leaves the text"),
            new("Click a tag", "Its page: everything with it, in every tab (Ctrl+click: beside the open tab)"),
            new("#car in the palette", "That tag's page"),
            new("Ctrl+F", "Find a tag"),
            new("Esc", "Back to all tags"),
        ]),
        new("GitHub", Glyphs.Code,
        [
            new("Ctrl+N", "Check GitHub now (on Following: the box to follow a project)"),
            new("Esc", "Close the repository (or the project you follow) that's open"),
        ]),
        new("Software", Glyphs.Package,
        [
            new("Ctrl+N", "A new program, library or script (the kind you're looking at — with a list open, it goes on the list)"),
            new("Ctrl+F", "Search the list"),
            new("Esc", "Close the entry that's open"),
        ]),
        new("Licences & keys", Glyphs.Key,
        [
            new("Ctrl+N", "A new key (on the ones to redeem: one to redeem)"),
            new("Esc", "Hide the key that's shown — or close the key that's open"),
        ]),
        new("Stocks", Glyphs.Market,
        [
            new("Ctrl+N", "Buy (on the Watchlist: add a stock)"),
            new("Esc", "Close the stock that's open"),
        ]),
        new("Gamble", Glyphs.Dice,
        [
            new("Ctrl+N", "Add a bet (or log a session in Poker, Spin & Go and Slots)"),
            new("1 – 8 (Spin & Go, playing now)", "Log a game you finished in that place (the buy-in and pool picked above it)"),
        ]),
        new("Portfolio", Glyphs.Work,
        [
            new("Ctrl+N", "Add work"),
            new("← / →", "Previous / next picture (the large view)"),
            new("Esc", "Close the picture, then the piece"),
        ]),
        new("Photos", Glyphs.Photo,
        [
            new("← / →", "Previous / next photo"),
            new("F", "Favorite"),
            new("Space", "Slideshow"),
            new("I", "Details and caption"),
            new("Wheel · double-click · 0", "Zoom · zoom in/out · reset"),
            new("Ctrl+V", "Paste a screenshot (grid)"),
            new("Esc", "Close the viewer or leave selection"),
        ]),
    ];

    /// <summary>Two columns of about the same height, keeping the reading order (each group goes to the shorter column).</summary>
    public static (IReadOnlyList<ShortcutGroup> Left, IReadOnlyList<ShortcutGroup> Right) Split(IReadOnlyList<ShortcutGroup> groups)
    {
        var left = new List<ShortcutGroup>();
        var right = new List<ShortcutGroup>();
        int leftRows = 0, rightRows = 0;
        foreach (var g in groups)
        {
            int rows = g.Items.Count + 2; // the group title takes about two rows
            if (leftRows <= rightRows) { left.Add(g); leftRows += rows; }
            else { right.Add(g); rightRows += rows; }
        }
        return (left, right);
    }

    /// <summary>The groups with only the shortcuts whose keys, action or group name contain every word of the query.</summary>
    public static IReadOnlyList<ShortcutGroup> Filter(string? query)
    {
        var words = (query ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (words.Length == 0) return All;
        bool Matches(ShortcutGroup g, ShortcutEntry e) => words.All(w =>
            e.Keys.Contains(w, StringComparison.CurrentCultureIgnoreCase) || e.Action.Contains(w, StringComparison.CurrentCultureIgnoreCase)
            || g.Title.Contains(w, StringComparison.CurrentCultureIgnoreCase));
        return All.Select(g => new ShortcutGroup(g.Title, g.Glyph, g.Items.Where(e => Matches(g, e)).ToList()))
            .Where(g => g.Items.Count > 0).ToList();
    }
}
