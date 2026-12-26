# Plan: Outer-Loop Settle Play Matrix Test Tooling (2026-12-15)

> Status: implemented
> Evidence: Implemented 2026-12-15; Result->Shop scenario in 6fd10331; OLM-1..10 and OLM-184 in OuterLoopMatrixProbe.cs
> Note: Play matrix execution still pending; RegressionChecklist row 185 still carries pre-dim-overlay 4-pack wording.

> 原状态: IMPLEMENTED IN CODE (2026-12-15) - offline Roslyn and Unity Editor compile-clean;
> **NOT Play-verified**. No Play run was made for this plan.
>
> Acceptance contract: the ten-row `Verification matrix (Play)` in
> `plans/plan-settle-mode-left-column-2026-12-14.md` (condensed into
> `docs/RegressionChecklist.md` row 185; row 184 is the one adjacent pending Play check
> taken into scope). The matrix is not restated here.
>
> User scope rulings (2026-12-15): the scroll seam is IN; checklist row 184 (upgrade
> frame capacity) is IN; row 183 (panel refit) is OUT. No scene/prefab change is planned;
> the one approved runtime edit is the editor-only scroll seam in §6.1.

## 1. Goal

Make a matrix row cheap to set up, cheap to observe, and cheap to repeat:
one named seed gets the game to the needed settle state, one snapshot says what the
rendered page currently shows, and one probe sequence turns that into PASS/FAIL evidence.
The tooling removes the grind around the Play check; it does not replace the acceptance
check. The final human pass (looks right, real mouse path, real run-end landing) still
owns the tick in the regression checklist.

## 2. Why the current probe flow is expensive

- **Reaching a state is the expensive part.** A real run is 4 / 7 / 10 battles and the
	settle visit opens only after the terminal Result -> Shop travel. E6 proved one
	settlement by writing an ad hoc `execute_code` probe that injected a session at G0.
	Every new shape (0 picks, G4 / G8, 4-slot row, graduated account) currently needs a
	fresh script or a real run.
- **There is no sandbox.** `ShopSettleMode.Exit()` calls `MetaProgressStore.Save()` and
	`MetaStateClient.CommitSettlement()`, then `ResetRunForNewRun()` /
	`RebuildShelfAfterSettle()`. In Play Mode `MetaProgressStore.Save` writes the real
	`meta_progress.json`; `ResetRun` also calls `RunRecorder.StartRun()` and
	`OpponentDeckCache.OnRunStarted`, and commits flush through the outbox when
	`ServerConfig.Active.enabled` is on. A seed that only calls `Replace(progress)` would
	leak test data into the player's real mirror / journal.
- **A session is not the whole fixture.** `ShopSettleMode` reads `MetaProgressStore.Current`,
	`PendingSettlement`, the shop pool and `MetaConfigSO`, but the slot expectations at the
	settle visit and on `开始新局` also read `PhaseManager.concludedRuns` and
	`_isRunEnded` through `GamesForCurrentRun()`: the visit grades the concluded run
	(steps back one G), the exit after `ResetRun` grades the new G. Seeding only a session
	would leave the exit slot math on the old G and produce a false failure.
- **The page has no read API.** `ShopSettleStage`, `PackLabel0`, `SettleCard_<id>` and the
	LV row are runtime-built children of a runtime-created component. Almost every field
	that would answer a matrix row is private (`_panelShown`, `_forwardReady`, `_header`,
	`_packButtons`, `_spreadTotal`, `_flipped`), and the three `ShopSectionPanels` are
	equally private. Today every probe copies reflection lookups and hand-rolled checks.
- **Several rows are motion, not state.** Hover label swap, the 0.42 s landing, the
	squash flip, the 0.32 s exit flight, the deny wiggle (0.08 + 0.11 + 0.11 + 0.11 +
	0.15 + 0.12 s with defaults) and camera scroll all need frame sampling and time
	windows. The existing `unity-playmode-verify` sampler is copied into each probe.
- **Input is not injectable without a seam.** `ShopUXManager.HandleCameraScroll` reads
	`Input.GetAxis("Mouse ScrollWheel")` directly. A seam is approved in §6.1 so row 7
	can drive the real scroll logic at T2; the actual OS wheel path still stays a T1
	manual check. Pointer hover/press paths are private `OnMouseEnter` / `OnMouseDown` /
	`FinishPress` handlers, so the existing probes call the production handler via
	reflection (T2) rather than the OS cursor.
