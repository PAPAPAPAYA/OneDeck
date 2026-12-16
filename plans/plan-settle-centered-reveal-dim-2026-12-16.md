# Settle Mode — Centered Reveal + Full-Viewport Dim (Implementation Plan)

> **For agentic workers:** code changes wait for the user's explicit 「修改代码」. One code stage (Stage 1) + one Play gate (Stage 2, user). Use checkbox (`- [ ]`) syntax for tracking.

**Goal:** when the player picks a pack in the settle mode, the claimed cards no longer land on the pack row's slots inside the `卡包` panel. They fly to a row CENTERED on the screen, over a full-viewport Navy-alpha dim; only the chrome elements stay bright (top-bar chips, HP name-plate mirror, the borrowed top-left `下一卡包 / 开始新局` button). The dim is purely visual, so deck cards behind it can still be enlarged during the reveal window, and the spread cards (in front of the dim) still flip. Everything outside the reveal window is untouched: the settle page keeps the 2026-12-14 left-column layout, and the claim → flip → forward → exit seams (`TryActivate / Active / ShouldActivate / Exit`, `ShopSettleFlipCard`, the input gate, the exit sequence) do not change.

**Spec:** the 2026-12-16 chat proposal, reviewed and revised the same day: full-viewport dim, chrome-only highlights, card enlarge stays live in the flip window, no `dimAlpha`. Visual layer only — the settlement logic behind the seams is untouched.

**Status:** code and docs implemented 2026-12-16; offline compile clean and Unity refresh + EditMode verified (see Implementation record). The Play gate remains pending. In-window supersession of `plans/plan-settle-mode-left-column-2026-12-14.md` R1/R9 (see §Relationship); R15 stays in force.

## Rulings (user, 2026-12-16)

