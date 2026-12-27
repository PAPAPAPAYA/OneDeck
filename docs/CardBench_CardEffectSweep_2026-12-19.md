# Card Bench effect sweep — active 4.0 card pool (2026-12-19)

- Date: 2026-12-19
- Tool: Unity Editor `Tools/Benches/Card Bench` (pilot v0, Editor-only, no Play Mode)
- Scope: all 114 prefabs in `CardBenchCatalog.ActiveCards` (`Assets/Prefabs/Cards/4.0`, `-1_Test` excluded)
- Raw data / repro: `.agent_workspace/cardbench/` (`sweep_default.json`, `sweep_rich.json`, `probe_*_out.txt`, `report_data.json`, `appendix_table.md`)
- Related plan: `plans/plan-card-bench-pilot-2026-12-17.md`
- The sweep itself was read-only. Same-day follow-up (per user instruction): ZOMBIE's orphan container was removed (§2.2); SACRIFICE_WEAKEST was fixed with Option B (§2.1.1, applied & verified 2026-12-19); Card Bench blind spots A (ValueTracker IntSO identity) and B (cloned-card listeners) were fixed and re-verified (§2.3.1, §2.4.1). Finally the 13 conditional cards were covered by a conditioned sweep (P1-C, §1.4).

## TL;DR

Card Bench can exercise the whole active pool. 96 of the 114 prefabs carry `GameEventListener` wiring and ran through two full sweeps (baseline, and a 12-support board), with every declared event fired (119 fires per sweep). The other 18 prefabs are `UTILITY_*` shop passives with no listener at all.

- 0 launch errors, 0 action exceptions; the only problem-level log was SLIME_4.0's clone (`HeadlessCardBridge` mapping gap, 2 errors, fixed 2026-12-19 -> §2.4.1).
- 66/96 cards produced at least one **substantive** state change in the rich sweep (57/96 on the reveal trigger, 82/119 event fires). The rest are conditional effects the sweep could not feed, passive/armed cards, or cards blocked by the Card Bench `IntSO` identity gap. After the bench fixes, the 8 IntSO-blocked cards and SLIME's clone deathrattle were re-probed and verified (§2.3.1, §2.4.1).
- One content mismatch, **fixed 2026-12-19** (Option B): **SACRIFICE_WEAKEST** — the description says "buff that card", but the buff effect independently re-picked the lowest-ATK friendly creature (observed burying TWIN_STRIKER and buffing QUAD_STRIKER instead). The boost now targets the card just buried; details and verification in §2.1.1.
- One dead-wiring leftover, **fixed 2026-12-19**: **ZOMBIE** owned an unreferenced `CostNEffectContainer` ("deal dmg", `HPAlterEffect.DecreaseTheirHp`) — the only orphan container in 159 across all 114 prefabs. The orphan and its GameObject were removed (now 158 containers, 0 orphans); observed damage still matches the description ("攻击"). Details in §2.2.
- Card Bench itself had coverage blind spots (benchmark/tool gaps, not game bugs), fixed 2026-12-19: 8 cards could not be verified because headless `ValueTrackerManager` used fresh `IntSO` instances while prefabs referenced the persistent assets (§2.3.1); SLIME_4.0's clone listeners were inert (§2.4.1). `Fire` still supplies no real-flow context (counter, last-buffed card, grave population) - see §2.5.
- **Conditioned sweep (P1-C)**: the 13 cards that stayed no-ops in the two table sweeps were re-tested with real preconditions (grave targets walked in via support cards, enemy curse via HEXER, ATK buff via WAR_TRAINER, a revive via REVIVE_SUMMONER). All 13 match their descriptions, and the post-cost halves of RIFT_GUIDE_4.0 / RIFT_REVIVER were confirmed (bury 2 enemy phenomena / revive 2 friendly phenomena). One ordering nuance recorded, not a bug: NECROMANCER's awaken revive can find the grave empty when REVIVE_SUMMONER revives it (that trigger revives before it spawns its RIFT) - §1.4.
## 1. What ran

### 1.1 Catalog

`CardBenchCatalog.ActiveCards` = **114**. 96 have at least one `GameEventListener`; 18 `UTILITY_*` have zero listeners/effects and are shop-only passives (not combat effects). Of the 96: 3 `SYSTEM_INCREASE_*` listen only to `onMeBought` (shop domain; fired, no combat-state change expected) and 93 are combat cards.

### 1.2 Sweeps

For each of the 96 cards: `CardBenchSession.Launch(cardId, {Seed = 1, OwnerHp = 30, EnemyHp = 30, SupportingCardIds = ...})` -> `RevealNext` -> `TriggerRevealed` -> `PlaceRevealedAtBottom` -> for every event field the main prefab declares: `RaiseEvent(field)`. After every action the session's `Error`, captured logs/problems, and snapshot diff were recorded.

| | Sweep A: `sweep_default.json` | Sweep B: `sweep_rich.json` |
|---|---|---|
| Supports | none (deck = START_CARD + main) | 12 supports (see below) |
| Cards run / emitted | 96 / 96 | 96 / 96 |
| Elapsed | 290 ms | 765 ms |
| Cards with >=1 substantive change | 52 | 66 |
| `Trigger revealed` changed | 48 | 57 |
| `Fire ...` actions with substantive change | 68 / 119 | 82 / 119 |
| Launch errors / action exceptions | 0 / 0 | 0 / 0 |
| Problem logs | 2 (SLIME_4.0) | 2 (SLIME_4.0) |
| Warnings | 0 | 0 |

Sweep B support board (bottom -> top, then main on top):
- owner side: `TWIN_STRIKER` (1 ATK x2), `GRAVE_FIST` (4), `QUAD_STRIKER` (1 x4), `HEXER` (0, Curse), `WEAKENING_FIELD` (Curse), `RIFT_INSECT_4.0` (2, Believer), `RIFT_ACOLYTE` (0, Believer)
- enemy side: `GRAVE_FIST`, `TWIN_STRIKER`, `WEAKENING_FIELD`, `CURSE_GARDENER`, `HEXER`

**Substantive-change metric.** `diff` rows were counted after dropping `Closed effect recorders` and every `*Ref` counter row. Counter rows are bookkeeping and can lag the board; a counter-only diff is never treated as verification. Event counts: `onMeRevealed` 75, `onMeBuried` 10, `onMeRevived` 7, `onEnemyCurseCardRevealed` 4, `afterShuffle` 4, `beforeRoundStart` 3, `onMeGainedAttack` 3, `onAnyFriendlyCardAttacked` 3, `onMeBought` 3, `beforeStartCardReveal` 2, `onFriendlyCardBuried` 2, `onFriendlyCardExiled` 1, `onFriendlyCardGainedAttack` 1, `onFriendlyCardRevived` 1 -> 119 fires per sweep.

### 1.3 Targeted probes

The sweeps fire events in alphabetical order after `PlaceRevealedAtBottom`, so some cards that need a specific sequence or prerequisite look like no-ops there. Those were re-tested with dedicated probes (`probe_*.cs` -> `probe_*_out.txt`):

- `probe_exile` — EXILE_BERSERKER attack-times counter thresholds.
- `probe_rift`, `probe_rift2` — RIFT_GUIDE_4.0 / RIFT_REVIVER cost gate and behaviour with a generated RIFT token.
- `probe_reaper_order`, `probe_so_identity` — RIFT_REAPER boost half; IntSO asset identity.
- `probe_final`, `probe_final2`, `probe_final3` — FINAL_ESCORT, LAST_RITES, GRAVE_PUPPETEER, RELIC_CURSE_HASTE, RELIC_CURSE_REVIVAL.
- `probe_bloodpact`, `probe_bloodpact2` — RELIC_BLOOD_PACT arming / logic.
- `probe_final4`, `probe_final5`, `probe_final6` — RELIC_CURSE_REVIVAL (real walk to JU_ON), RELIC_DEATH_KNELL, WEAPON_SPIRIT_4.0 (+ WAR_TRAINER control).
- `probe_fix_ab`, `probe_fix_ab2`, `probe_fix_ab3`, `probe_rebind_check`, `probe_clone_diag` — post-fix verification of blind spots A/B (8 IntSO cards + SLIME clone).

### 1.4 Conditioned sweep (P1-C) — 2026-12-19

The sweeps in §1.2 fire each card's declared events in a fixed order right after `Place`, so cards that need a precondition (a grave target, an enemy curse, buffed ATK, a revive this round) show no substantive change there. P1-C builds those preconditions with support cards: `RevealNext` → `TriggerRevealed` → `PlaceRevealedAtBottom` for each support (a "walk"), then `RaiseEvent("onMeRevealed")` on the main card. `SupportingCardIds` is listed bottom → top, so the last-listed support is revealed first. A card placed at the bottom lands below `START_CARD` (grave side); after `Place` the deck is `[main, START_CARD, supports...]`.

Drivers/outputs: `sweep_conditioned.cs` (20 scenarios), `sweep_conditioned2.cs` (HEXBLADE ×4 seeds, NECROMANCER awaken ×2) → `sweep_conditioned_out.txt` / `_compact.txt` / `_full.txt`, `sweep_conditioned2_*`; digest `digest_conditioned.txt`. No launch errors, no action exceptions.

