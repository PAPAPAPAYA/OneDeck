# Token Efficiency Analysis and Optimization Record

Record of the 30-day usage audit, optimization decisions, shipped changes, measured post-deployment results, workflow rulings, and known open items for OneDeck DSH sessions.

- Baseline audit window: 2026-11-28 to 2026-12-28.
- Optimization implementation window: 2026-12-28 to 2027-01-01.
- Post-deployment measurement window: 2026-12-30 09:20 to 2026-12-31 20:00 (local, Asia/Hong_Kong; 34 hours after commit `7c184d58`).
- Canonical locations of runtime rules: `AGENTS.md` (always injected) and `docs/TokenEfficiencyOptimization.md` (this file, full background and rationale).
- Note on `AGENTS.md` size rule: hard limit 32,768 bytes with **≥ 4 KB (4,096 bytes) headroom** (i.e. keep file size ≤ 28,672 bytes). Earlier notes quoting a ≥ 1 KB headroom are superseded.

## 1. 30-Day Baseline Diagnosis (2026-11-28 to 2026-12-28)

### Data sources and scope
Read-only scan of local `~/.dsh/sessions` (JSONL / `session.v4.jsonl.zstd`), `cost-meter/ledger.json`, billion-context (`bili`) request ledger, and `dsh-context` snapshots. Only 12 days in the window had local usage records (12-15 to 12-22, 12-25 to 12-28). Excluding the audit session itself, 129 sessions generated spend.

### Headline metrics and cost structure
- Volume: ~24.64B prompt tokens processed, ~19,100 LLM calls, ~29,444 tool calls, ~20.3M output tokens.
- Cash vs subscription:
	- `deepseek-account:deepseek-flash`: ¥130.91 cash (41.7M uncached in, 1,783.6M cache read, 11.96M out, 14,205 calls).
	- `kimi-coding:k3.2-flash` (subscription): ¥0 cash, ¥128.66 list-equivalent **in only 3 days (12-26 to 12-28)**; 5-hour rolling quota once hit 77%.
	- `zai-coding-cn:glm-5.3-flash`: ¥6.08 cash.
	- Total: **¥137.16 cash**, **¥265.75 list-equivalent**.
- Cache hit ≠ free: fitting DeepSeek daily bills (±2% error) gave **~32.5% of cash spent on cache reads (~¥41.7)**, **31.5% on uncached input (~¥40.4)**, **36% on output including reasoning (~¥46.1)**.
- Concentration (marathon sessions):
	- Cache hit rate was already healthy at **97.5%** (96.8% in the billion-context ledger).
	- Average context carried per model call was **~130K tokens** while median user input was **49 tokens**.
	- **17 marathon sessions (13% of sessions)** each ran **≥ 300 LLM calls** (max **1,268**) and accounted for **50.2% of LLM calls and 51.1% of total tokens**. The costliest 5 sessions alone consumed ~25% of list-equivalent spend (e.g. one review session: 754 calls, 168K mean context, ¥25.13). Peak concurrency was **10 overlapping sessions**.
- Core diagnosis: waste was **not** cache invalidation; it was **large context base × long autonomous step runs × snowballing tool outputs**.

### The five biggest token-wasting operations

1. **Tool output snowball and repeated file reads (largest source).**
	- Median context composition in snapshots: `tool` results **106K tokens** (mean 191K, max 1.246M); assistant history 63K (reasoning median 42K, tool args median 19K); tool schemas ~42K tokens; system prompt + injections ~20K.
	- `read` was called **9,129 times**, returning **55.36M characters (~15M tokens)**. **~65% (35.88M characters)** were redundant re-reads of the same file in the same session; **11.98M characters** had identical `(path, offset)`.
	- Path spelling mixing amplified re-reads: `ShopSettleMode.cs` was read **541 times** (3.35M chars; 408 relative-path reads vs 132 absolute-path reads, treated as new content). `PhaseManager.cs` 272, `one_deck_damage_sim.py` 246, `CombatManager.cs` 232.
	- `pwsh` acted as a substitute for `read`/`grep`/`glob` **5,580 times** (`Get-ChildItem`/`ls` 2,168; `Get-Content`/`cat` 1,879; `Select-String` 1,533; plus `git status/log/diff` 1,436), dumping untruncated shell output into context.

