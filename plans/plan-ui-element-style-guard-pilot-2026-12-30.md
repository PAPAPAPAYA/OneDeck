# Plan: UI Element Style Guard Pilot (Chip + WorldButton)

> Status: implemented
> Evidence: 2026-12-30 — Chip guard migrated to resolved live usage-point style → named tier → declared usage point; targeted EditMode run UIElementStyleGuardTests (17 tests: 17 passed, 0 failed, 0 skipped, 0.454 s); fresh compile clean (isCompiling=false, Assembly-CSharp-Editor.dll newer than sources); UI Style Drift Report: 14 discovered variants (9 Chip, 5 WorldButton), 12 baselined violations (0 hard-fail: 3 Chip tier migration debts, 8 retained Chip palette literal entries, 1 WorldButton entry), 13 cleanup candidates, 43 unclassified warnings; PlanIndex rebuilt and --check passed.
> Note: Zero visual value changes. No prefab, scene, runtime script, or visual/style numeric value was modified.

Date: 2026-12-30 Owner: lead

## 1. Goal

Prevent recurrence of value/style drift for one UI element class spread across multiple prefabs. The pilot covers two element classes: `Chip` and `WorldButton` (`Tpl_WorldButton`). Chip is guarded through its **live usage points in `ShopHudPage.prefab`**: resolve the instance's effective style after page overrides, map the instance to an explicitly declared named tier, and compare each field with that tier's spec. Four live tiers are declared: `Rarity` (ChipRarityCommon/Uncommon/Rare), `Money` (ChipMoney), `Wins` (ChipWinsV2), and `WideStat` (ChipTotal/ChipIncome). Chip variant body defaults are no longer compared with `Tpl_Chip`; the old Chip `ProtectedStyleEqualsBase` rule and its baseline entries are superseded. WorldButton keeps its existing base-comparison rules. The pilot retains a data-driven manifest, an EditMode guard test, and a checked-in drift baseline (ratchet): new drift fails, existing drift is visible and can only shrink.

## 2. Scope

Created (Editor-only code plus test and data):

| File | Purpose |
|------|---------|
| `Assets/Scripts/Editor/UIElementStyleRegistry.cs` | Element-class manifest, registered font table, declarative rule table, evaluator/report, baseline JSON writer/parser, menu `Tools/UI/UI Style Drift Report` (Console output only, never writes assets). |
| `Assets/Scripts/Editor/UIElementStyleBaseline.json` | Existing-violation baseline keyed by `(elementClass, assetPath, ruleId, targetPath, propertyPath)` with observed/expected values. Read by the test and the menu report. |
| `Assets/Scripts/Editor/Tests/UIElementStyleGuardTests.cs` | EditMode guard tests including negative injection tests, stale-baseline detection, variant-discovery count assertions, and report grouping assertions. |

Modified:

| File | How |
|------|-----|
| `docs/PlanIndex.md` | Regenerated only, via `python tools/scripts/build_plan_index.py`. |

Non-goals: no visual/numeric fixes of existing drift; no prefab edits (including no cleanup of redundant overrides yet); no runtime scripts; no scenes; no PlayMode tests. Existing `ButtonMotionAndScrollbarTests` remain the source of truth for unified WorldButton motion and are only referenced, not modified.

## 3. Element classes and rules

Manifest entries live in `UIElementStyleRegistry.Manifest`. Each definition carries the element class, base prefab path, discovery folder(s)/prefix, known variant list, and the rule ids evaluated for it. Rule ids are stable strings because baseline keys reference them.

