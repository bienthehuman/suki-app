namespace Warehouse.Core.Api;

/// <summary>
/// Where Suki is: local, Codespaces or any host, chosen on the login screen and in settings
/// (docs/ARCHITECTURE.md). Read on every client creation, so a change applies at once.
/// </summary>
public interface IServerAddress
{
    /// <summary>The server root, e.g. <c>https://10.0.2.2:8280</c>; the client adds <c>/api/v1</c>.</summary>
    Uri Current { get; }
}
