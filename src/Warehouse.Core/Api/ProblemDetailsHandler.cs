using Polly.Timeout;

namespace Warehouse.Core.Api;

/// <summary>
/// The outermost handler: a success passes through; anything else becomes an
/// <see cref="ApiProblemException"/> with its class (docs/RELIABILITY.md). Generated per-operation
/// error types are never reached, so the app maps problems in exactly one place. A Bug is also sent to
/// the crash reports here, with its error ID (W14).
/// </summary>
public sealed class ProblemDetailsHandler(ICrashReports reports) : DelegatingHandler
{
    public const string RequestIdHeader = "X-Request-Id";

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        HttpResponseMessage response;
        try
        {
            response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception e) when (!cancellationToken.IsCancellationRequested
            && e is HttpRequestException or TimeoutRejectedException or TimeoutException or OperationCanceledException)
        {
            throw ApiProblemException.Network(e);
        }

        if (response.IsSuccessStatusCode)
        {
            return response;
        }

        using (response)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            var requestId = response.Headers.TryGetValues(RequestIdHeader, out var ids) ? ids.FirstOrDefault() : null;
            var problem = ApiProblem.Parse((int)response.StatusCode, response.Content.Headers.ContentType, body, requestId);
            var error = new ApiProblemException(problem, ApiErrorClassifier.Classify((int)response.StatusCode, problem.Slug));
            if (error.Class == ErrorClass.Bug)
            {
                reports.Bug(error, request.Method.Method, request.RequestUri?.AbsolutePath ?? "");
            }

            throw error;
        }
    }
}
