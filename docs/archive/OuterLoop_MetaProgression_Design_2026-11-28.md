# Outer Loop & Meta Progression - Design of Record

> **ARCHIVED 2026-12-13 - not normative.** The current, single-source design lives in
> `docs/OuterLoop_Design_Of_Record.md`. This file is the historical record as of the 2026-12-13
> archive point (revision logs intact, superseded mechanics included). Do not implement from it.


> Status: design of record, not implemented. Supersedes the 2026-11-28 Chinese draft (same file).
> Revision 2026-12-05 (user rulings; the second pass supersedes the first): every Common is default-open
> again (pull pool 81); 10 directed pack kinds appear through a FIXED unlock at G1 (base probability
> 0.75); meta upgrades are GLOBAL (+0.125 per purchase); the meta card is one face-up card; pack picks
> are granted by an XP bar instead of "1 per run + double pick at G20"; endless mode is the declared
> direction. Values marked "proposed" are assistant defaults the user has not confirmed (16.9).
> Sections 1-6, 8, 9, 12-17 were updated; 15.2 carries the first-pass numbers of this scheme.
> Revision 2026-12-05/06 (economy review pass; decision log at the end of 17): gold is a standalone
> pack kind offered from G2 (5), the directed unlock sits at G1, the per-run pick cap is removed (6.2).
> `tools/archive/outer_loop_sim.py` still models the retired grammar.
> Revision 2026-12-08 (rhythm pass; decision log at the end of 17): the run shape becomes a FIXED battle
> count (ladder 4/7/10 battles, win targets 2/4/6 - no hearts, no early stop) and the endless escalation
> is pulled into every run (-10 points/battle after the win target, 6.3). Pack picks are graded by
> performance: overflow wins (>= target+2) x2 / on-target x1 / below-target x0.5. The XP curve is fixed
> at slope 0.5 and the XP-gain upgrade is settled as TWO purchases (runs 10/16, +50% each -> x2 total),
> each costing one pick (16.9/16.12 closed). Tuning instrument: `docs/demo/OuterLoopEconomyDemo.html`
> (self-contained simulator; baseline at 65% combat winrate: graduation 24 runs, p10-p90 21-27).
> Revision 2026-12-11 (mixed XP supply; supersedes the run-16 milestone): purchase #1 keeps ONE fixed
> offer at the run-10 settle (an extra 4th slot, K+1); every purchase not yet bought supplies from the
> meta pool from then on (XP priority over the directed upgrade, per-pick pool hit ~27%; a skipped G10
> offer falls back to the pool - x2 stays reachable). Recalibration (corrected model, 12-11 review:
> the win multiplier reads the purchase count, never a calendar cut): graduation medians 32 / 24 / 19
> (55% tier +1; 65/75% unchanged); no-pack run-ends 19% unchanged at 65% (mid-window zero-pack
> 22% -> 19%). Same instrument, see 6.2 and 17.
> Revision 2026-12-13 (meta-card roster SETTLED; docs only, nothing implemented): the roster is
> IN-RUN only and a meta offer is the 升级 pack (two upgrade cards, standard flip flow) - XP x2,
> directed upgrade x2,
> starting HP+ x3, starting funds+ x3, income+ x3, offer-row refresh x1 (14 slots / 7 packs), all caps
> as tunable data. The post-graduation sink was proposed and DELETED the same day; ceiling rungs 13/14
> stay fixed (G10/G20); K 3->4 is a fixed G8 unlock; upgrade slots mirror the deck curve (8). Whole
> roster: +7 / +3 / +2 runs at 55 / 65 / 75%.
> Sources: Miro "outer loop" frame reasoning chain; 2026-11-27/29 design iterations with Monte Carlo validation
> (script now in-repo: `tools/archive/outer_loop_sim.py`, pool spec `tools/outputs/outer_loop_pool_spec.json`).
> Adversarial review 2026-11-29 (glm-reviewer): 4x P1 / 10x P2 / 3x P3 findings - all addressed in this revision.
> Related: `server/onedeck-api` (matching + unlock state), `ShopManager` (shop binding, pipeline untouched),
> Notion 4.0 DB (lane taxonomy, snapshot in `tools/outputs/notion_40db_rows.json`).

## 1. Goals

- Increment-like outer loop: every concluded run feeds the XP bar and most run-ends grant a new pack
  choice (6.2); the feeling of growth pulls the next run.
- Root problem being solved: pure randomness produces "a bit of everything, nothing complete". Every random
  step is structured (pack rule / rarity tiers / milestones) so the player always has a foreseeable build direction.
- Graduation around 27-30 runs for the median player. Since 2026-12-05 the pace is set by the XP curve
  (6.2), not by a fixed runway, so it varies with results: first-pass median 35 / 28 / 24 runs at a
  50 / 60 / 70% combat win rate (15.2).

## 2. Definitions & Run Accounting

- **Run ("局")** = one `PhaseManager` run, concluded by `victory` (winCon reached) or `defeat` (hearts exhausted).
  Endless mode (6.3) would let a run continue past the 6th win - open.
  A run spans multiple combats; `session` = combat index inside the run (existing depth axis, unchanged).
- **Milestone counter** = concluded runs only.
  - `games_played` += 1 **only** via `/api/runs` with `result in {victory, defeat}` (never `abandoned`).
  - `attack_wins` and MMR update **only** via `/api/matches/report` (per combat, as fights complete).
- **Abandoned runs** (player quit or disconnect, `result = abandoned`): no milestone credit, **no XP and therefore no pack** (6.2),
  combats already fought keep their match reports (MMR already counted - quitting cannot retract fought losses).
- **Quit-to-protect-rating**: bounded and self-disciplining by design. Per-combat MMR means a quitter avoids only
  the remaining ~1 likely loss of a 3-heart run, while forfeiting the run's XP - XP buys every pack
  (6.2), so systematic quitting is strictly slower progression. MMR is hidden, so there is no
  social incentive to protect it. Monitoring: track per-player abandon rate server-side; optional future lever
  (abandoned run reports one MMR loss) deliberately NOT in v1 because it punishes disconnects.

## 3. Core Economy: No-Repeat Unlocks

- Playable pool = **113 cards** (`ShopPoolRef` -> `Assets/Prefabs/Cards/4.0`, excluding `-1_Test` and
  `_Default cards`): 32 Common / 56 Uncommon / 25 Rare.
- **Default-open = every Common (32)**: 22 combat Commons (7 mechanic-tagged + 15 family) + 8 utility
  Commons + 2 system meter Commons. Ruling 2026-12-05 (second pass); it reverses the 2026-11-29
  "Commons not fully default-open" rule. Reason: with only 7 combat Commons the first shop showed none
  of the four families. Consequence: **packs never contain a Common** - every unlocked card is an
  Uncommon or a Rare.
- **Pull pool (81)** = 56 U + 25 R.
- **No-repeat rule**: owned cards never reappear. Capacity (proposed, 6.2): picks 1-5 open packs of 2
  cards, every later pick a pack of 3 - 29 picks cover the pool (10 + 24 x 3 = 82).
