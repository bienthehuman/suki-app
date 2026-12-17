using System.Net;
using Warehouse.Core.Navigation;
using Warehouse.Core.Scanning;
using Warehouse.Core.Settings;
using Warehouse.Core.Tests.Support;
using Warehouse.Core.ViewModels.Lists;
using Warehouse.Core.ViewModels.Settings;

namespace Warehouse.Core.Tests.Settings;

/// <summary>Slice 2C.1: the Settings screen (FLOWS.md › Screens), and scan feedback that follows its switches.</summary>
public sealed class SettingsTests
{
    [Fact]
    public void Settings_opens_with_what_was_saved_and_says_who_is_signed_in_where()
    {
        var app = new StubSuki().BuildApp();
        app.Settings.LastEmail = "warehouse@suki.test";
        app.Settings.Theme = ThemeChoice.Dark;
        app.Settings.Sound = false;
        app.Platform.AppVersion = "0.9.0";

        var settings = app.Get<SettingsViewModel>();

        Assert.True(settings.IsDarkTheme);
        Assert.False(settings.IsSystemTheme);
        Assert.False(settings.Sound);
        Assert.True(settings.Vibration);
        Assert.Equal("warehouse@suki.test", settings.SignedInAs);
        Assert.Equal("https://suki.test", settings.Server);
        Assert.Equal("Suki Warehouse 0.9.0", settings.Version);
    }

    [Fact]
    public void Picking_a_theme_applies_it_at_once_and_keeps_it()
    {
        var app = new StubSuki().BuildApp();
        var settings = app.Get<SettingsViewModel>();

        settings.IsLightTheme = true;

        Assert.Equal(ThemeChoice.Light, app.Settings.Theme);
        Assert.Equal([ThemeChoice.Light], app.Theme.Applied);
        Assert.True(settings.IsLightTheme);
        Assert.False(settings.IsSystemTheme);

        settings.IsLightTheme = false; // the radio button being cleared as another is picked changes nothing
        settings.IsSystemTheme = true;
        Assert.Equal(ThemeChoice.System, app.Settings.Theme);
        Assert.Equal([ThemeChoice.Light, ThemeChoice.System], app.Theme.Applied);
    }

    [Fact]
    public void The_switches_are_saved_as_they_are_flipped()
    {
        var app = new StubSuki().BuildApp();
        var settings = app.Get<SettingsViewModel>();

        settings.Sound = false;
        settings.Vibration = false;

        Assert.False(app.Settings.Sound);
        Assert.False(app.Settings.Vibration);
    }

    [Fact]
    public void A_station_that_neither_beeps_nor_vibrates_shows_no_switches_and_says_why()
    {
        var app = new StubSuki().BuildApp();
        app.Device.CanBeep = false;
        app.Device.CanVibrate = false;

        var settings = app.Get<SettingsViewModel>();

        Assert.False(settings.CanBeep);
        Assert.False(settings.CanVibrate);
        Assert.True(settings.NoFeedbackSettings);
        Assert.False(settings.HasFeedbackSettings);
    }

    [Fact]
    public void Try_it_plays_a_match()
    {
        var app = new StubSuki().BuildApp();

        app.Get<SettingsViewModel>().TryFeedbackCommand.Execute(null);

        Assert.Equal(["match"], app.Feedback.Calls);
    }

    [Fact]
    public async Task Settings_opens_from_My_pick_lists_and_links_to_scan_history()
    {
        var app = new StubSuki().BuildApp();

        await app.Get<MyPickListsViewModel>().ShowSettingsCommand.ExecuteAsync(null);
        await app.Get<SettingsViewModel>().ShowScanHistoryCommand.ExecuteAsync(null);

        Assert.Equal([Routes.Settings, Routes.ScanHistory], app.Navigator.Routes);
    }

    [Fact]
    public async Task Sign_out_names_the_account_on_the_sheet()
    {
        var app = new StubSuki().Answer(HttpStatusCode.NoContent).BuildApp();
        app.Settings.LastEmail = "warehouse@suki.test";
        app.Suki.Tokens.Token = "1|abc";

        await app.Get<SettingsViewModel>().SignOutCommand.ExecuteAsync(null);

        Assert.Contains("Sign warehouse@suki.test out of this device.", Assert.Single(app.Dialogs.Asked), StringComparison.Ordinal);
        Assert.Equal([Routes.Login], app.Navigator.Routes);
    }

    [Fact]
    public void A_match_beeps_once_and_pulses_once()
    {
        var (device, _, feedback) = Feedback();

        feedback.Match();

        Assert.Equal(["beep", "pulse 80"], device.Calls);
    }

    [Fact]
    public async Task A_wrong_item_beeps_low_and_pulses_long_twice()
    {
        var (device, _, feedback) = Feedback();

        feedback.Wrong();

        Assert.Equal(["low beep", "pulse 400"], device.Calls);
        await WaitForAsync(() => device.Calls.Count == 4);
        Assert.Equal(["low beep", "pulse 400", "low beep", "pulse 400"], device.Calls);
    }

    [Fact]
    public void Sound_off_keeps_the_pulse_and_vibration_off_keeps_the_beep()
    {
        var (device, settings, feedback) = Feedback();

        settings.Sound = false;
        feedback.Match();
        settings.Sound = true;
        settings.Vibration = false;
        feedback.Match();

        Assert.Equal(["pulse 80", "beep"], device.Calls);
    }

    [Fact]
    public void A_device_without_a_vibrator_only_beeps_whatever_the_switch_says()
    {
        var (device, _, feedback) = Feedback();
        device.CanVibrate = false;

        feedback.Match();

        Assert.Equal(["beep"], device.Calls);
    }

    private static (RecordingFeedbackDevice Device, InMemoryAppSettings Settings, ScanFeedback Feedback) Feedback()
    {
        var device = new RecordingFeedbackDevice();
        var settings = new InMemoryAppSettings();
        return (device, settings, new ScanFeedback(device, settings, TimeProvider.System));
    }

    private static async Task WaitForAsync(Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++)
        {
            await Task.Delay(20);
        }
    }
}
