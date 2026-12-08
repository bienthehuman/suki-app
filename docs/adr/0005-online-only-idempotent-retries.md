# ADR 0005: Online-only, with retries that are safe to repeat

- Status: proposed
- Date: 2026-12-08

## Context

Warehouse Wi-Fi is patchy. One answer is offline mode: queue picks locally and sync later. That brings conflict resolution (a list cancelled while you picked it offline, stock reserved twice), which is a different project's subject. The other answer is to stay online and make retrying safe.

## Decision

Every pick, pack and count needs the server to confirm it. When the network fails, the app retries with the same `Idempotency-Key` (Suki replays the first answer), shows a **Retry** button after three automatic attempts, and never shows an unconfirmed pick as done.

## Consequences

- No conflict resolution: Suki's rules apply at the moment of each action.
- A worker in a dead spot has to move to get signal. The retry banner says so plainly.
- Double-counting is impossible by construction, and test 6 shows it.
- Offline mode stays a non-goal; the separate offline-first project covers it.
