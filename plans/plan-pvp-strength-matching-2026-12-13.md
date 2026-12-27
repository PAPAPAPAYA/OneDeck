# Plan: PvP Strength Matching - Hidden MMR, Select-Page Slate, In-Run Ramp

> Status: implemented
> Evidence: 136409e6 (S0-S3 implemented, Play-verified 3/3, backend deployed 2026-12-13)
> Note: Client build release and post-ship production strength calibration pending.
> Regression: 1/1 closed

Date: 2026-12-13
原状态: **S0-S3 implemented + Play-verified + deployed 2026-12-13; client release + post-ship calibration pending.**
Step-gated S0-S3: implement one step, report, wait for the next explicit 「修改代码」.
S0 landed: prefetch depth `0..(battleCount-1)`, 3 candidates per band, test
`OpponentDeckCacheTests.OnRunStarted_TakesPrefetchDepthFromRunTier`.
S1 landed: schema + upload snapshots + per-combat Elo + audit columns + `scripts/backfill-ratings.js`
+ 11 server tests (`tests/matching.test.js`); dark data, no client behavior change.
S2 landed: DTO metadata + `OpponentStrengthPlanner` + `OpponentMatchingConfigSO`
(`Assets/Resources/OpponentMatchingConfig.asset`) + `PeekSlate` + battle-index reservation re-key +
bounty label/payment + `ownerHpMax`/`bounty`/`pickSlot` on the match report.
S3 landed: server-side maturity preference + slate telemetry (`targetRating`/`offeredDeckIds`) +
read-only `scripts/matching-report.js` calibration report. The config asset already had
`selectionPageEnabled: 1` (verified against HEAD; the save only serialized the missing
`spawnViewportMarginDemoPx` default).
Verification: EditMode 1056/1057 (1 pre-existing skip), server 49/49, calibration report verified on
a synthetic DB, Play probe 3/3 (SEL-1/SEL-2/PAY-1). **S1/S2 deploy + backfill and the production
calibration run remain open.**

Design record: `docs/OuterLoop_Design_Of_Record.md` §2 (update points), §6.3 (run shape), §13 (PvP
matching), §15.1/§16.4 (calibration). This plan keeps §13's session layering and two-slot shape but
replaces its strength metric (§3.2) and its asymmetric-K mechanism (§3.1).

Dependency: the 4/7/10 battle run shape currently uncommitted in the working tree
(`PhaseManager.runBattles` + `Assets/Scripts/Editor/Tests/RunShapeTests.cs`, 2026-12-13).

## 0. Rulings

| # | Decision | Ruling |
|---|---|---|
| R1 | Bounty currency | In-run gold (`purseRef`), paid on victory only |
| R2 | Target arc | Expected player win rate 70% -> 45% over the run (Elo offsets -147 -> +35); calibrate before enabling |
| R3 | Threat band | NOT visible: no MMR, no rating number, no threat word in UI |
| R4 | MMR scope | Per `game_version` (a new content version re-enters placement) |
| R5 | Report trust | Client-reported match reports are the v1 MMR source; risks and mitigations in §6.6 |

Consequence of R3: the **bounty differential is the only visible difficulty signal**. The slate must
produce two different bounties whenever two candidates exist. The edge where both candidates are
below target (both pay the base) is accepted and logged (§3.4).

## 1. Goal

One strength axis, two consumers:

- **Select page (选敌)**: two ghosts at the same run depth - one near the intended difficulty, one above it. The higher one pays more gold, so the choice is a real risk/reward choice.
- **In-run ramp (敌人转强)**: the intended difficulty rises along one authored curve as the battle index rises. Across runs the player's own MMR drift supplies the ramp; there is no extra tier multiplier.

Non-goals for v1: per-deck Elo, HP scaling as a difficulty knob, in-run rubber-banding, visible
MMR/threat, server-side replay validation, leaderboard.

## 2. Verified baseline

