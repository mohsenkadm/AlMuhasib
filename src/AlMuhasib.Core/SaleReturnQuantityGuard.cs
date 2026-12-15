namespace AlMuhasib.Core;

/// <summary>
/// يحسب الكمية المتبقية القابلة للإرجاع من فاتورة مبيعات،
/// ويمنع تجاوز الكمية المباعة بعد خصم المرتجعات السابقة.
/// </summary>
public static class SaleReturnQuantityGuard
{
    public const decimal Tolerance = 0.0001m;

    public readonly record struct Line(
        int Id,
        int? ProductId,
        string ItemName,
        decimal UnitPrice,
        decimal Quantity);

    public static IReadOnlyDictionary<int, decimal> Remaining(
        IReadOnlyList<Line> original,
        IReadOnlyList<Line> alreadyReturned)
    {
        var remaining = new Dictionary<int, decimal>();
        var order = new List<int>();
        foreach (var line in original)
        {
            var qty = Math.Abs(line.Quantity);
            if (remaining.TryGetValue(line.Id, out var existing))
            {
                remaining[line.Id] = existing + qty;
                continue;
            }

            remaining[line.Id] = qty;
            order.Add(line.Id);
        }

        var originals = original.ToList();
        foreach (var returned in alreadyReturned)
        {
            var left = Math.Abs(returned.Quantity);
            if (left <= Tolerance)
                continue;

            left = Consume(remaining, order, originals, returned, left, matchPrice: true);
            Consume(remaining, order, originals, returned, left, matchPrice: false);
        }

        return remaining;
    }

    public static string? DescribeExcess(
        IReadOnlyList<Line> original,
        IReadOnlyList<Line> alreadyReturned,
        IReadOnlyList<Line> requested) =>
        DescribeExcess(Remaining(original, alreadyReturned), original, requested);

    public static string? DescribeExcess(
        IReadOnlyDictionary<int, decimal> remainingByItemId,
        IReadOnlyList<Line> original,
        IReadOnlyList<Line> requested)
    {
        var remaining = new Dictionary<int, decimal>(remainingByItemId);
        var order = new List<int>();
        foreach (var line in original)
        {
            if (!remaining.ContainsKey(line.Id))
                remaining[line.Id] = 0m;
            if (!order.Contains(line.Id))
                order.Add(line.Id);
        }

        foreach (var line in requested)
        {
            var left = Math.Abs(line.Quantity);
            if (left <= Tolerance)
                continue;

            left = Consume(remaining, order, original, line, left, matchPrice: true);
            left = Consume(remaining, order, original, line, left, matchPrice: false);
            if (left > Tolerance)
            {
                var name = string.IsNullOrWhiteSpace(line.ItemName) ? "صنف" : line.ItemName.Trim();
                return $"الكمية المرتجعة من «{name}» تتجاوز الكمية المباعة القابلة للإرجاع.";
            }
        }

        return null;
    }

    private static decimal Consume(
        Dictionary<int, decimal> remaining,
        IReadOnlyList<int> order,
        IReadOnlyList<Line> original,
        Line returned,
        decimal left,
        bool matchPrice)
    {
        if (left <= Tolerance)
            return 0m;

        foreach (var id in order)
        {
            if (left <= Tolerance)
                break;
            if (!remaining.TryGetValue(id, out var available) || available <= Tolerance)
                continue;

            var source = original.FirstOrDefault(line => line.Id == id);
            if (source.Id != id || !Matches(source, returned, matchPrice))
                continue;

            var take = Math.Min(available, left);
            remaining[id] = available - take;
            left -= take;
        }

        return left <= Tolerance ? 0m : left;
    }

    private static bool Matches(Line source, Line returned, bool matchPrice)
    {
        if (source.ProductId is > 0 && returned.ProductId is > 0)
        {
            if (source.ProductId != returned.ProductId)
                return false;
        }
        else if (!NamesEqual(source.ItemName, returned.ItemName))
        {
            return false;
        }

        if (!matchPrice)
            return true;

        return Math.Abs(source.UnitPrice - returned.UnitPrice) <= Tolerance;
    }

    private static bool NamesEqual(string? left, string? right) =>
        string.Equals(left?.Trim(), right?.Trim(), StringComparison.OrdinalIgnoreCase);
}
