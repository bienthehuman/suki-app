using System.Net;
using Warehouse.Core.Navigation;
using Warehouse.Core.Tests.Support;
using Warehouse.Core.ViewModels.Picking;
using static Warehouse.Core.Tests.Support.SukiJson;

namespace Warehouse.Core.Tests.PickLists;

/// <summary>
/// Slice 1.2: the pick line screen. The barcode is checked before anything is sent, Confirm pick goes
/// through IdempotentAction, and the line shows what Suki answers, never a guess.
/// </summary>
public sealed class PickLineTests
{
    private const string Line1 = "4900000001";

    [Fact]
    public async Task The_line_shows_its_SKU_and_the_quantity_left()
    {
        var app = new StubSuki().Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes", qty: 6, picked: 2, orderStatus: "picking"))).BuildApp();

        var line = await OpenAsync(app);

        Assert.Equal("SKU-1", line.Line!.Sku);
        Assert.Equal(4, line.Line.Left);
        Assert.Equal("pc left to pick, of 6 (2 picked)", line.LeftCaption);
        Assert.True(line.ShowPickForm);
        Assert.False(line.CanConfirm); // the barcode comes first
        Assert.True(line.CanUnpick);
    }

    [Fact]
    public async Task A_wrong_barcode_says_so_and_sends_nothing()
    {
        var app = new StubSuki().Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes"))).BuildApp();
        app.Suki.ProductsOffline = true; // so the item can't be named: the plain message stays
        var line = await OpenAsync(app);
        var sent = app.Suki.Sent.Count;

        line.Barcode = "4900000002";
        line.CheckBarcodeCommand.Execute(null);
        await line.Naming;
        await line.ConfirmPickCommand.ExecuteAsync(null);

        Assert.Equal("Wrong item: that barcode isn't SKU-1.", line.ScanWrong);
        Assert.Null(line.ScanMatch);
        Assert.False(line.CanConfirm);
        Assert.Equal(sent, app.Suki.Sent.Count);
    }

    [Fact]
    public async Task A_matching_barcode_sets_the_quantity_to_what_is_left()
    {
        var app = new StubSuki().Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes", qty: 6, picked: 2, orderStatus: "picking"))).BuildApp();
        var line = await OpenAsync(app);
        line.Quantity = 1;

        line.Barcode = " 4900000001 "; // what a wedge or a careless thumb sends
        line.CheckBarcodeCommand.Execute(null);

        Assert.Equal("SKU-1 ✓", line.ScanMatch);
        Assert.Equal(4, line.Quantity);
        Assert.True(line.CanConfirm);
    }

    [Fact]
    public async Task The_stepper_stays_between_one_and_what_is_left_even_when_typed()
    {
        var app = new StubSuki().Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes", qty: 3))).BuildApp();
        var line = await OpenAsync(app);

        line.IncreaseCommand.Execute(null);
        Assert.Equal(3, line.Quantity);
        Assert.False(line.CanIncrease);

        line.Quantity = 50;
        Assert.Equal(3, line.Quantity);

        line.Quantity = 1;
        line.DecreaseCommand.Execute(null);
        Assert.Equal(1, line.Quantity);
        Assert.False(line.CanDecrease);
    }

    [Fact]
    public async Task Confirm_pick_sends_the_barcode_and_quantity_with_a_key_and_shows_Suki_s_answer()
    {
        var app = new StubSuki()
            .Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes", qty: 3)))
            .Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes", qty: 3, picked: 3, orderStatus: "picking")))
            .BuildApp();
        var line = await OpenAsync(app);
        Check(line, Line1);

        await line.ConfirmPickCommand.ExecuteAsync(null);

        var pick = app.Suki.Sent[^1];
        Assert.Equal(HttpMethod.Post, pick.Method);
        Assert.Equal("/api/v1/pick-lists/5/lines/51/pick", pick.Path);
        Assert.Equal("""{"barcode":"4900000001","qty":3,"source":"manual"}""", pick.Body);
        Assert.True(Guid.TryParse(pick.IdempotencyKey, out _));

        Assert.Equal("Picked 3 of 3", line.Notice);
        Assert.True(line.ShowDone);
        Assert.False(line.ShowPickForm);
        Assert.Equal("✓ Picked 3 of 3", line.DoneText);
        Assert.Null(line.Barcode);
        Assert.Null(line.Error);
    }

