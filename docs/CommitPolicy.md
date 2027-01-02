# OneDeck Commit Policy

Ratified by the user on 2026-12-27 (default auto-commit ruling), extending the
2026-09-19 ruling ("commit straight to `main`, no feature branches").
Applies to every DSH session, subagent, and human-operated agent flow in this repo.

## 1. Scope and non-goals

- Single-developer trunk: commit and push directly to `main` (`origin main`). Never create feature branches, PRs, or tags unless the user explicitly asks.
- This policy governs `git add` / `git commit` / `git push` after changes the user already authorized. It never overrides AGENTS.md's "Code Changes" gate: read-only consultations and unapproved code proposals produce no file edits and no commits.
- Repo is often dirty with concurrent WIP: parallel DSH sessions and the user's own live Play/tuning edits share one working tree and one git index. Commit ownership means **your task's hunks**, not "every file git touched".

## 2. When to commit automatically vs ask first

### Commit + push without re-asking (default)

Commit and push to `main` once **all** of these hold:

1. The user explicitly authorized the change ("修改代码", explicit doc/config/skill/script write instruction, or explicit commit request).
2. Pre-commit verification (section 5) passed on what you are actually committing.
3. `git diff --cached` contains only your task's changes (section 3).

### Ask the user before committing

- **Visual / feel changes awaiting Play eye-check**: card layout, HUD/prefab/scene visual tuning, motion/feel parameters, or plans whose acceptance step says "confirm in Play, then commit".
- **User asked to hold**: user said "先不提交", "只改不提", "待验证", or equivalent in this task.
- **Verification is red or incomplete**: ask first. The only exception is when failures are provably caused by *another session's unstaged WIP* AND you can verify the **exact staged snapshot** standalone (stage snapshot into a temp index/tree, restore staged dependency assets/prefabs, run the relevant selftest — precedent: sim4 staged-only check in `plans/plan-sim4-engine-parity-backlog-2026-12-08.md` §8.14).
- **Committing under that exception**: allowed only when staged-snapshot checks pass. State in both commit body and final report which checks passed on the staged snapshot vs dirty tree and whose WIP caused the remaining red. If you cannot verify the staged snapshot standalone, do not commit; report failures and ask.
- **Inseparable or unclear-ownership hunks** (section 3): leave them uncommitted and report, rather than guessing.

## 3. Scope isolation: staging only your work

### Hard staging rules

- Stage explicit paths or explicit hunks. **Never** run `git add -A`, `git add .`, `git add --all`, `git commit -a`, or `git commit -am`.
- Unity rule: a new asset/script and its `.meta` always commit together; a deleted asset stages its `.meta` deletion too (`git add <deleted_path>` stages removal). Never hand-author `.meta` GUIDs — let Unity generate them.
- **Pre-existing index check**: run `git diff --cached --name-only` **before** you stage anything. If files other than yours are already staged, another session staged them first — never commit them and never `git reset` / `git restore --staged` them (that mutates shared state).
- **Foreign staged files present + whole-file commits only**: you can still commit yours safely via `git commit --only -m ... -- <your explicit paths>` (foreign staged entries stay staged and uncommitted).
- **Foreign staged files present + partial staging needed**: stop and report to the user instead of plain-committing or resetting their staged work.
- After staging, always read the full `git diff --cached` (not just `--stat`) and `git status --short`. Confirm every staged hunk is yours.

### Choosing the commit command (critical distinction)

