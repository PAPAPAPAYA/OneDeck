---
name: unity-card-playmode-test
description: Execute Strategy B (Play Mode Integration Test) for any OneDeck card prefab. Use when the user wants to run a real Play Mode test on a card's effects, verify event bindings, animation behavior, and end-to-end combat flow. Canonical Strategy B reference (absorbs docs/StrategyB_PlayMode_SOP.md).
last_reviewed: 2026-12-20
---

# Unity Card Play Mode Integration Test (Strategy B)

This skill is the **single source of truth** for running **Strategy B — Play Mode Integration Tests** on any combat card in the OneDeck project. It supersedes `docs/StrategyB_PlayMode_SOP.md` (now a redirect stub). Full overhaul against the current engine on 2026-12-06 (chain-guard generations, two-phase animation, RngService, budget guard, event-deferral gate all verified against source).

## 1. What is Strategy B?

| Aspect | Description |
|--------|-------------|
| **Purpose** | Validate the full combat flow including event binding, animation capture, console logs, and final game state |
| **Environment** | Unity Play Mode (real scene, real managers, real prefab instances) |
| **Trigger** | `execute_code` in Play Mode |
| **Scope** | End-to-end effect invocation via `GameEvent` raise family (`Raise` / `RaiseOwner` / `RaiseOpponent` / `RaiseSpecific`) |

### 1.1 Strategy B vs. EditMode NUnit — pick the right tool

The project has `com.unity.test-framework` installed and a large EditMode suite (800+ tests) under `Assets/Scripts/Editor/Tests/` built on `HeadlessCombatTestFixture`, which provides a full headless combat environment via `NullCombatVisuals` (HP reset, deck cleanup, chain closing, card creation and wiring). Do **not** hand-write that setup in Play Mode when an NUnit test can cover it.

| Need | Tool |
|------|------|
| Logic / numeric validation (damage formula, cost checks, deck-order math) | EditMode NUnit on `HeadlessCombatTestFixture` — repeatable, CI-able, TearDown-safe (drive via the `run_tests` MCP tool) |
| Prefab serialized-binding audits (which listener invokes which container) | `execute_code` in Edit Mode — see the `unity-read-prefab-serialized` skill |
| `RecorderAnimationPlayer` animation-queue behavior, combat card UX / visual verification, end-to-end event wiring in the real scene | **Strategy B** (this skill) |
| Shop UI / feedback / tween timing, phase-transition paths, HUD state, tunable-flag silence | `unity-playmode-verify` (general Play Mode harness) |

## 2. Preconditions & Safety

