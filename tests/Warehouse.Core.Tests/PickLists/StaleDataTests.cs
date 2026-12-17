using System.Net;
using Warehouse.Core.Navigation;
using Warehouse.Core.Platform;
using Warehouse.Core.Tests.Support;
using Warehouse.Core.ViewModels.Lists;
using Warehouse.Core.ViewModels.Picking;
using static Warehouse.Core.Tests.Support.SukiJson;

namespace Warehouse.Core.Tests.PickLists;

/// <summary>
/// Slice 2A.2: stale data (RELIABILITY.md › Stale data). A manager can cancel the order mid-pick; the next
/// action gets 409 and the app says the order was cancelled, with the way back to the lists (test 7). The
/// screen on view fetches again when the app comes back from the background.
/// </summary>
public sealed class StaleDataTests
{
    private const string Line1 = "4900000001";
    private const string CantChange = "The order is cancelled, so its pick list can't change.";

    [Fact]
    public async Task A_pick_on_a_cancelled_order_says_it_was_cancelled_and_offers_the_way_back()
    {
        var app = new StubSuki()
            .Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes", orderStatus: "picking")))
            .Problem(409, "invalid-transition", CantChange)
            .Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes", orderStatus: "cancelled", status: "voided")))
            .BuildApp();
        var line = await OpenLineAsync(app);
        line.Barcode = Line1;
        line.CheckBarcodeCommand.Execute(null);

        await line.ConfirmPickCommand.ExecuteAsync(null);

        Assert.Equal(PickingText.Cancelled, line.Gone);
        Assert.Null(line.Error); // the cancellation, not Suki's "can't change"
        Assert.Null(line.RetryText);
        Assert.False(line.ShowPickForm);
        Assert.Single(app.Suki.Sent, s => s.Path.EndsWith("/pick", StringComparison.Ordinal)); // a definite no: not retried

        await line.BackToListsCommand.ExecuteAsync(null);
        Assert.Equal(Routes.Lists, app.Navigator.Routes[^1]);
    }

    [Fact]
    public async Task Packing_a_cancelled_order_says_it_was_cancelled()
    {
        var app = new StubSuki()
            .Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes", picked: 3, lines: 1, orderStatus: "picking")))
            .Problem(409, "invalid-transition", CantChange)
            .Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes", picked: 3, lines: 1, orderStatus: "cancelled", status: "voided")))
            .BuildApp();
        var list = await OpenListAsync(app);
        Assert.True(list.CanPack);

        await list.PackCommand.ExecuteAsync(null);

        Assert.Equal(PickingText.Cancelled, list.Gone);
        Assert.Null(list.ActionError);
        Assert.False(list.ShowLines);
    }

    [Fact]
    public async Task Another_refusal_keeps_suki_s_message_and_the_list()
    {
        var app = new StubSuki()
            .Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes", orderStatus: "picking")))
            .Problem(409, "invalid-transition", "The order is packed, so its pick list can't change.")
            .Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes", picked: 3, orderStatus: "packed")))
            .BuildApp();
        var line = await OpenLineAsync(app);
        line.Barcode = Line1;
        line.CheckBarcodeCommand.Execute(null);

        await line.ConfirmPickCommand.ExecuteAsync(null);

        Assert.Null(line.Gone);
        Assert.Equal("The order is packed, so its pick list can't change.", line.ErrorMessage);
    }

    [Theory]
    [InlineData("cancelled", "voided")]
    [InlineData("cancelled", "open")]
    [InlineData("picking", "voided")]
    public async Task A_list_already_cancelled_opens_as_cancelled(string orderStatus, string status)
    {
        var app = new StubSuki()
            .Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes", orderStatus: orderStatus, status: status)))
            .BuildApp();

        var list = await OpenListAsync(app);
        var line = await OpenLineAsync(app);

        Assert.Equal(PickingText.Cancelled, list.Gone);
        Assert.Equal(PickingText.Cancelled, line.Gone);
        Assert.False(line.ShowPickForm);
    }

    [Fact]
    public async Task Back_from_the_background_the_line_on_view_is_fetched_again()
    {
        var app = new StubSuki()
            .Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes", orderStatus: "picking")))
            .Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes", orderStatus: "cancelled", status: "voided")))
            .BuildApp();
        var line = await OpenLineAsync(app);
        Assert.Null(line.Gone);

        await ResumeAsync(app);

        Assert.Equal(2, app.Suki.Sent.Count);
        Assert.Equal(PickingText.Cancelled, line.Gone);
    }

    [Fact]
    public async Task Back_from_the_background_the_list_on_view_is_fetched_again_but_not_once_left()
    {
        var app = new StubSuki()
            .Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes", orderStatus: "picking")))
            .Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes", picked: 2, orderStatus: "picking")))
            .BuildApp();
        var list = await OpenListAsync(app);

        await ResumeAsync(app);
        Assert.Equal(2, list.List!.Lines[0].QtyPicked);
        Assert.Equal(2, app.Suki.Sent.Count);

        list.DisappearCommand.Execute(null);
        await ResumeAsync(app);
        Assert.Equal(2, app.Suki.Sent.Count);
    }

    [Fact]
    public async Task Back_from_the_background_the_lists_tab_is_fetched_again()
    {
        var app = new StubSuki()
            .Answer(HttpStatusCode.OK, Me)
            .Answer(HttpStatusCode.OK, Page(null, List(1, "SO-1", 7, "Wes"), List(2, "SO-2", 7, "Wes")))
            .Answer(HttpStatusCode.OK, Page(null, List(2, "SO-2", 7, "Wes")))
            .BuildApp();
        var screen = app.Get<MyPickListsViewModel>();
        await screen.AppearCommand.ExecuteAsync(null);

        await ResumeAsync(app);

        Assert.Equal(["SO-2"], screen.Mine.Items.Select(i => i.List.OrderNumber)); // SO-1 was cancelled meanwhile
    }

    private static async Task ResumeAsync(StubSuki.App app)
    {
        app.Get<AppLifecycle>().Resume();

        // The handlers are async void, as event handlers are: let them finish against the in-memory stub.
        for (var i = 0; i < 20; i++)
        {
            await Task.Yield();
            await Task.Delay(5);
        }
    }

    private static async Task<PickLineViewModel> OpenLineAsync(StubSuki.App app)
    {
        var line = app.Get<PickLineViewModel>();
        line.ListId = 5;
        line.LineId = 51;
        await line.AppearCommand.ExecuteAsync(null);
        return line;
    }

    private static async Task<PickListViewModel> OpenListAsync(StubSuki.App app)
    {
        var list = app.Get<PickListViewModel>();
        list.ListId = 5;
        await list.AppearCommand.ExecuteAsync(null);
        return list;
    }
}
