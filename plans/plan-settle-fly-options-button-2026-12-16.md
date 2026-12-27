# Settle Mode — Fly-Away Targets the ❚❚ Options Button's Live Position (Fix Plan)

> Status: implemented
> Evidence: d6d68c69 (settle fly to Options button; Play verified 2026-12-17)
> Regression: 1/1 closed

> **Implementation status (2026-12-16; Play verified 2026-12-17):** code, tests and checklist row landed after the user's explicit 「修改代码」; the agent Play verification ran after the follow-up 「用playmode测试skill测试一下」. Compile verified (assembly DLL newer than sources); EditMode `SettleFlyTargetTests` 5/5 + `ShopSettleModeTests` 24/24; full suite 1140 = 1139 passed / 0 failed / 1 pre-existing skip. Play probes passed 39/39 checks (two forward paths, details below); the temporary `[SettleFly]` log was removed afterwards and the filtered EditMode run stayed green 29/29.

**Goal:** `ShopSettleMode.FlySpreadAway` flies the flipped spread to the ❚❚ options button's live position, closing the "live position" clause of `plans/plan-outer-loop-uiux-2026-12-04.md` (§S1 reveal flow, L168 + L611) that the settle pages never actually implemented. Amends the "`FlySpreadAway` unchanged" note in `plans/plan-settle-mode-left-column-2026-12-14.md` §RevealClaimed — that clause is what carried the corner approximation across the port.

**原状态:** implemented 2026-12-16, agent Play verified 2026-12-17 (see implementation status above). Plan written 2026-12-16 after the user asked whether the fly-to-option logic was missing; flow audit found the flight chain complete but the target approximated. Real OS cursor/raycast, real run-end landing and manual screenshot judgement remain optional manual T1 checks.

**User ruling (2026-12-16):** the flight target stays the top-right ❚❚ Options button, not the borrowed top-left forward button.

## Background (audit 2026-12-16)

- The flight chain is complete and NOT the gap: `OnCardFlipped` counts flips and lights the borrowed top-left forward button (`ShopSettleMode.cs:781`); both forward branches fly — `OnForward` next-pick path (`ShopSettleMode.cs:914-924`, `FlySpreadAway` + `RenderPick`) and the final `ScheduleExit` path (`ShopSettleMode.cs:930-943`, `FlySpreadAway` + delayed `Exit`). Fly on press (not auto on all-flipped) matches ruling R5.
- The gap is the TARGET: `FlySpreadAway` (`ShopSettleMode.cs:789-807`) has used a hardcoded `cam.ViewportToWorldPoint(new Vector3(0.94f, 0.9f, 10f))` since E2b (`2e8f2520`), doc comment "the ❚❚ corner (demo 12-13)". `ShopSettleMode.cs` has zero references to the options button.
- Geometry at ortho size 6.06, 16:9, scale 1: `HudViewportPin` pins the button's `transform.position` to cam + (+10.11, +5.56) (halfW 10.77 − right inset 0.25 − collider edge 0.41; 6.06 − bottom inset 0.105 − top edge 0.395). The hardcoded point ≈ cam + (+9.48, +4.85) — (+0.63, +0.71) left/below the button's transform, ~0.95 world units total, outside the footprint's lower-left corner (0.845×0.765), and its x drifts with aspect ratio. Cards shrink to 0 mid-flight, so the visual reads "vanish at the corner", not "fly onto ❚❚".
- Prefab facts that make the fix cheap: `HudActionBinding.ActionKey.Options` exists (`HudActionBinding.cs:14`); `OptionsButton.prefab` overrides `key: 1` on its `HudActionBinding`; `HudViewportPin` is serialized as an added component on the page's nested instance (`ShopHudPage.prefab`, insets 0.25/0.105) and pins the button to the viewport corner every `LateUpdate` — so `transform.position` IS the live position.

## Edits

### 1. `Assets/Scripts/UXPrototype/ShopChrome.cs` — new finder

