using System.Globalization;

namespace Warehouse.App.Views;

/// <summary>Reads Shell query parameters, which arrive as strings when they come from a route.</summary>
internal static class RouteQuery
{
    public static int Int(IDictionary<string, object> query, string name) =>
        query.TryGetValue(name, out var value) && int.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out var number)
            ? number
            : 0;
}
