# Plan: DSH claim broker for parallel sessions

> Status: implemented
> Evidence: 6b6242c4 (onedeck-dsh-claim-broker bundle live in profile)

Date: 2026-12-19. Owner: lead session (`20261219-094405-dsh-claim-broker` claim).
原状态: implemented in `tools/dsh-claim-broker/`; 18 unit tests passing; isolated DSH runtime verification passed (see Verification); installed and enabled in the real desktop profile on 2026-12-19 after user confirmation.

## Problem

A DSH session often finds that another session has claimed a file or a Unity Editor operation. Today a human must watch the other session, notice when its markdown claim is released, and tell the waiting session to continue. The manual `.agent_registry/*.md` convention is advisory and has no event or wake mechanism, and its "never block-wait by polling" rule means the waiting never becomes automatic.

The user explicitly authorized implementation ("修改代码，开始实现") after reviewing the v1 design. They prefer a self-built plugin and a thorough broker rather than an external off-the-shelf plugin.

## Scope

Created or changed:

- `tools/dsh-claim-broker/` — local Host-only DSH bundle.
	- `package.json`, `cordis.patch.yml`, `icon.svg`, `locale/en.json`, `locale/zh.json`
	- `index.js` — DSH Host adapter (tools, guard, wake, lifecycle).
	- `lib/broker.js` — dependency-free in-memory broker, state machine, persistence diagnostics, legacy reader.
	- `tests/broker.test.js`, `tests/plugin.test.js` — Node built-in test suites.
	- `README.md`, `docs/DETAIL.md` — bundle documentation.
- `docs/ClaimBroker.md` — full operator guide.
- `docs/AgentRegistry.md` — new primary contract plus legacy fallback.
- `AGENTS.md` — condensed operational rule (section `Parallel Session Coordination (claim broker)`).
- This plan.

No Unity code, assets, scenes, or runtime gameplay paths are touched.

## Decisions (v1)

1. **Host-only, one process, per workspace.** A broker is created lazily on the first claim tool call for the nearest ancestor containing `.agent_registry/`, else nearest Git root, else session cwd. Each workspace broker is in-memory authority. `.agent_registry/broker/state.json`, `audit.jsonl`, and `host.lock` are diagnostics/lock only; persisted state is never reloaded as ownership truth.
2. **One Host owns a workspace.** `host.lock` uses exclusive create with `{pid, instanceId, startedAt}`. A live lock from another Host makes this broker inactive (`BROKER_INACTIVE`) rather than coordinating across processes. A dead-PID or same-PID lock is replaced.
3. **Session ownership.** Claims belong to one DSH session id. Subagents are separate owners; no parent/child sharing. A session has one active claim: a flat bundle of files/directories plus an editor label set.
4. **Resource model.** File claims conflict by path coverage (directory covers subtree, `.` covers all, Windows case-insensitive, `/` normalized). Any non-empty editor claim conflicts with any other editor claim (single global Unity Editor slot). One claim is all-or-nothing; free extension mutates the same claim. A blocked extension returns `HOLDING_CLAIM`: release first, then acquire the union with wait. This outlaws hold-and-wait deadlocks.
5. **Queueing.** Waiters hold no claim. Sequence order is FIFO and no-barging: earlier overlapping waiters stay ahead of later waiters and no-wait requests. On release, the first eligible waiter is advanced: `block` resolves its pending call with the grant; `park` becomes an OFFERED reservation, blocks later conflicting claims/writes, and waits for `claim_accept`. OFFERED expires after 120 seconds; the next waiter is advanced.
6. **Block wait.** `claim_acquire({wait:{mode:"block", timeoutSeconds}})` stays pending. Default 120 s, range 1..600 s. Queue entry is removed on timeout, caller cancel, tool signal abort, or owner disposal. It is available to root sessions and subagents.
7. **Park wait.** Root session only: `wait:{mode:"park", expiresInSeconds}` returns `QUEUED` immediately; the session ends its turn normally. On release the broker moves it to OFFERED and sends `agent.followup` with a user-role text message whose source is `{kind:"claim-broker", form:"notice", reason:"offer", waiterId}`. A followup wakes an idle agent or queues the next turn for a running one. Subagents must not park (their turn is disposed on return); they receive `CLAIM_UNSUPPORTED_PARK`.
8. **Wake path.** `ctx.agents.get(sessionId)` first; if absent call `ctx.sessionController.resolveAgent(sessionId)` (ordinary persisted session resume), then `agent.followup(message)` and `await ctx.sessions.flush(agent.session)`. Flush false/failure is logged but does not roll back an admitted followup. If resolve or followup fails, the offer expires with `wake_failed` and the next waiter is offered. No claim is granted without an accepted offer or a block grant.
9. **Lifecycle cleanup.** Claims end on explicit `claim_release`, `agent/disposed` for that session, or Host process exit/plugin dispose. Waiters are canceled on owner disposal. There is no active-claim TTL/heartbeat/preemption/force release in v1; a stuck or crashed session can hold until agent disposal or Host restart.
10. **Guard.** One synchronous `ctx.tools.guard` callback (deny by returned reason string) checks only supported DSH tool names/args: `write`/`edit` `file_path`; `apply_patch` paths from Add/Update/Delete/Move headers; configured editor MCP tool names as the single editor slot. Default `guardMode: "conflict"` denies if another session's claim or OFFERED reservation covers the target. `strict` additionally requires own coverage; `audit` logs `guard_would_deny` only; `off` disables checks. `editorTools` is configurable with the observed Unity MCP names as default. No pre-execute hook is required; the guard is the monotonic enforcement point. Uncovered channels are explicit: `pwsh`, `run_code`, `cua_run_code`, direct filesystem code, external editors, unknown MCP names, other Hosts.
11. **Legacy compatibility.** Existing `.md` claims are read-only `legacyClaims` in `claim_list`. They are not broker claims: no conflict/queue/guard effect, never modified or deleted. When broker tools are present, new work uses only broker tools; when they are absent (other harnesses, plugin disabled), the old markdown protocol in `docs/AgentRegistry.md` is the fallback. No markdown projection is generated; broker state replaces the live registry.
12. **No merge/pending-write path.** After a grant, the session re-reads and writes. No auto-merge, no pre-staged content, no three-way merge. This avoids external writers changing files outside an agent turn.

