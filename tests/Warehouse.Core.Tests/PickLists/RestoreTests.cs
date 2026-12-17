using System.Net;
using Warehouse.Core.Actions;
using Warehouse.Core.Navigation;
using Warehouse.Core.Tests.Support;
using Warehouse.Core.ViewModels.Auth;
using Warehouse.Core.ViewModels.Picking;
using Warehouse.Core.ViewModels.Settings;
using static Warehouse.Core.Tests.Support.SukiJson;

namespace Warehouse.Core.Tests.PickLists;

/// <summary>
/// Slice 2C.3: Android ended the app in the background, and opening it again goes back to the list and line
/// the worker was on (FLOWS.md › Interruptions). A second <see cref="StubSuki.App"/> sharing the first one's
/// settings and token stands in for the new process.
/// </summary>
public sealed class RestoreTests
{
    private const string Email = "warehouse@suki.test";

    private static readonly string[] _toLine = [Routes.Lists, Routes.PickList(5), Routes.PickLine(5, 52)];

    [Fact]
    public async Task A_pick_list_on_view_is_kept_on_the_device_with_who_and_when()
    {
        var app = new StubSuki().Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes"))).BuildApp();
        app.Settings.LastEmail = Email;
        var list = app.Get<PickListViewModel>();
        list.ListId = 5;

        await list.AppearCommand.ExecuteAsync(null);

        var saved = Workplace.Parse(app.Settings.Place);
        Assert.NotNull(saved);
        Assert.Equal(new Place(5), saved.Value.Place);
        Assert.Equal(Email, saved.Value.Email);
        Assert.InRange(DateTimeOffset.UtcNow - saved.Value.At, TimeSpan.Zero, TimeSpan.FromMinutes(1));
    }

    [Fact]
    public async Task Opening_again_after_the_process_ended_goes_back_to_the_line()
    {
        var before = SignedIn();
        before.Get<Workplace>().Visit(new Place(5, 52));

        var after = Relaunch(before);
        await after.Get<Launch>().OpenAsync();

        Assert.Equal(_toLine, after.Navigator.Routes);
    }

    [Fact]
    public async Task Opening_with_no_saved_place_goes_to_the_lists()
    {
        var app = SignedIn();

        await app.Get<Launch>().OpenAsync();

        Assert.Equal([Routes.Lists], app.Navigator.Routes);
    }

    [Fact]
    public async Task A_place_from_an_earlier_shift_isnt_reopened()
    {
        var app = SignedIn();
        app.Settings.Place = Workplace.Format(new Place(5, 52), Email, DateTimeOffset.UtcNow - Workplace.MaxAge - TimeSpan.FromMinutes(1));

        await app.Get<Launch>().OpenAsync();

        Assert.Equal([Routes.Lists], app.Navigator.Routes);
    }

    [Fact]
    public async Task An_unconfirmed_action_opens_the_lists_where_it_is_offered()
    {
        var app = SignedIn();
        app.Settings.Place = Workplace.Format(new Place(5, 52), Email, DateTimeOffset.UtcNow);
        await app.Get<ILocalStore>().SavePendingAsync(new PendingAction("pick:5:52", "k1", "2", "your pick of 2", DateTimeOffset.UtcNow));

        await app.Get<Launch>().OpenAsync();

        Assert.Equal([Routes.Lists], app.Navigator.Routes);
    }

    [Fact]
    public async Task A_place_kept_by_another_account_isnt_reopened()
    {
        var app = SignedIn();
        app.Settings.Place = Workplace.Format(new Place(5, 52), "other@suki.test", DateTimeOffset.UtcNow);

        await app.Get<Launch>().OpenAsync();

        Assert.Equal([Routes.Lists], app.Navigator.Routes);
    }

    [Theory]
    [InlineData("")]
    [InlineData("garbage")]
    [InlineData("/52/1797600000/warehouse@suki.test")]
    [InlineData("5/52/soon/warehouse@suki.test")]
    public async Task A_saved_place_that_doesnt_read_opens_the_lists(string saved)
    {
        var app = SignedIn();
        app.Settings.Place = saved;

        await app.Get<Launch>().OpenAsync();

        Assert.Equal([Routes.Lists], app.Navigator.Routes);
    }

    [Fact]
    public async Task Signed_out_meanwhile_it_opens_on_login_and_signing_in_again_goes_back()
    {
        var app = new StubSuki()
            .Answer(HttpStatusCode.OK, """{"token":"2|new","expires_at":"2026-12-15T20:00:00Z"}""")
            .BuildApp();
        app.Settings.LastEmail = Email;
        app.Settings.Place = Workplace.Format(new Place(5, 52), Email, DateTimeOffset.UtcNow);

        await app.Get<Launch>().OpenAsync();
        Assert.Empty(app.Navigator.Routes); // login is the first screen

        var login = app.Get<LoginViewModel>();
        login.Load();
        login.Password = "password";
        await login.LoginCommand.ExecuteAsync(null);

        Assert.Equal(_toLine, app.Navigator.Routes);
    }

    [Fact]
    public async Task Someone_else_signing_in_after_the_restart_starts_at_the_lists()
    {
        var app = new StubSuki()
            .Answer(HttpStatusCode.OK, """{"token":"2|new","expires_at":"2026-12-15T20:00:00Z"}""")
            .BuildApp();
        app.Settings.LastEmail = Email;
        app.Settings.Place = Workplace.Format(new Place(5, 52), Email, DateTimeOffset.UtcNow);
        await app.Get<Launch>().OpenAsync();

        var login = app.Get<LoginViewModel>();
        login.Load();
        login.Email = "other@suki.test";
        login.Password = "password";
        await login.LoginCommand.ExecuteAsync(null);

        Assert.Equal([Routes.Lists], app.Navigator.Routes);
    }

    [Fact]
    public async Task Signing_out_forgets_the_place_on_the_device_too()
    {
        var app = new StubSuki().Answer(HttpStatusCode.NoContent).BuildApp();
        app.Suki.Tokens.Token = "1|old";
        app.Settings.LastEmail = Email;
        app.Get<Workplace>().Visit(new Place(5, 52));

        await app.Get<SettingsViewModel>().SignOutCommand.ExecuteAsync(null);

        Assert.Null(app.Settings.Place);
    }

    private static StubSuki.App SignedIn()
    {
        var app = new StubSuki().BuildApp();
        app.Suki.Tokens.Token = "1|shift";
        app.Settings.LastEmail = Email;
        return app;
    }

    /// <summary>A new process: nothing in memory, the device's settings and token as they were.</summary>
    private static StubSuki.App Relaunch(StubSuki.App before)
    {
        var after = new StubSuki().BuildApp();
        after.Suki.Tokens.Token = before.Suki.Tokens.Token;
        after.Settings.LastEmail = before.Settings.LastEmail;
        after.Settings.Place = before.Settings.Place;
        return after;
    }
}
