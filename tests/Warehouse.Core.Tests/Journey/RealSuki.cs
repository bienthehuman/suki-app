using Microsoft.Extensions.DependencyInjection;
using Warehouse.ApiClient;
using Warehouse.Core.Api;
using Warehouse.Core.Auth;
using Warehouse.Core.Navigation;
using Warehouse.Core.Platform;
using Warehouse.Core.Settings;
using Warehouse.Core.Tests.Support;

namespace Warehouse.Core.Tests.Journey;

/// <summary>
/// The app's real Core (AddWarehouseCore: services, ViewModels, pipeline), pointed at a running Suki
/// with its demo seed. Only the platform adapters are doubles.
/// </summary>
public sealed class RealSuki
{
    public const string BaseUrlVariable = "SUKI_BASE_URL";

    /// <summary>
    /// The journey tests share one Suki and its demo lists, so they run one after another: two tests
    /// picking from the same list at once would see each other's picks.
    /// </summary>
    public const string Collection = "One Suki at a time";

    /// <summary>Suki's demo warehouse user (Suki README); the demo password is Suki's DEMO_PASSWORD.</summary>
    public const string WarehouseEmail = "warehouse@suki.test";

    public RealSuki()
    {
        Settings.ServerAddress = Environment.GetEnvironmentVariable(BaseUrlVariable)!;

        var services = new ServiceCollection();
        services.AddSingleton<ITokenStore>(Tokens);
        services.AddSingleton<IAppSettings>(Settings);
        services.AddSingleton<IPlatformInfo>(new FakePlatform { DeviceModel = $"journey-{Guid.NewGuid():N}"[..20] });
        services.AddSingleton<INavigator>(Navigator);
        services.AddSingleton<IDialogs>(Dialogs);
        services.AddWarehouseCore();
        services.AddHttpClient(SukiApi.ClientName).AddHttpMessageHandler(Drops.NewHandler);
        Services = services.BuildServiceProvider();
    }

    public IServiceProvider Services { get; }

    /// <summary>Suki's test-only dropped answers (S3), for test 6.</summary>
    public DropResponses Drops { get; } = new();

    public SukiClient Client => Get<SukiClient>();

    public InMemoryTokenStore Tokens { get; } = new();

    public InMemoryAppSettings Settings { get; } = new() { InstallId = Guid.NewGuid().ToString("N") };

    public RecordingNavigator Navigator { get; } = new();

    public ScriptedDialogs Dialogs { get; } = new();

    public static string Password => Environment.GetEnvironmentVariable("SUKI_DEMO_PASSWORD") ?? "password";

    public T Get<T>()
        where T : notnull => Services.GetRequiredService<T>();
}
