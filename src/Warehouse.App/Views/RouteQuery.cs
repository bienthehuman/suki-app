using System.Globalization;

namespace Warehouse.App.Views;

/// <summary>Reads Shell query parameters, which arrive as strings when they come from a route.</summary>
internal static class RouteQuery
{
    public static int Int(IDictionary<string, object> query, string name) =>
        query.TryGetValue(name, out var value) && int.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out var number)
            ? number
            : 0;

    /// <summary>A text parameter, unescaped, or null when it isn't there.</summary>
    public static string? Text(IDictionary<string, object> query, string name) =>
        query.TryGetValue(name, out var value) && Convert.ToString(value, CultureInfo.InvariantCulture) is { Length: > 0 } text
            ? Uri.UnescapeDataString(text)
            : null;
}
