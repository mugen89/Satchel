using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Satchel.Core;
using Satchel.Services;

namespace Satchel.Controls;

/// <summary>Backdrop + animated card hosting a dialog view model.</summary>
public partial class DialogFrame : UserControl
{
    private DialogViewModel? _vm;

    public DialogFrame()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        DataContextChanged += (_, e) =>
        {
            if (_vm != null) _vm.PropertyChanged -= OnVmChanged;
            _vm = e.NewValue as DialogViewModel;
            if (_vm != null) _vm.PropertyChanged += OnVmChanged;
        };
        SizeChanged += (_, _) => FitCard();
        Card.SizeChanged += (_, _) => FitCard();
    }

    private bool _fitting;
    private double _scale = 1;

    /// <summary>The scale the dialog is shown at (1 unless the window is too short for it).</summary>
    public double FitScale => _scale;

    /// <summary>
    /// A dialog taller than the window — a laptop at 125–150 % has less than 600 px of height — is scaled down to fit
    /// instead of being cut off at the top and bottom. Dialogs that can scroll keep their size and scroll instead; only
    /// content that can't shrink (a fixed height, a long form) is scaled.
    /// </summary>
    private void FitCard()
    {
        if (_fitting || ActualHeight <= 0 || !IsLoaded) return;
        _fitting = true;
        try
        {
            double available = ActualHeight;
            var previous = Card.LayoutTransform;
            Card.LayoutTransform = null;
            Card.Measure(new Size(double.IsNaN(Card.Width) ? ActualWidth : Card.Width + Card.Margin.Left + Card.Margin.Right, double.PositiveInfinity));
            double natural = Card.DesiredSize.Height;
            Card.LayoutTransform = previous;
            double scale;
            if (natural <= available + 0.5) scale = 1;
            else if (_scale < 0.999 || Overflows()) scale = Math.Max(0.6, available / natural);
            else scale = 1; // it scrolls instead
            if (Math.Abs(scale - _scale) < 0.01) return;
            _scale = scale;
            Card.LayoutTransform = scale < 0.999 ? new ScaleTransform(scale, scale) : null;
        }
        finally
        {
            _fitting = false;
        }
    }

    /// <summary>The dialog's content is taller than the room it got (it's laid out at its full height and clipped).</summary>
    private bool Overflows()
    {
        if (VisualTreeHelper.GetChildrenCount(Presenter) == 0 || VisualTreeHelper.GetChild(Presenter, 0) is not FrameworkElement root) return false;
        return root.ActualHeight > Presenter.ActualHeight + 1;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        // Once the dialog is laid out, check that it fits the window.
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, FitCard);
        Backdrop.BeginAnimation(OpacityProperty, Anim.To(1, 180, Anim.EaseOut, 0));
        Card.BeginAnimation(OpacityProperty, Anim.To(1, 200, Anim.EaseOut, 0));
        CardScale.BeginAnimation(ScaleTransform.ScaleXProperty, Anim.To(1, 320, Anim.Back, 0.94));
        CardScale.BeginAnimation(ScaleTransform.ScaleYProperty, Anim.To(1, 320, Anim.Back, 0.94));
        CardShift.BeginAnimation(TranslateTransform.YProperty, Anim.To(0, 320, Anim.EaseOutQuint, 10));

        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () =>
        {
            if (!Card.IsKeyboardFocusWithin)
            {
                Card.Focus();
                Card.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
            }
        });
    }

    private void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(DialogViewModel.IsClosing) || _vm?.IsClosing != true) return;
        IsHitTestVisible = false;
        Backdrop.BeginAnimation(OpacityProperty, Anim.To(0, 150, Anim.EaseOut));
        Card.BeginAnimation(OpacityProperty, Anim.To(0, 130, Anim.EaseOut));
        CardScale.BeginAnimation(ScaleTransform.ScaleXProperty, Anim.To(0.97, 150, Anim.EaseOut));
        CardScale.BeginAnimation(ScaleTransform.ScaleYProperty, Anim.To(0.97, 150, Anim.EaseOut));
    }

    private void OnBackdropClick(object sender, MouseButtonEventArgs e)
    {
        if (_vm is { CloseOnBackdrop: true }) _vm.Cancel();
    }
}
