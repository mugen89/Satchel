using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Satchel.Core;
using Satchel.Services;
using Satchel.ViewModels;

namespace Satchel.Views.Pages;

public partial class SettingsView : UserControl
{
    private SettingsViewModel? _vm;

    /// <summary>Each section is its own sub-tab: only the one picked in the side list is shown.</summary>
    private static readonly string[] Sections = { "Appearance", "General", "Bindings", "Keys", "Online", "Security", "Privacy", "Data", "Updates", "About" };

    public SettingsView()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (_vm != null) _vm.SectionRequested -= ShowSection;
            _vm = e.NewValue as SettingsViewModel;
            if (_vm != null) _vm.SectionRequested += ShowSection;
            // Opened straight at a section (e.g. Key bindings from search), or back at the last one.
            ShowSection(_vm?.PendingSection ?? _vm?.ActiveSection ?? "Appearance");
        };
        ShowSection("Appearance");
    }

    private void ShowSection(string section)
    {
        if (Array.IndexOf(Sections, section) < 0) section = "Appearance";
        foreach (var name in Sections)
            if (FindName(name) is FrameworkElement el)
                el.Visibility = name == section ? Visibility.Visible : Visibility.Collapsed;
        if (_vm != null)
        {
            _vm.PendingSection = null;
            if (_vm.ActiveSection != section) _vm.ActiveSection = section; // raises SectionRequested again; harmless
        }
        Scroll.ScrollToTop();
    }

    private void OnAccentClick(object sender, MouseButtonEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is AccentChoice choice) _vm?.SetAccentCommand.Execute(choice.Key);
    }

    private void OnScaleChanged(object sender, RoutedPropertyChangedEventArgs<double> e) => _vm?.ScaleChangedCommand.Execute(null);

    // ----- key bindings: after a click, a box listens for the keys you press -----

    private void OnKeyBoxClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: KeyBindingRow row } box || _vm == null) return;
        _vm.RecordKeyCommand.Execute(row);
        if (!row.IsRecording) return;
        KeyBindingService.Recorder = box;
        Keyboard.Focus(box);
    }

    private void OnKeyBoxKeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not Button { DataContext: KeyBindingRow { IsRecording: true } row } || _vm == null) return;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var mods = Keyboard.Modifiers;
        // Tab (or Shift+Tab) stops listening and moves on, like anywhere else.
        if (key == Key.Tab && (mods & ~ModifierKeys.Shift) == ModifierKeys.None)
        {
            _vm.CancelKeyRecording();
            return;
        }
        e.Handled = true;
        if (key == Key.Escape && mods == ModifierKeys.None) _vm.CancelKeyRecording();
        else if (KeyChord.IsModifierKey(key)) SettingsViewModel.PreviewKeys(row, mods);
        else _vm.CommitKey(row, KeyChord.From(mods, key));
    }

    private void OnKeyBoxKeyUp(object sender, KeyEventArgs e)
    {
        if (sender is not Button { DataContext: KeyBindingRow { IsRecording: true } row }) return;
        e.Handled = true; // a lone Alt mustn't open the window menu
        SettingsViewModel.PreviewKeys(row, Keyboard.Modifiers);
    }

    private void OnKeyBoxLostFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (sender is Button { DataContext: KeyBindingRow { IsRecording: true } }) _vm?.CancelKeyRecording();
    }
}
