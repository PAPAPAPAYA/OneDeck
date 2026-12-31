# Outer Loop & Meta Progression - Design of Record

> **Single source of truth** for the outer loop (meta progression). Snapshot **2026-12-13**.
> Status: **design only - nothing implemented** (no `ShopSettleMode`, no `MetaRollService`, no
> `RngChannel.Meta`, no unlocked-pool filter in the engine or the server).
>
> Reading order: 4 (pack rule) -> 6 (progression) -> 7 (deck / upgrade curves) -> 8 (meta roster)
> -> 12 (state). Sections 1-16 are the CURRENT design. Appendices A-C hold superseded mechanics,
> historical numbers and the decision log - they are records, never requirements.
>
> Implementation plan (how to build it, step order, tests): `plans/plan-outer-loop-uiux-2026-12-04.md`.
> Interaction prototype: `docs/demo/OuterLoopSettleDemo.html` (settle mode, 2026-12-13 - the 升级 pack
> runs the same flip flow as any pack). Visual map: `docs/demo/OuterLoopUnlockMap.html`. The two OLD
> prototypes were archived (`docs/archive/demo/`): they model the retired grammar.
> Economy tuning still happens against this document; the demo's numbers are deliberately rough.
> Supersedes `docs/archive/OuterLoop_MetaProgression_Design_2026-11-28.md` (kept verbatim for history).
> **2026-12-29 starter-deck fill ruling (IMPLEMENTED)**: `PlayerDefaultDeckRef` configures ONE
> slot-occupying template card (currently ZOMBIE); the new run's first shop (session 0, after
> `ApplyBaselineGrowth` applies meta slot grants) fills the opening deck with that template up to
> `deckSize` (`StarterDeckFiller` + `ShopManager.FillStarterDeckAtNewRunStart` on `EnterShop` and
> `RebuildShelfAfterSettle`). Fresh accounts open 02/02, accounts with `fixed_g4_slots` / `fixed_g8_slots`
> open 03/03 and 04/04. Starting-card gifts are kept and occupy slots; slot-free passives are never
> copied; session >= 1 slot growth is NOT auto-filled (left for purchases). Supersedes the static
> 2-card list item 3 of 2026-12-15 below.
> **2026-12-20 amendment**: utility cards that name a rarity/tag target group are gated until that group
> has enough unlocked stable targets (`MetaConfigSO.utilityStableTargetMin`, default 5). See §3, §4, §14.
> **2026-12-22 amendments (IMPLEMENTED 2026-12-26 with the 2026-12-26 rulings below)**: fixed unlocks are
> claim-gated - due(G) is presentation only and every numeric gate reads the obtained `fixedUnlocks`
> set (supersedes the 2026-12-21 "numeric effects still activate by G" ruling; a settlement freezes its
> active snapshot before any due tile is claimed). Directed pack chance is .30 / .40 / .50 by `dir`
> tier. FTUE account runs 1-3 use offset -512 (target 95% expected win rate) PLUS the weakest-candidate
> preference; runs 4-6 ramp back to the authored curve with w = (run-3)/4; run 7+ is unchanged. The
> first-run overflow XP multiplier drops 2 -> 1 (4-0 gives 3 packs instead of 4; no per-run cap).
> Failure compensation is recorded only, not enabled.
> **2026-12-26 implementation rulings**: (a) NO legacy G backfill into `fixedUnlocks` (unclaimed rungs on
> old saves are re-presented via due(G)); (b) PendingSettlement persists locally in meta_progress.json
> until the player confirms 开始新局 (Exit) - ClaimPick never clears it, and a resumed visit only mounts
> still-unclaimed packs and still-unobtained fixed tiles; (c) packs themselves are never blocked by
> fixed tiles - fixed tiles ride the first pack spread (or a no-pack unlock scene) and only the lit
> 开始新局 button waits for unflipped due tiles; (d) FTUE runs 1-3 prefer the weakest EffectiveRating
> candidates in a widened band (`ftuePreferWeakest`, `ftueBandRelaxation` 99) and log `meta_pacing_log.jsonl`;
> (e) each settlement PRESENTS at most 3 due fixed tiles (`MetaConfigSO.fixedUnlockOfferCap`, default 3,
> <= 0 = unlimited); unpresented rungs stay un-obtained so they lead the next settlement's due batch with
> no deferral ledger (the headless autoClaim bypass stays uncapped).
> **2026-12-26 Rare-throttle amendment (Route 1, IMPLEMENTED 2026-12-26)**: `goldChance` q .13 -> **.09**,
> plus two live global rarity weights in `MetaConfigSO` / `MetaConfig.asset`: `directedRareWeight`
> (**w_dir = .2**) on a Directed pack's kind slot ONLY and `rareFillWeight` (**w_fill = .2**) on global
> fill slots of every card pack (U weight = 1). Gold's guaranteed Rare slot stays uniform over unowned
> Rares (✦✦✦ contract intact); `AvailableKinds` is NOT U-gated. Supersedes q=.13 and "uniform mixed /
> natural rarity" lines below (§4 rule 1, §4 rule 6, §5, §6.1). Route 2/3 (`AvailableKinds` U-gate) were
> NOT adopted. Simulator: `python tools/meta_pack_sim.py` reads the live `MetaConfig.asset` values by
> default (`--w-fill 1.0` / `--w-dir` or kwargs reproduce the old uniform baseline).
> **OPEN supply gate**: live prod ghosts all have uploader_mmr 1048-1106, giving 43-60% Elo expected win
> rate at -512 - the 95% target is NOT proven and must NOT be claimed until pool supply or telemetry
> proves it. Plan: `plans/plan-ftue-unlock-pacing-2026-12-22.md`.

## 1. Goals

- Increment-like outer loop: every concluded run feeds the XP bar and most run-ends grant a new pack
  choice; the feeling of growth pulls the next run.
- Root problem: pure randomness produces "a bit of everything, nothing complete". Every random step is
  structured (pack rule / rarity / milestones) so the player always has a foreseeable build direction.
- Graduation target: the median player finishes the pull pool around 27-30 runs. Since 2026-12-05 the
  pace is governed by the XP curve (6.2), not a fixed runway. The measured baseline is OPEN (15.1) -
  do not quote 32/24/19 as final.

## 2. Definitions & Run Accounting

- **Run ("局")** = one `PhaseManager` run, concluded by victory (target reached) or defeat.
  A run spans several combats; `session` = combat index inside the run (existing axis, unchanged).
- **Milestone counter** = concluded runs only.
  - `games_played` += 1 only via `/api/runs` with `result in {victory, defeat}` (never `abandoned`).
  - `attack_wins` and MMR update only via `/api/matches/report` (per combat, as fights complete).
- **Abandoned runs** (quit / disconnect): no milestone credit, no XP and therefore no pack; combats
  already fought keep their reports (MMR already counted). **2026-12-18 change**: a PLAYER-triggered
  early end via the pause-menu 放弃本局 (`RunAbandonFlow` / `PhaseManager.AbandonRunEarly`) settles
  XP and pack picks from the completed battles only, through the normal settlement screen - still no
  milestone credit, no G-tier advance, no `games_played` bump, journal closes as `abandoned`
  (plans/plan-abandon-run-2026-12-18.md). Quit/disconnect outside that action keeps the rule below.
- **Quit-to-protect-rating** is bounded by design: per-combat MMR means a quitter avoids only the
  remaining likely loss, while forfeiting the run's XP - and XP buys every pack. Monitor abandon rate;
  an MMR penalty for abandons is deliberately NOT in v1 (it would punish disconnects).

## 3. Core Economy: No-Repeat Unlocks

- Playable pool = **113 cards** (`ShopPoolRef` -> `Assets/Prefabs/Cards/4.0`, excluding `-1_Test` and
  `_Default cards`): 32 Common / 56 Uncommon / 25 Rare.
- **Default-open = 30 of the 32 Commons (2026-12-20 gate)**: 22 combat Commons (7 mechanic-tagged + 15
  family) + 5 of the 7 utility Commons + 3 system meter Commons. `UTILITY_SLOT_U_1` (裂变) and
  `UTILITY_WEIGHT_U` (深入) are Common but name the Uncommon group; they stay dormant while that group
  has no live targets. Consequence for the design: **packs never contain a Common** - every card
  drawn from a pack is an Uncommon or a Rare.
- **Pull pool (81)** = 56 U + 25 R.
- **Utility target gate (ruling 2026-12-20, user request)**: a target-dependent utility
  (`RaritySlotU`, `RaritySlotR`, `RarityWeight`, `ReservedTag`) is default-open / offerable only when
  every group it names holds at least `MetaConfigSO.utilityStableTargetMin` unlocked stable targets
  (default 5, configurable; 0 disables the gate). A stable target is an unlocked ordinary card:
  utility passives, start cards and the three system meter cards never count. A `RarityWeight` utility
  needs the threshold for every positive weight tier; a `ReservedTag` utility needs the threshold for
  that tag. Owned utility cards stay unlocked (grandfathered) even if the target group later drops.
  At zero meta progress 30 cards are unlocked and 7 of the 8 target-dependent utilities are pending
  (the two Common ones above, four of the five target-dependent Uncommon utility cards, and the Rare
  one); `UTILITY_TAG_REVIVE` is already live on six default-open Revive Commons.
