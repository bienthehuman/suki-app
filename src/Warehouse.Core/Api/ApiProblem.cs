using System.Net.Http.Headers;
using System.Text.Json;

namespace Warehouse.Core.Api;

/// <summary>
/// An RFC 9457 problem body from Suki (Suki docs/API.md, Errors), or what stands in for one when
/// the answer wasn't a problem body. <see cref="Slug"/> is the last segment of <see cref="Type"/>.
/// </summary>
public sealed record ApiProblem(
    int? Status,
    string? Type,
    string? Title,
    string? Detail,
    JsonElement? Errors,
    string? Instance,
    string? RequestId = null)
{
    private const string UuidUrn = "urn:uuid:";

    public string? Slug => Type is null ? null : Type[(Type.LastIndexOf('/') + 1)..];

    /// <summary>
    /// The ID to show for a Bug, to match the phone's report to Suki's log (Suki S2, D35): the UUID in a
    /// server error's <c>instance</c> (<c>urn:uuid:…</c>), else the response's <c>X-Request-Id</c>.
    /// </summary>
    public string? ErrorId =>
        Instance is { } instance && instance.StartsWith(UuidUrn, StringComparison.OrdinalIgnoreCase) && instance.Length > UuidUrn.Length
            ? instance[UuidUrn.Length..]
            : RequestId ?? Instance;

    /// <summary>Messages for one field of a 422 <c>validation</c> problem, e.g. <c>qty</c>.</summary>
    public IReadOnlyList<string> FieldErrors(string field) =>
        Errors is { ValueKind: JsonValueKind.Object } errors
        && errors.TryGetProperty(field, out var messages)
        && messages.ValueKind == JsonValueKind.Array
            ? [.. messages.EnumerateArray().Where(m => m.ValueKind == JsonValueKind.String).Select(m => m.GetString()!)]
            : [];

    /// <summary>Reads a problem body. A body that isn't one still gives a problem with the status.</summary>
    /// <param name="requestId">The response's <c>X-Request-Id</c>, if it had one.</param>
    public static ApiProblem Parse(int status, MediaTypeHeaderValue? contentType, string body, string? requestId = null)
    {
        var mediaType = contentType?.MediaType;
        if (mediaType is "application/problem+json" or "application/json" && body.Length > 0)
        {
            try
            {
                using var doc = JsonDocument.Parse(body);
                var root = doc.RootElement;
                if (root.ValueKind == JsonValueKind.Object)
                {
                    return new ApiProblem(
                        status,
                        Text(root, "type"),
                        Text(root, "title"),
                        Text(root, "detail"),
                        root.TryGetProperty("errors", out var errors) ? errors.Clone() : null,
                        Text(root, "instance"),
                        requestId);
                }
            }
            catch (JsonException)
            {
                // Not JSON after all: fall through to a bare problem.
            }
        }

        return new ApiProblem(status, null, null, null, null, null, requestId);
    }

    private static string? Text(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
