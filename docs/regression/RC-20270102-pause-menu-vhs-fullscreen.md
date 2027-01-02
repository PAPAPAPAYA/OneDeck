# RC-20270102-pause-menu-vhs-fullscreen — Pause menu is covered by the VhsFullscreen fullscreen pass via ScreenSpaceCamera canvas

> Status: active
> Title: Pause menu is covered by the VhsFullscreen fullscreen pass via ScreenSpaceCamera canvas
> Plan: none
> Category: visual
> EditMode: pass
> Play: pass
> PlayTier: T1
> VerifyMode: manual
> Fixed: 2027-01-02
> Legacy: none
> LastVerified: 2027-01-02

## Scenario

User request 2027-01-02: the URP `Custom/VhsFullscreen` fullscreen post-process must also cover the pause menu (dim, main panel, exit confirmation and abandon confirmation). URP 17 injects VHS at `AfterRenderingPostProcessing` (event 600), writing the intermediate camera color, while a `ScreenSpaceOverlay` canvas is composited straight to `backBufferColor` after `FinalBlit`; that ordering makes an Overlay pause canvas unable to receive scanlines, chromatic split or grain (same precedent as PixelationFullscreen, which covers UI only after the GameScene root canvases and `CardTagTooltip` moved to `ScreenSpaceCamera`). The runtime-built pause menu root canvas now uses `RenderMode.ScreenSpaceCamera` bound to `Camera.main` at `planeDistance = 100`, keeping sorting order 1000 (above the tooltip 300, enlarged card 50 and root canvases 1/-1), the CanvasScaler (1080x1920, matchWidthOrHeight 0), GraphicRaycaster and the EventSystem fallback; `Update` re-binds `worldCamera` to `Camera.main` only when it is null. Sorting safety was reviewed: Main Camera is orthographic at (0, 0, -100) with far = 1000, card/text/button graphics are transparent ZWrite Off, `PhaseTransitionDriver` only translates the camera parent, `GamePause` leaves `Time.timeScale` unchanged so VHS still animates while paused, and VHS has no geometric distortion so click hot zones stay aligned. Side benefit: with pixelation enabled the pause menu is pixelated too.

## Systems

`Assets/Scripts/UXPrototype/PauseMenu.cs` (`EnsureCanvas` builds the root canvas as `ScreenSpaceCamera` + `Camera.main` + `planeDistance` 100; new `_canvas` field; `Update` null-only `worldCamera` fallback), `Assets/Scripts/Editor/Tests/PauseMenuTests.cs` (`EnsureCreated_BuildsMinimalOverlayAndControls` asserts ScreenSpaceCamera, planeDistance 100 and the environment-safe `Camera.main` binding). No prefab, prefab asset, scene or SO changes.

## Verify

**Step:** In Play with the URP VhsFullscreen full-screen effect enabled, press Escape to open the pause menu.<br>**Check:** The dim, main panel, exit confirmation and abandon confirmation all render with VHS scanlines, chromatic split and grain, and the effect keeps animating while paused; the pause menu still responds — click 返回 to close pause, click the speed pills (0.5×/1×/1.5×/2×), drag the volume slider and toggle 静音, open 退出游戏 then 取消, open 图鉴 then return; after closing pause, gameplay input resumes.

**EditMode 2027-01-02:** `PauseMenuTests` 24/24 pass (incl. `EnsureCreated_BuildsMinimalOverlayAndControls` asserting `RenderMode.ScreenSpaceCamera`, `planeDistance` 100 and the environment-safe `Camera.main` binding) plus 51/51 across `GamePauseTests`, `PauseAnimationTrackerTests`, `CompendiumTests`, `MetaCompendiumTests`, `ButtonMotionAndScrollbarTests`, `ButtonDisabledVisualTests`. Compile clean (no console errors); `Assembly-CSharp.dll` / `Assembly-CSharp-Editor.dll` mtimes verified newer than the edited sources after refresh.

## Probe

- Trigger: shop.enter
- Window: 1.0
- Assert: log_free
- Note: manual eye-check — with VHS enabled the pause dim/main panel/exit + abandon confirmations show animated scanlines, chromatic split and grain; all pause controls stay clickable; closing pause restores gameplay input

## Play Evidence

<!-- regression-baseline: play=pending last= -->
- 2027-01-02 | session=pause-vhs-eyecheck-20270102 | kind=manual | tier=T1 | result=pass | User Play eye-check 2027-01-02: with VhsFullscreen enabled the pause dim, main panel, exit confirmation and abandon confirmation show animated scanlines/chromatic split/grain; pause controls respond; closing pause restores gameplay input
