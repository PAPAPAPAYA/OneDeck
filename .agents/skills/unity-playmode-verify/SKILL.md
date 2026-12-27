---
name: unity-playmode-verify
description: General Play Mode verification harness for OneDeck. Turns acceptance items and regression-checklist entries (docs/regression/RC-*.md) into executable probes for shop UI feedback, tween/motion signatures, entry and phase paths, HUD state, tunable flags, and silence/negative cases. Use when the user asks to prove Play behavior that is NOT a combat card effect (card effects use unity-card-playmode-test).
last_reviewed: 2026-12-20
---

# Unity Play Mode Verification (general)

The companion skill `unity-card-playmode-test` owns combat card effects (Strategy B). This skill owns **everything else that only a live session can prove**: shop feedback, tween signatures, entry/transition paths, HUD updates, tunable Inspector flags, and "nothing should happen" cases.

The core move is the same in every domain: **turn an acceptance sentence into a ProbeSpec with a stimulus, an observation window, a signature, and a negative control** — then run it.

## 1. Routing: pick the cheapest tool that can falsify the claim

| Claim | Tool |
|-------|------|
| Numeric/logic result (damage, cost, deck order, board composition) | EditMode NUnit on `HeadlessCombatTestFixture` (`run_tests`) |
| Prefab serialized wiring (which listener calls which container) | `execute_code` in Edit Mode — `unity-read-prefab-serialized` skill |
| Combat card effect end-to-end (events, effects, animation capture) | `unity-card-playmode-test` (Strategy B) |
| Shop UI / feedback / tween / timing / entry path / flag silence | **this skill** |
| A one-frame state read where no motion or timing is claimed | A plain `execute_code` state probe — no Play Mode needed if the objects exist in Edit Mode |

**Do not run Play Mode unless the user asked for Play verification.** AGENTS.md forbids unsolicited Play runs; a probe is a Play run.

## 2. The unit of work: a ProbeSpec

Write this down before touching the editor. If a row cannot fill all five fields, it is not testable yet.

```
PROBE <id> "<claim, one sentence>"
	pre:   phase + required singletons + settled state
	stim:  T1 | T2 | T3 — the exact call
	obs:   channel(s) + target(s) + window (seconds)
	sig:   threshold / temporal pattern that must hold
	neg:   control that must NOT move, or the same run with the feature flag off
	cost:  state mutated, and whether it is restored or intentionally left
```

### 2.1 Stimulus tiers

| Tier | Meaning | Proves | Does NOT prove |
|------|---------|--------|----------------|
| **T1 — real path** | The player-equivalent production flow: `BuyFunc`, `Reroll`, a real phase enter, a real button action | Wiring + behavior | — |
| **T2 — production hook** | The method the flow calls: `PlayUtilityRollFeedback`, `PulsePlayerCard`, `InstantiatePlayerDeckPhysCards` | Behavior of the hook | That the flow reaches it |
| **T3 — injection** | Synthetic outcome lists, reflection-set private state, forced config | The branch under test | Integration |

Report the tier with every result. A T2/T3 pass must never be written up as "the reroll works" — that claim is T1.

### 2.2 Acceptance item -> probe, before coding

Worked translation of RegressionChecklist row 172's five items (the shop roll-feedback batch):

| # | Acceptance sentence | Tier | Stimulus | Observation | Signature | Negative control |
|---|---------------------|------|----------|-------------|-----------|------------------|
| 1 | Buy a utility passive -> its panel card pulses; visible on the first purchase | T1 | `ShopManager.BuyFunc(index)` on a shelf utility | `transform.localScale` of the resolved panel instance, 0.8 s | peak / rest >= 1.05, settles back within 0.05 | another owned card that was not bought does not move |
| 2 | Reroll: miss = shake, hit = emphasize, multiple cards ripple at 0.1 s; a hit of one kind leaves other kinds idle | T3 (+T2) | `PlayUtilityRollFeedback` with synthetic `RollOutcome`s | scale (hit) and `localEulerAngles.z` (miss) per owned card, 1.2 s | hit peak ratio >= 1.05; miss max abs(rotZ) >= max(1 deg, 0.5 x authored `customShakeAngle`); onset gaps ~= `utilityFeedbackStagger`; non-participating kinds stay within eps | an outcome for an unowned kind moves nothing |
| 3 | Both entry paths give feedback after the entry settle | T2 + T3 (T1 for the wiring) | `PlayUtilityRollFeedbackEntry`, once with `PhaseTransitionDriver.IsTransitioning` false, once held true past the settle | first motion onset | both waits >= `utilityRollFeedbackEntryDelay`; a latched transition extends the wait until it clears | no feedback when outcomes are empty |
| 4 | Half-price discount hit: struck price appears and the owning passive emphasizes | T3 | force `_boardDiscounts[script]`; feed a `sourceCardTypeId` outcome | `TMP_Text` of the price label + `PriceStrikeLine` renderer; scale of the owning passive | label contains `<s>$`; strike renderer enabled (unless hovered); passive peaks | an undiscounted shelf card shows a plain `$N` |
| 5 | Inspector off `utilityRollFeedbackEnabled` -> total silence | T3 | same stimuli as 1-4 with the flag false | all owned cards, 0.9 s | scale ratio deviation < 0.02, abs(rotZ) < 1 deg | the same probe with the flag on (positive control) detects the motion |

