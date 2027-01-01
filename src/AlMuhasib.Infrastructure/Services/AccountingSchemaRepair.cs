using AlMuhasib.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AlMuhasib.Infrastructure.Services;

/// <summary>
/// Idempotent schema repairs for accounting DB after EF migrations.
/// Covers edge cases where migration history exists but columns are missing
/// (restored backup, partial deploy, branch server not migrated).
/// </summary>
public static class AccountingSchemaRepair
{
    public static async Task ApplyAsync(AppDbContext db, CancellationToken cancellationToken = default)
    {
        await TryExecAsync(db, """
            IF COL_LENGTH(N'dbo.Vouchers', N'SyncId') IS NULL
            BEGIN
                ALTER TABLE [dbo].[Vouchers] ADD [SyncId] uniqueidentifier NOT NULL
                    CONSTRAINT [DF_Vouchers_SyncId] DEFAULT (NEWID());
            END
            """, cancellationToken);

        await TryExecAsync(db, """
            IF COL_LENGTH(N'dbo.Vouchers', N'RowVersion') IS NULL
                ALTER TABLE [dbo].[Vouchers] ADD [RowVersion] rowversion NOT NULL;
            """, cancellationToken);

        await TryExecAsync(db, """
            UPDATE [dbo].[Vouchers]
            SET [SyncId] = NEWID()
            WHERE [SyncId] = '00000000-0000-0000-0000-000000000000';
            """, cancellationToken);

        await TryExecAsync(db, """
            IF COL_LENGTH(N'dbo.Vouchers', N'InvoiceId') IS NULL
                ALTER TABLE [dbo].[Vouchers] ADD [InvoiceId] int NULL;
            IF COL_LENGTH(N'dbo.Vouchers', N'InstallmentId') IS NULL
                ALTER TABLE [dbo].[Vouchers] ADD [InstallmentId] int NULL;
            IF COL_LENGTH(N'dbo.Vouchers', N'IsReconciled') IS NULL
                ALTER TABLE [dbo].[Vouchers] ADD [IsReconciled] bit NOT NULL
                    CONSTRAINT [DF_Vouchers_IsReconciled] DEFAULT (0);
            IF COL_LENGTH(N'dbo.Vouchers', N'ReconciledAt') IS NULL
                ALTER TABLE [dbo].[Vouchers] ADD [ReconciledAt] datetime2 NULL;
            IF COL_LENGTH(N'dbo.Vouchers', N'ReconciledBy') IS NULL
                ALTER TABLE [dbo].[Vouchers] ADD [ReconciledBy] nvarchar(100) NULL;
            """, cancellationToken);

        await TryExecAsync(db, Data.Migrations.VoucherSettlementSchema.EnsureSql, cancellationToken);

        await TryExecAsync(db, """
            IF COL_LENGTH(N'dbo.BusinessSettings', N'PeriodLockEnabled') IS NULL
                ALTER TABLE [dbo].[BusinessSettings] ADD [PeriodLockEnabled] bit NOT NULL
                    CONSTRAINT [DF_BusinessSettings_PeriodLockEnabled] DEFAULT (0);
            IF COL_LENGTH(N'dbo.BusinessSettings', N'LockedThroughDate') IS NULL
                ALTER TABLE [dbo].[BusinessSettings] ADD [LockedThroughDate] datetime2 NULL;
            """, cancellationToken);

        await TryExecAsync(db, """
            IF COL_LENGTH(N'dbo.Invoices', N'PaidAmount') IS NULL
                ALTER TABLE [dbo].[Invoices] ADD [PaidAmount] decimal(18,2) NOT NULL
                    CONSTRAINT [DF_Invoices_PaidAmount] DEFAULT (0);
            IF COL_LENGTH(N'dbo.Invoices', N'RemainingAmount') IS NULL
                ALTER TABLE [dbo].[Invoices] ADD [RemainingAmount] decimal(18,2) NOT NULL
                    CONSTRAINT [DF_Invoices_RemainingAmount] DEFAULT (0);
            IF COL_LENGTH(N'dbo.Invoices', N'IsCreditPaid') IS NULL
                ALTER TABLE [dbo].[Invoices] ADD [IsCreditPaid] bit NOT NULL
                    CONSTRAINT [DF_Invoices_IsCreditPaid] DEFAULT (0);
            IF COL_LENGTH(N'dbo.Invoices', N'RelatedInvoiceId') IS NULL
                ALTER TABLE [dbo].[Invoices] ADD [RelatedInvoiceId] int NULL;
            """, cancellationToken);

        await TryExecAsync(db, """
            IF OBJECT_ID(N'dbo.ProductPrices', N'U') IS NOT NULL
            BEGIN
                IF COL_LENGTH(N'dbo.ProductPrices', N'SalePriceUsd') IS NULL
                    ALTER TABLE [dbo].[ProductPrices] ADD [SalePriceUsd] decimal(18,2) NOT NULL
                        CONSTRAINT [DF_ProductPrices_SalePriceUsd] DEFAULT (0);
                IF COL_LENGTH(N'dbo.ProductPrices', N'PurchasePriceUsd') IS NULL
                    ALTER TABLE [dbo].[ProductPrices] ADD [PurchasePriceUsd] decimal(18,2) NOT NULL
                        CONSTRAINT [DF_ProductPrices_PurchasePriceUsd] DEFAULT (0);
            END
            """, cancellationToken);

        // Category POS color + visibility (idempotent safety net).
        await TryExecAsync(db, """
            IF OBJECT_ID(N'dbo.Categories', N'U') IS NOT NULL
            BEGIN
                IF COL_LENGTH(N'dbo.Categories', N'ShowInCashier') IS NULL
                    ALTER TABLE [dbo].[Categories] ADD [ShowInCashier] bit NOT NULL
                        CONSTRAINT [DF_Categories_ShowInCashier] DEFAULT (1);
                IF COL_LENGTH(N'dbo.Categories', N'PosColorKey') IS NULL
                    ALTER TABLE [dbo].[Categories] ADD [PosColorKey] nvarchar(32) NULL;
            END
            """, cancellationToken);

        // Multi-Branch safety net (idempotent): ensure Main branch + user links exist after migrate.
        await TryExecAsync(db, """
            IF OBJECT_ID(N'dbo.Branches', N'U') IS NOT NULL
               AND NOT EXISTS (SELECT 1 FROM [dbo].[Branches] WHERE [Code] = N'MAIN' AND [IsDeleted] = 0)
            BEGIN
                INSERT INTO [dbo].[Branches]
                    ([Name], [Code], [IsActive], [IsMain], [SyncId], [CreatedAt], [CreatedBy], [IsDeleted])
                VALUES (N'الفرع الرئيسي', N'MAIN', 1, 1, NEWID(), SYSUTCDATETIME(), N'System', 0);
            END
            """, cancellationToken);

        // اربط بالفرع الرئيسي فقط المستخدمين بلا أي ربط — لا تُعد إدراج MAIN لمن مربوط بفرع آخر.
        await TryExecAsync(db, """
            IF OBJECT_ID(N'dbo.UserBranches', N'U') IS NOT NULL
               AND OBJECT_ID(N'dbo.Branches', N'U') IS NOT NULL
            BEGIN
                INSERT INTO [dbo].[UserBranches] ([UserId], [BranchId], [IsDefault], [CreatedAt])
                SELECT u.[Id], b.[Id], 1, SYSUTCDATETIME()
                FROM [dbo].[Users] u
                CROSS JOIN (SELECT TOP 1 [Id] FROM [dbo].[Branches] WHERE [IsMain] = 1 AND [IsDeleted] = 0) b
                WHERE u.[IsDeleted] = 0
                  AND NOT EXISTS (
                      SELECT 1 FROM [dbo].[UserBranches] ub
                      WHERE ub.[UserId] = u.[Id]);
            END
            """, cancellationToken);

        // ProductBranches: table + one-time backfill فقط للمنتجات بلا أي ربط.
        // مهم: لا نُكمل الفروع الناقصة لمنتج مرتبط مسبقاً — وإلا يُعاد ربط «كل الفروع»
        // بعد اختيار فرع واحد عند كل تشغيل لـ SchemaRepair/Migrate.
        await TryExecAsync(db, """
            IF OBJECT_ID(N'dbo.ProductBranches', N'U') IS NULL
               AND OBJECT_ID(N'dbo.Products', N'U') IS NOT NULL
               AND OBJECT_ID(N'dbo.Branches', N'U') IS NOT NULL
            BEGIN
                CREATE TABLE [dbo].[ProductBranches] (
                    [Id] int NOT NULL IDENTITY(1,1),
                    [ProductId] int NOT NULL,
                    [BranchId] int NOT NULL,
                    [CreatedAt] datetime2 NOT NULL CONSTRAINT [DF_ProductBranches_CreatedAt] DEFAULT (SYSUTCDATETIME()),
                    CONSTRAINT [PK_ProductBranches] PRIMARY KEY ([Id]),
                    CONSTRAINT [FK_ProductBranches_Products_ProductId] FOREIGN KEY ([ProductId]) REFERENCES [dbo].[Products]([Id]) ON DELETE CASCADE,
                    CONSTRAINT [FK_ProductBranches_Branches_BranchId] FOREIGN KEY ([BranchId]) REFERENCES [dbo].[Branches]([Id]) ON DELETE NO ACTION
                );
                CREATE UNIQUE INDEX [IX_ProductBranches_ProductId_BranchId] ON [dbo].[ProductBranches]([ProductId], [BranchId]);
                CREATE INDEX [IX_ProductBranches_BranchId] ON [dbo].[ProductBranches]([BranchId]);
            END
            """, cancellationToken);

        await TryExecAsync(db, """
            IF OBJECT_ID(N'dbo.ProductBranches', N'U') IS NOT NULL
               AND OBJECT_ID(N'dbo.Products', N'U') IS NOT NULL
               AND OBJECT_ID(N'dbo.Branches', N'U') IS NOT NULL
            BEGIN
                INSERT INTO [dbo].[ProductBranches] ([ProductId], [BranchId], [CreatedAt])
                SELECT p.[Id], b.[Id], SYSUTCDATETIME()
                FROM [dbo].[Products] p
                CROSS JOIN [dbo].[Branches] b
                WHERE p.[IsDeleted] = 0
                  AND b.[IsDeleted] = 0
                  AND b.[IsActive] = 1
                  AND NOT EXISTS (
                      SELECT 1 FROM [dbo].[ProductBranches] pb
                      WHERE pb.[ProductId] = p.[Id]);
            END
            """, cancellationToken);

        // CategoryBranches: table + one-time backfill فقط للأصناف بلا أي ربط.
        await TryExecAsync(db, """
            IF OBJECT_ID(N'dbo.CategoryBranches', N'U') IS NULL
               AND OBJECT_ID(N'dbo.Categories', N'U') IS NOT NULL
               AND OBJECT_ID(N'dbo.Branches', N'U') IS NOT NULL
            BEGIN
                CREATE TABLE [dbo].[CategoryBranches] (
                    [Id] int NOT NULL IDENTITY(1,1),
                    [CategoryId] int NOT NULL,
                    [BranchId] int NOT NULL,
                    [CreatedAt] datetime2 NOT NULL CONSTRAINT [DF_CategoryBranches_CreatedAt] DEFAULT (SYSUTCDATETIME()),
                    CONSTRAINT [PK_CategoryBranches] PRIMARY KEY ([Id]),
                    CONSTRAINT [FK_CategoryBranches_Categories_CategoryId] FOREIGN KEY ([CategoryId]) REFERENCES [dbo].[Categories]([Id]) ON DELETE CASCADE,
                    CONSTRAINT [FK_CategoryBranches_Branches_BranchId] FOREIGN KEY ([BranchId]) REFERENCES [dbo].[Branches]([Id]) ON DELETE NO ACTION
                );
                CREATE UNIQUE INDEX [IX_CategoryBranches_CategoryId_BranchId] ON [dbo].[CategoryBranches]([CategoryId], [BranchId]);
                CREATE INDEX [IX_CategoryBranches_BranchId] ON [dbo].[CategoryBranches]([BranchId]);
            END
            """, cancellationToken);

        await TryExecAsync(db, """
            IF OBJECT_ID(N'dbo.CategoryBranches', N'U') IS NOT NULL
               AND OBJECT_ID(N'dbo.Categories', N'U') IS NOT NULL
               AND OBJECT_ID(N'dbo.Branches', N'U') IS NOT NULL
            BEGIN
                INSERT INTO [dbo].[CategoryBranches] ([CategoryId], [BranchId], [CreatedAt])
                SELECT c.[Id], b.[Id], SYSUTCDATETIME()
                FROM [dbo].[Categories] c
                CROSS JOIN [dbo].[Branches] b
                WHERE c.[IsDeleted] = 0
                  AND b.[IsDeleted] = 0
                  AND b.[IsActive] = 1
                  AND NOT EXISTS (
                      SELECT 1 FROM [dbo].[CategoryBranches] cb
                      WHERE cb.[CategoryId] = c.[Id]);
            END
            """, cancellationToken);

        await TryExecAsync(db, """
            IF COL_LENGTH(N'dbo.InvoiceItems', N'WarrantyEndDate') IS NULL
                ALTER TABLE [dbo].[InvoiceItems] ADD [WarrantyEndDate] datetime2 NULL;
            """, cancellationToken);

        await TryExecAsync(db, """
            IF OBJECT_ID(N'dbo.MaintenanceRecords', N'U') IS NULL
               AND OBJECT_ID(N'dbo.Customers', N'U') IS NOT NULL
               AND OBJECT_ID(N'dbo.Branches', N'U') IS NOT NULL
            BEGIN
                CREATE TABLE [dbo].[MaintenanceRecords] (
                    [Id] int NOT NULL IDENTITY(1,1),
                    [SyncId] uniqueidentifier NOT NULL CONSTRAINT [DF_MaintenanceRecords_SyncId] DEFAULT (NEWID()),
                    [CreatedAt] datetime2 NOT NULL,
                    [CreatedBy] nvarchar(max) NOT NULL,
                    [UpdatedAt] datetime2 NULL,
                    [UpdatedBy] nvarchar(max) NULL,
                    [IsDeleted] bit NOT NULL CONSTRAINT [DF_MaintenanceRecords_IsDeleted] DEFAULT (0),
                    [DeletedAt] datetime2 NULL,
                    [DeletedBy] nvarchar(max) NULL,
                    [RowVersion] rowversion NOT NULL,
                    [BranchId] int NOT NULL,
                    [RecordNumber] nvarchar(50) NOT NULL,
                    [Date] datetime2 NOT NULL,
                    [CustomerId] int NOT NULL,
                    [ProductId] int NULL,
                    [ProductName] nvarchar(300) NOT NULL,
                    [SerialNumber] nvarchar(100) NOT NULL,
                    [PreviousSerialNumber] nvarchar(100) NULL,
                    [CostAmount] decimal(18,2) NOT NULL,
                    [Notes] nvarchar(1000) NULL,
                    [Status] int NOT NULL,
                    [WarrantyEndDate] datetime2 NULL,
                    [CashBoxId] int NULL,
                    [Currency] int NOT NULL CONSTRAINT [DF_MaintenanceRecords_Currency] DEFAULT (0),
                    [FxRate] decimal(18,6) NOT NULL CONSTRAINT [DF_MaintenanceRecords_FxRate] DEFAULT (1),
                    [VoucherId] int NULL,
                    CONSTRAINT [PK_MaintenanceRecords] PRIMARY KEY ([Id]),
                    CONSTRAINT [FK_MaintenanceRecords_Branches_BranchId] FOREIGN KEY ([BranchId]) REFERENCES [dbo].[Branches]([Id]) ON DELETE NO ACTION,
                    CONSTRAINT [FK_MaintenanceRecords_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [dbo].[Customers]([Id]) ON DELETE NO ACTION
                );
                CREATE UNIQUE INDEX [IX_MaintenanceRecords_BranchId_RecordNumber]
                    ON [dbo].[MaintenanceRecords]([BranchId], [RecordNumber]);
                CREATE INDEX [IX_MaintenanceRecords_Date] ON [dbo].[MaintenanceRecords]([Date]);
                CREATE INDEX [IX_MaintenanceRecords_CustomerId] ON [dbo].[MaintenanceRecords]([CustomerId]);
                CREATE INDEX [IX_MaintenanceRecords_SerialNumber] ON [dbo].[MaintenanceRecords]([SerialNumber]);
                CREATE INDEX [IX_MaintenanceRecords_Status] ON [dbo].[MaintenanceRecords]([Status]);
            END
            """, cancellationToken);

        await TryExecAsync(db, """
            IF OBJECT_ID(N'dbo.MaintenanceRecords', N'U') IS NOT NULL
               AND COL_LENGTH(N'dbo.MaintenanceRecords', N'PreviousSerialNumber') IS NULL
                ALTER TABLE [dbo].[MaintenanceRecords] ADD [PreviousSerialNumber] nvarchar(100) NULL;
            """, cancellationToken);

        var userTaskSchemaReady = true;
        foreach (var sql in UserTaskSchema.Statements)
        {
            if (!await TryExecAsync(db, sql, cancellationToken))
                userTaskSchemaReady = false;
        }

        if (userTaskSchemaReady)
            await TryExecAsync(db, UserTaskSchema.StampHistorySql, cancellationToken);
        await TryExecAsync(db, CustomerFollowUpSchema.EnsureSql, cancellationToken);
        await TryExecAsync(db, DocumentArchiveSchemaSql.CreateTables, cancellationToken);
        await TryExecAsync(db, HrSchema.EnsureSql, cancellationToken);
    }

