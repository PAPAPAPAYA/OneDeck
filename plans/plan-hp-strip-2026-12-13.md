# Cross-Page HP Strip — World Topo Sheet as the HP Bar (Implementation Plan)

> Status: implemented
> Evidence: c717f0cb (Stage 1 Play-verified), 0d1938ff (Stage 3 cleanup), 80855a74 (boundary overshoot)
> Regression: 0/2 closed; editmode-pending: RC-20261003-row143, RC-20261213-row177

> **原状态**: Implemented across Stages 1–3 (Stage 1 `c717f0cb`, Play-verified 2026-12-13; Stage 2 and Stage 3 cleanup landed; Task 7 parent checkbox reconciled 2026-12-26). The legacy `CombatHPBarPresenter` and `HPBarRoot` canvas bar are deleted.

> **For agentic workers:** implement stage by stage; steps use checkbox (`- [ ]`) syntax for tracking. One step-gate report after each STAGE — stop and wait for the user's Play confirmation before the next stage.

**Goal:** make the world topo sheet BE the HP bar across the three pages. The shop page is the full player bar (gray), the selection page is the full enemy bar (red), and the selection-to-combat transition pushes the enemy bar up to the opening share. Contour lines stay visible on top of everything the strip draws. The canvas compare bar (`CombatHPBarPresenter`) is retired.

**Root cause this plan removes:** the canvas compare bar sits on Global Canvas (sortingOrder -1) while the world sheet is a Transparent-queue MeshRenderer at order 0 with alpha 1 output, so the sheet has covered the bar since it landed (0c956867, 2026-10-03). Every fill tween ran on data that was never visible.

**Spec:** user rulings below. No HTML demo — the choreography is small enough to verify in Play.

## Rulings (user, 2026-12-13)

- **R1** Shop page: no red.
- **R2** Selection page: all red.
- **R3** Entering combat: the player bar pushes the enemy bar UP to 50/50.
- **R4** Contour lines are visible throughout.
- **R5** Unequal max HP: the push-up ends at the actual opening share, not a hard 50%.
- **R6** Result keeps the final ratio (the bar is no longer hidden in Result).
- **R7** Result-to-shop return is a two-page descent that does not show the selection page: the selection slot turns player-gray once the opponent is picked, whatever the final ratio. (A "page fold" that would have made the return one page was designed and SHELVED: it needs a seamless camera teleport plus a pattern offset, to save about 0.1 s of empty backdrop.)
- **R8** The red band is ONE continuous enemy bar that exists from leaving the shop through the combat phase. It is pushed off the selection slot at the pick and lives above the HP boundary on the combat page from then on.
- **R9** The all-red selection page look (panel / name plate / button contrast) is deferred — the user will try it first.
- **R10** (2026-12-13) The hit shake is a VERTICAL shake of the boundary (the split), not a contour-line tremble. The canvas bar's shake was horizontal — a leftover from its left/right era — and had been invisible since the boundary turned horizontal (2026-09-10).

## Architecture

ONE world-space quad, ONE shader pass. The fragment shader decides the region color per pixel and composites the contour lines LAST, so nothing inside the strip can ever cover them. No canvas, no world pin, no re-projection.

Region model (world Y; pageH = 12.12, shop origin = 0):

- Enemy (red) iff `y >= _SplitWorldY`; player (gray) below.
- `_SplitWorldY` is ONE value with three jobs: the rest split (shop top edge), the push-up sweep, the live HP boundary.
- There is deliberately no second "selection band" value. The sweep starts on the shop top edge, which is also the selection viewport's bottom edge, so the rest split alone already makes the selection page all red. (A static band next to the split was in the first draft; dropped during implementation — it was the same thing drawn twice, plus one more state to forget to turn off.)

Why a sweep and not a static split: the selection page lies BELOW the combat page, so a world-locked color split can only drop gray in from the top. Gray must rise from the bottom, so the boundary sweeps from the shop top edge (6.06) up to the opening boundary (24.24 for 50/50) while the camera travels 12.12. The boundary moves 1.5 pages against the camera's 1 page, which is exactly "bottom edge to middle" on screen.

