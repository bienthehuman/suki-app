using System.Net;
using Warehouse.Core.Actions;
using Warehouse.Core.Products;
using Warehouse.Core.Scanning;
using Warehouse.Core.Stock;
using Warehouse.Core.Tests.Support;
using Warehouse.Core.ViewModels.Lists;
using Warehouse.Core.ViewModels.Stock;
using static Warehouse.Core.Tests.Support.SukiJson;

namespace Warehouse.Core.Tests.PickLists;

/// <summary>
/// Slice 2B.4: cycle counts (FLOWS.md › Cycle count). Scan or type each product, set what was counted, and
/// Submit count posts it with one key; Suki records the differences only (test 9 in the journey).
/// </summary>
public sealed class CycleCountTests
{
    private const string Rice = "4800000205";
    private const string Sugar = "4800000101";

    [Fact]
    public async Task A_scanned_product_joins_the_count_and_scanning_it_again_adds_one_latest_on_top()
    {
        var (app, count) = await OpenAsync();

        await count.ReceiveAsync(new Scan(Rice, ScanSource.Camera));
        await count.ReceiveAsync(new Scan(Sugar, ScanSource.Wedge));
        await count.ReceiveAsync(new Scan(Rice, ScanSource.Wedge));

        Assert.Equal([("RICE-205", 2), ("SUGAR-101", 1)], count.Lines.Select(l => (l.Product.Sku, l.Qty)));
        Assert.Equal("RICE-205 ✓ 2 counted", count.ScanMatch);
        Assert.Equal("2 products, 3 units", count.Totals);
        Assert.True(count.CanSubmit);
        Assert.Equal(["match", "match", "match"], app.Feedback.Calls);
        Assert.Empty(app.Suki.Sent); // counting is local until Submit
    }

    [Fact]
    public async Task A_SKU_or_barcode_can_be_typed_for_a_worn_label()
    {
        var (app, count) = await OpenAsync();

        count.Code = "sugar-101";
        await count.AddCommand.ExecuteAsync(null);
        count.Code = Rice;
        await count.AddCommand.ExecuteAsync(null);

        Assert.Equal(["RICE-205", "SUGAR-101"], count.Lines.Select(l => l.Product.Sku));
        Assert.Null(count.Code);
        Assert.All(await app.Get<ILocalStore>().ListScansAsync(), s => Assert.Equal(ScanSource.Manual, s.Source));
    }

    [Fact]
    public async Task A_code_Suki_has_no_product_for_adds_nothing_and_says_so()
    {
        var (app, count) = await OpenAsync();

        await count.ReceiveAsync(new Scan("4999999999", ScanSource.Camera));

        Assert.Empty(count.Lines);
        Assert.Equal("No product in Suki has that barcode. Nothing was added.", count.ScanWrong);
        Assert.Equal(["wrong"], app.Feedback.Calls);
        Assert.False(count.CanSubmit);
    }

    [Fact]
    public async Task Offline_an_unknown_code_says_it_couldnt_be_looked_up()
    {
        var (app, count) = await OpenAsync(refresh: false);
        app.Suki.ProductsOffline = true;

        await count.ReceiveAsync(new Scan(Rice, ScanSource.Camera));

        Assert.Empty(count.Lines);
        Assert.Equal("Couldn't look that barcode up: no connection. Scan it again, or type its SKU.", count.ScanWrong);
    }

    [Fact]
    public async Task T9_Submit_asks_first_then_sends_every_count_with_a_key_and_says_what_Suki_recorded()
    {
        var (app, count) = await OpenAsync(s => s.Answer(HttpStatusCode.Created, Movements((205, 2), (101, -1))));
        await count.ReceiveAsync(new Scan(Rice, ScanSource.Camera));
        await count.ReceiveAsync(new Scan(Sugar, ScanSource.Camera));
        await count.ReceiveAsync(new Scan(Rice, ScanSource.Camera));
        count.Lines.Single(l => l.Product.Sku == "SUGAR-101").Qty = 0; // an empty bin is a count too

        await count.SubmitCommand.ExecuteAsync(null);

        Assert.StartsWith("Submit the count of 2 products?", Assert.Single(app.Dialogs.Asked), StringComparison.Ordinal);
        var sent = Assert.Single(app.Suki.Sent);
        Assert.Equal((HttpMethod.Post, "/api/v1/stock-counts"), (sent.Method, sent.Path));
        Assert.Equal("""{"lines":[{"product_id":101,"qty":0},{"product_id":205,"qty":2}]}""", sent.Body);
        Assert.True(Guid.TryParse(sent.IdempotencyKey, out _));
        Assert.Equal("Counted 2 products. Suki recorded 2 differences: RICE-205 +2, SUGAR-101 −1.", count.Notice);
        Assert.Empty(count.Lines);
        Assert.Null(count.Error);
    }

