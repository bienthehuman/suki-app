using SQLite;
using Warehouse.Core.Products;
using Warehouse.Core.Scanning;

namespace Warehouse.Core.Actions;

/// <summary>
/// The local store on disk (ARCHITECTURE.md › Local storage, decision W12): <c>pending_actions</c>, so an
/// action whose answer never came still has its key after the app is killed; <c>products</c>, the product
/// cache; and <c>scan_log</c>, the shift's scans. The host gives the file's path (the app's data folder).
/// </summary>
public sealed class SqliteLocalStore(string path) : ILocalStore, IAsyncDisposable
{
    private readonly SemaphoreSlim _open = new(1, 1);
    private SQLiteAsyncConnection? _db;

    public async Task<PendingAction?> GetPendingAsync(string scope, CancellationToken cancellationToken = default)
    {
        var db = await OpenAsync(cancellationToken).ConfigureAwait(false);
        var row = await db.FindAsync<PendingActionRow>(scope).ConfigureAwait(false);
        return row?.ToAction();
    }

    public async Task<IReadOnlyList<PendingAction>> ListPendingAsync(CancellationToken cancellationToken = default)
    {
        var db = await OpenAsync(cancellationToken).ConfigureAwait(false);
        var rows = await db.Table<PendingActionRow>().OrderBy(r => r.CreatedAtTicks).ToListAsync().ConfigureAwait(false);
        return [.. rows.Select(r => r.ToAction())];
    }

    public async Task SavePendingAsync(PendingAction action, CancellationToken cancellationToken = default)
    {
        var db = await OpenAsync(cancellationToken).ConfigureAwait(false);
        // Plain SQL: the reflection-based InsertOrReplace isn't safe to trim.
        await db.ExecuteAsync(
            "INSERT OR REPLACE INTO pending_actions (scope, key, body, label, created_at) VALUES (?, ?, ?, ?, ?)",
            action.Scope, action.Key, action.Body, action.Label, action.CreatedAt.UtcTicks).ConfigureAwait(false);
    }

    public async Task ClearPendingAsync(string scope, CancellationToken cancellationToken = default)
    {
        var db = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await db.DeleteAsync<PendingActionRow>(scope).ConfigureAwait(false);
    }

    public async Task ClearAllPendingAsync(CancellationToken cancellationToken = default)
    {
        var db = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await db.DeleteAllAsync<PendingActionRow>().ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<Product>> ListProductsAsync(CancellationToken cancellationToken = default)
    {
        var db = await OpenAsync(cancellationToken).ConfigureAwait(false);
        var rows = await db.Table<ProductRow>().ToListAsync().ConfigureAwait(false);
        return [.. rows.Select(r => new Product(r.Barcode, r.Sku, r.Name, r.Unit, r.Id))];
    }

    public async Task ReplaceProductsAsync(IReadOnlyList<Product> products, CancellationToken cancellationToken = default)
    {
        var db = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await db.RunInTransactionAsync(tx =>
        {
            tx.Execute("DELETE FROM products");
            foreach (var p in products)
            {
                tx.Execute(InsertProduct, p.Barcode, p.Sku, p.Name, p.Unit, p.Id);
            }
        }).ConfigureAwait(false);
    }

    public async Task SaveProductAsync(Product product, CancellationToken cancellationToken = default)
    {
        var db = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await db.ExecuteAsync(InsertProduct, product.Barcode, product.Sku, product.Name, product.Unit, product.Id).ConfigureAwait(false);
    }

    public async Task AddScanAsync(ScanRecord scan, CancellationToken cancellationToken = default)
    {
        var db = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await db.ExecuteAsync(
            "INSERT INTO scan_log (at, code, source, outcome, text) VALUES (?, ?, ?, ?, ?)",
            scan.At.UtcTicks, scan.Code, scan.Source?.ToString(), scan.Outcome.ToString(), scan.Text).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<ScanRecord>> ListScansAsync(CancellationToken cancellationToken = default)
    {
        var db = await OpenAsync(cancellationToken).ConfigureAwait(false);
        var rows = await db.Table<ScanRow>().OrderByDescending(r => r.Id).ToListAsync().ConfigureAwait(false);
        return [.. rows.Select(r => r.ToRecord())];
    }

    public async Task ClearScansAsync(CancellationToken cancellationToken = default)
    {
        var db = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await db.DeleteAllAsync<ScanRow>().ConfigureAwait(false);
    }

    public async ValueTask DisposeAsync()
    {
        if (_db is not null)
        {
            await _db.CloseAsync().ConfigureAwait(false);
        }

        _open.Dispose();
    }

    private async Task<SQLiteAsyncConnection> OpenAsync(CancellationToken cancellationToken)
    {
        if (_db is { } open)
        {
            return open;
        }

        await _open.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_db is null)
            {
                var db = new SQLiteAsyncConnection(path, SQLiteOpenFlags.ReadWrite | SQLiteOpenFlags.Create | SQLiteOpenFlags.FullMutex);
                await db.CreateTableAsync<PendingActionRow>().ConfigureAwait(false);
                await db.CreateTableAsync<ProductRow>().ConfigureAwait(false);
                await db.CreateTableAsync<ScanRow>().ConfigureAwait(false);
                _db = db;
            }

            return _db;
        }
        finally
        {
            _open.Release();
        }
    }

