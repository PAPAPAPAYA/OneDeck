# Pause Menu (2026-12-17)

> Status: implemented
> Evidence: PauseMenu.cs and GamePause.cs live (4fe5b217, dfb0edff, 06466829); PauseMenuTests, GamePauseTests, PauseGateTests

## Scope

- Runtime modal pause surface: dim backdrop, centered ink panel, title "暂停", disabled "图鉴" placeholder, combat animation-speed slider, "返回", disabled "放弃本局" placeholder, and "退出游戏" with confirmation.
	UPDATE 2026-12-18: the 放弃本局 placeholder is now a working action with its own confirmation
	sub-layer (plans/plan-abandon-run-2026-12-18.md, implemented); the disabled state now tracks
	`RunAbandonFlow.CanAbandon` per frame instead of being unconditional. The 图鉴 placeholder
	statement was already stale before this (the compendium shipped with its own page).
	UPDATE 2026-12-26: master volume slider and persistent mute pill added (plans/plan-pause-volume-mute-2026-12-26.md,
	implemented). Panel stays 520x500; speed/volume rows use the re-spaced vertical layout in that plan.
- Escape opens the menu, cancels an open confirmation, then resumes.
- Combat speed is adjustable while paused. A change takes effect at the next animation segment, not in the segment already playing. The preference persists in PlayerPrefs.
- No gameplay, balance, or Play Mode test changes are part of this plan.

## Pause Ownership

`GamePause` is a process-wide latch, separate from `CombatManager.BlockInput` and `ShopInputGate` reference counts. In-flight animations call reset/unblock at their completion boundaries, so storing pause in either counter would let an animation erase the pause. A frame stamp also holds gameplay on the open/close frame so Update order and the same click or key edge cannot leak through.

The latch does not use Time.timeScale. Existing combat pacing, tweens, and unscaled transition waits must not be retimed globally. Instead the gameplay entry points check the latch, while already-issued animation coroutines and batches keep running. Their continuations wait at the next gameplay boundary.

## Resume Boundaries

- `CombatManager.Update`, reveal entry points, recorder auto-play, and continuations.
- `AnimationStateTracker` queues raised events while paused and does not flush or consume its timeout clock until resume.
- Round-end / round-start after a start-card shuffle stays one atomic step.
- Phase result advancement, shop world buttons/cards, settle choices, reroll and sale cleanup, shop camera scroll, and phase-transition landing waits.

## Animation Speed

`CombatAnimationPace` keeps the designer base and round ramp, then applies the player multiplier in `Recompute`: effective scale = base * round multiplier * user speed. `GamePause.SetAnimationSpeedIndex` stores the pending multiplier and PlayerPrefs value; reveal entry and the next playback segment commit it. The active segment keeps its old speed. Options: 0.5x, 1x, 1.5x, 2x; default 1x.

## Presentation

`PauseMenu` follows the existing runtime overlay panel pattern (Screen Space Overlay, 1080x1920 reference, width-matched scaler). It reuses `ResultPillButton`, the shared rounded-corner sprite, and `GameColorPalette`. Disabled buttons use the flat, shadowless `ResultPillButton.SetDisabled` state. The menu creates itself on demand and owns no prefab or scene edits. `ShopHudBinder`'s existing Options key opens it.

### Compact Layout Update (2026-12-18)

- A 16:9 Game view at 750x422 produces a 1080x607.68 scaled canvas. The original 760x1040 panel exceeded that height, so its title and lower controls were clipped.
- The main panel is now 520x500 with 432-wide controls and compact spacing. Exit confirmation is 500x300; abandon confirmation is 500x220 and contains only the title plus the two action buttons. The speed grabber is 24x32 inside a 38-high slider band.
- Play Mode checks at 750x422 confirmed the main panel, exit confirmation, and abandon confirmation all fit, with readable text and no clipped controls. `PauseMenuTests` guards the panel and dialog bounds plus handle containment.

## Verification

- EditMode: latch/frame gating, speed persistence and segment commit, menu structure and back flow, confirmation one-shot, tracker queue, combat reveal gates, and round boundary.
- Compile in Unity and inspect the final diff; no Play Mode run.
- Result (2026-12-17): Unity compilation clean; 114 focused EditMode tests passed. Full EditMode: 1168 passed, 1 skipped, 1 pre-existing failure in `SettleFlyTargetTests` (the untouched test expects the old 0.88/0.8 viewport fallback while baseline `ShopSettleMode` uses 0.94/0.9).
- Result (2026-12-18): 16:9 750x422 Play Mode visual pass completed for the compact main panel and both confirmations. Unity compilation clean; `PauseMenuTests` 11/11 passed (including the new compact-bounds assertions) and the other pause gate suites 9/9 passed.
- Result (2026-12-18, follow-up): abandon confirmation reduced to 500x220 with only the "放弃本局?" title, "取消", and "放弃本局" buttons. Play Mode at 750x422 confirmed the removed explanation and clean fit; `PauseMenuTests` 11/11 passed.
