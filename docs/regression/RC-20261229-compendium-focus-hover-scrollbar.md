# RC-20261229-compendium-focus-hover-scrollbar — Compendium in-place focus enlarge, top-left hover lift, pinned tooltip and draggable scrollbar

> Status: active
> Title: Compendium in-place focus enlarge, top-left hover lift, pinned tooltip and draggable scrollbar
> Plan: none
> Category: visual
> EditMode: pass
> Play: pass
> PlayTier: T1
> VerifyMode: manual
> Fixed: 2026-12-29
> Legacy: none
> LastVerified: 2026-12-29

## Scenario

In the pause-menu world-space Compendium (`CompendiumPage`), card interactions must match the shop's `ShopCardView` feel instead of spawning a separate 2.4x clone preview with a dim overlay and a 关闭 button. Clicking an unlocked card focuses that exact card instance and tweens it to the viewport center at ~2.4x in front of the masks (sorting order 50); clicking anywhere else, or pressing Esc (`HandleBack`), only cancels focus and tweens the card back to its current slot without switching filters, pressing 返回 or scrolling. Hovering an unfocused card lifts it diagonally top-left (`(-hoverLift, +hoverLift)` with shop overshoot/duration), not straight up, while its `PhysicalCardBigShadow` stays grounded at the slot (ShopCardView pin rule: pinned during lift and drop-back glide, reattached once back at rest or on focus enlarge). During focus the shared shop `CardTagTooltip` pins for the card and renders on layer 31 through the Compendium camera (never covered by it), then unpins and restores `Camera.main` and layer 0 on unfocus/close/disable. The scrollbar handle can be dragged directly via a widened hit zone (half-width 0.3, wider than the 0.11 visual bar) with no press jump; clicking the track outside the handle smooth-scrolls the handle center to that position over ~0.2s (OutCubic) even if released immediately, switching to 1:1 dragging if the pointer moves while held; horizontal pointer drift keeps tracking until mouse-up; focus locks wheel and scrollbar drag input.

## Systems

`CompendiumPage.cs` (focus/unfocus in place, input seams `HandlePrimaryClickAt` / `HandlePrimaryReleaseAt` / `BeginScrollbarDragAt` / `UpdateScrollbarDragAt` / `EndScrollbarDrag`, scrollbar hit math, `CardTagTooltip` camera override wiring, `UnfocusCard` / `Close` / `OnDisable` cleanup); `CompendiumCardView.cs` (`HandleHover` top-left tween, `SetFocusLocked`, `ResetHoverImmediate`, `IsFocusLocked`, `HoverTargetLocalOffset`); `CardTagTooltip.cs` (`SetCameraOverride` / `ClearCameraOverride`, `worldCamera` + recursive layer override applied in `BuildUI`/`Show`/`UpdatePosition`, `col.enabled` bounds fallback via SpriteRenderer bounds); `CompendiumTests.cs`.

## Verify

**Step:** Pause > 图鉴. Hover several unlocked cards without clicking; click an unlocked card to focus it; with focus active, click another card, a filter tab, 返回, the scrollbar and empty space (one run each) and press Esc separately; release and press Esc again. With focus active, try the mouse wheel and dragging the scrollbar. After cancelling focus, drag the scrollbar handle starting from a point inside the 0.3 half-width hot zone but outside the 0.11 visual bar (note `_scrollOffset` on press, then drag down/up past the track ends and sideways far from the bar); click the track above/below the handle and keep holding to drag; release the left button and move the mouse away. Close the page while a focus is active (or after re-focusing), then hover a shop card that shows `CardTagTooltip`.<br>**Check:** Hover moves cards toward upper-left (`-0.25, +0.25` default) smoothly and settles back at rest on exit; the card's big background shadow (`PhysicalCardBigShadow`) does NOT ride the hover lift or drop-back glide (it stays on the grid slot and reattaches once rest returns), and on focus enlarge the shadow flies with the card. Focus never creates a new card GameObject (view count unchanged), scales/moves the clicked card itself to the center of the viewport (~2.4x) fully inside the top/bottom masks, and pins its `CardTagTooltip` visibly on layer 31 for `CompendiumCamera` when the card has tooltip content. Clicking anywhere else, or first Esc, only unfocuses: card returns to its slot and original scale/sorting, tooltip unpins, no filter change, no page close, no scroll change, scrollbar drag never starts; second Esc returns `false` from `CompendiumPage.HandleBack` so the pause-menu layer handles it. Wheel and scrollbar input do not scroll while focused. Grabbing the handle does not jump `_scrollOffset`; dragging down increases offset and dragging up decreases it within `[0, MaxScroll]` even when pointer x moves far away; clicking track outside handle smooth-scrolls (~0.2s, OutCubic) handle center to click y without teleporting, continuing to the clicked position if released immediately or switching to 1:1 follow when dragged; releasing mouse after a handle drag stops dragging. Closing or disabling the page while focused cleans focus immediately, unpins tips and restores `CardTagTooltip` `worldCamera` to `Camera.main` and all tooltip layers to their original default so shop tooltips render normally afterwards. EditMode coverage: `CompendiumTests` (`Focus_*`, `Hover_*`, `Scrollbar_*`, `Preview_IsOnlyForUnlockedCardsAndPauseBackStackHandlesItFirst`, `CardTagTooltip_OverrideAppliesToNewBareComponentAndClearsSafely`).

## Play Evidence

<!-- regression-baseline: play=pending last= -->
- 2026-12-29 | session=user-play-20261229 | kind=manual | tier=T1 | result=pass | User Play-verified compendium focus/hover/scrollbar interactions and approved commit
