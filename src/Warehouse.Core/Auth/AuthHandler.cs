using System.Net;
using System.Net.Http.Headers;

namespace Warehouse.Core.Auth;

/// <summary>
/// Adds the device token to every request, and clears it on 401 (expired after a shift, revoked,
/// or the user deactivated). Sending the user to login and back is the caller's job (slice 1.4).
/// </summary>
public sealed class AuthHandler(ITokenStore tokens) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var token = await tokens.GetAsync(cancellationToken).ConfigureAwait(false);
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        var response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);

        if (response.StatusCode == HttpStatusCode.Unauthorized && token is not null)
        {
            await tokens.ClearAsync(cancellationToken).ConfigureAwait(false);
        }

        return response;
    }
}
