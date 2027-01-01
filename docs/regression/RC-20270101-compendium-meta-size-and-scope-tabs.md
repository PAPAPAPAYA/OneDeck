# RC-20270101-compendium-meta-size-and-scope-tabs — Compendium meta card rest scale, star-only locked wells and row-2 scope nav

> Status: active
> Title: Compendium meta card rest scale, star-only locked wells and row-2 scope nav
> Plan: none
> Category: visual
> EditMode: pass
> Play: pending
> PlayTier: T1
> VerifyMode: manual
> Fixed: 2027-01-01
> Legacy: none
> Tests: CompendiumTests.RowTwoScopeNav_TabsStayFixedAcrossScopes_GridAlignsToMargins_AndSelfPickStartsAtLeft, CompendiumTests.LockedEntries_ShowRecessedWellWithCenteredRarityStarsOnly, CompendiumTests.PendingEntries_RenderStarsOnlyInWell_WithoutLockedPendingHintText, MetaCompendiumTests.MetaScope_UnlockedFacesKeepPrefabScale_AndMatchNormalCardWidthWithoutOverlap, MetaCompendiumTests.MetaScope_PendingRevealSweep_PreservesRestScaleAndRestoresFullFaceWidth

## Scenario

Three compendium presentation regressions fixed together: (1) unlocked 局外 cards rendered at 1.25x prefab size (`_visualRoot.localScale` forced to `Vector3.one` instead of the prefab's `0.8` rest scale), overlapping adjacent slots; (2) locked `IsPending` slots rendered an extra "待激活 / ✦✦卡 x/5" `LockedPendingHint` label below the stars instead of a clean star-only well; (3) `[卡牌]`/`[局外]` tabs sat on the title row next to `图鉴`, the grid was indented from the title margin and far from the scrollbar, and switching to 局外 changed layout rhythm. Fixed behavior: unlocked 局外 faces keep the prefab rest scale (face width 2.56u, `FaceScaleX` rest-relative) through open/reveal/complete; locked wells show only centered `LockedStars` on `LockedWell`/`LockedShadow` (no `LockedPendingHint`, while `Entry.IsPending`/`PendingHint` data stays intact); row 1 holds only `图鉴`, counter and `返回`, row 2 starts with `[卡牌][局外]` flush at `-HalfWidth + ScreenMargin` and never moves across scope switches, tag filters sit after `ScopeFilterGroupGap` (or flush at the left margin in self-pick), and grid columns span from the left margin to `ScrollBarX - GridScrollBarGap` (`PitchX` clamped to `[MinGridPitchX, MaxGridPitchX]`).

## Systems

`CompendiumCardView.cs` (`_restLocalScale` cached in `Build`/`BuildMetaPresentation`, `ApplyMetaRootScale`, `FaceScaleX`, `PrepareMetaForOpen`, `SetRevealScaleX`, `CompleteReveal`, `BuildLockedPresentation`, `PrepareForOpen`, removed `LockedHint`/`_lockedHint`), `CompendiumPage.cs` (`BuildWorldChrome`, `LayoutScopeButtons`, `BuildFilters` with `DestroyFilterButtons()`, grid pitch/center constants, `ScreenMargin`/`FilterCenterOffset` visibility), `CompendiumTests.cs`, `MetaCompendiumTests.cs`.

## Verify

**Step:** EditMode: run `CompendiumTests`, `MetaCompendiumTests` and `ButtonMotionAndScrollbarTests` (all three fixtures). Play: open the game, press Esc to open the pause menu, click `图鉴`; inspect row 1 and row 2, compare a unlocked card's width on `卡牌` against a unlocked card on `局外`, switch back and forth between `卡牌` and `局外` and between tag filters, inspect several pending locked wells (`IsPending`, e.g. `UTILITY_SLOT_U_1` before its 5-target threshold is met), unlock a fresh 局外 milestone via settlement to watch its pending reveal sweep, then enter one self-pick mode (both with and without tag filters if reachable) and exit back to normal 图鉴.<br>**Check:** Row 1 has only `图鉴`/`已解锁 X / Y`/`返回`; `[卡牌]`/`[局外]` sit on row 2 flush with the title's left edge and never jump when switching scope; filter capsules start right of `局外` with a clear group gap and never overlap `返回`; column 1 left edge aligns with `图鉴`/`[卡牌]` and column 6 right edge stops neatly just before the scrollbar; switching to `局外` only hides filter capsules (no white band above the grid, viewport position unchanged); unlocked 局外 cards are the same size as normal cards and never overlap neighbors during or after reveal; every locked slot shows only its rarity stars centered in the well with no "待激活" text; self-pick hides the scope tabs and starts tag filters flush at the left margin, and returning to normal 图鉴 restores tabs and filter positions.

## Probe

- Trigger: none

## Play Evidence

<!-- regression-baseline: play=pending last= -->
