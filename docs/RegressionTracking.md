# Regression Tracking — OneDeck

## 1. What lives where (single source of truth)

| Artifact | Role | Edited by |
| --- | --- | --- |
| `docs/regression/RC-YYYYMMDD-<slug>.md` | One file per regression scenario. Source of truth for status, plan link, evidence, and closure. | Agents / humans (header fields and body sections; `Play`, `LastVerified`, and `## Play Evidence` via scripts) |
| `docs/RegressionChecklist.md` | Generated read-only overview: summary, open Play items, awaiting-eye queue, data-quality audit notes, active entries by category, retired entries. | `tools/scripts/build_regression_index.py` only — never hand-edit |
| `plans/*.md` `> Regression:` line | Script-managed one-line summary of linked regression closure for that plan. | `tools/scripts/build_plan_index.py` (and `collect_play_evidence.py`) only |
| `docs/PlanIndex.md` | Generated plan index with `Regression` column and `## Needs Regression Closure` section. | `tools/scripts/build_plan_index.py` only |

- Legacy `RegressionChecklist.md` numeric row references (`row 152`, `row N`) still resolve: each migrated entry carries `> Legacy: <row>` (sometimes `<row> (L<file-line>)`), and `docs/RegressionChecklist.md` prints the `Legacy` column. Legacy `row` numbers are never assigned to new entries.
- `docs/RegressionChecklist.html` was retired at migration; do not recreate it (`build_regression_index.py --check` rejects its presence).
- Dependency direction is one-way: `build_plan_index.py` imports `build_regression_index.py` (never the reverse). `collect_play_evidence.py` imports both and rebuilds `RegressionChecklist.md`, plan `> Regression:` lines, and `PlanIndex.md` after every accepted write.

## 2. Entry format

Filename stem = entry ID = `RC-YYYYMMDD-<slug>` (lowercase ASCII slug `[a-z0-9][a-z0-9-]*`), matching `> Title:` loosely and `<id>.md` on disk. Files must be UTF-8 with CRLF line endings and tab leading indentation.

```markdown
# One-line scenario title

> Status: active
> Title: Bury-then-Stage reactive chain causes wrong animation target index
> Plan: plan-card-type-status-2026-09-02.md
> Category: visual
> EditMode: pass
> Play: pending
> PlayTier: T1
> VerifyMode: auto
> Fixed: 2026-12-20
> Legacy: none
> Tests: DeckMoveChainTests.BuryThenStage_LandsAtTargetIndex
> LastVerified:

## Scenario

What used to go wrong and under what player-visible conditions.

## Systems

`RecorderAnimationPlayer.cs`, `BuryEffect.cs`, `StageEffect.cs`, `Card_StoneShell.prefab`

## Verify

**Card / Setup:** StoneShell buries RisingFlame (`onMeBuried` -> StageSelf).

**Check:** Final deck position and card visual stack match the logic order.

## Probe

- Trigger: combat.reveal
- Window: 1.5
- Assert: frame_count_advances
- Assert: log_free

## Play Evidence

<!-- regression-baseline: play=pending last= -->
```

### 2.1 Header fields (contiguous blockquote directly under H1)

Only fields from the known field list below are allowed, never duplicated, each on its own `> Key: Value` line. Unknown fields and non-field lines inside the header block are validation errors.

| Field | Required | Values / rules |
| --- | --- | --- |
| `Status` | yes | `active` \| `superseded` \| `obsolete` |
| `Title` | yes | One-line scenario summary |
| `Plan` | yes | Exact filename (no directory) of an existing `plans/*.md` file, or `none`. A plan links to an entry **only** via this field (`> Plan:`). |
| `Category` | yes | `visual` \| `ui` \| `animation` \| `audio` \| `gameplay` |
| `EditMode` | yes | `pass` \| `fail` \| `not-run` \| `n/a` \| `unknown`. Maintained from EditMode Test Runner results on the production path (`n/a` = genuinely not covered by EditMode tests; `unknown` = not yet audited). `EditMode: fail` blocks closure even when `Play: pass`. |
| `Play` | yes | `pending` \| `pass` \| `fail` \| `n/a`. Script-derived from `## Play Evidence` (and baseline); do not hand-edit to bypass evidence. |
| `PlayTier` | yes | Minimum Play stimulus tier required to verify this item automatically: `T1` or `T2` (`T3` is intentionally not allowed as a closing target). Default `T1` for real user-path behaviors; use `T2` only when the production hook itself is the contract. |
| `VerifyMode` | yes | `auto` (probe result decides `Play`) \| `manual` (human eye verdict decides `Play`; probes may only record triggers and non-decisive context). |
| `Fixed` | yes | `YYYY-MM-DD` date the fix landed |
| `Legacy` | optional | `none` (default) \| `<int>` \| `<int> (L<line>)` — old checklist row number |
| `Tests` | optional | Free-text test name(s) / suite reference for the entry |
| `LastVerified` | optional | `YYYY-MM-DD` or empty; script-kept in sync with `Play` |
| `Superseded-By` | for `superseded` | Existing entry ID `RC-...` (or `RC-....md`) that replaces this one; forbidden for other `Status` values; cannot point to itself |
| `Obsolete` | for `obsolete` | `YYYY-MM-DD <non-empty reason>`; forbidden for other `Status` values |
| `Note` | optional | Free text. `Audit: ...` inside `Note` surfaces in `docs/RegressionChecklist.md` → `Data Quality Notes` (used for migration anomalies). |