    public static async Task<bool> IsVoucherSchemaReadyAsync(
        AppDbContext db,
        CancellationToken cancellationToken = default)
    {
        try
        {
            _ = await db.Vouchers.AsNoTracking()
                .Select(v => new { v.InvoiceId, v.InstallmentId, v.IsReconciled, v.SyncId, v.AppliedAmount, v.SettlementAmount })
                .Take(1)
                .ToListAsync(cancellationToken);

            _ = await db.BusinessSettings.AsNoTracking()
                .Select(s => new { s.PeriodLockEnabled, s.LockedThroughDate })
                .Take(1)
                .ToListAsync(cancellationToken);

            return true;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[AccountingSchemaRepair] Schema probe failed: {ex.Message}");
            return false;
        }
    }

    public static string BranchSchemaOutdatedMessage =>
        "قاعدة البيانات على الحاسبة الرئيسية تحتاج تحديث.\n\n" +
        "افتح البرنامج على الحاسبة الرئيسية مرة واحدة بعد آخر تحديث لتطبيق تحديثات قاعدة البيانات، " +
        "ثم أعد المحاولة من هذا الجهاز.";

    public static string StandaloneSchemaOutdatedMessage =>
        "تعذر التحقق من مخطط قاعدة البيانات المطلوب لحفظ السندات.\n\n" +
        "أعد تشغيل البرنامج بعد التحديث. إذا استمر الخطأ، خذ نسخة احتياطية وتواصل مع الدعم.";

    private static async Task<bool> TryExecAsync(AppDbContext db, string sql, CancellationToken cancellationToken)
    {
        try
        {
            await db.Database.ExecuteSqlRawAsync(sql, cancellationToken);
            return true;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[AccountingSchemaRepair] SQL skipped/failed: {ex.Message}");
            return false;
        }
    }
}
