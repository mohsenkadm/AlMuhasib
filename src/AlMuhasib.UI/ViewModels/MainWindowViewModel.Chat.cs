using AlMuhasib.UI.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MaterialDesignThemes.Wpf;
using Microsoft.Extensions.DependencyInjection;

namespace AlMuhasib.UI.ViewModels;

public partial class MainWindowViewModel
{
    private CancellationTokenSource? _chatToastCts;

    [ObservableProperty] private bool _isInternalChatEnabled;
    [ObservableProperty] private int _unreadChatCount;
    [ObservableProperty] private bool _isChatToastOpen;
    [ObservableProperty] private string _chatToastTitle = string.Empty;
    [ObservableProperty] private string _chatToastSender = string.Empty;
    [ObservableProperty] private string _chatToastPreview = string.Empty;
    [ObservableProperty] private int _chatToastConversationId;

    public string UnreadChatBadgeText => UnreadChatCount > 9 ? "9+" : UnreadChatCount.ToString();

    partial void OnUnreadChatCountChanged(int value) =>
        OnPropertyChanged(nameof(UnreadChatBadgeText));

    public void SetUnreadChatCount(int count) => UnreadChatCount = Math.Max(0, count);

    public void ShowIncomingChat(int unread, string title, string sender, string preview, int conversationId)
    {
        SetUnreadChatCount(unread);
        ChatToastTitle = title;
        ChatToastSender = sender;
        ChatToastPreview = preview;
        ChatToastConversationId = conversationId;
        IsChatToastOpen = true;
        _chatToastCts?.Cancel();
        _chatToastCts = new CancellationTokenSource();
        var token = _chatToastCts.Token;
        _ = HideChatToastLaterAsync(token);
    }

    private async Task HideChatToastLaterAsync(CancellationToken token)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(6), token);
            IsChatToastOpen = false;
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void RefreshInternalChatAvailability()
    {
        var available = _serviceProvider.GetService(typeof(AlMuhasib.Core.Interfaces.Services.IInternalChatService)) is not null
                        && _currentUserService.CanView(ScreenPermissionRegistry.InternalChat);
        IsInternalChatEnabled = available;
        var notifier = _serviceProvider.GetService<InternalChatNotifier>();
        if (available)
            notifier?.Start();
        else
        {
            notifier?.Stop();
            IsChatToastOpen = false;
            UnreadChatCount = 0;
        }
    }

    [RelayCommand]
    private Task OpenInternalChatAsync() => OpenChatCoreAsync(null);

    [RelayCommand]
    private Task OpenChatToastAsync()
    {
        var id = ChatToastConversationId;
        IsChatToastOpen = false;
        return OpenChatCoreAsync(id);
    }

    [RelayCommand]
    private void DismissChatToast() => IsChatToastOpen = false;

    private async Task OpenChatCoreAsync(int? conversationId)
    {
        if (!IsInternalChatEnabled)
            return;

        var existing = FindSessionTab(t => t.ViewModelType == typeof(InternalChatViewModel));
        if (conversationId is int pending)
            InternalChatNavigation.PendingConversationId = pending;

        await OpenTabAsync(
            typeof(InternalChatViewModel),
            "المحادثات",
            PackIconKind.MessageText,
            activateIfExists: true,
            permissionScreenName: ScreenPermissionRegistry.InternalChat);

        if (existing is not null && conversationId is int id
            && existing.ViewModel is InternalChatViewModel chat)
        {
            InternalChatNavigation.PendingConversationId = null;
            await chat.FocusConversationAsync(id);
        }
    }
}
