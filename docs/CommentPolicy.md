# OneDeck Comment Policy

Ratified by the user on 2026-12-05/06 (four rulings, project-wide).
This is the standing rule for writing and reviewing comments in all
first-party scripts (`Assets/Scripts/**` + `Assets/DevLog.cs`).
Full audit trail: `docs/CommentAudit.html` (279 files audited, all
verdicts landed; commits `21d8ef52`, `2e6d6895`).

## Ruling 1 - The threshold: "not reconstructable from the method body"

Keep a comment ONLY if its information cannot be rebuilt by reading the
entire method body (name + code). Anything the body shows is deleted.

### Delete families (real examples from the audit)

- Signature restatement: `/// Get card owner's color tag` on
  `GetCardOwnerColorTag()`.
- Step narration: `// cost met`, `// Remove from deck`, numbered
  `// 1. ... // 2. ...` flows, phase labels for visible tweens.
- Tombstones / change history / date stamps: `// moved from
  HandleNewRoundStart`, `TEST-ONLY(2026-07-31): ...`, `(2026-09-02
  type split)`. Git history is the source; plan/doc FILENAMES keep
  their dates (the date is part of the pointer).
- Body-visible "contracts": `// returns null when absent`,
  `// At least 1 to avoid errors`, units, loop direction, branch
  semantics, `// If already at bottom, no need to bury`.
- Commented-out code and Debug.Log walls (git keeps them).
- Section banners whose section is otherwise obvious.

### Keep families

- Decision rationale: WHY this design over the alternative
  (e.g. `scaleK: the whole offset is proportional to the card's live
  size (2026-08-16 decision)` - the date there was tolerated inside a
  kept decision note; new notes should omit it).
- External context: engine behavior, cross-file invariants, asset-side
  constraints (`reset = false`, prefab bake values, server column
  semantics).
- Anti-misread guards: looks redundant/wrong but is load-bearing
  (`index check done above; defensive re-check - prevents misuse`).
- Golden/demo pointers: `Golden: demo defaults -> s1=0.1216...`,
  `Ported 1:1 from docs/demo/X.html`.
- Plan pointers: `plan-xxx-2026-09-21 §3` (filename dates stay).
- TMP/Unity gotchas that the code cannot explain
  (`GetPreferredValues(string) measures in place`).

## Ruling 2 - English only

All comments in English. Glossary: 实体=creature, 现象=phenomenon,
被动=passive, 信徒=believer, 诅咒=curse, 遗言=deathrattle,
离开商店=exit-shop, 王座区=throne zone. String literals (cardDesc,
display names) are DATA and stay Chinese.

## Ruling 3 - VISUAL-FIX blocks are exempt

`VISUAL-FIX(YYYY-MM-DD):` blocks follow their own convention
(`docs/VisualBugPrevention_Guide.md` + `docs/RegressionChecklist.md`
row) and are reviewed separately; the audit never deletes them.

## Out of scope

- `Assets/DevLog.cs`: a dev log by nature - its content IS the point.
- `#region` directive names, string literals, `[Tooltip]` attributes.

## Tooling and workflow

- `python tools/scripts/comment_audit_stats.py [file]` lists comment
  blocks; `--files` / `--json` per-file stats; `--inject
  docs/CommentAudit.html` refreshes the tracker inventory after code
  changes.
- `docs/CommentAudit.html` holds the per-file verdicts (JSON embedded;
  st = clean / audited / applied).
- Audit workflow: read full script -> append entries -> mechanical
  verification (verdict lines must be lexer block starts,
  k+d+r = fresh block count) -> land only on the user's explicit
  「修改代码」 -> full EditMode suite must stay zero-drift.

## Writing new code

Same threshold applies while writing: do not add restating/narration
comments; leave a comment only for rationale, external context or an
anti-misread guard, in English, without dates.
