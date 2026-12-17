using Warehouse.Core.Actions;
using Warehouse.Core.PickLists;
using Warehouse.Core.Products;

namespace Warehouse.Core.Scanning;

/// <summary>What became of a scan, for the scan history.</summary>
public enum ScanOutcome
{
    /// <summary>It was the line's item.</summary>
    Matched,

    /// <summary>On a line, a different item: nothing was sent (test 3).</summary>
    WrongItem,

    /// <summary>On a list, a code none of its lines has.</summary>
    NotOnList,

    /// <summary>On a list, the item of a line already picked.</summary>
    AlreadyPicked,

    /// <summary>Not a scan: an action Suki never confirmed, dropped after 12 hours (decision W23).</summary>
    Dropped,

    /// <summary>On a cycle count, a product added or counted once more (2B.4).</summary>
    Counted,

    /// <summary>On a cycle count, a code Suki has no product for, or couldn't be asked about.</summary>
    NotFound,
}

/// <summary>One row of the scan log: when, what, how it was scanned, and what came of it, in the worker's words.</summary>
public sealed record ScanRecord(DateTimeOffset At, string Code, ScanSource? Source, ScanOutcome Outcome, string Text);

/// <summary>
/// The shift's scan history (ARCHITECTURE.md › Local storage, the <c>scan_log</c> table): every scan on the
/// picking and cycle count screens and what came of it, shown on the Scan history screen and wiped on sign-out. A wrong item
/// is named from the <see cref="ProductCache"/>, asked of Suki if the cache doesn't know it.
/// </summary>
public sealed class ScanHistory(ILocalStore store, ProductCache products, TimeProvider time)
{
    public Task MatchedAsync(Scan scan, PickLine line, string order) =>
        AddAsync(scan, ScanOutcome.Matched, $"{line.Sku} for {order}");

    /// <summary>Names the item scanned in place of <paramref name="line"/>'s, records it, and returns what the lookup found.</summary>
    public async Task<ProductLookup> WrongItemAsync(Scan scan, PickLine line, string order)
    {
        var lookup = await products.LookUpAsync(scan.Code).ConfigureAwait(false);
        await AddAsync(scan, ScanOutcome.WrongItem, $"Wrong item for {line.Sku} on {order}: {Describe(lookup)}").ConfigureAwait(false);
        return lookup;
    }

    /// <summary>Names an item no line of <paramref name="order"/>'s list has, records it, and returns what the lookup found.</summary>
    public async Task<ProductLookup> NotOnListAsync(Scan scan, string order)
    {
        var lookup = await products.LookUpAsync(scan.Code).ConfigureAwait(false);
        await AddAsync(scan, ScanOutcome.NotOnList, $"Not on {order}: {Describe(lookup)}").ConfigureAwait(false);
        return lookup;
    }

    public Task CountedAsync(Scan scan, Product product, int qty) =>
        AddAsync(scan, ScanOutcome.Counted, $"Counted {product.Sku}: {qty} so far");

    public Task NotFoundAsync(Scan scan, ProductLookup lookup) =>
        AddAsync(scan, ScanOutcome.NotFound, $"Cycle count: {Describe(lookup)}");

    public Task AlreadyPickedAsync(Scan scan, PickLine line, string order) =>
        AddAsync(scan, ScanOutcome.AlreadyPicked, $"{line.Sku} on {order} was already picked");

    /// <summary>W23: the worker is told nothing at the time, so the history says what happened to it.</summary>
    public Task DroppedAsync(PendingAction action) =>
        store.AddScanAsync(new ScanRecord(time.GetUtcNow(), "", null, ScanOutcome.Dropped,
            $"Suki never confirmed {action.Label}. It was dropped after 12 hours; check the list in the web app."));

    /// <summary>The shift's scans, newest first.</summary>
    public Task<IReadOnlyList<ScanRecord>> ListAsync(CancellationToken cancellationToken = default) => store.ListScansAsync(cancellationToken);

    /// <summary>On sign-out, or when another account signs in.</summary>
    public Task ClearAsync() => store.ClearScansAsync(CancellationToken.None);

    private Task AddAsync(Scan scan, ScanOutcome outcome, string text) =>
        store.AddScanAsync(new ScanRecord(time.GetUtcNow(), scan.Code.Trim(), scan.Source, outcome, text));

    private static string Describe(ProductLookup lookup) => lookup switch
    {
        { Product: { } product } => $"{product.Sku}, {product.Name}",
        { Unknown: true } => "no product in Suki has that barcode",
        _ => "not named, as Suki couldn't be reached",
    };
}
