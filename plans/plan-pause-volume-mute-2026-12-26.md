# Pause Menu Volume and Mute (2026-12-26)

> Status: implemented
> Evidence: Sfx.cs + Sfx.Settings.cs (partial facade), PauseMenu.cs volume slider + mute pill; PauseMenuTests 17/17 (4 new volume/mute tests); 69/69 focused EditMode tests passed across PauseMenu, GamePause, PauseGate, Compendium, and Sfx suites (2026-12-26)

## Scope

- Add master-volume control and a mute toggle to the runtime pause menu without enlarging the 520x500 main panel or touching scenes/prefabs.
- Master volume applies to all game audio because every sound in the project routes through `Sfx.Play` (`SfxService` owns the only `AudioSource` pool; there is no separate BGM channel). Mute also suppresses `Sfx.Play` before cooldown/voice allocation.
- Only SFX levels and mute state are persisted. Runtime property writes (`Sfx.MasterVolume`, `Sfx.Muted`) stay non-persisting so tests and transient callers cannot overwrite saved preferences.

## Audio Settings API (`Sfx.Settings.cs`)

- `Sfx` is now a `public static partial class`; volume/mute settings live in `Assets/Scripts/Audio/Sfx.Settings.cs` to keep `Sfx.cs` small.
- Detents: `MasterVolumeMinStep = 0` .. `MasterVolumeMaxStep = 20` (5% per step), default `DefaultMasterVolumeStep = 20` (100%). `MasterVolumeStep` derives from `_masterVolume` (`RoundToInt` + clamp); `GetMasterVolumePercent()` returns the rounded percentage for UI.
- PlayerPrefs keys: `OneDeck.Audio.MasterVolumeStep` (int 0..20) and `OneDeck.Audio.Muted` (int 0/1). Explicit methods `SetMasterVolumeStep(int, bool persist = true)`, `SetMasterVolume(float, bool persist = true)`, `SetMuted(bool, bool persist = true)`, and `ToggleMuted(bool persist = true)` persist and save only when `persist` is true.
- Change events `MasterVolumeStepChanged(int)` (raised only when the integer detent actually changes, so dragging inside one detent stays silent) and `MutedChanged(bool)` (raised only on real transitions) let UI stay in sync.
- Load & reset: `ResetSubsystemState` (`SubsystemRegistration`) reloads saved PlayerPrefs after clearing static fields and event handlers. `ResetForTests()` restores in-memory defaults and destroys the voice pool without touching PlayerPrefs.

## Pause Menu Layout and Interaction

- Existing 520x500 panel (`ContentInset = 44`, 432-wide controls):
	- Title: top 16, h 40.
	- Compendium pill: top 66, h 48.
	- Speed label/value row: top 124, h 24 (20pt); speed slider: top 152, h 34, full width 432; speed ticks: top 189, h 22.
	- Volume label ("音量") + percentage text (`"100%"`): top 218, h 24 (20pt).
	- Volume slider (left 44, w 292, h 40, whole-number steps 0..20) + mute pill (left 352, w 124, h 40, label "静音" / "已静音"): right edge 352+124 = 476 aligns with every other 432-wide control; 16px gap between slider hit area and pill.
	- Resume pill: top 296, h 54; divider: top 360, h 2; Abandon: top 372, h 50; Exit: top 432, h 50 (bottom 482 < 500).
- Slider builder generalized from `CreateSpeedSlider` to `CreateSlider(parent, name, left, top, width, height, min, max, initial, onChanged)`; both sliders share one visual template.
- Interaction rules:
	- Dragging the slider calls `Sfx.SetMasterVolumeStep(step)` and unmutes automatically only when currently muted and `step > 0` (dragging to 0% while muted stays muted).
	- Clicking the mute pill calls `ToggleMute()` (`Sfx.SetMuted(!Sfx.Muted)`), preserving the slider position; unmuting plays `SfxCue.UI11` as an audible confirmation of the restored level.
	- Changing volume to a new detent while unmuted plays `UI11` from `HandleMasterVolumeStepChanged` so each step auditions the new loudness. Dragging to 0% is silent because `_masterVolume == 0` and `Sfx.Play` rejects `"zero-volume"` before allocating voices.
	- Mute visual state uses `ResultPillButton.SetPressed(muted)` (pressed palette = muted look) and text "已静音" / "静音". `_muteVisualApplied` guards `SetPressed` so unrelated volume updates never snap an active hover lift tween to rest.
	- Controls resync from `Sfx` on open (`ApplyPauseState`) and via `MasterVolumeStepChanged` / `MutedChanged` subscriptions (unsubscribed in `OnDestroy`).

## Verification

- EditMode only (no Play Mode run requested): `EditorSceneManager.SaveOpenScenes()` run before each Test Runner batch; forced `refresh_unity(compile: "request")` with verified `Assembly-CSharp.dll` / `Assembly-CSharp-Editor.dll` timestamps newer than all touched `.cs` files.
- Batch 1 (41/41 passed): `PauseMenuTests` 17/17 (including new `VolumeSlider_UpdatesPreferenceLabelAndKeepsPauseOpen`, `MuteToggle_TogglesMuteKeepsVolumeAndUpdatesVisual`, `Mute_HoverPoseSurvivesVolumeChangeSync`, `VolumeSlider_DragWhileMutedUnmutesOnlyAboveZero`), `GamePauseTests` 4/4, `PauseAnimationTrackerTests` 2/2, `PauseCombatGateTests` 3/3, `SfxServiceTests` 5/5, `SfxFacadeTests` 3/3, `SfxTuningTests` 4/4, `SfxTraceTests` 3/3.
- Batch 2 (28/28 passed): `CompendiumTests`, `SfxCatalogTests`, `SfxPlaybackRouterTests` (verifies `PauseMenu` construction/layout changes did not break the compendium overlay).
- `PauseMenuTests` SetUp/TearDown snapshot and restore the two PlayerPrefs keys so tests never leak persisted audio settings to the developer profile.
