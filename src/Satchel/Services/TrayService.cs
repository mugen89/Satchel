using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using Satchel.Core;

namespace Satchel.Services;

/// <summary>
/// 2.0.0: Satchel in the tray (by the clock) and the quick-capture keys that work in any app. A hidden window of its own
/// gets the icon's clicks, the keys (RegisterHotKey) and the taskbar starting again (then the icon is put back).
/// In a test run (a DEBUG build started with --debug-password) nothing reaches Windows: the icon and the keys are only
/// noted, so a test never puts an icon in your tray or takes keys from your keyboard.
/// </summary>
public sealed class TrayService : IDisposable
{
    private const int IconId = 1, HotkeyId = 1;
    private const int WmApp = 0x8000, CallbackMessage = WmApp + 1, WmHotkey = 0x0312, WmContextMenu = 0x007B;
    private const int WmLButtonUp = 0x0202, WmRButtonUp = 0x0205, NinSelect = 0x0400, NinKeySelect = 0x0401;
    private const int NimAdd = 0, NimModify = 1, NimDelete = 2, NimSetVersion = 4;
    private const int NifMessage = 0x1, NifIcon = 0x2, NifTip = 0x4, NifShowTip = 0x80;
    private const int NotifyIconVersion4 = 4;
    private const int ErrorHotkeyAlreadyRegistered = 1409;

    private readonly SettingsService _settings;
    private readonly KeyBindingService _keys;
    private readonly SessionService _session;
    private readonly MusicService _music;
    private HwndSource? _host;
    private IntPtr _icon;
    private uint _taskbarCreated;
    /// <summary>The taskbar took NOTIFYICON_VERSION_4 (a click is NIN_SELECT, the menu WM_CONTEXTMENU); else the old mouse messages.</summary>
    private bool _version4;
    private bool _started, _disposed;
    private ContextMenu? _menu;

    /// <summary>A test run: nothing goes to Windows (see the class).</summary>
    public static bool Simulated { get; private set; }

    public TrayService(SettingsService settings, KeyBindingService keys, SessionService session, MusicService music)
    {
        _settings = settings;
        _keys = keys;
        _session = session;
        _music = music;
#if DEBUG
        if (Environment.GetCommandLineArgs().Any(a => string.Equals(a, "--debug-password", StringComparison.OrdinalIgnoreCase))) Simulated = true;
#endif
    }

    /// <summary>The icon is in the tray (Settings → General → Keep Satchel in the tray).</summary>
    public bool IconShown { get; private set; }

    /// <summary>The keys that open quick capture in any app, while they're Satchel's (null: none, or another app has them).</summary>
    public KeyChord? CaptureKeys { get; private set; }

    /// <summary>Why the keys aren't Satchel's (another app has them), or null.</summary>
    public string? KeysProblem { get; private set; }

    /// <summary>The icon's tooltip: "Satchel", or "Satchel · locked".</summary>
    public string Tip { get; private set; } = AppInfo.Name;

#if DEBUG
    /// <summary>Tests: keys another app "has" (registering them fails as it would).</summary>
    internal static KeyChord? TakenElsewhere { get; set; }
#endif

    /// <summary>A click on the icon: Satchel comes forward.</summary>
    public event Action? OpenRequested;
    /// <summary>Quick capture: "note" or "task" (from the menu), or null for the kind used last (the keys); and the window that was in front.</summary>
    public event Action<string?, string?>? CaptureRequested;
    public event Action? LockRequested;
    public event Action? QuitRequested;
    /// <summary>The icon or the keys changed (Settings shows it).</summary>
    public event Action? Changed;

    public void Start()
    {
        if (_started) return;
        _started = true;
        if (!Simulated)
        {
            var p = new HwndSourceParameters("Satchel tray")
            {
                Width = 0, Height = 0, PositionX = -32000, PositionY = -32000,
                // a hidden top-level window (not a message-only one: those don't hear the taskbar starting again)
                WindowStyle = unchecked((int)0x80000000), // WS_POPUP
                ExtendedWindowStyle = 0x00000080, // WS_EX_TOOLWINDOW
            };
            _host = new HwndSource(p);
            _host.AddHook(WndProc);
            _taskbarCreated = RegisterWindowMessage("TaskbarCreated");
        }
        _settings.Changed += OnSettingChanged;
        _keys.Changed += ApplyKeys;
        _session.Locked += UpdateTip;
        _session.Unlocked += UpdateTip;
        ApplyIcon();
        ApplyKeys();
    }

    private void OnSettingChanged(string name)
    {
        if (name == nameof(AppSettings.KeepInTray)) ApplyIcon();
    }

    // ----- the icon -----

    private void ApplyIcon()
    {
        if (_disposed || !_started) return;
        bool want = _settings.Current.KeepInTray;
        if (want == IconShown) return;
        if (want) AddIcon();
        else RemoveIcon();
        Changed?.Invoke();
    }