| Rule id | Element class | Hard fail | Meaning |
|---------|---------------|-----------|---------|
| `VariantOfBase` | Chip, WorldButton | Yes | Every discovered variant must be a prefab variant of the class base; the base itself must be a plain prefab (`PrefabAssetType.NotAPrefab`/`Model`/`Prefab` rules, base must not be `Variant`). Chip discovery is `Assets/Prefabs/ShopHud/Chip*.prefab` (9 variants). WorldButton discovery scans `Assets/Prefabs/ShopHud` and `Assets/Prefabs` for variants of `Tpl_WorldButton` (5 variants). Discovery count must be non-zero and must equal the manifest's known-variant list (keeps the test from going green on an empty set or silently missing a new variant). |
| `PaletteSlotBinding` | Chip | Yes | `Label` has `PaletteTint.slot == ChipText (12)` and `Panel` has `PaletteTint.slot == ChipBg (11)`; both components exist and are enabled. |
| `UsagePointTierDeclared` | Chip | Yes | Every live `HudChip` instance in `ShopHudPage.prefab` must have an explicit declaration in `UIElementStyleRegistry.ChipUsagePoints` and a declared tier spec. Missing or duplicate declarations fail; instances are never auto-clustered by numeric similarity. |
| `UsagePointTierStyle` | Chip | Baselined | Resolved live style fields (see §3.1) must match the instance's declared `ChipTierSpec`. Only the three known migration debts may be baselined; legal tier differences and variant body defaults are never violations. |
| `ProtectedStyleEqualsBase` | WorldButton | Baselined | Every serialized `PhysButton` field other than the five shared motion fields must equal the base's resolved value. Currently the only offender is `PriceButton` `authoredFaceSize` (True vs False). |
| `MotionEqualsShared` | WorldButton | Yes | Base and all variants must have `PhysButton` resolved `restShadow`, `hoverLift`, `hoverDuration`, `pressDuration`, `hoverOvershoot` equal to `PhysButton.Shared*` constants (tolerance 1e-5), referenced directly from code rather than copied literals. Redundant overrides whose value equals base are only cleanup candidates, not failures. |
| `FontRegistered` | Chip, WorldButton | Yes | Every resolved `TMP_Text` `fontAsset` in the prefab hierarchy must be one of the registered fonts: `RobotoCondensed-Regular SDF` and `RobotoCondensed-Bold SDF`. Bold is registered; for Chip, using the Bold family is legal and is validated against the declared tier spec, not against the base prefab. |
| `NoLiteralPaletteOverride` | Chip | Baselined | Variant must not serialize a literal override for PaletteTint-driven fields (`Label.m_fontColor`, `Panel.m_Color`). Redundant overrides equal to the base value are still violations and are additionally reported with a `redundant ==base` marker as zero-risk cleanup candidates. Plain scene instances have no modification list; the evaluator then infers the violation from a resolved-color divergence against base. |

Whitelist and warnings: layout (position/size/anchor/pivot/scale/rotation), content (name/text/binding key/format), `m_IsActive`/`m_Enabled`, and rule-managed fields are whitelisted and never reported. Any other unclassified serialized override (for example a variant palette slot change, WorldButton face color override, or removed component outside the guarded classes) is reported only as a warning in the menu report and does not fail the tests.

### 3.1 Chip resolved-style → named tier → usage-point model

The guard reads every live `HudChip` in `ShopHudPage.prefab` and evaluates the instance's **resolved (page-override effective) style**, never the `Chip*.prefab` body defaults in isolation. The instance name is mapped through the explicit `ChipUsagePoints` table to one of four declared tiers; tier assignment is declarative, not inferred from values (Money remains its own tier even when some values resemble another tier). Each declared tier has a `ChipTierStyleSpec` in `UIElementStyleRegistry.ChipTierSpecs`.

Common resolved style across all seven live instances: TMP font `RobotoCondensed-Bold SDF`, fontStyle Normal, characterSpacing 0, horizontal alignment Center, vertical alignment Middle, font color `#D1CDC8FF`, Label localScale (1, 1), Label anchoredPosition.x 0, Panel sprite 9-sliced `RoundedCorner.png`, Panel color `#1A3037B2`, Panel localScale (0.8, 0.8), root localScale (1, 1, 1).

| Tier | Live instance | Content format (not a style field) | fontSize / lineSpacing | Label rectSize / anchoredPosition.y | Panel size |
|------|---------------|------------------------------------|------------------------|------------------------------------|------------|
| Rarity | ChipRarityCommon | `✦\n{0}%` | 5 / -50 | 1.51×0.74 / 0.02 | 2.0×1.5 |
| Rarity | ChipRarityUncommon | `✦✦ \n{0}%` | 5 / -50 | 1.52×0.70 / 0.02 | 2.0×1.5 |
| Rarity | ChipRarityRare | `✦✦✦ \n{0}%` | 5 / -50 | 1.49×0.75 / 0.02 | 2.0×1.5 |
| Money | ChipMoney | `${0}` | 10 / 0 | 2.25×0.62 / 0 | 2.3×1.5 |
| Wins | ChipWinsV2 | `🜲\n{0}` | 5 / -50 | 0.70×0.50 / 0.02 | 0.85×1.5 |
| WideStat | ChipTotal | `TOTAL\n{0}/{1}` | 5 / 0 | 2.05×0.50 / 0.02 | 2.1×1.5 |
| WideStat | ChipIncome | `+ ${0}/\nROUND` | 5 / 0 | 2.05×0.50 / 0 | 2.1×1.5 |

Guarded fields cover at least: resolved TMP font asset/family, fontStyle, fontSize/fontSizeBase, lineSpacing, characterSpacing, horizontal/vertical alignment, font color; Label RectTransform sizeDelta, anchoredPosition.x/y, localScale; Panel SpriteRenderer sprite, drawMode (9-sliced), size, color, and Panel localScale; root localScale. Format strings and content text are content templates, not style and are excluded. Overall page placement, hierarchy, sibling order, and layout anchors/pivots are layout exemptions.

