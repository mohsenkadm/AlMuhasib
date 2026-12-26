using System.IO;

namespace AlMuhasib.UI.Helpers;

/// <summary>
/// Parses launches from the Windows Explorer New menu (ShellNew) and widget shortcuts.
/// </summary>
public static class WindowsExplorerNewLaunch
{
    public const string SaleInvoiceScreen = "SaleInvoice";
    public const string ProductsScreen = "Products";
    public const string CashierScreen = "CashierPos";

    public const string SaleInvoiceExtension = ".qydsale";
    public const string ProductsExtension = ".qydprod";
    public const string CashierExtension = ".qydpos";

    public static IReadOnlyList<string> PlaceholderExtensions { get; } =
    [
        SaleInvoiceExtension,
        ProductsExtension,
        CashierExtension
    ];

    public static string? ParseScreen(IEnumerable<string>? args)
    {
        if (args is null)
            return null;

        var list = args
            .Where(a => !string.IsNullOrWhiteSpace(a))
            .Select(NormalizeArg)
            .ToArray();

        for (var i = 0; i < list.Length - 1; i++)
        {
            if (string.Equals(list[i], "--open-screen", StringComparison.OrdinalIgnoreCase))
                return list[i + 1];
        }

        foreach (var arg in list)
        {
            var screen = ScreenFromPath(arg);
            if (!string.IsNullOrWhiteSpace(screen))
                return screen;
        }

        return null;
    }

    public static string? ScreenFromPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return null;

        var extension = Path.GetExtension(NormalizeArg(path));
        if (string.Equals(extension, SaleInvoiceExtension, StringComparison.OrdinalIgnoreCase))
            return SaleInvoiceScreen;
        if (string.Equals(extension, ProductsExtension, StringComparison.OrdinalIgnoreCase))
            return ProductsScreen;
        if (string.Equals(extension, CashierExtension, StringComparison.OrdinalIgnoreCase))
            return CashierScreen;
        return null;
    }

    public static bool IsPlaceholderPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return false;

        var extension = Path.GetExtension(NormalizeArg(path));
        return PlaceholderExtensions.Any(ext => string.Equals(ext, extension, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Explorer may create a dummy file for the New-menu command. The file is not a real document,
    /// so delete it after the requested screen is known.
    /// </summary>
    public static void TryDeletePlaceholderFiles(IEnumerable<string>? args)
    {
        if (args is null)
            return;

        foreach (var arg in args)
        {
            if (!IsPlaceholderPath(arg))
                continue;

            try
            {
                var path = NormalizeArg(arg);
                if (File.Exists(path))
                    File.Delete(path);
            }
            catch
            {
                // Placeholder cleanup must never block opening the requested screen.
            }
        }
    }

    private static string NormalizeArg(string arg) => arg.Trim().Trim('"');
}