- **The matrix text had drifted from the source in one place (corrected 2026-12-15).** Row 6 said
	"4-pack row (G8+, or the run-10 first row)". `MetaSettleService.BeginSession` rolls
	K=4 at `games >= 8` and then appends the fixed XP offer on the run-10 first row, so
	that row has **5** slots (`MetaSettleSessionTests.Run10FirstRow_CarriesTheFixedXpOffer`
	already asserts 5). The matrix now reads 4-slot G8 / 5-slot run-10, and the tooling
	covers both as its own cases (`G8_WideRow`, `G10_FixedXp5`).

## 3. Shape: four editor-only pieces

The tool code lives under `Assets/Scripts/Editor/PlayTools/` (default editor assembly,
never in a player build). One EditorWindow is the human entry; the same static API is
callable from an `execute_code` probe. The single runtime file edit is the approved
editor-only scroll seam in `Assets/Scripts/UXPrototype/ShopUXManager.cs` (§6.1); no
scene or prefab changes are needed for slices 1-3.

| Piece | File (working name) | Job |
|---|---|---|
| Playground | `OuterLoopPlaygroundWindow.cs` | A `Tools/Outer Loop Playground` window: preset buttons, live readout, Run auto-subset button |
| Fixtures | `OuterLoopPlayFixtures.cs` | Sandbox the test data; enumerate presets; build the progress / session / phase state; land in the shop |
| Snapshot | `OuterLoopUiSnapshot.cs` | One read-only DTO of what is currently rendered (state, text, world rects, visibility) |
| Probe kit | `OuterLoopProbeKit.cs`, `OuterLoopMatrixProbe.cs` | Pointer/flip drivers, frame sampler, waits, motion signatures, and the matrix assertions that emit `[PROBE PASS/FAIL/SKIP]` |

The EditorWindow is deliberately not an in-game debug panel: it is not shipped, it
holds no gameplay state, and it can be replaced or removed without touching a build.
Do not add these checks to the EditMode NUnit assembly or to PlayMode Test Runner:
timing-driven UI is verified as a coroutine probe per `unity-playmode-verify`; pure
helpers (wrappers, expected-value math) may have ordinary EditMode tests.

## 4. Fixtures: named seeds over a disposable sandbox

### 4.1 Sandbox (once per Play session, before any seed)

- Keep an in-memory disabled copy of `ServerConfig` as `ServerConfig.Active` for the
	Play session (clone the real asset, set `enabled = false`); never edit the asset.
	This turns `MetaStateClient.FetchAndMerge` / `CommitSettlement` and
	`UploadOutbox.IsUploadEnabled` into no-ops.
- Point every file seam that the exit path reaches at a temp folder:
	`MetaProgressStore.OverrideFilePathForTests`,
	`RunRecorder.OverrideDirectoryForTests`,
	`OpponentDeckCache.OverrideDirectoryForTests`,
	`UploadOutbox.OverrideFilePathForTests` (whichever static overrides exist for the
	touched stores). The real `meta_progress.json`, outbox and run journal are never
	written.
- Restore the overrides / `ServerConfig.Active` on Play exit (an InitializeOnLoad
	`EditorApplication.playModeStateChanged` hook) and by an explicit `End Sandbox` button.
	Do NOT restore while a seeded mode is still live (closing the window in Play keeps the
	sandbox): a later `开始新局` would Save the seed to the real mirror. Log one
	`[OUTERLOOP SANDBOX] ...` line with the temp folder.
- The window refuses to seed outside Play Mode or outside the Shop phase, and refuses
	while `ShopSettleMode.Active` is already true. A fresh Play session per scenario
	batch is the reset; do not try to "undo" a seed with more mutation.

### 4.2 Seed operation

`OuterLoopPlayFixtures.Seed(preset, seed)`:

1. Build a fresh `MetaProgress` (career XP / picks / owned set as the preset defines).
2. Build the pool with `MetaPoolProvider.Build(shop.shopPoolRef)` - the same pool the
	 mode uses, not a raw deck list.
