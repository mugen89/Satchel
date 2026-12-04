#if DEBUG
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Satchel.Behaviors;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels;

namespace Satchel;

/// <summary>
/// 2.0.0 checks for "pin anything to the sidebar" (<c>--debug-v200-only Pin</c>): what's open pinned with the top bar's
/// button, Ctrl+K or a tab's own menu; the pins under the tabs and what they open (here, beside); the six kinds; titles
/// that follow a rename; the trash and private items; the order; locking; the settings keep no titles; pictures. Made-up
/// names.
/// </summary>
internal static partial class DebugAutomation
{
    /// <summary>Nothing pinned, one tab, the dashboard.</summary>
    private static async Task PinsReset200(MainWindowViewModel vm)
    {
        Svc<SettingsService>().Current.Pins = [];
        PinState.Set([]);
        if (vm.Shell is { } shell) await shell.RefreshPinsAsync();
        await SplitReset200(vm);
    }

    private static async Task<Note> PinNote200(string title)
    {
        var note = new Note { Type = NoteType.Text, Title = title, Content = "Oat milk, lemons, sourdough", PlainText = "Oat milk, lemons, sourdough" };
        await Svc<DataStore>().AddAsync(note);
        return note;
    }

    /// <summary>The pins' refresh after a write (writes are heard a moment later).</summary>
    private static async Task PinsHeard200(ShellViewModel shell)
    {
        DataChanges.FlushNow();
        await Task.Delay(500);
        await shell.RefreshPinsAsync();
    }

    // ===== pinning what's open, opening a pin =====