## Choreography

| Phase / travel | Split | On screen |
|---|---|---|
| Shop (settled) | shop top (6.06) | all gray |
| Shop -> Selection (leg1) | shop top (world-locked) | red enters from the top and fills the screen (no animation code) |
| Selection dwell | shop top | all red |
| Selection -> Combat (leg2) | follows the rig: shop top -> opening boundary | gray rises from the bottom edge to the opening share |
| Combat | HP boundary (OutBack tween) | boundary follows the HP share |
| Result | unchanged | final ratio kept |
| Result -> Shop | unchanged; reset to shop top on landing | final ratio scrolls up and out, gray, shop slides in |

The push-up is NOT a second tween. Every `LateUpdate` of the travel derives the split from the rig's own eased position (`HpStripMath.TravelProgress` / `SweepY`): the boundary lands and overshoots with the camera by construction, and nothing in `PhaseTransitionDriver.cs` changes. The sweep target is re-read each frame from the max-HP share, because the enemy's max HP is populated in the same frame the travel starts.

The only reset point is a settled shop (`phase == Shop`, no travel). Result keeps the ratio; after a pick the selection slot is player region for every final ratio, so the return never shows red.

Legacy two-page topology (selection page off): the sweep runs on the direct shop-to-combat travel and halves it — red descends from the top edge to the middle, the pre-existing look.

Driver bypass (config off / seed / NullVisuals) and tutorial combat: no travel, so the first combat poll snaps to the reading on the page the camera is on (hard-cut parity) and later hits tween normally.

## Tunables

- Material `Assets/Resources/Materials/WorldTopoBackground.mat` (applies next Play): `_Levels` / `_NoiseScale` / `_LineWidth` / `_Speed` / `_Intensity` / `_FBM2Freq` / `_LineColor` as before.
- Palette-bound by the binder: `_BgColor` = `HpBarPlayerColor`, `_RedColor` = `HpBarEnemyColor`, `_LineColorRed` = enemy x 0.55.
- Presenter-owned: `_SplitWorldY` (written through `WorldTopoBackground.SetSplitWorldY`), the ghost band uniforms (through `SetGhostBand`) and the flash alphas (through `SetFlashAlpha`).
- `HpStripPresenter`: `shareTweenDuration` (0.25), `fillSettleOvershoot` (1); Stage 2 adds the canvas bar's tunables as code defaults (inspect the runtime-created object to live-tune, then bake into the fields): `ghostHoldDelay` 0.35, `ghostCollapseDuration` 0.43, `ghostBaseAlpha` 0.8, `ghostMinDelta` 0.004, `flashPeakAlpha` 0.85, `flashInDuration` 0.1, `flashOutDuration` 0.12, `healFlashAlpha` 0.75, `healFlashDuration` 0.45, `shakeDuration` 0.32, `shakeAmplitudeFactor` 0.12, `shakeMinPx` 2, `shakeMaxPx` 14, `shakeVibrato` 10.

## Global Constraints

- CRLF line endings, tab indentation, English comments and docs, why-only comments (`docs/CommentPolicy.md`).
- After every `.cs` edit: `refresh_unity` (`compile: request`), confirm `isCompiling == false` AND the assembly DLL mtime is newer than the source. Before every `run_tests`: `EditorSceneManager.SaveOpenScenes()` (pre-approved). Full-suite `init_timeout: 180000`.
- While the Unity window is unfocused (the normal state during agent work) the compile may only be queued: try `refresh_unity` (`mode: force`, `compile: request`) first and confirm it landed; otherwise it lands when the user clicks the window. The offline `dotnet build` on temporary csproj copies is the compile gate until then.
- The shop's "no red" depends on `ShopUXManager.cameraMaxY == 0` (scene value). Upward shop scroll would reveal the enemy region above the shop page.
- Scene edits via `execute_code` + `SaveOpenScenes` (pre-approved); after saving, diff the scene file to confirm only the intended lines changed.
- Commit straight to `main`, one commit per stage, after the user's Play confirmation.

## Review Focus

