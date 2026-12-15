namespace AlMuhasib.Infrastructure.Services;

/// <summary>إنشاء جداول الأرشيف بشكل آمن إذا لم تكن موجودة.</summary>
public static class DocumentArchiveSchemaSql
{
    public const string CreateTables = """
        IF OBJECT_ID(N'dbo.DocumentArchiveSettings', N'U') IS NULL
        BEGIN
            CREATE TABLE [dbo].[DocumentArchiveSettings]
            (
                [Id] int NOT NULL,
                [StorageRoot] nvarchar(1000) NOT NULL CONSTRAINT [DF_DocumentArchiveSettings_StorageRoot] DEFAULT (N''),
                [PreviousStorageRoot] nvarchar(1000) NULL,
                [MaxFileSizeMb] int NOT NULL CONSTRAINT [DF_DocumentArchiveSettings_MaxFileSizeMb] DEFAULT (25),
                [SyncId] uniqueidentifier NOT NULL CONSTRAINT [DF_DocumentArchiveSettings_SyncId] DEFAULT (NEWID()),
                [CreatedAt] datetime2 NOT NULL,
                [CreatedBy] nvarchar(100) NOT NULL,
                [UpdatedAt] datetime2 NULL,
                [UpdatedBy] nvarchar(100) NULL,
                [IsDeleted] bit NOT NULL CONSTRAINT [DF_DocumentArchiveSettings_IsDeleted] DEFAULT (0),
                [DeletedAt] datetime2 NULL,
                [DeletedBy] nvarchar(100) NULL,
                [RowVersion] rowversion NOT NULL,
                CONSTRAINT [PK_DocumentArchiveSettings] PRIMARY KEY ([Id])
            );
            CREATE UNIQUE INDEX [IX_DocumentArchiveSettings_SyncId] ON [dbo].[DocumentArchiveSettings]([SyncId]);
            CREATE INDEX [IX_DocumentArchiveSettings_IsDeleted] ON [dbo].[DocumentArchiveSettings]([IsDeleted]);
        END

        IF OBJECT_ID(N'dbo.ArchivedDocuments', N'U') IS NULL
           AND OBJECT_ID(N'dbo.Branches', N'U') IS NOT NULL
        BEGIN
            CREATE TABLE [dbo].[ArchivedDocuments]
            (
                [Id] int NOT NULL IDENTITY(1,1),
                [BranchId] int NOT NULL,
                [CustomerId] int NULL,
                [SupplierId] int NULL,
                [InvoiceId] int NULL,
                [Title] nvarchar(200) NOT NULL,
                [Description] nvarchar(1000) NULL,
                [Category] int NOT NULL,
                [OriginalFileName] nvarchar(260) NOT NULL,
                [RelativePath] nvarchar(500) NOT NULL,
                [ThumbnailRelativePath] nvarchar(500) NULL,
                [ContentType] nvarchar(100) NOT NULL,
                [Extension] nvarchar(16) NOT NULL,
                [SizeBytes] bigint NOT NULL,
                [Sha256] nvarchar(64) NOT NULL,
                [IsSuperseded] bit NOT NULL CONSTRAINT [DF_ArchivedDocuments_IsSuperseded] DEFAULT (0),
                [ReplacesDocumentId] int NULL,
                [SupersededById] int NULL,
                [SyncId] uniqueidentifier NOT NULL CONSTRAINT [DF_ArchivedDocuments_SyncId] DEFAULT (NEWID()),
                [CreatedAt] datetime2 NOT NULL,
                [CreatedBy] nvarchar(100) NOT NULL,
                [UpdatedAt] datetime2 NULL,
                [UpdatedBy] nvarchar(100) NULL,
                [IsDeleted] bit NOT NULL CONSTRAINT [DF_ArchivedDocuments_IsDeleted] DEFAULT (0),
                [DeletedAt] datetime2 NULL,
                [DeletedBy] nvarchar(100) NULL,
                [RowVersion] rowversion NOT NULL,
                CONSTRAINT [PK_ArchivedDocuments] PRIMARY KEY ([Id]),
                CONSTRAINT [FK_ArchivedDocuments_Branches_BranchId] FOREIGN KEY ([BranchId]) REFERENCES [dbo].[Branches]([Id]) ON DELETE NO ACTION,
                CONSTRAINT [FK_ArchivedDocuments_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [dbo].[Customers]([Id]) ON DELETE NO ACTION,
                CONSTRAINT [FK_ArchivedDocuments_Suppliers_SupplierId] FOREIGN KEY ([SupplierId]) REFERENCES [dbo].[Suppliers]([Id]) ON DELETE NO ACTION,
                CONSTRAINT [FK_ArchivedDocuments_Invoices_InvoiceId] FOREIGN KEY ([InvoiceId]) REFERENCES [dbo].[Invoices]([Id]) ON DELETE NO ACTION,
                CONSTRAINT [CK_ArchivedDocuments_Owner] CHECK ([CustomerId] IS NOT NULL OR [SupplierId] IS NOT NULL OR [InvoiceId] IS NOT NULL)
            );
            CREATE INDEX [IX_ArchivedDocuments_BranchId] ON [dbo].[ArchivedDocuments]([BranchId]);
            CREATE INDEX [IX_ArchivedDocuments_CustomerId] ON [dbo].[ArchivedDocuments]([CustomerId]);
            CREATE INDEX [IX_ArchivedDocuments_SupplierId] ON [dbo].[ArchivedDocuments]([SupplierId]);
            CREATE INDEX [IX_ArchivedDocuments_InvoiceId] ON [dbo].[ArchivedDocuments]([InvoiceId]);
            CREATE INDEX [IX_ArchivedDocuments_Category] ON [dbo].[ArchivedDocuments]([Category]);
            CREATE INDEX [IX_ArchivedDocuments_IsSuperseded] ON [dbo].[ArchivedDocuments]([IsSuperseded]);
            CREATE INDEX [IX_ArchivedDocuments_IsDeleted] ON [dbo].[ArchivedDocuments]([IsDeleted]);
            CREATE UNIQUE INDEX [IX_ArchivedDocuments_SyncId] ON [dbo].[ArchivedDocuments]([SyncId]);
        END
        """;
}
