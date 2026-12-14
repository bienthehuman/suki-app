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