    [Fact]
    public async Task While_sending_the_button_says_so_and_cannot_be_pressed_again()
    {
        var release = new TaskCompletionSource();
        var app = new StubSuki()
            .Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes")))
            .Answer(() =>
            {
                release.Task.Wait(TimeSpan.FromSeconds(5));
                return Ok(One(List(5, "SO-5", 7, "Wes", picked: 3, orderStatus: "picking")));
            })
            .BuildApp();
        var line = await OpenAsync(app);
        Check(line, Line1);

        var sending = Task.Run(() => line.ConfirmPickCommand.ExecuteAsync(null));
        await WaitUntil(() => line.IsSending);

        Assert.Equal("Sending…", line.ConfirmText);
        Assert.False(line.CanConfirm);
        Assert.False(line.CanUnpick);

        release.SetResult();
        await sending;
        Assert.Equal("Confirm pick", line.ConfirmText);
    }

    [Fact]
    public async Task A_dropped_answer_offers_Retry_which_sends_the_same_key()
    {
        var app = new StubSuki()
            .Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes")))
            .Answer(HttpStatusCode.ServiceUnavailable)
            .Answer(HttpStatusCode.ServiceUnavailable)
            .Answer(HttpStatusCode.ServiceUnavailable)
            .Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes", picked: 3, orderStatus: "picking")))
            .BuildApp();
        var line = await OpenAsync(app);
        Check(line, Line1);

        await line.ConfirmPickCommand.ExecuteAsync(null);

        Assert.Equal("No connection. Tap Retry; it won't double-count.", line.Error);
        Assert.Equal("Retry", line.RetryText);
        Assert.Equal(0, line.Line!.QtyPicked); // nothing shown as picked until Suki says so

        await line.RetryCommand.ExecuteAsync(null);

        var picks = app.Suki.Sent.Where(s => s.Path.EndsWith("/pick", StringComparison.Ordinal)).ToList();
        Assert.Equal(4, picks.Count); // three attempts by the pipeline, then the Retry
        Assert.Single(picks.Select(p => p.IdempotencyKey).Distinct());
        Assert.Equal("Picked 3 of 3", line.Notice);
        Assert.Null(line.Error);
        Assert.Null(line.RetryText);
    }