- **Focus discipline (hang killer #1).** `Application.runInBackground` is `false` in this project — while the Unity window is unfocused (the normal state during MCP-driven runs) the player loop **freezes**: coroutines, `FlushDelayedEvents`, and any frame-dependent wait never advance. At session start run `UnityEngine.Application.runInBackground = true;` (runtime-only, does not touch ProjectSettings). For frame-dependent assertions, also assert `Time.frameCount` is climbing in the same probe.
- **Event-deferral gate (hang killer #2 / silent-fail killer).** `AnimationStateTracker.TryExecute` queues raises while `HasActiveBatch` is true **or** `GamePause.GameplayBlocked` is true (`Assets/Scripts/Managers/AnimationStateTracker.cs:67-76`). `HasActiveBatch` means `_pendingAnimations > 0`; `Update()` also flushes queued work only when unpaused and idle. Before triggering, wait for `!HasActiveBatch && !GamePause.GameplayBlocked` and let the queue drain for at least one advancing frame (`Time.frameCount`). A single-frame read with pending playback sees stale state.
- **L0 budget gate.** `CombatBudgetGuard.Me.RoundForceClearActive == true` makes `TriggerRevealedCardEffect` skip effects for every non-start card (`CombatManager.cs`). The setup template fails fast when it is on; clear it by finishing/abandoning the forced round or re-entering Play.
- **Run at combat start (right after entering Play Mode) or in a dedicated test scene.** The setup template resets both players' HP, clears `combinedDeckZone`, destroys `revealZone`, and forces the Combat phase — running it mid-combat irreversibly corrupts the ongoing session. The template snapshots and restores state via `try/finally`; keep that wrapper.
- **`TriggerRevealedCardEffect` fires FOUR event families** (verified 2026-12-06): global `onAnyCardRevealed.Raise()`, `onMeRevealed.RaiseSpecific(revealZone)`, `onEnemyCurseCardRevealed` (when the card's `cardTypeID` matches `GameEventStorage.me.curseCardTypeID`), and `onHostileCardRevealed` (owner/opponent by faction). Every linger card in the scene responds — run with a clean scene or account for collateral triggers in assertions.
- **Determinism.** Logic randomness reads `RngService`. `TestManager.overrideCombatSeed` seeds combat Deck/Target through `InitCombat`; shop visits and Setup/Meta use separate channels, so one seed is not whole-run reproducibility for every path (`Assets/Scripts/Managers/RngService.cs:71-90`). Per-combat `Seed_*.txt` / `DeterminismDigest_*.txt` land in `CombatLogs/`. Where candidate order is shuffled (e.g. `BuryTheirCards` through Target), assert the invariant ("one eligible card moved to bottom") without naming it.
- **Logs are gated.** `TestManager.Log` output is controlled by `log*` fields (default `false`) and the static `TestRunSilence` flag — combat diagnostics may be invisible. Your `[TEST ...]` lines must go through `UnityEngine.Debug.Log` directly, never through `TestManager.Log`.
- **Compiler:** `execute_code` with `compiler: "auto"` resolves to **Roslyn (C# 12+)** — string interpolation, `?.`, `using` declarations, and `try/finally` all work. `codedom` (C# 6) is a fallback only; if it is ever needed, avoid `$""`, `?.`, file-level `using`, and bare `return;`.

## 3. Core Challenges & Solutions

| # | Challenge | Root Cause | Solution | Last Verified |
|---|-----------|------------|----------|---------------|
| 1 | ~~`EffectScript` protected fields (`myCard`, `myCardScript`, `combatManager`) are `null` after `Instantiate`~~ **(obsolete)** | `EffectScript.OnEnable()` wires all three fields synchronously on `Instantiate` (`Assets/Scripts/Effects/EffectScript.cs`) | No action needed. Reflection wiring is a **fallback only** for non-standard parenting (effect object not a direct child of the card root) | 2026-12-06 (static) |
| 2 | Damage is 0 despite effect triggering | `isStatusEffectDamage=false` defers damage resolution to the animation phase | Set `isStatusEffectDamage = true` on `HPAlterEffect` for synchronous damage execution in tests (AttackEffect inherits it too) | 2026-12-06 (live) |
| 3 | ~~`codedom` rejects `yield return`, `$""`, `?.`~~ **(stale)** | Roslyn (C# 12+) is the default `execute_code` compiler | Use modern C# freely; keep C# 6 constraints only as codedom fallback (see Section 2) | 2026-07-18 |
| 4 | `GameEventListener` type not found in `execute_code` | The class lives in namespace `DefaultNamespace` — the old bare-name `Type.GetType("GameEventListener, Assembly-CSharp")` returns **null** | Use `typeof(DefaultNamespace.GameEventListener)` directly (Assembly-CSharp is referenced), or `System.Type.GetType("DefaultNamespace.GameEventListener, Assembly-CSharp")` | 2026-12-06 (live) |
| 5 | `SerializedProperty` name mismatch | Field declared as `public GameEvent event;` — serialized verbatim as `event:` in prefab YAML (confirmed on RIFT_COFFIN) | Use `so.FindProperty("event")`, not `"gameEvent"` | 2026-12-06 (static) |
| 6 | State pollution between tests | Reused instances accumulate status effects | **Destroy and re-instantiate** the card-under-test for each test case. **Do NOT wipe `myTags` / `myStatusEffects` after Instantiate** — the prefab's own serialized tags (e.g. RIFT_COFFIN's Linger) are live config; a fresh `Instantiate` already carries them and wiping them makes tag-gated logic diverge from production | 2026-12-06 |
| 7 | Second trigger in the same generation has no effect | **Chain guards are generation-persistent (2026-09-17)**: invocation history survives `CloseOpenedChain()`. `ResetGenerationGuards()` clears history + `chainDepth` only at real reveal/round boundaries in production (`CombatManager.cs:923-925,954-956`) | `CloseChain()` finalizes recorders only (`CloseOpenedChain` + `lastEffectObject = null`). **Never reset guards between triggers.** To test a second legitimate reveal, advance the production reveal/round flow; the unchanged smoke case now asserts the same-generation guard blocks the second trigger | 2026-12-20 (static) |
| 8 | `GamePhaseSO` has no `SetValue()` method | API mismatch | Directly assign `cm.currentGamePhaseRef.currentGamePhase = EnumStorage.GamePhase.Combat;` | 2026-12-06 (static) |
| 9 | **Event path vs. direct container invocation — pick one, never both** | `TriggerRevealedCardEffect` raises events (it does **not** invoke containers directly); containers on one card are typically bound to **different** events via different listeners | Default: use the **event path**. Use direct `InvokeEffectEvent()` **only** when the event path cannot apply (#10, #11) or listeners must be bypassed deliberately. **Never do both** — a direct invocation on top of the event path double-triggers effects | 2026-12-06 (live) |
| 10 | **Cost checks that require the card to be inside the deck fail after reveal** (e.g. `CheckCost_IndexBeforeStartCard`) | A revealed card left `combinedDeckZone`; `IndexOf` returns -1 | Test via **direct `InvokeEffectEvent()`** while the card is still in `combinedDeckZone`. Exact semantics (`CostNEffectContainer.cs`): cost passes iff `thisCardIndex < startCardIndex`, where the start card is located by scanning `isStartCard`. Since the real Start Card sits at index 0 (bottom), put a dummy with `cs.isStartCard = true` at a **higher index** than the card under test | 2026-12-06 (static) |
| 11 | **Linger cards listen to faction/global events, not reveal** | Linger cards (e.g. `RIFT_COFFIN`, `CURSE_ENCHANTMENT`) listen to `onFriendlyCardExiled`, `onEnemyCurseCardGotPower`, etc. | Do **not** use `TriggerRevealedEffect`. Raise the specific event with the correct faction method: owner-side listeners need `RaiseOwner()`, enemy-side `RaiseOpponent()` (faction filtering is built into `GameEvent.RaiseOwner/RaiseOpponent`) | 2026-12-06 (static) |
| 12 | **Enemy cards need correct parent & status ref** | Instantiating with `playerDeckParent` makes the card friendly | Call `CreateTestCard(prefabPath, isEnemy: true)` — parents under `cm.enemyDeckParent`, sets `myStatusRef = cm.enemyPlayerStatusRef` / `theirStatusRef = cm.ownerPlayerStatusRef` | 2026-07-18 |
| 13 | **Stage effect appears to do nothing** | `StageMyCards` / `StageSelf` excludes cards already at the top of `combinedDeckZone` (`IsCardAtTop` check) | Add an extra dummy card **after** the target card so the target is **not** at index `Count-1` | 2026-07-18 (re-verify before relying) |
| 14 | ~~Cost `EnemyCursedCardHasPower` requires strictly greater Power~~ **(WRONG — corrected)** | Implementation is `powerAmount >= powerCount` (`CostNEffectContainer.cs`) — **inclusive**. A curse card with exactly N Power layers **passes** `intArg=N` | Pre-buff the enemy JU_ON with **at least** the parameter count; exact-equality setups are valid | 2026-12-06 (static) |
| 15 | **Multi-Listener cards trigger wrong Container** | Some cards have multiple `GameEventListener`s, each bound to a **different** `CostNEffectContainer` via `InvokeEffectEventVoid`, on different events | Inspect the prefab's listener bindings first (`SerializedObject`, property `event` + `response.m_PersistentCalls.m_Calls`); trigger the event that maps to the intended container | 2026-12-06 (static) |
| 16 | **`PlayRecorderAnimationsAndWait` not started in direct tests** | `CombatManager.RevealCards()` starts the coroutine automatically; direct triggers bypass it | To test the full animation flow, call `StartAnimationPhase()` (Section 5.4) — and remember the deferral gate (#19): while it plays, further raises queue | 2026-12-06 (static) |
| 17 | **Animation request capture not visible in single-frame tests** | Two-phase system: effects capture `AnimationRequest`s on the recorder; playback happens after the chain closes | Damage/status still resolve **synchronously** (good for tests); inspect the captured requests on `EffectChainManager.Me.closedEffectRecorders` (Section 8) | 2026-12-06 (static) |
| 18 | ~~Async status-effect projectiles need `Apply*Single` reflection~~ **(obsolete — method deleted)** | The two-phase rework made status application synchronous: `EffectScript.ApplyStatusEffectCore` applies immediately and raises `onMeGotStatusEffect` / Power events; `CaptureBatchStatusEffectAnimation` only captures the projectile visuals | **No workaround needed.** Read `myStatusEffects` counts right after the trigger. The old `ApplyStatusEffectToLastXCardSingle` / `ApplyStatusEffectToFriendlySingle` methods no longer exist | 2026-12-06 (static) |
| 19 | **All triggers dead after an animation run; results never arrive** | `AnimationStateTracker.TryExecute` queues while `HasActiveBatch` or `GamePause.GameplayBlocked`; flush needs an unpaused Update frame | Gate on `!HasActiveBatch && !GamePause.GameplayBlocked`, wait advancing frames; never interleave triggers with unfinished playback; restart Play if a stale batch will not drain | 2026-12-20 (static) |
| 20 | **Reveal trigger silently does nothing** | `CombatBudgetGuard.Me.RoundForceClearActive` (L0 hard stop) skips effects for all non-start cards | Fail fast in setup when the gate is on (template does this) | 2026-12-06 (static) |
| 21 | **Script hangs forever waiting for frames/animations** | Unfocused editor freezes the player loop (`runInBackground = false` in this project) | `Application.runInBackground = true` at session start; assert `Time.frameCount` climbing in the same probe; bring Unity to foreground for long waits | 2026-12-06 |
| 22 | **`[TEST FAIL] Prefab not found`** | Card pool reorganizations move prefabs; retired cards live under `_DONT INCLUDE/_Recycle Bin/` (e.g. GRUDGE, retired; replaced by RIFT_COFFIN in the skill's examples) | Resolve the path before pasting: `ls` the pool folder or search the prefab by name; never hard-code a path you have not verified this session | 2026-12-06 |
| 23 | **Effect behavior differs between runs on random-effect cards** | Combat randomness flows through `RngService`; shop/setup/meta channels are separate | Pin `TestManager.overrideCombatSeed` for combat Deck/Target, and write seed-agnostic assertions for shuffled candidate lists | 2026-12-20 (static) |

> Rows not re-verified within the last 3 months are suspect — re-verify before relying on them and update the date (process: see the `unity-skill-review` skill). `(live)` = confirmed by an actual Play Mode run on that date; others verified statically against source/prefabs.

## 4. Standard Play Mode Setup Template

Copy this block at the beginning of every Strategy B test script. **Precondition:** run at combat start or in a dedicated test scene — the reset is destructive to an ongoing combat.

```csharp
// ==========================================
// 0. Play Mode + focus discipline
// ==========================================
if (!UnityEditor.EditorApplication.isPlaying)
{
	UnityEngine.Debug.Log("[TEST FAIL] Must be in Play Mode");
	return 1;
}
UnityEngine.Application.runInBackground = true; // unfocused editor freezes the player loop otherwise

CombatManager cm = CombatManager.Me;
if (cm == null)
{
	UnityEngine.Debug.Log("[TEST FAIL] CombatManager.Me is null");
	return 1;
}
if (CombatBudgetGuard.Me != null && CombatBudgetGuard.Me.RoundForceClearActive)
{
	UnityEngine.Debug.Log("[TEST FAIL] RoundForceClearActive is ON — the L0 budget gate is skipping reveal effects");
	return 1;
}

// ==========================================
// 1. Snapshot live state (restored in finally)
// ==========================================
var prevPhase = cm.currentGamePhaseRef != null ? cm.currentGamePhaseRef.currentGamePhase : EnumStorage.GamePhase.Shop;
int prevOwnerHp = cm.ownerPlayerStatusRef.hp, prevOwnerHpMax = cm.ownerPlayerStatusRef.hpMax, prevOwnerShield = cm.ownerPlayerStatusRef.shield;
int prevEnemyHp = cm.enemyPlayerStatusRef.hp, prevEnemyHpMax = cm.enemyPlayerStatusRef.hpMax, prevEnemyShield = cm.enemyPlayerStatusRef.shield;
int prevFatigueThreshold = cm.fatigueRevealThreshold;

try
{
	// ==========================================
	// 2. Reset test state
	// ==========================================
	cm.ownerPlayerStatusRef.hp = 100; cm.ownerPlayerStatusRef.hpMax = 100; cm.ownerPlayerStatusRef.shield = 0;
	cm.enemyPlayerStatusRef.hp = 100; cm.enemyPlayerStatusRef.hpMax = 100; cm.enemyPlayerStatusRef.shield = 0;
	cm.combinedDeckZone.Clear();
	if (cm.revealZone != null)
	{
		UnityEngine.Object.DestroyImmediate(cm.revealZone);
		cm.revealZone = null;
	}
	if (cm.currentGamePhaseRef != null)
	{
		cm.currentGamePhaseRef.currentGamePhase = EnumStorage.GamePhase.Combat;
	}
	cm.fatigueRevealThreshold = 0; // keep the fatigue clock out of single-frame tests
	if (EffectChainManager.Me != null)
	{
	EffectChainManager.Me.CloseOpenedChain();
	EffectChainManager.Me.lastEffectObject = null;
	// Harness setup starts a fresh generation, like entering a new reveal boundary.
	EffectChainManager.Me.ResetGenerationGuards();
	}
	if (AnimationStateTracker.me != null && (AnimationStateTracker.me.HasActiveBatch || GamePause.GameplayBlocked))
	{
		UnityEngine.Debug.Log("[TEST FAIL] Playback/pause gate active — raises would be silently queued. Wait for drain or restart Play.");
		return 1;
	}

	// ... test cases go here ...
}
finally
{
	// ==========================================
	// 3. Restore snapshot
	// ==========================================
	cm.ownerPlayerStatusRef.hp = prevOwnerHp; cm.ownerPlayerStatusRef.hpMax = prevOwnerHpMax; cm.ownerPlayerStatusRef.shield = prevOwnerShield;
	cm.enemyPlayerStatusRef.hp = prevEnemyHp; cm.enemyPlayerStatusRef.hpMax = prevEnemyHpMax; cm.enemyPlayerStatusRef.shield = prevEnemyShield;
	cm.fatigueRevealThreshold = prevFatigueThreshold;
	if (cm.currentGamePhaseRef != null) cm.currentGamePhaseRef.currentGamePhase = prevPhase;
	if (EffectChainManager.Me != null)
	{
		EffectChainManager.Me.CloseOpenedChain();
		EffectChainManager.Me.lastEffectObject = null;
		EffectChainManager.Me.ResetGenerationGuards();
	}
	UnityEngine.Debug.Log("[TEST CLEANUP] State restored (HP/phase/fatigue/chains)");
}
```

> `return 1` inside `try` still runs `finally`, so the fail-fast gate above never leaks state.

## 5. Reusable Helpers

### 5.1 CreateTestCard(prefabPath, isEnemy) — one parameterized helper

Covers both factions. `EffectScript` fields are auto-wired by `OnEnable()`; the reflection block below is only a fallback for non-standard parenting. **Do not wipe `myTags` / `myStatusEffects`** (Challenge #6) — the prefab's serialized tags are live config.

```csharp
System.Func<string, bool, GameObject> CreateTestCard = (prefabPath, isEnemy) =>
{
	GameObject prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
	if (prefab == null)
	{
		UnityEngine.Debug.Log("[TEST FAIL] Prefab not found: " + prefabPath);
		return null;
	}

	Transform parent = isEnemy
		? (cm.enemyDeckParent != null ? cm.enemyDeckParent.transform : null)
		: (cm.playerDeckParent != null ? cm.playerDeckParent.transform : null);
	GameObject card = UnityEngine.Object.Instantiate(prefab, parent);
	card.name = prefab.name;
	CardScript cs = card.GetComponent<CardScript>();
	cs.myStatusRef = isEnemy ? cm.enemyPlayerStatusRef : cm.ownerPlayerStatusRef;
	cs.theirStatusRef = isEnemy ? cm.ownerPlayerStatusRef : cm.enemyPlayerStatusRef;

	// FALLBACK only: OnEnable() wires myCard/myCardScript/combatManager on Instantiate.
	foreach (EffectScript effect in card.GetComponentsInChildren<EffectScript>(true))
	{
		var myCardField = typeof(EffectScript).GetField("myCard", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
		if (myCardField != null && myCardField.GetValue(effect) == null)
		{
			myCardField.SetValue(effect, card);
			typeof(EffectScript).GetField("myCardScript", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(effect, cs);
			typeof(EffectScript).GetField("combatManager", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(effect, cm);
		}
	}

	// Synchronous damage mode for tests
	foreach (HPAlterEffect hae in card.GetComponentsInChildren<HPAlterEffect>(true))
	{
		hae.isStatusEffectDamage = true;
	}

	return card;
};
```

### 5.2 Trigger Helpers

> **Warning:** `TriggerRevealedEffect` fires FOUR event families (Section 2) — every linger card in the scene responds.

```csharp
System.Action<GameObject> TriggerRevealedEffect = (card) =>
{
	cm.revealZone = card;
	var triggerMethod = typeof(CombatManager).GetMethod("TriggerRevealedCardEffect", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
	if (triggerMethod != null)
	{
		triggerMethod.Invoke(cm, null);
	}
	else
	{
		UnityEngine.Debug.Log("[TEST WARN] TriggerRevealedCardEffect not found");
	}
};

System.Action<GameObject> TriggerBuryEffect = (card) =>
{
	if (GameEventStorage.me != null && GameEventStorage.me.onMeBuried != null)
	{
		GameEventStorage.me.onMeBuried.RaiseSpecific(card);
	}
};

System.Action<GameObject> TriggerStageEffect = (card) =>
{
	if (GameEventStorage.me != null && GameEventStorage.me.onMeStaged != null)
	{
		GameEventStorage.me.onMeStaged.RaiseSpecific(card);
	}
};

System.Action TriggerFriendlyCardExiled = () =>
{
	if (GameEventStorage.me != null && GameEventStorage.me.onFriendlyCardExiled != null)
	{
		GameEventStorage.me.onFriendlyCardExiled.RaiseOwner();
	}
};
```

### 5.3 CloseChain

> **Critical:** Call `CloseChain()` after each effect to finalize recorders. Do **not** reset generation guards here: `CloseOpenedChain()` preserves invocation history, so a same-generation re-trigger must stay blocked (Challenge #7). Only the production reveal/round boundary resets guards.

```csharp
System.Action CloseChain = () =>
{
	if (EffectChainManager.Me != null)
	{
		EffectChainManager.Me.CloseOpenedChain();
		EffectChainManager.Me.lastEffectObject = null;
	}
};
```

### 5.4 StartAnimationPhase (for direct trigger tests)

`CombatManager.RevealCards()` automatically starts `PlayRecorderAnimationsAndWait()` after `TriggerRevealedCardEffect()`. Direct triggers in tests do not — start it manually when verifying animation capture or playback. While it plays, `HasActiveBatch` is true and **further raises queue silently** (#19). `CombatAnimationSpeed.SpeedScale` (static) can be dropped (e.g. 0.05) to shorten playback waits; snapshot and restore it.

```csharp
System.Action StartAnimationPhase = () =>
{
	var playMethod = typeof(CombatManager).GetMethod("PlayRecorderAnimationsAndWait", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
	if (playMethod != null)
	{
		cm.StartCoroutine((System.Collections.IEnumerator)playMethod.Invoke(cm, null));
	}
	else
	{
		UnityEngine.Debug.Log("[TEST WARN] PlayRecorderAnimationsAndWait not found");
	}
};
```

### 5.5 ResetState (between test cases)

```csharp
System.Action ResetState = () =>
{
	cm.ownerPlayerStatusRef.hp = 100; cm.ownerPlayerStatusRef.hpMax = 100; cm.ownerPlayerStatusRef.shield = 0;
	cm.enemyPlayerStatusRef.hp = 100; cm.enemyPlayerStatusRef.hpMax = 100; cm.enemyPlayerStatusRef.shield = 0;
	cm.combinedDeckZone.Clear();
	if (cm.revealZone != null)
	{
		UnityEngine.Object.DestroyImmediate(cm.revealZone);
		cm.revealZone = null;
	}
	if (cm.currentGamePhaseRef != null)
	{
		cm.currentGamePhaseRef.currentGamePhase = EnumStorage.GamePhase.Combat;
	}
	CloseChain();
};
```

## 6. Writing a Test Case

### 6.1 Pattern

1. Run the **Setup Template** (Section 4), keeping the `try/finally` snapshot wrapper.
2. Create a fresh card instance via `CreateTestCard(prefabPath, isEnemy)` — never reuse, never wipe tags.
3. Build a controlled `combinedDeckZone` (if needed). Remember: index 0 = bottom = last revealed; bury lands at index 0; stage lands at `Count-1`.
4. Record pre-state (HP, status effect counts, deck order).
5. Invoke the effect:
	- For normal `onMeRevealed` cards: `TriggerRevealedEffect(testCard)` (event path — fires all listeners; never add direct `InvokeEffectEvent()` on top).
	- For cost checks that require the card in deck (e.g. `CheckCost_IndexBeforeStartCard`): direct `InvokeEffectEvent()` while the card is in `combinedDeckZone` (Challenge #10 for exact placement semantics).
	- For **Linger / faction cards**: raise the event with the correct faction method (`RaiseOwner()` / `RaiseOpponent()` / `Raise()` for globals).
6. **Immediately call `CloseChain()`** to finalize recorders. Do not reset guards to force a consecutive trigger; use a new production reveal/round generation or assert the guard blocks it.
7. *(Optional)* For **animation request capture**, inspect `EffectChainManager.Me.closedEffectRecorders` (Section 8).
8. *(Optional)* For the **full animation phase**, call `StartAnimationPhase()` and wait until `AnimationStateTracker.me.HasActiveBatch == false` — **this needs frames and a focused editor** (#21). No triggers until it drains.
9. Record post-state and compute delta.
10. `Debug.Log` with `[TEST PASS/FAIL]` prefix.
11. `DestroyImmediate` the test card.
12. After the run, collect results via `read_console` filtered on `[TEST`.

### 6.2 Assertion Convention

```csharp
int hpBefore = cm.enemyPlayerStatusRef.hp;
TriggerRevealedEffect(testCard);
CloseChain();
int actualDmg = hpBefore - cm.enemyPlayerStatusRef.hp;

string result = (actualDmg == expectedDmg) ? "PASS" : "FAIL";
UnityEngine.Debug.Log("[TEST " + result + "] CardID-1 | Expected: " + expectedDmg + ", Actual: " + actualDmg);
```

For anything the engine shuffles, assert the invariant instead of the specific card:

```csharp
// BuryTheirCards shuffles eligible candidates (Target channel) — assert seed-agnostically:
bool anEnemyNowAtBottom = combinedDeckZone.Count > 0
	&& combinedDeckZone[0].GetComponent<CardScript>().myStatusRef == cm.enemyPlayerStatusRef;
```

## 7. Quick Smoke Test (TWIN_STRIKER)

A self-contained, paste-ready script that doubles as (a) the full working example and (b) a ~30-second regression check for this skill's own template, on a **live 4.0 pool card** (the old AVENGER 3.0 smoke card is retired). **Run it after editing this skill or after combat-system refactors.**

- **Script:** [references/twin-striker-smoke-test.cs](references/twin-striker-smoke-test.cs) — paste the entire file into `execute_code` (Play Mode, at combat start).
- **What it covers:** gates, snapshot/restore, `CreateTestCard`, event-path reveal (TWIN-STRIKER-1 expects 2 damage = printedAttack 1 x two attack instances), and the **same-instance re-trigger in one generation** (TWIN-STRIKER-2 must deal 0 because `CloseChain()` does not re-arm chain guards).
- **Expected output** (static expectation after 2026-12-20 rewrite; Play Mode is user-gated and was not re-run):

~~~
[TEST PASS] TWIN-STRIKER-1 Reveal Attack | Expected: 2, Actual: 2
[TEST PASS] TWIN-STRIKER-2 Same-Generation Retrigger Blocked | Expected: 0, Actual: 0
[TEST CLEANUP] State restored (HP/phase/fatigue/chains)
~~~

If the smoke test fails after a combat-system change, treat this skill's templates as suspect until the failing row is re-verified (process: see the `unity-skill-review` skill).

## 8. Verifying Animation Capture (two-phase system)

Effects **execute synchronously** and capture `AnimationRequest`s into `EffectRecorder`s; playback happens later via `RecorderAnimationPlayer`. In a single-frame test you can only verify the capture, not the playback.

```csharp
CloseChain(); // finalizes recorders
if (EffectChainManager.Me != null && EffectChainManager.Me.closedEffectRecorders != null)
{
	foreach (GameObject recorderGo in EffectChainManager.Me.closedEffectRecorders)
	{
		var recorder = recorderGo.GetComponent<DefaultNamespace.EffectRecorder>();
		if (recorder == null) continue;
		foreach (var req in recorder.animationRequests)
		{
			UnityEngine.Debug.Log("[TEST INFO] request type=" + req.type
				+ " targets=" + (req.targetCards != null ? req.targetCards.Count : 0));
		}
	}
}
```

Request types observed on live cards include `DamageFloat`, `PopUpBatch`, `StatusEffectProjectile`, `SlotInBatch`, `Shuffle`, `MoveCardToBottom` (see `AnimationRequestType` in `Assets/Scripts/Managers/AnimationRequest.cs` and the capture table in `docs/AnimationSystem.md`). For the playback side, use `StartAnimationPhase()` (Section 5.4) with frame waits — Section 2's focus discipline applies.

## 9. Second Example (RIFT_COFFIN — direct invocation + faction event + cost gate)

The old example card GRUDGE was **retired** (moved to `_DONT INCLUDE/_Recycle Bin/`). The replacement demonstrates three things at once on a live card:

1. **Direct `InvokeEffectEvent()` path** — RIFT_COFFIN's container runs `CheckCost_IndexBeforeStartCard`, which requires the card to sit **below** the start card in `combinedDeckZone` (`thisCardIndex < startCardIndex`; the start card is found by scanning `isStartCard`). The reveal path would break the cost, so direct invocation is correct here — and because listeners are bypassed, there is no double-trigger risk.
2. **Faction event raising** — its listener is bound to `OnFriendlyCardExiled`, so the *event-path* variant of this test (lingering, no reveal) must use `onFriendlyCardExiled.RaiseOwner()`, never `Raise()` (Challenge #11).
3. **Cost gate negative case** — placing the card above the start dummy must yield zero buries.

Prefab bindings (verified 2026-12-06): listener `event` = `OnFriendlyCardExiled.asset` → `CostNEffectContainer.InvokeEffectEventVoid` → `CheckCost_IndexBeforeStartCard` → `BuryEffect.BuryTheirCards(1)`; `myTags` = Linger; desc `<tag:Linger>;当友方被去除时:埋葬 1 敌方`.

- **Script:** [references/rift-coffin-strategy-b-test.cs](references/rift-coffin-strategy-b-test.cs) — paste the entire file into `execute_code` (Play Mode, at combat start).
- **Expected output** (verified live 2026-12-06):

~~~
[TEST PASS] RIFT-COFFIN-1 Cost Met Buries Enemy | Expected: 1 buried to bottom, Actual: 1 (BLACKSMITH)
[TEST PASS] RIFT-COFFIN-2 Cost Blocked Buries Nothing | Expected: 0, Actual: 0
[TEST CLEANUP] State restored (HP/phase/fatigue/chains)
~~~

## 10. Per-Effect-Type Adaptation

| Effect Type | Extra Setup Required |
|-------------|----------------------|
| **HPAlterEffect** | Set `isStatusEffectDamage = true` for synchronous execution |
| **ShieldAlterEffect** | Check `shield` value on target `PlayerStatusSO` |
| **BuryEffect / StageEffect** | Populate `cm.combinedDeckZone` with target cards before invoking; verify deck order after. Bury lands at index 0 (bottom); Stage lands at `Count-1` (top). Stage excludes cards already at top (#13); bury candidate lists are shuffled seed-agnostically (#23) |
| **StatusEffectGiverEffect** | Synchronous now (#18): read `myStatusEffects` counts right after the trigger. Read the bound amount from the prefab (`SerializedObject` → the container's UnityEvent `m_IntArgument`) or from the public fields (`statusEffectLayerCount`, `yFriendlyLayerCount`, `lastXCardsCount`, `xFriendlyCount`) |
| **CurseEffect** | Ensure enemy deck contains a curse card (`CreateTestCard(path, isEnemy: true)`); verify Power counts on the curse target after `EnhanceCurse` — synchronous in the current engine. Check `CurseEffect.cardTypeID` references a `StringSO` with `reset=false` (otherwise `value` becomes empty in Play Mode) |
| **CurseEffect.ConsumeHostileCursePower** | Searches all enemy JU_ONs and consumes Power layer by layer; returns silently if total Power < amount. The UnityEvent caller continues to the next bound method |
| **Multi-Listener Cards** | Inspect listener → container bindings via `SerializedObject` (`event` property + `response` calls) before choosing the trigger (#15) |
| **Cost-check cards** | Card must remain in `combinedDeckZone` during direct invocation; replicate the exact index relation the check tests (#10) |
| **AddTempCard** | Check `cm.combinedDeckZone.Count` before and after |
| **AttackTimes / multi-hit cards** | Expected damage = `GetAttack() x GetAttackTimes()` (xN cards deal N segments; TWIN_STRIKER = 1 x 2). ONE reaction window per reveal — assert total damage, not per-hit events |

## 11. Troubleshooting Quick Reference

| Symptom | Likely Cause | Fix |
|---------|--------------|-----|
| Script hangs forever (no `[TEST]` lines at all) | Unfocused editor froze the player loop | `Application.runInBackground = true` at session start; verify `Time.frameCount` climbs; bring Unity foreground for waits |
| Effects fired, but state reads unchanged / results never arrive | A pending animation batch is deferring every raise (`TryExecute` queue) | Setup template fails fast on `HasActiveBatch == true`; wait for drain (frames + focus) or restart Play |
| `NullReferenceException` in effect method | Non-standard parenting prevented `OnEnable()` from wiring `EffectScript` fields | The fallback reflection block in `CreateTestCard` wires any unwired fields; verify the effect objects are children of the card root |
| Damage is always 0 | `isStatusEffectDamage=false` + animation not completing | Set `hae.isStatusEffectDamage = true` |
| `EffectCanBeInvoked` returns false / same-generation retrigger no-ops | Expected loop guard: `CloseOpenedChain()` preserves invocation history | Assert blocked (0 new effect). For a legitimate later reveal, drive a real reveal/round boundary; never call `ResetGenerationGuards()` between triggers |
| Reveal trigger logs "Round force-clear active: skipping reveal effects" | L0 `CombatBudgetGuard` gate on | Fail fast in setup; finish/abandon the forced round or restart Play |
| `[TEST FAIL] Prefab not found` | Pool reorganization moved/retired the card (GRUDGE → `_DONT INCLUDE/_Recycle Bin/`) | Verify the path this session before pasting; pick a live replacement |
| Power/status count wrong between tests | Same card instance reused | `DestroyImmediate` old card and `Instantiate` fresh one; never wipe `myTags`/`myStatusEffects` (#6) |
| `GameEventListener` event is null | Wrong `SerializedProperty` name | Use `"event"`, not `"gameEvent"` |
| Compilation error: "Unexpected symbol" | Only possible on the `codedom` fallback (Roslyn default accepts modern C#) | Omit `compiler` or pass `compiler: "auto"` |
| `Type.GetType("GameEventListener, ...")` returns null | Class is `DefaultNamespace.GameEventListener` — bare name no longer resolves | `typeof(DefaultNamespace.GameEventListener)` (#4) |
| `CheckCost_IndexBeforeStartCard` fails on reveal | Card was moved from `combinedDeckZone` to `revealZone`, or sits above the start card | Direct `InvokeEffectEvent()` while in deck; index must be **below** the `isStartCard` card (#10) |
| `CurseEffect` / `StringSO` config null in Play Mode | `StringSO.reset=true` clears `value` on `OnEnable` | Set `reset=false` on persistent config SOs |
| `onFriendlyCardExiled` has no listeners after creating card | `RaiseSpecific(card)` only triggers listeners on the target GameObject | Use `RaiseOwner()` for faction-scoped events (and `RaiseOpponent()` for enemy-side cards) |
| Status effect not applied after giver trigger | Only possible if the trigger never ran — application is synchronous now | Verify the trigger path and the deferral gate (#19); no reflection workaround exists or is needed |
| **Effects fired twice (e.g. double damage)** | Event path and direct `InvokeEffectEvent()` used together | Pick ONE invocation path (#9) |
| **Wrong container fired on multi-container cards** | Assumed all containers share one trigger event | Inspect listener bindings first (#15) |
| **Linger card has no effect in test** | Used `TriggerRevealedEffect` on a card that listens to faction events | Raise the correct event with the correct faction method (#11) |
| **Curse tests fail because enemy JU_ON is treated as friendly** | Card created with `isEnemy: false` | Use `CreateTestCard(path, isEnemy: true)` |
| **Stage effect has no effect** | Target card is already at top of `combinedDeckZone` | Add a dummy card on top so the target is not at index `Count-1` |
| **Cost `EnemyCursedCardHasPower` fails** | Enemy curse card has fewer than N Power layers (**inclusive** threshold) | Give the enemy curse card at least N Power stacks before triggering |
| **`onDamageDealt` event not raised after damage effect** | `HPAlterEffect` captured an `AnimationRequest`; the event is deferred to the animation phase | Expected in the two-phase system; damage resolved synchronously — inspect `closedEffectRecorders` (Section 8) |
| **`PlayRecorderAnimationsAndWait` coroutine never completes** | Frozen loop (unfocused) or an `ICombatVisuals` callback that never fires | Focus discipline (#21); with missing visuals use `NullCombatVisualsBehaviour` or headless EditMode tests instead |
| **Test diagnostics missing from console** | `TestManager.Log` gated by `log*` fields (default false) / `TestRunSilence` | Use `Debug.Log` for `[TEST]` lines; enable specific `log*` fields only when you need engine internals |

## 12. Checklist Before Running

- [ ] Unity is in **Play Mode**, at combat start or in a dedicated test scene
- [ ] `Application.runInBackground = true` set at session start
- [ ] `CombatManager.Me` is not null; `GameEventStorage.me` is initialized
- [ ] `CombatBudgetGuard.Me.RoundForceClearActive == false`
- [ ] `AnimationStateTracker.me.HasActiveBatch == false` before every trigger
- [ ] Setup template includes the **snapshot / `try/finally` restore** wrapper (HP/phase/fatigue/chains)
- [ ] Setup block starts a fresh test generation; `CloseChain()` finalizes recorders after each trigger and does **not** reset guards
- [ ] Same-generation retrigger stays blocked; a second legitimate trigger uses a production reveal/round boundary
- [ ] Playback/pause gate is clear: `!HasActiveBatch && !GamePause.GameplayBlocked`, with queued work drained on advancing frames
- [ ] Card-under-test is **freshly instantiated** (not reused); `myTags` / `myStatusEffects` NOT wiped
- [ ] `EffectScript` fields verified auto-wired by `OnEnable()` (reflection fallback only for non-standard parenting)
- [ ] `HPAlterEffect.isStatusEffectDamage = true` if testing damage synchronously
- [ ] **Invocation path chosen**: event path (default) XOR direct `InvokeEffectEvent()` — never both
- [ ] **Faction events** raised with `RaiseOwner()` / `RaiseOpponent()`, never bare `Raise()`
- [ ] **Multi-container cards**: listener → container bindings inspected before choosing the trigger
- [ ] **Curse / enemy cards**: `CreateTestCard(path, isEnemy: true)` for hostile targets
- [ ] Old test card is `DestroyImmediate`-ed at the end
- [ ] **Animation capture tests**: `CloseChain()` after trigger, then inspect `closedEffectRecorders` (Section 8)
- [ ] **Animation playback tests**: `StartAnimationPhase()` called; wait for `HasActiveBatch == false` with frames advancing; no triggers while it drains
- [ ] **Random-effect cards**: seed pinned or assertions seed-agnostic
- [ ] Results collected via `read_console` filtered on `[TEST`

## 13. Related

- **General Play Mode verification** (shop feedback, tweens, entry/transition paths, flags, silence): `unity-playmode-verify` — use it instead of this skill when the subject is not a card effect.
- **Prefab serialized-binding audits** (Edit Mode, no Play Mode needed): `unity-read-prefab-serialized` skill.
- **Headless logic tests**: `Assets/Scripts/Editor/Tests/` (`HeadlessCombatTestFixture` + `NullCombatVisuals`), driven via the `run_tests` MCP tool.
- **Animation capture semantics**: `docs/AnimationSystem.md`; face-up/flip rules: `docs/FaceDownFlipSystem.md`; RNG determinism: `docs/RngDeterminism.md`.