| Card | Setup (supports, bottom → top) | Observed with preconditions |
|---|---|---|
| `CURSE_EATER` | owner:HEXER | HEXER trigger → JU_ON ATK 2; CURSE_EATER ATK 0 → 2; Fire: Enemy HP 30 → 28 (attack = enemy curse ATK) — pass |
| `CURSE_REVIVER` | owner:HEXER | Fire: JU_ON revived to top (Deck[1] → Deck[3]); `enemyRevivedCountRef 0 → 1`; ATK 0 so no damage expected — pass |
| `CURSE_SUMMONER` | owner:HEXER;owner:TWIN_STRIKER | Fire: TWIN_STRIKER revived (owner, `ownerRevivedCountRef 0 → 1`) and JU_ON revived (enemy curse, `enemyRevivedCountRef 0 → 1`) — pass |
| `HEXBLADE` | owner:WAR_TRAINER;owner:HEXER | WAR_TRAINER: HEXBLADE & HEXER ATK 0 → 1; Fire: Enemy HP 30 → 29, JU_ON ATK 2 → 3 (1 ATK → +1 curse); identical in both sweeps, seeds 1–4 — pass |
| `DUO_REVIVER` | owner:WEAKENING_FIELD;owner:RIFT_HATCHERY | Fire: 2 friendly ✦✦ cards revived — WEAKENING_FIELD + RIFT_HATCHERY moved to top, `ownerRevivedCountRef 0 → 2` — pass |
| `FLURRY_REVIVER` | owner:TWIN_STRIKER | Fire: TWIN_STRIKER (highest attack-times) revived to top, `ownerRevivedCountRef 0 → 1` — pass |
| `GRAVE_ROBBER` | enemy:GRAVE_FIST | Fire: enemy GRAVE_FIST revived, GRAVE_ROBBER ATK 0 → 4 and attacks for 4 (Enemy HP 30 → 26); `enemyRevivedCountRef 0 → 1` — pass |
| `MASS_REVIVER` | owner:TWIN_STRIKER;owner:WAR_TRAINER;owner:HEXER | Fire: 3 friendly ✦ cards revived (TWIN_STRIKER, WAR_TRAINER, HEXER), `ownerRevivedCountRef 0 → 3` — pass |
| `NECROMANCER` | owner:TWIN_STRIKER | Fire: TWIN_STRIKER revived to top, `ownerRevivedCountRef 0 → 1` — pass. Awaken ordering: see below |
| `REANIMATOR` | owner:REVIVE_SUMMONER | REVIVE_SUMMONER trigger revives REANIMATOR → REANIMATOR ATK 0 → 1 (= 1 revive this round); Fire: Enemy HP 30 → 29 — pass |
| `SPIRIT_CALLER` | owner:RIFT_HATCHERY | Fire: friendly phenomenon RIFT_HATCHERY revived to top, `ownerRevivedCountRef 0 → 1` — pass |
| `UNFINISHED_ROBOT_4.0` | owner:WAR_TRAINER | WAR_TRAINER: ATK 0 → 1; Fire: Enemy HP 30 → 29 (attack 1) then ATK 1 → 2 (double); seeds 1–3 identical — pass |
| `DEATHBED_GRANT` | owner:TWIN_STRIKER;owner:SACRIFICE_WEAKEST | SACRIFICE_WEAKEST trigger buries TWIN_STRIKER and boosts it 1 → 2 (post Option-B fix); DEATHBED_GRANT → buried TWIN attacks for 2: Enemy HP 30 → 28 — pass |
| `RIFT_GUIDE_4.0` | enemy:WEAKENING_FIELD;enemy:CURSE_GARDENER;owner:SWARM_QUEEN | SWARM_QUEEN triggered (2 RIFT, 2 dmg); Fire: 1 RIFT exiled + WEAKENING_FIELD & CURSE_GARDENER buried (2 enemy phenomena, `enemyCardsBuriedCountRef 0 → 2`) — pass (post-cost half now verified) |
| `RIFT_REVIVER` | owner:RIFT_HATCHERY;owner:WEAKENING_FIELD | RIFT_HATCHERY trigger spawns 3 RIFT; Fire: 1 RIFT exiled + WEAKENING_FIELD & RIFT_HATCHERY revived (2 friendly phenomena, `ownerRevivedCountRef 0 → 2`) — pass (post-cost half now verified) |

**NECROMANCER awaken ordering (not a bug).** `sweep_conditioned2` NECROMANCER_awaken_s1/s2 (`owner:TWIN_STRIKER;owner:REVIVE_SUMMONER`): REVIVE_SUMMONER's trigger revives NECROMANCER (`ownerRevivedCountRef 0 → 1`) but no second revive is observed. `probe_necro8` dumped the closed effect recorders of that trigger: `#2 REVIVE_SUMMONER revive 1`, `#3 NECROMANCER awaken revive 1`, `#4 REVIVE_SUMMONER add 1 rift`. At #3 the grave was empty — #2 had just revived NECROMANCER, leaving `[START_CARD, TWIN_STRIKER, NECROMANCER]` with `START_CARD` at index 0 (grave side = index < 0) — and the RIFT only appears at #4. So the awaken had no target. When another friendly is already in the grave at that moment (probe_necro2 seed 3: `ownerRevivedCountRef 0 → 2`), or with a direct `RaiseEvent("onMeRevived")` after Place (probe_necro5: RIFT revived to the top, count 1 → 2), the awaken revive fires. Both NECROMANCER effects are correctly wired.

## 2. Findings

### 2.1 SACRIFICE_WEAKEST (蜕皮) — description vs implementation mismatch (fixed 2026-12-19, Option B)

- cardDesc: `埋葬 1 攻击力最低友方实体;强化 1 该卡` ("buff that card").
- Prefab `Assets/Prefabs/Cards/4.0/1_Uncommon/SACRIFICE_WEAKEST.prefab` (pre-fix): container "bury weakest" -> `BuryEffect.BuryCardWithMinAttack`; container "boost it" -> `AttackGiverEffect.GiveFriendlyCardWithMinAttack`. The two effects each selected their own "lowest ATK" target; nothing passed the buried card to the buff. Fixed: "boost it" now calls `AttackGiverEffect.GiveAttackToLastBuried` (§2.1.1).
- Observed (`sweep_rich`):
  - Trigger: buries HEXER (0 ATK, Deck[4] -> Deck[0]) and HEXER 0 -> 1 ATK. (Only one minimum, so this looked right.)
  - Place, then Fire `onMeRevealed`: buries **TWIN_STRIKER** (Deck[3] -> Deck[0]) but buffs **QUAD_STRIKER** (Deck[5]) 1 -> 2 ATK. Both have 1 ATK, tie broken randomly.
- Verdict (pre-fix): implementation = "buff 1 lowest-ATK friendly creature" (random tie-break), not "buff the buried card". Either fix the wording, or make the buff target the card just buried (would need the two effects bound together). Both options are detailed in §2.1.1; **Option B was chosen and applied 2026-12-19**.

#### 2.1.1 Fix (Option B applied and verified 2026-12-19)

**Status: applied after user approval ("按方案b改").**
- `Assets/Scripts/Effects/StatusEffect/AttackGiverEffect.cs`: added `public virtual void GiveAttackToLastBuried(int amount)` next to `GiveAttackToLastGainedAttack`; it reads `CombatManager.lastCardBuried` and guards amount, null, `IsCreature`, same-side `myStatusRef`, `ShouldSkipEffectProcessing`, then calls the existing `GiveAttackToXFriendlyWithTarget(amount, target)`.
- `Assets/Scripts/Effects/BuryEffect.cs`: `BuryCardWithAttackViaSelector` now sets `combatManager.lastCardBuried = null` before selecting, so an empty bury pool cannot leave the previous bury target for the boost that follows.
- `Assets/Prefabs/Cards/4.0/1_Uncommon/SACRIFICE_WEAKEST.prefab`: "boost it" container `effectEvent` -> `m_MethodName: GiveFriendlyCardWithMinAttack` replaced by `GiveAttackToLastBuried` (`m_Mode: 3`, `m_IntArgument: 1` unchanged). `cardDesc` unchanged; no Notion/server sync needed.
- Card Bench re-probe (`probe_sacrifice_fix.cs` / `probe_sacrifice_fix_out.txt`, after recompile; editor assembly newer than sources):
  - rich tie board: Trigger buries HEXER and HEXER 0 -> 1; Fire `onMeRevealed` buries **QUAD_STRIKER** (Deck[5] -> Deck[0]) and **QUAD_STRIKER ATK 1 -> 2** — the same card. Pre-fix (`sweep_rich.json`): TWIN_STRIKER buried (Deck[3] -> Deck[0]) while QUAD_STRIKER at Deck[5] got 1 -> 2.
  - tie minimal (`owner:TWIN_STRIKER;owner:QUAD_STRIKER`): Trigger buries+buffs QUAD_STRIKER (1 -> 2); Fire buries+buffs TWIN_STRIKER (1 -> 2).
  - stale guard (`owner:HEXER` only): Trigger buries HEXER (0 -> 1 ATK); after Place, Fire `onMeRevealed` finds no friendly creature above START_CARD -> HEXER stays at 1 ATK (no stale re-boost).
  - no friendly creature (`enemy:GRAVE_FIST;enemy:HEXER`): neither Trigger nor Fire changes any ATK.
