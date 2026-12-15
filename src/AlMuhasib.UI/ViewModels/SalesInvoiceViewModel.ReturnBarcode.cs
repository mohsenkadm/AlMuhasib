using AlMuhasib.Core;
using AlMuhasib.Core.Entities;
using AlMuhasib.Core.Enums;
using AlMuhasib.UI.Controls;
using AlMuhasib.UI.Helpers;
using AlMuhasib.UI.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AlMuhasib.UI.ViewModels;

public partial class SalesInvoiceViewModel
{
    [ObservableProperty]
    private string _returnInvoiceBarcode = string.Empty;

    [RelayCommand]
    private async Task LoadReturnFromSalesBarcodeAsync()
    {
        if (!IsReturnMode || IsBusy)
            return;

        var code = SalesInvoiceBarcode.Normalize(ReturnInvoiceBarcode);
        ReturnInvoiceBarcode = string.Empty;
        if (string.IsNullOrEmpty(code))
        {
            BeautifulMessageDialog.ShowWarning("أدخل باركود فاتورة المبيعات أو امسحه.");
            return;
        }

        if (_featureFlags is not null && !_featureFlags.SalesReturns)
        {
            BeautifulMessageDialog.ShowWarning("فعّل «مرتجع مبيعات» من إعدادات الميزات أولاً");
            return;
        }

        IsBusy = true;
        try
        {
            var match = await _invoiceService.FindSaleForReturnByNumberAsync(code);
            if (match is null)
            {
                BeautifulMessageDialog.ShowWarning($"لا توجد فاتورة مبيعات صالحة بهذا الباركود:\n{code}");
                return;
            }

            if (match.Sale.HoldStatus == InvoiceHoldStatus.Held)
            {
                BeautifulMessageDialog.ShowWarning($"الفاتورة {match.Sale.InvoiceNumber} موقوفة ولم تُستكمل، ولا يمكن إرجاعها.");
                return;
            }

            var remainingLines = match.Sale.Items
                .Where(item => match.RemainingQuantityByItemId.GetValueOrDefault(item.Id) > SaleReturnQuantityGuard.Tolerance)
                .ToList();
            if (remainingLines.Count == 0)
            {
                BeautifulMessageDialog.ShowWarning($"تم إرجاع كميات الفاتورة {match.Sale.InvoiceNumber} بالكامل.");
                return;
            }

            if (HasUnsavedChanges &&
                !BeautifulMessageDialog.ShowConfirm(
                    "يوجد بيانات غير محفوظة في شاشة المرتجع. هل تريد استبدالها بفاتورة الباركود؟",
                    "مسح باركود الفاتورة"))
                return;

            var skipped = match.Sale.Items.Count - remainingLines.Count;
            await ApplySaleToReturnScreenAsync(match, remainingLines);

            var message = $"تم جلب فاتورة المبيعات {match.Sale.InvoiceNumber}. راجع الكميات ثم احفظ المرتجع.";
            if (skipped > 0)
                message += $"\nتم استبعاد {skipped} صنفاً أُرجعت كمياته بالكامل.";
            BeautifulMessageDialog.ShowSuccess(message);
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError($"تعذر قراءة باركود الفاتورة:\n{ex.Message}");
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task<string?> DescribeLinkedReturnQuantityErrorAsync(
        int saleInvoiceId,
        IReadOnlyList<InvoiceItemRow> rows)
    {
        try
        {
            var match = await _invoiceService.FindSaleForReturnByIdAsync(saleInvoiceId, _editingInvoiceId);
            if (match is null)
                return "تعذر العثور على فاتورة المبيعات الأصلية المرتبطة بهذا المرتجع.";

            var original = match.Sale.Items
                .OrderBy(item => item.Id)
                .Select(item => new SaleReturnQuantityGuard.Line(
                    item.Id, item.ProductId, item.ItemName, item.UnitPrice, item.Quantity))
                .ToList();
            var requested = rows
                .Select((row, index) => new SaleReturnQuantityGuard.Line(
                    index + 1,
                    row.ProductId,
                    row.ItemName,
                    row.UnitPrice,
                    Math.Abs(InvoiceCustomFieldsHelper.ToStockQuantity(row))))
                .ToList();

            return SaleReturnQuantityGuard.DescribeExcess(
                match.RemainingQuantityByItemId,
                original,
                requested);
        }
        catch (Exception ex)
        {
            return $"تعذر التحقق من كميات الفاتورة الأصلية: {ex.Message}";
        }
    }

    private async Task ApplySaleToReturnScreenAsync(
        SaleReturnBarcodeMatch match,
        IReadOnlyList<InvoiceItem> remainingLines)
    {
        var invoice = match.Sale;

        ClearEditingInvoiceId();
        _savedInvoice = null;
        _savedItems = [];
        IsSaved = false;
        ErrorMessage = string.Empty;
        Notes = string.Empty;

        await EnterReturnModeAsync(invoice.InvoiceNumber);
        _relatedInvoiceId = invoice.Id;
        InvoiceDate = DateTime.Now;

        if (invoice.CustomerId is int customerId)
        {
            SelectedCustomer = Customers.FirstOrDefault(c => c.Id == customerId);
            if (SelectedCustomer is null && invoice.Customer is not null)
            {
                Customers.Add(invoice.Customer);
                SelectedCustomer = invoice.Customer;
            }

            CustomerSearchText = SelectedCustomer is not null
                ? CustomerDisplayHelper.FormatDisplayName(SelectedCustomer.Name, SelectedCustomer.FileNumber)
                : invoice.Customer?.Name ?? string.Empty;
        }
        else
        {
            SelectedCustomer = null;
            CustomerSearchText = string.Empty;
        }

        if (ShowDriverSelection && invoice.DriverId is int driverId)
        {
            SelectedDriver = Drivers.FirstOrDefault(d => d.Id == driverId) ?? invoice.Driver;
            if (SelectedDriver is not null && Drivers.All(d => d.Id != SelectedDriver.Id))
                Drivers.Add(SelectedDriver);
        }
        else
            SelectedDriver = null;

        if (ShowSalesRepSelection && invoice.SalesRepresentativeId is int repId)
        {
            SelectedSalesRepresentative = SalesRepresentatives.FirstOrDefault(r => r.Id == repId)
                ?? invoice.SalesRepresentative;
            if (SelectedSalesRepresentative is not null
                && SalesRepresentatives.All(r => r.Id != SelectedSalesRepresentative.Id))
                SalesRepresentatives.Add(SelectedSalesRepresentative);
        }
        else
            SelectedSalesRepresentative = null;

        ApplyCurrencyFromDocument(invoice.Currency, invoice.FxRate);

        if (invoice.WarehouseId > 0)
            SelectedWarehouse = Warehouses.FirstOrDefault(w => w.Id == invoice.WarehouseId) ?? SelectedWarehouse;

        foreach (var row in Items.ToList())
            UnwireItemRow(row);
        Items.Clear();

        var firstCustomJson = invoice.Items
            .Select(item => item.CustomFieldsJson)
            .FirstOrDefault(json => !string.IsNullOrWhiteSpace(json));
        if (!string.IsNullOrWhiteSpace(firstCustomJson))
            RestoreCustomFieldHeadersFromJson(firstCustomJson);

        foreach (var item in remainingLines.OrderBy(line => line.Id))
        {
            var originalQty = Math.Abs(item.Quantity);
            var remainingQty = match.RemainingQuantityByItemId.GetValueOrDefault(item.Id);
            if (remainingQty <= SaleReturnQuantityGuard.Tolerance || originalQty <= SaleReturnQuantityGuard.Tolerance)
                continue;

            var row = new InvoiceItemRow
            {
                ProductId = item.ProductId,
                ItemName = item.ItemName,
                UnitPrice = item.UnitPrice,
                Quantity = remainingQty,
                PricingTypeId = item.PricingTypeId,
                WarrantyEndDate = item.WarrantyEndDate,
                IsOfferGift = item.IsOfferGift,
                OfferId = item.OfferId
            };
            ApplyActiveLabelsToRow(row);
            InvoiceCustomFieldsHelper.ApplyFromJson(row, item.CustomFieldsJson, ActiveCustomFieldLabels);
            InvoiceLineWarehouseHelper.BindRowWarehouse(
                row, SelectedWarehouse, Warehouses.ToList(), item.WarehouseId);
            WireItemRow(row);
            Items.Add(row);

            await LoadRowFeatureDataAsync(row);
            InvoiceCustomFieldsHelper.ApplyPackDisplayFromStored(row, remainingQty, item.UnitPrice);

            if (item.IsOfferGift)
            {
                row.IsOfferGift = true;
                row.OfferId = item.OfferId;
                row.UnitPrice = 0m;
            }
            else if (item.DiscountPercent > 0m)
            {
                row.DiscountPercent = item.DiscountPercent;
            }
            else if (item.DiscountAmount > 0m)
            {
                row.DiscountAmount = decimal.Round(
                    item.DiscountAmount * remainingQty / originalQty,
                    2,
                    MidpointRounding.AwayFromZero);
            }
        }

        if (!Items.Any())
            AddRow();

        TransportFeeAmount = ShowTransportFee ? invoice.TransportFeeAmount : 0m;
        ApplyOriginalHeaderDiscount(invoice);
        RecalculateTotals();

        var payment = invoice.PaymentMethod == PaymentMethod.Installment
            ? PaymentMethod.Cash
            : invoice.PaymentMethod;
        SelectedPaymentMethod = payment;
        if (payment == PaymentMethod.Credit)
        {
            CreditDueDate = invoice.CreditDueDate ?? DateTime.Today.AddMonths(1);
            CreditPaidAmount = Math.Max(0m, invoice.PaidAmount);
        }

        if (invoice.CashBoxId is int cashBoxId)
            SelectedCashBox = CashBoxes.FirstOrDefault(c => c.Id == cashBoxId) ?? SelectedCashBox;

        var originalNotes = UserFacingInvoiceNotes(invoice.Notes);
        if (!string.IsNullOrWhiteSpace(originalNotes))
            Notes = string.IsNullOrWhiteSpace(Notes) ? originalNotes : $"{Notes}\n{originalNotes}";

        RecalculateTotals();
        RefreshInvoiceWarnings();
        OnPropertyChanged(nameof(ShowCustomerAndPayment));
        OnPropertyChanged(nameof(ShowPaymentMethod));
        OnPropertyChanged(nameof(ShowCashBox));
        _draftService.ClearDraft(DraftKey);
    }

    private void ApplyOriginalHeaderDiscount(Invoice invoice)
    {
        if (!ShowProductDiscount)
            return;

        var headerDiscount = Math.Max(0m, invoice.DiscountAmount);
        if (headerDiscount <= 0m || invoice.TotalAmount <= 0m)
        {
            InvoiceDiscountType = DiscountType.None;
            InvoiceDiscountValue = 0m;
            return;
        }

        var percent = Math.Round(headerDiscount / invoice.TotalAmount * 100m, 4, MidpointRounding.AwayFromZero);
        if (percent > 0m && percent <= 100m)
        {
            InvoiceDiscountType = DiscountType.Percentage;
            InvoiceDiscountValue = percent;
            return;
        }

        InvoiceDiscountType = DiscountType.FixedAmount;
        InvoiceDiscountValue = headerDiscount;
    }

    private static string? UserFacingInvoiceNotes(string? notes)
    {
        if (string.IsNullOrWhiteSpace(notes))
            return null;
        if (notes.Contains(InvoiceReturnCreditHelper.AppliedMarkerPrefix, StringComparison.Ordinal)
            || notes.Contains(InvoiceReturnCreditHelper.AdvanceMarkerPrefix, StringComparison.Ordinal))
            return null;

        return notes.Trim();
    }
}
