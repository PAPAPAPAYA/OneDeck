# Infinity Batch Scan — Operation Manual

Operational reference for `Assets/Scripts/Editor/Headless/InfinityBatchScan.cs`, `ComboMinimizer.cs`, and `RunBudgetSim.cs`.
Design rationale, post-mortems, and server/combo-library contract: `plans/plan-infinity-detection-2026-09-17.md` §20–§26 (read §24 first).

## Safety invariants (why previous scans hung or lost work)

1. **Never disable the L0 reveal budget**: in `CombatBudgetGuard`, `GuardTotal = 0` means *no total-reveal cap*, and the sim loop also stops on `MaxIterations` (default 20,000 reveals). A batch scan passing `GuardTotal = 0` over many ddmin seeds can simulate millions of reveals on the main thread until Unity is force-killed.
	- `InfinityBatchScan.BuildBoundedDetectionOptions(options, warnings)` clones `options` and clamps non-positive or oversized caps to `ScanGuardTotal = 400`, `ScanGuardRounds = 60`, `ScanMaxIterations = 4000`, `RevealTraceCap <= ScanGuardTotal`, and forces `EnableOvertimeFatigue = false` for the loop verdict.
	- Neither `Run` nor `ScanCandidate` nor `TraceRingsFromLastScan` mutates the caller's `RunBudgetSim.Options` instance.
	- **Production harm telemetry stays `Options.Production()`** (fatigue ON, real L0 caps, §16.3 split): it runs once per tripped deck after the loop verdict, and is skipped when a cancellation / slice cutoff is already requested.
2. **ddmin budgets are hard per-sim-run caps**: `ComboMinimizer.Minimize(..., maxRuns, maxSeconds, shouldStop)` checks `maxRuns` / `maxSeconds` / `shouldStop` **before every individual `RunVsDummy` call** (not between predicates). `result.RunsPerformed <= maxRuns` always holds (and `maxRuns = 0` executes 0 sims).
	- Default scan budget per candidate: `ScanMinimizerMaxRuns = 120` sim runs and `DefaultMinimizerSecondsPerCandidate = 30` seconds.
	- When ddmin stops on a budget it sets `MinimizeResult.Truncated = true` and `TruncationReason` (`"maxRuns"` / `"timeBudget"` / `"cancelled"`), leaves `IsOneMinimal = false` and `MultiSeedStable = false` if unproven, and returns partial reductions for review only.
3. **Never post partial/unproven candidates**:
	- `InfinityBatchScan.IsProven(deck)` requires `(deck.unbounded || deck.workExplosionProven)` AND `oneMinimal` AND `!truncated` AND `multiSeedStable` (and the report tables count a row proven when `status == infinite` and `IsProven(deck)`).
	- `tools/outputs/post_loop_reports.js` independently re-checks `deck.status === 'infinite' && deckId > 0` and `(unbounded || workExplosionProven) && oneMinimal && !truncated && multiSeedStable !== false`. Rows with `status = "pending"` or `"unresolved"`, `truncated = true`, or neither `unbounded` nor `workExplosionProven` can never be posted by the poster (even with `--include-unproven`).

## Cascade-work explosion branch (`workExplosion`, Route A)

- `CombatBudgetGuard.CascadeWorkTripped` (per-reveal-cascade work-unit budget `maxCascadeWorkUnitsPerCascade`, default 10,000; forced L0 `DrawForced` conclusion with `BudgetCapKind.CascadeWork` / `forcedReason = "cascadeWork"`) surfaces on `BudgetTripReport.WorkExplosionTripped` and `RunBudgetSim` report `WorkExplosionTripped` / `PeakCascadeWork`.
- Criterion v2 (`SuspectedInfinite` = `ArrangementCycleTripped`) runs first and keeps its existing branch unchanged. A candidate that does NOT trip criterion v2 but trips `WorkExplosionTripped` never lands in `clean`:
	- `InfinityBatchScan.ScanWorkExplosionBranch` runs `ComboMinimizer.Minimize` with `loopPredicate: r => r.WorkExplosionTripped` (on `DefaultSeeds` if already reproducible there, else on 2 deterministically chosen seeds from `1..64` that reproduce it; `reportJson.reproSeeds` and `tripSignal` carry the exact seeds used).
	- **Promoted (`status = infinite`)** only when `minimized` is non-empty, `IsOneMinimal`, `!Truncated`, and `MultiSeedStable` across the `reproSeeds`: row fields set `workExplosionProven = true`, `unbounded = false`, `peakCascadeWork = <measured>`, and `reportJson` has `workExplosion: true` and `unbounded: false` (`LoopReportBuilder` preserves `workExplosion` for ddmin seeds too).
	- **Not promoted (`status = unresolved`)** when ddmin budget starves (`minimizerRuns` / `truncationReason` populated), not 1-minimal, not multi-seed stable, or not reproducible on 2 seeds in `1..64`: `workExplosionProven = false`, `unbounded = false`, `reportJson` empty.
