using System.Windows;
using System.Windows.Controls;

namespace Satchel.Views.Pages;

/// <summary>2.0.0: Recently changed.</summary>
public partial class RecentView : UserControl
{
    /// <summary>Narrower than this (beside another tab), the period, search and Clear go under the title.</summary>
    private const double Narrow = 960;

    public RecentView()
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