Excluded from live tier coverage: legacy `ChipHearts` and `ChipWins` (referenced only by old `ShopHudPageV2.prefab`, not present in live `ShopHudPage.prefab`). `Tpl_Chip` and variant bodies remain subject to discovery/registration/palette checks, but Chip is never compared for equality against `Tpl_Chip` or variant body defaults; a body default differing from the live page override is not a violation.

Migration debts (the only Chip tier baseline entries, all keyed to `ShopHudPage.prefab`):

- Rarity canonical Label rectSize is `ChipRarityCommon` `1.51×0.74`. `ChipRarityUncommon` `1.52×0.70` and `ChipRarityRare` `1.49×0.75` are baselined as two entries.
- WideStat canonical Label anchoredPosition.y is `ChipIncome` `0`. `ChipTotal` `0.02` is baselined as one entry.

Old Chip base rule cleanup: the previous `ProtectedStyleEqualsBase` application to Chip variant bodies and all 22 baseline entries it produced are removed. Chip's `NoLiteralPaletteOverride` rule (with its 8 retained baseline entries) and `PaletteSlotBinding`/`FontRegistered` hard rules remain. WorldButton's `ProtectedStyleEqualsBase` rule and its PriceButton baseline entry are unchanged.

## 4. Implementation notes

- Chip tier evaluation reads live `HudChip` instances from `ShopHudPage.prefab` and compares resolved serialized values (TMP, RectTransform, SpriteRenderer) against the explicit declared tier spec. `EvaluateInstance` can evaluate an individual live vs injected instance for negative tests; `EvaluateRepository` evaluates all live usage points once.
- Prefab variant overrides for retained rules are read from `PrefabUtility.GetPropertyModifications(variantAsset)`; for plain scene instances the API returns null, so the evaluator falls back to resolved divergence (used by the negative injection test).
- Hard-fail rules are rejected if they appear in the baseline document; the baseline test fails on any hard-fail violation in the repository.
- `Tools/UI/UI Style Drift Report` calls `EvaluateRepository()`, `LoadBaseline()` and `BuildReportText(...)`, then `Debug.Log`s the grouped report: discovered variants per class, violations grouped by class/asset, cleanup candidates, unclassified warnings, and baseline status/parse errors. It does not write any file or asset.

## 5. Baseline semantics (ratchet)

`UIElementStyleBaseline.json` (`schemaVersion: 1`) stores entries with:

- `key`: `elementClass|assetPath|ruleId|targetPath|propertyPath`
- `elementClass`, `assetPath`, `ruleId`, `targetPath`, `propertyPath`
- `observed`, `expected`

Test assertions (`UIElementStyleGuardTests`):

1. No hard-fail violations exist in the repository (including unclassified/undeclared live Chip usage points).
2. No baseline entry uses a hard-fail rule.
3. Current violation set is a subset of the baseline; a new key fails with asset path, target/property, observed and expected, plus a paste-ready baseline JSON snippet.
4. For every current violation, `observed` equals the baselined observed value; changing a value to a different bad value counts as a new violation and fails the same way.
5. Every baseline entry must still be present in the current report; a stale entry (fixed or removed prefab) fails the test and names the key to delete.
6. Malformed/duplicate baseline entries are reported as errors and fail the test.

Workflow: new drift fails, copy the printed JSON snippet into the baseline only when the drift is accepted debt; when a violation is fixed, delete its baseline entry (the stale-entry failure names it); re-run until green. Baseline can only shrink unless an intentional, reviewed baseline edit accepts new debt.

## 6. How to extend or clear

- New live `Chip` usage point: add the instance name to `UIElementStyleRegistry.ChipUsagePoints` with an explicit tier, or add a new declared tier spec; undeclared instances are hard fails. New `Chip` variant prefab: create `Assets/Prefabs/ShopHud/Chip<Name>.prefab` as a variant of `Tpl_Chip`; append it to the `Chip` definition's known-variant list (discovery count assertion otherwise fails); retain palette/font/registration rules. Live style is validated only at declared usage points.
- New `WorldButton` variant: create a variant of `Tpl_WorldButton` under `Assets/Prefabs/ShopHud` or `Assets/Prefabs`; append it to the WorldButton known-variant list; check `MotionEqualsShared` and font registration.
- New element class: add an `ElementClassDefinition` (base prefab, discovery folder/prefix, known variants, rules), extend the evaluator rule switch if a new rule is needed, add the new rule id to the fixed rule table, add tests, and extend the baseline schema usage. Keep all of this Editor-only under `Assets/Scripts/Editor/`.
- Add a registered font: append its asset path/guid to `RegisteredFonts` and update this plan.
- Clean up existing debt: bring the live instance to its tier spec (or update the tier spec intentionally), or delete a retained literal override; run the test to get stale baseline keys; remove those entries; re-run green. Cleanup candidates are listed by the menu report.

