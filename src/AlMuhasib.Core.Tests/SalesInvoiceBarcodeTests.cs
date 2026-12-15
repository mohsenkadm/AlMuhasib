using Xunit;
using ZXing;
using ZXing.Common;

namespace AlMuhasib.Core.Tests;

public class SalesInvoiceBarcodeTests
{
    [Fact]
    public void Encode_UsesInvoiceNumber_AndStaysStable()
    {
        var first = SalesInvoiceBarcode.Encode("  sal-2026-00042  ");
        var second = SalesInvoiceBarcode.Encode("SAL-2026-00042");

        Assert.Equal("SAL-2026-00042", first);
        Assert.Equal(first, second);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("فاتورة-١")]
    public void Encode_RejectsValuesCode128CannotPrint(string? raw)
    {
        Assert.Null(SalesInvoiceBarcode.Encode(raw));
    }

    [Fact]
    public void PrintedValue_RoundTripsThroughCode128()
    {
        const string invoiceNumber = "SAL-2026-00042";
        var payload = SalesInvoiceBarcode.Encode(invoiceNumber);
        Assert.NotNull(payload);

        var writer = new BarcodeWriterPixelData
        {
            Format = BarcodeFormat.CODE_128,
            Options = new EncodingOptions
            {
                Width = 720,
                Height = 168,
                Margin = 16,
                PureBarcode = true
            }
        };
        var pixels = writer.Write(payload);

        var reader = new BarcodeReaderGeneric
        {
            AutoRotate = true,
            Options = new DecodingOptions
            {
                PossibleFormats = [BarcodeFormat.CODE_128],
                TryHarder = true,
                PureBarcode = true
            }
        };
        var source = new RGBLuminanceSource(
            pixels.Pixels,
            pixels.Width,
            pixels.Height,
            RGBLuminanceSource.BitmapFormat.BGRA32);
        var decoded = reader.Decode(source);

        Assert.NotNull(decoded);
        Assert.Equal(payload, decoded!.Text);
        Assert.Equal(SalesInvoiceBarcode.Normalize(decoded.Text), payload);
    }
}

public class SaleReturnQuantityGuardTests
{
    [Fact]
    public void Remaining_SubtractsPriorReturns_WithoutExceedingSoldQuantity()
    {
        var original = new[]
        {
            Line(1, 10, "سكر", 1000m, 5m),
            Line(2, 11, "رز", 2000m, 2m)
        };
        var returned = new[]
        {
            Line(1, 10, "سكر", 1000m, 2m)
        };

        var remaining = SaleReturnQuantityGuard.Remaining(original, returned);

        Assert.Equal(3m, remaining[1]);
        Assert.Equal(2m, remaining[2]);
        Assert.Null(SaleReturnQuantityGuard.DescribeExcess(
            original,
            returned,
            [Line(1, 10, "سكر", 1000m, 3m)]));
        Assert.NotNull(SaleReturnQuantityGuard.DescribeExcess(
            original,
            returned,
            [Line(1, 10, "سكر", 1000m, 4m)]));
    }

    [Fact]
    public void Remaining_MatchesSameProductByPrice_ThenConsumesTheOtherLine()
    {
        var original = new[]
        {
            Line(1, 7, "قماش", 100m, 2m),
            Line(2, 7, "قماش", 250m, 3m)
        };
        var returned = new[]
        {
            Line(9, 7, "قماش", 250m, 1m)
        };

        var remaining = SaleReturnQuantityGuard.Remaining(original, returned);

        Assert.Equal(2m, remaining[1]);
        Assert.Equal(2m, remaining[2]);
    }

    [Fact]
    public void DescribeExcess_RejectsProductThatWasNotSold()
    {
        var original = new[] { Line(1, 10, "سكر", 1000m, 1m) };
        var message = SaleReturnQuantityGuard.DescribeExcess(
            original,
            [],
            [Line(1, 99, "زيت", 500m, 1m)]);

        Assert.Contains("زيت", message);
    }

    [Fact]
    public void DescribeExcess_UsesPrecomputedRemaining()
    {
        var original = new[] { Line(1, 10, "سكر", 1000m, 4m) };
        var remaining = new Dictionary<int, decimal> { [1] = 1m };

        Assert.Null(SaleReturnQuantityGuard.DescribeExcess(
            remaining,
            original,
            [Line(5, 10, "سكر", 1000m, 1m)]));
        Assert.NotNull(SaleReturnQuantityGuard.DescribeExcess(
            remaining,
            original,
            [Line(5, 10, "سكر", 1000m, 2m)]));
    }

    private static SaleReturnQuantityGuard.Line Line(
        int id,
        int productId,
        string name,
        decimal price,
        decimal quantity) =>
        new(id, productId, name, price, quantity);
}
