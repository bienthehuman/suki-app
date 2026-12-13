using Polly.Timeout;

namespace Warehouse.Core.Api;

/// <summary>
/// The outermost handler: a success passes through; anything else becomes an
/// <see cref="ApiProblemException"/> with its class (docs/RELIABILITY.md). Generated per-operation
/// error types are never reached, so the app maps problems in exactly one place.
/// </summary>
public sealed class ProblemDetailsHandler : DelegatingHandler
{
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
            var problem = ApiProblem.Parse((int)response.StatusCode, response.Content.Headers.ContentType, body);

            throw new ApiProblemException(problem, ApiErrorClassifier.Classify((int)response.StatusCode, problem.Slug));
        }
    }
}
