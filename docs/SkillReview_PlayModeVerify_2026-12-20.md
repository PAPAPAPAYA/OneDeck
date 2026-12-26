# Skill Review: `unity-playmode-verify`

**Date:** 2026-12-20
**Subject:** `.agents/skills/unity-playmode-verify/SKILL.md` (391 lines)
**Method:** Static verification against the current source and scene serialization, a sweep of sibling Play-mode skills, and live Unity 6000.3.9f1 Play Mode runs of both outer-loop harnesses. Registry reconciliation covers every directory under `.agents/skills/`.

---

## 1. Live Test Status (Executed)

**Environment:** Unity 6000.3.9f1, GameScene, Play Mode. `Application.runInBackground = true` was set for the session. No OS pointer, wheel or human visual judgement was used.

| Run | Observed result | What it proves |
|---|---|---|
| `OneDeckPlayTools.OuterLoopMatrixProbe.StartRun()` | `[PROBE DONE] pass=78 fail=0 skip=0` | Pack seeding, authored faces and wrapped grid, settle interaction, shield/price and cleanup cases. Tier T3(seed)+T2(driver/snapshot). |
| `OneDeckPlayTools.OuterLoopRevealProbe.StartRun()` | `[PROBE DONE] pass=22 fail=0 skip=0` | OLR-1..7: reveal-dim coverage, enlarge, wheel lock, owned-card suppression, fade/exit cleanup, rapid reuse and zero-pack controls. Tier T3(seed)+T2(driver/snapshot). |

The first OLM run exposed a **probe false negative**, not a product defect. `OuterLoopUiSnapshot` supplied the whole render subtree as `faceRect`; the two intentionally peeking backs made pack 1's union wider than one authored face, so the wide-row grid assertion failed. The fix distinguishes `authoredFaceRect` (`Pack<i>/Visual/Face`) for face size and grid centres from `faceRect` for whole-stack containment/overlap (`Assets/Scripts/Editor/PlayTools/OuterLoopUiSnapshot.cs:78-79,428-439`; `Assets/Scripts/Editor/PlayTools/OuterLoopMatrixProbe.cs:293-338`). After the fix, 6a-d and 6b-d pass with four and five independent authored faces while the stacks still contain the peeking backs. This is a harness-maintenance lesson: a geometric assertion must state which object it measures; do not weaken it to hide a real overlap.

During the live Play-mode sessions, the console emitted a forced-exit warning (`DOTWEEN ... startup failed ... Transform destroyed`). The worked `shop-roll-feedback-probe.cs` case 3 was edited but not run, so this warning is not evidence about that probe. No compile errors were observed. The residual T1 work is listed in section 5: real Result→Shop visual/pointer evidence and the previously unprobed enlarged-card/input-block cases are not converted into claims of live proof.

---

## 2. Factual Errors in the Skill

### 2.1 Entry-readiness timing is stale

**Claim (old 2.2 / 5.2 / worked probe):** the bypass branch starts feedback within about 0.15 s, and a transition-latched wait is capped at about 0.6 s.

**Current code:** `Assets/Scripts/UXPrototype/ShopUXManager.cs:122` defines `EntryTransitionSafetyCap = 3f`. The coroutine computes `settle = Mathf.Max(0f, utilityRollFeedbackEntryDelay)` and `safetyCap = settle + EntryTransitionSafetyCap`, then loops while `waited < safetyCap && (waited < settle || PhaseTransitionDriver.IsTransitioning)` (`ShopUXManager.cs:1717-1720`). The field defaults to 0.6 s (`ShopUXManager.cs:117`). There is no transition-clear-only exit, and even config-off/headless no-driver waits the settle floor.

**Impact:** the old 0.15 s bypass assertion and ~0.6 s cap assertion both contradict the current wait loop: the floor applies unconditionally and a held latch extends past it. Updated SKILL rows 2.2 and 5.2 plus the worked probe now assert the unconditional settle, latch extension past the settle, and bounded backstop. These two edited cases are static-verified only; no Play test was run for this probe on 2026-12-20.

