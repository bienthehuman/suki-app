# Prefer Microsoft's SDK in ~/.dotnet (see scripts/setup.sh) over a distro one.
DOTNET_ROOT ?= $(HOME)/.dotnet
ANDROID_HOME ?= $(HOME)/Android/Sdk
export DOTNET_ROOT ANDROID_HOME
export PATH := $(DOTNET_ROOT):$(PATH)
export DOTNET_CLI_TELEMETRY_OPTOUT := 1

.PHONY: setup build test fmt fmt-check client client-check android clean

setup:      ## SDK, MAUI Android workload, Android SDK (once)
	scripts/setup.sh

build:      ## Core, ApiClient and tests (no MAUI)
	dotnet build tests/Warehouse.Core.Tests

test:       ## Core tests: fast, no emulator
	dotnet test tests/Warehouse.Core.Tests

fmt:        ## fix formatting
	dotnet format WarehouseApp.slnx

fmt-check:  ## what CI runs
	dotnet format WarehouseApp.slnx --verify-no-changes

client:     ## regenerate Warehouse.ApiClient from the Suki spec pinned in api-contract.json
	scripts/generate-client.sh

client-check: ## what CI runs: regenerate and fail on any difference
	scripts/generate-client.sh --check

android:    ## Android Debug APK
	dotnet build src/Warehouse.App -f net10.0-android -p:AndroidSdkDirectory=$(ANDROID_HOME)

clean:
	dotnet clean WarehouseApp.slnx
