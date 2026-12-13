# EditMode Test Runbook

Canonical procedure for the EditMode suite and the measured ways a run can report a false green.
Scope: `Assets/Scripts/Editor/Tests` (no asmdef; compiles into `Assembly-CSharp-Editor`).

## Baseline

- 2026-12-13 after the false-green Batch 1 + Batch 2: **954 total / 953 passed / 0 failed / 1 skipped** (~19 s).
	If the live total is higher, a feature branch added tests between runs; name the extra class before
	attributing its failures to the suite.
- The one skip is `RecorderAnimationPlayerTests.PlayRecordersCoroutine_SameSourceMultipleRecorders_PopsUpOnce`
	(`[Ignore]`: nested-coroutine timing in a full run; passes standalone).
- Expected console errors during a green run (all asserted/known):
	`[EffectChainManager] ERROR: chain depth reached limit`, two `Destroy may not be called from edit mode!`,
	`[PhaseManager] ... recording an ordinary non-draw loss (Abnormal)`, `[UploadOutbox] ... HTTP 413`.

## Run procedure (Unity MCP)

1. `EditorSceneManager.SaveOpenScenes()` immediately before `run_tests` (pre-approved; prevents the save modal).
2. `run_tests` EditMode, `init_timeout` 180000. Use the full selection: a non-empty selection also forces the
	synchronous recompile that clears an unfocused compile request.
3. Verify `total > 0` and that it equals the last baseline plus/minus the tests you added or removed.
	A filter matching **0** tests returns `passed` without compiling — never trust that.

## Four false-green traps

### 1. Zero-test filter

`run_tests` whose filter matches no tests reports `passed` without compiling. A freshly written test class
that has not compiled yet therefore looks green. Guard: the run total must be non-zero and match the
expected suite size; for a new class, confirm its name appears in the results (or that the total grew).

### 2. Stale assembly

Editing a `.cs` does not make Unity recompile, and `EditorApplication.isCompiling == false` does not prove
freshness. The runner will execute the previous assembly and report yesterday's assertions.

Guard: after every `.cs` edit, request a compile, then compare the DLL mtime against the newest source:
	`Assembly-CSharp.dll` for production code and `Assembly-CSharp-Editor.dll` for tests/headless code.
Also resolve a new type via `System.Type.GetType("X, Assembly-CSharp-Editor")`; null means the assembly is old.

### 3. Unfocused compile deferral

While `InternalEditorUtility.isApplicationActive == false`, compile requests are queued; `isCompiling`
can read false while nothing has compiled. A new `.cs` also needs an import: without `AssetDatabase.Refresh()`
it has no `.meta`, compilation fails with `CS0103`, and the run silently uses the old assembly.

Guard: call `AssetDatabase.Refresh()` + `CompilationPipeline.RequestScriptCompilation()` from `execute_code`,
wait for the DLL mtime to advance, then run. The 2026-12-13 measurement: a full run reported 947 green on the
old assembly, while `Assembly-CSharp-Editor.dll` compiled 30 s later; the real total was 953.

### 4. Dirty scene save modal

A dirty active scene makes the Test Runner raise the "Scene(s) Have Been Modified" modal, which blocks the
main thread (the job ends as "failed to initialize" or hangs). The prompt cannot be intercepted.

Guard: `SaveOpenScenes` immediately before every run. Any test that creates scene-level objects
(`ResultStatsPanel.Build` / `BuildChartPage`) must `Clear()` in `[TearDown]`, not only at the end of the
test body, or a failed assert leaks a root into GameScene and the next run's save bakes it in.

## Post-run verification

- `summary.failed == 0`; `skipped` only the known `[Ignore]` above.
- `read_console` with `types: ["error"]`: only the expected entries listed under Baseline. The shared
	`HeadlessCardBridge` logs an error for an unmapped `GameEvent` asset by design (it leaves that listener
	inert instead of mis-firing it as `onMeRevealed`).
- Stop Play Mode before running. A production Play session can pollute singletons and cached identity;
	`OpponentDeckCacheTests` now pins its own identity and directory.

## Related

- `docs/AgentRegistry.md` — parallel session claims before editing files or using editor tools.
- `AGENTS.md` — stale-assembly, unfocused-compile and dirty-scene post-mortems.
- `plans/plan-infinity-detection-2026-09-17.md` §23 — measurements behind the compile-deferral trap.
