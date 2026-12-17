# Contributing

## Requirements

- Linux or WSL2 for Core and Android; Windows for the Windows build.
- A JDK 17 (`sudo apt install openjdk-17-jdk-headless`).
- `make setup` once. It installs, under your home and without sudo: the .NET SDK pinned in `global.json` (into `~/.dotnet`), the MAUI Android workload, and the Android SDK (into `~/Android/Sdk`). A distro-packaged .NET such as Ubuntu's can't install workloads, so the Makefile prefers `~/.dotnet`.

On Windows, install the .NET SDK from `global.json` and run `dotnet workload install maui-windows maui-android`.

## Run it

```bash
make test       # Core tests: seconds, no emulator
make fmt        # fix formatting
make fmt-check  # what CI runs
make client     # regenerate the API client from the Suki spec pinned in api-contract.json
scripts/generate-client.sh --ref main                 # try Suki's main instead of the pin (what the drift job does)
scripts/generate-client.sh --spec-file ../suki/api/openapi.json  # try a Suki branch's spec before it merges
make android    # Android Debug APK
make release-android  # trimmed release APK in artifacts/android (debug-signed unless ANDROID_KEYSTORE is set)
SUKI_BASE_URL=http://localhost:8280 make journey  # the journey tests against a running Suki (make up in ../suki)
```

The Windows build (`dotnet build src/Warehouse.App -f net10.0-windows10.0.19041.0`) runs only on Windows.

## Point the app at a Suki

The app talks to a [Suki](https://github.com/bienthehuman/suki) API. The login screen has a **Server** field; it's remembered, along with the email.

| Where Suki runs | What to enter |
|---|---|
| Your machine (`make up` in the Suki repo), app in the Android emulator | Nothing: Debug builds fill in `http://10.0.2.2:8280`, the emulator's name for your machine |
| Your machine, app on a USB-connected phone | Run `adb reverse tcp:8280 tcp:8280`, then enter `http://localhost:8280` |
| Your machine, app on Windows | Nothing: Debug builds fill in `http://localhost:8280` |
| Codespaces | In the codespace's Ports tab, make **Suki API** (8280) public, then enter its address, e.g. `https://<name>-8280.app.github.dev` |

Sign in as Suki's demo warehouse user, `warehouse@suki.test` (password in Suki's README). Only warehouse staff can sign in on a device. Plain `http://` works only in Debug builds and only for `10.0.2.2` and `localhost`; Release builds need HTTPS (decision W11).

## Workflow

One slice per branch and PR, squash-merged. See [docs/CONVENTIONS.md](docs/CONVENTIONS.md) and [docs/BUILD_PLAN.md](docs/BUILD_PLAN.md).
