# Reliability: errors, retries and idempotency

> Status: **accepted** (2026-12-08).

The app is online-only (ADR 0005). Its job when the network is bad is to **never double-count and never lose track of what it sent**. Suki already does its half: every warehouse `POST` requires an `Idempotency-Key` and replays the first answer to a retry with the same key (Suki API.md › Idempotency).

## Error classes

Every failure falls into exactly one class, and each class has exactly one behaviour. `ApiErrorClassifier` in Core maps a response or exception to a class. Its rules are a table in code, and `ErrorClassesDocTest` checks that table against this one, both ways: every status and slug below is a rule, and every rule is below. An exact status-and-slug match wins over a status-only one; a status no rule names is a Bug.

<!-- error-classes:start -->
| Class | Responses | App behaviour |
|---|---|---|
| Transient | No network, timeout, 502, 503, 504, 429, 409 `idempotency-key-in-use` | Retry automatically with backoff (3 attempts), then show **Retry**. The same `Idempotency-Key` every time |
| Rejected | 422 `barcode-mismatch`, 422 `validation`, 409 `invalid-transition`, 409 `already-claimed`, 409 `count-below-reserved`, any other 409 or 422 | Show the server's `detail`. No retry. Refresh the pick list |
| Gone | 403, 404 (on a pick list: reassigned, voided or out of scope) | The list was reassigned, voided or moved out of scope. Say so, and go back to my pick lists |
| Auth | 401 | Go to login, keep the screen state, resume after login |
| Bug | 500, 422 `idempotency-key-reused`, a response that can't be parsed, any other status | Generic message with the error ID; log it (Sentry from 2C). No retry |
<!-- error-classes:end -->

Notes on the table:

