using Warehouse.Core.Auth;
using Warehouse.Core.Navigation;

namespace Warehouse.App;

public partial class AppShell : Shell
{
    private readonly IAuthService _auth;

    public AppShell(IAuthService auth)
    {
        InitializeComponent();
        _auth = auth;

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

    /// <summary>Opens on login; a device still holding this shift's token goes straight to its lists.</summary>
    private async void OnLoaded(object? sender, EventArgs e)
    {
        Loaded -= OnLoaded;
        if (await _auth.IsSignedInAsync())
        {
            await GoToAsync(Routes.Lists, animate: false);
        }
    }
}
