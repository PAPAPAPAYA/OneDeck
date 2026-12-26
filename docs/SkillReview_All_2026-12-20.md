# Project Skill Review — 2026-12-20

Scope: every directory under `.agents/skills/` (18 at intake), plus two stray `.skill` files. Method: read each skill, compare factual claims with current source/prefab snapshots and local evidence, run safe scripts, fix drift, delete superseded material, and make repeatable invariants executable where practical. **Not live-verified:** Notion content/schema/tokens, Alibaba cloud execution, player-data report rendering, or new Play Mode runs. Play Mode is user-gated; the earlier `unity-playmode-verify` live evidence is recorded separately in [SkillReview_PlayModeVerify_2026-12-20.md](SkillReview_PlayModeVerify_2026-12-20.md).

## Outcome

| Skill | Verdict | Evidence / changes | Remaining risk |
|---|---|---|---|
| `check-shop-pool-ref` | Fix + keep | Script converted to LF; allowlist `0_Common`/`1_Uncommon`/`2_Rare`; excludes baseline ZOMBIE; CRLF in 8 meta files normalized before GUID comparison. `bash -n` passes; run: eligible 113, pool 113, missing 0, orphaned 0. | Future exception folders need explicit allowlist update. |
| `unity-card-listener-check` | Fix + keep | Audit snapshot rerun: 110 cards. Fixed `回合开始` wrongly treated as `OnRoundEnd`; only current matching handler was `BeforeRoundFinished`; removed family-wide alias in skill and `docs/check_card_desc_vs_responses.py`. Report regenerated. | Keyword semantic classifier still needs human review; not a proof of behavior. |
| `unity-card-playmode-test` | Fix + keep | Removed false instruction to reset chain guards between triggers: `CloseOpenedChain()` preserves history (`CombatManager.cs:923-925,954-956`); setup/cleanup reset only for fresh harness generation. Same-generation second TWIN trigger must be blocked (expect 0), first expects 2. Gate now checks `AnimationStateTracker.HasActiveBatch || GamePause.GameplayBlocked`, pending events queue and require unpaused advancing frames. Determinism wording narrowed to seeded combat Deck/Target. Templates updated. | Templates not recompiled/run in Play Mode this sweep; two reference files still use legacy 3.0 card paths that exist on disk. |
| `unity-card-factory` | Fix + keep | Replaced old `takeUpSpace` instruction with `physicalDeckCard` + `occupiesDeckSlot`; corrected EXILE_BERSERKER binding example; replaced false-green reflection smoke direction with real-prefab HeadlessCardBridge tests; Notion plugin instead of token helper; pool check excludes baseline; Infinity Gate acknowledged. Added metadata date. | Notion/live creation flow not executed. |
| `unity-card-infinity-check` | Rewrite to preflight | Old finite trigger/resource checklist could miss new mechanisms and contradicted current L0/L1/RunBudgetSim rules. New text emits unverified hypotheses only and routes to `LoopDetection()` (fatigue off)/PROVEN evidence; removed 3.0 rule file and arbitrary example verdicts. | A heuristic candidate list is not a verdict; new mechanism regressions still need simulator tests. |
| `unity-card-pool-audit` | Rewrite + keep method | Removed stale counts/examples/thresholds as current facts; source is live `ShopPoolRef` + current prefab snapshot; Notion is design ledger, not config truth. Deleted unsafe, duplicative Notion updater script (unchecked JSON/auth parsing; violated audit-only role). | Sparse design-intent judgments remain human; no live Notion fetch. |
| `unity-notion-card-sync` | Fix + keep | Corrected Notion plugin names; clarified active pool ≠ directory, so ZOMBIE is not shop material; kept last-match cardTypeID and multiline pitfalls. Extraction script compiles/runs: 114 current 4.0 prefabs incl. baseline. | No live Notion read/write performed. |
| `unity-card-design-documenter` | Fix + shrink | Removed retired 3.0 folder and references to nonexistent fields (`isMinion`, cost fields). Now records current CardScript fields and serialized listener calls as snapshot evidence. Deleted obsolete 13 KB C# and per-card templates. | No requested export run; templates are not executable code. |
| `unity-read-prefab-serialized` | Fix + shrink | Replaced stale 3.0 field-list templates with current fields and no-assumption SerializedObject workflow; warns stale assembly and compile refresh. Deleted obsolete C# template file. | Tool usage remains instruction; automated checks can only validate syntax/docs. |
| `unity-skill-review` | Fix + update | Risk-driven rotation rather than outdated quarterly claim; static-only fallback, facts/evidence requirement, live hook table updated to current existing skills. | Future date drift must be checked by scripts/tests; review itself stays judgment-heavy. |
| `unity-onedeck-stats-report` | Keep, metadata fix | Script compiles and `--help` works; report notes no player-data presence assumed. | Not run against real persisted data. |
| `alibabacloud-workbench-cli` | Shrink + keep | 349-line vendor manual compressed to concise safety/credential/exec/transfer/session/error workflow; version-specific flags deferred to `workbench --help`. | No Alibaba CLI/account verification. |
| `unity-playmode-verify` | Fix + keep | Detailed report above; later sweep fixed stale probe assumptions (see report). | Open items tracked in linked report; new changes need user-authorized live run. |

## Deleted

- `alibabacloud-find-skills` — discovery/marketing wrapper for the same Alibaba CLI family; no unique verified execution value, overlapped workbench skill. Eight files removed.
- `check-default-enemy-deck-pool` — obsolete workflow around deprecated default-enemy pool; safe replacement is prefab/deck tests, not prose.
- `one_deck_monte_carlo` — stale analysis-only skill with no current executable entry point; historical balance conclusions not reliable.
- `unity-zombie-balance-audit` — not in active DSH catalog; obsolete special-case report regenerator overlapping pool audit.
- `unity-card-test-planning` — duplicated playmode-test/verify decisions and still queried retired 3.0 cost fields; replaced by writing real tests.
- stray `.agents/skills/unity-card-design-documenter.skill` and `unity-card-test-planning.skill` bundles — archive copies duplicating the live directories.
- Supporting files removed after verification: stale infinity-rules.md, obsolete documenter/read-prefab templates, redundant pool-audit Notion updater.

## Enforced instead of prose

- `check-shop-pool-ref` script is now an executable pool invariant: eligible 113, pool 113, missing 0, orphaned 0.
- `docs/check_card_desc_vs_responses.py` is rerunnable; round-boundary mapping tied to actual event semantics. It is a heuristic audit, not a guaranteed complete parser.
- `SkillReviewRegistryTests` checks registry↔skill-directory equivalence, report links, non-empty frontmatter descriptions, frontmatter names/dates, registry dates matching each `last_reviewed`, every relative Markdown link inside `.agents/skills/`, and absence of duplicate `.skill` archives. Filtered Unity EditMode run after compile: **3/3 passed** (0 failed/skipped); `Assembly-CSharp-Editor.dll` mtime is later than the test source.
- Recurring false assumptions (guard reset between triggers, treating boundary aliases as synonyms, treating directory as pool, default baseline injection, old field names) were corrected at source and, where safe, encoded in scripts/tests. They should become focused tests when the behavior is executable; do not re-add them as prose.

## Limitations

No one has validated live Notion writes, Alibaba cloud operations or player-data HTML rendering in this review. No new Play Mode run was performed. Static facts may age; risk-triggered re-review is required when referenced source changes. See the canonical [SkillReview_Registry.md](SkillReview_Registry.md) for current status.
