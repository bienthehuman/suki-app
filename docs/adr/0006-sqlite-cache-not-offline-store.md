# ADR 0006: SQLite as a cache, not an offline store

- Status: proposed
- Date: 2026-12-08

## Context

Scans need instant feedback ("wrong item") without a round trip, and a pending action must survive the app being killed. Both need local storage. Local storage invites treating it as the truth.

## Decision

SQLite (sqlite-net-pcl) holds exactly three things: the product catalog for instant scan feedback, the scan log for the shift, and pending actions with their keys. None of them can make a pick count. The pick list itself is never stored; it is fetched on screen entry and taken from each response.

## Consequences

- A wrong-item scan is caught locally with no API call (test 3), and the server checks again (422 `barcode-mismatch`).
- A stale catalog can only cause a false "unknown barcode", which falls back to `GET /products/by-barcode/{code}`.
- The line between cache and offline mode is written down, so later features don't blur it.
