using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using AlMuhasib.Core.Interfaces.Services;
using AlMuhasib.Shared.Services;
using AlMuhasib.UI.Models.InvoiceDesign;

namespace AlMuhasib.UI.Services.InvoiceDesign;

public static class InvoiceDesignVisualFactory
{
    public static Canvas BuildPage(InvoiceDesignTemplate template, InvoicePrintModel? liveModel = null)
    {
        var pageW = template.Page.GetWidth();
        var pageH = Math.Max(template.Page.GetHeight(), ContentBottom(template) + 24);
        var canvas = new Canvas
        {
            Width = pageW,
            Height = pageH,
            Background = BrushFrom(template.Page.PageBackground, Brushes.White),
            FlowDirection = FlowDirection.LeftToRight,
            ClipToBounds = true
        };

        var rows = InvoiceDesignDataBinder.GetTableRows(liveModel);
        foreach (var el in template.Elements.OrderBy(e => e.ZIndex))
        {
            var visual = BuildElement(el, liveModel, rows);
            visual.Width = Math.Max(1, el.Width);
            visual.Height = Math.Max(1, el.Height);
            visual.Opacity = el.Opacity;
            Canvas.SetLeft(visual, el.X);
            Canvas.SetTop(visual, el.Y);
            Panel.SetZIndex(visual, el.ZIndex);
            canvas.Children.Add(visual);
        }

        return canvas;
    }

    public static double ContentBottom(InvoiceDesignTemplate template) =>
        template.Elements.Count == 0 ? 0 : template.Elements.Max(e => e.Y + e.Height);

    private static FrameworkElement BuildElement(
        DesignElement el,
        InvoicePrintModel? liveModel,
        IReadOnlyList<InvoiceDesignTableRow> rows)
    {
        return el.Type switch
        {
            DesignElementType.ItemsTable => BuildTable(el, rows),
            DesignElementType.Line or DesignElementType.Separator => new Border
            {
                Background = BrushFrom(el.Type == DesignElementType.Line ? el.StrokeColor : el.FillColor, Brushes.Gray)
            },
            DesignElementType.Rectangle or DesignElementType.Frame => BuildFrame(el, liveModel),
            DesignElementType.Ellipse => new Ellipse
            {
                Fill = BrushFrom(el.FillColor, Brushes.Transparent),
                Stroke = BrushFrom(el.StrokeColor, Brushes.SteelBlue),
                StrokeThickness = el.StrokeThickness
            },
            DesignElementType.Image => BuildImage(el),
            DesignElementType.Barcode => BuildBarcode(el, liveModel),
            DesignElementType.QrCode => BuildPlaceholderBox(ResolveText(el, liveModel)),
            _ => BuildText(el, liveModel)
        };
    }

    private static Border BuildText(DesignElement el, InvoicePrintModel? liveModel)
    {
        var text = ResolveText(el, liveModel);
        return new Border
        {
            Background = BrushFrom(el.Background, Brushes.Transparent),
            BorderBrush = BrushFrom(el.BorderColor, Brushes.Transparent),
            BorderThickness = new Thickness(el.BorderThickness),
            CornerRadius = new CornerRadius(el.CornerRadius),
            Padding = new Thickness(el.Padding),
            Child = CreateTextBlock(el, text)
        };
    }

    private static FrameworkElement BuildFrame(DesignElement el, InvoicePrintModel? liveModel)
    {
        if (!string.IsNullOrWhiteSpace(el.StrokeDashArray))
        {
            var grid = new Grid();
            grid.Children.Add(new Rectangle
            {
                Stroke = BrushFrom(el.StrokeColor, Brushes.SteelBlue),
                StrokeThickness = Math.Max(1, el.StrokeThickness),
                Fill = BrushFrom(el.FillColor, Brushes.Transparent),
                RadiusX = el.CornerRadius,
                RadiusY = el.CornerRadius,
                StrokeDashArray = ParseDashArray(el.StrokeDashArray)
            });
            return grid;
        }

        var shape = new Border
        {
            Background = BrushFrom(el.FillColor, Brushes.Transparent),
            BorderBrush = BrushFrom(el.StrokeColor, Brushes.SteelBlue),
            BorderThickness = new Thickness(el.StrokeThickness),
            CornerRadius = new CornerRadius(el.CornerRadius),
            Padding = new Thickness(el.Padding)
        };
        if (!string.IsNullOrWhiteSpace(el.Text) && !PrintBrandingDesignBridge.IsBrandingBand(el))
        {
            var frameText = CreateTextBlock(el, ResolveText(el, liveModel));
            frameText.FontSize = Math.Max(10, el.FontSize);
            frameText.FontWeight = FontWeights.Bold;
            DesignTextLayout.Apply(frameText, DesignTextAlignment.Center, el.FlowDirection);
            shape.Child = frameText;
        }
        return shape;
    }

