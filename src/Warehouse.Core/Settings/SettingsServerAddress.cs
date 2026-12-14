using Warehouse.Core.Api;

namespace Warehouse.Core.Settings;

/// <summary>The server address from settings. The login screen makes sure one is set before any call.</summary>
public sealed class SettingsServerAddress(IAppSettings settings) : IServerAddress
{
    public Uri Current => ServerAddress.TryParse(settings.ServerAddress, out var address, out var error)
        ? address
        : throw new InvalidOperationException($"No usable server address is set: {error}");
}