### 2.2 Body sections

- `## Scenario` and `## Verify` are required and non-empty.
- `## Systems` lists the production components touched by the fix. **Write exact file names with extensions** (e.g. `BuryEffect.cs`, `ShopHudPage.prefab`): `--trigger-since` matches these tokens against `git diff --name-only <commit>` basenames.
- `## Probe` holds machine-checked probe metadata as `- Key: Value` lines:
	- Scalar keys: `Trigger`, `Window` (seconds >= 0), `Cooldown` (seconds >= 0), `Pre`, `Stim`, `Obs`, `Sig`, `Neg`, `Cost`, `ScenarioProbe` (optional, `[a-z0-9_.:-]+`).
	- `ScenarioProbe` links an entry to a whitelisted matcher id registered in `ScenarioProbeCatalog` (`Assets/Scripts/Editor/PlayTools/ScenarioProbeCatalog.cs`). The passive `Regression Probe Hub` (`Tools/Play/Regression Probe Hub`, default ON) only auto-lists exact `ScenarioProbe` matches after a normal human Play session — never coarse `Trigger` keys — and auto-opens `Tools/Play/Regression Review` on Play exit only when exact matches (or unsaved verdicts) exist. Row clicks turn green immediately and persist after a 2.0s idle debounce via background `collect_play_evidence.py --manual RC=pass|fail` batches (manual `重开` writes `=pending`).
	- `VerifyMode: auto` + `Status: active` requires `- Trigger: <key>` (non-`none`) and at least one `- Assert: <token>` line.
	- Allowed `Trigger` keys: `shop.enter`, `shop.reroll`, `shop.buy`, `shop.sell`, `shop.hover_card`, `phase.to_combat`, `phase.to_result`, `phase.transition_active`, `combat.reveal`, `settle.enter`, `settle.reveal_dim`, `ui.opponent_select`.
	- Allowed `Assert` tokens: `log_free`, `input_gate_released`, `frame_count_advances`, `shelf_clearance`, `shelf_on_screen`, `utility_panel_scale_uniform`, `settle_dim_consistent`.
- `## Play Evidence` is managed by `collect_play_evidence.py`: line 1 is the optional `<!-- regression-baseline: play=<p> last=<date> -->` marker (original migrated `Play`/`LastVerified` so reverting sessions can restore history without rewriting evidence), followed by append-only evidence lines. Do not paste prose inside this section.

## 3. Status lifecycle (retire, never delete)

- `active` — watched scenario. Counts toward plan open/closed rollup.
- `superseded` — replaced by a newer scenario or reworked design. Set `> Status: superseded` and `> Superseded-By: RC-...` (an existing entry ID).
- `obsolete` — scenario can no longer occur because the mechanic/system was removed. Set `> Status: obsolete` and `> Obsolete: YYYY-MM-DD <reason>`.
- Never delete an entry file. Retired entries stay on disk and are listed under `Retired Entries` in `docs/RegressionChecklist.md`; they are excluded from plan `closed`/`open` counts (reported only as `retired: N`).

## 4. Stimulus tiers and verification modes

Play stimulus tiers follow `unity-playmode-verify` (strongest first):

| Tier | Stimulus | Rank | Proves |
| --- | --- | --- | --- |
| `T1` | Real player-equivalent production path (click the real `PhysButton` / input entry / public flow the player uses) | 3 (strongest) | Wiring + behavior |
| `T2` | Production method hook called directly (`method()` entry that the player flow calls) | 2 | Behavior of the method, not that player flow reaches it |
| `T3` | Injection (synthetic outcomes, reflection-set private state, bypass) | 1 (weakest) | Branch / signature in isolation only |