Two rules fall out of this table:

- **Every silence claim needs a positive control in the same run.** "No motion" is meaningless if the probe cannot detect motion at all.
- **A path claim needs a T1 run.** Entry/transition wiring cannot be proven by calling the hook directly; the table marks item 3 as partial until a real phase entry is run.

## 3. Observation channels and signatures

| Channel | Sample | Use for |
|---------|--------|---------|
| State | public fields, SO `value`, list contents | board composition, flags, ownership, prices |
| Motion | `transform.localScale`, `localEulerAngles.z`, `localPosition` per frame | pulse / emphasize / shake / flight |
| Presence | `activeSelf`, renderer `enabled`, `CanvasGroup.alpha` | strike line, panels, hidden chrome |
| Text | `TMP_Text.text` | struck price, counters, labels |
| Timing | first sample above threshold, gaps between onsets | stagger, entry delay, settle |
| Log | `Debug.Log("[PROBE ...]")` sentinels | proving a branch ran (the one code change AGENTS.md allows) |
| Silence | max deviation over a window | flag-off, "not participating" |

Canonical signatures:

| Name | Definition |
|------|------------|
| **Pulse / emphasize** | `max(|scale|) / |baseScale| >= 1.05` then return to within 5 % of base; combat/shop emphasize peaks at `emphasizeScale` (1.2) |
| **Shake** | `max(abs(rotZ)) >= max(1 deg, 0.5 x customShakeAngle)`; the script default is 15 deg but live utility prefabs override it to **3 deg** (verified live 2026-12-06) — always read the instance value, never the script default |
| **Stagger** | sorted onset gaps within `[stagger * 0.5, stagger * 2 + oneFrame]`; frame quantization is the tolerance, not noise |
| **Strike** | `priceLabel.text.Contains("<s>$")` and the `PriceStrikeLine` renderer enabled |
| **Silence** | `max scale ratio deviation < 0.02` and `max abs(rotZ) < 1 deg` across the window |
| **Settled** | last sample within eps of base for the final 0.2 s |

## 4. Frame-sampling harness

A single-frame read of a tween reads the rest pose. DOTween steps between frames, and production coroutines start after the call returns; **any motion/timing claim needs a multi-frame window**. `execute_code` returns immediately, so the probe runs as a coroutine and logs later — collect results with `read_console` filtered on `[PROBE`.

```csharp
// ==========================================
// 0. Session discipline
// ==========================================
if (!UnityEditor.EditorApplication.isPlaying)
{
	UnityEngine.Debug.Log("[PROBE FAIL] Must be in Play Mode");
	return 1;
}
UnityEngine.Application.runInBackground = true; // unfocused editor freezes the player loop

ShopManager shop = ShopManager.me;
ShopUXManager ux = ShopUXManager.Instance;
if (shop == null || ux == null)
{
	UnityEngine.Debug.Log("[PROBE FAIL] ShopManager.me / ShopUXManager.Instance is null");
	return 1;
}
if (shop.gamePhaseRef == null || shop.gamePhaseRef.currentGamePhase != EnumStorage.GamePhase.Shop)
{
	UnityEngine.Debug.Log("[PROBE FAIL] Not in the Shop phase — this probe is shop-scoped");
	return 1;
}

// ==========================================
// 1. Tracks: one per observed transform
// ==========================================
var targets = new System.Collections.Generic.List<GameObject>();
var baseScales = new System.Collections.Generic.List<Vector3>();
var sampleT = new System.Collections.Generic.List<System.Collections.Generic.List<float>>();
var sampleS = new System.Collections.Generic.List<System.Collections.Generic.List<Vector3>>();
var sampleR = new System.Collections.Generic.List<System.Collections.Generic.List<float>>();

System.Action<GameObject> Track = (go) =>
{
	targets.Add(go);
	baseScales.Add(go != null ? go.transform.localScale : Vector3.zero);
	sampleT.Add(new System.Collections.Generic.List<float>());
	sampleS.Add(new System.Collections.Generic.List<Vector3>());
	sampleR.Add(new System.Collections.Generic.List<float>());
};

System.Action ClearTracks = () =>
{
	targets.Clear(); baseScales.Clear(); sampleT.Clear(); sampleS.Clear(); sampleR.Clear();
};

// ==========================================
// 2. Sampler (one entry per frame per target)
// ==========================================
System.Collections.IEnumerator Sample(float seconds)
{
	float end = Time.unscaledTime + seconds;
	while (Time.unscaledTime < end)
	{
		float now = Time.unscaledTime;
		for (int i = 0; i < targets.Count; i++)
		{
			if (targets[i] == null) continue;
			sampleT[i].Add(now);
			sampleS[i].Add(targets[i].transform.localScale);
			sampleR[i].Add(Mathf.DeltaAngle(0f, targets[i].transform.localEulerAngles.z));
		}
		yield return null;
	}
}

// ==========================================
// 3. Signatures
// ==========================================
System.Func<int, float> PeakScaleRatio = (i) =>
{
	float peak = 0f;
	for (int k = 0; k < sampleS[i].Count; k++)
	{
		float ratio = baseScales[i].magnitude > 0.0001f ? sampleS[i][k].magnitude / baseScales[i].magnitude : 1f;
		if (ratio > peak) peak = ratio;
	}
	return peak;
};

System.Func<int, float> MaxAbsRotZ = (i) =>
{
	float max = 0f;
	for (int k = 0; k < sampleR[i].Count; k++) max = Mathf.Max(max, Mathf.Abs(sampleR[i][k]));
	return max;
};

// First sample time where the scale deviates by more than eps; -1 when never.
System.Func<int, float, float> ScaleOnset = (i, eps) =>
{
	for (int k = 0; k < sampleS[i].Count; k++)
	{
		float ratio = baseScales[i].magnitude > 0.0001f ? sampleS[i][k].magnitude / baseScales[i].magnitude : 1f;
		if (Mathf.Abs(ratio - 1f) > eps) return sampleT[i][k];
	}
	return -1f;
};

// ==========================================
// 4. Run as one coroutine; log a DONE sentinel
// ==========================================
System.Collections.IEnumerator RunProbes()
{
	// ... cases ...
	UnityEngine.Debug.Log("[PROBE DONE] pass=.. fail=.. skip=..");
}
ux.StartCoroutine(RunProbes());
UnityEngine.Debug.Log("[PROBE START] waiting for [PROBE DONE]");
return 0;
```

