using System.Net;
using Warehouse.Core.Actions;
using Warehouse.Core.Api;
using Warehouse.Core.Products;
using Warehouse.Core.Scanning;
using Warehouse.Core.Tests.Support;
using Warehouse.Core.ViewModels.Auth;
using Warehouse.Core.ViewModels.Lists;
using Warehouse.Core.ViewModels.Picking;
using Warehouse.Core.ViewModels.Scanning;
using Warehouse.Core.ViewModels.Settings;
using static Warehouse.Core.Tests.Support.SukiJson;

namespace Warehouse.Core.Tests.PickLists;

/// <summary>
/// Slice 2B.3: the product cache, which names a wrong item ("that is RICE-205"), and the shift's scan history
/// (ARCHITECTURE.md › Local storage).
/// </summary>
[Collection(SqliteFiles.Collection)]
public sealed class ProductCacheTests : IDisposable
{
    private const string Line1 = "4900000001";
    private const string Rice = "4800000205";
    private const string Issued = """{"token":"1|abc","expires_at":"2026-12-14T16:00:00Z"}""";

    private readonly string _path = Path.Combine(Path.GetTempPath(), $"warehouse-{Guid.NewGuid():N}.db3");

    public void Dispose()
    {
        SQLite.SQLiteAsyncConnection.ResetPool();
        File.Delete(_path);
    }

    [Fact]
    public async Task My_pick_lists_fetches_every_product_once_per_launch_page_by_page()
    {
        var app = ListsApp();
        AddCatalogue(app.Suki, 5);
        var cache = app.Get<ProductCache>();

        Assert.True(await cache.RefreshIfStaleAsync());
        Assert.True(await cache.RefreshIfStaleAsync()); // once: no more requests

        Assert.Equal(["/api/v1/products?limit=100", "/api/v1/products?cursor=2&limit=100", "/api/v1/products?cursor=4&limit=100"], app.Suki.ProductRequests);
        Assert.Equal(5, (await app.Get<ILocalStore>().ListProductsAsync()).Count);
        Assert.Equal("SKU-205", cache.Find(" 4800000205 ")!.Sku);
    }

    [Fact]
    public async Task The_lists_screen_starts_the_refresh_and_a_sign_in_makes_it_fetch_again()
    {
        var app = ListsApp();
        AddCatalogue(app.Suki, 1);
        var lists = app.Get<MyPickListsViewModel>();

        await lists.AppearCommand.ExecuteAsync(null);
        await WaitForAsync(() => app.Get<ProductCache>().Find(Rice) is not null);
        var first = app.Suki.ProductRequests.Count;

        app.Get<ProductCache>().MarkStale(); // what a sign-in does
        await app.Get<ProductCache>().RefreshIfStaleAsync();

        Assert.Equal(1, first);
        Assert.Equal(2, app.Suki.ProductRequests.Count);
    }

    [Fact]
    public async Task A_refresh_that_fails_keeps_the_products_it_had()
    {
        var app = ListsApp();
        AddCatalogue(app.Suki, 3);
        var cache = app.Get<ProductCache>();
        await cache.RefreshAsync();

        app.Suki.ProductsOffline = true;

        Assert.False(await cache.RefreshAsync());
        Assert.NotNull(cache.Find(Rice));
        Assert.Equal(3, (await app.Get<ILocalStore>().ListProductsAsync()).Count);
    }

    [Fact]
    public async Task T3_a_cached_wrong_item_is_named_at_once_with_no_request()
    {
        var app = LineApp();
        app.Suki.Catalogue.Add((Rice, "RICE-205", "Rice 25 kg"));
        await app.Get<ProductCache>().RefreshAsync();
        var line = await OpenLineAsync(app);
        var before = app.Suki.ProductRequests.Count;
        var sent = app.Suki.Sent.Count;

        line.Receive(new Scan(Rice, ScanSource.Camera));

        Assert.Equal("Wrong item: that is RICE-205, not SKU-1.", line.ScanWrong); // before any await
        await line.Naming;
        Assert.Equal(before, app.Suki.ProductRequests.Count);
        Assert.Equal(sent, app.Suki.Sent.Count);
    }

    [Fact]
    public async Task A_code_the_cache_lacks_is_asked_of_Suki_once_then_cached()
    {
        var app = LineApp();
        app.Suki.Catalogue.Add((Rice, "RICE-205", "Rice 25 kg"));
        var line = await OpenLineAsync(app);

        line.Receive(new Scan(Rice.ToLowerInvariant(), ScanSource.Wedge));
        await line.Naming;
        Assert.Equal("Wrong item: that is RICE-205, not SKU-1.", line.ScanWrong);

        line.Receive(new Scan(Rice, ScanSource.Wedge));
        await line.Naming;

        Assert.Equal(["/api/v1/products/by-barcode/" + Rice], app.Suki.ProductRequests);
        Assert.Equal("Rice 25 kg", (await app.Get<ILocalStore>().ListProductsAsync()).Single().Name);
    }

