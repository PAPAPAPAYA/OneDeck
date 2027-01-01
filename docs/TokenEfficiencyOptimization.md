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

## 6. Known Open Issues and Next Actions (NOT FIXED YET)

> Status as of 2027-01-01: the user explicitly deferred fixing OPEN-1 on the original machine and **plans to fix it on the new computer**. Any fresh session on any machine picking this up should read this section first.

### OPEN-1 — P0 bug: preflight `compress.no-valid-entries` false positive on valid single-line summaries
- **Symptom**: preflight blocked **6 legitimate `compress` calls** in work session `session-dd2af45a-...` during the 34h window with ruleId `compress.no-valid-entries`. The model rewrote and retried repeatedly, contributing to 40 `compress` calls and 312K output tokens in that one session.
- **Why bili accepts it**: bili's own error guide states summary text can be `on the same or the next line` after the ref header. Models often emit:
	`m00756–m00787 Topic: summary prose written right after the topic on the SAME line, with no newline before the summary body.`
- **Root cause (verified in source)**:
	- File: `tools/dsh-preflight-guard/lib/rules.js`.
	- `normalizeCompressEntries(content, args)` (starts at line **86**, line-form branch at lines **96–118**) pushes `{ header: cleaned, pair, body: [], label }` for header lines and never puts the header line's own text after the ref range into `body`.
	- `summary: e.body.join('\n').trim()` is therefore `""` when all summary text sits on the header line, and `checkCompress` (starts at line **138**) hits the `entries.every(... summary === null || summary.trim().length === 0 ...)` check returning `compress.no-valid-entries` around line **226**.
- **Required fix**:
	1. In the line-form branch of `normalizeCompressEntries`, when a line matches `COMPRESS_SINGLE_REF_RE`, extract the text remaining **after the matched ref pair/range** (beyond the `mXXXXX–mXXXXX` or `bN–bM` token and separator) as `inlineSummary` (keep `label` as the ref range or short topic, and seed `body` with `inlineSummary` if non-empty).
	2. Ensure inline summary characters **count toward the `compressMaxSummaryChars` (20,000) check** in `checkCompress` so single-line summaries cannot bypass the `summary-too-long` guard.
	3. **Preserve all existing negative blocks**: `LINE_FORM_STUB_RE` (`[stale compress ...]`), `STALE_RESULT_STUB_RE` (`[Compressed — stale pair retired ...]`), `compress.reversed-range`, `compress.already-folded-refs`, and JSON-array payloads without valid bounds must still be blocked before/alongside normal parsing (stub checks run in `checkCompress` before `normalizeCompressEntries` — verify that ordering stays intact).
- **Tests to add in `tools/dsh-preflight-guard/tests/preflight.test.js`** (currently 21 tests passing):
	- Positive: `m00010–m00030 Topic: summary on the same line` → `evaluateCall` returns `null` (allowed).
	- Positive: multi-block mix of same-line summary and next-line summary → `null`.
	- Negative: same-line summary exceeding 20,000 chars → `compress.summary-too-long`.
	- Keep all existing stale-placeholder / reversed-range / already-folded / summary-too-long assertions passing.
- **Verification and deployment on the new computer**:
	1. Run `node --test tools/dsh-preflight-guard/tests/preflight.test.js` (use `-X utf8` conventions / PowerShell `;` separators, never `&&`).
	2. Commit with `git commit --only -m "fix(guards): allow inline summary text in compress preflight" -- tools/dsh-preflight-guard/lib/rules.js tools/dsh-preflight-guard/tests/preflight.test.js` and push `main` per `docs/CommitPolicy.md`.
	3. Hot-reload preflight guard on that machine: `plugin_manager` `set_plugin` on `include:onedeck-preflight-guard` with `enabled: false` then `enabled: true` (`application: "applied"`, no desktop restart needed).
	4. If that machine's desktop profile has never loaded `onedeck-dsh-preflight-guard` / `onedeck-dsh-claim-broker` from this clone, install/link them once first and check `tools/dsh-preflight-guard/README.md` for the exact `install_bundle` command.

### OPEN-2 — Minor guard opportunity: tiny-span and net-shrink `compress` rejections
- In the 34h window only **2** bili-side compress rejections occurred:
	1. `Total compressible content too small (3891 chars across 1 range(s), min 5000)`.
	2. `Compression refused: no net shrink — ... committing it would grow the context by 650 token(s)`.
- Optional future hardening: add a preflight guard for clearly tiny single-range folds (<5,000 chars when uncompressed size is known) or emit guidance to combine adjacent ranges. **Do not** hard-block borderline cases from estimates alone — the guard's mandate is deterministic errors only (see section 2 maintenance rules).

### OPEN-3 — Things to keep evaluating
- Verify the three new workflow rules in `AGENTS.md` eliminate `47e1fdb0`-style inline implementation in planning chats and broad-directory claim contention.
- Re-check 2-week compress logs after OPEN-1 is fixed to confirm `preflight-guard` blocks on `compress` drop near zero while true positives remain.
- Consider P2 Unity MCP `manage_tools` pruning (~55% of tool schema characters are still Unity tools) if fixed schema overhead is targeted next.
