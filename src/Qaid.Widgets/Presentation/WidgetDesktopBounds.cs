using System.Runtime.InteropServices;
using System.Windows;

namespace Qaid.Widgets.Presentation;

public static class WidgetDesktopBounds
{
    public static Rect GetWorkArea(int monitorIndex)
    {
        var areas = new List<Rect>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (monitor, _, _, _) =>
        {
            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            if (!GetMonitorInfo(monitor, ref info))
                return true;

            var scale = GetScale(monitor);
            areas.Add(new Rect(
                info.Work.Left / scale.X,
                info.Work.Top / scale.Y,
                Math.Max(1, (info.Work.Right - info.Work.Left) / scale.X),
                Math.Max(1, (info.Work.Bottom - info.Work.Top) / scale.Y)));
            return true;
        }, IntPtr.Zero);

        if (areas.Count == 0)
            return new Rect(0, 0, Math.Max(1280, SystemParameters.WorkArea.Width), Math.Max(720, SystemParameters.WorkArea.Height));

        return areas[Math.Clamp(monitorIndex, 0, areas.Count - 1)];
    }

    private static (double X, double Y) GetScale(IntPtr monitor)
    {
        try
        {
            if (GetDpiForMonitor(monitor, 0, out var dpiX, out var dpiY) == 0 && dpiX > 0 && dpiY > 0)
                return (dpiX / 96.0, dpiY / 96.0);
        }
        catch
        {
            // Keep 100% scale when the DPI API is unavailable.
        }

        return (1, 1);
    }

    private delegate bool MonitorEnumProc(IntPtr monitor, IntPtr hdc, IntPtr rect, IntPtr data);

    [DllImport("user32.dll")]
    private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc callback, IntPtr data);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    [DllImport("Shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr monitor, int dpiType, out uint dpiX, out uint dpiY);

    [StructLayout(LayoutKind.Sequential)]
    private struct RectNative
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MonitorInfo
    {
        public int Size;
        public RectNative Monitor;
        public RectNative Work;
        public int Flags;
    }
}
