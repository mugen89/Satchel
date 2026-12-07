using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Shell;
using Microsoft.Extensions.DependencyInjection;
using Satchel.Behaviors;
using Satchel.Core;
using Satchel.Services;
using Satchel.ViewModels;

namespace Satchel;

public partial class MainWindow : Window
{
    private bool _closeConfirmed;

    public MainWindow()
    {
        InitializeComponent();
        DnD.Root = DragRoot;
        Title = AppInfo.Name;
        bool restored = RestorePlacement();
        SourceInitialized += (_, _) =>
        {
            HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)?.AddHook(WndProc);
            // Satchel travels between PCs on a flash drive: a size saved on a big monitor must still fit a laptop's screen,
            // and the first start opens at a comfortable size for this screen.
            WindowFit.FitMinimumSize(this);
            WindowFit.EnsureOnScreen(this, restored ? 1.0 : 0.92);
        };
        Immersive.Changed += OnImmersiveChanged;
        Closed += (_, _) => Immersive.Changed -= OnImmersiveChanged;
        // Maximized on another monitor (or after the screen setup changed): the overhang may differ.
        SizeChanged += (_, _) => { if (WindowState == WindowState.Maximized) UpdateMaximizedMargin(); };
        StateChanged += OnStateChanged;
        // 2.0.0: what you click or type here is the open page's doing (tabs in their own windows keep in step with it)
        // (side by side: the page on the side you clicked or typed on)
        PreviewMouseDown += (_, e) => NoteInput(e.OriginalSource);
        PreviewMouseUp += (_, e) => NoteInput(e.OriginalSource);
        PreviewKeyDown += (_, e) => NoteInput(e.OriginalSource);
        PreviewTextInput += (_, e) => NoteInput(e.OriginalSource);
        Deactivated += (_, _) => Vm.Shell?.ReloadStale();
        PreviewKeyDown += OnPreviewKeyDown;
        PreviewMouseDown += OnPreviewMouseDown;
        // 2.0.0: dialogs and toasts open in the window you used last (this one, or a tab in its own window)
        Activated += (_, _) =>
        {
            WindowPlaces.Used(this);
            DataChanges.Input(Vm.Shell?.ActivePage);
        };
        Closing += OnClosing;
        // 2.0.0: back from the tray — the tabs' windows come back too, and the toasts by the clock go
        IsVisibleChanged += (_, e) =>
        {
            if (e.NewValue is not true || !WindowPlaces.MainHidden) return;
            WindowPlaces.MainHidden = false;
            App.Services.GetRequiredService<TabWindowService>().ShowHidden();
            App.Services.GetRequiredService<ToastService>().DismissIn(WindowPlaces.Corner);
        };
        Loaded += (_, _) =>
        {
            var music = App.Services.GetRequiredService<MusicService>();
            music.Attach(MusicPlayer);
            MusicHost = MusicPlayer;
            App.Services.GetRequiredService<PodcastService>().Attach(PodcastPlayer);
        };
#if DEBUG
        Loaded += (_, _) => DebugAutomation.Run(this);
#endif
    }

    private MainWindowViewModel Vm => (MainWindowViewModel)DataContext;
    private static DialogService Dialogs => App.Services.GetRequiredService<DialogService>();

    /// <summary>The background music player (shown over the Music page's video slot when asked).</summary>
    public static Controls.YouTubePlayer? MusicHost { get; private set; }
    private AppSettings Settings => App.Services.GetRequiredService<SettingsService>().Current;

    public void BringToFront()
    {
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Show();
        Activate();
        Topmost = true;
        Topmost = false;
        Focus();
    }

    private void OnMinimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void OnMaximize(object sender, RoutedEventArgs e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void OnClose(object sender, RoutedEventArgs e) => Close();

    private async void OnStateChanged(object? sender, EventArgs e)
    {
        MaxButton.Content = WindowState == WindowState.Maximized ? Glyphs.ChromeRestore : Glyphs.ChromeMaximize;
        UpdateMaximizedMargin();
        // (with tabs in their own windows: once they're all minimized too)
        if (WindowState == WindowState.Minimized && Settings.LockOnMinimize && Vm.IsUnlocked && App.Services.GetRequiredService<TabWindowService>().AllMinimized())
            await Vm.LockAsync();
    }

    /// <summary>
    /// A maximized window hangs over the screen edges by its (invisible) resize frame — Windows does that whatever
    /// WM_GETMINMAXINFO asks for — so the content steps in by that much: the caption buttons, the sidebar's edge and the
    /// bottom row all stay on screen.
    /// </summary>
    private void UpdateMaximizedMargin()
    {
        var chrome = WindowChrome.GetWindowChrome(this);
        if (WindowState != WindowState.Maximized || _immersive)
        {
            RootGrid.Margin = new Thickness(0);
            if (chrome != null && !_immersive) chrome.CaptionHeight = 44;
            return;
        }
        var hwnd = new WindowInteropHelper(this).Handle;
        if (WindowFit.Bounds(this) is not { } r || WindowFit.MonitorOf(hwnd) is not { } m) return;
        double s = WindowFit.Scale(this);
        var margin = new Thickness(Math.Max(0, m.Work.Left - r.Left) / s, Math.Max(0, m.Work.Top - r.Top) / s,
            Math.Max(0, r.Right - m.Work.Right) / s, Math.Max(0, r.Bottom - m.Work.Bottom) / s);
        RootGrid.Margin = margin;
        if (chrome != null) chrome.CaptionHeight = 44 + margin.Top;
    }

    /// <summary>2.0.0: what you click or type is the doing of the page it's on (side by side: that side's).</summary>
    private void NoteInput(object? source)
    {
        if (DataChanges.Watching) DataChanges.Input(Vm.Shell?.PageFor(source as DependencyObject));
    }

    private void OnPreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (!Vm.IsUnlocked || Dialogs.IsOpenIn(null) || Vm.Palette != null) return;
        if (e.ChangedButton == MouseButton.XButton1) { _ = Vm.Shell?.GoBack(); e.Handled = true; }
        else if (e.ChangedButton == MouseButton.XButton2) { _ = Vm.Shell?.GoForward(); e.Handled = true; }
    }

    /// <summary>Focus is in a text box — or in a spreadsheet, which uses Ctrl+Shift+arrows and Alt+digits itself.</summary>
    private static bool IsTyping => Keyboard.FocusedElement is System.Windows.Controls.Primitives.TextBoxBase or System.Windows.Controls.PasswordBox or Controls.SheetGrid;

    /// <summary>Ctrl+0, Ctrl+1 and Ctrl+2 in a rich text editor: normal text, heading, subheading.</summary>
    private static bool IsEditorKey(Key key, ModifierKeys mods) =>
        mods == ModifierKeys.Control && key is Key.D0 or Key.D1 or Key.D2 && Keyboard.FocusedElement is System.Windows.Controls.RichTextBox;

    private async void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        // A box in Settings → Key bindings is listening: every key goes to it.
        if (KeyBindingService.Recorder is { } recorder)
        {
            if (ReferenceEquals(Keyboard.FocusedElement, recorder)) return;
            KeyBindingService.Recorder = null;
        }
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.DeadCharProcessed) key = e.DeadCharProcessedKey; // ` and ^ are dead keys on some layouts
        var mods = Keyboard.Modifiers;
        bool ctrl = mods.HasFlag(ModifierKeys.Control);
        var music = Vm.Music;

        if (key == Key.Escape)
        {
            // 2.0.0: tags suggested as you type go first
            if (TagSuggest.CloseOpen()) { e.Handled = true; return; }
            if (Vm.Palette != null) { Vm.Palette = null; e.Handled = true; return; }
            if (Dialogs.CloseTop()) { e.Handled = true; return; }
            // side by side: Esc in the picker makes it one tab again
            if (Vm.IsUnlocked && !DnD.IsDragging && Vm.Shell is { IsPicking: true, IsSideActive: true } picking)
            {
                e.Handled = true;
                await picking.CloseSide();
                return;
            }
            // (side by side: the side you're working in)
            if (Vm.IsUnlocked && !DnD.IsDragging && Vm.Shell?.ActivePage?.OnEscape() == true) e.Handled = true;
            return;
        }

        // Media keys and music shortcuts work everywhere (even on the lock screen).
        switch (key)
        {
            case Key.MediaPlayPause when music.HasTrack:
            case Key.Space when mods == (ModifierKeys.Control | ModifierKeys.Shift) && music.HasTrack:
                music.PlayPause();
                e.Handled = true;
                return;
            case Key.MediaNextTrack when music.HasTrack:
            case Key.Right when mods == (ModifierKeys.Control | ModifierKeys.Shift) && music.HasTrack && !IsTyping:
                music.Next();
                e.Handled = true;
                return;
            case Key.MediaPreviousTrack when music.HasTrack:
            case Key.Left when mods == (ModifierKeys.Control | ModifierKeys.Shift) && music.HasTrack && !IsTyping:
                music.Previous();
                e.Handled = true;
                return;
            case Key.Up when mods == (ModifierKeys.Control | ModifierKeys.Shift) && music.HasTrack && !IsTyping:
                music.ChangeVolume(+5);
                e.Handled = true;
                return;
            case Key.Down when mods == (ModifierKeys.Control | ModifierKeys.Shift) && music.HasTrack && !IsTyping:
                music.ChangeVolume(-5);
                e.Handled = true;
                return;
            case Key.MediaStop when music.HasTrack:
                music.Stop();
                e.Handled = true;
                return;
        }

        if (!Vm.IsUnlocked) return;
        bool dialogOpen = Dialogs.IsOpenIn(null);
        var shell = Vm.Shell;

        // Your own key bindings (Settings → Key bindings): a key for any tab, and for showing / hiding private items.
        // In a note editor, Ctrl+0 / 1 / 2 stay with the text (normal, heading, subheading).
        if (!dialogOpen && shell != null && !KeyChord.IsModifierKey(key) && !IsEditorKey(key, mods) && shell.TryRunKeyBinding(KeyChord.From(mods, key)))
        {
            e.Handled = true;
            Vm.Palette = null;
            return;
        }

        // Alt+Left / Alt+Right: back and forward.
        if (mods == ModifierKeys.Alt && !dialogOpen && Vm.Palette == null && shell != null && key is Key.Left or Key.Right)
        {
            e.Handled = true;
            if (key == Key.Left) await shell.GoBack();
            else await shell.GoForward();
            return;
        }

        // Alt+1…9: dashboard profiles (digits on the main row only — Alt+numpad digits type special characters).
        if (mods == ModifierKeys.Alt && !dialogOpen && Vm.Palette == null && shell != null && key is >= Key.D1 and <= Key.D9 && !IsTyping)
        {
            if (shell.OpenDashboardProfileAt(key - Key.D1)) e.Handled = true;
            return;
        }

        // F5 (1.5.0): every tab reloads, and mail, videos, feeds, stocks and GitHub are checked now.
        if (key == Key.F5 && mods == ModifierKeys.None && !dialogOpen && shell != null)
        {
            e.Handled = true;
            Vm.Palette = null;
            await shell.RefreshAllAsync();
            return;
        }

        // F6 (2.0.0): two tabs side by side — the keys go to the other side.
        if (key == Key.F6 && mods == ModifierKeys.None && !dialogOpen && Vm.Palette == null && shell is { IsSplit: true })
        {
            e.Handled = true;
            shell.FocusSide(!shell.IsSideActive);
            return;
        }

        // F1: keyboard cheat sheet.
        if (key == Key.F1 && mods == ModifierKeys.None && !dialogOpen)
        {
            e.Handled = true;
            Vm.Palette = null;
            await App.Services.GetRequiredService<DialogService>().ShowAsync(new ViewModels.Dialogs.ShortcutsDialogViewModel());
            return;
        }

        if (!ctrl) return;

        // Ctrl+Shift combinations.
        if (mods == (ModifierKeys.Control | ModifierKeys.Shift))
        {
            switch (key)
            {
                case Key.D when !dialogOpen:
                    e.Handled = true;
                    Vm.Palette = null;
                    shell?.NavigateTo("Today");
                    return;
                case Key.T when !dialogOpen:
                    e.Handled = true;
                    Vm.Palette = null;
                    await Vm.StartTimerPromptAsync();
                    return;
                case Key.Tab when !dialogOpen:
                    e.Handled = true;
                    Vm.Palette = null;
                    shell?.NavigateRelative(-1);
                    return;
            }
        }

        switch (key)
        {
            case Key.OemQuestion when !dialogOpen:
                e.Handled = true;
                Vm.Palette = null;
                await App.Services.GetRequiredService<DialogService>().ShowAsync(new ViewModels.Dialogs.ShortcutsDialogViewModel());
                return;
            case Key.Tab when mods == ModifierKeys.Control && !dialogOpen:
                e.Handled = true;
                Vm.Palette = null;
                shell?.NavigateRelative(+1);
                return;
            // 2.0.0: two tabs side by side — one tab again
            case Key.W when mods == ModifierKeys.Control && !dialogOpen && Vm.Palette == null && shell is { IsSplit: true }:
                e.Handled = true;
                await shell.CloseSide();
                return;
            case Key.T when mods == ModifierKeys.Control && !dialogOpen:
                e.Handled = true;
                Vm.Palette = null;
                shell?.NavigateTo("Clock");
                return;
            case var k when mods == ModifierKeys.Control && (k is Key.Oem5 or Key.OemBackslash or Key.Oem3 || IsKeyUnderEsc(k)):
                e.Handled = true;
                if (shell != null) shell.IsSidebarCollapsed = !shell.IsSidebarCollapsed;
                return;
            case Key.OemPlus or Key.Add when mods == ModifierKeys.Control:
                e.Handled = true;
                Settings.UiScale = Math.Min(1.4, Math.Round(Settings.UiScale + 0.05, 2));
                return;
            case Key.OemMinus or Key.Subtract when mods == ModifierKeys.Control:
                e.Handled = true;
                Settings.UiScale = Math.Max(0.8, Math.Round(Settings.UiScale - 0.05, 2));
                return;
            // In a rich text editor Ctrl+0 means "normal text" (like Ctrl+1 / Ctrl+2 for headings).
            case Key.D0 or Key.NumPad0 when mods == ModifierKeys.Control && Keyboard.FocusedElement is not System.Windows.Controls.RichTextBox:
                e.Handled = true;
                Settings.UiScale = 1.0;
                return;
        }

        switch (key)
        {
            case Key.K:
            case Key.P when !dialogOpen:
                if (!dialogOpen) Vm.OpenPalette();
                e.Handled = true;
                break;
            case Key.L:
                e.Handled = true;
                await Vm.LockAsync();
                break;
            case >= Key.D1 and <= Key.D9 when !dialogOpen && Keyboard.Modifiers == ModifierKeys.Control && !IsEditorKey(key, mods):
                Vm.Palette = null;
                Vm.Shell?.NavigateByIndex(key - Key.D1);
                e.Handled = true;
                break;
            case Key.OemComma when !dialogOpen:
                Vm.Shell?.NavigateTo("Settings");
                e.Handled = true;
                break;
            case Key.N when !dialogOpen && Vm.Palette == null:
                Vm.Shell?.ActivePage?.OnNewShortcut();
                e.Handled = true;
                break;
            case Key.F when !dialogOpen && Vm.Palette == null:
                Vm.Shell?.ActivePage?.OnSearchShortcut();
                e.Handled = true;
                break;
        }
    }

    private async void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_closeConfirmed) return;
        e.Cancel = true;
        // 2.0.0: Keep Satchel in the tray — closing the window hides it, and Satchel keeps running (Quit Satchel closes it)
        if (!App.Quitting && Settings.KeepInTray && App.Services.GetRequiredService<TrayService>().IconShown)
        {
            await HideToTrayAsync();
            return;
        }
        try
        {
            await Vm.FlushAsync();
        }
        catch
        {
            // closing must not be blocked by a failed save
        }
        SavePlacement();
        _closeConfirmed = true;
        // Close again outside of this Closing event (re-entrant Close() isn't allowed).
        _ = Dispatcher.BeginInvoke(new Action(Close));
    }

    private bool _hiding;

    /// <summary>2.0.0: the window goes to the tray, with the tabs in their own windows; Satchel keeps running (reminders, timers, music, checks).</summary>
    private async Task HideToTrayAsync()
    {
        if (_hiding || !IsVisible) return;
        _hiding = true;
        try
        {
            try { await Vm.SaveForTrayAsync(); }
            catch { /* hiding must not be blocked by a failed save */ }
            if (App.Quitting) return;
            if (_immersive) Immersive.Set(false);
            SavePlacement();
            App.Services.GetRequiredService<TabWindowService>().HideAll();
            WindowPlaces.MainHidden = true;
            Hide();
            await Vm.OnHiddenAsync();
        }
        finally
        {
            _hiding = false;
        }
    }

    /// <summary>The size and place from last time (it's kept on screen once the window exists, see <see cref="WindowFit"/>).</summary>
    private bool RestorePlacement()
    {
        var p = Settings.Window;
        if (p == null || p.Width < 320 || p.Height < 240) return false;
        var virtualScreen = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
            SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        var rect = new Rect(p.Left, p.Top, p.Width, p.Height);
        // On a screen setup where that spot no longer exists (another PC), open centred instead.
        if (!virtualScreen.IntersectsWith(rect) || rect.Left + 100 > virtualScreen.Right || rect.Top + 50 > virtualScreen.Bottom)
        {
            Width = Math.Min(p.Width, SystemParameters.WorkArea.Width);
            Height = Math.Min(p.Height, SystemParameters.WorkArea.Height);
            if (p.Maximized) Loaded += (_, _) => WindowState = WindowState.Maximized;
            return true;
        }
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = p.Left;
        Top = p.Top;
        Width = p.Width;
        Height = p.Height;
        if (p.Maximized) Loaded += (_, _) => WindowState = WindowState.Maximized;
        return true;
    }

    // ----- full-screen video: the window covers its whole monitor and the caption buttons step aside -----

    private WindowState _stateBeforeImmersive;
    private Rect _boundsBeforeImmersive;
    private bool _immersive;

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

    [DllImport("user32.dll")]
    private static extern uint MapVirtualKey(uint code, uint mapType);

    /// <summary>
    /// The key under Esc (left of 1) on any keyboard layout. It types ` on a US layout but other characters elsewhere
    /// (Bulgarian, German…), so it's recognised by where it sits — its scan code, 0x29 — not by what it types.
    /// </summary>
    private static bool IsKeyUnderEsc(Key key)
    {
        int vk = KeyInterop.VirtualKeyFromKey(key);
        return vk != 0 && MapVirtualKey((uint)vk, 0 /* MAPVK_VK_TO_VSC */) == 0x29;
    }

    /// <summary>
    /// Full-screen video: the window becomes a borderless window exactly the size of its monitor (taskbar included) and
    /// stays above the taskbar; leaving puts it back as it was.
    /// </summary>
    private void OnImmersiveChanged()
    {
        bool on = Immersive.IsOn;
        if (on == _immersive) return;
        // a video in a tab's own window: that window goes full screen (2.0.0)
        if (on && WindowPlaces.Current != null) return;
        var chrome = WindowChrome.GetWindowChrome(this);
        var hwnd = new WindowInteropHelper(this).Handle;
        if (on)
        {
            _stateBeforeImmersive = WindowState == WindowState.Minimized ? WindowState.Normal : WindowState;
            _boundsBeforeImmersive = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
            _immersive = true;
            CaptionButtons.Visibility = Visibility.Collapsed;
            if (chrome != null) { chrome.CaptionHeight = 0; chrome.ResizeBorderThickness = new Thickness(0); }
            WindowState = WindowState.Normal;
            RootGrid.Margin = new Thickness(0);
            if (WindowFit.MonitorOf(hwnd) is { } m)
                SetWindowPos(hwnd, IntPtr.Zero, m.Monitor.Left, m.Monitor.Top, m.Monitor.Width, m.Monitor.Height, 0x0040 /* SWP_SHOWWINDOW */);
            Topmost = true;
            Activate();
        }
        else
        {
            _immersive = false;
            Topmost = false;
            CaptionButtons.Visibility = Visibility.Visible;
            if (chrome != null) { chrome.CaptionHeight = 44; chrome.ResizeBorderThickness = new Thickness(6); }
            if (!_boundsBeforeImmersive.IsEmpty)
            {
                Left = _boundsBeforeImmersive.Left;
                Top = _boundsBeforeImmersive.Top;
                Width = _boundsBeforeImmersive.Width;
                Height = _boundsBeforeImmersive.Height;
            }
            WindowState = _stateBeforeImmersive;
            UpdateMaximizedMargin();
        }
    }

    private void SavePlacement()
    {
        // Closed while a video was full screen: remember the window as it was before.
        var bounds = _immersive ? _boundsBeforeImmersive : WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
        if (bounds.IsEmpty) return;
        Settings.Window = new WindowPlacement
        {
            Left = bounds.Left,
            Top = bounds.Top,
            Width = bounds.Width,
            Height = bounds.Height,
            Maximized = _immersive ? _stateBeforeImmersive == WindowState.Maximized : WindowState == WindowState.Maximized
        };
        App.Services.GetRequiredService<SettingsService>().SaveNow();
    }

    #region Maximize to the work area (custom chrome would otherwise overflow the screen)

    private const int WmGetMinMaxInfo = 0x0024;

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X; public int Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MINMAXINFO
    {
        public POINT Reserved;
        public POINT MaxSize;
        public POINT MaxPosition;
        public POINT MinTrackSize;
        public POINT MaxTrackSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public int Size;
        public RECT Monitor;
        public RECT Work;
        public uint Flags;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

    [DllImport("user32.dll")]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != WmGetMinMaxInfo) return IntPtr.Zero;
        var monitor = MonitorFromWindow(hwnd, 2 /* MONITOR_DEFAULTTONEAREST */);
        if (monitor == IntPtr.Zero) return IntPtr.Zero;
        var info = new MONITORINFO { Size = Marshal.SizeOf<MONITORINFO>() };
        if (!GetMonitorInfo(monitor, ref info)) return IntPtr.Zero;
        var mmi = Marshal.PtrToStructure<MINMAXINFO>(lParam);
        // Full-screen video covers the whole monitor; otherwise maximizing stops at the taskbar.
        var area = _immersive ? info.Monitor : info.Work;
        mmi.MaxPosition.X = area.Left - info.Monitor.Left;
        mmi.MaxPosition.Y = area.Top - info.Monitor.Top;
        mmi.MaxSize.X = area.Right - area.Left;
        mmi.MaxSize.Y = area.Bottom - area.Top;
        Marshal.StructureToPtr(mmi, lParam, true);
#if DEBUG
        MinMaxLog = $"calls={++_minMaxCalls} maxPos=({mmi.MaxPosition.X},{mmi.MaxPosition.Y}) maxSize={mmi.MaxSize.X}x{mmi.MaxSize.Y} track={mmi.MaxTrackSize.X}x{mmi.MaxTrackSize.Y}";
#endif
        return IntPtr.Zero;
    }

#if DEBUG
    private static int _minMaxCalls;
    /// <summary>The last WM_GETMINMAXINFO answer (debug automation).</summary>
    public static string MinMaxLog { get; private set; } = "no calls";
#endif

    #endregion
}
