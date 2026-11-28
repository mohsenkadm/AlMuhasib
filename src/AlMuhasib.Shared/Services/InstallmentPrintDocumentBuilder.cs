using System.Windows;
using System.Windows.Documents;
using AlMuhasib.Core.Enums;
using AlMuhasib.Core.Helpers;
using AlMuhasib.Core.Interfaces.Services;

namespace AlMuhasib.Shared.Services;

/// <summary>
/// طباعة كشوف الأقساط بهوية البطاقات الموحدة — بدون توقيع/اعتماد.
/// </summary>
public static class InstallmentPrintDocumentBuilder
{
    public static FlowDocument BuildPlanDetailDocument(InstallmentPlanDetailPrintModel model, string? sectionTitle = null)
    {
        var currencyLabel = AccountingCurrencyHelper.GetLabel(model.Currency);
        var fmt = model.Currency == AccountingCurrency.USD ? "N2" : "N0";
        var paid = model.Schedule.Sum(s => s.PaidAmount);
        var remaining = model.Schedule.Sum(s => s.RemainingAmount);
        var paidCount = model.Schedule.Count(s =>
            (s.StatusText is "مسدد" or "مسدد جزئياً") && s.PaidAmount > 0);
        var unpaidCount = model.Schedule.Count(s => s.RemainingAmount > 0);
        var overdueCount = model.Schedule.Count(s => s.StatusText == "متأخر");
        var pct = model.TotalAmount > 0 ? paid * 100m / model.TotalAmount : 0;

        return CardStyleReportDocumentBuilder.Build(new CardStyleReportPrintModel
        {
            Title = sectionTitle ?? "كشف الأقساط التفصيلي",
            From = model.StartDate,
            To = model.StartDate,
            PillText = $"فاتورة {model.InvoiceNumber}",
            FilterRows =
            [
                ("العميل", model.CustomerName),
                ("رقم الفاتورة", model.InvoiceNumber),
                ("رقم الإضبارة", string.IsNullOrWhiteSpace(model.FileNumber) ? "—" : model.FileNumber!),
                ("تاريخ البدء", model.StartDate.ToString("yyyy/MM/dd")),
                ("النوع", model.InstallmentTypeLabel),
                ("العملة", currencyLabel)
            ],
            SummaryRows =
            [
                ("إجمالي الأقساط", model.Schedule.Count.ToString("N0")),
                ("المسدد", $"{paid.ToString(fmt)} {currencyLabel}"),
                ("المتبقي", $"{remaining.ToString(fmt)} {currencyLabel}"),
                ("مسددة", paidCount.ToString("N0")),
                ("غير مسددة", unpaidCount.ToString("N0")),
                ("متأخرة", overdueCount.ToString("N0")),
                ("نسبة التحصيل", $"{pct:N1}%")
            ],
            LeftPillLabel = "المسدد",
            LeftPillValue = $"{paid.ToString(fmt)} {currencyLabel}",
            RightPillLabel = "المتبقي",
            RightPillValue = $"{remaining.ToString(fmt)} {currencyLabel}",
            TableTitle = "جدول الأقساط",
            Columns = ["ت", "تاريخ الاستحقاق", "المبلغ", "المسدد", "المتبقي", "الحالة", "تاريخ التسديد"],
            ColumnWeights = [0.7, 1.4, 1.2, 1.2, 1.2, 1.2, 1.3],
            Landscape = true,
            Rows = model.Schedule.Select(s => new[]
            {
                s.Number.ToString(),
                s.DueDate.ToString("yyyy/MM/dd"),
                s.Amount.ToString(fmt),
                s.PaidAmount.ToString(fmt),
                s.RemainingAmount.ToString(fmt),
                s.StatusText,
                s.PaymentDate?.ToString("yyyy/MM/dd") ?? "—"
            }).ToList()
        });
    }

