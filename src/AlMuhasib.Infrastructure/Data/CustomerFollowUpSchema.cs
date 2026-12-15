namespace AlMuhasib.Infrastructure.Data;

/// <summary>
/// جدول متابعات الزبائن. العبارة آمنة لإعادة التشغيل على كل الأجهزة المتصلة بالقاعدة.
/// </summary>
public static class CustomerFollowUpSchema
{
    public const string EnsureSql = """
        IF OBJECT_ID(N'dbo.CustomerFollowUps', N'U') IS NULL
        BEGIN
            CREATE TABLE [dbo].[CustomerFollowUps] (
                [Id] int NOT NULL IDENTITY,
                [CustomerId] int NOT NULL,
                [Kind] nvarchar(30) NOT NULL,
                [Status] nvarchar(20) NOT NULL,
                [Priority] nvarchar(20) NOT NULL,
                [Body] nvarchar(2000) NOT NULL,
                [ReminderAt] datetime2 NULL,
                [AssignedUserId] int NOT NULL,
                [CreatedByUserId] int NOT NULL,
                [DueAmount] decimal(18,2) NULL,
                [DocumentKind] nvarchar(30) NOT NULL,
                [DocumentReference] nvarchar(100) NULL,
                [LinkedUserTaskId] int NULL,
                [CompletedAt] datetime2 NULL,
                [CompletedByUserId] int NULL,
                [BranchId] int NOT NULL,
                [SyncId] uniqueidentifier NOT NULL,
                [CreatedAt] datetime2 NOT NULL,
                [CreatedBy] nvarchar(100) NOT NULL,
                [UpdatedAt] datetime2 NULL,
                [UpdatedBy] nvarchar(100) NULL,
                [IsDeleted] bit NOT NULL CONSTRAINT [DF_CustomerFollowUps_IsDeleted] DEFAULT (0),
                [DeletedAt] datetime2 NULL,
                [DeletedBy] nvarchar(100) NULL,
                [RowVersion] rowversion NOT NULL,
                CONSTRAINT [PK_CustomerFollowUps] PRIMARY KEY ([Id]),
                CONSTRAINT [FK_CustomerFollowUps_Branches_BranchId] FOREIGN KEY ([BranchId]) REFERENCES [dbo].[Branches] ([Id]) ON DELETE NO ACTION,
                CONSTRAINT [FK_CustomerFollowUps_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [dbo].[Customers] ([Id]) ON DELETE NO ACTION,
                CONSTRAINT [FK_CustomerFollowUps_Users_AssignedUserId] FOREIGN KEY ([AssignedUserId]) REFERENCES [dbo].[Users] ([Id]) ON DELETE NO ACTION,
                CONSTRAINT [FK_CustomerFollowUps_Users_CreatedByUserId] FOREIGN KEY ([CreatedByUserId]) REFERENCES [dbo].[Users] ([Id]) ON DELETE NO ACTION,
                CONSTRAINT [FK_CustomerFollowUps_Users_CompletedByUserId] FOREIGN KEY ([CompletedByUserId]) REFERENCES [dbo].[Users] ([Id]) ON DELETE NO ACTION,
                CONSTRAINT [FK_CustomerFollowUps_UserTasks_LinkedUserTaskId] FOREIGN KEY ([LinkedUserTaskId]) REFERENCES [dbo].[UserTasks] ([Id]) ON DELETE SET NULL
            );
            CREATE INDEX [IX_CustomerFollowUps_CustomerId_IsDeleted] ON [dbo].[CustomerFollowUps] ([CustomerId], [IsDeleted]);
            CREATE INDEX [IX_CustomerFollowUps_AssignedUserId_Status] ON [dbo].[CustomerFollowUps] ([AssignedUserId], [Status]);
            CREATE INDEX [IX_CustomerFollowUps_Status_ReminderAt] ON [dbo].[CustomerFollowUps] ([Status], [ReminderAt]);
            CREATE INDEX [IX_CustomerFollowUps_BranchId] ON [dbo].[CustomerFollowUps] ([BranchId]);
            CREATE INDEX [IX_CustomerFollowUps_IsDeleted] ON [dbo].[CustomerFollowUps] ([IsDeleted]);
            CREATE INDEX [IX_CustomerFollowUps_SyncId] ON [dbo].[CustomerFollowUps] ([SyncId]);
        END
        """;
}
