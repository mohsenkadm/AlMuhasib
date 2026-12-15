using AlMuhasib.Core.Models.MonthlyBusinessStory;
using Xunit;

namespace AlMuhasib.Core.Tests;

public class MonthlyBusinessStoryExportNamingTests
{
    [Fact]
    public void BuildFileName_Month_Year_Week_UseStablePeriodSegments()
    {
        Assert.Equal(
            "MonthlyBusinessStory_Month_2026-11.pdf",
            MonthlyBusinessStoryExportNaming.BuildFileName(
                StoryPeriodKind.Month, new DateTime(2026, 11, 1), new DateTime(2026, 11, 30), "pdf"));

        Assert.Equal(
            "MonthlyBusinessStory_Year_2026.png",
            MonthlyBusinessStoryExportNaming.BuildFileName(
                StoryPeriodKind.Year, new DateTime(2026, 1, 1), new DateTime(2026, 12, 31), ".PNG"));

        Assert.Equal(
            "MonthlyBusinessStory_Week_2026-12-05_to_2026-12-11.pdf",
            MonthlyBusinessStoryExportNaming.BuildFileName(
                StoryPeriodKind.Week, new DateTime(2026, 12, 5), new DateTime(2026, 12, 11), "pdf"));
    }

    [Fact]
    public void BuildFileName_SanitizesExtension()
    {
        Assert.Equal(
            "MonthlyBusinessStory_Month_2026-03",
            MonthlyBusinessStoryExportNaming.BuildFileName(
                StoryPeriodKind.Month, new DateTime(2026, 3, 1), new DateTime(2026, 3, 31), "..\\/"));
    }
}
