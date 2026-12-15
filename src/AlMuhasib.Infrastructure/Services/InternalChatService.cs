using System.Diagnostics;
using AlMuhasib.Core.Chat;
using AlMuhasib.Core.Entities;
using AlMuhasib.Core.Enums;
using AlMuhasib.Core.Interfaces;
using AlMuhasib.Core.Interfaces.Services;
using AlMuhasib.Core.Models.Chat;
using AlMuhasib.Infrastructure.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace AlMuhasib.Infrastructure.Services;

public sealed class InternalChatService : IInternalChatService
{
    private readonly IDbContextFactory<AppDbContext> _factory;
    private readonly ICurrentUserService _currentUser;
    private readonly string _machine = Environment.MachineName;

    public InternalChatService(IDbContextFactory<AppDbContext> factory, ICurrentUserService currentUser)
    {
        _factory = factory;
        _currentUser = currentUser;
    }

    public async Task<bool> IsSchemaReadyAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await using var db = await _factory.CreateDbContextAsync(cancellationToken);
            await db.ChatSignals.AsNoTracking().Select(s => s.Id).Take(1).ToListAsync(cancellationToken);
            return true;
        }
        catch (Exception ex) when (IsMissingTable(ex))
        {
            return false;
        }
    }

    public Task<long> GetRevisionAsync(CancellationToken cancellationToken = default) =>
        ExecuteAsync(async (db, ct) =>
        {
            await EnsureSignalAsync(db, ct);
            return await db.ChatSignals.AsNoTracking()
                .Where(s => s.Id == ChatSignal.SingletonId)
                .Select(s => s.Revision)
                .FirstAsync(ct);
        }, cancellationToken);

    public Task<int> GetMaxMessageIdAsync(CancellationToken cancellationToken = default) =>
        ExecuteAsync(async (db, ct) =>
            await db.ChatMessages.AsNoTracking().MaxAsync(m => (int?)m.Id, ct) ?? 0, cancellationToken);

    public Task<int> GetUnreadCountAsync(CancellationToken cancellationToken = default) =>
        ExecuteAsync(async (db, ct) => await CountUnreadAsync(db, RequireUser(), ct), cancellationToken);

    public Task<ChatSyncPacket> SyncAsync(int afterMessageId, CancellationToken cancellationToken = default) =>
        ExecuteAsync(async (db, ct) =>
        {
            var me = RequireUser();
            await EnsureSignalAsync(db, ct);

            var rows = await (
                from msg in db.ChatMessages.AsNoTracking()
                join mem in db.ChatMembers.AsNoTracking() on msg.ConversationId equals mem.ConversationId
                join conv in db.ChatConversations.AsNoTracking() on msg.ConversationId equals conv.Id
                where mem.UserId == me && msg.SenderUserId != me && msg.Id > afterMessageId
                orderby msg.Id
                select new
                {
                    msg.Id,
                    msg.ConversationId,
                    msg.SenderName,
                    msg.Body,
                    MessageKind = msg.Kind,
                    conv.Title,
                    ConversationKind = conv.Kind
                }).Take(30).ToListAsync(ct);

            var notices = rows.Select(r => new ChatNoticeDto
            {
                ConversationId = r.ConversationId,
                MessageId = r.Id,
                SenderName = string.IsNullOrWhiteSpace(r.SenderName) ? "مستخدم" : r.SenderName,
                Title = r.ConversationKind == ChatConversationKind.Group
                    ? (string.IsNullOrWhiteSpace(r.Title) ? "مجموعة" : r.Title)
                    : (string.IsNullOrWhiteSpace(r.SenderName) ? "مستخدم" : r.SenderName),
                Preview = InternalChatPolicy.BuildPreview(r.MessageKind, r.Body, null)
            }).ToList();

            if (notices.Count > 0)
            {
                var changed = await MarkDeliveredAsync(db, me, notices.Select(n => n.MessageId).ToList(), ct);
                if (changed)
                    await BumpAsync(db, ct);
            }

            var revision = await db.ChatSignals.AsNoTracking()
                .Where(s => s.Id == ChatSignal.SingletonId)
                .Select(s => s.Revision)
                .FirstAsync(ct);
            var maxId = await db.ChatMessages.AsNoTracking().MaxAsync(m => (int?)m.Id, ct) ?? 0;
            var unread = await CountUnreadAsync(db, me, ct);
            return new ChatSyncPacket
            {
                Revision = revision,
                UnreadCount = unread,
                MaxMessageId = maxId,
                Notices = notices
            };
        }, cancellationToken);

    public async Task TouchPresenceAsync(CancellationToken cancellationToken = default)
    {
        if (!CanUse())
            return;

        var userId = RequireUser();
        try
        {
            await using var db = await _factory.CreateDbContextAsync(cancellationToken);
            var name = AuditName();
            var updated = await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE dbo.ChatPresences
                SET LastSeenAt = SYSUTCDATETIME(),
                    MachineName = {_machine},
                    UpdatedAt = SYSUTCDATETIME(),
                    UpdatedBy = {name}
                WHERE UserId = {userId} AND IsDeleted = 0
                """, cancellationToken);

            if (updated > 0)
                return;

            db.ChatPresences.Add(new ChatPresence
            {
                UserId = userId,
                MachineName = _machine,
                LastSeenAt = DateTime.UtcNow,
                CreatedBy = name,
                CreatedAt = DateTime.UtcNow
            });
            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException ex) when (IsUnique(ex))
            {
                // حاسبة أخرى أنشأت صف الحضور في اللحظة نفسها.
            }
        }
        catch (Exception ex) when (IsMissingTable(ex))
        {
        }
    }

    public async Task MarkOfflineAsync(CancellationToken cancellationToken = default)
    {
        if (_currentUser.UserId is not int userId)
            return;

        try
        {
            await using var db = await _factory.CreateDbContextAsync(cancellationToken);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE dbo.ChatPresences
                SET LastSeenAt = DATEADD(minute, -10, SYSUTCDATETIME()),
                    IsTyping = 0,
                    TypingConversationId = NULL,
                    TypingUntil = NULL,
                    UpdatedAt = SYSUTCDATETIME()
                WHERE UserId = {userId} AND IsDeleted = 0
                """, cancellationToken);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[Chat] MarkOffline failed: {ex.Message}");
        }
    }

    public async Task SetTypingAsync(int? conversationId, CancellationToken cancellationToken = default)
    {
        if (!CanUse())
            return;

        var me = RequireUser();
        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        if (conversationId is int id)
            await RequireMemberAsync(db, me, id, cancellationToken);

        await TouchPresenceAsync(cancellationToken);
        if (conversationId is int conversation)
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE dbo.ChatPresences
                SET IsTyping = 1,
                    TypingConversationId = {conversation},
                    TypingUntil = DATEADD(second, 4, SYSUTCDATETIME())
                WHERE UserId = {me} AND IsDeleted = 0
                """, cancellationToken);
            return;
        }

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE dbo.ChatPresences
            SET IsTyping = 0, TypingConversationId = NULL, TypingUntil = NULL
            WHERE UserId = {me} AND IsDeleted = 0
            """, cancellationToken);
    }

    public Task<IReadOnlyList<string>> GetTypingNamesAsync(int conversationId, CancellationToken cancellationToken = default) =>
        ExecuteAsync(async (db, ct) =>
        {
            var me = RequireUser();
            await RequireMemberAsync(db, me, conversationId, ct);
            var threshold = DateTime.UtcNow.AddSeconds(-2);
            var ids = await db.ChatPresences.AsNoTracking()
                .Where(p => p.TypingConversationId == conversationId
                            && p.IsTyping
                            && p.UserId != me
                            && p.TypingUntil != null
                            && p.TypingUntil >= threshold)
                .Select(p => p.UserId)
                .ToListAsync(ct);
            if (ids.Count == 0)
                return (IReadOnlyList<string>)[];

            var names = await db.Users.AsNoTracking()
                .Where(u => ids.Contains(u.Id))
                .Select(u => string.IsNullOrWhiteSpace(u.FullName) ? u.Username : u.FullName)
                .ToListAsync(ct);
            return (IReadOnlyList<string>)names;
        }, cancellationToken);

    public Task<IReadOnlyList<ChatUserDto>> GetUsersAsync(CancellationToken cancellationToken = default) =>
        ExecuteAsync(async (db, ct) =>
        {
            var me = RequireUser();
            var onlineSince = DateTime.UtcNow.AddSeconds(-InternalChatPolicy.PresenceOnlineSeconds);
            var users = await db.Users.AsNoTracking()
                .Where(u => u.Id != me && u.IsActive)
                .Select(u => new { u.Id, u.FullName, u.Username, u.Role })
                .ToListAsync(ct);
            var presence = await db.ChatPresences.AsNoTracking()
                .Where(p => p.UserId != me)
                .Select(p => new { p.UserId, p.LastSeenAt })
                .ToListAsync(ct);
            var seen = presence.ToDictionary(p => p.UserId, p => p.LastSeenAt);

            return (IReadOnlyList<ChatUserDto>)users
                .Select(u =>
                {
                    seen.TryGetValue(u.Id, out var last);
                    var online = last >= onlineSince;
                    return new ChatUserDto
                    {
                        Id = u.Id,
                        FullName = string.IsNullOrWhiteSpace(u.FullName) ? u.Username : u.FullName,
                        Username = u.Username,
                        RoleLabel = RoleLabel(u.Role),
                        IsOnline = online,
                        LastSeenAtUtc = last == default ? null : last
                    };
                })
                .OrderByDescending(u => u.IsOnline)
                .ThenBy(u => u.FullName)
                .ToList();
        }, cancellationToken);

    public Task<IReadOnlyList<ChatConversationDto>> GetConversationsAsync(string? search, CancellationToken cancellationToken = default) =>
        ExecuteAsync(async (db, ct) => await LoadConversationsAsync(db, RequireUser(), search, ct), cancellationToken);

    public async Task<ChatConversationDto> OpenDirectAsync(int otherUserId, CancellationToken cancellationToken = default)
    {
        EnsureAccess();
        var me = RequireUser();
        var key = InternalChatPolicy.DirectKey(me, otherUserId);

        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        var existing = await LoadConversationsAsync(db, me, null, cancellationToken);
        var found = existing.FirstOrDefault(c => !c.IsGroup && c.OtherUserId == otherUserId);
        if (found is not null)
            return found;

        var other = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == otherUserId && u.IsActive, cancellationToken)
            ?? throw new InvalidOperationException("المستخدم غير متاح.");

        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(cancellationToken);
            var now = DateTime.UtcNow;
            var conversation = new ChatConversation
            {
                Kind = ChatConversationKind.Direct,
                DirectKey = key,
                CreatedByUserId = me,
                LastMessageAt = now,
                LastMessagePreview = string.Empty,
                CreatedAt = now,
                CreatedBy = AuditName()
            };
            db.ChatConversations.Add(conversation);
            await db.SaveChangesAsync(cancellationToken);
            db.ChatMembers.Add(new ChatMember
            {
                ConversationId = conversation.Id,
                UserId = me,
                JoinedAt = now,
                CreatedAt = now,
                CreatedBy = AuditName()
            });
            db.ChatMembers.Add(new ChatMember
            {
                ConversationId = conversation.Id,
                UserId = other.Id,
                JoinedAt = now,
                CreatedAt = now,
                CreatedBy = AuditName()
            });
            await db.SaveChangesAsync(cancellationToken);
            await BumpAsync(db, cancellationToken);
            await tx.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (IsUnique(ex))
        {
            await using var retry = await _factory.CreateDbContextAsync(cancellationToken);
            var again = (await LoadConversationsAsync(retry, me, null, cancellationToken))
                .FirstOrDefault(c => !c.IsGroup && c.OtherUserId == otherUserId);
            if (again is not null)
                return again;
            throw;
        }

        return (await LoadConversationsAsync(db, me, null, cancellationToken))
            .First(c => !c.IsGroup && c.OtherUserId == otherUserId);
    }

    public async Task<ChatConversationDto> CreateGroupAsync(string title, IReadOnlyList<int> memberUserIds, CancellationToken cancellationToken = default)
    {
        EnsureAccess();
        var me = RequireUser();
        var name = InternalChatPolicy.NormalizeTitle(title);
        var members = DistinctOthers(me, memberUserIds);
        if (members.Count == 0)
            throw new InvalidOperationException("اختر موظفاً واحداً على الأقل.");
        if (members.Count + 1 > InternalChatPolicy.MaxGroupMembers)
            throw new InvalidOperationException($"الحد الأقصى للمجموعة {InternalChatPolicy.MaxGroupMembers} عضواً.");

        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        await EnsureUsersActiveAsync(db, members, cancellationToken);
        var now = DateTime.UtcNow;
        await using var tx = await db.Database.BeginTransactionAsync(cancellationToken);
        var conversation = new ChatConversation
        {
            Kind = ChatConversationKind.Group,
            Title = name,
            CreatedByUserId = me,
            LastMessageAt = now,
            CreatedAt = now,
            CreatedBy = AuditName()
        };
        db.ChatConversations.Add(conversation);
        await db.SaveChangesAsync(cancellationToken);

        db.ChatMembers.Add(new ChatMember
        {
            ConversationId = conversation.Id,
            UserId = me,
            IsAdmin = true,
            JoinedAt = now,
            CreatedAt = now,
            CreatedBy = AuditName()
        });
        foreach (var userId in members)
        {
            db.ChatMembers.Add(new ChatMember
            {
                ConversationId = conversation.Id,
                UserId = userId,
                JoinedAt = now,
                CreatedAt = now,
                CreatedBy = AuditName()
            });
        }

        await db.SaveChangesAsync(cancellationToken);
        await AddSystemMessageAsync(db, conversation.Id, me, $"{MeName()} أنشأ المجموعة", cancellationToken);
        await BumpAsync(db, cancellationToken);
        await tx.CommitAsync(cancellationToken);

        return (await LoadConversationsAsync(db, me, null, cancellationToken)).First(c => c.Id == conversation.Id);
    }

    public async Task AddMembersAsync(int conversationId, IReadOnlyList<int> memberUserIds, CancellationToken cancellationToken = default)
    {
        EnsureAccess();
        var me = RequireUser();
        var additions = DistinctOthers(me, memberUserIds);
        if (additions.Count == 0)
            throw new InvalidOperationException("اختر موظفاً لإضافته.");

        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        var conversation = await db.ChatConversations.FirstOrDefaultAsync(c => c.Id == conversationId, cancellationToken)
            ?? throw new InvalidOperationException("المحادثة غير موجودة.");
        if (conversation.Kind != ChatConversationKind.Group)
            throw new InvalidOperationException("إضافة الأعضاء متاحة للمجموعات فقط.");

        var mine = await RequireMemberAsync(db, me, conversationId, cancellationToken);
        if (!mine.IsAdmin)
            throw new UnauthorizedAccessException("مدير المجموعة فقط يستطيع إضافة أعضاء.");

        var currentIds = await db.ChatMembers.AsNoTracking()
            .Where(m => m.ConversationId == conversationId)
            .Select(m => m.UserId)
            .ToListAsync(cancellationToken);
        additions = additions.Where(id => !currentIds.Contains(id)).ToList();
        if (additions.Count == 0)
            return;
        if (currentIds.Count + additions.Count > InternalChatPolicy.MaxGroupMembers)
            throw new InvalidOperationException($"الحد الأقصى للمجموعة {InternalChatPolicy.MaxGroupMembers} عضواً.");

        await EnsureUsersActiveAsync(db, additions, cancellationToken);
        var names = await db.Users.AsNoTracking()
            .Where(u => additions.Contains(u.Id))
            .Select(u => string.IsNullOrWhiteSpace(u.FullName) ? u.Username : u.FullName)
            .ToListAsync(cancellationToken);

        var now = DateTime.UtcNow;
        await using var tx = await db.Database.BeginTransactionAsync(cancellationToken);
        foreach (var userId in additions)
        {
            db.ChatMembers.Add(new ChatMember
            {
                ConversationId = conversationId,
                UserId = userId,
                JoinedAt = now,
                CreatedAt = now,
                CreatedBy = AuditName()
            });
        }

        await db.SaveChangesAsync(cancellationToken);
        await AddSystemMessageAsync(db, conversationId, me, $"{MeName()} أضاف: {string.Join("، ", names)}", cancellationToken);
        await BumpAsync(db, cancellationToken);
        await tx.CommitAsync(cancellationToken);
    }

    public async Task LeaveGroupAsync(int conversationId, CancellationToken cancellationToken = default)
    {
        EnsureAccess();
        var me = RequireUser();
        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        var conversation = await db.ChatConversations.FirstOrDefaultAsync(c => c.Id == conversationId, cancellationToken)
            ?? throw new InvalidOperationException("المحادثة غير موجودة.");
        if (conversation.Kind != ChatConversationKind.Group)
            throw new InvalidOperationException("مغادرة المحادثة متاحة للمجموعات فقط.");

        var mine = await RequireMemberAsync(db, me, conversationId, cancellationToken);
        var others = await db.ChatMembers
            .Where(m => m.ConversationId == conversationId && m.UserId != me)
            .OrderBy(m => m.JoinedAt)
            .ToListAsync(cancellationToken);

        await using var tx = await db.Database.BeginTransactionAsync(cancellationToken);
        mine.MarkSoftDeleted(AuditName());
        if (mine.IsAdmin)
        {
            var next = others.FirstOrDefault(m => m.IsAdmin) ?? others.FirstOrDefault();
            if (next is not null)
                next.IsAdmin = true;
        }

        if (others.Count == 0)
            conversation.MarkSoftDeleted(AuditName());
        else
            await AddSystemMessageAsync(db, conversationId, me, $"{MeName()} غادر المجموعة", cancellationToken);

        await db.SaveChangesAsync(cancellationToken);
        await BumpAsync(db, cancellationToken);
        await tx.CommitAsync(cancellationToken);
    }

    public async Task SetPinnedAsync(int conversationId, bool pinned, CancellationToken cancellationToken = default)
    {
        EnsureAccess();
        var me = RequireUser();
        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        var member = await RequireMemberAsync(db, me, conversationId, cancellationToken);
        member.IsPinned = pinned;
        member.PinnedAt = pinned ? DateTime.UtcNow : null;
        await db.SaveChangesAsync(cancellationToken);
        await BumpAsync(db, cancellationToken);
    }

    public Task<IReadOnlyList<ChatMessageDto>> GetMessagesAsync(int conversationId, string? search, CancellationToken cancellationToken = default) =>
        ExecuteAsync(async (db, ct) =>
        {
            var me = RequireUser();
            await RequireMemberAsync(db, me, conversationId, ct);
            var query = db.ChatMessages.AsNoTracking().Where(m => m.ConversationId == conversationId);
            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();
                query = query.Where(m => m.Body.Contains(term) || m.SenderName.Contains(term));
            }

            var page = await query
                .OrderByDescending(m => m.Id)
                .Take(InternalChatPolicy.MessagePageSize)
                .ToListAsync(ct);
            page.Reverse();
            return await MapMessagesAsync(db, me, page, ct);
        }, cancellationToken);

    public Task<ChatMessageDto> SendTextAsync(int conversationId, string body, string clientMessageId, CancellationToken cancellationToken = default) =>
        SendAsync(conversationId, body, clientMessageId, null, null, cancellationToken);

    public Task<ChatMessageDto> SendFileAsync(
        int conversationId,
        string fileName,
        byte[] content,
        string? caption,
        string clientMessageId,
        CancellationToken cancellationToken = default)
    {
        var inspection = InternalChatPolicy.InspectAttachment(fileName, content);
        return SendAsync(conversationId, caption, clientMessageId, inspection, content, cancellationToken);
    }

    public async Task MarkReadAsync(int conversationId, int upToMessageId, CancellationToken cancellationToken = default)
    {
        EnsureAccess();
        var me = RequireUser();
        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        var member = await RequireMemberAsync(db, me, conversationId, cancellationToken);
        var changed = false;
        if (upToMessageId > member.LastReadMessageId)
        {
            member.LastReadMessageId = upToMessageId;
            changed = true;
        }

        var messageIds = await db.ChatMessages.AsNoTracking()
            .Where(m => m.ConversationId == conversationId && m.Id <= upToMessageId && m.SenderUserId != me)
            .Select(m => m.Id)
            .ToListAsync(cancellationToken);
        if (await MarkReadReceiptsAsync(db, me, messageIds, cancellationToken))
            changed = true;

        if (!changed)
            return;

        await db.SaveChangesAsync(cancellationToken);
        await BumpAsync(db, cancellationToken);
    }

    public async Task<(string FileName, byte[] Content, bool IsImage)> GetAttachmentAsync(int attachmentId, CancellationToken cancellationToken = default)
    {
        EnsureAccess();
        var me = RequireUser();
        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        var file = await db.ChatAttachments.FirstOrDefaultAsync(a => a.Id == attachmentId, cancellationToken)
            ?? throw new InvalidOperationException("المرفق غير موجود.");
        var message = await db.ChatMessages.AsNoTracking().FirstAsync(m => m.Id == file.MessageId, cancellationToken);
        await RequireMemberAsync(db, me, message.ConversationId, cancellationToken);
        return (file.OriginalFileName, file.Content, file.IsImage);
    }

    private async Task<ChatMessageDto> SendAsync(
        int conversationId,
        string? body,
        string? clientMessageId,
        AttachmentInspection? file,
        byte[]? bytes,
        CancellationToken cancellationToken)
    {
        EnsureAccess();
        var me = RequireUser();
        var text = InternalChatPolicy.NormalizeBody(body, file is not null);
        clientMessageId = string.IsNullOrWhiteSpace(clientMessageId)
            ? Guid.NewGuid().ToString("N")
            : clientMessageId.Trim();
        if (clientMessageId.Length > 64)
            clientMessageId = clientMessageId[..64];

        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        var duplicate = await db.ChatMessages.AsNoTracking()
            .FirstOrDefaultAsync(m => m.SenderUserId == me && m.ClientMessageId == clientMessageId, cancellationToken);
        if (duplicate is not null)
            return (await MapMessagesAsync(db, me, [duplicate], cancellationToken)).First();

        var member = await RequireMemberAsync(db, me, conversationId, cancellationToken);
        var others = await db.ChatMembers.AsNoTracking()
            .Where(m => m.ConversationId == conversationId && m.UserId != me)
            .Select(m => m.UserId)
            .ToListAsync(cancellationToken);

        var kind = file is null
            ? ChatMessageKind.Text
            : file.Value.IsImage ? ChatMessageKind.Image : ChatMessageKind.File;
        var preview = InternalChatPolicy.BuildPreview(kind, text, file?.SafeFileName);
        var now = DateTime.UtcNow;

        await using var tx = await db.Database.BeginTransactionAsync(cancellationToken);
        var message = new ChatMessage
        {
            ConversationId = conversationId,
            SenderUserId = me,
            SenderName = MeName(),
            Kind = kind,
            Body = text,
            ClientMessageId = clientMessageId,
            CreatedAt = now,
            CreatedBy = AuditName()
        };
        db.ChatMessages.Add(message);
        await db.SaveChangesAsync(cancellationToken);

        if (file is not null && bytes is not null)
        {
            db.ChatAttachments.Add(new ChatAttachment
            {
                MessageId = message.Id,
                OriginalFileName = file.Value.SafeFileName,
                ContentType = ContentTypeFor(file.Value.SafeFileName, file.Value.IsImage),
                SizeBytes = bytes.Length,
                IsImage = file.Value.IsImage,
                Content = bytes,
                CreatedAt = now,
                CreatedBy = AuditName()
            });
        }

        foreach (var userId in others)
        {
            db.ChatReceipts.Add(new ChatReceipt
            {
                MessageId = message.Id,
                UserId = userId,
                CreatedAt = now,
                CreatedBy = AuditName()
            });
        }

        var conversation = await db.ChatConversations.FirstAsync(c => c.Id == conversationId, cancellationToken);
        conversation.LastMessageAt = now;
        conversation.LastMessagePreview = preview;
        conversation.LastMessageSenderId = me;
        if (message.Id > member.LastReadMessageId)
            member.LastReadMessageId = message.Id;

        await db.SaveChangesAsync(cancellationToken);
        await BumpAsync(db, cancellationToken);
        await tx.CommitAsync(cancellationToken);

        var mapped = (await MapMessagesAsync(db, me, [message], cancellationToken)).First();
        return mapped;
    }

    private async Task<IReadOnlyList<ChatConversationDto>> LoadConversationsAsync(
        AppDbContext db,
        int me,
        string? search,
        CancellationToken ct)
    {
        var memberships = await db.ChatMembers.AsNoTracking()
            .Where(m => m.UserId == me)
            .Select(m => new { m.ConversationId, m.IsPinned, m.LastReadMessageId, m.PinnedAt })
            .ToListAsync(ct);
        if (memberships.Count == 0)
            return [];

        var ids = memberships.Select(m => m.ConversationId).ToList();
        var conversations = await db.ChatConversations.AsNoTracking()
            .Where(c => ids.Contains(c.Id))
            .ToListAsync(ct);
        var members = await db.ChatMembers.AsNoTracking()
            .Where(m => ids.Contains(m.ConversationId))
            .Select(m => new { m.ConversationId, m.UserId })
            .ToListAsync(ct);
        var userIds = members.Select(m => m.UserId).Distinct().ToList();
        var people = await db.Users.IgnoreQueryFilters().AsNoTracking()
            .Where(u => userIds.Contains(u.Id))
            .Select(u => new { u.Id, u.FullName, u.Username })
            .ToListAsync(ct);
        var names = people.ToDictionary(
            p => p.Id,
            p => string.IsNullOrWhiteSpace(p.FullName) ? p.Username : p.FullName);
        var onlineSince = DateTime.UtcNow.AddSeconds(-InternalChatPolicy.PresenceOnlineSeconds);
        var presence = await db.ChatPresences.AsNoTracking()
            .Where(p => userIds.Contains(p.UserId))
            .Select(p => new { p.UserId, p.LastSeenAt })
            .ToListAsync(ct);
        var seen = presence.ToDictionary(p => p.UserId, p => p.LastSeenAt);

        var unreadRows = await (
            from msg in db.ChatMessages.AsNoTracking()
            join mem in db.ChatMembers.AsNoTracking() on msg.ConversationId equals mem.ConversationId
            where mem.UserId == me && ids.Contains(msg.ConversationId) && msg.SenderUserId != me && msg.Id > mem.LastReadMessageId
            group msg by msg.ConversationId
            into g
            select new { ConversationId = g.Key, Count = g.Count() }
        ).ToListAsync(ct);
        var unread = unreadRows.ToDictionary(x => x.ConversationId, x => x.Count);

        HashSet<int>? searchHits = null;
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            var hits = await db.ChatMessages.AsNoTracking()
                .Where(m => ids.Contains(m.ConversationId) && (m.Body.Contains(term) || m.SenderName.Contains(term)))
                .Select(m => m.ConversationId)
                .Distinct()
                .ToListAsync(ct);
            searchHits = hits.ToHashSet();
        }

        var membershipByConversation = memberships.ToDictionary(m => m.ConversationId);
        var result = new List<ChatConversationDto>();
        foreach (var conversation in conversations)
        {
            var mine = membershipByConversation[conversation.Id];
            var participantIds = members.Where(m => m.ConversationId == conversation.Id).Select(m => m.UserId).ToList();
            var others = participantIds.Where(id => id != me).ToList();
            var isGroup = conversation.Kind == ChatConversationKind.Group;
            var otherId = isGroup ? (int?)null : others.FirstOrDefault();
            var title = isGroup
                ? (string.IsNullOrWhiteSpace(conversation.Title) ? "مجموعة" : conversation.Title)
                : (otherId is int oid && names.TryGetValue(oid, out var otherName) ? otherName : "مستخدم");
            DateTime? lastSeen = null;
            var online = false;
            if (otherId is int directId && seen.TryGetValue(directId, out var seenAt))
            {
                lastSeen = seenAt;
                online = seenAt >= onlineSince;
            }

            if (searchHits is not null)
            {
                var term = search!.Trim();
                var inNames = participantIds.Any(id => names.TryGetValue(id, out var n) && n.Contains(term, StringComparison.OrdinalIgnoreCase));
                var inTitle = title.Contains(term, StringComparison.OrdinalIgnoreCase)
                              || conversation.LastMessagePreview.Contains(term, StringComparison.OrdinalIgnoreCase);
                if (!inTitle && !inNames && !searchHits.Contains(conversation.Id))
                    continue;
            }

            unread.TryGetValue(conversation.Id, out var unreadCount);
            result.Add(new ChatConversationDto
            {
                Id = conversation.Id,
                IsGroup = isGroup,
                Title = title,
                LastPreview = conversation.LastMessagePreview,
                LastMessageAtUtc = conversation.LastMessageAt,
                UnreadCount = unreadCount,
                IsPinned = mine.IsPinned,
                IsOnline = online,
                LastSeenAtUtc = lastSeen,
                MemberCount = participantIds.Count,
                OtherUserId = otherId == 0 ? null : otherId,
                MemberUserIds = participantIds
            });
        }

        return result
            .OrderByDescending(c => c.IsPinned)
            .ThenByDescending(c => c.LastMessageAtUtc)
            .ToList();
    }

    private async Task<IReadOnlyList<ChatMessageDto>> MapMessagesAsync(
        AppDbContext db,
        int me,
        IReadOnlyList<ChatMessage> messages,
        CancellationToken ct)
    {
        if (messages.Count == 0)
            return [];

        var ids = messages.Select(m => m.Id).ToList();
        var files = await db.ChatAttachments.AsNoTracking()
            .Where(a => ids.Contains(a.MessageId))
            .Select(a => new { a.Id, a.MessageId, a.OriginalFileName, a.IsImage, a.SizeBytes })
            .ToListAsync(ct);
        var fileByMessage = files.GroupBy(f => f.MessageId).ToDictionary(g => g.Key, g => g.First());
        var mine = messages.Where(m => m.SenderUserId == me).Select(m => m.Id).ToList();
        var receipts = mine.Count == 0
            ? []
            : await db.ChatReceipts.AsNoTracking()
                .Where(r => mine.Contains(r.MessageId))
                .Select(r => new { r.MessageId, r.DeliveredAt, r.ReadAt })
                .ToListAsync(ct);
        var receiptGroups = receipts.GroupBy(r => r.MessageId).ToDictionary(g => g.Key, g => g.ToList());

        return messages.Select(m =>
        {
            fileByMessage.TryGetValue(m.Id, out var file);
            var isMine = m.SenderUserId == me;
            var isSystem = m.Kind == ChatMessageKind.System;
            var delivery = ChatDeliveryState.None;
            if (isMine && !isSystem && receiptGroups.TryGetValue(m.Id, out var rows))
            {
                var delivered = rows.Count(r => r.DeliveredAt is not null || r.ReadAt is not null);
                var read = rows.Count(r => r.ReadAt is not null);
                delivery = InternalChatPolicy.AggregateDelivery(rows.Count, delivered, read);
            }
            else if (isMine && !isSystem)
            {
                delivery = ChatDeliveryState.Sent;
            }

            return new ChatMessageDto
            {
                Id = m.Id,
                ConversationId = m.ConversationId,
                SenderUserId = m.SenderUserId,
                SenderName = m.SenderName,
                IsMine = isMine,
                IsSystem = isSystem,
                Body = m.Body,
                SentAtUtc = m.CreatedAt,
                Delivery = delivery,
                AttachmentId = file?.Id,
                FileName = file?.OriginalFileName,
                IsImage = file?.IsImage == true,
                FileSize = file?.SizeBytes
            };
        }).ToList();
    }

    private async Task AddSystemMessageAsync(AppDbContext db, int conversationId, int senderId, string body, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var message = new ChatMessage
        {
            ConversationId = conversationId,
            SenderUserId = senderId,
            SenderName = MeName(),
            Kind = ChatMessageKind.System,
            Body = body,
            CreatedAt = now,
            CreatedBy = AuditName()
        };
        db.ChatMessages.Add(message);
        await db.SaveChangesAsync(ct);
        var conversation = await db.ChatConversations.FirstAsync(c => c.Id == conversationId, ct);
        conversation.LastMessageAt = now;
        conversation.LastMessagePreview = InternalChatPolicy.BuildPreview(ChatMessageKind.System, body, null);
        conversation.LastMessageSenderId = senderId;
        await db.SaveChangesAsync(ct);
    }

    private static async Task<bool> MarkDeliveredAsync(AppDbContext db, int me, IReadOnlyList<int> messageIds, CancellationToken ct)
    {
        var receipts = await db.ChatReceipts
            .Where(r => r.UserId == me && messageIds.Contains(r.MessageId) && r.DeliveredAt == null)
            .ToListAsync(ct);
        if (receipts.Count == 0)
            return false;
        var now = DateTime.UtcNow;
        foreach (var receipt in receipts)
            receipt.DeliveredAt = now;
        await db.SaveChangesAsync(ct);
        return true;
    }

    private static async Task<bool> MarkReadReceiptsAsync(AppDbContext db, int me, IReadOnlyList<int> messageIds, CancellationToken ct)
    {
        if (messageIds.Count == 0)
            return false;
        var receipts = await db.ChatReceipts
            .Where(r => r.UserId == me && messageIds.Contains(r.MessageId) && r.ReadAt == null)
            .ToListAsync(ct);
        if (receipts.Count == 0)
            return false;
        var now = DateTime.UtcNow;
        foreach (var receipt in receipts)
        {
            receipt.ReadAt = now;
            receipt.DeliveredAt ??= now;
        }
        return true;
    }

    private static async Task<int> CountUnreadAsync(AppDbContext db, int me, CancellationToken ct) =>
        await (
            from msg in db.ChatMessages.AsNoTracking()
            join mem in db.ChatMembers.AsNoTracking() on msg.ConversationId equals mem.ConversationId
            where mem.UserId == me && msg.SenderUserId != me && msg.Id > mem.LastReadMessageId
            select msg.Id
        ).CountAsync(ct);

    private static async Task<ChatMember> RequireMemberAsync(AppDbContext db, int me, int conversationId, CancellationToken ct)
    {
        var member = await db.ChatMembers.FirstOrDefaultAsync(m => m.ConversationId == conversationId && m.UserId == me, ct);
        if (member is null)
            throw new UnauthorizedAccessException("ليست لديك عضوية في هذه المحادثة.");
        return member;
    }

    private static async Task EnsureUsersActiveAsync(AppDbContext db, IReadOnlyList<int> userIds, CancellationToken ct)
    {
        var found = await db.Users.AsNoTracking()
            .Where(u => userIds.Contains(u.Id) && u.IsActive)
            .Select(u => u.Id)
            .ToListAsync(ct);
        if (found.Count != userIds.Count)
            throw new InvalidOperationException("أحد المستخدمين المحددين غير متاح.");
    }

    private static async Task EnsureSignalAsync(AppDbContext db, CancellationToken ct)
    {
        if (await db.ChatSignals.AnyAsync(s => s.Id == ChatSignal.SingletonId, ct))
            return;
        db.ChatSignals.Add(new ChatSignal
        {
            Id = ChatSignal.SingletonId,
            Revision = 0,
            CreatedAt = DateTime.UtcNow,
            CreatedBy = "System"
        });
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (IsUnique(ex))
        {
        }
    }

    private static async Task BumpAsync(AppDbContext db, CancellationToken ct)
    {
        await EnsureSignalAsync(db, ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE dbo.ChatSignals
            SET Revision = Revision + 1, UpdatedAt = SYSUTCDATETIME()
            WHERE Id = {ChatSignal.SingletonId}
            """, ct);
    }

    private async Task<T> ExecuteAsync<T>(Func<AppDbContext, CancellationToken, Task<T>> action, CancellationToken ct)
    {
        EnsureAccess();
        try
        {
            await using var db = await _factory.CreateDbContextAsync(ct);
            return await action(db, ct);
        }
        catch (Exception ex) when (IsMissingTable(ex))
        {
            throw new InvalidOperationException(
                "جداول المحادثات غير جاهزة. حدّث قاعدة البيانات من الحاسبة الرئيسية ثم أعد المحاولة.", ex);
        }
    }

    private void EnsureAccess()
    {
        if (_currentUser.UserId is null)
            throw new InvalidOperationException("المستخدم غير مسجل الدخول.");
        if (!CanUse())
            throw new UnauthorizedAccessException("ليست لديك صلاحية المحادثات الداخلية.");
    }

    private bool CanUse() =>
        _currentUser.UserId is not null && _currentUser.CanView(InternalChatPolicy.ScreenName);

    private int RequireUser() =>
        _currentUser.UserId ?? throw new InvalidOperationException("المستخدم غير مسجل الدخول.");

    private string MeName() =>
        string.IsNullOrWhiteSpace(_currentUser.FullName) ? _currentUser.Username : _currentUser.FullName;

    private string AuditName()
    {
        var name = string.IsNullOrWhiteSpace(_currentUser.Username) ? "System" : _currentUser.Username;
        return name.Length <= 100 ? name : name[..100];
    }

    private static List<int> DistinctOthers(int me, IReadOnlyList<int> memberUserIds) =>
        memberUserIds.Where(id => id > 0 && id != me).Distinct().ToList();

    private static string RoleLabel(UserRole role) => role switch
    {
        UserRole.Admin => "مدير",
        UserRole.Cashier => "كاشير",
        _ => "مستخدم"
    };

    private static string ContentTypeFor(string fileName, bool isImage)
    {
        var ext = Path.GetExtension(fileName).ToLowerInvariant();
        if (isImage)
        {
            return ext switch
            {
                ".png" => "image/png",
                ".gif" => "image/gif",
                ".webp" => "image/webp",
                ".bmp" => "image/bmp",
                _ => "image/jpeg"
            };
        }

        return ext switch
        {
            ".pdf" => "application/pdf",
            ".txt" => "text/plain",
            ".csv" => "text/csv",
            ".xlsx" => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            _ => "application/octet-stream"
        };
    }

    private static bool IsUnique(Exception ex)
    {
        for (var current = ex; current is not null; current = current.InnerException)
        {
            if (current is SqlException sql && sql.Number is 2601 or 2627)
                return true;
        }
        return false;
    }

    private static bool IsMissingTable(Exception ex)
    {
        for (var current = ex; current is not null; current = current.InnerException)
        {
            if (current is SqlException sql && sql.Number == 208)
                return true;
        }
        return false;
    }
}
