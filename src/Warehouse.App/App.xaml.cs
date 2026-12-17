using Warehouse.Core.Platform;
using Warehouse.Core.Settings;

namespace Warehouse.App;

public partial class App : Application
{
    private readonly AppShell _shell;
    private readonly AppLifecycle _lifecycle;

    public App(AppShell shell, AppLifecycle lifecycle, IThemeSwitch theme, IAppSettings settings)
    {
        InitializeComponent();
        _shell = shell;
        _lifecycle = lifecycle;

        // The theme picked in Settings, before the first page draws (Application.Current is set by now).
        theme.Apply(settings.Theme);
    }

    protected override Window CreateWindow(IActivationState? activationState)
    {
        var window = new Window(_shell) { Title = "Suki Warehouse" };

        // Back from the background, the screen on view fetches its list again (RELIABILITY.md › Stale data).
        window.Resumed += (_, _) => _lifecycle.Resume();
        return window;
    }
}
