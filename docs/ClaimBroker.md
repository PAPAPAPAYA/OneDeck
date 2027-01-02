# Claim Broker

Status: v0.1.0 (2026-12-19), installed and enabled in the `desktop` profile and runtime-verified against DSH Desktop Host `0.3.0-rc.4`. The bundle lives in `tools/dsh-claim-broker/`. It uses only Node built-ins.

Claim Broker coordinates parallel DSH sessions that work in one workspace. For live DSH sessions it replaces the hand-checked `.agent_registry/*.md` convention with exclusive claims, explicit queues, parked waits that wake the owning session, and an advisory write guard.

## Install and enable

Install `tools/dsh-claim-broker` as a local DSH bundle from the Plugins page (or ask a DSH session to install the local path through the plugin manager), then enable **Claim Broker** for the profile. A Host restart or a new session may be needed before the tools appear. The bundle is Host-only and has no dependencies beyond Node.

The plugin is global to the Host and lazy: each workspace gets one broker on the first claim tool call. A workspace root is the nearest ancestor directory that contains `.agent_registry/`; if none exists, the nearest Git root is used, then the session working directory.

Configuration is the `config` object on the bundle entry in the profile patch:

- `guardMode`: `conflict` (default), `strict`, `audit`, or `off`. See [Guard modes](#guard-modes).
- `editorTools`: string array replacing the built-in list of Unity Editor tool names.
- `offerTtlMs`: reserved; the v1 value is 120 seconds.
- `playOwnerIntentWindowMs`: optional positive number overriding how long a pre-execution agent Play intent stays pending (default 60000 ms).

## Ownership model

- A claim belongs to one DSH **session id**. Subagents are separate owners. A parent session and its subagent do not share a claim.
- A session has at most one active claim. A claim is one bundle of `files` plus optional `editor` labels. It never expires by itself.
- `files` are workspace-relative files or directories. A directory covers all descendants; `.` covers the whole workspace. Paths are normalized to `/` form and compared case-insensitively on Windows. A path that escapes the workspace is rejected with `CLAIM_OUTSIDE_WORKSPACE`.
- `editor` is a set of non-empty labels (for example `["execute_code", "run_tests"]`). All labels refer to the same single global Unity Editor slot: any editor claim conflicts with any other editor claim, regardless of the labels.
- Waiters hold nothing while they wait. Waiting does not reserve a file, except that an OFFERED park request blocks later conflicting claims and writes until it is accepted or expires.
- Queue order is the broker's sequence number: an earlier overlapping waiter keeps its place. A later request without `wait` gets `CONFLICT`; a later request with `wait` joins behind it. This is FIFO with no barging.
- A session that already holds a claim may extend it with free resources (same `claimId`). If any requested addition conflicts, the result is `HOLDING_CLAIM`. Release the current claim first, then acquire the combined resources with a wait. Holding a claim while queueing for more is deliberately forbidden, so two sessions cannot deadlock by each holding half of an arrangement.

## Short-held claim discipline for agents

These rules govern how agents and `start_work_session` execution sessions use claims (the broker itself keeps the generic semantics above and is unchanged):

- **File claims are held only during the edit phase, on exact files.** Call `claim_acquire({ files: ["<exact file>", ...], task: "<=120 chars>" })` right before editing specific files — never grab broad `Managers`/`UXPrototype` directories or hold a whole-task file list from start to commit. Call `claim_release` promptly after finishing the edit phase (before long non-editing work such as reading logs, running shell commands, or waiting on external jobs, and before acquiring a Unity editor claim). Because a session has at most one active claim, when transitioning from file claims to an editor claim `claim_release` first and then `claim_acquire` the editor set (do not extend-and-conflict into `HOLDING_CLAIM`).
- **Unity editor slot claims are held only around bounded Unity batches.** Call `claim_acquire({ editor: ["refresh_unity", "run_tests"], task: "..." })` (or the needed `editor` labels such as `"execute_code"`) immediately before a bounded Unity batch (compile refresh + DLL/compile check, `run_tests` with `get_test_job` polling for that batch, a short Play probe, or Unity-mutating `execute_code`) with `wait: { mode: "block", timeoutSeconds: 120 }` (max 120s, never 600s). Do only that bounded batch, then `claim_release` immediately. Never hold an editor claim while editing files, reading, running shell commands, committing, or thinking, and never hold an editor claim across a handoff (`start_work_session`).
- **Never wait for locks with `park`, and never bypass conflicts via shell/Python.** Execution sessions (`start_work_session`) must not enter broker `park` queues — `park` ends the turn and depends on later followup wakeups, stalling parallel work. On `CONFLICT`, `[CLAIM_CONFLICT]` guard denial, `HOLDING_CLAIM`, or `WAIT_TIMEOUT`: if holding a claim, release it first (`HOLDING_CLAIM`); otherwise do non-Unity / non-conflicting work, then retry cleanly with a short `block` wait (≤ 120s), or report the concrete blocker in the final reply. Never bypass a claim conflict or preflight guard denial by writing through `pwsh`, Python, `run_code`, or external editors (see Guard modes below — the guard is cooperative, and routing around it is prohibited).
- **Planning sessions release before delegating.** Planning sessions must `claim_release` all file and editor claims before calling `start_work_session`, and must not implement multi-file fixes inline while holding claims.

## Tools

### `claim_acquire`

```
claim_acquire({ task, files, editor, wait })
```

| Argument | Meaning |
|---|---|
| `task` | 1-120 characters, single line. Required for a new claim. Optional when extending (defaults to the existing task). |
| `files` | Array of up to 64 file/directory paths. Optional if `editor` is given. |
| `editor` | Array of up to 16 labels. Omit or use `[]` for no editor claim. |
| `wait` | Optional. `{ mode: "block", timeoutSeconds }` waits in this tool call (1-600 seconds, default 120). `{ mode: "park", expiresInSeconds }` queues and returns immediately for root sessions (60-14400 seconds, default 1800). `park` is rejected for subagents with `CLAIM_UNSUPPORTED_PARK`. |

Result statuses:

- `GRANTED`: the resources are yours. Read the returned `claim` and re-read affected files before editing.
- `CONFLICT`: no wait was requested and an active claim, OFFERED reservation, or earlier waiter blocks the request. `blockers` says who and why. Do not touch the paths.
- `HOLDING_CLAIM`: this session already owns a claim. Release it, then acquire the combined set with `wait` if needed.
- `ALREADY_WAITING`: this session already has a WAITING or OFFERED request. Use `claim_accept` for an offer, `claim_wait_cancel` to drop it, or wait for the original blocked call to return.
- `QUEUED`: a `park` request was enqueued. End the turn normally; do not poll. The followup described under [Park and wake](#park-and-wake) tells you to call `claim_accept`.
- `WAIT_TIMEOUT`: a `block` wait hit its timeout. The queue entry is gone; calling `claim_acquire` again retries at the back of the queue.
- `WAIT_CANCELED`: a blocked wait was canceled (tool aborted, `claim_wait_cancel`, or the owning agent was disposed).
- `BROKER_INACTIVE`: this Host is not the workspace broker owner; see [Limits](#limits-and-non-goals).

Invalid arguments and workspace escapes throw an error prefixed with a code such as `[CLAIM_INVALID_ARGUMENT]` or `[CLAIM_OUTSIDE_WORKSPACE]`.

### `claim_accept`

```
claim_accept({ waiterId })
```

Accepts this session's OFFERED park request and turns it into an active claim. `waiterId` may be omitted when the session has exactly one OFFERED request. Returns `GRANTED` (with `accepted: true` and the claim) on success, or `NO_OFFER`, `NOT_OWNER`, `WAIT_NOT_OFFERED`, `HOLDING_CLAIM`, or `CONFLICT`. An accepted claim then behaves like any other active claim and does not expire by itself.

### `claim_release`

```
claim_release({ claimId })
```

Releases this session's own claim. `claimId` is optional when the session owns one claim. Returns `RELEASED` (the broker immediately advances queued waiters), `NO_CLAIM`, or `NOT_OWNER`. Only the owning session can release a claim.

### `claim_wait_cancel`

```
claim_wait_cancel({ waiterId })
```

Drops this session's WAITING or OFFERED request. It does not release an active claim. Returns `WAIT_CANCELED`, `NO_WAITER`, or `NOT_OWNER`.

### `claim_list`

```
claim_list({ mineOnly })
```

Returns `status: "OK"`, `workspaceRoot`, `epoch`, `now`, `guardMode`, `claims`, `waiters`, and `legacyClaims`. Each claim/waiter view includes `isMine`. `waiters[].queuePosition` is the broker's monotonic queue ticket (its internal `seq`), not a live count of waiters ahead. `mineOnly: true` filters `claims` and `waiters` to this session and omits legacy entries. A missing or busy broker returns `BROKER_INACTIVE`.

### `unity_play_lock`

```
unity_play_lock({ action: "status" | "release" })
```

Inspects or temporarily overrides the Play Mode lock (see [Play Mode lock](#play-mode-lock)). `status` returns `{ active, isPlaying, isHumanPlay, ownerSessionId, pid, pidAlive, heartbeatAgeMs, releasedForCurrentRun, filePresent }` and never requires a claim. `release` forces `releasedForCurrentRun: true` for the current Play run and appends a `play_lock_force_released` audit event; it is a per-process memory flag and only re-arms after Unity actually leaves Play Mode.

**Never call `unity_play_lock({ action: "release" })` on your own initiative to bypass a conflict.** Only call `release` when the human user explicitly asks to override/unlock Play Mode protection. Normal release is automatic when the user exits Play Mode.

## Park and wake

1. A root session calls `claim_acquire` with `wait: { mode: "park", ... }` and receives `QUEUED`. It ends its turn normally.
2. When resources become free, the broker moves the first eligible park waiter to `OFFERED`, sets a 120 second acceptance window, and calls `agent.followup(message)` for that session. The message is a user-role message with a text block and `source.kind = "claim-broker"`, `source.form = "notice"`, `source.reason = "offer"`, plus the `waiterId`. It says the request is OFFERED and asks for `claim_accept`. A followup wakes an idle root agent (or queues a next turn if the agent is running); it is not `steer` and not `inject`.
3. The woken session calls `claim_accept({ waiterId })`. On `GRANTED`, it re-reads affected files before editing.
4. If the offered session does not accept in time, the offer expires, the broker sends a best-effort expired notice, and the next eligible waiter gets the offer. If the wake cannot be admitted (session missing, `resolveAgent` fails, or followup throws), the offer is rolled back with reason `wake_failed` and the next waiter is offered the resources. A missing offer is never recorded as a claim.

Before calling `followup` for a session that is not in `ctx.agents`, the plugin calls `ctx.sessionController.resolveAgent(sessionId)` (ordinary sessions only). After `followup` it calls `ctx.sessions.flush(agent.session)`; a false or failed flush is logged and does not undo the already-admitted followup. Expiry notices are best-effort and are not used for grants.

Park depends on DSH keeping a root agent registered after its turn ends. `agent/disposed` releases all of a session's claims and cancels its waiters. A Host process exit clears all in-memory claims and waiters.

**Work sessions never `park` for locks**: `start_work_session` execution sessions must not queue `park` requests for file or editor claims. They use short `block` waits (`timeoutSeconds` ≤ 120), do non-conflicting work or retry, and report persistent blockers instead of ending their turn waiting on a lock.

## Guard modes

The broker registers one `ctx.tools.guard` function. It is called before a DSH tool executes and denies by returning a reason string. Guard checks are synchronous and never wait; on conflict the reason says `[CLAIM_CONFLICT] ...` and tells the agent to call `claim_acquire` with `block` or `park`.

Covered tool arguments:

- `write` and `edit`: `file_path`.
- `apply_patch`: paths from `*** Add File:`, `*** Update File:`, `*** Move to:`, and `*** Delete File:` lines in `input`.
- Editor tools: tool names in `editorTools`, or their `mcp__unity__<name>` MCP equivalents (both `manage_editor` and `mcp__unity__manage_editor` are normalized to `manage_editor`). All of them map to the single global editor slot. The default list is `execute_code`, `run_tests`, `refresh_unity`, `manage_editor`, `create_script`, `delete_script`, `script_apply_edits`, `apply_text_edits`, `manage_scene`, `manage_asset`, `manage_gameobject`, `manage_prefab`, `manage_prefabs`, `manage_script`, `manage_shader`, `manage_animation`, `manage_components`, `manage_scriptable_object`, `manage_texture`, and `manage_package`. Read-only tools such as `read_console`, `manage_camera`, `unity_reflect`, and `unity_docs` are deliberately not editor tools.

Any other tool name is not guarded (for example `read`, `pwsh`, `run_code`, `cua_run_code`, or an unrecognized MCP tool).

Modes:

- `conflict` (default): deny a covered write when its path is covered by another session's claim or OFFERED reservation; deny a covered editor tool when another session holds or is offered the editor. Free resources do not require a claim in this mode.
- `strict`: apply the conflict check, and additionally require this session's active claim to cover every target and, for editor tools, require a non-empty editor claim. Missing coverage produces `[CLAIM_REQUIRED] ...`.
- `audit`: do not deny; append `guard_would_deny` records with reason codes to the audit log. There is no visible warning.
- `off`: no guard checks. Claims and queueing still work.

The guard is cooperative. It cannot stop `pwsh`, `run_code`, `cua_run_code`, direct filesystem calls, external editors, a tool whose name is not in the list, a process on another Host, or a session that ignores the tool result. The `write`/`edit` guard looks at `file_path`, so a shell redirect or script is invisible. Do not use those channels to bypass a conflict.

## Play Mode lock

Unity is single-instance per project, and `Assets/**/*.cs` (`.cs`, `.asmdef`, `.asmref`) edits trigger Auto Refresh compilation and a domain reload that interrupts Play for everyone. The broker therefore combines claim checks with a Play Mode lock driven by `Assets/Scripts/Editor/PlayModeBeacon.cs`.

- **Beacon file**: `Library/onedeck-play-state.json` (under `Library/` so writes never trigger asset imports; headless `Application.isBatchMode` AssetImportWorker processes are ignored so their PID never clobbers the main editor beacon). The main editor writes it atomically (`write .tmp` then overwrite copy) on initialization/domain reload, `EnteredPlayMode` (`isPlaying: true`), `ExitingPlayMode`, `EnteredEditMode`, and `quitting` (`isPlaying: false` immediately on Stop), and refreshes `heartbeatAtMs` every 3 seconds only while `EditorApplication.isPlaying` is true. Fields: `isPlaying`, `pid`, `heartbeatAtMs` (UTC epoch ms), `updatedAtMs`, `reason`.
- **Liveness check**: `isPlaying` is considered active only when `isPlaying === true`, `now - heartbeatAtMs <= 60000` ms, and the beacon `pid` is still alive (`process.kill(pid, 0)` succeeds or throws `EPERM`; `ESRCH` counts as dead). Missing, unreadable, or malformed JSON fails open (not locked).
- **Manual vs agent Play**: on entering Play (`isPlaying` transitions from false/unverified to verified-true), an in-memory `playOwnerSessionId` is kept only if a session called `manage_editor({ action: "play" })` (case-insensitive), `run_tests({ mode: "PlayMode" })`, or `execute_code` containing `EditorApplication.isPlaying = true` / `EditorApplication.EnterPlaymode`, and that call was not denied by the guard within the preceding 60 seconds (`playOwnerIntentWindowMs`). Pending intent is stored separately from the active run's owner and is **not** cleared by `isPlaying: false` reads (status polls or unrelated guard checks while Unity compiles/reloads before Play starts); it expires after the intent window and is consumed once the first verified `isPlaying: true` observation resolves it. Otherwise the Play is classified as manual/unowned (`isHumanPlay: true`, `ownerSessionId: null`). If the owner session ends or calls `dropOwner`, `ownerSessionId` (and any of its pending intent) becomes `null` and the Play stays locked against non-owners.
- **Non-owner denials (`[PLAY_LOCK_ACTIVE] ...`)** while active: `manage_editor` actions `stop`/`play`/`pause`/`deploy_package`/`restore_package`; all `run_tests` and `refresh_unity` calls; `execute_code` matching `EditorApplication.isPlaying =`, `EnterPlaymode`/`ExitPlaymode`/`Stop`, `AssetDatabase.Refresh(`, or `EditorSceneManager.OpenScene`/`LoadSceneInPlayMode`; and script-writing tools `create_script`, `delete_script`, `script_apply_edits`, `apply_text_edits`, plus `manage_script` with action `create`/`delete` (`read` stays allowed).
- **Denials for every session including the owner**: DSH `write`/`edit`/`apply_patch` touching any path under `Assets/` ending in `.cs`, `.asmdef`, or `.asmref` (case-insensitive), because editing scripts while playing causes a domain reload on editor focus. Non-C# files (e.g. `docs/*.md`, prefabs without script edits) and read-only MCP/`execute_code` inspection stay allowed.
- **Automatic release**: as soon as a subsequent guard/status check reads `isPlaying: false` (written immediately by `ExitingPlayMode`), an expired heartbeat, or a dead PID, `active` becomes false, `releasedForCurrentRun` resets to false, and Play ownership clears — re-arming protection for the next Play run without manual unlock.
- **Guard modes**: in `conflict` and `strict` modes Play lock denials are hard rejections audited as `guard_denied` with `reason: "PLAY_LOCK_ACTIVE"` (checked before claim conflicts). In `audit` mode they are not denied and are audited as `guard_would_deny` with `reason: "PLAY_LOCK_ACTIVE"`. In `off` mode the Play lock guard is skipped entirely and records no audit events.

## State files and lifecycle

Runtime data lives in `.agent_registry/broker/`:

- `state.json`: a best-effort snapshot of the current epoch, claims, and waiters. It is for diagnostics only and is never reloaded as authority.
- `audit.jsonl`: append-only events such as `broker_started`, `claim_granted`, `claim_extended`, `claim_conflict`, `holding_claim_blocked`, `wait_enqueued`, `offer_created`, `wake_sent`, `wake_failed`, `offer_expired`, `guard_denied`, and `guard_would_deny`.
- `host.lock`: `{ pid, instanceId, startedAt }` taken with exclusive create. If an existing lock has a live PID from another Host, this Host sets its broker inactive and returns `BROKER_INACTIVE`; it does not steal. A lock whose PID is dead (or whose pid equals this process) is replaced.

Claims and waiters exist only in Host memory. `state.json` may lag or be incomplete after an error; never use it to edit files or decide ownership. A Host restart drops all claims and waiters and starts a new epoch. In-memory claims end on explicit `claim_release`, `agent/disposed` for that session, or Host exit.

## Legacy markdown claims

Existing `.agent_registry/<timestamp>-<task>.md` files are parsed read-only and returned as `legacyClaims` by `claim_list`. They are not broker claims: the guard does not enforce them, claims do not conflict with them, and queues never wait on them. The broker never modifies or deletes them. They are a signal that some session may not be using the plugin; report overlap to the user according to `docs/AgentRegistry.md` instead of assuming automatic protection.

When the claim-broker tools are available, use them instead of writing or deleting markdown claim files. When they are not available (other harnesses, plugin disabled, or older sessions), follow the legacy markdown protocol in `docs/AgentRegistry.md`.

## Limits and non-goals

- One Host process per workspace. Other Hosts are not coordinated; they get `BROKER_INACTIVE` if they try to become broker while the lock is live. A second Host's local tools still cannot see the first Host's memory.
- Cooperative enforcement only. There is no OS file lock, no interception of arbitrary code, and no isolation between workspaces.
- No active-claim TTL, heartbeat, timeout, preemption, priority queue, forced release, or admin override. A stuck or crashed session can hold resources until it is disposed or the Host restarts; a waiter should rely on its wait timeout (`block` returns `WAIT_TIMEOUT`; `park` expires at `expiresInSeconds`).
- No file-content merge and no pending-write queue. After a grant, the session re-reads and writes its own change. There is no automatic three-way merge.
- One active claim per session id. There is no parent/subagent sharing, nested claims, or reference counting.
- Only DSH tool names listed above (and `mcp__unity__`-prefixed variants of editor tools) are guarded. Target-tool mappings for a new MCP server must be added through `editorTools` (bare names; `mcp__unity__` is normalized automatically); there is no dynamic schema discovery.
- The `claim-broker` followup source kind is plugin-defined. DSH consumers that do not know it should fall through as an unknown user-message source; some transcript UIs may render it generically.
- Version 0.1 targets DSH Desktop Host `0.3.0-rc.4`. The plugin APIs it uses are pre-stable; re-verify after a DSH upgrade.

## Verification

On 2026-12-19 the bundle was installed into an isolated DSH web profile (`0.3.0-rc.4`, temporary `DSH_HOME` and temporary workspace) and driven through the real Web Host API with two live sessions. All five tools were invoked successfully. The live run confirmed claim/conflict/guard denial (the blocked `write` did not create its file), `WAIT_TIMEOUT`, `block` resolving to `GRANTED` after release, a parked root session woken by a real `followup` whose new turn called `claim_accept` and received `GRANTED`, persisted state ownership, `claim_wait_cancel` producing no later wake turn, and a write allowed after release. The cold `resolveAgent` wake fallback, non-conflict guard modes, editor-tool guard names, wake-failure rollback, and subagent park rejection remain covered by the unit/mocked suite rather than the live run.

Later on 2026-12-19, after user confirmation, the same bundle was installed into the real `desktop` profile with `plugin_manager install_bundle` (`application: applied`). The five `claim_*` tools appeared in the installing session immediately; `claim_list` returned `status:"OK"` with workspace root `D:\Unity Projects\OneDeck` and `guardMode:"conflict"`. The install emitted only a pre-existing `onedeck-unity-mcp` warning (`ECONNREFUSED 127.0.0.1:8080`), unrelated to this bundle. A separate new-session smoke after installation was not run.

## Development

Tests use Node's built-in test runner and need no install:

```
node --test tools/dsh-claim-broker/tests/broker.test.js tools/dsh-claim-broker/tests/plugin.test.js
```

`tests/broker.test.js` covers path normalization and overlap, exclusive claims, extension and `HOLDING_CLAIM`, FIFO queueing, block timeout/cancel/abort, park/offer/accept, wake failure and expiry fallback, subagent parking rejection, drop/dispose, guard modes, apply_patch parsing, host lock/persistence diagnostics, and legacy reads. `tests/plugin.test.js` mocks DSH's tool registry and agent/session services to cover `apply`, tool schema registration, guard wiring, park wake via `followup`, flush, and cold-session `resolveAgent` fallback. The live runtime evidence and its limits are in the Verification section and `plans/plan-claim-broker-2026-12-19.md`.
