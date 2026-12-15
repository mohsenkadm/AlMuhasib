using System.Globalization;

namespace AlMuhasib.Core.Models.MonthlyBusinessStory;

/// <summary>منطق نقي لتسمية ملفات تصدير قصة النشاط (PDF / صورة).</summary>
public static class MonthlyBusinessStoryExportNaming
{
    public static string BuildFileName(
        StoryPeriodKind kind,
        DateTime from,
        DateTime to,
        string extension)
    {
        var ext = NormalizeExtension(extension);
        var inv = CultureInfo.InvariantCulture;

        var periodPart = kind switch
        {
            StoryPeriodKind.Year => $"Year_{from.ToString("yyyy", inv)}",
            StoryPeriodKind.Week => $"Week_{from.ToString("yyyy-MM-dd", inv)}_to_{to.ToString("yyyy-MM-dd", inv)}",
            _ => $"Month_{from.ToString("yyyy-MM", inv)}"
        };

        return $"MonthlyBusinessStory_{periodPart}{ext}";
    }

    private static string NormalizeExtension(string? extension)
    {
        var ext = (extension ?? string.Empty).Trim().TrimStart('.');
        if (ext.Length == 0)
            return string.Empty;

        var safe = new string(ext.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
        return safe.Length == 0 ? string.Empty : "." + safe;
    }
}