    private void AddIcon()
    {
        Tip = TipText();
        if (Simulated)
        {
            IconShown = true;
            return;
        }
        if (_host == null) return;
        if (_icon == IntPtr.Zero) _icon = LoadAppIcon();
        var data = Data(NifMessage | NifIcon | NifTip | NifShowTip);
        // the taskbar may not be there yet (Satchel started with Windows): then it's added when the taskbar says it's ready
        IconShown = Shell_NotifyIcon(NimAdd, ref data);
        if (!IconShown) return;
        data.uVersion = NotifyIconVersion4;
        _version4 = Shell_NotifyIcon(NimSetVersion, ref data);
    }

    private void RemoveIcon()
    {
        if (!Simulated && _host != null)
        {
            var data = Data(0);
            Shell_NotifyIcon(NimDelete, ref data);
        }
        IconShown = false;
    }

    private string TipText() => _session.IsSessionActive ? AppInfo.Name : AppInfo.Name + " · locked";

    private void UpdateTip()
    {
        Tip = TipText();
        if (!IconShown || Simulated || _host == null) return;
        var data = Data(NifTip | NifShowTip);
        Shell_NotifyIcon(NimModify, ref data);
    }

    private NOTIFYICONDATA Data(int flags) => new()
    {
        cbSize = Marshal.SizeOf<NOTIFYICONDATA>(),
        hWnd = _host?.Handle ?? IntPtr.Zero,
        uID = IconId,
        uFlags = flags,
        uCallbackMessage = CallbackMessage,
        hIcon = _icon,
        szTip = Tip,
        szInfo = "",
        szInfoTitle = "",
    };

    /// <summary>The app's icon at the tray's size (from the exe; Windows' standard one if that fails).</summary>
    private static IntPtr LoadAppIcon()
    {
        int size = Math.Max(16, GetSystemMetrics(49)); // SM_CXSMICON
        try
        {
            if (Environment.ProcessPath is { } exe)
            {
                var icons = new IntPtr[1];
                var ids = new int[1];
                if (PrivateExtractIcons(exe, 0, size, size, icons, ids, 1, 0) > 0 && icons[0] != IntPtr.Zero) return icons[0];
            }
        }
        catch (Exception ex) { App.Log("The tray icon", ex); }
        return LoadIcon(IntPtr.Zero, new IntPtr(32512)); // IDI_APPLICATION
    }

    // ----- the menu -----

