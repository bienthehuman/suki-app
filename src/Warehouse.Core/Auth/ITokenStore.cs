namespace Warehouse.Core.Auth;

/// <summary>Where the device token lives: SecureStorage in the app, never Preferences (docs/ARCHITECTURE.md).</summary>
public interface ITokenStore
{
    Task<string?> GetAsync(CancellationToken cancellationToken = default);

    Task SetAsync(string token, CancellationToken cancellationToken = default);

    Task ClearAsync(CancellationToken cancellationToken = default);
}
