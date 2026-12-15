using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using AlMuhasib.UI.Controls;
using AlMuhasib.UI.Models.InvoiceDesign;
using AlMuhasib.UI.Services.InvoiceDesign;
using Microsoft.Win32;

namespace AlMuhasib.UI.Views.InvoiceDesign;

public partial class DesignPreviewWindow : Window
{
    private readonly InvoiceDesignTemplate _template;
    private readonly InvoiceDesignExportService _exportService;
    private readonly Canvas _page;

    public DesignPreviewWindow(InvoiceDesignTemplate template, InvoiceDesignExportService exportService)
    {
        InitializeComponent();
        _template = template;
        _exportService = exportService;

        _page = new Canvas
        {
            Width = template.Page.GetWidth(),
            Height = template.Page.GetHeight(),
            Background = ParseBrush(template.Page.PageBackground, Brushes.White)
        };

        foreach (var el in template.Elements.OrderBy(e => e.ZIndex))
            _page.Children.Add(CreateVisual(el));

        PreviewHost.Width = _page.Width;
        PreviewHost.Height = _page.Height;
        PreviewContent.Content = _page;
    }

    private static UIElement CreateVisual(DesignElement el)
    {
        FrameworkElement content = el.Type switch
        {
            DesignElementType.ItemsTable => BuildTable(el),
            DesignElementType.Line or DesignElementType.Separator => new Border
            {
                Background = ParseBrush(el.Type == DesignElementType.Line ? el.StrokeColor : el.FillColor, Brushes.Gray)
            },
            DesignElementType.Rectangle or DesignElementType.Frame => new Border
            {
                Background = ParseBrush(el.FillColor, Brushes.Transparent),
                BorderBrush = ParseBrush(el.StrokeColor, Brushes.SteelBlue),
                BorderThickness = new Thickness(el.StrokeThickness),
                CornerRadius = new CornerRadius(el.CornerRadius)
            },
            DesignElementType.Ellipse => new Ellipse
            {
                Fill = ParseBrush(el.FillColor, Brushes.Transparent),
                Stroke = ParseBrush(el.StrokeColor, Brushes.SteelBlue),
                StrokeThickness = el.StrokeThickness
            },
            DesignElementType.Image => BuildImage(el),
            DesignElementType.QrCode or DesignElementType.Barcode => new Border
            {
                Background = Brushes.White,
                BorderBrush = Brushes.Gray,
                BorderThickness = new Thickness(1),
                Child = new TextBlock
                {
                    Text = el.Type == DesignElementType.QrCode ? $"QR\n{el.Text}" : $"||||| {el.Text}",
                    TextAlignment = TextAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    FontSize = 10,
                    Foreground = Brushes.DimGray
                }
            },
            _ => new Border
            {
                Background = ParseBrush(el.Background, Brushes.Transparent),
                BorderBrush = ParseBrush(el.BorderColor, Brushes.Transparent),
                BorderThickness = new Thickness(el.BorderThickness),
                CornerRadius = new CornerRadius(el.CornerRadius),
                Padding = new Thickness(el.Padding),
                Child = new TextBlock
                {
                    Text = DummyInvoicePreviewData.Resolve(el.FieldKey, el.Text),
                    FontFamily = new FontFamily(el.FontFamily),
                    FontSize = el.FontSize,
                    FontWeight = el.IsBold ? FontWeights.Bold : FontWeights.Normal,
                    FontStyle = el.IsItalic ? FontStyles.Italic : FontStyles.Normal,
                    Foreground = ParseBrush(el.Foreground, Brushes.Black),
                    TextAlignment = el.TextAlignment switch
                    {
                        DesignTextAlignment.Center => TextAlignment.Center,
                        DesignTextAlignment.Left => TextAlignment.Left,
                        _ => TextAlignment.Right
                    },
                    VerticalAlignment = VerticalAlignment.Center,
                    TextWrapping = el.Type == DesignElementType.MultilineText ? TextWrapping.Wrap : TextWrapping.NoWrap,
                    FlowDirection = el.FlowDirection == DesignFlowDirection.LeftToRight
                        ? FlowDirection.LeftToRight
                        : FlowDirection.RightToLeft
                }
            }
        };

        content.Width = el.Width;
        content.Height = el.Height;
        content.Opacity = el.Opacity;
        Canvas.SetLeft(content, el.X);
        Canvas.SetTop(content, el.Y);
        return content;
    }

