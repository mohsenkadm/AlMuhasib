using System.Windows;
using AlMuhasib.Core.Documents;
using AlMuhasib.UI.Controls;
using AlMuhasib.UI.ViewModels;
using AlMuhasib.UI.Views;
using Microsoft.Extensions.DependencyInjection;

namespace AlMuhasib.UI.Services;

public static class DocumentArchiveLauncher
{
    public static void Show(DocumentArchiveQuery query, string? scopeTitle = null)
    {
        try
        {
            var app = (App)Application.Current;
            var scope = app.Services.CreateScope();
            var shown = false;
            try
            {
                var viewModel = scope.ServiceProvider.GetRequiredService<DocumentArchiveViewModel>();
                viewModel.Configure(query, scopeTitle);
                var owner = Application.Current.MainWindow;
                var window = new DocumentArchiveWindow(viewModel)
                {
                    Title = string.IsNullOrWhiteSpace(scopeTitle) ? "أرشيف المستندات" : scopeTitle,
                    WindowStartupLocation = WindowStartupLocation.CenterScreen,
                    ShowActivated = true
                };
                if (owner is { IsLoaded: true })
                    window.Owner = owner;

                window.Closed += (_, _) => scope.Dispose();
                window.Show();
                shown = true;
                if (window.WindowState == WindowState.Minimized)
                    window.WindowState = WindowState.Normal;
                window.Activate();
                window.Focus();
            }
            catch
            {
                if (!shown)
                    scope.Dispose();
                throw;
            }
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError(
                "تعذر فتح أرشيف المستندات.\n\n" + (ex.InnerException?.Message ?? ex.Message));
        }
    }
}
