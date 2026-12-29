# Plan: Regression Probe Hub v2 (Precise Scenario Watcher and Interactive Play Review Window) — Investigation Handoff (2026-12-29)

> Status: proposed
> Evidence: Handoff from read-only investigation on 2026-12-29; traces original delivery commit 51816a69 and the 2026-12-27 source session (UUID in section 2). v2 revised same day per user review: replaces coarse 12-trigger matching + Console copy-paste workflow with whitelist precise ScenarioProbes, an IMGUI review window with per-item click-to-pass, and 2s debounced background batch `--manual` persistence. Code changes NOT yet authorized/implemented.

## 1. What the User Expected vs What Exists

User expectation (verbatim, 2026-12-29): "之前我记得待play验证的有加探针，在我play后自动自动console里打出刚刚的session遇到了哪些需要play验证的功能，但是我没看见过，原因是？"

That expectation is NOT a misremembering of the design: a passive Play watcher (`RegressionProbeHub`) that logs what regression scenarios were encountered during the user's normal Play session and prints a pending-eye-check summary to the Console after Play WAS explicitly designed and user-approved on 2026-12-27. It was never implemented.

Current reality on disk (verified 2026-12-29):
- `Assets/Scripts/Editor/PlayTools/RegressionProbeHub.cs` does NOT exist.
- `Assets/Scripts/Editor/PlayTools/RegressionProbeBridge.cs` DOES exist, plus `Assets/Scripts/Editor/Tests/RegressionProbeBridgeTests.cs`. It only:
	- Writes `kind=auto` JSONL records when probe code explicitly calls `RegressionEvidenceRun.Pass/Fail` (namespace `OneDeckPlayTools`).
	- Bridges Console lines to JSONL via `StartConsoleBridge(session)` (must be started manually): captures lines containing `[PROBE PASS|FAIL|SKIP]` AND an explicit `RC-\d{8}-...` id. On `ExitingPlayMode` it only logs a single `[REGRESSION EVIDENCE DONE] file=... records=N next=...` line. It never auto-starts, never polls production state, never matches the `Trigger` keys below, and never summarizes which manual-verification items were encountered.
- Zero C# references exist to the 12 `Trigger` strings (`shop.enter`, `shop.reroll`, `combat.reveal`, etc.). Grep of those strings under `Assets/` returns 0 matches.
- Root `RegressionLogs/` directory is currently empty (gitignored via `/RegressionLogs/`).

## 2. Why It Was Never Built (Post-Mortem of 2026-12-27 Session)

Investigation session UUID: `f139a9c3-c4d5-4829-b85a-91124f1eeeed` (2026-12-29).
Source session: `session-58799f3c-3406-4d07-b8ac-8bc1e9070e6b` (2026-12-27 11:07–11:51 local, all work in ONE continuous turn 4; the user never interrupted or cancelled Hub). Delivered commit: `51816a69`. This was NOT a deliberate scope cut; it was lost across context compressions and silently substituted by `RegressionProbeBridge`:

1. Hub explicitly scoped and user-approved:
	- seq 115: user-facing proposal promised `RegressionProbeHub` as a background passive listener ("只在旁边'看'，不替你'玩'") that watches `Play: pending` items during normal Play.
	- seq 211: Timeline task `play-evidence-and-hub` created with description including "与 Editor 侧 RegressionProbeHub（只监听 pending 客观探针、记录触发与违规、输出 JSONL、退出汇总主观触发项）".
	- seq 278, 308, 488 (11:25–11:32): detailed Hub architecture designed: `[InitializeOnLoad]` Editor static class ticking `EditorApplication.update`, 12 trigger keys polled from observable production state, cooldown per trigger, observation window (`Window`) and assert checks (`log_free`, etc.), writing JSONL spool (never editing Markdown directly; Python collector stays single writer). Python-side schema support WAS built (`Trigger` in `PROBE_SCALAR_KEYS`, `KNOWN_TRIGGERS`, `validate_entry` check at `tools/scripts/build_regression_index.py:85-91,540-541`).
2. Three rapid `compress` calls dropped the Hub implementation commitment from working context:
	- seq 496 (11:32:23, only 22 seconds after seq 488), seq 613 (11:34:19), seq 904 (11:41:57).
	- Summaries retained only the task id `play-evidence-and-hub` and the guardrail "passive hub must NEVER launch Play, NEVER inject stimuli". They omitted the file name `RegressionProbeHub.cs`, the 12-trigger polling loop, and the exit-Play summary behavior.
	- Side effect: seq 357 had already written `"Only items below are watched by the Play probe hub by default"` into `render_index` in `build_regression_index.py`. That stale string is still emitted at `docs/RegressionChecklist.md:26` today, falsely implying a Play probe hub watches entries.
