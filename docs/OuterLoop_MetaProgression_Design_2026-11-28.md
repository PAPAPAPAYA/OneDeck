# Outer Loop & Meta Progression - Design of Record

> Status: design finalized, not implemented. Supersedes the 2026-11-28 Chinese draft (same file).
> Sources: Miro "outer loop" frame reasoning chain; 2026-11-27/29 design iterations with Monte Carlo validation
> (script now in-repo: `tools/outer_loop_sim.py`, pool spec `tools/outputs/outer_loop_pool_spec.json`).
> Adversarial review 2026-11-29 (glm-reviewer): 4x P1 / 10x P2 / 3x P3 findings - all addressed in this revision.
> Related: `server/onedeck-api` (matching + unlock state), `ShopManager` (shop binding, pipeline untouched),
> Notion 4.0 DB (lane taxonomy, snapshot in `tools/outputs/notion_40db_rows.json`).

## 1. Goals

- Increment-like outer loop: every concluded run grants a new choice; the feeling of growth pulls the next run.
- Root problem being solved: pure randomness produces "a bit of everything, nothing complete". Every random
  step is structured (pack rule / rarity tiers / milestones) so the player always has a foreseeable build direction.
- Graduation in ~27-33 runs (deterministic floor, see 3), tunable via pack capacity and pool growth.

## 2. Definitions & Run Accounting

- **Run ("局")** = one `PhaseManager` run, concluded by `victory` (winCon reached) or `defeat` (hearts exhausted).
  A run spans multiple combats; `session` = combat index inside the run (existing depth axis, unchanged).
- **Milestone counter** = concluded runs only.
  - `games_played` += 1 **only** via `/api/runs` with `result in {victory, defeat}` (never `abandoned`).
  - `attack_wins` and MMR update **only** via `/api/matches/report` (per combat, as fights complete).
- **Abandoned runs** (player quit or disconnect, `result = abandoned`): no milestone credit, **no pack**,
  combats already fought keep their match reports (MMR already counted - quitting cannot retract fought losses).
- **Quit-to-protect-rating**: bounded and self-disciplining by design. Per-combat MMR means a quitter avoids only
  the remaining ~1 likely loss of a 3-heart run, while forfeiting the run's pack - the pack is the sole
  progression currency, so systematic quitting is strictly slower progression. MMR is hidden, so there is no
  social incentive to protect it. Monitoring: track per-player abandon rate server-side; optional future lever
  (abandoned run reports one MMR loss) deliberately NOT in v1 because it punishes disconnects.

## 3. Core Economy: No-Repeat Unlocks

- Playable pool = **113 cards** (`ShopPoolRef` -> `Assets/Prefabs/Cards/4.0`, excluding `-1_Test` and
  `_Default cards`): 32 Common / 56 Uncommon / 25 Rare.
- **Default-open (17)** = 7 mechanic-tagged combat Commons (`遗言/多次攻击/强化` only: SPIKE_SKELETON_4.0,
  TWIN_STRIKER, SOLDIER_SKELETON_4.0, AVENGER_4.0, WAR_TRAINER, BLACKSMITH_4.0, LAST_GIFT)
  + 10 utility Commons (7 DB `utility` + 3 `Increase*` system cards).
- **Pull pool (96)** = 15 family Commons + 56 U + 25 R. Family Commons belong to their lane packs
  (see 14 for the lane split); non-Common utilities ride in mixed slots only.
- **No-repeat rule**: owned cards never reappear. Consequence: total runway =
  pull pool / mean pack capacity - a **deterministic** value. Capacity sequence: size 2 (G1-5, 10 cards)
  -> size 3 (G6-19, 42) -> double pick from G20 (6/game) -> **graduation at G27** (p10-p90 = 27-27).
- Each meta-pack purchase displaces a full pack (~+1 game): greedy buyers graduate ~32-33.
- After graduation all packs retire; pool growth via content versions is the only continuation
  (+15-20 cards per set keeps graduation near ~30 for returning players).

## 4. Unified Pack Rule

