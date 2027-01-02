# Testing Realism Guide

Standing guide for tests that must reflect what the game actually runs. Read this before
writing new tests, and use the audit checklist at the end when reviewing the existing suite.

The goal is simple: a green test must fail when the production path is broken. A test that
passes because it hand-wired state the game never builds is worse than no test - it turns a
live bug into a false green.

## Case Study: RELIC_BLOOD_PACT (2026-12-14)

Three false-green patterns were found in one feature:

1. **Test hand-wired a reference production never had.** `Step5BatchBEngineTests` assigned
   `atk.curseEngine = CreateEffect<CurseEffect>(attacker)`, while all 48 AttackEffect card
   prefabs had `curseEngine: {fileID: 0}`. The production enhancement returned early on a null
   engine: attacks under blood pact dealt no damage and strengthened no curse. The test passed
   because it supplied a configuration the game could not produce.
2. **Test skipped the trigger chain and wrote the internal flag directly.** Tests set
   `ValueTrackerManager.bloodPactOwnerThisRoundRef.value = 1` instead of firing `afterShuffle`
   through the passive card's real listener and `ValueSetterEffect`. That bypassed the arming
   path entirely, so nobody noticed `BloodPactEnemyThisRoundRef` was never written by any prefab
   and an enemy-held passive armed the player's flag (sim already tracked the passive per side).
3. **Fixture-built state drifted from GameScene.** Headless fixtures build `GameEventStorage`,
   `ValueTrackerManager` and `CombatManager` by hand. A newly added serialized field
   (`GameEventStorage.curseCardPrefab`) is absent from those fixtures unless someone remembers
   to add it; null silently becomes a no-op.

## Rules for New Tests

1. **Every system needs at least one production-path test.**
   - Load the real card/asset prefab through `AssetDatabase.LoadAssetAtPath<GameObject>`, instantiate
     it, set statuses, call `BridgeCard(card)` (the shared `HeadlessCardBridge`), then drive the real
     entry point (`afterShuffle.Raise()`, the card's UnityEvent container, `AttackEffect.Attack()`,
     etc.).
   - Per-effect unit tests with `CreateEffect<T>` / reflection wiring are fine for pure math or
     branch logic, but they do not count as the wiring proof. Keep at least one prefab-driven test
     per production wiring path.
2. **Assert prefab / scene wiring explicitly.**
   - Add pool-wide invariants to `CardPrefabSmokeTests` (or a dedicated prefab test) for every new
     serialized reference: non-null, points at the expected asset (check the asset name/path), and
     side-specific fields both exist.
   - A missing prefab reference is invisible to compilation and to synthetic tests; only a
     prefab-driven assertion catches it.
3. **Test the observable result and the negative path.**
   - Prefer output assertions (HP, shield, curse attack, events raised, flags armed) over internal
     call counts. Cover the off state, the opposite side, self vs enemy paths, and non-matching
     effect types.
   - For a conversion rule, verify: target HP unchanged, converted target strengthened, attack
     events still fire, unarmed behavior restored, self-damage unaffected.
4. **Keep fixtures in sync with production.**
   - When adding a field to `GameEventStorage`, `ValueTrackerManager`, `CombatManager` or another
     scene-wired singleton, update `HeadlessCombatTestFixture` and `HeadlessCombatRig` in the same
     change (and prefer loading real assets such as the curse prefab instead of inventing stand-ins).
   - Missing required wiring should fail loudly (assert / error log), never silently no-op.
5. **Fix bugs red-before-green.**
   - For a bug fix, write the production-path test first and confirm it fails on the broken code
     before editing production code. If a test passes both before and after, it is not guarding
     the bug.
6. **Do not mutate production assets in tests.**
   - Prefab instances still reference real `ScriptableObject` assets (`IntSO`, `StringSO`). Replace
     those references on the instance with `CreateScriptableObject<T>()` before invoking setters;
     never write through the prefab's asset references. Destroy instantiated objects and reset
     `EffectChainManager` / global trackers in `finally`.
