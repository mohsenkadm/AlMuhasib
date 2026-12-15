using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using AlMuhasib.UI.Models;
using AlMuhasib.UI.ViewModels;

namespace AlMuhasib.UI.Controls;

public partial class TasksPanel : UserControl
{
    private bool _dragArmed;
    private Point _dragStart;
    private UserTaskItem? _dragItem;
    private Border? _hotColumn;
    private Effect? _suspendedChromeEffect;

    public TasksPanel()
    {
        InitializeComponent();
    }

    private void TasksPanel_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (IsVisible)
            AnimateStatCards();
    }

    private void AnimateStatCards()
    {
        var delay = 0;
        foreach (var card in new[] { StatNew, StatRun, StatDone, StatLate })
        {
            var scale = new ScaleTransform(0.92, 0.92);
            card.RenderTransform = scale;
            card.RenderTransformOrigin = new Point(0.5, 0.5);
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var begin = TimeSpan.FromMilliseconds(delay);
            card.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(280)) { BeginTime = begin });
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.92, 1, TimeSpan.FromMilliseconds(360))
            {
                BeginTime = begin,
                EasingFunction = ease
            });
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.92, 1, TimeSpan.FromMilliseconds(360))
            {
                BeginTime = begin,
                EasingFunction = ease
            });
            delay += 55;
        }
    }

    private void TaskCard_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (IsInteractive(e.OriginalSource as DependencyObject))
            return;
        if (e.ClickCount >= 2)
        {
            _dragArmed = false;
            TaskCard_MouseDoubleClick(sender, e);
            return;
        }

        _dragArmed = true;
        _dragStart = e.GetPosition(null);
        _dragItem = (sender as FrameworkElement)?.DataContext as UserTaskItem;
    }

    private void TaskCard_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (!_dragArmed || e.LeftButton != MouseButtonState.Pressed || _dragItem is null || sender is not DependencyObject source)
            return;

        var pos = e.GetPosition(null);
        if (Math.Abs(pos.X - _dragStart.X) < SystemParameters.MinimumHorizontalDragDistance
            && Math.Abs(pos.Y - _dragStart.Y) < SystemParameters.MinimumVerticalDragDistance)
            return;

        _dragArmed = false;
        SuspendChromeShadow();
        try
        {
            DragDrop.DoDragDrop(source, new DataObject("AlMuhasibTask", _dragItem), DragDropEffects.Move);
        }
        finally
        {
            _dragItem = null;
            ClearHotColumn();
            RestoreChromeShadow();
        }
    }

    private void TaskCard_MouseLeftButtonUp(object sender, MouseButtonEventArgs e) => _dragArmed = false;

    private async void TaskCard_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (IsInteractive(e.OriginalSource as DependencyObject))
            return;
        if ((sender as FrameworkElement)?.DataContext is not UserTaskItem item || DataContext is not MainWindowViewModel vm)
            return;
        await vm.OpenTaskEditorCommand.ExecuteAsync(item);
    }

    private void Column_DragOver(object sender, DragEventArgs e)
    {
        if (_dragItem is null)
        {
            e.Effects = DragDropEffects.None;
            e.Handled = true;
            return;
        }

        e.Effects = DragDropEffects.Move;
        e.Handled = true;
        if (sender is Border border && !ReferenceEquals(_hotColumn, border))
        {
            ClearHotColumn();
            _hotColumn = border;
            border.SetResourceReference(Border.BorderBrushProperty, "HighlightBorderBrush");
        }
    }

    private void Column_DragLeave(object sender, DragEventArgs e)
    {
        if (sender is not Border border || !ReferenceEquals(_hotColumn, border))
            return;

        var pos = e.GetPosition(border);
        if (pos.X >= 0 && pos.Y >= 0 && pos.X < border.ActualWidth && pos.Y < border.ActualHeight)
            return;

        ClearHotColumn();
    }

    private void Column_Drop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        ClearHotColumn();
        if (sender is not FrameworkElement host || host.Tag is not string column)
            return;
        if (_dragItem is not UserTaskItem item || DataContext is not MainWindowViewModel vm)
            return;
        _ = vm.MoveTaskToColumnAsync(item, column);
    }

    private void ClearHotColumn()
    {
        if (_hotColumn is null)
            return;
        _hotColumn.SetResourceReference(Border.BorderBrushProperty, "SubtleBorderBrush");
        _hotColumn = null;
    }

    private void SuspendChromeShadow()
    {
        if (TasksChrome.Effect is null)
            return;
        _suspendedChromeEffect = TasksChrome.Effect;
        TasksChrome.Effect = null;
    }

    private void RestoreChromeShadow()
    {
        if (_suspendedChromeEffect is null)
            return;
        TasksChrome.Effect = _suspendedChromeEffect;
        _suspendedChromeEffect = null;
    }

    private static bool IsInteractive(DependencyObject? source)
    {
        while (source is not null)
        {
            if (source is Button or TextBoxBase or Slider or ComboBox or DatePicker or CheckBox or ScrollBar)
                return true;
            source = VisualTreeHelper.GetParent(source);
        }

        return false;
    }
}