Notes that matter:

- **Use `Time.unscaledTime`** for shop probes. Combat *durations* are scaled at scheduling time by `CombatAnimationSpeed.SpeedScale`; `Time.timeScale` is not the knob, but unscaled time keeps the probe honest either way.
- **Capture `baseScales` before the stimulus.** For a card bought in the same frame, register the target right after `BuyFunc` — the tween has not stepped yet, so its scale is still the rest pose.
- **Ratio, not absolute scale.** Panel cards are normalized to `physCardSize * utilityPanelCardScale` on spawn and purchase (see 5.1). Compare peak and rest to the recorded base scale; serialized tunables may change.
- **One log line per assertion, self-contained.** Results are read from the console after the coroutine ends; a line must carry expected, actual, and the tier.

**Offline compile check (no Play Mode).** The script is a method body: wrap it in `public class ProbeCheck { public int Run() { ... } }` and compile against `Library/ScriptAssemblies/*.dll` plus the editor's `Managed/UnityEngine/*.dll` with Roslyn. A clean compile proves every type and member resolves; it does not prove runtime behavior. The reference probe passed this check on 2026-12-06.

## 5. Domain adapters

### 5.1 Shop feedback and UI

Entry points (verified against source 2026-12-06):

| Object | Access |
|--------|--------|
| Managers | `ShopManager.me` (static field), `ShopUXManager.Instance` (static field) |
| Phase | `ShopManager.me.gamePhaseRef.currentGamePhase == EnumStorage.GamePhase.Shop` |
| Shelf | `ShopManager.me.currentShopItemDeckRef.deck` (public `DeckSO`) |
| Owned panel | `ShopUXManager.Instance.SpawnedUtilityCards` / `SpawnedPlayerCards` (`IReadOnlyList<GameObject>`) |
| Input gate | `ShopInputGate.Blocked` (reference counted) |
| Stimuli | `BuyFunc(i)`, `SellFunc(i)`, `Reroll()`, `PlayUtilityRollFeedback(outcomes)`, `PlayUtilityRollFeedbackEntry(outcomes)`, `PulsePlayerCard(cardScript)` |

**Reroll is asynchronous.** `Reroll()` blocks the gate, flips the old board face-down, waits `rerollFlipDuration + rerollFlipHold`, respawns, flips the new board up at `rerollFlipStagger` per card, calls `PlayUtilityRollFeedback(LastRollOutcomes)`, then unblocks. Assert on a window that starts no earlier than the unblock; for the full path, poll `ShopInputGate.Blocked` with a bounded wait (e.g. 10 s) and start sampling when it clears. Never `ShopInputGate.Unblock()` yourself — the count is shared.

**Roll outcomes.** `ShopBoardPipeline.RollOutcome { kind, sourceCardTypeId, attempted, fired }`; only genuinely probabilistic rolls appear (effective chance in (0, 100)). `ShopManager.LastRollOutcomes` holds the current board's list. `PlayUtilityRollFeedback` filters `attempted` and resolves by `sourceCardTypeId` when set, otherwise by `utilityKind`.

**Feedback branches and defaults** (`ShopUXManager`, "Utility Roll Feedback" header):

- `utilityRollFeedbackEnabled` (default true) — master switch. *Not* `Tunabled`; resolve the field name against source, the checklist image has a typo.
- `emphasizeScale` 1.2, `emphasizeHalfDuration` 0.25 (scale up + down).
- `utilityFeedbackStagger` 0.1 — gap between cards of the same roll.
- `utilityRollFeedbackEntryDelay` 0.6 — minimum settle for entry playback. A running transition extends the wait (no 0.6 s cap); `EntryTransitionSafetyCap` 3 adds a `settle + 3` backstop.
- Hit -> `PlayEmphasize` (bare `transform.DOScale`; `TargetScale` stays at the rest value). Miss -> `CardPhysObjScript.PlayCustomShake` (rotation z, `customShakeAngle` 15, half 0.1).
- `_rollFeedbackTicket` invalidates an older playback when a newer one starts. Do not start two cases closer than the full playback window.
- Enlarged cards are skipped (`ShopCardView.IsEnlarged`). Settle hover/enlarge first (`RestoreAllEnlargedCards()` is public).

