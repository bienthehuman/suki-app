# Prefer Microsoft's SDK in ~/.dotnet (see scripts/setup.sh) over a distro one.
DOTNET_ROOT ?= $(HOME)/.dotnet
ANDROID_HOME ?= $(HOME)/Android/Sdk
export DOTNET_ROOT ANDROID_HOME
export PATH := $(DOTNET_ROOT):$(PATH)
export DOTNET_CLI_TELEMETRY_OPTOUT := 1

.PHONY: setup build test journey fmt fmt-check client client-check android release-android clean

setup:      ## SDK, MAUI Android workload, Android SDK (once)
	scripts/setup.sh

build:      ## Core, ApiClient and tests (no MAUI)
	dotnet build tests/Warehouse.Core.Tests

test:       ## Core tests: fast, no emulator
	dotnet test tests/Warehouse.Core.Tests

journey:    ## against a running Suki: SUKI_BASE_URL=http://localhost:8280 make journey
	@test -n "$(SUKI_BASE_URL)" || { echo "Set SUKI_BASE_URL, e.g. http://localhost:8280 (make up in ../suki)"; exit 1; }
	dotnet test tests/Warehouse.Core.Tests --filter "FullyQualifiedName~.Journey."

fmt:        ## fix formatting
	dotnet format WarehouseApp.slnx

fmt-check:  ## what CI runs
	dotnet format WarehouseApp.slnx --verify-no-changes

client:     ## regenerate Warehouse.ApiClient from the Suki spec pinned in api-contract.json
	scripts/generate-client.sh

client-check: ## what CI runs: regenerate and fail on any difference
	scripts/generate-client.sh --check

# Release builds (ADR 0007). Signed with the release keystore when ANDROID_KEYSTORE is set
# (with ANDROID_KEY_ALIAS, ANDROID_KEYSTORE_PASSWORD and ANDROID_KEY_PASSWORD); else the debug key.
VERSION ?= 0.0.0
BUILD_NUMBER ?= 1
# Crash reports only when SENTRY_DSN is set (W14): the tagged release sets it, PR builds don't.
RELEASE_PROPS = -c Release -p:ApplicationDisplayVersion=$(VERSION) -p:ApplicationVersion=$(BUILD_NUMBER) \
	$(if $(SENTRY_DSN),-p:SentryDsn=$(SENTRY_DSN))
SIGNING = $(if $(ANDROID_KEYSTORE),-p:AndroidKeyStore=true -p:AndroidSigningKeyStore=$(ANDROID_KEYSTORE) \
	-p:AndroidSigningKeyAlias=$(ANDROID_KEY_ALIAS) -p:AndroidSigningStorePass=env:ANDROID_KEYSTORE_PASSWORD \
	-p:AndroidSigningKeyPass=env:ANDROID_KEY_PASSWORD)

release-android: ## trimmed release APK in artifacts/android
	dotnet publish src/Warehouse.App -f net10.0-android $(RELEASE_PROPS) \
		-p:AndroidSdkDirectory=$(ANDROID_HOME) $(SIGNING) -o artifacts/android

android:    ## Android Debug APK
	dotnet build src/Warehouse.App -f net10.0-android -p:AndroidSdkDirectory=$(ANDROID_HOME)

clean:
	dotnet clean WarehouseApp.slnx
