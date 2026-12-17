using BarcodeScanning;
using Microsoft.Extensions.Logging;
#if WINDOWS
using Microsoft.Maui.LifecycleEvents;
#endif
using Warehouse.App.Adapters;
using Warehouse.App.Views;
using Warehouse.Core;
using Warehouse.Core.Actions;
using Warehouse.Core.Auth;
using Warehouse.Core.Navigation;
using Warehouse.Core.Platform;
using Warehouse.Core.Scanning;
using Warehouse.Core.Settings;

namespace Warehouse.App;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .UseBarcodeScanning()
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("AtkinsonHyperlegibleNext-Regular.ttf", "AtkinsonRegular");
                fonts.AddFont("AtkinsonHyperlegibleNext-Medium.ttf", "AtkinsonMedium");
                fonts.AddFont("AtkinsonHyperlegibleNext-SemiBold.ttf", "AtkinsonSemiBold");
                fonts.AddFont("AtkinsonHyperlegibleNext-Bold.ttf", "AtkinsonBold");
            });

#if !DEBUG
        // Crash reports, in a release build given a DSN only (W14).
        if (SentryCrashReports.Dsn is not null)
        {
            builder.UseSentry(SentryCrashReports.Configure);
            builder.Services.AddSingleton<Warehouse.Core.Api.ICrashReports, SentryCrashReports>();
        }
#endif

#if WINDOWS
        // A station's USB scanner types into the window (FLOWS.md › Scanning sources). Android's keys come
        // through MainActivity.DispatchKeyEvent.
        builder.ConfigureLifecycleEvents(events => events.AddWindows(windows => windows.OnWindowCreated(WedgeKeys.Attach)));
#endif

        var services = builder.Services;

        // Platform adapters for Core's interfaces (ARCHITECTURE.md › Projects and the dependency rule).
        services.AddSingleton(SecureStorage.Default);
        services.AddSingleton(Preferences.Default);
        services.AddSingleton(DeviceInfo.Current);
        services.AddSingleton(AppInfo.Current);
        services.AddSingleton(DeviceDisplay.Current);
        services.AddSingleton(Vibration.Default);
        services.AddSingleton<ITokenStore, SecureTokenStore>();
        services.AddSingleton<IAppSettings, PreferencesAppSettings>();
        services.AddSingleton<IPlatformInfo, MauiPlatformInfo>();
        services.AddSingleton<INavigator, ShellNavigator>();
        services.AddSingleton<IDialogs, ShellDialogs>();
        services.AddSingleton<IScreenAwake, DisplayScreenAwake>();
        services.AddSingleton<IFeedbackDevice, DeviceFeedback>();
        services.AddSingleton<IThemeSwitch, MauiThemeSwitch>();
#if ANDROID
        services.AddSingleton<IBarcodeSource, CameraBarcodeSource>();
#endif

        // Pending actions on disk, so a retry after the app is killed keeps its key (RELIABILITY.md).
        services.AddSingleton<ILocalStore>(new SqliteLocalStore(Path.Combine(FileSystem.AppDataDirectory, "warehouse.db3")));

        services.AddWarehouseCore();

        services.AddSingleton<AppShell>();
        services.AddTransient<LoginPage>();
        services.AddTransient<MyPickListsPage>();
        services.AddTransient<PickListPage>();
        services.AddTransient<PickLinePage>();
        services.AddTransient<ScanHistoryPage>();
        services.AddTransient<SettingsPage>();
        services.AddTransient<CycleCountPage>();
#if DEBUG
        services.AddTransient<StyleGuidePage>();
        builder.Logging.AddDebug();
#endif

        return builder.Build();
    }
}
