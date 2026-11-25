using System.Windows.Controls;
using Satchel.ViewModels;

namespace Satchel.Views.Pages;

public partial class BucketView : UserControl
{
    private BucketViewModel? _vm;

    public BucketView()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (_vm != null)
            {
                _vm.Celebrate -= OnCelebrate;
                _vm.FocusAddRequested -= OnFocusAdd;
            }
            _vm = e.NewValue as BucketViewModel;
            if (_vm == null) return;
            _vm.Celebrate += OnCelebrate;
            _vm.FocusAddRequested += OnFocusAdd;
        };
    }

    private void OnCelebrate() => Confetti.Burst();

    private void OnFocusAdd() => AddBox.Focus();
}