## 7. Residual debt (12 baselined entries)

Chip (3 tier migration-debt entries on live `ShopHudPage.prefab`):

| Asset / target | Rule / property | Observed | Expected | Note |
|----------------|-----------------|----------|----------|------|
| ShopHudPage.prefab `ChipRarityUncommon/Label` | UsagePointTierStyle `m_SizeDelta` | (1.52, 0.7) | (1.51, 0.74) | Rarity canonical is ChipRarityCommon |
| ShopHudPage.prefab `ChipRarityRare/Label` | UsagePointTierStyle `m_SizeDelta` | (1.49, 0.75) | (1.51, 0.74) | Rarity canonical is ChipRarityCommon |
| ShopHudPage.prefab `ChipTotal/Label` | UsagePointTierStyle `m_AnchoredPosition.y` | 0.02 | 0 | WideStat canonical is ChipIncome |

Chip palette literal cleanup debt (8 retained `NoLiteralPaletteOverride` entries, not tier/base-style comparisons):

| Asset | Property | Note |
|-------|----------|------|
| ChipHearts | `Label.m_fontColor`, `Panel.m_Color` | redundant ==base cleanup candidate |
| ChipMoney | `Label.m_fontColor` | redundant ==base cleanup candidate |
| ChipRarityCommon | `Label.m_fontColor`, `Panel.m_Color` | redundant ==base cleanup candidate |
| ChipRarityRare | `Panel.m_Color` | redundant ==base cleanup candidate |
| ChipRarityUncommon | `Panel.m_Color` | redundant ==base cleanup candidate |
| ChipWins | `Panel.m_Color` | redundant ==base cleanup candidate |

WorldButton (1 entry across 5 variants):

| Asset | Rule / property | Observed | Expected | Note |
|-------|-----------------|----------|----------|------|
| PriceButton | ProtectedStyleEqualsBase `PhysButton.authoredFaceSize` | True | False | added replacement Label game object (m_RemovedGameObjects/m_AddedGameObjects) |

Cleanup candidates (13, zero-risk redundant overrides equal to base; not failures):

- Chip literal palette overrides (8): ChipHearts `Label.m_fontColor` + `Panel.m_Color`; ChipMoney `Label.m_fontColor`; ChipRarityCommon `Label.m_fontColor` + `Panel.m_Color`; ChipRarityRare `Panel.m_Color`; ChipRarityUncommon `Panel.m_Color`; ChipWins `Panel.m_Color`.
- WorldButton redundant PhysButton overrides (5): PriceButton `denyShift`, `hoverLift`, `restShadow`; RerollButton `hoverLift`, `restShadow`.

The 43 unclassified warnings cover whitelisted-adjacent overrides reported for visibility only; they do not fail tests and are not in the baseline (layout/content/children/Enabled/other non-guarded components).

## 8. Verification

- Fresh compile: `refresh_unity` (compile request), `isCompiling=false`, zero compile errors, `Assembly-CSharp-Editor.dll` mtime newer than modified Editor sources.
- Targeted EditMode run (filter `UIElementStyleGuardTests`): 17/17 passed, 0 failed, 0 skipped, 0.454 s. Coverage: repository baseline green; no hard-fail violations; baseline has no hard-fail entries; baseline has exactly 3 live Chip tier debts and no Chip base-rule entries; live page resolves 7 instances across 4 declared tiers with resolved font/size/spacing/alignment/rect/panel values; all live chips pass with only accepted debts; legal cross-tier differences pass; same-tier drift in fontSize/characterSpacing/alignment/localScale/Panel size/color fails; undeclared live chip hard fails; wrong declared tier fails; variant body defaults differing from live page do not trigger style violations; legacy V2 ChipHearts/ChipWins excluded; stale tier baseline and hard-fail baseline entries rejected; injected PaletteTint slot hard fail; injected PhysButton restShadow hard fail; report groups drift/cleanup/warnings.
- Menu: `Tools/UI/UI Style Drift Report` emits a grouped report (14 discovered variants, 12 baselined violations, 0 hard-fail, 13 cleanup candidates, 43 unclassified warnings) and writes nothing.
- PlanIndex: `python tools/scripts/build_plan_index.py` run, `--check` passed; only generated PlanIndex changes for this plan were committed.
- No prefab/scene/runtime script/art/visual numeric value changed; no Play Mode tests were run.