### 2.2 Panel-card scale is not asymmetric

**Claim:** a shelf utility bought into the panel kept the shelf scale instead of the scaled panel size.

**Current code:** spawn computes `physCardSize * (occupiesDeckSlot ? 1f : utilityPanelCardScale)` (`ShopUXManager.cs:902`), and purchase applies `physCardSize * utilityPanelCardScale` immediately (`ShopUXManager.cs:1211-1221`). `utilityPanelCardScale` defaults to 1 (`ShopUXManager.cs:92`) and is 1 in `Assets/Scenes/GameScene.unity:2545`. Both paths are normalized to the same panel scale.

**Impact:** diagnosing "panel card larger than neighbours" as a bypass sends the reviewer to an already-fixed cause. Gotcha 14 now says verify both targets; it does not claim one path is currently broken.

### 2.3 The outer-loop harness inventory and evidence were incomplete

The skill named the outer-loop harness generally but did not expose the new reveal-dim suite or the real Result→Shop scenario helper. It also left the matrix status at the prior run rather than the current 78/0 result.

**Current state:** `Assets/Scripts/Editor/PlayTools/OuterLoopRevealProbe.cs:9-24,64,92-97,135-532` is the T3+T2 reveal suite; its OLR-1..7 checks cover centred/covered dim, enlarge, wheel lock, owned buttons, fade/exit cleanup, rapid reuse and zero-pack controls. `Assets/Scripts/Editor/PlayTools/OuterLoopResultToShopScenario.cs:8-12` stages a real Result→Shop setup for landing evidence. `OuterLoopMatrixProbe.cs:293-338` now measures authored faces separately from visual stacks. The SKILL file list/status and reference headers record these facts; unexecuted real-world steps remain T1.

### 2.4 The executable worked example asserted the superseded contract

`.agents/skills/unity-playmode-verify/references/shop-roll-feedback-probe.cs` still asserted a sub-0.15 s bypass, released the transition latch too early for the extension check, and retained the panel-asymmetry explanation.

**Current state:** lines 546-594 now test (3a) no-transition settle as `settle - 0.12 .. settle + 0.25`, then set `_transitioning` true, sample at +0.9 s, restore it in `finally`, and assert the still-latched wait is at least `settle + 0.2`. Header/status comments distinguish items 1-2,4-5 (live 2026-12-06) from the static-only rewrite of item 3. This removes a reference that contradicted its own main instructions.

---

## 3. Structural / Architectural Issues

- **Registry drift:** the registry listed 10 of the 18 actual skill directories, had no report column entry for this skill, and could not distinguish a metadata date from a completed review. See the appendix for the reconciled inventory. Several skills have no `last_reviewed` field and `one_deck_monte_carlo` has no YAML frontmatter; that is a discovery risk, not proof that their content is stale. `Assets/Scripts/Editor/Tests/SkillReviewRegistryTests.cs` now makes this class fail an EditMode test if a `SKILL.md` directory is missing/duplicated in the registry or a report link is dangling.
- **Evidence status was too coarse:** the old SKILL relied on a live date at the top after its example probe had drifted. The skill now labels each live-run claim and the exact case-level gap. Keep this split whenever a probe is edited without a rerun.
- **Pending coverage is real work, not prose debt:** item 3's real phase-entry leg, enlarged-card skip, and input-block extension remain open. The new OLR suite passes its automated leg, but T1 real cursor/wheel/human look and `OuterLoopResultToShopScenario` end-to-end landing remain manual or pending.
- **Executable references need the same review as code:** the OLM false negative and stale worked-probe assertions were both in executable verification material. A future review should compile and run the referenced probe in the same change window as the skill, or explicitly mark it static-only. No new prose-only rule was added for this recurring class.

---