- EditMode tests added to `Assets/Scripts/Editor/Tests/CardBenchToolTests.cs`: `SacrificeWeakest_Tie_BuriesAndBuffsTheSameCard`, `SacrificeWeakest_NoBuryTarget_DoesNotBoostAStaleBuriedCard`, `SacrificeWeakest_NoFriendlyCreature_LeavesEnemyAttackUntouched`, `SacrificeWeakest_BoostContainer_IsWiredToGiveAttackToLastBuried`.
- Test run (after `EditorSceneManager.SaveOpenScenes()`): `CardBenchToolTests` + `BuryStageSelectorTests` + `CardPrefabSmokeTests` -> **36/36 passed**, 0 failed/skipped, 0.76 s; all 4 new tests report `state: Passed` (job `f3d51c187bf9457d934be002116d9aa4`).

#### 2.1.1 Option history (design record — Option B applied above)

Root cause in one line: two independent `onMeRevealed` listeners — "bury weakest" (`BuryEffect.BuryCardWithMinAttack`) then "boost it" (`AttackGiverEffect.GiveFriendlyCardWithMinAttack`) — each pick their own minimum-ATK friendly creature. After the bury, the buried card is still a valid minimum-ATK candidate in `combinedDeckZone` (now at `Deck[0]`), so when the minimum is unique the boost happens to land on it; when several creatures tie at the minimum, `FindCardWithMinAttack` picks one at random and can buff another card (observed: buried TWIN_STRIKER, buffed QUAD_STRIKER).

Ordering fact for any fix: `onMeRevealed` is raised at `CombatManager.cs:1121` via `GameEventStorage.me.onMeRevealed.RaiseSpecific(revealZone)`, and `GameEvent.ExecuteRaiseSpecific` walks `GetComponentsInChildren<GameEventListener>()` in component order (not reversed like the global `Raise`). In `SACRIFICE_WEAKEST.prefab` the "bury weakest" listener therefore runs before "boost it" today. A fix should not silently depend on this; at minimum cover it with a test.

**Option A — wording only (zero code, cheapest).**
- Change the prefab `cardDesc` to match current behaviour, e.g. `埋葬 <b>1</b> 攻击力最低友方实体;强化 <b>1</b> 攻击力最低友方实体`; mirror the same text in the Notion "4.0 card database" row and the server card catalog, then run `tools/check_consistency.bat`.
- Pros: no runtime risk, no code. Cons: drops the "该卡" (same card) design intent; tie behaviour stays random (may buff a different minimum-ATK creature).

