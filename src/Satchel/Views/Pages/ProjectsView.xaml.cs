using System.Windows;
using System.Windows.Controls;

namespace Satchel.Views.Pages;

public partial class ProjectsView : UserControl
{
    /// <summary>2.0.0: below this the filters go under the title (beside another tab the title had little room left).</summary>
    private const double Narrow = 720;

    public ProjectsView()
    {
        InitializeComponent();
        OverviewHeader.SizeChanged += (_, e) => Fit(e.NewSize.Width);
    }

    private void Fit(double width)
    {
        bool narrow = width < Narrow;
        DockPanel.SetDock(Filters, narrow ? Dock.Bottom : Dock.Right);
        Filters.HorizontalAlignment = narrow ? HorizontalAlignment.Left : HorizontalAlignment.Stretch;
        Filters.Margin = narrow ? new Thickness(0, 12, 0, 0) : new Thickness(0, 0, 12, 0);
    }
}
