using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Satchel.ViewModels;

namespace Satchel.Views.Pages;

/// <summary>
/// Gamble → Spin &amp; Go. While a session runs, keys 1–8 log a game finished in that place (not while typing). Files and folders
/// dropped on the page are brought in (tournament summaries, hand histories).
/// </summary>
public partial class GambleSpinsView : UserControl
{
    public GambleSpinsView()
    {
        InitializeComponent();
        // Tournament summaries and hand histories dropped anywhere on the page (folders too).
        _ = new Controls.FileDropTarget(this, DropZone, Services.Poker.SpinImportService.CanRead,
            paths => DataContext is GambleSpinsViewModel vm ? vm.ImportPathsAsync(paths) : Task.CompletedTask, folders: true);
        Loaded += (_, _) =>
        {
            if (DataContext is GambleSpinsViewModel { HasLive: true } && !IsKeyboardFocusWithin) Focus();
        };
    }

    private async void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (DataContext is not GambleSpinsViewModel { HasLive: true, Logger: { } logger } || Keyboard.Modifiers != ModifierKeys.None
            || Keyboard.FocusedElement is TextBoxBase) return;
        int place = e.Key switch
        {
            >= Key.D1 and <= Key.D8 => e.Key - Key.D0,
            >= Key.NumPad1 and <= Key.NumPad8 => e.Key - Key.NumPad0,
            _ => 0
        };
        if (place == 0) return;
        e.Handled = true;
        await logger.LogPlaceAsync(place);
    }
}
