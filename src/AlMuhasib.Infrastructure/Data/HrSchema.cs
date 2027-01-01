namespace AlMuhasib.Infrastructure.Data;

/// <summary>
/// جداول الموارد البشرية. العبارات إضافية وآمنة لإعادة التشغيل.
/// لا تلمس الفواتير أو السندات أو المصاريف أو القاصات أو أرصدة الموظفين الحالية.
/// </summary>
public static class HrSchema
{
    public const string EnsureSql = """
        IF COL_LENGTH(N'dbo.Employees', N'HrShiftId') IS NULL
            ALTER TABLE [dbo].[Employees] ADD [HrShiftId] int NULL;
        IF COL_LENGTH(N'dbo.Employees', N'BaseSalary') IS NULL
            ALTER TABLE [dbo].[Employees] ADD [BaseSalary] decimal(18,2) NULL;
        IF COL_LENGTH(N'dbo.Employees', N'SalaryCurrency') IS NULL
            ALTER TABLE [dbo].[Employees] ADD [SalaryCurrency] nvarchar(10) NULL;
        IF COL_LENGTH(N'dbo.Employees', N'FingerprintCode') IS NULL
            ALTER TABLE [dbo].[Employees] ADD [FingerprintCode] nvarchar(50) NULL;
        IF COL_LENGTH(N'dbo.Employees', N'EmploymentEndDate') IS NULL
            ALTER TABLE [dbo].[Employees] ADD [EmploymentEndDate] datetime2 NULL;

        IF OBJECT_ID(N'dbo.HrShifts', N'U') IS NULL
        BEGIN
            CREATE TABLE [dbo].[HrShifts] (
                [Id] int NOT NULL IDENTITY,
                [Name] nvarchar(120) NOT NULL,
                [StartTime] time NOT NULL,
                [EndTime] time NOT NULL,
                [CrossesMidnight] bit NOT NULL,
                [GraceMinutes] int NOT NULL,
                [BreakMinutes] int NOT NULL,
                [WeeklyOffDays] int NOT NULL,
                [OvertimeMultiplier] decimal(18,2) NOT NULL,
                [LateDeductionMode] nvarchar(20) NOT NULL,
                [AbsenceDeductionMode] nvarchar(20) NOT NULL,
                [CountOvertime] bit NOT NULL,
                [IsActive] bit NOT NULL,
                [BranchId] int NOT NULL,
                [SyncId] uniqueidentifier NOT NULL,
                [CreatedAt] datetime2 NOT NULL,
                [CreatedBy] nvarchar(100) NOT NULL,
                [UpdatedAt] datetime2 NULL,
                [UpdatedBy] nvarchar(100) NULL,
                [IsDeleted] bit NOT NULL CONSTRAINT [DF_HrShifts_IsDeleted] DEFAULT (0),
                [DeletedAt] datetime2 NULL,
                [DeletedBy] nvarchar(100) NULL,
                [RowVersion] rowversion NOT NULL,
                CONSTRAINT [PK_HrShifts] PRIMARY KEY ([Id]),
                CONSTRAINT [FK_HrShifts_Branches_BranchId] FOREIGN KEY ([BranchId]) REFERENCES [dbo].[Branches] ([Id]) ON DELETE NO ACTION
            );
            CREATE INDEX [IX_HrShifts_BranchId] ON [dbo].[HrShifts] ([BranchId]);
            CREATE INDEX [IX_HrShifts_IsDeleted] ON [dbo].[HrShifts] ([IsDeleted]);
            CREATE INDEX [IX_HrShifts_SyncId] ON [dbo].[HrShifts] ([SyncId]);
            CREATE INDEX [IX_HrShifts_Name] ON [dbo].[HrShifts] ([Name]);
            CREATE INDEX [IX_HrShifts_IsActive] ON [dbo].[HrShifts] ([IsActive]);
        END

        IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_Employees_HrShifts_HrShiftId')
           AND OBJECT_ID(N'dbo.HrShifts', N'U') IS NOT NULL
           AND COL_LENGTH(N'dbo.Employees', N'HrShiftId') IS NOT NULL
            ALTER TABLE [dbo].[Employees] WITH CHECK ADD CONSTRAINT [FK_Employees_HrShifts_HrShiftId]
                FOREIGN KEY ([HrShiftId]) REFERENCES [dbo].[HrShifts] ([Id]) ON DELETE NO ACTION;

        IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Employees_HrShiftId' AND object_id = OBJECT_ID(N'dbo.Employees'))
            CREATE INDEX [IX_Employees_HrShiftId] ON [dbo].[Employees] ([HrShiftId]);
        IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Employees_FingerprintCode' AND object_id = OBJECT_ID(N'dbo.Employees'))
            CREATE INDEX [IX_Employees_FingerprintCode] ON [dbo].[Employees] ([FingerprintCode]);

        IF OBJECT_ID(N'dbo.HrAttendanceRecords', N'U') IS NULL
        BEGIN
            CREATE TABLE [dbo].[HrAttendanceRecords] (
                [Id] int NOT NULL IDENTITY,
                [EmployeeId] int NOT NULL,
                [Date] datetime2 NOT NULL,
                [CheckIn] datetime2 NULL,
                [CheckOut] datetime2 NULL,
                [Source] nvarchar(20) NOT NULL,
                [LateMinutes] int NOT NULL,
                [EarlyLeaveMinutes] int NOT NULL,
                [OvertimeMinutes] int NOT NULL,
                [Status] nvarchar(30) NOT NULL,
                [Notes] nvarchar(500) NULL,
                [BranchId] int NOT NULL,
                [SyncId] uniqueidentifier NOT NULL,
                [CreatedAt] datetime2 NOT NULL,
                [CreatedBy] nvarchar(100) NOT NULL,
                [UpdatedAt] datetime2 NULL,
                [UpdatedBy] nvarchar(100) NULL,
                [IsDeleted] bit NOT NULL CONSTRAINT [DF_HrAttendanceRecords_IsDeleted] DEFAULT (0),
                [DeletedAt] datetime2 NULL,
                [DeletedBy] nvarchar(100) NULL,
                [RowVersion] rowversion NOT NULL,
                CONSTRAINT [PK_HrAttendanceRecords] PRIMARY KEY ([Id]),
                CONSTRAINT [FK_HrAttendanceRecords_Branches_BranchId] FOREIGN KEY ([BranchId]) REFERENCES [dbo].[Branches] ([Id]) ON DELETE NO ACTION,
                CONSTRAINT [FK_HrAttendanceRecords_Employees_EmployeeId] FOREIGN KEY ([EmployeeId]) REFERENCES [dbo].[Employees] ([Id]) ON DELETE NO ACTION
            );
            CREATE INDEX [IX_HrAttendanceRecords_BranchId] ON [dbo].[HrAttendanceRecords] ([BranchId]);
            CREATE INDEX [IX_HrAttendanceRecords_IsDeleted] ON [dbo].[HrAttendanceRecords] ([IsDeleted]);
            CREATE INDEX [IX_HrAttendanceRecords_SyncId] ON [dbo].[HrAttendanceRecords] ([SyncId]);
            CREATE INDEX [IX_HrAttendanceRecords_EmployeeId_Date] ON [dbo].[HrAttendanceRecords] ([EmployeeId], [Date]);
            CREATE UNIQUE INDEX [IX_HrAttendanceRecords_EmployeeId_Date_Active] ON [dbo].[HrAttendanceRecords] ([EmployeeId], [Date]) WHERE [IsDeleted] = 0;
        END

        IF OBJECT_ID(N'dbo.HrLeaves', N'U') IS NULL
        BEGIN
            CREATE TABLE [dbo].[HrLeaves] (
                [Id] int NOT NULL IDENTITY,
                [EmployeeId] int NOT NULL,
                [FromDate] datetime2 NOT NULL,
                [ToDate] datetime2 NOT NULL,
                [Type] nvarchar(20) NOT NULL,
                [Status] nvarchar(20) NOT NULL,
                [Reason] nvarchar(500) NULL,
                [DecidedBy] nvarchar(100) NULL,
                [DecidedAt] datetime2 NULL,
                [BranchId] int NOT NULL,
                [SyncId] uniqueidentifier NOT NULL,
                [CreatedAt] datetime2 NOT NULL,
                [CreatedBy] nvarchar(100) NOT NULL,
                [UpdatedAt] datetime2 NULL,
                [UpdatedBy] nvarchar(100) NULL,
                [IsDeleted] bit NOT NULL CONSTRAINT [DF_HrLeaves_IsDeleted] DEFAULT (0),
                [DeletedAt] datetime2 NULL,
                [DeletedBy] nvarchar(100) NULL,
                [RowVersion] rowversion NOT NULL,
                CONSTRAINT [PK_HrLeaves] PRIMARY KEY ([Id]),
                CONSTRAINT [FK_HrLeaves_Branches_BranchId] FOREIGN KEY ([BranchId]) REFERENCES [dbo].[Branches] ([Id]) ON DELETE NO ACTION,
                CONSTRAINT [FK_HrLeaves_Employees_EmployeeId] FOREIGN KEY ([EmployeeId]) REFERENCES [dbo].[Employees] ([Id]) ON DELETE NO ACTION
            );
            CREATE INDEX [IX_HrLeaves_BranchId] ON [dbo].[HrLeaves] ([BranchId]);
            CREATE INDEX [IX_HrLeaves_IsDeleted] ON [dbo].[HrLeaves] ([IsDeleted]);
            CREATE INDEX [IX_HrLeaves_SyncId] ON [dbo].[HrLeaves] ([SyncId]);
            CREATE INDEX [IX_HrLeaves_EmployeeId_FromDate_ToDate] ON [dbo].[HrLeaves] ([EmployeeId], [FromDate], [ToDate]);
            CREATE INDEX [IX_HrLeaves_Status] ON [dbo].[HrLeaves] ([Status]);
        END

        IF OBJECT_ID(N'dbo.HrAdjustments', N'U') IS NULL
        BEGIN
            CREATE TABLE [dbo].[HrAdjustments] (
                [Id] int NOT NULL IDENTITY,
                [EmployeeId] int NOT NULL,
                [Year] int NOT NULL,
                [Month] int NOT NULL,
                [Type] nvarchar(30) NOT NULL,
                [Amount] decimal(18,2) NULL,
                [Hours] decimal(18,2) NULL,
                [Notes] nvarchar(500) NULL,
                [BranchId] int NOT NULL,
                [SyncId] uniqueidentifier NOT NULL,
                [CreatedAt] datetime2 NOT NULL,
                [CreatedBy] nvarchar(100) NOT NULL,
                [UpdatedAt] datetime2 NULL,
                [UpdatedBy] nvarchar(100) NULL,
                [IsDeleted] bit NOT NULL CONSTRAINT [DF_HrAdjustments_IsDeleted] DEFAULT (0),
                [DeletedAt] datetime2 NULL,
                [DeletedBy] nvarchar(100) NULL,
                [RowVersion] rowversion NOT NULL,
                CONSTRAINT [PK_HrAdjustments] PRIMARY KEY ([Id]),
                CONSTRAINT [FK_HrAdjustments_Branches_BranchId] FOREIGN KEY ([BranchId]) REFERENCES [dbo].[Branches] ([Id]) ON DELETE NO ACTION,
                CONSTRAINT [FK_HrAdjustments_Employees_EmployeeId] FOREIGN KEY ([EmployeeId]) REFERENCES [dbo].[Employees] ([Id]) ON DELETE NO ACTION
            );
            CREATE INDEX [IX_HrAdjustments_BranchId] ON [dbo].[HrAdjustments] ([BranchId]);
            CREATE INDEX [IX_HrAdjustments_IsDeleted] ON [dbo].[HrAdjustments] ([IsDeleted]);
            CREATE INDEX [IX_HrAdjustments_SyncId] ON [dbo].[HrAdjustments] ([SyncId]);
            CREATE INDEX [IX_HrAdjustments_EmployeeId_Year_Month] ON [dbo].[HrAdjustments] ([EmployeeId], [Year], [Month]);
        END

        IF OBJECT_ID(N'dbo.HrAdvanceSchedules', N'U') IS NULL
        BEGIN
            CREATE TABLE [dbo].[HrAdvanceSchedules] (
                [Id] int NOT NULL IDENTITY,
                [EmployeeId] int NOT NULL,
                [Currency] nvarchar(10) NOT NULL,
                [MonthlyInstallment] decimal(18,2) NOT NULL,
                [StartYear] int NOT NULL,
                [StartMonth] int NOT NULL,
                [SourceVoucherId] int NULL,
                [IsActive] bit NOT NULL,
                [Notes] nvarchar(500) NULL,
                [BranchId] int NOT NULL,
                [SyncId] uniqueidentifier NOT NULL,
                [CreatedAt] datetime2 NOT NULL,
                [CreatedBy] nvarchar(100) NOT NULL,
                [UpdatedAt] datetime2 NULL,
                [UpdatedBy] nvarchar(100) NULL,
                [IsDeleted] bit NOT NULL CONSTRAINT [DF_HrAdvanceSchedules_IsDeleted] DEFAULT (0),
                [DeletedAt] datetime2 NULL,
                [DeletedBy] nvarchar(100) NULL,
                [RowVersion] rowversion NOT NULL,
                CONSTRAINT [PK_HrAdvanceSchedules] PRIMARY KEY ([Id]),
                CONSTRAINT [FK_HrAdvanceSchedules_Branches_BranchId] FOREIGN KEY ([BranchId]) REFERENCES [dbo].[Branches] ([Id]) ON DELETE NO ACTION,
                CONSTRAINT [FK_HrAdvanceSchedules_Employees_EmployeeId] FOREIGN KEY ([EmployeeId]) REFERENCES [dbo].[Employees] ([Id]) ON DELETE NO ACTION
            );
            CREATE INDEX [IX_HrAdvanceSchedules_BranchId] ON [dbo].[HrAdvanceSchedules] ([BranchId]);
            CREATE INDEX [IX_HrAdvanceSchedules_IsDeleted] ON [dbo].[HrAdvanceSchedules] ([IsDeleted]);
            CREATE INDEX [IX_HrAdvanceSchedules_SyncId] ON [dbo].[HrAdvanceSchedules] ([SyncId]);
            CREATE INDEX [IX_HrAdvanceSchedules_EmployeeId_Currency_IsActive] ON [dbo].[HrAdvanceSchedules] ([EmployeeId], [Currency], [IsActive]);
        END

        IF OBJECT_ID(N'dbo.HrPayrollRuns', N'U') IS NULL
        BEGIN
            CREATE TABLE [dbo].[HrPayrollRuns] (
                [Id] int NOT NULL IDENTITY,
                [Year] int NOT NULL,
                [Month] int NOT NULL,
                [Status] nvarchar(20) NOT NULL,
                [GeneratedAt] datetime2 NOT NULL,
                [ApprovedAt] datetime2 NULL,
                [ApprovedBy] nvarchar(100) NULL,
                [BranchId] int NOT NULL,
                [SyncId] uniqueidentifier NOT NULL,
                [CreatedAt] datetime2 NOT NULL,
                [CreatedBy] nvarchar(100) NOT NULL,
                [UpdatedAt] datetime2 NULL,
                [UpdatedBy] nvarchar(100) NULL,
                [IsDeleted] bit NOT NULL CONSTRAINT [DF_HrPayrollRuns_IsDeleted] DEFAULT (0),
                [DeletedAt] datetime2 NULL,
                [DeletedBy] nvarchar(100) NULL,
                [RowVersion] rowversion NOT NULL,
                CONSTRAINT [PK_HrPayrollRuns] PRIMARY KEY ([Id]),
                CONSTRAINT [FK_HrPayrollRuns_Branches_BranchId] FOREIGN KEY ([BranchId]) REFERENCES [dbo].[Branches] ([Id]) ON DELETE NO ACTION
            );
            CREATE INDEX [IX_HrPayrollRuns_BranchId] ON [dbo].[HrPayrollRuns] ([BranchId]);
            CREATE INDEX [IX_HrPayrollRuns_IsDeleted] ON [dbo].[HrPayrollRuns] ([IsDeleted]);
            CREATE INDEX [IX_HrPayrollRuns_SyncId] ON [dbo].[HrPayrollRuns] ([SyncId]);
            CREATE INDEX [IX_HrPayrollRuns_Year_Month] ON [dbo].[HrPayrollRuns] ([Year], [Month]);
            CREATE UNIQUE INDEX [IX_HrPayrollRuns_Year_Month_Branch_Active] ON [dbo].[HrPayrollRuns] ([Year], [Month], [BranchId]) WHERE [IsDeleted] = 0;
        END

        IF OBJECT_ID(N'dbo.HrPayrollLines', N'U') IS NULL
        BEGIN
            CREATE TABLE [dbo].[HrPayrollLines] (
                [Id] int NOT NULL IDENTITY,
                [PayrollRunId] int NOT NULL,
                [EmployeeId] int NOT NULL,
                [Currency] nvarchar(10) NOT NULL,
                [BaseSalary] decimal(18,2) NOT NULL,
                [WorkingDays] int NOT NULL,
                [DailyRate] decimal(18,2) NOT NULL,
                [HourlyRate] decimal(18,2) NOT NULL,
                [OvertimeHours] decimal(18,2) NOT NULL,
                [OvertimeAmount] decimal(18,2) NOT NULL,
                [BonusAmount] decimal(18,2) NOT NULL,
                [LateMinutes] int NOT NULL,
                [LateDeduction] decimal(18,2) NOT NULL,
                [AbsenceDays] decimal(18,2) NOT NULL,
                [AbsenceDeduction] decimal(18,2) NOT NULL,
                [UnpaidLeaveDays] decimal(18,2) NOT NULL,
                [UnpaidLeaveDeduction] decimal(18,2) NOT NULL,
                [ManualDeduction] decimal(18,2) NOT NULL,
                [AdvanceInstallment] decimal(18,2) NOT NULL,
                [GrossEarnings] decimal(18,2) NOT NULL,
                [NetSalary] decimal(18,2) NOT NULL,
                [PaidAmount] decimal(18,2) NOT NULL,
                [AdvanceSettled] decimal(18,2) NOT NULL,
                [Status] nvarchar(20) NOT NULL,
                [IsManuallyEdited] bit NOT NULL,
                [Notes] nvarchar(1000) NULL,
                [BranchId] int NOT NULL,
                [SyncId] uniqueidentifier NOT NULL,
                [CreatedAt] datetime2 NOT NULL,
                [CreatedBy] nvarchar(100) NOT NULL,
                [UpdatedAt] datetime2 NULL,
                [UpdatedBy] nvarchar(100) NULL,
                [IsDeleted] bit NOT NULL CONSTRAINT [DF_HrPayrollLines_IsDeleted] DEFAULT (0),
                [DeletedAt] datetime2 NULL,
                [DeletedBy] nvarchar(100) NULL,
                [RowVersion] rowversion NOT NULL,
                CONSTRAINT [PK_HrPayrollLines] PRIMARY KEY ([Id]),
                CONSTRAINT [FK_HrPayrollLines_Branches_BranchId] FOREIGN KEY ([BranchId]) REFERENCES [dbo].[Branches] ([Id]) ON DELETE NO ACTION,
                CONSTRAINT [FK_HrPayrollLines_HrPayrollRuns_PayrollRunId] FOREIGN KEY ([PayrollRunId]) REFERENCES [dbo].[HrPayrollRuns] ([Id]) ON DELETE NO ACTION,
                CONSTRAINT [FK_HrPayrollLines_Employees_EmployeeId] FOREIGN KEY ([EmployeeId]) REFERENCES [dbo].[Employees] ([Id]) ON DELETE NO ACTION
            );
            CREATE INDEX [IX_HrPayrollLines_BranchId] ON [dbo].[HrPayrollLines] ([BranchId]);
            CREATE INDEX [IX_HrPayrollLines_IsDeleted] ON [dbo].[HrPayrollLines] ([IsDeleted]);
            CREATE INDEX [IX_HrPayrollLines_SyncId] ON [dbo].[HrPayrollLines] ([SyncId]);
            CREATE INDEX [IX_HrPayrollLines_PayrollRunId_EmployeeId] ON [dbo].[HrPayrollLines] ([PayrollRunId], [EmployeeId]);
        END

        IF OBJECT_ID(N'dbo.HrPayrollPayments', N'U') IS NULL
        BEGIN
            CREATE TABLE [dbo].[HrPayrollPayments] (
                [Id] int NOT NULL IDENTITY,
                [PayrollLineId] int NOT NULL,
                [Amount] decimal(18,2) NOT NULL,
                [Date] datetime2 NOT NULL,
                [CashBoxId] int NOT NULL,
                [Currency] nvarchar(10) NOT NULL,
                [ExpenseId] int NOT NULL,
                [AdvanceReceiptVoucherId] int NULL,
                [AdvanceSettledAmount] decimal(18,2) NOT NULL,
                [IsReversed] bit NOT NULL,
                [BranchId] int NOT NULL,
                [SyncId] uniqueidentifier NOT NULL,
                [CreatedAt] datetime2 NOT NULL,
                [CreatedBy] nvarchar(100) NOT NULL,
                [UpdatedAt] datetime2 NULL,
                [UpdatedBy] nvarchar(100) NULL,
                [IsDeleted] bit NOT NULL CONSTRAINT [DF_HrPayrollPayments_IsDeleted] DEFAULT (0),
                [DeletedAt] datetime2 NULL,
                [DeletedBy] nvarchar(100) NULL,
                [RowVersion] rowversion NOT NULL,
                CONSTRAINT [PK_HrPayrollPayments] PRIMARY KEY ([Id]),
                CONSTRAINT [FK_HrPayrollPayments_Branches_BranchId] FOREIGN KEY ([BranchId]) REFERENCES [dbo].[Branches] ([Id]) ON DELETE NO ACTION,
                CONSTRAINT [FK_HrPayrollPayments_HrPayrollLines_PayrollLineId] FOREIGN KEY ([PayrollLineId]) REFERENCES [dbo].[HrPayrollLines] ([Id]) ON DELETE NO ACTION,
                CONSTRAINT [FK_HrPayrollPayments_CashBoxes_CashBoxId] FOREIGN KEY ([CashBoxId]) REFERENCES [dbo].[CashBoxes] ([Id]) ON DELETE NO ACTION,
                CONSTRAINT [FK_HrPayrollPayments_Expenses_ExpenseId] FOREIGN KEY ([ExpenseId]) REFERENCES [dbo].[Expenses] ([Id]) ON DELETE NO ACTION,
                CONSTRAINT [FK_HrPayrollPayments_Vouchers_AdvanceReceiptVoucherId] FOREIGN KEY ([AdvanceReceiptVoucherId]) REFERENCES [dbo].[Vouchers] ([Id]) ON DELETE NO ACTION
            );
            CREATE INDEX [IX_HrPayrollPayments_BranchId] ON [dbo].[HrPayrollPayments] ([BranchId]);
            CREATE INDEX [IX_HrPayrollPayments_IsDeleted] ON [dbo].[HrPayrollPayments] ([IsDeleted]);
            CREATE INDEX [IX_HrPayrollPayments_SyncId] ON [dbo].[HrPayrollPayments] ([SyncId]);
            CREATE INDEX [IX_HrPayrollPayments_ExpenseId] ON [dbo].[HrPayrollPayments] ([ExpenseId]);
            CREATE INDEX [IX_HrPayrollPayments_AdvanceReceiptVoucherId] ON [dbo].[HrPayrollPayments] ([AdvanceReceiptVoucherId]);
            CREATE INDEX [IX_HrPayrollPayments_PayrollLineId] ON [dbo].[HrPayrollPayments] ([PayrollLineId]);
        END
        """;
}
