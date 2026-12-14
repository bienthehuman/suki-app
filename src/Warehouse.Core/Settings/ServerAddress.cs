using System.Diagnostics.CodeAnalysis;

namespace Warehouse.Core.Settings;

/// <summary>
/// Turns what someone types for the server into its root address: <c>10.0.2.2:8280</c>,
/// <c>https://name-8280.app.github.dev/</c> or <c>https://suki.example.com/api/v1</c>. The client adds
/// <c>/api/v1</c> itself.
/// </summary>
public static class ServerAddress
{
    public const string Example = "https://suki.example.com";

    public static bool TryParse(string? input, [NotNullWhen(true)] out Uri? address, [NotNullWhen(false)] out string? error)
    {
        address = null;
        var text = input?.Trim() ?? "";
        if (text.Length == 0)
        {
            error = "Enter the server address.";
            return false;
        }

        if (!text.Contains("://", StringComparison.Ordinal))
        {
            text = "https://" + text;
        }

        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || uri.Host.Length == 0)
        {
            error = $"That isn't a web address. Try one like {Example}.";
            return false;
        }

        if (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp)
        {
            error = "Use an address that starts with https:// or http://.";
            return false;
        }

        var path = uri.AbsolutePath.TrimEnd('/');
        if (path.EndsWith("/api/v1", StringComparison.OrdinalIgnoreCase))
        {
            path = path[..^"/api/v1".Length];
        }

        if (path.Length > 0 || uri.Query.Length > 0 || uri.Fragment.Length > 0)
        {
            error = $"Enter just the server, without a path. For example {Example}.";
            return false;
        }

        address = new Uri(uri.GetLeftPart(UriPartial.Authority));
        error = null;
        return true;
    }
}
