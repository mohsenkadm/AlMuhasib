using AlMuhasib.Core.Enums;

namespace AlMuhasib.Core;

public static class CustomerFollowUpText
{
    public static string Kind(CustomerFollowUpKind kind) => kind switch
    {
        CustomerFollowUpKind.Call => "اتصال",
        CustomerFollowUpKind.DebtPayment => "تسديد دين",
        CustomerFollowUpKind.AccountReview => "مراجعة حساب",
        CustomerFollowUpKind.Appointment => "موعد",
        CustomerFollowUpKind.OrderFollowUp => "متابعة طلب",
        _ => "ملاحظة عامة"
    };

    public static string Status(CustomerFollowUpStatus status) => status switch
    {
        CustomerFollowUpStatus.Open => "مفتوحة",
        CustomerFollowUpStatus.Postponed => "مؤجلة",
        CustomerFollowUpStatus.Completed => "مكتملة",
        _ => "ملغاة"
    };

    public static string Priority(CustomerFollowUpPriority priority) => priority switch
    {
        CustomerFollowUpPriority.Low => "منخفضة",
        CustomerFollowUpPriority.High => "عالية",
        CustomerFollowUpPriority.Urgent => "عاجلة",
        _ => "عادية"
    };

    public static string Document(CustomerFollowUpDocumentKind kind) => kind switch
    {
        CustomerFollowUpDocumentKind.ReceiptVoucher => "سند قبض",
        CustomerFollowUpDocumentKind.SalesInvoice => "فاتورة",
        _ => "بدون مستند"
    };

    public static string Timing(CustomerFollowUpBucket bucket) => bucket switch
    {
        CustomerFollowUpBucket.Overdue => "متأخرة",
        CustomerFollowUpBucket.DueToday => "اليوم",
        CustomerFollowUpBucket.Upcoming => "قادمة",
        CustomerFollowUpBucket.Completed => "مكتملة",
        CustomerFollowUpBucket.Cancelled => "ملغاة",
        _ => "بدون موعد"
    };

    public static string StatusTone(CustomerFollowUpStatus status, CustomerFollowUpBucket bucket)
    {
        if (status == CustomerFollowUpStatus.Completed)
            return "green";
        if (status == CustomerFollowUpStatus.Cancelled)
            return "neutral";
        if (bucket == CustomerFollowUpBucket.Overdue)
            return "red";
        if (status == CustomerFollowUpStatus.Postponed || bucket == CustomerFollowUpBucket.DueToday)
            return "amber";
        return "blue";
    }

    public static string PriorityTone(CustomerFollowUpPriority priority) => priority switch
    {
        CustomerFollowUpPriority.Low => "neutral",
        CustomerFollowUpPriority.High => "amber",
        CustomerFollowUpPriority.Urgent => "red",
        _ => "blue"
    };
}
