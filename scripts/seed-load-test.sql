/*
================================================================================
  المحاسب — بيانات اختبار الحمل (حجم كبير)
  الملف: scripts/seed-load-test.sql
  القاعدة: AlMuhasibDb  (غيّر الاسم في أول سطر USE إن اختلف)

  ماذا يفعل:
  - يضيف صفوفاً تجريبية إلى جداول النظام المحاسبي بحلقات WHILE.
  - لا يحذف بياناتك الحالية.
  - يمكن إعادة تشغيله: يتخطى الأرقام الموجودة (LT-P- / LT-C- / LT-S- ...).
  - منتجات الاختبار لا تظهر في شبكة الكاشير (ShowInCashier = 0) حتى لا تتجمد الشاشة،
    وتظهر في قوائم المنتجات والبحث والتقارير.

  تحذير:
  - للتجربة فقط. نفّذه على نسخة من القاعدة إن كانت فيها بيانات حقيقية.
  - الصفوف تُكتب مباشرة في الجداول، لذلك أرصدة القاصات لن تتطابق مع مجموع السندات.
  - المخزون يُملأ ككمية افتتاحية لكل منتج، ولا يُخصم منه بسبب فواتير الاختبار.

  للتنظيف لاحقاً: غيّر @Mode إلى N'Cleanup' ثم نفّذ الملف مرة أخرى.
  لزيادة الحجم: عدّل الأرقام في قسم «حجم البيانات» ثم أعد التنفيذ.
================================================================================
*/

USE [AlMuhasibDb];
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;

/* Load = إدخال    |    Cleanup = حذف بيانات هذا السكربت فقط */
DECLARE @Mode nvarchar(20) = N'Load';

/* ── حجم البيانات (عدّلها قبل التنفيذ) ───────────────────────── */
DECLARE @ProductCount     int = 20000;  -- منتجات
DECLARE @CustomerCount    int = 5000;   -- عملاء
DECLARE @SupplierCount    int = 800;    -- موردون
DECLARE @InvoiceCount     int = 8000;   -- فواتير (كل فاتورة 3 أسطر)
DECLARE @VoucherCount     int = 4000;   -- سندات
DECLARE @ExpenseCount     int = 2000;   -- مصاريف
DECLARE @OtherIncomeCount int = 500;    -- إيرادات أخرى
DECLARE @AuditCount       int = 3000;   -- سجل عمليات
DECLARE @MaintenanceCount int = 400;    -- سجلات صيانة
DECLARE @BatchSize        int = 1000;   -- حجم كل دورة في الحلقة

DECLARE @By  nvarchar(100) = N'LoadTest';
DECLARE @Now datetime2     = SYSUTCDATETIME();

IF OBJECT_ID(N'dbo.Products', N'U') IS NULL
BEGIN
    RAISERROR(N'جدول Products غير موجود. اختر قاعدة المحاسب بعد تطبيق الترحيلات.', 16, 1);
    RETURN;
END

/* =====================================================================
   تنظيف بيانات الاختبار فقط
   ===================================================================== */
IF @Mode = N'Cleanup'
BEGIN
    IF OBJECT_ID(N'dbo.LoyaltyPointTransactions', N'U') IS NOT NULL
        DELETE FROM dbo.LoyaltyPointTransactions WHERE CreatedBy = @By;
    IF OBJECT_ID(N'dbo.CustomerLoyaltyAccounts', N'U') IS NOT NULL
        DELETE FROM dbo.CustomerLoyaltyAccounts WHERE CreatedBy = @By;
    IF OBJECT_ID(N'dbo.CustomerAttachments', N'U') IS NOT NULL
        DELETE FROM dbo.CustomerAttachments WHERE CreatedBy = @By;
    IF OBJECT_ID(N'dbo.VoucherAttachments', N'U') IS NOT NULL
        DELETE FROM dbo.VoucherAttachments WHERE CreatedBy = @By;
    IF OBJECT_ID(N'dbo.SalesRepCollections', N'U') IS NOT NULL
        DELETE FROM dbo.SalesRepCollections WHERE CreatedBy = @By;
    IF OBJECT_ID(N'dbo.SalesRepCommissionEntries', N'U') IS NOT NULL
        DELETE FROM dbo.SalesRepCommissionEntries WHERE CreatedBy = @By;
    IF OBJECT_ID(N'dbo.SalesRepCommissionRules', N'U') IS NOT NULL
        DELETE FROM dbo.SalesRepCommissionRules WHERE CreatedBy = @By;
    IF OBJECT_ID(N'dbo.SalesRepTargets', N'U') IS NOT NULL
        DELETE FROM dbo.SalesRepTargets WHERE CreatedBy = @By;
    IF OBJECT_ID(N'dbo.ProfitDistributionDetails', N'U') IS NOT NULL
        DELETE FROM dbo.ProfitDistributionDetails WHERE CreatedBy = @By;
    IF OBJECT_ID(N'dbo.ProfitDistributions', N'U') IS NOT NULL
        DELETE FROM dbo.ProfitDistributions WHERE CreatedBy = @By;
    IF OBJECT_ID(N'dbo.InvestorTransactions', N'U') IS NOT NULL
        DELETE FROM dbo.InvestorTransactions WHERE CreatedBy = @By;
    IF OBJECT_ID(N'dbo.MaintenanceRecords', N'U') IS NOT NULL
        DELETE FROM dbo.MaintenanceRecords WHERE CreatedBy = @By;
    IF OBJECT_ID(N'dbo.Installments', N'U') IS NOT NULL
        DELETE FROM dbo.Installments WHERE CreatedBy = @By;
    IF OBJECT_ID(N'dbo.InstallmentPlans', N'U') IS NOT NULL
        DELETE FROM dbo.InstallmentPlans WHERE CreatedBy = @By;
    IF OBJECT_ID(N'dbo.InvoiceItems', N'U') IS NOT NULL
        DELETE ii FROM dbo.InvoiceItems ii
        INNER JOIN dbo.Invoices i ON i.Id = ii.InvoiceId
        WHERE i.CreatedBy = @By OR ii.CreatedBy = @By;
    IF OBJECT_ID(N'dbo.Vouchers', N'U') IS NOT NULL
        DELETE FROM dbo.Vouchers WHERE CreatedBy = @By;
    IF OBJECT_ID(N'dbo.OtherIncomes', N'U') IS NOT NULL
        DELETE FROM dbo.OtherIncomes WHERE CreatedBy = @By;
    IF OBJECT_ID(N'dbo.Expenses', N'U') IS NOT NULL
        DELETE FROM dbo.Expenses WHERE CreatedBy = @By;
    IF OBJECT_ID(N'dbo.CurrencyExchanges', N'U') IS NOT NULL
        DELETE FROM dbo.CurrencyExchanges WHERE CreatedBy = @By;
    IF OBJECT_ID(N'dbo.Transfers', N'U') IS NOT NULL
        DELETE FROM dbo.Transfers WHERE CreatedBy = @By;
    IF OBJECT_ID(N'dbo.WarehouseTransferItems', N'U') IS NOT NULL
        DELETE wti FROM dbo.WarehouseTransferItems wti
        INNER JOIN dbo.WarehouseTransfers wt ON wt.Id = wti.WarehouseTransferId
        WHERE wt.CreatedBy = @By OR wti.CreatedBy = @By;
    IF OBJECT_ID(N'dbo.WarehouseTransfers', N'U') IS NOT NULL
        DELETE FROM dbo.WarehouseTransfers WHERE CreatedBy = @By;
    IF OBJECT_ID(N'dbo.Invoices', N'U') IS NOT NULL
        DELETE FROM dbo.Invoices WHERE CreatedBy = @By;
    IF OBJECT_ID(N'dbo.ProductSizeStocks', N'U') IS NOT NULL
        DELETE FROM dbo.ProductSizeStocks WHERE CreatedBy = @By;
    IF OBJECT_ID(N'dbo.ProductBatches', N'U') IS NOT NULL
        DELETE FROM dbo.ProductBatches WHERE CreatedBy = @By;
    IF OBJECT_ID(N'dbo.ProductSerials', N'U') IS NOT NULL
        DELETE FROM dbo.ProductSerials WHERE CreatedBy = @By;
    IF OBJECT_ID(N'dbo.WarehouseStocks', N'U') IS NOT NULL
        DELETE FROM dbo.WarehouseStocks WHERE CreatedBy = @By;
    IF OBJECT_ID(N'dbo.ProductOffers', N'U') IS NOT NULL
        DELETE FROM dbo.ProductOffers WHERE CreatedBy = @By;
    IF OBJECT_ID(N'dbo.ProductPrices', N'U') IS NOT NULL
        DELETE pp FROM dbo.ProductPrices pp
        INNER JOIN dbo.Products p ON p.Id = pp.ProductId
        WHERE p.CreatedBy = @By OR pp.CreatedBy = @By;
    IF OBJECT_ID(N'dbo.ProductUnits', N'U') IS NOT NULL
        DELETE u FROM dbo.ProductUnits u
        INNER JOIN dbo.Products p ON p.Id = u.ProductId
        WHERE p.CreatedBy = @By OR u.CreatedBy = @By;
    IF OBJECT_ID(N'dbo.ProductSizes', N'U') IS NOT NULL
        DELETE s FROM dbo.ProductSizes s
        INNER JOIN dbo.Products p ON p.Id = s.ProductId
        WHERE p.CreatedBy = @By OR s.CreatedBy = @By;
    IF OBJECT_ID(N'dbo.ProductColors', N'U') IS NOT NULL
        DELETE c FROM dbo.ProductColors c
        INNER JOIN dbo.Products p ON p.Id = c.ProductId
        WHERE p.CreatedBy = @By OR c.CreatedBy = @By;
    IF OBJECT_ID(N'dbo.ProductBranches', N'U') IS NOT NULL
        DELETE pb FROM dbo.ProductBranches pb
        INNER JOIN dbo.Products p ON p.Id = pb.ProductId
        WHERE p.CreatedBy = @By;
    IF OBJECT_ID(N'dbo.Products', N'U') IS NOT NULL
        DELETE FROM dbo.Products WHERE CreatedBy = @By;
    IF OBJECT_ID(N'dbo.AuditLogs', N'U') IS NOT NULL
        DELETE FROM dbo.AuditLogs WHERE CreatedBy = @By;
    IF OBJECT_ID(N'dbo.UserLoginLogs', N'U') IS NOT NULL
        DELETE FROM dbo.UserLoginLogs WHERE CreatedBy = @By;
    IF OBJECT_ID(N'dbo.UserTasks', N'U') IS NOT NULL
        DELETE FROM dbo.UserTasks WHERE CreatedBy = @By;
    IF OBJECT_ID(N'dbo.UserNotes', N'U') IS NOT NULL
        DELETE FROM dbo.UserNotes WHERE CreatedBy = @By;
    IF OBJECT_ID(N'dbo.Customers', N'U') IS NOT NULL
        DELETE FROM dbo.Customers WHERE CreatedBy = @By;
    IF OBJECT_ID(N'dbo.Suppliers', N'U') IS NOT NULL
        DELETE FROM dbo.Suppliers WHERE CreatedBy = @By;
    IF OBJECT_ID(N'dbo.Drivers', N'U') IS NOT NULL
        DELETE FROM dbo.Drivers WHERE CreatedBy = @By;
    IF OBJECT_ID(N'dbo.Employees', N'U') IS NOT NULL
        DELETE FROM dbo.Employees WHERE CreatedBy = @By;
    IF OBJECT_ID(N'dbo.SalesRepresentatives', N'U') IS NOT NULL
        DELETE FROM dbo.SalesRepresentatives WHERE CreatedBy = @By;
    IF OBJECT_ID(N'dbo.Investors', N'U') IS NOT NULL
        DELETE FROM dbo.Investors WHERE CreatedBy = @By;
    IF OBJECT_ID(N'dbo.CapitalEntries', N'U') IS NOT NULL
        DELETE FROM dbo.CapitalEntries WHERE CreatedBy = @By;
    IF OBJECT_ID(N'dbo.ExchangeRates', N'U') IS NOT NULL
        DELETE FROM dbo.ExchangeRates WHERE CreatedBy = @By;
    IF OBJECT_ID(N'dbo.OtherIncomeTypes', N'U') IS NOT NULL
        DELETE FROM dbo.OtherIncomeTypes WHERE CreatedBy = @By;
    IF OBJECT_ID(N'dbo.ExpenseTypes', N'U') IS NOT NULL
        DELETE FROM dbo.ExpenseTypes WHERE CreatedBy = @By;
    IF OBJECT_ID(N'dbo.BankAccounts', N'U') IS NOT NULL
        DELETE FROM dbo.BankAccounts WHERE CreatedBy = @By;
    IF OBJECT_ID(N'dbo.CashBoxes', N'U') IS NOT NULL
        DELETE FROM dbo.CashBoxes WHERE CreatedBy = @By AND Name LIKE N'%اختبار الحمل%';
    IF OBJECT_ID(N'dbo.Warehouses', N'U') IS NOT NULL
        DELETE FROM dbo.Warehouses WHERE CreatedBy = @By AND Name LIKE N'%اختبار الحمل%';
    IF OBJECT_ID(N'dbo.CategoryBranches', N'U') IS NOT NULL
        DELETE cb FROM dbo.CategoryBranches cb
        INNER JOIN dbo.Categories c ON c.Id = cb.CategoryId
        WHERE c.CreatedBy = @By;
    IF OBJECT_ID(N'dbo.Categories', N'U') IS NOT NULL
        DELETE FROM dbo.Categories WHERE CreatedBy = @By;
    IF OBJECT_ID(N'dbo.PricingTypes', N'U') IS NOT NULL
        DELETE FROM dbo.PricingTypes WHERE CreatedBy = @By AND Name = N'قطاعي اختبار';
    IF OBJECT_ID(N'dbo.PackagingTypes', N'U') IS NOT NULL
        DELETE FROM dbo.PackagingTypes WHERE CreatedBy = @By AND Name = N'قطعة اختبار';
    IF OBJECT_ID(N'dbo.Permissions', N'U') IS NOT NULL
        DELETE FROM dbo.Permissions WHERE CreatedBy = @By AND ScreenName = N'LoadTest';
    IF OBJECT_ID(N'dbo.SyncStates', N'U') IS NOT NULL
        DELETE FROM dbo.SyncStates WHERE EntityType LIKE N'LoadTest.%';
    IF OBJECT_ID(N'dbo.EntityCustomFieldSettings', N'U') IS NOT NULL
        DELETE FROM dbo.EntityCustomFieldSettings WHERE CreatedBy = @By;

    RAISERROR(N'تم حذف بيانات اختبار الحمل.', 0, 1) WITH NOWAIT;
    RETURN;
