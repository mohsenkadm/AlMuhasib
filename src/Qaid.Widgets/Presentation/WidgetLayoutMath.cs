namespace Qaid.Widgets.Presentation;

public readonly record struct WidgetRect(string Id, double X, double Y, double Width, double Height);

public static class WidgetLayoutMath
{
    public const double Snap = 8;
    public const double AlignThreshold = 10;
    public const double Gap = 10;

    public static double SnapValue(double value) => Math.Round(value / Snap) * Snap;

    public static bool Overlaps(WidgetRect a, WidgetRect b, double gap = Gap)
    {
        return a.X < b.X + b.Width + gap
               && a.X + a.Width + gap > b.X
               && a.Y < b.Y + b.Height + gap
               && a.Y + a.Height + gap > b.Y;
    }

    public static (double X, double Y, double? GuideX, double? GuideY) Align(
        WidgetRect moving,
        IReadOnlyList<WidgetRect> others,
        double canvasWidth,
        double canvasHeight)
    {
        var x = SnapValue(moving.X);
        var y = SnapValue(moving.Y);
        double? guideX = null;
        double? guideY = null;

        foreach (var other in others)
        {
            if (Math.Abs(x - other.X) <= AlignThreshold)
            {
                x = other.X;
                guideX = other.X;
            }
            else if (Math.Abs(x + moving.Width - (other.X + other.Width)) <= AlignThreshold)
            {
                x = other.X + other.Width - moving.Width;
                guideX = other.X + other.Width;
            }
            else if (Math.Abs(x - (other.X + other.Width + Gap)) <= AlignThreshold)
            {
                x = other.X + other.Width + Gap;
                guideX = x;
            }

            if (Math.Abs(y - other.Y) <= AlignThreshold)
            {
                y = other.Y;
                guideY = other.Y;
            }
            else if (Math.Abs(y + moving.Height - (other.Y + other.Height)) <= AlignThreshold)
            {
                y = other.Y + other.Height - moving.Height;
                guideY = other.Y + other.Height;
            }
            else if (Math.Abs(y - (other.Y + other.Height + Gap)) <= AlignThreshold)
            {
                y = other.Y + other.Height + Gap;
                guideY = y;
            }
        }

        x = Math.Clamp(x, 0, Math.Max(0, canvasWidth - moving.Width));
        y = Math.Clamp(y, 0, Math.Max(0, canvasHeight - moving.Height));
        return (x, y, guideX, guideY);
    }

    public static (double X, double Y) SnapToIconGrid(
        double x,
        double y,
        double width,
        double height,
        double canvasWidth,
        double canvasHeight)
    {
        var snappedX = Math.Round((x - 20) / WidgetMetrics.IconCellWidth) * WidgetMetrics.IconCellWidth + 20;
        var snappedY = Math.Round((y - 56) / WidgetMetrics.IconCellHeight) * WidgetMetrics.IconCellHeight + 56;
        return ClampToCanvas(snappedX, snappedY, width, height, canvasWidth, canvasHeight);
    }

    public static (double X, double Y) ClampToCanvas(
        double x,
        double y,
        double width,
        double height,
        double canvasWidth,
        double canvasHeight)
    {
        return (
            Math.Clamp(x, 0, Math.Max(0, canvasWidth - width)),
            Math.Clamp(y, 0, Math.Max(0, canvasHeight - height)));
    }
}