1. Shop wheel scroll is downward only (`cameraMaxY: 0`). If that ever opens up, the rest split must move with it.
2. The strip must sort below every canvas: `sortingOrder = -2` (Global Canvas is -1). Anything added to a canvas at order >= -2 covers the strip again.
3. The displayed HP is the LIVE HP whenever no hit is pending (`CombatInfoDisplayer.GetDisplayed*Hp`), so there is no "0/0" window. The opening share is still taken from max HP because the travel edge fires before combat shows anything.
4. Leaving combat must NOT reset the split — Result keeps it. The reset happens when a settled shop is reached (off-screen).
5. Red lines are a 0.55 multiply of the enemy color: dark red on a full red page. Contrast is R9, deferred.
6. Overlays were absent between Stage 1 and Stage 2 (a hit only moved the boundary). Stage 2 (2026-12-13) ports ghost / flash / heal and the split shake; the low-HP pulse is dropped by user ruling.

## Stage 1 — Narrative core

Delivers the whole choreography with the HP-driven boundary. Ghost / flash / pulse / shake overlays are absent until Stage 2.

- [x] **Task 1: Shader region model** — `Assets/Shaders/ContourLinesBackgroundWorld.shader`
	- Region test stays `redMask = smoothstep(split - aa, split + aa, y)`; the comment now documents the strip region model and names `HpStripPresenter` as the owner. Lines composite unchanged (still last).

- [x] **Task 2: Pure math + EditMode goldens** — new `Assets/Scripts/UXPrototype/HpStripMath.cs`, `Assets/Scripts/Editor/Tests/HpStripMathTests.cs`
	- Page bottom/top, `BoundaryY(share)`, `PlayerShare` (NaN when both are 0), `TravelProgress`, `SweepY`, `BoundaryScreenY`, `IsEnemyRegion` (CPU mirror of the shader), `SheetSortingOrder`.
	- 15 goldens: page edges, share rules, unequal max HP, both sweep directions on screen, pick continuity, overshoot, the rest rule, the selection slot after the sweep, the return rule, sorting order.

- [x] **Task 3: Binder** — `Assets/Scripts/UXPrototype/WorldTopoBackground.cs`
	- `sortingOrder = -2` (+ `VISUAL-FIX(2026-12-13)` block); exposes `Me`, `Ready`, `PageHeight`, `ShopTopY`, `CombatOriginY`, `SplitWorldY`, `SetSplitWorldY`.
	- Rest split = shop top (was the combat center); `_BgColor` binds to `HpBarPlayerColor`; the stale "depth-testing over the sheet" comment is corrected (Transparent / ZWrite Off: order decides).

- [x] **Task 4: Presenter** — new `Assets/Scripts/UXPrototype/HpStripPresenter.cs` (runtime-created, AfterSceneLoad, `LateUpdate`)
	- States `Rest` / `Sweeping` / `Boundary`. Travel edges: ToSelection = rest split; ToCombat = sweep that tracks the rig; landing after ToCombat = boundary on the displayed reading; settled shop in `Boundary` = rest.
	- Combat poll: displayed HP share -> `BoundaryY`, OutBack tween scaled by `CombatAnimationSpeed.SpeedScale`; the first target after a rest state snaps.

- [x] **Task 5: Retire the canvas bar in the scene** — `Assets/Scenes/GameScene.unity`
	- `HPBarRoot` and `HPBarPresenter` set inactive (the only two lines the save changed). They were the only active children of the Global Canvas. The old class file stays until Stage 3.

- [x] **Task 6: Docs** — `docs/RenderLayering.md` (ladder: strip -2 / Global -1 / cards 0 / phase canvases +1), `docs/PhaseTransition.md` (new "Cross-page HP strip" section, stale compare-bar clauses updated), `docs/RegressionChecklist.md` (row 177; rows 52 / 53 / 142 / 143 annotated).

