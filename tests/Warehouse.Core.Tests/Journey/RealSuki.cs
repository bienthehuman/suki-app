using Microsoft.Extensions.DependencyInjection;
using Warehouse.ApiClient;
using Warehouse.Core.Api;
using Warehouse.Core.Auth;
using Warehouse.Core.Tests.Support;

namespace Warehouse.Core.Tests.Journey;

/// <summary>The app's real pipeline (AddSukiApi), pointed at a running Suki with its demo seed.</summary>
public sealed class RealSuki
{
    public const string BaseUrlVariable = "SUKI_BASE_URL";

    /// <summary>Suki's demo warehouse user (Suki README); the demo password is Suki's DEMO_PASSWORD.</summary>
    public const string WarehouseEmail = "warehouse@suki.test";

    public RealSuki()
    {
        var services = new ServiceCollection();
        services.AddSingleton<ITokenStore>(Tokens);
        services.AddSingleton<IServerAddress>(new Server(new Uri(Environment.GetEnvironmentVariable(BaseUrlVariable)!)));
        services.AddSukiApi();
        Client = services.BuildServiceProvider().GetRequiredService<SukiClient>();
    }

    public SukiClient Client { get; }

    public InMemoryTokenStore Tokens { get; } = new();

    public static string Password => Environment.GetEnvironmentVariable("SUKI_DEMO_PASSWORD") ?? "password";

    private sealed record Server(Uri Current) : IServerAddress;
}
