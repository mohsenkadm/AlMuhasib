namespace AlMuhasib.Infrastructure.Data;

/// <summary>
/// توسيع جدول المهام الحالي والجداول التابعة. كل عبارة دفعة مستقلة وقابلة لإعادة التشغيل.
/// SQL Server يترجم الدفعة قبل تنفيذها، لذلك لا يجوز إضافة عمود أو جدول ثم استخدامه في نفس الدفعة.
/// </summary>
public static class UserTaskSchema
{
    public const string MigrationId = "20261206143000_ExtendUserTasksForAssignment";

    public static IReadOnlyList<string> Statements { get; } =
    [
        """
        IF COL_LENGTH(N'dbo.UserTasks', N'StartDate') IS NULL
            ALTER TABLE [dbo].[UserTasks] ADD [StartDate] datetime2 NULL;
        IF COL_LENGTH(N'dbo.UserTasks', N'Priority') IS NULL
            ALTER TABLE [dbo].[UserTasks] ADD [Priority] nvarchar(20) NOT NULL
                CONSTRAINT [DF_UserTasks_Priority] DEFAULT (N'Normal');
        IF COL_LENGTH(N'dbo.UserTasks', N'ProgressPercent') IS NULL
            ALTER TABLE [dbo].[UserTasks] ADD [ProgressPercent] int NOT NULL
                CONSTRAINT [DF_UserTasks_ProgressPercent] DEFAULT (0);
        IF COL_LENGTH(N'dbo.UserTasks', N'Recurrence') IS NULL
            ALTER TABLE [dbo].[UserTasks] ADD [Recurrence] nvarchar(20) NOT NULL
                CONSTRAINT [DF_UserTasks_Recurrence] DEFAULT (N'None');
        IF COL_LENGTH(N'dbo.UserTasks', N'ReminderLeadDays') IS NULL
            ALTER TABLE [dbo].[UserTasks] ADD [ReminderLeadDays] int NOT NULL
                CONSTRAINT [DF_UserTasks_ReminderLeadDays] DEFAULT (1);
        IF COL_LENGTH(N'dbo.UserTasks', N'NextReminderAt') IS NULL
            ALTER TABLE [dbo].[UserTasks] ADD [NextReminderAt] datetime2 NULL;
        IF COL_LENGTH(N'dbo.UserTasks', N'LastReminderAt') IS NULL
            ALTER TABLE [dbo].[UserTasks] ADD [LastReminderAt] datetime2 NULL;
        IF COL_LENGTH(N'dbo.UserTasks', N'DueSoonNotifiedAt') IS NULL
            ALTER TABLE [dbo].[UserTasks] ADD [DueSoonNotifiedAt] datetime2 NULL;
        IF COL_LENGTH(N'dbo.UserTasks', N'OverdueNotifiedAt') IS NULL
            ALTER TABLE [dbo].[UserTasks] ADD [OverdueNotifiedAt] datetime2 NULL;
        IF COL_LENGTH(N'dbo.UserTasks', N'KeepInWorkflowWhenLate') IS NULL
            ALTER TABLE [dbo].[UserTasks] ADD [KeepInWorkflowWhenLate] bit NOT NULL
                CONSTRAINT [DF_UserTasks_KeepInWorkflowWhenLate] DEFAULT (0);
        IF COL_LENGTH(N'dbo.UserTasks', N'RecurrenceSpawned') IS NULL
            ALTER TABLE [dbo].[UserTasks] ADD [RecurrenceSpawned] bit NOT NULL
                CONSTRAINT [DF_UserTasks_RecurrenceSpawned] DEFAULT (0);
        IF COL_LENGTH(N'dbo.UserTasks', N'LinkKind') IS NULL
            ALTER TABLE [dbo].[UserTasks] ADD [LinkKind] nvarchar(20) NOT NULL
                CONSTRAINT [DF_UserTasks_LinkKind] DEFAULT (N'None');
        IF COL_LENGTH(N'dbo.UserTasks', N'CustomerId') IS NULL
            ALTER TABLE [dbo].[UserTasks] ADD [CustomerId] int NULL;
        IF COL_LENGTH(N'dbo.UserTasks', N'SupplierId') IS NULL
            ALTER TABLE [dbo].[UserTasks] ADD [SupplierId] int NULL;
        IF COL_LENGTH(N'dbo.UserTasks', N'InvoiceId') IS NULL
            ALTER TABLE [dbo].[UserTasks] ADD [InvoiceId] int NULL;
        IF COL_LENGTH(N'dbo.UserTasks', N'OperationReference') IS NULL
            ALTER TABLE [dbo].[UserTasks] ADD [OperationReference] nvarchar(300) NULL;
        IF COL_LENGTH(N'dbo.UserTasks', N'LinkLabel') IS NULL
            ALTER TABLE [dbo].[UserTasks] ADD [LinkLabel] nvarchar(300) NULL;
        """,
        """
        IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_UserTasks_DueDate' AND object_id = OBJECT_ID(N'dbo.UserTasks'))
            CREATE INDEX [IX_UserTasks_DueDate] ON [dbo].[UserTasks]([DueDate]);
        IF COL_LENGTH(N'dbo.UserTasks', N'NextReminderAt') IS NOT NULL
           AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_UserTasks_NextReminderAt' AND object_id = OBJECT_ID(N'dbo.UserTasks'))
            CREATE INDEX [IX_UserTasks_NextReminderAt] ON [dbo].[UserTasks]([NextReminderAt]);
        """,
        """
        IF OBJECT_ID(N'dbo.UserTaskAssignees', N'U') IS NULL
        BEGIN
            CREATE TABLE [dbo].[UserTaskAssignees] (
                [Id] int NOT NULL IDENTITY,
                [TaskId] int NOT NULL,
                [UserId] int NOT NULL,
                [SyncId] uniqueidentifier NOT NULL CONSTRAINT [DF_UserTaskAssignees_SyncId] DEFAULT (NEWID()),
                [CreatedAt] datetime2 NOT NULL,
                [CreatedBy] nvarchar(100) NOT NULL,
                [UpdatedAt] datetime2 NULL,
                [UpdatedBy] nvarchar(100) NULL,
                [IsDeleted] bit NOT NULL,
                [DeletedAt] datetime2 NULL,
                [DeletedBy] nvarchar(100) NULL,
                [RowVersion] rowversion NOT NULL,
                CONSTRAINT [PK_UserTaskAssignees] PRIMARY KEY ([Id]),
                CONSTRAINT [FK_UserTaskAssignees_UserTasks_TaskId] FOREIGN KEY ([TaskId]) REFERENCES [dbo].[UserTasks]([Id]) ON DELETE CASCADE,
                CONSTRAINT [FK_UserTaskAssignees_Users_UserId] FOREIGN KEY ([UserId]) REFERENCES [dbo].[Users]([Id])
            );
            CREATE UNIQUE INDEX [IX_UserTaskAssignees_TaskId_UserId] ON [dbo].[UserTaskAssignees]([TaskId], [UserId]) WHERE [IsDeleted] = 0;
            CREATE INDEX [IX_UserTaskAssignees_IsDeleted] ON [dbo].[UserTaskAssignees]([IsDeleted]);
            CREATE INDEX [IX_UserTaskAssignees_SyncId] ON [dbo].[UserTaskAssignees]([SyncId]);
        END
        """,
        """
        IF OBJECT_ID(N'dbo.UserTaskActivities', N'U') IS NULL
        BEGIN
            CREATE TABLE [dbo].[UserTaskActivities] (
                [Id] int NOT NULL IDENTITY,
                [TaskId] int NOT NULL,
                [UserId] int NOT NULL,
                [Kind] nvarchar(30) NOT NULL,
                [Message] nvarchar(2000) NOT NULL,
                [SyncId] uniqueidentifier NOT NULL CONSTRAINT [DF_UserTaskActivities_SyncId] DEFAULT (NEWID()),
                [CreatedAt] datetime2 NOT NULL,
                [CreatedBy] nvarchar(100) NOT NULL,
                [UpdatedAt] datetime2 NULL,
                [UpdatedBy] nvarchar(100) NULL,
                [IsDeleted] bit NOT NULL,
                [DeletedAt] datetime2 NULL,
                [DeletedBy] nvarchar(100) NULL,
                [RowVersion] rowversion NOT NULL,
                CONSTRAINT [PK_UserTaskActivities] PRIMARY KEY ([Id]),
                CONSTRAINT [FK_UserTaskActivities_UserTasks_TaskId] FOREIGN KEY ([TaskId]) REFERENCES [dbo].[UserTasks]([Id]) ON DELETE CASCADE,
                CONSTRAINT [FK_UserTaskActivities_Users_UserId] FOREIGN KEY ([UserId]) REFERENCES [dbo].[Users]([Id])
            );
            CREATE INDEX [IX_UserTaskActivities_TaskId_CreatedAt] ON [dbo].[UserTaskActivities]([TaskId], [CreatedAt]);
            CREATE INDEX [IX_UserTaskActivities_IsDeleted] ON [dbo].[UserTaskActivities]([IsDeleted]);
            CREATE INDEX [IX_UserTaskActivities_SyncId] ON [dbo].[UserTaskActivities]([SyncId]);
        END
        """,
        """
        IF OBJECT_ID(N'dbo.UserTaskAttachments', N'U') IS NULL
        BEGIN
            CREATE TABLE [dbo].[UserTaskAttachments] (
                [Id] int NOT NULL IDENTITY,
                [TaskId] int NOT NULL,
                [FileName] nvarchar(260) NOT NULL,
                [ContentType] nvarchar(120) NOT NULL,
                [SizeBytes] bigint NOT NULL,
                [FileContent] varbinary(max) NOT NULL,
                [SyncId] uniqueidentifier NOT NULL CONSTRAINT [DF_UserTaskAttachments_SyncId] DEFAULT (NEWID()),
                [CreatedAt] datetime2 NOT NULL,
                [CreatedBy] nvarchar(100) NOT NULL,
                [UpdatedAt] datetime2 NULL,
                [UpdatedBy] nvarchar(100) NULL,
                [IsDeleted] bit NOT NULL,
                [DeletedAt] datetime2 NULL,
                [DeletedBy] nvarchar(100) NULL,
                [RowVersion] rowversion NOT NULL,
                CONSTRAINT [PK_UserTaskAttachments] PRIMARY KEY ([Id]),
                CONSTRAINT [FK_UserTaskAttachments_UserTasks_TaskId] FOREIGN KEY ([TaskId]) REFERENCES [dbo].[UserTasks]([Id]) ON DELETE CASCADE
            );
            CREATE INDEX [IX_UserTaskAttachments_TaskId] ON [dbo].[UserTaskAttachments]([TaskId]);
            CREATE INDEX [IX_UserTaskAttachments_IsDeleted] ON [dbo].[UserTaskAttachments]([IsDeleted]);
            CREATE INDEX [IX_UserTaskAttachments_SyncId] ON [dbo].[UserTaskAttachments]([SyncId]);
        END
        """,
        """
        IF OBJECT_ID(N'dbo.UserTaskNotices', N'U') IS NULL
        BEGIN
            CREATE TABLE [dbo].[UserTaskNotices] (
                [Id] int NOT NULL IDENTITY,
                [TaskId] int NOT NULL,
                [RecipientUserId] int NOT NULL,
                [Kind] nvarchar(20) NOT NULL,
                [Bucket] nvarchar(40) NOT NULL,
                [Title] nvarchar(200) NOT NULL,
                [Message] nvarchar(500) NOT NULL,
                [IsRead] bit NOT NULL,
                [ReadAt] datetime2 NULL,
                [SyncId] uniqueidentifier NOT NULL CONSTRAINT [DF_UserTaskNotices_SyncId] DEFAULT (NEWID()),
                [CreatedAt] datetime2 NOT NULL,
                [CreatedBy] nvarchar(100) NOT NULL,
                [UpdatedAt] datetime2 NULL,
                [UpdatedBy] nvarchar(100) NULL,
                [IsDeleted] bit NOT NULL,
                [DeletedAt] datetime2 NULL,
                [DeletedBy] nvarchar(100) NULL,
                [RowVersion] rowversion NOT NULL,
                CONSTRAINT [PK_UserTaskNotices] PRIMARY KEY ([Id]),
                CONSTRAINT [FK_UserTaskNotices_UserTasks_TaskId] FOREIGN KEY ([TaskId]) REFERENCES [dbo].[UserTasks]([Id]) ON DELETE CASCADE,
                CONSTRAINT [FK_UserTaskNotices_Users_RecipientUserId] FOREIGN KEY ([RecipientUserId]) REFERENCES [dbo].[Users]([Id])
            );
            CREATE UNIQUE INDEX [IX_UserTaskNotices_Task_Recipient_Kind_Bucket]
                ON [dbo].[UserTaskNotices]([TaskId], [RecipientUserId], [Kind], [Bucket]) WHERE [IsDeleted] = 0;
            CREATE INDEX [IX_UserTaskNotices_RecipientUserId_IsRead] ON [dbo].[UserTaskNotices]([RecipientUserId], [IsRead]);
            CREATE INDEX [IX_UserTaskNotices_IsDeleted] ON [dbo].[UserTaskNotices]([IsDeleted]);
            CREATE INDEX [IX_UserTaskNotices_SyncId] ON [dbo].[UserTaskNotices]([SyncId]);
        END
        """,
        """
        IF OBJECT_ID(N'dbo.UserTaskAssignees', N'U') IS NOT NULL
        BEGIN
            INSERT INTO [dbo].[UserTaskAssignees] ([TaskId], [UserId], [SyncId], [CreatedAt], [CreatedBy], [IsDeleted])
            SELECT t.[Id], t.[UserId], NEWID(), SYSUTCDATETIME(),
                   LEFT(ISNULL(NULLIF(t.[CreatedBy], N''), N'system'), 100), 0
            FROM [dbo].[UserTasks] t
            INNER JOIN [dbo].[Users] u ON u.[Id] = t.[UserId]
            WHERE NOT EXISTS (
                SELECT 1 FROM [dbo].[UserTaskAssignees] a
                WHERE a.[TaskId] = t.[Id] AND a.[UserId] = t.[UserId] AND a.[IsDeleted] = 0);
        END
        """,
        """
        IF COL_LENGTH(N'dbo.UserTasks', N'ProgressPercent') IS NOT NULL
            UPDATE [dbo].[UserTasks]
            SET [ProgressPercent] = 100
            WHERE [Status] = N'Completed' AND [ProgressPercent] < 100;
        """
    ];