| Fact | Anchor |
|---|---|
| The server samples 2 ghosts per `session_num` band, self-excluded, combo/flag filtered | `server.js:344-353`, `server.js:733-798` |
| `defense_wins/losses/draws` are stored but never used for selection | `server.js:350-354` |
| The client prefetches bands 0..6 only (`PrefetchMaxSession = 6`) | `OpponentDeckCache.cs:34` |
| The new run shape is 4/7/10 battles, so bands 7-9 are always dry and fall to the local pool | working-tree `PhaseManager.runBattles`; `RunShapeTests.cs` |
| The serialized default pool has 10 entries (one per band), so raw `sessionNum` indexing is intentional and does not repeat within a 10-battle run; a 4/7-battle run uses only its own prefix | `GameScene.unity` `defaultEnemyDeckPool`; `DeckSaver.cs:461-480` |
| The select page peeks an exact band, so both panels are same-depth by construction | `OpponentDeckCache.cs:258-271`, `OpponentSelectPage.cs:102-111` |
| The select button's bounty is a display-only placeholder | `OpponentSelectPage.cs:267` (`PhaseTransitionConfigSO.bountyPlaceholder`) |
| The match report already carries `opponentDeckId`, `won`, `drawKind`, `ownerHp`, `enemyHp`, so the Elo margin factor needs no new client data | `NetDtos.cs:105-120`, `PhaseManager.cs:507` |
| `games_played`/`attack_wins` are the design record's accumulation points: runs for games, match reports for attack wins + MMR | `OuterLoop_Design_Of_Record.md` §2 |

## 3. Model

### 3.1 Player MMR (hidden, version-scoped)

Storage:

- New table `player_ratings(player_id, game_version, mmr, mmr_games, updated_at)`; entry `mmr = 1000`, `mmr_games = 0`. A new content version starts a new row (R4).
- `players.games_played` and `players.attack_wins` stay account-level (they measure account maturity and are the games-filter input; resetting them per version would break that filter for veterans).
- `players.games_played += 1` only via `/api/runs` with `result in {victory, defeat}` (never `abandoned`); `players.attack_wins += 1` and the MMR update only via `/api/matches/report`.

Update:

- `E = 1 / (1 + 10^((R_opp - R_self) / 400))`, where `R_opp = decks.uploader_mmr` (snapshot, §3.2).
- `score = 1` win, `0` loss, `0.5` natural draw. Forced draw (L0 budget cap) does not update MMR.
- `margin = 0.5 + winnerHpRemainingFraction`, clamped to [0.5, 1.5]; `1.0` when HP data is missing.
- `delta = round(K * margin * (score - E))`, clamped to +/-40.
- `K = 40` while `mmr_games < 10` (placement), `K = 16` afterwards. `mmr_games += 1` on every rated match (draws included except forced). Rating floor 100.
- `R_self` is the pre-match rating; the update is idempotent because `/api/matches/report` already dedupes on `report_id`.

Why symmetric K: the design record's asymmetric K (0.7/1.3) makes the player scale drift upward
while deck ratings are static snapshots updated sparsely; the two scales would separate over time.
The 60-70% target win rate is expressed as the serving offset in §3.3 instead - one tuning point,
no scale drift.

### 3.2 Deck strength

- New columns `decks.uploader_mmr`, `decks.uploader_games`, snapshotted at `/api/decks` time.
- **Deck strength = `uploader_mmr`**, not a per-deck Elo. Reason: every combat entry uploads a new deck row (up to 10 rows per player per run), so rows vastly outnumber matches and a per-deck rating would be almost entirely prior. The prior itself (uploader MMR) is dense. Defense counters stay as audit/display and as the calibration input for `depthStep`.
- **Do not use raw defense win rate for selection.** Once matching orders candidates by win rate, the observed rate is compressed toward the target and stops discriminating (self-fulfilling).
- Depth compensation: `effective = uploader_mmr + depthStep * (deck.sessionNum - k)`, where `k` is the current battle index and `depthStep` defaults to 40 rating points per band. Same-band candidates get zero compensation; the term only prices band relaxation (§3.4). Calibrate `depthStep` from the aggregate defense record by band.
- Legacy rows without a snapshot: fall back to the uploader's current version rating; if none, 1000.
- Maturity filter (from §13, corrected): `viewerGames = max(1, player.games_played)`; hard keep `uploader_games <= max(20, 2 * viewerGames)`, soft prefer `|uploader_games - viewerGames| <= 0.5 * viewerGames`. The `max(20, ...)` floor is required: a brand-new account has 0 games, and §13's literal "2x of 0" would exclude every deck. **Implemented in S3 as a tiered server-side preference: soft window -> hard-cap remainder -> everyone, so a starved band is never emptied.**

### 3.3 Target curve

