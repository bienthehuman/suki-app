using System.Net;
using Warehouse.Core.Navigation;
using Warehouse.Core.Tests.Support;
using Warehouse.Core.ViewModels.Auth;

namespace Warehouse.Core.Tests.Auth;

/// <summary>Acceptance test 1 (BUILD_PLAN.md): login with valid and invalid credentials.</summary>
public sealed class LoginTests
{
    private const string Issued = """{"token":"1|abc","expires_at":"2026-12-14T16:00:00Z"}""";

    [Fact]
    public async Task T1_valid_credentials_store_the_token_and_open_my_pick_lists()
    {
        var app = new StubSuki().Answer(HttpStatusCode.Created, Issued).BuildApp();
        var login = Fill(app.Get<LoginViewModel>());

        await login.LoginCommand.ExecuteAsync(null);

        Assert.Equal("1|abc", app.Suki.Tokens.Token);
        Assert.Equal([Routes.Lists], app.Navigator.Routes);
        Assert.Null(login.Error);
        Assert.Equal("", login.Password);
        Assert.Equal("warehouse@suki.test", app.Settings.LastEmail);

        var sent = Assert.Single(app.Suki.Sent);
        Assert.Equal("/api/v1/auth/tokens", sent.Path);
        Assert.Contains("\"device_name\":\"Pixel 8 (3f9a0c1e)\"", sent.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task T1_invalid_credentials_show_the_error_and_store_nothing()
    {
        var app = new StubSuki()
            .Problem(422, "validation", "These credentials do not match an active account.",
                """{"email":["These credentials do not match an active account."]}""")
            .BuildApp();
        var login = Fill(app.Get<LoginViewModel>());

        await login.LoginCommand.ExecuteAsync(null);

        Assert.Equal("These credentials do not match an active account.", login.Error);
        Assert.Null(app.Suki.Tokens.Token);
        Assert.Empty(app.Navigator.Routes);
        Assert.Null(app.Settings.LastEmail);
    }

    [Fact]
    public async Task Empty_fields_and_a_bad_address_are_caught_before_anything_is_sent()
    {
        var app = new StubSuki().BuildApp();
        var login = app.Get<LoginViewModel>();
        login.Server = "ftp://suki.test";

        await login.LoginCommand.ExecuteAsync(null);

        Assert.Equal("Enter your email.", login.EmailError);
        Assert.Equal("Enter your password.", login.PasswordError);
        Assert.NotNull(login.ServerError);
        Assert.Empty(app.Suki.Sent);
    }

    [Fact]
    public async Task Login_is_never_retried_and_says_the_server_is_unreachable()
    {
        var app = new StubSuki().Answer(HttpStatusCode.ServiceUnavailable).BuildApp();
        var login = Fill(app.Get<LoginViewModel>());

        await login.LoginCommand.ExecuteAsync(null);

        Assert.Single(app.Suki.Sent);
        Assert.StartsWith("Can't reach Suki at https://suki.test.", login.Error, StringComparison.Ordinal);
        Assert.Null(app.Suki.Tokens.Token);
    }

    [Fact]
    public async Task Too_many_attempts_says_to_wait()
    {
        var app = new StubSuki().Answer(HttpStatusCode.TooManyRequests).BuildApp();
        var login = Fill(app.Get<LoginViewModel>());

        await login.LoginCommand.ExecuteAsync(null);

        Assert.Single(app.Suki.Sent);
        Assert.Equal("Too many sign-in attempts. Wait a minute, then try again.", login.Error);
    }

    [Fact]
    public async Task A_user_who_is_not_warehouse_staff_is_told_to_use_the_web_app()
    {
        var app = new StubSuki().Problem(403, "forbidden", "This action is unauthorized.").BuildApp();
        var login = Fill(app.Get<LoginViewModel>());

        await login.LoginCommand.ExecuteAsync(null);

        Assert.Contains("Only warehouse staff", login.Error, StringComparison.Ordinal);
        Assert.Null(app.Suki.Tokens.Token);
    }

    [Fact]
    public async Task The_address_is_tidied_and_remembered_with_the_email_and_never_the_password()
    {
        var app = new StubSuki().Answer(HttpStatusCode.Created, Issued).BuildApp();
        var login = Fill(app.Get<LoginViewModel>());
        login.Server = " suki.test/api/v1/ ";

        await login.LoginCommand.ExecuteAsync(null);

        Assert.Equal("https://suki.test", app.Settings.ServerAddress);
        Assert.Equal("https://suki.test/api/v1/auth/tokens", "https://suki.test" + app.Suki.Sent.Single().Path);

        var again = app.Get<LoginViewModel>();
        again.Load();
        Assert.Equal("warehouse@suki.test", again.Email);
        Assert.Equal("https://suki.test", again.Server);
        Assert.Equal("", again.Password);
    }

    [Fact]
    public void A_first_launch_offers_the_platform_default_server()
    {
        var app = new StubSuki().BuildApp();
        app.Settings.ServerAddress = null;
        var login = app.Get<LoginViewModel>();

        login.Load();

        Assert.Equal("http://10.0.2.2:8280", login.Server);
    }

    [Fact]
    public void The_password_can_be_shown_and_hidden()
    {
        var login = new StubSuki().BuildApp().Get<LoginViewModel>();

        login.TogglePasswordCommand.Execute(null);
        Assert.False(login.IsPasswordHidden);
        Assert.Equal("Hide", login.PasswordToggleText);

        login.TogglePasswordCommand.Execute(null);
        Assert.True(login.IsPasswordHidden);
    }

    private static LoginViewModel Fill(LoginViewModel login)
    {
        login.Email = " warehouse@suki.test ";
        login.Password = "password";
        login.Server = "https://suki.test";
        return login;
    }
}
