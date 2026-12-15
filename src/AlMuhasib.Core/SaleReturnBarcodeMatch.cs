using AlMuhasib.Core.Entities;

namespace AlMuhasib.Core;

/// <summary>فاتورة مبيعات مطابقة لباركود، مع الكمية المتبقية لكل بند.</summary>
public sealed class SaleReturnBarcodeMatch
{
    public required Invoice Sale { get; init; }

    public required IReadOnlyDictionary<int, decimal> RemainingQuantityByItemId { get; init; }
}
