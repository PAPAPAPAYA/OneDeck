# FTUE + Claim-Gating Implementation Contracts (2026-12-26, lead-locked) — Archived Contract Snapshot

> **Status: historical snapshot archived 2026-12-27** from `Library/FtueImplContracts.md` (deleted from `Library/` during temp-file cleanup so future sessions do not mistake it for a live contract or scratch file).
> The 2026-12-26 FTUE / claim-gating work and its `RegressionChecklist` rows 210–211 (`docs/RegressionChecklist.md`) have already landed in the working tree. Use this file to understand the original cross-module API contracts (`MetaActiveSnapshot`, `MetaSettleSession.ActiveSnapshotIds` / `PendingSettlement` lifecycle, `RouteForSession` / `PendingFixedUnlocksForSession`, FTUE `OpponentStrengthPlanner` / `OpponentDeckCache` run-number signatures); **verify current code with `grep` / `read` before relying on any signature below**.

All three modules code against these exact signatures. Do NOT change another module's signature.

## Global rules
- Lead (`session-30a68e6c-b2e1-41d9-9161-d92870858ddc`) holds the global Unity Editor claim. Subagents NEVER call Unity MCP (`execute_code`, `run_tests`, `refresh_unity`, `manage_editor`, `SaveScene`), never run Play Mode, never create/edit `.meta` files (lead's `refresh_unity` generates `.meta` for new `.cs`), never run `git add`/`commit`/`checkout`/`restore`/`stash`. Read-only `git diff`/`git status` allowed.
- Before editing files, call `claim_acquire` (`files: [...]`, `task: "..."`, `wait: { mode: "block", timeoutSeconds: 180 }`) on your exact file list. Use `edit` / `apply_patch` / `write` (never pwsh to write files — broker guard covers edit/write tools). Call `claim_release` when done.
- Preserve all unstaged edits from other sessions (SFX `Sfx.Play` lines in `PhaseManager.cs`, `ShopSettleMode.cs`, `PhaseTransitionDriver.cs`, `ShopSettleModeTests.cs`; `authoredFaceRect` in probe files). Only touch your assigned hunks/lines.
- Standards: CRLF line endings, Tab leading indentation (spaces forbidden for indentation), UTF-8 without BOM, English-only why-only comments (read `docs/CommentPolicy.md`; do not write date-stamped changelog comments — state the rule and why). Existing files keep their CRLF; verify no LF-only conversion.
- Do NOT edit `docs/RegressionChecklist.md`, `docs/OuterLoop_Design_Of_Record.md`, or plan markdown files (lead owns docs). Put proposed RegressionChecklist row text in your final report.

## Cross-module API surface owned by Module A
Namespace: `DefaultNamespace.Managers` (all in `MetaRollService.cs` / `MetaFixedUnlockCatalog.cs` / `MetaSettleService.cs`).

1. `public sealed class MetaActiveSnapshot` (in `MetaRollService.cs`, `[Serializable]` optional, not JsonUtility-persisted directly):
	- `public static MetaActiveSnapshot Capture(IEnumerable<string> fixedUnlockIds)` — stores the set of catalog-known ids (`MetaFixedUnlockCatalog.IsKnown`) from `fixedUnlockIds` (null/empty → empty set).
	- `public bool Has(string id)` — true iff `id` in captured set.

2. `MetaFixedUnlockCatalog` constants & helpers (exact existing catalog ids):
	- `DirectedPackId = "fixed_g1_directed_packs"`, `GoldPackId = "fixed_g2_gold_pack"`, `SlotG4Id = "fixed_g4_slots"`, `CeilingG4Id = "fixed_g4_ceilings"`, `RunShapeG4Id = "fixed_g4_run_shape"`, `CeilingG6Id = "fixed_g6_ceilings"`, `SlotG8Id = "fixed_g8_slots"`, `RowWidthId = "fixed_g8_row_width"`, `RunShapeG8Id = "fixed_g8_run_shape"`, `CeilingG10Id = "fixed_g10_ceilings"`, `XpGainId = "fixed_g10_xp_gain"` (exists), `MetaPoolId = "fixed_g11_meta_pool"`, `CeilingG20Id = "fixed_g20_ceilings"`.
	- `public static bool IsActive(string id, ICollection<string> obtained)` → `!string.IsNullOrEmpty(id) && obtained != null && obtained.Contains(id) && IsKnown(id)`.
	- `public static int CountActive(ICollection<string> obtained, params string[] ids)` → count of distinct `ids` active in `obtained`.
	- `public static int RunShapeTier(ICollection<string> obtained)` → `CountActive(obtained, RunShapeG4Id, RunShapeG8Id)` (0..2).
	- `public static int SlotGrantCount(ICollection<string> obtained)` → `CountActive(obtained, SlotG4Id, SlotG8Id)` (0..2).
	- `public static int SlotCeilingCount(ICollection<string> obtained)` → `CountActive(obtained, CeilingG4Id, CeilingG6Id, CeilingG10Id, CeilingG20Id)` (0..4).

3. `MetaRollService` signatures (`int games` parameter replaced by `MetaActiveSnapshot active`):
	- `public static int RowWidth(MetaActiveSnapshot active, MetaConfigSO cfg)` → `active != null && active.Has(MetaFixedUnlockCatalog.RowWidthId) ? cfg.rowWidthWide : cfg.rowWidth` (cfg null-safe defaults).
	- `public static bool GoldLive(MetaActiveSnapshot active, MetaProgress progress, List<MetaCardRef> pool, MetaConfigSO cfg)` → `active != null && active.Has(MetaFixedUnlockCatalog.GoldPackId)` AND existing Rare candidate availability filter (keep `HasGoldCandidate`/pool check exactly as today).
	- `public static bool MetaPoolOpen(MetaActiveSnapshot active, MetaConfigSO cfg)` → `active != null && active.Has(MetaFixedUnlockCatalog.MetaPoolId)`.
	- `public static List<MetaOffer> RollRow(MetaProgress progress, List<MetaCardRef> pool, MetaActiveSnapshot active, System.Random rng, MetaConfigSO cfg)` — `active ?? MetaActiveSnapshot.Capture(null)`. Inside: `RowWidth(active, cfg)`, `MetaPoolOpen(active, cfg)`, `GoldLive(active, progress, pool, cfg)`, and directed gate `active != null && active.Has(MetaFixedUnlockCatalog.DirectedPackId) && u < Mathf.Clamp01(DirectedP(progress, cfg))` (preserve exact RNG draw sequence for a given gate state!). Keep `DirectedP(progress, cfg)` formula (`min(directedCap, directedChance + directedPerTier * MetaTier("dir"))`), now reading `.30/.10/.50` from config.

4. `MetaConfigSO.cs` defaults AND `Assets/SORefs/OuterLoop/MetaConfig.asset` YAML (both updated):
	- `directedChance = 0.3f` (YAML `0.3`), `directedPerTier = 0.1f` (YAML `0.1`), `directedCap = 0.5f` (YAML `0.5`), `gradeOverflow = 1f` (YAML `1`).
	- Tooltips of `directedFromGame`, `goldFromGame`, `wideRowFromGame`, `metaPoolFromGame` updated: reference metadata only (kept for catalog alignment test); runtime gates read obtained `fixedUnlocks` (`plan-ftue-unlock-pacing-2026-12-22 §2.2`).

5. `MetaSettleService` serializable models:
	- `[Serializable] public class MetaOffer`? Note: `MetaOffer` is declared in `MetaRollService.cs` — add `[System.Serializable]` and make `MetaIds` `public List<string> MetaIds = new List<string>();` (non-readonly). `Kind`, `DirectedKind` stay.
	- `[System.Serializable] public sealed class MetaSettlePick` (`public List<MetaOffer> Row = new List<MetaOffer>(); public bool Claimed;`).
	- `[System.Serializable] public sealed class MetaSettleSession`:
		- keep existing field names/types (`OpenId`, `BaseOpenId`, `Xp`, `PicksGranted`, `Games`, `FirstPickIndex`, `RowRevision`, `Picks` non-readonly `List<MetaSettlePick>`, `FixedUnlockIds` non-readonly `List<string>`, `FixedUnlocksPresented`, `CurrentPick`), keep computed `public bool AllClaimed { get { return CurrentPick >= Picks.Count; } }`.
		- add `public List<string> ActiveSnapshotIds = new List<string>();` (catalog-known `progress.fixedUnlocks` snapshot taken at `BeginSession` before any flip; NEVER modified by `MarkFixedUnlockObtained`/`ClaimPick`).
		- add `public bool Committed;`
		- add `[NonSerialized] private MetaActiveSnapshot _snapshot;` and `public MetaActiveSnapshot Snapshot { get { return _snapshot ?? (_snapshot = MetaActiveSnapshot.Capture(ActiveSnapshotIds)); } }`.
	- Signatures of `ApplyRunEnd`, `BeginSession`, `ClaimPick`, `RefreshCurrentRow`, `MarkFixedUnlockObtained` unchanged from current code.
	- `ApplyRunEnd`:
		- Remove `games >= XpGainGrantGames` auto `"xp"` tier block.
		- Capture `MetaActiveSnapshot active = MetaActiveSnapshot.Capture(progress.fixedUnlocks);` right after computing `RunXp` (before any `fixedUnlocks` mutation).
		- Manual (`!autoClaim`): `BeginSession` populates `session.ActiveSnapshotIds` from catalog-known ids in `progress.fixedUnlocks` and `MetaProgressStore.PendingSettlement = session;` (setter saves mirror incl. session).
		- Auto (`autoClaim`): keep `ActiveSnapshotIds`? Session stays null (`result.session = null`). Mark each `Due` id via shared internal `ApplyFixedUnlockObtained(progress, id)` (adds to `fixedUnlocks`, grants `xp` tier once if `XpGainId`) and add to `result.claimedFixedUnlocks`, THEN roll `granted` rows via `RollRow(progress, pool, active, rng, cfg)` passing the PRE-mark `active` snapshot so bypass rows equal pre-claim rows.
	- `MarkFixedUnlockObtained(session, progress, id)`: `session != null && session.FixedUnlockIds.Contains(id)` guard; apply via shared helper (grants `xp` tier once if `XpGainId`); call `MetaProgressStore.Save()` even if id was already in `fixedUnlocks` (tier guard idempotent); return `true` iff newly added (or return true on valid claim — keep current return convention: currently returns `false` if null/already contains in session list, `true` otherwise; preserve documented return and update `MetaSettleServiceTests` accordingly).
	- `ClaimPick`: remove `if (session.AllClaimed) MetaProgressStore.PendingSettlement = null;`; `RefreshCurrentRow` uses `session.Snapshot`; call `MetaProgressStore.Save()` at end of every `ClaimPick` (and inside `RefreshCurrentRow` before commit? once at end is enough because `RefreshCurrentRow` updates `session.OpenId` before `Commit` builds body).

6. `MetaProgressStore` (`MetaProgress.cs`):
	- `MirrorDto` add `public MetaSettleSession pendingSettlement;`.
	- `public static MetaSettleSession PendingSettlement { get { return _pendingSettlement; } set { _pendingSettlement = value; Save(); } }` with `private static MetaSettleSession _pendingSettlement;`.
	- `Load()` sets `_pendingSettlement = dto.pendingSettlement;` directly (never via setter). `Save()` sets `dto.pendingSettlement = _pendingSettlement;` and persists it alongside mirror fields.
	- EditMode safety: `Save()` MUST NOT write to real `persistentDataPath` in EditMode — in EditMode only write when `OverrideFilePathForTests` is non-null. `Load()` in EditMode without `OverrideFilePathForTests` reads/keeps in-memory without touching user disk (check current behavior and keep tests isolated via `OverrideFilePathForTests`).
	- `OverrideFilePathForTests` setter: always sets `_overridePath = value; _loaded = false; _current = null; _pendingSettlement = null;` (even if same path — enables reload-from-disk tests). `ResetForTests()` clears `_pendingSettlement = null` without writing to disk (save only via explicit `Save()`).

## Cross-module contract for Module B (ShopSettleMode)
- Consumes from A: `session.FixedUnlockIds`, `session.AllClaimed`, `session.CurrentPick`, `session.Snapshot`, `MetaProgressStore.PendingSettlement` (non-null from `ApplyRunEnd` until `ShopSettleMode.Exit()` clears it; also restored from `meta_progress.json` on process restart and re-entered by `TryActivate`), `MetaFixedUnlockCatalog.IsKnown(id)`.
- Exposes on `ShopSettleMode` (for tests):
	- `public enum SettleEntryRoute { PickWalk = 0, UnlockReveal = 1, NoPackEnd = 2 }`
	- `public static SettleEntryRoute RouteForSession(MetaSettleSession session, bool panelShown, bool exhausted, int pendingUnlockCount)`:
		- if `session != null && !session.AllClaimed && panelShown && !exhausted` → `PickWalk`.
		- else if `pendingUnlockCount > 0` → `UnlockReveal`.
		- else → `NoPackEnd`.
	- `public static List<string> PendingFixedUnlocksForSession(MetaSettleSession session, ICollection<string> obtained)` (in `ShopSettleMode.UnlockReveal.cs`): distinct catalog-known ids in `session.FixedUnlockIds` not in `obtained`, in `session.FixedUnlockIds` order (ignores `FixedUnlocksPresented`).
- Behaviors:
	- `PendingFixedUnlockIds()` instance → `PendingFixedUnlocksForSession(_session, MetaProgressStore.Current.fixedUnlocks)` (null-safe).
	- `ShowFixedUnlockReveal()` sets `_endState = true`, sets `_session.FixedUnlocksPresented = true` + `MetaProgressStore.Save()` after mounting attempt, spawns `PendingFixedUnlockIds()` tiles.
	- `ShowNoPackOrUnlockReveal()` uses `PendingFixedUnlockIds().Count > 0 ? ShowFixedUnlockReveal() : ShowNoPack()`.
	- `RenderPick()`:
		- `_session == null` → keep safe fallback `RenderNoPackEndFallback()` (NOT `Exit()` — calling `Exit()` when `_session == null` would clear `PendingSettlement` and `ResetRunForNewRun()` silently without player action!). Safer: if `_session == null` render `ShowNoPack()` end state with 开始新局 button.
		- `ClearPacks(); ClearSpread();`
		- evaluate `RouteForSession(_session, _panelShown, IsExhausted(), PendingFixedUnlockIds().Count)`:
			- `UnlockReveal` → `ShowFixedUnlockReveal(); return;`
			- `NoPackEnd` → `ShowNoPack(); return;` (ensure `ShowNoPack` sets `_endState = true`, `_packPanel`/`_header` hidden, `RefreshBar()`, `SetForward(true, StartNewRunText)`)
			- `PickWalk` → existing normal pack layout + row spawning; if spawn produces `_spreadTotal == 0` retry guard, guard recursion depth or fall through to `RouteForSession` end states without ever calling `Exit()`.
	- `Activate` tail: after `_stageOk` check:
		- compute `SettleEntryRoute route = RouteForSession(_session, _panelShown, IsExhausted(), PendingFixedUnlockIds().Count);`
		- if `route != SettleEntryRoute.PickWalk` → `RenderPick();`
		- else `if (EntryAnimationEnabled()) BeginEntryAnimation(); else RenderPick();`
		- (Also check `EntryAnimationRoutine` end calls `RenderPick()` — after entry anim it reveals/opens? Keep existing flow for `PickWalk`.)
	- `RevealClaimed`: compute `fixedIds = PendingFixedUnlockIds()` BEFORE `n == 0` early return; only `RenderPick()` early when `n + fixedIds.Count == 0` (and `RenderPick` now never `Exit()`s silently, so when all packs claimed & no fixed left it lands on `ShowNoPack` end screen where player presses 开始新局 — no auto-exit!). Wait: when a normal pack claims its cards and player flips them, existing UX is: last pick's cards flip → `OnCardFlipped` lights `开始新局` (because `HasNextPickToWalk()` false) → pressing 开始新局 calls `Exit()`. Keep that UX! `RenderPick()` is only reached from `Activate`, `OnForward` (`HasNextPickToWalk()` true), and `RevealClaimed` fallback — never auto-`Exit()` from `RenderPick`. On the last pick's normal spread (`RevealClaimed` spawned cards, `fixedIds.Count == 0` or `>0`), `OnCardFlipped` already lights `开始新局` once `_endState` logic/labels are right — for normal last-pick spread `HasNextPickToWalk()` is false so `ForwardLabel` returns `StartNewRunText` and `OnForward` (`HasNextPickToWalk()` false → `ScheduleExit()`) exits properly. Verify `OnForward` logic stays consistent with labels: when `_endState` → `Exit()`, else if `HasNextPickToWalk()` → fly + `RenderPick()`, else → `ScheduleExit()`. That matches!
	- `OnCardFlipped`: `SetForward(true, _endState ? StartNewRunText : ForwardLabel(HasNextPickToWalk(), !IsExhausted()));`
	- `Exit()` unchanged externally (`public void Exit()`), still saves + commits once + sets `PendingSettlement = null` (persists null via A's setter).

## Cross-module contract for Module C (FTUE matching + telemetry)
- `OpponentMatchingConfigSO` new fields (`.cs` defaults AND `Assets/Resources/OpponentMatchingConfig.asset` YAML):
	- `ftueRuns` = 3 (YAML `ftueRuns: 3`, `[Range(0, 10)]`, tooltip: 0 disables FTUE)
	- `ftueRampRuns` = 4 (YAML `ftueRampRuns: 4`, `[Range(1, 12)]`)
	- `ftueStartOffset` = -512 (YAML `ftueStartOffset: -512`)
	- `ftuePreferWeakest` = true (YAML `ftuePreferWeakest: 1`)
	- `ftueBandRelaxation` = 99 (YAML `ftueBandRelaxation: 99`, `[Range(0, 99)]`)
- `OpponentStrengthPlanner` new methods (existing 4-arg `TargetOffset`, 4-arg `TargetRating`, 7-arg `SelectSlate` signatures PRESERVED; `SelectSlate` gets optional `int runNumber = 0` at end):
	- `public static float FtueBlendWeight(int runNumber, OpponentMatchingConfigSO cfg)`:
		- `ftueRuns = cfg != null ? Mathf.Max(0, cfg.ftueRuns) : 3`; if `ftueRuns <= 0 || runNumber <= 0` → `1f`; if `runNumber <= ftueRuns` → `0f`; else `Clamp01((runNumber - ftueRuns) / (float)Mathf.Max(1, cfg != null ? cfg.ftueRampRuns : 4))`.
	- `public static int TargetOffsetForRun(int runNumber, int battleIndex, int battleCount, OpponentMatchingConfigSO cfg)`:
		- `w = FtueBlendWeight(runNumber, cfg)`, `baseOffset = TargetOffset(battleIndex, battleCount, cfg)`; if `w >= 1f` return `baseOffset`; else `Mathf.RoundToInt((1f - w) * startOffset + w * baseOffset)` where `startOffset = cfg != null ? cfg.ftueStartOffset : -512`.
		- Must produce exact table for `battleCount = 4` (cfg defaults): r1..3 `-512` (both first & last); r4 `-421 → -375`; r5 `-330 → -238`; r6 `-238 → -102`; r7+ `-147 → 35` (`curveStartOffset`/`curveEndOffset`).
	- `public static int TargetRatingForRun(int playerRating, int runNumber, int battleIndex, int battleCount, OpponentMatchingConfigSO cfg)` → `playerRating + TargetOffsetForRun(...)`.
	- `public static bool IsFtueRun(int runNumber, OpponentMatchingConfigSO cfg)` → `cfg == null || cfg.ftueRuns <= 0 ? false : (runNumber >= 1 && runNumber <= cfg.ftueRuns)` (when `cfg == null` return `runNumber >= 1 && runNumber <= 3` or false — pick explicit `cfg != null && cfg.ftueRuns > 0 && runNumber >= 1 && runNumber <= cfg.ftueRuns` so null config never enables FTUE).
	- `public static bool IsFtueWeakestActive(int runNumber, OpponentMatchingConfigSO cfg)` → `IsFtueRun(runNumber, cfg) && cfg.ftuePreferWeakest`.
	- `SelectSlate(..., List<int> bounties, int runNumber = 0)`:
		- `target = runNumber > 0 ? TargetRatingForRun(playerRating, runNumber, battleIndex, battleCount, cfg) : TargetRating(playerRating, battleIndex, battleCount, cfg)`.
		- When `IsFtueWeakestActive(runNumber, cfg)` (note `playerRating` for distance computations only): `favored` = candidate with minimum `EffectiveRating` in pool (ties: smaller `|EffectiveRating - target|`, then pool order which `PeekSlate` already shuffled). Second panel (`challenge` slot) = next-lowest `EffectiveRating` candidate preferring different `username` from `favored`, fallback any next-lowest `EffectiveRating` — do NOT use `target + challengeGap` during FTUE weakest policy (protects win-rate band). Bounties still computed by `Bounty(EffectiveRating, target, cfg)`.
		- When NOT `IsFtueWeakestActive`: exact existing selection logic, except when `runNumber > 0` target uses `TargetRatingForRun` (so ramp runs 4-6 also get mixed target offsets).
- `OpponentDeckCache`:
	- `public static System.Func<int> RunNumberOverrideForTests;` (reset in test SetUp/TearDown).
	- `public static int ResolveRunNumber()` → if `RunNumberOverrideForTests != null` return `RunNumberOverrideForTests()`; else find `PhaseManager` (`Object.FindFirstObjectByType<PhaseManager>()` — verify project uses `FindFirstObjectByType` or `FindObjectOfType` with grep) and return `pm.ConcludedRuns + 1`; fallback `1`. Wrap in try/catch returning 1.
	- `PeekSlate(..., out List<int> bounties, int runNumber = 0)`:
		- when `runNumber <= 0`: if called from `OpponentSelectPage` it always passes explicit `runNumber >= 1`. For direct callers with `runNumber == 0`, keep 100% legacy behavior (`TargetOffset` authored curve, exact `cfg` legacy fallback when `playerRating <= 0`, normal `bandRelaxation` window, non-weakest selection). This keeps every existing `OpponentDeckCacheTests` test unchanged and deterministic!
		- when `runNumber > 0`:
			- `ftue = IsFtueRun(runNumber, cfg)`.
			- if `!ftue` and `cfg.playerRating` check fails → legacy fallback as today (so ramp runs 4-6 with `playerRating <= 0` — rare — fall back cleanly; or use `EntryRating` when `runNumber > 0` and `cfg.enabled`? Keep: legacy fallback applies when `cfg == null || !cfg.enabled || (cache.playerRating <= 0 && !(ftue && cfg.ftuePreferWeakest))` — during FTUE weakest active allow `playerRating = cache.playerRating > 0 ? cache.playerRating : EntryRating`).
			- window radius = `ftue ? Mathf.Max(Mathf.Max(0, cfg.bandRelaxation), Mathf.Max(0, cfg.ftueBandRelaxation)) : Mathf.Max(0, cfg.bandRelaxation)` — widened for ALL FTUE runs (even ramp 4-6? Use `cfg.ftuePreferWeakest ? ftueRadius : normalRadius` — tie band widening to `ftuePreferWeakest` so toggling `ftuePreferWeakest` off reverts supply policy completely while keeping target curve).
			- `SelectSlate(window, effectivePlayerRating, battleIndex, battleCount, count, cfg, bounties, runNumber)`.
			- Call `MetaPacingTelemetry.LogSlate(...)` (see below) when `runNumber > 0` (both FTUE and non-FTUE runs so actual win rate by run index can be analyzed!).
	- `ConsumeCandidate(..., List<int> offeredDeckIds = null, int runNumber = 0)` (optional `runNumber` appended at end so all existing positional callers compile & keep `runNumber=0` exact-radius guard):
		- `int effectiveRadius = Mathf.Max(0, bandRelaxation);` if `IsFtueWeakestActive(runNumber, OpponentMatchingConfigSO.Me)` → `effectiveRadius = Mathf.Max(effectiveRadius, OpponentMatchingConfigSO.Me.ftueBandRelaxation)`. Use `effectiveRadius` in the `Mathf.Abs(d.sessionNum - battleIndex) <= effectiveRadius` guard. Pass `runNumber` through to `reservedRunNumber` (reset on `OnRunStarted`/`ClearForTests` alongside `reservedBattleIndex` — check existing reset methods and add field reset there).
- `OpponentSelectPage.TryPeekForSession`: compute `int runNumber = OpponentDeckCache.ResolveRunNumber();` and pass `runNumber: runNumber` to `PeekSlate`. Do not touch `ShopHudBinder.cs` or `PhaseManager.cs` call sites.
- `PhaseTransitionDriver` (`SelectionToCombatRoutine` around :393-403 only — preserve `Sfx.Play(SfxCue.TR04)` at :380 and every other `Sfx` line):
	- `int runNumber = pm.ConcludedRuns + 1;`
	- `int targetRating = (playerRating > 0 || OpponentStrengthPlanner.IsFtueWeakestActive(runNumber, OpponentMatchingConfigSO.Me)) ? OpponentStrengthPlanner.TargetRatingForRun(playerRating > 0 ? playerRating : OpponentStrengthPlanner.EntryRating, runNumber, battleIndex, pm.BattlesForRun(), OpponentMatchingConfigSO.Me) : 0;` (for non-FTUE `runNumber > 0` with `playerRating > 0` `TargetRatingForRun` returns FTUE-mixed target for runs 4-6 and authored curve for 7+ — consistent with `PeekSlate`!).
	- pass `runNumber: runNumber` to `OpponentDeckCache.ConsumeCandidate(...)`.
- `MetaPacingTelemetry` (`Assets/Scripts/Managers/MetaPacingTelemetry.cs`, namespace `DefaultNamespace.Managers`):
	- Static class, never throws out of public methods (`try/catch` swallow + one Debug.LogWarning at most).
	- Test seam: `public static string OverrideDirectoryForTests;` (null in normal runs → `Application.persistentDataPath`; ensure test dirs deleted/reset in tests' SetUp/TearDown). File name `meta_pacing_log.jsonl` (UTF-8 append via `File.AppendAllText(path, json + "\n", new UTF8Encoding(false))`, creating directory if needed).
	- `public static void LogSlate(int runNumber, int battleIndex, int battleCount, int playerRating, int targetOffset, int targetRating, List<OpponentDeckEntry> window, List<OpponentDeckEntry> chosen, List<int> bounties, bool preferWeakest)` — builds one compact JSON object via `[Serializable]` DTO + `JsonUtility.ToJson` containing `event="ftue_slate"`, `utc` (`DateTime.UtcNow.ToString("o")`), `runNumber`, `battleIndex`, `battleCount`, `playerRating`, `targetOffset`, `targetRating`, `targetExpectedWinRate` (`OpponentStrengthPlanner.ExpectedWinRate(playerRating, targetRating)`), `candidateCount` (`window?.Count ?? 0`), `minCandidateEffectiveRating` (min over window using `OpponentStrengthPlanner.EffectiveRating(d, battleIndex, cfg)` — pass `cfg` or compute inside), `preferWeakest`, and arrays `chosenDeckIds`, `chosenEffectiveRatings`, `chosenExpectedWinRates` (`ExpectedWinRate(playerRating, chosenEffective)`), `bounties`. (Check `JsonUtility.ToJson` serializes `List<int>`/`List<float>` fields — yes, public List fields on `[Serializable]` class serialize fine.)
	- `public static void LogBattleResult(int runNumber, int battleIndex, string outcome, int bounty, int targetRating, int opponentEffectiveRating, int playerRating)` — writes `event="ftue_battle_result"` JSON line with same fields (`utc`, `runNumber`, `battleIndex`, `outcome` ("win"/"loss"/"draw"), `bounty`, `targetRating`, `opponentEffectiveRating`, `playerRating`, `actualExpectedWinRate`).
	- Hook `LogBattleResult` where battle outcome is reported in C-owned files: check `OpponentDeckCache.cs` (`grep` for `pendingBounty` / `Report` / `Staged`) — `PhaseManager.cs:815` reads `OpponentDeckCache.Current` and :312-315 take `pendingBounty` etc. Grep `ReportGhost` / `pendingBounty` in `Assets/Scripts` to find where `pendingTargetRating`/`pendingOfferedDeckIds` are consumed (likely `PhaseManager.ReportGhostCombat` or `OpponentDeckCache` method). If the consumption site is in `PhaseManager.cs` (Module A's file — DO NOT edit `PhaseManager.cs`), expose the public static method and send a message to lead via `send_message({ agent: "lead", message: "..." })` giving the exact file:line and 5-line snippet to insert after Module A finishes (lead will apply it at integration).