    public static FlowDocument BuildMultiPlanDocument(IReadOnlyList<InstallmentPlanDetailPrintModel> plans, string title)
    {
        decimal grandTotalIqd = 0, grandPaidIqd = 0, grandRemainingIqd = 0;
        decimal grandTotalUsd = 0, grandPaidUsd = 0, grandRemainingUsd = 0;
        var grandPaidCount = 0;
        var rows = new List<string[]>();

        foreach (var plan in plans)
        {
            var fmt = plan.Currency == AccountingCurrency.USD ? "N2" : "N0";
            var paid = plan.Schedule.Sum(s => s.PaidAmount);
            var remaining = plan.Schedule.Sum(s => s.RemainingAmount);
            if (plan.Currency == AccountingCurrency.USD)
            {
                grandTotalUsd += plan.TotalAmount;
                grandPaidUsd += paid;
                grandRemainingUsd += remaining;
            }
            else
            {
                grandTotalIqd += plan.TotalAmount;
                grandPaidIqd += paid;
                grandRemainingIqd += remaining;
            }

            grandPaidCount += plan.Schedule.Count(s =>
                (s.StatusText is "مسدد" or "مسدد جزئياً") && s.PaidAmount > 0);

            foreach (var s in plan.Schedule)
            {
                rows.Add(
                [
                    plan.InvoiceNumber,
                    s.Number.ToString(),
                    s.DueDate.ToString("yyyy/MM/dd"),
                    s.Amount.ToString(fmt),
                    s.PaidAmount.ToString(fmt),
                    s.RemainingAmount.ToString(fmt),
                    s.StatusText,
                    s.PaymentDate?.ToString("yyyy/MM/dd") ?? "—"
                ]);
            }
        }

        var customer = plans.Count > 0 ? plans[0].CustomerName : "—";
        var summary = new List<(string, string)>
        {
            ("العميل", customer),
            ("عدد الفواتير", plans.Count.ToString("N0")),
            ("إجمالي د.ع", grandTotalIqd.ToString("N0")),
            ("مسدد د.ع", grandPaidIqd.ToString("N0")),
            ("متبقي د.ع", grandRemainingIqd.ToString("N0")),
            ("أقساط مسددة", grandPaidCount.ToString("N0"))
        };
        if (grandTotalUsd != 0 || grandPaidUsd != 0 || grandRemainingUsd != 0)
        {
            summary.Add(("إجمالي $", grandTotalUsd.ToString("N2")));
            summary.Add(("مسدد $", grandPaidUsd.ToString("N2")));
            summary.Add(("متبقي $", grandRemainingUsd.ToString("N2")));
        }

        return CardStyleReportDocumentBuilder.Build(new CardStyleReportPrintModel
        {
            Title = title,
            PillText = $"كشف أقساط — {customer}",
            FilterRows =
            [
                ("العميل", customer),
                ("عدد الفواتير", plans.Count.ToString("N0"))
            ],
            SummaryRows = summary,
            LeftPillLabel = "متبقي د.ع",
            LeftPillValue = grandRemainingIqd.ToString("N0"),
            RightPillLabel = "عدد الفواتير",
            RightPillValue = plans.Count.ToString("N0"),
            TableTitle = "تفاصيل الأقساط حسب الفواتير",
            Columns = ["الفاتورة", "ت", "تاريخ الاستحقاق", "المبلغ", "المسدد", "المتبقي", "الحالة", "تاريخ التسديد"],
            ColumnWeights = [1.3, 0.6, 1.3, 1.1, 1.1, 1.1, 1.1, 1.2],
            Landscape = true,
            Rows = rows
        });
    }

    public static FlowDocument BuildPlansSummaryDocument(InstallmentPlansSummaryPrintModel model)
    {
        var summary = new List<(string, string)>
        {
            ("عدد الخطط", model.PlanCount.ToString("N0")),
            ("إجمالي د.ع", model.TotalAmount.ToString("N0")),
            ("مسدد د.ع", model.PaidAmount.ToString("N0")),
            ("متبقي د.ع", model.RemainingAmount.ToString("N0")),
            ("أقساط مسددة", model.PaidInstallmentCount.ToString("N0"))
        };
        if (model.TotalAmountUsd != 0 || model.PaidAmountUsd != 0 || model.RemainingAmountUsd != 0)
        {
            summary.Add(("إجمالي $", model.TotalAmountUsd.ToString("N2")));
            summary.Add(("مسدد $", model.PaidAmountUsd.ToString("N2")));
            summary.Add(("متبقي $", model.RemainingAmountUsd.ToString("N2")));
        }
        else if (model.TotalAmount > 0)
        {
            summary.Add(("نسبة التحصيل", $"{model.PaidAmount * 100m / model.TotalAmount:N1}%"));
        }

        return CardStyleReportDocumentBuilder.Build(new CardStyleReportPrintModel
        {
            Title = model.Title,
            PillText = "كشف الأقساط العام",
            FilterRows =
            [
                ("تاريخ الطباعة", DateTime.Now.ToString("yyyy/MM/dd HH:mm")),
                ("عدد الخطط", model.PlanCount.ToString("N0"))
            ],
            SummaryRows = summary,
            LeftPillLabel = "إجمالي د.ع",
            LeftPillValue = model.TotalAmount.ToString("N0"),
            RightPillLabel = "متبقي د.ع",
            RightPillValue = model.RemainingAmount.ToString("N0"),
            TableTitle = "تفاصيل خطط الأقساط",
            Columns = model.Columns,
            ColumnWeights = model.Columns.Length switch
            {
                11 => [1.6, 1.0, 0.8, 1.1, 0.9, 1.0, 1.1, 1.1, 1.0, 1.0, 1.0],
                _ => null
            },
            Landscape = true,
            Rows = model.Rows.Select(r => r.Select(c => c?.ToString() ?? "").ToArray()).ToList()
        });
    }

    public static void PrintDocument(FlowDocument doc, string previewTitle)
    {
        var pageSize = InvoicePaperSizes.GetPageSize(InvoicePaperSizes.A4Landscape);
        DocumentPrintHelper.PrintWithPreview(doc, previewTitle, pageSize);
    }
}
