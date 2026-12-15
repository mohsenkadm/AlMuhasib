using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Web.WebView2.Core;

namespace AlMuhasib.UI.Views;

public partial class DocumentPreviewWindow : Window
{
    private readonly string _path;
    private readonly bool _isPdf;
    private readonly bool _autoPrint;
    private bool _printed;

    public DocumentPreviewWindow(string path, bool isPdf, string title, bool autoPrint)
    {
        _path = path;
        _isPdf = isPdf;
        _autoPrint = autoPrint;
        InitializeComponent();
        Title = string.IsNullOrWhiteSpace(title) ? "معاينة المستند" : title;
        HeaderText.Text = Title;
        Loaded += OnLoaded;
    }

    public static void Show(Window? owner, string path, bool isPdf, string title, bool autoPrint)
    {
        var window = new DocumentPreviewWindow(path, isPdf, title, autoPrint)
        {
            Owner = owner ?? Application.Current.MainWindow
        };
        window.Show();
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_isPdf)
        {
            ImageHost.Visibility = Visibility.Collapsed;
            PdfHost.Visibility = Visibility.Visible;
            await LoadPdfAsync();
            return;
        }

        PdfHost.Visibility = Visibility.Collapsed;
        ImageHost.Visibility = Visibility.Visible;
        PreviewImage.Source = LoadImage(_path);
        if (_autoPrint)
            PrintImage();
    }

    private async Task LoadPdfAsync()
    {
        try
        {
            await PdfView.EnsureCoreWebView2Async();
            var folder = Path.GetDirectoryName(_path) ?? Path.GetTempPath();
            var name = Path.GetFileName(_path);
            PdfView.CoreWebView2.SetVirtualHostNameToFolderMapping(
                "almuhasib.archive",
                folder,
                CoreWebView2HostResourceAccessKind.Allow);
            PdfView.CoreWebView2.NavigationCompleted += (_, _) =>
            {
                if (_autoPrint && !_printed)
                {
                    _printed = true;
                    PdfView.CoreWebView2.ShowPrintUI(CoreWebView2PrintDialogKind.Browser);
                }
            };
            PdfView.CoreWebView2.Navigate($"https://almuhasib.archive/{Uri.EscapeDataString(name)}");
        }
        catch (Exception ex)
        {
            Controls.BeautifulMessageDialog.ShowError($"تعذرت معاينة ملف PDF داخل النظام: {ex.Message}");
        }
    }

    private void Print_Click(object sender, RoutedEventArgs e)
    {
        if (_isPdf)
        {
            if (PdfView.CoreWebView2 is not null)
                PdfView.CoreWebView2.ShowPrintUI(CoreWebView2PrintDialogKind.Browser);
            return;
        }

        PrintImage();
    }

    private void PrintImage()
    {
        if (PreviewImage.Source is not ImageSource source)
            return;

        var dialog = new PrintDialog();
        if (dialog.ShowDialog() != true)
            return;

        var image = new Image
        {
            Source = source,
            Width = dialog.PrintableAreaWidth,
            Height = dialog.PrintableAreaHeight,
            Stretch = Stretch.Uniform
        };
        image.Measure(new Size(dialog.PrintableAreaWidth, dialog.PrintableAreaHeight));
        image.Arrange(new Rect(new Size(dialog.PrintableAreaWidth, dialog.PrintableAreaHeight)));
        dialog.PrintVisual(image, HeaderText.Text);
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private static BitmapImage? LoadImage(string path)
    {
        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.UriSource = new Uri(path);
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch
        {
            return null;
        }
    }
}
