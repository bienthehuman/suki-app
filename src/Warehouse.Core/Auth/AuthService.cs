using Warehouse.ApiClient;
using Warehouse.ApiClient.Models;
using Warehouse.Core.Api;
using Warehouse.Core.Platform;
using Warehouse.Core.Settings;

namespace Warehouse.Core.Auth;

/// <summary>
/// Takes a client factory, not a client: the client fixes its base address when it's made, and the
/// server address can change on the login screen.
/// </summary>
public sealed class AuthService(Func<SukiClient> client, ITokenStore tokens, IAppSettings settings, IPlatformInfo platform) : IAuthService
{
    public async Task LoginAsync(string email, string password, CancellationToken cancellationToken = default)
    {
        // No Idempotency-Key, so the pipeline never retries it (RELIABILITY.md › Retries).
        var issued = await client().Auth.Tokens.PostAsync(new DeviceTokenRequest
        {
            Email = email.Trim(),
            Password = password,
            DeviceName = DeviceName.For(platform.DeviceModel, settings.InstallId),
        }, cancellationToken: cancellationToken).ConfigureAwait(false);

        if (string.IsNullOrEmpty(issued?.Token))
        {
            throw new ApiProblemException(new ApiProblem(201, null, null, "The token response had no token.", null, null), ErrorClass.Bug);
        }

        await tokens.SetAsync(issued.Token, cancellationToken).ConfigureAwait(false);
    }

    public async Task LogoutAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            if (await IsSignedInAsync(cancellationToken).ConfigureAwait(false))
            {
                await client().Auth.Tokens.Current.DeleteAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
            }
        }
        catch (ApiProblemException)
        {
            // Offline or already expired: the token still goes, and it dies on Suki within the shift.
        }
        finally
        {
            await tokens.ClearAsync(CancellationToken.None).ConfigureAwait(false);
        }
    }

    public async Task<bool> IsSignedInAsync(CancellationToken cancellationToken = default) =>
        await tokens.GetAsync(cancellationToken).ConfigureAwait(false) is not null;

    public async Task<SignedInUser> GetCurrentUserAsync(CancellationToken cancellationToken = default)
    {
        var me = await client().Me.GetAsync(cancellationToken: cancellationToken).ConfigureAwait(false);

        return new SignedInUser(me?.Data?.Name ?? "", me?.Data?.Email ?? "");
    }
}