    [Fact]
    public async Task A_changed_quantity_after_a_dropped_answer_is_a_new_action_with_a_new_key()
    {
        var app = new StubSuki()
            .Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes")))
            .Answer(HttpStatusCode.ServiceUnavailable)
            .Answer(HttpStatusCode.ServiceUnavailable)
            .Answer(HttpStatusCode.ServiceUnavailable)
            .Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes", picked: 2, orderStatus: "picking")))
            .BuildApp();
        var line = await OpenAsync(app);
        Check(line, Line1);
        await line.ConfirmPickCommand.ExecuteAsync(null);

        line.Quantity = 2; // the shelf was short
        await line.ConfirmPickCommand.ExecuteAsync(null);

        var picks = app.Suki.Sent.Where(s => s.Path.EndsWith("/pick", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, picks.Select(p => p.IdempotencyKey).Distinct().Count());
        Assert.Equal("""{"barcode":"4900000001","qty":2,"source":"manual"}""", picks[^1].Body);
    }

    [Fact]
    public async Task Suki_rejecting_the_barcode_shows_its_detail_and_fetches_the_list_again()
    {
        var app = new StubSuki()
            .Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes")))
            .Problem(422, "barcode-mismatch", "That is not SKU-1.")
            .Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes")))
            .BuildApp();
        var line = await OpenAsync(app);
        Check(line, Line1);

        await line.ConfirmPickCommand.ExecuteAsync(null);

        Assert.Equal("That is not SKU-1.", line.Error);
        Assert.Null(line.RetryText);
        Assert.False(line.CanConfirm);
        Assert.Equal(HttpMethod.Get, app.Suki.Sent[^1].Method);
    }

    [Fact]
    public async Task Picking_more_than_is_left_shows_Suki_s_message_for_the_quantity()
    {
        var app = new StubSuki()
            .Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes")))
            .Problem(422, "validation", "The given data was invalid.", """{"qty":["Pick between 1 and 1."]}""")
            .Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes", picked: 2, orderStatus: "picking")))
            .BuildApp();
        var line = await OpenAsync(app);
        Check(line, Line1);

        await line.ConfirmPickCommand.ExecuteAsync(null);

        Assert.Equal("Pick between 1 and 1.", line.Error);
        Assert.Equal(1, line.Line!.Left); // someone else picked meanwhile: the refetch shows it
        Assert.Equal(1, line.Quantity);
    }

    [Fact]
    public async Task A_cancelled_order_shows_Suki_s_reason()
    {
        var app = new StubSuki()
            .Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes")))
            .Problem(409, "invalid-transition", "The order is cancelled, so its pick list can't change.")
            .Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes")))
            .BuildApp();
        var line = await OpenAsync(app);
        Check(line, Line1);

        await line.ConfirmPickCommand.ExecuteAsync(null);

        Assert.Equal("The order is cancelled, so its pick list can't change.", line.Error);
        Assert.Single(app.Suki.Sent, s => s.Method == HttpMethod.Post); // a definite no isn't retried
    }

    [Fact]
    public async Task A_list_reassigned_mid_pick_says_so_and_offers_the_way_back()
    {
        var app = new StubSuki()
            .Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes")))
            .Problem(403, "forbidden", "This action is unauthorized.")
            .BuildApp();
        var line = await OpenAsync(app);
        Check(line, Line1);

        await line.ConfirmPickCommand.ExecuteAsync(null);

        Assert.Equal("This list was reassigned or cancelled.", line.Gone);
        Assert.False(line.ShowPickForm);
        await line.BackToListsCommand.ExecuteAsync(null);
        Assert.Equal([Routes.Lists], app.Navigator.Routes);
    }

    [Fact]
    public async Task Unpick_asks_first_naming_the_line_and_declining_sends_nothing()
    {
        var app = new StubSuki().Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes", qty: 6, picked: 4, orderStatus: "picking"))).BuildApp();
        var line = await OpenAsync(app);
        app.Dialogs.Answer = false;

        await line.UnpickCommand.ExecuteAsync(null);

        Assert.Equal(["Unpick SKU-1? The 4 pc recorded for Item 1 go back to the shelf. The line goes back to 0 of 6."], app.Dialogs.Asked);
        Assert.DoesNotContain(app.Suki.Sent, s => s.Method == HttpMethod.Post);
    }

    [Fact]
    public async Task Unpick_puts_the_line_back_to_nothing_picked_with_its_own_key()
    {
        var app = new StubSuki()
            .Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes", qty: 6, picked: 6, orderStatus: "picking")))
            .Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes", qty: 6, orderStatus: "picking")))
            .BuildApp();
        var line = await OpenAsync(app);
        Assert.True(line.ShowDone);

        await line.UnpickCommand.ExecuteAsync(null);

        var unpick = app.Suki.Sent[^1];
        Assert.Equal("/api/v1/pick-lists/5/lines/51/unpick", unpick.Path);
        Assert.True(Guid.TryParse(unpick.IdempotencyKey, out _));
        Assert.Equal("SKU-1 unpicked: 0 of 6.", line.Notice);
        Assert.Equal(0, line.Line!.QtyPicked);
        Assert.True(line.ShowPickForm);
        Assert.False(line.CanUnpick);
    }

    [Fact]
    public async Task A_done_line_leads_to_the_next_line_still_to_pick_then_back_to_the_list()
    {
        var app = new StubSuki()
            .Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes", lines: 3, picked: 3, orderStatus: "picking")))
            .BuildApp();
        var line = await OpenAsync(app);

        Assert.Equal("Next line", line.NextText);
        await line.NextCommand.ExecuteAsync(null);
        Assert.Equal(["../line?id=5&line=52"], app.Navigator.Routes);

        var last = new StubSuki().Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes", lines: 1, picked: 3, orderStatus: "picking"))).BuildApp();
        var only = await OpenAsync(last);
        Assert.Equal("Back to the list", only.NextText);
        await only.NextCommand.ExecuteAsync(null);
        Assert.Equal([Routes.Back], last.Navigator.Routes);
    }

    [Fact]
    public async Task No_connection_when_opening_the_line_offers_Retry_to_load_it()
    {
        var app = new StubSuki()
            .Answer(HttpStatusCode.ServiceUnavailable)
            .Answer(HttpStatusCode.ServiceUnavailable)
            .Answer(HttpStatusCode.ServiceUnavailable)
            .Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes")))
            .BuildApp();
        var line = await OpenAsync(app);
        Assert.Equal("No connection. Tap Retry to load the line again.", line.Error);
        Assert.Null(line.Line);

        await line.RetryCommand.ExecuteAsync(null);

        Assert.Null(line.Error);
        Assert.Equal("SKU-1", line.Line!.Sku);
    }

    private static async Task<PickLineViewModel> OpenAsync(StubSuki.App app, int listId = 5, int lineId = 51)
    {
        var line = app.Get<PickLineViewModel>();
        line.ListId = listId;
        line.LineId = lineId;
        await line.AppearCommand.ExecuteAsync(null);
        return line;
    }

    private static void Check(PickLineViewModel line, string barcode)
    {
        line.Barcode = barcode;
        line.CheckBarcodeCommand.Execute(null);
        Assert.True(line.CanConfirm);
    }

    private static HttpResponseMessage Ok(string json) =>
        new(HttpStatusCode.OK) { Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json") };

    private static async Task WaitUntil(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++)
        {
            await Task.Delay(10);
        }

        Assert.True(condition());
    }
}
