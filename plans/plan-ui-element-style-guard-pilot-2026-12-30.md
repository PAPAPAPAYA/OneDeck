# Plan: UI Element Style Guard Pilot (Chip + WorldButton)

> Status: implemented
> Evidence: 2026-12-30 — targeted EditMode run: UIElementStyleGuardTests (10 tests) + ButtonMotionAndScrollbarTests + ShopHudChipTests = 24/24 passed, 0 failed, 0 skipped; fresh compile clean (isCompiling=false, DLL newer than sources); Tools/UI/UI Style Drift Report prints 14 discovered variants (9 Chip, 5 WorldButton), 31 baselined violations (0 hard-fail), 13 zero-risk cleanup candidates, 43 unclassified warnings.
> Note: Zero visual value changes. No prefab, scene, runtime script, or existing test was modified.

>
> Note: Zero visual value changes. No prefab, scene, runtime script, or existing test was modified.

Date: 2026-12-30 Owner: lead

## 1. Goal

Prevent recurrence of value/style drift for one UI element class spread across multiple prefabs. The pilot covers two element classes, `Chip` (`Tpl_Chip`) and `WorldButton` (`Tpl_WorldButton`), with a data-driven element-class manifest, an EditMode guard test, and a checked-in drift baseline (ratchet): new drift fails, existing drift is visible and can only shrink.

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
| `ProtectedStyleEqualsBase` | Chip | Baselined | Resolved (variant-inherited) `Label` TMP `fontSize`, `fontSizeBase`, `fontAsset`, `fontColor`, `lineSpacing`, and `Panel` renderer `color`, `sprite`, `material` must equal the base prefab's resolved values. Width/height/text/position/rotation/anchor/pivot are layout/content and excluded. |
| `ProtectedStyleEqualsBase` | WorldButton | Baselined | Every serialized `PhysButton` field other than the five shared motion fields must equal the base's resolved value. Currently the only offender is `PriceButton` `authoredFaceSize` (True vs False). |
| `MotionEqualsShared` | WorldButton | Yes | Base and all variants must have `PhysButton` resolved `restShadow`, `hoverLift`, `hoverDuration`, `pressDuration`, `hoverOvershoot` equal to `PhysButton.Shared*` constants (tolerance 1e-5), referenced directly from code rather than copied literals. Redundant overrides whose value equals base are only cleanup candidates, not failures. |
| `FontRegistered` | Chip, WorldButton | Yes | Every resolved `TMP_Text` `fontAsset` in the prefab hierarchy must be one of the registered fonts: `RobotoCondensed-Regular SDF` and `RobotoCondensed-Bold SDF`. Bold is registered, so using Bold where the base uses Regular is a baselined style violation (`ProtectedStyleEqualsBase`), not a hard fail. |
| `NoLiteralPaletteOverride` | Chip | Baselined | Variant must not serialize a literal override for PaletteTint-driven fields (`Label.m_fontColor`, `Panel.m_Color`). Redundant overrides equal to the base value are still violations and are additionally reported with a `redundant ==base` marker as zero-risk cleanup candidates. Plain scene instances have no modification list; the evaluator then infers the violation from a resolved-color divergence against base. |

Whitelist and warnings: layout (position/size/anchor/pivot/scale/rotation), content (name/text/binding key/format), `m_IsActive`/`m_Enabled`, and rule-managed fields are whitelisted and never reported. Any other unclassified serialized override (for example a variant palette slot change, WorldButton face color override, or removed component outside the guarded classes) is reported only as a warning in the menu report and does not fail the tests.

## 4. Implementation notes