END

IF @Mode <> N'Load'
BEGIN
    RAISERROR(N'@Mode يجب أن يكون Load أو Cleanup.', 16, 1);
    RETURN;
END

/* =====================================================================
   أساس موجود أو يُنشأ إن كانت القاعدة فارغة
   ===================================================================== */
DECLARE @BranchId int =
    (SELECT TOP 1 Id FROM dbo.Branches WHERE IsDeleted = 0 ORDER BY IsMain DESC, Id);

IF @BranchId IS NULL
BEGIN
    INSERT INTO dbo.Branches (SyncId, CreatedAt, CreatedBy, IsDeleted, Name, Code, IsActive, IsMain)
    VALUES (NEWID(), @Now, @By, 0, N'فرع اختبار الحمل', N'LOAD', 1, 1);
    SET @BranchId = SCOPE_IDENTITY();
END

DECLARE @UserId int =
    (SELECT TOP 1 Id FROM dbo.Users WHERE IsDeleted = 0 ORDER BY CASE WHEN Role = N'Admin' THEN 0 ELSE 1 END, Id);

IF @UserId IS NULL
BEGIN
    RAISERROR(N'لا يوجد مستخدم. أنشئ مستخدماً من البرنامج أولاً ثم أعد التنفيذ.', 16, 1);
    RETURN;
END

IF OBJECT_ID(N'dbo.UserBranches', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM dbo.UserBranches WHERE UserId = @UserId AND BranchId = @BranchId)
    INSERT INTO dbo.UserBranches (UserId, BranchId, IsDefault, CreatedAt)
    VALUES (@UserId, @BranchId, 1, @Now);

DECLARE @WarehouseId int =
    (SELECT TOP 1 Id FROM dbo.Warehouses WHERE BranchId = @BranchId AND IsDeleted = 0 ORDER BY Id);
IF @WarehouseId IS NULL
BEGIN
    INSERT INTO dbo.Warehouses (SyncId, CreatedAt, CreatedBy, IsDeleted, BranchId, Name, Location)
    VALUES (NEWID(), @Now, @By, 0, @BranchId, N'مخزن اختبار الحمل', N'اختبار');
    SET @WarehouseId = SCOPE_IDENTITY();
END

DECLARE @Warehouse2Id int =
    (SELECT TOP 1 Id FROM dbo.Warehouses WHERE BranchId = @BranchId AND IsDeleted = 0 AND Id <> @WarehouseId ORDER BY Id);

DECLARE @CashBoxId int =
    (SELECT TOP 1 Id FROM dbo.CashBoxes WHERE BranchId = @BranchId AND IsDeleted = 0 AND Currency = N'IQD' ORDER BY Id);
IF @CashBoxId IS NULL
BEGIN
    INSERT INTO dbo.CashBoxes (SyncId, CreatedAt, CreatedBy, IsDeleted, BranchId, Name, Balance, Currency)
    VALUES (NEWID(), @Now, @By, 0, @BranchId, N'قاصة دينار اختبار الحمل', 0, N'IQD');
    SET @CashBoxId = SCOPE_IDENTITY();
END

DECLARE @UsdCashBoxId int =
    (SELECT TOP 1 Id FROM dbo.CashBoxes WHERE BranchId = @BranchId AND IsDeleted = 0 AND Currency = N'USD' ORDER BY Id);
IF @UsdCashBoxId IS NULL
BEGIN
    INSERT INTO dbo.CashBoxes (SyncId, CreatedAt, CreatedBy, IsDeleted, BranchId, Name, Balance, Currency)
    VALUES (NEWID(), @Now, @By, 0, @BranchId, N'قاصة دولار اختبار الحمل', 0, N'USD');
    SET @UsdCashBoxId = SCOPE_IDENTITY();
END

DECLARE @BankId int =
    (SELECT TOP 1 Id FROM dbo.BankAccounts WHERE BranchId = @BranchId AND IsDeleted = 0 ORDER BY Id);
IF @BankId IS NULL
BEGIN
    INSERT INTO dbo.BankAccounts (SyncId, CreatedAt, CreatedBy, IsDeleted, BranchId, Name, AccountNumber, Balance, Currency)
    VALUES (NEWID(), @Now, @By, 0, @BranchId, N'مصرف اختبار الحمل', N'LT-BANK-001', 0, N'IQD');
    SET @BankId = SCOPE_IDENTITY();
