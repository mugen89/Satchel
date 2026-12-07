using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Shell;
using Microsoft.Extensions.DependencyInjection;
using Satchel.Behaviors;
using Satchel.Core;
using Satchel.Services;
using Satchel.ViewModels;

namespace Satchel.Views;

/// <summary>
/// A tab in its own window (2.0.0) — the Calendar on the second monitor, a cheat sheet beside your work, Music out of the way.
/// The page is the tab's own (the main window lets it go meanwhile), with its own dialogs and toasts. The window remembers its
/// place and size, opens on the second monitor the first time (if there is one), keeps on a screen that's there, and takes
/// the keys a page needs. Closing it puts the tab back into the main window.
/// </summary>
public partial class TabWindow : Window, IDragSurface
{
    private readonly TabWindowService _service;
    private readonly ShellViewModel _shell;
    private readonly Point? _dropAt;
    private readonly bool _restored;
    private bool _placed;
    /// <summary>Its pages lay out for this window's width, not the main window's.</summary>
    private readonly LayoutState _layout = new();

    public TabWindow(TabWindowService service, ShellViewModel shell, NavItem item, PageViewModel page, Point? dropAt)
    {
        _service = service;
        _shell = shell;
        _dropAt = dropAt;
        InitializeComponent();
        LayoutState.SetOf(this, _layout);
        Host.SizeChanged += (_, e) =>
        {
            if (e.WidthChanged) _layout.Update(Host.ActualWidth);
        };
        var services = App.Services;
        Vm = new TabWindowViewModel(shell, item, page, this, services.GetRequiredService<DialogService>(), services.GetRequiredService<ToastService>(),
            services.GetRequiredService<SidePaneService>(), services.GetRequiredService<SettingsService>());
        DataContext = Vm;
        _restored = RestorePlacement(item.Key);
        SourceInitialized += OnSourceInitialized;
        StateChanged += OnStateChanged;
        SizeChanged += (_, _) => { if (WindowState == WindowState.Maximized) UpdateMaximizedMargin(); };
        // what you click or type here is its page's doing (a change it makes doesn't reload it, it reloads the others)
        PreviewMouseDown += (_, _) => DataChanges.Input(Page);
        PreviewMouseUp += (_, _) => DataChanges.Input(Page);
        PreviewKeyDown += (_, _) => DataChanges.Input(Page);
        PreviewTextInput += (_, _) => DataChanges.Input(Page);
        PreviewKeyDown += OnPreviewKeyDown;
        // dialogs and toasts open in the window you used last; a change made elsewhere waits while you type here
        Activated += (_, _) =>
        {
            WindowPlaces.Used(this);
            DataChanges.Input(Page);
        };
        Deactivated += (_, _) => _shell.ReloadStale();
        Immersive.Changed += OnImmersiveChanged;
        Closing += (_, _) => SavePlacement();
        Closed += (_, _) =>
        {
            Immersive.Changed -= OnImmersiveChanged;
            // closed while its video was full screen: that ends too
            if (_immersive) Immersive.Set(false);
            Host.Clear();
            Vm.Dispose();
        };
    }

    public TabWindowViewModel Vm { get; }
    /// <summary>The tab's key (Calendar, Music…).</summary>
    public string TabKey => Vm.Item.Key;
    public PageViewModel Page => Vm.Page;
    public FrameworkElement DragSurface => DragRoot;

    /// <summary>A fresh page for the tab (every tab reloaded: F5, private items shown or hidden).</summary>
    public void SetPage(PageViewModel page) => Vm.Page = page;

    /// <summary>Dragged out of the sidebar again: the window goes where you let go.</summary>
    public void MoveTo(Point at)
    {
        if (WindowState == WindowState.Maximized) WindowState = WindowState.Normal;
        Left = at.X - 90;
        Top = at.Y - 18;
        WindowFit.EnsureOnScreen(this);
    }

    public void BringForward()
    {
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Show();
        Activate();
    }

