using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace AlMuhasib.UI.Behaviors;

/// <summary>
/// WPF ignores laptop touchpad / tilt-wheel horizontal scrolling (WM_MOUSEHWHEEL).
/// This behavior forwards that input to the ScrollViewer under the pointer.
/// </summary>
public static class ScrollViewerHorizontalWheel
{
    private const int WmMouseHWheel = 0x020E;
    private static readonly HashSet<HwndSource> HookedSources = [];

    public static readonly DependencyProperty IsEnabledProperty =
        DependencyProperty.RegisterAttached(
            "IsEnabled",
            typeof(bool),
            typeof(ScrollViewerHorizontalWheel),
            new PropertyMetadata(false, OnIsEnabledChanged));

    public static bool GetIsEnabled(DependencyObject obj) => (bool)obj.GetValue(IsEnabledProperty);
    public static void SetIsEnabled(DependencyObject obj, bool value) => obj.SetValue(IsEnabledProperty, value);

    private static void OnIsEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element)
            return;

        if ((bool)e.NewValue)
        {
            element.Loaded += Element_Loaded;
            if (element.IsLoaded)
                HookWindow(element);
        }
        else
        {
            element.Loaded -= Element_Loaded;
        }
    }

    private static void Element_Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement element)
            HookWindow(element);
    }

    private static void HookWindow(FrameworkElement element)
    {
        var window = Window.GetWindow(element);
        if (window is null)
            return;

        if (PresentationSource.FromVisual(window) is HwndSource source)
        {
            AddHook(source);
            return;
        }

        window.SourceInitialized -= Window_SourceInitialized;
        window.SourceInitialized += Window_SourceInitialized;
    }

    private static void Window_SourceInitialized(object? sender, EventArgs e)
    {
        if (sender is not Window window)
            return;

        window.SourceInitialized -= Window_SourceInitialized;
        if (PresentationSource.FromVisual(window) is HwndSource source)
            AddHook(source);
    }

    private static void AddHook(HwndSource source)
    {
        if (!HookedSources.Add(source))
            return;

        source.AddHook(WndProc);
        source.Disposed += (_, _) => HookedSources.Remove(source);
    }

    private static IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != WmMouseHWheel)
            return IntPtr.Zero;

        var delta = (short)((wParam.ToInt64() >> 16) & 0xFFFF);
        if (delta == 0 || !TryScrollUnderPointer(lParam, delta))
            return IntPtr.Zero;

        handled = true;
        return IntPtr.Zero;
    }

    private static bool TryScrollUnderPointer(IntPtr lParam, int delta)
    {
        var screenPoint = new Point(GetXLParam(lParam), GetYLParam(lParam));
        foreach (Window window in Application.Current.Windows)
        {
            if (!window.IsVisible)
                continue;

            var local = window.PointFromScreen(screenPoint);
            if (local.X < 0 || local.Y < 0 || local.X > window.ActualWidth || local.Y > window.ActualHeight)
                continue;

            var hit = window.InputHitTest(local) as DependencyObject;
            var scrollViewer = FindHorizontalScrollViewer(hit);
            if (scrollViewer is null)
                continue;

            return ScrollHorizontally(scrollViewer, delta);
        }

        return false;
    }

    internal static bool ScrollHorizontally(ScrollViewer scrollViewer, int delta)
    {
        if (scrollViewer.ScrollableWidth <= 0)
            return false;

        var offset = scrollViewer.HorizontalOffset + delta;
        if (offset < 0)
            offset = 0;
        else if (offset > scrollViewer.ScrollableWidth)
            offset = scrollViewer.ScrollableWidth;

        if (Math.Abs(offset - scrollViewer.HorizontalOffset) < 0.01)
            return false;

        scrollViewer.ScrollToHorizontalOffset(offset);
        return true;
    }

    private static ScrollViewer? FindHorizontalScrollViewer(DependencyObject? start)
    {
        for (var current = start; current != null; current = GetParent(current))
        {
            if (current is ScrollViewer scrollViewer
                && scrollViewer.ScrollableWidth > 0
                && scrollViewer.HorizontalScrollBarVisibility != ScrollBarVisibility.Disabled)
            {
                return scrollViewer;
            }
        }

        return null;
    }

    private static DependencyObject? GetParent(DependencyObject current) => current switch
    {
        Visual => VisualTreeHelper.GetParent(current),
        System.Windows.Media.Media3D.Visual3D => VisualTreeHelper.GetParent(current),
        FrameworkContentElement fce => fce.Parent,
        _ => null
    };

    private static int GetXLParam(IntPtr lParam) => (short)(lParam.ToInt64() & 0xFFFF);
    private static int GetYLParam(IntPtr lParam) => (short)((lParam.ToInt64() >> 16) & 0xFFFF);
}