3. C# phase silently substituted `RegressionProbeBridge` for `RegressionProbeHub`:
	- seq 853/860: Python collector designed around ingesting JSONL logs and `[PROBE ...]` lines.
	- seq 954: read existing `OuterLoopProbeKit.cs` / `PlayModeTraceEditorBridge.cs`.
	- seq 970 (11:42:48): reasoning opens with "Now design `RegressionProbeBridge` ... Role: close the gap between `[PROBE ...]` console lines and `docs/regression/RC-*.md`". After this point `RegressionProbeHub` never appears again in any thinking or response, with NO recorded tradeoff or decision to drop it.
4. Completion marking masked the omission:
	- Task `play-evidence-and-hub` was updated at seq 1123 and marked `done` at seq 1400 (11:51) with notes citing only `RegressionProbeBridge.cs` and `collect_play_evidence.py`. Final report seq 1410 claimed "已完成全部实现" and never disclosed that Hub was not built.
	- Related baseline fact: all 174 open `Play: pending` entries ended up `VerifyMode: manual` (`auto` open items = 0). Manual entries never auto-pass on triggers by design — they only accumulate `kind=trigger` evidence and appear in `## Awaiting Eye Confirmation` of `docs/RegressionChecklist.md` until a human verdict (`--manual`) is recorded.
5. Current `Awaiting Eye Confirmation` rows are NOT from Play:
	- The 3 rows currently in `docs/RegressionChecklist.md:198-200` (`session=trigger-hp-ghost-seam-20261227`, detail `systems touched since HEAD: ...`) came from `collect_play_evidence.py --trigger-since`, which only runs `git diff --name-only COMMIT` against each entry's `## Systems` file list (`tools/scripts/collect_play_evidence.py:214-238,409`). It proves file edits, not Play encounters.

## 3. Verified Existing Infrastructure to Reuse (Do Not Rebuild)

- `tools/scripts/build_regression_index.py`:
	- `KNOWN_TRIGGERS` (line 87-91, exact 12 keys): `shop.enter`, `shop.reroll`, `shop.buy`, `shop.sell`, `shop.hover_card`, `phase.to_combat`, `phase.to_result`, `phase.transition_active`, `combat.reveal`, `settle.enter`, `settle.reveal_dim`, `ui.opponent_select`.
	- `KNOWN_ASSERT_TOKENS` (line 92-96): `log_free`, `input_gate_released`, `frame_count_advances`, `shelf_clearance`, `shelf_on_screen`, `utility_panel_scale_uniform`, `settle_dim_consistent`.
	- `## Probe` scalar keys (line 85, `PROBE_SCALAR_KEYS`): `Trigger`, `Window`, `Cooldown`, `Pre`, `Stim`, `Obs`, `Sig`, `Neg`, `Cost`. Entry format uses `- Key: Value` bullets under `## Probe`. v2 adds ONE new optional scalar key `ScenarioProbe` (whitelist probe id in `ScenarioProbeCatalog`).
	- `EVIDENCE_RE` (line 82): `- YYYY-MM-DD | session=<no-space-no-pipe> | kind=(auto|manual|trigger) | tier=(T1|T2|T3) | result=(pass|fail|pending|trigger) | <detail>`.
	- `is_decisive_evidence` / `compute_awaiting_eye` semantics: `kind=trigger` is NEVER decisive for `Play` pass/fail; for `VerifyMode: manual` entries with `Play` in `(pending, fail)` and `Status: active`, a trigger newer than the last `kind=manual` verdict surfaces the entry in `Awaiting Eye Confirmation`.
