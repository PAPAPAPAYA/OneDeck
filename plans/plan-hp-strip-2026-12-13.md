# Cross-Page HP Strip — World Topo Sheet as the HP Bar (Implementation Plan)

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
- Presenter-owned: `_SplitWorldY` (written through `WorldTopoBackground.SetSplitWorldY`).
- `HpStripPresenter`: `shareTweenDuration` (0.25), `fillSettleOvershoot` (1) — carried over from the canvas bar.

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
6. Overlays (ghost / flash / pulse / shake) are absent between Stage 1 and Stage 2 — a hit only moves the boundary.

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

- [ ] **Task 7: Gates**
  - [x] Offline `dotnet build` (temporary csproj copies): 0 errors, 25 pre-existing warnings, all new symbols present in the DLLs.
  - [x] Editor compile landed (DLL newer than every source); targeted `run_tests` (`HpStripMathTests`, total 15, 15 passed) and the full EditMode suite: 980 = 979 passed / 0 failed / 1 skipped (+15 against the pre-change count; the skip is the pre-existing `[Ignore]`).
  - [ ] Commit after the user's Play check. Play check passed (user, 2026-12-13); commit not requested yet.

## Stage 2 — Effects port (after the Stage 1 Play check)

The canvas bar's overlays move into the same fragment, composited BEFORE the lines so lines stay on top.

- Shader uniforms: `_OverlayColor` (white), `_GhostPlayerY0/_Y1/_Alpha`, `_GhostEnemyY0/_Y1/_Alpha`, `_FlashSide` (-1 none / 0 player / 1 enemy), `_FlashAlpha`, `_PulseSide`, `_PulseAmount`, `_PulseBackColor` (camera clear gray 0.741 / 0.729 / 0.702).
- Composite order: region color -> pulse blend -> ghost bands -> flash -> lines.
- Overlay color is white, as on the canvas bar (ghost 0.8, heal 0.75, flash peak 0.85): the lost / regained chunk shows as a white band, a damaged side flashes white.
- Shake (R10): the split itself shakes vertically, along its own normal. It is an additive offset on the split written through `SetSplitWorldY` (base boundary + offset), so it needs no shader uniform, composes with the boundary settle tween, and leaves the contour pattern world-locked. Strength keeps the canvas formula — clamp(shareDelta x screenWidthPx x 0.12, 2 px, 14 px) — converted to world units with `PhaseFlightPlanner.PxToWorld`; duration 0.32 s, vibrato 10, randomness 0; a new hit restarts it, as before.
- `HpStripPresenter` gains the `CombatHPBarPresenter` state machine verbatim: per-side damage/heal classification, ghost edge accumulation with hold + collapse, flash in/out, heal flash, low-HP pulse, shake. Every tunable carries over; tweens become `DOTween.To` on strip setters.
- Tests: pure goldens for ghost band Ys from a share range and for the shake strength clamp.
- Play checks (Stage 2): a hit shows the white band on the lost chunk, holds, then collapses INTO the new boundary (pivot at the new boundary: the side that gained ground swallows the chunk — same reading as the canvas bar); the damaged side flashes white; the boundary shakes up and down, harder on bigger hits and never below 2 px; a heal shows a fading band and cancels that side's ghost; below 25% share a side pulses between its color and the background gray; contour lines stay on top of every overlay.

## Stage 3 — Cleanup (after the Stage 2 Play check)

- Delete `Assets/Scripts/UXPrototype/CombatHPBarPresenter.cs` (+ meta) and the `HPBarRoot` / `HPBarPresenter` scene objects.
- Re-check `GameColorPalette.hpBarShadow` consumers (`GameColorPaletteWiringTests`) before removing the field.
- Mark RegressionChecklist rows 52 / 53 / 142 obsolete; final doc pass (`docs/UIUX_Guidelines.md` §3.6 background line).
- `AGENTS.md`: swap `CombatHPBarPresenter` -> `HpStripPresenter` in the two file lists (size-neutral; the file has ~1 KB headroom, so no new rule line without condensing).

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

Code, scene and docs are in the working tree, uncommitted. Offline build green, editor compile landed, EditMode 980 = 979 / 0 / 1. Two implementation deviations from the first draft of this plan, both simplifications with no narrative change: the static selection band was dropped (see Architecture), and the push-up tracks the camera rig instead of running its own tween (see Choreography). Waiting for the user's Play check before the Stage 1 commit.

**Play check passed (user, 2026-12-13).** Commit not requested yet. Shake ruled (R10, 2026-12-13: docs updated, no code). Stage 2 waits for the go-ahead.
