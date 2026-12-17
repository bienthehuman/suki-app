using System.Net;
using Warehouse.Core.Navigation;
using Warehouse.Core.Tests.Support;
using Warehouse.Core.ViewModels.Auth;
using Warehouse.Core.ViewModels.Lists;
using Warehouse.Core.ViewModels.Picking;
using Warehouse.Core.ViewModels.Settings;
using static Warehouse.Core.Tests.Support.SukiJson;

namespace Warehouse.Core.Tests.PickLists;

/// <summary>Slice 1.4: Pack and Unpack with the confirm sheet, and test 5: a 401 mid-pick, login, and back.</summary>
public sealed class PackAndResumeTests
{
    private static readonly string _allPicked = One(List(5, "SO-5", 7, "Wes", lines: 1, qty: 4, picked: 4, orderStatus: "picking"));
    private static readonly string _packed = One(List(5, "SO-5", 7, "Wes", lines: 1, qty: 4, picked: 4, orderStatus: "packed"));

    [Fact]
    public async Task Pack_is_offered_only_when_every_line_is_picked()
    {
        var app = new StubSuki().Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes", picked: 3, orderStatus: "picking"))).BuildApp();

        var list = await OpenAsync(app);

        Assert.False(list.CanPack); // the second line has nothing picked
        await list.PackCommand.ExecuteAsync(null);
        Assert.Empty(app.Dialogs.Asked);
    }

    [Fact]
    public async Task Pack_asks_first_naming_the_order_and_what_is_in_it_and_declining_sends_nothing()
    {
        var app = new StubSuki().Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes", lines: 1, qty: 38, picked: 38, orderStatus: "picking"))).BuildApp();
        var list = await OpenAsync(app);
        app.Dialogs.Answer = false;

        await list.PackCommand.ExecuteAsync(null);

        Assert.Equal(["Pack order SO-5? 1 line, 38 units."], app.Dialogs.Asked);
        Assert.DoesNotContain(app.Suki.Sent, s => s.Method == HttpMethod.Post);
    }

    [Fact]
    public async Task Pack_sends_the_order_with_a_key_and_shows_it_packed_with_Unpack_offered()
    {
        var app = new StubSuki().Answer(HttpStatusCode.OK, _allPicked).Answer(HttpStatusCode.OK, _packed).BuildApp();
        var list = await OpenAsync(app);
        Assert.True(list.CanPack);

        await list.PackCommand.ExecuteAsync(null);

        var pack = app.Suki.Sent[^1];
        Assert.Equal("/api/v1/orders/105/pack", pack.Path);
        Assert.True(Guid.TryParse(pack.IdempotencyKey, out _));
        Assert.Equal("SO-5 is packed.", list.Notice);
        Assert.True(list.IsPacked);
        Assert.False(list.CanPack);
        Assert.True(list.CanUnpack);
        Assert.Equal("Packed. Shipping is done in the Suki web app.", list.AllPickedText);
    }

    [Fact]
    public async Task A_dropped_pack_answer_offers_Retry_with_the_same_key()
    {
        var app = new StubSuki()
            .Answer(HttpStatusCode.OK, _allPicked)
            .Answer(HttpStatusCode.BadGateway)
            .Answer(HttpStatusCode.BadGateway)
            .Answer(HttpStatusCode.BadGateway)
            .Answer(HttpStatusCode.OK, _packed)
            .BuildApp();
        var list = await OpenAsync(app);

        await list.PackCommand.ExecuteAsync(null);
        Assert.Equal("No connection. Tap Retry; it won't double-count.", list.ActionError);
        Assert.False(list.IsPacked);

        await list.RetryCommand.ExecuteAsync(null);

        var packs = app.Suki.Sent.Where(s => s.Path.EndsWith("/pack", StringComparison.Ordinal)).ToList();
        Assert.Equal(4, packs.Count);
        Assert.Single(packs.Select(p => p.IdempotencyKey).Distinct());
        Assert.True(list.IsPacked);
        Assert.Single(app.Dialogs.Asked); // Retry doesn't ask again
    }

    [Fact]
    public async Task Pack_refused_because_a_line_changed_shows_Suki_s_message_and_the_list_again()
    {
        var app = new StubSuki()
            .Answer(HttpStatusCode.OK, _allPicked)
            .Problem(422, "validation", "The given data was invalid.", """{"lines":["Every line must be fully picked first."]}""")
            .Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes", lines: 1, qty: 4, picked: 0, orderStatus: "picking")))
            .BuildApp();
        var list = await OpenAsync(app);

        await list.PackCommand.ExecuteAsync(null);

        Assert.Equal("Every line must be fully picked first.", list.ActionError);
        Assert.False(list.CanPack);
        Assert.Equal(HttpMethod.Get, app.Suki.Sent[^1].Method);
    }

    [Fact]
    public async Task A_cancelled_order_can_t_be_packed_and_says_why()
    {
        var app = new StubSuki()
            .Answer(HttpStatusCode.OK, _allPicked)
            .Problem(409, "invalid-transition", "The order is cancelled, so it can't be packed.")
            .Answer(HttpStatusCode.OK, _allPicked)
            .BuildApp();
        var list = await OpenAsync(app);

        await list.PackCommand.ExecuteAsync(null);

        Assert.Equal("The order is cancelled, so it can't be packed.", list.ActionError);
        Assert.Null(list.RetryText);
    }

