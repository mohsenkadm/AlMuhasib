using AlMuhasib.UI.ViewModels;
using MaterialDesignThemes.Wpf;
using Microsoft.Extensions.DependencyInjection;

namespace AlMuhasib.UI.Services;

/// <summary>يمرّر الزبون المحدد إلى شاشة المتابعات بعد فتح التبويب.</summary>
public static class CustomerFollowUpNavigation
{
    public static int? PendingCustomerId { get; set; }
    public static bool OpenComposer { get; set; }

    public static bool HasPending => PendingCustomerId is not null || OpenComposer;

    public static (int? CustomerId, bool OpenComposer) Take()
    {
        var request = (PendingCustomerId, OpenComposer);
        PendingCustomerId = null;
        OpenComposer = false;
        return request;
    }

    public static async Task OpenAsync(IServiceProvider services, int? customerId, bool openComposer)
    {
        if (services.GetService(typeof(MainWindowViewModel)) is not MainWindowViewModel main)
            return;

        PendingCustomerId = customerId;
        OpenComposer = openComposer && customerId is not null;
        await main.OpenTabAsync(
            typeof(CustomerFollowUpsViewModel),
            "متابعات الزبائن",
            PackIconKind.BellRingOutline);

        if (main.CurrentViewModel is CustomerFollowUpsViewModel followUps)
            await followUps.ApplyExternalNavigationAsync();
        else
            Take();
    }
}

/// <summary>يمرّر الزبون إلى كشف الحساب دون تنفيذ حركة مالية.</summary>
public static class CustomerStatementNavigation
{
    public static int? PendingCustomerId { get; set; }

    public static int? Take()
    {
        var id = PendingCustomerId;
        PendingCustomerId = null;
        return id;
    }
}