3. Call the production `MetaSettleService.BeginSession(progress, pool, cfg, games,
	 new System.Random(seed), firstPickIndex, granted, xp)`. This rolls the rows, sets
	 `PendingSettlement`, and gives the run-10 extra slot for free; the tool does not
	 hand-build rows except in an explicitly labelled `SyntheticRow` scenario.
4. Write the phase state the exit reads: `concludedRuns.value = games` and set
	 `PhaseManager._isRunEnded = true` (reflection, T3). G is "concluded runs after this
	 run-end"; the visit grades the previous G internally, the exit after `ResetRun`
	 grades this G. Where a scenario can be observed during the visit, also seed the
	 session count / wins consistently (or state in the log which fields are synthetic).
5. Re-enter through the production entry `ShopManager.EnterShop()` (it calls
	 `ShopSettleMode.TryActivate` before `GenerateShopItems`, so the shelf is suppressed
	 and the board list is cleared). The scene's `onEnterShopPhase` UnityEvent does not
	 re-fire, so invoke the same spawn calls the listener makes:
	 `ShopUXManager.Instance.InstantiatePlayerDeckPhysCards()` and
	 `InstantiateShopPhysCards()`. This is the E6-style T2 landing, not a T1 run-end.
6. Log `[OUTERLOOP SEED] preset=... G=... granted=... seed=... rows=[卡包 counts/labels] tier=T3`.

Seed only succeeds when `ShopSettleMode.ShouldActivate` can be true -
`PhaseTransitionDriver.Available` must be true (`PhaseTransitionConfigSO.enabled`,
not batch, `TestManager.overrideCombatSeed == 0`, not NullVisuals). If not, log the
failed condition instead of silently changing the config; the asset already has
`settleModeEnabled = 1` since E6.

### 4.3 Presets

G below is `concludedRuns` after the run-end (the run that just ended produced this G).

| Preset | G | Session seeded | Serves matrix rows |
|---|---|---|---|
| `G1_ThreePicks` | 1 | `games=1`, granted 3, first pick 1, K=3 | 1, 2, 3, 7, 8, 9 |
| `G1_LastPick` | 1 | `games=1`, granted 1 | 4 (fewest steps to `开始新局`) |
| `G1_ZeroPacks` | 1 | `games=1`, granted 0 (BeginSession still stores the session) | 5 |
| `G4_Exit` | 4 | any non-zero grant, `games=4` | 4 at the G4 boundary (new run 03 / 03) |
| `G8_WideRow` | 8 | `games=8`, granted >= 1, K=4, seed chosen for long kind labels | 6 (4-slot row), 4 at G8 (new run 04 / 04) |
| `G10_FixedXp5` | 10 | `games=10`, `xp` tier 0, granted >= 1; first row is 5 slots (4 + fixed XP) | 6 (the real K+1 edge) |
| `Graduated_WithPicks` | 10 | `owned` = every `TypeID` in the built pool; still granted >= 1 | 10 |
| `G21_MaxSlots` | 21 | `granted=0`, `deckSlotPurchasesRef` / `upgradeSlotPurchasesRef` = 10; the ended run grades at G20, so the 14 ceiling is reached; 14 deck slots + 14 upgrade frames (5 rows) | 184 |

The preset table is the single source the window and the runner share. To get the
long-label case without fabricating a row, `G8_WideRow` tries seeds 1..64, reads the
row through the real roll, scores `OfferLabel` length and records the chosen seed;
the seed is printed in the window and in the log so anyone can reproduce it. Labels
come from the row exactly as rolled. If a seed has no long kind, that is logged, not
silently called a pass.

## 5. Snapshot: one read-only DTO of the live page

`OuterLoopUiSnapshot.Capture()` reads the live scene through a single adapter file
(reflection for private fields, `Transform.Find` for the runtime-built names, with a
loud `[PLAYTOOLS FAIL] missing member ...` if a name drifts - never a silent zero).
Geometry is read from the current renderers / TMP bounds as world-space axis-aligned
rects; it is not recomputed from `Layout` defaults. The DTO is plain data and can be
printed as text or JSON.

- **Mode / queue**: `Active`, stage built, `panelShown`, `endState`, `forwardReady`,
	`exitScheduled`, `CurrentPick`, `Picks.Count`, per-pick row label strings, claimed
	flags, session.Games, open id / revision.