    /// <summary>
    /// يُستخدم فقط من إصلاح المخطط بعد نجاح العبارات، إذا تجاوز EF تسجيل المايكريشن.
    /// </summary>
    public const string StampHistorySql = """
        IF OBJECT_ID(N'dbo.__EFMigrationsHistory', N'U') IS NOT NULL
           AND OBJECT_ID(N'dbo.UserTaskAssignees', N'U') IS NOT NULL
           AND OBJECT_ID(N'dbo.UserTaskActivities', N'U') IS NOT NULL
           AND OBJECT_ID(N'dbo.UserTaskAttachments', N'U') IS NOT NULL
           AND OBJECT_ID(N'dbo.UserTaskNotices', N'U') IS NOT NULL
           AND COL_LENGTH(N'dbo.UserTasks', N'ProgressPercent') IS NOT NULL
           AND COL_LENGTH(N'dbo.UserTasks', N'LinkLabel') IS NOT NULL
           AND NOT EXISTS (
                SELECT 1 FROM [dbo].[__EFMigrationsHistory]
                WHERE [MigrationId] = N'20261206143000_ExtendUserTasksForAssignment')
        BEGIN
            INSERT INTO [dbo].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
            VALUES (N'20261206143000_ExtendUserTasksForAssignment', N'10.0.12');
        END
        """;
}
