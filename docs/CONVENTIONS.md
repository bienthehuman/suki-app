# Conventions

> Status: **accepted** (2026-12-08).

## Code

- **Core has no MAUI references** (ADR 0003). A test fails the build if one appears.
- **ViewModels** live in `Warehouse.Core/ViewModels/<Area>/<Name>ViewModel.cs`, are `partial` and use CommunityToolkit.Mvvm source generators. Commands are `[RelayCommand]` async methods that take a `CancellationToken`.
- **Services** wrap the generated client: `IPickListService`, `IAuthService`, `ICountService`. ViewModels never call the generated client directly, so tests mock a small interface instead of Kiota's builders.
- **No business rules in the app.** Local checks (barcode match, quantity cap) only give early feedback; the server's answer always wins.
- **Every POST goes through `IdempotentAction`** ([RELIABILITY.md](RELIABILITY.md)). `IdempotentPostTests` reads Core's source and fails on a `PostAsync` that isn't inside a `RunAsync` with its key on the request. Login is the one exception.
- **Views** use compiled bindings (`x:DataType`) everywhere, and only the tokens in [DESIGN_SYSTEM.md](DESIGN_SYSTEM.md): no hex colours or font sizes in XAML outside `Resources/Styles`.
- **Nullable on, warnings as errors**, `dotnet format` in CI. `TreatWarningsAsErrors` includes the trimming analyzers in `Warehouse.App`.
- **Never edit `Warehouse.ApiClient` by hand.** Regenerate it ([CLAUDE.md](../CLAUDE.md) has the command).

## Tests

| Project or folder | Runs on | Purpose |
|---|---|---|
| `Warehouse.Core.Tests/Unit` | Any OS, no network | ViewModels, services, the error classifier, idempotent actions, the wedge parser |
| `Warehouse.Core.Tests/Docs` | Any OS | Doc-match tests: error classes, colour tokens and the flow table against the code |
| `Warehouse.Core.Tests/Journey` | CI with Suki in Docker | The ViewModels driven through a whole pick against a real Suki API (ADR 0008). Skipped without `SUKI_BASE_URL` |

- Each acceptance test is named after its number, e.g. `T3_wrong_barcode_shows_red_and_calls_nothing`, so the README can link to it.
- Every bug fix starts with a failing test.
- Tests that touch time use `IClock`; tests never sleep.

## Git and PRs

- Branches: `<type>/<slice>-<slug>`, e.g. `feat/1.2-pick-lists`, `docs/0.1-design-docs`.
- PR titles are conventional commits: `feat(picking): confirm a line with an idempotency key (#12)`. Squash-merge only.
- The PR template has a summary, a test plan, decisions to check, and the docs updated. Screen slices add screenshots on Android and Windows, light and dark.
- No AI attribution in commits or PRs. Past clients aren't named anywhere.

## Docs

- `docs/` is the source of truth. A design change updates the doc in the same PR.
- Tables that code depends on sit between `<!-- name:start -->` and `<!-- name:end -->` markers, and a test checks them against the code.
- A new hard-to-reverse decision gets an ADR: `docs/adr/NNNN-kebab-title.md` (context, decision, consequences).
- A change this app needs in Suki is listed in [BUILD_PLAN.md › Suki changes](BUILD_PLAN.md#suki-changes) and made by a PR in the Suki repo, never worked around here.
