# Suki Warehouse

Pick, pack and count against [Suki](https://github.com/bienthehuman/suki). A .NET MAUI app for warehouse staff on Android handhelds and Windows packing stations, and the second client of Suki's API: one backend, two very different clients, one written contract.

> **Status:** design. The docs in [`docs/`](docs/README.md) are under review; no code yet.

## What it shows

- **A generated contract.** The API client is generated from Suki's committed OpenAPI spec, so a contract change breaks this build, not a warehouse.
- **Retries that can't double-count.** Every pick carries an `Idempotency-Key` that survives retries and app restarts; Suki replays the first answer.
- **Testable MAUI.** All logic lives in a plain .NET library with no MAUI references, tested in seconds, plus a journey test that drives a whole pick against a real Suki in CI.
- **Real scanners.** Camera, keyboard-wedge (rugged handhelds, USB scanners) and manual entry behind one interface.

## Stack

.NET 10 and MAUI · CommunityToolkit.Mvvm and .Maui · Kiota · Microsoft.Extensions.Http.Resilience · SQLite · xUnit and NSubstitute · GitHub Actions

See [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) and [docs/BUILD_PLAN.md](docs/BUILD_PLAN.md).
