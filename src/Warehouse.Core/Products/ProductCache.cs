using Warehouse.ApiClient;
using Warehouse.Core.Actions;
using Warehouse.Core.Api;

namespace Warehouse.Core.Products;

/// <summary>
/// The product cache (ARCHITECTURE.md › Local storage): the warehouse's products, by barcode, so a wrong item
/// can be named at once ("Wrong item: that is RICE-205") with no request. It is kept in SQLite and in memory,
/// refreshed from <c>GET /products</c> when My pick lists first opens after a launch or a sign-in, and a code
/// it doesn't know is asked of <c>GET /products/by-barcode/{code}</c>. It only names things: it never decides
/// whether a pick is allowed (RELIABILITY.md › Stale data).
/// </summary>
public sealed class ProductCache(Func<SukiClient> client, ILocalStore store) : IDisposable
{
    public const int PageSize = 100;

    /// <summary>A guard against a runaway cursor: 10,000 products, far more than a warehouse app needs to name.</summary>
    public const int MaxPages = 100;

    private readonly SemaphoreSlim _gate = new(1, 1);
    private Dictionary<string, Product>? _byBarcode;
    private bool _fresh;

    /// <summary>The products in memory, read from the store the first time.</summary>
    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        if (_byBarcode is not null)
        {
            return;
        }

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            _byBarcode ??= (await store.ListProductsAsync(cancellationToken).ConfigureAwait(false)).ToDictionary(p => p.Barcode);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>The cached product with this barcode, without a request. Null until <see cref="LoadAsync"/> has run.</summary>
    public Product? Find(string code) => _byBarcode?.GetValueOrDefault(Product.Key(code));

    /// <summary>The cached product with this SKU, any case: a cycle count may type a SKU for a worn label.</summary>
    public Product? FindBySku(string sku) =>
        _byBarcode?.Values.FirstOrDefault(p => string.Equals(p.Sku, sku.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The cached product, or else Suki's answer, which is cached. Never throws: without a connection it says so,
    /// and the screen keeps its plainer message. <paramref name="withId"/> skips a cached product with no id
    /// (cached before 2B.4), which a cycle count can't send.
    /// </summary>
    public async Task<ProductLookup> LookUpAsync(string code, bool withId = false, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return ProductLookup.NoSuchProduct;
        }

        await LoadAsync(cancellationToken).ConfigureAwait(false);
        if (Find(code) is { } cached && (!withId || cached.Id > 0))
        {
            return ProductLookup.Found(cached);
        }

        try
        {
            var found = await client().Products.ByBarcode[Product.Key(code)].GetAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
            if (Product.From(found?.Data) is not { } product)
            {
                return ProductLookup.Offline;
            }

            await store.SaveProductAsync(product, CancellationToken.None).ConfigureAwait(false);
            _byBarcode![product.Barcode] = product;
            return ProductLookup.Found(product);
        }
        catch (ApiProblemException e) when (e.Problem.Status == 404)
        {
            return ProductLookup.NoSuchProduct; // 404: Suki has no product with that barcode
        }
        catch (ApiProblemException)
        {
            return ProductLookup.Offline;
        }
    }

    /// <summary>A sign-in: the next <see cref="RefreshIfStaleAsync"/> fetches the products again.</summary>
    public void MarkStale() => _fresh = false;

    /// <summary>Once after each launch or sign-in. False if it couldn't; the cache keeps what it had.</summary>
    public async Task<bool> RefreshIfStaleAsync(CancellationToken cancellationToken = default) =>
        _fresh || await RefreshAsync(cancellationToken).ConfigureAwait(false);

    /// <summary>Every product, page by page, replacing the cache only when all of them came.</summary>
    public async Task<bool> RefreshAsync(CancellationToken cancellationToken = default)
    {
        var all = new List<Product>();
        string? cursor = null;
        try
        {
            for (var page = 0; page < MaxPages; page++)
            {
                var answer = await client().Products.GetAsync(config =>
                {
                    config.QueryParameters.Limit = PageSize;
                    config.QueryParameters.Cursor = cursor;
                }, cancellationToken).ConfigureAwait(false);

                if (answer?.Data is not { } data)
                {
                    return false; // not a page of products: keep what we have
                }

                all.AddRange(data.Select(Product.From).OfType<Product>());
                cursor = answer.Meta?.NextCursor;
                if (cursor is null)
                {
                    break;
                }
            }
        }
        catch (ApiProblemException)
        {
            return false;
        }

        await _gate.WaitAsync(CancellationToken.None).ConfigureAwait(false);
        try
        {
            await store.ReplaceProductsAsync(all, CancellationToken.None).ConfigureAwait(false);
            _byBarcode = all.DistinctBy(p => p.Barcode).ToDictionary(p => p.Barcode);
            _fresh = true;
            return true;
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose() => _gate.Dispose();
}