## Tool surface

- `claim_acquire({task, files, editor, wait})` — returns GRANTED/CONFLICT/HOLDING_CLAIM/ALREADY_WAITING/QUEUED (or resolves after blocking with GRANTED/WAIT_TIMEOUT/WAIT_CANCELED).
- `claim_release({claimId?})` — RELEASED/NO_CLAIM/NOT_OWNER.
- `claim_wait_cancel({waiterId?})` — WAIT_CANCELED/NO_WAITER/NOT_OWNER.
- `claim_accept({waiterId?})` — GRANTED/NO_OFFER/NOT_OWNER/WAIT_NOT_OFFERED/HOLDING_CLAIM/CONFLICT.
- `claim_list({mineOnly?})` — OK with workspaceRoot, epoch, now, guardMode, claims, waiters, legacyClaims.

Raw `ToolDefinition` objects are registered (zero imports from DSH). `parameters` is a JSON Schema subset with root `additionalProperties:false`; `output.schema` is `{type:"object",additionalProperties:true}` and `render` returns text content blocks. `host: "independent"` so no host-target parameter is required. All five are validated by the fake-ctx `apply` test against the 0.3.0-rc.4 raw definition shape.

## State machine invariants

- claims: at most one per owner; claimId `claim-<8 hex>`; seq ordering by createdAt/claimId stable.
- waiters: at most one queued/offered request per owner; seq monotonic; waiting holds nothing; waiting blocks only through no-barging reservation in queue ordering; offered blocks conflicting grants and guards.
- `_drain()` loops waiters by seq: an OFFERED waiter stops the drain; a WAITING waiter gets granted only if no active claim or earlier waiter blocks it. For block, resolves Promise and grants; for park, state OFFERED, sets offer timer 120 s and sends wake. On `_sendWake` `.then`: ok logs wake_sent; failure logs wake_failed then `_expireOffer(reason='wake_failed')` then drain next. Offer expiry/failed wake notify the parked session best-effort with `reason:"expired"` (except wake_failed).
- `_expireOffer` removes waiter, cleans timers/signals, persists, logs; then drains.
- `release` only owner; `waitCancel` owner; `accept` owner and only OFFERED; `dropOwner` deletes claims/waiters for owner and drains.
- `dispose` resolves pending block waiters with WAIT_CANCELED, clears maps/timers, persists empty snapshot if active, releases owned lock file. `ctx.effect` cleanup unregisters tools/guard, disposes brokers; `agent/disposed` event calls dropOwner.

## Persistence/audit details

- state path `.agent_registry/broker/state.json` has epoch, pid, instanceId, savedAt, claims/waiters snapshot; write via temp file + rename. It is diagnostic. `audit.jsonl` appends single-line JSON records. io errors recorded in `ioError`/console warn, never crash a tool.
- Snapshot path respects optional constructor options for tests; production uses defaults. Temp files under `.agent_registry/broker/` are ignored along with parent `.agent_registry/`.

## Verification

Unit tests (Node v24.14.1):

```
node --test tools/dsh-claim-broker/tests/broker.test.js tools/dsh-claim-broker/tests/plugin.test.js
```