- **Picks are earned, not scheduled**: a run-end grants one pick per XP threshold the run's results cross
  (6.2), so graduation is a distribution. First-pass model (15.2): median 28 runs at a 60% combat win
  rate (p10-p90 = 25-31), 35 at 50%, 24 at 70%.
- A meta purchase costs a pick (8). The aggregate is cheap because the supply cadence caps how
  many are ever offered: the full 14-slot in-run roster measures +7 / +3 / +2 runs at 55 / 65 /
  75% (8).
- After graduation all packs retire; pool growth via content versions is the only continuation
  (+15-20 cards per set; re-tune the XP curve with each set).

## 4. Unified Pack Rule

**Every pack = 1 directed slot (from the pack's directed pool P) + (size-1) global mixed slots.
The directed pool P is the only thing that distinguishes pack kinds. Packs contain no Commons (3).**

| Pack kind | Directed pool P | Cards (U/R) | Notes |
|---|---|---|---|
| Family pack, 4 kinds | every non-Common card carrying the lane's family tag(s) | ReviveAwaken 23 (18/5), BelieverExile 14 (8/6), Curse 19 (14/5), Grave 18 (14/4) | lanes are unions: 复活∪苏醒, 信徒∪放逐, 诅咒, 埋葬 (14) |
| Mechanic pack, 5 kinds | every non-Common COMBAT card carrying the tag | 遗言 7 (3/4), 强化 8 (5/3), 强化反应 4 (3/1), 多次攻击 5 (3/2), 被动 17 (9/8) | utility cards are never members of the 被动 pack |
| Utility pack, 1 kind | the 11 non-Common utility cards | 11 | supersedes "utilities ride mixed slots only" |
| Enemy-deck pack | saved deck's cardTypeIDs (see 9) | - | DEFERRED beyond v1 (2026-12-13; was: from G8, once a deck is saved) |
| Gold pack | every unowned Rare (wildcard, not lane-bound) | - | directed slot guaranteed one Rare; normal capacity; live from G2 (6.1); retires when all Rares owned |
| Pure-mixed pack | none | - | the baseline offer |
| Meta pack (升级) | two upgrades from the roster (8) | - | a pack kind like any other: face-down stack of 2, same flip ritual, see 8 |

Rules and corollaries:

1. **Mixed slots draw uniformly, unweighted** (no-repeat makes this "every unowned card equally likely").
   Rarity enters the outer loop ONLY through the gold pack (5). Rarity weights stay in the in-run
   shop (`WeightOf` pipeline), never out-of-run.
2. **Pure-mixed packs never leave the row.** They are the baseline offer before and after the fixed
   unlock: any offer that is not directed, and every offer while no directed kind can be filled.
   **The row is never empty while the pool holds cards.**
3. **Exhausted kind -> that kind is never rolled.** A directed slot that cannot be filled becomes a
   pure-mixed pack. Full graduation retires all packs until a content version injects new pools.
4. **No-repeat inside a pack and across one run-end**: directed slot and mixed slots never produce the
   same card within one pack (the existing `RollWeighted` is with-replacement - the pack builder must
   dedupe against its own draft), and the picks of one run-end never share a card: each pack is
   materialized at claim time against the then-current unowned set.
5. Adding a future pack type = defining one new P (e.g. expansion-set pool). Nothing else changes.
6. **Grammar (2026-12-05 second pass; 2026-12-05/06 review pass; K=4 from G8, 2026-12-13)**: every pick rolls a fresh row of K=3
   offers (proposed). Each offer is a GOLD PACK with probability q, else a directed pack with probability
   p, else a pure-mixed pack; a directed offer rolls its kind uniformly among the 10 kinds that still
   hold unowned cards, at most one pack of a kind per row (gold included). **p = 0.75 from G1** (no
   pure-mixed-only lead-in); **q goes live at G2** (5) at **q = 0.13** (SETTLED 2026-12-13; knob).
   There is no standing pack.
   The pack shows its kind; the player picks a lane by picking the pack - the settle page offers no lane
   switching.
7. **p is GLOBAL**: the meta upgrade (8) raises it by +0.125 per purchase, capped at 1.0 (two purchases
   from the base). Per-pack and random-target upgrades were considered and dropped in favor of it.
   **q is a global rate knob** (5) and is not purchasable.
8. Measured consequence (15.2): with 10 kinds a big lane's own pack supplies only ~31% of its cards
   (mixed slots ~55%, other directed packs ~14%). The directed slot accelerates; the mixed slots feed.

## 5. Rarity: The Gold Pack (replaces the pack-tier system; 2026-12-05/06 ruling)

The 2026-11-29 pack-tier system (gold/blue roll on every directed pack, knobs g x p_gold) is RETIRED.
Gold is now a standalone pack KIND:

- **The gold pack**: normal capacity (2 cards for picks 1-5, then 3); its DIRECTED SLOT is guaranteed
  one Rare, drawn uniformly from all unowned Rares (the 25-Rare wildcard pool, not lane-bound); the
  remaining slots draw mixed (natural U/R). The ✦✦✦ mark is the contract: the pack must contain a Rare.
- **Lifecycle**: live from G2 (6.1); retires permanently once all 25 Rares are owned. At most one gold
  pack per offer row (the same-kind rule, 4.6).
- **Semantics split**: gold pack = rarity accelerator (fast, wildcard); directed packs = lane progress
  (targeted, natural rarity); pure-mixed = filler. None competes for the others' definition.
- **Single knob**: the per-offer appearance probability q (SETTLED at 0.13, 2026-12-13) is the only Rare
  throttle. q ~= 0.13 reproduces the old g x p_gold front-load (~11 career Rares ahead of the natural
  stream). q is global and NOT purchasable - the meta upgrade raises p, not q (4.7).
- Presentation: ✦✦✦ on the gold pack only; plain directed packs carry their kind name without a rarity
  mark; pure-mixed packs are unmarked. When the UI pass happens: colors from `GameColorPalette`
  (ColorSO single source); the star may reuse the card-face glyph (NotoSansSymbols2 SDF, the only font
  in the project containing it; ruling 2026-11-29, `plans/plan-outer-loop-uiux-2026-12-04.md`).
- Rarity weights stay in the in-run shop (`WeightOf` pipeline), never out-of-run - mixed slots and the
  wildcard draw stay uniform.
- Player strategies remain viable: chase takes gold + directed packs; focus may skip golds - no-repeat
  guarantees every card is pulled exactly once, so all 25 Rares arrive by graduation anyway and gold
  only reshapes WHEN they arrive.

## 6. Progression: Fixed Unlocks + XP Bar

### 6.1 Milestone ladder (games-driven, not purchasable)

Strength floors stay fixed unlocks by concluded-run count: every player gets them at the same game
count whatever their results. Pack-related growth moved to the XP bar (6.2).

| Games | Unlock |
|---|---|
| G1 | **Fixed directed unlock**: the 10 directed pack kinds go live at p = 0.75 - the first settle page already offers directed packs |
| G2 | **Gold pack goes live** (5) at q = 0.13 (SETTLED 2026-12-13; knob) |
| G4 | 3rd deck slot granted + deck-size ceiling 11 |
| G6 | Deck-size ceiling 12 (pack size 3 moved to the XP bar, 6.2) |
| G8 | 4th deck slot granted + **offer row K 3 -> 4** (2026-12-13) |
| G10 | Ceiling 13 |
| G20 | Ceiling 14 (the double pick was removed 2026-12-05 - picks are XP-driven) |
| ~G28 | Graduation (state, not an unlock; median of 15.2) |

- The post-run stats panel is a BASIC FEATURE, default-open from the start - not a ladder rung
  (2026-12-05 ruling; the G15 rung is removed).
- The former "G12 rare guarantee" beat is retired and no longer displayed - replaced by the gold pack
  (5), live from G2.
- Numbers are knobs. Pool growth (+15-20/set), this ladder and the XP curve are re-tuned together.

### 6.2 Pack picks = XP bar (user direction 2026-12-05; parameters SETTLED 2026-12-08)

- **XP per run**, granted at run end (abandoned runs grant nothing): 1 XP per win, `loss_xp` = 0.25 per
  loss. The battle XP is then GRADED by performance against the run's win target (6.3): overflow wins
  (>= target+2) x2 / on-target x1 / below-target x0.5 - graded XP is the anti-metronome lever (12-07/08:
  it breaks the "one pack per run" cadence the XP bank would otherwise smooth into lockstep).
- **Thresholds**: pick n needs `need(n)` XP more than pick n-1, with `need(n) = 1 + floor(slope x (n-1))`,
  slope 0.5 -> 256 XP across the 31 grant slots (29 packs + 2 upgrade purchases); thresholds at
  1, 2, 4, 6, 9, 12, 16, 20, 25, ... Early runs cross several thresholds, late runs about one every
  other run - the "RPG level" pacing the user asked for. (Slope history: 0.25 first pass -> 0.45 -> 0.5;
  0.5 wins because its need steps advance one level every 2 picks evenly - 0.45's irregular 2-3-pick
  climb dug a deep dip at run 3.)
- **Grant rule (2026-12-06: the per-run cap is removed)**: a run-end grants one pick per threshold its
  XP crosses, in full - no cap, no carry state. need(n)'s growth throttles by itself: early strong runs
  hand out several packs at one settle (opening stretch only), late runs about one every other run.
- **Pack size by pick index**: picks 1-5 open 2 cards, later picks 3 - keyed to the bar, not to the
  games counter.
- **Rows**: one fresh row of 3 offers per pick.
- **Meta XP upgrade (REVISED 2026-12-11 - mixed supply, supersedes the 12-08 two-milestone ruling;
  16.12 re-closed)**: still TWO purchases, each +50% win XP (1 -> 1.5 -> 2 total) and each costs one
  pick - but the SUPPLY is MIXED: purchase #1 is offered ONCE at the run-10 settle as an extra 4th
  offer slot (K+1) on the settle's FIRST pick row, appended after the 3 slots (a zero-pick run-10
  settle never surfaces it and counts as skipped), and every purchase not yet
  bought continues to supply from the META POOL from run > 10 (#2 after #1 is taken; a skipped G10 offer
  falls back to the pool too - x2 stays reachable for skippers), with the XP card PRIORITY over the
  directed upgrade inside the pool (per-pick pool hit ~27% = 10%/slot x K=3). The run-16 milestone is
  retired. Recalibration (12-11 demo pass, corrected model - the win multiplier reads the purchase
  count, never a calendar cut): graduation medians 32 / 24 / 19 runs (55% tier +1 vs the dual-milestone
  baseline; 65/75% unchanged; 65%: p10 21 - p90 27, 55%: 27 - 37, 75%: 17 - 21); first-run picks
  1.7 / 2.1 / 2.4; overall no-pack 31% / 19% / 11% (65% unchanged vs the settled 19%); mid-window
  zero/one/two-plus 22/56/22 -> 19/56/25.
