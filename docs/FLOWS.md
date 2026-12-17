# Flows

> Status: **accepted** (2026-12-08). Every step was walked through for each actor who can touch it, in the app or in the Suki web app, as the playbook asks. Items marked **(decision)** are in [BUILD_PLAN.md › Decisions to check](BUILD_PLAN.md#decisions-to-check).

## Screens

| Screen | Stage | Route | What it does |
|---|---|---|---|
| Login | PoC | `//login` | Email, password (with show/hide), server address. Remembers the email and address |
| My pick lists | PoC | `//lists` | Two tabs: **Mine** (`assigned=me&status=open`) and **Unassigned** (`assigned=none&status=open`, so voided lists stay out), with a claim button on each row (decision W4). 25 a page, the next loaded near the end. **Cycle count**, **Scan history** and **Settings** (with Sign out, 2C.1) in the toolbar. An action Suki never answered is offered here with **Retry** and **Discard** (2A.1) |
| Pick list | PoC | `//lists/pick?id=` | Lines with SKU, name, `picked / to pick`; a picked line turns `AccentSoft`. Opened by tapping a list in Mine (Unassigned lists are claimed first). Pack when every line is done (1.4). From 900 wide (a Windows station) two panes: the lines, 360 wide, and the open line beside them, in place of the pick line screen; a scan opens the matched line there, and **Next line** moves within the pane (2B.1) |
| Pick line | PoC | `//lists/pick/line?id=&line=` | The line to pick: big SKU and quantity left, barcode (typed in 1.2, scanned from 1.3), stepper, Confirm pick, Unpick. A done line offers **Next line** (the next one still to pick, replacing this screen so Back returns to the list) or **Back to the list** |
| Scanner | PoC | modal | Full-screen camera; returns the first code it reads |
| Pack confirmation | PoC | sheet | "Pack order SO-2026-000123? 4 lines, 38 units." |
| Cycle count | v1 (2B.4) | `//lists/count` | Scan or type each product, set the counted quantity, submit the count. Opened from **Cycle count** in My pick lists' toolbar (decision W35) |
| Scan history | v1 (2B.3) | `//lists/history` | This shift's scans on the device, newest first: the time, what came of the scan ("Wrong item for SKU-2 on SO-5: RICE-205, Rice 25 kg"), the code and how it was scanned, with a word for match or check. A count above: "12 scans this shift, 2 wrong items." Opened from **Scan history** in My pick lists' toolbar (decision W32) |
| Settings | v1 (2C.1) | `//lists/settings` | Theme (same as the device, light or dark), applied as it's picked. Scan feedback: **Sound** and **Vibration** switches, each shown only where the device does it, and **Try it**; a station with neither says the scanner beeps and the screen flashes. A link to Scan history. The account: the email signed in and the server, read only, with **Sign out** (it asks first). The version. Opened from **Settings** in My pick lists' toolbar, which replaced Sign out there (decisions W39–W42) |
| Style guide | 0.5, Debug only | `styleguide` | Tokens, type, components, UX states, with a light/dark switch. Opened from a Debug-only link on the login screen |

## Picking, step by step

The app checks a scanned code first for instant feedback, but **a line counts as done only after Suki confirms it**.

1. **Open my pick lists.** The app fetches `GET /pick-lists?assigned=me&status=open`. Pull to refresh; refetched on every return to the screen and every switch of tab. If a refresh fails, the last good lists stay on screen marked *not current*, with **Retry**.
2. **Claim (optional).** From Unassigned, `POST /pick-lists/{id}/claim` with an `Idempotency-Key`. Success switches to Mine, which shows the list. 409 `already-claimed` means someone was faster: say so and refresh Unassigned. A dropped answer offers **Retry**, which sends the same key, so the list can't be claimed twice. Claiming a list you already have is a no-op on Suki's side.
3. **Open a list.** `GET /pick-lists/{id}` gives lines with barcodes. It is fetched again on every visit to the list or line screen. The screen stays awake (`DeviceDisplay.KeepScreenOn`) while a list or one of its lines is open; Core's `KeepAwake` counts the screens holding it, so moving between them never lets it sleep.
4. **Pick a line.** The worker taps a line, or simply scans: **Scan barcode** on the list screen opens the line whose barcode matches, already checked, so the next tap is Confirm pick. A code no line has gets the wrong-item feedback, named the same way ("Wrong item: RICE-205 isn't on this list."); a code whose line is already picked says so. Neither opens anything. Every scan on both screens goes in the scan history.
5. **Scan.** From any source (camera, wedge, manual). The app compares the code with the line's barcode:
   - match → green flash, beep, quantity defaults to what's left (decision W5);
   - no match → red flash, "Wrong item: that is RICE-205, not SKU-101.", **no pick sent** (test 3). The flash and a plain message ("that barcode isn't SKU-101") come at once; the product cache names the item, or Suki's `GET /products/by-barcode` when the cache doesn't know it ("no product in Suki has that barcode" on a 404). Offline, the plain message stays (decision W33).
6. **Confirm pick.** `POST /pick-lists/{id}/lines/{line}/pick` with `{barcode, qty}` and an `Idempotency-Key`. The line shows *Sending…* until Suki answers, then shows the returned pick list. The first pick moves the order to `picking` in Suki. A dropped answer offers **Retry** with the same key; changing the quantity first makes it a new action with a new key. A Rejected answer shows Suki's detail (for a 422 `validation`, the `qty` message) and fetches the list again.
7. **Pack.** When every line is `qty_picked = qty_to_pick`, **Pack order** appears at the bottom of the list. Confirm sheet, then `POST /orders/{id}/pack` with a key. The order shows `packed` in the web app on its next refresh (test 4). A packed list leaves Mine (it is no longer `open`), so **Unpack this order** is offered on the same screen, with **Back to my pick lists**. Its lines show the order is packed and offer no pick or unpick. A 422 on `lines` (someone unpicked meanwhile) or a 409 shows Suki's message and fetches the list again.

Shipping (`packed → shipped`) stays in the web app for v1; see the backlog.

## Actors × steps

Who can do what to a pick list while a picker is working on it, and what the picker's app does about it.

<!-- actor-steps:start -->
| Step | Picker (app) | Another picker (app) | Sales manager (web) | Admin (web) | Customer or sales rep (web) | What the picker's app does |
|---|---|---|---|---|---|---|
| Claim an unassigned list | ✓ | ✓, first one wins | Assigns instead | Assigns instead | — | Loser gets 409 `already-claimed`, refresh |
| Reassign a claimed list | — | — | ✓ until packed | ✓ until packed | — | Next action gets 403: **Gone**, back to lists |
| Pick a line | ✓ assigned picker only | 403 | — (D16) | — (D16) | — | — |
| Unpick a line | ✓ before packing | 403 | — | — | — | — |
| Pack | ✓ any warehouse staff | ✓ | — | — | — | Next action gets 409 `invalid-transition`, refresh |
| Unpack | ✓ any warehouse staff | ✓ | — | — | — | Refresh shows the list open again |
| Cancel the order | — | — | ✓ while picking or packed | ✓ while picking or packed | Only before picking starts | Next action gets 409 `invalid-transition`: "This order was cancelled." Back to lists (test 7) |
| Deactivate the picker | — | — | — | ✓ | — | Next request gets 401; login fails with the account's message |
| Token expires (12 h) | — | — | — | — | — | 401: login, then back to the same list (test 5) |
<!-- actor-steps:end -->

Walking it through raised three changes to the original plan:

- **Reassignment** needs its own error class (**Gone**, 403/404). It is in [RELIABILITY.md](RELIABILITY.md) (decision W7).
- **Over-picking** is a 422 on `qty`, not a 409 (decision W8).
- **Cancellation while picking** can't come from the customer: Suki only lets them cancel before picking starts. A manager's cancel is the realistic case and the one test 7 uses.

## Correction paths

Every write the app makes has a way back, as the playbook asks.

<!-- corrections:start -->
| Write | Correction | Who | API |
|---|---|---|---|
| Claim a list | A manager reassigns it. There is no unclaim (decision W6) | Sales manager, admin (web) | `POST /pick-lists/{id}/assign` |
| Pick a line | Unpick resets the line to 0, before packing | Assigned picker | `POST /pick-lists/{id}/lines/{line}/unpick` |
| Pack an order | Unpack reopens it to `picking` | Warehouse staff | `POST /orders/{id}/unpack` |
| Submit a count | Count again: a count sets the absolute quantity, so a recount posts the difference back. Or an admin reverses the movement | Warehouse staff; admin (web) | `POST /stock-counts`; `POST /stock-movements/{id}/reverse` |
| Manual barcode entry | Same as a pick: unpick | Assigned picker | As above |
| Log in on a device | Log out, or an admin deactivates the user | The user; admin | `DELETE /auth/tokens/current` |
<!-- corrections:end -->

Unpick, unpack and logout use the confirm sheet. Unpick and unpack carry their own `Idempotency-Key`.

## Scanning sources

All three become a `Scan` (the code and its source) handed to the picking ViewModel's `Receive`, so it doesn't know which one fired. The camera is `IBarcodeSource`, asked for one code at a time; the wedge is `KeyboardWedge`, which pushes its scans to the screen on view. Every scan, typed ones included, gets the same flash, beep and vibration. Confirm pick sends the source of the scan that matched (`camera`, `wedge` or `manual`), and Suki keeps it on the line and in its audit log (S4, decision W19).

| Source | Stage | How it works |
|---|---|---|
| Camera | PoC | Full-screen scan page, returns the first code read, beep and vibration |
| Keyboard wedge | v1 | Rugged handhelds and USB scanners "type" the code and press Enter. Every key the window gets goes to `KeyboardWedge` first, whatever has focus: `MainActivity.DispatchKeyEvent` on Android, the window's `PreviewKeyDown` and `CharacterReceived` on Windows (decision W28). At least 4 characters, each within 50 ms of the last, then Enter, is a scan; slower is a person typing, and passes through untouched (test 8). The Enter that ends a scan is swallowed, so it doesn't also press the focused button. The last picking screen to appear takes the scans: the list opens the line a code belongs to, as a camera scan there does; the line screen checks it. With two panes the list takes them, checks a code for the open line in the pane, and opens any other code's line there |
| Manual entry | PoC | For damaged labels. Sent to Suki with source `manual` (S4), so supervisors can see how often it happens (decision W19), and kept in the scan history |

## Cycle count (v1)

1. Open Cycle count. Scan a product with the camera or a wedge scanner, or type its barcode or SKU. The product is looked up in the cache, then `GET /products/by-barcode/{code}`. A code Suki has no product for adds nothing, flashes and says so; offline, it says the code couldn't be looked up.
2. The product joins the count with 1, on top. Scanning it again adds 1; the stepper or the field sets the number for a full box, and 0 is a count (an empty bin). **Remove** drops a product. It is a blind count: the screen never shows what Suki expects (decision W37).
3. **Submit count** shows the totals ("3 products, 41 units") and asks first, then sends `POST /stock-counts` with a key, every line at once. Suki posts `count` movements for the differences only (test 9), and the screen says what it recorded: "Counted 2 products. Suki recorded 1 difference: RICE-101 +2." A count that matches everything says nothing changed. The count is then cleared for the next shelf.
4. No connection: the retry banner, and the count stays on screen. Retry sends the same lines with the same key. If the app is killed first, My pick lists offers it like any unconfirmed action.
5. 409 `count-below-reserved`: a counted quantity is below what orders have reserved. Nothing is recorded. Each such line says "4 reserved for SO-2026-000123, more than the 1 counted."; recount it, or a manager resolves it (Suki D4). Changing the line clears its message.
6. Each scan goes in the shift's scan history: "Counted RICE-101: 3 so far", or why it wasn't.

## Stale data

See [RELIABILITY.md › Stale data](RELIABILITY.md#stale-data). In short: the pick list is refetched on screen entry, after every Rejected or Gone answer and on return from the background, and the app never trusts a cached list for more than one action.

## Device concerns

| Concern | Handling |
|---|---|
| Camera permission denied | Explain why the camera is needed, link to app settings, and offer manual entry. Never crash. The permission is asked for the first time Scan is tapped, not at launch |
| Screen sleep | `KeepScreenOn` while a pick list or count is open; released when leaving |
| Gloves and poor light | 48 dp targets (56 for primary actions), high contrast, large quantity text ([DESIGN_SYSTEM.md](DESIGN_SYSTEM.md)) |
| Sent to background mid-pick | Route saved on every navigation. On resume the screen on view fetches its list again (2A.2), so a cancel or a change made meanwhile shows at once; if Android ended the process meanwhile, opening the app again goes back to the list and line, fetched again, unless an unconfirmed action is waiting (it opens the lists, to offer it) or the place is older than 12 hours (2C.3, W46) |
| Killed mid-request | The pending action and its key are in SQLite; on the next launch My pick lists offers it in the retry banner (Retry or Discard), never sending it unasked (2A.1) |
| Rotation and window resize | Phone is portrait-locked; Windows switches between one and two panes at 900 wide. Narrowing to one pane closes the open line (the list stays); tapping a line opens its screen again |
| Hardware back button | Goes back one screen; never leaves a pick mid-*Sending* without asking |
