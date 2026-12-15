using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Warehouse.Core.Actions;
using Warehouse.Core.Api;
using Warehouse.Core.Auth;
using Warehouse.Core.PickLists;
using Warehouse.Core.Platform;
using Warehouse.Core.Scanning;
using Warehouse.Core.Settings;
using Warehouse.Core.ViewModels.Auth;
using Warehouse.Core.ViewModels.Lists;
using Warehouse.Core.ViewModels.Picking;

namespace Warehouse.Core;

public static class CoreServices
{
    /// <summary>
    /// Core's services and ViewModels, on top of <see cref="SukiApi.AddSukiApi"/>. The host registers the
    /// platform adapters: ITokenStore, IAppSettings, IPlatformInfo, INavigator, IDialogs, ISessionExpiry, IScreenAwake, IBarcodeSource, IFeedback.
    /// </summary>
    public static IServiceCollection AddWarehouseCore(this IServiceCollection services, Action<SukiApiOptions>? configureApi = null)
    {
        services.AddSingleton<IServerAddress, SettingsServerAddress>();
        services.AddSukiApi(configureApi);
        services.AddSingleton<IAuthService, AuthService>();
        services.TryAddSingleton<ILocalStore, InMemoryLocalStore>();
        services.AddSingleton<IdempotentAction>();
        services.AddSingleton<IPickListService, PickListService>();
        services.TryAddSingleton<IScreenAwake, NoScreenAwake>();
        services.AddSingleton<KeepAwake>();
        services.TryAddSingleton<IBarcodeSource, NoBarcodeSource>();
        services.TryAddSingleton<IFeedback, NoFeedback>();
        services.AddTransient<LoginViewModel>();
        services.AddTransient<MyPickListsViewModel>();
        services.AddTransient<PickListViewModel>();
        services.AddTransient<PickLineViewModel>();

        return services;
    }
}
