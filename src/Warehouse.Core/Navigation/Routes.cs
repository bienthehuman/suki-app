using System.Globalization;

namespace Warehouse.Core.Navigation;

/// <summary>The Shell routes in docs/FLOWS.md › Screens.</summary>
public static class Routes
{
    public const string Login = "//login";

    public const string Lists = "//lists";

    /// <summary>The pick list screen, pushed on top of the lists: <c>//lists/pick?id=</c>.</summary>
    public const string PickListRoute = "pick";

    /// <summary>The pick line screen, pushed on top of its list: <c>//lists/pick/line?id=&amp;line=</c>.</summary>
    public const string PickLineRoute = "line";

    /// <summary>One screen back.</summary>
    public const string Back = "..";

    /// <summary>Debug builds only.</summary>
    public const string StyleGuide = "styleguide";

    public static string PickList(int listId) => string.Create(CultureInfo.InvariantCulture, $"{PickListRoute}?id={listId}");

    /// <param name="code">A code scanned on the list screen that matched this line, so it opens ready to confirm.</param>
    public static string PickLine(int listId, int lineId, string? code = null) =>
        string.Create(CultureInfo.InvariantCulture, $"{PickLineRoute}?id={listId}&line={lineId}")
        + (code is null ? "" : $"&code={Uri.EscapeDataString(code)}");

    /// <summary>From one line straight to another, so Back still returns to the list.</summary>
    public static string NextLine(int listId, int lineId) => $"{Back}/{PickLine(listId, lineId)}";
}