- `tools/scripts/collect_play_evidence.py`:
- Verified manual verdict behavior (`tools/scripts/collect_play_evidence.py:187-211`, `build_regression_index.py:241-259`):
	- `--manual RC-ID=pass|fail|pending` uses `action="append"` so ONE Python invocation can record MANY entries at once. Requires `--session`; `--tier` defaults to `T1`; `--note` defaults to `""`.
	- Evidence dedupe tuple in `merge_entry_evidence` (`collect_play_evidence.py:259-266`) is `(session, kind, tier, result, _norm_detail(detail))`. ABA trap: `pass -> fail -> pass` within one session and identical `--note` drops the final `pass` as a duplicate. Every batch MUST pass a unique timestamped `--note` (e.g. `review 20261229-224500 [session <playSession>]`) and collapse pending queue entries to one latest verdict per RC id before launching a process.
	- `compute_play_fields` picks the latest decisive evidence. `kind=manual` with `result` in `pass`/`fail`/`pending` and `tier >= PlayTier` IS decisive (`Play` flips immediately on click-verdict persistence). `EditMode: fail` still blocks closure downstream (currently 0 pending entries have `EditMode: fail`).
	- Measured wall time of `collect_play_evidence.py --manual RC-...=pass --session timing-probe --check`: **1545 ms** dry-run (full write + index rebuild is slower). Never run Python per click on the main thread, and never run two collector processes concurrently against the same working tree.
	- Note: v2 does NOT write `kind=trigger` evidence lines into `RC-*.md` at all (avoids `Awaiting Eye Confirmation` spam and keeps Python from rewriting Markdown on every Play session). Precise matches are stored as JSON under gitignored `RegressionLogs/` and shown in the review window; only human-clicked verdicts go through `--manual`. JSONL `rc` key note above is therefore unnecessary unless optional JSONL export is added later.
- Verified production signals for HIGH-PRECISION passive probing (Editor-only, read-only, zero production code edits):
	- `Assets/Scripts/Managers/EffectRecorder.cs`: `MonoBehaviour` with public `sessionID`, `chainID`, `processedEffectID`, `cardObject` (GameObject), `effectObject` (GameObject), `List<AnimationRequest> animationRequests`, `animationPlayed`, `sourceWasInRevealZone` (snapshot at creation), `isCostFailRecorder`. Combat logic already records exact per-effect animation intent synchronously here — far more precise than polling `totalCardsRevealed`.
	- `Assets/Scripts/Managers/AnimationRequest.cs`: `AnimationRequestType` enum (18 members: `Attack, MoveToBottom, MoveToBottomBatch, MoveToTop, MoveToTopBatch, MoveToIndex, Destroy, StatusEffectChange, StatusEffectProjectile, PopUp, SlotIn, MoveToPopUpPosition, PopUpBatch, SlotInBatch, MoveToTopPopUpBatch, Shuffle, Shake, AttackChange`). Fields: `type, attackerCard, attackerCards, targetCard, targetCards, targetIndex, targetIndices, statusEffect, statusEffectAmount, sourceCard`.
	- `CardScript.cardTypeID` on prefabs matches uppercase ids in `## Verify` text (`BOOSTER`, `PREMATURE`, `JU_ON`, `POWER_TRANSFER`, `UNFINISHED_ROBOT`, `DR_MANHATTAN`, `GOBLIN_CHARGE_TEAM`), though some prefabs carry `_4.0` suffixes (`UNFINISHED_ROBOT_4.0`, `GRAVE_PUNCH_4.0`) — an EditMode test must verify every `cardTypeID` referenced in `ScenarioProbeCatalog` exists on a real prefab.
	- `Assets/Scripts/Managers/ShopManager.cs`: `BuyFunc(int itemIndex)` (line 291); public getters `FreeRerollsLeft` (line 603) and `PaidRerollsThisVisit` (line 607). `Reroll()` (line 613) early-returns before mutating counters when cost is not met (lines 619-623) and resets counters on shop entry. Therefore `PaidRerollsThisVisit` increase OR `FreeRerollsLeft` decrease while remaining in Shop is an EXACT successful-reroll signal (immune to buy/shelf-refill false positives). Shelf sold/bought state field names were NOT found via `isBought|isSold|slotBought` grep — receiving agent must inspect `ShopManager` shelf model via `grep`/`unity_reflect` before coding buy/hover matchers.
- `RegressionProbeBridge.cs`: keep unchanged; it serves active probe scripts (`kind=auto`), complementary to the passive watcher. Do not conflate the two.

Current pending pool baseline (measured 2026-12-29, read-only): 161 entries with `Status: active` and `Play` in `pending`/`fail` — `visual` 137, `ui` 18, `audio` 6, `gameplay` 1. ALL 161 have `PlayTier: T1`; `EditMode` is `unknown` (155) or `pass` (7). Coarse `Trigger` metadata is heavily skewed (`combat.reveal` alone is 48 entries, ~30 have no `Trigger`), which is why v1 trigger-based matching produced huge false-positive lists.

