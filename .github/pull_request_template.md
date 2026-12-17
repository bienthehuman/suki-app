## Summary

<!-- Slice number and what it adds. -->

## Test plan

<!-- What runs in CI, and anything checked by hand. -->

## Decisions to check

<!-- Design calls made inside this slice. "None" if none. -->

## Docs updated

<!-- Which docs changed, or why none needed to. -->

## Accessibility (screen slices, and at each gate)

<!-- DESIGN_SYSTEM.md › Accessibility. AccessibilityTests checks labels and fixed sizes in CI; these need hands. Delete for slices with no screen. -->

**TalkBack (Android)**
- [ ] Each screen's name is read when it opens; swiping goes through it in reading order
- [ ] Every control says what it is and what it does; the steppers name what they change
- [ ] A scan's outcome is heard: the match banner, or the wrong-item message
- [ ] An error, retry or success banner that appears is read without moving focus
- [ ] A list row is read as one item, with its state (picked, wrong, counted)

**Accessibility Insights for Windows, and the keyboard**
- [ ] FastPass: no failures on each screen
- [ ] Every action reachable by Tab and Enter, in a sensible order, with the Accent focus ring
- [ ] Narrator reads the banners and the scan outcome as on Android

**200% text** (Android: Settings › Display size and text › Font size at maximum. Windows: Accessibility › Text size 200%)
- [ ] No text cut off or overlapping; buttons grow and wrap
- [ ] The pick line, cycle count and settings scroll to every control
