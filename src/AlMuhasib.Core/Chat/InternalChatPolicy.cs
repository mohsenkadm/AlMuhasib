using AlMuhasib.Core.Enums;

namespace AlMuhasib.Core.Chat;

/// <summary>
/// Pure rules for internal chat: access key, attachment safety, previews, and delivery ticks.
/// </summary>
public static class InternalChatPolicy
{
    public const string ScreenName = "InternalChat";
    public const int MaxBodyLength = 4000;
    public const int MaxTitleLength = 80;
    public const int MaxAttachmentBytes = 20 * 1024 * 1024;
    public const int MaxGroupMembers = 50;
    public const int PresenceOnlineSeconds = 35;
    public const int MessagePageSize = 80;
    public const int PreviewLength = 140;

    private static readonly HashSet<string> BlockedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".bat", ".cmd", ".com", ".scr", ".ps1", ".psm1", ".vbs", ".js", ".jse",
        ".msi", ".dll", ".jar", ".reg", ".hta", ".lnk", ".pif", ".cpl", ".msc", ".gadget",
        ".application", ".appref-ms", ".msh", ".msh1", ".ws", ".wsf", ".wsh", ".iso", ".img"
    };

    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp"
    };

    public static string DirectKey(int userA, int userB)
    {
        if (userA <= 0 || userB <= 0)
            throw new InvalidOperationException("المستخدم غير صالح.");
        if (userA == userB)
            throw new InvalidOperationException("لا يمكن بدء محادثة مع نفسك.");

        var min = Math.Min(userA, userB);
        var max = Math.Max(userA, userB);
        return $"{min}:{max}";
    }

    public static string SanitizeFileName(string? fileName)
    {
        var name = Path.GetFileName(fileName ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(name))
            return "file";

        foreach (var c in Path.GetInvalidFileNameChars())
            name = name.Replace(c, '_');

        name = name.Replace("..", "_", StringComparison.Ordinal);
        if (name.Length > 180)
            name = name[..180];
        return string.IsNullOrWhiteSpace(name) ? "file" : name;
    }

    public static AttachmentInspection InspectAttachment(string? fileName, byte[]? content)
    {
        if (content is null || content.Length == 0)
            throw new InvalidOperationException("الملف فارغ.");
        if (content.Length > MaxAttachmentBytes)
            throw new InvalidOperationException("الحد الأقصى للمرفق 20 ميغابايت.");

        var safeName = SanitizeFileName(fileName);
        var extension = Path.GetExtension(safeName);
        if (string.IsNullOrEmpty(extension) || BlockedExtensions.Contains(extension))
            throw new InvalidOperationException("نوع الملف غير مسموح لأسباب أمنية.");
        if (HasExecutableSignature(content))
            throw new InvalidOperationException("محتوى الملف غير مسموح.");

        var isImage = ImageExtensions.Contains(extension) && HasImageSignature(content);
        return new AttachmentInspection(safeName, isImage);
    }

    public static bool HasExecutableSignature(byte[] content) =>
        content.Length >= 2 && content[0] == 0x4D && content[1] == 0x5A;

    public static string BuildPreview(ChatMessageKind kind, string? body, string? fileName)
    {
        var text = kind switch
        {
            ChatMessageKind.Image => string.IsNullOrWhiteSpace(body) ? "صورة" : "صورة: " + body.Trim(),
            ChatMessageKind.File => "ملف: " + (string.IsNullOrWhiteSpace(fileName) ? "مرفق" : fileName.Trim()),
            _ => body ?? string.Empty
        };

        text = text.Replace('\r', ' ').Replace('\n', ' ').Trim();
        if (text.Length <= PreviewLength)
            return text;
        return text[..PreviewLength];
    }

    public static string NormalizeBody(string? body, bool attachment)
    {
        var text = (body ?? string.Empty).Trim();
        if (text.Length > MaxBodyLength)
            throw new InvalidOperationException("نص الرسالة أطول من الحد المسموح.");
        if (!attachment && text.Length == 0)
            throw new InvalidOperationException("اكتب رسالة أو أرفق ملفاً.");
        return text;
    }

    public static string NormalizeTitle(string? title)
    {
        var text = (title ?? string.Empty).Trim();
        if (text.Length == 0)
            throw new InvalidOperationException("اكتب اسماً للمجموعة.");
        if (text.Length > MaxTitleLength)
            throw new InvalidOperationException("اسم المجموعة طويل جداً.");
        return text;
    }

    /// <summary>
    /// Sent until every other member has the message, Delivered until every other member has read it.
    /// </summary>
    public static ChatDeliveryState AggregateDelivery(int otherRecipients, int deliveredCount, int readCount)
    {
        if (otherRecipients <= 0)
            return ChatDeliveryState.Sent;
        if (readCount >= otherRecipients)
            return ChatDeliveryState.Read;
        if (deliveredCount >= otherRecipients)
            return ChatDeliveryState.Delivered;
        return ChatDeliveryState.Sent;
    }

    private static bool HasImageSignature(byte[] content)
    {
        if (content.Length >= 8
            && content[0] == 0x89 && content[1] == 0x50 && content[2] == 0x4E && content[3] == 0x47)
            return true;
        if (content.Length >= 3 && content[0] == 0xFF && content[1] == 0xD8 && content[2] == 0xFF)
            return true;
        if (content.Length >= 6
            && content[0] == (byte)'G' && content[1] == (byte)'I' && content[2] == (byte)'F')
            return true;
        if (content.Length >= 2 && content[0] == (byte)'B' && content[1] == (byte)'M')
            return true;
        if (content.Length >= 12
            && content[0] == (byte)'R' && content[1] == (byte)'I' && content[2] == (byte)'F' && content[3] == (byte)'F'
            && content[8] == (byte)'W' && content[9] == (byte)'E' && content[10] == (byte)'B' && content[11] == (byte)'P')
            return true;
        return false;
    }
}

public readonly record struct AttachmentInspection(string SafeFileName, bool IsImage);
