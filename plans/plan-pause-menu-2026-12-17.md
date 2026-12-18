# Pause Menu (2026-12-17)

## Scope

- Runtime modal pause surface: dim backdrop, centered ink panel, title "暂停", disabled "图鉴" placeholder, combat animation-speed slider, "返回", disabled "放弃本局" placeholder, and "退出游戏" with confirmation.
  UPDATE 2026-12-18: the 放弃本局 placeholder is now a working action with its own confirmation
  sub-layer (plans/plan-abandon-run-2026-12-18.md, implemented); the disabled state now tracks
  `RunAbandonFlow.CanAbandon` per frame instead of being unconditional. The 图鉴 placeholder
  statement was already stale before this (the compendium shipped with its own page).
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

## Verification

- EditMode: latch/frame gating, speed persistence and segment commit, menu structure and back flow, confirmation one-shot, tracker queue, combat reveal gates, and round boundary.
- Compile in Unity and inspect the final diff; no Play Mode run.
- Result (2026-12-17): Unity compilation clean; 114 focused EditMode tests passed. Full EditMode: 1168 passed, 1 skipped, 1 pre-existing failure in `SettleFlyTargetTests` (the untouched test expects the old 0.88/0.8 viewport fallback while baseline `ShopSettleMode` uses 0.94/0.9).
