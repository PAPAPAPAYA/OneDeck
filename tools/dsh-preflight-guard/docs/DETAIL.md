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
| `compress.*` | `compress` | Empty/non-string-without-bounds `content`, copied `[stale compress ...]` or `[Compressed — stale pair retired ...]` placeholders, reversed bounds (`m00190–m00185`), ranges self-described as `already folded/distilled into bN` (refs retired by bili), payloads with zero ref headers, batches where every block lacks a ref header or a non-empty summary below it (`compress.no-valid-entries`; text after the refs on the header line is topic only — bili 0.1.219 `parseLineEntry` reads the summary only from lines after the first newline, so a same-line-only summary is invalid exactly like bili's `missing summary after the refs header line`), any block summary over `compressMaxSummaryChars` (default 20,000, aligned with bili's default `maxSummaryLength`; extra `summaryMaxChars` arg is not accepted by bili's exposed schema and cannot bypass the check), and summaries under `compressMinSummaryChars` (`compress.summary-too-short`: a single-entry batch needs one summary at/above the floor; a multi-entry batch may keep individual blocks short but all summaries combined must reach the floor) |
| `pwsh.*` | `pwsh` | Command length over 30,000 chars (`spawn ENAMETOOLONG` zone), `<<` outside strings/comments/here-strings, statement-level `foreach (...) { ... }` piped directly to `\|` outside `$()`/`$x =`, `\"` inside a PowerShell double-quoted string, comma-separated `Get-ChildItem -Filter` values |
| `unity.kill-*` | `pwsh` | Killing Unity (`Stop-Process`/`kill`/`taskkill`) when another session holds an `editor` claim or an `Assets`/`Packages`/`ProjectSettings`/root claim, or when this session holds no `editor` claim (reads `.agent_registry/broker/state.json`; fails open when broker state is absent) |
| `unity.*` (batch) | `pwsh` | `-logFile` into `Temp\` / `%TEMP%` (Unity recreates `Temp/` at startup), direct `& Unity.exe ... -batchmode` calls that contain no `Start-Process` anywhere in the command (the rule checks only for the absence of `Start-Process`, not for `-Wait`), `Start-Process -ArgumentList @(...)` literal items containing spaces (PowerShell joins without re-quoting) |
| `mcp.*` | `pwsh`, `write`, `edit`, `apply_patch`, `create_script` | Executing hand-rolled HTTP loops against `127.0.0.1:8080/mcp` or importing/running `unity_mcp`/`dsh_unity_mcp`/`unity_ops`/`mcp_call.py` helpers; writing `.py`/`.ps1` scripts that implement MCP-session HTTP loops; writing `TempMcpBootstrap.cs` / `TempOneDeckMcpHttpStart.cs` at any path in the workspace (not just `Assets/`); `EditorApplication.Exit(...)` inside `execute_code` (`unity.execute-code-exit`) |
| `fs.scratch-*` | `write`, `edit` | Writing script files (`.py`, `.ps1`, `.sh`, `.bat`, `.cmd`, `.mjs`, `.cjs`) into `Library/` or `.py` files into the workspace root |
| `path.not-found` | `read`, `edit`, `grep` | Paths that live-`statSync` as `ENOENT` (never blocks permission or transient errors). Returns up to 5 ranked existing candidates by basename/stem/token overlap from `Assets`, `docs`, `plans`, `tools`, `Packages`, `server`, `.agents` |
| `unity.api-*` / `unity.game-event-listener-*` / `unity.safety-checks-*` / `unity.execute-code-exit` | `execute_code` and any `*__execute_code` alias (e.g. `mcp__unity__execute_code`) | Verified nonexistent APIs with verified replacements, e.g. `UnityEditorInternal.InternalEditorUtility`, `AssetDatabase.IsAssetImportWorkerProcess()`, `EditorApplication.isUpdating` / `isCompiling`, `AssetDatabase.isCompilingAssetImport`, `EditorSceneManager.GetSceneManager(`, `System.Reflection.Static`, `DefaultNamespace.GameEventListener`; `EditorApplication.Exit(...)` (kills the interactive editor); destructive calls (`AssetDatabase.DeleteAsset` / `File.Delete` / `Process.Start`) when `safety_checks` is on |
| `claim.*` | `claim_acquire` | `task` after whitespace normalization outside 1..120 chars, more than 64 `files`, empty `editor` label |
| `fs.script-cs-rewrite` | `pwsh` | PowerShell `Set-Content`/`Out-File`/`Add-Content`/`[IO.File]::WriteAllText`/`AppendAllText` targeting a `.cs` file (`.cs.meta` and non-`.cs` outputs allowed), or inline Python (`python -c` / here-string) writing `.cs` via `open(...'.cs...', 'w')` / `Path(...'.cs').write_text(...)`. Before matching write sinks, also expands same-command `$var` / `${var}` scalar assignments (`$p = "....cs"` single-quoted, double-quoted, or unquoted; last assignment wins) whose RHS ends in `.cs`, replacing variable tokens with single-quoted literals using prefix-safe token replacement (`$p` never rewrites `$path`); both original and expanded text are matched against both write-sink regexes. Use DSH `edit`/`apply_patch` for C# changes; dedicated formatting-only scripts are a separate commit concern. |
| `pwsh.select-string-recurse` | `pwsh` | `Select-String` (or `sls`) with `-Recurse` — PowerShell has no `-Recurse` parameter on `Select-String` (deterministic `ParameterBindingException`). Use DSH `grep` (`{ pattern, path, include }`). Valid pipelines (`Get-ChildItem ... -Recurse \| Select-String`) and quoted `'Recurse'` literals are allowed. |
| `unity.save-scenes-before-tests`, `unity.refresh-before-tests` | `mcp__unity__run_tests` | Per-session in-memory state (`sessionId` required, missing fails open): blocks `run_tests` when no scene save (`manage_scene action=save` or `SaveScene(` in `execute_code` code text — `SaveOpenScenes(` deliberately does NOT count) was recorded for this session, and after each non-`clear_stuck` `run_tests` (tests can dirty scenes); blocks `run_tests` when an `Assets/**.cs` edit (`edit`, `write`, `apply_patch`, `create_script`, `script_apply_edits`, `apply_text_edits`, `delete_script`, `manage_script` create/delete) passed the guard and was not followed by `refresh_unity` (`scope !== 'assets'`) or `AssetDatabase.Refresh(` in `execute_code`. **Exemption**: `run_tests` with `clear_stuck: true` (strict boolean `true`; `false` does not bypass) bypasses both preconditions and is state-neutral (`applySuccess` leaves `savedScenes` and `dirtyCs` untouched), because it only clears orphaned job records, runs zero tests, and must remain callable when scenes cannot be saved or assemblies refreshed. State updates run pre-execution for calls that pass all guards (blocked calls never set flags): a textual `SaveScene(` match sets `savedScenes=true` even if the editor call later fails. Hints teach named-scene saving only (`EditorSceneManager.SaveScene(s)` on scenes with `s.isDirty && !string.IsNullOrEmpty(s.path)`): never call `SaveOpenScenes()` (and never leave untitled `scene.path == ""` scenes open) because untitled Save-As dialogs pop and block main thread; remove confirmed untitled scenes via `EditorSceneManager.CloseScene(s, true)` after opening `Assets/Scenes/GameScene.unity` (`OpenSceneMode.Additive`) if it is the only scene. Modal recovery order when a modal is ALREADY open: close dialog first (`python -X utf8 tools/scripts/close_unity_save_modal.py` or human Cancel; `--dry-run` inspects only) because `clear_stuck` also runs on Unity main thread, then `run_tests({ clear_stuck: true })`, then save named scenes, then `run_tests`. Bounded FIFO map of 256 sessions (evicted in insertion order; `get` does not refresh recency); resets on plugin hot-reload (safe direction: `savedScenes=false`). |

## Safety properties

- Fail-open on internal exceptions: any error inside the guard is caught, logged once per error signature via
	`console.warn('[preflight-guard]', ...)`, and the tool call proceeds.
- Shell masking is quote-, here-string-, and comment-aware so payloads inside `@'...'@` or `#` comments never trigger
	PowerShell syntax checks (command length still uses raw text because Windows command-line limits see raw text).
- Path existence uses live `fs.statSync` on every call (never a cached index) and blocks only `ENOENT`; caching is
	limited to fuzzy suggestion candidates (15 s TTL, 80 ms / 20,000-entry walk budget).
- `compress` summary length checks use the guard's own `compressMaxSummaryChars` / `compressMinSummaryChars` config
	(a top-level `summaryMaxChars` arg is ignored — bili's exposed schema only accepts `content`). The minimum rule
	mirrors bili `minSummaryLength`: a single-entry batch is rejected when its summary sits below the floor, and a
	multi-entry batch may keep individual summaries short but is rejected when all summaries combined stay below it.

## Configuration

Optional `config` on the plugin row (via Cordis loader overlay — never edit `cordis.patch.yml` to pass values,
overrides belong in user patch layers):

- `enabled` (boolean, default `true`): master switch.
- `rules` (object of rule-family booleans, all default `true`): `compress`, `pwshSyntax`, `unityKill`, `unityBatch`,
	`handRolledMcp`, `scratchHygiene`, `pathHints`, `unityApiPreflight`, `claimArgs`, `sourceRewrite`, `searchHygiene`,
	`unityTestGuards`.
- `compressMinSummaryChars` (default `50`, aligned with bili `minSummaryLength`; `0` disables the minimum check; non-numeric / NaN / negative values fall back to `50`), `compressMaxSummaryChars` (default `20000`).
- `pwshMaxCommandChars` (default `30000`).
- `pathHintMaxResults` (default `5`), `pathHintBudgetMs` (default `80`), `pathHintCacheTtlMs` (default `15000`).
- `workspaceRoot` (string, default auto-detected by walking up at most 12 directory levels from the session `cwd` looking for `.git` / `AGENTS.md`; falls back to the explicit `workspaceRoot` or the `cwd` itself).

## Deliberately not preflighted

Two bili-side compress rejections are intentionally NOT mirrored here because they depend on session state the
guard never receives (only `toolName` / `args` / `sessionId` / `cwd`):

- `minCompressRange`: bili refuses source ranges under 5,000 characters — the guard cannot know a range's
	uncompressed character count from `startId`/`endId` refs alone.
- Net-shrink refusal: bili recomputes character/token totals and refuses folds that would grow the context; the
	guard has no access to that data, so a preflight estimate would be guesswork, violating the deterministic-only
	mandate above.

Both stay monitor-only (OPEN-2 in `docs/TokenEfficiencyOptimization.md`); re-evaluate only when either pattern
recurs >= 5 times within 14 days.

## Tests

Run with Node >= 20 (no Unity or DSH restart needed; verified on Node v24.17.0, 24/24 passing):

```
npm --prefix tools/dsh-preflight-guard test
```