2. **Test, refresh, and polling loops.**
	- `mcp__unity__run_tests`: 184 calls, **67 (36.4%) were exact-argument re-runs within the same session**.
	- `mcp__unity__refresh_unity`: 156 calls, **84 (53.8%) were exact repeats** (refreshing after individual edits instead of once per batch).
	- `mcp__unity__execute_code`: 856 calls, 62 identical C# re-runs.
	- Polling clusters: `read_console` 229 (one burst of 11 calls inside 5 minutes), `get_test_job` 196, `job_output` 9 calls in 5 minutes.
	- Parameter simulation via micro-adjustment: `one_deck_damage_sim.py` run 262 times; **2,222 Python invocations** in total (2.67M chars of command text). A parameter-grid sweep script emitting a ≤50-row summary table replaces dozens of LLM round trips.

3. **Fixed per-request tool-schema and prompt tax.**
	- Tool definitions averaged ~152K chars (**~41.7K tokens**) per session/request; Unity MCP alone was ~22.3K tokens (53%, ~38 tools including heavy rarely used ones like `manage_physics` 9K chars, `manage_graphics` 7.4K).
	- After the user trimmed Unity tools mid-window, 42 Unity tools still took ~85 KB of 166 KB total schema. (Check 2027-01-01: still **43 Unity tools = 96.3 KB of 175.1 KB total tool schema chars, ~55%**.)
	- Notion schemas were loaded in 99 of 130 sessions with **zero Notion calls**; `see_now` (7.5K chars) and `cua_run_code` (4.7K chars) were always loaded.
	- `AGENTS.md` was **31,503 bytes** (only 1,265B under the 32,768B cap), injecting ~8–10K tokens per session (128 injections); time-context injected 451 times, project-memory auto-context 488 times.

4. **Verbose `compress` summaries plus post-compression amnesia.**
	- 813 `compress` calls in 30 days produced **7.38M characters** of `content` arguments (**mean 9,073 chars per call, max 58K**) — millions of billable output tokens spent just writing summaries.
	- Compression is cache-friendly, but folding *live* implementation details caused re-derivation: one 506-step run invoked `compress` **29 times** and `search_context` **14 times**, re-reading what it had just folded.

5. **Multi-session coordination rituals.**
	- Claim broker tools called **635 times** (`claim_list` 197, of which **115 were identical repeats**) even though the real claim conflict rate was only **3.6%**.
	- Timeline calls 118 + `todo_write` 147, plus ~1K chars of timeline procedure in the system prompt, adding ritual overhead to trivial tasks.

### Inefficient prompt patterns (real samples)
Out of 436 human prompts: **100 (23%) were ≤ 10 characters**, 54% ≤ 30 characters, median length 27 chars; `"修改代码"` appeared verbatim 16 times. The problem was **granting execution without scope, budget, or stop conditions**, not brevity itself:

| User prompt (verbatim) | Subsequent LLM steps | Tool calls | Output tokens | Cache-read tokens |
|---|---:|---:|---:|---:|
| `好，开工，修改代码` (9 chars) | 506 | 739 | 333K | 65.14M |
| `认可，开工` (5 chars) | 374 | 376 | 374K | 51.64M |
| `我开启了智能体团队协作，利用好，开工修改代码` | 304 | 373 | 250K | 40.52M |
| `看看是否已释放` (a status question — 7 chars) | 260 | 326 | 177K | 31.38M |
| `继续` (2 chars) | 211 | 257 | 174K | 33.40M |
| `修改代码` (4 chars, multiple occurrences) | 170–251 | 207–303 | 130–170K | 21–23M |

Why even well-designed plans blew up after `"开工"`:
- **Design doc vs construction ticket**: the plan described concepts but omitted exact target files, verified anchors, and forbidden re-searches. In the 506-step run, `read` (315) + `grep` (107) + `glob` (32) + `pwsh` (95) dwarfed `edit`/`apply_patch` (52) — a **10:1 search-to-edit ratio**.
- **Tooling detours**: in the 374-step run, the model wrote temporary `python patch_bridge.py` scripts to edit C#, then burned steps debugging CRLF assertion failures, `Select-String -Recurse` (not a valid PowerShell parameter), and `claim_acquire` `task` > 120 chars.
- **Scope drift on ambiguous prompts**:
	- `"看看是否已释放"` (asking whether a claim was released) was treated as permission to start coding: 20 `edit` + 11 `apply_patch` + 56 Python sims in one turn.
	- `"继续"` on a paused goal triggered a failing `update_goal(resume)` (models cannot resume a user-paused goal), after which the model ran 211 steps anyway.

