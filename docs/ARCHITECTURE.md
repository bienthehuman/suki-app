# Architecture

> Status: **accepted** (2026-12-08). Items marked **(decision)** are listed in [BUILD_PLAN.md › Decisions to check](BUILD_PLAN.md#decisions-to-check).

## Shape

Suki Warehouse is the second client of the [Suki](https://github.com/bienthehuman/suki) API. Warehouse staff use it to pick, pack and count stock. It holds **no business rules**: every rule lives in Suki's `/api/v1` (Suki ADR 0005), and this app gives fast feedback, then waits for the server's answer.

```mermaid
flowchart LR
    subgraph clients[Two clients, one contract]
        web[Suki web app<br/>React, cookie session]
        app[Suki Warehouse<br/>.NET MAUI, device token]
    end
    spec[(api/openapi.json<br/>in the Suki repo)]
    api[Suki API<br/>Laravel /api/v1]
    db[(Stock ledger,<br/>orders, pick lists)]
    web -->|HTTPS| api
    app -->|HTTPS + Idempotency-Key| api
    api --> db
    spec -. generates .-> client[Warehouse.ApiClient]
    client --> app
```

One codebase targets two form factors (ADR 0002):

| Target | Where | Input | Layout |
|---|---|---|---|
| Android | Handhelds and phones on the floor | Camera, or the handheld's built-in scanner as a keyboard wedge | One pane |
| Windows | Packing stations | USB scanner (keyboard wedge), mouse, keyboard | Two panes: list and detail |

iOS and macOS aren't built. Nothing in `Warehouse.Core` stops them, but they need Apple signing and add nothing to the story.

## Projects and the dependency rule

```
WarehouseApp.slnx
  src/Warehouse.ApiClient/     Generated client and DTOs. No hand-written code except the generator config
  src/Warehouse.Core/          ViewModels, services, interfaces. Plain net10.0, no MAUI references
  src/Warehouse.App/           MAUI: XAML views, Platforms/, MauiProgram.cs, platform adapters
  tests/Warehouse.Core.Tests/  Unit tests, plus the journey test against a real Suki API
```

**Dependencies point one way: `App → Core → ApiClient`.** Core never references MAUI (ADR 0003). Anything platform-shaped is an interface in Core with an adapter in App:

| Interface in Core | Android / Windows adapter in App | Test double |
|---|---|---|
| `ITokenStore` | `SecureStorage` (Keystore / DPAPI) | In-memory |
| `IBarcodeSource` | The camera scanner page (`CameraBarcodeSource`), asking for the permission first. Windows has none (`NoBarcodeSource`, decision W13). The wedge (`KeyboardWedge`, fed every key by `MainActivity` on Android and `WedgeKeys` on Windows) and typed codes feed the ViewModels' `Receive` directly | Answers from a queue |
| `INavigator` | Shell routes (`ShellNavigator`) | Records the routes |
| `IDialogs` | The confirm sheet (a platform alert for now) | Answers as told, records the question |
| `ISessionExpiry` | None: Core's `SessionResume` keeps the screen (`Workplace`) and goes to `//login` through `INavigator`, which skips it if login is already showing | The real one, on the recording navigator |
| `IPlatformInfo` | Device model (computer name on Windows), app version, the Debug default server | Fixed values |
| `IFeedbackDevice` | Beep (Android's tone generator; none on Windows, decision W29) and vibration (`DeviceFeedback`). Core's `ScanFeedback` (the `IFeedback` ViewModels use) plays the patterns and follows Settings' Sound and Vibration switches. The flash is the page's, from the ViewModel's `Flashed` event | Records the calls; ViewModel tests record `IFeedback` instead |
| `IThemeSwitch` | `Application.UserAppTheme` (`MauiThemeSwitch`), applied at launch and when Settings changes it | Records the themes |
| `IAppSettings` | `Preferences` (server address, last email, install ID and, from 2C.1, theme, sound and vibration) | In-memory |
| `IClock` | System clock | Fixed |
| `ILocalStore` | SQLite file in `FileSystem.AppDataDirectory` (2A.1); until then Core's `InMemoryLocalStore` | `InMemoryLocalStore` |
| `IScreenAwake` | `DeviceDisplay.KeepScreenOn` (`DisplayScreenAwake`). Core's `KeepAwake` counts the screens holding it | Records the changes |

A test fails the build if `Warehouse.Core` gains a reference to any `Microsoft.Maui.*` assembly.

## Stack

| Concern | Choice | Note |
|---|---|---|
| Framework | .NET 10 (LTS) and MAUI 10, C# 14 | `global.json` pins the SDK; `Directory.Packages.props` pins packages centrally |
| Navigation | Shell, XAML views with compiled bindings (`x:DataType`) | Compiled bindings are needed for trimming |
| MVVM | CommunityToolkit.Mvvm | `[ObservableProperty]`, `[RelayCommand]` source generators |
| UI helpers | CommunityToolkit.Maui | Toasts, snackbars, converters |
| DI, config, logging | `MauiProgram` + `Microsoft.Extensions.*` | Same patterns as ASP.NET Core |
| HTTP | `IHttpClientFactory` + `Microsoft.Extensions.Http.Resilience` | Timeouts and retries set in one place ([RELIABILITY.md](RELIABILITY.md)) |
| API client | Generated with **Kiota** (decision W1) from Suki's `api/openapi.json`, pinned in `api-contract.json` | Confirmed in 0.3: per-request headers for the `Idempotency-Key`, and OpenAPI 3.1. Only the warehouse endpoints are generated. Its per-operation error types are bypassed: `ProblemDetailsHandler` maps every problem once |
| Token storage | `SecureStorage` | Never `Preferences` |
| Local storage | **sqlite-net-pcl** (decision W12) | Product cache, scan history, pending actions. A cache, not offline mode (ADR 0006) |
| Camera scanning | **BarcodeScanning.Native.Maui** (decision W13): Google ML Kit on Android, chosen over ZXing.Net.Maui in slice 1.3 | Behind `IBarcodeSource`, so the other can replace it. Android only; Windows stations use a wedge scanner. It adds 9.9 MB to the release APK (ZXing: 1.9 MB), half of it the x86_64 copy of the decoder |
| Tests | xUnit + NSubstitute | Core only. No emulator needed |
| Crash reporting | Sentry (`Sentry.Maui`), from slice 2C.4 (decisions W14, W47) | Release builds given a DSN only. Sends crashes and Suki's Bug answers with the error ID; see [Crash reports](#crash-reports) |
| CI | GitHub Actions | Ubuntu for Core tests and Android; a Windows runner for the Windows build |

## Configuration and environments

- **Server address** is a field on the login screen, and shown read only in Settings (decision W40): local, Codespaces, or any host. It's stored in `Preferences`. `ServerAddress.TryParse` tidies what's typed: a bare host gets `https://`, and a trailing `/api/v1` is dropped. To change it, sign out and enter another on the login screen. Debug builds fill in a local Suki: `http://10.0.2.2:8280` on Android, `http://localhost:8280` on Windows. [CONTRIBUTING.md](../CONTRIBUTING.md#point-the-app-at-a-suki) has the run guide.
- **Android emulator:** the host machine's `localhost` is `10.0.2.2`. Android blocks cleartext HTTP, so Debug builds allow it for `10.0.2.2` and `localhost` only, through a debug-only network security config. Release builds are HTTPS-only (decision W11).
- **Codespaces** forwards the API on HTTPS. The forwarded port must be public for the app to reach it; the run guide says how.

## Authentication

1. Login calls `POST /api/v1/auth/tokens` with `email`, `password` and `device_name`. The device name is the model (the computer name on Windows) plus the first 8 characters of a per-install ID, made on first launch and kept in `Preferences` (decision W10), e.g. `Pixel 8 (3f9a0c1e)`. Suki keeps one token per device name, so signing in again on a device replaces its token. Only `warehouse` users can mint tokens (Suki D10).
2. The token goes to `SecureStorage`.
3. `AuthHandler : DelegatingHandler` adds `Authorization: Bearer …` to every request.
4. On 401 it clears the token and tells `ISessionExpiry`: Core's `SessionResume` **keeps the screen the worker was on** and goes to the login page. Signing in again as the same person rebuilds it, one push at a time (`//lists`, `pick?id=`, `line?id=&line=`), so each screen fetches its list afresh. Anyone else signing in starts at the lists. An action whose answer was a 401 keeps its key (the Auth class), so confirming it again after login can't count twice.
5. Logout asks first (the confirm sheet), calls `DELETE /api/v1/auth/tokens/current`, then wipes the token, the scan history and the pending actions. Another account signing in on the device wipes the pending actions and the scan history too. Without a connection it still wipes them: the token dies on Suki within the shift anyway. The product cache stays (it isn't per user), and is fetched again after the next sign-in.

On launch, a device still holding a token goes straight to `//lists`; otherwise it opens on login.
6. Device tokens expire **12 hours after they're issued**, one shift (decision W3, Suki change S1). Today Suki expires them after 30 days without use, so expiry would never happen in a demo.

Login is never retried automatically.

## Local storage

SQLite holds three things, and none of them makes a pick count:

| Table | Holds | Lifetime |
|---|---|---|
| `products` | Barcode (trimmed, in capitals, as Suki compares them), SKU, name, unit and, from 2B.4, Suki's product id for a cycle count (a row cached before then has none, and the count asks `by-barcode` for it). Held in memory too (`ProductCache`), so a wrong item is named with no request | Fetched whole (`GET /products`, 100 a page, at most 100 pages) in the background when My pick lists first opens after a launch or a sign-in, replacing the cache only if every page came; a code it lacks is asked of `GET /products/by-barcode/{code}` and added (decision W31) |
| `scan_log` | Each scan on the picking screens: time, code, source (`camera`, `wedge`, `manual`), outcome (`Matched`, `WrongItem`, `NotOnList`, `AlreadyPicked`) and a line in the worker's words naming the line and order. Also a note for each unconfirmed action dropped after 12 hours (`Dropped`, decision W23). Shown on Scan history (`ScanHistory`) | The current shift; wiped on sign-out and when another account signs in. Never sent to Suki |
| `pending_actions` | `scope` (the action, e.g. `pick:42:7`), `key` (its `Idempotency-Key`), `body`, `label` (the action in the worker's words) and `created_at`. From 2A.1 | Until a definite answer, sign-out, or 12 hours ([RELIABILITY.md](RELIABILITY.md#one-key-per-user-action)) |

The pending action survives the app being killed. On the next launch My pick lists offers to retry it with the **same key**; it never sends it without asking, because the user may already have moved on. `SqliteLocalStore` (Core, sqlite-net) is registered by the app with its file in `FileSystem.AppDataDirectory`; without it, Core keeps pending actions in memory.

## Screen state

The current place (pick list id, line id) is saved by each screen as it appears, in Core's `Workplace`. After a 401 and login the app restores it and **refetches** the pick list (slice 1.4, test 5). It never shows a cached list as current (see [FLOWS.md › Stale data](FLOWS.md#stale-data)). Back from the background, the screen on view fetches again (2A.2, [RELIABILITY.md › Stale data](RELIABILITY.md#stale-data)).

The place is also kept on the device (`IAppSettings.Place`, in `Preferences`), with who was signed in and when, so a launch after Android ended the process in the background goes back to it (2C.3). Core's `Launch` decides the first screen: not signed in, login, and signing in again as the same person returns to the place; signed in, the place's routes, each screen fetching its list again. The place isn't reopened when it is older than one shift (12 hours), when it was kept by another account, or when an action Suki never confirmed is waiting: that opens the lists, where Retry is offered and opens its pick list (2A.1, W23). Sign-out forgets it. A cycle count, Settings and the scan history aren't places: the app reopens on the lists under them (W46).

## Crash reports

Core's `ICrashReports` (no-op by default) takes each Bug answer from Suki, reported once by `ProblemDetailsHandler`: a title like `500 server-error on POST /api/v1/pick-lists/{id}/claim` (`BugReport`, ids and barcodes replaced so reports group by route), and tags for the error ID, status, problem type and route. The App's `SentryCrashReports` sends it to Sentry, whose MAUI SDK also catches crashes on both platforms.

Sentry is on only in a Release build given a DSN at build time (`-p:SentryDsn=`, written into the assembly's metadata). The tag build passes the `SENTRY_DSN` secret (`make release-android SENTRY_DSN=…`, and the Windows publish); PR builds and Debug have none and send nothing. Nothing personal leaves the device: `SendDefaultPii` off, no screenshots, no text or titles in breadcrumbs, no HTTP breadcrumbs or bodies, and the device's and PC's names and the user cleared before sending (W14). Bugs that Core raises itself, such as an answer with no pick list, aren't reported yet; they surface as the same message, without an ID.

## Builds and releases

- **Android:** every PR builds the trimmed release APK (`make release-android`, debug-signed), so trimming and release-only problems fail in the PR that causes them; every trim warning is shown and is an error. A tag build signs it with the release keystore from GitHub secrets (`ANDROID_KEYSTORE_BASE64`, `ANDROID_KEY_ALIAS`, `ANDROID_KEYSTORE_PASSWORD`, `ANDROID_KEY_PASSWORD`) and fails without them; debug signing is never used for a release. It also passes `SENTRY_DSN`, if that secret is set, for [crash reports](#crash-reports). The release certificate is `CN=Suki Warehouse, OU=Portfolio, O=bienthehuman`, SHA-256 `00:5B:5A:99:A0:D6:CE:0A:A8:37:22:4C:0A:F3:7C:2B:8B:45:5A:96:DD:6A:D2:D6:37:06:20:FA:D6:8B:37:23`, valid until 2054. `apksigner verify --print-certs` on a released APK should show it.
- **Windows:** an unpackaged, self-contained build, zipped (decision W17). MSIX needs a trusted signing certificate, which a portfolio project doesn't have.
- **Releases:** each gate's tag (`v0.1.0`, `v0.5.0`, `v1.0.0`) runs `release.yml`, which attaches the APK and the Windows zip to a GitHub Release (ADR 0007). The tag sets the display version; the run number is the Android version code.
- **CI** is four workflows of one job each, so each has its own badge, and the jobs are `main`'s required checks: `core.yml` (format, the pinned-client drift check, Core tests, and Core's coverage, at least 85% of lines, `scripts/coverage.py`), `android.yml`, `windows.yml`, and `journey.yml` (Suki booted at the pinned commit with its demo seed, then `make journey`).
- **Drift** (`drift.yml`, test 10): daily, and by hand for any Suki ref, the client is generated from Suki's spec on `main` instead of the pin (`scripts/generate-client.sh --ref main`), and Core and its tests must compile and pass. The job summary says whether the spec moved since the pin; a scheduled failure opens an issue, one at a time. `--spec-file` tries a spec from disk, e.g. a Suki branch's, the same way.
- **Backend:** none to host. The app points at a local or Codespaces copy of Suki (Suki ADR 0007).