- **Whole-file staging only (working tree of `<paths>` has zero foreign hunks)**: prefer `git commit --only -m "<msg>" -- <explicit path1> <explicit path2> ...`.
- **Why `--only`**: `--only` (the default when `<paths>` are given to `git commit`) commits the working-tree contents of `<paths>` only, never sweeping in files another session staged into the shared index, and leaving those foreign staged entries intact in the index afterwards.
- **`--only` preconditions**: `<paths>` working-tree contents must be 100% yours. Never pass a file with foreign unstaged hunks or `GameScene.unity` Play/SaveScene drift to `--only`. After any edit made post-`git add` (including after `git mv` followed by file edits), re-`git add` those explicit destination paths so the index also reflects the commit.
- **Partial / hunk staging used on any file** (mixed `AGENTS.md`, selective index hunks, partial `.cs`/prefab): must use plain `git commit -m ...` (no `<paths>`, no `-a`, no `--only`, no `--include`). Never combine pathspec commits with partial staging.
- **Why plain commit after partial staging**: `git commit -- <paths>` and `git commit --only -- <paths>` bypass your staged hunks and commit the **entire working-tree file**, pulling in other sessions' unstaged hunks. Precondition for plain commit: `git diff --cached` has zero foreign changes right before committing.
- **Verify committed blobs, not just disk**: `--check` scripts (`build_plan_index.py`, `build_tool_index.py`, `build_regression_index.py`) read the **working tree on disk**, so they pass even when the commit omitted unstaged edits. Right after `git commit` (before push), verify the commit itself in Python with `subprocess` (`git show --name-only --format= HEAD` and `git diff-tree --no-commit-id --name-only -r HEAD` with list assertions, plus `git show HEAD:<path>` blob checks for files you partially staged — do not index PowerShell scalar strings). Confirm the commit's file list and partially staged blobs contain exactly your intended changes.

### Mixed files (shared file edited by multiple sessions or by user + agent)

Typical mixed files: `AGENTS.md`, `docs/PlanIndex.md`, `docs/RegressionChecklist.md`, `docs/ToolIndex.md`, `GameScene.unity`, prefabs, SO assets, sim scripts.

- Stage **only your hunks**. Never stage the whole file just because part of it is yours.
- Preferred deterministic method when you have a `claim_acquire` claim on the file (so cooperative DSH writers are excluded):
1. Save exact working-tree bytes and their SHA-256.
2. Construct "HEAD blob + only your hunks" bytes (e.g. apply your known replacements to `git cat-file blob HEAD:<path>` output in Python — never pipe `git show` through PowerShell strings, which mangles UTF-8/CJK and line endings).
3. Write those bytes to the working file, run `git add -- <path>`, then verify current SHA-256 equals the bytes you just wrote **before** restoring the saved working-tree bytes (abort and report instead of overwriting if someone wrote concurrently).
4. Verify `git diff -- <path>` (unstaged remainder) equals *only* other sessions' / user's hunks.
- Equivalent alternative: `git diff` your hunks into a patch and `git apply --cached <patch>`, ensuring context lines match `HEAD` (not working-tree lines already modified by others).
- If your hunks interleave line-by-line with another session's uncommitted lines so they cannot be separated cleanly, **leave the file unstaged** and report it.

### Files and drift never to sweep in by default

Leave these unstaged unless the user explicitly asks to commit that specific change:

- `Assets/SORefs/PlayerRefs/PlayerDeckRef.asset` — user's local Play test deck (kept uncommitted by user decision 2026-11-25).
- `Assets/Resources/ServerConfig.asset` `enabled` flips — `enabled: 0` at HEAD intentionally disables server integration; batchmode test `OnValidate` can rewrite `enabled: 0` → `1`. Never commit an accidental `enabled: 1`.
- `Assets/Scenes/GameScene.unity` drift — saving scenes before Test Runner (`SaveOpenScenes()`) or Play verification dirties GameScene (dangling component cleanup, transform nudges, activation changes). Never bundle scene drift into a feature/fix commit; if scene cleanup is genuinely needed, ask and commit it as its own `chore(scene)` commit. Discarding existing drift is allowed only through the user-approved verified cleanup procedure in section 8.
- Local tuning / debug toggles — e.g. `TestManager.autoSpace` flips, feel-tuning SO/prefab values belonging to the user's live Play session.
- Untracked local artifacts and scratch — `.agent_workspace/`, `CombatLogs/`, `tools/outputs/`, `tools/outputs/_scan_reporter.txt`, `.agent_registry/`, `summaries/*.html`, temp scripts. Never `git add` an untracked file you did not create as a deliverable of this task.

### Generated index files in a shared worktree

