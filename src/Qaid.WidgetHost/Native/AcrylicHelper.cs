using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Qaid.Widgets.Models;

namespace Qaid.WidgetHost.Native;

internal static class AcrylicHelper
{
    private const int DwmwaWindowCornerPreference = 33;
    private const int DwmwaBorderColor = 34;
    private const int DwmwcpDoNotRound = 1;
    private const int DwmwcpRound = 2;
    private const int DwmwaColorNone = unchecked((int)0xFFFFFFFE);
    private const int AccentDisabled = 0;
    private const int WcaAccentPolicy = 19;

    public static void Apply(Window window, WidgetGlassMode mode, bool dark, double opacity)
    {
        _ = mode;
        _ = dark;
        _ = opacity;
        var hwnd = new WindowInteropHelper(window).EnsureHandle();
        var corner = DwmwcpRound;
        DwmSetWindowAttribute(hwnd, DwmwaWindowCornerPreference, ref corner, sizeof(int));

        // Accent blur fills the whole rectangular HWND. On a transparent rounded
        // widget that rectangle stays visible as black corners behind the card.
        var accent = new AccentPolicy
        {
            AccentState = AccentDisabled,
            AccentFlags = 0,
            GradientColor = 0
        };

        var size = Marshal.SizeOf<AccentPolicy>();
        var ptr = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(accent, ptr, false);
            var data = new WindowCompositionAttributeData
            {
                Attribute = WcaAccentPolicy,
                SizeOfData = size,
                Data = ptr
            };
            SetWindowCompositionAttribute(hwnd, ref data);
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }
    }

    public static void ClipRoundedCorners(Window window, double radiusDip)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero || window.ActualWidth <= 0 || window.ActualHeight <= 0)
            return;

        var source = PresentationSource.FromVisual(window);
        var scaleX = source?.CompositionTarget?.TransformToDevice.M11 ?? 1;
        var scaleY = source?.CompositionTarget?.TransformToDevice.M22 ?? 1;
        var width = Math.Max(1, (int)Math.Ceiling(window.ActualWidth * scaleX));
        var height = Math.Max(1, (int)Math.Ceiling(window.ActualHeight * scaleY));
        var cornerX = Math.Max(1, (int)Math.Ceiling(radiusDip * 2 * scaleX));
        var cornerY = Math.Max(1, (int)Math.Ceiling(radiusDip * 2 * scaleY));
        var region = CreateRoundRectRgn(0, 0, width + 1, height + 1, cornerX, cornerY);
        SetWindowRgn(hwnd, region, true);
    }

    public static void ClearRoundedClip(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero)
            return;
        SetWindowRgn(hwnd, IntPtr.Zero, true);
        var corner = DwmwcpDoNotRound;
        DwmSetWindowAttribute(hwnd, DwmwaWindowCornerPreference, ref corner, sizeof(int));
        var border = DwmwaColorNone;
        DwmSetWindowAttribute(hwnd, DwmwaBorderColor, ref border, sizeof(int));
    }

    public static void HideFromTaskbar(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        var ex = GetWindowLong(hwnd, -20);
        SetWindowLong(hwnd, -20, (ex | 0x80) & ~0x40000);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct AccentPolicy
    {
        public int AccentState;
        public int AccentFlags;
        public int GradientColor;
        public int AnimationId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowCompositionAttributeData
    {
        public int Attribute;
        public IntPtr Data;
        public int SizeOfData;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    [DllImport("user32.dll")]
    private static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WindowCompositionAttributeData data);

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll")]
    private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateRoundRectRgn(int left, int top, int right, int bottom, int widthEllipse, int heightEllipse);

    [DllImport("user32.dll")]
    private static extern int SetWindowRgn(IntPtr hWnd, IntPtr hRgn, bool redraw);
}