## 2. Decisions Record — Implemented, Deferred, and Rejected

### Implemented (in Git)

| Item | What shipped | Commit(s) |
|---|---|---|
| Handoff rules + brief template + CRLF fix + AGENTS.md slimming (Batch 1) | `start_work_session` planning/execution separation rule; 5-part construction brief (`Goal` / `Scope` + `writable_paths` / `Constraints & Non-goals` / `Acceptance criteria` / `Verification & handoff`); release claims before spawning; AGENTS.md slimmed from 31,503B to ~28.1KB with ≥ 4KB headroom rule; `Status queries are read-only` rule; Token-saving tool habits (`edit`/`apply_patch` over shell edits, `grep`/`glob` over `Select-String -Recurse`, `grep` exit 1 = no match, claim task ≤ 120 chars, no mid-session model/effort switching). Document Format revised to incremental `edit`/`apply_patch` without whole-file EOL rewrites; `.editorconfig` + `.gitattributes` committed. | `e5d08b93` |
| Initial plugin outside repo (Batch 1) | First version of `start_work_session` at `C:\Users\damen\dsh-bundles\session-handoff` (package `local-dsh-session-handoff`) using `sessionController.create` → `resolveAgent` → `model.select` (with effort fallback) → `rename` → `prompt`. | Installed locally in `e5d08b93` step, migrated in `2f8a2b06` |
| Migrated `start_work_session` into repo + guards (Batch 2) | Repo bundle `tools/dsh-session-handoff` (`onedeck-dsh-session-handoff`, profile entryId `include:work-session-handoff`). Guards via `tools/pre-execute` deny: work sessions cannot delegate (no spawning further work sessions / subagent tools), optional `writable_paths` (`[]` = read-only, omitted = permissive; checks `write`/`edit`/`apply_patch`/`create_script` targets; cooperative for `pwsh`). Preflight expanded with `fs.script-cs-rewrite`, PowerShell search hygiene, and `run_tests` preconditions (`unity.save-scenes-before-tests`, `unity.refresh-before-tests`); `claim.invalid-task` and `claim.too-many-files` verified. Unit tests: preflight 21/21, handoff 9/9. | `2f8a2b06` |
| Upfront combined claim + default `writable_paths` | Work-session prompt rules require **one upfront combined `claim_acquire`** (`task` ≤ 120 chars, all Scope files + all needed Unity `editor` labels, `wait: {mode: "block", timeoutSeconds: 600}`) held until verification finishes, then one `claim_release` (no release/re-acquire churn). Tool description + brief template nudge passing Scope files as `writable_paths`. | `89461f87` |
| Brief Git precedence, Unity domain-reload retry, compress guard hardening | Work-session prompt rules: brief Git rules override AGENTS.md auto-commit (never commit when brief forbids or Play eye-check is pending); `unknown tool` on `mcp__unity__*` right after compile/refresh → retry the same tool next step, never switch to pwsh/HTTP/scripts. Preflight compress hardening: removed fake `summaryMaxChars` arg bypass (exposed `compress` schema only accepts `content`; bili `maxSummaryLength` is hard 20,000), added reversed-range check, already-folded refs check, stale result stub detection, and error text directing models to `acp_status` first. | `7c184d58` |
| Workflow rulings (feedback triage, parallel deps, planning claim discipline) | Added to `AGENTS.md` (see section 5 of this doc). | Commit accompanying this doc |
| `compress.summary-too-short` minimum-length rule + OPEN-1 regression tests + guard docs sync | Preflight now enforces bili `minSummaryLength=50` deterministically: a single-entry batch is rejected when its summary sits below 50 chars, a multi-entry batch only when all summaries combined stay below 50; `compressMinSummaryChars` config (default 50, `0` disables, invalid values fall back to 50); OPEN-1 reclassified as guard true positive with strict-block regression tests; `tools/dsh-preflight-guard` `DETAIL.md` / `README.md` aligned with the implementation. | `ac94757c` |

