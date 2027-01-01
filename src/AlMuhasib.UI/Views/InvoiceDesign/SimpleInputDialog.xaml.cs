using System.Windows;

namespace AlMuhasib.UI.Views.InvoiceDesign;

public partial class SimpleInputDialog : Window
{
    public string? ResultText { get; private set; }

    public SimpleInputDialog(string title, string initial)
    {
        InitializeComponent();
        Title = title;
        TitleText.Text = title;
        HintText.Text = title.Contains("إعادة تسمية", StringComparison.Ordinal)
            ? "عدّل اسم القالب ثم اضغط موافق لحفظ الاسم الجديد."
            : title.Contains("نسخ", StringComparison.Ordinal)
                ? "أدخل اسماً للنسخة الجديدة ثم اضغط موافق."
                : "أدخل اسماً واضحاً للقالب ثم اضغط موافق للمتابعة.";
        InputBox.Text = initial;
        Loaded += (_, _) =>
        {
            InputBox.Focus();
            InputBox.SelectAll();
        };
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(InputBox.Text))
        {
            MessageBox.Show("الرجاء إدخال قيمة.", "تنبيه", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        ResultText = InputBox.Text.Trim();
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
