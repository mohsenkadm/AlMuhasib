using AlMuhasib.UI.Helpers;
using Xunit;

namespace AlMuhasib.UI.TabTests;

public class WindowsExplorerNewLaunchTests
{
    [Fact]
    public void ParseScreen_ReadsOpenScreenSwitch()
    {
        var screen = WindowsExplorerNewLaunch.ParseScreen(["--open-screen", "SaleInvoice"]);
        Assert.Equal("SaleInvoice", screen);
    }

    [Fact]
    public void ParseScreen_ReadsPlaceholderExtension_WhenSwitchIsMissing()
    {
        var screen = WindowsExplorerNewLaunch.ParseScreen([@"C:\Users\me\Desktop\New فاتورة.qydpos"]);
        Assert.Equal(WindowsExplorerNewLaunch.CashierScreen, screen);
    }

    [Fact]
    public void ParseScreen_PrefersOpenScreenSwitch_OverPlaceholderFile()
    {
        var screen = WindowsExplorerNewLaunch.ParseScreen(
        [
            "--open-screen",
            "Products",
            @"C:\Temp\New قيد.qydsale"
        ]);
        Assert.Equal("Products", screen);
    }

    [Theory]
    [InlineData("invoice.qydsale", "SaleInvoice")]
    [InlineData("items.QYDPROD", "Products")]
    [InlineData("pos.qydpos", "CashierPos")]
    public void ScreenFromPath_MapsKnownExtensions(string fileName, string expected)
    {
        Assert.Equal(expected, WindowsExplorerNewLaunch.ScreenFromPath(fileName));
    }

    [Fact]
    public void ParseScreen_ReturnsNull_ForUnrelatedArguments()
    {
        Assert.Null(WindowsExplorerNewLaunch.ParseScreen(["--updated"]));
        Assert.Null(WindowsExplorerNewLaunch.ParseScreen(null));
    }
}
