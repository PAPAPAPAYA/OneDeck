# RC-20270102-disabled-button-soft-label — Unified disabled-button visual: face dims and label softens to CardTextSoft, both restored on enable

> Status: active
> Title: Unified disabled-button visual: face dims and label softens to CardTextSoft, both restored on enable
> Plan: none
> Category: ui
> EditMode: pass
> Tests: ButtonDisabledVisualTests; ShopSettleModeTests; PauseMenuTests; PhysButtonPaletteRestoreTests; ButtonUnificationGuardTests; ButtonMotionAndScrollbarTests
> Play: pass
> PlayTier: T1
> VerifyMode: manual
> Fixed: 2027-01-02
> Legacy: none
> LastVerified: 2027-01-02

## Scenario

All truly disabled buttons share one visual rule: the face dims to `CardFaceDim`, the
label softens to `CardTextSoft`, the shadow hides, and the denial animation stays; on
enable both face and label return to their exact pre-disable baseline (raw color for
runtime labels, original `PaletteTint` slot + live palette value for tinted labels).
The rule lives inside `PhysButton.SetDisabled` / `ResultPillButton.SetDisabled` via the
shared `DisabledButtonVisual` helper — callers never hand-tint label colors (the old
hand-written reroll label tint paths are deleted). `SetInputSuppressed` and panel
`CanvasGroup` masks keep their non-dimming look. Regression: a disabled button whose
label stayed full-contrast (PhysButton world buttons, PauseMenu exit confirm/cancel,
ResultAdvanceButton arm-delay/pause block) read as still clickable; re-enabling after
palette changes must not restore stale captured colors.

## Systems

- `Assets/Scripts/UXPrototype/DisabledButtonVisual.cs` (new shared label helper)
- `Assets/Scripts/UXPrototype/PhysButton.cs`, `ResultChartTabs.cs` (`ResultPillButton`),
  `PauseMenu.cs`, `ResultAdvanceButton.cs`, `ShopSectionPanels.cs`, `ShopSettleMode.Reroll.cs`
- Tests: `Assets/Scripts/Editor/Tests/ButtonDisabledVisualTests.cs` (new),
  `Assets/Scripts/Editor/Tests/ShopSettleModeTests.cs`
- Docs: `docs/UIUX_Guidelines.md` (§1.1 `--ink-soft`, §2 state table, R2 disabled label)

## Verify

**Step:** In the shop, hover an unaffordable card's price button (denial plays; label
soft, face dim). Buy a card after getting funds and re-check the button label. Open the
pause menu and trigger the exit confirmation; confirm both pills soften while disabled.
On the result screen watch the advance button during the arm delay (soft) and after it
arms (restored). Use a G5 settle reroll, then check the reroll button label/face.<br>
**Check:** Disabled = dim face + soft label + no shadow, every time; enabled = original
label color and face color back (never white or the soft grey), including after reroll
lock/unlock and pause-confirm cycles. Hover text swap still restores baseline text.

## Probe

Manual entry (VerifyMode manual, p012 precedent): no automated probe; Play eye-check via
the Verify steps above.

## Play Evidence

<!-- regression-baseline: play=pending last= -->
- 2027-01-02 | session=user-play-20270102 | kind=manual | tier=T1 | result=pass | User Play eye-check passed 2027-01-02: unaffordable price button shows dim face + soft label with denial anim, purchase restores label; pause exit confirm pills soften while disabled and recover; result advance button soft during arm delay/pause block, restored after arm; G5 settle reroll disable/enable label matches the shop reroll