### Rejected — do not reintroduce (with reasons)
- **`dsh-auto-reasoning-effort`**: uses `agent/request` to inject `reasoningEffort`, which **throws an error and aborts the request** in DSH `0.4.0-rc.1` (`dsh-agent-loop` requires keeping `reasoningEffort` unchanged in `agent/request`; correct API is `agent.model.select()`).
- **`dsh-thinking-levels`**: switches effort dynamically per tool step → repeated prompt-cache invalidation; also declares an unmet peer dependency (`dsh-llm-openai-completions >=0.4.4`).
- **`dsh-effort-control`**: `private: true` (not on npm), permits `scope: "default"` to overwrite global default effort.
- **Mid-session model or `reasoningEffort` switching**: switching cache pools dropped measured next-request cache hit rate from 97.5% to **0%** (bili ledger category `effort switch`). Cost of one full uncached recompute (~¥0.2–0.4 at 200K context) exceeds the thinking tokens saved by lowering effort for a few steps.
- **`subagent_fork` for implementation**: inherits the entire planning chat history, defeating context isolation. Session `fork` is likewise not a substitute for clean handoff (inherits history, does not auto-start work).
- **Hard 40-step immediate abort mid-edit**: leaves non-compiling half-finished files in the tree and hurts quality. Preferred pattern (optional guidance, not a hard code rule): checkpoint convergence (stop new exploration after ~40 steps or 2 failed fix rounds on the same error, spend ≤10 extra steps to reach a clean compilable state, then report files changed, ≤30 lines of exact error text, hypothesis, next step).
- **Hard caps on file-read counts or blocking all extra verification searches**: hurts quality and conflicts with EvidenceFirst. Only redundant re-searches of anchors already given in the brief should be discouraged.
- **Whole-file CRLF/indent conversion before editing**: caused huge unrelated diffs and collisions; replaced by `.gitattributes`/`.editorconfig` and incremental edits.

### Kept unchanged (verified positive ROI)
- **`billion-context` stays enabled with default config**: across 119 sessions and 18,075 model requests, 1,958 folds recorded `grossSaved` ≈ **7.197B tokens** and `repayCost` only **14.16M tokens (0.20%)**, summary output 1.65M tokens, net saved ≈ **7.181B input tokens**. Its real value is letting long sessions fit the context window at <0.2% cache-recompute penalty. Rule of thumb: **fold consumed work, never live in-progress detail**.

### Optional / deferred (not implemented by user choice or low priority)
- **Startup-only `set_reasoning_effort` plugin (item 5.3)**: optional ~50-line wrapper around `agent.model.select` restricted to the first 1–2 steps (removing `scope: "default"`), default `high`, `low` only for mechanical read-only checks. Deemed low value once `start_work_session` fixes effort per fresh session.
- **Unity MCP tool-group pruning via `manage_tools` (item 7.1, P2)**: still a large untapped fixed-tax win — as of 2027-01-01 there are **43 `mcp__unity__*` tools totaling 96.3 KB of 175.1 KB tool schemas**. Keeping `core` (`execute_code`, `run_tests`, `get_test_job`, `refresh_unity`, `read_console`, `manage_editor`, `manage_asset`, `manage_gameobject`, `manage_scene`, `manage_components`, `manage_scriptable_object`, `manage_prefabs`) and deactivating unused groups (`probuilder`, `asset_gen`, `vfx`, `animation`, `ui`, `physics`/`graphics` when unused) can save ~10–14K schema tokens on every request. Models can re-activate groups on demand.
- **External recon subagents on `glm-5.3-flash`**: for read-only repo mapping, cardDesc/listener audits, and batch sim summaries, native `subagent` can use `provider: "zai-coding-cn", model: "glm-5.3-flash", reasoning_effort: "low"` (supports `low`/`high`/`max` in authorized routes), leaving main-session effort/cache untouched and respecting the no-same-model-subagent rule. `glm_executor` has no `reasoning_effort` parameter. Work sessions intentionally cannot delegate.
- **Batch parameter sweeps + prompt boundaries**: recommended user habit (script-side grid sweeps emitting ≤50-row tables; bounded go-ahead prompts naming target files, verification tests, and stop conditions; status checks phrased `"只调 <工具> 查一次状态并回复，不要修改任何文件"`).

