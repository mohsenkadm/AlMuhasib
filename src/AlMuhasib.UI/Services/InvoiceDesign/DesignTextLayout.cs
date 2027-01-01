using System.Windows;
using System.Windows.Controls;
using AlMuhasib.UI.Models.InvoiceDesign;

namespace AlMuhasib.UI.Services.InvoiceDesign;

/// <summary>
/// WPF swaps visual Left/Right when a TextBlock is RightToLeft.
/// Designer values stay physical: Right means the right edge of the element.
/// </summary>
public static class DesignTextLayout
{
    public static FlowDirection ToWpfFlow(DesignFlowDirection flow) =>
        flow == DesignFlowDirection.LeftToRight
            ? FlowDirection.LeftToRight
            : FlowDirection.RightToLeft;

    public static TextAlignment ToWpfAlignment(DesignTextAlignment align, DesignFlowDirection flow)
    {
        if (align == DesignTextAlignment.Center)
            return TextAlignment.Center;

        var wantRight = align != DesignTextAlignment.Left;
        var rtl = flow != DesignFlowDirection.LeftToRight;
        if (rtl)
            return wantRight ? TextAlignment.Left : TextAlignment.Right;

        return wantRight ? TextAlignment.Right : TextAlignment.Left;
    }

    public static void Apply(TextBlock block, DesignTextAlignment align, DesignFlowDirection flow)
    {
        block.FlowDirection = ToWpfFlow(flow);
        block.TextAlignment = ToWpfAlignment(align, flow);
        block.HorizontalAlignment = HorizontalAlignment.Stretch;
    }

    public static List<TableColumnDefinition> VisualColumns(IEnumerable<TableColumnDefinition>? columns)
    {
        var list = columns?.Where(c => c.IsVisible).ToList() ?? [];
        if (list.Count == 0)
            list = DesignElementFactory.CreateDefaultColumns();

        // Canvas stays LeftToRight so stored X is the physical left edge.
        // Reverse columns so the Arabic table still starts from the right.
        list.Reverse();
        return list;
    }
}