- **Over-picking is 422 `validation`, not 409.** Suki's `RecordPick` rejects a `qty` above what is left with a field error on `qty`. The app caps the stepper at what is left, so the server's check should only fire when someone else changed the list (decision W8).
- **Gone** is a class the original plan didn't have. A sales manager can reassign a list mid-pick (Suki D7), and the next pick then gets 403 (decision W7).
- **`idempotency-key-reused` is a bug**: it means the app sent a different body under a key it already used. It must never happen, so it isn't retried.
- **Error ID.** Every Suki response carries a request ID, `X-Request-Id`, written on Suki's log lines for that request; a 5xx also names it in the problem body as `instance`, `urn:uuid:<id>` (Suki S2, D35, API 0.25.0). A Bug shows it ("Something went wrong on our side. Error ID 019b…"), read from `instance` without its `urn:uuid:` prefix, else from the header, which also covers a 4xx Bug (`idempotency-key-reused`) and a proxy's HTML error page. `ProblemDetailsHandler` sends each Bug to the crash reports with that ID ([ARCHITECTURE.md › Crash reports](ARCHITECTURE.md#crash-reports)), so the phone's report finds the request in Suki's log (2C.4).

## Which calls retry

Automatic retries apply only to calls that are safe to repeat:

| Call | Retried automatically? | Why |
|---|---|---|
| Any `GET` | Yes | No side effects |
| `POST` with an `Idempotency-Key`: claim, pick, unpick, pack, unpack, stock counts | Yes | Suki replays the first answer |
| `POST /auth/tokens` (login) | **No** | It mints a token each time, and failures count toward the rate limit |
| `DELETE /auth/tokens/current` (logout) | No | The token is wiped locally either way |

The pipeline is set once, in Core's `AddSukiApi` (so it is tested without MAUI), on a named `HttpClient`. Outermost first:

1. `ProblemDetailsHandler` turns the final answer into either a response or an `ApiProblemException` carrying its class: a problem body is parsed (status, slug, title, detail, errors, instance), and network failures and timeouts become Transient.
2. `AuthHandler` adds the bearer token, and on 401 clears it.
3. The resilience handler: a 30-second total timeout, then up to 3 attempts with exponential backoff and jitter, honouring `Retry-After`, then a 10-second timeout per attempt.
4. `WholeAnswerHandler`, inside each attempt, reads the whole body before the answer counts. Kiota reads the body only after the pipeline has returned, so without it an answer cut off mid-body (the connection dropping after Suki committed, test 6) escaped as a raw I/O error: never retried, never classed, and no Retry for the user. Now it fails the attempt like any dropped connection (decision W21).

Only the Transient class is retried, and only for a `GET` or a request carrying an `Idempotency-Key`; a test asserts that a keyless POST is sent once. A `Retry-After` longer than 5 seconds isn't waited out: waiting would run out the 30-second budget and lose Suki's answer, so the user gets Retry at once, with Suki's message (decision W22). Kiota's own handlers (it has a retry handler too) aren't used: the generated client gets this `HttpClient`, so nothing retries twice.

## One key per user action

A tap on **Confirm pick** makes one key, and every retry of that tap, automatic or manual, reuses it. The key is discarded only after a definite answer. Core wraps this once, in `IdempotentAction`, so every command that posts follows the same rule:

```csharp
public sealed class IdempotentAction(ILocalStore store, TimeProvider time)
{
    // Keyed by what the action is about, e.g. "claim:{listId}" or "pick:{listId}:{lineId}". The label is
    // the action in the worker's words, shown if it has to be offered again after the app was closed.
    public async Task<ActionResult<T>> RunAsync<T>(string scope, string body, string label,
        Func<string, CancellationToken, Task<T>> send, CancellationToken ct)
    {
        var pending = await store.GetPendingAsync(scope, ct);
        if (pending is null || pending.Body != body || IsStale(pending))   // a changed body is a new action
        {
            pending = new PendingAction(scope, Guid.NewGuid().ToString(), body, label, time.GetUtcNow());
            await store.SavePendingAsync(pending, ct);                     // saved before the request leaves
        }

        try
        {
            var value = await send(pending.Key, ct);
            await store.ClearPendingAsync(scope);               // done: the next tap is a new action
            return new(value, null);
        }
        catch (ApiProblemException e)
        {
            // Rejected, Gone and Bug are a definite "no". Transient and Auth keep the key: the
            // retry, or the resumed action after login, reuses it (ActionResult.CanRetry).
            if (e.Class is not (ErrorClass.Transient or ErrorClass.Auth)) await store.ClearPendingAsync(scope);
            return new(default, e);
        }
    }
}
```

Every failure comes back as an `ActionResult`, so a ViewModel handles each class in one `switch` rather than a mix of results and exceptions. `IdempotentPostTests` reads Core's source and fails if a generated-client `PostAsync` isn't inside a `RunAsync` with its key on the request; login is the one exception. `IdempotentAction` arrived with the first POST, claim, in slice 1.1. The scopes in use: `claim:{list}`, `pick:{list}:{line}` (body: the trimmed barcode, the quantity and, from 2B.2, the scan source; a pick saved before 2B.2 is sent again without one, decision W30), `unpick:{list}:{line}`, `pack:{order}`, `unpack:{order}` and, from 2B.4, `count` (body: `id:qty` pairs by product id, so the same count is the same body whatever order it was scanned in; one count at a time, decision W36).

- **A changed body is a new action.** If the user changes the quantity after a failed attempt, the pending key is dropped and a new one made. Sending the old key with a new body would be a 422 `idempotency-key-reused`.
- **The pending action lives in SQLite** (`SqliteLocalStore`, slice 2A.1), so a retry after the app is killed still uses the same key. Suki keeps keys for 7 days; a pending action older than 12 hours (one token) is dropped instead of offered. A dropped action leaves a note in the scan history ("Suki never confirmed the pick of … It was dropped after 12 hours; check the list in the web app."), so the worker can find out what happened to it (decision W23).
- **Unconfirmed actions are offered on the lists screen.** Whenever My pick lists appears, the oldest action still waiting for an answer shows in the retry banner: "Suki hasn't confirmed the pick of 6 bag of RICE-101 for SO-2026-000123. Tap Retry; it won't double-count." **Retry** sends it again through `IPickListService.ResendAsync`, with the same scope, body and key, then opens its pick list. **Discard** asks first, and says that anything Suki already recorded stays recorded. It is never sent without asking (decision W23).
- **They belong to whoever sent them.** Signing out forgets them, and so does another account signing in on the device; the same person signing in again after a 401 keeps them.
- **The key goes on the request message** through Kiota's per-request headers (`config.Headers.Add("Idempotency-Key", key)`), confirmed in 0.3. No `IdempotencyHandler` is needed.

## Stale data

Another device or the web app can change an order mid-pick: a sales manager cancels it or reassigns the list. So:

- The pick list is fetched on entry to its screen, after every Rejected or Gone answer, and on return from the background: Core's `AppLifecycle` hears the window resume (MAUI fires no `OnAppearing` then), and the pick list, the pick line and the lists tab on view fetch again, unless an action is on its way (2A.2).
- A cached list is never trusted for more than one action. After each successful pick the app uses the pick list Suki returns, which is current.
- **A cancelled order** (test 7). Suki voids the list and keeps it visible, and the next pick, unpick or pack gets 409 `invalid-transition` ("The order is cancelled, so its pick list can't change."). That is Rejected, so the app fetches the list again; a list that is `voided`, or whose order is `cancelled`, shows the Gone state with "This order was cancelled. There's nothing more to pick or pack on it." in place of Suki's message, and the button back to my pick lists. A list opened after the cancel shows the same. The list is gone from Mine (it lists `status=open` only). Any other refusal keeps Suki's message and the refreshed list (decision W24).
- **Reassigned** lists are still Gone through the 403 on the next action. The list itself stays readable to every warehouse user, so the app can't tell from a fetch that it has been reassigned.
- The product cache only gives instant scan feedback. It never decides whether a pick is allowed.

## The showpiece (test 6)

A pick is committed, then the network drops before the answer arrives. The user taps **Retry**, the same key is sent, and Suki replays the first answer: one pick recorded. To show it on demand, Suki change S3 adds a test-only middleware, active only when `APP_ENV` is `local` or `demo` and the request carries `X-Test-Drop-Response: 1`, that cuts the answer off after the pick is committed. The journey test (2A.1) sends the header on the first line's pick: all three automatic attempts are cut off (Suki cuts off its replays too), the line offers Retry with nothing shown as picked, and Retry, without the header, gets the replay. Every attempt carries the same key, and the web app shows the line picked once. The demo video will use the same switch.