- **CR1** Dim colour and alpha: reuse the exact value of `Assets/SORefs/Colors/Navy Alpha.asset` (rgba 0.10196, 0.18824, 0.21569, 0.69804 = #1A3037 @ 70%, the same value the 12-13 demo bakes as `--navy-a`) through a new usage-layer `GameColorPalette.settleDim` field → `SettleDimColor`; no new ColorSO. **No `dimAlpha` Layout field and no literal 0.7 in the code.** Full-strength alpha is the asset's alpha (`SettleDimColor.a`, 0.69804); fade-in/out only temporarily multiply it by a 0..1 factor. A different alpha would require a new asset per the 2026-12-15 palette hygiene rule (one RGBA value = one ColorSO asset).
- **CR2** **Full-viewport dim; only chrome elements stay bright.** The quad is width = live viewport width, height = 2 × live `orthographicSize`, centred on the live `Camera.main` position at claim (not on rest constants). It covers the world top to bottom — no `BandBottomWorldY` clamp. The authored `ShopHudPage` chrome sits at world z = -98 (`ShopTopBarLayout.cs:21`), nearest to the orthographic camera, so chips / name-plate / borrowed button render bright above the dim; the canvas name-plate mirror is a uGUI overlay. The dim stays at **DimZ = -0.35**: still behind the chrome, still behind the spread (-0.40), so the two revealed cards stay visible too. Everything else on the world plane is dimmed.
- **CR3** Unchosen packs vanish at claim, exactly as today (`ClearPacks()`, `ShopSettleMode.cs:661`); the next pick rebuilds the row. No ghost packs under the dim.
- **CR4** **Card enlarge still counts inside the flip window — R15 stays in force.** The dim is purely visual: **no collider, no PhysButton, no extra ShopInputGate hold.** Hit testing passes through to the existing colliders: a deck card behind the dim can still be hovered and enlarged, and the enlarged preview (z = -1 + sortingOrder bump, `ShopUXManager.cs:43`) draws above the dim. Spread cards (-0.40) stay in front and keep flipping via `ShopSettleFlipCard`.

## Relationship to the left-column plan (2026-12-14)

- **R1 reworded** at implementation time: "no page dim" holds for the PAGE (persistent state); the reveal window now has a momentary full-viewport world-layer dim whose bright elements are the chrome, the in-front spread and an explicitly enlarged preview.
- **R9 superseded inside the reveal window**: the spread no longer lands on the pack row's slots; it flies to a centered screen-middle row. The flip interaction (click each face-down card, `ShopSettleFlipCard`) is unchanged.
- **R15 stays in force unchanged**: card enlarge remains available during the reveal window (CR4). Only its existing sell-button lock continues. This plan adds no click shield and no extra input gate.
- Stage 1 obligations: append a dated supersession note to `plans/plan-settle-mode-left-column-2026-12-14.md` (R1 reworded, R9 in-window superseded, R15 unchanged); add the `VISUAL-FIX(YYYY-MM-DD):` block per `docs/VisualBugPrevention_Guide.md`; append one `docs/RegressionChecklist.md` row (old rows never deleted).

## Facts (code-verified 2026-12-16; review-corrected)

- Reveal today: `RevealClaimed` spawns the claimed cards at the picked pack's slot (`from`) and flies them to the same row's slots — y = `layout.packRel` (-3.2), pitch = the pack row's fitted `_rowPitch` (`ShopSettleMode.cs:668-687`). The upgrade (升级) pack spawns tiles instead (`SpawnTile`, :715-746). Both paths change slot math only.
- **Z ladder** (stage-local; camera looks +z, so smaller z = nearer; listed far → near): `PanelZ` -0.22, `PackZ` -0.30, `LabelZ` -0.32, `SpreadZ` -0.40 (`ShopSettleMode.cs:69-72`). The dim inserts at **DimZ = -0.35** between LabelZ and SpreadZ; the authored chrome root at world z = -98 (`ShopTopBarLayout.cs:21`) is nearer than all world content. At reveal time the pack faces/labels are already destroyed by `ClearPacks()`, so only the spread needs to sit in front.
- **Camera / scroll:** orthographic, runtime `orthographicSize` 6.06 and resting centre ≈ 0 (observed, not a contract). `ApplyScrollDelta` has no settle/reveal guard, and the left-column plan relies on wheel scrolling during a pick (R3, verification row 7), so the camera at claim may be scrolled away from rest. Read the live `Camera.main` (`transform.position`, `orthographicSize`, `aspect`) at `RevealClaimed`, following the `FlySpreadAway` precedent (`ShopSettleMode.cs:791-794`). A quad sized for the rest camera would leave the scrolled-in area uncovered and slide off-screen if wheel input moves the camera mid-reveal.
- `ShopChrome.BandBottomWorldY` (today 3.46) is the existing shelf-clearance API only, not a rendered band or a dim bound; this plan does not use it for geometry.
- Spread card face at scale 0.8 (`_sz.x × layout.spreadScaleFactor` = 0.8 × 1.0): 3.3 × 0.8 = **2.64** wide, 4.7 × 0.8 = **3.76** tall.
- White-square primitive already in-file: `UnitSprite()` (:481-487), used flat-scaled by the XpBody fill (:470-475). The dim reuses it — NOT `CreateSliced` (no rounded corners on a full-bleed rect).
- `FlySpreadAway` is called from exactly two places — `OnForward` next-pick (:921) and `ScheduleExit` (:937); both are the moments the dim must leave. `Exit()` destroys the whole stage (:865).
- `ShopInputGate.Block()` is held 0.45 s at claim (`OnChoosePack`, :662-664), then released. `ShopCardView.OnMouseDown` checks `!ShopInputGate.Blocked` before enlarging, so holding the gate across the reveal would kill CR4. The scroll lock must not use it.
- Enlarged preview: the existing `ShopCardView` enlarge path moves the clicked deck card to z = -1 with a sorting-order bump (`ShopUXManager.cs:43`), i.e. above chrome and therefore above the dim. Keep that path and the deck-card colliders live.
- `ShopSettleModeTests` is pure math/predicate level (RowFit, labels, counters) — no spread-slot assertions, so today's suite has zero surface here. House style for the new test: `ColumnAndRowFit_KeepTheWideRowInsideTheLeftColumn`.
- Palette wiring: `GameColorPalette` fields are usage-layer names over ColorSO assets; `cardShadow` already points at `Navy Alpha` (`GameColorPalette.cs:59` field, `:120` accessor pattern). Palette asset: `Assets/Resources/GameColorPalette.asset`. `GameColorPaletteWiringTests` asserts every asset under `Assets/SORefs/Colors/` stays palette-wired — reusing `Navy Alpha` keeps that green.

## Geometry (live camera; full viewport)

The viewport at claim is the live camera's: centre `(cam.x, cam.y)`, half-height `cam.orthographicSize`, half-width `cam.orthographicSize × cam.aspect`. The 16:9 / ortho 6.06 / centre 0 numbers below are only illustrations; no rest constant sizes the quad.

| Element | Value | Notes |
|---|---|---|
| Dim quad | centre = captured camera centre; width = 2 × ortho × aspect; height = 2 × ortho; at rest that is y ∈ [-6.06, +6.06] | child of `_stage`; world z = stage z + DimZ (-0.35); tint `GameColorPalette.SettleDimColor`, full alpha = the asset alpha (no `dimAlpha`); **no collider**; existing `UnitSprite()` quad, placed/resized from the live camera at every reveal |
| Spread slots | x = cam.x + `(i - (n-1)·0.5) · layout.spreadPitch`, y = cam.y, z = stage z + SpreadZ | same captured camera centre as the dim; 2 cards/pack: face centres ±1.45, faces span x ∈ [-2.77, +2.77], top = cam.y + 1.88 (inside the viewport and in front of the dim) |
| Spawn origin (`from`) | unchanged — the picked pack's slot | cards jump out of the pack position to center stage; `SpawnCard` flight (stagger 0.07 s, 0.42 s OutCubic + OutBack scale) unchanged |

New `Layout` fields (Play-tunable, read every build): `spreadPitch = 2.9` (independent of the pack row's squeezed `_rowPitch`), `dimFadeIn = 0.2`, `dimFadeOut = 0.25`. These are the only three; there is no alpha field (CR1).

## Input, click-through and scroll policy

- **Click-through is the contract (CR4).** The dim has no `BoxCollider2D`, no `PhysButton`, and does not change `ShopInputGate`. The existing per-object colliders still decide hit testing: the spread (z -0.40) is nearer and flips via `ShopSettleFlipCard`; a deck card behind the dim is still hovered/clicked via `ShopCardView` and enlarges once the ordinary 0.45 s claim gate has released (same as today); its preview is drawn above the dim. Clicking empty background with no collider does nothing, same as before the dim existed.
- **Wheel has to be handled.** `ShopUXManager.ApplyScrollDelta` checks only `enableCameraScroll`, camera/target presence, `PhaseTransitionDriver.IsTransitioning`, phase and gates — not settle or the reveal. With dynamic scroll bounds the player can wheel the deck view during pick (left-column R3); if the wheel moves the camera while a reveal is open, the dim (and spread) built for the old camera slide accordingly, and a dim sized for the rest camera would leave the scrolled-in area uncovered.
- **Resolution (review recommendation, adopted in this revision):** (1) build both the dim quad and the centered slots from the live camera position captured at each `RevealClaimed` — a pre-scrolled pick is fully covered and still centred in the visible viewport; (2) while the reveal dim is visible/fading, `ShopUXManager.ApplyScrollDelta` early-outs on a read-only `ShopSettleMode.RevealDimVisible` (name provisional) so the wheel cannot move the camera during the reveal; the lock releases when fade-out completes, or on `Exit` / `OnDisable`; no camera reset is performed. (3) This is a **scroll-only** lock: do **not** hold or extend `ShopInputGate` for it — `ShopCardView.OnMouseDown` would block enlarge (CR4). If the player starts a new reveal while the old fade-out is still running, the new reveal keeps the lock and kills the out-tween.

## Dim lifecycle — one reusable overlay + a visibility lock

1. **Show + fade in**: `RevealClaimed`, ONLY after the spawn loop confirms `_spreadTotal > 0` (the headless / nothing-spawned fallback returns via `RenderPick` at :686 and must never build a dim). Capture the live camera centre once; place/resize `_dim` from it before the cards fly; raise the visibility lock; fade alpha 0 → `SettleDimColor.a` over `layout.dimFadeIn`. The quad is lazily created on the first reveal and reused afterwards.
2. **Fade out, keep the instance**: `FlySpreadAway()` top — both its callers (next-pick and final exit) funnel there. Kill any in-tween, fade alpha → 0 over `layout.dimFadeOut`; when that completes clear the visibility lock (wheel returns). Do NOT destroy the quad or schedule a delayed destroy: the next reveal re-places the same instance from the live camera, kills the out-tween first and fades in again. No old-dim / new-dim overlap and no destroyed-new-dim race.
3. **Belt-and-suspenders**: `Exit()` kills the dim tween, clears the visibility lock and drops `_dim` (the stage destroy at :865 already removes the child). `OnDisable()` kills the dim tween, snaps its alpha to 0 and clears the lock so wheel can never stay locked after a disable; it keeps the `_dim` reference if the stage is still alive so a re-enable cannot build a duplicate. A new reveal always kills the previous tween first, so a stale fade-out callback cannot clear the new reveal's lock.

No-pack / graduated run-ends (`ShowNoPack`, :842) never claim, so they never see a dim.

## Changes

| File | Change |
|---|---|
| `Assets/Scripts/UXPrototype/ShopSettleMode.cs` | `Layout` 3 fields (`spreadPitch`, `dimFadeIn`, `dimFadeOut` — no `dimAlpha`); `DimZ` const + z-ladder comment; `_dim` one reusable UnitSprite quad, full live viewport, **no collider**; pure `SpreadSlotX` + `DimRect`; `RevealClaimed` captures live camera and builds before spawns; lazy create / fade in / fade out; `FlySpreadAway` fade-out; `Exit` + `OnDisable` cleanup; `RevealDimVisible` lock property; `VISUAL-FIX` block |
| `Assets/Scripts/UXPrototype/ShopUXManager.cs` | `ApplyScrollDelta`: scroll-only early-out while the settle reveal dim is visible; released on fade-out completion / Exit / OnDisable. Do NOT touch `ShopInputGate` for the lock |
| `Assets/Scripts/SOScripts/GameColorPalette.cs` | `public ColorSO settleDim;` + `public static Color SettleDimColor =>` (mirror `cardShadow` :59/:120; alpha comes from the asset) |
| `Assets/Resources/GameColorPalette.asset` | wire `settleDim` → `Assets/SORefs/Colors/Navy Alpha.asset` (Inspector wiring) |
| `Assets/Scripts/Editor/Tests/ShopSettleModeTests.cs` | slot-math test for `SpreadSlotX` + viewport-math test for `DimRect` (rest, pre-scrolled centre, different aspect) |
| `plans/plan-settle-mode-left-column-2026-12-14.md` | dated supersession note (R1 reworded, R9 in-window superseded, R15 unchanged) |
| `docs/RegressionChecklist.md` | +1 row |

## Stage 1 (code + docs + EditMode)

- [x] `Layout`: add `spreadPitch` / `dimFadeIn` / `dimFadeOut` only (no `dimAlpha`)
- [x] `GameColorPalette`: `settleDim` field + `SettleDimColor` accessor; wire the palette asset to `Navy Alpha.asset`; no new ColorSO
- [x] `DimZ` const + reusable `_dim`: `UnitSprite` quad, full live viewport from `DimRect(center, orthoSize, aspect)`, **no collider**, tint/alpha only from `SettleDimColor` (fades scale 0 ↔ asset alpha)
- [x] `RevealClaimed`: capture the live camera centre before spawning; build/place the dim only when `_spreadTotal > 0`; route `SpawnCard` / `SpawnTile` centered slots through `SpreadSlotX` using the same captured centre
- [x] `FlySpreadAway` fade-out + `RevealDimVisible`; a new reveal kills the out-tween, re-places from the live camera and fades in; `Exit` + `OnDisable` cleanup (no delayed-destroy race)
- [x] `ShopUXManager.ApplyScrollDelta`: scroll-only early-out while the reveal dim is visible; released after fade-out / Exit; `ShopInputGate` untouched so enlarge still works
- [x] `VISUAL-FIX` block + `docs/RegressionChecklist.md` row + left-column plan supersession note
- [x] EditMode: new `SpreadSlotX` + `DimRect` tests (house style of `ColumnAndRowFit_...`); `refresh_unity` (compile: request), verify `EditorApplication.isCompiling == false` AND assembly DLL mtime > source mtime (stale-assembly trap), then `ShopSettleModeTests` + `GameColorPaletteWiringTests`, then the full suite. Measured 2026-12-16: compile requested and assemblies fresh; new tests 2/2; groups 34/34; full EditMode 1135 = 1134 passed / 0 failed / 1 skipped (the same pre-existing `RecorderAnimationPlayerTests` skip), matching the 1135-total record in `plans/plan-settle-entry-xp-anim-2026-12-16.md`. The live pre-change baseline was not re-run before this session's edits.
- [x] Report and stop for the Play gate

## Stage 2 (Play gate — user)

1. Pick a pack — also once after wheeling the deck view down first: dim fades in covering the FULL viewport, top edge to bottom edge, including the deck band and whatever the pre-scroll exposed; both cards fly to a row centred in the visible viewport; top-bar chips + name-plate + borrowed top-left button stay bright; everything else on the world plane is dimmed except the two spread cards.
2. Flip both → the borrowed top-left button lights `下一卡包` (chrome, bright above the dim); the 升级 tile pack reads the same.
3. During the reveal dim: wheel does not move the camera; the spread cards still flip; a deck card behind the dim can still be clicked and enlarges above the dim, and the preview closes; clicks on empty dimmed background do nothing.
4. `下一卡包` → dim fades out; the next pack row rebuilds under the fading dim and is fully bright once the fade ends; wheel works again only after the fade; clicks on the new pack row are not swallowed during the fade (there is no dim collider).
5. Last pick → dim fades on the exit flight; wheel stays locked during the fade; after Exit no dim residue and scrolling works; Exit mid-fade leaves no stuck lock or dangling tween.
6. 0-pick / graduated run-end: no dim at any point.
7. Rapid reveal-after-reveal (pick again before the old fade completes) → same quad re-places from the live camera, no double dim, no stale fade-out callback unlocks or hides the new reveal.

## Implementation record (2026-12-16)

- Implemented in `ShopSettleMode.cs` (`Layout`, `DimZ`, `RevealDimVisible`, `SpreadSlotX`, `DimRect`, `_dim`, `ShowRevealDim` / `FadeRevealDimOut` / `ClearRevealDim`, `RevealClaimed`, `FlySpreadAway`, `Exit`, `OnDisable`), `ShopUXManager.ApplyScrollDelta`, `GameColorPalette.settleDim` + `SettleDimColor` wired to `Navy Alpha`, and two new EditMode tests in `ShopSettleModeTests.cs`.
- Before Unity MCP was connected: offline `dotnet build` of `Assembly-CSharp.csproj` and `Assembly-CSharp-Editor.csproj` into a temp output = 0 errors (pre-existing warnings only).
- Unity verification (2026-12-16, after the concurrent session released its claim): `refresh_unity` with `compile: request` reported compile started; the editor state was idle with `isCompiling == false`. `Assembly-CSharp.dll` mtime 21:05:23.442 > `ShopSettleMode.cs` 21:05:08.037, and `Assembly-CSharp-Editor.dll` 21:03:35.806 > `ShopSettleModeTests.cs` 21:03:33.496. `EditorSceneManager.SaveOpenScenes()` ran immediately before every `run_tests`; a bare-method `test_names` filter matched 0 and was discarded (false green), then the full names passed 2/2 (`SpreadSlotX_CentersTheRowOnTheCapturedCamera`, `DimRect_CoversTheLiveViewport_AtRestScrolledAndWideAspect`). `ShopSettleModeTests` + `GameColorPaletteWiringTests` groups: 34/34. Full EditMode: 1135 total = 1134 passed / 0 failed / 1 skipped, the only skip being the pre-existing `RecorderAnimationPlayerTests.PlayRecordersCoroutine_SameSourceMultipleRecorders_PopsUpOnce`. `read_console` showed no compile errors, only the run's known log entries (chain-depth guard, edit-mode Destroy warnings, an abnormal-loss log and the upload outbox 413).
- Play verification remains with the user (Stage 2).
