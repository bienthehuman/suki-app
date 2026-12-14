using System.Net;
using System.Net.Http.Headers;

namespace Warehouse.Core.Auth;

/// <summary>
/// Adds the device token to every request, and clears it on 401 (expired after a shift, revoked,
/// or the user deactivated), then tells <see cref="ISessionExpiry"/>. Bringing the user back to the
/// same screen after login is slice 1.4.
/// </summary>
public sealed class AuthHandler(ITokenStore tokens, ISessionExpiry expiry) : DelegatingHandler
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
            await expiry.SessionExpiredAsync().ConfigureAwait(false);
        }

        return response;
    }
}
