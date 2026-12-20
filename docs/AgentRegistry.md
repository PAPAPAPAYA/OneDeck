# Parallel Session Coordination

Spec for coordinating agent sessions that work in the same workspace. Originally added on 2026-09-16 as a markdown-only registry; rewritten on 2026-12-19 for the DSH claim broker. Full broker guide: `docs/ClaimBroker.md`.

## Why

Multiple agent sessions run against this workspace in parallel. Conflicts happen at two layers: shared source files, and the single Unity Editor instance (`execute_code` / `run_tests` / SaveScene / Play). The old markdown registry made in-flight work visible but required a human to relay every conflict and release. The claim broker provides exclusive claims, explicit waits, and a guard for supported DSH tools.

## Primary contract: DSH claim broker

Use this contract whenever the `claim_*` tools are available (`claim_acquire`, `claim_release`, `claim_wait_cancel`, `claim_list`, `claim_accept`). The plugin is `onedeck-dsh-claim-broker` in `tools/dsh-claim-broker/`.

1. Before editing files or using Unity Editor tools, call `claim_list` to see live claims and legacy markdown entries. If unsure whether the broker is loaded, check for the tools described here; when they exist, do not hand-write `.agent_registry/*.md` files.
2. Claim the complete intended scope once with `claim_acquire`: give a 1-120 character single-line `task`, a `files` list (files or directories; a directory covers its subtree), and `editor` labels if you need the single global Unity Editor slot. Every session has at most one active claim; ownership is per session id, so a subagent is a separate owner from its parent.
3. On conflict, do not write the path. Queue with `wait: { mode: "block", timeoutSeconds: ... }` (default 120, max 600; subagents can use this) or, for a root session, `wait: { mode: "park", expiresInSeconds: ... }` (default 1800). `block` stays in the tool call until granted or timed out. `park` returns `QUEUED`; end the turn normally, then the broker's followup asks the woken session to call `claim_accept`. Do not poll, do not retry in a loop, and do not bypass a conflict.
4. If a session already holds a claim and wants more resources, extend it only when the additions are free. A conflicting extension returns `HOLDING_CLAIM`: call `claim_release`, then acquire the combined set with `wait`.
5. On success call `claim_release` on completion or abort, including failed tasks. Only the owning session can release its own claim; disposal of its agent also drops its claims and waiters. Do not release or cancel another session's claim unless the broker explicitly says it is yours.
6. After any `GRANTED` or accepted offer, re-read the target files before editing. When a tool guard says `CLAIM_CONFLICT` or `CLAIM_REQUIRED`, stop and acquire a claim or wait; never route the write through `pwsh`, `run_code`, `cua_run_code`, or another unguarded channel to avoid the guard.

### Guard coverage

The default `conflict` guard mode denies supported DSH tool calls that touch another session's claim or OFFERED reservation. Covered tools are DSH `write` and `edit` (their `file_path`), `apply_patch` (patch file headers), and the configured Unity Editor MCP tool names treated as one global editor slot. `strict` mode additionally requires your own claim for every covered target; `audit` logs `guard_would_deny` without blocking; `off` disables checks. The guard is cooperative and does not cover arbitrary shell or code tools, external editors, unknown MCP names, or another Host. See `docs/ClaimBroker.md` for the full list and limits.

### Runtime state

The broker keeps authoritative claims and waiters in Host memory, per workspace. `.agent_registry/broker/state.json`, `audit.jsonl`, and `host.lock` are diagnostics only; never edit them by hand. A Host restart clears claims and waiters, and a second Host for the same workspace gets `BROKER_INACTIVE` while the first holds the lock. The broker is loaded for a workspace on its first claim tool call.

## Legacy markdown registry (fallback)

When the `claim_*` tools are not available (a non-DSH harness, plugin disabled, or an older session), the original advisory markdown registry remains the fallback.

- Location: `.agent_registry/` at the repo root. Gitignored; claims are per-machine ephemeral state and never committed.
- One file per session per task: `<YYYYMMDD-HHMMSS>-<task-slug>.md` (UTC+8). Write it once; if scope changes materially, delete your own file and recreate it with the new scope.
- Never place claims under `Assets/` (Unity would import them and generate `.meta` files).

Template:

```markdown
# Claim

- time: 2026-09-16 08:43:06 +08:00
- task: one-line task description
- files:
	- Assets/Scripts/Effects/
	- docs/AgentRegistry.md
- editor: no
```

Legacy protocol:

1. Before any task that edits files or uses Unity Editor tools: scan `.agent_registry/` and read every claim file.
2. Check overlap: your planned paths against claimed paths; any held editor claim against your editor usage.
3. Overlap: stop and report to the user ("conflicts with claim X") and let them decide (redirect, wait, or proceed). Never block-wait by polling in this fallback.
4. No overlap: create your claim file, then work.
5. On completion or abort, including failed tasks: delete your own claim file.

Legacy invariants:

- Only ever create or delete your own claim file. Never modify another session's live claim.
- `files` may list directories to claim a whole subtree. `editor` values are `no` or the tools you will occupy (`execute_code`, `run_tests`, `SaveScene`, `Play`); an editor claim is exclusive while held.
- Legacy claims are advisory, not locks. A claim file whose mtime is older than 48 hours is stale and any session may delete it.
- A session that never reads AGENTS.md (for example a narrow subagent) will not claim. The fallback reduces collisions but cannot eliminate them.

## Legacy compatibility under the broker

Existing markdown files are parsed and returned read-only as `legacyClaims` by `claim_list`. They do not block broker claims or guard checks and queues never wait on them. If a legacy claim overlaps your scope, report it to the user rather than assuming automatic protection. The broker never modifies or deletes those files. Do not create new markdown claims while the broker tools are available.
