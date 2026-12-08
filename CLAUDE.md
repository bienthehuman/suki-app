# Suki Warehouse: notes for coding agents

Read [docs/README.md](docs/README.md) first. The docs are the source of truth; update them in the same PR when the design changes. The API is Suki's (`../suki`, or github.com/bienthehuman/suki); its rules win.

## Environment quirks

- **Dev machine is WSL2 (Ubuntu) on Windows.** Linux builds and tests Core and the Android target only. The Windows target builds on the Windows host or the CI Windows runner.
- **.NET SDK 10.0.115** at `/usr/lib/dotnet`. MAUI workloads and the Android SDK are not installed yet; `scripts/setup.sh` (slice 0.2) will install them. Java 17 is installed.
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