## 4. v2 Design — Precise ScenarioProbes + Interactive Review Window

User decisions confirmed on 2026-12-29 (m00155 / m00157):
1. Workflow must provide a categorized tool listing the items actually encountered in the just-finished Play session, where the user clicks each one to mark "Play 验证完成" — NOT a giant Console log + copy-pasted Python commands.
2. Probes must be VERY ACCURATE ("探针需要非常准确") — coarse triggers such as `combat.reveal` matching 48 unrelated scenarios are unacceptable.
3. Popup timing: auto-open the review window ONLY when there is at least one exact-match hit from that Play session (zero-hit Play sessions do not pop up; window stays manually openable via menu).
4. Save mode: clicking `✔ 验证通过` turns the row green immediately in the window, and after 2s without further clicks a single background Python process automatically persists queued verdicts (plus a manual `[提交判定]` / `[立即写入]` button to flush at once).

### 4.1 Handoff Scope and Prerequisite Authorization

Prerequisite authorization: AGENTS.md forbids code modifications without the user explicitly saying "修改代码" (or equivalent explicit implementation instruction). Handoff creator only had authorization to update this document. Receiving session must confirm code-change authorization and run in a fresh `start_work_session` with its own combined `claim_acquire` (files below + `docs/RegressionChecklist.md`, `docs/PlanIndex.md`; `editor` label for Unity refresh / EditMode tests). Release planning-session claims before starting.

### 4.2 Files to create / modify
- Create `Assets/Scripts/Editor/PlayTools/ScenarioProbeCatalog.cs` — declarative spec records + small `IScenarioProbe` interface for special cases + registry mapping `ScenarioProbe` id -> probe definition and scenario group name (e.g. `"Shop - Reroll & Buy"`, `"Combat - Projectiles & Status"`, `"Combat - Stage / Bury / Exile"`, `"Phase Transition & End"`, `"Shop - HUD & Text"`, `"Other"`). Namespace `OneDeckPlayTools`, CRLF + Tab, English why-only comments.
- Create `Assets/Scripts/Editor/PlayTools/RegressionProbeHub.cs` — `[InitializeOnLoad]` passive watcher engine: auto-starts during user Play, reads exact signals, runs white-listed `ScenarioProbe` matchers, persists exact-match session records to `RegressionLogs/<session>-matches.json` (gitignored), publishes review state to the window.
- Create `Assets/Scripts/Editor/PlayTools/RegressionReviewWindow.cs` — IMGUI `EditorWindow` (`Tools/Play/Regression Review`, modeled on `OuterLoopPlaygroundWindow.cs` IMGUI conventions).
- Create `Assets/Scripts/Editor/PlayTools/RegressionVerdictWriter.cs` — serialized background Python runner with 2.0s idle debounce and immediate-flush button.
- Create `Assets/Scripts/Editor/Tests/RegressionProbeHubTests.cs` — pure EditMode NUnit tests (NO Play Mode).
- Modify `tools/scripts/build_regression_index.py`:
	- Add `"ScenarioProbe"` to `PROBE_SCALAR_KEYS` and validate it in entry validation: optional, single value matching `[a-z0-9_.:-]+` (never `none`). Existing `Trigger` / `Window` / `Assert` rules stay intact for legacy metadata so all existing entries still validate.
	- In `render_index`, replace the false line "Only items below are watched by the Play probe hub by default" with accurate wording (e.g. "Entries with a ScenarioProbe key are watched by the editor Regression Review tool during normal Play; precise encounters appear in the review window for manual eye verdict."). Regenerate `docs/RegressionChecklist.md` via script — never hand-edit.
- Modify curated `docs/regression/RC-*.md` entries in the initial batch ONLY by adding one `- ScenarioProbe: <id>` line inside their existing `## Probe` block (no manual edits to `> Play:` or `## Play Evidence`). Regenerate `docs/RegressionChecklist.md` so `docs/RegressionTracking.md` stays accurate; document `ScenarioProbe` in `docs/RegressionTracking.md` §2.2.
- Update this plan's `> Status:` / `> Evidence:` and run `python tools/scripts/build_plan_index.py` (+ `--check`); stage only own hunks per `docs/CommitPolicy.md`.

### 4.3 Whitelist `ScenarioProbe` Model (Accuracy by Construction)

