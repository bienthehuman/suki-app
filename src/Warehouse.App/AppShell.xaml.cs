using Warehouse.Core.Navigation;

namespace Warehouse.App;

public partial class AppShell : Shell
{
    private readonly Launch _launch;

    public AppShell(Launch launch)
    {
        InitializeComponent();
        _launch = launch;

        // Pushed on top of the lists: //lists/pick?id= and //lists/pick/line?id=&line=.
        Routing.RegisterRoute(Routes.PickListRoute, typeof(Views.PickListPage));
        Routing.RegisterRoute(Routes.PickLineRoute, typeof(Views.PickLinePage));
        Routing.RegisterRoute(Routes.ScanHistory, typeof(Views.ScanHistoryPage)); // //lists/history
        Routing.RegisterRoute(Routes.CycleCount, typeof(Views.CycleCountPage)); // //lists/count
        Routing.RegisterRoute(Routes.Settings, typeof(Views.SettingsPage)); // //lists/settings
#if DEBUG
        Routing.RegisterRoute(Routes.StyleGuide, typeof(Views.StyleGuidePage));
#endif
        Loaded += OnLoaded;
    }

    /// <summary>
    /// Opens on login; a device still holding this shift's token goes to its lists, or back to the list and
    /// line it was on if Android ended the app in the background (Core's Launch, 2C.3).
    /// </summary>
    private async void OnLoaded(object? sender, EventArgs e)
    {
        Loaded -= OnLoaded;
        await _launch.OpenAsync();
    }
}
