using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Microsoft.Extensions.DependencyInjection;
using Satchel.Core;
using Satchel.Services;
using Satchel.ViewModels;

namespace Satchel.Views;

/// <summary>
/// 2.0.0: quick capture's window — on top, on the monitor where the mouse is, a third of the way down. Enter saves, Shift+Enter
/// starts a new line, Esc closes; clicking elsewhere closes it too (what you typed is there again next time).
/// </summary>
public partial class CaptureWindow : Window
{
    private readonly SessionService _session;
    private readonly SettingsService _settings;
    private bool _wasActive;
#if DEBUG
    private bool _testDeactivated;
#else
    private const bool _testDeactivated = false;
#endif

#if DEBUG
    /// <summary>Tests: it doesn't close when another window becomes active.</summary>
    internal static bool StayOpen { get; set; }
#endif

    public CaptureWindow(CaptureViewModel vm)
    {
        InitializeComponent();
        DataContext = vm;
        Vm = vm;
        _session = App.Services.GetRequiredService<SessionService>();
        _settings = App.Services.GetRequiredService<SettingsService>();
        ApplyScale();
        _settings.Changed += OnSettingChanged;
        _session.Locked += OnSessionChanged;
        _session.Unlocked += OnSessionChanged;
        vm.CloseRequested += Close;
        vm.PasswordFocusRequested += () => PasswordBox.FocusInput();
        vm.ShakeRequested += ShakeIt;
        SourceInitialized += (_, _) => WindowFit.PlaceNearCursor(this);
        Loaded += (_, _) =>
        {
            WindowFit.PlaceNearCursor(this);
            FocusInput();
        };
        Activated += (_, _) => _wasActive = true;
        Deactivated += OnDeactivated;
        PreviewKeyDown += OnPreviewKeyDown;
        Header.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ButtonState == MouseButtonState.Pressed) try { DragMove(); } catch { /* not while the mouse is up already */ }
        };
        Closed += (_, _) =>
        {
            _settings.Changed -= OnSettingChanged;
            _session.Locked -= OnSessionChanged;
            _session.Unlocked -= OnSessionChanged;
        };
    }

    public CaptureViewModel Vm { get; }

    /// <summary>In front, with the cursor in the box.</summary>
    public void BringForward()
    {
        if (!IsVisible) Show();
        Activate();
        Topmost = false;
        Topmost = true;
        FocusInput();
    }

    private void FocusInput()
    {
        Input.Focus();
        Keyboard.Focus(Input);
        Input.CaretIndex = Input.Text.Length;
    }

    private void OnSettingChanged(string name)
    {
        if (name == nameof(AppSettings.UiScale)) ApplyScale();
    }

    /// <summary>It follows Satchel's interface size.</summary>
    private void ApplyScale()
    {
        double scale = _settings.Current.UiScale;
        Body.LayoutTransform = Math.Abs(scale - 1) < 0.01 ? Transform.Identity : new ScaleTransform(scale, scale);
        Width = 580 * scale;
    }

    private void OnSessionChanged() => Dispatcher.BeginInvoke(Vm.SessionChanged);

#if DEBUG
    /// <summary>Tests: another window got the keyboard (where no window can be made to take it).</summary>
    internal void TestDeactivated()
    {
        _wasActive = true;
        _testDeactivated = true;
        OnDeactivated(this, EventArgs.Empty);
    }
#endif

    private void OnDeactivated(object? sender, EventArgs e)
    {
#if DEBUG
        if (StayOpen) return;
#endif
        // only once it had the keyboard (a window that never got it mustn't vanish at once)
        if (_wasActive && !Vm.IsBusy && !Vm.IsDone && IsVisible)
            Dispatcher.BeginInvoke(() => { if (IsVisible && (!IsActive || _testDeactivated)) Close(); });
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        var mods = Keyboard.Modifiers;
        if (e.Key == Key.Escape)
        {
            Vm.CancelCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.Return && ReferenceEquals(e.OriginalSource, Input) && mods != ModifierKeys.Shift)
        {
            // Enter (or Ctrl+Enter) saves; Shift+Enter is a new line
            Vm.SaveCommand.Execute(null);
            e.Handled = true;
        }
        else if (mods == ModifierKeys.Control && e.Key is Key.D1 or Key.NumPad1)
        {
            Vm.IsTask = false;
            e.Handled = true;
        }
        else if (mods == ModifierKeys.Control && e.Key is Key.D2 or Key.NumPad2)
        {
            Vm.IsTask = true;
            e.Handled = true;
        }
    }

    /// <summary>A wrong password: a little shake.</summary>
    private void ShakeIt()
    {
        if (!Anim.Enabled) return;
        var shake = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(360) };
        double[] steps = [0, -10, 9, -7, 5, -3, 0];
        for (int i = 0; i < steps.Length; i++)
            shake.KeyFrames.Add(new LinearDoubleKeyFrame(steps[i], KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(i * 60))));
        Shake.BeginAnimation(TranslateTransform.XProperty, shake);
    }
}
