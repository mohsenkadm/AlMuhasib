using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace AlMuhasib.Shared.Services.PrintPreview;

/// <summary>
/// Hosts a single <see cref="DocumentPage"/> visual.
/// Must <see cref="Detach"/> before the paginator reuses the same visual on rebuild.
/// </summary>
internal sealed class DocumentPagePresenter : FrameworkElement
{
    private Visual? _visual;
    private readonly Size _pageSize;

    public DocumentPagePresenter(DocumentPage page)
    {
        _pageSize = page.Size;
        Width = _pageSize.Width;
        Height = _pageSize.Height;
        ClipToBounds = true;
        Focusable = false;
        IsHitTestVisible = false;
        FlowDirection = FlowDirection.LeftToRight;

        Attach(page.Visual);
    }

    private void Attach(Visual? visual)
    {
        if (visual is null)
            return;

        // Paginator reuses visuals — detach from any previous presenter first.
        if (VisualTreeHelper.GetParent(visual) is DocumentPagePresenter previous)
            previous.Detach();

        if (VisualTreeHelper.GetParent(visual) is not null)
            return;

        _visual = visual;
        AddVisualChild(_visual);
    }

    /// <summary>Disconnect the page visual so GetPage can re-parent it safely.</summary>
    public void Detach()
    {
        if (_visual is null)
            return;

        RemoveVisualChild(_visual);
        _visual = null;
    }

    protected override int VisualChildrenCount => _visual is null ? 0 : 1;

    protected override Visual GetVisualChild(int index)
    {
        if (index != 0 || _visual is null)
            throw new ArgumentOutOfRangeException(nameof(index));
        return _visual;
    }

    protected override Size MeasureOverride(Size availableSize) => _pageSize;

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (_visual is UIElement element)
            element.Arrange(new Rect(new Point(0, 0), _pageSize));
        return _pageSize;
    }
}
