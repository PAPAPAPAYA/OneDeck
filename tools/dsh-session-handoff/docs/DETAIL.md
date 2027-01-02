# Work-Session Handoff (Tool + Guardrails)

Host-only Cordis bundle (`onedeck-dsh-session-handoff`, plugin row `id: work-session-handoff`) that registers
`start_work_session` and one async `tools/pre-execute` waterfall hook. Hook denials return
`{ kind: 'deny', reason }`, which DSH surfaces as a normal `isError: true` tool result — the turn never hangs.
Hook exceptions fail open (`return next()`).

## `start_work_session` parameters

| Parameter | Required | Meaning |
|---|---|---|
| `title` | yes | 1..120 char title applied via `sessionController.rename` (rename failures ignored). |
| `brief` | yes | Self-contained Markdown construction brief (>= `minBriefChars` non-whitespace chars, default 200): Goal / Scope / Constraints & Non-goals / Acceptance criteria / Verification. |
| `writable_paths` | no | Array of workspace-relative file or directory prefixes (resolved against target `cwd`; `..` escapes outside `cwd` rejected before session creation). Omit (`null`) = permissive writes; `["Assets/..."]` = restricted to prefixes; `[]` = read-only. Nonexistent extensionless entries that are prefixes of sibling files (truncated filenames) are rejected. Explicit `.cs` source entries also expect their existing companion `*Tests.cs`/`*Test.cs` files in scope unless `allow_missing_companion_tests: true`. |
| `allow_writable_overlap` | no | Default `false`. When `false`, refuses to start (`ok: false` before `sessionController.create`) if another running handoff work session in the same `cwd` overlaps this session's non-empty `writable_paths` (or is permissive `writablePaths: null`). Pass `true` only with explicit user approval. |
| `allow_missing_companion_tests` | no | Default `false`. When `writable_paths` lists explicit `.cs` source files and omits their existing companion `*Tests.cs`/`*Test.cs` files (sibling or under `Assets/Scripts/Editor/Tests`), refuses to start (`ok: false` before `sessionController.create`) with `missing_companion_tests` listing the exact paths. Pass `true` only when tests are intentionally left untouched (read-only/comment-only change, or another running work session owns those test files). |
| `cwd` | no | Working directory of the new Session. Defaults to the caller Session `header.cwd`. |
| `inherit_model` | no | Default `true`: inherit caller `provider`/`model`/`reasoningEffort`. |
| `provider`, `model`, `reasoning_effort` | no | Session-local model override on the new Agent (`agent.model.select`), never `sessionController.selectModel` (which writes global default). Unsupported `reasoningEffort` falls back to `{ provider, model }` with a note. |
| `agent_preset` | no | Optional agent preset id passed to `sessionController.create`. |

Subagent callers (`header.origin === 'subagent'`) and work-session callers are refused with `ok: false`.

## Handoff prompt format & identity

Session `header.origin` cannot carry a custom value (DSH validation restricts it to `subagent | side | rewind`), so
work sessions are identified by their first genuine user message rather than session metadata:

1. Prompt line 1 is `[Work session handoff — spawned by planning session <callerId>]` (em dash U+2014).
2. If `writable_paths` was supplied, line 2 is `Handoff-Writable-Paths: <compact JSON array>`.
3. Blank line, brief, `---`, and Execution-session rules (with the writable-scope rule inserted when applicable). The rules instruct **short-held claims**: file claims (`claim_acquire({ files: [exact files...], task: "<=120 chars>" })`) are acquired only on files about to be edited and released via `claim_release` promptly after the edit phase (before long non-editing work or before acquiring an editor claim; only one active claim per session — on `HOLDING_CLAIM` release first, then acquire the new set). Unity editor slot claims (`claim_acquire({ editor: [...], task: "..." })`) are acquired only immediately before a bounded Unity batch (`refresh_unity` compile, `run_tests`, Play, or Unity-mutating `execute_code`) with `wait: { mode: "block", timeoutSeconds: 120 }` (never 600s), then `claim_release` immediately after that batch. Never hold an editor claim while editing files, reading, running shell commands, or thinking; never use `park` to wait for claims; on claim conflict/timeout do non-Unity work first, retry within short bounds, or report the blocker — never bypass via `pwsh`/`python`. Prompt rules also require saving only dirty named scenes via `EditorSceneManager.SaveScene` on scenes with non-empty `path` before `run_tests` (never bulk `SaveOpenScenes()`, plus following preflight `run_tests` preconditions), loading Unity MCP tools on demand via `mcp__unity__load_tools({ tools: [...] })` with raw names without the `mcp__unity__` prefix (ignoring `manage_tools list_groups` `enabled: false` and never calling `manage_tools` `activate` for that), and not mutating the planning session's task tree via `timeline_tree`/`timeline_tasks` (report the `Timeline:` reference as plain text in the final reply). Git commits defer to the brief's Git rules (brief prohibition or Play eye-check requirement overrides the AGENTS.md auto-commit default), and transient `unknown tool` errors on `mcp__unity__*` right after compile/refresh are handled by retrying the same tool on the next step rather than falling back to shell scripts.

