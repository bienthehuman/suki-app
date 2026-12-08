# ADR 0002: One codebase for Android handhelds and Windows packing stations

- Status: accepted
- Date: 2026-12-08

## Context

Picking happens on the floor with handhelds; packing happens at a station with a PC and a USB scanner. They could be two apps, or the Windows side could be the web app.

## Decision

One MAUI app targets Android and Windows, with one set of ViewModels. Layout adapts by window width (one pane under 900, two panes above), and input adapts by source (camera, wedge, manual) behind `IBarcodeSource`. iOS and macOS aren't built.

## Consequences

- The station gets the same idempotent retries, scan feedback and error classes as the handheld, for free.
- Windows builds need a Windows machine or runner; Linux and WSL build Android only.
- Layouts are tested at two sizes, and screenshots in screen PRs show both.
- Adding iOS later is a signing and testing job, not a rewrite.
