using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using AlMuhasib.Infrastructure.Data;

#nullable disable

namespace AlMuhasib.Infrastructure.Data.Migrations;

/// <summary>
/// محادثات داخلية على قاعدة المحاسبة المشتركة. المرفقات تُحفظ داخل القاعدة
/// حتى تصل من أي حاسبة، دون المساس بجداول المستخدمين.
/// </summary>
[DbContext(typeof(AppDbContext))]
[Migration("20261206220000_AddInternalChat")]
public partial class AddInternalChat : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            IF OBJECT_ID(N'dbo.ChatConversations', N'U') IS NULL
            BEGIN
                CREATE TABLE [dbo].[ChatConversations]
                (
                    [Id] int NOT NULL IDENTITY,
                    [Kind] int NOT NULL,
                    [Title] nvarchar(80) NULL,
                    [DirectKey] nvarchar(32) NULL,
                    [CreatedByUserId] int NOT NULL,
                    [LastMessageAt] datetime2 NOT NULL,
                    [LastMessagePreview] nvarchar(160) NOT NULL CONSTRAINT [DF_ChatConversations_Preview] DEFAULT (N''),
                    [LastMessageSenderId] int NULL,
                    [SyncId] uniqueidentifier NOT NULL,
                    [CreatedAt] datetime2 NOT NULL,
                    [CreatedBy] nvarchar(100) NOT NULL,
                    [UpdatedAt] datetime2 NULL,
                    [UpdatedBy] nvarchar(100) NULL,
                    [IsDeleted] bit NOT NULL CONSTRAINT [DF_ChatConversations_IsDeleted] DEFAULT (0),
                    [DeletedAt] datetime2 NULL,
                    [DeletedBy] nvarchar(100) NULL,
                    [RowVersion] rowversion NOT NULL,
                    CONSTRAINT [PK_ChatConversations] PRIMARY KEY ([Id]),
                    CONSTRAINT [FK_ChatConversations_Users_CreatedByUserId] FOREIGN KEY ([CreatedByUserId]) REFERENCES [dbo].[Users] ([Id])
                );
                CREATE UNIQUE INDEX [IX_ChatConversations_DirectKey]
                    ON [dbo].[ChatConversations] ([DirectKey])
                    WHERE [DirectKey] IS NOT NULL AND [IsDeleted] = 0;
                CREATE INDEX [IX_ChatConversations_SyncId] ON [dbo].[ChatConversations] ([SyncId]);
            END

            IF OBJECT_ID(N'dbo.ChatMembers', N'U') IS NULL
            BEGIN
                CREATE TABLE [dbo].[ChatMembers]
                (
                    [Id] int NOT NULL IDENTITY,
                    [ConversationId] int NOT NULL,
                    [UserId] int NOT NULL,
                    [IsPinned] bit NOT NULL CONSTRAINT [DF_ChatMembers_IsPinned] DEFAULT (0),
                    [PinnedAt] datetime2 NULL,
                    [LastReadMessageId] int NOT NULL CONSTRAINT [DF_ChatMembers_LastRead] DEFAULT (0),
                    [JoinedAt] datetime2 NOT NULL,
                    [IsAdmin] bit NOT NULL CONSTRAINT [DF_ChatMembers_IsAdmin] DEFAULT (0),
                    [SyncId] uniqueidentifier NOT NULL,
                    [CreatedAt] datetime2 NOT NULL,
                    [CreatedBy] nvarchar(100) NOT NULL,
                    [UpdatedAt] datetime2 NULL,
                    [UpdatedBy] nvarchar(100) NULL,
                    [IsDeleted] bit NOT NULL CONSTRAINT [DF_ChatMembers_IsDeleted] DEFAULT (0),
                    [DeletedAt] datetime2 NULL,
                    [DeletedBy] nvarchar(100) NULL,
                    [RowVersion] rowversion NOT NULL,
                    CONSTRAINT [PK_ChatMembers] PRIMARY KEY ([Id]),
                    CONSTRAINT [FK_ChatMembers_ChatConversations] FOREIGN KEY ([ConversationId]) REFERENCES [dbo].[ChatConversations] ([Id]),
                    CONSTRAINT [FK_ChatMembers_Users] FOREIGN KEY ([UserId]) REFERENCES [dbo].[Users] ([Id])
                );
                CREATE UNIQUE INDEX [IX_ChatMembers_Conversation_User]
                    ON [dbo].[ChatMembers] ([ConversationId], [UserId])
                    WHERE [IsDeleted] = 0;
                CREATE INDEX [IX_ChatMembers_UserId] ON [dbo].[ChatMembers] ([UserId]);
            END

            IF OBJECT_ID(N'dbo.ChatMessages', N'U') IS NULL
            BEGIN
                CREATE TABLE [dbo].[ChatMessages]
                (
                    [Id] int NOT NULL IDENTITY,
                    [ConversationId] int NOT NULL,
                    [SenderUserId] int NOT NULL,
                    [SenderName] nvarchar(200) NOT NULL,
                    [Kind] int NOT NULL,
                    [Body] nvarchar(4000) NOT NULL CONSTRAINT [DF_ChatMessages_Body] DEFAULT (N''),
                    [ClientMessageId] nvarchar(64) NULL,
                    [SyncId] uniqueidentifier NOT NULL,
                    [CreatedAt] datetime2 NOT NULL,
                    [CreatedBy] nvarchar(100) NOT NULL,
                    [UpdatedAt] datetime2 NULL,
                    [UpdatedBy] nvarchar(100) NULL,
                    [IsDeleted] bit NOT NULL CONSTRAINT [DF_ChatMessages_IsDeleted] DEFAULT (0),
                    [DeletedAt] datetime2 NULL,
                    [DeletedBy] nvarchar(100) NULL,
                    [RowVersion] rowversion NOT NULL,
                    CONSTRAINT [PK_ChatMessages] PRIMARY KEY ([Id]),
                    CONSTRAINT [FK_ChatMessages_ChatConversations] FOREIGN KEY ([ConversationId]) REFERENCES [dbo].[ChatConversations] ([Id]),
                    CONSTRAINT [FK_ChatMessages_Users] FOREIGN KEY ([SenderUserId]) REFERENCES [dbo].[Users] ([Id])
                );
                CREATE INDEX [IX_ChatMessages_Conversation_Id] ON [dbo].[ChatMessages] ([ConversationId], [Id]);
                CREATE UNIQUE INDEX [IX_ChatMessages_Sender_ClientId]
                    ON [dbo].[ChatMessages] ([SenderUserId], [ClientMessageId])
                    WHERE [ClientMessageId] IS NOT NULL AND [IsDeleted] = 0;
            END

            IF OBJECT_ID(N'dbo.ChatAttachments', N'U') IS NULL
            BEGIN
                CREATE TABLE [dbo].[ChatAttachments]
                (
                    [Id] int NOT NULL IDENTITY,
                    [MessageId] int NOT NULL,
                    [OriginalFileName] nvarchar(180) NOT NULL,
                    [ContentType] nvarchar(120) NOT NULL,
                    [SizeBytes] bigint NOT NULL,
                    [IsImage] bit NOT NULL,
                    [Content] varbinary(max) NOT NULL,
                    [SyncId] uniqueidentifier NOT NULL,
                    [CreatedAt] datetime2 NOT NULL,
                    [CreatedBy] nvarchar(100) NOT NULL,
                    [UpdatedAt] datetime2 NULL,
                    [UpdatedBy] nvarchar(100) NULL,
                    [IsDeleted] bit NOT NULL CONSTRAINT [DF_ChatAttachments_IsDeleted] DEFAULT (0),
                    [DeletedAt] datetime2 NULL,
                    [DeletedBy] nvarchar(100) NULL,
                    [RowVersion] rowversion NOT NULL,
                    CONSTRAINT [PK_ChatAttachments] PRIMARY KEY ([Id]),
                    CONSTRAINT [FK_ChatAttachments_ChatMessages] FOREIGN KEY ([MessageId]) REFERENCES [dbo].[ChatMessages] ([Id])
                );
                CREATE INDEX [IX_ChatAttachments_MessageId] ON [dbo].[ChatAttachments] ([MessageId]);
            END

            IF OBJECT_ID(N'dbo.ChatReceipts', N'U') IS NULL
            BEGIN
                CREATE TABLE [dbo].[ChatReceipts]
                (
                    [Id] int NOT NULL IDENTITY,
                    [MessageId] int NOT NULL,
                    [UserId] int NOT NULL,
                    [DeliveredAt] datetime2 NULL,
                    [ReadAt] datetime2 NULL,
                    [SyncId] uniqueidentifier NOT NULL,
                    [CreatedAt] datetime2 NOT NULL,
                    [CreatedBy] nvarchar(100) NOT NULL,
                    [UpdatedAt] datetime2 NULL,
                    [UpdatedBy] nvarchar(100) NULL,
                    [IsDeleted] bit NOT NULL CONSTRAINT [DF_ChatReceipts_IsDeleted] DEFAULT (0),
                    [DeletedAt] datetime2 NULL,
                    [DeletedBy] nvarchar(100) NULL,
                    [RowVersion] rowversion NOT NULL,
                    CONSTRAINT [PK_ChatReceipts] PRIMARY KEY ([Id]),
                    CONSTRAINT [FK_ChatReceipts_ChatMessages] FOREIGN KEY ([MessageId]) REFERENCES [dbo].[ChatMessages] ([Id]),
                    CONSTRAINT [FK_ChatReceipts_Users] FOREIGN KEY ([UserId]) REFERENCES [dbo].[Users] ([Id])
                );
                CREATE UNIQUE INDEX [IX_ChatReceipts_Message_User]
                    ON [dbo].[ChatReceipts] ([MessageId], [UserId])
                    WHERE [IsDeleted] = 0;
            END

            IF OBJECT_ID(N'dbo.ChatPresences', N'U') IS NULL
            BEGIN
                CREATE TABLE [dbo].[ChatPresences]
                (
                    [Id] int NOT NULL IDENTITY,
                    [UserId] int NOT NULL,
                    [MachineName] nvarchar(120) NOT NULL CONSTRAINT [DF_ChatPresences_Machine] DEFAULT (N''),
                    [LastSeenAt] datetime2 NOT NULL,
                    [IsTyping] bit NOT NULL CONSTRAINT [DF_ChatPresences_Typing] DEFAULT (0),
                    [TypingConversationId] int NULL,
                    [TypingUntil] datetime2 NULL,
                    [SyncId] uniqueidentifier NOT NULL,
                    [CreatedAt] datetime2 NOT NULL,
                    [CreatedBy] nvarchar(100) NOT NULL,
                    [UpdatedAt] datetime2 NULL,
                    [UpdatedBy] nvarchar(100) NULL,
                    [IsDeleted] bit NOT NULL CONSTRAINT [DF_ChatPresences_IsDeleted] DEFAULT (0),
                    [DeletedAt] datetime2 NULL,
                    [DeletedBy] nvarchar(100) NULL,
                    [RowVersion] rowversion NOT NULL,
                    CONSTRAINT [PK_ChatPresences] PRIMARY KEY ([Id]),
                    CONSTRAINT [FK_ChatPresences_Users] FOREIGN KEY ([UserId]) REFERENCES [dbo].[Users] ([Id])
                );
                CREATE UNIQUE INDEX [IX_ChatPresences_UserId]
                    ON [dbo].[ChatPresences] ([UserId])
                    WHERE [IsDeleted] = 0;
            END

            IF OBJECT_ID(N'dbo.ChatSignals', N'U') IS NULL
            BEGIN
                CREATE TABLE [dbo].[ChatSignals]
                (
                    [Id] int NOT NULL,
                    [Revision] bigint NOT NULL CONSTRAINT [DF_ChatSignals_Revision] DEFAULT (0),
                    [SyncId] uniqueidentifier NOT NULL,
                    [CreatedAt] datetime2 NOT NULL,
                    [CreatedBy] nvarchar(100) NOT NULL,
                    [UpdatedAt] datetime2 NULL,
                    [UpdatedBy] nvarchar(100) NULL,
                    [IsDeleted] bit NOT NULL CONSTRAINT [DF_ChatSignals_IsDeleted] DEFAULT (0),
                    [DeletedAt] datetime2 NULL,
                    [DeletedBy] nvarchar(100) NULL,
                    [RowVersion] rowversion NOT NULL,
                    CONSTRAINT [PK_ChatSignals] PRIMARY KEY ([Id])
                );
                CREATE INDEX [IX_ChatSignals_Revision] ON [dbo].[ChatSignals] ([Revision]);
            END

            IF NOT EXISTS (SELECT 1 FROM [dbo].[ChatSignals] WHERE [Id] = 1)
            BEGIN
                INSERT INTO [dbo].[ChatSignals] ([Id], [Revision], [SyncId], [CreatedAt], [CreatedBy], [IsDeleted])
                VALUES (1, 0, NEWID(), SYSUTCDATETIME(), N'System', 0);
            END
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            IF OBJECT_ID(N'dbo.ChatAttachments', N'U') IS NOT NULL DROP TABLE [dbo].[ChatAttachments];
            IF OBJECT_ID(N'dbo.ChatReceipts', N'U') IS NOT NULL DROP TABLE [dbo].[ChatReceipts];
            IF OBJECT_ID(N'dbo.ChatMessages', N'U') IS NOT NULL DROP TABLE [dbo].[ChatMessages];
            IF OBJECT_ID(N'dbo.ChatMembers', N'U') IS NOT NULL DROP TABLE [dbo].[ChatMembers];
            IF OBJECT_ID(N'dbo.ChatPresences', N'U') IS NOT NULL DROP TABLE [dbo].[ChatPresences];
            IF OBJECT_ID(N'dbo.ChatConversations', N'U') IS NOT NULL DROP TABLE [dbo].[ChatConversations];
            IF OBJECT_ID(N'dbo.ChatSignals', N'U') IS NOT NULL DROP TABLE [dbo].[ChatSignals];
            """);
    }
}