    private void OnMinimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void OnMaximize(object sender, RoutedEventArgs e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void OnClose(object sender, RoutedEventArgs e) => Close();

    // ----- where it opens -----

    /// <summary>The place and size from last time; else where the tab was dropped, or (the first time) beside the main window.</summary>
    private bool RestorePlacement(string key)
    {
        var p = _service.PlacementOf(key);
        bool known = p is { Width: >= 320, Height: >= 240 };
        if (known)
        {
            Width = p!.Width;
            Height = p.Height;
        }
        if (_dropAt is { } at)
        {
            // its title bar where you let go of the tab
            Left = at.X - 90;
            Top = at.Y - 18;
            return known;
        }
        if (!known)
        {
            Cascade();
            return false;
        }
        var screen = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        if (screen.IntersectsWith(new Rect(p!.Left, p.Top, p.Width, p.Height)))
        {
            Left = p.Left;
            Top = p.Top;
        }
        else Cascade();
        if (p.Maximized) Loaded += (_, _) => WindowState = WindowState.Maximized;
        return true;
    }

    /// <summary>A little lower and to the right of the main window, a little smaller (each further window a step more).</summary>
    private void Cascade()
    {
        if (Application.Current?.MainWindow is not { IsLoaded: true } main) return;
        var b = main.WindowState == WindowState.Normal ? new Rect(main.Left, main.Top, main.ActualWidth, main.ActualHeight) : main.RestoreBounds;
        if (b.IsEmpty) return;
        Width = Math.Max(MinWidth, Math.Min(Width, b.Width * 0.78));
        Height = Math.Max(MinHeight, Math.Min(Height, b.Height * 0.84));
        // (it isn't counted yet: it's still being made)
        double step = 48 + 32 * _service.Count;
        Left = b.Left + step;
        Top = b.Top + step;
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        HwndSource.FromHwnd(hwnd)?.AddHook(WndProc);
        WindowFit.FitMinimumSize(this);
        if (!_restored && _dropAt == null)
        {
            // the first time: on the second monitor, if there is one (that's what it's for)
            var main = Application.Current?.MainWindow;
            // (it's counted by now: the others are a step each)
            WindowFit.CentreOnOtherMonitor(this, main == null ? IntPtr.Zero : new WindowInteropHelper(main).Handle, Math.Max(0, _service.Count - 1));
        }
        WindowFit.EnsureOnScreen(this);
        _placed = true;
    }

    private void SavePlacement()
    {
        if (!_placed) return;
        var bounds = _immersive ? _boundsBeforeImmersive : WindowState == WindowState.Normal ? new Rect(Left, Top, ActualWidth, ActualHeight) : RestoreBounds;
        if (bounds.IsEmpty || bounds.Width < 100) return;
        _service.SavePlacement(TabKey, new WindowPlacement
        {
            Left = bounds.Left,
            Top = bounds.Top,
            Width = bounds.Width,
            Height = bounds.Height,
            Maximized = _immersive ? _stateBeforeImmersive == WindowState.Maximized : WindowState == WindowState.Maximized
        });
    }

    private async void OnStateChanged(object? sender, EventArgs e)
    {
        MaxButton.Content = WindowState == WindowState.Maximized ? Glyphs.ChromeRestore : Glyphs.ChromeMaximize;
        UpdateMaximizedMargin();
        // "lock when minimized": once every window of Satchel's is
        if (WindowState == WindowState.Minimized && App.Services.GetRequiredService<SettingsService>().Current.LockOnMinimize && _service.AllMinimized())
            await App.Services.GetRequiredService<SessionService>().LockAsync();
    }

    /// <summary>Maximized, the window hangs over the screen's edges by its resize frame: the content steps in by that much.</summary>
    private void UpdateMaximizedMargin()
    {
        var chrome = WindowChrome.GetWindowChrome(this);
        if (WindowState != WindowState.Maximized || _immersive)
        {
            RootGrid.Margin = new Thickness(0);
            if (chrome != null && !_immersive) chrome.CaptionHeight = 40;
            return;
        }
        var hwnd = new WindowInteropHelper(this).Handle;
        if (WindowFit.Bounds(this) is not { } r || WindowFit.MonitorOf(hwnd) is not { } m) return;
        double s = WindowFit.Scale(this);
        var margin = new Thickness(Math.Max(0, m.Work.Left - r.Left) / s, Math.Max(0, m.Work.Top - r.Top) / s,
            Math.Max(0, r.Right - m.Work.Right) / s, Math.Max(0, r.Bottom - m.Work.Bottom) / s);
        RootGrid.Margin = margin;
        if (chrome != null) chrome.CaptionHeight = 40 + margin.Top;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == 0x0024 /* WM_GETMINMAXINFO */) WindowFit.FillOnMaximize(hwnd, lParam, _immersive);
        return IntPtr.Zero;
    }

    // ----- full-screen video in this window -----

    private WindowState _stateBeforeImmersive;
    private Rect _boundsBeforeImmersive;
    private bool _immersive;

