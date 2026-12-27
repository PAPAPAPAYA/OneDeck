# Enemy attack HP ghost band exposes a colored seam at the overshoot peak

> Status: active
> Title: Enemy attack HP ghost band exposes a colored seam at the overshoot peak
> Plan: none
> Category: visual
> EditMode: pass
> Play: pending
> PlayTier: T1
> VerifyMode: manual
> Fixed: 2026-12-27
> Legacy: none
> Tests: HpStripMathTests.DamageGhostBand_StaysFlushWithSplit_ThroughOvershootAndShake, HpStripMathTests.DamageGhostBandBounds_HullBounds_Goldens, HpStripMathTests.DamageGhostBand_PresenterAnchor_TracksSplitAndClearsWithGhostEdge, HpStripMathTests.DamageGhost_DefaultAlpha_IsOpaqueAndSeparateFromHeal, HpStripMathTests.ShakeSplit_StrengthWorld_MatchesRealScreenPixels

## Scenario

During combat, when the enemy deals damage to the player (or any player-side HP drop runs `PlayDamage(true, ...)`), the boundary settle overshoots past the new target (`fillSettleOvershoot` = 3, floored at `fillSettleMinOvershootPx` = 14 real viewport pixels) while vertical hit shake is active. Previously the white damage ghost band kept its inner edge fixed at its collapse anchor and animated only the outer edge, so once the split bounced past the anchor a region-colored gap opened between the split and the band; `ghostBaseAlpha` = 0.8 pink-tinted the band and shake pixels were scaled by demo page height 740 instead of real viewport height. Fixed 2026-12-27 (A1 + A2 + A3): (A1) each active damage side carries a collapse anchor (`_damageGhostAnchorPlayerY` / `_damageGhostAnchorEnemyY`) and `WriteBoundary` re-applies the band hull of (anchor, tween-driven far edge, live split) via `HpStripMath.DamageGhostBandBounds` using the exact split just written to the sheet; anchors are cleared on `KillGhostTween` / `ClearGhostEdge` so heal bands and post-cleanup zeroed bands are never touched. (A2) `ghostBaseAlpha` defaults to 1 (solid white); heals keep `healFlashAlpha` = 0.75. (A3) `ShakeSplit` converts strength with `HpStripMath.ScreenPxToWorld(strengthPx, pageHeight, Screen.height)` (real viewport pixels). Settle curve, flash, shader and travel sweeps are unchanged.

## Systems

`HpStripPresenter.cs`, `HpStripMath.cs`, `HpStripMathTests.cs`

## Verify

**Card / Setup:** Enter combat normally (any non-bypass deck; `HpStripPresenter` auto-creates at runtime). Have an enemy attack that deals damage to the player: at least one 1-damage hit (14 px floor overshoot) and one 4+ damage hit (~25% proportional overshoot), plus rapid multi-hit bursts while a previous ghost band is still active; also heal player HP during or right after an enemy hit to confirm heal overlays are not disturbed.

**Check:** From hit start through shake, overshoot peak hold, ease-back and ghost collapse, the solid-white damage band stays flush with the split — no red/gray player or enemy region strip appears between the split and the white band (in particular at the downward overshoot peak of a player HP drop). The split still visibly passes its target (`fillSettleOvershoot` behavior unchanged). Heals still use their translucent (`healFlashAlpha` = 0.75) overlay and are never replaced or dragged by `WriteBoundary`; after the ghost finishes or the phase exits, the band disappears cleanly and never reappears from shake/settle updates.

## Related

- Prior overshoot-visibility scenario: `RC-20261222-row208` (settle curve and 14 px floor unchanged; its old "split clears the ghost band" phrasing superseded by band hull following the live split).
- Fix note: `VISUAL-FIX(2026-12-27)` block above `HpStripPresenter.PlayDamage`.

## Play Evidence

<!-- regression-baseline: play=pending last= -->
- 2026-12-27 | session=trigger-hp-ghost-seam-20261227 | kind=trigger | tier=T1 | result=trigger | systems touched since HEAD: HpStripMath.cs, HpStripMathTests.cs, HpStripPresenter.cs
