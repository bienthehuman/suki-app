# Build plan

> Status: **accepted** (2026-12-08). Starts now: Suki is past its v1 slices (2F.3 merged; only the demo video stands before its tag), so the warehouse endpoints, idempotency and the committed OpenAPI spec this app needs all exist.

## How we work

- **Docs are the source of truth.** A change in design updates the docs in the same PR.
- **One slice = one branch + one PR**, squash-merged. Each slice has a definition of done below. Ideas that come up mid-slice go to the [backlog](#backlog), never into the slice.
- **Plan around review checkpoints, not weeks.** Slices are grouped into review batches, ordered by risk and dependency. A batch ends with a gate.
- **Every PR lists "decisions to check"**: design calls made inside the slice. Only choices that are costly to reverse are asked about up front.
- **Every gate ends with an automated demo and a release tag** with the APK and Windows build attached. The demo is the journey test against a real Suki (ADR 0008).
- **Suki changes are Suki PRs**, listed [below](#suki-changes), never worked around in this app.
- **Conventional-commit PR titles.** No AI attribution in commits or PRs. Past clients stay anonymous.

## Suki changes

Small PRs in the Suki repo, each with its own tests, API changelog entry and docs. They wait on review there, so they go early.

| # | Change | Needed by | Why | Status |
|---|---|---|---|---|
| S1 | Device tokens expire 12 hours after they're issued (one shift), replacing the 30-day idle rule for device tokens. RBAC.md updated | 1.4 (test 5) | With no expiry in a shift, a 401 mid-session never happens for real (decision W3) | ✓ bienthehuman/suki#58, API 0.23.0, pinned here |
| S2 | A request ID on every response (`X-Request-Id`), in the problem body as `instance` on 5xx, and in the log line | 2C | The Bug class needs an error ID to match a crash report to the server log | ✓ bienthehuman/suki#63 (slice 3.3), API 0.25.0 |
| S3 | A test-only middleware that drops the connection after a response is committed, when `APP_ENV` is `local` or `demo` and the request carries `X-Test-Drop-Response: 1` | 2A.1 (test 6) | Shows the two projects' guarantees working together, on demand | ✓ bienthehuman/suki#58, API 0.23.0, pinned here |
| S4 | An optional `source` on the pick body (`camera`, `wedge`, `manual`; default `camera`), stored on the line and in the audit row | 2B.2 | Supervisors can see how often labels are keyed by hand (decision W19) | bienthehuman/suki (slice 3.4), API 0.24.0 |

## Phase 0: Foundation

### Batch 0A: design (this PR)

| Slice | Scope | Done when |
|---|---|---|
| 0.1 Design docs ✓ | Everything in `docs/`, `CLAUDE.md`, the PR template | Docs accepted, and every decision below answered or accepted as written |

### Batch 0B: walking skeleton

| Slice | Scope | Done when |
|---|---|---|
| 0.2 Repo and scaffold ✓ | The solution and four projects, `global.json`, `Directory.Build.props` (nullable, warnings as errors), repo hygiene files (see checklist), `scripts/setup.sh` for the MAUI workloads and Android SDK, the Core-has-no-MAUI test | `scripts/setup.sh && dotnet test` passes on a fresh clone; Android Debug builds on Linux |
| 0.3 API client ✓ | Kiota spike against Suki's spec, `api-contract.json` pin, generated client, drift check, `ApiProblemException`, the error classifier with its doc-match test, the HTTP pipeline (`ProblemDetailsHandler`, `AuthHandler`, resilience) | The client compiles and round-trips a problem body; every row of the error-classes table has a test; a POST without a key isn't retried |
| 0.4 CI and releases ✓ | Workflows: format, Core tests, signed trimmed Android release APK, Windows build on a Windows runner, the journey job booting Suki at the pinned tag. `main` protected; release on tag | All jobs green; the journey job logs in against the real API. The keystore is in the repo's secrets and signs locally; the first tagged Release is Gate 0's |
| 0.5 Login and shell ✓ | DI, Shell routes, login and logout, `SecureStorage`, server address setting, device name, design tokens and the style-guide page, app icon and splash | **Test 1** passes; the colour-token doc-match test passes; screenshots of login and the style guide on Android and Windows, light and dark (added by hand to the PR: no emulator image on the dev machine) |

**Gate 0 ✓:** tag `v0.1.0`: installable APK and Windows build that sign in to a Codespaces Suki. [Released](https://github.com/bienthehuman/suki-app/releases/tag/v0.1.0) 2026-12-14, the APK signed with the release key (checked with `apksigner`). Signing in from an installed build hasn't been tried yet; a fault found there ships as `v0.1.1`.

## Phase 1: PoC

### Batch 1A: the pick flow

| Slice | Scope | Done when |
|---|---|---|
| 1.1 My pick lists ✓ | Mine and Unassigned tabs, claim, pull to refresh, loading, empty and error states. `IdempotentAction` moved here from 1.2, because claim is the first POST | ViewModel tests for each state and for 409 `already-claimed` |
| 1.2 Pick a line ✓ | Pick list and pick line screens, Confirm pick, Unpick with confirm, manual entry, keep-awake | **Test 2**: the line updates and the web app shows the pick after one refresh. The journey checks it as the demo sales manager, through a web session, then unpicks the line |
| 1.3 Camera scanning ✓ | Compare the two libraries (spike notes in the PR), `IBarcodeSource` camera adapter, permission handling with a manual fallback, scan feedback | **Test 3**: wrong barcode gives red feedback and no API call. Permission denied offers manual entry. Scan speed on a real phone is still to be checked by hand |
| 1.4 Pack and resume ✓ | Pack and unpack with confirm, saving the route, 401 → login → resume | **Tests 4 and 5**. The journey test runs login → claim → pick every line → pack, and checks `packed` as a sales manager. Test 2 folded into it (Suki's sign-in limit); it ends by unpacking and unpicking, so it can run again on the same data |

**Gate 1 (PoC) ✓:** tests 1–5 green, the journey in CI, tag `v0.5.0`. [Released](https://github.com/bienthehuman/suki-app/releases/tag/v0.5.0) 2026-12-15 from `main` at 1.4's merge, every CI job green there (the journey ran its 4 tests, none skipped), the APK signed with the release key (checked with `apksigner`). Not checked by hand yet: scan speed on a real phone (1.3), and the TalkBack and Accessibility Insights pass the shell checklist asks for at each gate; a fault found there ships as `v0.5.1`.

## Phase 2: v1 (portfolio-ready)

| Batch | Slices |
|---|---|
| 2A Reliability | **2A.1 ✓** Pending actions in SQLite, the retry banner, retry after the app is killed, the resilience pipeline tuned; **test 6** in the journey, using S3. **2A.2 ✓** Stale data: refetch rules, the Gone class, cancel mid-pick; **test 7** in the journey |
| 2B Warehouse extras | **2B.1 ✓** Windows two-pane layout for packing stations. **2B.2 ✓** Keyboard-wedge scanning and the scan source sent to Suki (S4); **test 8**. **2B.3 ✓** Product cache and scan history. **2B.4 ✓** Cycle counts; **test 9** in the journey |
| 2C Polish | **2C.1 ✓** Settings: theme switch, sound and vibration switches, Sign out moved there. **2C.2 ✓** Accessibility: labels and announcements, layouts for 200% text, the Windows focus ring, `AccessibilityTests`, and the hand-check checklist in the PR template (the TalkBack and Accessibility Insights pass itself is by hand, before Gate 2). **2C.3 ✓** Background restore: the place kept on the device, reopened at launch within the shift (`Launch`, `RestoreTests`). **2C.4 ✓** Crash reports: Sentry in release builds given a DSN, Suki's Bug answers reported with the error ID from its request ID (S2), shown on screen (`CrashReportTests`) |
| 2D Ship it | **2D.1 ✓** **Test 10** as the daily drift job (`drift.yml`), one CI workflow per check for their badges, Core's coverage floor (85% of lines), the README with the two-clients diagram, the guarantees and their tests, and the run guide, checklists ticked. **2D.2** by hand: screenshots on Android and Windows, the demo video, the TalkBack and Accessibility Insights pass, then tag `v1.0.0` (with the `SENTRY_DSN` secret set) |

## Acceptance tests

| # | Scenario | Pass condition | Stage |
|---|---|---|---|
| 1 | Login with valid and invalid credentials | Token saved to secure storage / error shown; nothing stored on failure | PoC (0.5) |
| 2 | Scan the correct barcode and confirm | Line updates; the web app shows the pick within one refresh | PoC (1.2) |
| 3 | Scan the wrong barcode | Red feedback; no API call made | PoC (1.3) |
| 4 | All lines picked, then pack | Order shows `packed` in the web app | PoC (1.4) |
| 5 | 401 mid-session | Redirect to login; after login the user is back on the same pick list | PoC (1.4) |
| 6 | Network drops after the server records a pick; user taps Retry | Same idempotency key sent; server records one pick | v1 (2A.1) |
| 7 | A sales manager cancels the order in the web app while it is being picked | Next action gets 409; the app explains and goes back to the lists | v1 (2A.2) |
| 8 | Keyboard-wedge scan on Windows | Scan recognised without tapping any field first | v1 (2B.2) |
| 9 | Cycle count with differences | Suki's ledger gets `count` movements equal to the differences | v1 (2B.4) |
| 10 | API contract changes | Regenerated client fails to compile in CI before release | v1 (2D.1): `drift.yml` daily against Suki's `main`; renaming `qty_picked` in the spec fails Core's build |

## Decisions to check

Calls made in these docs. All accepted as written on 2026-12-08.

| # | Decision | Where | Why |
|---|---|---|---|
| W1 | Kiota generates the client (confirmed by the 0.3 spike) | ADR 0004 | Per-request headers for the `Idempotency-Key`, and Scramble emits OpenAPI 3.1 |
| W2 | .NET 10 LTS and MAUI 10; Android 8.0 (API 26) and Windows 10 1809 as minimums | ARCHITECTURE | Current LTS. `global.json` pins SDK 10.0.400 (feature band roll-forward); Ubuntu's packaged 10.0.1xx can't install workloads, so `make setup` installs Microsoft's. API 26 keeps the device matrix small while covering current rugged handhelds |
| W3 | Device tokens expire 12 hours after issue (Suki S1), instead of 30 days idle | ARCHITECTURE | A shift is the natural session, and it makes test 5 real |
| W4 | My pick lists has Mine and Unassigned tabs, with self-claim | FLOWS | Suki D7: warehouse users self-claim |
| W5 | After a matching scan the quantity defaults to what is left; the worker lowers it if the shelf is short | FLOWS | One scan per unit is unrealistic for a line of 24 sacks. Easy to change to "each scan adds one" |
| W6 | No unclaim; a manager reassigns instead | FLOWS | Suki has no unclaim endpoint. Backlog if pickers need it |
| W7 | A fifth error class, **Gone** (403/404 on a pick list) | RELIABILITY | A reassigned list answers 403, which none of the plan's four classes fit |
| W8 | Over-picking is a 422 `validation` on `qty`, and the stepper is capped at what is left | RELIABILITY | That is what Suki's `RecordPick` does; the plan expected a 409 |
| W9 | Shipping stays in the web app for v1 | FLOWS | Not in the plan's scope. Backlog |
| W10 | Device name is the model plus the first 8 characters of a per-install ID kept in `Preferences` | ARCHITECTURE | Readable in Suki's token list, unique per install, not secret |
| W11 | Cleartext HTTP only in Debug, only to `10.0.2.2` and `localhost` | ARCHITECTURE | Android's default, kept for release builds |
| W12 | sqlite-net-pcl, not EF Core | ARCHITECTURE | Three small tables; lighter and friendlier to trimming |
| W13 | BarcodeScanning.Native.Maui (ML Kit) is the camera library, chosen in slice 1.3 over ZXing.Net.Maui; Windows stations don't need a camera scanner | ARCHITECTURE | ML Kit's native decoder copes better with worn, angled and small 1D labels than managed ZXing, for 8 MB more APK. Scan speed on a real phone is still to be checked; the library sits behind `IBarcodeSource`, so swapping it is one adapter and one page |
| W14 | Sentry for crash reports from 2C, off in Debug, no personal data sent | ARCHITECTURE | Free tier is enough; sends the error ID only, never request bodies |
| W15 | The journey job boots Suki from the pinned tag with its Compose stack | ADR 0008 | Suki is public, so CI can check it out |
| W16 | The client is generated from a pinned Suki tag or commit; a scheduled job checks Suki's `main` | ADR 0004 | Bumping the contract is a deliberate PR |
| W17 | Windows ships as an unpackaged, self-contained zip, not MSIX | ADR 0007 | MSIX needs a trusted certificate. Unpackaged `SecureStorage` support is checked in 0.4 |
| W18 | One warehouse per user; the app shows the user's warehouse in the header | FLOWS | Suki already scopes warehouse staff to one warehouse |
| W19 | Manual entry is recorded on the server (Suki S4), not only in the local scan log | FLOWS | Otherwise supervisors can't see how often it happens, which the plan asks for |
| W20 | Repo name `suki-app`, product name **Suki Warehouse**, public on GitHub | README | Pairs with `suki` |
| W21 | The whole answer is read inside each attempt (`WholeAnswerHandler`, slice 2A.1) | RELIABILITY | Found building test 6: Kiota reads the body after the pipeline, so an answer cut off mid-body escaped unretried and unclassed. Suki's answers are small, so buffering costs nothing |
| W22 | A `Retry-After` over 5 seconds goes straight to Retry instead of being waited out | RELIABILITY | Waiting would outlast the 30-second budget and lose Suki's message |
| W23 | Unconfirmed actions are offered on My pick lists (Retry or Discard), one at a time, oldest first; older than 12 hours they're dropped, with a note in the scan history (2B.3) | RELIABILITY, FLOWS | One place to find them, whatever screen they came from, and never sent unasked. Reopening the exact line after a restart waits for 2C's background restore |
| W24 | A cancelled order shows the Gone state with its own message and the button back, rather than going back to the lists by itself | RELIABILITY, DESIGN_SYSTEM | The worker sees why the list vanished before it does. Spotted from the refetched list (`voided`, or the order `cancelled`), not from the 409's text |
| W25 | The screen on view fetches again on return from the background from 2A.2, not 2C | RELIABILITY | It's the stale-data rule, and cheap: a lifecycle event in Core. 2C keeps restoring the place after the process was ended |
| W26 | The two panes are the pick list and its open line (not the lists and a pick list) | FLOWS, DESIGN_SYSTEM | A station works through one order at a time: the lines stay in view while each is picked, and Pack sits under them. The detail is the same `PickLineViewModel` and form as the phone's line screen (ADR 0002) |
| W27 | After a 401 on a wide window, login brings the worker back to the list with the line as its own screen, not in the pane | ARCHITECTURE | The place is rebuilt from routes (1.4), which don't know about panes. Rare at a station, and nothing is lost; worth revisiting with 2C's restore |
| W28 | The wedge reads every key the window gets (Android's `DispatchKeyEvent`, Windows' `PreviewKeyDown` and `CharacterReceived`), not a hidden, always-focused `Entry` | FLOWS, ARCHITECTURE | A hidden field fights the barcode and quantity fields for focus and loses it on any tap; at the window level a scan works whatever has focus (test 8). A scan typed into a focused field still lands there too, but the scan replaces the field's text |
| W29 | Windows stations stay silent: no beep from the app | DESIGN_SYSTEM | The USB scanner beeps on every read, and the flash and the words say match or wrong item. A sound for a wrong item can come with 2C's sound settings |
| W30 | A pick saved before 2B.2 is sent again without a source, so Suki replays it under its key; every new pick sends one | RELIABILITY | Suki checks a replayed key's body: the same key with a source added would be refused, and the pick left unconfirmed |
| W31 | The product cache is fetched whole, in the background, when My pick lists first opens after a launch or a sign-in, and a miss is asked of `by-barcode` | ARCHITECTURE | A warehouse's catalogue is small (Suki's demo has 320 products, 4 pages), so one fetch a shift is cheap, and the lists never wait for it. Fetching on login alone would miss a launch with this shift's token still saved. A failed fetch keeps the old cache: it only names things |
| W32 | Scan history is its own screen, from My pick lists' toolbar, not part of Settings | FLOWS | Settings arrives with 2C; the history is useful now. Settings can link to it then |
| W33 | A wrong item flashes and says the plain message at once; the product's name replaces it when the cache or Suki has it | FLOWS, DESIGN_SYSTEM | Feedback must never wait on the network. From the cache the name is there before the screen redraws |
| W34 | Scan history stays on the device and is never sent to Suki | ARCHITECTURE | Suki already has each pick's source (S4) in its audit log; the wrong scans are the worker's own aid, and wiped with the shift |
| W35 | Cycle count opens from My pick lists' toolbar, at `//lists/count`, not a tab of its own | FLOWS | The app has one tab for now; a count is occasional work beside picking. A bottom tab can come with Settings in 2C if counts get frequent |
| W36 | One count at a time (scope `count`): a new count replaces an unconfirmed one | RELIABILITY | Counts are absolute: an older count sent after a newer one would set the stock back. The unconfirmed one is still offered on My pick lists until then |
| W37 | A blind count: the screen never shows Suki's on-hand quantity | FLOWS | Showing it invites counting to the number. Suki says the difference after Submit |
| W38 | Scanning a product already in the count adds 1; the number is set by hand for a box | FLOWS | Matches counting item by item with a scanner; a box is typed once instead of scanned 24 times |
| W39 | Settings opens from My pick lists' toolbar and takes over its Sign out | FLOWS | Sign out is rare and shouldn't sit one tap away on the screen used all shift; Settings is where people look for it. The toolbar stays at three items |
| W40 | The server address is read only in Settings: to change it, sign out | ARCHITECTURE | A token belongs to one server; changing it while signed in would leave a token another server can't read. The login screen already checks the address |
| W41 | Each feedback switch is shown only where the device does it (no Sound on Windows, no Vibration without a vibrator) | FLOWS, DESIGN_SYSTEM | A switch that does nothing is a broken control. A station with neither says why there's nothing to set |
| W42 | Scan feedback's patterns moved to Core (`ScanFeedback`); the app adapter only beeps and vibrates | ARCHITECTURE | The switches are tested in Core, and the patterns are the same on every platform |
| W43 | The navigation-bar title names the screen; in-page headings mark sections only, so a one-section screen has none | DESIGN_SYSTEM | Repeating the title as a heading in the page shows it twice. The TalkBack pass confirms the title is read on opening; if not, each screen gets a heading |
| W44 | Banners and field errors are announced as they appear, without moving focus | DESIGN_SYSTEM | A worker using a screen reader would otherwise never hear a wrong scan or a dropped answer. Moving focus would lose their place in the form |
| W45 | Tap targets are minimum sizes and button text wraps, never fixed heights | DESIGN_SYSTEM | At 200% text a 56 dp button cuts off "Back to my pick lists"; a taller button costs nothing |
| W46 | At launch the app reopens the last list and line, kept in `Preferences` with the account and time, unless it is older than 12 hours, another account's, or an unconfirmed action is waiting (that opens the lists); counts, Settings and the history aren't reopened, and on a wide window the line opens as its own screen (as W27) | ARCHITECTURE, FLOWS | The same resume as after a 401, so one path is tested. The Retry banner must stay in view. A half-done count is in memory only, so there's nothing to reopen |
| W47 | Sentry runs only in tag builds, from the `SENTRY_DSN` secret, not in PR builds; a Bug from Suki is reported by `ProblemDetailsHandler` (Core's `ICrashReports`), grouped by method, status, problem type and route | ARCHITECTURE, RELIABILITY | Test installs from PR artifacts shouldn't fill the project. One place sees every answer, so no ViewModel has to remember to report; grouping by route keeps one issue per bug, not per pick list |
| W48 | Test 10 is a daily job against Suki's `main` that opens an issue on a break, beside the pinned check on every PR; coverage is shown in the job summary with a floor, not a badge | ARCHITECTURE | The pin keeps PRs and releases reproducible; the daily job finds a breaking Suki change before anyone re-pins. A coverage badge needs a service or a badge branch; a floor in CI is what keeps it honest |

## Phase 0 baseline checklist

From the new-project playbook, adapted for a MAUI client. Ticked as slices land.

**Repo and GitHub**
- [x] README (what it is, stack, run, test), `.gitignore`, `.gitattributes`, `.editorconfig`, version pin (`global.json`) — 0.2. Badges land with CI in 0.4
- [x] `main` protected (ruleset "protect main"): PRs required, squash only, deletion and force-push blocked, strict required checks `core`, `android`, `windows`, `journey` — 0.4
- [x] `.github/pull_request_template.md` (summary, test plan, decisions to check, docs updated) — 0.1
- [x] CI on every PR: format, build, unit, journey against Suki, generated-client drift check, Android release and Windows builds — 0.3/0.4. Coverage is uploaded as an artifact, shown in the job summary and held at 85% of Core's lines — 2D.1
- [x] LICENSE, SECURITY.md, CONTRIBUTING.md, Dependabot (NuGet and Actions) — 0.2. CLAUDE.md (environment quirks) — 0.1

**Product shell**
- [x] App icon (SVG source), splash, app name and tagline, a title per screen, error and empty states — 0.5
- [x] Design system accepted before screens — 0.1
- [ ] UX states on every screen: loading, empty, error, offline, gone, confirm-destructive, toasts; sentence case; focus styles; show/hide on the password field — 0.5 onwards
- [ ] Accessibility: semantic descriptions and headings from the first screens; announcements, 200% text and `AccessibilityTests` — 2C.2; TalkBack and Accessibility Insights pass at each gate (Gate 1's still to do by hand); colour-token contrast test — 0.5 onwards
- [x] Form factors decided: phone portrait on Android, one or two panes on Windows — 0.1

**Backend and data** (the backend is Suki)
- [x] Device token auth, 401 handling, no tokens outside `SecureStorage` — 0.5. resuming the screen after a 401 — 1.4
- [x] Problem-details errors mapped to classes, request ID shown on Bug errors — 0.3/2C.4 (S2)
- [x] No secrets in the repo: the release keystore and its passwords are GitHub secrets (and a local copy outside the repo); PR and Debug builds use the debug key — 0.4
- [x] Local dev: one command to point the app at a local Suki (`make up` there) or a codespace, documented — 0.5. Debug builds fill in the local address; [CONTRIBUTING.md](../CONTRIBUTING.md#point-the-app-at-a-suki) covers phones and Codespaces

**Delivery**
- [x] Signed release builds from the skeleton, a GitHub Release per gate tag (ADR 0007) — 0.4. Released: `v0.1.0`, `v0.5.0`
- [x] Docs index, ADRs, conventions, this build plan with its backlog — 0.1

## Portfolio-ready checklist

- [x] Signed Android APK on GitHub Releases, with the server address set in the app's settings and a short guide for pointing it at a local or Codespaces copy of Suki — 0.4/0.5, the guide in the README (2D.1)
- [ ] 2–3 minute video: a phone picks an order, the web app updates, then a retry after a dropped connection shows no double count
- [x] README links to Suki and explains the shared contract, with one diagram of both clients and the API — 2D.1
- [ ] Screenshots and a short clip of the same app on an Android phone and on Windows
- [x] ADRs 0001–0008 accepted — 0.1
- [x] Coverage shown for `Warehouse.Core`; CI badges for the Android and Windows builds and the journey — 2D.1: coverage in the core job's summary with an 85% floor (no badge service), a badge per workflow

## Backlog

| Idea | Source | When |
|---|---|---|
| Ship from the packing station (`packed → shipped`) | W9 | After v1 |
| Unclaim a list (needs a Suki endpoint) | W6 | If pickers ask |
| Receive goods and transfers in the app | Suki has the endpoints | After v1 |
| Record returns in the app | Suki has the endpoints | After v1 |
| Windows UI smoke test (Appium or WinAppDriver) | ADR 0008 | 2C, if time allows |
| iOS build | ADR 0002 | Not planned |
| Offline mode | Non-goal | Never here; the offline-first project covers it |
| Push notifications, label printing, several warehouses per user | Non-goals | — |