END

DECLARE @CategoryId int =
    (SELECT TOP 1 Id FROM dbo.Categories WHERE IsDeleted = 0 AND Name = N'تصنيف اختبار الحمل');
IF @CategoryId IS NULL
BEGIN
    IF COL_LENGTH(N'dbo.Categories', N'ShowInCashier') IS NULL
        INSERT INTO dbo.Categories (SyncId, CreatedAt, CreatedBy, IsDeleted, Name)
        VALUES (NEWID(), @Now, @By, 0, N'تصنيف اختبار الحمل');
    ELSE
        INSERT INTO dbo.Categories (SyncId, CreatedAt, CreatedBy, IsDeleted, Name, ShowInCashier, PosColorKey)
        VALUES (NEWID(), @Now, @By, 0, N'تصنيف اختبار الحمل', 0, NULL);
    SET @CategoryId = SCOPE_IDENTITY();
END

IF OBJECT_ID(N'dbo.CategoryBranches', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM dbo.CategoryBranches WHERE CategoryId = @CategoryId AND BranchId = @BranchId)
    INSERT INTO dbo.CategoryBranches (CategoryId, BranchId, CreatedAt)
    VALUES (@CategoryId, @BranchId, @Now);

DECLARE @PricingTypeId int =
    (SELECT TOP 1 Id FROM dbo.PricingTypes WHERE IsDeleted = 0 ORDER BY IsDefault DESC, Id);
IF @PricingTypeId IS NULL
BEGIN
    INSERT INTO dbo.PricingTypes (SyncId, CreatedAt, CreatedBy, IsDeleted, Name, IsDefault, IsActive)
    VALUES (NEWID(), @Now, @By, 0, N'قطاعي اختبار', 1, 1);
    SET @PricingTypeId = SCOPE_IDENTITY();
END

DECLARE @PackagingTypeId int =
    (SELECT TOP 1 Id FROM dbo.PackagingTypes WHERE IsDeleted = 0 ORDER BY IsDefault DESC, Id);
IF @PackagingTypeId IS NULL
BEGIN
    INSERT INTO dbo.PackagingTypes (SyncId, CreatedAt, CreatedBy, IsDeleted, Name, IsDefault, IsActive)
    VALUES (NEWID(), @Now, @By, 0, N'قطعة اختبار', 1, 1);
    SET @PackagingTypeId = SCOPE_IDENTITY();
END

DECLARE @ExpenseTypeId int =
    (SELECT TOP 1 Id FROM dbo.ExpenseTypes WHERE IsDeleted = 0 AND Name = N'مصروف اختبار الحمل');
IF @ExpenseTypeId IS NULL
BEGIN
    INSERT INTO dbo.ExpenseTypes (SyncId, CreatedAt, CreatedBy, IsDeleted, BranchId, Name)
    VALUES (NEWID(), @Now, @By, 0, @BranchId, N'مصروف اختبار الحمل');
    SET @ExpenseTypeId = SCOPE_IDENTITY();
END

DECLARE @IncomeTypeId int = NULL;
IF OBJECT_ID(N'dbo.OtherIncomeTypes', N'U') IS NOT NULL
BEGIN
    SET @IncomeTypeId = (SELECT TOP 1 Id FROM dbo.OtherIncomeTypes WHERE IsDeleted = 0 AND Name = N'إيراد اختبار الحمل');
    IF @IncomeTypeId IS NULL
    BEGIN
        INSERT INTO dbo.OtherIncomeTypes (SyncId, CreatedAt, CreatedBy, IsDeleted, BranchId, Name, IsActive)
        VALUES (NEWID(), @Now, @By, 0, @BranchId, N'إيراد اختبار الحمل', 1);
        SET @IncomeTypeId = SCOPE_IDENTITY();
    END
END

DECLARE @SalesRepId int =
    (SELECT TOP 1 Id FROM dbo.SalesRepresentatives WHERE IsDeleted = 0 AND Name = N'مندوب اختبار الحمل');
IF @SalesRepId IS NULL
BEGIN
    INSERT INTO dbo.SalesRepresentatives
        (SyncId, CreatedAt, CreatedBy, IsDeleted, BranchId, Name, Phone, Region, StartDate, IsActive, MonthlySalary, CompensationNotes, Notes)
    VALUES
        (NEWID(), @Now, @By, 0, @BranchId, N'مندوب اختبار الحمل', N'07700000001', N'اختبار', CAST(@Now AS date), 1, 500000, NULL, N'LoadTest');
    SET @SalesRepId = SCOPE_IDENTITY();
END

DECLARE @DriverId int =
    (SELECT TOP 1 Id FROM dbo.Drivers WHERE IsDeleted = 0 AND Name = N'سائق اختبار الحمل');
IF @DriverId IS NULL
BEGIN
    INSERT INTO dbo.Drivers (SyncId, CreatedAt, CreatedBy, IsDeleted, BranchId, Name, Phone, Address, Notes)
    VALUES (NEWID(), @Now, @By, 0, @BranchId, N'سائق اختبار الحمل', N'07700000002', N'اختبار', N'LoadTest');
    SET @DriverId = SCOPE_IDENTITY();
END

DECLARE @EmployeeId int =
    (SELECT TOP 1 Id FROM dbo.Employees WHERE IsDeleted = 0 AND Name = N'موظف اختبار الحمل');
IF @EmployeeId IS NULL
BEGIN
    INSERT INTO dbo.Employees
        (SyncId, CreatedAt, CreatedBy, IsDeleted, BranchId, Name, Phone, Address, JobTitle, HireDate, IsActive, OpeningBalance, OpeningBalanceCurrency, Notes)
    VALUES
        (NEWID(), @Now, @By, 0, @BranchId, N'موظف اختبار الحمل', N'07700000003', N'اختبار', N'محاسب', CAST(@Now AS date), 1, 0, N'IQD', N'LoadTest');
    SET @EmployeeId = SCOPE_IDENTITY();
END

DECLARE @InvestorId int =
    (SELECT TOP 1 Id FROM dbo.Investors WHERE IsDeleted = 0 AND Name = N'مستثمر اختبار الحمل');
IF @InvestorId IS NULL
BEGIN
    INSERT INTO dbo.Investors
        (SyncId, CreatedAt, CreatedBy, IsDeleted, BranchId, Name, Phone, TotalDeposit, OpeningBalance, ProfitPercentage, CustomFieldsJson)
    VALUES
        (NEWID(), @Now, @By, 0, @BranchId, N'مستثمر اختبار الحمل', N'07700000004', 1000000, 1000000, 100, NULL);
    SET @InvestorId = SCOPE_IDENTITY();
END

/* إعدادات: صف واحد فقط إن كان الفرع بلا إعداد */
IF NOT EXISTS (SELECT 1 FROM dbo.BusinessSettings WHERE BranchId = @BranchId AND IsDeleted = 0)
    INSERT INTO dbo.BusinessSettings
        (SyncId, CreatedAt, CreatedBy, IsDeleted, BranchId, ProductPricingEnabled, UpdateProductPriceOnPurchase, PeriodLockEnabled, LockedThroughDate, MultiCurrencyEnabled)
    VALUES (NEWID(), @Now, @By, 0, @BranchId, 1, 0, 0, NULL, 1);

IF NOT EXISTS (SELECT 1 FROM dbo.LoyaltySettings WHERE BranchId = @BranchId AND IsDeleted = 0)
    INSERT INTO dbo.LoyaltySettings
        (SyncId, CreatedAt, CreatedBy, IsDeleted, BranchId, PointsPerAmount, PointValueInCurrency, MinInvoiceAmountToEarn, MinPointsToRedeem, MaxRedeemPercentOfInvoice, PointsExpireAfterDays, EarnOnCreditSales, RoundEarnDown)
    VALUES (NEWID(), @Now, @By, 0, @BranchId, 1000, 100, 0, 1, 50, NULL, 1, 1);

IF NOT EXISTS (SELECT 1 FROM dbo.PrintBrandingSettings WHERE BranchId = @BranchId AND IsDeleted = 0)
    INSERT INTO dbo.PrintBrandingSettings
        (SyncId, CreatedAt, CreatedBy, IsDeleted, BranchId, CompanyName, Address, PhonePrimary, PhoneSecondary, Email, Details, CompanyIdNumber, CompanyIdIssuer, ShowHeaderText, ShowHeaderImage, ShowFooterText, FooterText, ShowFooterImage)
    VALUES
        (NEWID(), @Now, @By, 0, @BranchId, N'اختبار الحمل', N'', N'', N'', N'', N'', N'', N'', 1, 0, 1, N'', 0);

IF NOT EXISTS (SELECT 1 FROM dbo.ExchangeRates WHERE BranchId = @BranchId AND IsDeleted = 0 AND RateDate = CAST(@Now AS date))
    INSERT INTO dbo.ExchangeRates (SyncId, CreatedAt, CreatedBy, IsDeleted, BranchId, RateDate, UsdToIqd, Notes)
    VALUES (NEWID(), @Now, @By, 0, @BranchId, CAST(@Now AS date), 1320, N'سعر اختبار');

IF NOT EXISTS (SELECT 1 FROM dbo.CapitalEntries WHERE CreatedBy = @By AND BranchId = @BranchId)
    INSERT INTO dbo.CapitalEntries (SyncId, CreatedAt, CreatedBy, IsDeleted, BranchId, Amount, Date, Type, Notes)
    VALUES (NEWID(), @Now, @By, 0, @BranchId, 1000000, CAST(@Now AS date), N'Initial', N'رأس مال اختبار');