**Every pack = 1 directed slot (from the pack's directed pool P) + (size-1) global mixed slots.
The directed pool P is the only thing that distinguishes pack types.**

| Pack type | Directed pool P | Notes |
|---|---|---|
| Tag pack | one lane's card pool | player picks the lane |
| Enemy-deck pack | saved deck's cardTypeIDs (see 9) | unlocked at G2 with tag packs |
| Pure-mixed pack (degenerate) | none (f=0) | exists only BEFORE the G2 directed unlock |
| Meta pack | - (no cards) | pure upgrade, see 8 |

Rules and corollaries:

1. **Mixed slots draw uniformly, unweighted** (no-repeat makes this "every unowned card equally likely").
   Rarity enters the outer loop ONLY through the directed-slot tier (5). Rarity weights stay in the in-run
   shop (`WeightOf` pipeline), never out-of-run.
2. A pure-mixed pack is strictly dominated by any directed pack of the same size - it must leave the offer
   row once the directed unlock happens (G2).
3. **Exhausted directed pool -> pack type leaves the offer row** (otherwise it degrades into the dominated
   pure-mixed pack). Full graduation retires all packs until a content version injects new pools.
4. **In-pack no-repeat**: directed slot and mixed slots never produce the same card within one pack
   (the existing `RollWeighted` is with-replacement - the pack builder must dedupe against its own draft).
5. Adding a future pack type = defining one new P (e.g. expansion-set pool). Nothing else changes.
6. **Grammar (hybrid)**: offer row = K=3 random packs (tier-rolled) + one **standing directed pack**
   (also tier-rolled) appended - the standing option protects lane commitment (anchor completion @21 focus
   vs @25 without it, see 15); the random row keeps the chase-rarity-vs-focus tension real
   (rares@G12: chase 11.5 vs focus 8.7).

## 5. Rarity: Pack-Tier System (replaces the hard guarantee)

Mechanism (decided): every card pack rolls a tier - **gold** (prob g ~= 1/3, only while its directed pool
still holds unowned Rares) draws its directed slot Rare-first with p_gold ~= 0.75; **blue** draws the pool's
natural distribution. Presentation (NOT decided): "glow" is only an example - frame / border / a rarity
star glyph / material / animation are all open for the UI pass. Implementation constraints when that pass
happens: colors must come from `GameColorPalette` (ColorSO single source, no hardcoded hex); the rarity
symbol may reuse the card-face star (NotoSansSymbols2 SDF, the only font in the project containing it).

- Honest glow + pool tail-healing: if a player's Rare count lags, remaining pools are Rare-enriched, so
  gold packs keep appearing exactly where Rares are still missing; once collected, gold offers vanish.
  Note precisely: g is constant - what self-heals is the blue packs' Rare share and (via depletion) how
  long gold packs remain possible, not the gold frequency itself.
- Calibration knobs: g, p_gold. Current defaults inflate the global Rare flow ~1.5x vs the natural 25/96
  (~26%). A global-mean-neutral setting is gold 65% / blue 15% (mean ~= 26%); this redistributes Rares
  across lanes (per-lane Rare shares differ widely, e.g. BelieverExile 5/11 ~= 45% vs global 26%), so
  per-lane g/p_gold knobs are deferred to calibration. Blue-packs-feel-poor is intended: it is what makes
  gold meaningful.
- Player strategies are all viable and none is punished (see 15): chase = collector (more Rares, slower
  lane completion), focus = builder (fastest lane completion), smart = both.

## 6. Milestone Ladder (games-driven, not purchasable)

Key meta functions are fixed unlocks by concluded-run count (fairness: player strength is a deterministic
function of games played; strong early beats; makes the matching axis in 13 sound).

| Games | Unlock |
|---|---|
| G2 | Directed unlock: tag packs + enemy-deck packs + tier system go live (before this: pure-mixed packs only) |
| G4 | 3rd deck slot granted + deck-size ceiling 11 |
| G6 | Pack size 3 + ceiling 12 |
| G8 | 4th deck slot granted |
| G10 | Ceiling 13 |
| G15 | Stats panel (player-side post-run data) |
| G20 | Double pick (two packs per run-end from here on) + ceiling 14 |
| ~G27 | Graduation (state, not an unlock) |

- The former "G12 rare guarantee" beat is retired - replaced by the tier system, live from G2.
- Numbers are knobs. Pool growth (+15-20/set) and this ladder are re-tuned together to keep graduation ~30
  for the expanding game.

## 7. Deck-Size Curve (in-run)

- Start: **2 deck slots**; granted slots at G4 (->3) and G8 (->4); ceiling starts at **10** and rises to 14
  via the ladder (G4/G6/G8->11/12/13, G20->14). Slot grants and ceiling raises are separate knobs.
- **Prerequisite implementation items**: the starter deck must shrink from 3x ZOMBIE to 2 cards
  (`PlayerDefaultDeckRef` - 3 occupying slots at a 2-slot cap would deadlock the first shop), and the
  per-session free growth must be zeroed (`deckSizeGrowthPerStep` / `sessionsPerDeckSizeStep` in
  `ComputeDeckSize` - slot growth moves to milestones; leaving it on would re-create the "free slots"
  channel this design removes).
- The ceiling is the unlock axis; filling slots still costs in-run money (meter-card pipeline untouched) -
  non-buyers simply stay at their granted slots.
- In-run retuning required (does not affect outer-loop math): shop economy absorption (2-4 fewer purchases
  per run early), `fatigueRevealThreshold` / `overtimeRoundThreshold` rescale to smaller decks.
- Version transition: this change ships with a game-version bump - old 12-card-era ghosts retire via the
  existing `decks.game_version` filter (expected: new-version ghost pool starts near-empty, early players
  fall back to the local default pool - accepted for launch); Infinity L0 budget guard is reveal-count
  based, smaller decks are strictly safer.

## 8. Meta Pack (functional side-grades, one of the per-run choices)

- Pure upgrade, contains no cards - the opportunity cost ("upgrade vs cards") is the whole point.
  Each purchase displaces ~1 game of progress; expected 5-6 purchases across a 27-game progression.
- v1 contents: offer-row refresh; starting/max HP+ (base `hpMaxOg` 25, +2/session in-run growth, +8 per
  SYSTEM_INCREASE_HP_MAX - tier values TBD against 25, keep linear and capped, e.g. 2 tiers);
  starting funds+; starting-card option (blocked on starter-pool content, see 16); offer row K 3->4;
  battle replay theater (10); extra saved-deck slots (9).
- Naming rule: account-level stats vs in-run same-effect utilities must not share names (account =
  "starting HP max", in-run card = "this run's HP max" - `IncreaseHpMax` already exists as a card).
- **Implementation hook (corrected after review)**: account upgrades must be additive inputs into
  `UtilityShopBonus.Compute` (which is recomputed from the deck on enter/buy/sell - anything injected at
  run start would be overwritten on first `EnterShop`) + `UtilityShopBonusTests` coverage.
  `GetUtilityBoardChancePercent()` is private and dormant in mixed-pool mode - removed from the hook list.
- Do-NOT list: deck slots as free gifts (grants/ceiling only, per 7), account-level upgrade-cap value
  (in-run system, would stack), rarity weights (owned by 5), out-of-run versions of UTILITY_TAG_*
  (owned by directed packs + tiers), cross-run money (per-run economy independence), death-cheats.
- Deferred (art-heavy): card backs, art variants (pipeline exists), titles, ghost plate decorations.

## 9. Saved Enemy Decks -> Enemy-Deck Packs

- Save: after any combat, the player may save the enemy deck (available from G1); 1 slot free, meta packs
  add slots (+1/+2).
- Enemy-deck pack (live at G2 with directed unlock): directed pool P = saved deck's `decks.card_type_ids`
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
  `player_meta(player_id, key, tier)`; `pack_opens(player_id, open_id, payload, created_at)` - `open_id`
  for idempotent commits.
- Authority (v1): client rolls pack contents, commits via the existing outbox pattern (offline-friendly);
  server validates against the catalog + no-repeat + milestone gates. Threat model is honest: server
  identity is UUID-level today (no auth), this is trust-level-appropriate, upgrade path = server-side roll.
- RNG: add `RngChannel.Meta` to `RngService` (reseeded per run-end, not per combat) - none of the four
  existing channels fits (Deck/Target/Shop reseed per combat, Setup per run reset, and pack opens happen
  after the run's Setup flow).
- Offline: unlocks cached locally, committed on reconnect, reconciled against `player_unlocks`.
- **Legacy migration**: accounts with at least one uploaded run/deck receive a one-time full unlock of the
  current 113 (they played under the free regime); brand-new accounts walk the progression from 17.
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
- Implicit win: milestone progression makes unlock state a deterministic function of games played, so
  banding by (games, session depth) approximates unlock parity - the old "ghost unlock asymmetry"
  question is absorbed, no viewer-side filtering needed. Residual: a >2x-games veteran's ghost may still
  show unseen cards - accepted as future-content preview, and the hard exclusion at 2x keeps it rare.

## 14. Lane Data (Notion-derived, replaces estimates)

Source: `tools/outputs/notion_40db_rows.json` (enabled rows) intersected with the prefab pool; spec
snapshot in `tools/outputs/outer_loop_pool_spec.json`.

- Mechanic tags (`被动/遗言/多次攻击/强化/强化反应`) are cross-cutting, not lanes. `强化` is generic
  (curse overlap = 1 card), which is why mechanic-tagged Commons are default-open.
- Family lanes (targetable): **ReviveAwaken** (`复活∪苏醒`) 32 cards (9C/18U/5R) - **BelieverExile**
  (`信徒∪放逐`) 11 (1C/5U/5R) - **Curse** 13 (2C/8U/3R) - **Grave** (`埋葬`) 13 (3C/7U/3R). Primary-axis
  assignment; 24 hybrid cards carry two family tags (largest edges ReviveAwaken|Curse 8,
  ReviveAwaken|BelieverExile 6) and complete both lanes.
- Mixed-only (Rest): 27 cards (18U/9R) = 11 non-Common utilities + 16 untagged glue. Non-Common utilities
  are NOT lane-targetable (ruling: utilities stay pack-fed via mixed slots).
- Default-open 17 = 7 mechanic Commons + 10 utility Commons (7 DB + 3 `Increase*` system cards).
- Known drift for `tools/check_consistency`: DB enabled (113) vs prefab pool (113) intersect only 110 -
  3 `Increase*` cards exist in prefabs only, 3 DB-enabled cards are not in the prefab folder.

## 15. Simulation & Validation

Script: `python tools/outer_loop_sim.py [--trials 300 --g 0.3333 --p-gold 0.75 --ladder ... --policies ...]`.
Pool spec auto-loads from `tools/outputs/outer_loop_pool_spec.json`. Deterministic seeds; pure stdlib.

Headline results (300 trials, ladder G2/G6/G20, g=1/3, p_gold=0.75):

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

## 16. Open Items & Watchpoints

1. Playtest: first 2 games draw from a 17-card default pool (7 combat + 10 utility) - shelf sameness at a
   3-slot shop is expected; if it feels dead, pull the directed unlock from G2 to G1.
2. Playtest: quit-rate monitoring once matching ships (see 2); abandon-rate per player dashboards before
   considering any MMR penalty lever.
3. Shop economy + fatigue/overtime rescale after the deck-size curve lands (7).
4. MMR simulation before implementation: band shapes at target_winrate 60 vs 70, entry/placement
   convergence, favored/challenge slot effects on actual winrate (13).
5. Enemy-deck pack calibration sim (rare-concentration caveat, 9).
6. `tools/check_consistency` pass on the 3+3 card drift (14).
7. Starter-pool content prerequisite: `StartingDeckPoolRef.deck` is EMPTY - "starting-card option" meta
   content is blocked on designing that pool (8).
8. Deferred: art-heavy meta content (backs/variants/titles/ghost plates); Chinese HTML companion of this
   doc (translation pass, on demand).

## 17. Decision Log (2026-11-29 rulings)

1. Double pick = G20 milestone, not a graduation reward (meaningless post-completion) - graduation 27.
2. Deck curve option B: 2-slot start, faster slot unlocks (G4/G8), ceiling 10->14 via ladder,
   per-session free growth zeroed, starter deck shrinks to 2.
3. Docs in English; markdown nested lists may use spaces (tab would render as code blocks); Chinese HTML
   companion on demand.
4. Abandoned runs: no milestone credit, no pack; fought combats keep their reports; quit-MMR distortion
   analyzed and accepted (2).
5. Utilities stay in the pack-fed economy (Common utilities default-open, non-Common ride mixed slots).
6. Commons not fully default-open: mechanic Commons (7) + utility Commons (10) default; 15 family Commons
   join their lane packs (default pool 17, pull pool 96).
