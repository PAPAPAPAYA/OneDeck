# RC-20261229-compendium-scrollbar-track-smooth-scroll — Compendium scrollbar track click smooth-scrolls instead of teleporting

> Status: active
> Title: Compendium scrollbar track click smooth-scrolls instead of teleporting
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

In the pause-menu Compendium (`CompendiumPage`), left-clicking the scrollbar track outside the handle no longer teleports `_scrollOffset` straight to the clicked track ratio. Instead it starts a short smooth tween (`0.2s`, `Ease.OutCubic`, `.SetUpdate(UpdateType.Normal, true)`, unscaled so it still plays while gameplay is paused) that writes `_scrollOffset` through `ScrollTo` each tick to refresh visible grid cards and scrollbar handle together. Releasing the left button immediately does NOT stop the tween — it continues to the clicked target so the handle center aligns with the click y. Pressing on the track and dragging (pointer moves more than `0.01` from the press point) immediately kills the smooth tween and switches to 1:1 handle-follow dragging; pressing the handle directly also kills any in-flight track tween so handle drags stay 1:1. Mouse-wheel scrolling (`ScrollBy`), filter changes (`SelectFilter`), `RebuildViews`, starting card focus (`FocusCard`), `Close()` and `OnDisable()` all cancel an active track tween (note `ScrollTo` itself does not kill it because the tween drives `ScrollTo`). While a card is focused, scrollbar and wheel input remain locked: clicking the scrollbar only cancels focus without changing `_scrollOffset` or starting a track tween.

## Systems

`CompendiumPage.cs` (`ScrollbarTrackSmoothDuration = 0.2f`, `_trackScrollTween`, `_scrollbarDragFromTrack`, `_scrollbarDragMoved`, `_scrollbarDragPressPoint`, `IsScrollbarTrackScrolling`, `CompleteTrackScrollForTests`, `BeginScrollbarDragAt`, `UpdateScrollbarDragAt`, `EndScrollbarDrag`, `ScrollBy`, `SelectFilter`, `RebuildViews`, `FocusCard`, `Close`, `OnDisable`); tests in `CompendiumTests.cs` (`Scrollbar_HitAreaHandleDragTrackSmoothScrollAndFocusScrollLockWork`) and `ButtonMotionAndScrollbarTests.cs`.

## Verify

**Step:** Pause > 图鉴 with more cards than one page (scroll handle smaller than track). Left-click the empty track well above or below the handle and release immediately; repeat clicking another track point while a previous track tween is still moving. Repeat clicking a track point but keep holding and move the mouse up/down. Scroll with the mouse wheel right after a track click, and separately click a scrollbar point during card focus.<br>**Check:** Immediately after the track click `_scrollOffset` has not jumped to the click ratio; over ~0.2s (unscaled time, continues past button release) `_scrollOffset` smoothly reaches the clamped click ratio and the scrollbar handle center lands at the click y. A second track click retargets smoothly from the current position. Moving the pointer >0.01 while still holding switches immediately to 1:1 drag (tween stops, handle follows pointer without snap); releasing after a handle drag stops scrolling. Mouse wheel cancels the track tween immediately; during card focus wheel and scrollbar are locked and a click on the scrollbar only unfocuses the card with `_scrollOffset` unchanged and no track tween started.

## Probe

- Trigger: shop.enter
- Window: 1.0
- Assert: log_free

## Play Evidence

<!-- regression-baseline: play=pending last= -->
- 2026-12-29 | session=user-play-20261229-button-motion | kind=manual | tier=T1 | result=pass | User Play-verified unified button motion, pause pill press animation, and compendium scrollbar smooth track scroll; no issues found