    private static FrameworkElement BuildTable(DesignElement el, IReadOnlyList<InvoiceDesignTableRow> rows)
    {
        var grid = new Grid { FlowDirection = FlowDirection.LeftToRight };
        var columns = DesignTextLayout.VisualColumns(el.Columns);

        foreach (var col in columns)
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(20, col.Width), GridUnitType.Star) });

        var rowCount = (el.ShowTableHeader ? 1 : 0) + rows.Count;
        for (var r = 0; r < rowCount; r++)
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var rowIndex = 0;
        if (el.ShowTableHeader)
        {
            for (var c = 0; c < columns.Count; c++)
            {
                var cell = MakeCell(columns[c].Header, el.HeaderBackground, el.HeaderForeground, el, true, c == columns.Count - 1);
                Grid.SetRow(cell, 0);
                Grid.SetColumn(cell, c);
                grid.Children.Add(cell);
            }
            rowIndex = 1;
        }

        for (var r = 0; r < rows.Count; r++)
        {
            var bg = r % 2 == 0 ? el.RowBackground : el.AlternatingRowBackground;
            for (var c = 0; c < columns.Count; c++)
            {
                var cell = MakeCell(InvoiceTableFields.CellText(columns[c].FieldKey, rows[r]), bg, el.CellForeground, el, false, c == columns.Count - 1);
                Grid.SetRow(cell, rowIndex + r);
                Grid.SetColumn(cell, c);
                grid.Children.Add(cell);
            }
        }

        return new Border
        {
            Background = BrushFrom(el.RowBackground, Brushes.White),
            BorderBrush = BrushFrom(el.TableBorderColor, Brushes.LightSteelBlue),
            BorderThickness = new Thickness(el.TableBorderThickness),
            Child = grid
        };
    }

    private static Border MakeCell(string text, string background, string foreground, DesignElement el, bool header, bool isLast) =>
        new()
        {
            Background = BrushFrom(background, Brushes.White),
            Padding = new Thickness(4, 3, 4, 3),
            BorderBrush = BrushFrom(el.TableBorderColor, Brushes.LightSteelBlue),
            BorderThickness = el.ShowVerticalGrid
                ? (isLast ? new Thickness(0, 0, 0, el.TableBorderThickness) : new Thickness(0, 0, el.TableBorderThickness, el.TableBorderThickness))
                : new Thickness(0, 0, 0, el.TableBorderThickness),
            Child = new TextBlock
            {
                Text = text,
                FontSize = header ? el.HeaderFontSize : el.CellFontSize,
                FontWeight = header ? FontWeights.Bold : FontWeights.Normal,
                Foreground = BrushFrom(foreground, Brushes.Black),
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap
            }
        };

    private static FrameworkElement BuildImage(DesignElement el)
    {
        if (!string.IsNullOrWhiteSpace(el.ImageData) && TryLoadImage(el.ImageData, out var bmp))
        {
            return new Image { Source = bmp, Stretch = Stretch.Uniform };
        }

        return BuildPlaceholderBox(el.Name);
    }

    private static FrameworkElement BuildBarcode(DesignElement el, InvoicePrintModel? liveModel)
    {
        var code = liveModel is null
            ? DummyInvoicePreviewData.Resolve(el.FieldKey, el.Text)
            : InvoiceDesignDataBinder.ResolveField(el.FieldKey ?? "SalesBarcode", el.Text, liveModel);

        try
        {
            var png = SalesInvoiceBarcodeVisual.CreatePng(code, 432, 100);
            if (png is { Length: > 0 })
            {
                using var ms = new MemoryStream(png);
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.StreamSource = ms;
                bmp.EndInit();
                bmp.Freeze();
                return new Image { Source = bmp, Stretch = Stretch.Uniform };
            }
        }
        catch
        {
            // Fall back to a text placeholder when barcode rendering is unavailable.
        }

        return BuildPlaceholderBox(code);
    }

    private static Border BuildPlaceholderBox(string text) => new()
    {
        Background = Brushes.White,
        BorderBrush = Brushes.Gray,
        BorderThickness = new Thickness(1),
        Child = new TextBlock
        {
            Text = text,
            FontSize = 10,
            TextAlignment = TextAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = Brushes.DimGray
        }
    };

    private static TextBlock CreateTextBlock(DesignElement el, string text)
    {
        var block = new TextBlock
        {
            Text = text,
            FontFamily = new FontFamily(string.IsNullOrWhiteSpace(el.FontFamily) ? "Cairo" : el.FontFamily),
            FontSize = el.FontSize,
            FontWeight = el.IsBold ? FontWeights.Bold : FontWeights.Normal,
            FontStyle = el.IsItalic ? FontStyles.Italic : FontStyles.Normal,
            Foreground = BrushFrom(el.Foreground, Brushes.Black),
            TextWrapping = el.Type == DesignElementType.MultilineText ? TextWrapping.Wrap : TextWrapping.NoWrap,
            VerticalAlignment = VerticalAlignment.Center
        };
        DesignTextLayout.Apply(block, el.TextAlignment, el.FlowDirection);
        return block;
    }

    private static string ResolveText(DesignElement el, InvoicePrintModel? liveModel) =>
        liveModel is null
            ? DummyInvoicePreviewData.Resolve(el.FieldKey, el.Text)
            : InvoiceDesignDataBinder.ResolveField(el.FieldKey, el.Text, liveModel);

    private static bool TryLoadImage(string data, out BitmapImage bmp)
    {
        bmp = new BitmapImage();
        try
        {
            var payload = data.Contains(',') ? data[(data.IndexOf(',') + 1)..] : data;
            var bytes = Convert.FromBase64String(payload);
            using var ms = new MemoryStream(bytes);
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.StreamSource = ms;
            bmp.EndInit();
            bmp.Freeze();
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static DoubleCollection ParseDashArray(string? value)
    {
        var dashes = new DoubleCollection();
        if (string.IsNullOrWhiteSpace(value))
            return dashes;
        foreach (var part in value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (double.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out var n))
                dashes.Add(n);
        }
        return dashes.Count == 0 ? [5, 3] : dashes;
    }

    private static Brush BrushFrom(string? hex, Brush fallback)
    {
        if (string.IsNullOrWhiteSpace(hex) || hex.Equals("Transparent", StringComparison.OrdinalIgnoreCase))
            return Brushes.Transparent;
        try
        {
            return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)!);
        }
        catch
        {
            return fallback;
        }
    }
}