- **Texts**: raw + tag-stripped header (`卡包 n/m`), LV chip text, XP fill 0..1, all
	pack labels (rest text), leave-button label.
- **Geometry** (rect + active + on-screen): LV row, pack panel, pack header, every
	pack face and label button, every spread item, deck panel + header + both counters,
	upgrades panel + header + both counters, shop panel, reroll button. A `Rect`
	overlap helper lives next to it so "header below pack panel", "row stays in the
	left column", "nothing overlaps 商店升级", "label inside its button" are plain
	comparisons.
- **Spread**: cards / tiles count, each `ShopSettleFlipCard.Flipped`, face-up state,
	type id or roster id, bounds, and whether anything is still in the stage after a
	flight.
- **Page behind the mode**: shelf board count and spawned shop-phys count, spawned
	player deck cards + empty frames, spawned utility cards + frames,
	`utilityPanelMaxSlots`, deck / upgrade counters, `deckSize`, `maxDeckSize`,
	`upgradeCap`, `maxUpgradeSlots`.
- **Buttons**: leave button (`IsDisabled`, `IsPointerOver`, visual offset from the
	button root), every `ShopCardView.priceButton` on the spawned player and utility
	lists (`IsDisabled`, its TMP price text, card type id / index, isShopItem).
- **Run state**: `IsRunEnded`, `ConcludedRuns`, `sessionNum`, `purse`,
	`playerStatusRef.hp` / `hpMax`, deck type ids, `MetaProgressStore.Current` XP / picks
	/ owned count, `PendingSettlement` presence, `ShopInputGate.Blocked`.
- **Adjacent check in scope**: `OLM-184` uses these rects and frame counts to assert
	the pending checklist row 184 (upgrade frames and counters above 9, up to 14).
	Checklist row 183 (panel refit) is explicitly **out of scope** (2026-12-15 user
	ruling); the snapshot may still print panel rects for debugging, but the runner
	makes no 183 assertion.

## 6. Probe kit: drivers, frames, signatures

### 6.1 Drivers (report their tier on every line)

- `Hover(PhysButton)` / `Unhover`: call the production `PointerEnterCommon` /
	`PointerExitCommon` (the bodies of `OnMouseEnter` / `OnMouseExit`) via reflection.
- `Click(PhysButton)`: hover -> call `OnMouseDown` -> call `FinishPress(true)`.
	This runs the same private bodies the engine's mouse messages run and is enough to
	exercise `_worldAction`, the label swap and the gate. It does **not** prove the
	collider hit target or the real `Input.GetMouseButtonUp` poll; those stay T1 manual.
- `Flip(GameObject item)`: call `ShopSettleFlipCard.OnMouseDown` (what E6 did), then
	wait for `Flipped` and the forward button state.
- `ScrollBy(float)`: **in scope (2026-12-15)** - the single approved runtime edit, in
	`Assets/Scripts/UXPrototype/ShopUXManager.cs`: split `HandleCameraScroll` into the
	legacy input read (`Input.GetAxis("Mouse ScrollWheel")`) and one shared
	`ApplyScrollDelta(float)` that owns the existing gates (enabled / camera / target,
	transition, Shop phase, |delta| < 0.001, enlarged block), the dynamic clamp, camera
	write and enlarged-card notify. The normal input path calls this same method with
	the axis value. An editor-only wrapper (`#if UNITY_EDITOR`,
	`ApplyScrollDeltaForProbe(float)`, returning the applied delta) is the seam the
	probe calls as `ScrollBy(delta)`. No gameplay change; probe evidence stays T2 (the
	actual OS wheel path is the T1 manual check). Do not set the camera transform
	directly.
- Drivers log e.g. `driver=T2(reflection)` and the probe line logs
	`seed=T3(progress/session/phase)`. A seeded click is never reported as T1.

### 6.2 Frame sampler and waits

- `Sample(seconds, channels)`: one row per frame per track, `Time.unscaledTime`,
	`Time.frameCount`, values from fields/delegates. Reuse the
	`unity-playmode-verify` sampler pattern; do not copy the 150-line body into every
	probe again.
- `WaitFor(predicate, timeout)` polls semantic state (spread count equals expected,
	all `Flipped`, button enabled, header text changed, `Active == false`, shelf
	populated) and returns the elapsed seconds. Never sleep a fixed time and assume.
