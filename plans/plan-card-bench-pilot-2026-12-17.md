# Card Bench tool pilot

> Status: implemented
> Evidence: d454e47d (2026-12-20) plus 2026-12-19 review follow-up; 9/9 bench tests green

- Date: 2026-12-17
- 原状态: Pilot v0 implemented; offline compile, Unity refresh/compile, EditMode tests and Editor-window smoke are green. 2026-12-19 review follow-up applied and verified in Unity (9/9 EditMode tests; see §8).
- User decision: build a deliberately small tool first to test the feel; do not build a full-card verification platform, Godot port, shop loop or full-run flow yet.

## 1. Question the pilot answers

Can a Unity Editor tool let a designer, without entering Play Mode, complete this loop: inspect why a card triggers the way it does -> try it under the real rules in isolation -> see the state change after each step?

The pilot provides one standalone sandbox and does not touch production combat orchestration, shops or saves.

## 2. User flow

1. Open `Tools/Card Bench`; the left pane lists active prefabs under `Assets/Prefabs/Cards/4.0` (test folders such as `-1_Test` are excluded) and searches id/display name/description.
2. Selecting a card shows read-only prefab wiring: `GameEventListener` rows (event asset, listener node, persistent responses) and `CostNEffectContainer.effectEvent` rows (container -> method). This is declared prefab wiring, not a runtime trace.
3. Start a disposable sandbox with seed, main-card side, both starting HPs and optional support cards (one `cardTypeID` per line, optional `owner:`/`enemy:` prefix; bottom-to-top order, main card on top).
4. Use three production-equivalent primitives: `Reveal next` -> `Trigger revealed` -> `Place at bottom`. They delegate to `HeadlessCombatRig`'s existing `RevealTopCard` / `TriggerRevealedCard` / `PutRevealedCardToBottom`; no combat rule is copied.
5. The window also lists `GameEventStorage` events actually declared by the main prefab and offers `Fire`. The label says this is explicit dispatch and may bypass an in-game precondition. Routing is an explicit per-field table (`CardBenchSession.TryGetEventRoute`), not a name-prefix guess: `Self` uses `RaiseSpecific(main)`, `Global` uses `Raise`, and `MainCardSide` uses `RaiseOwner` / `RaiseOpponent` for the main card's side. Every `GameEventStorage` GameEvent field has a route; a field without one refuses to fire. The two attack events (`onAnyCardAttacked`, `onAnyFriendlyCardAttacked`) are `MainCardSide` because production raises them for the attacking card's side even though their names start with `onAny`.
6. Each action returns captured Unity logs (with stack traces and a dropped-log count past the 256-entry cap), an action error, and a before/after diff read from live objects: round, reveal counts, both HP/shield values and max HP, every card's zone/deck index/attack/segments/life and max life/statuses/tags, `ValueTrackerManager` IntSO counters and closed recorder count. After every action, cards spawned or summoned inside the rig's preview scene are discovered, bridged and refreshed like the initial instances, then included in the snapshot and in the window's live snapshot text.
7. A collapsible `Idle state counters` section edits `ValueTrackerManager` IntSO counters while idle. This is manual setup for cards such as `REANIMATOR` whose attack reads a revive counter; the UI labels it as manual setup rather than an in-game event.

## 3. Scope and non-goals

- New files only: `Assets/Scripts/Editor/CardBench/`, `Assets/Scripts/Editor/Tests/CardBenchToolTests.cs` and this plan. No production code changes.
- Editor-only window; card instantiation, event binding and attack resolution come from the current game code.
- Each sandbox owns a `HeadlessCombatRig`; closing the window, rebuilding or disposing unregisters the listeners it registered and destroys the rig.
- Results are snapshots, not a deterministic replay. `Fire` does not prove a cause and does not replay a full turn. Tool output is not a full combat simulation or a card-release certificate.
- Pilot does not call `GatherDecks` or automatic round shuffling. The seed is written to `TestManager.overrideCombatSeed` for later use; current manual primitives do not consume RNG.
- Support cards are wired in the catalog and creation path. Cards spawned or summoned by production effects are discovered in the rig's preview scene after each action and re-bridged (see §8); their behaviour is not exhaustively covered by tests. `CardBenchOptions` is copied at launch, so editing the caller's object cannot retarget a live sandbox.
- EditMode tests were explicitly authorized verification. Play Mode was not used and was not needed.

## 4. Code map