`createWorkSessionResolver()` scans `user/message` events with `source.kind` absent/`''` or `'user'` (`textOfUserMessage` rejects `'assistant'`, `'agent'`, `'instructions'`, etc.) for that exact prefix. The initial prompt's `Handoff-Writable-Paths:` JSON line sets `writablePaths` (malformed JSON or blank string entries on the initial prompt keep permissive `null` writes). Once a session is confirmed as a handoff work session, **later genuine user messages in the same session can override `writablePaths`**: any line starting with `Handoff-Writable-Paths:` followed by a valid JSON array of non-blank strings (including `[]` for read-only) replaces the previous `writablePaths`; malformed lines are ignored and keep the previous valid scope. Spoofed lines in assistant/agent messages never change scope. Events are read synchronously via `session.snapshotEvents()` when available, else async `session.readEvents(0)` / `session.data.readEvents(0)`. Positive and committed-negative results are cached in a bounded Map (max 512 entries) **together with the event count (`events.length`)** — a cache entry is reused only when the current event count equals the cached `eventCount`, so later user scope-expansion messages invalidate the cache and are picked up; negative results are only cached once at least one user prompt has committed.

## Guard rules (`tools/pre-execute`)

| Rule id | Condition | Blocked |
|---|---|---|
| `handoff.no-delegation` | Session identified as a work session | `start_work_session`, `subagent`, `subagent_fork`, `glm_executor` |
| `handoff.writable-scope` | Work session with `writablePaths !== null` (`Array.isArray`) and target tool writes outside `writablePaths` (unless a permitted temp draft below, outside workspace, or list is empty) | `write`, `edit` (`file_path`), `create_script` (`path`), `delete_script` (`uri` stripped of `mcpforunity://path/` or `file://`), `apply_patch` (`*** Update/Add/Delete File:` and `*** Move to:` headers) |

Prefix matching is case-insensitive and boundary-aware (`Assets/A.cs` matches only `Assets/A.cs`, not `Assets/A.cs2`;
`Assets/Scripts` matches `Assets/Scripts/Foo.cs`; `.` matches everything).

When `writablePaths` is a non-empty array (`length > 0`), `handoff.writable-scope` additionally allows two kinds of temporary draft targets (while still strictly denying unlisted repository files such as `.cs` files):

1. Targets under `path.resolve(os.tmpdir())` (`%TEMP%` subtree on Windows), compared with path-separator boundaries and case-insensitive matching on Windows (`abs === tmp || abs.startsWith(tmp + path.sep)`). Temporary scripts/fragments (including scratch `.cs` snippets in system temp) go here; repository `.cs` files remain strictly governed by `writablePaths`.
2. Targets under `<cwd>/.agent_workspace/` (already in `.gitignore`) whose path does not end with `.cs` or `.meta` (case-insensitive).

`writablePaths` `[]` (read-only work sessions) is **not** given these temp exemptions — it denies all writes. `handoff.no-delegation` is unchanged. Denial `reason` strings include a self-help line explaining that the user can reply directly in this work session with `Handoff-Writable-Paths: [...]` (existing paths plus the new path) to authorize expansion without spawning a new session, and explicitly instructing the agent not to bypass the guard via `pwsh`/`python`.

### `start_work_session` pre-creation checks

