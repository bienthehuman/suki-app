using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Warehouse.Core.Actions;
using Warehouse.Core.Api;
using Warehouse.Core.Auth;
using Warehouse.Core.Navigation;
using Warehouse.Core.PickLists;
using Warehouse.Core.Platform;
using Warehouse.Core.Products;
using Warehouse.Core.Scanning;
using Warehouse.Core.Settings;
using Warehouse.Core.Stock;
using Warehouse.Core.ViewModels.Auth;
using Warehouse.Core.ViewModels.Lists;
using Warehouse.Core.ViewModels.Picking;
using Warehouse.Core.ViewModels.Scanning;
using Warehouse.Core.ViewModels.Settings;
using Warehouse.Core.ViewModels.Stock;

namespace Warehouse.Core;

public static class CoreServices
{
    /// <summary>
    /// Core's services and ViewModels, on top of <see cref="SukiApi.AddSukiApi"/>. The host registers the
    /// platform adapters: ITokenStore, IAppSettings, IPlatformInfo, INavigator, IDialogs, IScreenAwake, IBarcodeSource, IFeedbackDevice, IThemeSwitch,
    /// and ILocalStore (a SqliteLocalStore on the app's disk; without one, pending actions are kept in memory).
    /// A 401 keeps the screen and goes to login (<see cref="SessionResume"/>) unless the host registers its own ISessionExpiry.
    /// </summary>
    public static IServiceCollection AddWarehouseCore(this IServiceCollection services, Action<SukiApiOptions>? configureApi = null)
    {
        services.AddSingleton<IServerAddress, SettingsServerAddress>();
        services.AddSingleton<Workplace>();
        services.AddSingleton<Launch>();
        services.TryAddSingleton<ISessionExpiry, SessionResume>(); // before AddSukiApi's no-op default
        services.AddSukiApi(configureApi);
        services.AddSingleton<IAuthService, AuthService>();
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<ILocalStore, InMemoryLocalStore>(); // the app registers SqliteLocalStore
        services.AddSingleton<ProductCache>();
        services.AddSingleton<ScanHistory>();
        services.AddSingleton<IdempotentAction>();
        services.AddSingleton<IStockService, StockService>();
        services.AddSingleton<IPickListService, PickListService>();
        services.TryAddSingleton<IScreenAwake, NoScreenAwake>();
        services.AddSingleton<KeepAwake>();
        services.AddSingleton<AppLifecycle>();
        services.AddSingleton<KeyboardWedge>();
        services.TryAddSingleton<IBarcodeSource, NoBarcodeSource>();
        services.TryAddSingleton<IFeedbackDevice, NoFeedbackDevice>();
        services.TryAddSingleton<IFeedback, ScanFeedback>();
        services.TryAddSingleton<IThemeSwitch, NoThemeSwitch>();
        services.AddTransient<LoginViewModel>();
        services.AddTransient<MyPickListsViewModel>();
        services.AddTransient<PickListViewModel>();
        services.AddTransient<PickLineViewModel>();
        services.AddTransient<ScanHistoryViewModel>();
        services.AddTransient<CycleCountViewModel>();
        services.AddTransient<SettingsViewModel>();
        services.AddTransient<Func<PickLineViewModel>>(sp => sp.GetRequiredService<PickLineViewModel>); // the detail pane

        return services;
    }
}
