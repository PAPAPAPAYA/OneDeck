# Evidence Before Invoking

This page expands the **Verify before invoking** rule in `AGENTS.md`. It applies to the lead agent, subagents, and every task that reads project state or calls a tool.

## Evidence standard

A path, symbol, Unity API, tool name, or tool argument is evidence-backed only when the current session obtained it from:

- a `glob`, `grep`, or `read` result;
- a Unity reflection/docs result or an existing usage returned by `grep`;
- the live tool list, the tool schema, or a validation error that lists accepted values.

Recollection, a plausible directory layout, an earlier session, or another agent's unverified prose is not evidence. If a value is not evidence-backed, look it up before writing the call.

## Lookup by question

| Before using... | Required lookup |
|---|---|
| A file path | `glob` for the actual path, then `read` the file. Search code with `Assets/**/FileName.cs`, not a broad basename pattern. |
| A class, member, or file location | `grep` for the declaration or a call site, then read the surrounding lines. |
| A Unity API | Use `unity_reflect` / `unity_docs` when loaded; otherwise `grep` existing usages. Do not write a member name from memory. |
| A tool or tool argument | Check the live tool list and current schema. After a validation error, use only values listed by the schema or error. |
| A file about to be edited | Re-read it after the claim is granted, choose a unique minimal anchor, and keep the patch small. After `FS_AMBIGUOUS_EDIT` or `FS_PATCH_MISMATCH`, re-read and retry against current content. |
| A URL or web content | Use the exact URL returned by search. After `WEB_REDIRECT_BLOCKED`, retry the final URL directly. An HTTP 403 or 404 page is missing evidence, not a source. |
| An interpreter, library, or data shape | Resolve the interpreter with `(Get-Command python).Source`, print its version and module availability, and inspect a binary header before building arrays from it. |

## Two-strike stop rule

Count failures by verification class: not found, API/compile failure, unknown tool, schema validation, edit mismatch, assumed runtime/data error. A second attempt with a different guessed value is still a guess.

On the second failure in one class, stop changing guessed values. Switch to exhaustive discovery (`glob` wildcard, `grep` all definitions/usages, schema or enum, reflection, print the file header), or report `BLOCKED` with the tried value, the exact error, and what was verified.

## Task anchors

At the start of a task that touches existing code, keep a short anchor block in task notes or plan state. These are the only facts later commands may reuse without another lookup:

```text
Verified anchors:
- Paths: ...
- Symbols / APIs: ...
- Tools / runtime: ...
```

When dispatching a subagent, include only verified anchors and the task constraints:

```text
Verified anchors (from parent tool results): ...
Verify every other identifier in your own session. If a required tool or fact is unavailable, report BLOCKED with the exact error; do not guess a replacement.
```

## Shell and runtime checks

- Do not mix bash syntax into PowerShell: `python - <<'PY'` and `printf` are not PowerShell syntax. Use a temporary `.py` file or a valid PowerShell here-string piped to Python.
- Resolve the Python executable instead of hard-coding an install path. Print `sys.version` and check optional modules before relying on them; for example, Python 3.14 has no `audioop`.
- Set UTF-8 explicitly for Python text output: `python -X utf8`, or `$env:PYTHONIOENCODING='utf-8'` in the session. The Windows console default can be GBK.
- Inspect WAV headers (bit depth, channels, sample rate) before interpreting samples. Do not assume 16-bit PCM; the project audio assets include 24-bit WAVs.
- Before a batch transform, verify the shape and types on one sample. Keep numeric arrays and WAV headers typed correctly instead of guessing a dtype.

## Tool-call preflight cheat sheet (mechanical error prevention)

Since 2026-12-27 the DSH profile loads `onedeck-dsh-preflight-guard` (`tools/dsh-preflight-guard/`), a fail-open `ctx.tools.guard` plugin that blocks deterministic tool-call mistakes before execution and returns the exact fix in the error message. Rule table and config overrides (`enabled`, `rules.<family>`): `tools/dsh-preflight-guard/docs/DETAIL.md`. Do not fight the guard with obfuscation — fix the call pattern.

### `pwsh` (PowerShell, never bash)

- **No bash heredocs** (`python - <<'PY'` is a `ParserError` in PowerShell). Use either:
	- a single-quoted here-string piped to Python:
	```powershell
	@'
	import sys
	print("ok")
	'@ | python -X utf8 -
	```
	- or write the script to `.agent_workspace/scratch/<name>.py` with the `write` tool and run `python -X utf8 .agent_workspace/scratch/<name>.py`.