**Discount strike.** `_boardDiscounts` is a private `Dictionary<CardScript, int>` on `ShopManager`. `ShopCardView.Update` re-renders the price every frame: discount -> `"<s>$base</s> $final"` plus `PriceStrikeLine.SetVisible(!priceButton.IsPointerOver)`, no discount -> `"$final"`. Force the branch with a T3 dictionary write and remove the entry afterwards; do not reroll until RNG grants a discount. For the emphasize half, feed a synthetic outcome with `sourceCardTypeId` set to the owning passive's typeID. Deterministic runs verify the two halves separately; "in sync" is a production call-order property (`ApplyBoardDiscount` appends to the same `LastRollOutcomes` the playback consumes) and belongs in the T1 entry run.

**Panel scale normalization.** `SpawnDeckCardInstance` and `OnCardPurchased` both apply `physCardSize * utilityPanelCardScale` (default 1; scene value 1) with `SetScaleImmediate`; the shelf-to-panel scale asymmetry was fixed in `c6b8a518` (2026-12-06). Keep ratio assertions tied to the recorded base scale.

### 5.2 Phase transitions and entry paths

- `PhaseTransitionDriver.IsTransitioning` (latched through the whole travel) and `FlightInProgress` (camera actually moving) are the two gates. `PhaseTransitionConfigSO.Me.enabled` is the master switch; `skipInHeadless` bypasses transitions for deterministic runs.
- **Entry feedback call order:** `GenerateShopItems` (rolls + `LastRollOutcomes`) -> `InstantiatePlayerDeckPhysCards` -> `PlayUtilityRollFeedbackEntry`. The entry hook sees the current board's outcomes.
- Entry playback always waits `Mathf.Max(0f, utilityRollFeedbackEntryDelay)` (0.6 s) before its first motion, including config off / headless / no driver. While `PhaseTransitionDriver.IsTransitioning` is true it keeps waiting, up to `settle + EntryTransitionSafetyCap` (3 s) even if the latch never clears. A 0.15 s bypass expectation is stale.
- For a deterministic T3 test of the latch, reflect `_transitioning` true, call the entry hook, hold the latch past the 0.6 s settle (e.g. 0.9 s), then restore it and observe onset only after release. Restore in `finally`.
- A real entry (T1) needs both paths exercised in separate sessions or a full Shop -> Combat -> Shop cycle; do not fake the camera flight.
- **OpponentSelectPage is part of the real Shop -> Combat path.** `PhaseManager.Update` peeks `OpponentSelectPage.TryPeekForSession` before combat; `DeckTester.autoSpace` and `CombatManager.autoReveal` do NOT pick. A probe must either auto-pick the page or disable `PhaseTransitionConfigSO.Me.enabled` to take the documented bypass (legacy hard cut). The shop-board replay probe uses the bypass and reports **T1(bypass)** — it proves the phase sequence and the RNG, not the selection/camera UI.

### 5.3 HUD / polled state

Polled components read stale values when the player loop is frozen. In every probe that observes a component whose `Update` applies state, assert `Time.frameCount` climbed between two reads in the same call. `Application.runInBackground = true` at session start is the fix; it is runtime-only.

### 5.4 Generic singletons and SO state

Snapshot the SO/field before mutating, restore in the same coroutine. Branch on `null` refs explicitly — a missing SO should produce `[PROBE SKIP]`, never a silent pass.

### 5.5 Outer-loop settle matrix (editor-only Playground, 2026-12-15)

For the settle-mode `Verification matrix (Play)` (plan-settle-mode-left-column-2026-12-14.md, condensed into RegressionChecklist row 185) and its in-scope row 184, use the editor-only harness instead of writing a new one-off probe:

- Open `Tools/Play/Outer Loop Playground` or call `OneDeckPlayTools.OuterLoopPlayFixtures.Seed(OneDeckPlayTools.OuterLoopPreset.G1_ThreePicks)` from `execute_code` while in Play Mode, GameScene, Shop phase. Files: `Assets/Scripts/Editor/PlayTools/` (`OuterLoopPlayFixtures`, `OuterLoopUiSnapshot`, `OuterLoopProbeKit`, `OuterLoopMatrixProbe`, `OuterLoopRevealProbe`, `OuterLoopResultToShopScenario`, `OuterLoopPlaygroundWindow`).
- Presets: `G1_ThreePicks`, `G1_LastPick`, `G1_ZeroPacks`, `G4_Exit`, `G8_WideRow` (4-slot), `G10_FixedXp5` (run-10 first row = 5 slots), `Graduated_WithPicks`, `G21_MaxSlots` (14 deck/upgrade frames for row 184). `Seed(preset, seed, includeUtilityPassive)` builds a real session with `MetaSettleService.BeginSession`, sets `concludedRuns` + `_isRunEnded`, then re-enters through `ShopManager.EnterShop()` and the two physical-spawn calls the listener makes. It is **T3(progress/session/phase) + T2(EnterShop/spawn)**; it never proves the real run-end landing.
- The sandbox swaps `ServerConfig.Active` to a disabled in-memory clone and points `MetaProgressStore` / `RunRecorder` / `OpponentDeckCache` / `UploadOutbox` overrides at `%TEMP%/OneDeck_OuterLoopPlayTools/session-<time>/`. No real mirror, journal or outbox is written. The play-exit hook / explicit End Sandbox button calls `RestoreSandbox()`; never restore while a seeded mode is still live (window close in Play keeps the sandbox, otherwise a later 开始新局 would write the seed to the real mirror). A fresh Play session is the clean reset.
- `OuterLoopMatrixProbe.StartRun()` (window button or `execute_code`) runs OLM-1..10 + OLM-184 and logs `[PROBE PASS|FAIL|SKIP] ... tier=T3(seed)+T2(driver/snapshot)`. Its PASS lines are not the T1 acceptance: real cursor raycast/hover, the real mouse wheel, the real run-end landing and the visual judgement stay manual.
- The wide-row check separates `authoredFaceRect` (`Pack<i>/Visual/Face`) for authored size and grid centers from `faceRect` (whole render subtree) for containment/overlap: the intentional peeking backs grow the union, not the face.
- `OuterLoopRevealProbe` (window button `Run Settle Reveal Suite (OLR-1..7)`, its `StartRun()`, or menu `Tools/Play/Outer Loop Reveal Suite (OLR-1..7)`) covers the centred reveal dim, viewport coverage, wheel lock, owned-card input suppression, fade/exit cleanup and zero-pack states (`T3(seed)+T2(driver/snapshot)`). `OuterLoopResultToShopScenario` stages the real Result→Shop path from a fixture-backed run-end for T1 landing evidence; real OS pointer/wheel and visual judgement remain manual T1.
- Row 7 uses the approved editor-only seam `ShopUXManager.ApplyScrollDeltaForProbe(float)`, which feeds the shared `ApplyScrollDelta(float)` path of `HandleCameraScroll`. Do not set the camera rig directly. Row 183 is explicitly out of scope; row 184 is `OLM-184` + `G21_MaxSlots`.
- **Just-entered Settle XP Entry** (`OuterLoopEnterSettleScenario`, 2026-12-27; RC-20261227-settle-xp-bar-hold-full-segment manual Play): `OuterLoopPlaygroundWindow` section `Just-entered Settle XP Entry (with entry anim)` lands directly on the settle page (T3 progress/session/phase + T2 `EnterShop`/spawn — skips Result page) with `settleEntryXpAnim` forced ON only for `EnterShop`. Three presets (`0.4->3.2` cross 2 + leftover 0.6, `0.4->2.0` exact last threshold -> 0% rest, `0.3->6.0` cross 4 segments) plus custom `preCareerXp` / `xpGain` / `games`. `Enter()` is synchronous: exits an active `ShopSettleMode` first (sandbox enabled BEFORE `Exit()` so `Exit` saves/commits into temp only), banks XP via `PrepareBankedSession` (mirrors `MetaSettleService.ApplyRunEnd` order), then calls `EnterShop()` + physical spawns. Clicking again replays the entry animation. Optional `Sample Current XP Entry Anim -> Console` logs per-header-`m` `fullFrames` (frames with `paintedXpFill01 >= 0.999`, from rendered `SpriteRenderer` cap/body extents, not `xpBar01` which is the static banked value). `execute_code`: `OneDeckPlayTools.OuterLoopEnterSettleScenario.EnterPreset(0)` or `Enter(0.4f, 2.8f, 4)`.
- Reference: [references/outerloop-settle-matrix-probe.cs](references/outerloop-settle-matrix-probe.cs).

## 6. Compiling a whole acceptance batch

Procedure:

1. Copy the acceptance sentences verbatim into a table (one row per sentence).
2. Fill the ProbeSpec columns of 2.2. Mark every sentence that cannot name a stimulus or a window as **NOT TESTABLE YET** and say what is missing.
3. Group by stimulus so one Play session covers the batch; order cases **non-destructive first, destructive last**.
4. Build one positive control (a known pulse/shake) and run it before any silence case.
5. Write the script as a single coroutine sequence; each case logs PASS/FAIL/SKIP and restores its own mutations.
6. Report tier coverage explicitly (2.1). A green run of T2/T3 cases is not a green T1 acceptance.

Worked reference: [references/shop-roll-feedback-probe.cs](references/shop-roll-feedback-probe.cs) implements the five items above against `ShopUXManager`. Items 1-2 and 4-5 were live-verified 2026-12-06; case 3 was rewritten on 2026-12-20 for the unconditional settle and latch extension (static-verified, not rerun here). Item 3's real phase-entry leg (T1) is still pending.

Second worked reference: [references/shop-board-replay-probe.cs](references/shop-board-replay-probe.cs) — Shop 0 vs Shop 1 board replay, **T1(bypass)**. Pre-fix live verification: FAIL, board0 == board1 (`replay=True`, runSeed=-86307107). Post-fix (per-visit Shop seed, 2026-12-06): PASS, board1 differs.