| File | Responsibility |
|---|---|
| `Assets/Scripts/Editor/CardBench/CardBenchCatalog.cs` | Scan active 4.0 prefabs; extract card metadata and declared listener/effectEvent wiring |
| `Assets/Scripts/Editor/CardBench/CardBenchSnapshot.cs` | State DTOs, `ToText()`, field-level diff, logs/action result |
| `Assets/Scripts/Editor/CardBench/CardBenchSession.cs` | `CardBenchOptions`, disposable rig lifetime, production primitives, explicit event dispatch, log capture, counter setter |
| `Assets/Scripts/Editor/CardBench/CardBenchWindow.cs` | `Tools/Card Bench` window: catalog, inspection, setup, actions, report |
| `Assets/Scripts/Editor/Tests/CardBenchToolTests.cs` | Pilot EditMode tests plus 2026-12-19 review regression tests |

## 5. Pilot cases

| Case | Proof |
|---|---|
| Catalog | Active prefabs are scanned; `-1_Test` is excluded; QUAD_STRIKER printed values and listener/effect wiring are exposed |
| QUAD_STRIKER | 1 ATK x 4 segments: Reveal does not deal damage; Trigger changes enemy HP 30 -> 26, closes recorders and blocks a second Trigger on the same reveal |
| REANIMATOR (owner) | Printed attack is 0 but AttackResolverSource reads owner revives this round; after the manual counter is set to 2 the snapshot shows ATK 2 and Trigger changes enemy HP 30 -> 28 |
| REANIMATOR (enemy) | The same prefab on the enemy side reads the enemy counter: 5 ATK reduces owner HP 30 -> 25 while enemy HP stays 30 |
| DEATHBED_PORTER | Reveal attack and burial response each deal 2: 30 -> 28 -> 26; events route to the real `OnMeRevealed` / `OnMeBuried` listeners |

## 6. Validation record (2026-12-17 +08:00)

Completed:
- New source files are UTF-8, CRLF, tab-indented; the plan is UTF-8 CRLF; trailing whitespace check is clean. Directory and file `.meta` files exist for the new assets.
- Offline Roslyn compile against the then-current `Library/ScriptAssemblies/Assembly-CSharp-Editor.dll`, `Assembly-CSharp.dll` and Unity/NUnit assemblies: 0 warnings, 0 errors. Static prefab facts confirmed: QUAD_STRIKER printedAttack 1 + extraAttackTimes 3; REANIMATOR printedAttack 0 + AttackResolverSource source 7 + OnMeRevealed; DEATHBED_PORTER printedAttack 2 + OnMeRevealed + OnMeBuried.
- Earlier parallel-session claims over `Assets/Scripts/Editor/PlayTools/`, `Assets/Scripts/Editor/Tests/` and Unity Editor access blocked live validation. Both observed conflicts were reported to the user and cleared before any Unity call. The claim was recreated for Card Bench-only paths with editor access.
- After the registry was clear: `refresh_unity` (`mode=force`, `scope=all`, `compile=request`) completed. `EditorApplication.isCompiling=False`, editor was active, and `Assembly-CSharp-Editor.dll` mtime `2026-12-17T13:40:06.8776684Z` was newer than the latest new source mtime `2026-12-17T13:15:59.6699738Z`. `CardBenchSession`, `CardBenchWindow` and `CardBenchToolTests` resolved from the refreshed editor assembly. Open scenes were saved before `run_tests`.
- EditMode `CardBenchToolTests`: total 5, passed 5, failed 0, skipped 0, state Passed, duration 0.0915767 s. All five test names above ran; the Unity error console was empty before and after.
- Window smoke (through the real EditorWindow, same entry point as `Tools/Card Bench`): title `Card Bench`; catalog 114 active cards; search `reanimator` matched 1. Selected `QUAD_STRIKER` with support `DEATHBED_PORTER`, started a fresh sandbox.
	- `Reveal next`: no error; counters/reveal count changed; enemy HP stayed 30 before Trigger.
	- `Trigger revealed`: no error; `Enemy HP: 30 -> 26`, `Closed effect recorders: 0 -> 5`.
	- `Place at bottom`: no error; zero cards left in the Revealed zone.
	- After placing, explicit `Fire` of `onMeRevealed`: no error; `Enemy HP: 26 -> 22` and `Closed effect recorders: 5 -> 10`. This is the documented bypass: the card was no longer revealed, but the explicit dispatch still reached its listener.
	- `Rescan` kept 114 cards. Setting `ownerRevivedCountThisRoundRef` to 3 was read back as 3. `Dispose` made a later counter set throw `ObjectDisposedException`, and the window closed. Unity error and warning console reads after the smoke were empty.
- The live Editor screenshot showed the rendered left/right panes and action report; a first direct `Fire`/counter path was not exercised separately from the `RaiseEvent`/`SetIntCounter` API calls above.

