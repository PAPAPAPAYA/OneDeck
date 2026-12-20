# Claim Broker

Claim Broker lets several DSH sessions coordinate edits in one workspace without hand-polling `.agent_registry/*.md` files.

## What you get

- **Five tools:** `claim_acquire`, `claim_release`, `claim_wait_cancel`, `claim_list`, and `claim_accept`.
- **Exclusive claims** for workspace files/directories and the single Unity Editor slot. A directory claim covers its subtree.
- **Two ways to wait without polling.** `wait: { mode: "block" }` keeps the tool call pending until grant or timeout (120 s default, 600 s max). `wait: { mode: "park" }` queues the root session, returns `QUEUED`, lets the turn end, and wakes the session with a `claim-broker` followup when resources are free; the woken session accepts the offer with `claim_accept`.
- **FIFO fairness.** Earlier waiters keep their place. A session holding a claim must release it before queueing for a bigger set, which removes hold-and-wait deadlocks.
- **Write guard.** In the default `conflict` mode, DSH `write`, `edit`, and `apply_patch` calls touching another session's claim are denied before they run. Configured Unity Editor MCP tools are guarded as one editor slot. `audit` only logs; `strict` also requires your own claim; `off` disables checks.
- **Safe wake failure.** If a parked session cannot be resolved or a followup cannot be admitted, its offer is rolled back and the next waiter is offered the resources.

## Typical use

```
claim_acquire({ task: "Fix card layout", files: ["Assets/Scripts/UXPrototype/CardView.cs"], editor: ["execute_code"] })
```

If resources are busy, queue in the same call:

```
claim_acquire({ task: "Fix card layout", files: ["Assets/Scripts/UXPrototype/CardView.cs"], wait: { mode: "block", timeoutSeconds: 300 } })
```

For a root session that should free its turn while waiting:

```
claim_acquire({ task: "Fix card layout", files: ["Assets/Scripts/UXPrototype/CardView.cs"], wait: { mode: "park", expiresInSeconds: 1800 } })
```

After `GRANTED`, re-read the files before editing. On completion or abort call `claim_release()`. If a tool returns `CONFLICT`, do not write that path; queue with a wait, choose other work, or report the conflict to the user.

## Boundaries

- Same DSH Host and workspace only. A second Host gets `BROKER_INACTIVE` while the first holds the workspace lock.
- Claims live in Host memory. Persisted state and audit logs under `.agent_registry/broker/` are diagnostics only; a restart clears claims and waiters.
- Subagents are separate owners and cannot `park`; they may use `block`.
- The guard is cooperative. It does not cover `pwsh`, `run_code`, `cua_run_code`, direct filesystem calls, external editors, unknown MCP tools, or other Hosts. Do not bypass a conflict through them.
- Legacy markdown claims are listed read-only as `legacyClaims`; they are not enforced or waited on.
- This version targets DSH Desktop `0.3.0-rc.4`.

Full manual: [README.md](README.md). Repository guide: `docs/ClaimBroker.md`.
