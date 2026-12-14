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
make android    # Android Debug APK
make release-android  # trimmed release APK in artifacts/android (debug-signed unless ANDROID_KEYSTORE is set)
SUKI_BASE_URL=http://localhost:8280 make journey  # the journey tests against a running Suki (make up in ../suki)
```

The Windows build (`dotnet build src/Warehouse.App -f net10.0-windows10.0.19041.0`) runs only on Windows.

The app talks to a [Suki](https://github.com/bienthehuman/suki) API: run it locally with `make up` in that repo, or open it in Codespaces. Pointing the app at it lands with login in slice 0.5.

## Workflow

One slice per branch and PR, squash-merged. See [docs/CONVENTIONS.md](docs/CONVENTIONS.md) and [docs/BUILD_PLAN.md](docs/BUILD_PLAN.md).