- Signatures: pulse scale ratio / settle (skill canon), deny wiggle = peak
	`|visualGroup.localPosition - rest|` at least `0.5 * denyShift` from the live
	button instance, then back to rest, no state change; label swap = exact text change
	while `IsPointerOver`; flight = item count disappears after `exitFlight`; settle =
	last 0.2 s within epsilon.
- `Application.runInBackground = true`; every polled-state probe asserts
	`Time.frameCount` climbed during the window. Positive control before silence:
	hover an enabled button and detect its lift/label swap before asserting that the
	disabled button's wiggle was the only motion; for row 5/10 assert the pack panel is
	really absent while a 3-pick seed in the same session had it present.
- Results: one `[PROBE PASS|FAIL|SKIP] OLM-<row><letter> ... expected=... actual=... tier=...`
	line per assertion, `[PROBE COVERAGE]` and `[PROBE DONE] pass= fail= skip=`.
	On FAIL append the first samples of the failing track and the scenario seed.

## 7. Matrix runner

`OuterLoopMatrixProbe` runs the same scenarios non-destructive first, destructive
(`开始新局`, a real sell) last, inside one Play session. Rows 1-10 get IDs OLM-1..OLM-10.
The window's `Run auto subset` and an `execute_code` call start the same coroutine on
a temporary editor-only host.

| Row | Seed / state | What the probe does and reads | How far it automates |
|---|---|---|---|
| 1 | `G1_ThreePicks` | snapshot: left column stack order and gaps, deck header below pack panel, upgrades panel/header/counters present with rect inside, no active dim, shop panel hidden, reroll inactive, leave button disabled and still `离开商店` | auto (snapshot, seeded state) |
| 2 | above | hover `PackLabel`, assert `选择`; click, wait landing; all spread items face-down; click all but the last -> button still disabled / `离开商店`; click last -> enabled, `下一卡包` (or `开始新局` when last) | auto with handler drivers |
| 3 | after row 2 (not last pick) | click `下一卡包`; wait header `卡包 2/3`, next pick's packs, button disabled and label back to `离开商店`; old spread disappears after the flight window | auto with handler drivers |
| 4 | `G1_LastPick`, `G4_Exit`, `G8_WideRow` | flip last -> label `开始新局`; click; wait `Active == false`; shelf data + phys shelf respawned; deck cards + frames, upgrade frames at new run start (02/02 below G4, 03/03 G4-7, 04/04 G8+); hpMax equals `UtilityShopBonus.ComputeHpMax(...)` inputs; purse equals default start funds + first-shop payday; panels back to shelf layout; button enabled `离开商店`; LV row gone | auto for state and slot math; real run-end landing remains T1 manual |
| 5 | `G1_ZeroPacks` | snapshot: pack panel/header absent, deck panel directly under LV row, `开始新局` enabled at once; LV text; no stray `n/m` | auto |
| 6 | `G8_WideRow` (4 slots) and `G10_FixedXp5` (5 slots), chosen seeds | every pack face and label inside the left column; no overlap with `商店升级` panel/header/counters; every label's rendered bounds inside its label button face; record labels and seeds | auto |
| 7 | `G1_ThreePicks` | T2 seam: drive `ApplyScrollDeltaForProbe` down to the floor and back up; assert camera offset moves and clamps per `ComputeDynamicMinY`, deck cards become visible then return, and the offset restores. Then confirm with the real mouse wheel | auto via the approved seam (T2); actual wheel is still manual T1 |
| 8 | `G1_ThreePicks` pick state | hover disabled leave button -> sample visual group ~0.9 s: peak at least 0.5 * denyShift, returns to rest, CurrentPick/session unchanged, no exit; positive control: hover enabled pack label -> hover lift/label swap detected | auto with sampler |
| 9 | `G1_ThreePicks`, then exit | every spawned deck / utility price button `IsDisabled`; hover/click one -> deny wiggle + no purse/deck change; after `开始新局`, spawned cards' buttons are enabled and one sell changes purse/deck (destructive, last) | auto with handler drivers |
| 10 | `Graduated_WithPicks` | snapshot: all pool type ids owned, pack panel/header absent, deck panel directly under XP bar, `开始新局` enabled at once, LV equals `CompletedPicks(session, true)`; positive control: `G1_ThreePicks` did draw the panel | auto |

