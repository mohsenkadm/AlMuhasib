using System.Runtime.InteropServices;

namespace Qaid.WidgetHost.Native;

internal static class FullscreenDetector
{
    public static bool IsForegroundFullscreen()
    {
        var hwnd = GetForegroundWindow();
        if (hwnd == IntPtr.Zero)
            return false;

        GetWindowRect(hwnd, out var rect);
        var screen = System.Windows.Forms.Screen.FromHandle(hwnd);
        var bounds = screen.Bounds;
        return rect.Left <= bounds.Left && rect.Top <= bounds.Top
               && rect.Right >= bounds.Right && rect.Bottom >= bounds.Bottom
               && (bounds.Width * bounds.Height) > 0
               && hwnd != GetDesktopWindow() && hwnd != GetShellWindow();
    }

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern IntPtr GetDesktopWindow();
    [DllImport("user32.dll")] private static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left, Top, Right, Bottom;
    }
}