`docs/PlanIndex.md`, `docs/RegressionChecklist.md`, and `docs/ToolIndex.md` are generated outputs — **never hand-edit them**.

- Rebuild them with their scripts (section 5). `--check` validates against the working tree, so it passes once rebuilt.
- In a shared dirty worktree, a rebuild can pull other sessions' newly created/edited plan, RC, or tool rows into the generated index. Do not hand-edit rows out; instead **stage only the index hunks/lines corresponding to your task's entries** via partial staging. Keep `--check` green on the working tree so no `--check` fails for committed plans (`no uncommitted rows` means committed plan/RC/tool files must not have stale index rows).

## 4. Who runs git write commands

- **Only the root/lead session** runs git mutations (`git add`, `git commit`, `git push`, `git pull`, `git fetch`, `git rebase`, `git merge`, `git mv`, `git rm`, `git checkout`, `git switch`, `git restore`, `git reset`, `git stash`, `git clean`, `git tag`, `git branch`, `git worktree`).
- **Subagents** (`glm_executor`, `subagent`, `subagent_fork`) are forbidden from every git write command above, including `git apply` to the index or working tree via git. Allowed read-only git: `git status`, `git diff`, `git log`, `git show`, `git rev-parse`, `git ls-files`, `git cat-file`, `git rev-list`. Subagents return a list of changed file paths and verification results; root reviews and commits.
- Generalizes the FTUE contract in `docs/FtueImplContracts_2026-12-26.md`: one committer per repo per integration window prevents cross-agent staging races.

## 5. Pre-commit verification gates

Run gates matching what the staged change touches (no need to run unrelated suites):

### Always (every commit)

- **Encoding & line format**: UTF-8 (no BOM), CRLF (`\r\n`) line endings, Tab (`\t`) leading indentation (no leading-space lines) on every non-Unity-generated file you edited. Per `docs/CommentPolicy.md` spirit and AGENTS.md: English docs/comments, rationale over restatement. Unity-generated `.meta`/`.asset`/`.unity`/`.prefab` YAML keeps Unity's own serializer output.
- **No stray files**: `git status --short` checked for accidental new untracked files (e.g. leftover scratch scripts, `.orig`/`.rej`, temp copies). One-off scratch lives in `%TEMP%`, not `tools/`.
- **Plan index**: if `plans/*.md` or `> Plan:` / `> Regression:` / `> Status:` changed, run `python tools/scripts/build_plan_index.py` then `python tools/scripts/build_plan_index.py --check` (expect exit 0 on working tree; `> Regression:` and index files themselves never hand-edited; stage only own index hunks; `--check` reads disk, so also verify committed blobs per section 3).
- **Regression index**: if `docs/regression/RC-*.md` changed, run `python tools/scripts/build_regression_index.py` then `python tools/scripts/build_regression_index.py --check`; stage only own index hunks.
- **Tool index**: if git-tracked tool scripts were added/edited (`tools/**`), stage new scripts first, run `python tools/scripts/build_tool_index.py` then `python tools/scripts/build_tool_index.py --check`; top `# Status:` block present; no dated `_YYYYMMDD_HHMMSS` twins.
- **Visual bug fixes**: visual/presentation bug fixes follow `docs/VisualBugPrevention_Guide.md` and `docs/RegressionTracking.md`: `VISUAL-FIX(YYYY-MM-DD):` block + `docs/regression/RC-*.md` row (add via `build_regression_index.py --new` or edit existing; never delete retired rows) + rebuilt `docs/RegressionChecklist.md` + `docs/PlanIndex.md`, all landed together in the same commit.

### Unity C# / ScriptableObject / Prefab logic changes