- **Long or quote-heavy code goes in a file**, never inline. Commands over 30,000 chars risk Windows `CreateProcess` 32,767-char limit (`spawn ENAMETOOLONG`) and are blocked by the guard.
- **Never escape double quotes with backslash (`\"`) inside `"..."`**: PowerShell does not use `\"`; backticks (`` `" ``) are PowerShell's escape, and here-strings `@'...'@` need no escaping at all.
- **Statement `foreach (...) { ... }` cannot pipe directly to `|`**: wrap in `$()` or assign to a variable first (`$rows = $(foreach (...) { ... }); $rows | Where-Object ...`).
- **`Get-ChildItem -Filter` takes one string**, not comma-separated patterns (`-Filter *.a,*.b` fails): use `-Include *.a,*.b` with `-Path`, or filter in a pipeline.
- **`Select-String` has no `-Recurse` parameter** (blocked by `pwsh.select-string-recurse`): use the DSH `grep` tool (`pattern`, `path`, `include`) for content search.
- **Never rewrite `.cs` files via Python `write_text`/`open(..., 'w')` or PowerShell `Set-Content`/`Out-File`** (blocked by `fs.script-cs-rewrite`): whole-file script rewrites convert CRLF to LF and cause whole-file diff churn. Use DSH `edit`/`apply_patch` (or a dedicated formatting-only commit when explicitly formatting).
- **Unity batch launch**: always use `Start-Process -FilePath $unity -ArgumentList $argString -Wait -PassThru` (pre-quote paths with spaces inside `$argString` as in `docs/InfinityBatchScan.md`), never bare `& Unity.exe -batchmode` without waiting and never `Start-Process -ArgumentList @("...path with space...")` array items unquoted.

### Unity safety and MCP hygiene

- **Never hand-roll HTTP to `127.0.0.1:8080/mcp`** or create/run `unity_mcp.py`, `dsh_unity_mcp.py`, `unity_ops.py`, `mcp_call.py`, `TempMcpBootstrap.cs`. Client-side HTTP timeouts do not cancel C# execution, and shared session-id files corrupt other sessions. Use the native `mcp__unity__*` tools (`execute_code`, `manage_editor`, `run_tests`, `get_test_job`, `read_console`, `refresh_unity`).
- **Never write scratch scripts into `Library/` or the repo root**: `Library/` is Unity's asset database cache (agents write helpers there, then another session cleans them mid-run; `.py` files there get imported/compiled). Scratch scripts live in `.agent_workspace/scratch/` (gitignored) or `%TEMP%`, and you clean your own scratch when done.
- **Never kill Unity from `pwsh`** (`Stop-Process`, `taskkill`) to get around a slow compile or another session's work. Check `claim_list` and `mcpforunity://editor/state` first. A hung/slow editor usually means an unbounded synchronous loop on the main thread or a compile modal — diagnose `Logs/` / `Editor.log` and coordinate claims instead of killing the process (killing loses unsaved scenes and other agents' work, and `Temp/` caches).
- **Never put `-logFile` in `Temp\` or `%TEMP%`** (Unity recreates `Temp/` on launch) and never run `-batchmode` against a project path whose GUI editor is open (`UnityLockfile` contention).
- **Never call `EditorApplication.Exit(...)` inside `execute_code`**: it closes the interactive editor out from under other sessions.
- **Before every `run_tests` (enforced by `unity.save-scenes-before-tests` / `unity.refresh-before-tests`)**: save open scenes (`mcp__unity__manage_scene({ action: "save" })` or `SaveOpenScenes()` via `execute_code`) right before the run — tests themselves can dirty scenes so each new `run_tests` needs a fresh save — and after any `Assets/` `.cs` edit run `mcp__unity__refresh_unity({ compile: "request", mode: "force" })` (or `AssetDatabase.Refresh` via `execute_code`) before `run_tests` so Test Runner never executes a stale assembly.

### `mcp__unity__execute_code` API traps (verified against this project)

- Project listener class is namespaced: use `typeof(DefaultNamespace.GameEventListener)`, **not** `Type.GetType("GameEventListener, Assembly-CSharp")` (returns `null`).
- `InternalEditorUtility` lives in `UnityEditorInternal` (`UnityEditorInternal.InternalEditorUtility`), **not** `UnityEditor.InternalEditorUtility`. `AssetDatabase.isUpdating` / `EditorApplication.isCompilingAssetImport` do not exist — use `EditorApplication.isUpdating` / `AssetDatabase.IsAssetImportWorkerProcess()`.
- Wrap bodies in `try { ... } catch (System.Exception ex) { return ex.ToString(); }` so stack traces come back as `result` instead of truncated bridge errors. Prefer `+` string concatenation or verify `{0}` placeholder count against argument count (`string.Format` throws `FormatException` after your side effects already ran).

### `compress` rules (billion-context hard limits)

`compress` validates against the bili backend and its failure circuit breaker. A single rejected call can rewrite the prefix cache; three identical failing calls trip a hard repeat guard.

- **One `content` plain string, never a JSON array**:
	```text
	m00150–m00220 Topic name
	<self-contained summary bullets for m00150–m00220>

	m00300–m00350 Next topic
	<summary bullets>
	```
- **Never copy `[stale compress — summary archived in block(s) ...]` strings from history** into `compress` arguments. Those strings appear in the transcript where bili redacted old tool-call arguments; they are placeholders, not valid payloads (`kind=content-not-array` error).
- **Caps and floors** (bili defaults): `minCompressRange = 5000` source characters per range, `minSummaryLength = 50`, `maxSummaryLength = 20000` characters **per summary block**. When folding dense output, split into multiple ranges at logical boundaries inside the ONE `compress` call so each block's summary is well under 20,000 chars (aim for 1,500–4,000 chars each). Never exceed `20000` even if passing `summaryMaxChars`.
- **Never re-send the same failed call unchanged**: on `ref` mismatch, call `acp_status` and use refs from its latest output or the `Context snapshot` in the most recent compress receipt. Never compress ranges containing your live working step or current user discussion.

### `claim_acquire` limits

`task` after whitespace normalization must be 1..120 chars on a single line; `files` must have at most 64 entries (use parent directories to cover subtrees); `editor` labels must be non-empty. Always `claim_release` when finished so queued sessions (and the shared Unity Editor) unblock promptly.

## Closeout

After any failed call, ask which value was unverified, which lookup should have preceded it, and whether that verification class has recurred. Record only recurring or actionable lessons in this page or project memory. The success measure is no third guess in a class, not zero exploratory failures.
