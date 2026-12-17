using Warehouse.Core.Settings;

namespace Warehouse.App.Adapters;

/// <summary>Plain settings in Preferences. Never the token (ARCHITECTURE.md).</summary>
public sealed class PreferencesAppSettings(IPreferences preferences) : IAppSettings
{
    public string? ServerAddress
    {
        get => preferences.Get<string?>("server_address", null);
        set => Set("server_address", value);
    }

    public string? LastEmail
    {
        get => preferences.Get<string?>("last_email", null);
        set => Set("last_email", value);
    }

    public string InstallId
    {
        get
        {
            var id = preferences.Get<string?>("install_id", null);
            if (id is null)
            {
                id = Guid.NewGuid().ToString("N");
                preferences.Set("install_id", id);
            }

            return id;
        }
    }

    public ThemeChoice Theme
    {
        get => Enum.TryParse<ThemeChoice>(preferences.Get<string?>("theme", null), out var theme) ? theme : ThemeChoice.System;
        set => preferences.Set("theme", value.ToString());
    }

    public bool Sound
    {
        get => preferences.Get("sound", true);
        set => preferences.Set("sound", value);
    }

    public bool Vibration
    {
        get => preferences.Get("vibration", true);
        set => preferences.Set("vibration", value);
    }

    public string? Place
    {
        get => preferences.Get<string?>("place", null);
        set => Set("place", value);
    }

    private void Set(string key, string? value)
    {
        if (value is null)
        {
            preferences.Remove(key);
        }
        else
        {
            preferences.Set(key, value);
        }
    }
}
