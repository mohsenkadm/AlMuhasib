using System.Collections.Concurrent;
using System.Reflection;

namespace AlMuhasib.UI.Services;

public static class ColumnSortEngine
{
    private static readonly ConcurrentDictionary<(Type Type, string Path), PropertyInfo?> PropertyCache = new();
    private static readonly SortValueComparer Comparer = new();

    public static List<T> Apply<T>(IEnumerable<T> source, string? path, bool descending)
    {
        var rows = source as IList<T> ?? source.ToList();
        if (string.IsNullOrWhiteSpace(path) || rows.Count <= 1)
            return rows as List<T> ?? rows.ToList();

        var property = GetProperty(typeof(T), path);
        if (property is null)
            return rows as List<T> ?? rows.ToList();

        return descending
            ? rows.OrderByDescending(row => property.GetValue(row), Comparer).ToList()
            : rows.OrderBy(row => property.GetValue(row), Comparer).ToList();
    }

    private static PropertyInfo? GetProperty(Type type, string path)
    {
        return PropertyCache.GetOrAdd((type, path), key =>
            key.Type.GetProperty(key.Path, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase));
    }

    private sealed class SortValueComparer : IComparer<object?>
    {
        public int Compare(object? x, object? y)
        {
            if (ReferenceEquals(x, y))
                return 0;
            if (x is null)
                return -1;
            if (y is null)
                return 1;

            if (x is string left && y is string right)
                return string.Compare(left, right, StringComparison.CurrentCultureIgnoreCase);

            if (x is IComparable comparable)
            {
                try
                {
                    return comparable.CompareTo(y);
                }
                catch (ArgumentException)
                {
                    // Fall back to text when the values are not directly comparable.
                }
            }

            return string.Compare(
                Convert.ToString(x),
                Convert.ToString(y),
                StringComparison.CurrentCultureIgnoreCase);
        }
    }
}