    [Fact]
    public async Task On_the_list_a_wrong_item_is_named_too()
    {
        var app = LineApp();
        app.Suki.Catalogue.Add((Rice, "RICE-205", "Rice 25 kg"));
        var list = await OpenListAsync(app);

        await list.ReceiveAsync(new Scan(Rice, ScanSource.Camera));
        await list.Naming;

        Assert.Equal("Wrong item: RICE-205 isn't on this list.", list.ScanMessage);
    }

    [Fact]
    public async Task Each_scan_is_in_the_history_with_its_source_and_what_came_of_it_newest_first()
    {
        var app = new StubSuki().Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes", picked: 3, orderStatus: "picking"))).BuildApp();
        app.Suki.Catalogue.Add((Rice, "RICE-205", "Rice 25 kg"));
        var list = await OpenListAsync(app);
        var line = app.Get<PickLineViewModel>();
        line.ListId = 5;
        line.LineId = 52;
        await line.AppearCommand.ExecuteAsync(null);

        await list.ReceiveAsync(new Scan(Line1, ScanSource.Camera)); // line 1 is already picked
        await list.ReceiveAsync(new Scan("4999999999", ScanSource.Wedge));
        await list.Naming;
        line.Receive(new Scan(Rice, ScanSource.Manual));
        await line.Naming;
        line.Receive(new Scan("4900000002", ScanSource.Wedge));

        var history = app.Get<ScanHistoryViewModel>();
        await history.AppearCommand.ExecuteAsync(null);

        Assert.Equal(
            [
                (ScanOutcome.Matched, ScanSource.Wedge, "SKU-2 for SO-5"),
                (ScanOutcome.WrongItem, ScanSource.Manual, "Wrong item for SKU-2 on SO-5: RICE-205, Rice 25 kg"),
                (ScanOutcome.NotOnList, ScanSource.Wedge, "Not on SO-5: no product in Suki has that barcode"),
                (ScanOutcome.AlreadyPicked, ScanSource.Camera, "SKU-1 on SO-5 was already picked"),
            ],
            history.Scans.Select(s => (s.Scan.Outcome, s.Scan.Source!.Value, s.Text)));
        Assert.Equal("4900000002 · scanner", history.Scans[0].Detail);
        Assert.Equal("4 scans this shift, 2 wrong items.", history.Summary);
        Assert.False(history.IsEmpty);
    }

    [Fact]
    public async Task An_empty_history_says_so()
    {
        var history = new StubSuki().BuildApp().Get<ScanHistoryViewModel>();

        await history.AppearCommand.ExecuteAsync(null);

        Assert.True(history.IsEmpty);
        Assert.Null(history.Summary);
    }

    [Fact]
    public async Task Signing_out_wipes_the_scan_history_but_keeps_the_products()
    {
        var app = new StubSuki().Answer(HttpStatusCode.NoContent).BuildApp();
        app.Suki.Tokens.Token = "1|abc";
        var store = app.Get<ILocalStore>();
        await store.SaveProductAsync(new Product(Rice, "RICE-205", "Rice 25 kg", "bag"));
        await store.AddScanAsync(new ScanRecord(DateTimeOffset.UtcNow, Rice, ScanSource.Camera, ScanOutcome.Matched, "RICE-205 for SO-5"));

        await app.Get<SettingsViewModel>().SignOutCommand.ExecuteAsync(null);

        Assert.Empty(await store.ListScansAsync());
        Assert.Single(await store.ListProductsAsync());
    }

    [Theory]
    [InlineData("warehouse@suki.test", 1)]
    [InlineData("other@suki.test", 0)]
    public async Task Only_another_account_signing_in_wipes_the_history(string email, int left)
    {
        var app = new StubSuki().Answer(HttpStatusCode.Created, Issued).BuildApp();
        app.Settings.LastEmail = "warehouse@suki.test";
        await app.Get<ILocalStore>().AddScanAsync(new ScanRecord(DateTimeOffset.UtcNow, Rice, ScanSource.Camera, ScanOutcome.Matched, "RICE-205 for SO-5"));
        var login = app.Get<LoginViewModel>();
        login.Load();
        login.Email = email;
        login.Password = "password";

        await login.LoginCommand.ExecuteAsync(null);

        Assert.Null(login.Error);
        Assert.Equal(left, (await app.Get<ILocalStore>().ListScansAsync()).Count);
    }

