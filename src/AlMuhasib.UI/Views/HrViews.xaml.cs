using System.Windows.Controls;
using System.Windows.Input;
using AlMuhasib.UI.ViewModels;

namespace AlMuhasib.UI.Views;

public partial class HrShiftsView : UserControl { public HrShiftsView() => InitializeComponent(); }
public partial class HrLeavesView : UserControl { public HrLeavesView() => InitializeComponent(); }
public partial class HrAdjustmentsView : UserControl { public HrAdjustmentsView() => InitializeComponent(); }
public partial class HrAdvanceSchedulesView : UserControl { public HrAdvanceSchedulesView() => InitializeComponent(); }
public partial class HrPayrollView : UserControl { public HrPayrollView() => InitializeComponent(); }
public partial class HrReportsView : UserControl { public HrReportsView() => InitializeComponent(); }

public partial class HrAttendanceView : UserControl
{
    public HrAttendanceView() => InitializeComponent();

    private void TimeBox_LostFocus(object sender, System.Windows.RoutedEventArgs e)
    {
        if (sender is not TextBox box || box.DataContext is not HrAttendanceEditRow row)
            return;
        if (Equals(box.Tag, "Out"))
            row.CommitCheckOutText();
        else
            row.CommitCheckInText();
    }

    private void TimeBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Tab) || sender is not TextBox box)
            return;

        TimeBox_LostFocus(sender, e);
        box.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
        e.Handled = e.Key == Key.Enter;
    }
}