**Option B — buff the buried card (recommended: keeps "该卡" semantics).**
1. `Assets/Scripts/Effects/StatusEffect/AttackGiverEffect.cs`: add `public virtual void GiveAttackToLastBuried(int amount)` modelled on the existing `GiveAttackToLastGainedAttack(int)` (lines 259-269): read `combatManager.lastCardBuried` (set by `BuryEffect.BuryChosenCards` at `BuryEffect.cs:435`, before `onMeBuried` is raised); guard null, same side (`myStatusRef == myCardScript.myStatusRef`), `IsCreature`, `!CombatManager.ShouldSkipEffectProcessing(target)`; then call the existing private `GiveAttackToXFriendlyWithTarget(amount, target)` (lines 271-277: `ApplyAttackCore` + `CaptureBatchStatusEffectAnimation`).
2. `Assets/Prefabs/Cards/4.0/1_Uncommon/SACRIFICE_WEAKEST.prefab`, container "boost it": change the `effectEvent` persistent call's `m_MethodName: GiveFriendlyCardWithMinAttack` → `GiveAttackToLastBuried` (keep `m_Mode: 3`, `m_IntArgument: 1`, same target component).
3. Stale-target guard (important): `BuryEffect.BuryCardWithAttackViaSelector` returns at line 240 (`if (pool.Count <= 0) return;`) without clearing `combatManager.lastCardBuried`. With B1 as-is, a trigger with no valid friendly target would boost whichever card was buried before. Clear `combatManager.lastCardBuried = null` at the start of `BuryCardWithAttackViaSelector` (or expose a fresh-bury signal) so the giver sees null when this bury found nothing. (`lastCardBuried` is also read by `BuriedCreatureAttackEffect` and by `EffectChainManager`'s loop-guard context at `EffectChainManager.cs:220`; resetting at the start of a new bury is consistent with its "last bury" meaning.)
4. Alternative to 1-3 if order-independence is wanted: put both calls in one container's `effectEvent` (bury then boost, same `UnityEvent` order) — but that changes recorder/chain bookkeeping more and is a bigger diff; the two-listener route is closer to the current prefab.

Verification executed for Option B (2026-12-19 results in the Applied block above):
- CardBench repro: rich supports (`owner:TWIN_STRIKER;owner:GRAVE_FIST;owner:QUAD_STRIKER;owner:HEXER;...`), `RevealNext` → `TriggerRevealed` → `PlaceRevealedAtBottom` → `RaiseEvent("onMeRevealed")`: post-fix seed 1 buries QUAD_STRIKER (pre-fix buried TWIN_STRIKER) and QUAD_STRIKER is the only card whose ATK rises (1 → 2). Negative cases: board with no friendly creature → no boost; re-fire after a previous valid bury with an empty pool → no stale boost.
- EditMode: `CardPrefabSmokeTests` (listener->container mapping + reveal smoke) + `BuryStageSelectorTests` + 4 new `CardBenchToolTests` asserting "the card buried by `BuryCardWithMinAttack` is the card that gains the ATK", the stale-guard, the no-friendly no-op and the prefab wiring — 36/36 passed.
- No description/Notion/server sync needed for Option B (`cardDesc` stays).

### 2.2 ZOMBIE (行尸走肉) — orphan CostNEffectContainer (fixed 2026-12-19)

- Pre-fix state: `Assets/Prefabs/Cards/4.0/_Default cards/ZOMBIE.prefab` — the only `GameEventListener` (OnMeRevealed) targets container `deal dmg (1)` -> `AttackEffect.Attack`. A second container `deal dmg` (`&4179972463911361779`, `HPAlterEffect.DecreaseTheirHp`) was fully wired to effect/event SOs but referenced by nobody (its GameObject `&8781300649866145474` was still listed in the root Transform's `m_Children`).
- Static scan (pre-fix): 114 prefabs, 159 `CostNEffectContainer` components -> exactly 1 has no external reference: this one.
- Observed damage is 2 = ATK 2 on trigger and again on `onMeRevealed`, matching cardDesc `攻击`; the orphan never fired. Cleanup only.
- Fix applied 2026-12-19 (`.agent_workspace/cardbench/fix_zombie_prefab.py`; backup `ZOMBIE.prefab.before_fix.bak`): removed the root `m_Children` entry and deleted the whole orphan subtree (GameObject `8781300649866145474`, Transform `6333161058695268252`, CostNEffectContainer `4179972463911361779`, HPAlterEffect `8264663134364086328`). 8701 -> 5909 bytes, 284 -> 195 lines, LF line endings preserved (Unity-generated file).
- Verification: prefab audit via `verify_zombie_fix.cs` -> children = 1 (`deal dmg (1)`), containers = 1, listeners = 1 (OnMeRevealed -> `deal dmg (1)`), HPAlterEffect = 1, pool scan 114 cards / 158 containers / **0 orphans**. Card Bench smoke: Reveal -> Trigger enemy HP 30 -> 28, Fire onMeRevealed 28 -> 26, no errors. Unity console cleared and empty after the probe. EditMode `CardPrefabSmokeTests` 6/6 passed (after `EditorSceneManager.SaveOpenScenes()`).
- Note: the 159 / 1-orphan counts elsewhere in this report describe the pre-fix baseline (date of sweep); after the fix the pool has 158 containers and 0 orphans.

### 2.3 Card Bench blind spot A — ValueTracker IntSO identity (8 cards) — fixed 2026-12-19

`HeadlessCombatRig.BuildValueTrackerManager` builds `ValueTrackerManager.me` from fresh `ScriptableObject.CreateInstance<IntSO>()` counters (`HeadlessCombatRig.cs:223-256`; 0 of 34 VTM IntSO fields are persistent assets). Prefab-wired `IntSO` references still point at the persisted assets under `Assets/SORefs/CombatRefs/TRACKING VALUES/...`, which are not the same object. Two families break:

| Family | Cards | Why |
|---|---|---|
| `afterShuffle` -> `ValueSetterEffect` writes the flag | `RELIC_BLOOD_PACT`, `RELIC_GRAVE_CURSE`, `RELIC_GRAVE_LORD`, `RELIC_RIFT_OVERRIDE` | setter writes the persistent asset; the code reads `ValueTrackerManager.me.<flag>` (fresh 0) |
| Effect reads a prefab-serialized `IntSO` (`*_BasedOnIntSO`) | `CURSE_THIRST_SHAMAN_4.0`, `DETERIORATION_4.0`, `RELIC_TALLY`, `RIFT_REAPER` | reader reads the persistent asset, which Card Bench never updates (even `SetIntCounter` updates only the rig instance) |

Evidence:
- `probe_so_identity`: after exiling 2 RIFT tokens, the rig's `friendlyExiledByOwnerThisRoundRef` = 2, while the prefab's `ownerIntSO` value = 0 and `ReferenceEquals(rigField, prefabField)` is false. Effect: RIFT_REAPER exiles the RIFT tokens and increments `friendlyExiledByOwnerThisRoundRef` to 2, but no friendly creature receives +1 ATK.
- `probe_bloodpact`: after `afterShuffle`, `ValueTrackerManager.me.bloodPactOwnerThisRoundRef` = 0 while `BloodPactOwnerThisRoundRef.asset` = 1 (setter wrote the asset). `probe_bloodpact2`: after `SetIntCounter("bloodPactOwnerThisRoundRef", 1)` a TWIN_STRIKER attack deals 0 damage and creates JU_ON ATK 2 — so the blood-pact logic itself works; only arming is unreachable in the bench.
- Production note: `Assets/Scenes/GameScene.unity:5662` serializes `bloodPactOwnerThisRoundRef: {fileID: 11400000, guid: 1bf2a5006e6eb3249970b822865241ef}` — the same asset guid the prefab's `ValueSetterEffect.targetIntSO` points to. So production binds both ends to the same object; this looks like a bench/headless-only gap. The existing smoke test already patches these refs (`CardPrefabSmokeTests.cs:222-297`); Card Bench has no equivalent.
- Consequence for this report: these 8 cards are **unverified**, not failed. Fixing `HeadlessCombatRig` to reuse the VTM serialized IntSO assets (or redirect prefab IntSO refs to the rig instances) would unblock them — done 2026-12-19, see §2.3.1.



#### 2.3.1 Fix (applied & verified 2026-12-19)

- `Assets/Scripts/Editor/Headless/HeadlessCardBridge.cs` carries the fix, so both `HeadlessCombatRig` and the legacy `HeadlessCombatTestFixture` path are covered: `BridgeCard` now calls `RebindTrackingReferences(card)`.
  - `TrackingAssetFields()` parses the `ValueTrackerManager` component block (`m_Script` guid `38cabddb164646d4ba57306b2b52ec22`) in `Assets/Scenes/GameScene.unity`, maps each serialized `IntSO` field to its asset, and resolves the asset to a field on the live `ValueTrackerManager`. 34 fields are mapped (the YAML uses two-space indent).
  - `RebindTrackingReferences(card)` builds an asset -> rig-instance map from `ValueTrackerManager.me` and walks every `Component` on the card's subtree with `SerializedObject` + `NextVisible(true)`; an object reference equal to a mapped asset is re-pointed to the rig instance (`ApplyModifiedPropertiesWithoutUndo`). Only persistent-asset references are redirected; references already pointing at a rig instance are left as they are.
  - `MapRealEventToFixtureEvent` first returns a fixture event unchanged when `IsFixtureEvent(real, storage)` (reference-equals any `GameEventStorage.GameEvent` field). This is the second half of the blind-spot fix (see §2.4.1) and the reason a clone now registers on the fixture event.
- Post-fix re-probe (`probe_fix_ab.cs`, `probe_fix_ab2.cs`, `probe_fix_ab3.cs`; production triggers and card walk, no `SetIntCounter`):

| Card | Probe scenario (post-fix) | Observed |
|---|---|---|
| `RIFT_REAPER` | owner:SWARM_QUEEN; reveal/trigger/place main, then reveal SWARM_QUEEN, trigger (2 RIFT), place; Fire `onMeRevealed` | Both RIFT exiled (`friendlyExiledByOwnerThisRoundRef 0 -> 2`); SWARM_QUEEN ATK **2 -> 4** |
| `DETERIORATION_4.0` | default board; trigger creates JU_ON ATK 2; Fire `onMeRevealed` x3 | JU_ON ATK **2 -> 5 -> 9 -> 14** (base +2, then floor(ATK/3) per fire: 4->5, 7->9, 11->14) |
| `CURSE_THIRST_SHAMAN_4.0` | owner:HEXER; HEXER trigger creates JU_ON ATK 2; Fire `onMeRevealed` | HEXER ATK **0 -> 2** (`enemyCursePowerCount 0 -> 2`) |
| `RELIC_BLOOD_PACT` | owner:TWIN_STRIKER; `afterShuffle` arms; reveal TWIN, trigger | `bloodPactOwnerThisRoundRef 0 -> 1`; Enemy HP stays 30/30; JU_ON (Enemy) created **ATK 2** |
| `RELIC_GRAVE_CURSE` | owner:TWIN_STRIKER;owner:DETERIORATION_4.0; `afterShuffle`; reveal+place DETER, then TWIN | `curseAttackOverrideOwnerThisRoundRef 0 -> 1`; JU_ON ATK **1 -> 2 -> 3** (override = grave count, grows on each placement) |
| `RELIC_GRAVE_LORD` | owner:TWIN_STRIKER; `afterShuffle`; reveal+place TWIN | `graveCreatureAuraOwnerThisRoundRef 0 -> 1`; TWIN ATK **1 -> 2** |
| `RELIC_RIFT_OVERRIDE` | owner:SWARM_QUEEN;owner:HEXER; `afterShuffle`; HEXER trigger (JU_ON); SWARM_QUEEN trigger (2 RIFT); `onMeRevealed.RaiseSpecific(RIFT)` | `riftOverrideOwnerThisRoundRef 0 -> 1`; RIFT self-exiles; **enemy** curse revived (`enemyRevivedCountRef 0 -> 1`, JU_ON at deck end) instead of a friendly card |
| `RELIC_TALLY` | owner:HEXER;owner:SACRIFICE_WEAKEST; SAC_W trigger buries HEXER (`creaturesBuriedByOwnerThisRoundRef 0 -> 1`); Fire `beforeStartCardReveal` | **+ JU_ON (Enemy) ATK 1** (one enhancement per buried friendly creature) |

- Regression tests added to `Assets/Scripts/Editor/Tests/CardBenchToolTests.cs` (4): `RiftReaper_BoostHalf_ReadsTheSessionExileCounter`, `Deterioration_CurseCoefficient_ReadsTheSessionCounter`, `BloodPact_Arming_ReachesTheSessionSideCounter`, `SlimeClone_ListenersAreRebridged_ByInstanceIdentity` (§2.4.1). Rerun after recompile: `CardBenchToolTests` (17) + `CardPrefabSmokeTests` (6) + `HeadlessCombatRigParityTests` (5) + `HeadlessCombatTestFixtureParityTests` (6) + `PassiveCardTests` (10) + `ValueTrackerEffectTests` (3) + `RoundEndAndBurialCountersTests` (10) = **57/57 passed**, 0 failed/skipped (1.27 s; XML `TestResults_CardBenchBlindspot_2026-12-19.xml`).
- Production is unaffected by the gap or the fix: `GameScene.unity` binds both ends to the same assets (§2.3 evidence), and the change lives in Editor-only headless code.

### 2.4 Card Bench blind spot B — SLIME_4.0 clone listeners are inert — fixed 2026-12-19

- Fire `onMeBuried` on SLIME_4.0: a copy is created (`+ SLIME_4.0 (Owner) at Deck[0]`) and 2 errors are logged: `[HeadlessCardBridge] Unmapped GameEvent asset ''; the listener stays inert instead of being mis-fired as onMeRevealed. Add the mapping to HeadlessCardBridge.`
- Cause: cloning goes through `CardFactory.CreateLogicalCard` -> `Instantiate(prefab)` on the live (bridged) card. The clone's `GameEventListener.@event` is the empty-named fixture `GameEvent` instance; `HeadlessCardBridge.MapRealEventToFixtureEvent` returns null for it, so the clone's listener is never registered.
- In production the clone copies the real event assets, so this is a bench gap. Observed: clone creation works; its own deathrattle is not exercised. (Fixed 2026-12-19 — §2.4.1.)

#### 2.4.1 Fix (applied & verified 2026-12-19)

- `HeadlessCardBridge.MapRealEventToFixtureEvent` now returns a fixture event unchanged when `IsFixtureEvent(real, storage)` detects it by reference equality (it used to return null for the empty-named fixture SO). `BridgeCard` then sets the listener's `@event` and calls `target.RegisterListener(listener)`.
- `probe_clone_diag` / `probe_fix_ab`: after Fire `onMeBuried` on SLIME_4.0 a clone appears at `Deck[0]` and `onMeBuried` listener count goes 1 -> 2; `GameEventStorage.me.onMeBuried.RaiseSpecific(clone)` makes the clone spawn another SLIME (deck 3 -> 4); a following `bench.RaiseEvent("onMeBuried")` on the main adds one more (deck 4 -> 5). No unmapped-event error.
- `CardBenchToolTests.SlimeClone_ListenersAreRebridged_ByInstanceIdentity` asserts the listener count (2) and the clone-triggered spawn (3 -> 4 after the second fire, no problems). It also documents that `CardBenchSession.RaiseEvent` targets only the main card (Self route = `ev.RaiseSpecific(_main)`), so a clone's own events must be raised with `GameEventStorage.me.<event>.RaiseSpecific(cloneObject)`.
- Before this fix the listener was never registered (bridge returned null -> `continue`), so SLIME's 2 "Unmapped GameEvent asset ''" errors are gone; the console has no error/warning from the test run.

### 2.5 Bench artifacts that are NOT bugs

- **EXILE_BERSERKER**: `AttackTimesGiverEffect.GiveSelfAttackTimes_PerExiledCount` guards with `exiledCounter.value % cardsPerBonus != 0`. Firing `onFriendlyCardExiled` while the counter is still 0 passes the guard (`0 % 3 == 0`) and grants +1 attack times (1 -> 2, again 2 -> 3). In production `ExileEffect` increments `friendlyExiledByOwnerThisRoundRef` *before* raising the event (ExileEffect.cs:185-209), so the first real event sees 1. Probe: counter 1 -> no change, 2 -> no change, 3 -> +1, 4 -> no change. Logic is correct; a bare `Fire` at counter 0 is a false positive. Use `SetIntCounter` to test thresholds (this card's counter is read via `ValueTrackerManager.me`, so `SetIntCounter` works).
- **Place puts the main below START_CARD.** After `PlaceRevealedAtBottom` the deck is `[main, START_CARD, ...supports]`, so the main itself is "in grave" (index < startCardIndex). `BuryNextXCards` from a source in the grave walks downward to the start-card boundary and finds nothing. This is why the "bury top N" half of FUNERAL_WILL / GRAVE_DREDGER / MILLBLADE and the "revive" half of several cards only work after another creature has been revealed and placed. The rich board mitigated this for many cards but not all.
- **`Fire` does not supply flow context.**
  - `onMeBuried` does not move the card, so a card whose "deathrattle" is only triggered by a real bury does nothing extra on a bare fire (e.g. FINAL_ESCORT needs `onMeBuried` then `beforeStartCardReveal`; LAST_RITES needs a friendly deathrattle card in the grave).
  - `onFriendlyCardGainedAttack` with no preceding attack gain leaves "last gained attack" unset -> WEAPON_SPIRIT_4.0 does nothing on a bare fire.
  - `onEnemyCurseCardRevealed` is raised by `HeadlessCombatRig.TriggerRevealedCard` only when the revealed card's cardTypeID is JU_ON; a bare `Fire` cannot supply the curse in the reveal zone. RELIC_CURSE_HASTE / RELIC_CURSE_REVIVAL needed a walk-to-JU_ON probe.
- **Counter rows lag / need a trigger.** e.g. RIFT_HATCHERY after `Place` shows `ownerCardCountInDeckRef = 0` until the next event updates it. Use HP/ATK/zone diffs, not counters, as evidence.
- **Event ordering.** `RaiseEvent` is only allowed for events the main prefab declares, and the sweep fires them in alphabetical order after `Place`. Arming passives (`afterShuffle`, `beforeRoundStart`, `beforeStartCardReveal`) therefore only affect subsequent actions. Probes re-ordered them where that mattered.

## 3. Verified only after targeted probes

| Card | Probe / scenario | Observed result |
|---|---|---|
| `FINAL_ESCORT` | onMeBuried, then beforeStartCardReveal, with TWIN_STRIKER already in the grave | TWIN revived Deck[0] -> Deck[2]; `ownerRevivedCountRef 0 -> 1`, `friendlyRevivedByOwnerThisRoundRef 0 -> 1` |
| `LAST_RITES` | onMeBuried with AVENGER_4.0 in the grave | AVENGER ATK 1 -> 2 (its deathrattle fired) |
| `GRAVE_PUPPETEER` | trigger with empty grave; then reveal+place AVENGER; Fire onMeRevealed after Place | Trigger: AVENGER buried (Deck[1] -> Deck[0]) and ATK 1 -> 2; Fire: Enemy HP 30 -> 26 (AVENGER 2 ATK x2). Both branches OK |
| `RELIC_CURSE_HASTE` | HEXER (owner) creates JU_ON; walk until JU_ON is the revealed card, Trigger | JU_ON attack segments 1 -> 2 |
| `RELIC_CURSE_REVIVAL` | TWIN_STRIKER in grave; walk to JU_ON reveal, Trigger | TWIN revived Deck[0] -> Deck[3], `ownerRevivedCountRef 0 -> 1`, `friendlyRevivedByOwnerThisRoundRef 0 -> 1` |
| `RELIC_DEATH_KNELL` | AVENGER_4.0 in grave; RELIC_CURSE_REVIVAL revives it at JU_ON reveal | AVENGER revived Deck[0] -> Deck[4] and ATK 1 -> 2 (deathrattle re-triggered) |
| `WEAPON_SPIRIT_4.0` | WAR_TRAINER main + owner:WEAPON_SPIRIT_4.0 + owner:TWIN_STRIKER | TWIN ATK 1 -> 3; control WAR_TRAINER + TWIN only = 1 -> 2. +1 extra from WEAPON_SPIRIT |
| `RELIC_BLOOD_PACT` | (post-fix) owner:TWIN_STRIKER; Fire afterShuffle -> reveal+trigger TWIN | `bloodPactOwnerThisRoundRef 0 -> 1`; Enemy HP stays 30/30; JU_ON (Enemy) ATK 2 created. Arming + conversion both work now (§2.3.1) |
| `EXILE_BERSERKER` | SetIntCounter("friendlyExiledByOwnerThisRoundRef", 1/2/3/4) then Fire onFriendlyCardExiled | 1 -> no, 2 -> no, 3 -> attack segments +1, 4 -> no. Threshold OK |
| `RIFT_GUIDE_4.0` | owner:SWARM_QUEEN; reveal SWARM_QUEEN, trigger (creates 2 RIFT, 2 dmg), Fire onMeRevealed on main | Cost passes; 1 RIFT exiled (`friendlyExiledByOwnerThisRoundRef 0 -> 1`); BuryTheirCards 2 had no enemy phenomena target in this board |
| `RIFT_REVIVER` | same support sequence | Cost passes; 1 RIFT exiled; revive 2 friendly phenomena had no eligible target in this board |
| `RIFT_REAPER` | (post-fix) owner:SWARM_QUEEN; reveal/trigger/place SWARM_QUEEN; Fire onMeRevealed on main | Exiles both RIFT tokens (2 -> Detached), `friendlyExiledByOwnerThisRoundRef 0 -> 2`; SWARM_QUEEN ATK 2 -> 4 (§2.3.1) |
| `RELIC_GRAVE_CURSE`, `RELIC_GRAVE_LORD`, `RELIC_RIFT_OVERRIDE`, `RELIC_TALLY`, `CURSE_THIRST_SHAMAN_4.0`, `DETERIORATION_4.0` | (post-fix) `probe_fix_ab*` — evidence table in §2.3.1 | All 6 now read the live session counters and match their descriptions |
| `SLIME_4.0` clone | (post-fix) `probe_clone_diag` — `RaiseSpecific(clone)` after Fire onMeBuried | Clone listener fires and spawns another SLIME; listener count 1 -> 2 (§2.4.1) |

Conditioned sweep (P1-C, §1.4) verified the 13 conditional cards the table sweeps could not feed (`CURSE_EATER`, `CURSE_REVIVER`, `CURSE_SUMMONER`, `HEXBLADE`, `DUO_REVIVER`, `FLURRY_REVIVER`, `GRAVE_ROBBER`, `MASS_REVIVER`, `NECROMANCER`, `REANIMATOR`, `SPIRIT_CALLER`, `UNFINISHED_ROBOT_4.0`, `DEATHBED_GRANT`) and the post-cost halves of `RIFT_GUIDE_4.0` / `RIFT_REVIVER`.

## 4. Not verified (do not read as "passed")

1. **Shop-domain, no combat listener (21):** `UTILITY_*` x18 have zero `GameEventListener` (never launched); `SYSTEM_INCREASE_DECK_SIZE_LITE`, `SYSTEM_INCREASE_HP_MAX`, `SYSTEM_INCREASE_UPGRADE_CAP` only listen to `onMeBought`, which was fired but changes no combat state. Their behaviour belongs to the shop/save layer.
2. ~~**Blocked by the IntSO identity gap (8):** `RELIC_BLOOD_PACT`, `RELIC_GRAVE_CURSE`, `RELIC_GRAVE_LORD`, `RELIC_RIFT_OVERRIDE` (arming), `CURSE_THIRST_SHAMAN_4.0`, `DETERIORATION_4.0` (conditional part only; base +2 curse worked), `RELIC_TALLY`, `RIFT_REAPER` (+ATK half only).~~ **Resolved 2026-12-19** — the bench gap is fixed and all 8 cards re-probed (§2.3.1).
3. ~~**Conditional state not constructed (sweep only observed no substantive change; 13):**~~ **Resolved 2026-12-19 by the conditioned sweep (§1.4) — all 13 behave as described.** The table below is kept as the record of why P1-C was needed (sweep-only state before the preconditions were built):

| Card | Why nothing was observed |
|---|---|
| `CURSE_EATER` | "ATK = enemy curse ATK" -> 0; no enemy curse existed at trigger time |
| `CURSE_REVIVER` | "revive 1 enemy curse" — none in the grave |
| `CURSE_SUMMONER` | "revive 1 enemy curse" — none in the grave |
| `HEXBLADE` | 0 ATK -> 0 damage and 0 curse enhancement |
| `DUO_REVIVER` | revive 2 friendly "✦✦" cards — no eligible grave target |
| `FLURRY_REVIVER` | revive highest-attack-times friendly creature — no eligible grave target |
| `GRAVE_ROBBER` | revive highest-ATK enemy — enemy grave empty at that moment |
| `MASS_REVIVER` | revive 3 friendly "✦" cards — no eligible grave target |
| `NECROMANCER` | revive 1 friendly — after Place, grave contains only the main and self is excluded |
| `REANIMATOR` | ATK = revives this round = 0 |
| `SPIRIT_CALLER` | revive friendly phenomenon — no eligible target |
| `UNFINISHED_ROBOT_4.0` | ATK doubled: ATK 0 stays 0 |
| `DEATHBED_GRANT` | Fire onFriendlyCardBuried had no buried-friendly target in the sweep's state |
| `RIFT_GUIDE_4.0` / `RIFT_REVIVER` | cost gate verified; post-cost effect had no eligible phenomenon target (see §3) |

4. ~~**Partially verified (after the post-fix re-probes)**~~ **Resolved 2026-12-19:** `SLIME_4.0` clone deathrattle bridged and verified (§2.4.1); `DETERIORATION_4.0` fully re-probed post-fix (`JU_ON ATK 2 -> 5 -> 9 -> 14`, §2.3.1); `RIFT_GUIDE_4.0` / `RIFT_REVIVER` post-cost effects verified with eligible phenomenon targets in the conditioned sweep (§1.4).

## 5. Reproduction

Unity 6000.3.9f1 Editor open with GameScene; MCP for Unity on `127.0.0.1:8080`; helper `python .agent_workspace/cardbench/run_exec_file.py <probe.cs> <out.txt>` (calls `execute_code` and writes the returned text).

| Artifact | Contents |
|---|---|
| `sweep_default.json` | Sweep A raw result (96 cards, 119 fires, snapshot diffs, logs) |
| `sweep_rich.json` | Sweep B raw result (12 supports) |
| `report_data.json` | Per-card derived summary |
| `appendix_table.md` | Appendix table below |
| `sweep_default.cs`, `sweep_rich.cs` | Sweep driver sources (run through `execute_code`) |
| `probe_*.cs` / `probe_*_out.txt` | Targeted probe sources and outputs |
| `probe_fix_ab.cs`, `probe_fix_ab2.cs`, `probe_fix_ab3.cs`, `probe_rebind_check.cs`, `probe_clone_diag.cs` | Post-fix blind-spot verification probes (§2.3.1, §2.4.1) |
| `TestResults_CardBenchBlindspot_2026-12-19.xml` | NUnit result of the 57/57 EditMode rerun |
| `sweep_conditioned*.cs`, `sweep_conditioned*_out.txt` / `_compact.txt` / `_full.txt`, `sweep_conditioned2*`; digest `digest_conditioned.txt` | Conditioned sweep (P1-C): 20 + 6 scenario runs, per-action snapshot diffs (§1.4) |
| `probe_necro2.cs` … `probe_necro8.cs` (+ `_out.txt`) | NECROMANCER awaken ordering diagnosis (effect dump, chain recorder order, TestManager logging checks) |
| `catalog_tags.tsv`, `catalog_detail.txt`, `cards_brief.txt` | Catalog dump: tags, desc, listeners, effects |

Recommended follow-up:
1. ~~Decide SACRIFICE_WEAKEST (§2.1.1): Option A = wording only ("buff 1 lowest-ATK friendly creature"); Option B = wire the buff to the card just buried (new `AttackGiverEffect.GiveAttackToLastBuried`, recommended).~~ Done 2026-12-19 — Option B applied and verified (§2.1.1).
2. ~~Delete ZOMBIE's orphan `CostNEffectContainer` ("deal dmg").~~ Done 2026-12-19 — see §2.2.
3. Card Bench: ~~(a) make `HeadlessCombatRig`'s VTM counters reuse the serialized IntSO assets (or redirect prefab refs) — unblocks 8 cards; (b) re-bridge cloned cards' listeners in `HeadlessCardBridge.BridgeCard` — unblocks SLIME's clone;~~ Done 2026-12-19 — `HeadlessCardBridge.RebindTrackingReferences` (§2.3.1) and `IsFixtureEvent` + re-registration (§2.4.1). Remaining: (c) add a "walk/reveal to a card" helper and a real-bury primitive for grave-dependent checks; (d) document that `Fire` is not a substitute for ExileEffect/Bury flow context (see §2.5).
4. ~~After the bench fix, re-run the 8 IntSO cards + the 13 conditional cards listed in section 4.~~ Done 2026-12-19: all 8 IntSO cards + the SLIME clone were re-probed and verified (§2.3.1, §2.4.1); the 13 conditional cards and the post-cost halves of `RIFT_GUIDE_4.0` / `RIFT_REVIVER` were covered by the conditioned sweep (§1.4).

## Appendix — per-card results (Sweep B, 12 supports)

`触发` / `事件` columns only count substantive diff rows (counters and recorder counts removed). `—` = no substantive change. Full diffs are in `sweep_rich.json`.

| 卡牌 ID | 中文名 | 触发(Trigger revealed) 实质变化 | 事件(Fire) 有实质变化 | 无实质变化的事件 | 备注 |
|---|---|---|---|---|---|
| `AVENGER_4.0` | 厉鬼 | Enemy HP: 30 -> 28 | onMeBuried, onMeRevealed | — |  |
| `AWAKENED_REAPER` | 洗衣机众 | Enemy HP: 30 -> 28 | onMeRevealed, onMeRevived | — |  |
| `BATTLE_HORN` | 升华 | TWIN_STRIKER (Owner) at Deck[1] attack segments: 2 -> 3 / GRAVE_FIST (Owner) at Deck[2] attack segments: 1 -> 2 / QUAD_STRIKER (Owner) at Deck[3] atta | onMeRevealed | — |  |
| `BEAST_REVIVER` | 安全检测员 | Enemy HP: 30 -> 29 | onMeRevealed | — |  |
| `BLACKSMITH_4.0` | 锦鲤人 | Enemy HP: 30 -> 28 / TWIN_STRIKER (Owner) at Deck[1] ATK: 1 -> 2 | onMeRevealed | — |  |
| `COMBO_GRANTER` | 多面头 | Enemy HP: 30 -> 29 / QUAD_STRIKER (Owner) at Deck[3] attack segments: 4 -> 5 | onMeRevealed | — |  |
| `COMBO_STARTER` | 人面甲虫 | Enemy HP: 30 -> 29 | onMeGainedAttack, onMeRevealed | — |  |
| `CURSE_EATER` | 人头人 | — | — | onMeRevealed | 条件扫 (§1.4)：HEXER 生成 JU_ON 后 ATK 0→2，Fire 造成 2 伤害 → 通过 |
| `CURSE_GARDENER` | 强行开启的门 | + JU_ON (Enemy) at Deck[13]: ATK 1 x1, Life 0 / enemyCursePowerCount: 0 -> 1 | onMeRevealed | — |  |
| `CURSE_REVIVER` | 门的邀请 | — | — | onMeRevealed | 条件扫 (§1.4)：JU_ON 复活至牌顶，enemyRevivedCount 0→1 → 通过 |
| `CURSE_SUMMONER` | 窒息 | — | — | onMeRevealed | 条件扫 (§1.4)：复活 TWIN_STRIKER（友方）+ JU_ON（敌方诅咒）→ 通过 |
| `CURSE_THIRST_BEAST_4.0` | 噬咒兽 | Enemy HP: 30 -> 28 | onEnemyCurseCardRevealed, onMeRevealed | — |  |
| `CURSE_THIRST_SHAMAN_4.0` | 落寞小丑 | — | — | onMeRevealed | IntSO 身份问题（GiveAttackToXFriendly_BasedOnIntSO）；修复后 probe 验证：HEXER 0→2（§2.3.1） |
| `DEATHBED_GRANT` | 挣扎 | — | — | onFriendlyCardBuried | 条件扫 (§1.4)：SACRIFICE_WEAKEST 埋葬 TWIN（强化至 2 攻）后，TWIN 依遗言攻击 2 → 通过 |
| `DEATHBED_PORTER` | 伞菇人 | Enemy HP: 30 -> 28 | onMeBuried, onMeRevealed | — |  |
| `DECIMATION` | 继承者 | Enemy HP: 30 -> 24 / RIFT_INSECT_4.0 (Owner) at Deck[0] position: Deck[6] -> Deck[0] / HEXER (Owner) at Deck[1] position: Deck[4] -> Deck[1] / QUAD_ST | onMeRevealed | — |  |
| `DETERIORATION_4.0` | 诅咒加深 | + JU_ON (Enemy) at Deck[0]: ATK 2 x1, Life 0 / START_CARD (Neutral) at Deck[1] position: Deck[0] -> Deck[1] / TWIN_STRIKER (Owner) at Deck[2] position | onMeRevealed | — | IntSO 身份问题（EnhanceCurseWithCoefficient_BasedOnIntSO）；修复后 probe 验证：JU_ON 2→5→9→14（§2.3.1） |
| `DOOM_HERALD` | 内心的黑暗 | + JU_ON (Enemy) at Deck[0]: ATK 3 x1, Life 0 / START_CARD (Neutral) at Deck[1] position: Deck[0] -> Deck[1] / TWIN_STRIKER (Owner) at Deck[2] position | onMeRevealed | — |  |
| `DUO_REVIVER` | 高等复活 | — | — | onMeRevealed | 条件扫 (§1.4)：复活 2 张友方✦✦（WEAKENING_FIELD、RIFT_HATCHERY）→ 通过 |
| `ELITE_REVIVER` | 带角面具 | Enemy HP: 30 -> 29 | onMeRevealed | — |  |
| `EULOGIST` | 转角的邀请 | Enemy HP: 30 -> 28 | onMeRevealed | — |  |
| `EXILE_BERSERKER` | 火人 | Enemy HP: 30 -> 29 | onFriendlyCardExiled, onMeRevealed | — | sweep 首次 Fire 时计数器=0，0%3==0 误触发 +1 攻击次数；用 SetIntCounter 验证阈值通过 → 见 §2.5 |
| `FINAL_ESCORT` | 蘑菇人 | Enemy HP: 30 -> 29 | onMeRevealed | beforeStartCardReveal, onMeBuried | 需先 Fire onMeBuried 再 beforeStartCardReveal 才复活 → probe 验证通过 |
| `FLURRY_REVIVER` | 狂乱复活 | — | — | onMeRevealed | 条件扫 (§1.4)：复活 TWIN_STRIKER（攻击次数最多）→ 通过 |
| `FUNERAL_WILL` | 散发香气的电梯 | CURSE_GARDENER (Enemy) at Deck[0] position: Deck[11] -> Deck[0] / HEXER (Enemy) at Deck[1] position: Deck[12] -> Deck[1] / START_CARD (Neutral) at Dec | — | onMeBuried, onMeRevealed | Place 后主卡在墓地最底，BuryNextXCards 无目标（需先有支援卡）；本质=埋葬顶 2 |
| `GRAVE_DREDGER` | 苍蝇人 | Enemy HP: 30 -> 28 / WEAKENING_FIELD (Enemy) at Deck[0] position: Deck[10] -> Deck[0] / CURSE_GARDENER (Enemy) at Deck[1] position: Deck[11] -> Deck[1 | onMeRevealed | — |  |
| `GRAVE_FIST` | 吊饰 | Enemy HP: 30 -> 26 / RIFT_INSECT_4.0 (Owner) at Deck[0] position: Deck[6] -> Deck[0] / START_CARD (Neutral) at Deck[1] position: Deck[0] -> Deck[1] /  | onMeRevealed | — |  |
| `GRAVE_GIANT` | 招魂者 | — | onMeRevealed | — |  |
| `GRAVE_HEXER` | 自行移动的箱子 | + JU_ON (Enemy) at Deck[0]: ATK 1 x1, Life 0 / START_CARD (Neutral) at Deck[1] position: Deck[0] -> Deck[1] / TWIN_STRIKER (Owner) at Deck[2] position | onMeRevealed | — |  |
| `GRAVE_MILLER` | 堆积的死亡通知 | Enemy HP: 30 -> 28 / GRAVE_FIST (Enemy) at Deck[0] position: Deck[8] -> Deck[0] / TWIN_STRIKER (Enemy) at Deck[1] position: Deck[9] -> Deck[1] / WEAKE | onMeRevealed | — |  |
| `GRAVE_PUNCH_4.0` | 胶带 | Enemy HP: 30 -> 26 / GRAVE_FIST (Owner) at Deck[0] position: Deck[2] -> Deck[0] / START_CARD (Neutral) at Deck[1] position: Deck[0] -> Deck[1] / TWIN_ | onMeRevealed | — |  |
| `GRAVE_PUPPETEER` | 无法安眠的夜晚 | — | — | onMeRevealed | probe 两分支（埋遗言 / 墓地攻击）均通过 |
| `GRAVE_ROBBER` | 邀请的小丑 | — | — | onMeRevealed | 条件扫 (§1.4)：复活敌方 GRAVE_FIST、ATK 0→4 并攻击 4 → 通过 |
| `GRAVE_TOGETHER_4.0` | 阁楼怪物 | Enemy HP: 30 -> 29 / GRAVE_FIST (Enemy) at Deck[0] position: Deck[8] -> Deck[0] / HEXER (Enemy) at Deck[1] position: Deck[12] -> Deck[1] / WEAKENING_F | onMeRevealed | — |  |
| `HEXBLADE` | 香烟 | — | — | onMeRevealed | 条件扫 (§1.4)：WAR_TRAINER 强化后 ATK 0→1，Fire 1 伤害 + JU_ON 2→3 → 通过 |
| `HEXER` | 天鹅 | + JU_ON (Enemy) at Deck[0]: ATK 2 x1, Life 0 / START_CARD (Neutral) at Deck[1] position: Deck[0] -> Deck[1] / TWIN_STRIKER (Owner) at Deck[2] position | onMeRevealed | — |  |
| `KINGSLAYER` | 地下室怪物 | GRAVE_FIST (Enemy) at Deck[0] position: Deck[8] -> Deck[0] / START_CARD (Neutral) at Deck[1] position: Deck[0] -> Deck[1] / TWIN_STRIKER (Owner) at De | onMeRevealed | — |  |
| `LAST_GIFT` | 遗赠 | Enemy HP: 30 -> 28 | onMeBuried, onMeRevealed | — |  |
| `LAST_RITES` | 真菌城市 | — | — | onMeBuried | 需先有墓地遗言卡 → probe 验证通过 |
| `MASS_REVIVER` | 大量复活 | — | — | onMeRevealed | 条件扫 (§1.4)：复活 3 张友方✦（TWIN_STRIKER、WAR_TRAINER、HEXER）→ 通过 |
| `MASS_SACRIFICE` | 转化者 | + RIFT (Owner) at Deck[0]: ATK 0 x1, Life 0 / + RIFT (Owner) at Deck[1]: ATK 0 x1, Life 0 / + RIFT (Owner) at Deck[2]: ATK 0 x1, Life 0 / + RIFT (Owne | — | onMeRevealed |  |
| `MILLBLADE` | 切割的小丑 | Enemy HP: 30 -> 28 / CURSE_GARDENER (Enemy) at Deck[0] position: Deck[11] -> Deck[0] / HEXER (Enemy) at Deck[1] position: Deck[12] -> Deck[1] / START_ | onMeRevealed | — |  |
| `MIMIC_BLADE` | 模仿者 | Enemy HP: 30 -> 22 | onMeRevealed | — |  |
| `NECROMANCER` | 多重复活 | — | — | onMeRevealed, onMeRevived | 条件扫 (§1.4)：onMeRevealed 复活 TWIN 通过；onMeRevived 苏醒在墓地另有目标时触发（probe_necro2 seed3）；REVIVE_SUMMONER 的同一触发先复活后生成 RIFT，故当时墓地空 → 非 bug |
| `QUAD_STRIKER` | 狂人 | Enemy HP: 30 -> 26 | onMeRevealed | — |  |
| `REANIMATOR` | 爬行人 | — | — | onMeRevealed | 条件扫 (§1.4)：REVIVE_SUMMONER 复活后 ATK 0→1，Fire 1 伤害 → 通过 |
| `RELIC_ATTACK_BURIAL` | 额外的关心 | — | onAnyFriendlyCardAttacked | — |  |
| `RELIC_ATTACK_HEX` | 饲咒 | — | onAnyFriendlyCardAttacked | — |  |
| `RELIC_BLOOD_PACT` | 契约 | — | — | afterShuffle | IntSO 身份问题：afterShuffle 布防在 bench 内写不到 rig 的 VTM.me；修复后 probe 验证：布防 0→1，TWIN 攻击转为 JU_ON ATK 2（§2.3.1） |
| `RELIC_CHAIN_BURIAL` | 死亡通知 | — | onFriendlyCardBuried | — |  |
| `RELIC_CURSE_GRAVE` | 沉没 | — | onEnemyCurseCardRevealed | — |  |
| `RELIC_CURSE_HASTE` | 恶化 | — | — | onEnemyCurseCardRevealed | 需真实揭晓 JU_ON → probe 验证通过 |
| `RELIC_CURSE_REVIVAL` | 响应复活 | — | — | onEnemyCurseCardRevealed | 需墓地有友方实体 + 真实揭晓 JU_ON → probe 验证通过 |
| `RELIC_DEATH_KNELL` | 真菌爆发 | — | — | onFriendlyCardRevived | 需真实复活带遗言卡 → probe 验证通过 |
| `RELIC_GRAVE_CURSE` | 骷髅诅咒 | — | — | afterShuffle | IntSO 身份问题（afterShuffle→ValueSetter 写资产）；修复后 probe 验证：布防 0→1，JU_ON 1→2→3 随墓地增长（§2.3.1） |
| `RELIC_GRAVE_LORD` | 骨孩 | — | — | afterShuffle | IntSO 身份问题（afterShuffle→ValueSetter 写资产）；修复后 probe 验证：布防 0→1，TWIN 1→2（§2.3.1） |
| `RELIC_HIVE` | 以血布道 | — | onAnyFriendlyCardAttacked | — |  |
| `RELIC_RIFT_OVERRIDE` | 伪信徒 | — | — | afterShuffle | IntSO 身份问题（afterShuffle→ValueSetter 写资产）；修复后 probe 验证：布防 0→1，RIFT 触发改为复活敌方 JU_ON 并自放逐（§2.3.1） |
| `RELIC_TALLY` | 水下的异动 | — | — | beforeStartCardReveal | IntSO 身份问题（EnhanceCurseTimes_BasedOnIntSO）；修复后 probe 验证：埋葬 1 友方后 beforeStartCardReveal 生成 JU_ON ATK 1（§2.3.1） |
| `RELIC_TRAINER` | 禁药 | — | beforeRoundStart | — |  |
| `RELIC_WHITE_BANNER` | 计划制定 | — | beforeRoundStart | — |  |
| `REVIVE_SUMMONER` | 见证人 | + RIFT (Owner) at Deck[0]: ATK 0 x1, Life 0 / START_CARD (Neutral) at Deck[1] position: Deck[0] -> Deck[1] / TWIN_STRIKER (Owner) at Deck[2] position: | onMeRevealed | — |  |
| `REVIVING_STRIKER` | 蘑菇狂人 | Enemy HP: 30 -> 29 | onMeBuried, onMeRevealed | — |  |
| `RIFT_ACOLYTE` | 信仰增殖 | + RIFT (Owner) at Deck[0]: ATK 0 x1, Life 0 / START_CARD (Neutral) at Deck[1] position: Deck[0] -> Deck[1] / TWIN_STRIKER (Owner) at Deck[2] position: | onMeRevealed, onMeRevived | — |  |
| `RIFT_GUIDE_4.0` | 手术 | — | — | onMeRevealed | sweep 时缺 RIFT 信徒→费用未满足；probe 加 SWARM_QUEEN 生成 RIFT 后费用通过(放逐1 RIFT)，埋葬2敌方现象缺目标；条件扫 (§1.4)：埋葬 2 敌方现象 + 放逐 1 RIFT → 通过 |
| `RIFT_HATCHERY` | 黑弥撒 | + RIFT (Owner) at Deck[0]: ATK 0 x1, Life 0 / + RIFT (Owner) at Deck[1]: ATK 0 x1, Life 0 / + RIFT (Owner) at Deck[2]: ATK 0 x1, Life 0 / START_CARD ( | onMeRevealed | beforeRoundStart |  |
| `RIFT_INSECT_4.0` | 新皈依者 | Enemy HP: 30 -> 28 / + RIFT (Owner) at Deck[0]: ATK 0 x1, Life 0 / START_CARD (Neutral) at Deck[1] position: Deck[0] -> Deck[1] / TWIN_STRIKER (Owner) | onMeRevealed | — |  |
| `RIFT_MEDIUM` | 信徒的变形 | + RIFT (Owner) at Deck[0]: ATK 0 x1, Life 0 / + RIFT (Owner) at Deck[1]: ATK 0 x1, Life 0 / START_CARD (Neutral) at Deck[2] position: Deck[0] -> Deck[ | onMeRevealed, onMeRevived | — |  |
| `RIFT_PRIEST` | 施洗者 | + RIFT (Owner) at Deck[0]: ATK 0 x1, Life 0 / + RIFT (Owner) at Deck[1]: ATK 0 x1, Life 0 / START_CARD (Neutral) at Deck[2] position: Deck[0] -> Deck[ | onMeRevealed | — |  |
| `RIFT_REAPER` | 圣骸 | — | — | onMeRevealed | 放逐半段已通过 probe；强化半段被 IntSO 身份问题挡住 → 修复后 probe 验证：SWARM_QUEEN 2→4（§2.3.1） |
| `RIFT_REVIVER` | 监视进行中 | — | — | onMeRevealed | sweep 时缺 RIFT 信徒→费用未满足；probe 中费用通过(放逐1 RIFT)，复活2友方现象缺目标；条件扫 (§1.4)：复活 2 友方现象（WEAKENING_FIELD、RIFT_HATCHERY）+ 放逐 1 RIFT → 通过 |
| `RIFT_SHEPHERD` | 牧羊人 | Enemy HP: 30 -> 29 | onMeRevealed | — |  |
| `RIFT_STRIKER` | 监督者 | Enemy HP: 30 -> 28 / + RIFT (Owner) at Deck[0]: ATK 0 x1, Life 0 / START_CARD (Neutral) at Deck[1] position: Deck[0] -> Deck[1] / TWIN_STRIKER (Owner) | onMeRevealed | — |  |
| `SACRIFICE_WEAKEST` | 蜕皮 | HEXER (Owner) at Deck[0] ATK: 0 -> 1 / HEXER (Owner) at Deck[0] position: Deck[4] -> Deck[0] / START_CARD (Neutral) at Deck[1] position: Deck[0] -> De | onMeRevealed | — | 描述说强化「该卡」，实测埋葬 TWIN_STRIKER 但强化 QUAD_STRIKER（同为 1 攻）→ 已按 Option B 修复，见 §2.1.1 |
| `SACRIFICIAL_SPIRIT` | 电话机 | + JU_ON (Enemy) at Deck[0]: ATK 4 x1, Life 0 / RIFT_INSECT_4.0 (Owner) at Deck[1] position: Deck[6] -> Deck[1] / START_CARD (Neutral) at Deck[2] posit | onMeRevealed | — |  |
| `SLIME_4.0` | 分裂人 | Enemy HP: 30 -> 28 | onMeBuried, onMeRevealed | — | 遗言克隆体在 bench 中监听器失效（2 条 Unmapped GameEvent 错误）→ 已修复并验证，见 §2.4.1 |
| `SNOWBALL` | 恶魔 | Enemy HP: 30 -> 28 | onMeGainedAttack, onMeRevealed | — |  |
| `SOLDIER_SKELETON_4.0` | 蘑菇小手 | Enemy HP: 30 -> 28 | onMeBuried, onMeRevealed | — |  |
| `SOUL_TRADER` | 小型复活 | HEXER (Owner) at Deck[0] position: Deck[4] -> Deck[0] / START_CARD (Neutral) at Deck[1] position: Deck[0] -> Deck[1] / TWIN_STRIKER (Owner) at Deck[2] | onMeRevealed | — |  |
| `SPIKE_SKELETON_4.0` | 金针菇人 | Enemy HP: 30 -> 28 | onMeBuried, onMeRevealed | — |  |
| `SPIRIT_CALLER` | 活动衣橱 | — | — | onMeRevealed | 条件扫 (§1.4)：复活友方现象 RIFT_HATCHERY → 通过 |
| `SWARM_CURSER` | 唱诗弥漫 | + JU_ON (Enemy) at Deck[0]: ATK 1 x1, Life 0 / + RIFT (Owner) at Deck[1]: ATK 0 x1, Life 0 / START_CARD (Neutral) at Deck[2] position: Deck[0] -> Deck | onMeRevealed | — |  |
| `SWARM_QUEEN` | 传教徒 | Enemy HP: 30 -> 28 / + RIFT (Owner) at Deck[0]: ATK 0 x1, Life 0 / + RIFT (Owner) at Deck[1]: ATK 0 x1, Life 0 / START_CARD (Neutral) at Deck[2] posit | onMeRevealed | — |  |
| `SYSTEM_INCREASE_DECK_SIZE_LITE` | 扩容 | — | — | onMeBought | 商店域，非战斗效果；onMeBought Fire 无战斗状态变化 |
| `SYSTEM_INCREASE_HP_MAX` | 增强 | — | onMeBought | — | 商店域，非战斗效果；onMeBought Fire 无战斗状态变化 |
| `SYSTEM_INCREASE_UPGRADE_CAP` | 开悟 | — | — | onMeBought | 商店域，非战斗效果；onMeBought Fire 无战斗状态变化 |
| `TWIN_STRIKER` | 刺人 | Enemy HP: 30 -> 28 | onMeRevealed | — |  |
| `UNDYING_WARRIOR` | 雪糕筒人 | Enemy HP: 30 -> 28 | onMeGainedAttack, onMeRevealed | — |  |
| `UNFINISHED_ROBOT_4.0` | 电锯人 | — | — | onMeRevealed | 条件扫 (§1.4)：WAR_TRAINER 强化到 1 攻后，Fire 先攻击 1 再翻倍到 2 → 通过 |
| `WAKING_FIGHTER` | 虫 | Enemy HP: 30 -> 28 | onMeRevealed, onMeRevived | — |  |
| `WAR_TRAINER` | 灯人 | GRAVE_FIST (Owner) at Deck[2] ATK: 4 -> 5 / QUAD_STRIKER (Owner) at Deck[3] ATK: 1 -> 2 | onMeRevealed | — | 与 owner:WEAPON_SPIRIT 联动(probe)：TWIN 1→3 vs 对照 1→2 → WEAPON_SPIRIT 生效 |
| `WEAKENING_FIELD` | 噩梦 | TWIN_STRIKER (Owner) at Deck[1] ATK: 1 -> 0 / GRAVE_FIST (Owner) at Deck[2] ATK: 4 -> 3 / QUAD_STRIKER (Owner) at Deck[3] ATK: 1 -> 0 / RIFT_INSECT_4. | onMeRevealed | — |  |
| `WEAPON_SPIRIT_4.0` | 再整合 | — | — | onFriendlyCardGainedAttack | sweep 中 Fire 时没有「最近被强化」上下文→无变化；用 WAR_TRAINER+WEAPON_SPIRIT probe 验证通过 |
| `WOKEN_BLADE` | 鸡人 | Enemy HP: 30 -> 28 | onMeRevealed, onMeRevived | — |  |
| `WOKEN_HEX` | 螳螂人 | + JU_ON (Enemy) at Deck[0]: ATK 1 x1, Life 0 / START_CARD (Neutral) at Deck[1] position: Deck[0] -> Deck[1] / TWIN_STRIKER (Owner) at Deck[2] position | onMeRevealed, onMeRevived | — |  |
| `ZOMBIE` | 行尸走肉 | Enemy HP: 30 -> 28 | onMeRevealed | — | 行为=攻击 2；孤儿容器 deal dmg (HPAlterEffect) 已于 2026-12-19 移除 → 见 §2.2 |
