# SFX Mix And Trace Guide

Status: implemented 2026-12-22. This guide covers the temporary SFX runtime under `Assets/Scripts/Audio/` and the shop/compendium/pause feedback changes built on it.

## 1. What changed

- Every cue now gets a nonzero per-call pitch range by default (`40 cents`); `SfxCatalog.BuildMix` applies tuned overrides from `20` to `70 cents`. `SfxPitchJitter.NextCents` keeps each draw symmetric but at least `35%` of its half-range away from zero, so repeated plays no longer sound nearly identical by chance.
- `CHover` is lower and darker: `-5 dB`, `-8 semitones`, plus `+/-70 cents` variation. Its base amplitude is `0.5623x` and base pitch is `0.62996x` versus the previous flat cue; the wider jitter now keeps moving around that lower centre.
- `CP-01` and `CP-02` WAV data was raised by `+14.0 dB` in place: whole-file RMS moved from `-43.8` to `-29.8 dBFS` for CP-01 and from `-42.2` to `-28.2 dBFS` for CP-02; peaks moved from `-17.4` to `-3.4` and `-19.4` to `-5.4 dBFS`. The clips remain 24-bit/96 kHz stereo with no clipping and no extra runtime gain in `SfxCatalog`.
- The shop Options button no longer stacks `B-Press`/`B-Confirm` on top of the pause modal's `M-Open`. `ShopHudBinder` calls `PhysButton.SetGenericPressSfx(false)` for Options; hover still plays `B-Hover`, and release now produces only the modal-open cue. Other world buttons keep the generic press and release cues.
- A `PhysButton` whose world action disables itself no longer stacks `B-Deny` on top of `B-Confirm`. Disabling a hovered button externally, or entering an already-disabled button, still plays the refusal cue once per pointer enter.
- Settlement entry no longer replays a cue per XP waypoint: `MS-01` plays once at `0.5` volume for the fill, `MS-02` plays once when the highest threshold is reached, then `MS-03` and `MS-04` keep their single completion/pack beats. Decoupled 2026-12-26: the XP bar fill itself starts as soon as the camera transition finishes (`PhaseTransitionDriver.IsTransitioning == false`) and does not wait for `TR-07`; only `MS-01` (played by a separate coroutine gated by `HasMovingSegment`) waits for `TR-07`'s voice to stop (8 s timeout backstop), so `MS-01` can be logged after `MS-02`/`MS-03` when the bar finishes inside `TR-07`'s ~3.5 s tail. `StopEntryAnimation` (via `Exit`/`OnDisable`) and generation changes cancel a pending `MS-01`.
- Every `Sfx.Play` attempt can be written to the Play Mode trace as JSON Lines, and `tools/scripts/analyze_sfx_log.py` turns a session into frequency, gap, active-voice and same-frame-stack tables.

## 2. Playback equation

`Sfx.Play(SfxCue cue, float volume = 1f, float pitch = 1f, ...)` captures the caller member and source file name as `origin`. The final values are:

```text
appliedVolume = clamp01(MasterVolume * clamp01(volume) * 10^(GainDb / 20))
basePitch     = pitch * 2^(PitchSemitones / 12)
appliedPitch  = clamp(basePitch * 2^(jitterCents / 1200), 0.05, 3)
```

`GainDb`, `PitchSemitones` and `PitchJitterCents` are authored per cue in `SfxCatalog.BuildMix`. `PitchJitterCents` is the half-range, not a standard deviation: `40` draws `sign * uniform(0.35, 1.0) * 40` cents, so every play moves at least `14` cents and stays within `[-40, +40]`. The audio-only `SfxPitchJitter` stream uses an integer seed (UTC ticks XOR tick count, or `Sfx.SetPitchVariationSeedForTests`); it never consumes a gameplay `RngChannel`, so it cannot change deterministic game logic. Passing a half-range of `0` returns `0` at the API level; the catalog gives every cue a nonzero range (`BuildMix` starts all entries at the `40`-cent default and then applies the overrides).

### Current mix table

| Cue(s) | Gain (dB) | Pitch offset (semitones) | Random range (cents) |
|---|---:|---:|---:|
| `CHover` | -5 | -8 | 70 |
| `BHover`, `CFlip` | 0 | 0 | 50 |
| `CTap`, `CPlace`, `CRemove`, `CShake`, `CA04`, `CA08`, `CA09`, `CA10`, `CA11`, `CA12`, `CA14`, `CA17`, `CA18`, `CA19_CA20`, `CA23`, `CA24`, `SH06`, `SH12` | 0 | 0 | 45 |
| `BPress`, `CFocus`, `UI11`, `CA25` (default) | 0 | 0 | 40 |
| `CA01_CA02`, `SH23` | 0 | 0 | 35 |
| `BConfirm`, `CMove`, `MS06` | 0 | 0 | 30 |
| `BDeny`, `MS01`, `MS02`, `MS03`, `RS01` | 0 | 0 | 25 |
| `MOpen`, `MClose`, `MS04`, `PA06`, `PA09`, `CP01`, `CP02`, `TR01`, `TR04`, `TR07`, `NT02` | 0 | 0 | 20 |

