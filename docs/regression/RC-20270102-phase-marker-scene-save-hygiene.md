# RC-20270102-phase-marker-scene-save-hygiene — Phase transition marker offsets never bake into GameScene or linger on teardown

> Status: active
> Title: Phase transition marker offsets never bake into GameScene or linger on teardown
> Plan: plan-phase-transition-world-camera-2026-09-21.md
> Category: visual
> EditMode: pass
> Play: pending
> PlayTier: T1
> VerifyMode: manual
> Fixed: 2027-01-02
> Legacy: none
> Tests: PhaseTransitionMarkerOffsetTests.EnsureCreated_RuntimeDriverObjectIsNotSavable, PhaseTransitionMarkerOffsetTests.ApplyWorldOffset_ToggleAndTeardown_RestoreExactBaseLocalPositions, PhaseTransitionMarkerOffsetTests.SceneSave_WhileOffsetApplied_WritesBasePositionsAndKeepsRuntimeShifted, PhaseTransitionMarkerOffsetTests.GameScene_WiresAllNinePhaseTransitionMarkers

## Scenario

`PhaseTransitionDriver` shifted the 9 combat world markers up by one/two page heights and restored them by relative `position.y` deltas gated on `CombatUXManager.me != null`, while the runtime-created driver GameObject had default `hideFlags`. If the scene was saved (in Edit Mode or Play Mode) while the offset was applied, Unity serialized shifted marker Y positions — and potentially the `PhaseTransitionDriver` GameObject itself — into `GameScene.unity`, compounding on every save (the root cause of the recurring marker-offset scene drift cleaned up on 2027-01-02). Teardown could also leave markers shifted when `CombatUXManager.me` became null before offset removal ran.

## Systems

`Assets/Scripts/Managers/PhaseTransitionDriver.cs`, `Assets/Scripts/UXPrototype/CombatUXManager.cs`, `Assets/Scripts/Managers/AttackAnimationManager.cs`, `Assets/Scenes/GameScene.unity`

## Verify

**Step:** Enter Play Mode with `PhaseTransitionConfigSO.enabled` on, run Shop -> Combat -> Result -> Shop transitions, and (if comfortable) save `GameScene.unity` during Combat with markers offset active. Exit Play Mode and check `git diff -- Assets/Scenes/GameScene.unity`.<br>**Check:** Shop/Combat cards and attack strike points align on their correct pages throughout all transitions; after exiting Play Mode and after any scene save, `GameScene.unity` has no marker `m_LocalPosition` changes and no embedded `PhaseTransitionDriver` GameObject.

## Probe

- Trigger: phase.to_combat
- Window: 3.0
- Assert: log_free

## Play Evidence

<!-- regression-baseline: play=pending last= -->