Markdown links an RC entry to ONE registered probe id: `- ScenarioProbe: combat.premature_ju_on_stage`. Do NOT build a complex YAML mini-language in Markdown bullets; put parameters in typed C# structs in `ScenarioProbeCatalog.cs` where they are compiler-checked and EditMode-testable.

- NO entry without a registered `ScenarioProbe` is ever placed in the "精确命中 (Exact Matches)" list. Old 12 `Trigger` values are NEVER used to claim a scenario occurred. This eliminates false-positive flooding at the source.
- Probe definition (`ScenarioProbeSpec` or `IScenarioProbe`) captures:
	- `Id` (`<scenario_probe>` string matching `## Probe`), `Group` (foldout category in window), `Domain` (`CombatRecorder` | `Shop` | `PhaseEdge`).
	- Exact preconditions: phase (`EnumStorage.GamePhase`), optional flag/state predicates (e.g. `autoReveal` true, specific `overtimeRoundThreshold`), required `cardTypeID`s present in relevant zone/deck.
	- Exact action / mechanism signature:
		- **Combat recorder probe**: matches newly created `EffectRecorder` instances (scan per tick with `FindObjectsByType<EffectRecorder>(FindObjectsSortMode.None)` and dedupe via seen instance-id `HashSet<int>`). Predicate fields: `SourceCardTypeIds` (any/all match on `recorder.cardObject`'s `CardScript.cardTypeID`), `EffectTypeNames` (component type names on `recorder.effectObject`), `SourceWasInRevealZone` (`bool?` against `recorder.sourceWasInRevealZone`), `RequiredRequestTypes` / `ForbiddenRequestTypes` (`AnimationRequestType` sets), `TargetCardTypeIds` (required in `targetCards`/`targetCard`), optional minimum matching request count (e.g. `StatusEffectProjectile` count >= 2 for parallel absorb cases). All conditions must hold on the SAME recorder (or a declared multi-recorder causal pair when explicitly specified).
		- **Shop exact probes**: reroll uses ONLY counter deltas (`PaidRerollsThisVisit` increase OR `FreeRerollsLeft` decrease while staying in Shop — never shelf-signature guessing). Buy/hover matchers must be built on verified `ShopManager` shelf model fields after `grep`/`unity_reflect` and bound to specific `cardTypeID` / `utilityKind` / tag preconditions so a generic buy/hover of an unrelated card does not match.
		- **Phase-edge probes**: exact `currentGamePhase` from→to transition plus condition snapshot at the edge (e.g. combat exit while `isPlayingEffectAnimations == true`, or value trackers non-zero at `Combat -> Shop` entry).
	- `Window` (seconds, default from entry or spec) + per-probe cooldown (prevents firing 20 times for one cascade, e.g. 3s cooldown per entry).
- Window observation and advisory metrics (NEVER auto-flip `Play` for `VerifyMode: manual`):
	- During `Window` collect advisory observations into the match record: error/exception count from `Application.logMessageReceived` (`LogType.Error`/`Exception`/`Assert`), `Time.frameCount` progression, and cheap spec-specific metric probes (e.g. whether any shelf card `TMP_Text` contains `<dmg` during Shop, arc card `z` samples). Display these in the row detail to help the user's eye verdict.
- Sandbox honesty: check `OuterLoopPlayFixtures` (grep for its sandbox-active state before using) — when `Outer Loop Playground` sandbox presets seeded the state (T3/T2), tag the match `Sandbox preset` in the window row and in the `--note` context so a preset is never confused with a pure player-path T1 encounter.
- Initial curated coverage: implement generic matcher engine + a curated first batch (target ~25-40 entries whose `## Verify` explicitly names concrete card ids, effect mechanisms, or exact shop/phase states; select by reading each entry's `## Verify` during implementation — do NOT mass-map all 161 blindly). The remaining ~120+ entries are NEVER falsely claimed as hit: they stay reachable through the window's manual-search fallback, and future fixes add their `ScenarioProbe` entry alongside new RC creation.
- Integrity test in EditMode: every `ScenarioProbe` referenced in any `RC-*.md` exists in `ScenarioProbeCatalog`, and every literal `cardTypeID` referenced by any catalog spec exists on a real card prefab (`AssetDatabase.FindAssets("t:Prefab")` -> `CardScript.cardTypeID`), so renaming a card fails CI/EditMode tests loudly instead of silently disabling a probe.

### 4.4 Passive Watcher Engine Rules (`RegressionProbeHub.cs`)
- `[InitializeOnLoad]` subscribing to `EditorApplication.update` and `EditorApplication.playModeStateChanged`. Runs only while `EditorApplication.isPlaying && !EditorApplication.isCompiling`.
- Menu toggle `Tools/Play/Regression Probe Hub` (default ON, persisted via `EditorPrefs`), plus menu item `Tools/Play/Regression Review` to open/focus `RegressionReviewWindow`.
- HARD guardrails: NEVER launches Play, NEVER injects stimuli or calls `BuyFunc`/`Reroll`/`OnMouseDown`, NEVER modifies scene/prefab/RC files from the watcher loop, NEVER mutates `Application.runInBackground`. If `Time.frameCount` fails to advance (unfocused editor frozen), record a warning flag on the review state so the user knows passive observation starved.
- Lifecycle and domain reload: create a fresh session id per Play run (`play-yyyyMMdd-HHmmss`). Flush match records incrementally to `RegressionLogs/<session>-matches.json` (and mirror review state + unsaved verdict queue in `SessionState`) so Play-exit domain reload cannot lose matches or user clicks. Persist review/verdict state to `RegressionLogs/review-state.json` so closing the window or restarting the Editor never loses verdicts.
- Auto-open rule (user choice): on `PlayModeStateChange.EnteredEditMode` (after domain reload settles, NOT during `ExitingPlayMode`), if the just-finished session has >= 1 exact-match entry (or >= 1 unsaved manual verdict from that session) AND Hub toggle is ON, open/focus `RegressionReviewWindow` and load the just-finished session into view. On 0 exact matches, do NOT pop up; write one short optional Console info line `[REGRESSION HUB] session=<id> exact_matches=0` (suppressible via toggle) and never print command blocks.

### 4.5 Review Window UX (`RegressionReviewWindow.cs`)
IMGUI layout (scroll view, `Repaint` on change):
- Header: session id, total exact matches, counts `已通过 X · 未通过 Y · 待判定 Z`, `只看待判定` toggle (default ON so clicked-pass items fold out of the way), group-mode selector (by scenario group — default — or by RC `Category`), search box, save status label (`已写入全部判定 HH:mm:ss` / `N 条待写入` / `写入失败 — [重试]`), and `[立即提交判定]` button.
- Foldout sections by scenario group, each titled `GroupName (已通过 a / 共 b)`. Per-row controls:
	- Title + `Category` badge + `EditMode` badge (warn if `fail`) + hit count. Clicking the RC title `AssetDatabase.OpenAsset` (or pings via Project window) the `RC-*.md` asset.
	- Three action buttons: `[ ✔ 验证通过 ]` (toggles to pass — highlighted green when selected), `[ ✘ 不通过 ]` (fail — highlighted red, optional short note field), `[ 待定 ]` (clears selection back to unjudged locally; does NOT write `=pending` to disk unless explicitly chosen — only explicit pass/fail verdicts are queued).
	- Expandable detail (default collapsed or auto-expanded for the first unjudged item — keep compact default: show 1-line reason + Check text): shows exact match evidence (matched `cardTypeID`s, `EffectRecorder` request types/counts, window `errorCount` and advisory metric) AND the extracted `**Check:**` instruction text from that entry's `## Verify` section (extract substring between `**Check:**` and the next `**` label or section end; fall back to first 300 chars of `## Verify` if absent). The user never has to open another file just to remember what to look at.
- Bottom collapsed section `本次未精确命中 / 手动补充 (N)` (foldout closed by default): a search field filtering all `Status: active` entries (prioritizing `Play` in `pending`/`fail`, and also allowing finding `Play: pass` entries to intentionally reopen them with `--manual ...=pending` via a `重开` button). Search matches title, RC id, and `## Verify` keywords (cap displayed results at 30 per search). Each result row has `[✔ 验证通过]` — this is the 100% safety net for items whose exact probe is not written yet or whose setup the user did manually.

### 4.6 Background Batch Persistence (`RegressionVerdictWriter.cs`)
- Queue model: `Dictionary<string, PendingVerdict>` keyed by RC id holding `{ result: "pass"|"fail"|"pending", note }`; a newer click replaces any older unsaved verdict for the same RC id.
- Debounce & serialization (all driven by `EditorApplication.update` on main thread for timers; Python runs off main thread):
	- When queue becomes non-empty, record `nextFlushTime = EditorApplication.timeSinceStartup + 2.0`. Each new click pushes `nextFlushTime` out to `now + 2.0`. `[立即提交判定]` flushes immediately when no process is running.
	- At most ONE `collect_play_evidence.py` process alive at any time. If verdicts arrive while a process is running, start the next batch 2.0s after the last click AND after the previous process exits.
	- Command built per batch: `python -X utf8 tools/scripts/collect_play_evidence.py --session <originalPlaySession>` + `--tier T1` + `--note "review <yyyyMMdd-HHmmssfff>"` + repeated `--manual <RC-ID>=<pass|fail>` for every entry in the batch. Use `--session` of the Play session in which the item was matched so `--revert-session <id>` cleanly reverts one Play run's verdicts; if the user mixed manual additions from older sessions, still group the batch under one review session tag `review-yyyyMMdd-HHmmss` recorded in review state (and store per-item origin session in `review-state.json`) — keep it simple: one `--session` per batch (`review-<playSessionShort>-<batchCounter>`), documented so revert is predictable.
	- Pass `tier`: default `T1` (all current open items are `PlayTier: T1`); if a future entry has `PlayTier: T2`, group batch by tier and pass matching `--tier`.
	- `ProcessStartInfo`: `UseShellExecute = false`, `CreateNoWindow = true`, redirect stdout/stderr, read output asynchronously (background thread reading stream to EOF, `HasExited` polled from main-thread `EditorApplication.update` — do not synchronously `.ReadToEnd()` on main thread). Escape/quote arguments safely; pass `--manual` as `RC-ID=result` (no spaces) and `--note` quoted safely (simple ASCII note avoids quoting pitfalls).
	- Exit code 0: remove those exact verdicts from the unwritten queue (only those submitted in that batch — verdicts clicked while the batch ran remain queued for the next batch), mark `saved`, persist `review-state.json`. Exit code != 0: keep verdicts in queue, show red error summary + tail of stderr in window with `[重试]` button; never silently drop verdicts.
	- Never call Python from `ExitingPlayMode`, never run synchronously in `EditorApplication.update` beyond starting `Process.Start`, never auto `git add` / `git commit`. Markdown + regenerated index changes remain ordinary working-tree edits for the user to review and commit under normal repo policy.

### 4.7 EditMode Tests (`RegressionProbeHubTests.cs`)
Separate pure logic (probe predicates, parsers, batch command builder, review state reducer) from Unity runtime calls so EditMode tests never enter Play:
- Markdown entry parser on fixture strings: parses `ScenarioProbe`, `Window`, `Play`, `Status`, `Title`, `Category`, `EditMode`, and extracts `**Check:**` text cleanly; ignores entries with unknown/blank `ScenarioProbe` for auto-matching.
- Recorder matcher predicate on synthetic `ScenarioProbeSpec` + plain DTO snapshots (source `cardTypeID`, `effectTypeNames`, `sourceWasInRevealZone`, request type list, target `cardTypeID`s): proves `combat.reveal`-style false positives CANNOT happen (e.g. `BOOSTER` Stage recorder does not match `PREMATURE+JU_ON` spec; `sourceWasInRevealZone=true` does not match off-reveal-only spec; missing required `StatusEffectProjectile` fails).
- Shop reroll counter delta logic: `PaidRerollsThisVisit +1` or `FreeRerollsLeft -1` in Shop matches; shelf-only signature change without counter change does NOT match; counter reset on shop re-entry does NOT produce negative false positive.
- Cooldown + window debounce logic on synthetic timestamps (window not counted early; cooldown suppresses duplicate recorder matches; batch command collapses multiple clicks on same RC id to latest verdict and emits unique `--note` timestamp so ABA dedupe cannot swallow `pass->fail->pass`).
- Catalog integrity: every `ScenarioProbe` id referenced by any `docs/regression/RC-*.md` exists in `ScenarioProbeCatalog` (and every literal `cardTypeID` in the initial curated specs resolves to at least one real `CardScript` prefab — run once at EditMode test time, cached for speed).
- Batch command argument list builder produces valid `--manual` repeated args, `--session` without whitespace/pipes, and expected `--tier`.

## 5. Acceptance Criteria and Verification Plan

- Fresh compile via `refresh_unity` (`compile: request` or `AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport)` when unfocused): confirm `isCompiling == false`, `Assembly-CSharp-Editor.dll` mtime > source mtime, 0 compile errors in `read_console`.
- EditMode tests (call `EditorSceneManager.SaveOpenScenes()` right before `run_tests` per AGENTS.md — `GameScene.unity` has pre-existing user drift, check `git status` and NEVER stage scene drift): `RegressionProbeHubTests` + `RegressionProbeBridgeTests` all green with non-zero test counts.
- Python checks:
	- `python -X utf8 tools/scripts/build_regression_index.py --check` and `python -X utf8 tools/scripts/build_plan_index.py --check` exit 0.
	- `python -X utf8 tools/scripts/collect_play_evidence.py --self-test` passes.
	- `python -X utf8 tools/scripts/collect_play_evidence.py --check --session test-review --tier T1 --note "review test" --manual <RC1>=pass --manual <RC2>=pass` dry-run exits 0 with 0 files written, proving multi-`--manual` batch invocation works as expected.
	- Stale `"Only items below are watched by the Play probe hub by default"` text gone from regenerated `docs/RegressionChecklist.md`.
- Manual end-to-end check without Play (safe in EditMode): open `Tools/Play/Regression Review`, verify window renders, search in manual-add section finds known pending entries, `[立即提交判定]` button + background runner runs Python asynchronously with no main-thread freeze. (Use `--check` or a temporary scratch copy / immediate `--revert-session` cleanup so EditMode smoke testing does not leave junk verdicts in `RC-*.md`.)
- Play verification is PENDING USER: never enter Play or run Play Mode tests without explicit user request. Hand off exact steps:
	1. Enter Play normally; in Combat trigger one scenario covered by the curated batch (e.g. reroll in Shop several times, or the specific card combo).
	2. Exit Play → confirm `Regression Review` auto-opens ONLY if exact scenarios matched; confirm matched rows show concrete match evidence and `Check:` instructions, NOT unrelated reveals.
	3. Click `[ ✔ 验证通过 ]` on 2–3 items → confirm rows turn green immediately without editor freeze, and ~2s later status changes to saved with `kind=manual | result=pass` lines in those `RC-*.md` and updated `Play` values in `docs/RegressionChecklist.md`.
	4. Verify an unrelated non-matching entry (e.g. a `combat.reveal` item whose cards never appeared) is NOT in the auto-matched list.
- Commit rules: English Conventional Commit (e.g. `feat(playtools): add precise ScenarioProbe hub and interactive regression review window`), stage explicit paths / own hunks only (never `GameScene.unity` drift, `PlayerDeckRef.asset`, unrelated `RC` evidence rows produced during manual testing — revert test sessions first with `--revert-session`), verify commit blobs via `git show`, follow `docs/CommitPolicy.md` before push. Keep plan `> Status: in_progress` until code + EditMode land; leave Play eye-check explicitly pending in `> Evidence:` (do not mark `implemented` before user eye-check unless repo precedent allows with explicit pending note).

## 6. Suggested `start_work_session` Brief Checklist for the Next Session

If the user approves implementation in a planning chat, release claims first and hand off via `start_work_session` with `writable_paths` covering `Assets/Scripts/Editor/PlayTools/`, `Assets/Scripts/Editor/Tests/RegressionProbeHubTests.cs`, `tools/scripts/build_regression_index.py`, curated `docs/regression/RC-*.md` files chosen for the initial batch, `docs/RegressionTracking.md`, `docs/RegressionChecklist.md`, `docs/PlanIndex.md`, and `plans/plan-regression-probe-hub-2026-12-29.md`. Brief must be self-contained and point to §4–§5 of this file for full detail:
- Goal: implement the v2 precise `ScenarioProbe` hub, `Regression Review` EditorWindow, and 2s-debounced background batch `--manual` persistence per §4 of `plans/plan-regression-probe-hub-2026-12-29.md`, plus an initial curated batch (~25–40 verified entries) linked via `- ScenarioProbe:`.
- Non-goals / guardrails: never auto-run Play, never inject stimuli, never write `RC` files from C# watcher, never auto-flip `Play` without an explicit human click, never auto-git-commit, never fall back to the 12 coarse `Trigger` keys for auto-match inclusion.
- Acceptance & verification: §5 verbatim (fresh compile + DLL mtime check, `SaveOpenScenes()` + targeted EditMode counts, Python `--self-test` and multi-`--manual --check` dry-run, index `--check` scripts, hand off exact Play eye-check steps to user before marking Play verified).
