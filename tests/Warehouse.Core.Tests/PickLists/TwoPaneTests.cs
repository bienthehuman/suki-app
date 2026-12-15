using System.Net;
using Warehouse.Core.Navigation;
using Warehouse.Core.Scanning;
using Warehouse.Core.Tests.Support;
using Warehouse.Core.ViewModels.Picking;
using static Warehouse.Core.Tests.Support.SukiJson;

namespace Warehouse.Core.Tests.PickLists;

/// <summary>
/// Slice 2B.1: the Windows packing station's two panes (ADR 0002, DESIGN_SYSTEM.md › Size and touch). From
/// 900 wide the line opens beside the list, in the same PickLineViewModel the phone's line screen uses.
/// </summary>
public sealed class TwoPaneTests
{
    private const string Line1 = "4900000001";

    [Fact]
    public async Task With_two_panes_a_line_opens_beside_the_list_without_leaving_it()
    {
        var app = new StubSuki().Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes"))).BuildApp();
        var list = await OpenListAsync(app, twoPane: true);
        Assert.True(list.ShowDetailHint);
        var routes = app.Navigator.Routes.Count;

        await list.Lines[1].OpenCommand.ExecuteAsync(null);

        Assert.Equal(routes, app.Navigator.Routes.Count); // no navigation
        Assert.Equal(52, list.Detail!.LineId);
        Assert.Equal("SKU-2", list.Detail.Line!.Sku);
        Assert.Equal([false, true], list.Lines.Select(l => l.IsSelected));
        Assert.False(list.ShowDetailHint);
        Assert.Equal(new Place(5, 52), app.Get<Workplace>().Current);
    }

    [Fact]
    public async Task With_one_pane_a_line_opens_on_its_own_screen_as_before()
    {
        var app = new StubSuki().Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes"))).BuildApp();
        var list = await OpenListAsync(app, twoPane: false);

        await list.Lines[0].OpenCommand.ExecuteAsync(null);

        Assert.Equal(Routes.PickLine(5, 51), app.Navigator.Routes[^1]);
        Assert.Null(list.Detail);
        Assert.False(list.ShowDetailHint);
    }

    [Fact]
    public async Task A_pick_in_the_detail_pane_updates_the_list_beside_it()
    {
        var app = new StubSuki()
            .Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes")))
            .Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes")))
            .Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes", picked: 3, orderStatus: "picking")))
            .BuildApp();
        var list = await OpenListAsync(app, twoPane: true);
        await list.Lines[0].OpenCommand.ExecuteAsync(null);
        var detail = list.Detail!;
        detail.Barcode = Line1;
        detail.CheckBarcodeCommand.Execute(null);

        await detail.ConfirmPickCommand.ExecuteAsync(null);

        Assert.Equal("Picked 3 of 3", detail.Notice);
        Assert.True(list.Lines[0].Line.IsDone);
        Assert.True(list.Lines[0].IsSelected);
        Assert.Equal("1 of 2 lines picked", list.Progress);
    }

    [Fact]
    public async Task Next_line_opens_in_the_pane_and_the_last_one_closes_it()
    {
        var app = new StubSuki()
            .Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes", lines: 2, picked: 3, orderStatus: "picking")))
            .BuildApp();
        var list = await OpenListAsync(app, twoPane: true);
        await list.Lines[0].OpenCommand.ExecuteAsync(null);
        var routes = app.Navigator.Routes.Count;
        Assert.Equal("Next line", list.Detail!.NextText);

        await list.Detail.NextCommand.ExecuteAsync(null);

        Assert.Equal(52, list.Detail!.LineId);
        Assert.Equal(routes, app.Navigator.Routes.Count);

        var done = new StubSuki()
            .Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes", lines: 1, picked: 3, orderStatus: "picking")))
            .BuildApp();
        var last = await OpenListAsync(done, twoPane: true);
        await last.Lines[0].OpenCommand.ExecuteAsync(null);
        Assert.Equal("Back to the list", last.Detail!.NextText);

        await last.Detail.NextCommand.ExecuteAsync(null);

        Assert.Null(last.Detail);
        Assert.True(last.ShowDetailHint);
        Assert.DoesNotContain(Routes.Back, done.Navigator.Routes);
    }

    [Fact]
    public async Task A_scan_on_the_list_opens_the_matched_line_in_the_pane_ready_to_confirm()
    {
        var app = new StubSuki().Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes"))).BuildApp();
        app.Scanner.Results.Enqueue(ScanResult.Read("4900000002"));
        var list = await OpenListAsync(app, twoPane: true);

        await list.ScanCommand.ExecuteAsync(null);

        Assert.Equal(52, list.Detail!.LineId);
        Assert.True(list.Detail.CanConfirm);
        Assert.Equal("SKU-2 ✓", list.Detail.ScanMatch);
    }

    [Fact]
    public async Task Narrowing_to_one_pane_or_leaving_closes_the_detail()
    {
        var app = new StubSuki().Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes"))).BuildApp();
        var list = await OpenListAsync(app, twoPane: true);
        await list.Lines[0].OpenCommand.ExecuteAsync(null);

        list.IsTwoPane = false;

        Assert.Null(list.Detail);
        Assert.All(list.Lines, l => Assert.False(l.IsSelected));

        list.IsTwoPane = true;
        await list.Lines[0].OpenCommand.ExecuteAsync(null);
        list.DisappearCommand.Execute(null);

        Assert.Null(list.Detail);
        Assert.False(app.Screen.IsOn); // the pane let go of keep-awake too
    }

    [Fact]
    public async Task A_cancel_found_by_the_detail_pane_shows_on_the_whole_screen()
    {
        var app = new StubSuki()
            .Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes", orderStatus: "picking")))
            .Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes", orderStatus: "picking")))
            .Problem(409, "invalid-transition", "The order is cancelled, so its pick list can't change.")
            .Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes", orderStatus: "cancelled", status: "voided")))
            .BuildApp();
        var list = await OpenListAsync(app, twoPane: true);
        await list.Lines[0].OpenCommand.ExecuteAsync(null);
        list.Detail!.Barcode = Line1;
        list.Detail.CheckBarcodeCommand.Execute(null);

        await list.Detail.ConfirmPickCommand.ExecuteAsync(null);

        Assert.Equal(PickingText.Cancelled, list.Gone);
        Assert.Null(list.Detail);
        Assert.False(list.ShowDetailHint);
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