    private static FrameworkElement BuildTable(DesignElement el)
    {
        var grid = new Grid();
        var columns = el.Columns.Where(c => c.IsVisible).ToList();
        if (columns.Count == 0)
            columns = DesignElementFactory.CreateDefaultColumns();

        foreach (var col in columns)
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(20, col.Width), GridUnitType.Star) });

        var rows = DummyInvoicePreviewData.Lines;
        var totalRows = (el.ShowTableHeader ? 1 : 0) + rows.Count;
        for (var i = 0; i < totalRows; i++)
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var rowIndex = 0;
        if (el.ShowTableHeader)
        {
            for (var c = 0; c < columns.Count; c++)
            {
                var cell = new Border
                {
                    Background = ParseBrush(el.HeaderBackground, Brushes.SteelBlue),
                    Padding = new Thickness(4),
                    Child = new TextBlock
                    {
                        Text = columns[c].Header,
                        FontWeight = FontWeights.Bold,
                        FontSize = el.HeaderFontSize,
                        Foreground = ParseBrush(el.HeaderForeground, Brushes.White),
                        TextAlignment = TextAlignment.Center
                    }
                };
                Grid.SetRow(cell, 0);
                Grid.SetColumn(cell, c);
                grid.Children.Add(cell);
            }
            rowIndex = 1;
        }

        for (var r = 0; r < rows.Count; r++)
        {
            var line = rows[r];
            var bg = r % 2 == 0
                ? ParseBrush(el.RowBackground, Brushes.White)
                : ParseBrush(el.AlternatingRowBackground, new SolidColorBrush(Color.FromRgb(0xE3, 0xF2, 0xFD)));
            for (var c = 0; c < columns.Count; c++)
            {
                var text = columns[c].FieldKey switch
                {
                    "Description" => line.Description,
                    "Unit" => line.Unit,
                    "Quantity" => line.Quantity,
                    "Price" => line.Price,
                    "Discount" => line.Discount,
                    "LineTotal" => line.LineTotal,
                    _ => "—"
                };
                var cell = new Border
                {
                    Background = bg,
                    Padding = new Thickness(3),
                    Child = new TextBlock
                    {
                        Text = text,
                        FontSize = el.CellFontSize,
                        TextAlignment = TextAlignment.Center
                    }
                };
                Grid.SetRow(cell, rowIndex + r);
                Grid.SetColumn(cell, c);
                grid.Children.Add(cell);
            }
        }

        return new Border
        {
            BorderBrush = ParseBrush(el.TableBorderColor, Brushes.LightSteelBlue),
            BorderThickness = new Thickness(el.TableBorderThickness),
            Child = grid
        };
    }

    private static FrameworkElement BuildImage(DesignElement el)
    {
        if (!string.IsNullOrWhiteSpace(el.ImageData))
        {
            try
            {
                var payload = el.ImageData.Contains(',') ? el.ImageData[(el.ImageData.IndexOf(',') + 1)..] : el.ImageData;
                var bytes = Convert.FromBase64String(payload);
                var bmp = new BitmapImage();
                using var ms = new MemoryStream(bytes);
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.StreamSource = ms;
                bmp.EndInit();
                bmp.Freeze();
                return new Image { Source = bmp, Stretch = Stretch.Uniform };
            }
            catch { /* fallthrough */ }
        }

        return new Border
        {
            Background = Brushes.WhiteSmoke,
            BorderBrush = Brushes.Silver,
            BorderThickness = new Thickness(1),
            Child = new TextBlock
            {
                Text = el.Name,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = Brushes.Gray
            }
        };
    }

    private static Brush ParseBrush(string? hex, Brush fallback)
    {
        if (string.IsNullOrWhiteSpace(hex) || hex.Equals("Transparent", StringComparison.OrdinalIgnoreCase))
            return Brushes.Transparent;
        try { return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)!); }
        catch { return fallback; }
    }

    private void ExportPdf_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog { Filter = "PDF|*.pdf", FileName = $"{_template.Name}.pdf" };
        if (dlg.ShowDialog() != true) return;
        try
        {
            _exportService.SavePdf(_template, dlg.FileName, true);
            BeautifulMessageDialog.ShowSuccess("تم تصدير PDF التجريبي.");
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError(ex.Message);
        }
    }

    private void Print_Click(object sender, RoutedEventArgs e)
    {
        _page.Measure(new Size(_page.Width, _page.Height));
        _page.Arrange(new Rect(0, 0, _page.Width, _page.Height));
        _exportService.TryPrint(_page, $"معاينة - {_template.Name}");
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
