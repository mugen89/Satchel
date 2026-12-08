#if DEBUG
using System.IO;
using System.Text;
using System.Windows.Controls;
using Satchel.Services;
using Satchel.ViewModels;

namespace Satchel;

/// <summary>
/// 2.0.0 (41): the gallery to add widgets — every widget with a line on what it shows and the shape of its preview; grouped
/// like the sidebar (its groups in its order, a tab moved to another group takes its widgets along), one group at a time
/// (picked with its pill), a widget added from its tile, a group emptied and back; the look, light and dark.
/// </summary>
internal static partial class DebugAutomation
{
    private static async Task AddWidgetsGallery200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var shell = vm.Shell!;
        var settings = Svc<SettingsService>().Current;
        var groupsBefore = settings.SidebarGroups;
        await SplitReset200(vm);
        var dash = await PageAsync<DashboardViewModel>(vm, "Dashboard", wait: 900);
        WidgetsHide200(dash);
        var shown = new List<WidgetViewModel>();
        try
        {
            // every widget: a line on what it shows (two lines at most) and a preview
            var all = dash.AllWidgets;
            var missing = all.Where(w => !WidgetGallery.Has(w.Key) || w.Blurb.Length is 0 or > 62).Select(w => w.Key).ToList();
            Check(log, all.Count >= 58 && missing.Count == 0 && all.Select(w => w.Sketch).Distinct().Count() >= 14,
                $"all {all.Count} widgets have their line and their preview ({all.Select(w => w.Sketch).Distinct().Count()} shapes){(missing.Count > 0 ? " — not: " + string.Join(", ", missing) : "")}");

            dash.IsCustomizing = true;
            await Task.Delay(300);
            var names = dash.GalleryGroups.Select(g => g.Title).ToList();
            int inGroups = dash.GalleryGroups.Sum(g => g.Count);
            bool each = dash.GalleryGroups.All(g => g.Items.All(w => DashboardViewModel.GroupOf(w).Equals(g.Name, StringComparison.CurrentCultureIgnoreCase)));
            // the sidebar's groups in its order (as it shows them)
            var sidebar = shell.NavItems.Select(n => n.Section).Where(s => s.Length > 0).Distinct().ToList();
            var groupOrder = dash.GalleryGroups.Where(g => g.Name.Length > 0).Select(g => sidebar.IndexOf(g.Name)).ToList();
            Check(log, inGroups == dash.HiddenWidgets.Count && each && groupOrder.All(i => i >= 0) && groupOrder.SequenceEqual(groupOrder.Order())
                       && (dash.GalleryGroups.FirstOrDefault()?.Name.Length != 0 || names[0] == "General"),
                $"Add widgets: every widget not on the dashboard, grouped like the sidebar, in its order — {string.Join(", ", dash.GalleryGroups.Select(g => $"{g.Title} {g.Count}"))}");
            var habitsGroup = shell.FindNav("Habits")!.Section;
            Check(log, dash.GalleryGroups.FirstOrDefault(g => g.Items.Any(w => w.Key == "habits"))?.Name == habitsGroup
                       && dash.GalleryGroups.FirstOrDefault(g => g.Items.Any(w => w.Key == "recent"))?.Name == shell.FindNav("Recent")!.Section
                       && dash.GalleryGroups.FirstOrDefault(g => g.Items.Any(w => w.Key == "year"))?.Title == "General",
                $"each with its tab: Habits today in {habitsGroup}, Recently changed in {shell.FindNav("Recent")!.Section}, Year progress (no tab) in General");
            Check(log, dash.GalleryGroup == dash.GalleryGroups.FirstOrDefault() && dash.GalleryGroups.Count(g => g.IsSelected) == 1
                       && dash.GalleryGroup!.Items.Select(w => w.Title).SequenceEqual(dash.GalleryGroup.Items.Select(w => w.Title).Order(StringComparer.CurrentCultureIgnoreCase)),
                $"one group at a time — the first to start with ({dash.GalleryGroup?.Title}), its widgets by name");

            // a group picked with its pill
            var moneyGroup = shell.FindNav("Money")!.Section;
            var pills = FindVisuals<RadioButton>(window).Where(r => r.GroupName == "widgetGallery").ToList();
            var pill = pills.FirstOrDefault(r => r.DataContext is WidgetGroup g && g.Name == moneyGroup);
            if (pill != null) pill.IsChecked = true;
            await Task.Delay(200);
            Check(log, pill != null && dash.GalleryGroup?.Name == moneyGroup && dash.GalleryGroups.Count(g => g.IsSelected) == 1 && pills.Count == dash.GalleryGroups.Count
                       && dash.GalleryGroup.Items.Any(w => w.Key == "bills"),
                $"its pill clicked: {moneyGroup} — {string.Join(", ", dash.GalleryGroup?.Items.Select(w => w.Title) ?? [])}");

            // added from its tile; the gallery stays on the group
            int count = dash.GalleryGroup!.Count;
            var tile = FindVisuals<Button>(window).FirstOrDefault(b => b.DataContext is UpcomingBillsWidget && b.Command == dash.ShowWidgetCommand);
            tile?.Command.Execute(tile.CommandParameter);
            await Task.Delay(200);
            var bills = dash.Widgets.OfType<UpcomingBillsWidget>().FirstOrDefault();
            if (bills != null) shown.Add(bills);
            Check(log, tile != null && bills != null && dash.GalleryGroup?.Name == moneyGroup && dash.GalleryGroup.Count == count - 1 && dash.GalleryGroup.Items.All(w => w.Key != "bills"),
                $"its tile clicked: Upcoming bills on the dashboard, {moneyGroup} still showing ({count - 1} left)");
            if (bills != null) dash.HideWidgetCommand.Execute(bills);
            shown.Remove(bills!);
            Check(log, dash.GalleryGroup?.Name == moneyGroup && dash.GalleryGroup.Count == count && dash.GalleryGroup.Items.Any(w => w.Key == "bills"), "hidden again: back in its group");

            // a group emptied: it goes, the first one shows; its widgets hidden again: it's back (and shown, as picked)
            var small = dash.GalleryGroups.Where(g => g.Name != moneyGroup).OrderBy(g => g.Count).First();
            small.IsSelected = true;
            foreach (var w in small.Items.ToList())
            {
                dash.ShowWidgetCommand.Execute(w);
                shown.Add(w);
            }
            Check(log, dash.GalleryGroups.All(g => g.Name != small.Name) && dash.GalleryGroup == dash.GalleryGroups.FirstOrDefault(),
                $"all of {small.Title}'s widgets added: the group goes, {dash.GalleryGroup?.Title} shows");
            foreach (var w in shown.ToList())
            {
                dash.HideWidgetCommand.Execute(w);
                shown.Remove(w);
            }
            Check(log, dash.GalleryGroup?.Name == small.Name && dash.GalleryGroup.Count == small.Count, $"hidden again: {small.Title} is back, and showing");

            // a tab moved to another group in the sidebar: its widgets follow
            dash.IsCustomizing = false;
            var to = habitsGroup == "Media" ? "Tools" : "Media";
            await shell.MoveTabToGroupCommand.ExecuteAsync(shell.FindNav("Habits")!.GroupMoves.First(m => m.Group == to));
            dash.IsCustomizing = true;
            await Task.Delay(200);
            Check(log, shell.FindNav("Habits")!.Section == to && dash.GalleryGroups.FirstOrDefault(g => g.Items.Any(w => w.Key == "habits"))?.Name == to,
                $"Habits moved to {to} in the sidebar: Habits today is under {to} too");
        }
        finally
        {
            foreach (var w in shown) dash.HideWidgetCommand.Execute(w);
            dash.IsCustomizing = false;
            if (groupsBefore.Length == 0) shell.ResetGroups();
            else if (settings.SidebarGroups != groupsBefore)
            {
                settings.SidebarGroups = groupsBefore;
                shell.ResetGroups();
                settings.SidebarGroups = groupsBefore;
            }
        }
    }

    private static async Task AddWidgetsLook200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        var theme = settings.Theme;
        var shell = vm.Shell!;
        await SplitReset200(vm);
        var dash = await PageAsync<DashboardViewModel>(vm, "Dashboard", wait: 900);
        WidgetsHide200(dash);
        try
        {
            dash.IsCustomizing = true;
            var track = dash.GalleryGroups.FirstOrDefault(g => g.Name == shell.FindNav("Habits")!.Section) ?? dash.GalleryGroups.First();
            track.IsSelected = true;
            Svc<ToastService>().Toasts.Clear();
            await Task.Delay(900);
            Capture(window, Path.Combine(dir, "add-widgets.png"));
            var money = dash.GalleryGroups.FirstOrDefault(g => g.Name == shell.FindNav("Money")!.Section) ?? dash.GalleryGroups.Last();
            money.IsSelected = true;
            settings.Theme = "graphite";
            await Task.Delay(900);
            Capture(window, Path.Combine(dir, "add-widgets-dark.png"));
            var tiles = FindVisuals<Button>(window).Count(b => b.DataContext is WidgetViewModel && b.Command == dash.ShowWidgetCommand);
            Check(log, tiles == money.Count, $"pictures: add-widgets ({track.Title}), add-widgets-dark ({money.Title}: {tiles} previews)");
        }
        finally
        {
            settings.Theme = theme;
            dash.IsCustomizing = false;
        }
    }
}
#endif
