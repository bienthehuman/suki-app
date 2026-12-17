using System.Net;
using Warehouse.Core.Navigation;
using Warehouse.Core.Tests.Support;
using Warehouse.Core.ViewModels.Lists;
using Warehouse.Core.ViewModels.Settings;

namespace Warehouse.Core.Tests.Auth;

public sealed class SessionTests
{
    private const string Me = """{"data":{"id":7,"name":"Wes Warehouse","email":"warehouse@suki.test","role":"warehouse","warehouse_id":1,"customer_id":null,"permissions":[]}}""";

    [Fact]
    public async Task The_landing_screen_shows_who_is_signed_in()
    {
        var app = new StubSuki().Answer(HttpStatusCode.OK, Me).Answer(HttpStatusCode.OK, SukiJson.Page(null)).BuildApp();
        app.Suki.Tokens.Token = "1|abc";
        var lists = app.Get<MyPickListsViewModel>();

        await lists.AppearCommand.ExecuteAsync(null);

        Assert.Equal("Signed in as Wes Warehouse", lists.SignedInAs);
        Assert.All(app.Suki.Sent, s => Assert.Equal("Bearer 1|abc", s.Authorization));
    }

    [Fact]
    public async Task Sign_out_asks_first_then_revokes_the_token_and_forgets_it()
    {
        var app = new StubSuki().Answer(HttpStatusCode.NoContent).BuildApp();
        app.Suki.Tokens.Token = "1|abc";
        var settings = app.Get<SettingsViewModel>();

        await settings.SignOutCommand.ExecuteAsync(null);

        Assert.Single(app.Dialogs.Asked);
        var sent = Assert.Single(app.Suki.Sent);
        Assert.Equal((HttpMethod.Delete, "/api/v1/auth/tokens/current"), (sent.Method, sent.Path));
        Assert.Null(app.Suki.Tokens.Token);
        Assert.Equal([Routes.Login], app.Navigator.Routes);
    }

    [Fact]
    public async Task Cancelling_the_sign_out_sheet_changes_nothing()
    {
        var app = new StubSuki().BuildApp();
        app.Suki.Tokens.Token = "1|abc";
        app.Dialogs.Answer = false;

        await app.Get<SettingsViewModel>().SignOutCommand.ExecuteAsync(null);

        Assert.Empty(app.Suki.Sent);
        Assert.Equal("1|abc", app.Suki.Tokens.Token);
        Assert.Empty(app.Navigator.Routes);
    }

    [Fact]
    public async Task Sign_out_without_a_connection_still_forgets_the_token()
    {
        var app = new StubSuki().Fail(new HttpRequestException("offline")).BuildApp();
        app.Suki.Tokens.Token = "1|abc";

        await app.Get<SettingsViewModel>().SignOutCommand.ExecuteAsync(null);

        Assert.Null(app.Suki.Tokens.Token);
        Assert.Equal([Routes.Login], app.Navigator.Routes);
    }

    [Fact]
    public async Task A_401_clears_the_token_and_goes_to_login_once()
    {
        var app = new StubSuki().Problem(401, "unauthenticated", "Unauthenticated.").BuildApp();
        app.Suki.Tokens.Token = "1|abc";
        var lists = app.Get<MyPickListsViewModel>();

        await lists.Mine.RefreshAsync();

        Assert.Null(app.Suki.Tokens.Token);
        Assert.Equal([Routes.Login], app.Navigator.Routes);
        Assert.Null(lists.Mine.Error);
    }

    [Fact]
    public async Task A_failed_login_is_not_a_session_expiring()
    {
        var app = new StubSuki().Problem(401, "unauthenticated", "Unauthenticated.").BuildApp();

        await app.Get<Core.Auth.IAuthService>().IsSignedInAsync();
        await Assert.ThrowsAsync<Core.Api.ApiProblemException>(() => app.Get<Core.Auth.IAuthService>().LoginAsync("a@b.c", "x"));

        Assert.Empty(app.Navigator.Routes);
    }
}
