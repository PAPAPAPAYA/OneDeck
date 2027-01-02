# RC-20270102-result-hero-no-panel-shadow — Result hero band panel drops its hard shadow; Face fills the band and pill shadows stay

> Status: active
> Title: Result hero band panel drops its hard shadow; Face fills the band and pill shadows stay
> Plan: none
> Category: visual
> EditMode: pass
> Play: pass
> PlayTier: T1
> VerifyMode: manual
> Fixed: 2027-01-02
> Legacy: none
> Tests: ResultChartUITests.HeroBand_HasNoPanelShadow_FaceFillsRoot
> LastVerified: 2027-01-02

## Scenario

User screenshot ruling 2027-01-02: the Result hero band panel (holding the outcome glyph 胜利, the HP mini line chart and the bottom-left 继续 / 查看结算 button) carried a 4px hard drop shadow from its root Image (`ButtonShadowColor`, Face inset by `offsetMin=(0,4)`, `offsetMax=(-4,0)`). Per ruling the panel itself must have no shadow — the root `HeroBand` GameObject is now a plain RectTransform container (no `Image`) and `Face` fills the full root rect with `offsetMin`/`offsetMax` zero. Buttons/tabs/pills (`ResultPillButton`, including `ResultAdvanceButton`) and `ResultChartCard` keep their own shadows; this continues `RC-20270102-ui-opaque-navy-shadows-and-panels` (pause panels body-only).

## Systems

`Assets/Scripts/UXPrototype/ResultHeroBand.cs`, `Assets/Scripts/Editor/Tests/ResultChartUITests.cs`

## Verify

**Step:** Finish a combat and enter the Result stats page; inspect the dark panel behind 胜利 / 继续 and the HP mini chart.<br>**Check:** The dark hero band has no darker shadow strip on its right or bottom edge and no bottom-right notch (Face corners rounded, background opaque `ResultPanelBgColor`); the 继续 / 查看结算 pill and the tab pills still keep their `ButtonShadowColor` shadows; outcome glyph, end-value labels and round ticks stay inside the face unobstructed.

**EditMode 2027-01-02:** fresh `refresh_unity` compile (`is_compiling=false`, both DLLs newer than sources, 0 console errors); `ResultChartUITests` + `ResultAdvanceButtonTests` + `DrawReportingGuardrailTests` 31/31 passed (includes `HeroBand_HasNoPanelShadow_FaceFillsRoot`). Play eye-check pending (not run — not requested).

## Probe

- Trigger: phase.to_result
- Window: 1.0
- Assert: log_free

## Play Evidence

<!-- regression-baseline: play=pending last= -->
- 2027-01-02 | session=play-20270102-user-verify | kind=manual | tier=T1 | result=pass | User Play eye-check confirmed: HeroBand panel shadow removed
