using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace AlMuhasib.UI.Behaviors;

public static class DataGridColumnSortBehavior
{
    public static readonly DependencyProperty IsEnabledProperty =
        DependencyProperty.RegisterAttached(
            "IsEnabled",
            typeof(bool),
            typeof(DataGridColumnSortBehavior),
            new PropertyMetadata(false, OnIsEnabledChanged));

    public static readonly DependencyProperty SortPathProperty =
        DependencyProperty.RegisterAttached(
            "SortPath",
            typeof(string),
            typeof(DataGridColumnSortBehavior),
            new PropertyMetadata(null, OnSortStateChanged));

    public static readonly DependencyProperty SortDescendingProperty =
        DependencyProperty.RegisterAttached(
            "SortDescending",
            typeof(bool),
            typeof(DataGridColumnSortBehavior),
            new PropertyMetadata(false, OnSortStateChanged));

    public static readonly DependencyProperty SortCommandProperty =
        DependencyProperty.RegisterAttached(
            "SortCommand",
            typeof(ICommand),
            typeof(DataGridColumnSortBehavior));

    private static readonly DependencyProperty HookedItemsProperty =
        DependencyProperty.RegisterAttached(
            "HookedItems",
            typeof(INotifyCollectionChanged),
            typeof(DataGridColumnSortBehavior));

    private static readonly DependencyProperty ItemsChangedHandlerProperty =
        DependencyProperty.RegisterAttached(
            "ItemsChangedHandler",
            typeof(NotifyCollectionChangedEventHandler),
            typeof(DataGridColumnSortBehavior));

    public static bool GetIsEnabled(DependencyObject obj) => (bool)obj.GetValue(IsEnabledProperty);
    public static void SetIsEnabled(DependencyObject obj, bool value) => obj.SetValue(IsEnabledProperty, value);

    public static string? GetSortPath(DependencyObject obj) => (string?)obj.GetValue(SortPathProperty);
    public static void SetSortPath(DependencyObject obj, string? value) => obj.SetValue(SortPathProperty, value);

    public static bool GetSortDescending(DependencyObject obj) => (bool)obj.GetValue(SortDescendingProperty);
    public static void SetSortDescending(DependencyObject obj, bool value) => obj.SetValue(SortDescendingProperty, value);

    public static ICommand? GetSortCommand(DependencyObject obj) => (ICommand?)obj.GetValue(SortCommandProperty);
    public static void SetSortCommand(DependencyObject obj, ICommand? value) => obj.SetValue(SortCommandProperty, value);

    private static void OnIsEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not DataGrid grid)
            return;

        if ((bool)e.NewValue)
            Attach(grid);
        else
            Detach(grid);
    }

    private static void Attach(DataGrid grid)
    {
        Detach(grid);
        grid.Sorting += Grid_Sorting;
        grid.Loaded += Grid_Loaded;
        DependencyPropertyDescriptor
            .FromProperty(ItemsControl.ItemsSourceProperty, typeof(DataGrid))
            .AddValueChanged(grid, Grid_ItemsSourceChanged);
        HookItems(grid);
        QueueSync(grid);
    }

    private static void Detach(DataGrid grid)
    {
        grid.Sorting -= Grid_Sorting;
        grid.Loaded -= Grid_Loaded;
        DependencyPropertyDescriptor
            .FromProperty(ItemsControl.ItemsSourceProperty, typeof(DataGrid))
            .RemoveValueChanged(grid, Grid_ItemsSourceChanged);
        UnhookItems(grid);
    }

    private static void Grid_Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is DataGrid grid)
            QueueSync(grid);
    }

    private static void Grid_ItemsSourceChanged(object? sender, EventArgs e)
    {
        if (sender is not DataGrid grid)
            return;

        HookItems(grid);
        QueueSync(grid);
    }

    private static void HookItems(DataGrid grid)
    {
        UnhookItems(grid);
        if (grid.ItemsSource is not INotifyCollectionChanged notify)
            return;

        NotifyCollectionChangedEventHandler handler = (_, _) => QueueSync(grid);
        notify.CollectionChanged += handler;
        grid.SetValue(HookedItemsProperty, notify);
        grid.SetValue(ItemsChangedHandlerProperty, handler);
    }

    private static void UnhookItems(DataGrid grid)
    {
        if (grid.GetValue(HookedItemsProperty) is INotifyCollectionChanged notify
            && grid.GetValue(ItemsChangedHandlerProperty) is NotifyCollectionChangedEventHandler handler)
        {
            notify.CollectionChanged -= handler;
        }

        grid.ClearValue(HookedItemsProperty);
        grid.ClearValue(ItemsChangedHandlerProperty);
    }

    private static void OnSortStateChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is DataGrid grid && GetIsEnabled(grid))
            QueueSync(grid);
    }

    private static void Grid_Sorting(object sender, DataGridSortingEventArgs e)
    {
        if (sender is not DataGrid grid || !GetIsEnabled(grid) || !e.Column.CanUserSort)
            return;

        e.Handled = true;
        var path = GetColumnSortPath(e.Column);
        if (string.IsNullOrWhiteSpace(path))
            return;

        var command = GetSortCommand(grid);
        if (command?.CanExecute(path) == true)
            command.Execute(path);

        SyncHeaders(grid);
        QueueSync(grid);
    }

    private static void QueueSync(DataGrid grid) =>
        grid.Dispatcher.BeginInvoke(() => SyncHeaders(grid), DispatcherPriority.Loaded);

    private static void SyncHeaders(DataGrid grid)
    {
        if (!GetIsEnabled(grid))
            return;

        var sortPath = GetSortPath(grid);
        ListSortDirection? direction = string.IsNullOrWhiteSpace(sortPath)
            ? null
            : GetSortDescending(grid) ? ListSortDirection.Descending : ListSortDirection.Ascending;

        foreach (var column in grid.Columns)
        {
            var path = GetColumnSortPath(column);
            column.SortDirection = direction is not null
                                   && string.Equals(path, sortPath, StringComparison.Ordinal)
                ? direction
                : null;
        }

        foreach (var header in FindVisualChildren<DataGridColumnHeader>(grid))
        {
            if (header.Column is null)
                continue;

            header.ApplyTemplate();
            if (header.Template?.FindName("SortButtonHost", header) is UIElement host)
                host.Visibility = header.Column.CanUserSort ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private static IEnumerable<T> FindVisualChildren<T>(DependencyObject parent) where T : DependencyObject
    {
        var count = VisualTreeHelper.GetChildrenCount(parent);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T match)
                yield return match;

            foreach (var nested in FindVisualChildren<T>(child))
                yield return nested;
        }
    }

    private static string? GetColumnSortPath(DataGridColumn column)
    {
        if (!string.IsNullOrWhiteSpace(column.SortMemberPath))
            return column.SortMemberPath;
        if (column is DataGridBoundColumn { Binding: Binding binding })
            return binding.Path?.Path;
        return null;
    }
}
