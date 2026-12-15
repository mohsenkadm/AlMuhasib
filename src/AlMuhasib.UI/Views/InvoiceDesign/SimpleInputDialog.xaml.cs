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