- Prefab variant overrides are read from `PrefabUtility.GetPropertyModifications(variantAsset)`; this works on prefab assets (verified against all 14 variants and the handoff's 22-mod ChipHearts example). For plain scene instances the API returns null, so the evaluator falls back to resolved divergence (used by the negative injection test).
- Hard-fail rules are rejected if they appear in the baseline document; the baseline test fails on any hard-fail violation in the repository.
- `Tools/UI/UI Style Drift Report` calls `EvaluateRepository()`, `LoadBaseline()` and `BuildReportText(...)`, then `Debug.Log`s the grouped report: discovered variants per class, violations grouped by class/asset, cleanup candidates, unclassified warnings, and baseline status/parse errors. It does not write any file or asset.

## 5. Baseline semantics (ratchet)

`UIElementStyleBaseline.json` (`schemaVersion: 1`) stores entries with:

- `key`: `elementClass|assetPath|ruleId|targetPath|propertyPath`
- `elementClass`, `assetPath`, `ruleId`, `targetPath`, `propertyPath`
- `observed`, `expected`

Test assertions (`UIElementStyleGuardTests`):

1. No hard-fail violations exist in the repository.
2. No baseline entry uses a hard-fail rule.
3. Current violation set is a subset of the baseline; a new key fails with asset path, target/property, observed and expected, plus a paste-ready baseline JSON snippet.
4. For every current violation, `observed` equals the baselined observed value; changing a value to a different bad value counts as a new violation and fails the same way.
5. Every baseline entry must still be present in the current report; a stale entry (fixed or removed prefab) fails the test and names the key to delete.
6. Malformed/duplicate baseline entries are reported as errors and fail the test.

Workflow: new drift fails, copy the printed JSON snippet into the baseline only when the drift is accepted debt; when a violation is fixed, delete its baseline entry (the stale-entry failure names it); re-run until green. Baseline can only shrink unless an intentional, reviewed baseline edit accepts new debt.

## 6. How to extend or clear

- New `Chip` variant: create `Assets/Prefabs/ShopHud/Chip<Name>.prefab` as a variant of `Tpl_Chip`; append it to the `Chip` definition's known-variant list (discovery count assertion otherwise fails); satisfy the rules or record accepted debt in the baseline.
- New `WorldButton` variant: create a variant of `Tpl_WorldButton` under `Assets/Prefabs/ShopHud` or `Assets/Prefabs`; append it to the WorldButton known-variant list; check `MotionEqualsShared` and font registration.
- New element class: add an `ElementClassDefinition` (base prefab, discovery folder/prefix, known variants, rules), extend the evaluator rule switch if a new rule is needed, add the new rule id to the fixed rule table, add tests, and extend the baseline schema usage. Keep all of this Editor-only under `Assets/Scripts/Editor/`.
- Add a registered font: append its asset path/guid to `RegisteredFonts` and update this plan.
- Clean up existing debt: fix the prefab value to match base or delete the literal override; run the test to get stale baseline keys; remove those entries; re-run green. Cleanup candidates are listed by the menu report.

## 7. Residual debt (31 baselined entries)

Chip (30 entries across 9 variants):

| Asset | Rule / property | Observed | Expected | Note |
|-------|-----------------|----------|----------|------|
| ChipHearts | ProtectedStyleEqualsBase `Label.m_fontSize` / `m_fontSizeBase` | 3.76 | 1.9 | font size drift |
| ChipHearts | NoLiteralPaletteOverride `Label.m_fontColor` | base color (0.8196, 0.8039, 0.7843, 1.0) | no literal override | redundant ==base cleanup candidate |
| ChipHearts | NoLiteralPaletteOverride `Panel.m_Color` | base color (0.10196, 0.18824, 0.21569, 0.69804) | no literal override | redundant ==base cleanup candidate |
| ChipIncome | ProtectedStyleEqualsBase `Label.m_fontSize` / `m_fontSizeBase` | 3.19 | 1.9 | font size drift |
| ChipMoney | ProtectedStyleEqualsBase `Label.m_fontSize` / `m_fontSizeBase` | 2.8 | 1.9 | font size drift |
| ChipMoney | NoLiteralPaletteOverride `Label.m_fontColor` | base color | no literal override | redundant ==base cleanup candidate |
| ChipRarityCommon | ProtectedStyleEqualsBase `Label.m_fontSize` / `m_fontSizeBase` | 3.85 | 1.9 | rarity tier micro-diff |
| ChipRarityCommon | NoLiteralPaletteOverride `Label.m_fontColor` | base color | no literal override | redundant ==base cleanup candidate |
| ChipRarityCommon | NoLiteralPaletteOverride `Panel.m_Color` | base color | no literal override | redundant ==base cleanup candidate |
| ChipRarityUncommon | ProtectedStyleEqualsBase `Label.m_fontSize` / `m_fontSizeBase` | 3.86 | 1.9 | rarity tier micro-diff (+0.01 vs Common) |
| ChipRarityUncommon | NoLiteralPaletteOverride `Panel.m_Color` | base color | no literal override | redundant ==base cleanup candidate |
| ChipRarityRare | ProtectedStyleEqualsBase `Label.m_fontSize` / `m_fontSizeBase` | 3.82 | 1.9 | rarity tier micro-diff (-0.04 vs Common) |
| ChipRarityRare | NoLiteralPaletteOverride `Panel.m_Color` | base color | no literal override | redundant ==base cleanup candidate |
| ChipTotal | ProtectedStyleEqualsBase `Label.m_fontAsset` | Bold SDF | Regular SDF | font family drift |
| ChipTotal | ProtectedStyleEqualsBase `Label.m_fontSize` / `m_fontSizeBase` | 5 | 1.9 | font size drift |
| ChipTotal | ProtectedStyleEqualsBase `Label.m_lineSpacing` | -50 | 0 | line spacing drift |
| ChipWins | ProtectedStyleEqualsBase `Label.m_fontSize` / `m_fontSizeBase` | 3.64 | 1.9 | font size drift |
| ChipWins | NoLiteralPaletteOverride `Panel.m_Color` | base color | no literal override | redundant ==base cleanup candidate |
| ChipWinsV2 | ProtectedStyleEqualsBase `Label.m_fontAsset` | Bold SDF | Regular SDF | font family drift |
| ChipWinsV2 | ProtectedStyleEqualsBase `Label.m_fontSize` / `m_fontSizeBase` | 5 | 1.9 | font size drift |
| ChipWinsV2 | ProtectedStyleEqualsBase `Label.m_lineSpacing` | -50 | 0 | line spacing drift |

WorldButton (1 entry across 5 variants):

| Asset | Rule / property | Observed | Expected | Note |
|-------|-----------------|----------|----------|------|
| PriceButton | ProtectedStyleEqualsBase `PhysButton.authoredFaceSize` | True | False | added replacement Label game object (m_RemovedGameObjects/m_AddedGameObjects) |

Cleanup candidates (13, zero-risk redundant overrides equal to base; not failures):

- Chip literal palette overrides (8): ChipHearts `Label.m_fontColor` + `Panel.m_Color`; ChipMoney `Label.m_fontColor`; ChipRarityCommon `Label.m_fontColor` + `Panel.m_Color`; ChipRarityRare `Panel.m_Color`; ChipRarityUncommon `Panel.m_Color`; ChipWins `Panel.m_Color`.
- WorldButton redundant PhysButton overrides (5): PriceButton `denyShift`, `hoverLift`, `restShadow`; RerollButton `hoverLift`, `restShadow`.

The 43 unclassified warnings cover whitelisted-adjacent overrides reported for visibility only; they do not fail tests and are not in the baseline (layout/content/children/Enabled/other non-guarded components).

## 8. Verification

- EditMode tests: `UIElementStyleGuardTests` (10 tests: repository is green against baseline; no hard-fail repository violations; baseline contains no hard-fail entries; stale/hard-fail baseline validation; injected fontSize drift reported; injected Panel color literal override reported; injected PaletteTint slot hard fail; injected PhysButton restShadow hard fail; variant discovery non-empty and equals manifest; report groups drift/cleanup/warnings) plus regression `ButtonMotionAndScrollbarTests` and `ShopHudChipTests` — 24/24 passed.
- Fresh compile: `refresh_unity` (compile request), `isCompiling=false`, zero compile errors, `Assembly-CSharp-Editor.dll` mtime newer than both new sources.
- Menu: `Tools/UI/UI Style Drift Report` emits a 12,257-char grouped report (14 variants, 31 baselined violations, 13 cleanup candidates, 43 warnings) and writes nothing.
- No prefab/scene/runtime script/other test changed.
