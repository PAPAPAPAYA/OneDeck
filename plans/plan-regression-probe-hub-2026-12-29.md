# Plan: Regression Probe Hub (Passive Play Watcher and Exit Summary) — Investigation Handoff (2026-12-29)

> Status: proposed
> Evidence: Handoff from read-only investigation on 2026-12-29; traces original delivery commit 51816a69 and the 2026-12-27 source session (UUID in section 2); code changes NOT yet authorized/implemented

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
	- `## Probe` scalar keys (line 85): `Trigger`, `Window`, `Cooldown`, plus ProbeSpec text fields `Pre`, `Stim`, `Obs`, `Sig`, `Neg`, `Cost`. Entry format uses `- Key: Value` bullets under `## Probe`.
	- `EVIDENCE_RE` (line 82): `- YYYY-MM-DD | session=<no-space-no-pipe> | kind=(auto|manual|trigger) | tier=(T1|T2|T3) | result=(pass|fail|pending|trigger) | <detail>`.
	- `is_decisive_evidence` / `compute_awaiting_eye` semantics: `kind=trigger` is NEVER decisive for `Play` pass/fail; for `VerifyMode: manual` entries with `Play` in `(pending, fail)` and `Status: active`, a trigger newer than the last `kind=manual` verdict surfaces the entry in `Awaiting Eye Confirmation`.
