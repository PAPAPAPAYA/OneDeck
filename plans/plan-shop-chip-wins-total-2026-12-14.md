# Shop Chips v2 — Narrow Wins Chip + TOTAL Run-Battle Chip (Implementation Plan)

> Status: implemented
> Evidence: a60695a0 (shop chip wins count-only + TOTAL run-battles chip)
> Regression: 0/1 closed; editmode-pending: RC-20261214-row182

**原状态:** plan only — nothing implemented. Code and prefab changes wait for the user's explicit `修改代码`.

**Goal:** the live shop top bar keeps only the numbers that still matter after the fixed-battle run shape (commit 5f6add13): the old `ChipWins` shrinks to a crown + current-run win count, and the old `ChipHearts` is replaced by a `TOTAL` chip showing battles completed / the run's fixed battle count. Two new chip prefabs are authored from `Tpl_Chip` and replace the two nested instances in the live `ShopHudPage.prefab`; the old prefab files stay untouched.

## Rulings (user, 2026-12-14)

- **R1** New prefabs: `Assets/Prefabs/ShopHud/ChipWinsV2.prefab` (narrow wins chip) and `Assets/Prefabs/ShopHud/ChipTotal.prefab` (run-battle chip). Old `ChipWins.prefab` / `ChipHearts.prefab` are kept (the unwired `ShopHudPageV2.prefab` still nests them); only the live `ShopHudPage.prefab` swaps the two instances.
- **R2** Wins chip = crown glyph (`🜲` U+1F732) + current-run win count only, two lines (`crown` over `NN`), dark translucent chip. The `/winTarget` part is dropped from the HUD (the win target only grades XP, it no longer ends the run).
- **R3** TOTAL chip = two lines: `TOTAL` over `NN/NN`. Numerator = battles completed in the current run (0 at the run's opening shop, 2 after the second battle, N at the settle-mode visit). Denominator = the current run's fixed battle count from the tier ladder (4 / 7 / 10 at G0-3 / G4-7 / G8+). The `06` in the mock is illustrative only.
- **R4** Both numbers are zero-padded to two digits (`02`, `02/04`), matching the Deck panel counter (`FormatCounterUsed` / `FormatCounterTotal` in `ShopSectionPanels`).
- **R5** New chip sizes follow the mock: wins chip narrower, TOTAL chip wider; `ChipIncome` shifts right to keep the chip gap, everything else on the bar stays put. All numbers are prefab-authored tunables, not code contracts.

## Why

- **Rule change** (commit 5f6add13, `PhaseManager`, 2026-12-13): `_isRunEnded` fires on `battlesThisRun >= BattlesForRun()` (tier ladder `runBattles = {4, 7, 10}`, `runWinTargets = {2, 4, 6}`, `runTierStartGames = {4, 8}`); hearts pad/ bookkeeping only; win target grades `RunRecorder.CloseRun` / `_endMessage`.
- **HUD data still encodes the old rules.** `ShopHudBinder.Refresh()` (`Assets/Scripts/UXPrototype/ShopHudBinder.cs:107-121`) pushes `wins/winCon` (key `Wins`) and `hearts/heartMax` (key `Hearts`) into the two chips. Hearts no longer end a run, and the HUD has no run-length readout at all.
- **Existing defect in the live prefab:** `ShopHudPage.prefab:963` overrides `ChipWins.format` with the literal `"\U0001F732\n2/6"` (no `{0}/{1}` placeholders — `HudTextBinding.Apply` runs `string.Format` on it, so the live wins chip is frozen at `2/6`). The new `ChipWinsV2` prefab carries its own correct format; the old prefab stays as-is for the unwired V2 page.

## Current assets (verified)

- `ShopHudPage.prefab` (guid `0923243771841054291fb6bc04ef08b4`, wired on `ShopUXManager.hudPagePrefab` in GameScene) nests the chip variants as root children at authored positions:
	- `ChipMoney` (-0.64, -1.9, 0.02), panel 2.3×1.5, scale 0.8.
	- `ChipWins` (0.95, -1.9, 0.02), panel 1.4×1.5, scale 0.8, key `Wins` (5), format broken as above.
	- `ChipHearts` (2.19, -1.9, 0.02), panel 1.4×1.5, scale 0.8, key `Hearts` (6), format `♥\n{0}/{1}`.
	- `ChipIncome` (3.72, -1.9, 0.02), panel 2.1×1.5, scale 0.8.
- `Tpl_Chip.prefab` (guid `227c8aa523bfaf448b8e32161e6ccba0`): root `HudChip` + `HudTextBinding` (key/format/target→Label); children `Panel` (sliced `SpriteRenderer`, `PaletteTint` slot 11 = ChipBg) and `Label` (`TextMeshPro`, `PaletteTint` slot 12 = ChipText, RectTransform 1.55×0.5).
- `HudTextBinding.Apply(arg0, arg1)` = `target.text = string.Format(format, arg0, arg1)` with a per-slot diff guard. `format` args are strings, so zero-padding must happen in the binder (`value.ToString("00")`) — `"{0:00}"` does not pad a string arg.
- `HudTextBinding.BindingKey`: `Money 0, Income 1, RarityCommon 2, RarityUncommon 3, RarityRare 4, Wins 5, Hearts 6, Username 7, DeckUsed 8, DeckSize 9, RerollPrice 10` — append-only (comment in the file).
- `sessionNum.value` = battles completed in the current run: 0 in the run's opening shop, incremented in `PhaseManager.AdvanceFromResultToShop()` (`sessionNum.value++`) so the shop after battle k reads k; at the settle-mode visit after the last battle it equals the run's battle count (ResetRun is deferred until the mode exits).

## Boundary trap — denominator at a tier change

`concludedRuns` increments inside the run-end check (`PhaseManager.Update`, `:302`) **before** Result → settle shop. On a G4/G8 boundary the next `BattlesForRun()` is already 7/10 while the settle-mode shop is still showing the run that just ended (4/7). Reading `BattlesForRun()` live for the TOTAL chip would show `04/07` (or `07/10`) during that settle visit.

Fix (`PhaseManager`): derive the current run's game count from the game count *before* the run-end increment — no new mutable state, no lifecycle-hook dependency (EditMode AddComponent does not run `OnEnable`):
- factor the tier lookup into private helpers (`TierForConcludedRuns(int g)`, `BattlesForTier(int tier)`, `WinTargetForTier(int tier)`); `RunTier()` / `BattlesForRun()` / `WinTargetForRun()` keep their exact behavior as one-line wrappers.
- `public int BattlesForCurrentRun()` = `BattlesForTier(TierForConcludedRuns(ConcludedRuns - (_isRunEnded ? 1 : 0)))` with `g = Mathf.Max(0, g)`.
- Mid-run shop: `_isRunEnded` is false → `ConcludedRuns` is the current run's starting G. Settle-mode visit: `_isRunEnded` is true and `ConcludedRuns` has already advanced by 1 → subtract 1 → the ended run's own tier. After `ResetRun` (`_isRunEnded` false) → the next run's count.

## Geometry (measured from the user's 2026-12-14 mock)

Calibration: money panel 2.3 × 0.8 = 1.84 world = 243 px in the mock (≈ 132.5 px/world); chip height 1.5 × 0.8 = 1.2 world ≈ 160 px. Measured chip spans: crown 90 px → panel width 0.85; TOTAL 234 px → panel width 2.2; inter-chip gap ≈ 16 px ≈ 0.12 world.

| Element | x (root-local) | y | z | panel m_Size | scale |
|---|---|---|---|---|---|
| ChipMoney | -0.64 | -1.9 | 0.02 | 2.3 × 1.5 | 0.8 |
| ChipWinsV2 (new) | 0.74 | -1.9 | 0.02 | 0.85 × 1.5 | 0.8 |
| ChipTotal (new) | 2.08 | -1.9 | 0.02 | 2.2 × 1.5 | 0.8 |
| ChipIncome (moved) | 3.92 | -1.9 | 0.02 | 2.1 × 1.5 | 0.8 |

- `0.74` = money right edge (0.28) + gap 0.12 + 0.34; `2.08` = crown right (1.08) + 0.12 + 0.88; `3.92` = TOTAL right (2.96) + 0.12 + 0.84. Mock measures 0.75 / 2.04 / 3.91; use the arithmetic values above and retune in Play if needed.
- Label rect width = panel width − 0.15 (`ShopWorldWidgets.CreateChip` invariant): 0.70 and 2.05. Label anchored y 0.02, `m_lineSpacing = -50` (same as the old two-line chips).

## Changes by file

### Prefabs — new (prefab variants of `Tpl_Chip`, guid `227c8aa523bfaf448b8e32161e6ccba0`)

Create in the Unity Editor (prefab variant of `Tpl_Chip`, fields set via the Inspector/SerializedObject) — hand-authoring variant YAML fileIDs is fragile. Both variants inherit `Panel` / `Label` / `PaletteTint` slots (ChipBg / ChipText) from the template and carry their own font + size + binding:

**`Assets/Prefabs/ShopHud/ChipWinsV2.prefab`**
- Root name `ChipWinsV2`.
- `Panel` SpriteRenderer `m_Size` = (0.85, 1.5).
- `Label` RectTransform `m_SizeDelta` = (0.70, 0.5); `m_AnchoredPosition.y = 0.02`.
- `Label` TMP: `m_fontSize` / `m_fontSizeBase` = 5; `m_lineSpacing` = -50; `m_fontAsset` = RobotoCondensed-Bold SDF guid `3a6b8ccac21066a49a28aab8bed39aeb`; `m_sharedMaterial` / `m_Materials[0]` = `{fileID: 5964396723322719202, guid: 3a6b8ccac21066a49a28aab8bed39aeb}`; `m_fontColor` = (0.81960785, 0.8039216, 0.78431374); preview `m_text` = `🜲\n02` (serialized `"\U0001F732\n02"`).
- `HudTextBinding`: `key = Wins` (5); `format = "\U0001F732\n{0}"` (crown glyph, newline, wins arg only); `target` = Label TMP (inherited).
- Root transform local position zero, scale 1 (the page instance sets position and 0.8 scale, matching the existing chips).

**`Assets/Prefabs/ShopHud/ChipTotal.prefab`**
- Root name `ChipTotal`.
- `Panel` `m_Size` = (2.2, 1.5); `Label` `m_SizeDelta` = (2.05, 0.5), `m_AnchoredPosition.y = 0.02`.
- Same font / fontSize 5 / lineSpacing -50 / fontColor as `ChipWinsV2`.
- `HudTextBinding`: `key = RunBattles` (11, new enum member); `format = "TOTAL\n{0}/{1}"`; preview `m_text` = `TOTAL\n02/04`.

### `Assets/Prefabs/ShopHud/ShopHudPage.prefab` (live)

- Remove the nested `ChipWins` instance (source guid `86b477dc65c39da4ca93ea13ba01df32`) and `ChipHearts` instance (source guid `a84e36041a4914446aff153efc2c1a3a`) plus their stripped Transform entries; keep the child order/layer/z convention.
- Add a `ChipWinsV2` instance at (0.74, -1.9, 0.02) with localScale (0.8, 0.8) and a `ChipTotal` instance at (2.08, -1.9, 0.02) with localScale (0.8, 0.8). No page-level overrides beyond position/scale (the prefabs carry size/font/format).
- Move the `ChipIncome` instance `m_LocalPosition.x` 3.72 → 3.92.
- Leave `ShopHudPageV2.prefab` untouched (unwired; still nests the old `ChipWins` / `ChipHearts`).

### `Assets/Scripts/UXPrototype/HudTextBinding.cs`

- Append `RunBattles` to `BindingKey` after `RerollPrice` (value 11; enum stays append-only). Keep `Hearts` in the enum (reserved, no longer bound by any prefab).

### `Assets/Scripts/Managers/PhaseManager.cs`

- Add `BattlesForCurrentRun()` and the private tier helpers (§Boundary trap above). `RunTier()` / `BattlesForRun()` / `WinTargetForRun()` become wrappers over the same helpers so the run-end check and the select-page depth keep their exact behavior.

### `Assets/Scripts/UXPrototype/ShopHudBinder.cs`

- `Refresh()` wins branch: drop the combined `Wins`/`Hearts` block. New cases:
	- `Wins`: require `_phaseManager != null && _phaseManager.wins != null`; `binding.Apply(ShopHudBinder.Pad2(_phaseManager.wins.value), string.Empty)`. (`winCon` / `hearts` / `heartMax` null gates removed — no chip reads them anymore.)
	- `RunBattles`: require `_phaseManager != null && _phaseManager.sessionNum != null`; `int total = _phaseManager.BattlesForCurrentRun(); int done = Mathf.Clamp(_phaseManager.sessionNum.value, 0, total); binding.Apply(Pad2(done), Pad2(total));`
- Add tiny pure helper `public static string Pad2(int value) => value.ToString("00");` (testable; keeps the string-arg formatting rule in one place).
- Remove the `Hearts` case (no binding uses it; enum member stays reserved).
- No other changes: `Refresh()` is already called from `ShowIfActive()` (EnterShop and `RebuildShelfAfterSettle` → new run shows `00/<next total>`) and from buy/sell/reroll ticks; the per-slot diff guard keeps unchanged ticks from re-laying out.

### Docs

- `docs/ShopSystems.md` — assets list: add `ChipWinsV2` + `ChipTotal`; note `ChipWins` / `ChipHearts` are retained only for the unwired `ShopHudPageV2.prefab`; chip data sources (`Wins` = current-run wins; `RunBattles` = `sessionNum` / this run's `BattlesForCurrentRun()`).
- `docs/UIUX_Guidelines.md` §3.6/3.7 — top-bar description: row 2 = 🜲 wins (count only) / `TOTAL` run battles (`done/total`, zero-padded) / `+$N/ROUND`; hearts no longer on the HUD (2026-12-13 fixed-battle run shape).
- `docs/RegressionChecklist.md` — append row 182 (Step/Check per §Verification). Convert any bare-LF lines to CRLF before editing if needed (project format rule).

## Tests (EditMode)

- New `Assets/Scripts/Editor/Tests/ShopHudChipTests.cs`:
	- [ ] `Pad2_ZeroPadsToTwoDigits`: 0 → `00`, 2 → `02`, 10 → `10`.
	- [ ] `WinsChip_Format_CrownOverCountOnly`: `HudTextBinding` with format `🜲\n{0}`, applied with `Pad2(2)` → `🜲\n02`; `Pad2(0)` → `🜲\n00`.
	- [ ] `TotalChip_Format_DoneOverRunTotal`: format `TOTAL\n{0}/{1}`, `(Pad2(0), Pad2(4))` → `TOTAL\n00/04`; `(02, 07)` → `TOTAL\n02/07`; `(10, 10)` → `TOTAL\n10/10`.
	- [ ] `BindingKey_AppendOnly`: `RunBattles` is the last enum value (11) and `Hearts` stays 6.
- `Assets/Scripts/Editor/Tests/RunShapeTests.cs` (add one case + 1 assertion in the ladder case):
	- [ ] `BattlesForCurrentRun_StaysOnEndedTierAfterTheRunEnds`: `concludedRuns = 3` (tier 0, 4 battles), `sessionNum = 3`; resolve the 4th battle → `IsRunEnded == true`, `concludedRuns == 4`, `RunTier() == 1` / `BattlesForRun() == 7`, but `BattlesForCurrentRun() == 4`.
	- [ ] `TierLadder_UsesFour_Seven_TenBattles`: also assert `BattlesForCurrentRun()` at `concludedRuns = 4` with `IsRunEnded == false` → 7 (the next-run path).
- No prefab/scene tests exist for `ShopHudPage`; existing `ShopChipsRecomputeTests` (rarity odds) and `HudIntCountBindingTests` are untouched.

## Verification matrix (Play)

| # | Step | Check |
|---|---|---|
| 1 | Fresh run, opening shop | Crown chip `🜲 00` (narrow), TOTAL chip `TOTAL 00/04`; no `♥` chip; chip gaps stay ~0.12 world (income shifted right, no overlap); HP / money / rarity chips unchanged |
| 2 | Win/lose a battle, return to shop | Crown shows the run's wins zero-padded; TOTAL steps `01/04` … `03/04` (after battle 2, `02/04`; wins update e.g. `02`) |
| 3 | Play the 4th battle (run end) → Result → settle-mode shop | TOTAL stays `04/04` (not `04/07` at the G4 boundary), crown shows the final wins of that run; HUD remains visible in settle mode |
| 4 | `开始新局` (settle exit) | Same shop refreshes to the new run: TOTAL `00/07` (tier 1), crown `00`; at the G8 boundary `07/07` then `00/10` |
| 5 | Old prefab references | `ChipWins.prefab` / `ChipHearts.prefab` still exist and `ShopHudPageV2.prefab` still opens without missing references |
| 6 | Wider/portrait window | The two new chips + income stay on one row without overlap (positions are prefab-authored; re-tune prefab coordinates if needed) |

## Out of scope

- Deleting the old `ChipWins.prefab` / `ChipHearts.prefab` or updating `ShopHudPageV2.prefab` (kept per R1).
- Count-up animation for the wins/total chips (the values change only between combats; they snap on the shop refresh).
- Removing `winCon` / `hearts` / `heartMax` fields or other hearts bookkeeping (still used by Result text, RunRecorder, tests).
- Any scene / GameScene changes: the page is a prefab instance in the scene; no scene edit is needed.

## Implementation notes

- Parallel session: `.agent_registry/20261214-212259-settle-stage1-impl.md` currently holds the editor claim (`run_tests`, `execute_code`) and touches `ShopSettleMode` / `ShopUXManager` / `ShopCardView` / `ShopChrome` / `ShopWorldWidgets` / `MetaRollService` — no file overlap with this plan, but prefab edits and test runs must wait for that claim to clear (report to the user if it is still held when implementing).
- After `.cs` edits: `refresh_unity (compile: request)`, verify assembly mtime > source mtime, `EditorSceneManager.SaveOpenScenes()` before every `run_tests` (AGENTS rules). Full-suite baseline: 1096 = 1095 / 0 / 1.
- Commit path-scoped straight to `main` on the user's word; the tree carries unrelated uncommitted work (`ServerConfig.asset`, `plans/plan-settle-mode-left-column-2026-12-14.md`).