IF OBJECT_ID(N'dbo.EntityCustomFieldSettings', N'U') IS NOT NULL
BEGIN
    IF NOT EXISTS (SELECT 1 FROM dbo.EntityCustomFieldSettings WHERE EntityKind = 1 AND IsDeleted = 0)
        INSERT INTO dbo.EntityCustomFieldSettings (SyncId, CreatedAt, CreatedBy, IsDeleted, BranchId, EntityKind, DefinitionsJson)
        VALUES (NEWID(), @Now, @By, 0, @BranchId, 1, N'[]');
    IF NOT EXISTS (SELECT 1 FROM dbo.EntityCustomFieldSettings WHERE EntityKind = 2 AND IsDeleted = 0)
        INSERT INTO dbo.EntityCustomFieldSettings (SyncId, CreatedAt, CreatedBy, IsDeleted, BranchId, EntityKind, DefinitionsJson)
        VALUES (NEWID(), @Now, @By, 0, @BranchId, 2, N'[]');
    IF NOT EXISTS (SELECT 1 FROM dbo.EntityCustomFieldSettings WHERE EntityKind = 3 AND IsDeleted = 0)
        INSERT INTO dbo.EntityCustomFieldSettings (SyncId, CreatedAt, CreatedBy, IsDeleted, BranchId, EntityKind, DefinitionsJson)
        VALUES (NEWID(), @Now, @By, 0, @BranchId, 3, N'[]');
    IF NOT EXISTS (SELECT 1 FROM dbo.EntityCustomFieldSettings WHERE EntityKind = 4 AND IsDeleted = 0)
        INSERT INTO dbo.EntityCustomFieldSettings (SyncId, CreatedAt, CreatedBy, IsDeleted, BranchId, EntityKind, DefinitionsJson)
        VALUES (NEWID(), @Now, @By, 0, @BranchId, 4, N'[]');
END

IF NOT EXISTS (SELECT 1 FROM dbo.Permissions WHERE UserId = @UserId AND ScreenName = N'LoadTest')
    INSERT INTO dbo.Permissions
        (SyncId, CreatedAt, CreatedBy, IsDeleted, UserId, ScreenName, CanView, CanAdd, CanEdit, CanDelete, CanPrint, CanExport, CanEditPrice, IsViewOnly)
    VALUES (NEWID(), @Now, @By, 0, @UserId, N'LoadTest', 1, 1, 1, 1, 1, 1, 1, 0);

IF OBJECT_ID(N'dbo.SyncStates', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM dbo.SyncStates WHERE EntityType = N'LoadTest.Products')
    INSERT INTO dbo.SyncStates (EntityType, LastPulledAt, LastPushedAt, ServerCursor)
    VALUES (N'LoadTest.Products', NULL, NULL, NULL);

IF OBJECT_ID(N'dbo.CloudSyncSettings', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM dbo.CloudSyncSettings)
    INSERT INTO dbo.CloudSyncSettings (Id, ApiBaseUrl, Username, Password, AutoSyncEnabled, AutoSyncIntervalMinutes)
    VALUES (1, N'', N'', N'', 0, 15);

/* =====================================================================
   جدول أرقام للحلقة
   ===================================================================== */
DECLARE @MaxN int = (SELECT MAX(v) FROM (VALUES
    (@ProductCount), (@CustomerCount), (@SupplierCount), (@InvoiceCount),
    (@VoucherCount), (@ExpenseCount), (@OtherIncomeCount), (@AuditCount), (@MaintenanceCount)
) AS x(v));

IF @MaxN < 1
BEGIN
    RAISERROR(N'كل العدادات صفر. ارفع أحد الأرقام في رأس الملف.', 16, 1);
    RETURN;
END

IF OBJECT_ID(N'tempdb..#Nums') IS NOT NULL DROP TABLE #Nums;
CREATE TABLE #Nums (n int NOT NULL PRIMARY KEY);

INSERT INTO #Nums (n)
SELECT TOP (@MaxN) ROW_NUMBER() OVER (ORDER BY (SELECT NULL))
FROM sys.all_objects AS a
CROSS JOIN sys.all_objects AS b;

DECLARE @from int, @to int;

/* =====================================================================
   عملاء — حلقة
   ===================================================================== */
SET @from = 1;
WHILE @from <= @CustomerCount
BEGIN
    SET @to = @from + @BatchSize - 1;
    IF @to > @CustomerCount SET @to = @CustomerCount;

    INSERT INTO dbo.Customers
        (SyncId, CreatedAt, CreatedBy, IsDeleted, BranchId, Name, Phone, Address, FileNumber, Notes,
         MaxCreditLimit, MaxInstallmentDebt, ReliabilityScore, SalesRepresentativeId)
    SELECT
        NEWID(), @Now, @By, 0, @BranchId,
        N'عميل تجريبي ' + RIGHT('000000' + CAST(n.n AS varchar(6)), 6),
        N'077' + RIGHT('00000000' + CAST(n.n AS varchar(8)), 8),
        N'عنوان اختبار',
        N'LT-C-' + RIGHT('000000' + CAST(n.n AS varchar(6)), 6),
        N'LoadTest',
        2000000, 5000000, 70, @SalesRepId
    FROM #Nums AS n
    WHERE n.n BETWEEN @from AND @to
      AND NOT EXISTS (
          SELECT 1 FROM dbo.Customers c
          WHERE c.FileNumber = N'LT-C-' + RIGHT('000000' + CAST(n.n AS varchar(6)), 6)
            AND c.IsDeleted = 0);

    RAISERROR(N'عملاء حتى %d', 0, 1, @to) WITH NOWAIT;
    SET @from = @to + 1;
END

/* =====================================================================
   موردون — حلقة
   ===================================================================== */
SET @from = 1;
WHILE @from <= @SupplierCount
BEGIN
    SET @to = @from + @BatchSize - 1;
    IF @to > @SupplierCount SET @to = @SupplierCount;

    INSERT INTO dbo.Suppliers
        (SyncId, CreatedAt, CreatedBy, IsDeleted, BranchId, Name, Phone, Address, Notes)
    SELECT
        NEWID(), @Now, @By, 0, @BranchId,
        N'مورد تجريبي ' + RIGHT('000000' + CAST(n.n AS varchar(6)), 6),
        N'078' + RIGHT('00000000' + CAST(n.n AS varchar(8)), 8),
        N'عنوان اختبار',
        N'LT-SUP-' + RIGHT('000000' + CAST(n.n AS varchar(6)), 6)
    FROM #Nums AS n
    WHERE n.n BETWEEN @from AND @to
      AND NOT EXISTS (
          SELECT 1 FROM dbo.Suppliers s
          WHERE s.Notes = N'LT-SUP-' + RIGHT('000000' + CAST(n.n AS varchar(6)), 6)
            AND s.IsDeleted = 0);

    SET @from = @to + 1;
END
RAISERROR(N'الموردون اكتملوا', 0, 1) WITH NOWAIT;

/* =====================================================================
   منتجات — حلقة WHILE (مع سعر + وحدة + مخزون + ربط فرع)
   ===================================================================== */
