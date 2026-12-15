using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace AlMuhasib.UI.Services.InvoiceDesign;

/// <summary>
/// Opens the native Windows ChooseColor dialog (same dialog WinForms ColorDialog uses)
/// without enabling UseWindowsForms for the whole WPF project.
/// </summary>
public static class ColorPickerHelper
{
    public static string? Pick(string? currentHex, Window? owner = null)
    {
        var customColors = new int[16];
        var cc = new ChooseColorNative
        {
            lStructSize = Marshal.SizeOf<ChooseColorNative>(),
            hwndOwner = owner is null ? IntPtr.Zero : new WindowInteropHelper(owner).Handle,
            rgbResult = ToColorRef(currentHex),
            lpCustColors = Marshal.AllocHGlobal(64),
            Flags = CC_FULLOPEN | CC_RGBINIT | CC_ANYCOLOR
        };

        try
        {
            Marshal.Copy(customColors, 0, cc.lpCustColors, customColors.Length);
            if (!ChooseColorW(ref cc))
                return null;

            return ToHex(cc.rgbResult);
        }
        finally
        {
            if (cc.lpCustColors != IntPtr.Zero)
                Marshal.FreeHGlobal(cc.lpCustColors);
        }
    }

    public static Brush ToBrush(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex) || hex.Equals("Transparent", StringComparison.OrdinalIgnoreCase))
            return Brushes.Transparent;
        try
        {
            return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)!);
        }
        catch
        {
            return Brushes.Transparent;
        }
    }

    private static string ToHex(int colorRef)
    {
        var r = colorRef & 0xFF;
        var g = (colorRef >> 8) & 0xFF;
        var b = (colorRef >> 16) & 0xFF;
        return $"#{r:X2}{g:X2}{b:X2}";
    }

    private static int ToColorRef(string? hex)
    {
        if (!TryParse(hex, out var c))
            return 0xFFFFFF;
        return c.R | (c.G << 8) | (c.B << 16);
    }

    private static bool TryParse(string? hex, out Color color)
    {
        color = default;
        if (string.IsNullOrWhiteSpace(hex) || hex.Equals("Transparent", StringComparison.OrdinalIgnoreCase))
            return false;
        try
        {
            color = (Color)ColorConverter.ConvertFromString(hex)!;
            return true;
        }
        catch
        {
            return false;
        }
    }

    private const int CC_RGBINIT = 0x00000001;
    private const int CC_FULLOPEN = 0x00000002;
    private const int CC_ANYCOLOR = 0x00000100;

    [DllImport("comdlg32.dll", EntryPoint = "ChooseColorW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool ChooseColorW(ref ChooseColorNative lpcc);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ChooseColorNative
    {
        public int lStructSize;
        public IntPtr hwndOwner;
        public IntPtr hInstance;
        public int rgbResult;
        public IntPtr lpCustColors;
        public int Flags;
        public IntPtr lCustData;
        public IntPtr lpfnHook;
        public string? lpTemplateName;
    }
}
