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
   - Before every `run_tests` call, save open scenes (`EditorSceneManager.SaveOpenScenes()`,
     pre-approved) so the dirty-scene modal cannot block the main thread. Use
     `init_timeout` ~180000 for full-suite runs; use `clear_stuck: true` if a job is orphaned.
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