- **Truncated filename fragments (`findSuspiciousWritableEntry`)**: for each normalized `writable_paths` entry, if its absolute path does not exist (`existsSync` false), its parent directory exists and is readable (`readdirSync`), and `path.basename(abs)` is non-empty with no extension (`path.extname(base) === ''`), and no sibling matches `base` exactly (case-insensitive on Windows): if any sibling `s !== base` satisfies `s.toLowerCase().startsWith(base.toLowerCase())` and `path.extname(s) !== ''` (covers `.cs`, `.py`, `.md`, `.cs.meta`), the entry is treated as a truncated filename prefix and rejected with `ok: false` (listing up to 5 matching sibling filenames and telling the caller to pass the full file path or an existing directory path). Existing directories, new files with extensions, and new non-colliding directory names pass.
- **Running work-session overlap (`pathsOverlap` / `findWritableOverlaps`)**: pure path-boundary comparison normalizes `\` to `/`, strips trailing `/`, and compares case-insensitively on Windows: `a === b || a.startsWith(b + '/') || b.startsWith(a + '/')` or either path being `.` is an overlap (`Foo.cs` vs `Foo.cs.meta` and `SettleMetaTile` vs `SettleMetaTileBackShadowTests.cs` do **not** overlap; `docs` vs `docs/PlanIndex.md` **do**). Before `sessionController.create`, when the caller passed a non-empty `writablePaths` and `allow_writable_overlap !== true`, `index.js` iterates `ctx.agents.list()` and checks sessions with `other.id !== caller.id`, `other.status === 'running'`, same `cwd` (`path.resolve` equality, case-insensitive on Windows), and `resolveWorkSession(other.session)?.isWorkSession`. If that peer's `writablePaths` is `null` (permissive) or any peer entry overlaps the new `writablePaths`, `start_work_session` returns `{ ok: false, overlap_with: [{ session_id, title, overlaps: [{ existing, requested }] }], message }` without creating a session (`message` explains to wait for the peer to finish and commit to `main` per `Parallel handoff dependency`, or pass `allow_writable_overlap: true` only with explicit user approval). Shared generated indexes (`docs/PlanIndex.md`, `docs/ToolIndex.md`, `docs/RegressionChecklist.md`) are ordinary paths to this check, so overlapping them counts as overlap.
- **Missing companion tests (`findMissingCompanionTests`)**: for each explicit `writable_paths` entry ending in `.cs` (case-insensitive) and not itself matching `*Tests.cs`/`*Test.cs`, the helper looks up existing `${stem}Tests.cs` and `${stem}Test.cs` files: (1) as a sibling in the same directory (`existsSync`), and (2) by walking `Assets/Scripts/Editor/Tests` recursively (max depth 5 below that root, at most 5000 visited directory entries, `readdirSync(..., { withFileTypes: true })` with a string-entry fallback, per-directory exceptions swallowed; basenames compared lowercased). Directory-prefix and non-`.cs` entries are never used as sources. Found files are converted to workspace-relative forward-slash paths (paths outside `cwd` ignored), deduplicated, and kept only when `isPathWithinAllowed(testRel, writablePaths)` is false — an exact test path, a covering directory prefix (e.g. `Assets/Scripts/Editor/Tests`), or `.` satisfies the guard. The check is fail-open (unexpected fs errors return `[]`). Before `sessionController.create`, unless `allow_missing_companion_tests === true`, a non-empty result returns `{ ok: false, missing_companion_tests, message }`; the message lists the exact missing test paths, asks the caller to add them to both the brief `Scope` and `writable_paths`, and explains the intentional opt-out for untouched or peer-owned test files (so callers do not ping-pong into `overlap_with` by adding a test file owned by a running session). Real motivation: PauseMenu WP `2a7287` omitted `Assets/Scripts/Editor/Tests/PauseMenuTests.cs`, hit `handoff.writable-scope` at 17:52–18:05, and needed separate follow-up work session `f22284` to commit `1afd3c98`.

## Cooperative boundary (non-goals)

- `pwsh` commands are **not** parsed for write targets: build/test/index scripts (`node --test`, `build_tool_index.py`, git) must keep working, and regex shell-parsing produces false positives. Work sessions are instructed via prompt not to write outside scope via shell either. This matches the claim broker's cooperative boundary.
- Anti-delegation applies to the four spawn tools listed above, not `send_message` / `session_send_message` coordination.
- Denied calls return guidance to report extra needed files in the final reply or ask the user to authorize scope in-session with a `Handoff-Writable-Paths:` reply line, rather than silently editing out of scope or switching to `pwsh`/`python`.

## Configuration

Optional `config` on plugin row `work-session-handoff` (user patch layer `cordis.patch.yml`):

- `minBriefChars` (integer > 0, default `200`).
- `guardEnabled` (boolean, default `true`): disables both the `pre-execute` guard and the nested-caller check.
