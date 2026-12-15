using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace AlMuhasib.UI.Helpers;

/// <summary>
/// Keeps a borderless maximized window inside the monitor work area so the title bar stays on screen.
/// </summary>
public static class WindowWorkAreaHelper
{
    public static void Enable(Window window)
    {
        if (window.IsLoaded)
            Hook(window);
        else
            window.SourceInitialized += OnSourceInitialized;
    }

    private static void OnSourceInitialized(object? sender, EventArgs e)
    {
        if (sender is not Window window)
            return;

        window.SourceInitialized -= OnSourceInitialized;
        Hook(window);
    }

    private static void Hook(Window window)
    {
        var source = PresentationSource.FromVisual(window) as HwndSource;
        source?.AddHook(WndProc);
        window.StateChanged += (_, _) => ScheduleContentInset(window);
        window.SizeChanged += (_, _) => ApplyContentInset(window);
        window.LocationChanged += (_, _) => ApplyContentInset(window);
        ScheduleContentInset(window);
    }

    private static void ScheduleContentInset(Window window) =>
        _ = window.Dispatcher.InvokeAsync(() => ApplyContentInset(window), DispatcherPriority.Render);

    /// <summary>
    /// WindowChrome can leave the top of a maximized window above the screen.
    /// Pad the content by exactly the overflow so the title bar and icons come back into view.
    /// </summary>
    private static void ApplyContentInset(Window window)
    {
        if (window.Content is not FrameworkElement root)
            return;

        Thickness inset = new(0);
        if (window.WindowState == WindowState.Maximized)
        {
            var overflow = MeasureWorkAreaOverflow(window);
            var frame = SystemParameters.WindowResizeBorderThickness;
            inset = new Thickness(
                Math.Max(overflow.Left, frame.Left),
                Math.Max(overflow.Top, frame.Top),
                Math.Max(overflow.Right, frame.Right),
                Math.Max(overflow.Bottom, frame.Bottom));
        }

        if (root.Margin == inset)
            return;

        root.Margin = inset;
    }

    private static Thickness MeasureWorkAreaOverflow(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero || !GetWindowRect(hwnd, out var windowRect))
            return new Thickness(0);

        var monitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
        if (monitor == IntPtr.Zero)
            return new Thickness(0);

        var monitorInfo = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        if (!GetMonitorInfo(monitor, ref monitorInfo))
            return new Thickness(0);

        var dpi = VisualTreeHelper.GetDpi(window);
        var scaleX = dpi.DpiScaleX <= 0 ? 1 : dpi.DpiScaleX;
        var scaleY = dpi.DpiScaleY <= 0 ? 1 : dpi.DpiScaleY;
        var work = monitorInfo.rcWork;

        return new Thickness(
            Math.Max(0, work.Left - windowRect.Left) / scaleX,
            Math.Max(0, work.Top - windowRect.Top) / scaleY,
            Math.Max(0, windowRect.Right - work.Right) / scaleX,
            Math.Max(0, windowRect.Bottom - work.Bottom) / scaleY);
    }

    private static IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int WM_GETMINMAXINFO = 0x0024;
        if (msg != WM_GETMINMAXINFO)
            return IntPtr.Zero;

        var mmi = Marshal.PtrToStructure<MINMAXINFO>(lParam);
        var monitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
        if (monitor == IntPtr.Zero)
            return IntPtr.Zero;

        var monitorInfo = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        if (!GetMonitorInfo(monitor, ref monitorInfo))
            return IntPtr.Zero;

        var work = monitorInfo.rcWork;
        var monitorRect = monitorInfo.rcMonitor;

        // Offset from the monitor edge to the work area, so the title bar is not drawn off-screen.
        mmi.ptMaxPosition.X = Math.Abs(work.Left - monitorRect.Left);
        mmi.ptMaxPosition.Y = Math.Abs(work.Top - monitorRect.Top);
        mmi.ptMaxSize.X = Math.Abs(work.Right - work.Left);
        mmi.ptMaxSize.Y = Math.Abs(work.Bottom - work.Top);
        mmi.ptMaxTrackSize.X = mmi.ptMaxSize.X;
        mmi.ptMaxTrackSize.Y = mmi.ptMaxSize.Y;

        Marshal.StructureToPtr(mmi, lParam, true);
        handled = true;
        return IntPtr.Zero;
    }

    private const uint MONITOR_DEFAULTTONEAREST = 2;

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hwnd, out RECT lpRect);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MINMAXINFO
    {
        public POINT ptReserved;
        public POINT ptMaxSize;
        public POINT ptMaxPosition;
        public POINT ptMinTrackSize;
        public POINT ptMaxTrackSize;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }
}