- **No-repeat**: owned cards never reappear. Capacity: picks 1-5 open packs of 2 cards, later picks 3 -
  29 picks cover the pool.
- **Reward candidate ≠ not owned (2026-12-20 fix)**: default-open Commons never enter `owned`.
  `Materialize`, `AvailableKinds`, `GoldLive` and `HasRemainingPackRewards` therefore treat "not yet
  unlocked" as the reward boundary (`UtilityAvailability.IsPackRewardCandidate`), never bare `owned`.
  `owned` stays the claim ledger for the 81-card pull pool; an unlocked-but-not-owned Common is not
  a pack reward and does not block graduation. Once all 81 non-Commons are owned, all 32 Commons are
  unlocked by rule and no pack reward remains.
- **Picks are earned, not scheduled**: a run-end grants one pick per XP threshold the run crossed
  (6.2), so graduation is a distribution.
- A meta purchase costs a pick (8). The aggregate is cheap because the supply cadence caps how many
  are ever offered: the full 14-slot in-run roster measures +7 / +3 / +2 runs at 55 / 65 / 75% (8).
- After graduation all packs retire; content versions are the only continuation (+15-20 cards per set,
  re-tune the XP curve with each set).

## 4. Unified Pack Rule

**Every card pack = 1 directed slot (from the pack's pool P) + (size-1) global mixed slots.
The directed pool P is the only thing that distinguishes pack kinds. Packs contain no Commons (3).**

**Utility eligibility (2026-12-20)**: a card is a pack reward candidate only while
`UtilityAvailability.IsPackRewardCandidate` is true: it is not already unlocked, it is not a
Common, and its named target group is live. `Materialize` may include a still-locked non-Common
target-dependent utility in the same pack that completes its missing targets (the pack validator
re-checks the real draw and redraws if it fell short) and separately skips every currently unlocked
card. No Common ever enters a pack: a pending Common utility auto-opens once its target threshold
is met. `AvailableKinds`, `GoldLive`, `HasRemainingPackRewards` and graduation read the same
candidate predicate, so a dormant utility never becomes a dead offer, no Common becomes a pack
reward, and neither blocks graduation. The in-run shop filter and
`ShopBoardPipeline.ClassifyPools` discard dormant utilities; the compendium shows them locked with
a `待激活` hint while the target count is below the threshold.

| Pack kind | Directed pool P | Cards (U/R) | Notes |
|---|---|---|---|
| Family pack, 4 kinds | every non-Common card carrying the lane's tag(s) | ReviveAwaken 23 (18/5), BelieverExile 14 (8/6), Curse 19 (14/5), Grave 18 (14/4) | lanes are unions: 复活∪苏醒, 信徒∪放逐, 诅咒, 埋葬 |
| Mechanic pack, 5 kinds | every non-Common COMBAT card carrying the tag | 遗言 7 (3/4), 强化 8 (5/3), 强化反应 4 (3/1), 多次攻击 5 (3/2), 被动 17 (9/8) | utility cards are never members of the 被动 pack |
| Utility pack, 1 kind | the 11 non-Common utility cards | 11 | supersedes "utilities ride mixed slots only" |
| Gold pack | every unowned Rare (wildcard, not lane-bound) | - | 1 guaranteed Rare slot; live from G2 (5); retires at the last Rare |
| Pure-mixed pack | none | - | the baseline offer |
| **Meta pack (升级)** | two upgrades from the roster (8) | - | a pack kind like any other: face-down stack of 2, same flip ritual |

Rules and corollaries:

1. **Mixed fill slots are global across all kinds and weighted by `rareFillWeight`** (w_fill = .2,
   U = 1; amended 2026-12-26 Route 1 from uniform) — no-repeat, no lane lock. Rarity enters through
   the gold pack (5) plus the two global Rare weights (`rareFillWeight` on fill, `directedRareWeight`
   on a Directed pack's kind slot). If no U is drawable in a slot's candidate set (e.g. an all-Rare
   kind pool, or only Rares left globally), the draw falls back to the remaining cards so packs never
   starve or shrink.
2. **Pure-mixed packs never leave the row.** Any offer that is not directed/gold/meta is pure-mixed.
   **The row is never empty while the pool holds cards.**
3. **Exhausted kind -> never rolled.** A directed slot that cannot be filled becomes pure-mixed.
   Full graduation retires all packs.
4. **No-repeat inside a pack and across one run-end**: directed and mixed slots never duplicate within
   a pack, and the picks of one run-end never share a card (each pack is materialized at claim time
   against the then-current unowned set).
5. Adding a future pack type = defining one new P. Nothing else changes.
6. **Grammar**: every pick rolls a fresh row of **K=3 offers, K=4 from G8** (2026-12-13). Each offer is
   a gold pack with probability q, else a directed pack with probability p, else a pure-mixed pack; a
   directed offer rolls its kind uniformly among the 10 kinds that still hold unowned cards, at most
   one pack of a kind per row (gold included). **p = 0.30 from G1** (dir tier 0/1/2 = .30/.40/.50, cap
   .50 — 2026-12-22 ruling; no pure-mixed-only lead-in); **q = 0.09 from G2** (2026-12-26 Route 1
   amendment; was .13). There is no standing pack. The pack shows its
   kind; the player picks a lane by picking the pack - no lane switching.
   **Conditional p (2026-12-20)**: gold is rolled first (at most once per row while live); a non-gold
   offer is directed with probability p of the remaining mass, else pure-mixed. So P(directed) = p
   when gold is not live (before G2, or all Rares owned) and (1 - q) * p while gold is live
   (per-offer marginal (1 - q) * p at tier 0/1/2 = .273 / .364 / .455; row-level P(>=1 Directed) over
   K=3 slots follows G(k) = q*(1-p)^(k-1) + (1-q)*(1-p)*G(k-1) -> 62.1% / 74.9% / 84.4% at q=.09); once
   the row's gold is used, the remaining slots roll
   directed with probability p again. `MetaRollService.RollRow` implements this conditional reading
   (the earlier `min(p, 1 - q)` band collapsed the last two tiers and let gold's band leak into
   directed after gold was used).
7. **p is GLOBAL**: the directed upgrade (8) raises it by +0.10 per purchase, capped at 0.50. Per-pack
   and random-target upgrades were considered and dropped. **q is a global rate knob**, not purchasable.
   **`w_dir` / `w_fill` (2026-12-26 Route 1)**: also global knobs (`directedRareWeight` = .2 on the
   Directed kind slot only; `rareFillWeight` = .2 on global fill slots; Gold Rare slot ignores both).
   Because only the single kind slot reads `w_dir`, `w_dir` does NOT lock a pack's kind-card count, and
   once a kind has 0 unowned U left its kind slot is Rare for ANY `w_dir` (weights cancel over an
   all-Rare pool — the 0U-kind late-game Rare acceleration is intrinsic, not a weight failure).
8. Measured consequence: with 10 kinds a big lane's own pack supplies only ~31% of its cards (mixed
   slots ~55%, other directed packs ~14%). The directed slot accelerates; the mixed slots feed.
   (Measured before the 2026-12-20 conditional-p change; not re-measured since.)

## 5. The Gold Pack

The 2026-11-29 pack-tier system (gold/blue roll on every directed pack, knobs g x p_gold) is RETIRED;
gold is a standalone pack KIND.

- **Contents**: normal capacity (2 cards for picks 1-5, then 3); its DIRECTED SLOT is guaranteed one
  Rare, drawn uniformly from all unowned Rares (wildcard, not lane-bound, ignores both Rare weights);
  the rest draw global fill weighted by `rareFillWeight` (w_fill = .2, U = 1).
  The ✦✦✦ mark is the contract: the pack must contain a Rare.
- **Lifecycle**: live from **G2** (6.1); retires permanently once all 25 Rares are owned. At most one
  gold pack per offer row.
- **Semantics split**: gold = rarity accelerator (fast, wildcard); directed = lane progress (targeted,
  kind-slot Rare weight `w_dir` = .2); pure-mixed = filler (`w_fill` = .2).
- **Rate knob**: the per-offer appearance probability **q = 0.09** (2026-12-26 Route 1 amendment;
  SETTLED .13 on 2026-12-13 superseded). q is global and NOT purchasable - the meta upgrade raises p,
  not q (4.7). Rarity inside packs is throttled by `w_dir` / `w_fill` (both .2), not by gating kinds.
- **Presentation**: the slot button reads **✦✦✦** (SETTLED 2026-12-13; the mark IS the contract); plain
  directed packs carry their kind name, pure-mixed packs are unmarked, the meta pack reads 升级.
  Colors from `GameColorPalette` (ColorSO single source); the star glyph only from
  `NotoSansSymbols2 SDF` (the only font in the project that has it).

## 6. Progression: Fixed Ladder + XP Bar

### 6.1 Milestone ladder (games-driven, not purchasable)

Strength floors are fixed unlocks by concluded-run count: every player gets them at the same game
count whatever their results.

| Games | Unlock |
|---|---|
| G1 | **Directed packs go live**: 10 kinds at p = 0.75 - the first settle already offers them |
| G2 | **Gold pack goes live** at q = 0.09 (2026-12-26 Route 1 amendment; was .13) |
| G4 | 3rd deck slot + deck-size ceiling 11 + upgrade slot 3 + run shape **7 battles / target 4** |
| G5 | **Settle row reroll** tile (`fixed_g5_settle_reroll`, `反悔`, icon `row_width`): once flipped/obtained, a world-space reroll button next to the pack counter rerolls ONLY the current unclaimed offer row **1 time per settlement** (never consumes a pick or advances `CurrentPick`, keeps the frozen snapshot row width, and persists `SettleRerollUsed` + revised `OpenId` in `pendingSettlement`) |
| G6 | Deck-size ceiling 12 (upgrade slots at the same rung) |
| G8 | 4th deck slot + upgrade slot 4 + **offer row K 3 -> 4** + run shape **10 battles / target 6** |
| G10 | Deck-size ceiling 13 (upgrade slots at the same rung) |
| G20 | Deck-size ceiling 14 (upgrade slots at the same rung) - last rung |
| ~G33 (all U ~G29) | **Graduation** (state, not an unlock; Route 1 sim median at q=.09 / w=.2, N=3000, policy `gold_dir_mixed`, win_mode `curve` - the ~G28 target is superseded) |

Every rung above (except graduation) is announced by a fixed unlock TILE: 14 cards in
`MetaFixedUnlockCatalog` ride the run-end's first pack reveal (right end of the spread) or a
no-pack unlock scene, and flip to record "obtained" (local mirror `meta_progress.json` +
`player_fixed_unlocks`; merged cross-device as a known-id union). **Numeric effects activate on
OBTAINED, not on G** (revised 2026-12-22, implemented 2026-12-26): pack rows (row width, gold,
directed gate/chance, meta pool) read the settlement-start snapshot frozen in `ApplyRunEnd` before
any tile is claimed; runtime run shape, slot grants and ceilings read the live obtained set
(`PhaseManager.RunTier` / `SlotGrantBonus` / `SlotCeilingBonus`); the free G10 XP-gain grant
(card #12, `fixed_g10_xp_gain`) adds `xp` tier 1 on obtain and raises `RunXp` from the NEXT
settlement. G11's meta pool tile opens the upgrade pack pool once obtained (see 8 below). G alone
never backfills `fixedUnlocks` (2026-12-26 ruling). Presentation per settlement is capped at
`MetaConfigSO.fixedUnlockOfferCap` due tiles (default 3, catalog order) so a backlog (e.g. rungs
skipped on an old save without backfill) drains over several settlements instead of piling 14
tiles onto one spread; unpresented tiles remain un-obtained and therefore still due next time.

- The post-run stats panel is a BASIC FEATURE, default-open - not a ladder rung (2026-12-05).
- The former "G12 rare guarantee" beat is retired; the gold pack replaces it.
- Numbers are knobs. Pool growth, this ladder and the XP curve are re-tuned together.

### 6.2 Pack picks = XP bar (parameters SETTLED 2026-12-08 unless noted)

- **XP per run** (granted at run end; quit/disconnect runs grant nothing, but a player-triggered
  放弃本局 early end settles the same formula on its completed battles - 2026-12-18): 1 per win,
  `loss_xp` = 0.25 per
  loss. Battle XP is then GRADED by performance against the run's win target (6.3): overflow wins
  (>= target+2) **x1** (`gradeOverflow` lowered 2 -> 1 on 2026-12-22/26) / on-target x1 / below-target x0.5.
  At overflow = 1, a 4-0 run on a 4-battle / target-2 run gives 4 XP -> 3 packs (thresholds 1/2/4).
- **Thresholds**: pick n needs `need(n) = 1 + floor(0.5 x (n-1))` more XP than pick n-1; thresholds at
  1, 2, 4, 6, 9, 12, 16, 20, 25, ...
- **Grant rule**: a run-end grants one pick per threshold crossed, in full - no per-run cap, no carry
  (removed 2026-12-06). need(n)'s growth throttles by itself.
- **Pack size by pick index**: picks 1-5 open 2 cards, later picks 3.
- **Rows**: one fresh row per pick (K=3, K=4 from G8).
- **Meta purchases consume picks** (8): XP gain is TWO tiers (+50% each, 1 -> 1.5 -> 2); #1 is
  a FREE fixed grant at G10, delivered as the fixed unlock card `fixed_g10_xp_gain` (REVISED 2026-12-21:
  no pick, no extra offer slot - the old run-10 5th-slot purchase is retired); #2 comes from the pool.
  The win multiplier reads the purchase COUNT, never a calendar cut.
- **OPEN (15.1)**: the historical "31 grant slots = 29 packs + 2 purchases" does NOT count the
  directed upgrade's two purchases or the 13 other roster slots; the consistent count is higher.
  The graduation baseline is deliberately left open.

### 6.3 Run shape: fixed battle count

- **A run is a FIXED battle count** - no hearts, no early stop. Shape rides the OBTAINED run-shape
  tiles (2026-12-26 claim-gated revision): before claiming `fixed_g4_run_shape` = 4 battles / target 2
  wins; after claiming it = 7 / 4; after also claiming `fixed_g8_run_shape` = 10 / 6. Targets scale with
  the battle count (`runTierStartGames` remains catalog reference metadata only).
- **Target semantics**: the win target is the grading boundary (6.2) and the settle-page grade line
  (below / on / overflow). It does not set run length and does not pass/fail the run.
- **Escalation (post-target -10 points/battle) is SHELVED** (2026-12-13): the server has no MMR axis to
  hang it on (opponents are still sampled per session band). Revisit with matching (13).

## 7. Deck-Size & Upgrade-Slot Curves (isomorphic)

- **Rule (user ruling 2026-12-15; claim-gated inputs revised 2026-12-26)** - deck slots and upgrade
  slots are isomorphic and BOTH curves read `min( base 2 + milestone grants + per-battle growth +
  meter purchases , tiered ceiling )`.
  - Milestone grants: +1 per OBTAINED slot fixed tile (`fixed_g4_slots`, `fixed_g8_slots`), read by
    `PhaseManager.SlotGrantBonus()` from live `fixedUnlocks` (not `runTierStartGames` vs G).
  - Per-battle growth stays in the engine: +1 per session (`deckSizeGrowthPerStep` /
    `upgradeCapGrowthPerStep` = 1, one step per session).
  - Meter purchases stay IN-RUN and purchasable (user ruling 2026-12-15, "计量卡可局内购买"):
    the deck-slot card and 添龛 keep rolling on the shelf and fill slots up to the tiered ceiling.
  - Ceiling: the assets' base **10** + 1 per OBTAINED ceiling fixed tile (`fixed_g4_ceilings`,
    `fixed_g6_ceilings`, `fixed_g10_ceilings`, `fixed_g20_ceilings` -> +0..+4), read by
    `PhaseManager.SlotCeilingBonus()`. The live ceiling IntSOs (`MaxDeckSizeRef`,
    `MaxUpgradeSlotsRef`) are rewritten on every shop entry, so every consumer reads the live value.
  - Mid-settle timing: shop slot grants/ceilings read live `fixedUnlocks`, so obtaining one of these
    tiles during the settle visit applies on the shop you return to. `BattlesForCurrentRun()` latches
    `_lastRunBattleCount` at run end so claiming a run-shape tile mid-settle never changes the ended
    run's HUD battle count.
  - Net effect with all rung tiles through G8 obtained: slot grants +2 (G4 + G8), ceiling +2 (G4 + G6),
    run shape 10 / 6 once `fixed_g8_run_shape` is obtained.
- **Engine values (2026-12-15)**: `PlayerDeckSizeRef` / `PlayerUpgradeCapRef` `valueOg` **2**;
  `MaxDeckSizeRef` / `MaxUpgradeSlotsRef` `valueOg` **10**; growth 1/session kept.
  Tests: `SlotGrowthRuleTests` (pure helpers, shop-entry flow, settle visit vs exit, production
  asset + scene wiring).
- The ceiling is the unlock axis; filling slots still costs in-run money (meter-card pipeline
  untouched) - non-buyers stay at their granted slots.
- In-run retuning required when this lands: shop economy absorption, `fatigueRevealThreshold` /
  `overtimeRoundThreshold` rescale to smaller decks.

## 8. Meta Cards (in-run roster, 升级 pack)

- **Meta is a PACK KIND like any other** (2026-12-13, superseding the face-up single card): the 升级
  pack sits in an offer slot as a normal face-down card-back stack of 2, is opened with the same
  spread-and-flip ritual (every card flipped before [确认]), and its two card faces show the upgrades
  granted. Taking it consumes the pick and applies both effects immediately instead of adding cards
  to the deck - the ONLY behavioural difference, not a UX one. A lone remaining purchase degrades to
  a 1-card pack. Slot button reads 升级, hover-swaps to 选择 like every other pack.
- **Supply**: the only way an upgrade enters a run FROM THE POOL is by taking a pick away from
  cards. Cadence SETTLED 12-11 at **10%/slot** = 27.1% per K=3 row, 34.4% per K=4 row. The pool opens
  strictly after the run-10 settle (run > 10, announced by the fixed unlock card at rung 11). The one
  supply exception is the FREE G10 XP-gain grant (REVISED 2026-12-21, see the roster's XP row) - the
  old pick-costing run-10 row injection is retired.
- **Roster - IN-RUN ONLY** (the post-graduation sink was proposed and DELETED the same day, 2026-12-13);
  every cap ships as TUNABLE DATA (a config asset), never hardcoded:

| Upgrade | Slots | Per slot | Hook |
|---|---|---|---|
| XP gain | 2 | +50% win XP (1 -> 1.5 -> 2) | #1 is the FREE G10 grant (fixed unlock card `fixed_g10_xp_gain`, REVISED 2026-12-21 - the old `games == 10` extra-5th-slot purchase that cost a pick is retired; tier<1 guard keeps it idempotent); #2 comes from the pool; multiplier reads purchase count |
| Directed upgrade | 2 | +0.125 directed probability (0.75 -> 1.0) | reads as the row's p |
| Starting HP+ | 3 | +2 max HP | ADDITIVE INPUT to `UtilityShopBonus.ComputeHpMax` (the shop recomputes on enter/buy/sell, so a one-shot write is overwritten) |
| Starting funds+ | 3 | +2 starting purse | applied AFTER `purseRef.ResetToDefault()` (the purse is a run-scoped IntSO and is NOT recomputed - a one-shot is correct here) |
| Income+ | 3 | +1 per-shop payday | `UtilityShopBonus.ComputePayday` input; base `PayCheckRef` 12, already +2/session from `incomeGrowthPerStep` |
| Shop free reroll (`sreroll` / `转运`) | 1 | +1 free shop reroll per shop visit (`srerollPerTier`) | `MetaBonuses.ShopFreeRerolls` feeds `ShopManager.FreeRerollsLeft` / `Reroll` (shared `GrantedFreeRerolls` with `UtilityShopBonus.freeRerolls`); `_freeRerollsUsedThisVisit` resets on every shop visit. Does NOT reroll offer rows. |

- **Uniform random draw without replacement inside the pool**: `MetaRollService.RollMetaPack` draws
  up to `metaCardsPerPack` entries uniformly at random WITHOUT replacement from uncapped roster entries
  (`progress.MetaTier(id) < entry.cap`) using the injected `System.Random` (`Rng.Channel(RngChannel.Meta)`
  in UI, never `UnityEngine.Random`). `offer.MetaIds` is filled when `RollRow` rolls the row so stack
  thickness matches contents; ids never repeat within a pack and capped entries are skipped. When the
  whole roster is capped `RollMetaPack` returns empty and `RollRow` falls through to regular card offers.
- **Wiring status (implemented 2026-12-13, plan E4; `sreroll` + G5 反悔 revised later)**: all hooks are
  live. Amounts live in `MetaConfigSO` (`hpPerTier` / `fundsPerTier` / `incomePerTier` / `srerollPerTier`
  / `xpPerTierBonus`) and are read through `MetaBonuses`; 起始资金 is applied once per run start
  (`ResetRun` after the purse reset, and at scene start for run 1). `MetaSettleService` never auto-rerolls
  rows on pick claim and guards tier grants with `RosterCap`. Row reroll is the player-triggered G5 settle
  button (`MetaSettleService.TryRerollCurrentRow`), which rerolls only `Picks[CurrentPick]` from the frozen
  `session.Snapshot`, revises `OpenId` to `<base>-rN`, and persists once per settlement. Playground
  coverage for `sreroll` and G5 (presets + `OLSR`/`OLG5` probes) is listed in 15.3.
- **Why no post-graduation pool**: a purchase always costs a pick and picks are the only card source,
  so in-run upgrades delay graduation - that delay was the sink's whole reason to exist. With 2-card
  packs the whole roster fits the same budget while staying visible, so the sink was dropped
  (post-graduation picks now have no meta target; accepted).
- **Measured** (the archived prototype's simulator core, re-run with per-trial seeds, medians at
  55/65/75%): 14 slots = 7 packs read
  **42 / 29 / 22** runs against **35 / 26 / 20** for the XP+directed pair alone (+7 / +3 / +2). At 65%
  the average player buys HP 2.66 / funds 2.36 / income 1.59 / refresh 0.53 of their caps; the sim
  holds the row hit at 27.1% throughout, so G8's K=4 makes the real numbers slightly better.
- **Watch**: HP+ / funds+ / income+ are permanent power over the matching anchor (13) - the matching
  pulls the win rate back to target, so treat them as comfort, not progression. The sim cannot see
  that feedback (fixed p), so the true graduation cost is lower.
- **Naming rule**: account-level stats vs in-run same-effect utilities must not share names (account =
  "starting HP max", in-run card = "this run's HP max" - `IncreaseHpMax` already exists as a card).
- **Implementation hook**: account upgrades are additive inputs into `UtilityShopBonus.Compute`
  (recomputed from the deck on enter/buy/sell) + `UtilityShopBonusTests` coverage.
- **Do-NOT list**: deck slots as free gifts (grants/ceiling only, per 7; amended 2026-12-15: the per-battle free growth stays and the meter cards stay purchasable in-run - Appendix C), account-level upgrade-cap
  value (in-run system, would stack), rarity weights (owned by 5), out-of-run versions of
  UTILITY_TAG_* (owned by the utility pack), cross-run money (per-run economy independence), death-cheats.
- **Deferred (art-heavy)**: card backs, art variants (pipeline exists), titles, ghost plate decorations.

## 9. Saved Enemy Decks (OUT OF THIS PHASE)

> USER RULING 2026-12-13: the whole feature is deferred - no save button, no enemy-deck pack, no
> saved-deck slots in v1. Kept for the return pass.

- Save: after any combat the player may save the enemy deck (from G1); 1 slot free, meta packs add
  slots (+1/+2).
- Enemy-deck pack: directed pool P = the saved deck's `decks.card_type_ids` intersected with **unlocked
  AND unowned**. It occupies one of the row slots as a regular offerable kind once a deck is saved.
- Server validation: saving requires `deck_id` in the player's `match_reports.opponent_deck_id`.
- Data source: deck contents live in `decks.card_type_ids`; `card_catalog` is per-card metadata.
- Known caveat: an all-Rare saved deck yields ~92% Rare on its directed slot - uncalibrated, needs a
  sim pass before shipping.

## 10. Battle Replay (v2)

- Unlock: save battles to rewatch (loss review / victory memento). Out of v1 (plan step 5).
- Foundation exists: deterministic combat (`RngService` four channels, per-combat `Seed_*.txt` +
  `DeterminismDigest_*.txt`). Replay = stored seed + both decks + content fingerprint.
- **Isolation requirement**: replay must run in an isolated context (preview scene / headless rig) and
  must NEVER touch `PhaseManager` settlement, `ReportMatchResult`, `RunRecorder` or the upload outbox -
  driving the normal flow would fabricate real matches and pollute MMR and run logs.
- Snapshots: `RunRecorder` does not log sells, so the client must store per-combat ordered deck
  snapshots at combat start, with a retention policy.
- Validity: pin by **catalog content fingerprint** (the SHA1 the catalog uploader already computes),
  not `Application.version` - patch bumps must not wipe replays.

## 11. In-Run Shop Binding (hard rule)

- **In-run shop pool = `ShopPoolRef.deck` INTERSECT unlocked set.** Without this the unlock system has
  zero gameplay effect (`ShopManager` currently passes the unfiltered 113).
- Filter location: at the `GenerateBoard` call site in `ShopManager` (filter the pool input), as a new
  partial/child component per the code-placement guide - `ShopBoardPipeline` stays untouched.
- Consumers of `shopPoolRef.deck`: `CardCatalogUploader` keeps the FULL pool (the catalog describes the
  whole game); `DeckSaver` / `RunRecorder` seen-pool% keep measuring against the FULL pool.

## 12. State & Interfaces

- Tables (server): `player_unlocks(player_id, card_type_id, source, granted_at)`;
  `player_meta(player_id, key, tier)`; `player_xp(player_id, xp, picks_granted)`;
  `pack_opens(player_id, open_id, payload, created_at)` - `open_id` for idempotent commits.
- Authority (v1): the client rolls pack contents and commits via the existing outbox pattern
  (offline-friendly); the server validates against the catalog + no-repeat + milestone gates. Server
  identity is UUID-level today (no auth) - trust-level-appropriate; upgrade path = server-side roll.
- RNG: add **`RngChannel.Meta`** to `RngService`, reseeded per run END (none of Deck/Target/Shop/Setup
  fits; pack opens happen after the run's Setup flow).
- Offline: unlocks cached locally, committed on reconnect, reconciled against `player_unlocks`.
  **Implemented 2026-12-13 (plan E5)**: the local mirror is `meta_progress.json` under
  persistentDataPath (loaded once at startup, written on every settlement / merge); the startup
  `GET /api/meta/state` merges monotonically (xp / picks / tiers MAX, unlocks union) and each run end
  posts a cumulative snapshot through the outbox (`openId`-idempotent, revised by row rerolls `-rN`).
- **Legacy migration**: accounts with at least one uploaded run/deck receive a one-time full unlock of
  the current 113; brand-new accounts start with the 30 default-open Commons (2 target-gated Commons
  stay pending until their Uncommon group is live). Requires the version bump
  from 7 (old-era ghosts retire via `decks.game_version`).

## 13. PvP Matching

Current behavior (verified): `/api/decks/opponents` samples per-session depth, 2 random decks per band,
self-excluded, combo/flag filtered; `defense_wins/defense_losses` stored but unused for selection.

- **Hidden MMR = the matching truth** (never shown; visible layer = attack-win bands). Updates per
  combat via match reports; margin factor = 0.5 + winner HP remaining fraction, per-match delta capped.
- **Asymmetric gravity**: K_win < K_loss (e.g. 0.7/1.3 -> equilibrium 65%). `target_winrate` is a
  product knob (60-70%). It does not touch fight rules.
- **Entry & placement**: entry MMR 1000 with high uncertainty; `mmr_games` counts placement.
- **Showcase bands** (attack wins, visible): 0-5 / 6-12 / 13-20 / 21-30 / 31-45 / 46+ (knob).
- **Games filter**: prefer candidates within +-50% of the viewer's `games_played`, hard exclusion above
  2x. Band ghosts by the uploader's games snapshot at upload (`decks.uploader_games`).
- **Session-depth layering stays**. **Sampling**: per session band, slot 1 = favored (defense winrate
  closest to the viewer's recent winrate), slot 2 = challenge (higher defense winrate); 0/0 decks
  default into the favored slot.
- Server work: `ensureColumn` players `games_played / attack_wins / mmr / mmr_games`, decks
  `uploader_games`; accumulate in `/api/runs` and `/api/matches/report`; band+stratify in the opponents
  endpoint (same overfetch-then-filter pattern as the combo check).
- **Coupling with the XP bar**: picks come from wins, so `target_winrate` governs progression speed -
  tune the XP curve and the matching target together. The graded-XP pass weakened this coupling
  (a +5pt tilt moves graduation 1-2 runs).

## 14. Pack Pool Data (prefab-derived)

Source: `myTags` and rarity of the 113 card prefabs under `Assets/Prefabs/Cards/4.0` (parsed 2026-12-05;
cite IDs, display names were renamed 12-05). Spec: `tools/outputs/outer_loop_pool_spec.json`.

- **30 of 32 Commons are default-open (2026-12-20)**: 7 mechanic + 15 family combat Commons, 6 live
  utility Commons, 2 system meter Commons (`SYSTEM_INCREASE_DECK_SIZE_LITE`,
  `SYSTEM_INCREASE_UPGRADE_CAP`). `UTILITY_SLOT_U_1` and `UTILITY_WEIGHT_U` are the two Common utility
  cards held behind the Uncommon target gate.
- Family lanes are unions: ReviveAwaken (`复活∪苏醒`) 23 (18U/5R) - BelieverExile (`信徒∪放逐`) 14
  (8/6) - Curse 19 (14/5) - Grave (`埋葬`) 18 (14/4). Hybrid cards carry two family tags.
- Mechanic packs (combat only): 遗言 7 (3/4) - 强化 8 (5/3) - 强化反应 4 (3/1) - 多次攻击 5 (3/2) -
  被动 17 (9/8). 萦绕 and 法力 have no card in the 4.0 pool.
- Utility pack: the 11 non-Common utility cards (all tagged 被动; never members of the 被动 pack).
  Target-dependent utilities only become offerable when their named group reaches the gate; at zero
  progress `UTILITY_TAG_REVIVE` (6 default-open Revive Commons) is live, while `UTILITY_TAG_AWAKEN`
  (3 Commons) and `UTILITY_TAG_CURSE` (4 Commons) are still pending until 5 targets are unlocked.
- Mixed-only: 3 cards (2U/1R) carry no tag - COMBO_GRANTER, GRAVE_GIANT, BATTLE_HORN.
- Drift check: `tools/check_consistency` (three-way: prefabs / Notion / server catalog).

## 15. Simulation & Validation

Instruments: the two interactive prototypes were ARCHIVED 2026-12-13 (`docs/archive/demo/`) - the
economy one embedded the simulator (1200 trials per scenario, fixed seed, adjustable XP parameters).
Scratch models are NOT in the repo, so any new number needs its model checked in or re-derived. The
one-page map is still live: `docs/demo/OuterLoopUnlockMap.html`.

### 15.1 Numbers in use (2026-12-13)

- Published baseline (archived simulator, XP purchases only, no directed upgrade): graduation
  **32 / 24 / 19** runs at 55 / 65 / 75% combat winrate; no-pack run-ends 31% / 19% / 11%.
- With the directed upgrade x2 (today's in-run pair): **35 / 26 / 20** (per-trial-seed harness).
- Full 14-slot roster, 2-card packs: **42 / 29 / 22**; buys at 65% = HP 2.66 / funds 2.36 / income 1.59 /
  refresh 0.53.
- **OPEN**: the grant-slot count. "31 slots = 29 packs + 2 XP purchases" is stale - the directed x2 and
  the rest of the roster also consume picks. The consistent count starts at 33 (289 XP, not 256); fixing
  it moves every published number by about +3 runs, so the graduation baseline is NOT settled.
- Not modeled: the win-rate feedback of HP+ / funds+ / income+ (sim uses fixed p), the gold rate q, and
  K=4 from G8 (sim clamps the row hit at 27.1%).

### 15.2 Historical tables

See Appendix B. They are kept for traceability only - do not quote them as current.

### 15.3 Playground & simulator alignment (2026-12-30)

- **Outer Loop Playground presets** (appended after `G21_MaxSlots`; earlier enum indices unchanged):
  `G5_SettleRerollUnlock` (G1..G4 pre-obtained, G5 `反悔` due on the shelf and not yet active),
  `G5_SettleRerollReady` (G5 obtained, header reroll button visible at `重掷 x 1`),
  `G5_SettleRerollLockedG4` (negative gate: G5 neither obtained nor due),
  `G11_SrerollUpgradePack` (G11 pool, deterministic 升级包 rows: first pack `转运|xp`, later packs
  pre-rolled with `转运` again plus another uncapped id, exercising the claim-time cap guard),
  `G11_SrerollCapped` (`sreroll` capped before the session, deterministic non-`sreroll` 升级包).
- **Probes**: sibling menu `Tools/Play/Outer Loop Sreroll & G5 Probe (OLSR/OLG5)` and Playground buttons
  `Run OLSR-1..3 (sreroll)` / `Run OLG5-1..4 (结算重掷)`. `OLSR-1..3` cover 转运 upgrade-pack face and
  claim grant (`每店免费重掷 1 次` → `FreeRerollsLeft +1`), free shop reroll consumption with untouched
  paid counter/purse and per-visit reset, claim-time cap guard and capped-roster exclusion from
  `RollMetaPack`. `OLG5-1..4` cover G5 fixed tile obtain → header `重掷 x 1`, reroll once / disabled
  repeat / `TryRerollCurrentRow` double guard / no pick advance, sandbox persistence of `OpenId` and
  reveal-dim interlock, negative gate, last-unclaimed-pick reroll and hidden button at end state.
  `OuterLoopUiSnapshot` also records settle-reroll button presence/active/disabled/label/position and
  right-to-counter gap, `RowRevision`/`OpenId`, reveal-dim visibility, and per-pack offer kind,
  `metaIds` and first face-up meta tile name/art.
- **Sandbox restore**: `RestoreSandbox()` exits an active settle while overrides still point at the
  temp sandbox, then `RestoreMetaProgressStoreAfterSandbox` runs `ResetForTests()` (in-memory clear,
  no disk write) → restore `OverrideFilePathForTests` → `Load()` from the real path, so fixture
  progress can never be written into the player's real meta mirror.
- **`tools/meta_pack_sim.py`**: roster id `refresh` replaced by `sreroll` (cap 1); meta packs draw
  uniform random without replacement among uncapped roster ids; `fixed_g5_settle_reroll` inserted in
  `FIXED_UNLOCK_CATALOG` right after the G4 run-shape rung (14 entries, batch-order parity, no meta
  tier grant); the obsolete `refresh` auto-reroll of the next unclaimed row is removed (the optional
  G5 player-triggered row reroll is a player policy the milestone model does not assume); claims now
  guard `RosterCap` at claim time. The Monte Carlo stream is Python `random.Random` (statistically
  faithful, not bit-identical to C# `System.Random`).

### 15.4 Playground self-pick & self-pick gift alignment (2026-12-31)

- **Scope**: editor-only test harness for the three self-pick fixed unlocks and their G5/G7 settlement
	gifts (`plans/plan-outer-loop-self-pick-playground-2026-12-31.md`). Zero runtime scripts, prefabs or
	balance rules are changed. `OuterLoopPreset` indices `0..12` are unchanged; `13..19` are appended:
	- `13 SelfPickG5_PendingU` (G5): `fixed_g5_self_pick_u_deck` (`自择`) unlocked, Deck track Pending
	  (`✦✦`, A-class battle-passive pool only, U rarity), Upgrade track Inactive, pure Session-0 shop
	  (`ShopSettleMode.Active == false`). Slot 0 is reserved for the pending pick: ZOMBIE starter count
	  is `deckSize - 1` and later physical cards start at slot 1. Buy/reroll are locked while at least
	  one pool candidate is owned; selling is still allowed.
	- `14 SelfPickG7_BothPending` (G7): G5 Deck `自择` and G7 Upgrade `点化` both unlocked, both tracks
	  Pending (`✦✦` on both slot 0s), buy/reroll locked until both are completed.
	- `15 SelfPickG7_UpgradeOnlyPending` (G7): Deck track pre-completed via a synchronous seam
	  (`ShopSelfPickService.MarkCompleted(Deck)` + `ShopManager.GrantSelfPickedCardToDeck` for a
	  deterministic owned A-class U id, recorded in `progress.owned` so the compendium shows it
	  unlocked), so the player lands straight on an Upgrade-only Pending state.
	- `16 SelfPickG9_UR_SparseOwned` (G9): `fixed_g9_self_pick_ur_deck` unlocked -> Deck includes U+R
	  (`✦✦✦`), `owned` curated sparse so bright unlocked U and R cards coexist with locked shadows
	  (unowned candidates render dim and cannot be confirmed); Upgrade pre-completed via the same seam.
	- `17 SelfPickGiftG5_Due` (G5, `granted = 3`), `18 SelfPickGiftG7_Due` (G7, `granted = 2`,
	  `PreobtainThroughGame = 6`), `19 SelfPickGiftG9_NoGift` (G9, `granted = 1`,
	  `PreobtainThroughGame = 8`): normal settle entry. G5 pre-rolls an unowned U A-class gift
	  (`SelfPickDeckGiftId`, independent derived RNG), G7 pre-rolls an unowned U B-class upgrade gift
	  (`SelfPickUpgradeGiftId`), G9 extends the pick range to U+R and grants no extra gift card. Gift
	  cards ride the first effective pack reveal as ordinary passive cards (no `解锁` caption, no
	  `MetaCardFaceView`); flipping grants `owned` only (never `fixedUnlocks`), marks
	  `CompendiumUnlockNotice` pending-new for catalog badge display, and keeps `MetaProgress.owned`
	  across `Exit()` -> new-run `ResetRun` (`InitializeNewRun` -> Pending self-pick track).
- **Probes**: sibling leaf menu `Tools/Play/Outer Loop Self-Pick Probe (OSP)` (kept outside
	`Tools/Play/Outer Loop Playground/` so that menu stays a leaf) and Playground button
	`Run self-pick suite (OSP-1..8)`. Hosted on `CombatManager.Me` like `OuterLoopSrerollProbe`, with
	mutual exclusion against `Running` and all other Outer Loop probes, `Application.runInBackground = true`
	saved/restored, `Time.timeScale == 1` / `!GamePause.GameplayBlocked` asserted at picker open, and a
	`finally` that restores full sandbox state before emitting `[PROBE DONE] pass=... fail=... skip=...`.
	Rows:
	- `OSP-1` G5 slot-0 reservation, ZOMBIE -1, buy/reroll lock (asserted even with topped-up sandbox
	  purse) vs sell still paying refund and keeping the reservation, leave button live.
	- `OSP-2` picker open: title `选择 1 张被动加入卡组`, tag filters (no rarity star tags), tag filter
	  apply/reset, unowned locked-shadow `TriggerClick()` no-op, `选择` button on the opposite side of
	  the pinned tooltip, cancel leaves Pending and re-open works.
	- `OSP-3` confirm via `选择` -> Completed and locks lift immediately in the same frame while the
	  0.32 s flight converges without teleport snaps to slot 0 (`GetSelfPickSlotWorldPosition(Deck)`,
	  scale within 2% of `GetSelfPickNormalCardScale(Deck)`); resulting card sells for half price and
	  stays Completed (no re-Pending), and a shelf buy succeeds with the lock lifted.
	- `OSP-4` G7 Upgrade-only Pending: title `选择 1 张商店被动`, no tag filter buttons, B-class U-only
	  candidates, locked-view negative check, lands in utility slot 0 without consuming a battle slot.
	- `OSP-5` G7 Both Pending: partial completion lifts only Deck, keeping Upgrade `✦✦` and buy/reroll
	  locks; two-stage ESC (`HandleBack` once unfocuses, twice closes compendium without opening the
	  pause menu or stranding `ShopInputGate`), then full completion unlocks everything.
	- `OSP-6` G9 U+R range: `✦✦✦` star text, U and R A-class candidates in grid (no B-class utility
	  cards), owned R confirm lands at Deck slot 0 and sells for half price.
	- `OSP-7` expiry and anti-softlock: advancing `sessionNum` past 0 expires Pending tracks with no
	  make-up ZOMBIE refill (checked across `ExitShop`/`EnterShop` and a Session-0
	  `FillStarterDeckAtNewRunStart` seam); `owned` stripped of all B-class candidates makes
	  `HasSelectablePool(Upgrade)` false so buy/reroll are NOT locked and canceling the all-shadow
	  picker releases `ShopInputGate`.
	- `OSP-8` settle gifts and cross-run closure: real pack button click mounts `解锁` tiles + gift
	  cards, flipping gift adds to `owned` (not `fixedUnlocks`) with `selfPick` star not spent and
	  notice pending, bottom confirm advances picks and exits cleanly, Session 0 initializes Deck
	  Pending with the gifted card selectable and unlocked; G7 and G9 and pool-exhausted G5 negative
	  cases also verified without stuck spreads.
- **Playground window**: `CanSeed` allows re-seeding while `ShopSettleMode.Active` (when no phase
	transition is running); `Seed` self-exits any active settle via `ForceExitForProbe()` after
	`EnsureSandbox()` and resets `playerDeckRef.ResetToDefault()` before rebuilding. `RestoreSandbox`
	(`End sandbox / restore statics`) is clickable during settle too because it exits settle safely
	while the temp-file overrides are still active. `selfPick:` summary line is emitted in
	`OuterLoopUiSnapshot.ToSummary()` even in non-settle Session-0 shop.
- **Sandbox hardening**: `SelfPickPrefsSnapshot` snapshots the four self-pick PlayerPrefs keys on
	sandbox start and restores them (writing back existing keys, `DeleteKey` for originally absent
	keys, then one `PlayerPrefs.Save()`) after `ShopSelfPickService.ClearForTests()`. Sandbox also
	captures and restores `ShopManager.purse`, `ShopManager.deckSize`, `ShopManager.upgradeCap`, and a
	`List<GameObject>` copy of `playerDeckRef.deck` (never `SetDirty`/`SaveAssets` on SOs).
	`CompendiumUnlockNotice` is restored via `ClearForTests()` + re-`MarkUnlocked` of the captured
	`Snapshot()` ids. Between presets and in probe `finally`, `CleanupSelfPickTransientState` closes an
	open self-pick compendium (`PauseMenu.CloseCompendium()`), kills and destroys `_selfPickFlyingCard`
	plus its flight tweens (and nulls `_selfPickFlightMove`/`_selfPickFlightScale`), and clears
	`PoolOverrideForTests`, `SessionNumOverrideForTests` and `UtilitySlotZeroPrefab`.
- **Snapshot fields**: `selfPickDeckState`, `selfPickUpgradeState`, `selfPickDeckIncludesRare`,
	`selfPickDeckStarText`, `selfPickUpgradeStarText`, `selfPickDeckStarActive`,
	`selfPickUpgradeStarActive`, `selfPickDeckButtonActive`, `selfPickUpgradeButtonActive`,
	`selfPickDeckButtonLabel`, `selfPickUpgradeButtonLabel`, `selfPickBuyRerollBlocked`,
	`selfPickHasSelectableDeckPool`, `selfPickHasSelectableUpgradePool`, `selfPickFlyingCardPresent`,
	`selfPickCompendiumOpen`, `selfPickCompendiumHeader`, `selfPickCompendiumShowFilters`,
	`selfPickCompendiumSelectVisible`, `selfPickCompendiumViewCount`, `selfPickCompendiumLockedCount`,
	`selfPickCompendiumUnlockedCount`, `selfPickPendingGiftsCount`, `selfPickDeckGiftId`,
	`selfPickUpgradeGiftId`, `selfPickDeckGiftGranted`, `selfPickUpgradeGiftGranted`.
- **T1 manual eye-check checklist (Play Mode, GameScene)**:
	1. Real mouse click `自选` on slot 0, click a bright candidate cell, toggle a Tag filter, and click
	   the floating `选择` button — no keyboard/test seam required.
	2. Hover/click a locked shadow candidate: no focus zoom, no tooltip, no `选择` button appears.
	3. Check the `选择` button sits on the non-tooltip side of the focused card (flips side together
	   with the tooltip) and is never covered by it.
	4. After `选择`, the enlarged compendium card flies into slot 0 without position/scale pop or jump
	   at handoff; the ZOMBIE filler is already back / absent per slot-0 target with no double card.
	5. Two-stage ESC: first ESC unfocuses and hides `选择`, second ESC closes the compendium and returns
	   to the shop without popping the pause menu or leaving input blocked.
	6. Settlement gift: `解锁` tile and gift card appear together; gift card looks like a normal
	   passive card (no `解锁` label), flips normally, does not block flipping remaining cards or the
	   bottom advance button, and after `开始新局` the gifted card is selectable in the new-run `自选`.
- **T2 limitation**: Playwright / headless browser automation is not applicable to world-space
	Unity `PhysButton` + `CompendiumWorldButton` + separate render-layer compendium camera rendering;
	real-mouse feel, layout overlap and motion smoothness remain T1 manual eye-check items (with OSP
	covering the automated Play assertions). Automated EditMode tests cover pure contracts only, not
	Play-mode coroutine behavior.

## 16. Open Items & Watchpoints

1. Playtest: the first runs draw from the 30-card default pool (32 Commons minus the two target-gated
   utility Commons) - confirm shelf variety in Play.
2. Quit-rate monitoring once matching ships; abandon-rate dashboards before any MMR penalty lever.
3. Shop economy + fatigue/overtime rescale after the deck-size curve lands (7).
4. MMR simulation before implementation: band shapes at target 60 vs 70, placement convergence.
5. DEFERRED (2026-12-13): enemy-deck pack calibration sim (rare-concentration caveat, 9).
6. `tools/check_consistency` pass on card drift (14).
7. Starter-pool content prerequisite: `StartingDeckPoolRef.deck` is EMPTY - the "starting-card option"
   is blocked on designing that pool.
8. Deferred: art-heavy meta content (backs/variants/titles/ghost plates); Chinese HTML companion of this
   doc (on demand).
9. SETTLED 2026-12-08: loss XP 0.25, slope 0.5, graded performance XP, pack size by pick index, one row
   per pick; per-run pick cap stays REMOVED. Re-tune with a scratch simulator first.
10. Run-ends with no pack (19% at 65%): the settle bar + no-pack state carry them (plan S1).
11. Endless mode: SUPERSEDED 2026-12-08 - the escalation lives inside every run (6.3), which is now
    SHELVED itself (2026-12-13).
12. SETTLED 2026-12-08, REVISED 2026-12-11, REVISED 2026-12-21: meta purchases cost a pick; XP-gain
    supply is MIXED (fixed G10 grant + pool continuation); the run-16 milestone is retired. The 12-21
    revision turned the G10 fixed offer into a FREE fixed unlock card - pool purchases still cost a pick.
13. Gold pack label: **✦✦✦ SETTLED 2026-12-13** (the mark IS the contract); no separate name.
14. Milestone unlock display: an "unlock tile" rides the run-end's first PACK reveal; every rung
    announces incl. G1. IMPLEMENTED 2026-12-21 (14 cards after the G5 addition + a no-pack unlock scene; same card back as
    the upgrade tiles - the old "distinct back" and "ceiling-only rungs implicit" ideas are superseded).
    AMENDED 2026-12-26: at most `MetaConfigSO.fixedUnlockOfferCap` (default 3) due tiles per settlement.
15. Matching x XP coupling: WEAKENED by graded XP (13).
16. Small Rare-dense packs (遗言 4/7, 强化反应 1/4, BelieverExile 6/14) are a cheap Rare rush - watch.
17. Tools: the simulator lived in the archived economy prototype; new models must be checked in.

## Appendix A - Superseded mechanics (do not revive without a new ruling)

- **Hearts + early stop (6 wins / 3 hearts)** and the **endless [继续] offer**: superseded by the fixed
  battle ladder (6.3).
- **G20 double pick**; **runway = pack size x picks**: superseded by the XP bar.
- **Pack tier system (gold/blue per directed pack, g x p_gold)**: superseded by the standalone gold pack
  (5).
- **Standing directed pack / lane picker / 100% directed from G2**: superseded by the probability row
  (4.6) and by "pick a lane by picking the pack".
- **Family Commons inside lane packs** (default pool 17, pull pool 96): reversed 2026-12-05 - every
  Common is default-open.
- **Per-pack / random-target probability upgrades**: dropped in favor of the global p upgrade (4.7).
- **Post-graduation meta sink** (HP+/funds+/refresh/K4 gated after graduation): proposed and deleted
  2026-12-13; all upgrades are in-run (8).
- **Ceiling rungs 13/14 as meta cards**: reverted to the fixed ladder the same day (7).
- **Face-up single meta card, no flip** (12-05/12-09): superseded by the 升级 pack kind (8).
- **K 3->4 as a purchasable upgrade**: moved to the fixed ladder at G8 (6.1).
- **Enemy-deck packs / saved decks**: deferred whole (9).

## Appendix B - Historical numbers

- 15.1 first-pass (2026-12-05, retired grammar): 100% directed from G2 + standing pack, 300 trials -
  graduation 27 for every policy, anchor lane 6.1%-Rare flow trade-off. Table retained in the archive
  copy; the grammar no longer exists.
- 15.2 first pass (2026-12-05, scratch model, 2000 trials/row): 50/60/70% -> 35/28/24 runs, no-pack
  36/25/15%, picks 2.1-2.8 in the first three runs. Superseded by 15.1's current numbers.
- 2026-12-08 rhythm pass (archived simulator): 31/24/19 at 55/65/75, first-run picks 2.1, no-pack 19% at
  65%, mid-window 22/56/22.
- 2026-12-11 mixed-supply recalibration: graduation medians 32/24/19 (55% tier +1 vs the dual-milestone
  baseline), no-pack 31/19/11%, mid-window 19/56/25.
- Full tables: `docs/archive/OuterLoop_MetaProgression_Design_2026-11-28.md` (verbatim history).

## Appendix C - Decision log (newest first)

**2026-12-26 (Rare throttling Route 1 - user ruling, implemented)**
- Problem confirmed by measurement: under pure card-pool randomness Rare arrival is driven by 25 R vs
  56 U share plus `p`/`q` acceleration, so Rares outpace U and finish before U (all-R graduations land
  ~5-6 games earlier than all-U at q=.13 / uniform fill). User accepted that players may still have
  uncollected Rares left after finishing all U cards ("u卡收集齐后还剩金卡").
- Ruling: Route 1 only — `goldChance` .13 -> **.09**, new `MetaConfigSO.directedRareWeight` (**w_dir**
  = **.2**) on the Directed kind slot only, and `MetaConfigSO.rareFillWeight` (**w_fill**) = **.2** on
  global fill slots (U = 1). Rejected Route 2/3 (U-gating `AvailableKinds`, which made graduation
  contingent on a U-gate trigger and did not beat the 0U-kind dynamics cleanly).
- Kept contracts: Gold guaranteed Rare slot stays uniform Rare (✦✦✦); global fill stays un-laned;
  `AvailableKinds` NOT U-gated; fallback when a slot's candidates are all Rare (0U kind) is uniform
  Rare (never out-of-kind, never smaller pack).
- Design doc updated: top amendment block, §4 rules 1/6/7, §5 contents/rate knob, §6.1 G2 row.
  `tools/meta_pack_sim.py` updated with `directed_rare_weight` and live `rareFillWeight` defaults.
- Measured after Route 1 (`tools/meta_pack_sim.py`, policy `gold_dir_mixed`, win_mode `curve`, N=3000):
  U56 median **29** (p10-p90 26-32), R25 median **33** (p10-p90 30-36, <=G20 0.0%), All-81 median **33**
  (p10-p90 30-36); at U completion **95.2%** of careers still have uncollected Rares (mean **4.96** R left,
  matching "U 集齐后还剩金卡") and P(R finished strictly before U) = **0.2%**. Initial Mixed pack E[#R]
  drops from 0.627 -> 0.164 (size 2) and 0.931 -> 0.258 (size 3) vs uniform `w=1` fill. Verified in Unity
  EditMode: 74/74 tests across MetaRollService / MetaClaimGating / MetaSettle* / UtilityAvailability /
  MetaFixedUnlockCatalog pass.

**2026-12-26 (fixed-unlock per-settlement presentation cap - user ruling, implemented)**
- A settlement offers at most `MetaConfigSO.fixedUnlockOfferCap` due fixed-unlock tiles (`BeginSession`
  slices `Due(G, obtained, cap)`; default 3 in code and `MetaConfig.asset`; `<= 0` = unlimited). Cap applies
  AFTER filtering already-obtained ids so obtained rungs never eat batch slots. Leftover/unobtained rungs
  need no ledger - they stay un-obtained and appear first in the next settlement's `Due`. The `autoClaim`
  bypass (no UI) still records all due rungs so headless runs never strand unlocks. Motivation: with the
  G backfill cancelled, a G20 save with empty `fixedUnlocks` would otherwise mount 13 tiles on one spread.

**2026-12-26 (implementation rulings on FTUE pacing & fixed-unlock claim gating - implemented)**
1. Backfill cancelled: NO one-time `Games <= concludedRuns` merge into `fixedUnlocks` (reverses item 1 of
   2026-12-22 below). Old saves with unclaimed rungs get them listed again via `Due(G)` and must claim them
   once to activate. Cloud `fixedUnlocks` union merge already keeps devices consistent.
2. 5A local persistence: `MetaSettleSession` (rows, claims, `CurrentPick`, `FixedUnlockIds`, frozen
   `ActiveSnapshotIds`) is serialized into `meta_progress.json` as `pendingSettlement` and survives
   process exit / shop re-entry. `ClaimPick` never clears it; only `Exit()` (player pressing 开始新局)
   commits cloud settlement, nulls `PendingSettlement` on disk and calls `ResetRunForNewRun()`. Settle
   screens never auto-`Exit()`. Resume re-mounts only unclaimed packs and still-unobtained fixed tiles.
3. First-run XP: `gradeOverflow = 1.0` chosen over 1.25; no per-run pack cap, no threshold change, no
   owed-pack ledger. Directed odds .30 / .10 / .50 confirmed.
4. FTUE matching ("do it first, inspect the data"): `TargetOffsetForRun` (-512, w .25/.50/.75 ramp,
   authored curve at r>=7) PLUS `ftuePreferWeakest` (two weakest `EffectiveRating` candidates, second
   prefers another uploader, `ftueBandRelaxation` 99) during r1-3. Telemetry in
   `persistentDataPath/meta_pacing_log.jsonl` (`ftue_slate`, `ftue_battle_result`). Live prod pool audit:
   78 unflagged ghosts, all `uploader_mmr` 1048-1106 -> Elo expected win rate 43-60% at -512. Supply
   reinforcement (official weak baseline decks / low-MMR pool) remains an open user decision.

**2026-12-22 (FTUE win-rate band, claim-gated fixed unlocks, directed odds, first-run XP - implemented 2026-12-26 subject to the 2026-12-26 amendments above)**
1. Fixed unlock activation: due(G) only decides what the settlement offers. Every numeric gate reads
   `progress.fixedUnlocks`; settlement rows use a snapshot frozen before any due tile is claimed, so a
   tile claimed this settlement takes effect from the next settlement. This supersedes the 2026-12-21
   "numeric effects still auto-activate by G" ruling. ~~Old saves get a one-time backfill from G~~ (CANCELLED 2026-12-26).
2. Directed pack probability: `directedChance` .75 -> .30, `directedPerTier` .125 -> .10,
   `directedCap` 1.0 -> .50. Conditional-on-non-gold semantics and `goldChance` .13 stay.
3. FTUE matching: "win rate" is per-battle Elo expected win rate. Account runs 1-3 use offset -512
   (95.0%); runs 4-6 mix the target with the authored curve by w = (run-3)/4 (w .25/.50/.75); run 7+
   is the authored -147 -> +35 curve. Only the target offset changes; run shapes are unchanged.
   Actual win rate depends on candidate supply and must be validated by telemetry before rollout.
4. First-run XP: `gradeOverflow` 2 -> 1. 4-0 = 4 XP, crossing cumulative thresholds 1/2/4 = 3 packs
   (6 cards); 3-1 and 2-2 give 2 packs; thresholds and other multipliers unchanged. No per-run cap
   or owed-pack ledger (rejected). Failure compensation is recorded as a future option only.

**2026-12-20 (utility target gating; user ruling)**
1. A utility card that references a rarity/tag group is open/offered only when every named group has at
   least `MetaConfigSO.utilityStableTargetMin` unlocked stable targets; default 5, configurable, 0=off.
2. Stable targets exclude utility passives, start cards and system meter cards. Owned utilities are
   grandfathered. Same-pack completion counts; packs that cannot complete a dormant utility never show it.
3. All surfaces share the gate: default-open filter, meta roll kinds/gold/graduation, shop pool and
   pipeline defence, and compendium (`待激活` + progress). Default open becomes 30 Commons initially.
4. Reward candidacy = not yet unlocked, not "not in `owned`". Default-open Commons stay out of
   `owned`; `Materialize` skips every unlocked card, and graduates once no pack reward candidate is
   left. Commons are never pack rewards (a pending one auto-opens at its threshold).
   `CanOffer` / `HasUnowned` were renamed `IsPackRewardCandidate` / `HasRemainingPackRewards`.

**2026-12-15 (slot curves combined; user ruling)**
1. Deck slots AND upgrade slots read one combined curve: base 2 + milestone grants (G4 / G8, the
   run-shape ladder) + per-battle growth (KEPT at 1 per session) + meter purchases, clamped to the
   tiered ceiling. Supersedes item 5 of 2026-12-13 ("free growth zeroed") and the 12-13 §7 split.
2. Ceiling: asset base 10, +1 at G4 / G6 / G10 / G20 (`PhaseManager.slotCeilingGames`), written on
   the live ceiling IntSOs at every shop entry. The settle visit grades the concluded run; the
   settle exit grades the new run.
3. Starter deck is 2 cards (`PlayerDefaultDeckRef`), so a fresh account opens 02/02 - the same free
   slots per shop as the old 03/03 on base 3. The starter deck and the base move together
   (`SlotGrowthRuleTests.Production_DefaultDeckFitsTheSlotsAFreshAccountIsGranted`).
   Superseded on the list shape by the 2026-12-29 starter-fill note above: `PlayerDefaultDeckRef`
   now holds 1 template card expanded to `deckSize`.
4. The Do-NOT "deck slots as free gifts" is amended: the per-battle free growth stays in the engine.
5. Meter cards stay purchasable IN-RUN (user ruling 2026-12-15, "计量卡可局内购买"): the deck-slot
   card and 添龛 are shop offers as before; the tiered ceiling is what caps them.
6. The Upgrades panel can draw every granted slot: `ShopUXManager.utilityPanelMaxSlots` 9 -> 14
   (code default and the GameScene value). The deck band has no such cap - it wraps by `objPerRow`
   (3), so 13-14 deck slots are a fifth row on the scrolling page.

**2026-12-13 (meta roster final)**
1. Sink DELETED; every upgrade is in-run (8).
2. A meta offer is the 升级 PACK: face-down stack of 2, standard flip flow; a lone remainder is a
   1-card pack.
3. Roster: XP gain 2, directed upgrade 2, starting HP+ 3 (+2), starting funds+ 3 (+2), income+ 3
   (+1 payday), offer-row refresh 1 - 14 slots / 7 packs, all caps as tunable data.
4. K 3->4 = fixed unlock at G8 (adds choice, never cards; row hit 27.1% -> 34.4%).
5. Upgrade slots mirror the deck curve: start 2, +1 at G4/G8, free growth zeroed, ceiling 10 -> 14.
6. Ceiling 13/14 stay on the fixed ladder (G10/G20).
7. Gold pack: G2, q = 0.13, button ✦✦✦ (both knobs).
8. Saved enemy decks: OUT of this phase (9 deferred whole).
9. Graduation baseline: LEFT OPEN (15.1); post-target escalation: SHELVED (6.3).

**2026-12-11**: XP-gain supply MIXED (fixed G10 4th slot + pool continuation, XP priority); run-16
milestone retired; win multiplier reads the purchase count. **12-09**: settle mode replaces the +2H
pack page. **12-08**: fixed battle ladder + graded XP + slope 0.5; XP upgrade = two purchases each
costing a pick. **12-06**: per-run pick cap removed. **12-05**: all Commons default-open; directed
unlock at G1 (p=0.75); gold as a standalone kind; 10 directed kinds; XP bar replaces scheduled picks;
face-up meta card (later superseded). **11-29**: initial design - double pick at G20, deck curve
option B, abandoned runs grant nothing.