- [x] Add `public static Transform FindOptionsButton()` next to `FindLeaveShopButton()` (`ShopChrome.cs:86-96`), same convention: scan `_page.GetComponentsInChildren<HudActionBinding>(true)` for `key == HudActionBinding.ActionKey.Options` with a non-null `button`, return `button.transform`; return null when no page / no binding. Keyed lookup so a prefab rename never breaks it.

### 2. `Assets/Scripts/UXPrototype/ShopSettleMode.cs` — `FlySpreadAway` target

- [x] Add a public static pure helper next to the existing pure helpers, then call it from `FlySpreadAway` with `ShopChrome.FindOptionsButton()`, `Camera.main`, and `_stage.position.z`; x/y come from the winning source, z is still re-pinned:

```csharp
public static Vector3 ResolveFlyAwayTarget(Transform options, Camera cam, float stageZ)
{
	Vector3 target = options != null
		? options.position
		: cam != null
			? cam.ViewportToWorldPoint(new Vector3(0.94f, 0.9f, 10f))
			: new Vector3(9.2f, 4.6f, 0f);
	target.z = SpreadZ + stageZ;
	return target;
}
```

- [x] Rewrite the doc comment (live-position clause + fallback reasons) and append a `VISUAL-FIX(2026-12-16):` block per `docs/VisualBugPrevention_Guide.md` (grep existing VISUAL-FIX comments first). Affects `FlySpreadAway`; Regress: settle page → flip every card of a reveal → press 下一卡包 / 开始新局 → cards fly onto and vanish at the ❚❚ button, not the blank corner below it; no-chrome and no-camera paths unchanged.
- [x] Add one temporary `[SettleFly]` Debug.Log (target vs options position) so Play verification can read the landing from console; remove it after verification so production clicks do not log. Removed 2026-12-17 after the Play probes; recompiled and filtered EditMode 29/29.
- [x] No other lines change — `SetTargetPosition`/`DOScale`/`ClearSpreadDelayed` stay byte-identical. Both call sites inherit the fix from the shared function.

### 3. EditMode tests — new `Assets/Scripts/Editor/Tests/SettleFlyTargetTests.cs`

- [x] Cover the pure helper from §2 (`ResolveFlyAwayTarget`) so the three-level fallback and z re-pin are testable without constructing a settle mode. `FlySpreadAway` keeps `SetTargetPosition`/`DOScale`/`ClearSpreadDelayed` byte-identical; both call sites still inherit the fix from the shared function.
- [x] Production-path wiring assertions on the real `Assets/Prefabs/ShopHud/ShopHudPage.prefab` (instantiate like the runtime Bootstrap path, conventions of `ShopHudChipTests`/`CardPrefabSmokeTests`): exactly one `HudActionBinding` with `key == Options`; its `button != null`; that button carries `HudViewportPin`; `ShopChrome.FindOptionsButton()` resolves the same transform after a real page assignment.
- [x] Page-assignment cleanup: `_page` is private static and only `ShopChrome.Bootstrap` writes it (no reset API); Bootstrap also sets `_instance`, `_rigPos`, `_bandBottomWorldY`. Either call Bootstrap and restore all four statics in `finally`, or set `_page` by reflection to the instantiated `ShopHudPage` and restore the previous value. Never leave `_instance` pointing at the test root.
- [x] Pure-helper assertions: (a) options non-null → returns its x/y and z = SpreadZ + stage z, ignoring the options z; (b) options null with an orthographic camera → old viewport corner x/y with z re-pinned; (c) both null → (9.2, 4.6) with z re-pinned. Use a dummy Transform, never authored button coordinates; the pin's screen mapping stays Play-verified.
- [x] Deliberately NO numeric flight-target assertion on the pinned button: `HudViewportPin` math runs in `LateUpdate`, which EditMode never ticks — asserting authored coordinates would fake-verify the pin (false-green guard per `docs/Testing_Realism_Guide.md`). Landing correctness belongs to Play verification.

### 4. `docs/RegressionChecklist.md`