`offset(k, N) = round(START + (END - START) * k / (N - 1))`, `START = -147`, `END = +35`, `N =` the
run's battle count, `k =` the 0-based battle index (`sessionNum` at selection; N=1 clamps to START).
`target = playerMMR + offset(k, N)`.

| Expected player win rate | 75% | 70% | 65% | 60% | 55% | 50% | 45% | 40% | 35% |
|---|---|---|---|---|---|---|---|---|---|
| Offset (Elo points) | -190 | -147 | -107 | -70 | -35 | 0 | +35 | +70 | +105 |

The arc is a **plan**, not a guarantee: it is what the player wins if the rating is accurate and the
pool can serve the target. No in-run adaptation to the player's current wins/HP (rubber-banding is
rejected: it is hidden, and it fights the roguelike variance). Cross-run ramping is automatic via MMR.

Calibration gate (R2): before enabling, replay the existing `match_reports` offline under this
formula and check placement convergence and the served band shapes at 60 vs 70% targets
(`OuterLoop_Design_Of_Record.md` §16.4). Adjust START/END, not the formula.

### 3.4 Slate (select page)

Candidate pool: unused cached entries in bands `k`, then `k+/-1`, then `k+/-2` (`bandRelaxation = 2`).
The maturity filter is applied server-side at fetch time (soft window -> hard-cap remainder ->
everyone), so a starved band is never emptied. Dedupe: distinct `deckId`, at most one per
`fingerprint`, at most one per uploader when possible. Shuffle the final set with `RngChannel.Setup`
before selecting (deterministic tie-break).

- Slot A (favored): `argmin |effective - target|`.
- Slot B (challenge): `argmin |effective - (target + challengeGap)|` among `effective >= target + challengeMinGap`; if empty, the highest `effective` candidate other than A; if none, no B.
- Defaults: `challengeGap = 100`, `challengeMinGap = 40`. If only one candidate exists, one panel (existing layout behavior).

Bounty (per panel):

`bounty = clamp(round(base + perPoint * max(0, effective - target)), base, maxBounty)`

- Defaults: `base = 2`, `perPoint = 0.04`, `maxBounty = 12`; `challengeGap = 100` therefore pays base + 4. Calibrate after the gold-rate check (R1).
- **Target-relative, not player-relative.** With `effective - target`, the challenge slot is always about `challengeGap` above target, so deliberately tanking MMR does not inflate the payout (target moves down with the player). A player-relative formula would be farmable: lower MMR -> every deck looks strong -> bigger bounty.
- Paid on victory only, displayed on the select button as `WIN +$N` (the current `选择 +$N` wording becomes false once payment is conditional).
- If both candidates are below target, both pay `base`; log `bounty_flat` for monitoring (R3 leaves the player no other difficulty signal, so a flat slate is a design-degraded battle).

### 3.5 Payment and telemetry

- `OpponentDeckCache.CurrentOpponent` gains `bounty` (memory-only; `Current` is not persisted in the cache file). `OpponentSelectPage` stashes the picked panel's bounty with the pick.
- `PhaseManager` victory branch (`wins.value++`, `PhaseManager.cs:240`) does `purseRef.value += bounty`. Loss, draw and abandon pay nothing. `OnRunStarted` clears the stash.
- `MatchReportRequest` gains `bounty` and `pickSlot`; `match_reports` stores them with the rating audit columns (§4.1). The S2 request also carries `ownerHpMax` so a player win can use the HP margin; a legacy report without it scores margin 1.0. This keeps the economy analyzable per combat.

## 4. Server changes (`server/onedeck-api/server.js`)

### 4.1 Schema

- `players`: `games_played INTEGER NOT NULL DEFAULT 0`, `attack_wins INTEGER NOT NULL DEFAULT 0`.
- `player_ratings(player_id TEXT NOT NULL, game_version TEXT NOT NULL, mmr INTEGER NOT NULL DEFAULT 1000, mmr_games INTEGER NOT NULL DEFAULT 0, updated_at TEXT NOT NULL, PRIMARY KEY (player_id, game_version))`.
- `decks`: `uploader_mmr INTEGER` and `uploader_games INTEGER`, both nullable (NULL = a pre-matching upload, which is exactly what the backfill rewrites; the API falls back to 1000 / 0).
- `match_reports`: `player_mmr_before INTEGER`, `player_mmr_after INTEGER`, `opponent_rating INTEGER`, `target_rating INTEGER`, `pick_slot INTEGER`, `bounty INTEGER`, `offered_deck_ids TEXT NOT NULL DEFAULT '[]'`.

