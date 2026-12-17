using System.Net;
using Warehouse.Core.Scanning;
using Warehouse.Core.Tests.Support;
using Warehouse.Core.ViewModels.Picking;
using static Warehouse.Core.Tests.Support.SukiJson;

namespace Warehouse.Core.Tests.PickLists;

/// <summary>
/// Slice 1.3: scanning with the camera on the pick list and pick line screens, the feedback a worker
/// can't miss, and what happens without the camera. Test 3 is the first test here.
/// </summary>
public sealed class ScanTests
{
    [Fact]
    public async Task T3_a_wrong_barcode_from_the_camera_gives_red_feedback_and_makes_no_API_call()
    {
        var app = new StubSuki().Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes"))).BuildApp();
        app.Suki.Catalogue.Add(("4900000002", "RICE-205", "Rice 25 kg"));
        var line = await OpenLineAsync(app);
        var flashes = Flashes(line);
        var sent = app.Suki.Sent.Count;
        app.Scanner.Results.Enqueue(ScanResult.Read("4900000002"));

        await line.ScanCommand.ExecuteAsync(null);
        await line.Naming;
        await line.ConfirmPickCommand.ExecuteAsync(null);

        Assert.Equal([ScanFlash.Wrong], flashes);
        Assert.Equal(["wrong"], app.Feedback.Calls);
        Assert.Equal("Wrong item: that is RICE-205, not SKU-1.", line.ScanWrong);
        Assert.False(line.CanConfirm);
        Assert.Equal(sent, app.Suki.Sent.Count);
    }

    [Fact]
    public async Task A_matching_scan_flashes_green_beeps_and_is_ready_to_confirm_with_what_is_left()
    {
        var app = new StubSuki()
            .Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes", qty: 6, picked: 2, orderStatus: "picking")))
            .Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes", qty: 6, picked: 6, orderStatus: "picking")))
            .BuildApp();
        var line = await OpenLineAsync(app);
        var flashes = Flashes(line);
        app.Scanner.Results.Enqueue(ScanResult.Read("4900000001"));

        await line.ScanCommand.ExecuteAsync(null);

        Assert.Equal([ScanFlash.Match], flashes);
        Assert.Equal(["match"], app.Feedback.Calls);
        Assert.Equal("SKU-1 ✓", line.ScanMatch);
        Assert.Equal(4, line.Quantity);

        await line.ConfirmPickCommand.ExecuteAsync(null);
        Assert.Equal("""{"barcode":"4900000001","qty":4,"source":"camera"}""", app.Suki.Sent[^1].Body);
    }

    [Fact]
    public async Task A_typed_barcode_gets_the_same_feedback_as_a_scanned_one()
    {
        var app = new StubSuki().Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes"))).BuildApp();
        var line = await OpenLineAsync(app);
        var flashes = Flashes(line);

        line.Barcode = "123";
        line.CheckBarcodeCommand.Execute(null);
        line.Barcode = "4900000001";
        line.CheckBarcodeCommand.Execute(null);

        Assert.Equal([ScanFlash.Wrong, ScanFlash.Match], flashes);
        Assert.Equal(["wrong", "match"], app.Feedback.Calls);
    }

    [Fact]
    public async Task Camera_permission_denied_explains_offers_settings_and_typing_still_works()
    {
        var app = new StubSuki().Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes"))).BuildApp();
        var line = await OpenLineAsync(app);
        app.Scanner.Results.Enqueue(new ScanResult(ScanStatus.PermissionDenied));

        await line.ScanCommand.ExecuteAsync(null);

        Assert.Equal("Suki Warehouse needs the camera to scan barcodes. Allow it in Settings, or type the barcode below.", line.CameraProblem);
        Assert.Equal("Open settings", line.CameraActionText);
        line.OpenCameraSettingsCommand.Execute(null);
        Assert.Equal(1, app.Scanner.SettingsOpened);

        line.Barcode = "4900000001";
        line.CheckBarcodeCommand.Execute(null);
        Assert.True(line.CanConfirm);
    }

    [Fact]
    public async Task Closing_the_scanner_changes_nothing()
    {
        var app = new StubSuki().Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes"))).BuildApp();
        var line = await OpenLineAsync(app);

        await line.ScanCommand.ExecuteAsync(null); // the queue is empty: cancelled

        Assert.Null(line.ScanMessage);
        Assert.Null(line.CameraProblem);
        Assert.Empty(app.Feedback.Calls);
    }

    [Fact]
    public async Task Without_a_camera_there_is_no_scan_button_and_the_barcode_is_typed()
    {
        var app = new StubSuki().Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes"))).BuildApp();
        app.Scanner.IsAvailable = false;
        var line = await OpenLineAsync(app);

        Assert.False(line.CanScan);
        await line.ScanCommand.ExecuteAsync(null);
        Assert.Empty(app.Feedback.Calls);
    }

    [Fact]
    public async Task A_scan_on_the_list_opens_the_line_with_that_barcode_ready_to_confirm()
    {
        var app = new StubSuki().Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes", lines: 3))).BuildApp();
        var list = await OpenListAsync(app);
        app.Scanner.Results.Enqueue(ScanResult.Read("4900000002"));

        await list.ScanCommand.ExecuteAsync(null);

        Assert.Equal(["line?id=5&line=52&code=4900000002&source=Camera"], app.Navigator.Routes);
        Assert.Equal(["match"], app.Feedback.Calls);

        // The line screen, opened by that route: matched already, without a second beep.
        var line = app.Get<PickLineViewModel>();
        line.ListId = 5;
        line.LineId = 52;
        line.Scanned = new Scan("4900000002", ScanSource.Camera);
        await line.AppearCommand.ExecuteAsync(null);

        Assert.True(line.CanConfirm);
        Assert.Equal(3, line.Quantity);
        Assert.Equal(["match"], app.Feedback.Calls);
    }

    [Fact]
    public async Task A_scan_on_the_list_that_no_line_has_says_so_and_opens_nothing()
    {
        var app = new StubSuki().Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes"))).BuildApp();
        var list = await OpenListAsync(app);
        var flashes = new List<ScanFlash>();
        list.Flashed += (_, f) => flashes.Add(f);
        var sent = app.Suki.Sent.Count;
        app.Scanner.Results.Enqueue(ScanResult.Read("4999999999"));

        await list.ScanCommand.ExecuteAsync(null);
        await list.Naming;

        Assert.Equal("Wrong item: no product in Suki has that barcode.", list.ScanMessage);
        Assert.Equal([ScanFlash.Wrong], flashes);
        Assert.Empty(app.Navigator.Routes);
        Assert.Equal(sent, app.Suki.Sent.Count);
    }

    [Fact]
    public async Task A_scan_on_the_list_of_a_line_already_picked_says_so()
    {
        var app = new StubSuki().Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes", picked: 3, orderStatus: "picking"))).BuildApp();
        var list = await OpenListAsync(app);
        app.Scanner.Results.Enqueue(ScanResult.Read("4900000001"));

        await list.ScanCommand.ExecuteAsync(null);

        Assert.Equal("SKU-1 is already picked.", list.ScanMessage);
        Assert.Equal(["wrong"], app.Feedback.Calls);
        Assert.Empty(app.Navigator.Routes);
    }

    private static List<ScanFlash> Flashes(PickLineViewModel line)
    {
        var flashes = new List<ScanFlash>();
        line.Flashed += (_, f) => flashes.Add(f);
        return flashes;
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