- [x] Append one row (never delete/modify old rows): settle fly-away lands on the ❚❚ button position; regression entry = flip all → press forward → cards vanish on ❚❚; no-chrome/no-camera fallbacks unchanged.

## Decisions (why-comments in code)

1. **Single read at press time, no mid-flight tracking.** The pin only moves on camera wheel scroll; the flight lasts 0.32 s and cards scale to 0; `CardPhysObjScript.SetTargetPosition` takes a fixed point. Re-tracking buys nothing.
2. **x/y only; z forced back to the spread plane.** At runtime the scene overrides the page root to z 6.91091 (the prefab asset's -98 is not the live z); the button's live z sits about 7 world units behind the card plane (~-0.4), so taking its z would fly the cards into the background. The z ladder must stay above the panels.
3. **No manual offset.** `HudViewportPin` pins the collider footprint edges with the 0.25/0.105 insets; `transform.position` is the target. The collider offset (−0.0125, +0.0125) leaves that point 0.0125 left/below the footprint's geometric center — negligible against the 0.845×0.765 face, so no compensation.
4. **Fallback chain stays byte-compatible** for no-chrome rigs (old viewport corner) and no-camera headless (old constant) — batch/bypass paths never reach settle mode anyway (`ShouldActivate`).
5. **Target is the top-right ❚❚ Options button, not the borrowed top-left forward button** (user ruling 2026-12-16). The forward press still owns the flight trigger; the target stays the live pinned ❚❚ position per the outer-loop S1 clause.

## Process gates

- [x] `.agent_registry/` claim before edits (this file's implementation session creates its own).
- [x] CRLF + Tab in code, UTF-8, English why-only comments.
- [x] `refresh_unity` (compile: request) after edits; green only when `isCompiling == false` AND assembly DLL mtime > source mtime (stale-assembly trap).
- [x] `EditorSceneManager.SaveOpenScenes()` immediately before `run_tests` (pre-approved). Filtered run: new file + `ShopSettleModeTests`, then full suite against a fresh baseline (zero drift).
- [x] Play verification (agent, 2026-12-17, `unity-playmode-verify`): both settle forward paths were sampled every frame in Play Mode — flip every card, press forward, cards fly straight onto the live ❚❚ and vanish there. Tier T3(seed)+T2(driver/frame sampling); see the evidence section below.

## Play verification evidence (2026-12-17)

Run in Play Mode on `Assets/Scenes/GameScene.unity` with `Application.runInBackground = true`; frame count climbed during both probes. Live chrome: `OptionsButton` pinned at `(10.113, 5.56, -98)` (viewport 0.969, 0.959), true flight plane z `-0.4`; `ResolveFlyAwayTarget` returned `(10.113, 5.56, -0.4)`. The legacy point `(9.481, 4.848)` is 0.953 world units away in XY, so the two candidates are distinguishable.

- **Probe A — next-pick path (`G1_ThreePicks`, 19 passed / 0 failed):** claim pack → flip both spread cards → press `下一卡包`. Both cards started at `(-1.45, 0, -0.4)` and `(1.45, 0, -0.4)` and ended exactly on the target; max progress 1, max perpendicular deviation 0, min scale ratio 0, last sample exactly at target with scale zero. The legacy target was still 0.9526 away at the last sample. Buttons were locked during flight; both cards destroyed at flight end; next pack rendered (3 packs, next pick) and `OptionsButton` stayed pinned.
- **Probe B — start-new-run path (`G1_LastPick`, 20 passed / 0 failed):** same two-card flight on `开始新局`; after 0.48 s `ShopSettleMode.Active` was false, the spread was cleared, the button label was restored to `离开商店`, `ShopInputGate.Blocked` was false, both cards were destroyed, and the sandbox was restored.
- Tiles: neither seed rendered meta tiles (0 on both paths), so the tile DOScale branch was not exercised in Play; it remains covered by the unchanged code path.
- Not covered (manual T1 only): real OS pointer raycast/cursor, real run-end landing into settle, and subjective screenshot judgement. No console errors were reported.