- **Route A `combos` library contract** (`server/onedeck-api/server.js` `extractProvenCombo`): `payload` JSON is accepted into `combos` when (`unbounded === true` OR `workExplosion === true`) AND `mySide` non-empty AND `oneMinimal === true` AND `truncated !== true` AND `multiSeedStable !== false`. Server-side `combos` containment then blocks any ghost containing `mySide`. Uploading `workExplosion` reports to production requires deploying the updated `server.js` to ECS first (an un-updated server safely rejects `unbounded: false`). Poster upload itself is never automatic (`--post --player-id` required, only when the user asks).

## Interactive editor: non-blocking pump (default menu path)

- **Menu `Tools/Infinity/Batch Scan (report only)`** and **`Tools/Infinity/Batch Scan incl. flagged (report only)`** call `StartInteractiveScan` — they return immediately after building the queue.
- Simulation runs on `EditorApplication.update` (`PumpInteractiveScan`) with at most **`PumpTickBudgetSeconds = 0.04` s** of simulation per editor callback, then yields so Unity repaints, handles window messages, and answers MCP bridge pings.
- **Cancel**: menu `Tools/Infinity/Cancel Active Scan` (enabled only while a scan is active) sets `ActiveSession.CancelRequested = true`. Cancellation stops between individual sim runs inside ddmin and before the next candidate.
- **Single active scan guard**: `StartInteractiveScan` returns the already-running `ActiveSession` (with a warning) if one exists, so two scans never share the global headless singletons concurrently. It refuses to run in Play mode (throws `InvalidOperationException`) and cancels cleanly if Play mode is entered mid-scan.
- **Do not use `StartInteractiveScan` in `-batchmode -quit`**: it relies on `EditorApplication.update` ticks and `-quit` can exit before pumping completes. It throws `InvalidOperationException` in `Application.isBatchMode`; use synchronous `Run` / `ScanFromBatch` there.

### Report files written by scans

| File | Path | When written / cleaned |
|---|---|---|
| Canonical JSON + Markdown | `tools/outputs/infinity_scan_<UTC>.json` and `.md` | Written on completion of `Run(..., writeReport: true)` or `StartInteractiveScan` when `ScanLimits.WriteReportOnComplete = true` — **also for partial/cancelled runs** (never silently lose measured verdicts). Path also returned in `ScanReport.finalReportPath` / `InteractiveScanSession.FinalReportPath`. |
| Live checkpoint | `tools/outputs/infinity_scan_partial.json` (fixed path, overwritten, no dated twins) | Written at scan start and after every finished candidate while `ScanLimits.WritePartialReport = true`. Deleted once a run completes with **no** `pending` rows and `cancelled == false`. If you find this file on disk, a previous scan did not finish cleanly. |

`ScanReport` fields to read when interpreting a partial/interrupted report:

- `cancelled`: true when the user (or Play-mode guard) cancelled early.
- `partial`: true whenever at least one `decks[i].status == "pending"` (some scannable candidates in this report were not simulated — because of slicing, time cap, or cancellation).
- `decks[i].status`: `infinite` / `clean` / `unresolved` / `alreadyFlagged` / `duplicate` / `pending`. **Never interpret `pending` as `clean`.**
- `decks[i].truncationReason` and `minimizerRuns`: why ddmin stopped early and how many `RunVsDummy` sims it actually spent.
- `decks[i].error`: non-empty when an exception was thrown inside that candidate. Per-candidate exceptions are caught (`Debug.LogError` with stack trace), mark that row `unresolved` with empty `reportJson`, and let the rest of the queue continue.

## Programmatic APIs

### `Run` (synchronous — blocks the main thread until the slice finishes)

