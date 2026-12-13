# ADR 0007: Signed releases from the skeleton, and no backend to host

- Status: accepted
- Date: 2026-12-08

## Context

The playbook's main lesson from the last project: deploy in phase 0, because leaving it to the end blocked the portfolio goal. For a mobile app, "deployed" means an installable, signed release, and the classic late surprises are release-only: trimming breaking reflection, signing keys, cleartext rules, a Windows build nobody tried.

## Decision

From slice 0.4, CI builds a **signed, trimmed Android release APK** and an **unpackaged Windows build** on every PR, and each gate tag publishes both to a GitHub Release (`v0.1.0` at the skeleton). The backend isn't hosted: the app points at a local or Codespaces copy of Suki, as Suki ADR 0007 decided.

## Consequences

- Trimming and signing problems surface in the slice that causes them.
- A reviewer can install the app from any release. Using it needs a Suki instance; the README's run guide covers Codespaces, and the demo video covers the five-minute view.
- The Windows build isn't MSIX: it needs no trusted certificate, but has no auto-update. Fine for a portfolio.