    [Fact]
    public async Task Unpack_asks_first_and_reopens_the_order_with_its_own_key()
    {
        var app = new StubSuki().Answer(HttpStatusCode.OK, _packed).Answer(HttpStatusCode.OK, _allPicked).BuildApp();
        var list = await OpenAsync(app);

        await list.UnpackCommand.ExecuteAsync(null);

        Assert.Equal(["Unpack order SO-5? It goes back to picking, so its lines can be changed. Pack it again when it's right."], app.Dialogs.Asked);
        Assert.Equal("/api/v1/orders/105/unpack", app.Suki.Sent[^1].Path);
        Assert.True(Guid.TryParse(app.Suki.Sent[^1].IdempotencyKey, out _));
        Assert.Equal("SO-5 is back in picking.", list.Notice);
        Assert.False(list.IsPacked);
        Assert.True(list.CanPack);
    }

    [Fact]
    public async Task A_line_of_a_packed_order_can_t_be_picked_or_unpicked_and_says_where_to_unpack()
    {
        var app = new StubSuki().Answer(HttpStatusCode.OK, _packed).BuildApp();
        var line = app.Get<PickLineViewModel>();
        line.ListId = 5;
        line.LineId = 51;

        await line.AppearCommand.ExecuteAsync(null);

        Assert.False(line.ShowPickForm);
        Assert.False(line.CanUnpick);
        Assert.Equal("This order is packed. Unpack it from the list to change a pick.", line.PackedText);
    }

    [Fact]
    public async Task T5_a_401_mid_pick_goes_to_login_and_signing_in_again_returns_to_the_same_list_and_line()
    {
        var app = new StubSuki()
            .Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes"))) // the list
            .Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes"))) // the line
            .Problem(401, "unauthenticated", "Unauthenticated.") // the pick: the shift's token expired
            .Answer(HttpStatusCode.OK, """{"token":"2|new","expires_at":"2026-12-15T20:00:00Z"}""") // login
            .BuildApp();
        app.Suki.Tokens.Token = "1|old";
        app.Settings.LastEmail = "warehouse@suki.test";
        var list = app.Get<PickListViewModel>();
        list.ListId = 5;
        await list.AppearCommand.ExecuteAsync(null);
        var line = app.Get<PickLineViewModel>();
        line.ListId = 5;
        line.LineId = 52;
        await line.AppearCommand.ExecuteAsync(null);
        line.Barcode = "4900000002";
        line.CheckBarcodeCommand.Execute(null);

        await line.ConfirmPickCommand.ExecuteAsync(null);

        Assert.Equal([Routes.Login], app.Navigator.Routes);
        Assert.Null(app.Suki.Tokens.Token);
        Assert.Null(line.Error); // no error banner behind the login screen

        var login = app.Get<LoginViewModel>();
        login.Load();
        login.Password = "password";
        await login.LoginCommand.ExecuteAsync(null);

        Assert.Equal([Routes.Login, Routes.Lists, "pick?id=5", "line?id=5&line=52"], app.Navigator.Routes);
        Assert.Equal("2|new", app.Suki.Tokens.Token);
    }

    [Fact]
    public async Task Someone_else_signing_in_after_a_401_starts_at_the_lists()
    {
        var app = new StubSuki()
            .Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes")))
            .Problem(401, "unauthenticated", "Unauthenticated.")
            .Answer(HttpStatusCode.OK, """{"token":"2|new","expires_at":"2026-12-15T20:00:00Z"}""")
            .BuildApp();
        app.Suki.Tokens.Token = "1|old";
        app.Settings.LastEmail = "warehouse@suki.test";
        var list = app.Get<PickListViewModel>();
        list.ListId = 5;
        await list.AppearCommand.ExecuteAsync(null);
        await list.RefreshCommand.ExecuteAsync(null);

        var login = app.Get<LoginViewModel>();
        login.Load();
        login.Email = "other@suki.test";
        login.Password = "password";
        await login.LoginCommand.ExecuteAsync(null);

        Assert.Equal([Routes.Login, Routes.Lists], app.Navigator.Routes);
    }

    [Fact]
    public async Task Signing_out_forgets_the_place_so_the_next_sign_in_starts_at_the_lists()
    {
        var app = new StubSuki()
            .Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes")))
            .Answer(HttpStatusCode.NoContent)
            .Answer(HttpStatusCode.OK, """{"token":"2|new","expires_at":"2026-12-15T20:00:00Z"}""")
            .BuildApp();
        app.Suki.Tokens.Token = "1|old";
        app.Settings.LastEmail = "warehouse@suki.test";
        var list = app.Get<PickListViewModel>();
        list.ListId = 5;
        await list.AppearCommand.ExecuteAsync(null);
        app.Get<Workplace>().Hold("warehouse@suki.test");

        await app.Get<SettingsViewModel>().SignOutCommand.ExecuteAsync(null);
        var login = app.Get<LoginViewModel>();
        login.Load();
        login.Password = "password";
        await login.LoginCommand.ExecuteAsync(null);

        Assert.Equal([Routes.Login, Routes.Lists], app.Navigator.Routes);
    }

    private static async Task<PickListViewModel> OpenAsync(StubSuki.App app)
    {
        var list = app.Get<PickListViewModel>();
        list.ListId = 5;
        await list.AppearCommand.ExecuteAsync(null);
        return list;
    }
}
