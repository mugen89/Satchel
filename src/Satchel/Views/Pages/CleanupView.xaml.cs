using System.Windows;
using System.Windows.Controls;

namespace Satchel.Views.Pages;

/// <summary>2.0.0: the clean-up pass.</summary>
public partial class CleanupView : UserControl
{
    /// <summary>Narrower than this (beside another tab), Look again goes under the title.</summary>
    private const double Narrow = 760;

    public CleanupView()
    {
        InitializeComponent();
        Header.SizeChanged += (_, e) => Fit(e.NewSize.Width);
    }

    private void Fit(double width)
    {
        bool narrow = width < Narrow;
        Grid.SetRow(Tools, narrow ? 1 : 0);
        Grid.SetColumn(Tools, narrow ? 0 : 1);
        Grid.SetColumnSpan(Tools, narrow ? 2 : 1);
        Tools.HorizontalAlignment = narrow ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        Tools.Margin = narrow ? new Thickness(0, 12, 0, 0) : new Thickness(16, 0, 0, 0);
    }
}
