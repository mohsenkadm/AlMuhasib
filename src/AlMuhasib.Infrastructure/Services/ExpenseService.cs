using AlMuhasib.Core.Entities;
using AlMuhasib.Core.Enums;
using AlMuhasib.Core.Helpers;
using AlMuhasib.Core.Interfaces;
using AlMuhasib.Core.Interfaces.Services;
using AlMuhasib.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AlMuhasib.Infrastructure.Services;

public class ExpenseService : IExpenseService
{
    private readonly IDbContextFactory<AppDbContext> _contextFactory;
    private readonly ICurrentUserService _currentUserService;

    public ExpenseService(IDbContextFactory<AppDbContext> contextFactory, ICurrentUserService currentUserService)
    {
        _contextFactory = contextFactory;
        _currentUserService = currentUserService;
    }

    public async Task<IEnumerable<ExpenseType>> GetAllExpenseTypesAsync()
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        return await context.ExpenseTypes.OrderBy(et => et.Name).ToListAsync();
    }

    public async Task EnsureDefaultExpenseTypesAsync()
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        if (await context.ExpenseTypes.AnyAsync())
            return;

        var defaults = new[]
        {
            "إيجار",
            "كهرباء",
            "ماء",
            "إنترنت",
            "رواتب",
            "صيانة",
            "نقل",
            "قرطاسية",
            "دعاية",
            "مصاريف متنوعة"
        };

        var username = _currentUserService.Username ?? "system";
        foreach (var name in defaults)
        {
            await context.ExpenseTypes.AddAsync(new ExpenseType
            {
                Name = name,
                CreatedBy = username
            });
        }

        await context.SaveChangesAsync();
    }

    public async Task<ExpenseType> AddExpenseTypeAsync(string name)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        var trimmed = name.Trim();

        if (await context.ExpenseTypes.AnyAsync(et => et.Name == trimmed))
            throw new InvalidOperationException("اسم نوع المصروف موجود مسبقاً");

        var softDeleted = await context.ExpenseTypes
            .IgnoreQueryFilters()
            .Where(et => et.IsDeleted && et.Name == trimmed)
            .OrderByDescending(et => et.DeletedAt)
            .FirstOrDefaultAsync();

        if (softDeleted is not null)
        {
            softDeleted.RestoreFromSoftDelete(_currentUserService.Username);
            softDeleted.Name = trimmed;
            await context.SaveChangesAsync();
            return softDeleted;
        }

        var expenseType = new ExpenseType
        {
            Name = trimmed,
            CreatedBy = _currentUserService.Username
        };
        await context.ExpenseTypes.AddAsync(expenseType);
        await context.SaveChangesAsync();
        return expenseType;
    }

    public async Task UpdateExpenseTypeAsync(int id, string name)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        var expenseType = await context.ExpenseTypes.FindAsync(id)
            ?? throw new InvalidOperationException("نوع المصروف غير موجود");
        expenseType.Name = name;
        await context.SaveChangesAsync();
    }

    public async Task DeleteExpenseTypeAsync(int id)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        var expenseType = await context.ExpenseTypes.FindAsync(id)
            ?? throw new InvalidOperationException("نوع المصروف غير موجود");
        var hasExpenses = await context.Expenses.AnyAsync(e => e.ExpenseTypeId == id);
        if (hasExpenses) throw new InvalidOperationException("لا يمكن حذف نوع مصروف مرتبط بمصاريف");
        expenseType.MarkSoftDeleted(_currentUserService.Username);
        await context.SaveChangesAsync();
    }

    public async Task<Expense> AddExpenseAsync(
        int expenseTypeId,
        decimal amount,
        DateTime date,
        int cashBoxId,
        string? notes,
        AccountingCurrency? currency = null,
        decimal fxRate = 1m)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        await using var transaction = await context.Database.BeginTransactionAsync();
        try
        {
            var cashBox = await context.CashBoxes.FindAsync(cashBoxId)
                ?? throw new InvalidOperationException("القاصة غير موجودة");
            var resolvedCurrency = currency ?? cashBox.Currency;
            AccountingCurrencyRules.EnsureSameCurrency(
                resolvedCurrency, cashBox.Currency, "المصروف", "القاصة");
            (resolvedCurrency, var resolvedFx) = await MultiCurrencyFeatureGate.ApplyForWriteAsync(
                context, resolvedCurrency, fxRate, "مصروف");
            AccountingCurrencyRules.EnsureSameCurrency(
                resolvedCurrency, cashBox.Currency, "المصروف", "القاصة");
            if (cashBox.Balance < amount)
                throw new InvalidOperationException($"رصيد القاصة غير كافٍ. الرصيد الحالي: {cashBox.Balance:N0}");

            cashBox.Balance -= amount;
            var expense = new Expense
            {
                ExpenseTypeId = expenseTypeId,
                Amount = amount,
                Date = date,
                CashBoxId = cashBoxId,
                Notes = notes,
                Currency = resolvedCurrency,
                FxRate = resolvedFx
            };
            await context.Expenses.AddAsync(expense);
            await context.SaveChangesAsync();

            if (_currentUserService.UserId.HasValue)
            {
                await context.AuditLogs.AddAsync(new AuditLog
                {
                    UserId = _currentUserService.UserId.Value, Action = AuditAction.Add,
                    EntityName = "Expense", EntityId = expense.Id,
                    NewValues = $"مصروف: {amount:N0} من قاصة: {cashBox.Name}",
                    Timestamp = DateTime.UtcNow, CreatedBy = _currentUserService.Username, CreatedAt = DateTime.UtcNow
                });
                await context.SaveChangesAsync();
            }
            await transaction.CommitAsync();
            return expense;
        }
        catch { await transaction.RollbackAsync(); throw; }
    }

    public async Task DeleteExpenseAsync(int id)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        await using var transaction = await context.Database.BeginTransactionAsync();
        try
        {
            var expense = await context.Expenses
                .Include(e => e.CashBox)
                .Include(e => e.ExpenseType)
                .FirstOrDefaultAsync(e => e.Id == id)
                ?? throw new InvalidOperationException("المصروف غير موجود");

            if (expense.IsDeleted)
                return;

            var linkedToPayroll = await context.HrPayrollPayments
                .IgnoreQueryFilters()
                .AnyAsync(p => p.ExpenseId == id && !p.IsReversed && !p.IsDeleted);
            if (linkedToPayroll)
                throw new InvalidOperationException("هذا مرتبط بتسديد راتب — ألغِ التسديد من كشف الرواتب");

            var username = _currentUserService.Username;
            var cashBox = await context.CashBoxes.FindAsync(expense.CashBoxId)
                ?? throw new InvalidOperationException("القاصة غير موجودة");

            cashBox.Balance += expense.Amount;
            cashBox.UpdatedBy = username;
            cashBox.UpdatedAt = DateTime.UtcNow;

            expense.MarkSoftDeleted(username);
            await context.SaveChangesAsync();

            if (_currentUserService.UserId.HasValue)
            {
                await context.AuditLogs.AddAsync(new AuditLog
                {
                    UserId = _currentUserService.UserId.Value,
                    Action = AuditAction.Delete,
                    EntityName = "Expense",
                    EntityId = expense.Id,
                    OldValues = $"مصروف: {expense.Amount:N0} — {expense.ExpenseType?.Name}, قاصة: {cashBox.Name}",
                    Timestamp = DateTime.UtcNow,
                    CreatedBy = username,
                    CreatedAt = DateTime.UtcNow
                });
                await context.SaveChangesAsync();
            }

            await transaction.CommitAsync();
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task<(IEnumerable<Expense> Items, int TotalCount)> GetPagedExpensesAsync(
        int page, int pageSize, int? expenseTypeId = null, int? cashBoxId = null,
        DateTime? fromDate = null, DateTime? toDate = null, string? searchTerm = null)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        var query = context.Expenses.Include(e => e.ExpenseType).Include(e => e.CashBox)
            .Where(e => e.Currency == AccountingCurrency.IQD);
        if (expenseTypeId.HasValue) query = query.Where(e => e.ExpenseTypeId == expenseTypeId.Value);
        if (cashBoxId.HasValue) query = query.Where(e => e.CashBoxId == cashBoxId.Value);
        if (fromDate.HasValue) query = query.Where(e => e.Date >= fromDate.Value);
        if (toDate.HasValue) query = query.Where(e => e.Date <= toDate.Value);
        if (!string.IsNullOrWhiteSpace(searchTerm)) query = query.Where(e => e.Notes != null && e.Notes.Contains(searchTerm));

        var totalCount = await query.CountAsync();
        var items = await query.OrderByDescending(e => e.Date).ThenByDescending(e => e.Id)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();
        return (items, totalCount);
    }

    public async Task<decimal> GetTotalExpensesAsync(DateTime? fromDate = null, DateTime? toDate = null)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        var query = context.Expenses.Where(e => e.Currency == AccountingCurrency.IQD);
        if (fromDate.HasValue) query = query.Where(e => e.Date >= fromDate.Value);
        if (toDate.HasValue) query = query.Where(e => e.Date <= toDate.Value);
        return await query.SumAsync(e => e.Amount);
    }
}
