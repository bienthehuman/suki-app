using System.Net;
using Warehouse.Core.Actions;
using Warehouse.Core.Navigation;
using Warehouse.Core.PickLists;
using Warehouse.Core.Scanning;
using Warehouse.Core.Tests.Support;
using Warehouse.Core.ViewModels.Picking;
using static Warehouse.Core.Tests.Support.SukiJson;

namespace Warehouse.Core.Tests.PickLists;

/// <summary>
/// Slice 2B.2: the keyboard wedge on the picking screens (test 8), and the scan source sent with each pick
/// (Suki S4, decision W19).
/// </summary>
public sealed class WedgeScanTests
{
    private const string Line1 = "4900000001";
    private const string Line2 = "4900000002";

    [Fact]
    public async Task T8_a_wedge_scan_on_the_list_opens_its_line_without_tapping_anything_first()
    {
        var app = new StubSuki().Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes"))).BuildApp();
        var list = await OpenListAsync(app, twoPane: false);

        Assert.True(Wedge(app, Line2));
        await Task.Yield();

        Assert.Equal([Routes.PickLine(5, 52, new Scan(Line2, ScanSource.Wedge))], app.Navigator.Routes);
        Assert.Equal("line?id=5&line=52&code=4900000002&source=Wedge", app.Navigator.Routes[0]);
        Assert.Equal(["match"], app.Feedback.Calls);
    }

    [Fact]
    public async Task T8_a_wedge_scan_on_the_line_screen_is_checked_there_and_sent_as_wedge()
    {
        var app = new StubSuki()
            .Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes")))
            .Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes", picked: 3, orderStatus: "picking")))
            .BuildApp();
        var line = await OpenLineAsync(app);

        Assert.True(Wedge(app, Line1));
        Assert.Equal("SKU-1 ✓", line.ScanMatch);
        Assert.Equal(["match"], app.Feedback.Calls);

        await line.ConfirmPickCommand.ExecuteAsync(null);
        Assert.Equal("""{"barcode":"4900000001","qty":3,"source":"wedge"}""", app.Suki.Sent[^1].Body);
    }

    [Fact]
    public async Task A_line_screen_on_top_takes_the_scans_and_the_list_has_them_back_when_it_closes()
    {
        var app = new StubSuki().Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes"))).BuildApp();
        var list = await OpenListAsync(app, twoPane: false);
        var line = await OpenLineAsync(app);

        Wedge(app, Line1);
        Assert.Empty(app.Navigator.Routes); // the line checked it; the list under it didn't open another
        Assert.True(line.CanConfirm);

        line.DisappearCommand.Execute(null);
        Wedge(app, Line2);
        await Task.Yield();
        Assert.Equal(Routes.PickLine(5, 52, new Scan(Line2, ScanSource.Wedge)), Assert.Single(app.Navigator.Routes));

        list.DisappearCommand.Execute(null);
        Assert.False(Wedge(app, Line2)); // no picking screen on view: the Enter goes through
    }

    [Fact]
    public async Task With_two_panes_a_wedge_scan_for_the_open_line_is_checked_in_the_pane()
    {
        var app = new StubSuki().Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes"))).BuildApp();
        var list = await OpenListAsync(app, twoPane: true);
        await list.Lines[0].OpenCommand.ExecuteAsync(null);
        var detail = list.Detail!;

        Wedge(app, Line1);
        await Task.Yield();

        Assert.Same(detail, list.Detail);
        Assert.True(detail.CanConfirm);
        Assert.Equal("SKU-1 ✓", detail.ScanMatch);
        Assert.Equal(["match"], app.Feedback.Calls);
    }

    [Fact]
    public async Task With_two_panes_a_wedge_scan_for_another_line_opens_that_line_in_the_pane_ready_to_confirm()
    {
        var app = new StubSuki().Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes"))).BuildApp();
        var list = await OpenListAsync(app, twoPane: true);
        await list.Lines[0].OpenCommand.ExecuteAsync(null);

        Wedge(app, Line2);
        await WhileLoadingAsync(list);

        Assert.Equal(52, list.Detail!.LineId);
        Assert.True(list.Detail.CanConfirm);
        Assert.Empty(app.Navigator.Routes);
    }