The last three columns matter: an automated green here is evidence at
"T3 seed + T2 handler/snapshot", not the T1 acceptance. After the runner is built a
single manual Play pass is still required for the matrix tick (looks right, actual
cursor raycast/hover, real wheel, real run-end + terminal button + camera travel).

**`OLM-184` (checklist row 184, in scope):** seed `G21_MaxSlots` (or a variant with
13 deck slots): assert the active upgrade frame count equals
`min(upgradeCap, utilityPanelMaxSlots)`, the 14 frames form 5 rows, the header and
`N/M` counter text agree with the frame / cap counts, the deck band forms 5 rows at
13-14 slots, and the approved scroll seam reaches the last row. With cap <= 9 the
old layout is unchanged. Row 183 is excluded: do not add a 183 assertion.

## 8. Build order and exit criteria

### Slice 1 - Sandbox + presets + minimal window (highest return, no snapshot yet)

`OuterLoopPlayFixtures`, `OuterLoopPlaygroundWindow` with the preset buttons, seed
field and a 5-line readout (Active, pick n/m, header, button, seed). Window shows
the temp sandbox path and the seed log.

Exit: in a user-approved Play session, the window's preset buttons reach the
`G1_ThreePicks`, `G1_ZeroPacks`, `G8_WideRow` and `Graduated_WithPicks` states;
the real `meta_progress.json`, run journal and outbox are unchanged (mtime/content);
no HTTP request; no runtime code touched. This alone removes the battle grind for
manual testing.

### Slice 2 - Snapshot + layout assertions

`OuterLoopUiSnapshot` plus the window's live readout and `Copy JSON`; assert OLM-1,
OLM-4 (state), OLM-5, OLM-6, OLM-10 and the layout / frame-count part of OLM-184
(via `G21_MaxSlots`; its scroll-reach leg follows the seam in Slice 3). Rect math
stays in one helper file with a few EditMode unit tests (pure, no Play needed).
Missing fields fail loudly.

Exit: seeded snapshots produce the matrix's layout evidence and the row 184 capacity
evidence; the assertion summary is `[PROBE COVERAGE]`-annotated, not just green text.

### Slice 3 - Drivers, sampler, full runner

`OuterLoopProbeKit`, `OuterLoopMatrixProbe`, and the approved `ShopUXManager.cs`
scroll seam (the only runtime edit; editor-only wrapper, no gameplay change):
OLM-2, OLM-3, OLM-7 (via the seam, plus the manual wheel note), OLM-8, OLM-9 and the
OLM-4 exit leg and OLM-184's scroll-reach leg. Add an outer-loop adapter section to
`.agents/skills/unity-playmode-verify/SKILL.md` pointing at the runner and a
`references/settle-matrix-probe.cs` usage example.

Exit: one seeded Play session covers the automated subset with honest per-row
coverage and leaves the T1 legs listed as remaining. Only after the user's real
Play pass should `docs/RegressionChecklist.md` row 185 move from pending to verified.

### Optional later

A "last battle" T1 shortcut (set up the final battle of a run, finish it through a
real combat end, press 查看结算 and let the driver travel land into the settle
visit) would reduce the 4 / 7 / 10-battle wait for the real landing. It is a
separate, riskier fixture because it touches combat/phase state; it is not needed
for slices 1-3 and must still be labelled a shortcut, not a from-scratch T1 run.

## 9. Guardrails / non-goals

- No runtime logic, balance or persistence fix is smuggled into a test tool. The only
	runtime edit is the explicitly approved editor-only scroll seam in §6.1 (no
	gameplay change). If a matrix row fails, log the failure with the snapshot; do not
	edit production to make the probe pass.
- No Play Mode tests added to the suite; no Play execution without the user's
	explicit request. During implementation, compile checks + pure EditMode helper
	tests are allowed; the first Play run of these tools waits for the user.
- The seed is evidence for UI state and handler behaviour only. Every probe line
	carries its tier; `RegressionChecklist` row 185 stays pending until the T1/manual
	pass is actually done.
- No real data is overwritten; no deleting of the existing mirror/outbox/journal.
	A new Play session is the reset.
- Out of scope: checklist row 183 (panel refit, explicitly excluded), portrait layout,
	gameplay/economy acceptance, server commit verification (the E6 server checks are
	separate), and the saved-deck/replay deferred features.

