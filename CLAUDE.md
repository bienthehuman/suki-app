# Suki Warehouse: notes for coding agents

Read [docs/README.md](docs/README.md) first. The docs are the source of truth; update them in the same PR when the design changes. The API is Suki's (`../suki`, or github.com/bienthehuman/suki); its rules win.

## Environment quirks

- **Dev machine is WSL2 (Ubuntu) on Windows.** Linux builds and tests Core and the Android target only. The Windows target builds on the Windows host or the CI Windows runner.
- **Use the SDK in `~/.dotnet`** (10.0.404, from `make setup`), not Ubuntu's `/usr/lib/dotnet` (10.0.115): the distro SDK can't install workloads and doesn't satisfy `global.json`. The Makefile sets `DOTNET_ROOT` and `PATH`; outside it, `export DOTNET_ROOT=~/.dotnet PATH=~/.dotnet:$PATH`.
- **Android SDK** is in `~/Android/Sdk` (`ANDROID_HOME`); pass `-p:AndroidSdkDirectory=$HOME/Android/Sdk` to raw `dotnet build` calls. An Android build takes about a minute; prefer `make test` while working on Core.
- **Warnings are errors** (`Directory.Build.props`), including code-style rules from `.editorconfig`. Run `make fmt` before committing.
- **The API client is generated** (Kiota, a local dotnet tool in `dotnet-tools.json`) from the Suki spec pinned in `api-contract.json`. `make client` fetches that spec into `contract/openapi.json` and rewrites `src/Warehouse.ApiClient/Generated/`. To use a new endpoint, add its path to `include` there. To follow a Suki API change, bump `ref` and `apiVersion` in their own PR.
- **Errors never reach Kiota's generated error types:** `ProblemDetailsHandler` throws `ApiProblemException` with its `ErrorClass` first. Catch that, and switch on `Class`.
- **Journey tests** (`tests/Warehouse.Core.Tests/Journey`, `[JourneyFact]`) are skipped unless `SUKI_BASE_URL` is set. Locally: `make up` in `../suki`, then `SUKI_BASE_URL=http://localhost:8280 make journey`. They use Suki's demo `warehouse@suki.test`, and `sales_manager@suki.test` through a web session (`WebSession`) to check what the web app sees; sign in once per test, as Suki allows 5 sign-ins a minute per email, so running the whole journey twice within a minute hits the limit. The journey classes share one xUnit collection, so they run one at a time on the shared demo lists. The pick journey (tests 2, 4–7) unpacks and unpicks what it did, then cancels the order as the sales manager (test 7). A cancel can't be undone, so each run uses up one demo list; when Suki runs out of fresh ones, `make fresh` in `../suki` reseeds it.
- **The release keystore** is at `~/.config/suki-warehouse/signing/release.keystore`, with its alias and passwords in `release.env` beside it (both mode 600, outside the repo), and in the repo's four `ANDROID_*` secrets. Never commit either file, print the passwords, or replace the keystore: a new key can't update installed apps. To sign locally: `set -a; . ~/.config/suki-warehouse/signing/release.env; set +a; ANDROID_KEYSTORE=~/.config/suki-warehouse/signing/release.keystore make release-android`.
- **A release APK build takes about 5 minutes** (`make release-android`); leave it to CI unless you're changing trimming or signing.
- **Package versions are central** in `Directory.Packages.props`; `PackageReference` elements carry no `Version`.
- **Android emulator** runs on the Windows host, not in WSL. Reach it from WSL with `adb connect` (details land with 0.2). From the emulator, the host's `localhost` is `10.0.2.2`.
- **Suki locally:** `make up` in `../suki` serves the API on `127.0.0.1:8280` and the web app on 8281. Demo logins are in Suki's README. The API allows 5 sign-ins a minute per email, so tests sign in once and reuse the token.
- **Device tokens** can only be minted by `warehouse` users.

## Rules

- `Warehouse.Core` never references MAUI. Platform features are interfaces in Core with adapters in App.
- Every POST goes through `IdempotentAction`. Never make a new key for a retry.
- Never edit `Warehouse.ApiClient` by hand; regenerate it.
- Never add AI attribution to commits or PRs. Past clients are never named.
- One slice per branch and PR, with "decisions to check" in the PR body.
- A change the app needs in Suki goes in a Suki PR (BUILD_PLAN.md › Suki changes), not a workaround here.