- **First-pass numbers** (15.2 + the 2026-12-08 demo re-check): at 55 / 65 / 75% combat winrate
  graduation is 31 / 24 / 19 runs (65%: p10 21 - p90 27); first-run picks 2.1; 19% of run-ends grant no
  pack; mid/late runs split 22% zero / 56% one / 22% two-plus packs. Skill spread: the weak tier ends
  at 31 runs with 12% double-pack settles vs the strong tier 19 runs with 38%. (12-11 mixed-supply
  re-check, corrected model: graduation medians 32 / 24 / 19 - the 55% tier +1; p10-p90 windows
  27-37 / 21-27 / 17-21 (55/65/75%); no-pack 31% / 19% / 11%; mid window 22/56/22 -> 19/56/25.)
- **Fairness note**: progression speed is governed by the matching win-rate target (13) and - since the
  graded XP pass - mostly by the performance grade itself; the matching lever's hold on pacing is much
  weaker than at the 2026-12-05 pass (a +5pt tilt moves graduation 1-2 runs, was ~3).

### 6.3 Run shape: fixed battle count + escalation (2026-12-08; supersedes early-stop + endless)

- **The run is a FIXED battle count** - no hearts, no early stop. Ladder (rides the G4/G8 slot
  milestones): G1-3 = 4 battles / target 2 wins; G4-7 = 7 / 4; G8+ = 10 / 6. Targets scale with the
  battle count (user principle: 4 battles -> target 2) so the early tier is gentler AND reaches its
  overflow zone (target+2 = 4 wins = a perfect early run) instead of being permanently half-rate.
- **Escalation (endless pulled forward)** - SHELVED 2026-12-13 (no MMR axis on the server yet;
  revisit with matching): once the target win lands, opponent strength ramps -10
  points per battle (floor 20%) for the remainder of the run. XP is NOT multiplied past the target -
  the escalation is a difficulty curve, self-limiting overflow. The old endless [继续] offer and its
  voluntary-stop requirement are superseded: with a fixed length there is no stop decision and no trap.
- **Target semantics**: the win target is the grading boundary (6.2 graded XP), the escalation start,
  and the settle-page grade line (below / on / overflow target). It does NOT set run length (the battle
  count does) and does not pass/fail the run - there are no lost runs, only win counts.
- **Ladder axis**: battles - target = overflow room (2/3/4 across the tiers) - the run shape ladder now
  opens the per-run outcome range progressively; a wide-overflow variant (4/8/12 battles, same targets)
  is kept in the demo as the burstier alternative (needs a steeper threshold slope to match graduation).
- Superseded 2026-12-05 endless text kept for the record: [continue] after the 6th win until the hearts
  were gone, -6 points/battle, x1.5 XP past the 6th; first-pass effect moved 28 -> 24 runs at p = 0.6.

## 7. Deck-Size Curve (in-run)

- Start: **2 deck slots**; granted slots at G4 (->3) and G8 (->4) - both FIXED unlocks. Ceiling
  starts at **10** and rises on the fixed ladder: G4 -> 11, G6 -> 12, G10 -> 13, G20 -> 14. Slot
  grants and ceiling raises stay separate knobs; nothing in this curve is purchasable (the 2026-12-13
  attempt to move 13/14 into the meta sink was REVERTED the same day by the user).
  Today's engine values (the delta v1 has to close, verified 2026-12-13): `PlayerDeckSizeRef`
  starts at **3** (`valueOg` 3), `deckSizeGrowthPerStep` adds **+1 per session** free, and
  `MaxDeckSizeRef` caps at **12** - so v1 shrinks the start 3 -> 2, zeroes the per-session growth
  and moves the ceiling onto the 10 -> 14 ladder.
  (Doc mismatch fixed here: the old sentence put the 13 rung at G8, the ladder table at G10.)
