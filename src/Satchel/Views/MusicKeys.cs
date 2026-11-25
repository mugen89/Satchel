using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Satchel.Services;

namespace Satchel.Views;

/// <summary>What the detached player's windows have in common for the service.</summary>
internal interface IMusicWindow
{
    void ApplyOnTop(bool onTop);
}

/// <summary>The keys of the detached music player, whatever it looks like (1.5.16).</summary>
internal static class MusicKeys
{
    /// <summary>Runs a key; true when it was one of the player's.</summary>
    public static bool Handle(MusicWindowService service, KeyEventArgs e)
    {
        var player = service.Player;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        switch (key)
        {
            case Key.MediaPlayPause: player.PlayPause(); return true;
            case Key.MediaNextTrack: player.Next(); return true;
            case Key.MediaPreviousTrack: player.Previous(); return true;
        }
        // Satchel's own music keys (Ctrl+Shift+…) work here too
        if (Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift))
        {
            switch (key)
            {
                case Key.Space: player.PlayPause(); return true;
                case Key.Right: player.Next(); return true;
                case Key.Left: player.Previous(); return true;
                case Key.Up: player.ChangeVolume(5); return true;
                case Key.Down: player.ChangeVolume(-5); return true;
                default: return false;
            }
        }
        if (Keyboard.Modifiers != ModifierKeys.None || Keyboard.FocusedElement is TextBoxBase) return false;
        // an open list of choices, or a menu, keeps its keys
        if (Keyboard.FocusedElement is ComboBox or ComboBoxItem && key is Key.Up or Key.Down or Key.Space or Key.Enter or Key.Escape) return false;
        if (Keyboard.FocusedElement is MenuItem or ContextMenu) return false;
        switch (key)
        {
            case Key.Space or Key.K: player.PlayPause(); return true;
            case Key.Left: player.Skip(-5); return true;
            case Key.Right: player.Skip(5); return true;
            case Key.J: player.Skip(-10); return true;
            case Key.L: player.Skip(10); return true;
            case Key.Up: player.ChangeVolume(5); return true;
            case Key.Down: player.ChangeVolume(-5); return true;
            case Key.N: player.Next(); return true;
            case Key.P: player.Previous(); return true;
            case Key.M: player.ToggleMuteCommand.Execute(null); return true;
            case Key.S: player.Shuffle = !player.Shuffle; return true;
            case Key.R: player.CycleRepeatCommand.Execute(null); return true;
            // (once the key is dealt with: its window closes)
            case Key.V: System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(() => service.NextLookCommand.Execute(null)); return true;
            default: return false;
        }
    }
}
