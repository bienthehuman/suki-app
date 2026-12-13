# ADR 0003: All logic in a plain .NET library with no MAUI references

- Status: accepted
- Date: 2026-12-08

## Context

MAUI code is slow to test: it needs an emulator or a device, and UI tests are flaky. Most of what can go wrong in this app (retries, keys, error classes, navigation after a 401) is logic, not pixels.

## Decision

`Warehouse.Core` is a plain `net10.0` library holding ViewModels, services and interfaces. `Warehouse.App` holds only XAML views, platform adapters and `MauiProgram`. Dependencies point one way: `App → Core → ApiClient`. A test fails the build if Core references `Microsoft.Maui.*`.

## Consequences

- ViewModel and service tests run in seconds on any OS, in CI on Ubuntu.
- Every platform feature needs an interface and an adapter (the table in ARCHITECTURE.md). That's a little more code, and it is where the seams for tests come from.
- The journey test (ADR 0008) can drive real ViewModels against a real API without a device.
