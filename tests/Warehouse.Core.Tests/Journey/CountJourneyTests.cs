using System.Net.Http.Headers;
using System.Text.Json;
using Warehouse.Core.Products;
using Warehouse.Core.Scanning;
using Warehouse.Core.Stock;
using Warehouse.Core.ViewModels.Auth;
using Warehouse.Core.ViewModels.Stock;

namespace Warehouse.Core.Tests.Journey;

/// <summary>
/// Test 9 (TESTING.md): a cycle count with differences. Suki's ledger gets <c>count</c> movements equal to
/// the differences, and none for a count that matched. The test counts back afterwards, so the demo stock
/// ends as it started.
/// </summary>
[Collection(RealSuki.Collection)]
public sealed class CountJourneyTests
{
    [JourneyFact]
    public async Task T9_a_cycle_count_with_differences_posts_count_movements_equal_to_the_differences()
    {
        var suki = new RealSuki();
        var login = suki.Get<LoginViewModel>();
        login.Load();
        login.Email = RealSuki.WarehouseEmail;
        login.Password = RealSuki.Password;
        await login.LoginCommand.ExecuteAsync(null);
        Assert.Null(login.Error);

        using var http = new HttpClient { BaseAddress = new Uri(suki.Settings.ServerAddress!) };
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", suki.Tokens.Token);
        http.DefaultRequestHeaders.Accept.ParseAdd("application/json");

        // Two active products this warehouse holds: one counted 2 over, one counted as it is.
        var cache = suki.Get<ProductCache>();
        await cache.RefreshAsync();
        var levels = await LevelsAsync(http);
        var stocked = levels.Where(l => l.Active && l.OnHand >= l.Reserved).Take(2).ToList();
        Assert.True(stocked.Count == 2, "Suki's demo warehouse should stock at least two active products.");
        var (over, same) = (stocked[0], stocked[1]);

        var count = suki.Get<CycleCountViewModel>();
        await count.AppearCommand.ExecuteAsync(null);
        await count.ReceiveAsync(new Scan(over.Barcode, ScanSource.Wedge));
        count.Code = same.Sku; // a worn label: typed by SKU
        await count.AddCommand.ExecuteAsync(null);
        Assert.Equal(2, count.Lines.Count);
        count.Lines.Single(l => l.Product.Id == over.ProductId).Qty = over.OnHand + 2;
        count.Lines.Single(l => l.Product.Id == same.ProductId).Qty = same.OnHand;

        await count.SubmitCommand.ExecuteAsync(null);

        Assert.Null(count.Error);
        Assert.Equal($"Counted 2 products. Suki recorded 1 difference: {over.Sku} +2.", count.Notice);
        var after = await LevelsAsync(http);
        Assert.Equal(over.OnHand + 2, after.Single(l => l.ProductId == over.ProductId).OnHand);
        Assert.Equal(same.OnHand, after.Single(l => l.ProductId == same.ProductId).OnHand);
        Assert.Equal(("count", 2), await LatestMovementAsync(http, over.ProductId));

        // Count back, through the same service, so the demo stock ends as it started.
        var restore = await suki.Get<IStockService>().CountAsync([new CountLine(over.ProductId, over.OnHand)]);
        Assert.True(restore.Succeeded, restore.Problem?.UserMessage);
        Assert.Equal([new CountMovement(over.ProductId, -2)], restore.Value);
        Assert.Equal(over.OnHand, (await LevelsAsync(http)).Single(l => l.ProductId == over.ProductId).OnHand);
    }

    private sealed record Level(int ProductId, string Sku, string Barcode, bool Active, int OnHand, int Reserved);

    private static async Task<List<Level>> LevelsAsync(HttpClient http)
    {
        var answer = await http.GetAsync(new Uri("/api/v1/stock-levels?limit=100", UriKind.Relative));
        answer.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await answer.Content.ReadAsStringAsync());
        return [.. doc.RootElement.GetProperty("data").EnumerateArray().Select(l => new Level(
            l.GetProperty("product_id").GetInt32(),
            l.GetProperty("sku").GetString()!,
            l.GetProperty("barcode").GetString() ?? "",
            l.GetProperty("is_active").GetBoolean(),
            l.GetProperty("on_hand").GetInt32(),
            l.GetProperty("reserved").GetInt32()))
            .Where(l => l.Barcode.Length > 0)];
    }

    private static async Task<(string Type, int Qty)> LatestMovementAsync(HttpClient http, int productId)
    {
        var answer = await http.GetAsync(new Uri($"/api/v1/stock-movements?product_id={productId}", UriKind.Relative));
        answer.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await answer.Content.ReadAsStringAsync());
        var latest = doc.RootElement.GetProperty("data").EnumerateArray().MaxBy(m => m.GetProperty("id").GetInt64());
        return (latest.GetProperty("type").GetString()!, latest.GetProperty("qty").GetInt32());
    }
}
