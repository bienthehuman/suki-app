using Warehouse.Core.Platform;
using Warehouse.Core.Settings;

namespace Warehouse.App.Adapters;

/// <summary>Sets the app's theme; every colour is an AppThemeBinding, so the screen on view redraws at once.</summary>
public sealed class MauiThemeSwitch : IThemeSwitch
{
    public void Apply(ThemeChoice theme)
    {
        if (Application.Current is { } app)
        {
            app.UserAppTheme = theme switch
            {
                ThemeChoice.Light => AppTheme.Light,
                ThemeChoice.Dark => AppTheme.Dark,
                _ => AppTheme.Unspecified,
            };
        }
    }
}
