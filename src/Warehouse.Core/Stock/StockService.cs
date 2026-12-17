using System.Globalization;
using System.Text.Json;
using Warehouse.ApiClient;
using Warehouse.ApiClient.Models;
using Warehouse.Core.Actions;
using Warehouse.Core.Api;

namespace Warehouse.Core.Stock;

/// <summary>One product's counted quantity, zero included.</summary>
public sealed record CountLine(int ProductId, int Qty);

/// <summary>A <c>count</c> movement Suki posted: the difference between what was counted and what it had on hand.</summary>
public sealed record CountMovement(int ProductId, int Qty);

/// <summary>A counted quantity below what orders have reserved (409 <c>count-below-reserved</c>): a manager resolves it.</summary>
public sealed record BelowReserved(int ProductId, int Counted, int Reserved, IReadOnlyList<string> Orders);

public interface IStockService
{
    /// <summary>
    /// Posts a cycle count (FLOWS.md › Cycle count): Suki posts <c>count</c> movements for the differences only,
    /// and answers with them, none if every count matched (test 9). The same lines after a dropped answer
    /// reuse the key; any change is a new count.
    /// </summary>
    Task<ActionResult<IReadOnlyList<CountMovement>>> CountAsync(IReadOnlyList<CountLine> lines, string? label = null, CancellationToken cancellationToken = default);
}

public sealed class StockService(Func<SukiClient> client, IdempotentAction actions) : IStockService
{
    /// <summary>
    /// One count at a time. A new count replaces an unconfirmed one: counts are absolute, so the older one
    /// would be wrong to send later anyway (decision W36).
    /// </summary>
    public const string Scope = "count";

    public Task<ActionResult<IReadOnlyList<CountMovement>>> CountAsync(IReadOnlyList<CountLine> lines, string? label = null, CancellationToken cancellationToken = default) =>
        actions.RunAsync<IReadOnlyList<CountMovement>>(Scope, Body(lines), label ?? $"a count of {lines.Count} products", async (key, ct) =>
        {
            var posted = await client().StockCounts.PostAsync(
                new CountRequest { Lines = [.. lines.OrderBy(l => l.ProductId).Select(l => new CountRequest_lines { ProductId = l.ProductId, Qty = l.Qty })] },
                config => config.Headers.Add(SukiApi.IdempotencyKeyHeader, key), ct).ConfigureAwait(false);

            return [.. (posted?.Data ?? []).Select(m => new CountMovement(m.ProductId ?? 0, m.Qty ?? 0))];
        }, cancellationToken);

    /// <summary><c>id:qty,id:qty</c> by product id, so the same count is the same body whatever order it was scanned in.</summary>
    public static string Body(IReadOnlyList<CountLine> lines) =>
        string.Join(',', lines.OrderBy(l => l.ProductId).Select(l => string.Create(CultureInfo.InvariantCulture, $"{l.ProductId}:{l.Qty}")));

    /// <summary>The lines of a saved count's body, or null if it isn't one.</summary>
    public static IReadOnlyList<CountLine>? ParseBody(string body)
    {
        var lines = new List<CountLine>();
        foreach (var part in body.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var colon = part.IndexOf(':', StringComparison.Ordinal);
            if (colon <= 0
                || !int.TryParse(part.AsSpan(0, colon), NumberStyles.None, CultureInfo.InvariantCulture, out var id)
                || !int.TryParse(part.AsSpan(colon + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var qty))
            {
                return null;
            }

            lines.Add(new CountLine(id, qty));
        }

        return lines.Count > 0 ? lines : null;
    }

    /// <summary>The lines of a 409 <c>count-below-reserved</c>; empty for any other problem.</summary>
    public static IReadOnlyList<BelowReserved> BelowReservedLines(ApiProblemException problem)
    {
        if (problem.Slug != "count-below-reserved"
            || problem.Problem.Errors is not { ValueKind: JsonValueKind.Object } errors
            || !errors.TryGetProperty("lines", out var lines)
            || lines.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return [.. lines.EnumerateArray().Where(l => l.ValueKind == JsonValueKind.Object).Select(l => new BelowReserved(
            Int(l, "product_id"),
            Int(l, "counted"),
            Int(l, "reserved"),
            l.TryGetProperty("orders", out var orders) && orders.ValueKind == JsonValueKind.Array
                ? [.. orders.EnumerateArray().Where(o => o.ValueKind == JsonValueKind.String).Select(o => o.GetString()!)]
                : []))];
    }

    private static int Int(JsonElement line, string name) =>
        line.TryGetProperty(name, out var value) && value.TryGetInt32(out var number) ? number : 0;
}