### Preflight guard long-term maintenance rules
1. **Error text must contain a copy-pasteable correct-call example**, not just a prohibition, so the model self-corrects on the very next step.
2. **Only block mechanical deterministic errors** (invalid parameters, schema-verifiable mistakes, known hallucinated Unity APIs, invalid path existence). Do not hard-block behavioral preferences (read counts, soft file preferences); make those warnings or brief-documented choices.
3. **Log-driven evolution**: every 1–2 weeks, scan `session.v4.jsonl.zstd` `tool/result` errors, cluster patterns recurring **≥ 5 times in 14 days**, and add rules only with **≥ 2 positive (allowed) + ≥ 2 negative (blocked) unit tests**.
4. **Correct `compress` argument format**: `content` must be a **plain line-form string**, one block per range starting with `mNNNNN–mNNNNN topic` on its own line and summary bullets on following lines. Never JSON-encode `content` into an array of objects, never pass `summaryMaxChars` expecting it to lift the 20,000-char cap, and **never copy `[stale compress ...]` or `[Compressed — stale pair retired ...]` stubs** back into `compress` (bili rewrites already-folded historical `compress` arguments into those stubs via `hideConsumedCompressCalls`, poisoning few-shot context). Always call `acp_status` when unsure of current refs.

## 3. Multi-Machine Setup Notes

Code and rules are in Git; DSH profile registrations and raw session logs are **per machine**.
- **Travels via `git pull`**: `AGENTS.md`, `.gitattributes`, `.editorconfig`, `tools/dsh-session-handoff`, `tools/dsh-preflight-guard`, `tools/dsh-claim-broker`, this document.
- **Must be done once per clone on each computer**: register the repo bundle in that machine's desktop profile via `plugin_manager(action: "install_bundle", target: "link:<repo>/tools/dsh-session-handoff")` (remove legacy `local-dsh-session-handoff` first if present). If `AGENTS.md` mentions `start_work_session` but that profile never installed the bundle, the tool is missing.
- **Hot reload without desktop restart**: `plugin_manager` `set_plugin` `enabled: false` then `enabled: true` on the entryId:
	- `include:work-session-handoff`
	- `include:onedeck-preflight-guard`
	- Verify result `application: "applied"`.