    [Fact]
    public async Task A_count_that_matches_everything_records_nothing_and_says_so()
    {
        var (_, count) = await OpenAsync(s => s.Answer(HttpStatusCode.Created, Movements()));
        await count.ReceiveAsync(new Scan(Rice, ScanSource.Camera));

        await count.SubmitCommand.ExecuteAsync(null);

        Assert.Equal("Counted 1 product. Every count matched what Suki had, so nothing changed.", count.Notice);
    }

    [Fact]
    public async Task Keep_counting_on_the_sheet_sends_nothing()
    {
        var (app, count) = await OpenAsync();
        await count.ReceiveAsync(new Scan(Rice, ScanSource.Camera));
        app.Dialogs.Answer = false;

        await count.SubmitCommand.ExecuteAsync(null);

        Assert.Empty(app.Suki.Sent);
        Assert.Single(count.Lines);
    }

    [Fact]
    public async Task A_dropped_answer_offers_Retry_which_sends_the_same_key()
    {
        var (app, count) = await OpenAsync(s => s
            .Answer(HttpStatusCode.ServiceUnavailable).Answer(HttpStatusCode.ServiceUnavailable).Answer(HttpStatusCode.ServiceUnavailable)
            .Answer(HttpStatusCode.Created, Movements((205, 1))));
        await count.ReceiveAsync(new Scan(Rice, ScanSource.Camera));

        await count.SubmitCommand.ExecuteAsync(null);
        Assert.Equal("No connection. Tap Retry; it won't double-count.", count.RetryMessage);
        Assert.Single(count.Lines); // kept until Suki answers

        await count.RetryCommand.ExecuteAsync(null);

        Assert.Single(app.Suki.Sent.Select(s => s.IdempotencyKey).Distinct());
        Assert.Equal("Counted 1 product. Suki recorded 1 difference: RICE-205 +1.", count.Notice);
        Assert.Null(count.RetryMessage);
    }

    [Fact]
    public async Task A_count_below_reserved_records_nothing_and_marks_the_lines_a_manager_must_resolve()
    {
        const string errors = """{"lines":[{"product_id":205,"counted":1,"reserved":4,"orders":["SO-2026-000123"]}]}""";
        var (_, count) = await OpenAsync(s => s.Problem(409, "count-below-reserved", "A count is below reserved stock.", errors));
        await count.ReceiveAsync(new Scan(Rice, ScanSource.Camera));
        await count.ReceiveAsync(new Scan(Sugar, ScanSource.Camera));

        await count.SubmitCommand.ExecuteAsync(null);

        var rice = count.Lines.Single(l => l.Product.Sku == "RICE-205");
        Assert.Equal("4 reserved for SO-2026-000123, more than the 1 counted.", rice.Problem);
        Assert.Null(count.Lines.Single(l => l.Product.Sku == "SUGAR-101").Problem);
        Assert.Equal("Nothing was recorded: one count is below what orders have reserved. Recount it, or ask a manager to resolve it.", count.ErrorMessage);
        Assert.Null(count.RetryMessage);

        rice.Qty = 4; // recounted
        Assert.Null(rice.Problem);
    }

    [Fact]
    public async Task A_count_sent_before_the_app_was_killed_is_offered_on_My_pick_lists_and_resent_with_its_key()
    {
        var store = new InMemoryLocalStore();
        var first = Catalogue(new StubSuki()
            .Answer(HttpStatusCode.ServiceUnavailable).Answer(HttpStatusCode.ServiceUnavailable).Answer(HttpStatusCode.ServiceUnavailable)).BuildApp(store);
        await first.Get<IStockService>().CountAsync([new CountLine(205, 3)], "the count of 1 product");
        var key = first.Suki.Sent[^1].IdempotencyKey;

        var after = new StubSuki()
            .Answer(HttpStatusCode.OK, Me).Answer(HttpStatusCode.OK, Page(null))
            .Answer(HttpStatusCode.Created, Movements((205, 3)))
            .Answer(HttpStatusCode.OK, Page(null))
            .BuildApp(store);
        var lists = after.Get<MyPickListsViewModel>();
        await lists.AppearCommand.ExecuteAsync(null);
        Assert.Equal("Suki hasn't confirmed the count of 1 product. Tap Retry; it won't double-count.", lists.UnconfirmedText);

        await lists.RetryUnconfirmedCommand.ExecuteAsync(null);

        var resent = after.Suki.Sent.Single(s => s.Method == HttpMethod.Post);
        Assert.Equal((key, """{"lines":[{"product_id":205,"qty":3}]}"""), (resent.IdempotencyKey, resent.Body));
        Assert.Equal("Suki has confirmed the count of 1 product.", lists.Notice);
    }

