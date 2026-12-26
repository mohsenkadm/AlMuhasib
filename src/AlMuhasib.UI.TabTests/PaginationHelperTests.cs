using AlMuhasib.UI.Services;
using Xunit;

namespace AlMuhasib.UI.TabTests;

public class PaginationHelperTests
{
    [Fact]
    public void BuildVisiblePages_ShowsAllPages_WhenCountIsSmall()
    {
        var pages = PaginationHelper.BuildVisiblePages(3, 8);

        Assert.Equal(new int?[] { 1, 2, 3, 4, 5, 6, 7, 8 }, pages);
    }

    [Fact]
    public void BuildVisiblePages_IncludesStartEndAndCurrentWindow()
    {
        var pages = PaginationHelper.BuildVisiblePages(10, 20);

        Assert.Equal(new int?[] { 1, 2, 3, null, 9, 10, 11, null, 18, 19, 20 }, pages);
    }

    [Fact]
    public void BuildVisiblePages_ClampsCurrentPage()
    {
        var pages = PaginationHelper.BuildVisiblePages(0, 0);

        Assert.Equal(new int?[] { 1 }, pages);
    }
}
