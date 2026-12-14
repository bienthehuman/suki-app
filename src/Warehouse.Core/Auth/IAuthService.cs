namespace Warehouse.Core.Auth;

/// <summary>The signed-in user, from <c>GET /me</c>.</summary>
public sealed record SignedInUser(string Name, string Email);

/// <summary>Login, logout and who is signed in (docs/ARCHITECTURE.md › Authentication).</summary>
public interface IAuthService
{
    /// <summary>Mints a device token and stores it. Never retried automatically; failures store nothing.</summary>
    Task LoginAsync(string email, string password, CancellationToken cancellationToken = default);

    /// <summary>Revokes the token on Suki if it can, and always forgets it on the device.</summary>
    Task LogoutAsync(CancellationToken cancellationToken = default);

    Task<bool> IsSignedInAsync(CancellationToken cancellationToken = default);

    Task<SignedInUser> GetCurrentUserAsync(CancellationToken cancellationToken = default);
}
