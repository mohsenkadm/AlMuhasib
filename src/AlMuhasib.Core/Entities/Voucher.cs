using System.ComponentModel.DataAnnotations.Schema;
using AlMuhasib.Core.Enums;

namespace AlMuhasib.Core.Entities;

/// <summary>السندات</summary>
public class Voucher : BranchScopedEntity
{
    public string VoucherNumber { get; set; } = string.Empty;
    public VoucherType VoucherType { get; set; }

    /// <summary>عملة السند — يجب أن تطابق عملة القاصة/البنك.</summary>
    public AccountingCurrency Currency { get; set; } = AccountingCurrency.IQD;

    /// <summary>سعر الصرف وقت الحفظ (دولار→دينار).</summary>
    public decimal FxRate { get; set; } = 1m;

    /// <summary>
    /// عملة الذمة. إن كانت null مع AppliedAmount فارغاً فالسند قديم ويُفسَّر من Notes.
    /// تُرمَّز أيضاً في Notes كـ [FX-SETTLE:...] عند اختلافها عن عملة الصندوق.
    /// </summary>
    public AccountingCurrency? SettlementCurrency { get; set; }

    /// <summary>مبلغ التسديد بعملة الذمة بعد التحويل. null يعني سنداً قديماً.</summary>
    public decimal? SettlementAmount { get; set; }

    /// <summary>ما خُصم فعلياً من الفواتير أو الأقساط بعملة التسديد. null يعني سنداً قديماً.</summary>
    public decimal? AppliedAmount { get; set; }

    /// <summary>شرائح التوزيع I:id:amount أو N:id:amount. تُستخدم عند الحذف فقط.</summary>
    public string? AllocationJson { get; set; }

    public decimal Amount { get; set; }
    public decimal BankFees { get; set; }
    public int? CustomerId { get; set; }
    public int? SupplierId { get; set; }
    public int? InvestorId { get; set; }
    public int? EmployeeId { get; set; }
    public int CashBoxId { get; set; }
    public int? BankAccountId { get; set; }
    public DateTime Date { get; set; }
    public string? Notes { get; set; }

    /// <summary>ربط السند بفاتورة آجلة محددة (اختياري).</summary>
    public int? InvoiceId { get; set; }

    /// <summary>ربط السند بقسط محدد (اختياري).</summary>
    public int? InstallmentId { get; set; }

    /// <summary>تمت مطابقة الحركة مع كشف البنك.</summary>
    public bool IsReconciled { get; set; }

    public DateTime? ReconciledAt { get; set; }
    public string? ReconciledBy { get; set; }

    // Navigation
    public Customer? Customer { get; set; }
    public Supplier? Supplier { get; set; }
    public Investor? Investor { get; set; }
    public Employee? Employee { get; set; }
    public CashBox CashBox { get; set; } = null!;
    public BankAccount? BankAccount { get; set; }
    public Invoice? Invoice { get; set; }
    public Installment? Installment { get; set; }
    public ICollection<VoucherAttachment> Attachments { get; set; } = [];

    [NotMapped]
    public string PartyDisplayName =>
        Customer?.Name ?? Supplier?.Name ?? Investor?.Name ?? Employee?.Name ?? string.Empty;
}
