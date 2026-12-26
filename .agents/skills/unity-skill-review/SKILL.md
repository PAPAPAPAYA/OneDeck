---
name: unity-skill-review
description: Audit OneDeck project skills for staleness and factual drift against the current codebase. Use when asked to review, audit, or validate a skill under .agents/skills, refresh outdated skill content, or run the skill review rotation.
last_reviewed: 2026-12-20
---

# Unity Skill Review (Meta-Skill)

This skill defines the review process for skills under `.agents/skills/`. Skills rot silently as APIs, prefab bindings, commands, and constraints drift. Read the target end to end; a green markdown file is not evidence.

## 1. Three-Phase Process

Run the phases in order. Do not skip Phase 2 — a review that only reads files misses broken workflows (the inaugural review's live test was initially blocked by an MCP disconnect and was only completed after reconnection).

### Phase 1: Static Verification

1. Read the target skill end to end.
2. Extract every **factual claim**: API/class/field names, file paths, line-number references, prefab bindings, compiler/tool constraints, expected values.
3. Verify each claim against the current source of truth:
	- Code claims -> the actual `.cs` files (`Grep`/`Read`, or `unity_reflect` for live API shape).
	- Prefab claims -> prefab YAML or `execute_code` serialized reads (use the `unity-read-prefab-serialized` skill).
	- Path claims -> `Glob`.
4. Sweep **sibling skills** for the same claim — errors found in one skill are often copy-pasted into others (the codedom ban had spread to 5 skills).

### Phase 2: Live Verification

Execute the skill's core workflow once, end to end, using its own instructions and nothing else. A skill passes live verification only if a reader following it literally reaches the documented expected output. Use the per-skill hook in Section 3.

- If live execution is blocked (MCP disconnected, missing fixture, etc.), record the blocker in the report's Section 1 and schedule completion — do not silently downgrade to static-only.
- If live execution cannot be done safely (paid external API, absent credential, destructive write), do not run it; record the blocker, give the exact verification command, and label the verdict static-only with unverified items.
- Judge durable output (`read_console`, generated files, `run_tests` results), not vibes.

### Phase 3: Follow-up Log

1. Write the report to `docs/SkillReview_<SkillName>_<YYYY-MM-DD>.md` using `references/skill-review-template.md`.
2. Apply the accepted fixes (or hand them to the user, per the project's code-change policy).
3. Record what was applied in the report's Follow-up section, with the date.
4. Update `docs/SkillReview_Registry.md` (last-reviewed date, report link, open items). `Assets/Scripts/Editor/Tests/SkillReviewRegistryTests.cs` enforces one row per skill directory, clean frontmatter name, and reviewed report links; run it (Unity EditMode) after metadata/report edits.
5. Update the target skill's `last_reviewed:` frontmatter field.
6. If the skill was retired, delete its directory and row; preserve the dated report and its reason.

## 2. Report Format

Fixed sections (see `references/skill-review-template.md`):

1. **Live Test Status** — executed/blocked, results, environment.
2. **Factual Errors** — each with evidence (`path:line`).
3. **Structural / Architectural Issues**.
4. **Verified-Accurate Claims** — claims confirmed correct, so the next review only needs to check deltas. Never skip this section; it is what makes reviews cheaper over time.
5. **Recommendations (Prioritized)**.
6. **Follow-up Log** — what was applied, when.

## 3. Per-Skill Live-Verification Hooks

| Skill | Live verification hook |
|-------|------------------------|
| `unity-card-playmode-test` | With user authorization, run `.agents/skills/unity-card-playmode-test/references/twin-striker-smoke-test.cs` via `execute_code` in Play Mode at combat start; expect TWIN-STRIKER-1 = 2 damage and TWIN-STRIKER-2 = 0 new damage (same-generation guard blocks it), with zero console errors |
| `unity-playmode-verify` | Run `.agents/skills/unity-playmode-verify/references/shop-roll-feedback-probe.cs` in a settled shop session; expect `[PROBE DONE]` with pass >= 1, then run one real phase-entry (T1) pass for item 3. Read the current limits in the skill first; do not force a negative-case verdict from green shop probes |
| `unity-read-prefab-serialized` | Read one known prefab with the current `SerializedObject` workflow; diff emitted component values against the prefab YAML |
| `unity-card-design-documenter` | Run its current serialized-data sweep on one prefab folder; verify field names against `CardScript` and check the output makes no inferred effect claims |
| `unity-card-listener-check` | Run the extraction snippet + matcher on the current card set; spot-check 3 cards' report entries against their actual listener bindings |
| `unity-card-infinity-check` | Static preflight only: the authoritative verdict is the live Infinity Gate scan; verify the skill still points to `RunBudgetSim.Options.LoopDetection()` and does not claim a finite rule list is exhaustive |
| `unity-card-factory` | Inspect one current 4.0 prefab against the skill's field bindings and smoke-test references; do not build a new card merely to review the doc |
| `unity-card-pool-audit` | Pull the live Notion rows, compute the eligible pool denominator from `ShopPoolRef`, and verify every number/example is live or clearly dated history; do not write Notion during review |
| `unity-notion-card-sync` | Compare the documented extractor/output paths with the current helper, run the read-only extraction, and diff at least three fields per sample row |
| `check-shop-pool-ref` | Run `bash .agents/skills/check-shop-pool-ref/scripts/check-shop-pool.sh` and verify non-zero exit on a synthetic missing GUID |
| `unity-onedeck-stats-report` | Generate the HTML from the current persistence JSON in a temp output; verify fields and denominator labels match the current script output |
| `alibabacloud-workbench-cli` | `workbench version` and `workbench --help` only; do not issue remote commands, authenticate, or spend cloud resources during review |
| `unity-skill-review` (self) | Execute one review of another skill following this document literally; verify the report matches the template and the registry gets updated |

For a **new skill** not in the table: derive the hook from the skill's own "expected output" claims, run it, and add the hook to this table as part of the review.

## 4. Rotation & Tracking

- **Registry:** `docs/SkillReview_Registry.md` — one row per skill (last-reviewed date, report link, open items). Update it at the end of every review. The machine check lives in `Assets/Scripts/Editor/Tests/SkillReviewRegistryTests.cs`; run it in Unity EditMode with a clean scene.
- **Cadence:** review by risk, not calendar alone: any skill whose referenced code changed since `last_reviewed`, or whose last review is older than 3 months, jumps the queue. The old "one per quarter" cadence is retired.
- **Priority rule:** review skills that reference the most source code first — code evolves fastest, so their documents rot first. A skill whose claims touch files changed since its `last_reviewed` date jumps the queue.
- **Staleness rule:** any claim, challenge-table row, or template older than 3 months without re-verification is suspect — re-verify before relying on it, and record the new date.

## 5. Reviewer Checklist

- [ ] Skill read end to end; factual claims listed
- [ ] Every claim verified against current source/prefabs (evidence recorded as `path:line`)
- [ ] Sibling skills swept for the same claims
- [ ] Live hook executed (or blocker recorded and follow-up scheduled)
- [ ] Report written from the template, all 6 sections present
- [ ] Verified-accurate claims recorded (Section 4)
- [ ] Accepted fixes applied; Follow-up Log filled in
- [ ] `docs/SkillReview_Registry.md` updated and `SkillReviewRegistryTests` passes
- [ ] Target skill's `last_reviewed:` frontmatter updated
- [ ] Hook table (Section 3) updated if the skill changed shape

## 6. Reference

- **Report template:** [references/skill-review-template.md](references/skill-review-template.md)
- **Worked example:** `docs/SkillReview_PlayModeTestSkill_2026-07-18.md`
- **Registry:** `docs/SkillReview_Registry.md`