- **Prerequisite implementation items**: the starter deck must shrink from 3x ZOMBIE to 2 cards
  (`PlayerDefaultDeckRef` - 3 occupying slots at a 2-slot cap would deadlock the first shop), and the
  per-session free growth must be zeroed (`deckSizeGrowthPerStep` / `sessionsPerDeckSizeStep` in
  `ComputeDeckSize` - slot growth moves to milestones; leaving it on would re-create the "free slots"
  channel this design removes).
- **Upgrade slots mirror this curve exactly** (user ruling 2026-12-13): `upgradeCap` starts at **2**,
  +1 at G4 (->3) and G8 (->4); `upgradeCapGrowthPerStep` goes to **0**; `maxUpgradeSlots` rides the
  same ceiling ladder as `maxDeckSize` (G4/G6/G10/G20 -> 11/12/13/14). Today: cap 3, +1/session
  free, ceiling 12 - so the same three deltas (start, free growth, ladder) apply to both axes.
- The ceiling is the unlock axis; filling slots still costs in-run money (meter-card pipeline untouched) -
  non-buyers simply stay at their granted slots.
- In-run retuning required (does not affect outer-loop math): shop economy absorption (2-4 fewer purchases
  per run early), `fatigueRevealThreshold` / `overtimeRoundThreshold` rescale to smaller decks.
- Version transition: this change ships with a game-version bump - old 12-card-era ghosts retire via the
  existing `decks.game_version` filter (expected: new-version ghost pool starts near-empty, early players
  fall back to the local default pool - accepted for launch); Infinity L0 budget guard is reveal-count
  based, smaller decks are strictly safer.

## 8. Meta Cards (functional side-grades)

- Meta is a PACK KIND like any other (user ruling 2026-12-13, superseding the face-up single card):
  the 升级 pack sits in an offer slot as a normal face-down card-back stack of 2, is opened with the
  same spread-and-flip ritual (every card flipped before [确认]), and its two card faces show the
  upgrades granted. Taking it consumes the pick and applies both effects immediately instead of
  adding cards to the deck - the ONLY behavioural difference, not a UX one. When one purchase of the
  roster remains, the pack degrades to a single card.
- Supply: the ONLY way an upgrade enters a run is by taking a pick away from cards. Cadence SETTLED
  12-11 at 10%/slot = 27.1%/row at K=3; from G8 the row is K=4 (34.4%). The pool opens strictly after
  the run-10 settle (run > 10).
- Roster - IN-RUN ONLY; the post-graduation sink was DELETED 2026-12-13 (user), and every cap ships as
  TUNABLE DATA (a config asset), never hardcoded:
  - XP gain [2]: +50% win XP each (1 -> 1.5 -> 2); #1 is offered ONCE at the run-10 settle (extra 4th
    slot on the first pick row), #2 comes from the pool; the multiplier reads the purchase count,
    never a calendar cut.
  - Directed upgrade [2]: +0.125 offer directed probability each, cap 1.0 (base 0.75).
  - Starting HP+ [3]: +2 max HP each - ADDITIVE INPUT to `UtilityShopBonus.ComputeHpMax` (the shop
    recomputes hpMax on enter/buy/sell, so a one-shot write is overwritten).
  - Starting funds+ [3]: +2 purse each, applied after `purseRef.ResetToDefault()`.
  - Income+ [3]: +1 to the per-shop payday each (`ComputePayday` input; base `PayCheckRef` 12, which
    already grows +2/session from `incomeGrowthPerStep`).
  - Offer-row refresh [1]: re-roll the current row AND re-persist it (`open_id` revision) - a row is
    rolled once at settlement, so an unpersisted refresh would replay differently.
- Why no post-graduation pool: a purchase always costs a pick, and picks are the only card source, so
  in-run upgrades delay graduation - that delay was the sink's whole reason to exist. With 2-card
  packs the whole roster fits the same budget while staying visible for the whole progression, so the
  sink was dropped (post-graduation picks now have no meta target; accepted).
- Measured (economy demo core, per-trial seeds, medians at 55/65/75%): 14 slots = 7 packs read
  **42 / 29 / 22** runs against **35 / 26 / 20** for the XP+directed pair alone (+7 / +3 / +2). At 65%
  the average player buys HP 2.66 / funds 2.36 / income 1.59 / refresh 0.53 of their caps; the sim
  clamps the row hit at 27.1% throughout, so G8's K=4 makes the real numbers slightly better.
- Watch: HP+ / funds+ / income+ are permanent power over the matching anchor (13) - the matching pulls
  the win rate back to target, so treat them as comfort, not progression. The sim cannot see that
  feedback (fixed p), so the true graduation cost is lower than the numbers above.
- Naming rule: account-level stats vs in-run same-effect utilities must not share names (account =
  "starting HP max", in-run card = "this run's HP max" - `IncreaseHpMax` already exists as a card).
- **Implementation hook (corrected after review)**: account upgrades must be additive inputs into
  `UtilityShopBonus.Compute` (which is recomputed from the deck on enter/buy/sell - anything injected at
  run start would be overwritten on first `EnterShop`) + `UtilityShopBonusTests` coverage.
  `GetUtilityBoardChancePercent()` is private and dormant in mixed-pool mode - removed from the hook list.
- Do-NOT list: deck slots as free gifts (grants/ceiling only, per 7), account-level upgrade-cap value
  (in-run system, would stack), rarity weights (owned by 5), out-of-run versions of UTILITY_TAG_*
  (owned by the utility pack), cross-run money (per-run economy independence), death-cheats.
- Deferred (art-heavy): card backs, art variants (pipeline exists), titles, ghost plate decorations.

## 9. Saved Enemy Decks -> Enemy-Deck Packs

> OUT OF THIS PHASE (user ruling 2026-12-13): the whole section is deferred - no save button, no
> enemy-deck pack, no saved-deck slots in v1. Kept for the record and for the return pass.

- Save: after any combat, the player may save the enemy deck (available from G1); 1 slot free, meta packs
  add slots (+1/+2).
- Enemy-deck pack (live from the fixed unlock, 6.1, once a deck is saved): directed pool P = saved deck's `decks.card_type_ids`
  intersected with **unlocked pool AND unowned** (a session-0 ghost is 3x ZOMBIE - entirely outside the
  pool; the intersection is mandatory, not optional). It occupies one of the K=3 row slots as a regular
  offerable pack type once at least one deck is saved. Tier rules identical.
- Server validation: saving requires `deck_id` to appear in the player's `match_reports.opponent_deck_id`
  (deck_id is a raw autoincrement int - without this check any deck id is saveable).
- Data source correction: deck contents live in `decks.card_type_ids`; `card_catalog` is per-card metadata.
- Known caveat: an all-Rare saved deck yields a ~92% Rare rate on its directed slot - player-curated and
  tier-gated, but uncalibrated; needs a sim pass before shipping (16).

