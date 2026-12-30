# OneDeck Preflight Guard

Host-only Cordis bundle (`onedeck-dsh-preflight-guard`) that registers one synchronous `ctx.tools.guard` hook.
It blocks only calls that are deterministically broken or violate a load-bearing safety rule, and every block
returns a self-contained correction so the model can fix the call in its very next tool call.

## Why this exists

Measured on 2026-12-26/27 across ~6,011 tool calls: 109 `isError` results plus 119 non-zero `pwsh` exits, dominated by
repeating mechanical mistakes (bash heredocs and `\"` in PowerShell, `compress` placeholder/format errors and
20,000-char summary cap circuit-breaker loops, hand-rolled `127.0.0.1:8080/mcp` HTTP scripts that time out client-side
while C# keeps running, `Stop-Process` kills of a shared editor from `pwsh` bypassing the claim broker, Unity batchmode
`-ArgumentList` quote loss and `Temp\` `-logFile` self-deletion, guessed `read`/`grep` paths, and nonexistent
`execute_code` Unity APIs).

## Rules

| Rule id prefix | Applies to | What it blocks |
|---|---|---|
| `compress.*` | `compress` | Empty/non-string-without-bounds `content`, copied `[stale compress ...]` or `[Compressed — stale pair retired ...]` placeholders, reversed bounds (`m00190–m00185`), ranges self-described as `already folded/distilled into bN` (refs retired by bili), payloads with zero ref headers, any block summary over `compressMaxSummaryChars` (default 20,000 = bili hard `maxSummaryLength`; extra `summaryMaxChars` arg is not accepted by bili's exposed schema and cannot bypass the check) |
| `pwsh.*` | `pwsh` | Command length over 30,000 chars (`spawn ENAMETOOLONG` zone), `<<` outside strings/comments/here-strings, statement-level `foreach (...) { ... }` piped directly to `\|` outside `$()`/`$x =`, `\"` inside a PowerShell double-quoted string, comma-separated `Get-ChildItem -Filter` values |
| `unity.kill-*` | `pwsh` | Killing Unity (`Stop-Process`/`kill`/`taskkill`) when another session holds an `editor` claim or an `Assets`/`Packages`/`ProjectSettings`/root claim, or when this session holds no `editor` claim (reads `.agent_registry/broker/state.json`; fails open when broker state is absent) |
| `unity.*` (batch) | `pwsh` | `-logFile` into `Temp\` / `%TEMP%` (Unity recreates `Temp/` at startup), direct `& Unity.exe -batchmode` without `Start-Process -Wait`, `Start-Process -ArgumentList @(...)` literal items containing spaces (PowerShell joins without re-quoting) |
| `mcp.*` | `pwsh`, `write`, `edit`, `apply_patch`, `create_script` | Executing hand-rolled HTTP loops against `127.0.0.1:8080/mcp` or importing/running `unity_mcp`/`dsh_unity_mcp`/`unity_ops`/`mcp_call.py` helpers; writing `.py`/`.ps1` scripts that implement MCP-session HTTP loops; writing `TempMcpBootstrap.cs` / `TempOneDeckMcpHttpStart.cs` into `Assets/`; `EditorApplication.Exit(...)` inside `execute_code` |
| `fs.scratch-*` | `write`, `edit` | Writing script files (`.py`, `.ps1`, `.sh`, `.bat`, `.cmd`, `.mjs`, `.cjs`) into `Library/` or `.py` files into the workspace root |
| `path.not-found` | `read`, `edit`, `grep` | Paths that live-`statSync` as `ENOENT` (never blocks permission or transient errors). Returns up to 5 ranked existing candidates by basename/stem/token overlap from `Assets`, `docs`, `plans`, `tools`, `Packages`, `server`, `.agents` |
| `unity.api-*` / `unity.game-event-listener-*` / `unity.safety-checks-*` | `mcp__unity__execute_code` | Verified nonexistent APIs with verified replacements (`UnityEditorInternal.InternalEditorUtility`, `AssetDatabase.IsAssetImportWorkerProcess()`, `EditorApplication.isUpdating`, `EditorApplication.isCompiling`, `DefaultNamespace.GameEventListener`), destructive calls when `safety_checks` is on |
| `claim.*` | `claim_acquire` | `task` after whitespace normalization outside 1..120 chars, more than 64 `files`, empty `editor` label |
| `fs.script-cs-rewrite` | `pwsh` | PowerShell `Set-Content`/`Out-File`/`Add-Content`/`[IO.File]::WriteAllText` targeting a `.cs` file (`.cs.meta` and non-`.cs` outputs allowed), or inline Python (`python -c` / here-string) writing `.cs` via `open(...'.cs...', 'w')` / `Path(...'.cs').write_text(...)`. Use DSH `edit`/`apply_patch` for C# changes; dedicated formatting-only scripts are a separate commit concern. |
| `pwsh.select-string-recurse` | `pwsh` | `Select-String` (or `sls`) with `-Recurse` — PowerShell has no `-Recurse` parameter on `Select-String` (deterministic `ParameterBindingException`). Use DSH `grep` (`{ pattern, path, include }`). Valid pipelines (`Get-ChildItem ... -Recurse \| Select-String`) and quoted `'Recurse'` literals are allowed. |
| `unity.save-scenes-before-tests`, `unity.refresh-before-tests` | `mcp__unity__run_tests` | Per-session in-memory state (`sessionId` required, missing fails open): blocks `run_tests` when no scene save (`manage_scene action=save` or `SaveOpenScenes`/`SaveScene` in `execute_code`) was recorded for this session, and after each `run_tests` (tests can dirty scenes); blocks `run_tests` when an `Assets/**.cs` edit (`edit`, `write`, `apply_patch`, `create_script`, `script_apply_edits`, `apply_text_edits`, `delete_script`, `manage_script` create/delete) passed the guard and was not followed by `refresh_unity` (`scope !== 'assets'`) or `AssetDatabase.Refresh(` in `execute_code`. State updates run only for calls that pass all guards (blocked calls never set flags). Calls that pass preflight but fail later in the editor may cause one extra harmless `refresh_unity`. Bounded LRU of 256 sessions; resets on plugin hot-reload (safe direction: `savedScenes=false`). |

## Safety properties

- Fail-open on internal exceptions: any error inside the guard is caught, logged once per error signature via
	`console.warn('[preflight-guard]', ...)`, and the tool call proceeds.
- Shell masking is quote-, here-string-, and comment-aware so payloads inside `@'...'@` or `#` comments never trigger
	PowerShell syntax checks (command length still uses raw text because Windows command-line limits see raw text).
- Path existence uses live `fs.statSync` on every call (never a cached index) and blocks only `ENOENT`; caching is
	limited to fuzzy suggestion candidates (15 s TTL, 80 ms / 20,000-entry walk budget).
- `compress` length checks respect top-level `summaryMaxChars` and never flag `tooShort` (bili skips min-length checks
	when its minimum floor is already covered).

## Configuration

Optional `config` on the plugin row (via Cordis loader overlay — never edit `cordis.patch.yml` to pass values,
overrides belong in user patch layers):

- `enabled` (boolean, default `true`): master switch.
- `rules` (object of rule-family booleans, all default `true`): `compress`, `pwshSyntax`, `unityKill`, `unityBatch`,
	`handRolledMcp`, `scratchHygiene`, `pathHints`, `unityApiPreflight`, `claimArgs`, `sourceRewrite`, `searchHygiene`,
	`unityTestGuards`.
- `compressMinSummaryChars` (default `50`), `compressMaxSummaryChars` (default `20000`).
- `pwshMaxCommandChars` (default `30000`).
- `pathHintMaxResults` (default `5`), `pathHintBudgetMs` (default `80`), `pathHintCacheTtlMs` (default `15000`).
- `workspaceRoot` (string, default auto-detected from session `cwd` upward via `.git` / `AGENTS.md`).

## Tests

Run with Node >= 20 (no Unity or DSH restart needed):

```
node --test tools/dsh-preflight-guard/tests/*.test.js
```