## 4. Verified-Accurate Claims (for the record)

- Routing boundary: general Play-mode verification owns non-card-effect evidence, while `unity-card-playmode-test` owns combat card effects (`SKILL.md:9`).
- Entry delay, safety cap and `Mathf.Max` clamping match the current source at `Assets/Scripts/UXPrototype/ShopUXManager.cs:117-122,1717-1720`.
- Panel-card normalization now matches spawn and purchase (`ShopUXManager.cs:92,902,1211-1221`) and the scene value (`Assets/Scenes/GameScene.unity:2545`).
- The outer-loop harness file set, menu hook and status are consistent with the live editor-assembly probe classes referenced in section 1; the reveal suite reports its own evidence tier at `OuterLoopRevealProbe.cs:24,64,92-97`.
- The automated outer-loop runs are reproducible side-effect probes in GameScene Shop: the matrix run returned 78/0/0, the reveal suite 22/0/0, and Play Mode was stopped afterward. A 2026-12-06 evidence date from the old review is not reused as evidence for today's modified cases.
- Sibling scope check: the skill still sends card-effect verification to `unity-card-playmode-test`; its new references do not duplicate the Strategy B combat-effect workflow.

---

## 5. Recommendations (Prioritized)

1. **Keep the live outer-loop references in the skill, but schedule the three unproven rows explicitly:** run the worked `shop-roll-feedback-probe.cs` case 3 on a settled shop, then cover enlarged-card skip and input-block extension. Record actual counters/evidence before changing their status.
2. **Do not call T1 complete from the T2/T3 suites.** Run `OuterLoopResultToShopScenario` through the actual Result→Shop path and retain the manual real-pointer/wheel/visual checklist. The probe tier labels are deliberate.
3. **Reconcile unreviewed skills before claiming coverage.** Registry now lists all 18, with `never`, missing metadata, or unverified metadata dates kept distinct. Add missing `last_reviewed`/frontmatter through a normal skill edit; do not backdate a review.
4. **When a probe changes, rerun before citing it.** Case 3 here is static-only today; a green older suite does not prove it. Keep probe geometry/path edits paired with a live rerun and evidence line.
5. **Next rotation input:** there are no saved reports older than this one that substantiate the other metadata dates. Treat frontmatter 2026-09-01/2026-09-05/2026-12-06 claims as assertions to verify, not review completion.

---

## 6. Follow-up Log

- 2026-12-20: Added this report; updated `unity-playmode-verify/SKILL.md` frontmatter to `last_reviewed: 2026-12-20`, corrected entry timing/panel normalization, updated the outer-loop evidence and open items.
- 2026-12-20: Corrected `references/shop-roll-feedback-probe.cs` case 3 (unconditional settle + latch extension, restored in `finally`), status text, and matrix reference header after live 78/0/0 and 22/0/0 runs.
- 2026-12-20: Fixed OLM measurement to use `authoredFaceRect` while retaining the whole-subtree `faceRect` check; live run is recorded in section 1. No product runtime behaviour changed; corrected the stale spawn-only scale comment beside the purchase path.
- 2026-12-20: Reconciled `docs/SkillReview_Registry.md` to 18 actual skill directories and linked this report; old unverified dates are marked, not promoted. Added `SkillReviewRegistryTests.Registry_ListsEverySkillAndEveryLinkedReportExists` so future directory/registry/link drift fails an EditMode test; filtered EditMode run passed 1/1 (0.31 s).

---

## Appendix A. Registry Reconciliation

The full-rotation reconciliation was completed in [SkillReview_All_2026-12-20.md](SkillReview_All_2026-12-20.md). The canonical live table is `docs/SkillReview_Registry.md`; later work deleted obsolete skills and corrected two stale claims found during the sweep (generation-guard lifetime in `unity-card-playmode-test`, round-boundary event aliasing in the listener checker). This report remains the detailed evidence for the `unity-playmode-verify` review only.
