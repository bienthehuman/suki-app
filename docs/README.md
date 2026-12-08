# Docs

| Doc | What it covers |
|---|---|
| [BUILD_PLAN.md](BUILD_PLAN.md) | Slices, review batches, gates, acceptance tests, Suki changes, **decisions to check**, backlog |
| [ARCHITECTURE.md](ARCHITECTURE.md) | Shape, projects and the dependency rule, stack, auth, local storage, builds and releases |
| [FLOWS.md](FLOWS.md) | Screens, the picking flow, actors × steps, correction paths, scanning sources, cycle counts, device concerns |
| [RELIABILITY.md](RELIABILITY.md) | Error classes, which calls retry, one idempotency key per user action, stale data |
| [DESIGN_SYSTEM.md](DESIGN_SYSTEM.md) | Tokens (shared with Suki), type, touch sizes, scan feedback, components, UX states, accessibility |
| [CONVENTIONS.md](CONVENTIONS.md) | Code, tests, git and docs conventions |
| [adr/](adr/) | Architecture decision records 0001–0008 |

The API contract itself lives in the Suki repo: [API.md](https://github.com/bienthehuman/suki/blob/main/docs/API.md) and `api/openapi.json`.
