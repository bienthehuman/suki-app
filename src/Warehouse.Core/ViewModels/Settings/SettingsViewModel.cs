using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Warehouse.Core.Auth;
using Warehouse.Core.Navigation;
using Warehouse.Core.Platform;
using Warehouse.Core.Scanning;
using Warehouse.Core.Settings;

namespace Warehouse.Core.ViewModels.Settings;

/// <summary>
/// Settings (FLOWS.md › Screens): theme, the scan sound and vibration, who is signed in and Sign out, the
/// server and the version. Each switch takes effect as it is flipped; there is no Save.
/// </summary>
public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly IAppSettings _settings;
    private readonly IThemeSwitch _theme;
    private readonly IFeedback _feedback;
    private readonly IAuthService _auth;
    private readonly IDialogs _dialogs;
    private readonly INavigator _navigator;
    private readonly Workplace _workplace;

    public SettingsViewModel(
        IAppSettings settings, IThemeSwitch theme, IFeedbackDevice device, IFeedback feedback, IPlatformInfo platform, IAuthService auth, IDialogs dialogs,
        INavigator navigator, Workplace workplace)
    {
        _settings = settings;
        _theme = theme;
        _feedback = feedback;
        _auth = auth;
        _dialogs = dialogs;
        _navigator = navigator;
        _workplace = workplace;
        CanBeep = device.CanBeep;
        CanVibrate = device.CanVibrate;
        Version = $"Suki Warehouse {platform.AppVersion}";
        Theme = settings.Theme;
        Sound = settings.Sound;
        Vibration = settings.Vibration;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSystemTheme), nameof(IsLightTheme), nameof(IsDarkTheme))]
    public partial ThemeChoice Theme { get; set; }

    /// <summary>The three radio buttons, bound one each.</summary>
    public bool IsSystemTheme
    {
        get => Theme == ThemeChoice.System;
        set => Pick(ThemeChoice.System, value);
    }

    public bool IsLightTheme
    {
        get => Theme == ThemeChoice.Light;
        set => Pick(ThemeChoice.Light, value);
    }

    public bool IsDarkTheme
    {
        get => Theme == ThemeChoice.Dark;
        set => Pick(ThemeChoice.Dark, value);
    }

    /// <summary>The Sound switch is shown only where the app beeps; Windows stations don't (decision W29).</summary>
    public bool CanBeep { get; }

    public bool CanVibrate { get; }

    /// <summary>Neither switch applies on this device: say why there's nothing to set.</summary>
    public bool NoFeedbackSettings => !CanBeep && !CanVibrate;

    /// <summary>Try it: only where there's a sound or a pulse to try.</summary>
    public bool HasFeedbackSettings => CanBeep || CanVibrate;

    [ObservableProperty]
    public partial bool Sound { get; set; }

    [ObservableProperty]
    public partial bool Vibration { get; set; }

    /// <summary>"warehouse@suki.test", from the last sign-in, so it shows offline too.</summary>
    public string SignedInAs => _settings.LastEmail ?? "";

    /// <summary>The server is set on the login screen; changing it means signing in again (decision W40).</summary>
    public string Server => _settings.ServerAddress ?? "";

    public string Version { get; }

    /// <summary>Plays a match, as a scan would, with the switches as they are now.</summary>
    [RelayCommand]
    private void TryFeedback() => _feedback.Match();

    [RelayCommand]
    private Task ShowScanHistoryAsync() => _navigator.GoToAsync(Routes.ScanHistory);

    [RelayCommand]
    private async Task SignOutAsync(CancellationToken cancellationToken)
    {
        var who = string.IsNullOrEmpty(SignedInAs) ? "this account" : SignedInAs;
        if (!await _dialogs.ConfirmAsync("Sign out?", $"Sign {who} out of this device. You'll need the password to sign in again.", "Sign out", "Stay signed in"))
        {
            return;
        }

        await _auth.LogoutAsync(cancellationToken);
        _workplace.Clear();
        await _navigator.GoToAsync(Routes.Login);
    }

    partial void OnThemeChanged(ThemeChoice value)
    {
        _settings.Theme = value;
        _theme.Apply(value);
    }

    partial void OnSoundChanged(bool value) => _settings.Sound = value;

    partial void OnVibrationChanged(bool value) => _settings.Vibration = value;

    private void Pick(ThemeChoice theme, bool chosen)
    {
        if (chosen)
        {
            Theme = theme;
        }
    }
}