Use `ensureColumn` for the existing tables (the same boot-migration pattern as §20/§21); create the
new table with `CREATE TABLE IF NOT EXISTS`.

### 4.2 Endpoints

- `POST /api/decks`: snapshot `uploader_mmr` (from `player_ratings` for the request's game version; 1000 when absent) and `uploader_games` (`players.games_played`).
- `POST /api/matches/report`: after the existing dedupe and draw accounting, load the player's pre-match rating and the deck's `uploader_mmr`; compute the MMR delta; update `attack_wins` on a win; upsert `player_ratings`; write the audit columns. Forced draws write the audit columns but do not change the rating.
- `GET /api/decks/opponents`: keep the per-band sampling and the flag/combo filters, and return `decks[].rating` (= `uploader_mmr`), `decks[].ratingGames` (= `uploader_games`), `decks[].fingerprint`, and top-level `playerRating` (the requesting player's version rating; 1000 when absent). **S3 landed:** the tiered maturity preference runs inside the band loop (soft window -> hard-cap remainder -> everyone), so a starved band is never emptied and a veteran-only band still serves.
- `/admin`: surface the new columns/ratings (optional, but useful for debugging).

### 4.3 Backfill

`server/onedeck-api/scripts/backfill-ratings.js` (one-off; run `--dry-run` first; stop the service
while it writes):

- Replay `match_reports` in `created_at` order for every (player, version) that has no rating row; write `player_mmr_before/after` **and `opponent_rating`** (the calibration report buckets on it), then seed `player_ratings`.
- Set `players.games_played` / `attack_wins` with `MAX(current, absolute historical count)`, so a concurrent increment can never be lowered.
- Fill `decks.uploader_mmr` / `uploader_games` where NULL **after** the ratings exist, from the uploader's final version rating and account games.
- Approximation: a historical deck's snapshot is the uploader's rating after the replay, not at upload time; a historical player win has no `ownerHpMax`, so its margin is 1.0 - the same value the live server uses for a legacy report.
- Verified on a migrated copy of the local DB: seeded rating 999 / 3 games, deck snapshot 1000 / 0, counters 1 / 1; a second run is a no-op.

### 4.4 Server tests (`server/onedeck-api/tests/matching.test.js`)

- Elo delta: first win +20 (K 40, margin 1), a win with `ownerHpMax` (margin 1.25 -> +24), a ghost win using `deck.hp_max` (margin 1.5 -> -34).
- Draws: natural scores 0.5 and counts a rated game; forced is audited but leaves the rating and `mmr_games` alone.
- Dedupe by `report_id` (no double update).
- Version scoping: two versions keep independent ratings.
- `/api/decks/opponents`: `playerRating`, per-deck `rating` / `ratingGames` / `fingerprint`; a legacy NULL-snapshot deck serves 1000.
- Upload snapshot: a later deck upload records the uploader's rating at upload.
- `/api/runs`: `games_played` counts concluded runs once, ignores abandoned runs and retries.
- Maturity preference: two compatible decks at a band push a 100-game deck out; a veteran-only band still serves (fallback).
- Slate telemetry: `target_rating`, `pick_slot`, `bounty` and `offered_deck_ids` are stored on the report.
- 14 matching tests, all green (`npm test` 49/49 with the rest of the suite).

### 4.5 Calibration report (`server/onedeck-api/scripts/matching-report.js`, S3)

- Read-only (`new Database(path, { readonly: true })`); no replay: reads `player_ratings` plus the report audit columns (`opponent_rating`, with a `COALESCE` fallback to the deck snapshot).
- Prints the rating spread + placement/settled split, decks by band (average uploader rating, defense record, ghost win rate), and the player win rate by rating-gap bucket against the Elo expectation at the bucket midpoint.
- Run it on a copy of the live DB after S1 + backfill; the output is the tuning input for `curveStart/End` and `depthStep`. Verified on a synthetic DB (1 rated player, 4 reports, gap bucket 66.7% actual vs 50% expected).

## 5. Client changes

### 5.1 S0 - pool depth and fallback (no gameplay change)

- `OpponentDeckCache.PrefetchMaxSession` becomes a config value derived from the max run length (10 battles -> band 9); `PrefetchPerSession` 2 -> 3.
- `EnsureStockForSession` tops up the upcoming band with the new count.
- `DeckSaver.PopulateFromDefaultDecks` stays on raw `sessionNum`: the authored pool is band-indexed with 10 entries, so a 10-battle run traverses all of them and a 4/7-battle run intentionally uses only its own prefix (stretching the pool by fraction would give a short run the hardest authored decks).
- `TryPeekForSession`'s switch to the slate belongs to S2 (the planner does not exist yet).

### 5.2 DTOs (`Assets/Scripts/Net/NetDtos.cs`)

- `OpponentDeckEntry`: `rating`, `ratingGames`, `fingerprint`.
- `OpponentDecksResponse`: `playerRating`.
- `MatchReportRequest`: `bounty`, `pickSlot`, `ownerHpMax`.

### 5.3 Cache (`Assets/Scripts/Net/OpponentDeckCache.cs`)

- **Landed.** `CacheFile.playerRating` (0 = unknown, survives reloads); `MergeResponse` updates an already-cached deck in place (`rating` only when > 0, so an older server's absent field cannot wipe it) and refreshes the requester's rating.
- **Landed.** `PeekSlate(battleIndex, battleCount, count, cfg, out bounties)`: unused candidates within `bandRelaxation` bands, shuffled with `RngChannel.Setup`, ranked by the planner; without a player rating it falls back to the exact band + base bounty. `PeekCandidates` stays for tests/legacy.
- **Landed (critical).** `ConsumeCandidate(battleIndex, deckId, bandRelaxation, bounty, pickSlot)` validates the band distance, records the battle index, and stashes the pending bounty/slot; `TakeReservedEntry(battleIndex)` and `CurrentOpponent.battleIndex` re-key the leg2 refill on the battle index, not the deck's band. A failed pick clears the stash (`ClearPendingPick`) so a cache-dry fallback fight never pays a slate bounty.
- The maturity filter is **not** in the S2 client (no `viewerGames` on the wire yet); it landed in S3 server-side (§4.2).

### 5.4 Planner (new, pure static)

`Assets/Scripts/Net/OpponentStrengthPlanner.cs` (**landed**):

- `ExpectedWinRate(self, opp)`, `TargetOffset(k, n, cfg)`, `TargetRating(playerRating, k, n, cfg)`, `EffectiveRating(entry, k, cfg)`, `SelectSlate(pool, playerRating, k, n, count, cfg, List<int> bounties)`, `Bounty(effective, target, cfg)`.
- `OpponentMatchingConfigSO` (`Assets/Scripts/SOScripts/`, asset `Assets/Resources/OpponentMatchingConfig.asset`, lazy `Me`): `enabled`, `curveStartOffset` (-147), `curveEndOffset` (+35), `depthStepPerBand` (40), `challengeGap` (100), `challengeMinGap` (40), `bandRelaxation` (2), `bountyBase` (2), `bountyPerRatingPoint` (0.04), `bountyMax` (12). Maturity constants live server-side (20-game floor, 2x hard cap, 0.5x soft window).
- No UI display of ratings/threat (R3); the planner only feeds the bounty and the two-slot choice.

### 5.5 Select page (`Assets/Scripts/UXPrototype/OpponentSelectPage.cs`)

- **Landed.** `Bounties` is parallel to `Candidates`; the button reads `胜利 +$N` (win-only, R1) or `选择` at 0. `TryPeekForSession(sessionNum, battleCount, out candidates, out bounties)` and `Bootstrap(candidates, bounties, pageY)` have legacy overloads for probes/tests. Key-card previews, layout and the leg1/leg2 flights are unchanged.
- Band relaxation does not force same-band panels: the pool spans the radius and the effective rating decides, so an exact-band candidate wins when it is the better fit.

### 5.6 Payment (`Assets/Scripts/Managers/PhaseManager.cs`)

- **Landed.** Settlement consumes the pending bounty/slot (`_lastCombatBounty`, `_lastCombatPickSlot`); a victory adds the bounty to `purseRef` (loss/draw/abandon pay nothing); `ResetRun` clears both.
- `ReportMatchResult` sends `bounty`, `pickSlot` and `ownerHpMax` (the player-win margin input).

### 5.7 Offline behavior

Without `playerRating` (offline / old cache), the slate degrades to the current band-only selection
and every panel shows the base bounty. No rating is fabricated locally; the strength spread simply
does not exist offline. The `RngChannel.Setup` tie-break keeps it deterministic.

## 6. Risks

### 6.1 Cross-band reservation swap

Covered in §5.3; without the guard change, a relaxed-band pick is replaced at the leg2 populate.

### 6.2 Rating staleness in the cache

`MergeResponse` updates ratings (today it does not). The prefetch happens on shop entry, but the
match report that updates the player's rating is an outbox upload too, so the response can lag by one
combat. Accept the one-combat lag (the curve is coarse); do not duplicate the Elo math client-side.

### 6.3 Top-of-pool flat bounty

When every cached deck is below target, both panels pay the base. Accepted for v1; log it
(`bounty_flat`) so the pool depth can be judged from telemetry.

### 6.4 Economy

The bounty is the first per-win gold source; payday is currently per shop visit regardless of the
result. Start with small numbers (base 2, +4 for the challenge), and treat the arc + bounty pair as
one calibration unit. The outer-loop simulator's win-rate feedback is not modeled
(`OuterLoop_Design_Of_Record.md` §15.1), so measure in Play before widening the range.

### 6.5 Version bump

`decks` are version-keyed, so an old version's ghosts are not served after a bump; `player_ratings`
is also version-keyed, so everyone re-enters placement on the new version. This is intentional (R4);
call it out in the release checklist because the first runs after a bump are noisy.

### 6.6 Client trust (R5)

The match report is client-authored today: `won`, `drawKind`, HP and the new `bounty`/`pickSlot` are
all client claims. The player can lie to lower their own MMR, which only makes their own future
matches easier - it does not affect other players' ratings (opponent decks are static snapshots and
are not re-rated). Because the bounty is target-relative (§3.4), rating manipulation does not inflate
gold either. v1 accepts this: no leaderboard, no monetized rating, and the existing `report_id`
dedupe + `own_deck` rejection bound the obvious abuse. Mitigations to keep in mind:
- Plausibility checks the server can already do: HP within [0, hpMax], `sessionNum` consistent with the run record, draw kind vs HP.
- Stronger future path: deterministic combat (`combatSeed` + both decks) allows re-simulation / spot checks; the client already uploads the seed and HP series, so the audit trail exists.
- Revisit when a leaderboard, match rewards, or server-authoritative progression lands.

## 7. Test plan

EditMode:

- `OpponentStrengthPlannerTests` (**landed**, 8 tests): target endpoints + monotonicity; expected-win-rate table; effective-rating depth compensation; bounty base/clamp; favored + challenge selection; below-gap fallback; one/empty pools.
- `OpponentDeckCacheTests`: S0 `OnRunStarted_TakesPrefetchDepthFromRunTier`; S2 (**landed**, 6 additions): rating refresh on merge + `PlayerRating`; rating-path slate (favored/challenge/bounties); no-rating exact-band fallback; peek does not mark used; cross-band consume/bounty-slot stash; run-start clears the pick.
- `OpponentSelectReservationTests`: **landed** cross-band pick survives the leg2 repeat populate (`Current.battleIndex`).
- `PhaseManagerOutcomeTests`: **landed** win pays the slate bounty; loss pays nothing and clears the pick.
- `OpponentSelectPage` label/no-threat assertions are covered by the Play checklist (the prefab-backed page is not built in EditMode).

Server: `node --test` suite in §4.4 (**49/49**, 2026-12-13).

EditMode result: **1056 passed / 0 failed / 1 pre-existing skip** (full suite, 2026-12-13).

Play (agent probe, `unity-playmode-verify`, 2026-12-13 - **PASS 3/3**):

- SEL-1 PASS: the real 离开商店 path (`ShopHudBinder.Execute`) built 2 panels; labels `胜利 +$2` / `胜利 +$6`; bounties differ; no 均势/强敌/凶险/威胁/评分/MMR text anywhere on the page.
- SEL-2 PASS: picking the band-1 challenge at battle 0 injected exactly deck `9002` (`Current.deckId=9002`, `battleIndex=0`, enemy deck contains `GRAVE_DREDGER`), proving the relaxed-band reservation survives leg2.
- PAY-1 PASS: the forced win paid exactly the picked bounty (purse 20 -> 26, phase Result); the loss branch is EditMode-covered (`Loss_PaysNoSlateBounty`).
- Tiers: SEL-1 T1(real exit-shop path, transition on), SEL-2 T1(button action via reflection; the mouse raycast is bypassed), PAY-1 T1(settlement, forced outcome = T3).
- Not covered by this probe: battles 8-10 of a 10-battle run (deep-band page + prefetch depth), and the real PhysButton raycast click.
- Offline (server config off): the page falls back to band-only and base bounty.

Regression: the full EditMode suite must stay zero-drift (`refresh_unity` before `run_tests`; save
the scene first; the stale-assembly rules apply).

## 8. Implementation order (step-gated)

| Step | Scope | Verification |
|---|---|---|
| S0 | **DONE 2026-12-13.** Pool depth: prefetch bands 0..(battleCount-1) and 3 per band; no gameplay change | EditMode cache test; no gameplay change |
| S1 | **DONE 2026-12-13.** Server dark data: schema, snapshots, MMR update, audit columns, backfill script | `node --test` 38/38; backfill verified on a migrated DB copy; no client behavior change |
| S2 | **DONE 2026-12-13.** Client planner + DTO/cache/slate/bounty/payment; battle-index reservation re-key | EditMode 1054/1055 (planner/cache/reservation/payment); **Play probe pending** |
| S3 | **DONE 2026-12-13.** Server maturity preference, slate telemetry, calibration report; the config asset already had `selectionPageEnabled: 1` | Server 49/49; EditMode 1056/1057; Play 3/3; report verified on a synthetic DB. **Deploy + production calibration pending** |

## 9. Open items

- **Play verification (S2/S3): DONE 2026-12-13** (`unity-playmode-verify`, 3/3): 2 panels with `胜利 +$2`/`胜利 +$6`, no threat text, band-1 challenge injected at battle 0 (`Current.deckId=9002`, `battleIndex=0`, `GRAVE_DREDGER`), purse 20 -> 26 on the forced win. Loss branch is EditMode-covered. Still not covered: battles 8-10 of a 10-battle run and the real PhysButton raycast.
- **Production calibration:** run `scripts/matching-report.js` on a copy of the live DB after S1 + backfill; tune `curveStart/End` and `depthStep` from the gap buckets before widening the range.
- Bounty numbers (base 2 / perPoint 0.04 / max 12) after the first Play economy check.
- Whether the arc should be tier-dependent (4/7/10 battles currently share one normalized arc).
- Whether to add a battle counter to the combat HUD so the ramp has a visible frame even though the threat itself is invisible (R3 only hides strength, not progress).
- Server-side validation roadmap for match reports (§6.6).
- **Client release** (Unity build with S2) is the remaining ship step; the server is already live and backward-compatible.
- **Post-ship calibration:** wait for new match reports (they carry the real `opponent_rating`/`target_rating`/`offered_deck_ids`); then rerun `matching-report.js` and tune the curve. The historical buckets from the backfill are degenerate (opponent_rating was 1000 during the replay; see §10).

## 10. Deployment record (2026-12-13)

- Backup: `/var/www/onedeck/data/onedeck.db.bak-2026-12-13T11-15-59-604.db` (1531 pages, 109 decks).
- Deployed `server.js` md5 `86abc1722a6488ff9875cf65228f52e1`; previous copy saved as `server.js.prev-20261213-1916`.
- Window ~3.5 s: `pm2 stop` -> replace -> offline `require` migration -> backfill dry-run -> real run -> calibration report -> `pm2 restart`.
- Backfill: 4 player/version ratings, 76 reports replayed, 109 deck snapshots, 12 games, 50 attack wins.
- Live calibration: 4 rated players (min/p25/median/p75/max 999/1048/1060/1060/1106); gap buckets -50..50 62.2% actual vs 50% Elo (45 games), 50..150 69.0% vs 64.0% (29), -150..-50 100% vs 36% (2); draws 0; reports with a slate 0.
- **Caveat:** the replay used `opponent_rating=1000` for every historical deck (snapshots are filled after the ratings exist), so those buckets are not the tuning input; new reports carry the real opponent rating.
- Health: `/api/health` ok; `/api/decks/opponents` returned `playerRating=1048` and per-deck `rating=1106`, `ratingGames=3`, `fingerprint` present.
- Rollback: restore `server.js.prev-20261213-1916` + `pm2 restart onedeck-api`; the schema migration is additive, so the old server runs against the migrated DB.