    /// <summary>The icon's menu: open, quick note or task, the music, lock, quit.</summary>
    public ContextMenu BuildMenu()
    {
        var menu = new ContextMenu();
        menu.Items.Add(Item("Open Satchel", Glyphs.OpenInWindow, () => OpenRequested?.Invoke(), bold: true));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("Quick note…", Glyphs.Edit, () => CaptureRequested?.Invoke("note", null)));
        menu.Items.Add(Item("Quick task…", Glyphs.Tasks, () => CaptureRequested?.Invoke("task", null)));
        if (_music.HasTrack)
        {
            menu.Items.Add(new Separator());
            menu.Items.Add(Item(_music.IsPlaying ? "Pause the music" : "Play the music", _music.IsPlaying ? "" : "", _music.PlayPause));
        }
        menu.Items.Add(new Separator());
        if (_session.IsSessionActive) menu.Items.Add(Item("Lock", Glyphs.Lock, () => LockRequested?.Invoke()));
        menu.Items.Add(Item("Quit Satchel", Glyphs.Power, () => QuitRequested?.Invoke()));
        return menu;
    }

    private static MenuItem Item(string header, string glyph, Action run, bool bold = false)
    {
        var item = new MenuItem { Header = header, Icon = glyph };
        if (bold) item.FontWeight = FontWeights.SemiBold;
        item.Click += (_, _) => run();
        return item;
    }

    private void ShowMenu()
    {
        if (_menu is { IsOpen: true }) _menu.IsOpen = false;
        var menu = BuildMenu();
        menu.Placement = PlacementMode.MousePoint;
        // the menu's window in front, so a click anywhere else closes it
        menu.Opened += (_, _) =>
        {
            if (PresentationSource.FromVisual(menu) is HwndSource source) SetForegroundWindow(source.Handle);
            menu.Focus();
        };
        menu.Closed += (_, _) => { if (ReferenceEquals(_menu, menu)) _menu = null; };
        _menu = menu;
        menu.IsOpen = true;
    }

    // ----- the keys -----

    /// <summary>(Re-)registers the quick-capture keys after a change in Settings → Key bindings.</summary>
    public void ApplyKeys()
    {
        if (_disposed || !_started) return;
        var want = _keys.Get(KeyBindingService.CaptureAction);
        if (want == CaptureKeys && KeysProblem == null) return;
        if (CaptureKeys != null && !Simulated && _host != null) UnregisterHotKey(_host.Handle, HotkeyId);
        CaptureKeys = null;
        KeysProblem = null;
        if (want is { } chord)
        {
            bool ok;
            if (Simulated)
            {
#if DEBUG
                ok = TakenElsewhere != chord;
#else
                ok = true;
#endif
            }
            else
            {
                ok = _host != null && RegisterHotKey(_host.Handle, HotkeyId, Modifiers(chord.Modifiers) | 0x4000 /* MOD_NOREPEAT */, (uint)KeyInterop.VirtualKeyFromKey(chord.Key));
                if (!ok && Marshal.GetLastWin32Error() is var error && error != ErrorHotkeyAlreadyRegistered && error != 0) App.Log($"Registering {chord}", new Win32Exception(error));
            }
            if (ok) CaptureKeys = chord;
            else KeysProblem = $"Another app already uses {chord} — pick other keys for quick capture.";
        }
        Changed?.Invoke();
    }

    private static uint Modifiers(ModifierKeys m) =>
        (m.HasFlag(ModifierKeys.Alt) ? 1u : 0) | (m.HasFlag(ModifierKeys.Control) ? 2u : 0) | (m.HasFlag(ModifierKeys.Shift) ? 4u : 0);

    /// <summary>The title of the window in front (another app's), for "from" on a quick note — null for Satchel's own or none.</summary>
    public static string? ForegroundTitle()
    {
        if (Simulated) return null;
        try
        {
            var hwnd = GetForegroundWindow();
            if (hwnd == IntPtr.Zero) return null;
            GetWindowThreadProcessId(hwnd, out var pid);
            if (pid == (uint)Environment.ProcessId) return null;
            var text = new StringBuilder(512);
            int n = GetWindowText(hwnd, text, text.Capacity);
            var title = n > 0 ? text.ToString().Trim() : "";
            return title.Length > 0 ? title : null;
        }
        catch { return null; }
    }

    // ----- what the hidden window hears -----

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == CallbackMessage)
        {
            int what = (int)((long)lParam & 0xFFFF);
            switch (what)
            {
                case NinSelect or NinKeySelect when _version4:
                case WmLButtonUp when !_version4:
                    OpenRequested?.Invoke();
                    handled = true;
                    break;
                case WmContextMenu when _version4:
                case WmRButtonUp when !_version4:
                    ShowMenu();
                    handled = true;
                    break;
            }
        }
        else if (msg == WmHotkey && (int)wParam == HotkeyId)
        {
            CaptureRequested?.Invoke(null, ForegroundTitle());
            handled = true;
        }
        else if (_taskbarCreated != 0 && msg == (int)_taskbarCreated)
        {
            // Explorer started again: the icon goes back in
            IconShown = false;
            ApplyIcon();
        }
        return IntPtr.Zero;
    }

#if DEBUG
    /// <summary>Tests: a click on the icon.</summary>
    internal void TestClick() => OpenRequested?.Invoke();

    /// <summary>Tests: the keys pressed in another app (only while they're Satchel's).</summary>
    internal bool TestKeys(string? from = null)
    {
        if (CaptureKeys == null) return false;
        CaptureRequested?.Invoke(null, from);
        return true;
    }

    /// <summary>Tests: a choice from the icon's menu, by its words ("Quick task…"); false if the menu hasn't it.</summary>
    internal bool TestMenu(string header)
    {
        var item = BuildMenu().Items.OfType<MenuItem>().FirstOrDefault(i => (string)i.Header == header);
        if (item == null) return false;
        item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        return true;
    }

    internal IReadOnlyList<string> TestMenuWords() => BuildMenu().Items.OfType<MenuItem>().Select(i => (string)i.Header).ToList();
#endif

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _settings.Changed -= OnSettingChanged;
        _keys.Changed -= ApplyKeys;
        _session.Locked -= UpdateTip;
        _session.Unlocked -= UpdateTip;
        if (_menu != null) _menu.IsOpen = false;
        if (IconShown) RemoveIcon();
        if (CaptureKeys != null && !Simulated && _host != null) UnregisterHotKey(_host.Handle, HotkeyId);
        CaptureKeys = null;
        if (_icon != IntPtr.Zero) DestroyIcon(_icon);
        _icon = IntPtr.Zero;
        _host?.Dispose();
        _host = null;
    }

    // ----- Windows -----

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NOTIFYICONDATA
    {
        public int cbSize;
        public IntPtr hWnd;
        public int uID;
        public int uFlags;
        public int uCallbackMessage;
        public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szTip;
        public int dwState;
        public int dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szInfo;
        public int uVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string szInfoTitle;
        public int dwInfoFlags;
        public Guid guidItem;
        public IntPtr hBalloonIcon;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern bool Shell_NotifyIcon(int message, ref NOTIFYICONDATA data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern uint RegisterWindowMessage(string name);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint vk);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hwnd, int id);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int max);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] private static extern IntPtr LoadIcon(IntPtr instance, IntPtr name);
    [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr icon);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint PrivateExtractIcons(string file, int index, int cx, int cy, IntPtr[] icons, int[] ids, uint count, uint flags);
}