    [Fact]
    public async Task W23_an_action_dropped_unconfirmed_is_noted_in_the_history()
    {
        var store = new InMemoryLocalStore();
        var time = new ManualTime(new DateTimeOffset(2026, 12, 15, 6, 0, 0, TimeSpan.Zero));
        var history = new ScanHistory(store, new ProductCache(() => null!, store), time);
        var actions = new IdempotentAction(store, time, history);
        await actions.RunAsync<int>("claim:5", "", "your claim on SO-5", (_, _) => throw new ApiProblemException(new ApiProblem(null, null, null, null, null, null), ErrorClass.Transient));

        time.Now = time.Now.AddHours(13);
        Assert.Empty(await actions.UnconfirmedAsync());

        var note = Assert.Single(await store.ListScansAsync());
        Assert.Equal(ScanOutcome.Dropped, note.Outcome);
        Assert.Equal("Suki never confirmed your claim on SO-5. It was dropped after 12 hours; check the list in the web app.", note.Text);
    }

    [Fact]
    public async Task The_products_and_the_scan_log_are_kept_on_disk()
    {
        var at = new DateTimeOffset(2026, 12, 17, 8, 30, 0, TimeSpan.Zero);
        await using (var store = new SqliteLocalStore(_path))
        {
            await store.ReplaceProductsAsync([new Product(Rice, "RICE-205", "Rice 25 kg", "bag"), new Product(Line1, "SKU-1", "Item 1", "pc")]);
            await store.ReplaceProductsAsync([new Product(Rice, "RICE-205", "Rice 25 kg", "bag")]); // a refresh replaces
            await store.SaveProductAsync(new Product("4900000009", "SKU-9", "Item 9", "pc"));
            await store.AddScanAsync(new ScanRecord(at, Line1, ScanSource.Camera, ScanOutcome.Matched, "SKU-1 for SO-5"));
            await store.AddScanAsync(new ScanRecord(at.AddMinutes(1), "", null, ScanOutcome.Dropped, "dropped"));
        }

        await using var reopened = new SqliteLocalStore(_path);
        Assert.Equal(["RICE-205", "SKU-9"], (await reopened.ListProductsAsync()).Select(p => p.Sku).Order());
        var scans = await reopened.ListScansAsync();
        Assert.Equal([ScanOutcome.Dropped, ScanOutcome.Matched], scans.Select(s => s.Outcome));
        Assert.Equal(new ScanRecord(at, Line1, ScanSource.Camera, ScanOutcome.Matched, "SKU-1 for SO-5"), scans[1]);
        Assert.Null(scans[0].Source);

        await reopened.ClearScansAsync();
        Assert.Empty(await reopened.ListScansAsync());
    }

    [Fact]
    public async Task Products_cached_before_counts_get_an_empty_id_column_and_keep_their_rows()
    {
        // The products table as slice 2B.3 made it, without the id a cycle count sends.
        var old = new SQLite.SQLiteConnection(_path);
        old.Execute("CREATE TABLE products (barcode varchar PRIMARY KEY NOT NULL, sku varchar, name varchar, unit varchar)");
        old.Execute("INSERT INTO products (barcode, sku, name, unit) VALUES (?, ?, ?, ?)", Rice, "RICE-205", "Rice 25 kg", "bag");
        old.Close();

        await using var store = new SqliteLocalStore(_path);
        Assert.Equal(new Product(Rice, "RICE-205", "Rice 25 kg", "bag", 0), Assert.Single(await store.ListProductsAsync()));

        await store.SaveProductAsync(new Product(Rice, "RICE-205", "Rice 25 kg", "bag", 205));
        Assert.Equal(205, Assert.Single(await store.ListProductsAsync()).Id);
    }

    private static StubSuki.App ListsApp() =>
        new StubSuki().Answer(HttpStatusCode.OK, Me).Answer(HttpStatusCode.OK, Page(null)).BuildApp();

    private static StubSuki.App LineApp() =>
        new StubSuki().Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes"))).BuildApp();

    private static void AddCatalogue(StubSuki suki, int count)
    {
        suki.Catalogue.Add((Rice, "SKU-205", "Rice 25 kg"));
        for (var i = 1; i < count; i++)
        {
            suki.Catalogue.Add(($"49000001{i:00}", $"SKU-1{i:00}", $"Item {i}"));
        }
    }

    private static async Task WaitForAsync(Func<bool> done)
    {
        for (var i = 0; i < 100 && !done(); i++)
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

    private static async Task<PickListViewModel> OpenListAsync(StubSuki.App app)
    {
        var list = app.Get<PickListViewModel>();
        list.ListId = 5;
        await list.AppearCommand.ExecuteAsync(null);
        return list;
    }

    private sealed class ManualTime(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }
}
