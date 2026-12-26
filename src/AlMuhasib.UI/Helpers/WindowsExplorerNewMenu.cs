using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace AlMuhasib.UI.Helpers;

/// <summary>
/// Registers قيد actions in the Windows Explorer New menu, beside Excel and Word.
/// Uses HKCU so setup does not need a separate elevation step after first run.
/// </summary>
public static class WindowsExplorerNewMenu
{
    private const int ShcneAssocChanged = 0x08000000;
    private const uint ShcnfIdList = 0x0000;

    private static readonly NewMenuAction[] Actions =
    [
        new(
            WindowsExplorerNewLaunch.SaleInvoiceExtension,
            "Qaid.SaleInvoice",
            WindowsExplorerNewLaunch.SaleInvoiceScreen,
            "فاتورة مبيعات"),
        new(
            WindowsExplorerNewLaunch.ProductsExtension,
            "Qaid.Products",
            WindowsExplorerNewLaunch.ProductsScreen,
            "المنتجات"),
        new(
            WindowsExplorerNewLaunch.CashierExtension,
            "Qaid.Cashier",
            WindowsExplorerNewLaunch.CashierScreen,
            "الكاشير")
    ];

    public static void ApplyForCurrentUser(bool enabled)
    {
        try
        {
            if (enabled)
                Register();
            else
                Unregister();
        }
        catch
        {
            // Explorer integration must never block app startup.
        }
    }

    public static void Register()
    {
        var exePath = ResolveExecutablePath();
        if (exePath is null)
            return;

        var iconPath = ResolveIconPath(Path.GetDirectoryName(exePath) ?? AppDomain.CurrentDomain.BaseDirectory);
        var productName = ProductBranding.AppNameAr;

        foreach (var action in Actions)
        {
            var menuText = $"{action.Label} ({productName})";
            var command = $"\"{exePath}\" --open-screen {action.Screen} \"%1\"";

            using (var extensionKey = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{action.Extension}"))
            {
                extensionKey?.SetValue(string.Empty, action.ProgId);
            }

            // Match Office: ShellNew lives under the extension's ProgID so Explorer shows one New-menu item.
            using (var progShellNew = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{action.Extension}\{action.ProgId}\ShellNew"))
            {
                progShellNew?.SetValue("Command", command);
                progShellNew?.SetValue("ItemName", menuText);
                progShellNew?.SetValue("MenuText", menuText);
                if (!string.IsNullOrWhiteSpace(iconPath))
                    progShellNew?.SetValue("IconPath", $"{iconPath},0");
            }

            TryDeleteSubKey($@"Software\Classes\{action.Extension}\ShellNew");

            using (var progIdKey = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{action.ProgId}"))
            {
                progIdKey?.SetValue(string.Empty, menuText);
                progIdKey?.SetValue("FriendlyTypeName", menuText);
            }

            if (!string.IsNullOrWhiteSpace(iconPath))
            {
                using var iconKey = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{action.ProgId}\DefaultIcon");
                iconKey?.SetValue(string.Empty, $"{iconPath},0");
            }

            using (var openKey = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{action.ProgId}\shell\open\command"))
            {
                openKey?.SetValue(string.Empty, command);
            }
        }

        RefreshShell();
    }

    public static void Unregister()
    {
        foreach (var action in Actions)
        {
            TryDeleteSubKey($@"Software\Classes\{action.Extension}");
            TryDeleteSubKey($@"Software\Classes\{action.ProgId}");
        }

        RefreshShell();
    }

    private static void RefreshShell()
    {
        try
        {
            Registry.CurrentUser.DeleteSubKeyTree(
                @"Software\Microsoft\Windows\CurrentVersion\Explorer\Discardable\PostSetup\ShellNew",
                throwOnMissingSubKey: false);
        }
        catch
        {
            // Cache invalidation is best-effort; Explorer rebuilds the New menu later.
        }

        try
        {
            SHChangeNotify(ShcneAssocChanged, ShcnfIdList, IntPtr.Zero, IntPtr.Zero);
        }
        catch
        {
            // Ignore notify failures.
        }
    }

    private static string? ResolveExecutablePath()
    {
        var processPath = Environment.ProcessPath;
        if (!string.IsNullOrWhiteSpace(processPath)
            && processPath.EndsWith("AlMuhasib.exe", StringComparison.OrdinalIgnoreCase)
            && File.Exists(processPath))
        {
            return processPath;
        }

        var localExe = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "AlMuhasib.exe");
        return File.Exists(localExe) ? localExe : null;
    }

    private static string? ResolveIconPath(string baseDirectory)
    {
        var names = ProductBranding.IsDuhokBranch
            ? new[] { "express-icon.ico", @"Assets\Brand\express-icon.ico", "qayd-icon.ico", @"Assets\Brand\qayd-icon.ico" }
            : new[] { "qayd-icon.ico", @"Assets\Brand\qayd-icon.ico" };

        foreach (var name in names)
        {
            var path = Path.Combine(baseDirectory, name);
            if (File.Exists(path))
                return path;
        }

        return File.Exists(Path.Combine(baseDirectory, "AlMuhasib.exe"))
            ? Path.Combine(baseDirectory, "AlMuhasib.exe")
            : null;
    }

    private static void TryDeleteSubKey(string subKey)
    {
        try
        {
            Registry.CurrentUser.DeleteSubKeyTree(subKey, throwOnMissingSubKey: false);
        }
        catch
        {
            // Ignore missing keys.
        }
    }

    [DllImport("shell32.dll")]
    private static extern void SHChangeNotify(int wEventId, uint uFlags, IntPtr dwItem1, IntPtr dwItem2);

    private readonly record struct NewMenuAction(string Extension, string ProgId, string Screen, string Label);
}