    [Fact]
    public async Task A_new_count_replaces_an_unconfirmed_one_with_a_new_key()
    {
        var app = Catalogue(new StubSuki()
            .Answer(HttpStatusCode.ServiceUnavailable).Answer(HttpStatusCode.ServiceUnavailable).Answer(HttpStatusCode.ServiceUnavailable)
            .Answer(HttpStatusCode.Created, Movements())).BuildApp();
        var stock = app.Get<IStockService>();

        await stock.CountAsync([new CountLine(205, 3)]);
        await stock.CountAsync([new CountLine(205, 4)]);

        Assert.Equal(2, app.Suki.Sent.Select(s => s.IdempotencyKey).Distinct().Count());
        Assert.Null(await app.Get<ILocalStore>().GetPendingAsync(StockService.Scope)); // the older count is never sent later
    }

    [Fact]
    public async Task Each_count_scan_is_in_the_shift_history()
    {
        var (app, count) = await OpenAsync();

        await count.ReceiveAsync(new Scan(Rice, ScanSource.Wedge));
        await count.ReceiveAsync(new Scan("4999999999", ScanSource.Camera));

        Assert.Equal(
            [(ScanOutcome.NotFound, "Cycle count: no product in Suki has that barcode"), (ScanOutcome.Counted, "Counted RICE-205: 1 so far")],
            (await app.Get<ILocalStore>().ListScansAsync()).Select(s => (s.Outcome, s.Text)));
    }

    [Fact]
    public async Task A_wedge_scan_counts_without_tapping_anything()
    {
        var (app, count) = await OpenAsync();
        var wedge = app.Get<KeyboardWedge>();

        foreach (var c in Rice)
        {
            wedge.Key(c);
        }

        Assert.True(wedge.Enter());
        await count.Lookup;

        Assert.Equal("RICE-205", Assert.Single(count.Lines).Product.Sku);
    }

    [Fact]
    public async Task A_product_cached_without_its_id_is_asked_of_Suki_for_it()
    {
        var store = new InMemoryLocalStore();
        await store.SaveProductAsync(new Product(Rice, "RICE-205", "Rice 25 kg", "bag")); // cached by 2B.3, no id
        var app = Catalogue(new StubSuki()).BuildApp(store);
        var count = app.Get<CycleCountViewModel>();
        await count.AppearCommand.ExecuteAsync(null);

        await count.ReceiveAsync(new Scan(Rice, ScanSource.Camera));

        Assert.Equal(205, Assert.Single(count.Lines).Product.Id);
        Assert.Equal(["/api/v1/products/by-barcode/" + Rice], app.Suki.ProductRequests);
    }

    [Fact]
    public void The_same_count_is_the_same_body_whatever_order_it_was_scanned_in()
    {
        Assert.Equal(
            StockService.Body([new CountLine(205, 2), new CountLine(101, 0)]),
            StockService.Body([new CountLine(101, 0), new CountLine(205, 2)]));
        Assert.Equal([new CountLine(101, 0), new CountLine(205, 2)], StockService.ParseBody("101:0,205:2"));
        Assert.Null(StockService.ParseBody("pick|3"));
    }

    private static async Task<(StubSuki.App App, CycleCountViewModel Count)> OpenAsync(Action<StubSuki>? answers = null, bool refresh = true)
    {
        var suki = Catalogue(new StubSuki());
        answers?.Invoke(suki);
        var app = suki.BuildApp();
        if (refresh)
        {
            await app.Get<ProductCache>().RefreshAsync();
        }

        var count = app.Get<CycleCountViewModel>();
        await count.AppearCommand.ExecuteAsync(null);
        return (app, count);
    }

    private static StubSuki Catalogue(StubSuki suki)
    {
        suki.Catalogue.Add((Rice, "RICE-205", "Rice 25 kg"));
        suki.Catalogue.Add((Sugar, "SUGAR-101", "Sugar 1 kg"));
        return suki;
    }

    private static string Movements(params (int ProductId, int Qty)[] movements) =>
        "{\"data\":[" + string.Join(",", movements.Select((m, i) =>
            $$"""{"id":{{i + 1}},"product_id":{{m.ProductId}},"warehouse_id":1,"qty":{{m.Qty}},"type":"count","reason":null,"reference_type":null,"reference_id":null,"reverses_movement_id":null,"created_by":7,"created_at":"2026-12-17T08:00:00Z"}""")) + "]}";
}
