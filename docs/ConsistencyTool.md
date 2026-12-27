# Three-Way Card Consistency Tool

Checks that the same card set agrees across the three places card data lives, and writes a
readable HTML report:

| Side | Source of truth | Produced by |
|------|-----------------|-------------|
| Engine | `Assets/Prefabs/Cards/4.0/**.prefab` | `tools/outputs/extract_unity_cards_40.py` |
| Design | Notion "4.0 card database" | `tools/outputs/notion_query_40db.js` |
| Serving | server `card_catalog` table (ECS) | `tools/outputs/dump_catalog.py [--prod]` |

The extractors are separate scripts so each side can be refreshed on its own; the checker only
reads their JSON/TSV output. All four live under `tools/`, so nothing here needs the Unity Editor.

## Quick start

Double-click `tools/check_consistency.bat`, or from a shell:

```
python tools/check_consistency.py --refresh --prod
```

Either form refreshes all three sides, prints a per-issue summary to the console, writes
`tools/outputs/consistency_report_<date>.html` and exits non-zero if anything is at ERROR level.
The `.bat` also opens the report in your browser and pauses so the summary stays readable.

To check the dumps already on disk without refreshing anything (fast, no network - the mode to
use while Notion MCP is rate-limited, see pitfall 1):

```
tools\check_consistency.bat -cached
```

## Flags

| Flag | Effect |
|------|--------|
| (none) | Check the existing dumps only - fast, no network, no prod access |
| `--refresh` | Re-run the three extractors first |
| `--prod` | Catalog step reads the live ECS DB instead of the local dev DB |
| `--report PATH` | Write the report somewhere other than `tools/outputs/consistency_report_<date>.html` |

The `.bat` wraps the first three: no argument = `--refresh --prod`, `-local` = `--refresh` against
the dev DB, `-cached` = no refresh at all.

Exit codes: `0` clean, `1` ERROR-level drift found (report written), `2` a refresh step failed
(inputs untouched, no new report).

## What it reports

- **coverage** - prefabs with no Notion row, prefabs not uploaded to the catalog, catalog rows
with no prefab (zombie rows), Notion rows never built
- **field drift** - display name, rarity, tags, ATK, extra attack times, card desc, 实体/现象
predicate (each side compared pairwise)
- **catalog health** - cost vs the rarity price baseline, `game_version` row counts, and
staleness (prefab committed after the row was last uploaded)

Severity is per-issue, not global: a card whose Notion row is still marked in-progress
(需新机制/需小改/可直接配置) has its drift downgraded to WARN.

## Requirements

- python 3 and `node` on PATH.
- `--prod` needs the Alibaba Cloud Workbench CLI (`~/.workbench/bin/workbench`) with a profile
that can reach instance `i-uf66n1ofpudgn9b6rg7o`. The remote command is a read-only SELECT.
- Notion access comes from the kimi MCP credential cache
(`C:/Users/damen/.kimi-code/credentials/mcp/notion-*-tokens.json`), refreshed over OAuth by
`notion_query_40db.js` itself. That path is machine-specific: on another machine, point the
`CRED` constant at that machine's cache or the Notion step fails.

## Pitfalls worth knowing

