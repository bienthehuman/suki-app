using Warehouse.ApiClient.Models;
using Warehouse.Core.Api;
using Warehouse.Core.Navigation;
using Warehouse.Core.ViewModels.Auth;
using Warehouse.Core.ViewModels.Lists;
using Warehouse.Core.ViewModels.Settings;

namespace Warehouse.Core.Tests.Journey;

/// <summary>
/// The skeleton's journey: log in, use the token, log out, against a real Suki. Each test signs in at
/// most once, because Suki allows 5 sign-ins a minute per email. Grows into the full pick in slice 1.4.
/// </summary>
[Collection(RealSuki.Collection)]
public sealed class LoginJourneyTests
{
    [JourneyFact]
    public async Task T1_a_warehouse_user_logs_in_sees_who_is_signed_in_and_signs_out()
    {
        var suki = new RealSuki();
        var login = suki.Get<LoginViewModel>();
        login.Load();
        login.Email = RealSuki.WarehouseEmail;
        login.Password = RealSuki.Password;

        await login.LoginCommand.ExecuteAsync(null);

        Assert.Null(login.Error);
        Assert.NotNull(suki.Tokens.Token);
        Assert.Equal([Routes.Lists], suki.Navigator.Routes);

        var lists = suki.Get<MyPickListsViewModel>();
        await lists.AppearCommand.ExecuteAsync(null);
        Assert.Null(lists.Mine.Error);
        Assert.True(lists.Mine.HasLoaded);
        Assert.StartsWith("Signed in as ", lists.SignedInAs, StringComparison.Ordinal);

        // Slice 1.1: claim an unassigned list and find it in Mine. Suki's demo seed has a few; a local
        // database that has run this often may have none left, and then the tab says so.
        await lists.ShowUnassignedCommand.ExecuteAsync(null);
        Assert.Null(lists.Unassigned.Error);
        if (lists.Unassigned.Items.FirstOrDefault() is { } unassigned)
        {
            await unassigned.ClaimCommand.ExecuteAsync(null);
            Assert.Null(lists.ClaimError);
            Assert.True(lists.IsMineSelected);
            Assert.Contains(lists.Mine.Items, i => i.List.Id == unassigned.List.Id);
        }
        else
        {
            Assert.True(lists.Unassigned.IsEmpty);
        }

        await suki.Get<SettingsViewModel>().SignOutCommand.ExecuteAsync(null);
        Assert.Null(suki.Tokens.Token);
        Assert.Equal([Routes.Lists, Routes.Login], suki.Navigator.Routes);
    }

    [JourneyFact]
    public async Task A_warehouse_user_logs_in_on_a_device_uses_the_token_and_logs_out()
    {
        var suki = new RealSuki();

        var issued = await suki.Client.Auth.Tokens.PostAsync(new DeviceTokenRequest
        {
            Email = RealSuki.WarehouseEmail,
            Password = RealSuki.Password,
            DeviceName = $"journey-{Guid.NewGuid():N}"[..20],
        });
        Assert.False(string.IsNullOrEmpty(issued?.Token));

        // Suki S1: a device token lasts one shift, 12 hours from issue.
        var expiresAt = DateTimeOffset.Parse(issued!.ExpiresAt!, System.Globalization.CultureInfo.InvariantCulture);
        Assert.InRange(expiresAt - DateTimeOffset.UtcNow, TimeSpan.FromHours(11.9), TimeSpan.FromHours(12.1));
        await suki.Tokens.SetAsync(issued!.Token!);

        var me = await suki.Client.Me.GetAsync();
        Assert.Equal(RealSuki.WarehouseEmail, me?.Data?.Email);
        Assert.Equal(Role.Warehouse, me?.Data?.Role);
        Assert.NotNull(me?.Data?.WarehouseId);

        await suki.Client.Auth.Tokens.Current.DeleteAsync();

        var after = await Assert.ThrowsAsync<ApiProblemException>(() => suki.Client.Me.GetAsync());
        Assert.Equal(ErrorClass.Auth, after.Class);
        Assert.Null(suki.Tokens.Token);
    }

    [JourneyFact]
    public async Task A_wrong_password_is_rejected_and_stores_nothing()
    {
        var suki = new RealSuki();

        var e = await Assert.ThrowsAsync<ApiProblemException>(() => suki.Client.Auth.Tokens.PostAsync(new DeviceTokenRequest
        {
            Email = "nobody@suki.test",
            Password = "wrong-password",
            DeviceName = "journey-wrong",
        }));

        Assert.Equal(ErrorClass.Rejected, e.Class);
        Assert.Equal("validation", e.Slug);
        Assert.Null(suki.Tokens.Token);
    }
}