`PlayTier` on the entry is the **minimum closing tier** (`T1` or `T2`). An evidence record is **decisive** iff:

1. Its tier rank >= `TIER_RANK[PlayTier]` (`T1`: 3, `T2`: 2, `T3`: 1); and
2. Either `kind=manual` with `result` in `pass` / `fail` / `pending` (manual verdicts work on **both** `VerifyMode: manual` and `VerifyMode: auto` entries and override auto results — a later human `fail` or `pending` reopens an auto-passed item), **or** `kind=auto` with `result` in `pass` / `fail` **on a `VerifyMode: auto` entry**.

Non-decisive records are still appended to `## Play Evidence` for auditability, but never change `Play`:

- `kind=auto` on a `VerifyMode: manual` entry (probe ran on an eye-verification item — useful context, cannot self-certify).
- `kind=trigger` (records that the scenario context occurred in Play — see §5.4).
- Any record whose `tier` rank is below `PlayTier` (e.g. `T3` injection evidence on a `T1` item). It shows up in evidence history, while `Play` stays unchanged so the gap stays visible.

`Play` and `LastVerified` equal the **latest decisive record's** `result` and `date`. If there are no decisive records (e.g. all reverted via `--revert-session`), they fall back to the baseline comment (`play`/`last`), else keep current header values.

## 5. Recording evidence (`tools/scripts/collect_play_evidence.py`)

Always pass `--check` first to preview changes without touching files. After a non-`--check` run, `docs/RegressionChecklist.md`, affected `plans/*.md` `> Regression:` lines, and `docs/PlanIndex.md` are rebuilt automatically (write only on byte changes, so re-runs are idempotent).

Evidence file format per entry (`## Play Evidence` body lines):

```text
- YYYY-MM-DD | session=<id-no-space-or-pipe> | kind=<auto|manual|trigger> | tier=<T1|T2|T3> | result=<pass|fail|pending|trigger> | <detail text>
```

JSONL format (one JSON object per non-blank line, e.g. produced in Unity by `RegressionProbeBridge`):

```json
{"rc":"RC-20261227-slug","session":"probe-20261227-01","kind":"auto","tier":"T1","result":"pass","detail":"shop.enter probe passed","date":"2026-12-27"}
```

- `rc` accepts a string or an array of RC ids (`ids` or `id` keys also accepted).
- Allowed `(kind, result)` pairs: `(auto, pass|fail)`, `(manual, pass|fail|pending)`, `(trigger, trigger)`.
- `session` must be non-empty without whitespace or `|`; `tier` must be `T1`/`T2`/`T3`.
- Deduplication key per entry: `(session, kind, tier, result, normalized detail)`. Same session + same outcome + same detail = one record, so re-ingesting an unchanged log is a no-op. A genuinely new observation uses a new `session` or a distinct `detail`.

### 5.1 Ingest JSONL logs

```powershell
python -X utf8 tools/scripts/collect_play_evidence.py --log RegressionLogs/rc-probe-01.jsonl --check
python -X utf8 tools/scripts/collect_play_evidence.py --log RegressionLogs/rc-probe-01.jsonl
```

When `--log` / `--logs-dir` are omitted, `RegressionLogs/*.jsonl` is scanned automatically if `RegressionLogs/` exists (`--no-default-logs` disables that default scan; `RegressionLogs/` is gitignored). Before touching real files, all candidate evidence is validated on a temporary mirror of `docs/regression` and `plans`: unknown RC ids, malformed records, or resulting validation errors abort the whole batch atomically.

`collect_play_evidence.py --check` is a read-only dry run on every mode (`--log`, `--manual`, `--revert-session`, `--trigger-since`): it runs the same temp-mirror validation and prints how many entries and evidence lines would change (`dry-run OK: N entries would change ... 0 files written`) without writing to real files. It exits `0` when the candidate batch is valid (even if changes are pending) and non-zero only on invalid input or validation failure. For CI / pre-commit staleness gates on the generated files themselves, use `python -X utf8 tools/scripts/build_regression_index.py --check` and `python -X utf8 tools/scripts/build_plan_index.py --check` (exit non-zero when generated files or `> Regression:` lines are out of date).

### 5.2 Record a human verdict (manual or override)