## 10. Battle Replay (retrospective)

- Meta pack unlock: save battles to rewatch (loss review / victory memento).
- Foundation exists: deterministic combat (`RngService` four channels, per-combat `Seed_*.txt` +
  `DeterminismDigest_*.txt`). Replay = stored seed + both decks + content fingerprint, re-simulated
  deterministically.
- **Isolation requirement (review finding)**: replay must run in an isolated context (preview scene /
  headless rig) and must NEVER touch `PhaseManager` settlement, `ReportMatchResult`, `RunRecorder`, or the
  upload outbox - driving the normal flow would fabricate real matches and pollute MMR, defense records
  and run logs.
- Snapshots: `RunRecorder` does not log sells, so server-side reconstruction of per-combat deck order is
  impossible - the client must store per-combat ordered deck snapshots at combat start, with a retention
  policy (keep last N + manual delete).
- Validity: pin by **catalog content fingerprint** (the SHA1 the catalog uploader already computes), not by
  `Application.version` equality - patch bumps must not wipe replays; only pool-content changes invalidate.

## 11. In-Run Shop Binding (hard rule)

- **In-run shop pool = `ShopPoolRef.deck` INTERSECT unlocked set.** Without this the entire unlock system
  has zero gameplay effect (`ShopManager` currently passes the unfiltered 113).
- Filter location: at the `GenerateBoard` call site in `ShopManager` (filter the pool input), implemented as
  a new partial/child component per the code-placement guide - `ShopBoardPipeline` stays untouched.
- Consumers of `shopPoolRef.deck`, explicitly: `CardCatalogUploader` keeps the FULL pool (catalog upload
  must describe the whole game); `DeckSaver` / `RunRecorder` seen-pool% keep measuring against the FULL
  pool (catalog-level exploration metric, semantics unchanged).

## 12. State & Interfaces

- Tables (server): `player_unlocks(player_id, card_type_id, source, granted_at)`;
  `player_meta(player_id, key, tier)`; `player_xp(player_id, xp, picks_granted)`; `pack_opens(player_id, open_id, payload, created_at)` - `open_id`
  for idempotent commits.
- Authority (v1): client rolls pack contents, commits via the existing outbox pattern (offline-friendly);
  server validates against the catalog + no-repeat + milestone gates. Threat model is honest: server
  identity is UUID-level today (no auth), this is trust-level-appropriate, upgrade path = server-side roll.