### 6.1 Live verification record (2026-12-06)

| Item | Tier | Evidence |
|------|------|----------|
| 1 buy pulse | T1 `BuyFunc` (T3 shelf substitution) | peak ratio 1.20, settles to 1.00; clean deck (0 owned), `UTILITY_REROLL_1` |
| 2 hit = emphasize | T3 hook | 1.20 on 4 `UTILITY_DISCOUNT_1` instances |
| 2 miss = shake | T3 hook | 2.99-3.00 deg, authored `customShakeAngle` = 3.00 (not the 15 script default) |
| 2 isolation | T3 hook | `UTILITY_OPTION_P_1` stayed at 1.00 scale / 0.00 deg while two other kinds moved |
| 2 stagger | T3 hook | 8 moving cards, consecutive onsets 0.087-0.122 s (`utilityFeedbackStagger` 0.1) |
| 3a entry bypass (historical) | T2 hook | 0.016 s on 2026-12-06; **superseded by `c6b8a518`**: code now waits the 0.6 s settle unconditionally; probe updated, not rerun |
| 3b entry transition wait (historical) | T2 hook + T3 latch | 0.625 s on 2026-12-06; **superseded**: a held latch now extends past the settle to the `settle + 3` safety backstop; probe updated, not rerun |
| 4 discount strike | T3 forced dict | `"<s>$6</s> $3"`, `PriceStrikeLine` renderer enabled, undiscounted control `"$4"` |
| 4 discount emphasize | T3 outcome | owning passive peak 1.20 |
| 5 flag-off silence | T3 | all owned cards within 0.02 scale / 1 deg over 0.9 s |
| Shop 0/1 board replay | T1(bypass) | pre-fix board0 == board1 (`replay=True`, runSeed=-86307107); post-fix boards differ |

Still unverified: item 3's real phase-entry leg (T1), enlarged-card skip, and input-block extension (not claimed by this probe). The shop-board replay probe's full T1 (OpponentSelectPage + camera travel) is also pending; its T1(bypass) leg is verified.

## 7. Reporting

Log format (one line per assertion, machine-greppable):

```
[PROBE PASS] SHOP-ROLL-2a hit=emphasize | tier=T3 kind=ShopOptionChance cards=1 peakRatio=1.19 (>=1.05)
[PROBE FAIL] SHOP-ROLL-2b miss=shake | tier=T3 kind=RerollCreatureWave cards=1 maxRotZ=0.0 (>=3.0)
[PROBE SKIP] SHOP-ROLL-2c stagger | tier=T3 reason="only 1 card of the kind"
[PROBE COVERAGE] item1=T1 item2=T3+T2 item3=T2(partial, T1 pending) item4=T3 item5=T3
[PROBE DONE] pass=6 fail=1 skip=2
```

On FAIL, append the first 12 samples of the failing track (`t`, scale ratio, rotZ) so the failure is diagnosable without a rerun. Distinguish "stimulus not reached" (no production log / ticket unchanged) from "signature absent" — instrument with a `Debug.Log` sentinel only when the distinction matters. Include the card index/name in every per-card detail: the Unity Console collapses identical messages, so two identical FAILs otherwise read as one.

The window is **wall-clock** time: `execute_code` returning only means the coroutine started. Do not read the console immediately; make a follow-up call after the window has elapsed (the probe logs `[PROBE START]` first and `[PROBE DONE]` last). If `[PROBE DONE]` never appears, check that the Editor is focused or that `runInBackground` took effect, and that the host was not destroyed by a phase change.

## 8. Cleanup and restore

- Restore every flag, latch, and injected dictionary entry in the case that changed it, even on failure (`try/finally` around a `yield` is legal; `yield` in `catch` is not).
- Do not call `ShopInputGate.Unblock()` to "fix" a stuck gate; wait for the production coroutine. Manual unblocking hides a real bug and corrupts the ref count.
- Do not `DOTween.Kill` production targets. Let playback finish, or cancel feedback through `_rollFeedbackTicket` (reflect and increment) if a run must abort.
- Destructive cases (buying) go last. Restoring the deck/shelf/panel lists is not a supported operation — declare the mutation in the final log (`[PROBE NOTE] bought X, purse -N`) instead of pretending it was undone.
- If the probe leaves the shop in a suspicious state, the recovery is a fresh Play session, not more mutation.

## 9. Gotchas

