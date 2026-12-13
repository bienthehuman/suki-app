# ADR 0008: The automated demo is a ViewModel journey against a real Suki

- Status: accepted
- Date: 2026-12-08

## Context

The playbook says every gate ends with an automated demo that can be rerun at any time. On Suki that was Playwright. For MAUI, UI automation (Appium) is slow, needs emulators in CI and is flaky.

## Decision

The demo is a journey test in `Warehouse.Core.Tests/Journey`. CI checks out Suki at the pinned tag, boots it with Docker Compose and the demo seed, and drives the real ViewModels with fake platform adapters: log in, claim, scan, pick every line, pack. It then checks through the API, as a sales manager, that the order is `packed`. From 2A it also covers the dropped-response retry (test 6) and the cancel mid-pick (test 7). A Windows UI smoke test may follow in 2C.

Since 0.4 the CI job is `journey`: it checks Suki out at `api-contract.json`'s `ref`, runs `make up` and the demo seed, then `make journey` with `SUKI_BASE_URL` set. Locally it is the same command against `make up` in `../suki`.

## Consequences

- It proves both repos together, on every PR, without a device.
- It doesn't prove the XAML: bindings and layouts are covered by compiled bindings, screenshots in PRs and the manual pass at each gate.
- CI takes a few minutes longer, for the Suki stack to boot.
