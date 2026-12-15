namespace Warehouse.Core.Api;

/// <summary>
/// The innermost handler, inside each attempt: reads the whole answer before it counts as one. Kiota reads
/// the body only after the pipeline has returned, so an answer cut off mid-body (the connection dropped
/// after Suki committed, test 6) would otherwise escape as a raw I/O error, never retried and never
/// classed. Here it fails the attempt like any dropped connection: retried with the same key, then Transient.
/// Suki's answers are small JSON, so holding them in memory costs nothing.
/// </summary>
public sealed class WholeAnswerHandler : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
        try
        {
            await response.Content.LoadIntoBufferAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception e) when (e is HttpRequestException or IOException)
        {
            response.Dispose();
            throw e as HttpRequestException ?? new HttpRequestException("The answer was cut off.", e);
        }

        return response;
    }
}