- [x] **Task 7: Gates**
	- [x] Offline `dotnet build` (temporary csproj copies): 0 errors, 25 pre-existing warnings, all new symbols present in the DLLs.
	- [x] Editor compile landed (DLL newer than every source); targeted `run_tests` (`HpStripMathTests`, total 15, 15 passed) and the full EditMode suite: 980 = 979 passed / 0 failed / 1 skipped (+15 against the pre-change count; the skip is the pre-existing `[Ignore]`).
	- [x] Commit after the user's Play check — Play passed (user, 2026-12-13); committed `c717f0cb` and pushed to `origin/main` the same day.

## Stage 2 — Effects port (implemented 2026-12-13, after the Stage 1 Play check)

The canvas bar's overlays move into the same fragment, composited BEFORE the lines so lines stay on top.

- Shader uniforms: `_OverlayColor` (white), `_GhostPlayerY0/_Y1/_Alpha`, `_GhostEnemyY0/_Y1/_Alpha`, `_FlashPlayerAlpha`, `_FlashEnemyAlpha` (two alphas so a simultaneous two-sided hit can flash both regions; the first draft's single `_FlashSide`/`_FlashAlpha` could only show one). No pulse uniforms — see the ruling below.
- Composite order: region color -> ghost bands -> flash -> lines.
- Overlay color is white, as on the canvas bar (ghost 0.8, heal 0.75, flash peak 0.85): the lost / regained chunk shows as a white band, a damaged side flashes white.
- Shake (R10): the split itself shakes vertically, along its own normal. It is an additive offset on the split written through `SetSplitWorldY` (base boundary + offset), so it needs no shader uniform, composes with the boundary settle tween, and leaves the contour pattern world-locked. Strength keeps the canvas formula — clamp(shareDelta x screenWidthPx x 0.12, 2 px, 14 px) — converted to world units with `PhaseFlightPlanner.PxToWorld`; duration 0.32 s, vibrato 10, randomness 0; a new hit restarts it, as before.
- `HpStripPresenter` gains the `CombatHPBarPresenter` state machine verbatim: per-side damage/heal classification, ghost edge accumulation with hold + collapse, flash in/out, heal flash, shake. Every tunable carries over; the boundary / ghost / flash animations are `DOTween` tweens on strip setters. The shake is a manual decaying-sine clock (`TickShake`) rather than a DOTween tween: it is an offset that must compose with the settle tween and restart on a new hit.
- **Ruling (2026-12-13, user): the low-HP pulse is NOT ported.** The canvas pulse faded the segment alpha toward the page background; on the strip the player region color (`HpBarPlayerColor` 0.749 / 0.737 / 0.710) and the camera clear gray (0.741 / 0.729 / 0.702) are 2/255 apart, so the player-side pulse would be invisible. The user chose to drop the feature instead of introducing a new pulse color.
- Tests: pure goldens for ghost band Ys from a share range (`HpStripMath.BandForShareRange`) and for the shake strength clamp (`HpStripMath.ShakeStrengthPx`): `HpStripMathTests` 18/18.
- Play checks (Stage 2): a hit shows the white band on the lost chunk, holds, then collapses INTO the new boundary (pivot at the new boundary: the side that gained ground swallows the chunk — same reading as the canvas bar); the damaged side flashes white; the boundary shakes up and down, harder on bigger hits and never below 2 px; a heal shows a fading band and cancels that side's ghost; contour lines stay on top of every overlay.
- **Status (2026-12-13): implemented and Play-verified.** Editor compile landed (shader error-free); `HpStripMathTests` 18/18; full EditMode 983 = 982 / 0 / 1 (+3 goldens; the skip is the pre-existing `[Ignore]`). Play probe (`unity-playmode-verify`, the real Shop → selection → pick → combat flow, run at the user's request): player-damage ghost max 0.800 / 0 at +1.0 s, flash max 0.848 / 0 at +0.35 s, vertical shake ±0.053 world (4-dmg hit) with sign changes, band `[new, old]`; enemy damage band `[old, new]`, enemy uniforms 0.800 while the player's stay 0, and a 14 px-clamped shake max 0.2168 (expected 0.2293); heal band 0.725 fading to 0 by +0.6 s with no flash/shake; boundary settles to the displayed share (23.71 on 21/46, 22.396 on 8/23). Screenshots (`tools/outputs/hp-strip-2026-12-13/`): the white band sits on the lost chunk, the damaged side flashes white while the other side keeps its color, contour lines stay on top. The stimulus used the production `SnapshotHpDisplay` / `CommitHpDisplay` pair, and the phase flow used the same production calls the Exit button / pick invoke (T2 — a physical click was not simulated). Committed as the Stage 2 commit.

## Stage 3 — Cleanup (after the Stage 2 Play check)

- Delete `Assets/Scripts/UXPrototype/CombatHPBarPresenter.cs` (+ meta) and the `HPBarRoot` / `HPBarPresenter` scene objects.
- Re-check `GameColorPalette.hpBarShadow` consumers (`GameColorPaletteWiringTests`) before removing the field.
- Mark RegressionChecklist rows 52 / 53 / 142 obsolete; final doc pass (`docs/UIUX_Guidelines.md` §3.6 background line).
- `AGENTS.md`: swap `CombatHPBarPresenter` -> `HpStripPresenter` in the two file lists (size-neutral; the file has ~1 KB headroom, so no new rule line without condensing).

**Status (2026-12-13): implemented.** `CombatHPBarPresenter.cs` (+ meta) and the `HPBarRoot` / `HPBarPresenter` scene objects are deleted; the bar hierarchy went with the root (`BarClip`, `PlayerSeg` / `EnemySeg`, both ghosts and flashes, `BarShadow`). `GameColorPalette.hpBarShadow` was **kept**: after the deletion its only consumer is `GameColorPaletteWiringTests`, and removing the field would churn the palette asset + the wiring test for no visual gain. Checklist rows 52 / 53 / 54 / 142 are struck through as Obsolete 2026-12-13 — row 54 was added because it is equally bar-specific (rounded corners on the deleted `HPBarRoot/BarClip`); rows 69 / 158 / 248 were trimmed of references to the deleted class. `docs/UIUX_Guidelines.md` §3.6 (background line), `docs/RenderLayering.md` (Global Canvas bullet) and `docs/PhaseTransition.md` (compare-bar clause) now say deleted. `AGENTS.md` file lists swapped; the file is 31,692 bytes (under the 32,768 limit). The scene save relocated the `Global Volume` and `CurrentRoot` YAML blocks to different positions (identical fileIDs and content — serialization order only; not an object change). EditMode stays at 983 = 982 / 0 / 1 (presentation-only deletion).

## Verification matrix (Play, user)

| # | Step | Check |
|---|---|---|
| 1 | Shop, wheel down | all gray, lines visible |
| 2 | Leave shop | red enters from the top, fills the screen by landing |
| 3 | Selection dwell | all red; pick a candidate |
| 4 | Selection -> combat | gray rises from the bottom edge, lands at the opening share with the camera; no jump at the pick |
| 5 | Combat | boundary follows HP on each hit; lines visible on both regions |
| 6 | Result | final ratio kept |
| 7 | Continue to shop | final ratio scrolls up and out, then gray, shop slides in; no red on the way down |
| 8 | Repeat 2-7 once | identical |
| 9 | `-odseed 5` bypass | hard cut into the opening split, boundary tweens on hits |
| 10 | Selection page off | shop -> combat: red descends from the top edge to the middle |

## Rollback

- Stage 1: re-enable `HPBarRoot` + `HPBarPresenter` in the scene and revert the shader / binder. The presenter is runtime-created, so no scene rollback is needed for it.

## Stage 1 status (2026-12-13)

Play check passed (user, 2026-12-13). Committed as `c717f0cb` and pushed to `origin/main` the same day (13 files, Stage 1 only; the HP-bar diagnostic logs, the unrelated `TestManager.autoSpace` work and the shop tuning in the working tree were left out of the commit). Offline build green, editor compile landed, EditMode 980 = 979 / 0 / 1. Two implementation deviations from the first draft of this plan, both simplifications with no narrative change: the static selection band was dropped (see Architecture), and the push-up tracks the camera rig instead of running its own tween (see Choreography).

Shake ruled (R10, 2026-12-13: docs updated). Stage 2 approved, implemented and Play-verified the same day (see its status bullet).
