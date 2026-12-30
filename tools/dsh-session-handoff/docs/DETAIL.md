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
| `writable_paths` | no | Array of workspace-relative file or directory prefixes (resolved against target `cwd`; `..` escapes outside `cwd` rejected before session creation). Omit (`null`) = permissive writes; `["Assets/..."]` = restricted to prefixes; `[]` = read-only. |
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
3. Blank line, brief, `---`, and Execution-session rules (with the writable-scope rule inserted when applicable). The rules instruct one upfront combined `claim_acquire` (all Scope files + needed `editor` labels, `wait: {mode: "block", timeoutSeconds: 600}`) held until verification finishes, avoiding release-and-reacquire churn. Git commits defer to the brief's Git rules (brief prohibition or Play eye-check requirement overrides the AGENTS.md auto-commit default), and transient `unknown tool` errors on `mcp__unity__*` right after compile/refresh are handled by retrying the same tool on the next step rather than falling back to shell scripts.

`createWorkSessionResolver()` scans `user/message` events with `source.kind` absent or `'user'` for that exact
prefix and parses the `Handoff-Writable-Paths:` JSON line if present (malformed JSON keeps permissive writes).
Events are read synchronously via `session.snapshotEvents()` when available, else async `session.readEvents(0)` /
`session.data.readEvents(0)`. Positive and committed-negative results are cached in a bounded Map (max 512
entries); negative results are only cached once at least one user prompt has committed.

## Guard rules (`tools/pre-execute`)

| Rule id | Condition | Blocked |
|---|---|---|
| `handoff.no-delegation` | Session identified as a work session | `start_work_session`, `subagent`, `subagent_fork`, `glm_executor` |
| `handoff.writable-scope` | Work session with `writablePaths !== null` (`Array.isArray`) and target tool writes outside `writablePaths` (or outside workspace, or list is empty) | `write`, `edit` (`file_path`), `create_script` (`path`), `delete_script` (`uri` stripped of `mcpforunity://path/` or `file://`), `apply_patch` (`*** Update/Add/Delete File:` and `*** Move to:` headers) |

Prefix matching is case-insensitive and boundary-aware (`Assets/A.cs` matches only `Assets/A.cs`, not `Assets/A.cs2`;
`Assets/Scripts` matches `Assets/Scripts/Foo.cs`; `.` matches everything).

## Cooperative boundary (non-goals)

- `pwsh` commands are **not** parsed for write targets: build/test/index scripts (`node --test`, `build_tool_index.py`, git) must keep working, and regex shell-parsing produces false positives. Work sessions are instructed via prompt not to write outside scope via shell either. This matches the claim broker's cooperative boundary.
- Anti-delegation applies to the four spawn tools listed above, not `send_message` / `session_send_message` coordination.
- Denied calls return guidance to report extra needed files in the final reply rather than silently editing out of scope.

## Configuration

Optional `config` on plugin row `work-session-handoff` (user patch layer `cordis.patch.yml`):

- `minBriefChars` (integer > 0, default `200`).
- `guardEnabled` (boolean, default `true`): disables both the `pre-execute` guard and the nested-caller check.