- **Tool-list snapshot gotcha**: an existing chat session keeps its initial model-visible tool list. After installing/restarting to add `start_work_session`, **open a brand-new session (`+ 新会话`) to call it natively**; an older session can only emit `<invoke>` as plain text. Confirm registration by decoding the new session's `session.v4.jsonl.zstd` `request/header` event (`data.header.tools` contains `start_work_session`).
- **Local-only data (does not sync)**:
	- Project memory store `<repo>/.dsh-project-memory/` (gitignored; accessible via `query_memory` on that machine only).
	- Session logs `~/.dsh/sessions/` (raw original messages survive compaction on that machine).
	- `.agent_workspace/` (gitignored, e.g. `.agent_workspace/handoff-guardrail-survey.md`), and `%TEMP%\usage_audit_30d\` (temporary baseline scripts, not durable).

## 4. Post-Deployment Results (Measured from Session Logs)

### End-to-end handoff smoke test (2026-12-28)
- New planning session `session-23c46445-...` spawned work session `session-2c6d8862-...` with **1 native `start_work_session` call**, zero file writes, zero `claim_acquire` in the parent (~30 events total), and the child produced `.agent_workspace/handoff-guardrail-survey.md` with zero out-of-scope edits.
- **How to identify work sessions in logs**: `SessionHeader.origin` cannot be customized. Reliable marker is the first `user/message` with `source.kind === 'user'` whose text starts with `[Work session handoff — spawned by planning session ` (and optional `Handoff-Writable-Paths: [...]` on the next line).

### Big-task trial day (2026-12-29)
- **8 out of 8 handoffs succeeded** via native `start_work_session` from user-approved plans.

### 34-hour window after `7c184d58` (2026-12-30 09:20 to 2026-12-31 20:00)
- **Volume shifted off planning threads**: 9 work sessions handled **1,045 LLM steps and 1.177M output tokens**, delivering 12 commits on `main` (UI style guard pilot, self-pick passives + G5/G7 cards, settle reroll, settle tile scaling, card-back corner radius, etc.).
- **Scope & Git compliance**:
	- 8 of 9 work sessions received `writable_paths`; audited all `write`/`edit`/`apply_patch`/`create_script` calls: **0 out-of-scope writes**.
	- Briefs that forbade committing before Play eye-check had **0 unauthorized commits** (`41bd9b8f`, `cefd1027`, `e8b2139b`).
- **Claim behavior improved**:
	- 8 of 9 work sessions acquired their full combined scope on the **first** `claim_acquire` (5–12 files + 3–6 `editor` labels + 600s timeout) and released once at the end.
- **Transient Unity MCP `unknown tool` handled correctly**: work session `2a90fef7` hit 4 `unknown tool` errors and stayed inside `mcp__unity__*` retries / `execute_code` compile waits — **0 escapes to pwsh or hand-rolled HTTP**.
- **Compress bili-side failure rate dropped from ~8% (70/867) to 1.6% (2/124)**.
- **Preflight true positives caught real waste**:
	- `path.not-found` blocked **13 hallucinated paths** (e.g. guessing `Managers/ShopSelfPickService.cs` in `UXPrototype/`), saving wasted tool round trips.
	- `unity.save-scenes-before-tests` blocked 1 `run_tests` on unsaved scenes; model immediately ran `SaveOpenScenes()` and passed.
	- `fs.script-cs-rewrite` blocked 1 Python script rewriting `.cs` line endings.
- **Expected non-bugs observed**:
	- `[PLAY_LOCK_ACTIVE]` when `109f2288` tried to `manage_editor` stop a manually started/user Play session — intentional Play protection (related broker `isHumanPlay` self-detection bug was separately fixed in `ce345dd5`).

## 5. Workflow Rulings (Agreed 2026-12-30, Written into AGENTS.md 2027-01-01)

1. **Where to raise problems (feedback triage).**
	- Execution slip within the approved brief's scope (wrong binding, missed edge case in listed files, failed target test caused by this change): raise it **in the work session** so it reuses already-loaded context and finishes cleanly.
	- Design flaw, wrong technical approach, or new / cross-module feature scope: raise it **in the planning session** to produce a revised brief and spawn a **fresh `start_work_session`**. Never pile new cross-module features onto an old work session (context bloat and loss of original brief boundaries).
	- This is an explicit, deliberate refinement of the user's initial hypothesis ("always ask in the planning session").

2. **Parallel handoff dependency rule.**
	- Never run two work sessions in parallel when work session B depends on code being written by work session A, or when they mutate overlapping files / claim scopes.
	- Evidence: planning session `7cb73a62` spawned `2a90fef7` (Playground fixtures for the self-pick feature) while `dd2af45a` (implementing that self-pick feature) was still running uncommitted; `2a90fef7` spent steps searching for not-yet-written classes.
	- Only run work sessions concurrently when both their files and their code dependencies are disjoint, and start B after A lands on `main` otherwise.

3. **Planning session must not hold large claims or implement heavy scope inline.**
	- Evidence: planning session `47e1fdb0` (214 steps, 676 tool calls, 418K output tokens) started fixing Play-probe bugs inline, claimed 39–41 files + 3–4 editor labels, entered the broker park queue, and deadlocked for two 600s claim timeouts against work session `dd2af45a` which had claimed broad directories (`Managers`, `UXPrototype`, `Editor/Tests`). It only handed off cleanly after the user asked `"应该开新会话施工对吧"`.
	- Rules: planning chats never implement multi-file features inline and never hold claims / enter broker park queues to fix execution bugs (release claims and `start_work_session` instead). Prefer `claim_acquire` on exact `.cs` files over whole `Managers`/`UXPrototype` directories.

## 6. Known Open Issues and Next Actions

> Status as of 2027-01-01 (updated after re-audit against local bili 0.1.219 source): OPEN-1 is **closed as a guard true positive, not a bug** (strict block kept, regression tests added). OPEN-2 is **monitor-only / won't fix**. OPEN-3 items remain open, reworded accordingly.

### OPEN-1 — CLOSED (guard true positive, non-bug): `compress.no-valid-entries` correctly blocks same-line summaries
- **Original symptom (historical)**: preflight blocked 6 `compress` calls in work session `session-dd2af45a-...` during the 34h window with ruleId `compress.no-valid-entries`, all with the whole summary written on the same line as the ref header (`m00756–m00787 Topic: summary prose ...` with no newline before the summary body). The model rewrote and retried repeatedly, contributing to 40 `compress` calls and 312K output tokens in that one session.
- **Why this is a true positive (verified in local bili 0.1.219 source)**: bili's `parseLineEntry` reads a block's summary ONLY from the lines after the first newline; text remaining on the header line after the refs is topic only. A payload whose summary sits entirely on the refs line has no summary at all, and bili rejects it with `missing summary after the refs header line`. The earlier reading ("bili's error guide says the summary can be `on the same or the next line`") was wrong for line-form content: same-line text is the topic, never the summary.
- **Resolution**: keep the strict `compress.no-valid-entries` block unchanged; added regression tests in `tools/dsh-preflight-guard/tests/preflight.test.js` covering the same-line payload, the header-only payload, and the single-ref same-line payload (all still blocked) plus the next-line positive (still allowed). The old "Required fix" (seeding the block body with inline header text as summary) is **superseded and must NOT be reintroduced**.
- Related hardening shipped alongside: `compress.summary-too-short` now enforces bili's `minSummaryLength=50` semantics deterministically (single-entry summary < 50 chars rejected; multi-entry batches rejected only when all summaries combined stay below 50), configured via `compressMinSummaryChars` (default 50, `0` disables).

### OPEN-2 — MONITOR-ONLY / won't fix: tiny-span and net-shrink `compress` rejections
- In the 34h window only **2** bili-side compress rejections occurred:
	1. `Total compressible content too small (3891 chars across 1 range(s), min 5000)`.
	2. `Compression refused: no net shrink — ... committing it would grow the context by 650 token(s)`.
- **Won't fix rationale**: the guard receives only `toolName` / `args` / `sessionId` / `cwd` — it cannot see a source range's uncompressed character count (bili `minCompressRange=5000`) or the character/token net-shrink totals, so any preflight for these would be guesswork, violating the deterministic-errors-only mandate (section 2 maintenance rules).
- Re-evaluate only if either pattern recurs >= 5 times within 14 days.

### OPEN-3 — Things to keep evaluating
- Verify the three new workflow rules in `AGENTS.md` eliminate `47e1fdb0`-style inline implementation in planning chats and broad-directory claim contention.
- After `compress.summary-too-short` landed: re-check 2-week compress logs by CLASSIFYING `compress.*` guard blocks into true vs false positives instead of expecting the block count to trend to zero (remaining blocks may be true positives such as stale placeholders or too-short summaries), and track the bili-side compress failure rate alongside.
- Consider P2 Unity MCP `manage_tools` pruning (~55% of tool schema characters are still Unity tools) if fixed schema overhead is targeted next. (Superseded for new sessions by Unity MCP `on-demand` loading — see section 7 below.)

## 7. 2027-01-02 post-mortem rulings — short-held claims, parallel handoff guards, Unity MCP `on-demand`

These rulings refine sections 5 (`Upfront combined claim` commit `89461f87` is now superseded for new prompts — its commit history above is kept as a historical record) and the Unity tool-schema budget:

1. **Short-held file and Unity editor slot claims replace the upfront single combined lock.**
	- Upfront `claim_acquire` covering all Scope files plus every Unity `editor` label, held until verification and commits finish (`timeoutSeconds: 600`), pinned the global Unity Editor slot through file edits, shell commands, and model thinking — serializing parallel work sessions behind idle thinking time and causing `HOLDING_CLAIM` / `park` deadlocks.
	- New rule (enforced via `buildHandoffPrompt` in `tools/dsh-session-handoff/lib/handoff.js` and documented in `AGENTS.md` and `docs/ClaimBroker.md`): file claims are acquired only on the exact files being edited and released right after editing; Unity editor slot claims are acquired only immediately before a bounded Unity batch (`refresh_unity` compile, `run_tests` batch, Play probe, or Unity-mutating `execute_code`) with `wait: { mode: "block", timeoutSeconds: 120 }` and released via `claim_release` immediately afterwards. Never hold an editor claim during editing, reading, shell work, or thinking; never use `park` to wait for locks; never bypass claim conflicts or guard denials via `pwsh` / Python.

2. **`start_work_session` `writable_paths` overlap refusal and truncated-fragment rejection.**
	- Path-boundary-aware prefix overlap (`pathsOverlap` / `findWritableOverlaps` in `lib/handoff.js`): `Foo.cs` vs `Foo.cs.meta` are disjoint, while `docs` vs `docs/PlanIndex.md` and shared generated indexes (`docs/PlanIndex.md`, `docs/ToolIndex.md`, `docs/RegressionChecklist.md`) overlap.
	- Before `sessionController.create`, if a non-empty `writable_paths` is requested and `allow_writable_overlap` is not `true`, `start_work_session` checks `ctx.agents.list()` for other running handoff work sessions in the same `cwd`. Overlapping scopes (or peer `writablePaths === null` permissive scope) return `{ ok: false, overlap_with: [...], message }` without creating a session. `allow_writable_overlap: true` is allowed only with explicit user approval. Parallelize only disjoint files and code dependencies; if B depends on A, start B after A merges to `main`.

3. **Truncated filename fragment guard (`findSuspiciousWritableEntry`) and same-session user scope expansion.**
	- Fragment guard: rejects a nonexistent, extensionless `writable_paths` entry when a non-identical sibling file with an extension (`path.extname(s) !== ''`) starts with that basename (e.g. `.../SettleMetaTile` matching `SettleMetaTileBackShadowTests.cs`). Prevents half-truncated filenames from creating guard scopes that neither match the intended file nor overlap-check cleanly. Existing directories, new files with extensions, and new non-colliding directory names pass.
	- Same-session user `Handoff-Writable-Paths:` scope override: previously `parseHandoffFromEvents` returned on the first handoff prompt and `createWorkSessionResolver` cached positive results permanently, so a user replying in the same work session with `Handoff-Writable-Paths: [...]` to grant an extra file was ignored (dead-end forcing new sessions or `pwsh` bypasses). Now subsequent `user/message` events pass `textOfUserMessage` (`source.kind` `''` or `'user'` only — `'assistant'`/`'agent'` never count), and valid JSON arrays of non-blank strings override `writablePaths` (`[]` narrows to read-only); malformed lines are ignored and preserve the last valid scope. The resolver caches results keyed by `eventCount` so the cache invalidates as soon as new events arrive. Denial `reason` includes this self-help path and forbids shell bypass.

4. **`handoff.writable-scope` temporary draft allowance.**
	- Non-read-only work sessions (`writablePaths` non-empty array) may write temporary drafts under `os.tmpdir()` (`%TEMP%`) and non-`.cs`/non-`.meta` files under `.agent_workspace/` (gitignored). Repository `.cs` files and unlisted repo files stay strictly restricted to `writablePaths`, and `writablePaths: []` (read-only sessions) still denies all writes. Reduces ad-hoc audit/probe scripts (`od_audit`, etc.) bouncing off scope guards while keeping source edits scoped.

5. **Preflight `fs.script-cs-rewrite` closes the `$var` assignment bypass and fixes `run_tests` scene-save guidance.**
	- Historical audit found 9 real misses where agents set `$p = "Assets/.../Foo.cs"` and then called `Set-Content -Path $p`, `Out-File $p`, `Add-Content $p`, or `[IO.File]::WriteAllText($p, ...)` in the same `pwsh` command — evading regexes that only looked for literal `.cs` after the sink. `rules.js` now collects same-command `$name` / `${name}` scalar assignments (last assignment wins) into a map, substitutes only exact variable tokens (`$p` never rewrites into `$path`), and runs both write-sink regexes on both the original and expanded text.
	- `run_tests` precondition cleanup: `execute_code` only records `SaveScene(` (not `SaveOpenScenes(`) as `savedScenes = true`; preflight hints teach named-scene `EditorSceneManager.SaveScene(s)` (`s.isDirty && !string.IsNullOrEmpty(s.path)`) and never tell agents to call `SaveOpenScenes()` (which pops a Save-As modal on untitled scenes and blocks the main thread). `run_tests({ clear_stuck: true })` (strict boolean `true`) is exempt from save/refresh preconditions and state-neutral (neither `savedScenes` nor `dirtyCs` changes). Already-open `Scene(s) Have Been Modified` modals are dismissed from outside Unity via `python tools/scripts/close_unity_save_modal.py` (`--dry-run` first; `SendMessageW BM_CLICK` on Cancel/`&Cancel` only, never Don't Save, never mouse/focus manipulation) before calling `clear_stuck: true`, then saving named scenes, then re-running `run_tests`.

6. **Unity MCP `on-demand` loading replaces static 46+ tool schemas.**
	- Unity MCP `toolLoading` is set to `on-demand`: brand-new sessions now expose only **1** `mcp__unity__*` tool — `mcp__unity__load_tools` — instead of 46+ always-loaded Unity tool schemas in every request's tool prefix, substantially shrinking fixed prompt-cache prefix schema mass on every model call.
	- Usage rule: before the first `mcp__unity__*` tool call, call `mcp__unity__load_tools({ tools: ["refresh_unity", "run_tests", "get_test_job", "read_console", "manage_scene", "execute_code"] })` with raw tool names (no `mcp__unity__` prefix); loaded tools appear on the next step. Ignore `manage_tools list_groups` reporting `enabled: false` (per-session group tags only; `load_tools` loads directly from the server catalog) and never call `manage_tools` `activate` because of it. This supersedes the `manage_tools` group-pruning idea in OPEN-3 above.
