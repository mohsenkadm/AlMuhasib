using System.Windows;
using AlMuhasib.Core.Enums;
using AlMuhasib.Core.Models.Chat;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AlMuhasib.UI.Models;

public partial class ChatConversationItem : ObservableObject
{
    public int Id { get; init; }

    [ObservableProperty] private bool _isGroup;
    [ObservableProperty] private string _title = string.Empty;
    [ObservableProperty] private string _lastPreview = string.Empty;
    [ObservableProperty] private string _timeText = string.Empty;
    [ObservableProperty] private DateTime _lastMessageAtUtc;
    [ObservableProperty] private int _unreadCount;
    [ObservableProperty] private bool _isPinned;
    [ObservableProperty] private bool _isOnline;
    [ObservableProperty] private DateTime? _lastSeenAtUtc;
    [ObservableProperty] private int _memberCount;
    [ObservableProperty] private int? _otherUserId;
    [ObservableProperty] private bool _isActive;
    [ObservableProperty] private string _initials = "•";
    [ObservableProperty] private string _avatarColor = "#1565C0";

    public IReadOnlyList<int> MemberUserIds { get; private set; } = [];
    public bool HasUnread => UnreadCount > 0;
    public string UnreadText => UnreadCount > 99 ? "99+" : UnreadCount.ToString();
    public string PresenceText { get; private set; } = "غير متصل";

    partial void OnUnreadCountChanged(int value)
    {
        OnPropertyChanged(nameof(HasUnread));
        OnPropertyChanged(nameof(UnreadText));
    }

    public void CopyFrom(ChatConversationDto dto)
    {
        IsGroup = dto.IsGroup;
        Title = dto.Title;
        LastPreview = string.IsNullOrWhiteSpace(dto.LastPreview) ? "لا توجد رسائل بعد" : dto.LastPreview;
        LastMessageAtUtc = dto.LastMessageAtUtc;
        TimeText = ChatTimeText.Format(dto.LastMessageAtUtc);
        UnreadCount = dto.UnreadCount;
        IsPinned = dto.IsPinned;
        IsOnline = dto.IsOnline;
        LastSeenAtUtc = dto.LastSeenAtUtc;
        MemberCount = dto.MemberCount;
        OtherUserId = dto.OtherUserId;
        MemberUserIds = dto.MemberUserIds;
        Initials = InitialsOf(dto.Title);
        AvatarColor = ChatPalette.For(dto.Title);
        RefreshPresence();
    }

    private void RefreshPresence()
    {
        PresenceText = IsGroup
            ? $"{Math.Max(MemberCount, 1)} أعضاء"
            : IsOnline
                ? "متصل الآن"
                : LastSeenAtUtc is DateTime seen
                    ? "آخر ظهور " + ChatTimeText.Format(seen)
                    : "غير متصل";
        OnPropertyChanged(nameof(PresenceText));
    }

    public static ChatConversationItem From(ChatConversationDto dto)
    {
        var item = new ChatConversationItem { Id = dto.Id };
        item.CopyFrom(dto);
        return item;
    }

    private static string InitialsOf(string title)
    {
        var parts = title.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
            return "•";
        if (parts.Length == 1)
            return parts[0][..1];
        return string.Concat(parts[0][..1], parts[1][..1]);
    }
}

public partial class ChatMessageItem : ObservableObject
{
    public int Id { get; init; }

    [ObservableProperty] private string _body = string.Empty;
    [ObservableProperty] private string _senderName = string.Empty;
    [ObservableProperty] private bool _isMine;
    [ObservableProperty] private bool _isSystem;
    [ObservableProperty] private bool _showSenderName;
    [ObservableProperty] private string _timeText = string.Empty;
    [ObservableProperty] private ChatDeliveryState _delivery;
    [ObservableProperty] private int? _attachmentId;
    [ObservableProperty] private string? _fileName;
    [ObservableProperty] private bool _isImage;
    [ObservableProperty] private string _fileSizeText = string.Empty;
    [ObservableProperty] private bool _shouldAnimate;
    [ObservableProperty] private object? _image;

    public bool HasBody => !string.IsNullOrWhiteSpace(Body);
    public bool HasFile => AttachmentId is not null && !IsImage;
    public bool ShowImage => IsImage && AttachmentId is not null;
    public bool ShowDelivery => IsMine && !IsSystem;
    public bool IsRead => Delivery == ChatDeliveryState.Read;
    public string DeliveryGlyph => Delivery == ChatDeliveryState.Sent ? "✓" : "✓✓";
    public HorizontalAlignment BubbleAlignment =>
        IsSystem ? HorizontalAlignment.Center : IsMine ? HorizontalAlignment.Left : HorizontalAlignment.Right;

