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

## Closeout

After any failed call, ask which value was unverified, which lookup should have preceded it, and whether that verification class has recurred. Record only recurring or actionable lessons in this page or project memory. The success measure is no third guess in a class, not zero exploratory failures.
