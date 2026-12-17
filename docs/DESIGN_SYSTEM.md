# Design system

> Status: **accepted** (2026-12-08). It reuses Suki's colour tokens and status tones (Suki DESIGN_SYSTEM.md), so the two clients read as one product. What changes is the setting: gloves, poor light, a moving worker, a scanner in one hand.

## Principles

1. **Readable at arm's length.** Big type for what the worker acts on: the SKU, the bin, the quantity left.
2. **One primary action per screen**, at the bottom within thumb reach on a phone.
3. **Feedback a worker can't miss.** Every scan answers with colour, sound and vibration together, never colour alone.
4. **The server decides.** A line shows as done only after Suki confirms it. Until then it shows *sending*.
5. **Nothing hides behind a gesture.** No swipe-only or long-press-only actions; gloves make them unreliable.

## Colour tokens

The values are Suki's, with the same measured contrast. They live in `Resources/Styles/Colors.xaml` as `NameLight` / `NameDark` colour pairs, used through `AppThemeBinding` in `Styles.xaml` (MAUI has no single light/dark colour element). `ColourTokensDocTest` compares that file with this table, and checks the contrast of every pair that carries text: 4.5:1 for text, 3:1 for field outlines.

<!-- colour-tokens:start -->
| Token | Light | Dark | Used for |
|---|---|---|---|
| `Canvas` | `#f5f7f6` | `#0f1412` | Page background |
| `Surface` | `#ffffff` | `#161c19` | Cards, fields, sheets |
| `Surface2` | `#eaeeec` | `#1d2521` | Toolbars, the list pane on Windows |
| `Border` | `#d3dad6` | `#2e3833` | Dividers |
| `BorderStrong` | `#7d8982` | `#6b7871` | Field outlines |
| `Fg` | `#16201b` | `#e5ebe8` | Body text, values |
| `FgMuted` | `#4a5650` | `#b0bbb5` | Labels |
| `FgSubtle` | `#5f6b65` | `#949f99` | Hints, timestamps |
| `Accent` | `#1d6a43` | `#4fbf86` | Primary buttons, focus, scan success |
| `OnAccent` | `#ffffff` | `#08160f` | Text on `Accent` |
| `AccentSoft` / `AccentText` | `#e2efe7` / `#175736` | `#163024` / `#7fd6a8` | Picked line, success banner |
| `Danger` | `#b42318` | `#f97066` | Wrong-item flash, destructive buttons |
| `DangerSoft` / `DangerText` | `#fdecea` / `#9a1c13` | `#3b1613` / `#fca39c` | Error banner |
| `WarningSoft` / `WarningText` | `#fdf1e3` / `#8a3510` | `#382a0d` / `#f8c56b` | Sending, retry banner |
| `InfoSoft` / `InfoText` | `#e7eff9` / `#1a4f8a` | `#132741` / `#9cc5f6` | Open list badge |
<!-- colour-tokens:end -->

The app follows the system theme, with a light/dark/system switch in settings. Dark mode matters here: it is easier on the eyes in a dim aisle and saves battery on OLED handhelds.

## Type

One face: **Atkinson Hyperlegible Next**, embedded, as in Suki (Suki D27). It tells apart `0/O` and `1/l/I`, which SKUs and barcodes depend on. Codes use it too, rather than a monospace face. The app embeds four static weights (Regular, Medium, SemiBold, Bold) made from the Google Fonts variable font, with its OFL licence beside them in `Resources/Fonts`. MAUI can't switch on OpenType features, so figures are the font's defaults rather than tabular; the quantity is one number on its own line, so nothing has to line up. The font has no `✓`, so that glyph comes from the system font.

| Style | Size (sp/pt) | Weight | Used for |
|---|---|---|---|
| `Caption` | 14 | 500 | Badges, timestamps |
| `Body` | 18 | 400 | Body text, fields, buttons |
| `Title` | 22 | 600 | Screen titles |
| `Code` | 22 | 600 | SKU and barcode on the line being picked |
| `Quantity` | 40 | 700 | Quantity left on the line being picked |

Sizes scale with the system font setting; layouts are tested at 200%.

## Size and touch

| Rule | Value |
|---|---|
| Smallest tap target | 48 dp, **56 dp** for the primary action and the stepper buttons |
| Space between tap targets | At least 8 dp |
| Screen gutter | 16 dp on phones, 24 on Windows |
| Corner radius | 8 dp |
| Windows two-pane | List pane 360 wide on `Surface2`, detail fills the rest, from a window width of 900. The open line's row has a 2 dp `Accent` border; with none open, the detail pane says "Choose a line, or scan an item, to pick it here." The detail is the pick line form itself (`PickLineView`), so both sizes show the same thing |

## Scan feedback