    [Fact]
    public async Task The_camera_sends_camera_and_a_typed_barcode_sends_manual()
    {
        var app = new StubSuki()
            .Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes")))
            .Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes", qty: 6, picked: 1, orderStatus: "picking")))
            .BuildApp();
        var line = await OpenLineAsync(app);

        app.Scanner.Results.Enqueue(ScanResult.Read(Line1));
        await line.ScanCommand.ExecuteAsync(null);
        line.Quantity = 1;
        await line.ConfirmPickCommand.ExecuteAsync(null);
        Assert.Contains("\"source\":\"camera\"", app.Suki.Sent[^1].Body, StringComparison.Ordinal);

        line.Barcode = Line1;
        line.CheckBarcodeCommand.Execute(null);
        line.Quantity = 1;
        await line.ConfirmPickCommand.ExecuteAsync(null);
        Assert.Contains("\"source\":\"manual\"", app.Suki.Sent[^1].Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_line_opened_by_a_route_from_a_wedge_scan_sends_wedge()
    {
        var app = new StubSuki()
            .Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes")))
            .Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes", picked: 3, orderStatus: "picking")))
            .BuildApp();
        var line = app.Get<PickLineViewModel>();
        line.ListId = 5;
        line.LineId = 51;
        line.Scanned = Routes.ScanFrom(Line1, "Wedge");
        await line.AppearCommand.ExecuteAsync(null);

        await line.ConfirmPickCommand.ExecuteAsync(null);

        Assert.Equal("""{"barcode":"4900000001","qty":3,"source":"wedge"}""", app.Suki.Sent[^1].Body);
    }

    [Fact]
    public async Task A_pick_saved_before_2B_2_is_sent_again_as_it_was_without_a_source()
    {
        var store = new InMemoryLocalStore();
        await store.SavePendingAsync(new PendingAction("pick:5:51", "k-1", $"{Line1}|3", "the pick", DateTimeOffset.UtcNow));
        var app = new StubSuki().Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes", picked: 3, orderStatus: "picking"))).BuildApp(store);

        var pending = Assert.Single(await app.Get<IdempotentAction>().UnconfirmedAsync());
        var result = await app.Get<IPickListService>().ResendAsync(pending);

        Assert.True(result.Succeeded);
        Assert.Equal("""{"barcode":"4900000001","qty":3}""", app.Suki.Sent[^1].Body);
        Assert.Equal("k-1", app.Suki.Sent[^1].IdempotencyKey);
    }

    [Fact]
    public async Task A_pick_whose_answer_was_lost_is_sent_again_with_its_source_and_key()
    {
        var store = new InMemoryLocalStore();
        var first = new StubSuki()
            .Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes")))
            .Answer(HttpStatusCode.ServiceUnavailable)
            .BuildApp(store);
        var line = await OpenLineAsync(first);
        Wedge(first, Line1);
        await line.ConfirmPickCommand.ExecuteAsync(null);
        var key = first.Suki.Sent[^1].IdempotencyKey;

        var after = new StubSuki().Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes", picked: 3, orderStatus: "picking"))).BuildApp(store);
        var pending = Assert.Single(await after.Get<IdempotentAction>().UnconfirmedAsync());
        await after.Get<IPickListService>().ResendAsync(pending);

        Assert.Equal("""{"barcode":"4900000001","qty":3,"source":"wedge"}""", after.Suki.Sent[^1].Body);
        Assert.Equal(key, after.Suki.Sent[^1].IdempotencyKey);
    }

    /// <summary>A scanner's burst: the characters back to back, then Enter. True when it was taken as a scan.</summary>
    private static bool Wedge(StubSuki.App app, string code)
    {
        var wedge = app.Get<KeyboardWedge>();
        foreach (var c in code)
        {
            wedge.Key(c);
        }

        return wedge.Enter();
    }

    private static async Task WhileLoadingAsync(PickListViewModel list)
    {
        for (var i = 0; i < 50 && list.Detail is not { IsLoading: false, Line: not null }; i++)
        {
            await Task.Delay(10);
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

    private static async Task<PickListViewModel> OpenListAsync(StubSuki.App app, bool twoPane)
    {
        var list = app.Get<PickListViewModel>();
        list.ListId = 5;
        list.IsTwoPane = twoPane;
        await list.AppearCommand.ExecuteAsync(null);
        return list;
    }
}