```powershell
python -X utf8 tools/scripts/collect_play_evidence.py --manual RC-20261227-slug=pass --tier T1 --session eye-20261227-a --note "Shop reroll feedback aligned at 1080p and 1440p"
```

Repeat `--manual RC=pass|fail|pending` for multiple entries. `--session` is required for `--manual`. `--manual ...=pending` explicitly reopens an item (e.g. reopening an auto-passed row after eye review fails). Human verdicts should use the tier of the path you actually watched (`--tier T1` when you watched the real player flow).

### 5.3 Revert a bad session

```powershell
python -X utf8 tools/scripts/collect_play_evidence.py --revert-session probe-20261227-bad --check
python -X utf8 tools/scripts/collect_play_evidence.py --revert-session probe-20261227-bad
```

Removes all evidence lines of that session on all entries and recomputes `Play`/`LastVerified` (falling back to baseline when nothing decisive remains).

### 5.4 Record code-change triggers for manual items

```powershell
python -X utf8 tools/scripts/collect_play_evidence.py --trigger-since HEAD~1 --check
python -X utf8 tools/scripts/collect_play_evidence.py --trigger-since HEAD~1 --session trigger-20261227-a
```

For every `Status: active`, `VerifyMode: manual` entry whose `## Systems` names a file touched by `git diff --name-only <commit>`, appends `kind=trigger | tier=<entry PlayTier> | result=trigger` with detail `systems touched since <short-sha>: <files>` (session defaults to `trigger-YYYYMMDD`). Triggers never change `Play` directly. Open (`pending`/`fail`) manual items with `PlayTier`-meeting triggers newer than their last manual verdict appear in `docs/RegressionChecklist.md` → **Awaiting Eye Confirmation (triggered in Play, manual verdict pending)** with the session id you pass to `--manual` to confirm.

## 6. In-Unity recording (`RegressionProbeBridge`)

Editor-only namespace `OneDeckPlayTools` (`Assets/Scripts/Editor/PlayTools/RegressionProbeBridge.cs`). Never run Play Mode unless the user explicitly requested Play verification (`AGENTS.md`).

- Direct run writer (recommended when you already know the RC id and tier per assertion):
	- `using (var run = new OneDeckPlayTools.RegressionEvidenceRun(sessionName))` in Edit Mode before entering Play, pass `run` into the coroutine (or record from the coroutine via an editor-side helper).
	- `run.Pass(rcId, "T1", detail)` / `run.Fail(rcId, "T1", detail)` → writes JSONL record and prints `[REGRESSION EVIDENCE] recorded ...`.
	- `run.Skip(rcId, reason)` → logs `[PROBE SKIP] <rcId> | <reason>` and writes **no** evidence (skipped checks are not passes).
	- `run.Finish()` / `Dispose()` prints the exact next step: `python -X utf8 tools/scripts/collect_play_evidence.py --log "RegressionLogs/<session>.jsonl"`.
- Auto-capture from existing probes that already print `[PROBE PASS|FAIL|SKIP]` console lines:
	- Call `RegressionProbeBridge.StartConsoleBridge(session)` once (Edit Mode before Play or at probe start); it auto-stops on `ExitingPlayMode` (or call `StopConsoleBridge()`).
	- Only console lines containing an explicit `RC-\d{8}-...` id are captured (`[PROBE SKIP]` writes nothing; `[PROBE DONE]` ignored). Include `tier=T1` (or `tier=T2`) in the line; lines without `tier=` default to `T2`. `kind` recorded is `auto` (so on `VerifyMode: manual` entries they stay non-decisive audit records).

## 7. Plan integration and closure semantics

- Code status and regression status are **separate axes** on purpose: `plans/*.md` `> Status: implemented` means the code change landed; it says nothing about whether Play behavior is verified.
- Link a scenario to a plan by setting `> Plan: <plan-file-name>.md` on the entry (`> Plan: none` = unlinked scenario, tracked on the checklist but not in any plan rollup). Editing `> Plan:` is how a bug fix joins a plan's regression rollup — there is no reverse field in `plans/*.md` to edit by hand.
- **Closed entry**: `Status == active` AND `Play == pass` AND `EditMode != fail`. Retired (`superseded`/`obsolete`) entries never count as `active` or `open`.
- **Open buckets** (mutually exclusive; `Closed + Fail + Only Play left + EditMode not ready = active`):
	- `Fail` (`failing`): `Play == fail` or `EditMode == fail`.
	- `Only Play left` (`play_pending`): `EditMode` is `pass`/`n/a` and `Play` is `pending` (not `fail`). This is pure remaining Play-verification debt.
	- `EditMode not ready` (`editmode_pending`): `EditMode` is `not-run`/`unknown` and `Play` is `pending` (not `fail`).