```csharp
var limits = new InfinityBatchScan.ScanLimits
{
	StartIndex = 0,                  // index into the deduplicated sim work queue (not raw input rows)
	MaxCandidates = 20,              // sim candidates in this slice (0 = no slice-count cap)
	MaxSeconds = 120,                // wall-clock budget for the slice (0 = unlimited at slice level)
	MinimizerMaxRuns = 120,          // hard sim-run cap per ddmin (<=0 falls back to ScanMinimizerMaxRuns)
	MinimizerMaxSecondsPerCandidate = 30, // per-ddmin wall clock (0 = 30s default; negative = unlimited)
	WritePartialReport = true,
	WriteReportOnComplete = true,
};
InfinityBatchScan.ScanReport report = InfinityBatchScan.Run(
	candidates: null,                // null -> default dump/server candidates; empty list -> returns null
	seeds: null,                     // null -> DefaultSeeds { 4242, 7, 11 }
	dummySize: InfinityAttribution.DefaultDummySize,
	dummyHp: InfinityAttribution.DefaultDummyHp,
	options: RunBudgetSim.Options.LoopDetection(), // cloned and bounded, never mutated
	writeReport: true,
	includeFlagged: false,
	limits: limits);
// Next slice of the same candidate list: advance limits.StartIndex by MaxCandidates (dedup happens deterministically first).
```

Slice indices (`StartIndex` / `MaxCandidates`) are applied **after** prefab resolution and content-key deduplication over `simWork`, so duplicate uploads never shift a slice boundary unpredictably. `StartIndex` indexes into `report.decks`'s sim-order rows — note that skipped/deduped/unresolved rows are interleaved in `report.decks`, so a second slice of the same `candidates` list should use the next `StartIndex` (`StartIndex + MaxCandidates`).

### `StartInteractiveScan` (non-blocking — preferred inside a live editor)

```csharp
var limits = new InfinityBatchScan.ScanLimits { MaxCandidates = 40 };
InfinityBatchScan.InteractiveScanSession session =
	InfinityBatchScan.StartInteractiveScan(candidates: null, seeds: null, options: null,
		includeFlagged: false, limits: limits);
// session.Active, session.CompletedSimCandidates, session.TotalSimCandidates, session.Cancel()
// After completion: session.Report (ScanReport), session.FinalReportPath, InfinityBatchScan.ActiveSession == null.
```

If every input candidate is already flagged / duplicate / unresolved, `StartInteractiveScan` returns a **synchronously completed session** (`Active == false`, report already written when `WriteReportOnComplete` is true) and never registers an `EditorApplication.update` callback.

## Running heavy scans safely

1. **Keep the interactive editor and headless batch mode on separate project copies.** Do not run `Unity.exe -batchmode` against the live project directory while a GUI editor has it open — `Temp/UnityLockfile` and shared `Library/` AssetImport workers conflict. Use a separate worktree/clone directory for heavy batch scans.
2. **Never put `-logFile` under `Temp\` or `%TEMP%`**: Unity deletes and recreates `Temp/` at startup (and `%TEMP%` cleanup breaks). Use `Logs/` under the project or an absolute directory outside `Temp/`.
3. **PowerShell batch launch template** (pre-quote paths containing spaces in ONE string for `-ArgumentList`; PowerShell joins array elements without re-quoting them):

```powershell
$unity = "C:\Program Files\Unity\Hub\Editor\6000.3.9f1\Editor\Unity.exe" # resolve via Get-ChildItem or editor path, never hardcode from memory
$proj = "D:\Unity Projects\OneDeck"
$log = Join-Path $proj "Logs\infinity_scan_batch.log"
$argString = "-batchmode -quit -projectPath `"$proj`" -executeMethod InfinityBatchScan.ScanFromBatch -logFile `"$log`""
$p = Start-Process -FilePath $unity -ArgumentList $argString -Wait -PassThru
$p.ExitCode
```

4. **Unfocused interactive editor compiles**: plain `refresh_unity` and `EditorApplication.delayCall` can stall while the Unity window is unfocused. Calling `AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport)` in `execute_code` forces compilation; verify `EditorUtility.scriptCompilationFailed == false`, console errors = 0, and `Assembly-CSharp-Editor.dll` mtime newer than the edited `.cs` files before running tests. Save open scenes (`EditorSceneManager.SaveOpenScenes()`) immediately before `run_tests`.
