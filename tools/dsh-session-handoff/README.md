# onedeck-dsh-session-handoff

OneDeck work-session handoff bundle for DeepSeek Harness. Provides the `start_work_session` tool (spawn a fresh,
clean-context execution Session from an approved plan) plus built-in execution-session guardrails.

Full rule, prompt format, and configuration reference: [docs/DETAIL.md](docs/DETAIL.md).

## Guardrails

- **Anti-delegation**: inside a work session (`user/message` prompt starting with `[Work session handoff — spawned by planning session ...]`), `start_work_session`, `subagent`, `subagent_fork`, and `glm_executor` are denied by a `tools/pre-execute` hook (and `start_work_session` itself refuses work-session callers).
- **Optional writable scope**: when the planning session passes `writable_paths` (file or directory prefixes relative to the target cwd, `[]` = read-only), the work session's `write`/`edit`/`apply_patch`/`create_script`/`delete_script` calls are checked against those prefixes. Omit `writable_paths` for permissive execution (anti-delegation still applies). Like the claim broker, scope checking is cooperative for shell commands. When `writable_paths` is non-empty, temporary drafts under the system temp directory (`os.tmpdir()` / `%TEMP%`) and non-source drafts under `.agent_workspace/` (not `.cs`/`.meta`) are also allowed; `[]` read-only sessions still deny all writes. The user can expand or narrow scope inside a running work session by replying with a line `Handoff-Writable-Paths: ["...existing paths...", "...new path..."]` (genuine user messages only — assistant/agent messages and malformed JSON are ignored).
- **Parallel overlap & truncated-path guards on `start_work_session`**: by default refuses to start when a running handoff work session in the same `cwd` has overlapping `writable_paths` prefixes (path-boundary aware: `Foo.cs` vs `Foo.cs.meta` are disjoint; `docs` vs `docs/PlanIndex.md` overlap; shared generated indexes `docs/PlanIndex.md`, `docs/ToolIndex.md`, `docs/RegressionChecklist.md` count; permissive `writable_paths` sessions overlap any non-empty scope). Pass `allow_writable_overlap: true` only with explicit user approval. Also rejects `writable_paths` entries that look like truncated filename prefixes of existing sibling files (pass full filenames or existing directories). Refuses before session creation when explicit `.cs` `writable_paths` entries omit their existing companion `*Tests.cs`/`*Test.cs` files (sibling or under `Assets/Scripts/Editor/Tests`) unless `allow_missing_companion_tests: true` (intentional test-free scope, e.g. tests owned by a running peer work session).
- **Short-held claims & named-scene tests in prompt**: execution prompts teach short-held file claims (released right after editing) and short-held Unity editor slot claims (`wait: { mode: "block", timeoutSeconds: 120 }`, released immediately after each bounded Unity batch, never holding during edits/shell/thinking, never `park` waiting for locks, never bypassing conflicts via shell). Before `run_tests` they require saving dirty named scenes via `EditorSceneManager.SaveScene` (never bulk `SaveOpenScenes()`), loading Unity MCP tools on demand via `mcp__unity__load_tools` with raw names (without `mcp__unity__` prefix), and leaving the planning session's Timeline tree untouched.

## Install on a new machine (multi-machine workflow)

This bundle lives in Git under `tools/dsh-session-handoff/`. After `git pull` on another machine, install it into
that machine's DSH `desktop` profile once from a DSH session (host `plugin_manager` tool):

```text
plugin_manager(action: "install_bundle", target: "D:/Unity Projects/OneDeck/tools/dsh-session-handoff")
```

Adjust the path to that machine's OneDeck checkout. `install_bundle` links the package into the profile and adds
`onedeck-dsh-session-handoff` to `dsh.profile.bundles` (row `id: work-session-handoff`). Restart DeepSeek Harness if
the tool does not appear immediately in an existing session; brand-new sessions load it right away.

If an older `local-dsh-session-handoff` plugin is installed on that machine, remove it first so only one plugin
registers `start_work_session`:

```text
plugin_manager(action: "remove_bundle", target: "local-dsh-session-handoff")
plugin_manager(action: "install_bundle", target: "<OneDeck checkout>/tools/dsh-session-handoff")
```

## Development

Run unit tests (no DSH restart needed):

```
npm --prefix tools/dsh-session-handoff test
```

After editing files installed via `link:` (bundle dependency pointing at this repo directory), hot-apply in the
running desktop profile without restarting DSH:

```text
plugin_manager(action: "set_plugin", target: "include:work-session-handoff", enabled: false)
plugin_manager(action: "set_plugin", target: "include:work-session-handoff", enabled: true)
```