- **Plan `> Regression:` line** (script-managed by `build_plan_index.py`):
	- Omitted when the plan links zero entries (`Regression` cell = `-`).
	- `<closed>/<active> closed[; play-pending: IDs][; editmode-pending: IDs][; failing: IDs][; retired: N]` (`REGRESSION_MANAGED_RE` in `build_plan_index.py` rejects hand-written prose here).
	- Hand-editing `> Regression:` or committing stale `docs/PlanIndex.md` fails `python tools/scripts/build_plan_index.py --check` (stale check also covers `> Regression:` mismatch).
- **PlanIndex presentation** (`docs/PlanIndex.md`):
	- `Regression` column: `✅ c/a` (all active closed), `🟡 c/a (...)` (only Play left), `🟠 c/a (...)` (EditMode not ready too), `🔴 c/a (...)` (any failure). Parentheses list the non-zero mutually exclusive buckets (`fail N`, `Play N`, `EditMode N`).
	- `## Needs Regression Closure`: every plan (any code `Status`, including `implemented` and `archived`) with `open > 0`, sorted by code status then oldest `Fixed` date, with columns `Closed`, `Fail`, `Only Play left`, `EditMode not ready`, `Unclosed`, `Oldest open Fixed`.
- **Archive gate**: `build_plan_index.py` refuses `Status: archived` while `open > 0` unless the plan's `> Archived:` reason contains `regression-waived` (case-insensitive) — and you must also state **why** it is waived (e.g. `Archived: 2026-12-27 superseded by new shop layout (regression-waived: RC-... rows target removed ShopHud layout)`). Never use `regression-waived` just to silence the gate.
- Legacy `> Status:` values are unchanged (`proposed`, `in_progress`, `implemented`, `archived`) — Play verification never rewrites code `Status`, so code work can be `implemented` while its regression badge stays `🟡`/`🟠` until Play evidence lands.

## 8. Workflow recipes and commands

### Fixing a visual bug (or touching an area with historical `VISUAL-FIX`)

1. Grep `VISUAL-FIX` near your edit and resolve any referenced `RC-...` ids (or search `docs/RegressionChecklist.md` by scenario / `Legacy` row number) to find existing scenarios covering the same code. Update an existing entry instead of creating a near-duplicate when it is the same scenario.
2. If no entry covers the fixed symptom, scaffold one:
	`python -X utf8 tools/scripts/build_regression_index.py --new <slug> --title "<one-line symptom>" --plan <plan-file>.md --verify-mode auto --play-tier T1`
	(`--verify-mode manual` for eye-only judgments; `--category visual|ui|animation|audio|gameplay`; `--fixed YYYY-MM-DD`). Fill `## Scenario`, `## Systems` (exact file names), `## Verify`, and `## Probe` (for `auto`: `Trigger` + `Assert` from the allowed vocabularies).
3. Retire obsolete/superseded scenarios by setting `Status` + `Obsolete`/`Superseded-By`, never deleting the file.
4. Run `python tools/scripts/build_regression_index.py` and `python tools/scripts/build_plan_index.py` (or ingest evidence via `collect_play_evidence.py`, which rebuilds all three targets).
5. Verify before commit:
	- `python tools/scripts/build_regression_index.py --check`
	- `python tools/scripts/build_plan_index.py --check`

### Running Play probes for RC entries (only when the user explicitly asked for Play verification)

1. Read `docs/RegressionChecklist.md` → `Open Play Items (pending or fail)` (and `Awaiting Eye Confirmation` for manual items already triggered in Play). Filter by `Plan` or `Mode`.
2. Use `unity-playmode-verify` ProbeSpec discipline (`pre`/`stim`/`obs`/`sig`/`neg`/`cost`) and `RegressionProbeBridge` / `RegressionEvidenceRun` with the correct `tier=` and `kind`.
3. Ingest the printed JSONL path with `collect_play_evidence.py --log ...` (use `--check` first). Only `VerifyMode: auto` items at or above `PlayTier` flip automatically; confirm `manual` items with `--manual RC-ID=pass|fail` after eye review.
4. Check `docs/PlanIndex.md` → `Needs Regression Closure` to see which plans now have `Only Play left` vs `EditMode not ready` items remaining.