| # | Symptom | Cause | Fix |
|---|---------|-------|-----|
| 1 | "Nothing happened" on every feedback case | Single-frame read, or the tween had not stepped yet | Sample >= 0.8 s as in Section 4; onset is the first frame above eps |
| 2 | Feedback never starts after a reroll | `ShopInputGate` still blocked / flip coroutine still running | Wait for `Blocked == false` with a bounded timeout; never assert in the same frame as `Reroll()` |
| 3 | Card scale probe reads 1.0 throughout | Reading `CardPhysObjScript.TargetScale`; emphasize uses a bare `transform.DOScale` and never writes the target | Sample `transform.localScale`, not `TargetScale` |
| 4 | Two set-target calls cancel each other | `StartScaleTween` kills the previous scale tween at scheduling time (row 172's original bug) | Never compose feedback from two `SetTargetScale` calls; observe the transform |
| 5 | Stagger measured as 0 or 0.3 s | Frame quantization / editor frame rate | Lower bound `stagger * 0.5`, upper bound `stagger * 2 + one frame`; log the sampled frame delta |
| 6 | A second feedback call eats the first | `_rollFeedbackTicket` invalidates the older coroutine | Space cases by the full playback window (>= 1.2 s) |
| 7 | One envelope of cards moves when only one kind should | Outcome `sourceCardTypeId` null resolves by `utilityKind`, so every card of that kind participates | Set `sourceCardTypeId` for per-card rolls; assert non-participating kinds with the silence signature |
| 8 | Buy pulse invisible on the first copy | The call ran before `OnCardPurchased` inserted the instance (row 172's second bug) | The production order is fixed; if it regresses, assert the purchase path (T1), not just `PulsePlayerCard` (T2) |
| 9 | Inspector flag has no effect | Field name drift (`Tunabled` vs `Enabled`) or the probe toggled a prefab asset instead of the scene instance | Toggle `ShopUXManager.Instance.utilityRollFeedbackEnabled`; verify the name against source this session |
| 10 | Silence probe passes even when the feature is on | No positive control | Run a known pulse/shake first in the same session; a silence probe that cannot detect motion is worthless |
| 11 | Coroutine stops mid-probe | Host destroyed on phase change | Host on `ShopUXManager.Instance` and keep the probe inside one phase; re-check after a transition |
| 12 | Probe results missing from console | `execute_code` returned before the coroutine finished, or logs went through gated `TestManager.Log` | Use `Debug.Log` + `[PROBE` prefix; read the console after `[PROBE DONE]` appears |
| 13 | Discount line invisible though the text has `<s>` | `PriceStrikeLine.SetVisible(!IsPointerOver)` hides it under hover | Assert the text; treat the line as visible only when the pointer is not over the price button |
| 14 | Panel card is larger than its neighbours | A purchase or spawn path bypassed `physCardSize * utilityPanelCardScale` normalization (fixed in `c6b8a518`) | Verify both paths call `SetScaleImmediate` with the same target; keep ratio assertions |
| 15 | Everything reads stale while Unity is unfocused | Player loop frozen (`runInBackground = false`) | `Application.runInBackground = true`; assert `Time.frameCount` climbs |
| 16 | A freshly edited test class reports a clean run | Unfocused compile deferral; 0-test filters pass without compiling | `refresh_unity` + verify assembly mtime > source mtime before trusting a run (AGENTS.md) |
| 17 | Shake assertion fails at exactly the authored peak (e.g. `maxRotZ=3.00` vs `>=3`) | Threshold copied from the script default (15 deg) or set equal to the live authored angle; float/frame sampling lands on 2.99 | Threshold = `max(1 deg, 0.5 x customShakeAngle)` read from the instance |
| 18 | Two identical per-card FAILs appear as one console line | Unity Console collapses identical messages | Put `idx=<i>` (or the instance name) in every per-card detail string |
| 19 | Stagger measures ~2x the authored value when two kinds are exercised together | The playback staggers across its whole spatial `plays` list (hit and miss interleaved); collecting only one kind's onsets skips every other play | Collect the onset of **every moving card** (scale or rotation) before measuring gaps |
| 20 | `ShopManager.me` / `ShopUXManager.Instance` suddenly null while scene objects still exist | A domain reload ran mid-Play (hot reload): statics reset, scene objects survive; `Awake` does not re-run | Exit and re-enter Play; never reload assemblies during a probe session |
| 21 | Injected cards persist across Play sessions even though `git status` shows the asset clean | Runtime `List.Add` on a `DeckSO` does not mark the asset dirty; Play exit does not restore it, but nothing is written to disk either | Clean the runtime deck at the end of the probe; trust `git status` (not `IsDirty`) for disk state |
| 22 | Buy-pulse case skips with `upgrade cap full` | Seeding many owned utility passives raises `CountUpgradeCards` above `upgradeCap` (3) | Run case 1 on a clean deck, or snapshot/raise the cap and restore it |
| 23 | Shelf has no utility card after many rerolls | The utility pool runs dry when most utility passives are owned (own-once), so board-type rolls fall through to combat | For case 1, substitute shelf slot 0's `cardImRepresenting` + board entry with an unowned utility prefab, then drive the real `BuyFunc` (T3 shelf, T1 buy path) |
| 24 | Shop -> Combat probe stalls in Shop forever | The real path enters `OpponentSelectPage`; `DeckTester.autoSpace` / `CombatManager.autoReveal` do not pick | Disable `PhaseTransitionConfigSO.Me.enabled` for the bypass path, or auto-pick the page; report T1(bypass) |

## 10. Checklist before running

- [ ] The user explicitly asked for Play verification (AGENTS.md gate)
- [ ] Every row has a ProbeSpec: pre / stim (tier) / obs window / signature / negative control / mutated state
- [ ] One positive control precedes every silence case
- [ ] Script runs as a coroutine; each assertion logs `[PROBE PASS|FAIL|SKIP]` with expected and actual
- [ ] `Application.runInBackground = true`; frame-climb assertion in polled-state probes
- [ ] Window covers the production duration (`emphasizeHalfDuration * 2`, stagger tail, reroll coroutine)
- [ ] Reroll cases wait for `ShopInputGate.Blocked == false`
- [ ] Enlarged/hover state settled before probing
- [ ] Flags, latches, and injected entries restored; destructive cases last and declared
- [ ] `[PROBE COVERAGE]` line states which items are T1 vs T2/T3

## 11. Adding a new domain adapter

Answer these five questions; the answers are the adapter section:

1. **Who owns the state?** The singleton/SO/component that persists across the window.
2. **What is the T1 stimulus?** The public method or button action a player would cause. If none exists, the item is not end-to-end testable yet.
3. **What moves, and on which channel?** Transform channel for feedback; field/text for state; renderer/alpha for presence.
4. **What is the production envelope?** Durations, stagger, delays, gates — copy them from source, not from the plan.
5. **What must not move?** The negative control that turns "it happened somewhere" into "it happened to the right thing".

## 12. Recording results into Regression Entries

Only when the user explicitly asked for Play verification (AGENTS.md gate). Full specification: `docs/RegressionTracking.md`. Legacy `row N` references resolve via the `Legacy` column in `docs/RegressionChecklist.md` (or `> Legacy:` in the entry); open work is listed in `docs/RegressionChecklist.md` → `Open Play Items (pending or fail)`.

### Choose the evidence channel that matches `VerifyMode` and `PlayTier`

1. **Entry header fields** (in `docs/regression/RC-*.md`):
   - `VerifyMode: auto` — a probe record of `kind=auto`, `result=pass|fail`, at a tier at or above `PlayTier` (`T1 > T2 > T3`) flips `Play` automatically. `PlayTier: T1` requires T1 real-player-path stimulus; T3 injection never closes a `T1`/`T2` entry (it is recorded in `## Play Evidence` for audit only).
   - `VerifyMode: manual` — probes never flip `Play`. A `kind=trigger` record (written by `--trigger-since` when a file listed in `## Systems` changes) on an open item puts it in `Awaiting Eye Confirmation` in `docs/RegressionChecklist.md`; only a human `--manual` verdict closes or fails it.
2. **Preferred: `RegressionEvidenceRun`** (`Assets/Scripts/Editor/PlayTools/RegressionProbeBridge.cs`, namespace `OneDeckPlayTools`). Wrap the session in `using (var run = new OneDeckPlayTools.RegressionEvidenceRun("rc-probe-YYYYMMDD-01"))` and call `run.Pass(rcId, tier, detail)` / `run.Fail(rcId, tier, detail)` for each verified `RC-...` id. For skipped checks call `run.Skip(rcId, reason)` — it logs `[PROBE SKIP]` and writes **no** record (never report a skip as pass).
3. **Existing `[PROBE ...]` console lines**: call `OneDeckPlayTools.RegressionProbeBridge.StartConsoleBridge(session)` before Play (auto-stops on `ExitingPlayMode`). Only `[PROBE PASS]` / `[PROBE FAIL]` lines that contain an explicit `RC-\d{8}-...` id are captured (`kind=auto`, tier from `tier=T...` in the line, default `T2` if omitted — always write `tier=T1` explicitly when you actually drove the T1 player path). `RegressionEvidenceRun.Finish()` also logs the exact ingest command.

### Ingest and verify (always `--check` first)

```powershell
python -X utf8 tools/scripts/collect_play_evidence.py --log RegressionLogs/rc-probe-YYYYMMDD-01.jsonl --check
python -X utf8 tools/scripts/collect_play_evidence.py --log RegressionLogs/rc-probe-YYYYMMDD-01.jsonl
```

- Human eye verdict (or overriding an auto pass): `python -X utf8 tools/scripts/collect_play_evidence.py --manual <RC-ID>=pass --session eye-YYYYMMDD-a --note "<what you watched>"` (`=fail` rejects, `=pending` reopens).
- Undo a bad session: `python -X utf8 tools/scripts/collect_play_evidence.py --revert-session <session>`.
- Flag manual entries whose `## Systems` files changed since a commit (awaiting eye check, never auto-pass): `python -X utf8 tools/scripts/collect_play_evidence.py --trigger-since <commit>`.
- `collect_play_evidence.py` rebuilds `docs/RegressionChecklist.md`, plan `> Regression:` lines, and `docs/PlanIndex.md` atomically (validated on a temp mirror first). Check `docs/PlanIndex.md` → `Needs Regression Closure` to confirm the linked plan's `Only Play left` bucket actually decreased.

## 13. Related

- **Regression tracking rules & schema:** `docs/RegressionTracking.md`; entries `docs/regression/RC-*.md` (`docs/RegressionChecklist.md` is the generated view, never edit it directly).
- **Combat card effects:** `unity-card-playmode-test` — Strategy B templates, chain guards, animation capture.
- **Animation semantics:** `docs/AnimationSystem.md`; **phase transitions:** `docs/PhaseTransition.md`; **RNG:** `docs/RngDeterminism.md`.
- **Registry:** this skill is listed in `docs/SkillReview_Registry.md`; its live hook is the shop-feedback reference script plus one real phase-entry run.
