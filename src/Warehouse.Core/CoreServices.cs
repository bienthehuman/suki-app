using Microsoft.Extensions.DependencyInjection;
using Warehouse.Core.Api;
using Warehouse.Core.Auth;
using Warehouse.Core.Settings;
using Warehouse.Core.ViewModels.Auth;
using Warehouse.Core.ViewModels.Lists;

namespace Warehouse.Core;

public static class CoreServices
{
    /// <summary>
    /// Core's services and ViewModels, on top of <see cref="SukiApi.AddSukiApi"/>. The host registers the
    /// platform adapters: ITokenStore, IAppSettings, IPlatformInfo, INavigator, IDialogs, ISessionExpiry.
    /// </summary>
    public static IServiceCollection AddWarehouseCore(this IServiceCollection services, Action<SukiApiOptions>? configureApi = null)
    {
        services.AddSingleton<IServerAddress, SettingsServerAddress>();
        services.AddSukiApi(configureApi);
        services.AddSingleton<IAuthService, AuthService>();
        services.AddTransient<LoginViewModel>();
        services.AddTransient<MyPickListsViewModel>();

        return services;
    }
}
