using SQLite;

namespace Warehouse.Core.Actions;

/// <summary>
/// The local store on disk (ARCHITECTURE.md › Local storage, decision W12): the <c>pending_actions</c>
/// table, so an action whose answer never came still has its key after the app is killed. The host gives
/// the file's path (the app's data folder).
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
                _db = db;
            }

            return _db;
        }
        finally
        {
            _open.Release();
        }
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
