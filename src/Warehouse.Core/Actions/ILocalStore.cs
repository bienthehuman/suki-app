namespace Warehouse.Core.Actions;

/// <summary>A post the app has sent, or is about to send, and hasn't had a definite answer to yet.</summary>
public sealed record PendingAction(string Scope, string Key, string Body);

/// <summary>
/// The device's local store (ARCHITECTURE.md › Local storage). For now it holds only the pending actions,
/// in memory; slice 2A.1 moves them to SQLite so a retry after the app is killed keeps its key.
/// </summary>
public interface ILocalStore
{
    Task<PendingAction?> GetPendingAsync(string scope, CancellationToken cancellationToken = default);

    Task SavePendingAsync(PendingAction action, CancellationToken cancellationToken = default);

    Task ClearPendingAsync(string scope, CancellationToken cancellationToken = default);
}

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
}