Not claimed:
- No Play Mode test; no full-round/shop/save flow; no proof for newly spawned cards; no claim that `Fire` reflects an in-game cause or that the seed currently makes a run deterministic.

## 7. Decision after the pilot

- Whether to add a causal event-to-effect trace tree (declared prefab row -> actual listener order -> Effect/retarget -> state delta). That needs a pure observation recorder rather than more UI controls.
- Whether to extend to multi-card or full-turn exploration after checking whether the single-card feedback is useful.
- Keep all work in the Unity Editor; Godot is unrelated and is not being migrated.

## 8. Review follow-up (2026-12-19)

Static review found three correctness gaps, two usability problems and several smaller issues; the user authorized code changes in the same session. Changed files: `Assets/Scripts/Editor/CardBench/CardBenchSession.cs`, `CardBenchSnapshot.cs`, `CardBenchCatalog.cs`, `CardBenchWindow.cs`, `Assets/Scripts/Editor/Tests/CardBenchToolTests.cs` and this plan. No production code changed.

- Event routing: replaced the prefix heuristic with an explicit route enum (`CardBenchEventRoute`: `Self`, `Global`, `MainCardSide`) and a table covering all 40 `GameEventStorage` GameEvent fields. Production raises `onAnyCardAttacked` and `onAnyFriendlyCardAttacked` through `RaiseOwner`/`RaiseOpponent` from the attacker's side, so the old `onAny*` prefix rule wrongly treated them as global. The window now shows each declared field's route, and an unknown field throws instead of guessing.
- State coverage: `CardBenchSnapshot` now carries `OwnerHpMax`/`EnemyHpMax` and the diff compares them as well as each card's `LifeMax`. Added card lines also print statuses/tags. Previously a max-only change produced `Observed state: no change`.
- Spawned/summoned cards: after each action the session walks the rig's preview scene, bridges every newly found `CardScript` (`HeadlessCombatRig.BridgeCard`), refreshes its `AttackResolverSource`s and adds it to the snapshot. `Dispose` unregisters the bridged listeners too. The session also checks a cheap `IsAlive` before enabling actions so another headless rig tearing down the shared singletons is reported instead of throwing from the window.
- Window state: unapplied counter edits are tracked (`_counterDraftDirty`); actions are disabled until they are applied or discarded, and Apply no longer wipes the last action report. A warning explains when the selected catalog card differs from the active sandbox, and Actions repeats the target card. Step 1 error handling now catches exceptions and reports them.
- Performance: cached the visible-card filter and snapshot text, replaced per-snapshot/per-listener reflection scans with static field maps, and cached the searchable text on `CardBenchCardInfo`. `CardBenchCatalog` now refreshes on `EditorApplication.projectChanged` in the window.
- Smaller items: `CardBenchOptions` is copied in the session constructor; the seed field says it is reserved because current manual primitives do not consume RNG; log entries keep stack traces and a dropped-log count; unknown route cases report clearly.
- Regression tests added to `CardBenchToolTests`: route coverage for all GameEventStorage fields, a two-side RELIC_HIVE `onAnyFriendlyCardAttacked` case that spawns exactly one owner RIFT, a max-HP/max-life diff case, and an options-copy isolation case. The pilot tests are unchanged.
- Verification: `dotnet build` of the offline Roslyn project in `%TEMP%\cardbench_compile` against the current Unity assemblies compiled the five edited files with 0 errors. The only warnings were `CS0436` (the referenced `Library/ScriptAssemblies/Assembly-CSharp-Editor.dll` still contains the previous CardBench types until Unity recompiles, so the compiler reports the source type winning).
- Live Unity validation (2026-12-19 +08:00): `refresh_unity` (`mode=force`, `scope=all`, `compile=request`, `wait_for_ready=true`) reported `compile_started=true`; the editor state then showed `is_compiling=false`, `is_domain_reload_pending=false`, `ready_for_tools=true`. `Library/ScriptAssemblies/Assembly-CSharp-Editor.dll` mtime `2026-12-19 10:06:39` is newer than the latest edited source (`CardBenchWindow.cs` `10:04:38`); the Unity error console was empty after compile. Open scenes were saved before `run_tests` (`GameScene.unity` had been dirty); the window was not re-smoked because the editor was unfocused. EditMode `CardBenchToolTests`: total 9, passed 9, failed 0, skipped 0, state Passed, duration 0.3866325 s. All nine expected names ran, including the four new route, cross-side attack-event, max-life/max-HP diff and options-copy tests; the Unity error console was empty after the run. No Play Mode was run.