    // Plain SQL: the reflection-based InsertOrReplace isn't safe to trim.
    private const string InsertProduct = "INSERT OR REPLACE INTO products (barcode, sku, name, unit, id) VALUES (?, ?, ?, ?, ?)";

    /// <summary>One row of <c>products</c>, by barcode as Suki keeps it (trimmed, in capitals).</summary>
    [Table("products")]
    internal sealed class ProductRow
    {
        [PrimaryKey]
        [Column("barcode")]
        public string Barcode { get; set; } = "";

        [Column("sku")]
        public string Sku { get; set; } = "";

        [Column("name")]
        public string Name { get; set; } = "";

        [Column("unit")]
        public string Unit { get; set; } = "";

        /// <summary>Suki's product id, which a cycle count sends (2B.4).</summary>
        [Column("id")]
        public int Id { get; set; }
    }

    /// <summary>One row of <c>scan_log</c>. The source and outcome are stored by name, so they read plainly.</summary>
    [Table("scan_log")]
    internal sealed class ScanRow
    {
        [PrimaryKey]
        [AutoIncrement]
        [Column("id")]
        public long Id { get; set; }

        [Column("at")]
        public long AtTicks { get; set; }

        [Column("code")]
        public string Code { get; set; } = "";

        [Column("source")]
        public string? Source { get; set; }

        [Column("outcome")]
        public string Outcome { get; set; } = "";

        [Column("text")]
        public string Text { get; set; } = "";

        public ScanRecord ToRecord() => new(
            new DateTimeOffset(AtTicks, TimeSpan.Zero),
            Code,
            Enum.TryParse<ScanSource>(Source, out var source) ? source : null,
            Enum.TryParse<ScanOutcome>(Outcome, out var outcome) ? outcome : ScanOutcome.Matched,
            Text);
    }

    /// <summary>One row of <c>pending_actions</c>. Times are UTC ticks, so they sort and survive any time zone.</summary>
    [Table("pending_actions")]
    internal sealed class PendingActionRow
    {
        [PrimaryKey]
        [Column("scope")]
        public string Scope { get; set; } = "";

        [Column("key")]
        public string Key { get; set; } = "";

        [Column("body")]
        public string Body { get; set; } = "";

        [Column("label")]
        public string Label { get; set; } = "";

        [Column("created_at")]
        public long CreatedAtTicks { get; set; }

        public PendingAction ToAction() => new(Scope, Key, Body, Label, new DateTimeOffset(CreatedAtTicks, TimeSpan.Zero));
    }
}