    private void OnImmersiveChanged()
    {
        bool on = Immersive.IsOn;
        if (on == _immersive) return;
        // the video that went full screen is in the window you're using
        if (on && !ReferenceEquals(WindowPlaces.Current, this)) return;
        var chrome = WindowChrome.GetWindowChrome(this);
        if (on)
        {
            _stateBeforeImmersive = WindowState == WindowState.Minimized ? WindowState.Normal : WindowState;
            _boundsBeforeImmersive = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
            _immersive = true;
            BarRow.Height = new GridLength(0);
            Bar.Visibility = Visibility.Collapsed;
            if (chrome != null) { chrome.CaptionHeight = 0; chrome.ResizeBorderThickness = new Thickness(0); }
            WindowState = WindowState.Normal;
            RootGrid.Margin = new Thickness(0);
            WindowFit.CoverMonitor(this);
            Topmost = true;
            Activate();
        }
        else
        {
            _immersive = false;
            Topmost = false;
            BarRow.Height = new GridLength(40);
            Bar.Visibility = Visibility.Visible;
            if (chrome != null) { chrome.CaptionHeight = 40; chrome.ResizeBorderThickness = new Thickness(6); }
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

    // ----- keys -----

    /// <summary>Focus is in a text box, or in a spreadsheet (which uses Ctrl+Shift+arrows itself).</summary>
    private static bool IsTyping => Keyboard.FocusedElement is TextBoxBase or System.Windows.Controls.PasswordBox or Controls.SheetGrid;

    /// <summary>Ctrl+0, Ctrl+1 and Ctrl+2 in a rich text editor: normal text, heading, subheading.</summary>
    private static bool IsEditorKey(Key key, ModifierKeys mods) =>
        mods == ModifierKeys.Control && key is Key.D0 or Key.D1 or Key.D2 && Keyboard.FocusedElement is System.Windows.Controls.RichTextBox;

    private async void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.DeadCharProcessed) key = e.DeadCharProcessedKey;
        var mods = Keyboard.Modifiers;
        var dialogs = App.Services.GetRequiredService<DialogService>();
        var settings = App.Services.GetRequiredService<SettingsService>().Current;
        var main = Application.Current?.MainWindow?.DataContext as MainWindowViewModel;

        if (key == Key.Escape)
        {
            // 2.0.0: tags suggested as you type go first
            if (Behaviors.TagSuggest.CloseOpen()) { e.Handled = true; return; }
            if (dialogs.CloseTop(this)) { e.Handled = true; return; }
            if (!DnD.IsDragging && Page.OnEscape()) e.Handled = true;
            return;
        }

        // the music's keys, as in the main window
        var music = App.Services.GetRequiredService<MusicService>();
        bool musicKeys = mods == (ModifierKeys.Control | ModifierKeys.Shift) && music.HasTrack;
        switch (key)
        {
            case Key.MediaPlayPause when music.HasTrack:
            case Key.Space when musicKeys:
                music.PlayPause();
                e.Handled = true;
                return;
            case Key.MediaNextTrack when music.HasTrack:
            case Key.Right when musicKeys && !IsTyping:
                music.Next();
                e.Handled = true;
                return;
            case Key.MediaPreviousTrack when music.HasTrack:
            case Key.Left when musicKeys && !IsTyping:
                music.Previous();
                e.Handled = true;
                return;
            case Key.Up when musicKeys && !IsTyping:
                music.ChangeVolume(+5);
                e.Handled = true;
                return;
            case Key.Down when musicKeys && !IsTyping:
                music.ChangeVolume(-5);
                e.Handled = true;
                return;
            case Key.MediaStop when music.HasTrack:
                music.Stop();
                e.Handled = true;
                return;
        }

        bool dialogOpen = dialogs.IsOpenIn(this);

        // your own key bindings: a tab (it comes forward where it is), private items, this window's side panel
        if (!dialogOpen && !KeyChord.IsModifierKey(key) && !IsEditorKey(key, mods) && _shell.TryRunKeyBinding(KeyChord.From(mods, key), TabKey))
        {
            e.Handled = true;
            return;
        }

        if (key == Key.F5 && mods == ModifierKeys.None && !dialogOpen)
        {
            e.Handled = true;
            await _shell.RefreshAllAsync();
            return;
        }
        if (key == Key.F1 && mods == ModifierKeys.None && !dialogOpen)
        {
            e.Handled = true;
            await dialogs.ShowAsync(new ViewModels.Dialogs.ShortcutsDialogViewModel());
            return;
        }
        if (mods != ModifierKeys.Control) return;
        switch (key)
        {
            case Key.W when !dialogOpen:
                e.Handled = true;
                await _shell.DockBackAsync(TabKey);
                return;
            case Key.K or Key.P when !dialogOpen:
                // the search opens in the main window
                e.Handled = true;
                TabWindowService.ShowMain();
                if (main is { Palette: null }) main.OpenPalette();
                return;
            case Key.L:
                e.Handled = true;
                await App.Services.GetRequiredService<SessionService>().LockAsync();
                return;
            case Key.N when !dialogOpen:
                e.Handled = true;
                Page.OnNewShortcut();
                return;
            case Key.F when !dialogOpen:
                e.Handled = true;
                Page.OnSearchShortcut();
                return;
            case Key.OemPlus or Key.Add:
                e.Handled = true;
                settings.UiScale = Math.Min(1.4, Math.Round(settings.UiScale + 0.05, 2));
                return;
            case Key.OemMinus or Key.Subtract:
                e.Handled = true;
                settings.UiScale = Math.Max(0.8, Math.Round(settings.UiScale - 0.05, 2));
                return;
            case Key.D0 or Key.NumPad0 when Keyboard.FocusedElement is not System.Windows.Controls.RichTextBox:
                e.Handled = true;
                settings.UiScale = 1.0;
                return;
            case >= Key.D1 and <= Key.D9 when !dialogOpen && !IsEditorKey(key, mods):
                e.Handled = true;
                _shell.NavigateByIndex(key - Key.D1);
                return;
            case Key.OemComma when !dialogOpen:
                e.Handled = true;
                _shell.NavigateTo("Settings");
                return;
        }
    }
}
