using Warehouse.Core.Settings;

namespace Warehouse.Core.Platform;

/// <summary>Applies a theme to the running app: <c>Application.UserAppTheme</c> in the app.</summary>
public interface IThemeSwitch
{
    void Apply(ThemeChoice theme);
}

public sealed class NoThemeSwitch : IThemeSwitch
{
    public void Apply(ThemeChoice theme)
    {
    }
}