Current result: 18 tests, 18 pass. Coverage list is in `docs/ClaimBroker.md` Development and in test names.

Runtime smoke (2026-12-19, isolated temporary `DSH_HOME` + `claimverifyweb` profile copied from the web template, packaged DSH `0.3.0-rc.4`, fresh temp workspace, two live root sessions A/B in one Host, real Web Host `/api/session/*` API and model): **PASSED**.

1. The bundle installed and loaded in a real session. All five tools were invoked successfully; `claim_list` returned `status:"OK"`, `guardMode:"conflict"`, and the expected workspace root.
2. A `claim_acquire` for `runtime-check.txt` returned `GRANTED` (`claim-a958b332`). B without wait got `CONFLICT` with A as blocker. B's actual `write` tool call was denied by the real guard with `[CLAIM_CONFLICT] write targets runtime-check.txt...`; the file was not created.
3. B `wait:{mode:"block",timeoutSeconds:3}` returned `WAIT_TIMEOUT` (`waitedSeconds:3`) and the waiter was removed. In a second scenario A held `runtime-block.txt`, B called `block` with 60 s, A released after about 2 s, and B's pending call resolved `GRANTED` (`waitedSeconds:3`) without a followup; persisted ownership moved to B.
4. B `wait:{mode:"park",expiresInSeconds:300}` returned `QUEUED` (`wait-5da792db`) and its turn ended. A `claim_release` caused a real `followup`; B started a new turn containing a `claim-broker` user message, called `claim_accept({waiterId})`, and received `GRANTED` (`claim-875fa817`). `state.json` attributed the claim to B. After B released, its next actual `write` succeeded and produced the expected file content.
5. A held `runtime-cancel.txt`; B parked, then B `claim_wait_cancel` returned `WAIT_CANCELED`; A released and no later B events or wake turn appeared for 2.5 s. Broker state ended with empty claims and waiters.
6. Live-tested paths: tool load, claim/conflict, guard conflict denial, block timeout, block grant after release, park/followup/accept, state ownership, post-release write, park cancel. Unit/mocked only: cold-session `resolveAgent` fallback (the live sessions stayed resident), guard `audit`/`strict`/`off` modes, editor-tool mappings, wake-failure rollback, and subagent park rejection. Second-Host lock contention is also unit-only.
7. Cleanup (isolated smoke only): test server stopped, temporary `DSH_HOME`, test profiles, and test workspace removed; at that point the real desktop profile had not been installed or patched by this work. The earlier real-home `claimverify`/`claimverifyweb` profiles created during setup were removed.

Desktop installation (2026-12-19, after user confirmation):

- `plugin_manager install_bundle` on `D:\Unity Projects\OneDeck\tools\dsh-claim-broker` returned `stage:"enable"`, `enabled:true`, `application:"applied"`, version `0.1.0`. The only warning was the pre-existing `onedeck-unity-mcp` connection failure to `127.0.0.1:8080` (`ECONNREFUSED`), unrelated to this bundle.
- In the installing session the five `claim_*` tools appeared immediately. `claim_list` returned `status:"OK"`, workspace root `D:\Unity Projects\OneDeck`, `guardMode:"conflict"`, and no active claims; `claim_acquire` granted `claim-b0027757` for the installation bookkeeping scope. This confirms the installed bundle is live. A separate new-session smoke after installation was not run.

## Rollout

1. Land files and docs; unit tests green. Done.
2. Install bundle in the real desktop profile only after isolated checks and user-visible confirmation; start with `guardMode: "conflict"` for new tasks. Done 2026-12-19.
3. All new DSH sessions use broker tools per AGENTS.md. Non-DSH harnesses use legacy markdown fallback.
4. If tool name coverage misses real Unity MCP calls, update `editorTools` in config; known observer names list came from this workspace.
5. Collect audit log for a few days; consider `strict` only if voluntary claims prove reliable. No auto-migration of old markdown.

## Known risks / questions

- DSH plugin API is pre-stable; target 0.3.0-rc.4 only. Must repeat smoke after DSH upgrades.
- Live wake was verified in the web Host with a resident root agent: after the park turn ended, `followup` started a new turn that called `claim_accept`. The cold-session `sessionController.resolveAgent` fallback is still covered by mocks only; recheck after DSH upgrades or when trying profiles whose idle sessions are unloaded.
- `ctx.sessions.flush` was exercised live; a false/failed flush is still logged rather than rolled back by design.
- `source.kind = "claim-broker"` is a plugin-defined source; DSH consumers fall through unknowns but transcript rendering may vary.
- Cross-host coordination, unguarded shell paths, and stuck active claims are deliberate v1 non-goals. Secondary concerns such as strict-mode ergonomics depend on real sessions.