Change only the authoring table in `Assets/Scripts/Audio/SfxCatalog.cs`; do not edit clip pitch in the WAV unless the base asset itself is wrong. The default `40` cents is assigned to every catalog entry before overrides, so a newly added cue cannot silently stay at `0`.

## 3. Play Mode trigger log

`SfxTrace` appends to `CombatLogs/PlayMode/Play_<yyyyMMdd_HHmmss_fff>/sfx.jsonl` whenever `PlayModeTrace` has an active session directory. It shares the session folder with the existing `trace.log`; it does not create a second trace system. With tracing inactive no SFX file is written.

Every attempt is one flat JSON object, including rejected attempts. Key groups:

- Identity and result: `v`, `seq`, `type` (`sfx`), `cue`, `origin`, `result` (`played` or `rejected`), `reason`, `voice`, `clip`, `clipMs`.
- Timeline: `tMs` (unscaled clock), `elapsedMs` (session clock, used for rates and gaps), `frame`, `endTMs` (expected end after clip length and applied pitch), `phase`, `combat`.
- Mix audit: `requestedVolume`, `requestedPitch`, `masterVolume`, `gainDb`, `appliedVolume`, `basePitch`, `pitchSemitones`, `jitterRangeCents`, `jitterCents`, `appliedPitch`, `pitchSeed`.
- Voice overlap: `activeBefore[]`, `activeAfter[]` (playing cues snapshotted from the 16 pooled `SfxService` sources before/after this attempt), `activeCountBefore`, `sameCueActiveBefore`.

Rejections are explicit (`muted`, `invalid-cue`, `invalid-request`, `zero-volume`, `unavailable`, `missing-clip`, `cooldown`, `pool-full`) rather than missing rows. The logger is guarded by a lock, flushes each line, and catches file I/O failures so logging cannot break gameplay.

### Reading the log

Use the project Python (no third-party packages):

```powershell
python tools/scripts/analyze_sfx_log.py
python tools/scripts/analyze_sfx_log.py path/to/Play_20261221_230000_000/sfx.jsonl --top 30 --stacks 15
python tools/scripts/analyze_sfx_log.py path/to/sfx.jsonl --json
```

With no path the analyzer picks the newest `CombatLogs/PlayMode/Play_*/sfx.jsonl`. The report includes:

- attempts, played/rejected counts, session duration and played attempts per minute;
- per-cue plays, attempts, per-minute rate, gap p50/p95 in milliseconds, average `activeBefore`, and `sameCueActiveBefore`;
- same-frame stacks where two or more played cues share a frame, with session-relative timestamp;
- rejection reasons, attempts by phase, and top call origins (caller method plus source file).

`activeBefore`/`activeAfter` cover only the SfxService voice pool, not unrelated `AudioSource`s. A same-frame stack proves simultaneous submissions; cross-frame overlap is approximate evidence from the active-voice snapshot and clip tails ending at `endTMs`. Use both with the actual listening check.

### Tuning loop

1. Run a real shop/combat flow with a PlayModeTrace session: hover cards and buttons, open and close the compendium, open and close the pause modal, trigger a few card reveals and purchases.
2. Run `analyze_sfx_log.py` and check the highest-rate cues, short p95 gaps, high `avgActiveBefore`, same-frame stacks and rejection reasons.
3. Change values only in `SfxCatalog.BuildMix` for tone/gain/jitter. If multiple cues are layered at one site, remove the unwanted site cue or gate the generic button cues at the owning component, as `ShopHudBinder` does for Options.
4. Rebuild and repeat the same flow. Keep a short before/after note with cue, site, mix values and the measured rate/stack outcome.

For settlement entries, the analyzer should show at most one played `MS01` and one played `MS02` per entry; `MS01`'s `activeBefore` must not contain `TR07`, and `sameCueActiveBefore` is `0` for `MS01` (it never stacks with itself). `MS01` may appear after `MS02`/`MS03` in `elapsedMs` order — the XP bar starts on camera landing while `MS01` waits only for `TR07` to end. A `BConfirm` originating from `PhysButton.FinishPress` must never be followed on the same frame by a `BDeny` from `PlayDenyOncePerEnter` (external refusal and disabled-entry denies are intentional).

## 4. Verification and boundaries

- Edit Mode coverage lives in `Assets/Scripts/Editor/Tests/SfxTuningTests.cs`: the 35%-from-centre jitter distribution, full-catalog nonzero jitter sanity, `CHover` `-5 dB / -8 st / 70 c` applied values, facade jitter, Options world-button gating, self-disabling button refusal regression, and a temp-directory trace JSON round trip. `Assets/Scripts/Editor/Tests/ShopSettleModeTests.cs` covers the one fill-bed / highest-threshold chime planner flags plus the decoupled entry timing (bar fill starts on camera landing during `TR07` tail; deferred `MS01` fires once at 0.5 after `TR07` ends and is cancelled by `StopEntryAnimation` or a newer generation).
- The mix/volume changes, the button refusal and the settlement layering (including the 2026-12-26 XP-fill/`TR-07` decoupling, which only has Edit Mode coroutine-stepping verification) have not been auditioned in an interactive Play Mode session as part of this edit. The log analyzer and compile checks are not a substitute for listening to the final clips and layered actions in engine.
