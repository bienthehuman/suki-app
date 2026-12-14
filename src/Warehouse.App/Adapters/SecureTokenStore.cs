using Warehouse.Core.Auth;

namespace Warehouse.App.Adapters;

/// <summary>
/// The device token in SecureStorage: the Android Keystore, or DPAPI on Windows. Kept in memory after
/// the first read, because the auth handler asks for it on every request.
/// </summary>
public sealed class SecureTokenStore(ISecureStorage storage) : ITokenStore
{
    private const string Key = "suki_device_token";
    private string? _token;
    private bool _loaded;

    public async Task<string?> GetAsync(CancellationToken cancellationToken = default)
    {
        if (!_loaded)
        {
            try
            {
                _token = await storage.GetAsync(Key);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                // A Keystore that can't decrypt (restored backup, changed lock screen): sign in again.
                storage.Remove(Key);
                _token = null;
            }

            _loaded = true;
        }

        return _token;
    }

    public async Task SetAsync(string token, CancellationToken cancellationToken = default)
    {
        await storage.SetAsync(Key, token);
        _token = token;
        _loaded = true;
    }

    public Task ClearAsync(CancellationToken cancellationToken = default)
    {
        storage.Remove(Key);
        _token = null;
        _loaded = true;
        return Task.CompletedTask;
    }
}
