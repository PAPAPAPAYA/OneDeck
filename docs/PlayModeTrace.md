# Play Mode Trace

`PlayModeTrace` is an always-on flight recorder for Play Mode. It is independent of the TestManager log switches and of `TestManager.TestRunSilence`: switching every TestManager log on is not required to get a timeline from a failed run.

## Where the files are

Each Play Mode session writes one folder:

```
CombatLogs/PlayMode/Play_<yyyyMMdd_HHmmss_fff>/
	trace.log    timeline, one event per line
	errors.txt   unabridged error text and stack traces
```

`PlayModeTrace.SessionDirectory` exposes the active folder for the current run. The newest 20 `Play_*` folders are kept; older ones are removed when the next session starts. The trace does not use the TestManager switches, so there is nothing to enable in the Inspector.

## What it records

- Session start metadata: local timestamp, Unity version, platform, editor/batch/player mode, test-runner mode, test name when available, run seed.
- `test-settings`: autoReveal, autoSpace, seed override, animation speed, enemy-deck / meta sandbox toggles.
- `run-seed` whenever a run seed is generated.
- `phase-enter` for Shop, Combat and Result, with the session number.
- `combat-start`: session, combat seed, override flag, player/enemy deck and card counts, run seed.
- `reveal`: card instance, card type ID, side, round, round/total reveal counters, deck remainder.
- `effect-trigger`: every allowed or blocked EffectChainManager gate check, with card/effect instance IDs, effect ID, chain, depth, open-chain count and block reason.
- `effect-skipped`: cost failure and consecutive-self skips.
- `combat-finished`, `combat-result`, `force-conclude`.
- `anomaly`: global/per-round budget caps, arrangement-cycle trips, chain-depth limit.
- `error`: every Unity Error, Assert and Exception while a session is open, with a pointer to `errors.txt`.
- `session-end`: close reason, elapsed seconds, error count.

Every `trace.log` line begins with `t=+<seconds>s`, frame, current phase and combat session. String values are quoted and escaped. Writes are flushed per line so the prefix survives a crash.

`errors.txt` is written regardless of log switches and contains the complete message, stack trace, frame and timestamp. `trace.log` keeps a shortened message plus `stackTop` and `details="errors.txt#N"` so the timeline stays readable.

## How to use it after a failed run

1. Open the newest `CombatLogs/PlayMode/Play_*` folder.
2. Read `errors.txt` first when it is non-empty.
3. Search `trace.log` for `anomaly`, `combat-finished`, `combat-result`, `effect-trigger result=blocked`, then inspect the surrounding `reveal` and `effect-trigger` lines.
4. Use the `combat-start` seed with `TestManager.overrideCombatSeed` to retry the same combat. Existing `CombatLogs/Seed_*.txt` and `CombatLogs/DeterminismDigest_*.txt` files remain the deterministic replay evidence.

## What it intentionally does not replace

This is a logic timeline, not a profiler. It does not log per-frame animation state, shop board generation, or every legacy diagnostic category; keep TestManager switches off for bulk runs and turn on a specific bucket only while investigating that system. Writing is synchronous on the gameplay thread, but bounded to key transitions, reveals, gate checks and errors rather than per-frame updates.
