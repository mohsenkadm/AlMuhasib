using AlMuhasib.Core.Enums;

namespace AlMuhasib.Core.Models.Chat;

public sealed class ChatUserDto
{
    public int Id { get; init; }
    public string FullName { get; init; } = string.Empty;
    public string Username { get; init; } = string.Empty;
    public string RoleLabel { get; init; } = string.Empty;
    public bool IsOnline { get; init; }
    public DateTime? LastSeenAtUtc { get; init; }
}

public sealed class ChatConversationDto
{
    public int Id { get; init; }
    public bool IsGroup { get; init; }
    public string Title { get; init; } = string.Empty;
    public string LastPreview { get; init; } = string.Empty;
    public DateTime LastMessageAtUtc { get; init; }
    public int UnreadCount { get; init; }
    public bool IsPinned { get; init; }
    public bool IsOnline { get; init; }
    public DateTime? LastSeenAtUtc { get; init; }
    public int MemberCount { get; init; }
    public int? OtherUserId { get; init; }
    public IReadOnlyList<int> MemberUserIds { get; init; } = [];
}

public sealed class ChatMessageDto
{
    public int Id { get; init; }
    public int ConversationId { get; init; }
    public int SenderUserId { get; init; }
    public string SenderName { get; init; } = string.Empty;
    public bool IsMine { get; init; }
    public bool IsSystem { get; init; }
    public string Body { get; init; } = string.Empty;
    public DateTime SentAtUtc { get; init; }
    public ChatDeliveryState Delivery { get; init; }
    public int? AttachmentId { get; init; }
    public string? FileName { get; init; }
    public bool IsImage { get; init; }
    public long? FileSize { get; init; }
}

public sealed class ChatNoticeDto
{
    public int ConversationId { get; init; }
    public int MessageId { get; init; }
    public string Title { get; init; } = string.Empty;
    public string SenderName { get; init; } = string.Empty;
    public string Preview { get; init; } = string.Empty;
}

public sealed class ChatSyncPacket
{
    public long Revision { get; init; }
    public int UnreadCount { get; init; }
    public int MaxMessageId { get; init; }
    public IReadOnlyList<ChatNoticeDto> Notices { get; init; } = [];
}
