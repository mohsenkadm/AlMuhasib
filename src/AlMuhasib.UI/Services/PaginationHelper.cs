using System.Collections.ObjectModel;

namespace AlMuhasib.UI.Services;

public static class PaginationHelper
{
    public static int ComputeTotalPages(int totalCount, int pageSize) =>
        Math.Max(1, (int)Math.Ceiling((double)totalCount / pageSize));

    public static string BuildPaginationText(int totalCount, int currentPage, int pageSize)
    {
        if (totalCount <= 0)
            return "لا توجد سجلات";

        var totalPages = ComputeTotalPages(totalCount, pageSize);
        var page = Math.Clamp(currentPage, 1, totalPages);
        var start = (page - 1) * pageSize + 1;
        var end = Math.Min(page * pageSize, totalCount);
        return $"عرض {start}-{end} من {totalCount:N0}";
    }

    public static void ComputeStats(
        int totalCount,
        int currentPage,
        int pageSize,
        out int totalPages,
        out string paginationText)
    {
        totalPages = ComputeTotalPages(totalCount, pageSize);
        paginationText = BuildPaginationText(totalCount, currentPage, pageSize);
    }

    /// <summary>
    /// أرقام ظاهرة للقفز السريع: من البداية، حول الصفحة الحالية، ومن النهاية.
    /// القيمة null تعني فاصل «…».
    /// </summary>
    public static IReadOnlyList<int?> BuildVisiblePages(int currentPage, int totalPages, int edgeCount = 3, int neighborCount = 1)
    {
        totalPages = Math.Max(1, totalPages);
        currentPage = Math.Clamp(currentPage, 1, totalPages);

        if (totalPages <= edgeCount * 2 + neighborCount * 2 + 1)
            return Enumerable.Range(1, totalPages).Select(page => (int?)page).ToList();

        var pages = new SortedSet<int> { currentPage };
        for (var i = 1; i <= edgeCount; i++)
        {
            pages.Add(i);
            pages.Add(totalPages - i + 1);
        }

        for (var i = currentPage - neighborCount; i <= currentPage + neighborCount; i++)
        {
            if (i >= 1 && i <= totalPages)
                pages.Add(i);
        }

        var result = new List<int?>();
        int? previous = null;
        foreach (var page in pages)
        {
            if (previous is int previousPage && page - previousPage > 1)
                result.Add(null);

            result.Add(page);
            previous = page;
        }

        return result;
    }

    public static void ApplyPage<T>(
        IList<T> allItems,
        ObservableCollection<T> displayItems,
        int currentPage,
        int pageSize,
        out int totalCount,
        out int totalPages,
        out string paginationText)
    {
        totalCount = allItems.Count;
        totalPages = ComputeTotalPages(totalCount, pageSize);
        var page = Math.Clamp(currentPage, 1, totalPages);

        displayItems.Clear();
        foreach (var item in allItems.Skip((page - 1) * pageSize).Take(pageSize))
            displayItems.Add(item);

        paginationText = BuildPaginationText(totalCount, page, pageSize);
    }
}