- RNG: add `RngChannel.Meta` to `RngService` (reseeded per run-end, not per combat) - none of the four
  existing channels fits (Deck/Target/Shop reseed per combat, Setup per run reset, and pack opens happen
  after the run's Setup flow).
- Offline: unlocks cached locally, committed on reconnect, reconciled against `player_unlocks`.
- **Legacy migration**: accounts with at least one uploaded run/deck receive a one-time full unlock of the
  current 113 (they played under the free regime); brand-new accounts start with the 32 default-open
  Commons (3).
  Requires the version bump from 7.

## 13. PvP Matching

Current behavior (verified): `/api/decks/opponents` samples per-session depth, 2 random decks per band,
self-excluded, combo/flag filtered; `defense_wins/defense_losses` stored and returned but unused for
selection.

- **Hidden MMR = the matching truth** (never shown; visible layer = attack-win bands, below).
  Updates per combat via match reports; margin factor = 0.5 + winner HP remaining fraction, per-match delta
  capped (`match_reports.owner_hp` and `enemy_hp` already recorded - no new column needed for margin).
- **Asymmetric gravity is the experience-first lever**: `K_win < K_loss` (e.g. 0.7/1.3 -> equilibrium
  winrate = 1.3/2.0 = 65%). `target_winrate` is a direct product knob (60-70% band). It does not touch
  fight rules - replay determinism, digest comparability and defense-record meaning all survive. Ghost
  matches are non-zero-sum: the whole population drifts down from entry, absolute MMR is meaningless,
  relative matching is all that matters - no re-anchoring needed.
- **Entry & placement**: entry MMR 1000 with high uncertainty; `mmr_games` counts placement matches with a
  wide band until confidence converges.
- **Showcase bands** (attack wins, visible) rescaled to actual progress length (6-win runs at 65% combat
  winrate graduate fast): 0-5 / 6-12 / 13-20 / 21-30 / 31-45 / 46+ (knob).
- **Games filter as stabilizer**: prefer candidates within +-50% of the viewer's `games_played`, hard
  exclusion only above 2x (the old 3x spanned the whole 27-game ladder). Band ghosts by the
  **uploader's games snapshot at upload time** (new `decks.uploader_games` column) - otherwise old ghosts
  silently re-band as their owners keep playing.
- **Session-depth layering stays** (existing behavior).
- **Sampling**: per session band, slot 1 = favored (defense winrate closest to the viewer's recent
  winrate), slot 2 = challenge (higher defense winrate). 0/0-record decks (no defense history) default
  into the favored slot as novelty. Which metric orders the two slots: defense winrate, inside the
  MMR/games bands (MMR sets the band, defense winrate picks within it).
- Server work: `ensureColumn` players `games_played / attack_wins / mmr / mmr_games`, decks
  `uploader_games`; accumulate in `/api/runs` and `/api/matches/report`; band+stratify in the opponents
  endpoint (same overfetch-then-filter pattern as the combo check).
- Implicit win (ladder only since 2026-12-05): the milestone ladder makes deck strength a function of
  games played, so
  banding by (games, session depth) approximates unlock parity - the old "ghost unlock asymmetry"
  question is absorbed, no viewer-side filtering needed. Residual: a >2x-games veteran's ghost may still
  show unseen cards - accepted as future-content preview, and the hard exclusion at 2x keeps it rare.
- **Coupling with the XP bar (2026-12-05)**: picks are granted by XP from wins (6.2), so `target_winrate`
  is now a direct governor of progression speed (first pass: 50 / 60 / 70% combat win rate -> median
  graduation 35 / 28 / 24 runs, 15.2). Tune the XP curve and the matching target together; inside a
  games band, strong players now own more cards than weak ones.

## 14. Pack Pool Data (prefab-derived)

Source: `myTags` and rarity of the 113 card prefabs under `Assets/Prefabs/Cards/4.0` (parsed 2026-12-05;
tags and rarities are stable, display names were renamed the same day - cite IDs). Earlier Notion
snapshot: `tools/outputs/notion_40db_rows.json`; spec: `tools/outputs/outer_loop_pool_spec.json`.

- **All 32 Commons are default-open** (ruling 2026-12-05, second pass): 7 mechanic + 15 family combat
  Commons, 8 utility Commons, 2 system meter Commons (SYSTEM_INCREASE_DECK_SIZE_LITE,
  SYSTEM_INCREASE_UPGRADE_CAP). The 2026-11-29 split (15 family Commons in lane packs) is reversed.
- Family lanes are unions of family tags; every non-Common card carrying the tag is a member:
  **ReviveAwaken** (`复活∪苏醒`) 23 cards (18U/5R) - **BelieverExile** (`信徒∪放逐`) 14 (8U/6R) -
  **Curse** 19 (14U/5R) - **Grave** (`埋葬`) 18 (14U/4R). Hybrid cards carry two family tags (largest
  edges ReviveAwaken|Curse, ReviveAwaken|BelieverExile) and complete both lanes.
- Mechanic packs (combat cards only): 遗言 7 (3U/4R) - 强化 8 (5U/3R) - 强化反应 4 (3U/1R) -
  多次攻击 5 (3U/2R) - 被动 17 (9U/8R). 萦绕 and 法力 have no card in the 4.0 pool. Mechanic tags were
  "cross-cutting, not lanes" until 2026-12-05; they are pack kinds now.
- Utility pack: the 11 non-Common utility cards (all tagged 被动; never members of the 被动 pack).
- Mixed-only: 3 cards (2U/1R) carry no tag - COMBO_GRANTER, GRAVE_GIANT, BATTLE_HORN.
- Known drift at the 2026-11-29 snapshot (`tools/check_consistency`): DB enabled (113) vs prefab pool
  (113) intersected only at 110 - re-run the tool for the current state.

## 15. Simulation & Validation

Script: `python tools/archive/outer_loop_sim.py [--trials 300 --g 0.3333 --p-gold 0.75 --ladder ... --policies ...]`.
Pool spec auto-loads from `tools/outputs/outer_loop_pool_spec.json`. Deterministic seeds; pure stdlib.
15.1 and 15.2 come from scratch models that are not in the repo (16.17).

Headline results for the RETIRED grammar - 100% directed from G2 + standing pack (300 trials, ladder
G2/G6/G20, g=1/3, p_gold=0.75; kept as the baseline for 15.1):

| Policy | Graduation | Anchor lane complete | Anchor Rares in hand | Total Rares @G12 / @G20 (of 25) |
|---|---|---|---|---|
| chase (gold first) | 27 (27-27) | G25 | G12 | 11.5 / 18.3 |
| focus (standing pack only) | 27 (27-27) | G21 | G12 | 8.7 / 14.5 |
| smart (focus-first, gold-aware) | 27 (27-27) | G21 | G10 | 9.1 / 14.6 |

- Deterministic graduation: p10-p90 identical - the milestone ladder rides on a fixed runway.
- Chase vs focus: +2.8 Rares by G12 for +4 games of lane completion - the tension is real, measurable, and
  optional. Smart is never the only good answer (focus players lose little).
- Real-lane effect vs the earlier name-prefix estimates: lanes are smaller and ReviveAwaken is dominant,
  so anchor completion median moved 17 -> 21 (the biggest lane anchors more often); graduation 24 -> 27
  (96-card pool). All earlier draft numbers in this doc are superseded by this table.
- EditMode test plan (pre-implementation): seeded pack generator (no-repeat, in-pack dedupe, exhausted-pool
  pack-type exit), tier gate (gold only while unowned rares exist), milestone pure functions, shop-binding
  filter (unlocked intersect), `UtilityShopBonus` additive account inputs.

### 15.1 Retired first pass (2026-12-05): probability-gated directed packs

Superseded by the second pass the same day (15.2); kept for the record.

Scratch re-implementation, 2000 trials per row, on the real 4.0 catalog with the primary-axis lane split of
14 (lane sizes exactly 32/11/13/13). It reproduces the in-repo baseline above: focus 27 / anchor @22 /
rares 8.5/14.2 vs 27 / @21 / 8.7/14.5. Anchor lane = ReviveAwaken; p = per-slot directed probability
after the unlock; "lane hunter" takes an anchor-lane pack when offered, else any directed pack, else a
pure-mixed pack. The unlock is placed at G2 in every row purely for comparability. Rows that roll lanes apply
4.6's no-duplicate-lane rule (at most one pack per lane per row); without it the p = 1.00 rows read one
game earlier on the anchor lane (adopted G26, committed-lane reference G22), because the G20 double pick can
then take the same lane twice.

| Row grammar | Graduation | Anchor lane complete | All 4 lanes complete | Rares @12 / @20 |
|---|---|---|---|---|
| Retired: 100% directed + standing pack, focus (standing first) | 27 | G22 | G26 | 8.5 / 14.2 |
| Retired, chase gold | 27 | G26 | G26 | 12.0 / 19.0 |
| **Adopted: lane rolled at random and shown, lane hunter, p = 0.25** | 27 | G27 | G27 | 8.9 / 16.1 |
| **Adopted, p = 0.50** | 27 | G26 | G27 | 9.4 / 16.5 |
| **Adopted, p = 1.00** | 27 | G25 | G26 | 9.1 / 15.9 |
| Reference only, not adopted: lane hidden + random, p = 0.50 | 27 | G27 | G27 | 8.8 / 16.1 |
| Reference only, not adopted: every directed pack targets one committed lane, p = 1.00 | 27 | G23 | G26 | 8.6 / 14.6 |

- Graduation is 27 under every grammar: the runway is pack size x picks, independent of the split.
- Cost of the first-pass grammar: the anchor lane completed around graduation instead of 3-5 games
  earlier. Moot since the second pass (15.2: every pack completes 2-6 runs before graduation).
- Rare flow does not suffer - slightly more rares by G20 than the focus baseline, because the hunter
  takes fewer lane-locked packs. Gold packs still cannot appear before the unlock.
- Not modeled here: the extra meta purchases (unlock + upgrades), each worth ~+1 game.
- `tools/archive/outer_loop_sim.py` still implements the retired grammar; add the p-grammar and the meta
  displacement before quoting numbers for calibration (16).

### 15.2 First pass 2026-12-05 (current scheme): fixed unlock, global upgrades, XP bar

Scratch model, 2000 trials per row, real catalog with every Common default-open (pull pool 81), 10 pack
kinds (union membership), base p = 0.75, one row of 3 offers per pick, pack size 2 for picks 1-5 then 3,
XP 1 per win / 0.25 per loss (proposed), need(n) = 1 + floor(0.25 x (n-1)), no per-run pick cap (removed
2026-12-06; the first pass ran with a cap of 3 + carry), no meta purchases. "Stop" ends the run at 6 wins;
"continue" plays endless (win rate -6 points per endless combat, floor 20%, endless wins x1.5 XP). The
player hunts the ReviveAwaken pack.

| Player | Graduation in runs (p10 / median / p90) | Run-ends with no pack | ReviveAwaken / 遗言 complete | Picks per run: first 3 | late |
|---|---|---|---|---|---|
| 50%, stop | 31 / 35 / 39 | 36% | run 32 / 27 | 2.1, 2.5, 2.1 | 0.3-0.5 |
| 60%, stop | 25 / 28 / 31 | 25% | run 26 / 22 | 2.5, 2.7, 2.4 | 0.4-0.6 |
| 70%, stop | 22 / 24 / 26 | 15% | run 22 / 18 | 2.8, 2.9, 2.7 | 0.4-0.8 |
| 60%, continue (endless) | 20 / 24 / 28 | 23% | run 22 / 18 | 2.5, 2.7, 2.6 | 0.4-0.7 |
| 70%, continue (endless) | 15 / 17 / 20 | 12% | run 15 / 13 | 2.8, 2.9, 2.9 | 0.6-1.2 |
| 60%, stop, no loss XP | 29 / 33 / 37 | 33% | run 30 / 25 | 2.5, 2.5, 2.1 | 0.3-0.5 |
| 60%, stop, 2 global meta purchases offered | 28 / 31 / 34 | 31% | run 28 / 24 | 2.5, 2.7, 2.4 | 0.3-0.6 |

- At p = 0.6 every pack completes 2-6 runs before graduation (ReviveAwaken run 26, 遗言 run 22): the
  lane-completion trade-off of 15.1 no longer exists.
- ReviveAwaken's 23 cards arrive 7.1 from its own pack (31%), 3.2 from other directed packs, 12.7 from
  mixed slots. Rares in hand at run 12 / 20 (p = 0.6): 16.4 / 21.4 of 25.
- Loss XP matters: without it the 60% player needs 33 runs instead of 28.
- A meta purchase is cheap early and expensive late: 1.4 purchases (2 offered) cost +3 runs, because a
  late run yields only 0.4-0.6 picks.
- Not modeled: the XP-gain meta upgrade, the gold-pack rate q, the enemy-deck pack.
- 2026-12-06 no-cap re-check (demo simulator, `docs/demo/OuterLoopEconomyDemo.html`): graduation and
  no-pack share are unchanged (28 / 25-31, ~25% at p = 0.6); opening pacing becomes 3.3, 2.6, 1.9, 1.5,
  1.4, 1.2 in the first six runs. The table above keeps the capped first pass for the record; re-run all
  rows before fixing parameters (16.9).
- 2026-12-08 rhythm re-check (demo simulator; slope 0.5, fixed battle ladder 4/7/10 with targets 2/4/6,
  graded XP, escalation -10, two-purchase XP upgrade costing picks): graduation 31 / 24 / 19 runs at
  55 / 65 / 75% combat winrate (65%: p10 21 - p90 27); first-run picks 2.1; 19% of run-ends grant no
  pack; mid/late runs split 22% zero / 56% one / 22% two-plus. This supersedes the table above for
  parameter fixing (16.9) - the table stays for the record.

## 16. Open Items & Watchpoints

1. Playtest: the first runs draw from the 32-Common default pool (22 combat + 10 utility/system) - the
   "thin first shop" watch item is resolved on paper; confirm shelf variety in Play.
2. Playtest: quit-rate monitoring once matching ships (see 2); abandon-rate per player dashboards before
   considering any MMR penalty lever.
3. Shop economy + fatigue/overtime rescale after the deck-size curve lands (7).
4. MMR simulation before implementation: band shapes at target_winrate 60 vs 70, entry/placement
   convergence, favored/challenge slot effects on actual winrate (13).
5. DEFERRED beyond v1 (2026-12-13): enemy-deck pack calibration sim (rare-concentration caveat, 9).
6. `tools/check_consistency` pass on the 3+3 card drift (14).
7. Starter-pool content prerequisite: `StartingDeckPoolRef.deck` is EMPTY - "starting-card option" meta
   content is blocked on designing that pool (8).
8. Deferred: art-heavy meta content (backs/variants/titles/ghost plates); Chinese HTML companion of this
   doc (translation pass, on demand).
9. SETTLED 2026-12-08 (6.2/6.3): loss XP 0.25, slope 0.5, graded performance XP (overflow x2 / on-target
   x1 / below x0.5), pack size by pick index, one row per pick; the XP upgrade is two purchases costing
   a pick each. The per-run pick cap stays REMOVED (2026-12-06). Re-tune on the demo simulator first.
10. Run-ends with no pack (12-36% of runs): the settle page needs the XP bar ("X XP to the next pack")
    and a meaningful no-pack state (plan S1).
11. Endless mode: SUPERSEDED 2026-12-08 - the escalation is pulled into every run (6.3); the [continue]
    offer, the voluntary stop, and the post-6th-win stats/uploads questions are retired with it.
12. SETTLED 2026-12-08: meta purchases cost a pick (8) - in particular the XP-gain upgrade is TWO
    purchases, each consuming one grant slot (6.2). REVISED 2026-12-11: supply is MIXED - one fixed
    G10 offer (4th slot on the settle's first pick row) + pool continuation from run 11 (XP priority;
    skipped G10 falls back); the win multiplier tracks purchases, the run-16 milestone is retired
    (6.2/17).
13. Pack label: the gold pack's ✦✦✦ is settled (it IS the contract, 5); plain directed packs carry only
    their kind name, pure-mixed packs are unmarked. Still open: whether the gold pack additionally
    shows a name.
14. Milestone unlock display: confirmed in passing 2026-12-06 (user expected the tile at G1) - an
    "unlock tile" rides the run-end's FIRST PACK reveal; every ladder rung announces, including G1's
    directed unlock (supersedes the plan's old "first tile = G2" note). Details: plan S1.
15. Matching x XP coupling: WEAKENED by the graded XP pass (12-08) - a +5pt tilt now moves graduation
    1-2 runs (was ~3 at the first pass); `target_winrate` can be tuned mostly on its own merits (13).
16. Small Rare-dense packs (遗言 4/7, 强化反应 1/4, BelieverExile 6/14 Rares) are a cheap Rare rush for
    players who hunt them; watch in Play.
17. Tools: `tools/archive/outer_loop_sim.py` still models the retired grammar. The 15.2 scratch model is not in
    the repo, but `docs/demo/OuterLoopEconomyDemo.html` now embeds an equivalent simulator (1200 trials
    per scenario, fixed seed, adjustable XP parameters) - it reproduces the 15.2 headline numbers
    (graduation 28 / 25-31, opening pacing, no-pack share ~25%) and is the calibration tool going
    forward.

## 17. Decision Log (2026-11-29 rulings)

1. Double pick = G20 milestone, not a graduation reward (meaningless post-completion) - graduation 27.
   REVERSED 2026-12-05 (second pass): the double pick is removed, picks are XP-driven (6.2).
2. Deck curve option B: 2-slot start, faster slot unlocks (G4/G8), ceiling 10->14 via ladder,
   per-session free growth zeroed, starter deck shrinks to 2.
3. Docs in English; markdown nested lists may use spaces (tab would render as code blocks); Chinese HTML
   companion on demand.
4. Abandoned runs: no milestone credit, no pack; fought combats keep their reports; quit-MMR distortion
   analyzed and accepted (2).
5. Utilities stay in the pack-fed economy (Common utilities default-open, non-Common ride mixed slots).
6. Commons not fully default-open: mechanic Commons (7) + utility Commons (10) default; 15 family Commons
   join their lane packs (default pool 17, pull pool 96). REVERSED 2026-12-05 (second pass): every
   Common is default-open.

### 2026-12-05 rulings (first pass - superseded where the second pass differs)

1. Directed packs are meta-pack content: a one-time unlock plus tiered probability upgrades, both bought
   (8). The G2 "directed unlock" milestone is removed.
2. A directed pack's lane is rolled at random when it appears, and the pack shows its lane (the label says
   what the pack is). Pack contents are unchanged: 1 directed slot + (size-1) mixed.
3. The standing directed pack is retired; pure-mixed packs stay in the row permanently (4.2). The row is
   never empty.
4. The settle page offers no lane switching. Players pick a lane by picking the pack.
5. Confirm = next run: every pick is opened and confirmed before the page can be left (there is no
   "start next run" button), so the deterministic runway cannot be stretched by skipping a pick.
6. Trade-off carried by rulings 1-4: lanes completed around graduation (15.1). Moot since the second
   pass (15.2).
7. Docs first: the design docs are updated before any implementation, the HTML demo included.

### 2026-12-05 rulings (second pass - superseded where the review pass differs)

1. All 15 family Commons return to the default-open pool: packs contain no Commons (pull pool 81).
2. Family lanes are not split per tag. 10 directed kinds exist: 4 family lanes + 5 mechanic tags +
   the utility pack.
3. Directed packs appear through a FIXED unlock (the G2 rung returns); the base probability is 0.75.
4. Meta upgrades are GLOBAL (+0.125 per purchase, cap 1.0); per-pack and random-target upgrades
   were dropped.
5. A meta card is one FACE-UP card - no flip; taking it runs the pack flow without the flip -
   SUPERSEDED 2026-12-13 (the meta offer is the face-down 升级 pack with the standard flip flow).
6. The G20 double pick is removed. Picks are granted by an XP bar: wins give XP (different before /
   after the 6th win), each threshold crossed grants a pick at that run end, thresholds grow, and
   a meta card raises XP gain.
7. Endless mode is the declared direction: [继续] on the settle page after 6 wins, stronger
   opponents.
8. Docs first still holds: nothing is implemented until the user says go.

### 2026-12-05/06 rulings (economy review pass - current)

1. Ladder: directed unlock G2 -> G1; gold pack at G2 (proposed); enemy-deck packs split out and deferred
   to G8 (proposed); the stats panel leaves the ladder (default-open basic feature); the retired G12
   beat is no longer displayed.
2. Gold becomes a standalone pack kind (both readings put to the user): normal capacity with ONE
   guaranteed Rare slot - NOT the single-card reading (it stretches graduation 28 -> ~34 and breaks the
   82-card coverage math); the Rare is a wildcard drawn uniformly from all unowned Rares (not
   lane-bound). The g/p_gold tier system is retired; the per-offer appearance rate q (0.10-0.15) is the
   single Rare knob.
3. The per-run pick cap is removed (12-06): run-ends grant all thresholds crossed, no carry. Demo
   simulator check: graduation unchanged (28 / 25-31), first-run pacing 2.5 -> 3.3, no-pack share
   unchanged (~25%).
4. §6.2 inline threshold example corrected to match the formula (1, 2, 3, 4, 6, 8, 10, 12, ...); the
   example had been written at slope 0.2 while 120 XP total only holds at slope 0.25.
5. Live review/calibration surface: `docs/demo/OuterLoopEconomyDemo.html` (self-contained native SVG,
   no CDN; adjustable XP parameters, pack capacity, run shape; built-in Monte Carlo, 1200 trials per
   scenario, fixed seed).

### 2026-12-07/08 rulings (rhythm pass - current)

1. The run shape becomes a fixed battle count (4/7/10 battles, win targets 2/4/6 scaled to the count;
   no hearts, no early stop); the endless escalation is pulled into every run (-10 points/battle after
   the target, floor 20%, no XP multiplier past it). Supersedes early-stop + the endless [continue]
   phasing (6.3) - and with it the stop-trap concern.
2. Pack picks are graded by performance (6.2): overflow wins >= target+2 x2 / on-target x1 / below-target
   x0.5. This is the chosen anti-lockstep lever - it breaks the one-pack-per-run cadence the XP bank
   would otherwise smooth away. Alternatives evaluated on the demo and set aside: steeper-only thresholds
   (drought-heavy), a bonus-pick roll past the target (strong but harsher graduation), bank carry caps
   (would re-open the 12-06 cap removal).
3. XP curve fixed at slope 0.5 (0.45 rejected by feel + sim: its uneven 2-3-pick step climb dug a deep
   run-3 dip; 0.5 advances one need level every 2 picks evenly; costs +2 runs of graduation).
4. The XP-gain upgrade is settled as TWO purchases (+50% each -> x2 total), each costing one pick
   (closes 16.12); the player-side win-rate tilt anchors at +5 points (the 65% equilibrium, 13).
   REVISED 2026-12-11 - supply is MIXED: #1 one fixed run-10 offer as a 4th slot (K+1), every unbought
   purchase continues from the meta pool (XP priority over the directed upgrade; a skipped G10 offer
   falls back to the pool); the run-16 milestone is retired. Recalibration (corrected model):
   medians 32 / 24 / 19 (55% tier +1; 65/75% unchanged), no-pack 19% unchanged at 65%, mid-window
   22/56/22 -> 19/56/25 (6.2).
5. Demo surface split: the main controls hold only the current scheme (fixed-battle ladder, tilt, XP
   curve, escalation strength, graded XP); early-stop / endless / the bonus-roll alternative live in a
   collapsed contrast section, and the doc-parity config (flat 6/3 + tilt 0 + grading off) reproduces
   the 15.2 headline numbers.

### 2026-12-13 rulings

1. Saved enemy decks are OUT OF THIS PHASE (user): the save button, the enemy-deck pack and the
   saved-deck slots all leave v1; section 9 is deferred whole.
2. Meta roster tiers (in-run / post-graduation sink / out-of-v1) were a PLAN-SIDE PROPOSAL at this
   pass - SUPERSEDED by the third pass below (in-run only, 2-card packs, 14 slots).

### 2026-12-13 rulings (second pass)

1. Ceiling rungs 13 / 14 return to the FIXED ladder (G10 / G20) - the same-day sink move is reverted.
2. Gold pack: live at G2, q = 0.13, slot button reads ✦✦✦ (the mark IS the contains-a-Rare
   contract); both stay knobs.
3. Meta caps: recommended values ship as TUNABLE DATA (config asset), never hardcoded.
4. Graduation baseline: LEFT OPEN (the 31-vs-33 grant-slot gap, plan open item 15).
5. Post-target opponent escalation: SHELVED until matching exists.

### 2026-12-13 rulings (third pass - meta roster final)

1. The post-graduation sink is DELETED: every meta upgrade is IN-RUN (8).
2. A meta offer is the 升级 PACK: a FACE-DOWN stack of two upgrade cards with the standard spread /
   degrades to one card.
3. Roster: XP gain x2, directed upgrade x2, starting HP+ x3 (+2 each), starting funds+ x3 (+2 each),
   income+ x3 (+1 per-shop payday each), offer-row refresh x1 - 14 slots / 7 packs.
4. Row width K 3 -> 4 is a fixed unlock at G8.
5. Upgrade slots mirror the deck curve: start 2, +1 at G4/G8, free per-session growth zeroed,
   ceiling ladder G4/G6/G10/G20 -> 11/12/13/14.
6. Cost of the whole roster: +7 / +3 / +2 runs at 55 / 65 / 75% (fixed-p sim; the HP/funds/income
   win-rate feedback is not modeled, so the true cost is lower).
