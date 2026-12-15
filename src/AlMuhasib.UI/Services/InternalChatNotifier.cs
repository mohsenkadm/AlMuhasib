using System.Windows;
using System.Windows.Threading;
using AlMuhasib.Core.Interfaces.Services;
using AlMuhasib.Core.Models.Chat;
using AlMuhasib.UI.ViewModels;

namespace AlMuhasib.UI.Services;

/// <summary>
/// يحدّث شارة الرسائل غير المقروءة ويعرض معاينة عند وصول رسالة، من أي شاشة.
/// </summary>
public sealed class InternalChatNotifier : IDisposable
{
    private readonly IServiceProvider _services;
    private readonly IInternalChatService? _chat;
    private readonly IInternalChatRealtime? _realtime;
    private readonly ISoundService _sound;
    private int _seenMessageId;
    private int _started;

    public InternalChatNotifier(IServiceProvider services, ISoundService sound)
    {
        _services = services;
        _chat = services.GetService(typeof(IInternalChatService)) as IInternalChatService;
        _realtime = services.GetService(typeof(IInternalChatRealtime)) as IInternalChatRealtime;
        _sound = sound;
    }

    public void Start()
    {
        if (_chat is null || _realtime is null)
            return;
        if (Interlocked.Exchange(ref _started, 1) == 1)
            return;

        _realtime.RevisionChanged += OnRevision;
        _realtime.Start();
        _ = PrimeAsync();
    }

    public void Stop()
    {
        if (Interlocked.Exchange(ref _started, 0) == 0)
            return;
        if (_realtime is not null)
            _realtime.RevisionChanged -= OnRevision;
        _realtime?.Stop();
        _ = _chat?.MarkOfflineAsync();
    }

    public void Dispose() => Stop();

    private async Task PrimeAsync()
    {
        if (_chat is null)
            return;
        try
        {
            _seenMessageId = await _chat.GetMaxMessageIdAsync();
            var unread = await _chat.GetUnreadCountAsync();
            Publish(unread, null, silent: true);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[Chat] Prime failed: {ex.Message}");
        }
    }

    private void OnRevision(object? sender, long revision)
    {
        _ = Application.Current?.Dispatcher.InvokeAsync(HandleRevisionAsync);
    }

    private async Task HandleRevisionAsync()
    {
        if (_chat is null || _started == 0)
            return;
        try
        {
            var packet = await _chat.SyncAsync(_seenMessageId);
            _seenMessageId = Math.Max(_seenMessageId, packet.MaxMessageId);
            var fresh = packet.Notices.Where(n => n.MessageId > 0).ToList();
            Publish(packet.UnreadCount, fresh, silent: fresh.Count == 0);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[Chat] Sync failed: {ex.Message}");
        }
    }

    private void Publish(int unread, IReadOnlyList<ChatNoticeDto>? notices, bool silent)
    {
        var main = _services.GetService(typeof(MainWindowViewModel)) as MainWindowViewModel;
        if (main is null)
            return;

        var latest = notices is { Count: > 0 } ? notices[^1] : null;
        var active = main.CurrentViewModel as InternalChatViewModel;
        var lookingAtIt = latest is not null
                          && active?.SelectedConversation?.Id == latest.ConversationId;
        if (!silent && latest is not null && !lookingAtIt)
        {
            _sound.Play(SoundEffect.Notification);
            var preview = notices!.Count == 1
                ? latest.Preview
                : $"{notices.Count} رسائل جديدة — {latest.Preview}";
            main.ShowIncomingChat(unread, latest.Title, latest.SenderName, preview, latest.ConversationId);
            return;
        }

        main.SetUnreadChatCount(unread);
    }
}