| Result | Colour | Sound | Vibration | Text |
|---|---|---|---|---|
| Matches the line | Full-screen `Accent` flash, 300 ms | One short beep | 1 short pulse | "SKU-101 ✓" |
| Wrong item | Full-screen `Danger` flash, 600 ms | Two low beeps | 2 long pulses | "Wrong item: that is RICE-205" |
| Not in the catalog | `Danger` flash | Two low beeps | 2 long pulses | "Unknown barcode" |
| Server confirmed | Line turns `AccentSoft` with a check | None | None | "Picked 6 of 6" |

Sound and vibration have switches in Settings (2C.1), both on until turned off; the flash and the words are never switched off, so a worker with both off still sees every outcome. The flash is a solid colour shown and hidden, with no animation, so it needs no reduced-motion variant; the text on the page says the same thing. A wrong item is named from the product cache: "Wrong item: that is RICE-205, not SKU-101." If the cache doesn't know the code, the message says "Wrong item: that barcode isn't SKU-101." until Suki answers, and keeps it offline. The beeps come from Android's tone generator: a short beep for a match, its low negative-acknowledge tone twice for a wrong item. Windows stations stay silent: the USB scanner beeps on each read, and the flash and the words say match or wrong item (decision W29).

## Components

| Component | Notes |
|---|---|
| Primary button | Full width on phones, bottom of the screen. Loading state keeps the size and shows a spinner and *Sending…* |
| Quantity stepper | −, the number, +, each 56 dp. Typing is allowed. Capped at what is left on the line |
| Pick line row | SKU, name, `picked / to pick`, a badge. The whole row is the tap target |
| Scan history row | The time in the code face, what came of the scan, then the code and how it was scanned in the caption style. "✓ Match" in `AccentText`, or "Check" in `WarningText`: a word as well as a colour. Not a tap target |
| Banner | Inline at the top of the screen: info, warning (sending, retry), error, success |
| Toast | Brief confirmations only. Errors are banners, never toasts that vanish |
| Retry banner | Warning colours. "No connection. Tap Retry; it won't double-count." with a **Retry** button. On My pick lists, for an action Suki never answered: "Suki hasn't confirmed {the action}. Tap Retry; it won't double-count." with **Retry** and a quieter **Discard** (the banner's second action, a link button) |
| Confirm sheet | For pack, unpack, unpick and logout. Names the thing it acts on |
| Empty state | One sentence on what belongs here, and the action that fills it |

## UX states

Every screen has all of these, and the style-guide page shows each one.

| State | What the user sees |
|---|---|
| Loading | Skeleton rows in the shape of the content. No spinner over content |
| Empty | "No pick lists assigned to you. Claim one from Unassigned." |
| Error | Error banner with the server's detail and, for the Bug class, the error ID |
| Offline | Retry banner; the last good data stays visible but marked *not current* |
| Gone | "This list was reassigned or cancelled." and a button back to my pick lists. When the fetched list shows the order cancelled: "This order was cancelled. There's nothing more to pick or pack on it." |
| Signed out | Login, with a note that work resumes where it left off |
| Destructive confirm | Confirm sheet |

## Accessibility

- Every input has `SemanticProperties.Description`; a button is read by its text, so text that isn't a word ("−", "+") needs one too, and a stepper in a list names what it changes ("One more RICE-101"). A list row is one description with its state.
- The screen's name is its navigation-bar title, read when the screen opens. Headings (`SemanticProperties.HeadingLevel`) mark the sections within a screen: Settings' Theme, Scan feedback and Account; the SKU on the line being picked; the app's name on the login screen (decision W43).
- What appears while a screen is open is read out without moving focus (`SemanticScreenReader.Announce`): every banner, and every `FieldError` label, which carries `controls:Announce` in its style, so a wrong scan is heard at once (decision W44). The cycle count's per-row problems opt out: the banner above says how many.
- Nothing that holds text has a fixed height or width; tap targets are minimums, and button text wraps, so layouts hold at 200% text (decision W45).
- Colour is never the only signal (see scan feedback).
- A keyboard pass on Windows: every action reachable by Tab and Enter, with WinUI's high-visibility focus ring in `Accent` (set in `Platforms/Windows/App.xaml`; high-contrast themes keep their own).
- `AccessibilityTests` reads the XAML in CI: descriptions, fixed sizes, wrapping button styles. The rest is checked by hand with TalkBack (Android) and Accessibility Insights (Windows), at each gate and for each screen slice, from the checklist in the PR template. There is no automated axe for MAUI.

## Style-guide page

A Debug-only page in the app shows every token, type style, component and UX state, in light and dark. Screenshots of it go in the PR for the design-system slice.

## App identity

- Name: **Suki Warehouse**. Tagline: "Pick, pack and count against Suki."
- Icon: Suki's mark (the S from Suki's favicon) in a scan bracket, white on `Accent`. SVG sources in `Resources/AppIcon` (background and foreground, the mark inside Android's adaptive-icon safe zone). The splash and the login logo are the same mark on a rounded `Accent` square (`Resources/Splash/splash.svg`, `Resources/Images/logo.svg`), on `Canvas`.
