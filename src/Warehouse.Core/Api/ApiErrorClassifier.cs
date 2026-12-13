using System.Text.Json;
using Polly.Timeout;

namespace Warehouse.Core.Api;

/// <summary>One rule: a status, optionally narrowed to a problem slug.</summary>
public sealed record ErrorRule(int Status, string? Slug, ErrorClass Class);

/// <summary>
/// Maps an answer from Suki to an <see cref="ErrorClass"/>. <see cref="Rules"/> must match the
/// error-classes table in docs/RELIABILITY.md (ErrorClassesDocTest checks both ways).
/// </summary>
public static class ApiErrorClassifier
{
    public static IReadOnlyList<ErrorRule> Rules { get; } =
    [
        new(502, null, ErrorClass.Transient),
        new(503, null, ErrorClass.Transient),
        new(504, null, ErrorClass.Transient),
        new(429, null, ErrorClass.Transient),
        new(409, "idempotency-key-in-use", ErrorClass.Transient),

        new(422, "barcode-mismatch", ErrorClass.Rejected),
        new(422, "validation", ErrorClass.Rejected),
        new(409, "invalid-transition", ErrorClass.Rejected),
        new(409, "already-claimed", ErrorClass.Rejected),
        new(409, "count-below-reserved", ErrorClass.Rejected),
        new(409, null, ErrorClass.Rejected),
        new(422, null, ErrorClass.Rejected),

        new(403, null, ErrorClass.Gone),
        new(404, null, ErrorClass.Gone),

        new(401, null, ErrorClass.Auth),

        new(500, null, ErrorClass.Bug),
        new(422, "idempotency-key-reused", ErrorClass.Bug),
    ];

    /// <summary>An exact status-and-slug rule wins over a status-only one; a status no rule names is a Bug.</summary>
    public static ErrorClass Classify(int status, string? slug)
    {
        var exact = slug is null ? null : Rules.FirstOrDefault(r => r.Status == status && r.Slug == slug);
        var byStatus = Rules.FirstOrDefault(r => r.Status == status && r.Slug is null);

        return (exact ?? byStatus)?.Class ?? ErrorClass.Bug;
    }

    /// <summary>Failures with no HTTP status: no network and timeouts are Transient; anything else is a Bug.</summary>
    public static ErrorClass Classify(Exception exception) => exception switch
    {
        ApiProblemException problem => problem.Class,
        HttpRequestException { StatusCode: null } => ErrorClass.Transient,
        HttpRequestException { StatusCode: { } status } => Classify((int)status, null),
        TimeoutRejectedException or TimeoutException => ErrorClass.Transient,
        TaskCanceledException { InnerException: TimeoutException } => ErrorClass.Transient,
        JsonException or FormatException => ErrorClass.Bug,
        _ => ErrorClass.Bug,
    };
}