- **Fresh compile (stale-assembly trap, user ruling 2026-09-19)**: run `refresh_unity` with `compile: request` (or `AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport)` when unfocused — see `docs/Testing_Realism_Guide.md`). Before trusting any result confirm all three: `EditorApplication.isCompiling == false`, assembly DLL mtime > newest changed `.cs` mtime, and zero compile errors in `read_console`.
- **EditMode tests**: call `EditorSceneManager.SaveOpenScenes()` immediately before `run_tests` (pre-approved; prevents the un-interceptable "Scene(s) Have Been Modified" modal), then run targeted EditMode tests covering touched systems (full EditMode suite with `init_timeout` ~180000 for core loop / effect chain / combat / phase / economy changes). Never run Play Mode tests unless the user explicitly requested them. Report exact counts (e.g. `86 passed / 0 failed / 1 skipped`); note the 1 pre-existing `[Ignore]` (`RecorderAnimationPlayerTests.PlayRecordersCoroutine_SameSourceMultipleRecorders_PopsUpOnce`) so it is not mistaken for a new failure.
- **Editor claim**: check `claim_list` before touching Unity Editor tools; another session holding `editor` labels means coordinate or run headless/non-Unity verification instead of fighting over the editor.
- **Card prefab changes**: follow `docs/ConsistencyTool.md` (`tools/check_consistency.bat`) if card fields/desc/pool membership changed; verify cardDesc↔listener consistency when bindings changed.

### Sim / tools / server changes

- Damage sim changes (`tools/scripts/one_deck_damage_sim.py`): run `python tools/scripts/one_deck_damage_sim.py --selftest-40` and `python tools/scripts/test_sim40.py` (when sim40 path affected).
- Backend changes (`server/onedeck-api/`): run `npm test` inside `server/onedeck-api/` (runs `node --test "tests/**/*.test.js"`).

## 6. Commit message and history rules

- **Language**: English commit messages (type/scope/summary and body).
- **Subject**: Conventional Commits `<type>(<scope>): <imperative summary>`, ≤ ~100 chars, no trailing period.
- **Types in repo**: `feat`, `fix`, `refactor`, `test`, `perf`, `docs`, `chore`, `build`.
- **Scopes**: reflect the system (`settle`, `hud`, `shop`, `combat`, `infinity`, `sim4`, `playtools`, `tools`, `regression`, `server`, etc.); omit scope for broad docs/chores (`docs: ...`).
- Example subjects from `git log`: `fix(hud): render mirror HP name-plate text after late font rebuild`, `feat(settle): settle-mode package unlock cards into their slots`, `chore(regression): link Play probe entry points`.
- **Body**: concise bullets covering **what** changed, **why** (link plan path and section, `VISUAL-FIX` ID, or user ruling), and **verification** (compile freshness, exact test counts, Play verified vs Play pending, or staged-snapshot-only verification note when applicable).
- **Plan Evidence hashes**: after a commit lands, write its short SHA into the plan's `> Status:` / `> Evidence:` block when the plan tracks commit hashes. Amending that hash update into your commit is allowed only when your commit is still local-only (unpushed), still the branch tip (`git rev-parse HEAD` equals it), and contains only your files. **Never** amend a pushed commit or someone else's commit — push or make a small follow-up `docs(plan)` commit instead.

## 7. Push and remote sync safety

Push directly to `main`:

1. `git fetch origin` (safe, read-only on worktree/index).
2. Check `git rev-list --left-right --count HEAD...origin/main` (`ahead` and `behind` counts).
3. **behind == 0**: `git push origin main`.
4. **behind > 0** (remote advanced since your last fetch): apply the two branches below.
- **behind > 0 + completely clean tree**: only when `git status --porcelain` is **completely empty** (clean index AND clean worktree, no untracked entries either — untracked files can collide with rebase checkouts), run `git pull --rebase origin main` then `git push origin main`.
- **behind > 0 + dirty worktree or index**: **STOP and report to the user**. Do not run `git pull` or `git rebase` yourself (on this shared repo, dirty usually means **other sessions' uncommitted work**).
- **Why not pull/rebase or `--autostash` on dirty tree**: plain `git pull` creates merge commits and can still conflict with in-progress files; `git pull --rebase --autostash` / `git rebase --autostash` stashes **everyone's** uncommitted WIP, risking pop conflicts or dropped hunks owned by sessions that never agreed to it.

### Forbidden destructive / cross-session commands

- Never run `git reset --hard`, `git checkout -- .` or `git checkout -- <path>` on files you did not exclusively author in this task, `git restore` on others' work, `git stash` / `git stash pop` / `git stash drop`, `git clean -fd` / `git clean -fdx` (can delete other sessions' untracked new scripts and user's untracked files).
- Sole sanctioned exception for discarding drift: the user-approved verifiable workspace-cleanup procedure in section 8 — backup first, hunk-level attribution check (section 8 step 6), then explicit-path `git restore --source=HEAD --worktree -- <approved path>` with machine-verified equality ONLY for paths whose baseline contained no unowned/pre-existing hunks (baseline-dirty files use surgical hunk cleanup instead). `git reset --hard` / `git checkout -- .` / `git clean` / stash operations have no exception.
- Never `git push --force`, `git push --force-with-lease`, or `--no-verify` without an explicit user ruling for that exact action.
- To undo a commit that already landed, prefer `git revert <sha>` (a new commit; never rewrites shared history). If `git revert` conflicts on dirty shared files, stop and report rather than resolving by deleting others' hunks.

## 8. Verifiable workspace cleanup

Occasionally the user explicitly approves discarding worktree drift (e.g. a dirty
`GameScene.unity`) and deleting specific untracked files. Run this procedure end to
end whenever that happens: every discard must be machine-verified, backed up, and
reproducible — never based on agent memory about what "should be safe".

1. **Preconditions / freeze** — no other active writers: hold a `claim_acquire` claim covering the full cleanup scope (plus the Unity `editor` labels when Unity tools are involved); Unity idle (not playing, not compiling, not running tests); scene `isDirty == false` except for the one drift the user explicitly approved cleaning (e.g. the scene being restored). Record `HEAD`; re-enumerate `git status --porcelain=v2` fresh right before acting. If anything is staged, stop and report — never mix cleanup with staged work. The cleanup itself performs no commit and no push.

2. **Classify from git, never from memory** — staged entries → stop. Stat-only false dirty = `status .M` but `git diff --quiet -- <path>` exits 0 (a real content diff makes it exit non-zero too; `git diff-files --quiet` is not a reliable discriminator because it also fails for stat-only entries) → clear with `git add --refresh -- <explicit path>` only; `git add --refresh` refreshes stat info and must never stage content. True content diffs may be discarded only for paths the user explicitly approved (or explicitly listed generated artifacts). Enumerate untracked files individually and delete only individually approved ones.

3. **Backup before discard** — for every true content diff, save `git diff --binary -- <path> --output=<backup>\<name>.patch` (never `>` redirection, which can mangle bytes), the worktree SHA-256, and the HEAD blob hash/size into a timestamped directory outside the repo (e.g. `%TEMP%\OneDeck-cleanup-<timestamp>`); copy each approved untracked file (and optionally the dirty worktree file) there; write a manifest listing every entry. Report the backup path.

4. **Explicit-path restore only — never on baseline-dirty files with unowned hunks** — `git restore --source=HEAD --worktree -- <approved path(s)>` reverts EVERY hunk in that file, including hunks the agent did not author. `git reset --hard`, `git checkout -- .`, `git clean`, and stash operations remain forbidden (section 7). Assert restored content equals HEAD with the filtered hash (`git hash-object --path=<path> <path>` when EOL filters apply — never compare raw bytes across `core.autocrlf`) and `git diff --quiet HEAD -- <path>` exiting 0; report the HEAD blob size and actual worktree bytes separately. For Unity scenes, reload in the Editor (`EditorSceneManager.OpenScene(path, OpenSceneMode.Single)`) and assert `isDirty == false` plus a GameObject count matching HEAD. Delete approved untracked files with explicit `Remove-Item <exact path>` only. Clear remaining false-dirty paths with explicit `git add --refresh -- <path>`.

5. **Acceptance / report** — `git status --porcelain=v2` empty (ignored files excluded), `git diff --quiet` and `git diff --cached --quiet` both exit 0, `HEAD` / `origin/main` / stash unchanged, Unity idle with the scene clean and no console errors. Report the backup path, restored/deleted paths, and before/after hashes and sizes.

6. **Hunk-level attribution gate for scenes and pre-dirty files (mandatory)** — a blanket cleanup approval (e.g. "工作区清空") authorizes cleaning *drift*, NOT discarding hunks the agent cannot attribute with evidence. Before touching a dirty scene or any file that was already dirty at task start:
	- Dump every hunk (`git diff -U0 -- <path>`) and record the task-start / pre-clean baseline diff to `%TEMP%` BEFORE running any Unity tests or preflight saves (`SaveOpenScenes` / `SaveScene` bake pre-existing worktree edits into the serialized file and mix them with test dirt).
	- Classify each hunk with concrete evidence: scene-object `m_LocalPosition` / anchor tweaks are presumed user manual edits unless proven otherwise; palette-synced color/alpha changes (e.g. `HPNumericDisplayHorizontal` `shadow` synced to `GameColorPalette.HpPlateShadowColor` `Navy` `a=1`) are checked against their runtime/palette source; `PhaseTransitionDriver` whole-page Y offsets or leaked runtime GameObjects (e.g. `CompendiumPage`) are transition/test artifacts only when verified by magnitude/structure and absence of user intent.
	- Clean confirmed artifact hunks surgically (targeted component/property reset in Unity or reverse-applying ONLY the exact artifact hunks via `git apply -R --unidiff-zero` / `apply_patch` on the matching fileID blocks). **Never run `git restore --source=HEAD` on a path that had baseline-dirty or user-authored hunks** — restoring whole files and trying to re-add remembered hunks afterwards is forbidden.
	- Show ambiguous or user-attributed hunks to the user and get hunk-level confirmation (file + object/component + old → new values) before discarding them. "Keep my edits and clean the rest" means hunk-selective editing of the worktree, not whole-file restore + reconstruction.

7. **Repeatable test/probe drift baseline** — before every Unity test / Play / probe run, record a baseline `git status --porcelain=v2` plus `git diff --binary --output=<dir>\pre-run.patch` and blob hashes of the relevant paths; afterwards, diff the current worktree against that **baseline**, not against HEAD, to isolate dirt created by the run itself. Only paths that were clean at baseline (or specific hunks proven to be created by this run) may be auto-restored, and only when on the run's whitelist (currently `Assets/Scenes/GameScene.unity`). Paths already dirty at baseline are never auto-discarded — report them; never auto-discard pre-existing WIP. `SaveOpenScenes()` can bake runtime-created objects (e.g. leaked `CompendiumPage` trees) or runtime-shifted anchor positions into the scene, which is why the baseline diff + object-count assertion + whitelist are required.

## 9. Quick pre-commit checklist

Before every `git commit`:

1. Authorized to edit AND policy allows auto-commit here (not Play-pending / hold / unverified red)? If any no → ask user.
2. Claim held (`claim_list` shows my claim on edited files) and editor claim respected?
3. Verification gates run (fresh compile + DLL mtime, targeted EditMode with `SaveOpenScenes()`, sim/server tests if touched, index `--check` scripts if touched)?
4. `git diff --cached --name-only` before staging had no foreign staged files?
5. Staged only own explicit files / own hunks (`.meta` paired), zero `PlayerDeckRef` / `ServerConfig` `enabled` / `GameScene.unity` drift / local tuning / scratch files?
6. Full `git diff --cached` reviewed line by line — only my changes? Commit form chosen per section 3: `git commit --only -m ... -- <paths>` only if zero partial staging AND `<paths>` worktrees are pure mine (foreign staged files safely left untouched); plain `git commit -m ...` if partial staging was used?
7. CRLF + UTF-8 no BOM + Tab leading indent verified; `AGENTS.md` byte count ≤ 31,744 (Bash `wc -c` or PowerShell `(Get-Item AGENTS.md).Length`, ≥ 1 KB under 32,768 hard cap)?
8. Conventional Commit message with why + verification evidence written?
9. After `git push origin main` (behind check clean or clean rebase): confirm `git rev-parse HEAD` == `git rev-parse origin/main` and report commit SHA + pushed status + remaining unstaged files (and whose WIP they are) in final reply, then `claim_release`.
