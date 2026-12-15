using AlMuhasib.Core.Models.Chat;

namespace AlMuhasib.Core.Interfaces.Services;

public interface IInternalChatService
{
    Task<bool> IsSchemaReadyAsync(CancellationToken cancellationToken = default);
    Task<long> GetRevisionAsync(CancellationToken cancellationToken = default);
    Task<int> GetMaxMessageIdAsync(CancellationToken cancellationToken = default);
    Task<int> GetUnreadCountAsync(CancellationToken cancellationToken = default);
    Task<ChatSyncPacket> SyncAsync(int afterMessageId, CancellationToken cancellationToken = default);
    Task TouchPresenceAsync(CancellationToken cancellationToken = default);
    Task MarkOfflineAsync(CancellationToken cancellationToken = default);
    Task SetTypingAsync(int? conversationId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<string>> GetTypingNamesAsync(int conversationId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ChatUserDto>> GetUsersAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ChatConversationDto>> GetConversationsAsync(string? search, CancellationToken cancellationToken = default);
    Task<ChatConversationDto> OpenDirectAsync(int otherUserId, CancellationToken cancellationToken = default);
    Task<ChatConversationDto> CreateGroupAsync(string title, IReadOnlyList<int> memberUserIds, CancellationToken cancellationToken = default);
    Task AddMembersAsync(int conversationId, IReadOnlyList<int> memberUserIds, CancellationToken cancellationToken = default);
    Task LeaveGroupAsync(int conversationId, CancellationToken cancellationToken = default);
    Task SetPinnedAsync(int conversationId, bool pinned, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ChatMessageDto>> GetMessagesAsync(int conversationId, string? search, CancellationToken cancellationToken = default);
    Task<ChatMessageDto> SendTextAsync(int conversationId, string body, string clientMessageId, CancellationToken cancellationToken = default);
    Task<ChatMessageDto> SendFileAsync(int conversationId, string fileName, byte[] content, string? caption, string clientMessageId, CancellationToken cancellationToken = default);
    Task MarkReadAsync(int conversationId, int upToMessageId, CancellationToken cancellationToken = default);
    Task<(string FileName, byte[] Content, bool IsImage)> GetAttachmentAsync(int attachmentId, CancellationToken cancellationToken = default);
}

/// <summary>
/// Push when SQL Server query notifications are available, otherwise a single-row revision watch.
/// SignalR is not used: clients already share the accounting database and there is no always-on app server.
/// </summary>
public interface IInternalChatRealtime : IDisposable
{
    event EventHandler<long>? RevisionChanged;
    bool IsPushEnabled { get; }
    void Start();
    void Stop();
}
