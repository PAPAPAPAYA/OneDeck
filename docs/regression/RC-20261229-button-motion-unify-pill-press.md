# RC-20261229-button-motion-unify-pill-press — Unify world and pill button motion travel and add pause menu pill press animation

> Status: active
> Title: Unify world and pill button motion travel and add pause menu pill press animation
> Plan: none
> Category: visual
> EditMode: pass
> Play: pass
> PlayTier: T1
> VerifyMode: manual
> Fixed: 2026-12-29
> Legacy: none
> LastVerified: 2026-12-29

## Scenario

Interactive world buttons (`PhysButton` on shop top-bar, reroll, fallback reroll, settle pack label and settle confirm buttons, plus `CompendiumWorldButton` filter and back buttons) and uGUI pause/result pills (`ResultPillButton`) share one button motion contract. World buttons use `restShadow = 0.075` (shadow offset at `(0.075, -0.075)`), `hoverLift = 0.075` (hover lift `(-0.075, +0.075)`), `hoverDuration = 0.16s`, `pressDuration = 0.06s`, `hoverOvershoot = 2.2`, easing OutBack on hover/press-release and OutQuad on rest-return/press-down, and pointer press lands the visual face flat onto the shadow's xy position. `ResultPillButton` (pause menu speed/volume/mute/abandon/confirm buttons and result tab pills) keeps its reference-pixel rest lift `(-3, 3)` and hover lift `(-5, 5)` with the same durations/overshoot/ease mapping, and now plays a press animation on left-button pointer down that drops the face flat into the shadow slot (`offsetMin = offsetMax = (0, 0)`, `0.06s` OutQuad) without changing selection gold or firing `onClick` itself. Releasing while still inside returns an unselected pill to hover lift and re-enters hover lighten (or selected rest `(-3, 3)` if selected); dragging out while held cancels the press pose to `(-3, 3)`, dragging back in while still held re-presses, and releasing outside settles at `(-3, 3)`. Disabled pills ignore pointer press, and click dispatch remains owned by uGUI `Button` release-inside logic.

## Systems

`PhysButton.cs` (`SharedRestShadow`, `SharedHoverLift`, `SharedHoverDuration`, `SharedPressDuration`, `SharedHoverOvershoot` constants and instance field defaults); `Tpl_WorldButton.prefab` (serialized `restShadow`/`hoverLift` set to `0.075`, `denyShift` unchanged; `RerollButton.prefab` variant unchanged at `0.075`); `ShopWorldWidgets.cs` (`CreateWorldButton` overrides caller `restShadow` with shared constants and repositions `Shadow` via `ConfigureWorldFaceSize`); `CompendiumWorldButton.cs` (constants reference `PhysButton.Shared*`, `Build` aligns `Shadow` localPosition xy to `(RestShadowOffset, -RestShadowOffset)` keeping z); `ResultChartTabs.cs` (`ResultPillButton` shared duration/overshoot constants, `PressOffset = Vector2.zero`, `_pointerPressed` separate from selection `_pressed`, `ApplyLift` overload with duration/ease/overshoot and `.SetUpdate(UpdateType.Normal, true)`, `HandlePointerPress`/`HandlePointerRelease`; `ResultPillHover` adds left-button `IPointerDownHandler`/`IPointerUpHandler` and press callbacks while keeping hover-only subscribers on `ResultChartCard` unchanged). EditMode coverage in `ButtonMotionAndScrollbarTests.cs` and `CompendiumTests.cs`.

## Verify

**Step:** Enter Shop and hover/press the reroll button, top-bar buttons and price/settle buttons; open Pause (Esc) and hover/left-press/release speed pills, mute/volume and Abandon; press, hold and drag out, drag back in while held, then release outside; also click a selected speed pill and try pressing a disabled pill; open Compendium from Pause and hover/press/drag-out the filter and 返回 buttons; on Result screen press result tab pills.<br>**Check:** Every world button lifts by `(-0.075, +0.075)` with OutBack (`2.2`, `0.16s`) on hover and drops flat so the face's local xy center coincides with `Shadow` xy (`(0.075, -0.075)` relative to root) over `0.06s` OutQuad on press; drag-out while held keeps press pose and releases to rest without click. Pause/result pills drop flat to `offsetMin == (0,0)` over `0.06s` on left press (selected pills stay gold; disabled pills do not move and do not fire callbacks); release inside returns unselected pills to `(-5, 5)` and selected pills to `(-3, 3)`; drag-out returns to `(-3, 3)` and drag-back re-presses; each completed click invokes `onClick` exactly once (via uGUI `Button`) and no motion changes selection gold/label colors.

## Probe

- Trigger: shop.enter
- Window: 1.0
- Assert: log_free

## Play Evidence

<!-- regression-baseline: play=pending last= -->
- 2026-12-29 | session=user-play-20261229-button-motion | kind=manual | tier=T1 | result=pass | User Play-verified unified button motion, pause pill press animation, and compendium scrollbar smooth track scroll; no issues found