- `tools/scripts/collect_play_evidence.py`:
	- `--log <path>` (repeatable; default also scans `RegressionLogs/*.jsonl` unless `--no-default-logs`), `--session <id>`, `--manual RC-ID=pass|fail|pending` (requires `--session`, optional `--tier`, `--note`), `--revert-session <id>` (removes all evidence lines of that session and recomputes state), `--check` (read-only dry-run), `--self-test` (unit tests on temp fixtures).
	- JSONL record fields accepted by collector: `rc` (or `rcId` — receiving agent MUST read `jsonl_pairs` parsing code around line 300 of `collect_play_evidence.py` to confirm exact accepted JSON keys before writing C# serializer), `session`, `kind` (`"trigger"` with `result` `"trigger"`), `tier` (`T1`/`T2`), `detail`, `date` (`YYYY-MM-DD`). Validate with `collect_play_evidence.py --check --log <file>` on a sample JSONL written by the C# test before relying on it.
- `RegressionProbeBridge.cs`: keep unchanged unless needed; it serves active probe scripts (`kind=auto`), which is complementary to the passive Hub (`kind=trigger`). Do not conflate the two.

## 4. Handoff Scope — Build `RegressionProbeHub`

Prerequisite authorization: AGENTS.md forbids code modifications without the user explicitly saying "修改代码" (or equivalent explicit implementation instruction). Handoff creator only had authorization to write this document. Receiving session must confirm/obtain code-change authorization and create a fresh `start_work_session` (or execute with user's approval) with its own combined `claim_acquire` (files: `Assets/Scripts/Editor/PlayTools/RegressionProbeHub.cs`, `Assets/Scripts/Editor/Tests/RegressionProbeHubTests.cs`, `tools/scripts/build_regression_index.py`, `docs/RegressionChecklist.md`, `docs/PlanIndex.md`, plus `plans/plan-regression-probe-hub-2026-12-29.md`; `editor` label for Unity refresh/EditMode tests).

### Files to create / modify
- Create `Assets/Scripts/Editor/PlayTools/RegressionProbeHub.cs` (Editor assembly `Assembly-CSharp-Editor`, namespace `OneDeckPlayTools`, CRLF + Tab indentation, English why-only comments).
- Create `Assets/Scripts/Editor/Tests/RegressionProbeHubTests.cs` (pure EditMode NUnit tests, no Play Mode required).
- Modify `tools/scripts/build_regression_index.py` line ~26 (`render_index`): remove the false claim "Only items below are watched by the Play probe hub by default" (or replace with accurate wording describing that Hub records `kind=trigger` context only and manual verdicts come from `--manual`), run `python tools/scripts/build_regression_index.py` to regenerate `docs/RegressionChecklist.md` (never hand-edit it).
- Update this plan's `> Status:` / `> Evidence:` and run `python tools/scripts/build_plan_index.py` (+ `--check`); stage only own index hunks per `docs/CommitPolicy.md` §3.

### Required behavior of `RegressionProbeHub`
1. Passive auto-start in user Play sessions, never launches Play:
	- `[InitializeOnLoad]` static class subscribing to `EditorApplication.update` and `EditorApplication.playModeStateChanged`. Active only when `EditorApplication.isPlaying` (and `!EditorApplication.isCompiling`).
	- Menu toggle `Tools/Play/Regression Probe Hub` (default ON, persisted in `SessionState` or `EditorPrefs`) so the user can turn it off.
	- HARD guardrails (AGENTS.md + user rulings): NEVER enter Play Mode itself, NEVER inject stimuli (no simulated clicks, no auto buy/reroll, no `BuyFunc`/`Reroll` calls), NEVER modify `docs/regression/RC-*.md` or call Python synchronously on the Play loop. `Application.runInBackground` must NOT be mutated passively (note in summary if `frameCount` did not advance due to unfocused editor freeze).
2. Load watch list at Play start:
	- Read active entries from `docs/regression/RC-*.md` (`File.ReadAllLines` in C# is fine — read-only). Watch entries with `Status: active`, `Play` in `pending`/`fail`, and a `## Probe` `- Trigger: <key>` line where `<key>` is in the 12 known trigger keys (and `<key> != none`).
	- Keep per-entry `Window` (default 1.0s) and `Cooldown` (default 5.0s). Parse simple `> Key: Value` header fields (`Status`, `Play`, `PlayTier`, `VerifyMode`, `Title`) and `## Probe` bullets; do NOT invent a fragile full Markdown parser.
3. Poll the 12 `KNOWN_TRIGGERS` from observable production state:
	- `shop.enter`: transition into `Shop` from non-`Shop` (or initial entry into Shop — define and document exact rule, and distinguish from `phase.to_shop` which is `Combat`/`Result` → `Shop` if you choose to make `shop.enter` narrower, but stay consistent with `KNOWN_TRIGGERS` validation).
	- `shop.reroll`: shelf `cardTypeID` signature changes while staying in Shop (evaluate asserts after `ShopInputGate.Blocked` clears).
	- `shop.buy` / `shop.sell`: player deck count (plus utility passive count for buy) increases / decreases while in Shop.
	- `shop.hover_card`: a shelf card view transitions to enlarged/hovered.
	- `phase.to_combat` / `phase.to_result`: `PhaseManager` current phase transitions into Combat / Result.
	- `phase.transition_active`: `PhaseTransitionDriver.IsTransitioning` false→true.
	- `combat.reveal`: `CombatManager.Me.totalCardsRevealed` increases during Combat.
	- `settle.enter` / `settle.reveal_dim`: `ShopSettleMode` active / reveal-dim visible false→true.
	- `ui.opponent_select`: `OpponentSelectPage.Instance != null && Instance.gameObject.activeInHierarchy` false→true.
	- Evidence-First rule (AGENTS.md): every symbol listed above was researched on 2026-12-27 (`PhaseManager` phase ref, `ShopInputGate.Blocked`, `PhaseTransitionDriver.IsTransitioning`, `CombatManager.totalCardsRevealed`, `ShopSettleMode` flags, `OpponentSelectPage.Instance`, `ShopCardView` enlarged state, `CardPhysObjScript` `cardTypeID` / `TargetPosition`) but MUST be re-verified by receiving agent with `grep` / `unity_reflect` before use. Drop or adjust a specific trigger detection if its backing API has changed — never guess field names.
4. Record trigger hits to JSONL spool + track session summary:
	- Session id per Play run, e.g. `hub-yyyyMMdd-HHmmss` (sanitize to `[^\s|]+`). Persist session id + per-entry hit counts/details in `SessionState` (or static state surviving domain reload if `Disable Domain Reload` is on) so the exit summary and JSONL agree.
	- On each trigger hit (outside cooldown), append ONE JSONL line to `RegressionLogs/<session>.jsonl` (UTF-8 no BOM, `File.AppendAllText`, minimal hand-rolled JSON string escaper — zero external NuGet dependency): `kind="trigger"`, `result="trigger"`, `tier` from entry `PlayTier` (or `T1`), `detail` containing trigger key and context (e.g. trigger name + phase). Also collect `Application.logMessageReceived` error count during `Window` for advisory `log_free` info in `detail` (never `kind=auto` pass on manual items).
5. THE CORE USER-FACING DELIVERABLE — Console summary on Play exit:
	- Hook `EditorApplication.playModeStateChanged` for `PlayModeStateChange.ExitingPlayMode` (fires before domain teardown, so in-memory hit list is still valid — still flush JSONL incrementally on each hit so a domain reload cannot lose evidence).
	- Print one consolidated `Debug.Log` block starting with `[REGRESSION HUB]` listing for THIS Play session:
		- How many watched entries were triggered (and how many `Play: pending` items exist in total).
		- Per triggered entry: `RC-ID` | short `Title` | `Trigger` key | hit count | whether already in `Awaiting Eye Confirmation` / manual verdict pending.
		- Explicit note for entries with 0 hits: whether user never entered those contexts (e.g. never rerolled / never entered settle) vs Hub disabled.
		- Copy-pasteable commands:
			- Ingest context evidence + rebuild checklist: `python -X utf8 tools/scripts/collect_play_evidence.py --log "RegressionLogs/<session>.jsonl"`
			- Record human eye verdict: `python -X utf8 tools/scripts/collect_play_evidence.py --manual RC-ID=pass --session "<session>"` (and `=fail`)
	- If 0 entries triggered, still log one short `[REGRESSION HUB] session=<id> triggered 0 items (watched N)` line so the user can tell the Hub actually ran (this directly solves "没看见过 / 不知道有没有在跑").
6. Keep Markdown writes out of C#:
	- Do NOT auto-run Python ingest from `ExitingPlayMode` (spawning processes on Play exit is slow, can race Editor shutdown, and `collect_play_evidence.py` rewrites `docs/regression/` + plan headers — surprising side effects). JSONL spool + printed command is the clean default. An explicit Editor menu item `Tools/Play/Ingest Last Play Evidence` MAY run `collect_play_evidence.py --log ...` on user click.

### EditMode tests (`RegressionProbeHubTests.cs`)
Pure functions separated from Unity runtime calls so EditMode can test them without entering Play:
- Entry watch-list parser on in-memory fixture strings (filters `obsolete`/`Play: pass`/`Trigger: none`/unknown trigger, parses `Window`/`Cooldown`).
- Edge-trigger detector state machine (given synthetic snapshots over ticks, detects `shop.enter`, `shop.reroll` only when phase stays Shop and shelf signature changes, `shop.buy` vs `shop.sell` deck count delta, cooldown suppression).
- JSONL record serialization produces valid JSON matching `collect_play_evidence.py` expected keys and escapes quotes/newlines/backslashes.
- Exit summary formatter includes triggered RC ids, counts, and verdict command with session id; handles 0-hit case explicitly.

## 5. Acceptance Criteria and Verification Plan

- Fresh compile via `refresh_unity` (`compile: request` or `AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport)` when unfocused): confirm `isCompiling == false`, `Assembly-CSharp-Editor.dll` mtime > source mtime, 0 errors in `read_console`.
- EditMode tests (call `EditorSceneManager.SaveOpenScenes()` right before `run_tests` per AGENTS.md — note `GameScene.unity` currently has user pre-existing modifications, so check `git status` and never stage scene drift): `RegressionProbeHubTests` + `RegressionProbeBridgeTests` all green; reject 0-test fake passes.
- Python checks: `python -X utf8 tools/scripts/collect_play_evidence.py --self-test` passes; `python -X utf8 tools/scripts/collect_play_evidence.py --check --log <hub-test-jsonl>` accepts Hub-emitted JSONL with `kind=trigger` and changes nothing; `build_regression_index.py --check` and `build_plan_index.py --check` exit 0; stale "watched by the Play probe hub" line removed from `docs/RegressionChecklist.md`.
- Play verification is PENDING USER: per AGENTS.md never run Play Mode tests or enter Play yourself unless the user explicitly requests it. Hand off to user with exact steps: toggle `Tools/Play/Regression Probe Hub` on, enter Play normally, trigger e.g. reroll/combat reveal, exit Play, confirm `[REGRESSION HUB]` summary block appears in Console with non-zero matched items (or explicit 0-hit line).
- Commit rules: English Conventional Commit (`feat(playtools): add passive RegressionProbeHub with exit summary`), stage explicit paths / own hunks only (never `GameScene.unity` drift, `PlayerDeckRef.asset`, `docs/RegressionChecklist.md` foreign rows), verify commit blobs via `git show`, push `main` only if behind==0 or clean per `docs/CommitPolicy.md` §7. Leave plan `> Status: implemented` only after code + EditMode land (Play eye-check can be noted as pending in `> Evidence:` per existing precedent).

## 6. Suggested `start_work_session` Brief Checklist for the Next Session

If the user approves implementation in a planning chat, hand off via `start_work_session` with `writable_paths` covering only the files listed in §4 plus `docs/RegressionChecklist.md` and `docs/PlanIndex.md`, release any held claims first, and paste into `brief` (self-contained — the new session sees no chat):
- Goal: implement `RegressionProbeHub` per §4 of `plans/plan-regression-probe-hub-2026-12-29.md` so normal user Play sessions are passively watched and exiting Play always prints the `[REGRESSION HUB]` Console summary of which pending-verification RC items were encountered.
- Scope / non-goals: exact file list in §4; never auto-run Play, never inject stimuli, never edit `docs/regression/*.md` from C#, never auto-flip manual `Play` status.
- Acceptance & verification: §5 verbatim (fresh compile + DLL mtime, SaveOpenScenes + targeted EditMode counts, Python `--self-test` and `--check` on Hub JSONL, explicit Play eye-check handoff to user before claiming Play verified).