7. **Validate the test run itself (stale-assembly / compile traps).**
   - After any `.cs` edit, call `refresh_unity` (`compile: request`), then confirm
     `EditorApplication.isCompiling == false` and that the built `Assembly-CSharp` /
     `Assembly-CSharp-Editor` DLL mtime is newer than the edited `.cs` file. `isCompiling == false`
     alone is not proof.
   - While the Unity window is unfocused, compile requests only queue. A test filter that matches
     0 tests returns `Passed` without forcing a compile - a green that means nothing. Check
     `InternalEditorUtility.isApplicationActive`, verify the result has `total > 0`, and confirm
     the new test names appear in the result.
	- Before every `run_tests` call, save scenes so neither a dirty-scene modal nor an untitled
	  Save-As dialog can block Unity's main thread. Never call `SaveOpenScenes()` or
	  `manage_scene({ action: "save" })` while an untitled (`scene.path == ""`) scene is open: both
	  pop a Save-As file dialog for untitled scenes. Run `execute_code` (pre-approved; requires an
	  `editor` claim) to close confirmed untitled scenes without prompting and save dirty named scenes:
		```csharp
			for (int i = UnityEngine.SceneManagement.SceneManager.sceneCount - 1; i >= 0; i--) {
				var s = UnityEngine.SceneManagement.SceneManager.GetSceneAt(i);
				if (s.isLoaded && string.IsNullOrEmpty(s.path)) {
					if (UnityEngine.SceneManagement.SceneManager.sceneCount == 1) {
						UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Scenes/GameScene.unity", UnityEditor.SceneManagement.OpenSceneMode.Additive);
					}
					UnityEditor.SceneManagement.EditorSceneManager.CloseScene(s, true);
				}
			}
			int savedCount = 0;
			for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++) {
				var s = UnityEngine.SceneManagement.SceneManager.GetSceneAt(i);
				if (s.isLoaded && !string.IsNullOrEmpty(s.path) && s.isDirty && UnityEditor.SceneManagement.EditorSceneManager.SaveScene(s)) savedCount++;
			}
			return "namedSaved=" + savedCount;
		```
	  Only `string.IsNullOrEmpty(s.path)` untitled scenes are closed (never discard any saved scene
	  that has an asset path). This snippet matches `rules.js` `SaveScene(` so the guard records a
	  scene save. Use `init_timeout` ~180000 for full-suite runs.
	- Distinguish an orphaned Test Runner job from a modal hang before using `clear_stuck: true`:
	  - Orphaned job only (main thread responds to `execute_code` returning `1+1` promptly):
	    `run_tests({ clear_stuck: true })` clears the stale job record. `clear_stuck: true` is
	    exempt from `unity.save-scenes-before-tests` / `unity.refresh-before-tests` and does not
	    change `savedScenes`/`dirtyCs`.
	  - Save / Save-As modal open (main thread blocked — `execute_code` and `clear_stuck` both queue
	    behind the modal and cannot close it): first close the dialog outside Unity via human click
	    (Cancel) or `python -X utf8 tools/scripts/close_unity_save_modal.py --dry-run` followed by
	    `python -X utf8 tools/scripts/close_unity_save_modal.py`. Safety bounds of that script: it
	    only matches visible `Unity.exe` windows of Win32 dialog class `#32770` without
	    `WS_THICKFRAME` and titled `Scene(s) Have Been Modified` or `The open scene(s) have been modified externally`; it picks Cancel/`&Cancel`
	    (or `Ignore` on the external-change dialog; `action="cancel"` by default, never `Reload` or `Don't Save`/`不保存`) and sends `SendMessageW BM_CLICK`
	    (no mouse movement, no focus stealing, no `taskkill`), then waits up to `--timeout-sec`
	    (default 5s) and reports `closed: false` honestly if still open. Use `--dry-run` to inspect
	    without clicking and `--selftest` for offline checks. THEN call
	    `run_tests({ clear_stuck: true })` to clear any orphaned job state; THEN run the scene-save
	    snippet above and call `run_tests` normally. Never click Don't Save and never `taskkill`
	    Unity for a modal.
	  - External-scene-change modal (`The open scene(s) have been modified externally` with `Reload`
	    / `Ignore` buttons, `Ignore` = `IDCANCEL`): can appear after external `git mv` / file moves
	    followed by a forced refresh and blocks main thread the same way. Never click `Reload`
	    (reloads from disk, discarding in-memory edits) — this title is in `DEFAULT_TITLES`, so
	    inspect with `python -X utf8 tools/scripts/close_unity_save_modal.py --dry-run`
	    and run the same command without `--dry-run` (no extra `--title` needed): default Cancel
	    safely matches only the `IDCANCEL` `Ignore` button on this dialog (non-destructive, touches
	    neither disk nor memory).
