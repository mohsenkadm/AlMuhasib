using System.Windows;
using System.Windows.Documents;

namespace AlMuhasib.Shared.Services.PrintPreview;

/// <summary>Exposes a contiguous subset of pages from an underlying paginator (1-based inclusive).</summary>
internal sealed class PageRangeDocumentPaginator : DocumentPaginator
{
    private readonly DocumentPaginator _source;
    private readonly int _startIndex; // 0-based
    private readonly int _count;

    public PageRangeDocumentPaginator(DocumentPaginator source, int fromPage, int toPage)
    {
        _source = source;
        var total = Math.Max(1, source.PageCount);
        var from = Math.Clamp(fromPage, 1, total);
        var to = Math.Clamp(toPage, from, total);
        _startIndex = from - 1;
        _count = to - from + 1;
    }

    public override bool IsPageCountValid => true;

    public override int PageCount => _count;

    public override Size PageSize
    {
        get => _source.PageSize;
        set => _source.PageSize = value;
    }

    public override IDocumentPaginatorSource Source => _source.Source;

    public override DocumentPage GetPage(int pageNumber)
    {
        if (pageNumber < 0 || pageNumber >= _count)
            return DocumentPage.Missing;
        return _source.GetPage(_startIndex + pageNumber);
    }
}
