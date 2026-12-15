namespace AlMuhasib.Core.Models;

/// <summary>مجاميع قائمة السندات حسب فلتر الشاشة، وليست صفحة الجدول الحالية.</summary>
public sealed record VoucherListStats(
    int Count,
    decimal ReceiptIqd,
    decimal ReceiptUsd,
    decimal PaymentIqd,
    decimal PaymentUsd);