1. **Notion SQL has an hourly quota; this tool avoids it via view mode.** `notion_query_40db.js`
queries `mode: "view"` on the database's default table view (`VIEW_URL` constant), which does
not draw on the hourly "Query Data Source" (SQL) quota and paginates by `next_cursor`. If
Notion MCP still rate-limits or refuses a call (plain-text non-JSON reply), the script exits
non-zero and leaves `notion_40db_rows.json` untouched, and `--refresh` exits `2` without
writing a new report. Only that one step is affected: the prefab and catalog steps keep
working, so re-running `--refresh` later is not wasted work.
2. **`--prod` matters.** Local mode reads `server/onedeck-api/data/onedeck.db`, which nothing
syncs from prod. A stale local DB does not error - it just produces a report full of phantom
catalog drift. `dump_catalog.py` prints the DB path and mtime so you can spot it; prefer
`--prod` for anything you intend to act on.
3. **Tag conventions differ per side on purpose.** The Notion `tag` column mirrors `myTags`
only; the catalog mirrors `myTags + reservedTag` (that is what `CardCatalogUploader` sends).
`reservedTag` is a functional field (used by `UtilityShopBonus`), not a display tag.
4. **Why Notion uses `mode: "view"` instead of SQL.** SQL full scans randomly NULL number
columns (`ExtraATKTimes`, etc.), and unordered `LIMIT/OFFSET` pagination is not stable: on
2026-12-27 a 2-page SQL dump silently dropped `GRAVE_HEXER` and listed `UTILITY_OPTION_1`
twice. View mode returns numbers intact and paginates by cursor; the script also unescapes
Markdown escapes (`\_`, `\[`, `<br />`), keeps `tag` as a compact JSON string and `utility`
as `"__YES__"`/`"__NO__"`, and **refuses to write** on empty input, empty or duplicate
`CARD_TYPE_ID`, or missing `next_cursor` when `has_more` is true. Do not "simplify" it back
to unordered SQL `LIMIT/OFFSET`.
5. **The Notion dump's projection is narrow** (no `id`/`url`/`createdTime`/`side note`). Scripts
or comparisons that expect those columns will silently find nothing.
6. **Rarity is compared canonically** (`normal` == `common`), and descs are normalized before
comparison: `<b>` stripped, `<tag:X>` expanded to its Chinese display name, fullwidth
punctuation folded to halfwidth.
7. **Prefab renames create three-sided cleanup work.** Renaming a `cardTypeID` shows up as four
ERRORs (new ID missing on the Notion and catalog sides) plus zombie rows for the old ID. Do
the rename in all three places, then re-run with `--refresh --prod`.
8. **A short catalog dump is refused, not written.** `dump_catalog.py` compares the rows that
arrived against the row count the remote reported and fails on any mismatch. Transport loss
was observed once (2 of 115 rows never arrived); retrying the dump is the fix, and without the
guard those 2 rows would have shown up as phantom "not uploaded to the server" drift.
9. **Best `game_version` tie-break is `c DESC, g DESC`.** `0.2.0` and `0.3.0` on prod both had
114 rows, and `ORDER BY c DESC` alone flipped their order between runs — producing 71 false
`catalog.stale` warnings on 2026-12-27 because `0.2.0` was last uploaded 12-15 while live
`0.3.0` was uploaded 12-26. `dump_catalog.py` breaks ties by newest version string so live
`0.3.0` wins deterministically. Note `loadCatalogMap` in `server.js` still uses `ORDER BY c
DESC LIMIT 1` (only used for admin name/tag lookups on the server).

## Files

Fixed-path snapshots are tracked in git and overwritten in place; the human report keeps its
date-stamped filename (`<date>` = `YYYY-MM-DD`):

- `tools/outputs/unity_cards_40_current.json` - engine snapshot
- `tools/outputs/notion_40db_rows.json` - Notion snapshot
- `tools/outputs/catalog_current.tsv` + `catalog_versions.tsv` - serving snapshot
- `tools/outputs/consistency_report_<YYYY-MM-DD>.html` - the report

Refresh the snapshots (and commit them) after any card change, so the next comparison starts from a
faithful baseline. Git commit history archives past snapshot versions.

## No dated twins (dated-twin rule abolished)

Recurring tools write **fixed-path files only**. The former `dated_output.py` helper and the
`<stem>_<YYYYMMDD_HHMMSS>.<ext>` copy (or `notion_40db_rows_<YYYY-MM-DD>.json`) next to each snapshot
are abolished: do not reintroduce timestamp-suffixed copies of JSON/TSV snapshots, and do not write
one-off extract variants with dated names. `python tools/scripts/build_tool_index.py --check` fails
if `dated_output` call sites or `<YYYYMMDD_HHMMSS>` twins reappear in `tools/outputs/`. Only the human report
`consistency_report_<YYYY-MM-DD>.html` keeps a date in its filename.
