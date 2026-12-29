# RC-20261229-result-advance-in-hero — Result advance button sits inside hero band bottom-left

> Status: active
> Title: Result advance button sits inside hero band bottom-left
> Plan: plan-outer-loop-uiux-2026-12-04.md
> Category: ui
> EditMode: pass
> Play: pending
> PlayTier: T1
> VerifyMode: manual
> Fixed: 2026-12-29
> Legacy: none
> Tests: ResultAdvanceButtonTests

## Scenario

The Result page (`ResultStatsPanel`) advance pill (`ResultAdvanceButton`: 继续 / terminal run-end 查看结算) must sit inside the dark HeroBand panel at its bottom-left corner under the outcome glyph, not at the page bottom-centre under the chart card. It rides PageBody's entrance fade/scale, leaves the glyph (bottom ~y=90), the 0 tick label (~x=199) and the HP line start (x=214) unobstructed, and is rebuilt alongside the panel after `RebuildStatsPanel()`.

## Systems

ResultAdvanceButton.cs; ResultStatsPanel.cs (`BuildChartPage`, `BuildAdvanceButton`, `ResultStatsPanelLayoutV2`); PhaseManager.cs (`RebuildStatsPanel`); ResultAdvanceButtonTests.cs; ResultChartUITests.cs.

## Verify

**Step:** Enter Combat with the world-camera phase transition driver available and finish a non-terminal battle; repeat for the run's last battle (run end pending). Also edit `resultStatsPanelLayoutV2` in the Inspector during Result (or run context menu `Rebuild Stats Panel`).<br>**Check:** On a normal battle end the pill at the HeroBand bottom-left (left ~24, bottom ~18 reference px) reads 继续; on the last battle at the same spot it reads 查看结算. Outcome glyph, HP line, round/0 ticks and hpMax cap label are never covered; the pill fades/scales in with the dark page instead of popping at the screen bottom. Pressing within 0.25s does nothing; after 0.25s it advances normally (back to Shop, or into the run-end settle flow on the final battle). Rebuilding from the Inspector keeps exactly one button inside HeroBand.

## Play Evidence

<!-- regression-baseline: play=pending last= -->