SET @from = 1;
WHILE @from <= @ProductCount
BEGIN
    SET @to = @from + @BatchSize - 1;
    IF @to > @ProductCount SET @to = @ProductCount;

    IF COL_LENGTH(N'dbo.Products', N'ShowInCashier') IS NULL
        INSERT INTO dbo.Products
            (SyncId, CreatedAt, CreatedBy, IsDeleted, Name, Description, Barcode, CategoryId, Weight, WeightUnit, DiscountType, DiscountValue, PlateType)
        SELECT
            NEWID(), @Now, @By, 0,
            N'منتج تجريبي ' + RIGHT('00000000' + CAST(n.n AS varchar(8)), 8),
            N'بيانات اختبار الحمل',
            N'LT-P-' + RIGHT('00000000' + CAST(n.n AS varchar(8)), 8),
            @CategoryId, 1, N'قطعة', 0, 0, 0
        FROM #Nums AS n
        WHERE n.n BETWEEN @from AND @to
          AND NOT EXISTS (
              SELECT 1 FROM dbo.Products p
              WHERE p.Barcode = N'LT-P-' + RIGHT('00000000' + CAST(n.n AS varchar(8)), 8)
                AND p.IsDeleted = 0);
    ELSE
        INSERT INTO dbo.Products
            (SyncId, CreatedAt, CreatedBy, IsDeleted, Name, Description, Barcode, CategoryId, ShowInCashier, Weight, WeightUnit, DiscountType, DiscountValue, PlateType)
        SELECT
            NEWID(), @Now, @By, 0,
            N'منتج تجريبي ' + RIGHT('00000000' + CAST(n.n AS varchar(8)), 8),
            N'بيانات اختبار الحمل',
            N'LT-P-' + RIGHT('00000000' + CAST(n.n AS varchar(8)), 8),
            @CategoryId, 0, 1, N'قطعة', 0, 0, 0
        FROM #Nums AS n
        WHERE n.n BETWEEN @from AND @to
          AND NOT EXISTS (
              SELECT 1 FROM dbo.Products p
              WHERE p.Barcode = N'LT-P-' + RIGHT('00000000' + CAST(n.n AS varchar(8)), 8)
                AND p.IsDeleted = 0);

    INSERT INTO dbo.ProductPrices
        (SyncId, CreatedAt, CreatedBy, IsDeleted, ProductId, PricingTypeId, SalePrice, SalePriceUsd, PurchasePrice, PurchasePriceUsd)
    SELECT
        NEWID(), @Now, @By, 0, p.Id, @PricingTypeId,
        5000 + (p.Id % 40) * 250,
        0,
        3500 + (p.Id % 40) * 150,
        0
    FROM dbo.Products AS p
    WHERE p.CreatedBy = @By AND p.IsDeleted = 0
      AND p.Barcode >= N'LT-P-' + RIGHT('00000000' + CAST(@from AS varchar(8)), 8)
      AND p.Barcode <= N'LT-P-' + RIGHT('00000000' + CAST(@to AS varchar(8)), 8)
      AND NOT EXISTS (
          SELECT 1 FROM dbo.ProductPrices pp
          WHERE pp.ProductId = p.Id AND pp.PricingTypeId = @PricingTypeId AND pp.IsDeleted = 0);

    INSERT INTO dbo.ProductUnits
        (SyncId, CreatedAt, CreatedBy, IsDeleted, ProductId, PackagingTypeId, UnitName, ConversionFactor, IsDefault)
    SELECT NEWID(), @Now, @By, 0, p.Id, @PackagingTypeId, N'قطعة', 1, 1
    FROM dbo.Products AS p
    WHERE p.CreatedBy = @By AND p.IsDeleted = 0
      AND p.Barcode >= N'LT-P-' + RIGHT('00000000' + CAST(@from AS varchar(8)), 8)
      AND p.Barcode <= N'LT-P-' + RIGHT('00000000' + CAST(@to AS varchar(8)), 8)
      AND NOT EXISTS (SELECT 1 FROM dbo.ProductUnits u WHERE u.ProductId = p.Id AND u.IsDeleted = 0 AND u.IsDefault = 1);

    INSERT INTO dbo.WarehouseStocks
        (SyncId, CreatedAt, CreatedBy, IsDeleted, BranchId, WarehouseId, ProductId, Quantity, OpeningQuantity, UnitCost, MinQuantity)
    SELECT
        NEWID(), @Now, @By, 0, @BranchId, @WarehouseId, p.Id,
        20 + (p.Id % 80), 20 + (p.Id % 80), 3500, 5
    FROM dbo.Products AS p
    WHERE p.CreatedBy = @By AND p.IsDeleted = 0
      AND p.Barcode >= N'LT-P-' + RIGHT('00000000' + CAST(@from AS varchar(8)), 8)
      AND p.Barcode <= N'LT-P-' + RIGHT('00000000' + CAST(@to AS varchar(8)), 8)
      AND NOT EXISTS (
          SELECT 1 FROM dbo.WarehouseStocks ws
          WHERE ws.WarehouseId = @WarehouseId AND ws.ProductId = p.Id);

    IF OBJECT_ID(N'dbo.ProductBranches', N'U') IS NOT NULL
        INSERT INTO dbo.ProductBranches (ProductId, BranchId, CreatedAt)
        SELECT p.Id, @BranchId, @Now
        FROM dbo.Products AS p
        WHERE p.CreatedBy = @By AND p.IsDeleted = 0
          AND p.Barcode >= N'LT-P-' + RIGHT('00000000' + CAST(@from AS varchar(8)), 8)
          AND p.Barcode <= N'LT-P-' + RIGHT('00000000' + CAST(@to AS varchar(8)), 8)
          AND NOT EXISTS (
              SELECT 1 FROM dbo.ProductBranches pb
              WHERE pb.ProductId = p.Id AND pb.BranchId = @BranchId);

    RAISERROR(N'منتجات حتى %d', 0, 1, @to) WITH NOWAIT;
    SET @from = @to + 1;
END

/* مقاسات وألوان ودفعات وسيريالات لعينة من المنتجات (الجداول تمتلئ دون تضخيم كل منتج) */
INSERT INTO dbo.ProductSizes (SyncId, CreatedAt, CreatedBy, IsDeleted, ProductId, SizeName, SortOrder)
SELECT NEWID(), @Now, @By, 0, p.Id, s.SizeName, s.SortOrder
FROM (
    SELECT TOP (300) Id FROM dbo.Products WHERE CreatedBy = @By AND IsDeleted = 0 ORDER BY Id
) AS p
CROSS JOIN (VALUES (N'صغير', 1), (N'كبير', 2)) AS s(SizeName, SortOrder)
WHERE NOT EXISTS (
    SELECT 1 FROM dbo.ProductSizes z
    WHERE z.ProductId = p.Id AND z.SizeName = s.SizeName AND z.IsDeleted = 0);

INSERT INTO dbo.ProductColors (SyncId, CreatedAt, CreatedBy, IsDeleted, ProductId, ColorName, SortOrder)
SELECT NEWID(), @Now, @By, 0, p.Id, c.ColorName, c.SortOrder
FROM (
    SELECT TOP (300) Id FROM dbo.Products WHERE CreatedBy = @By AND IsDeleted = 0 ORDER BY Id
) AS p
CROSS JOIN (VALUES (N'أسود', 1), (N'أبيض', 2)) AS c(ColorName, SortOrder)
WHERE NOT EXISTS (
    SELECT 1 FROM dbo.ProductColors z
    WHERE z.ProductId = p.Id AND z.ColorName = c.ColorName AND z.IsDeleted = 0);

INSERT INTO dbo.ProductSizeStocks
    (SyncId, CreatedAt, CreatedBy, IsDeleted, BranchId, ProductId, ProductSizeId, WarehouseId, Quantity)
SELECT NEWID(), @Now, @By, 0, @BranchId, z.ProductId, z.Id, @WarehouseId, 10
FROM dbo.ProductSizes AS z
WHERE z.CreatedBy = @By AND z.IsDeleted = 0
  AND NOT EXISTS (
      SELECT 1 FROM dbo.ProductSizeStocks ss
      WHERE ss.ProductId = z.ProductId AND ss.ProductSizeId = z.Id AND ss.WarehouseId = @WarehouseId);

INSERT INTO dbo.ProductBatches
    (SyncId, CreatedAt, CreatedBy, IsDeleted, BranchId, ProductId, WarehouseId, BatchNumber, ExpiryDate, Quantity)
SELECT NEWID(), @Now, @By, 0, @BranchId, p.Id, @WarehouseId,
       N'LT-BATCH-' + CAST(p.Id AS nvarchar(20)),
       DATEADD(year, 1, @Now), 15
FROM (SELECT TOP (1500) Id FROM dbo.Products WHERE CreatedBy = @By AND IsDeleted = 0 ORDER BY Id) AS p
WHERE NOT EXISTS (
    SELECT 1 FROM dbo.ProductBatches b
    WHERE b.ProductId = p.Id AND b.BatchNumber = N'LT-BATCH-' + CAST(p.Id AS nvarchar(20)) AND b.IsDeleted = 0);

INSERT INTO dbo.ProductSerials
    (SyncId, CreatedAt, CreatedBy, IsDeleted, BranchId, ProductId, WarehouseId, SerialNumber, IsSold, InvoiceItemId)
SELECT NEWID(), @Now, @By, 0, @BranchId, p.Id, @WarehouseId,
       N'LT-SN-' + CAST(p.Id AS nvarchar(20)) + N'-' + CAST(s.k AS nvarchar(2)),
       0, NULL
FROM (SELECT TOP (800) Id FROM dbo.Products WHERE CreatedBy = @By AND IsDeleted = 0 ORDER BY Id) AS p
CROSS JOIN (VALUES (1), (2)) AS s(k)
WHERE NOT EXISTS (
    SELECT 1 FROM dbo.ProductSerials sr
    WHERE sr.SerialNumber = N'LT-SN-' + CAST(p.Id AS nvarchar(20)) + N'-' + CAST(s.k AS nvarchar(2))
      AND sr.IsDeleted = 0);

IF (SELECT COUNT(*) FROM dbo.Products WHERE CreatedBy = @By AND IsDeleted = 0) >= 2
   AND NOT EXISTS (SELECT 1 FROM dbo.ProductOffers WHERE CreatedBy = @By AND IsDeleted = 0)
BEGIN
    DECLARE @GiftId int, @TrigId int;
    SELECT TOP 1 @TrigId = Id FROM dbo.Products WHERE CreatedBy = @By AND IsDeleted = 0 ORDER BY Id;
    SELECT TOP 1 @GiftId = Id FROM dbo.Products WHERE CreatedBy = @By AND IsDeleted = 0 AND Id <> @TrigId ORDER BY Id;
    INSERT INTO dbo.ProductOffers
        (SyncId, CreatedAt, CreatedBy, IsDeleted, Name, IsActive, TriggerProductId, TriggerQuantity, GiftProductId, GiftQuantity, Notes)
    VALUES
        (NEWID(), @Now, @By, 0, N'عرض اختبار الحمل', 1, @TrigId, 10, @GiftId, 1, N'LoadTest');
END