    partial void OnBodyChanged(string value) => OnPropertyChanged(nameof(HasBody));
    partial void OnIsImageChanged(bool value)
    {
        OnPropertyChanged(nameof(HasFile));
        OnPropertyChanged(nameof(ShowImage));
    }
    partial void OnAttachmentIdChanged(int? value)
    {
        OnPropertyChanged(nameof(HasFile));
        OnPropertyChanged(nameof(ShowImage));
    }
    partial void OnDeliveryChanged(ChatDeliveryState value)
    {
        OnPropertyChanged(nameof(IsRead));
        OnPropertyChanged(nameof(DeliveryGlyph));
        OnPropertyChanged(nameof(ShowDelivery));
    }
    partial void OnIsMineChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowDelivery));
        OnPropertyChanged(nameof(BubbleAlignment));
    }
    partial void OnIsSystemChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowDelivery));
        OnPropertyChanged(nameof(BubbleAlignment));
    }

    public void Apply(ChatMessageDto dto, bool isGroup)
    {
        Body = dto.Body;
        SenderName = dto.SenderName;
        IsMine = dto.IsMine;
        IsSystem = dto.IsSystem;
        ShowSenderName = isGroup && !dto.IsMine && !dto.IsSystem;
        TimeText = ChatTimeText.Format(dto.SentAtUtc);
        Delivery = dto.Delivery;
        AttachmentId = dto.AttachmentId;
        FileName = dto.FileName;
        IsImage = dto.IsImage;
        FileSizeText = dto.FileSize is long size ? ChatTimeText.FormatSize(size) : string.Empty;
    }

    public static ChatMessageItem From(ChatMessageDto dto, bool isGroup)
    {
        var item = new ChatMessageItem { Id = dto.Id };
        item.Apply(dto, isGroup);
        return item;
    }
}

public partial class ChatUserItem : ObservableObject
{
    public int Id { get; init; }
    public string FullName { get; init; } = string.Empty;
    public string Username { get; init; } = string.Empty;
    public string RoleLabel { get; init; } = string.Empty;
    public bool IsOnline { get; init; }
    public string Initials { get; init; } = "•";
    public string StatusText { get; init; } = string.Empty;
    public string AvatarColor { get; init; } = "#1565C0";

    [ObservableProperty] private bool _isSelected;

    public static ChatUserItem From(ChatUserDto dto) => new()
    {
        Id = dto.Id,
        FullName = dto.FullName,
        Username = dto.Username,
        RoleLabel = dto.RoleLabel,
        IsOnline = dto.IsOnline,
        Initials = string.IsNullOrWhiteSpace(dto.FullName) ? "•" : dto.FullName.Trim()[..1],
        AvatarColor = ChatPalette.For(string.IsNullOrWhiteSpace(dto.FullName) ? dto.Username : dto.FullName),
        StatusText = dto.IsOnline
            ? "متصل"
            : dto.LastSeenAtUtc is DateTime seen ? "آخر ظهور " + ChatTimeText.Format(seen) : "غير متصل"
    };
}

public static class ChatPalette
{
    private static readonly string[] Colors =
        ["#1565C0", "#00897B", "#6A1B9A", "#EF6C00", "#3949AB", "#00838F", "#C2185B", "#2E7D32"];

    public static string For(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return Colors[0];
        var hash = 0;
        foreach (var ch in text)
            hash = unchecked(hash * 31 + ch);
        return Colors[(hash & 0x7fffffff) % Colors.Length];
    }
}

public static class ChatTimeText
{
    public static string Format(DateTime utc)
    {
        var local = DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToLocalTime();
        var today = DateTime.Now.Date;
        if (local.Date == today)
            return local.ToString("HH:mm");
        if (local.Date == today.AddDays(-1))
            return "أمس " + local.ToString("HH:mm");
        return local.ToString("dd/MM HH:mm");
    }

    public static string FormatSize(long bytes)
    {
        if (bytes < 1024)
            return $"{bytes} بايت";
        if (bytes < 1024 * 1024)
            return $"{bytes / 1024d:0.#} ك.ب";
        return $"{bytes / 1024d / 1024d:0.#} م.ب";
    }
}
