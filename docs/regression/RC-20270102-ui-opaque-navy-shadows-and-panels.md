# RC-20270102-ui-opaque-navy-shadows-and-panels — UI surfaces stay opaque Navy; button/tab shadows use translucent Midnight Alpha; top-bar HUD chrome (leave-shop button, HP name plate, pause button) keeps opaque Navy hudShadow; pause panels drop their surface shadow; shop empty-slot shadow matches compendium (0.62)

> Status: active
> Title: UI surfaces stay opaque Navy; button/tab shadows use translucent Midnight Alpha; top-bar HUD chrome (leave-shop button, HP name plate, pause button) keeps opaque Navy hudShadow; pause panels drop their surface shadow; shop empty-slot shadow matches compendium (0.62)
> Plan: none
> Category: ui
> EditMode: pass
> Play: pass
> PlayTier: T1
> VerifyMode: manual
> Fixed: 2027-01-02
> Legacy: none
> LastVerified: 2027-01-02

## Scenario

User ruling 2027-01-02, three iterations (follows the 2027-01-01 opaque-navy shop-panel move). Iteration 1: opaque `Navy` surfaces stay opaque (`tooltipBg`/`chipBg`/`hpPlateShadow`/`shopPanelBg`/`resultPanelBg`), a `buttonShadow` palette field (`PaletteTint.Slot.ButtonShadow = 20`) carries UI button/tab/plate hard shadows so consumers drop their hand-written alpha overrides, shop empty-slot shadows stop drifting to 0.9 and share the compendium `GetShadowColor()` (alpha 0.62), and the result stats page background goes fully opaque (default + `GameScene.unity` serialized `backgroundAlpha: 1`). Iteration 2 (user pick after Play eye-check): `buttonShadow` moves from opaque `Navy` to translucent `Midnight Alpha` (#0A0E19 @ 0.502) — on the pure `Navy` panels an opaque `Navy` shadow is invisible (same RGB), and `Navy Alpha` shares Navy's RGB too, so it composites back to plain Navy as well; Midnight Alpha composites to a deeper ~#121F28 and the pill shadows read again. `PauseMenu.AddPanelSurface` no longer creates a panel-level `Shadow` child (`MainPanel`/`ConfirmPanel`/`AbandonPanel` keep only the opaque `Body` on the full-screen dim); pill buttons inside the panels keep their `ButtonShadowColor` shadows. `settleDim` (`Navy Alpha` @ 0.698), `cardShadow` (`Midnight Alpha`) and the `LockedShadow` (0.62) stay translucent. Iteration 3 (user pick after a later Play eye-check): the top-bar leave-shop button (`ExitButton.prefab`, label `离开商店`) and the HP name plate (`Tpl_HpNamePlate.prefab`) sit on the light world background rather than on a Navy panel, where the translucent shadow reads as a washed grey block — both move to a dedicated opaque slot: new palette field `hudShadow` (opaque `Navy` #1A3037) + `PaletteTint.Slot.HudShadow = 21`; `Tpl_WorldButton` and the `RerollButton`/`PriceButton`/`OptionsButton` variants keep `ButtonShadow` (translucent Midnight Alpha), pause pills and compendium buttons are unchanged and pause panels stay body-only. Iteration 4 (user pick 2027-01-02): the top-right pause button (`OptionsButton.prefab`, glyph `❚❚`) shares the same light paper background, so its `Shadow` child also moved to the opaque `hudShadow` slot (21) with baked opaque Navy RGBA; `Tpl_WorldButton`/`RerollButton`/`PriceButton` keep `ButtonShadow` (translucent Midnight Alpha), pause panels stay body-only. Final shadow-token rule: Navy panels themselves carry no outer shadow; buttons on Navy backgrounds (panels or the dark settle dim) use translucent `buttonShadow` (Midnight Alpha); a button whose own face is Navy also uses an alpha shadow (convention); light-face top-bar chrome on the paper background (`ExitButton`, `Tpl_HpNamePlate`, `OptionsButton`) uses opaque `hudShadow`.

## Systems

`GameColorPalette.cs` + `GameColorPalette.asset` (`buttonShadow` -> Midnight Alpha, `hudShadow` -> Navy), `PaletteTint.cs` (slots 20/21), `Tpl_WorldButton.prefab` + `RerollButton.prefab` / `PriceButton.prefab` (Shadow -> ButtonShadow, baked Midnight Alpha RGBA), `ExitButton.prefab` / `Tpl_HpNamePlate.prefab` / `OptionsButton.prefab` (Shadow override -> HudShadow, baked opaque Navy RGBA), `EmptyCardSpace.prefab` (a 0.62), `GameScene.unity` (`backgroundAlpha: 1`), `ShopWorldWidgets.cs`, `CompendiumWorldButton.cs`, `PauseMenu.cs` (AddPanelSurface drops the panel Shadow child; pill buttons untouched), `ResultChartTabs.cs`, `ResultChartCard.cs`, `ResultHeroBand.cs`, `ResultStatsPanel.cs`, `RecessedSlotWellStyle.cs` (GetShopShadowColor = GetShadowColor, ShopShadowAlpha deleted).

## Verify

**Step:** Open the shop (world chrome buttons, chips, HP name plate, empty card slots), the compendium page (world buttons, locked slots), pause menu, and the result stats page; then settle a reveal (settleDim) and flip a physical card (cardShadow).<br>**Check:** Chip/tooltip/panel backgrounds are opaque navy (#1A3037, alpha 1); top-bar HUD chrome shadows (leave-shop `离开商店` button, HP name plate, top-right `❚❚` pause button) are solid opaque Navy blocks (alpha 1); button/tab shadows on the Navy panels (reroll, price, pause pills, compendium buttons) read darker than the panels behind them (Midnight Alpha @ 0.502 compositing to ~#121F28); pause menu panels show no hard shadow child (Body only); shop empty-slot shadow matches the compendium locked-slot shadow (alpha 0.62); result page background is fully opaque; the settle dim and physical card shadows remain translucent.

**EditMode 2027-01-02:** 84/84 targeted tests pass (`CardShadowPaletteTests`, `CompendiumTests`, `EmptyCardSlotStyleTests`, `GameColorPaletteWiringTests`, `ResultChartUITests`, `ResultAdvanceButtonTests`, `DrawReportingGuardrailTests`, `PhaseManagerOutcomeTests`). Compile clean; `Assembly-CSharp.dll` mtime verified after refresh.

**EditMode 2027-01-02 (iteration 2):** 59/59 targeted tests pass (`CardShadowPaletteTests`, `GameColorPaletteWiringTests`, `CompendiumTests`, `ResultChartUITests`, `EmptyCardSlotStyleTests`, `ResultAdvanceButtonTests`). `PauseMenuTests` 21/22 — the only failure is the pre-existing layout assert `MainPanel_IsCompactAndKeepsEveryControlInsideItsBounds` (103.376 < 102, out of scope); the new `PanelSurfaces_BodyOnly_NoHardShadowChild` passes. Runtime probe in Play: all pause pill shadows read RGBA(0.0392, 0.0549, 0.0980, 0.5020) and `MainPanel`/`ConfirmPanel`/`AbandonPanel` have no `Shadow` child.

**EditMode 2027-01-02 (iteration 3):** 54/54 targeted tests pass (`CardShadowPaletteTests`, `GameColorPaletteWiringTests`, `CompendiumTests`, `ResultChartUITests`, `EmptyCardSlotStyleTests`). Runtime probe in Play: `ExitButton` and the HP name-plate shadows read `Slot.HudShadow` with opaque Navy RGBA(0.1020, 0.1882, 0.2157, 1.0); reroll and $4 price-button shadows stay RGBA(0.0392, 0.0549, 0.0980, 0.5020).

**EditMode 2027-01-02 (iteration 4):** 22/22 targeted tests pass (`CardShadowPaletteTests`, `ResultChartUITests`). Compile clean; `Assembly-CSharp-Editor.dll` mtime verified after refresh.

## Probe

- Trigger: shop.enter
- Window: 1.0
- Assert: log_free
- Note: manual eye-check — top-bar leave-shop + HP plate shadows are opaque solid Navy; shop panel/pill shadows render translucent Midnight Alpha over opaque Navy panels; pause panels body-only; empty-slot shadow alpha 0.62

## Play Evidence

<!-- regression-baseline: play=pending last= -->
- 2027-01-02 | session=navy-check-20270102 | kind=manual | tier=T1 | result=pass | Play screenshots .agent_workspace/navy-check/shop.png + pause_menu.png + compendium.png: translucent Midnight Alpha shadows visible on shop top-bar/chips/reroll/price pills and compendium tab pills over opaque Navy panels; pause panels body-only (no Shadow child), all pause pill shadows RGBA(0.0392,0.0549,0.0980,0.5020)
- 2027-01-02 | session=navy-check-20270102 | kind=manual | tier=T1 | result=pass | Play screenshot .agent_workspace/navy-check/shop_iter3.png (iteration 3): leave-shop `离开商店` + `HP25/25` plate shadows are solid opaque Navy hard-edge blocks; `重掷 $2` and the $4 price shadows stay translucent Midnight Alpha
- 2027-01-02 | session=navy-check-20270102 | kind=manual | tier=T1 | result=pass | Play screenshots .agent_workspace/navy-check/shop_iter4.png + options_button_iter4_crop.png + pause_iter4.png (iteration 4): top-right `❚❚` pause button shadow is a solid opaque Navy block (Slot.HudShadow, RGBA(0.1020,0.1882,0.2157,1.0) == HudShadowColor); reroll and $4 price shadows stay RGBA(0.0392,0.0549,0.0980,0.5020); pause panels body-only with translucent pill shadows
