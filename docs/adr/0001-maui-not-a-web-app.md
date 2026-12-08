# ADR 0001: A native MAUI app, not the web app on a phone

- Status: accepted
- Date: 2026-12-08

## Context

Suki's web app already has warehouse screens that work on a phone. A second client costs a second codebase. But warehouse work needs things a browser does badly: a fast camera scanner, keyboard-wedge scanners that type into whatever has focus, keeping the screen awake, vibration, a token that survives the browser clearing its storage, and a pending action that survives the app being killed.

## Decision

Build a native .NET MAUI app for warehouse staff. The web app keeps its warehouse screens for supervisors and for anyone at a desk.

## Consequences

- Device features are first-class: camera, vibration, keep-awake, `SecureStorage`, SQLite.
- It proves Suki's API-first design (Suki ADR 0005): a client in another language, generated from the same spec, obeys the same rules.
- Two clients to keep in step with the API. The generated client and the drift check (ADR 0004) make a contract change fail a build rather than a picker.
- Distribution is an APK and a Windows zip, not a URL.