    private static async Task PinOpen200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        try
        {
            await PinsReset200(vm);
            var shell = vm.Shell!;
            var view = ShellView200(window)!;
            Check(log, !shell.HasPins && !view.TestPinsPanel.IsVisible, "nothing pinned: no Pinned section");
            var note = await PinNote200("Weekend groceries");
            var notes = await PageAsync<NotesViewModel>(vm, "Notes", note.Id, 1200);
            await Until(() => notes.Editor?.Note.Id == note.Id, 30);
            var pin = new SidebarPin(SidebarPin.Note, note.Id);
            Check(log, shell.ActivePin == pin && shell.CanPinActive && view.TestPinButton.IsVisible, $"a note open: the top bar can pin it (“{shell.PinActiveTip}”)");
            await shell.TogglePinActiveCommand.ExecuteAsync(null);
            await Until(() => shell.HasPins, 30);
            Check(log, shell.Pins.Count == 1 && shell.Pins[0].Title == "Weekend groceries" && shell.Pins[0].Pin == pin, $"pinned: “{shell.Pins.FirstOrDefault()?.Title}” under the tabs");
            Check(log, settings.Pins.Contains(pin) && PinState.IsPinned(pin) && shell.IsActivePinned, "remembered, and the button says so");
            await Task.Delay(300);
            Check(log, view.TestPinsPanel.IsVisible, "the Pinned section shows");
            Check(log, shell.Pins[0].IsOpen, "the note is open: its pin is marked");
            // the settings can be read before Satchel is unlocked: no titles there (saved now, not a moment later)
            Svc<SettingsService>().SaveNow();
            var json = Svc<DataStore>().GetValue("app.settings") ?? "";
            bool kind = json.Contains("\"Kind\":\"Note\""), title = json.Contains("Weekend groceries");
            Check(log, kind && !title, $"the settings keep the pin's kind and id, never its title (kind there: {kind}, title there: {title})");

            // elsewhere, then the pin
            await PageAsync<TasksViewModel>(vm, "Tasks");
            Check(log, !shell.Pins[0].IsOpen && !shell.CanPinActive, "Tasks open: the pin isn't marked, nothing to pin");
            await shell.OpenPinCommand.ExecuteAsync(shell.Pins[0]);
            await Until(() => shell.SelectedItem?.Key == "Notes" && shell.GetPage<NotesViewModel>("Notes")?.Editor?.Note.Id == note.Id, 40);
            Check(log, shell.SelectedItem?.Key == "Notes" && shell.GetPage<NotesViewModel>("Notes")?.Editor?.Note.Id == note.Id, "a click on the pin: Notes, with the note open");
            Check(log, shell.Pins[0].IsOpen, "marked again");

            // beside (Ctrl+click, or its menu)
            await PageAsync<TasksViewModel>(vm, "Tasks");
            await shell.OpenPinBesideCommand.ExecuteAsync(shell.Pins[0]);
            await Until(() => shell.SideItem?.Key == "Notes" && (shell.SidePage as NotesViewModel)?.Editor?.Note.Id == note.Id, 40);
            Check(log, shell.SelectedItem?.Key == "Tasks" && shell.SideItem?.Key == "Notes" && (shell.SidePage as NotesViewModel)?.Editor?.Note.Id == note.Id,
                "Ctrl+click: the note beside Tasks");
            Check(log, shell.Pins[0].IsOpen, "beside counts as open");
            await Task.Delay(900); // (drawn)
            Capture(window, Path.Combine(dir, "pin-beside.png"));
            await shell.CloseSide();
            await Task.Delay(800); // (as a person would: see SplitRestore)

            // the top bar again: unpinned
            await PageAsync<NotesViewModel>(vm, "Notes", note.Id, 900);
            await shell.TogglePinActiveCommand.ExecuteAsync(null);
            await Until(() => !shell.HasPins, 30);
            Check(log, !shell.HasPins && !settings.Pins.Contains(pin) && !PinState.IsPinned(pin) && !shell.IsActivePinned, "the button again: unpinned");
            await Task.Delay(300);
            Check(log, !view.TestPinsPanel.IsVisible, "no pins: the section goes");
        }
        finally
        {
            await PinsReset200(vm);
        }
    }

    // ===== the six kinds =====

    private static async Task PinKinds200Async(MainWindowViewModel vm, StringBuilder log)
    {
        try
        {
            await PinsReset200(vm);
            var shell = vm.Shell!;
            var store = Svc<DataStore>();
            var note = await PinNote200("Packing list");
            var board = new Board { Name = "Garden ideas" };
            var sheet = new Spreadsheet { Title = "Holiday costs", Data = Services.Sheets.Workbook.New().ToJson(), SheetCount = 1 };
            var playlist = new MusicPlaylist { Name = "Morning run", Color = "orange" };
            var project = new Project { Name = "Shed rebuild", Color = "green" };
            var cheat = new CheatSheet { Title = "Vim keys", Color = "blue" };
            await store.AddAsync(board);
            await store.AddAsync(sheet);
            await store.AddAsync(playlist);
            await store.AddAsync(project);
            await store.AddAsync(cheat);
            // (made here, not on their tabs: tabs kept from earlier parts read them afresh)
            foreach (var key in new[] { "Board", "Sheets", "Music", "Projects", "Cheats" }) await shell.ForgetPageAsync(key);
            object[] items = [note, board, sheet, playlist, project, cheat];
            foreach (var item in items)
            {
                var pin = SidebarPin.For(item)!;
                bool pinned = await shell.TogglePinAsync(pin);
                Check(log, pinned, $"pinned: the {pin.KindText}");
            }
            await shell.RefreshPinsAsync();
            Check(log, shell.Pins.Select(p => p.Title).SequenceEqual(["Packing list", "Garden ideas", "Holiday costs", "Morning run", "Shed rebuild", "Vim keys"]),
                $"six pins, in the order pinned: {string.Join(", ", shell.Pins.Select(p => p.Title))}");
            Check(log, shell.Pins[3].ColorKey == "orange" && shell.Pins[4].ColorKey == "green" && shell.Pins[1].ColorKey == null, "the playlist's and the project's colors go along (a board has none)");

            // each opens its tab, with it, and that tab says so (its top bar button would unpin it)
            foreach (var item in shell.Pins.ToList())
            {
                await shell.OpenPinCommand.ExecuteAsync(item);
                await Until(() => shell.SelectedItem?.Key == item.Pin.Page && shell.ActivePin == item.Pin, 50);
                Check(log, shell.SelectedItem?.Key == item.Pin.Page && shell.ActivePin == item.Pin && shell.IsActivePinned && item.IsOpen,
                    $"the {item.Pin.KindText} pin opens {item.Pin.Page} with “{item.Title}”");
            }
        }
        finally
        {
            await PinsReset200(vm);
        }
    }

    // ===== titles follow; the trash; private items =====

    private static async Task PinLive200Async(MainWindowViewModel vm, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        bool showPrivate = settings.ShowPrivate;
        var tabsBefore = settings.PrivateTabs;
        try
        {
            await PinsReset200(vm);
            var shell = vm.Shell!;
            var store = Svc<DataStore>();
            var note = await PinNote200("Dentist questions");
            var project = new Project { Name = "Attic insulation" };
            await store.AddAsync(project);
            await shell.TogglePinAsync(new SidebarPin(SidebarPin.Note, note.Id));
            await shell.TogglePinAsync(new SidebarPin(SidebarPin.Project, project.Id));
            Check(log, DataChanges.Watching, "something pinned: writes are listened to");

            // renamed elsewhere: the pin follows
            note.Title = "Dentist: questions";
            await store.UpdateAsync(note);
            DataChanges.FlushNow();
            await Until(() => shell.Pins.FirstOrDefault()?.Title == "Dentist: questions", 40);
            Check(log, shell.Pins.FirstOrDefault()?.Title == "Dentist: questions", "renamed: the pin says the new title");

            // the trash: hidden, kept; back again; deleted for good: let go
            note.IsTrashed = true;
            await store.UpdateAsync(note);
            await PinsHeard200(shell);
            Check(log, shell.Pins.Count == 1 && settings.Pins.Count == 2, "in the trash: its pin hides (kept, in case it comes back)");
            note.IsTrashed = false;
            await store.UpdateAsync(note);
            await PinsHeard200(shell);
            Check(log, shell.Pins.Count == 2 && shell.Pins[0].Pin.Kind == SidebarPin.Note, "restored: the pin is back, in its place");
            await store.DeleteAsync(note);
            await PinsHeard200(shell);
            Check(log, shell.Pins.Count == 1 && settings.Pins.Count == 1, "deleted for good: the pin goes");

            // private, while private items are hidden
            settings.ShowPrivate = false;
            await Task.Delay(300);
            project.IsPrivate = true;
            await store.UpdateAsync(project);
            await PinsHeard200(shell);
            Check(log, shell.Pins.Count == 0 && settings.Pins.Count == 1, "made private (private items hidden): its pin hides, kept");
            settings.ShowPrivate = true;
            await Task.Delay(300);
            await shell.RefreshPinsAsync();
            Check(log, shell.Pins.Count == 1, "private items shown: back");
            project.IsPrivate = false;
            await store.UpdateAsync(project);
            settings.ShowPrivate = false;
            await Task.Delay(300);

            // a private tab, hidden: its pins hide too
            settings.PrivateTabs = string.Join(",", PrivacyState.ParseTabs(tabsBefore).Append("Projects"));
            await Task.Delay(500);
            await shell.RefreshPinsAsync();
            Check(log, shell.Pins.Count == 0 && settings.Pins.Count == 1, "the Projects tab private and hidden: its pins hide");
            settings.PrivateTabs = tabsBefore;
            await Task.Delay(500);
            await shell.RefreshPinsAsync();
            Check(log, shell.Pins.Count == 1, "the tab back: its pins too");
        }
        finally
        {
            settings.PrivateTabs = tabsBefore;
            settings.ShowPrivate = showPrivate;
            await Task.Delay(300);
            await PinsReset200(vm);
        }
    }

    // ===== the order; the tabs' menus; Ctrl+K =====

    private static async Task PinOrder200Async(MainWindowViewModel vm, StringBuilder log)
    {
        try
        {
            await PinsReset200(vm);
            var shell = vm.Shell!;
            var a = await PinNote200("Alpha list");
            var b = await PinNote200("Bravo list");
            var c = await PinNote200("Charlie list");
            // a tab's own menu: the same command for every kind
            foreach (var note in new[] { a, b, c }) PinState.Toggle.Execute(note);
            await Until(() => shell.Pins.Count == 3, 40);
            string Order() => string.Join(", ", shell.Pins.Select(p => p.Title[..1]));
            Check(log, Order() == "A, B, C", $"pinned from a tab's menu: {Order()}");
            var text = new Converters.SidebarPinTextConverter();
            Check(log, (string)text.Convert([a, PinState.Version], typeof(string), null, System.Globalization.CultureInfo.CurrentCulture) == "Unpin from the sidebar"
                && (string)text.Convert([new Note { Id = 999999 }, PinState.Version], typeof(string), null, System.Globalization.CultureInfo.CurrentCulture) == "Pin to the sidebar",
                "the menus say “Pin to the sidebar” or “Unpin from the sidebar”");

            await shell.MovePinDownCommand.ExecuteAsync(shell.Pins[0]);
            Check(log, Order() == "B, A, C", $"Move down: {Order()}");
            await shell.MovePinUpCommand.ExecuteAsync(shell.Pins[2]);
            Check(log, Order() == "B, C, A", $"Move up: {Order()}");
            // dragged: onto the top half of the first (before it), onto the lower half of the last (after it)
            await shell.DropOnPinCommand.ExecuteAsync(new DropEventArgs { Data = shell.Pins[2], Target = shell.Pins[0], Position = new Point(40, 6) });
            Check(log, Order() == "A, B, C", $"dragged to the top: {Order()}");
            await shell.DropOnPinCommand.ExecuteAsync(new DropEventArgs { Data = shell.Pins[0], Target = shell.Pins[2], Position = new Point(40, 30) });
            Check(log, Order() == "B, C, A", $"dragged to the end: {Order()}");
            Check(log, Svc<SettingsService>().Current.Pins.Select(p => p.Id).SequenceEqual([b.Id, c.Id, a.Id]), "the order is remembered");

            // Ctrl+K: pin or unpin what's open
            await PageAsync<NotesViewModel>(vm, "Notes", b.Id, 1200);
            var palette = Microsoft.Extensions.DependencyInjection.ActivatorUtilities.CreateInstance<CommandPaletteViewModel>(App.Services, shell, vm);
            palette.Query = "unpin";
            await Task.Delay(1200);
            var unpin = palette.Results.FirstOrDefault(r => r.Title == "Unpin this note from the sidebar");
            Check(log, unpin != null, "Ctrl+K: “Unpin this note from the sidebar”");
            if (unpin != null) await palette.ExecuteCommand.ExecuteAsync(unpin);
            await Until(() => shell.Pins.Count == 2, 30);
            Check(log, Order() == "C, A", $"unpinned from Ctrl+K: {Order()}");
            var palette2 = Microsoft.Extensions.DependencyInjection.ActivatorUtilities.CreateInstance<CommandPaletteViewModel>(App.Services, shell, vm);
            palette2.Query = "pin";
            await Task.Delay(1200);
            Check(log, palette2.Results.Any(r => r.Title == "Pin this note to the sidebar"), "and “Pin this note to the sidebar” again");

            // the pin's own menu: Unpin
            await shell.UnpinCommand.ExecuteAsync(shell.Pins[0]);
            Check(log, Order() == "A", $"Unpin from its menu: {Order()}");
        }
        finally
        {
            await PinsReset200(vm);
        }
    }

    // ===== locking =====

    private static async Task PinLock200Async(MainWindowViewModel vm, StringBuilder log)
    {
        try
        {
            await PinsReset200(vm);
            var note = await PinNote200("Tax papers");
            await vm.Shell!.TogglePinAsync(new SidebarPin(SidebarPin.Note, note.Id));
            await vm.LockAsync();
            await Until(() => vm.Shell == null, 30);
            Check(log, !DataChanges.Watching, "locked: nothing listened to");
            await Unlock200(vm);
            await Until(() => vm.Shell?.HasPins == true, 60);
            Check(log, vm.Shell?.Pins.FirstOrDefault()?.Title == "Tax papers", "unlocked: the pin is there, with its title");
            Check(log, DataChanges.Watching, "and listened for again");
        }
        finally
        {
            await PinsReset200(vm);
        }
    }

    // ===== pictures =====

    private static async Task PinLook200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        var theme = settings.Theme;
        try
        {
            await PinsReset200(vm);
            var shell = vm.Shell!;
            var store = Svc<DataStore>();
            var note = await PinNote200("Weekly review");
            var board = new Board { Name = "Garden ideas" };
            var playlist = new MusicPlaylist { Name = "Focus", Color = "orange" };
            var project = new Project { Name = "Shed rebuild", Color = "green" };
            await store.AddAsync(board);
            await store.AddAsync(playlist);
            await store.AddAsync(project);
            foreach (object item in new object[] { note, board, playlist, project }) await shell.TogglePinAsync(SidebarPin.For(item)!);
            await shell.OpenPinCommand.ExecuteAsync(shell.Pins[0]);
            await Task.Delay(1200);
            Capture(window, Path.Combine(dir, "pin-sidebar.png"));
            var view = ShellView200(window)!;
            Check(log, view.TestPinsPanel.ActualHeight > 4 * 34, $"four pins under the tabs ({view.TestPinsPanel.ActualHeight:0} px)");
            settings.Theme = "graphite";
            await Task.Delay(900);
            Capture(window, Path.Combine(dir, "pin-sidebar-dark.png"));
            settings.Theme = theme;
            settings.SidebarCollapsed = true;
            await Task.Delay(900);
            Capture(window, Path.Combine(dir, "pin-collapsed.png"));
            Check(log, view.TestPinsPanel.IsVisible, "the compact sidebar keeps the pins (icons)");
            settings.SidebarCollapsed = false;
            await Task.Delay(600);
        }
        finally
        {
            settings.Theme = theme;
            settings.SidebarCollapsed = false;
            await PinsReset200(vm);
        }
    }
}
#endif