/* فهارس مؤقتة للربط */
IF OBJECT_ID(N'tempdb..#Cust') IS NOT NULL DROP TABLE #Cust;
SELECT Id, ROW_NUMBER() OVER (ORDER BY Id) AS rn
INTO #Cust
FROM dbo.Customers
WHERE CreatedBy = @By AND IsDeleted = 0 AND FileNumber LIKE N'LT-C-%';
CREATE UNIQUE CLUSTERED INDEX IX_Cust ON #Cust(rn);
DECLARE @CustCnt int = (SELECT COUNT(*) FROM #Cust);

IF OBJECT_ID(N'tempdb..#Sup') IS NOT NULL DROP TABLE #Sup;
SELECT Id, ROW_NUMBER() OVER (ORDER BY Id) AS rn
INTO #Sup
FROM dbo.Suppliers
WHERE CreatedBy = @By AND IsDeleted = 0;
CREATE UNIQUE CLUSTERED INDEX IX_Sup ON #Sup(rn);
DECLARE @SupCnt int = (SELECT COUNT(*) FROM #Sup);

IF OBJECT_ID(N'tempdb..#Prod') IS NOT NULL DROP TABLE #Prod;
SELECT Id, Name, ROW_NUMBER() OVER (ORDER BY Id) AS rn
INTO #Prod
FROM dbo.Products
WHERE CreatedBy = @By AND IsDeleted = 0 AND Barcode LIKE N'LT-P-%';
CREATE UNIQUE CLUSTERED INDEX IX_Prod ON #Prod(rn);
DECLARE @ProdCnt int = (SELECT COUNT(*) FROM #Prod);

IF @CustCnt = 0 OR @ProdCnt = 0 OR @SupCnt = 0
BEGIN
    RAISERROR(N'تعذر تجهيز العملاء أو المنتجات أو الموردين.', 16, 1);
    RETURN;
END

/* =====================================================================
   فواتير + 3 أسطر — حلقة
   ===================================================================== */
DECLARE @NewInv TABLE (Id int NOT NULL, n int NOT NULL, InvoiceType nvarchar(20) NOT NULL, NetAmount decimal(18,2) NOT NULL);

SET @from = 1;
WHILE @from <= @InvoiceCount
BEGIN
    SET @to = @from + @BatchSize - 1;
    IF @to > @InvoiceCount SET @to = @InvoiceCount;

    DELETE FROM @NewInv;

    INSERT INTO dbo.Invoices
        (SyncId, CreatedAt, CreatedBy, IsDeleted, BranchId, InvoiceNumber, InvoiceType,
         CustomerId, SupplierId, DriverId, SalesRepresentativeId, WarehouseId, PaymentMethod,
         Currency, FxRate, TotalAmount, DiscountAmount, NetAmount, CompanyFeePercentage, CompanyFeeAmount,
         TransportFeeAmount, PurchaseExpenseAmount, RoundingAmount, RoundingType, CashBoxId, Date, CreditDueDate,
         Notes, PaidAmount, RemainingAmount, IsCreditPaid, HoldStatus, LoyaltyPointsEarned, LoyaltyPointsRedeemed, LoyaltyRedeemDiscountAmount)
    OUTPUT inserted.Id,
           CAST(REPLACE(inserted.InvoiceNumber, N'LT-S-', N'') AS int),
           inserted.InvoiceType,
           inserted.NetAmount
        INTO @NewInv (Id, n, InvoiceType, NetAmount)
    SELECT
        NEWID(), @Now, @By, 0, @BranchId,
        N'LT-S-' + RIGHT('00000000' + CAST(n.n AS varchar(8)), 8),
        CASE WHEN n.n % 20 = 0 THEN N'Installment' WHEN n.n % 17 = 0 THEN N'Purchase' ELSE N'Sale' END,
        CASE WHEN n.n % 17 = 0 THEN NULL ELSE c.Id END,
        CASE WHEN n.n % 17 = 0 THEN s.Id ELSE NULL END,
        CASE WHEN n.n % 11 = 0 THEN @DriverId ELSE NULL END,
        @SalesRepId,
        @WarehouseId,
        CASE WHEN n.n % 20 = 0 THEN N'Installment' WHEN n.n % 7 = 0 THEN N'Credit' ELSE N'Cash' END,
        N'IQD', 1,
        (1 + (n.n % 3)) * (5000 + (n.n % 40) * 250),
        0,
        (1 + (n.n % 3)) * (5000 + (n.n % 40) * 250),
        0, 0, 0, 0, 0, N'None',
        CASE WHEN n.n % 7 = 0 OR n.n % 20 = 0 THEN NULL ELSE @CashBoxId END,
        DATEADD(day, -(n.n % 400), @Now),
        CASE WHEN n.n % 7 = 0 OR n.n % 20 = 0 THEN DATEADD(day, 30, @Now) ELSE NULL END,
        N'LoadTest',
        CASE WHEN n.n % 7 = 0 OR n.n % 20 = 0 THEN 0 ELSE (1 + (n.n % 3)) * (5000 + (n.n % 40) * 250) END,
        CASE WHEN n.n % 7 = 0 OR n.n % 20 = 0 THEN (1 + (n.n % 3)) * (5000 + (n.n % 40) * 250) ELSE 0 END,
        CASE WHEN n.n % 7 = 0 OR n.n % 20 = 0 THEN 0 ELSE 1 END,
        0, 0, 0, 0
    FROM #Nums AS n
    INNER JOIN #Cust AS c ON c.rn = ((n.n - 1) % @CustCnt) + 1
    INNER JOIN #Sup AS s ON s.rn = ((n.n - 1) % @SupCnt) + 1
    WHERE n.n BETWEEN @from AND @to
      AND NOT EXISTS (
          SELECT 1 FROM dbo.Invoices i
          WHERE i.BranchId = @BranchId
            AND i.InvoiceNumber = N'LT-S-' + RIGHT('00000000' + CAST(n.n AS varchar(8)), 8)
            AND i.IsDeleted = 0);

    INSERT INTO dbo.InvoiceItems
        (SyncId, CreatedAt, CreatedBy, IsDeleted, BranchId, InvoiceId, ProductId, PricingTypeId, ItemName,
         Quantity, UnitPrice, DiscountPercent, DiscountAmount, TotalPrice, WarehouseId, IsOfferGift)
    SELECT
        NEWID(), @Now, @By, 0, @BranchId, inv.Id, pr.Id, @PricingTypeId, pr.Name,
        1 + (ln.k % 3),
        5000 + ((inv.n + ln.k) % 40) * 250,
        0, 0,
        (1 + (ln.k % 3)) * (5000 + ((inv.n + ln.k) % 40) * 250),
        @WarehouseId, 0
    FROM @NewInv AS inv
    CROSS JOIN (VALUES (1), (2), (3)) AS ln(k)
    INNER JOIN #Prod AS pr ON pr.rn = ((inv.n + ln.k - 1) % @ProdCnt) + 1;

    RAISERROR(N'فواتير حتى %d', 0, 1, @to) WITH NOWAIT;
    SET @from = @to + 1;
END

/* خطط أقساط لفواتير النوع Installment */
INSERT INTO dbo.InstallmentPlans
    (SyncId, CreatedAt, CreatedBy, IsDeleted, BranchId, InvoiceId, CustomerId, FileNumber, TotalAmount,
     NumberOfInstallments, InstallmentAmount, StartDate, InstallmentType, CompanyFeePercentage, CompanyFeeAmount,
     GuarantorName, GuarantorPhone, SalespersonUserId, CollectionCommissionRate)
SELECT
    NEWID(), @Now, @By, 0, @BranchId, i.Id, i.CustomerId,
    N'LT-INST-' + i.InvoiceNumber,
    i.NetAmount, 6, ROUND(i.NetAmount / 6.0, 2), i.Date, N'Manual', 0, 0,
    NULL, NULL, @UserId, 0
FROM dbo.Invoices AS i
WHERE i.CreatedBy = @By AND i.IsDeleted = 0 AND i.InvoiceType = N'Installment' AND i.CustomerId IS NOT NULL
  AND NOT EXISTS (SELECT 1 FROM dbo.InstallmentPlans pl WHERE pl.InvoiceId = i.Id AND pl.IsDeleted = 0);

INSERT INTO dbo.Installments
    (SyncId, CreatedAt, CreatedBy, IsDeleted, BranchId, InstallmentPlanId, DueDate, Amount, PaidAmount, RemainingAmount, Status, PaymentDate, CashBoxId)
SELECT
    NEWID(), @Now, @By, 0, @BranchId, pl.Id,
    DATEADD(month, k.n, pl.StartDate),
    pl.InstallmentAmount, 0, pl.InstallmentAmount, N'Pending', NULL, NULL
FROM dbo.InstallmentPlans AS pl
CROSS JOIN (VALUES (1),(2),(3),(4),(5),(6)) AS k(n)
WHERE pl.CreatedBy = @By AND pl.IsDeleted = 0
  AND NOT EXISTS (
      SELECT 1 FROM dbo.Installments ins
      WHERE ins.InstallmentPlanId = pl.Id AND ins.DueDate = DATEADD(month, k.n, pl.StartDate) AND ins.IsDeleted = 0);

/* =====================================================================
   سندات — حلقة
   ===================================================================== */
SET @from = 1;
WHILE @from <= @VoucherCount
BEGIN
    SET @to = @from + @BatchSize - 1;
    IF @to > @VoucherCount SET @to = @VoucherCount;

    INSERT INTO dbo.Vouchers
        (SyncId, CreatedAt, CreatedBy, IsDeleted, BranchId, VoucherNumber, VoucherType, Currency, FxRate,
         Amount, BankFees, CustomerId, SupplierId, InvestorId, EmployeeId, CashBoxId, BankAccountId, Date, Notes, IsReconciled)
    SELECT
        NEWID(), @Now, @By, 0, @BranchId,
        N'LT-V-' + RIGHT('00000000' + CAST(n.n AS varchar(8)), 8),
        CASE WHEN n.n % 5 = 0 THEN N'Payment' ELSE N'Receipt' END,
        N'IQD', 1,
        10000 + (n.n % 50) * 1000,
        0,
        CASE WHEN n.n % 5 = 0 THEN NULL ELSE c.Id END,
        CASE WHEN n.n % 5 = 0 THEN s.Id ELSE NULL END,
        NULL, NULL, @CashBoxId, NULL,
        DATEADD(day, -(n.n % 400), @Now),
        N'LoadTest', 0
    FROM #Nums AS n
    INNER JOIN #Cust AS c ON c.rn = ((n.n - 1) % @CustCnt) + 1
    INNER JOIN #Sup AS s ON s.rn = ((n.n - 1) % @SupCnt) + 1
    WHERE n.n BETWEEN @from AND @to
      AND NOT EXISTS (
          SELECT 1 FROM dbo.Vouchers v
          WHERE v.BranchId = @BranchId
            AND v.VoucherNumber = N'LT-V-' + RIGHT('00000000' + CAST(n.n AS varchar(8)), 8)
            AND v.IsDeleted = 0);

    RAISERROR(N'سندات حتى %d', 0, 1, @to) WITH NOWAIT;
    SET @from = @to + 1;
END

INSERT INTO dbo.VoucherAttachments
    (SyncId, CreatedAt, CreatedBy, IsDeleted, BranchId, VoucherId, FileName, FilePath, Description)
SELECT TOP (200)
    NEWID(), @Now, @By, 0, @BranchId, v.Id,
    N'loadtest.txt', N'loadtest://voucher/' + v.VoucherNumber, N'مرفق وهمي للاختبار'
FROM dbo.Vouchers AS v
WHERE v.CreatedBy = @By AND v.IsDeleted = 0
  AND NOT EXISTS (SELECT 1 FROM dbo.VoucherAttachments a WHERE a.VoucherId = v.Id AND a.CreatedBy = @By);

/* مصاريف */
SET @from = 1;
WHILE @from <= @ExpenseCount
BEGIN
    SET @to = @from + @BatchSize - 1;
    IF @to > @ExpenseCount SET @to = @ExpenseCount;

    INSERT INTO dbo.Expenses
        (SyncId, CreatedAt, CreatedBy, IsDeleted, BranchId, ExpenseTypeId, Currency, FxRate, Amount, Date, CashBoxId, Notes)
    SELECT
        NEWID(), @Now, @By, 0, @BranchId, @ExpenseTypeId, N'IQD', 1,
        5000 + (n.n % 30) * 500,
        DATEADD(day, -(n.n % 400), @Now),
        @CashBoxId,
        N'LT-EXP-' + RIGHT('00000000' + CAST(n.n AS varchar(8)), 8)
    FROM #Nums AS n
    WHERE n.n BETWEEN @from AND @to
      AND NOT EXISTS (
          SELECT 1 FROM dbo.Expenses e
          WHERE e.Notes = N'LT-EXP-' + RIGHT('00000000' + CAST(n.n AS varchar(8)), 8) AND e.IsDeleted = 0);

    SET @from = @to + 1;
END

/* إيرادات أخرى */
IF OBJECT_ID(N'dbo.OtherIncomes', N'U') IS NOT NULL AND @IncomeTypeId IS NOT NULL
BEGIN
    SET @from = 1;
    WHILE @from <= @OtherIncomeCount
    BEGIN
        SET @to = @from + @BatchSize - 1;
        IF @to > @OtherIncomeCount SET @to = @OtherIncomeCount;

        INSERT INTO dbo.OtherIncomes
            (SyncId, CreatedAt, CreatedBy, IsDeleted, BranchId, IncomeNumber, OtherIncomeTypeId, Currency, FxRate, Amount, Date, CashBoxId, Notes)
        SELECT
            NEWID(), @Now, @By, 0, @BranchId,
            N'LT-IN-' + RIGHT('00000000' + CAST(n.n AS varchar(8)), 8),
            @IncomeTypeId, N'IQD', 1,
            8000 + (n.n % 20) * 250,
            DATEADD(day, -(n.n % 200), @Now),
            @CashBoxId, N'LoadTest'
        FROM #Nums AS n
        WHERE n.n BETWEEN @from AND @to
          AND NOT EXISTS (
              SELECT 1 FROM dbo.OtherIncomes o
              WHERE o.BranchId = @BranchId
                AND o.IncomeNumber = N'LT-IN-' + RIGHT('00000000' + CAST(n.n AS varchar(8)), 8)
                AND o.IsDeleted = 0);

        SET @from = @to + 1;
    END
END

/* تحويل بين قاصة وبنك، وصيرفة */
IF NOT EXISTS (SELECT 1 FROM dbo.Transfers WHERE CreatedBy = @By)
    INSERT INTO dbo.Transfers
        (SyncId, CreatedAt, CreatedBy, IsDeleted, BranchId, FromType, FromId, ToType, ToId, Currency, FxRate, Amount, Date, Notes)
    SELECT NEWID(), @Now, @By, 0, @BranchId, N'CashBox', @CashBoxId, N'Bank', @BankId, N'IQD', 1,
           25000 + n.n * 100, DATEADD(day, -n.n, @Now), N'LoadTest'
    FROM #Nums AS n
    WHERE n.n <= 40;

IF NOT EXISTS (SELECT 1 FROM dbo.CurrencyExchanges WHERE CreatedBy = @By)
    INSERT INTO dbo.CurrencyExchanges
        (SyncId, CreatedAt, CreatedBy, IsDeleted, BranchId, FromCashBoxId, ToCashBoxId, FromCurrency, ToCurrency, FromAmount, ToAmount, FxRate, Date, Notes)
    SELECT NEWID(), @Now, @By, 0, @BranchId, @UsdCashBoxId, @CashBoxId, N'USD', N'IQD',
           100, 132000, 1320, DATEADD(day, -n.n, @Now), N'LoadTest'
    FROM #Nums AS n
    WHERE n.n <= 20;

/* مستثمر وأرباح */
IF NOT EXISTS (SELECT 1 FROM dbo.InvestorTransactions WHERE CreatedBy = @By)
    INSERT INTO dbo.InvestorTransactions
        (SyncId, CreatedAt, CreatedBy, IsDeleted, BranchId, InvestorId, Type, Amount, Date, Notes)
    SELECT NEWID(), @Now, @By, 0, @BranchId, @InvestorId, N'Deposit', 100000, DATEADD(day, -n.n, @Now), N'LoadTest'
    FROM #Nums AS n WHERE n.n <= 15;

IF NOT EXISTS (SELECT 1 FROM dbo.ProfitDistributions WHERE CreatedBy = @By)
BEGIN
    INSERT INTO dbo.ProfitDistributions
        (SyncId, CreatedAt, CreatedBy, IsDeleted, BranchId, Date, TotalProfit, DistributedAmount)
    VALUES (NEWID(), @Now, @By, 0, @BranchId, CAST(@Now AS date), 500000, 500000);

    DECLARE @DistId int = SCOPE_IDENTITY();
    INSERT INTO dbo.ProfitDistributionDetails
        (SyncId, CreatedAt, CreatedBy, IsDeleted, BranchId, ProfitDistributionId, InvestorId, ProfitPercentage, Amount)
    VALUES (NEWID(), @Now, @By, 0, @BranchId, @DistId, @InvestorId, 100, 500000);
END

/* ولاء */
INSERT INTO dbo.CustomerLoyaltyAccounts
    (SyncId, CreatedAt, CreatedBy, IsDeleted, BranchId, CustomerId, PointsBalance, LifetimeEarned, LifetimeRedeemed, Tier, LastEarnedAt)
SELECT NEWID(), @Now, @By, 0, @BranchId, c.Id, 100, 100, 0, N'Standard', @Now
FROM (SELECT TOP (400) Id FROM #Cust ORDER BY rn) AS c
WHERE NOT EXISTS (
    SELECT 1 FROM dbo.CustomerLoyaltyAccounts a WHERE a.CustomerId = c.Id AND a.IsDeleted = 0);

INSERT INTO dbo.LoyaltyPointTransactions
    (SyncId, CreatedAt, CreatedBy, IsDeleted, BranchId, CustomerId, InvoiceId, Type, Points, UnitValue, CurrencyAmount, BalanceAfter, Note, CreatedByUserId)
SELECT NEWID(), @Now, @By, 0, @BranchId, a.CustomerId, NULL, N'Earn', 100, 100, 10000, 100, N'LoadTest', @UserId
FROM dbo.CustomerLoyaltyAccounts AS a
WHERE a.CreatedBy = @By
  AND NOT EXISTS (
      SELECT 1 FROM dbo.LoyaltyPointTransactions t
      WHERE t.CustomerId = a.CustomerId AND t.CreatedBy = @By);

/* مندوبون */
IF NOT EXISTS (SELECT 1 FROM dbo.SalesRepCommissionRules WHERE CreatedBy = @By)
    INSERT INTO dbo.SalesRepCommissionRules
        (SyncId, CreatedAt, CreatedBy, IsDeleted, BranchId, SalesRepresentativeId, CommissionType, Percentage, FixedAmount, ProductId, CustomerId, IsActive, Notes)
    VALUES (NEWID(), @Now, @By, 0, @BranchId, @SalesRepId, N'PercentOfSales', 2, 0, NULL, NULL, 1, N'LoadTest');

IF NOT EXISTS (SELECT 1 FROM dbo.SalesRepTargets WHERE CreatedBy = @By)
    INSERT INTO dbo.SalesRepTargets
        (SyncId, CreatedAt, CreatedBy, IsDeleted, BranchId, SalesRepresentativeId, PeriodStart, PeriodEnd, TargetAmount, Notes)
    VALUES (NEWID(), @Now, @By, 0, @BranchId, @SalesRepId, DATEFROMPARTS(YEAR(@Now), MONTH(@Now), 1), EOMONTH(@Now), 5000000, N'LoadTest');

INSERT INTO dbo.SalesRepCommissionEntries
    (SyncId, CreatedAt, CreatedBy, IsDeleted, BranchId, SalesRepresentativeId, InvoiceId, CustomerId, InvoiceDate,
     CommissionType, BaseAmount, CommissionAmount, PaidAmount, Currency, Status, Notes)
SELECT TOP (250)
    NEWID(), @Now, @By, 0, @BranchId, @SalesRepId, i.Id, i.CustomerId, i.Date,
    N'PercentOfSales', i.NetAmount, ROUND(i.NetAmount * 0.02, 2), 0, N'IQD', N'Unpaid', N'LoadTest'
FROM dbo.Invoices AS i
WHERE i.CreatedBy = @By AND i.InvoiceType = N'Sale' AND i.IsDeleted = 0
  AND NOT EXISTS (SELECT 1 FROM dbo.SalesRepCommissionEntries e WHERE e.InvoiceId = i.Id AND e.CreatedBy = @By);

INSERT INTO dbo.SalesRepCollections
    (SyncId, CreatedAt, CreatedBy, IsDeleted, BranchId, SalesRepresentativeId, CustomerId, Amount, Currency, CollectionDate,
     ReceiptNumber, PaymentMethod, HandedOverAmount, Notes)
SELECT TOP (150)
    NEWID(), @Now, @By, 0, @BranchId, @SalesRepId, c.Id, 25000, N'IQD', @Now,
    N'LT-COL-' + CAST(c.rn AS nvarchar(10)), N'Cash', 0, N'LoadTest'
FROM #Cust AS c
WHERE c.rn <= 150
  AND NOT EXISTS (
      SELECT 1 FROM dbo.SalesRepCollections sc
      WHERE sc.ReceiptNumber = N'LT-COL-' + CAST(c.rn AS nvarchar(10)) AND sc.IsDeleted = 0);

/* صيانة ومرفقات عملاء */
IF OBJECT_ID(N'dbo.MaintenanceRecords', N'U') IS NOT NULL
    INSERT INTO dbo.MaintenanceRecords
        (SyncId, CreatedAt, CreatedBy, IsDeleted, BranchId, RecordNumber, Date, CustomerId, ProductId, ProductName,
         SerialNumber, CostAmount, Notes, Status, CashBoxId, Currency, FxRate)
    SELECT
        NEWID(), @Now, @By, 0, @BranchId,
        N'LT-M-' + RIGHT('000000' + CAST(n.n AS varchar(6)), 6),
        DATEADD(day, -(n.n % 90), @Now),
        c.Id, p.Id, p.Name,
        N'LT-IMEI-' + CAST(n.n AS varchar(10)),
        15000, N'LoadTest', 2, @CashBoxId, 0, 1
    FROM #Nums AS n
    INNER JOIN #Cust AS c ON c.rn = ((n.n - 1) % @CustCnt) + 1
    INNER JOIN #Prod AS p ON p.rn = ((n.n - 1) % @ProdCnt) + 1
    WHERE n.n <= @MaintenanceCount
      AND NOT EXISTS (
          SELECT 1 FROM dbo.MaintenanceRecords m
          WHERE m.BranchId = @BranchId
            AND m.RecordNumber = N'LT-M-' + RIGHT('000000' + CAST(n.n AS varchar(6)), 6));

INSERT INTO dbo.CustomerAttachments
    (SyncId, CreatedAt, CreatedBy, IsDeleted, BranchId, CustomerId, FileName, FilePath, Description)
SELECT TOP (200)
    NEWID(), @Now, @By, 0, @BranchId, c.Id, N'loadtest.txt', N'loadtest://customer/' + CAST(c.Id AS nvarchar(20)), N'مرفق وهمي'
FROM #Cust AS c
WHERE NOT EXISTS (SELECT 1 FROM dbo.CustomerAttachments a WHERE a.CustomerId = c.Id AND a.CreatedBy = @By);

/* نقل مخزني — يحتاج مخزناً ثانياً */
IF @Warehouse2Id IS NOT NULL AND NOT EXISTS (SELECT 1 FROM dbo.WarehouseTransfers WHERE CreatedBy = @By)
BEGIN
    INSERT INTO dbo.WarehouseTransfers
        (SyncId, CreatedAt, CreatedBy, IsDeleted, BranchId, TransferNumber, FromWarehouseId, ToWarehouseId, Date, Notes)
    VALUES (NEWID(), @Now, @By, 0, @BranchId, N'LT-WT-0001', @WarehouseId, @Warehouse2Id, @Now, N'LoadTest');

    DECLARE @WtId int = SCOPE_IDENTITY();
    INSERT INTO dbo.WarehouseTransferItems
        (SyncId, CreatedAt, CreatedBy, IsDeleted, BranchId, WarehouseTransferId, ProductId, Quantity)
    SELECT TOP (20) NEWID(), @Now, @By, 0, @BranchId, @WtId, p.Id, 1
    FROM #Prod AS p
    ORDER BY p.rn;
END

/* ملاحظات ومهام ودخول وسجل عمليات */
INSERT INTO dbo.UserNotes (SyncId, CreatedAt, CreatedBy, IsDeleted, UserId, Title, Content, LastEditedAt)
SELECT NEWID(), @Now, @By, 0, @UserId,
       N'ملاحظة اختبار ' + CAST(n.n AS nvarchar(10)),
       N'محتوى اختبار الحمل', @Now
FROM #Nums AS n
WHERE n.n <= 80
  AND NOT EXISTS (SELECT 1 FROM dbo.UserNotes un WHERE un.CreatedBy = @By AND un.Title = N'ملاحظة اختبار ' + CAST(n.n AS nvarchar(10)));

INSERT INTO dbo.UserTasks
    (SyncId, CreatedAt, CreatedBy, IsDeleted, UserId, AssignedByUserId, Title, Details, Status, DueDate)
SELECT NEWID(), @Now, @By, 0, @UserId, @UserId,
       N'مهمة اختبار ' + CAST(n.n AS nvarchar(10)),
       N'LoadTest', N'Pending', DATEADD(day, 7, @Now)
FROM #Nums AS n
WHERE n.n <= 80
  AND NOT EXISTS (SELECT 1 FROM dbo.UserTasks t WHERE t.CreatedBy = @By AND t.Title = N'مهمة اختبار ' + CAST(n.n AS nvarchar(10)));

INSERT INTO dbo.UserLoginLogs (SyncId, CreatedAt, CreatedBy, IsDeleted, UserId, Username, LoginAt, LogoutAt, MachineName)
SELECT NEWID(), @Now, @By, 0, @UserId, N'loadtest', DATEADD(hour, -n.n, @Now), DATEADD(hour, -n.n + 1, @Now), N'LOADTEST-PC'
FROM #Nums AS n
WHERE n.n <= 120
  AND (SELECT COUNT(*) FROM dbo.UserLoginLogs WHERE CreatedBy = @By) < 120;

SET @from = 1;
WHILE @from <= @AuditCount
BEGIN
    SET @to = @from + @BatchSize - 1;
    IF @to > @AuditCount SET @to = @AuditCount;

    INSERT INTO dbo.AuditLogs
        (SyncId, CreatedAt, CreatedBy, IsDeleted, UserId, BranchId, Action, EntityName, EntityId, OldValues, NewValues, Timestamp, IpAddress, DeviceInfo)
    SELECT
        NEWID(), @Now, @By, 0, @UserId, @BranchId, N'Add', N'Product', n.n, NULL, N'{"source":"LoadTest"}',
        DATEADD(minute, -n.n, @Now), N'127.0.0.1', N'LoadTest'
    FROM #Nums AS n
    WHERE n.n BETWEEN @from AND @to
      AND (SELECT COUNT(*) FROM dbo.AuditLogs WHERE CreatedBy = @By) < @AuditCount;

    SET @from = @to + 1;
END

RAISERROR(N'اكتمل إدخال بيانات اختبار الحمل.', 0, 1) WITH NOWAIT;

SELECT
    (SELECT COUNT(*) FROM dbo.Products WHERE CreatedBy = @By AND IsDeleted = 0) AS Products,
    (SELECT COUNT(*) FROM dbo.Customers WHERE CreatedBy = @By AND IsDeleted = 0) AS Customers,
    (SELECT COUNT(*) FROM dbo.Suppliers WHERE CreatedBy = @By AND IsDeleted = 0) AS Suppliers,
    (SELECT COUNT(*) FROM dbo.Invoices WHERE CreatedBy = @By AND IsDeleted = 0) AS Invoices,
    (SELECT COUNT(*) FROM dbo.InvoiceItems WHERE CreatedBy = @By AND IsDeleted = 0) AS InvoiceItems,
    (SELECT COUNT(*) FROM dbo.Vouchers WHERE CreatedBy = @By AND IsDeleted = 0) AS Vouchers,
    (SELECT COUNT(*) FROM dbo.WarehouseStocks WHERE CreatedBy = @By AND IsDeleted = 0) AS Stocks,
    (SELECT COUNT(*) FROM dbo.Expenses WHERE CreatedBy = @By AND IsDeleted = 0) AS Expenses;
GO
