using System.Text.Json;
using Polly.Timeout;
using Warehouse.Core.Api;

namespace Warehouse.Core.Tests.Api;

public sealed class ClassifierTests
{
    [Theory]
    [InlineData(409, "already-reversed", ErrorClass.Rejected)] // no exact rule: the 409 fallback
    [InlineData(422, "idempotency-key-reused", ErrorClass.Bug)] // exact rule beats the 422 fallback
    [InlineData(404, "not-found", ErrorClass.Gone)]
    [InlineData(400, "bad-request", ErrorClass.Bug)] // a status no rule names
    [InlineData(405, null, ErrorClass.Bug)]
    [InlineData(501, null, ErrorClass.Bug)]
    public void Classifies_by_slug_then_status_then_as_a_bug(int status, string? slug, ErrorClass expected) =>
        Assert.Equal(expected, ApiErrorClassifier.Classify(status, slug));

    public static TheoryData<Exception, ErrorClass> Exceptions => new()
    {
        { new HttpRequestException("no network"), ErrorClass.Transient },
        { new TimeoutRejectedException(), ErrorClass.Transient },
        { new TaskCanceledException("timed out", new TimeoutException()), ErrorClass.Transient },
        { new JsonException("can't be parsed"), ErrorClass.Bug },
        { new InvalidOperationException(), ErrorClass.Bug },
    };

    [Theory]
    [MemberData(nameof(Exceptions))]
    public void Classifies_failures_without_a_status(Exception exception, ErrorClass expected) =>
        Assert.Equal(expected, ApiErrorClassifier.Classify(exception));
}
