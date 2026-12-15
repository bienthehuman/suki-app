# Suki Warehouse

[![ci](https://github.com/bienthehuman/suki-app/actions/workflows/ci.yml/badge.svg)](https://github.com/bienthehuman/suki-app/actions/workflows/ci.yml)

Pick, pack and count against [Suki](https://github.com/bienthehuman/suki). A .NET MAUI app for warehouse staff on Android handhelds and Windows packing stations, and the second client of Suki's API: one backend, two very different clients, one written contract.

> **Status:** proof of concept done ([v0.5.0](https://github.com/bienthehuman/suki-app/releases/tag/v0.5.0): claim a pick list, scan and pick each line, pack, and back where you were after a 401); reliability (phase 2) is next. Design in [`docs/`](docs/README.md); progress in the [build plan](docs/BUILD_PLAN.md).

## What it shows

- **A generated contract.** The API client is generated from Suki's committed OpenAPI spec, so a contract change breaks this build, not a warehouse.
- **Retries that can't double-count.** Every pick carries an `Idempotency-Key` that survives retries and app restarts; Suki replays the first answer.
- **Testable MAUI.** All logic lives in a plain .NET library with no MAUI references, tested in seconds, plus a journey test that drives a whole pick against a real Suki in CI.
- **Real scanners.** Camera, keyboard-wedge (rugged handhelds, USB scanners) and manual entry behind one interface.

## Stack

.NET 10 and MAUI · CommunityToolkit.Mvvm and .Maui · Kiota · Microsoft.Extensions.Http.Resilience · SQLite · xUnit and NSubstitute · GitHub Actions

See [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) and [docs/BUILD_PLAN.md](docs/BUILD_PLAN.md).

## Run and test

```bash
make setup   # once: .NET SDK, MAUI Android workload, Android SDK, all under $HOME
make test    # Core tests, no emulator
make android # Android Debug APK
```

Details, and the Windows build, in [CONTRIBUTING.md](CONTRIBUTING.md).
