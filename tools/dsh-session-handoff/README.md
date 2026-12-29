# onedeck-dsh-session-handoff

OneDeck work-session handoff bundle for DeepSeek Harness. Provides the `start_work_session` tool (spawn a fresh,
clean-context execution Session from an approved plan) plus built-in execution-session guardrails.

Full rule, prompt format, and configuration reference: [docs/DETAIL.md](docs/DETAIL.md).

## Guardrails

- **Anti-delegation**: inside a work session (`user/message` prompt starting with `[Work session handoff — spawned by planning session ...]`), `start_work_session`, `subagent`, `subagent_fork`, and `glm_executor` are denied by a `tools/pre-execute` hook (and `start_work_session` itself refuses work-session callers).
- **Optional writable scope**: when the planning session passes `writable_paths` (file or directory prefixes relative to the target cwd, `[]` = read-only), the work session's `write`/`edit`/`apply_patch`/`create_script`/`delete_script` calls are checked against those prefixes. Omit `writable_paths` for permissive execution (anti-delegation still applies). Like the claim broker, scope checking is cooperative for shell commands.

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