## 10. Scope decisions (2026-12-15) and remaining open point

Settled by the user on 2026-12-15:

- The scroll seam is IN (§6.1), so row 7 becomes a T2 auto check with a separate T1
	real-wheel manual confirmation.
- Checklist row 184 (upgrade frame capacity) is IN: add the `G21_MaxSlots` preset and
	`OLM-184` snapshot assertion.
- Checklist row 183 (panel refit) is OUT; no 183 assertion is added.
- The EditorWindow remains the human entry in Slice 1 (the recommended option; if only
	statics are wanted, Slice 1 can drop the window).

- Row-6 wording confirmed and corrected on 2026-12-15: G8 has a 4-slot row and the
	run-10 first row has 5 slots (K=4 + the fixed XP offer); the design of record's
	"extra 4th slot" wording now reads the extra 5th slot.

## 11. Implementation record (2026-12-15)

- Added `Assets/Scripts/Editor/PlayTools/` (editor-only): `OuterLoopPlayFixtures.cs`,
	`OuterLoopPlayReflection.cs`, `OuterLoopUiSnapshot.cs`, `OuterLoopProbeKit.cs`,
	`OuterLoopMatrixProbe.cs`, `OuterLoopPlaygroundWindow.cs` (+ Unity metas), and the
	pure helper tests in `Assets/Scripts/Editor/Tests/OuterLoopPlayToolTests.cs`.
- Menu entry: `Tools/Outer Loop Playground`. Preset buttons call the sandboxed fixture;
	the window shows the live snapshot, copies its JSON, and starts
	`OuterLoopMatrixProbe` (OLM-1..10 + OLM-184).
- Approved runtime edit shipped: `ShopUXManager.HandleCameraScroll` now reads the wheel
	only and calls the shared `ApplyScrollDelta(float)`; the editor-only
	`ApplyScrollDeltaForProbe(float)` wrapper is the §6.1 seam. No gameplay change.
- Presets implement the §4.3 table. `Seed` also takes `includeUtilityPassive` so the
	row-9 sell-lock leg has an Upgrades-panel card; `ResetRun` restores the default deck.
- **Evidence:** offline Roslyn against Unity's generated `1900b0aEDbg.dag` response files
	- runtime 0 errors, editor 0 errors; Unity Editor asset refresh (Ctrl+R) recompiled
	`Assembly-CSharp.dll` at 21:30:12 and `Assembly-CSharp-Editor.dll` at 21:30:13; a second
	refresh after the sandbox-guard edit recompiled the editor assembly at 21:32:14, no errors.
	**No Play-mode execution of the window, presets or probe has happened yet.**
- Not done in this pass: `docs/RegressionChecklist.md` row 185 still carries the old
	"4-pack row" condensed wording because another active session owns that file; sync
	that one line when the claim clears. Play verification of the matrix stays pending.

## 12. Result -> Shop scenario (2026-12-17)

- Added the editor-only `OuterLoopResultToShopScenario` and a window button
	`Stage Result -> Shop (fresh G1 run end)` in `OuterLoopPlaygroundWindow`.
- The button requires Play Mode, a Shop visit with the settle entry path available,
	`DeckTester.autoSpace` off, and an unblocked shop input gate. It starts a fresh
	sandboxed `MetaProgress`, clears any pending settlement and per-card stats, then
	writes a fresh G1 run-end result (2 wins / 4 battles through `BattlesForRun`,
	`WinTargetForRun`, and 2 losses), so production `SettleOuterLoopRunEnd` creates
	the real pending pack settlement.
- It then invokes production `EnteringResultPhase` on the combat page. The normal
	Result page, `ResultAdvanceButton`, `RequestResultToShop`, camera travel and
	settle-aware `EnterShop` run unchanged; the user clicks the on-screen button
	after it arms. No combat, combat loop or stats recording is simulated.
- The snapshot now prints `phase`, `pendingSettlement`, and the Result button state
	(`none` / `wait` / `armed`) so the window shows the handoff without the Console.
- Scope is T3+T2 (seeded run-end state plus production UI/transition handlers), not a
	real completed run and not T1 visual acceptance. No Play-mode execution was run in
	this implementation pass; the new editor code compiled in Unity with no errors.
