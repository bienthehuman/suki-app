#!/usr/bin/env bash
# One-time setup on Linux or WSL: the .NET SDK from global.json, the MAUI Android
# workload and the Android SDK, all under $HOME. No sudo.
#
# Distro-packaged .NET (Ubuntu's /usr/lib/dotnet) can't install workloads, so this
# uses Microsoft's SDK in ~/.dotnet. The Makefile prefers it.
set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"
dotnet_root="${DOTNET_ROOT:-$HOME/.dotnet}"
android_sdk="${ANDROID_HOME:-$HOME/Android/Sdk}"
export DOTNET_ROOT="$dotnet_root" PATH="$dotnet_root:$PATH" DOTNET_CLI_TELEMETRY_OPTOUT=1

command -v java >/dev/null || { echo "Install a JDK 17 first (sudo apt install openjdk-17-jdk-headless)." >&2; exit 1; }

echo "==> .NET SDK (global.json) into $dotnet_root"
installer="$(mktemp)"
curl -sSL https://dot.net/v1/dotnet-install.sh -o "$installer"
bash "$installer" --jsonfile "$root/global.json" --install-dir "$dotnet_root" --no-path
rm -f "$installer"

echo "==> MAUI Android workload"
(cd "$root" && dotnet workload install maui-android)

echo "==> Android SDK into $android_sdk"
(cd "$root" && dotnet build src/Warehouse.App/Warehouse.App.csproj -f net10.0-android \
    -t:InstallAndroidDependencies \
    -p:AndroidSdkDirectory="$android_sdk" -p:AcceptAndroidSdkLicenses=True -v:q)

cat <<MSG

Done. Add these to your shell profile:
  export DOTNET_ROOT="$dotnet_root"
  export PATH="\$DOTNET_ROOT:\$PATH"
  export ANDROID_HOME="$android_sdk"

Then: make test, make android
MSG
