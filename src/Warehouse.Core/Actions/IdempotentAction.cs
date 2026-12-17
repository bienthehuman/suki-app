using Warehouse.Core.Api;
using Warehouse.Core.Scanning;

namespace Warehouse.Core.Actions;

/// <summary>
/// One key per user action (RELIABILITY.md › One key per user action). Every POST the app makes goes
/// through here. A retry of the same action reuses its key, automatic or manual, until Suki gives a
/// definite answer; a changed body is a new action with a new key. The key is saved before the request
/// leaves, so a retry after the app was killed sends it again. An action dropped unconfirmed is noted in the
/// scan history, when there is one (decision W23).
/// </summary>
public sealed class IdempotentAction(ILocalStore store, TimeProvider time, ScanHistory? history = null)
{
    /// <summary>
    /// One shift, the life of a device token (decision W3). An older action is dropped, not offered: its
    /// screen is long gone, and Suki has told the worker's next shift what is true.
    /// </summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromHours(12);

    /// <param name="scope">What the action is about, e.g. <c>claim:42</c> or <c>pick:42:7</c>.</param>
    /// <param name="body">The request body as sent, to tell a retry from a changed action.</param>
    /// <param name="label">The action in the worker's words, shown if it is offered again later.</param>
    /// <param name="send">Sends the request with the key in its <c>Idempotency-Key</c> header.</param>
    public async Task<ActionResult<T>> RunAsync<T>(string scope, string body, string label, Func<string, CancellationToken, Task<T>> send, CancellationToken cancellationToken = default)
    {
        var pending = await store.GetPendingAsync(scope, cancellationToken).ConfigureAwait(false);
        if (pending is null || pending.Body != body || IsStale(pending))
        {
            // Sending the old key with a new body would be 422 idempotency-key-reused.
            pending = new PendingAction(scope, Guid.NewGuid().ToString(), body, label, time.GetUtcNow());
            await store.SavePendingAsync(pending, cancellationToken).ConfigureAwait(false);
        }

        try
        {
            var value = await send(pending.Key, cancellationToken).ConfigureAwait(false);
            await store.ClearPendingAsync(scope, CancellationToken.None).ConfigureAwait(false);
            return new ActionResult<T>(value, null);
        }
        catch (ApiProblemException e)
        {
            // Rejected, Gone and Bug are a definite "no": the next tap is a new action. Transient and
            // Auth keep the key, for Retry or for the resumed action after login.
            if (e.Class is not (ErrorClass.Transient or ErrorClass.Auth))
            {
                await store.ClearPendingAsync(scope, CancellationToken.None).ConfigureAwait(false);
            }

            return new ActionResult<T>(default, e);
        }
    }

    /// <summary>
    /// The actions still waiting for an answer, oldest first: what the lists screen offers to send again.
    /// Any older than <see cref="MaxAge"/> are dropped on the way.
    /// </summary>
    public async Task<IReadOnlyList<PendingAction>> UnconfirmedAsync(CancellationToken cancellationToken = default)
    {
        var all = await store.ListPendingAsync(cancellationToken).ConfigureAwait(false);
        foreach (var stale in all.Where(IsStale))
        {
            await store.ClearPendingAsync(stale.Scope, CancellationToken.None).ConfigureAwait(false);
            if (history is not null)
            {
                await history.DroppedAsync(stale).ConfigureAwait(false);
            }
        }

        return [.. all.Where(a => !IsStale(a))];
    }

    /// <summary>The worker chose not to send it again. If Suki recorded it, it stays recorded.</summary>
    public Task DiscardAsync(string scope) => store.ClearPendingAsync(scope, CancellationToken.None);

    /// <summary>On sign-out, or when another account signs in on the device.</summary>
    public Task ForgetAllAsync() => store.ClearAllPendingAsync(CancellationToken.None);

    private bool IsStale(PendingAction action) => time.GetUtcNow() - action.CreatedAt > MaxAge;
}
