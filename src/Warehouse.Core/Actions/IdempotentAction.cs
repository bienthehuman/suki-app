using Warehouse.Core.Api;

namespace Warehouse.Core.Actions;

/// <summary>
/// One key per user action (RELIABILITY.md › One key per user action). Every POST the app makes goes
/// through here. A retry of the same action reuses its key, automatic or manual, until Suki gives a
/// definite answer; a changed body is a new action with a new key.
/// </summary>
public sealed class IdempotentAction(ILocalStore store)
{
    /// <param name="scope">What the action is about, e.g. <c>claim:42</c> or <c>pick:42:7</c>.</param>
    /// <param name="body">The request body as sent, to tell a retry from a changed action.</param>
    /// <param name="send">Sends the request with the key in its <c>Idempotency-Key</c> header.</param>
    public async Task<ActionResult<T>> RunAsync<T>(string scope, string body, Func<string, CancellationToken, Task<T>> send, CancellationToken cancellationToken = default)
    {
        var pending = await store.GetPendingAsync(scope, cancellationToken).ConfigureAwait(false);
        if (pending is null || pending.Body != body)
        {
            // Sending the old key with a new body would be 422 idempotency-key-reused.
            pending = new PendingAction(scope, Guid.NewGuid().ToString(), body);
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
}
