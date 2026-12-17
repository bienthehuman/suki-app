using Warehouse.ApiClient.Models;

namespace Warehouse.Core.Products;

/// <summary>
/// A product as the cache keeps it: enough to name what was scanned, and its id for a cycle count
/// (ARCHITECTURE.md › Local storage).
/// </summary>
public sealed record Product(string Barcode, string Sku, string Name, string Unit, int Id = 0)
{
    /// <summary>Suki compares barcodes trimmed and in capitals; so does the cache.</summary>
    public static string Key(string code) => code.Trim().ToUpperInvariant();

    public static Product? From(ProductResource? product) =>
        product is { Barcode: { Length: > 0 } barcode, Sku: { Length: > 0 } sku }
            ? new Product(Key(barcode), sku, product.Name ?? "", product.Unit ?? "", product.Id ?? 0)
            : null;
}

/// <summary>What a barcode lookup found: the product, or that Suki has none, or that Suki couldn't be asked.</summary>
public sealed record ProductLookup(Product? Product, bool Unknown)
{
    public static ProductLookup Offline { get; } = new(null, false);

    public static ProductLookup NoSuchProduct { get; } = new(null, true);

    public static ProductLookup Found(Product product) => new(product, false);
}
