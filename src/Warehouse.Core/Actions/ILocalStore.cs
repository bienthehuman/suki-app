namespace Warehouse.Core.Actions;

/// <summary>
/// A post the app has sent, or is about to send, and hasn't had a definite answer to yet.
/// <paramref name="Label"/> says what it was in the worker's words, e.g. "the pick of 6 bag of RICE-101 for
/// SO-2026-000123", for the banner that offers it again after the app was closed.
/// </summary>
public sealed record PendingAction(string Scope, string Key, string Body, string Label, DateTimeOffset CreatedAt);

/// <summary>
/// The device's local store (ARCHITECTURE.md › Local storage). It holds the pending actions; in the app
/// they live in SQLite (<see cref="SqliteLocalStore"/>), so a retry after the app is killed keeps its key.
/// </summary>
public interface ILocalStore
{
    Task<PendingAction?> GetPendingAsync(string scope, CancellationToken cancellationToken = default);

    /// <summary>Every pending action, oldest first.</summary>
    Task<IReadOnlyList<PendingAction>> ListPendingAsync(CancellationToken cancellationToken = default);

    Task SavePendingAsync(PendingAction action, CancellationToken cancellationToken = default);

    Task ClearPendingAsync(string scope, CancellationToken cancellationToken = default);

    /// <summary>On sign-out, or when someone else signs in: their actions aren't this user's to send.</summary>
    Task ClearAllPendingAsync(CancellationToken cancellationToken = default);
}

/// <summary>For tests, and for a host with no disk to give: forgets everything when the app closes.</summary>
public sealed class InMemoryLocalStore : ILocalStore
{
    private readonly Dictionary<string, PendingAction> _pending = [];
    private readonly Lock _lock = new();

    public Task<PendingAction?> GetPendingAsync(string scope, CancellationToken cancellationToken = default)
    {
        lock (_lock)
        {
            return Task.FromResult(_pending.GetValueOrDefault(scope));
        }
    }

    public Task<IReadOnlyList<PendingAction>> ListPendingAsync(CancellationToken cancellationToken = default)
    {
        lock (_lock)
        {
            return Task.FromResult<IReadOnlyList<PendingAction>>([.. _pending.Values.OrderBy(a => a.CreatedAt)]);
        }
    }

    public Task SavePendingAsync(PendingAction action, CancellationToken cancellationToken = default)
    {
        lock (_lock)
        {
            _pending[action.Scope] = action;
        }

        return Task.CompletedTask;
    }

    public Task ClearPendingAsync(string scope, CancellationToken cancellationToken = default)
    {
        lock (_lock)
        {
            _pending.Remove(scope);
        }

        return Task.CompletedTask;
    }

    public Task ClearAllPendingAsync(CancellationToken cancellationToken = default)
    {
        lock (_lock)
        {
            _pending.Clear();
        }

        return Task.CompletedTask;
    }
}