8. **Cross-check outside the EditMode suite.**
   - Semantics that also live in the Python sim (`tools/scripts/one_deck_damage_sim.py`) need
     engine-vs-sim parity; a per-side flag or self-attack rule is easy to get wrong in one side.
   - Card data / description changes must pass `tools/check_consistency.bat` (prefab vs Notion vs
     server catalog; use `-cached` when Notion quota is spent), including the Notion row update and
     catalog refresh.
   - Logic tests cannot verify card-face layout or animation. Card description length ceiling for
     the 4.0 pool is 30 visible characters (tags stripped); add/keep prefab assertions for it and
     verify layout in Play/Editor when the user requests Play verification.

## False-Green Audit Checklist (for a fresh session)

- [ ] Search tests for direct internal-state writes (`ValueTrackerManager.*Ref.value = ...`,
      `attackGrowth = ...` where the path under test is the trigger) - replace with the real event.
- [ ] Search tests for manually assigned fields that production prefabs leave null
      (`CreateEffect<T>` + field assignment mirroring old wiring); check the real prefab data
      (prefab YAML / `CardPrefabSmokeTests`) against the test's setup.
- [ ] For every new or changed serialized field, confirm `HeadlessCombatRig`,
      `HeadlessCombatTestFixture` and `GameScene.unity` all wire it (or explicitly assert null is
      intentional).
- [ ] Confirm prefab-driven tests exercise real listeners: `HeadlessCardBridge.BridgeCard` must
      flip persistent call states and map real `GameEvent` assets (Edit Mode does not run
      `Awake/OnEnable` or `RuntimeOnly` UnityEvent calls).
- [ ] Check that each bug fix has a test that fails on the pre-fix code, and that assertions check
      observable outcomes, both sides, and the off/unarmed branch.
- [ ] Confirm the test run used the new assembly: `isCompiling == false`, DLL mtime > source mtime,
      result `total > 0`, expected test names present, open scenes saved before the run.
- [ ] Run `tools/check_consistency.bat -cached` after card-desc/data edits; refresh Notion/catalog
      when available.
- [ ] Check whether any test only asserts no-exception / recorder count for a path whose real
      prefab wiring is null or whose effect silently returns early.

## Reference Points

- Headless fixture: `Assets/Scripts/Editor/Tests/HeadlessCombatTestFixture.cs`
- Headless rig (non-test twin): `Assets/Scripts/Editor/Headless/HeadlessCombatRig.cs`
- Prefab-to-headless bridge: `Assets/Scripts/Editor/Headless/HeadlessCardBridge.cs`
- Pool-wide prefab wiring smoke: `Assets/Scripts/Editor/Tests/CardPrefabSmokeTests.cs`
- Consistency tool: `docs/ConsistencyTool.md`
- Sim parity backlog: `plans/plan-sim4-engine-parity-backlog-2026-12-08.md`
