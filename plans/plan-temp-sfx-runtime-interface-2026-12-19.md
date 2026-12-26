# Temporary SFX Runtime Interface (Phase 1)

> Status: implemented
> Evidence: 3f2ea3c6 (Phase 1 runtime skeleton + tests) and e2c89e3a (cue triggers wired across shop, combat, transitions, pause and settle)

原状态: interface skeleton implemented on 2026-12-19. It is deliberately independent of all gameplay call sites; trigger wiring is the next phase.

> 2026-12-21: the runtime interface has advanced beyond this historical skeleton. Current `Sfx.Play` accepts per-call volume/pitch, applies per-cue gain/pitch/jitter, and optionally writes `sfx.jsonl`; see `docs/SfxIterationGuide.md` for the live contract.

Source of truth for cue meaning, trigger timing and mix layering: `plans/plan-temp-sfx-final-manifest-v6-2026-12-19.md`. This note covers only the runtime contract.

## 1. What this phase provides

- `Assets/Scripts/Audio/SfxCue.cs`: 46 append-only logical cue IDs. Every value matches one row in the v6 manifest; values are never renumbered or reused.
- `Assets/Scripts/Audio/SfxCatalog.cs`: the immutable 46-row authoring table (canonical ID, group, optional flag, small rate-limit guard) plus clip-name parsing. No Unity objects or game state.
- `Assets/Scripts/Audio/SfxPlaybackRouter.cs`: pure per-cue cooldown and first-idle-voice selection. It takes unscaled time, so a paused game can still play modal and pause cues.
- `Assets/Scripts/Audio/SfxService.cs`: runtime adapter. It lazily creates one persistent `[Sfx]` root with 16 pooled 2D `AudioSource` voices, loads clips from `Resources/Sfx`, and returns `false` without throwing when no clip exists.
- `Assets/Scripts/Audio/Sfx.cs`: the call-site facade (`Sfx.Play(SfxCue.BConfirm)`), global temporary-SFX volume/mute, and a test reset seam.

No scene, prefab, animation, gameplay manager or asset/meta file is changed by this phase.

## 2. Call-site contract

```csharp
Sfx.Play(SfxCue.BConfirm);                       // default full volume / 1x pitch
Sfx.Play(SfxCue.CA04, 0.9f, 0.94f);              // optional per-call volume / pitch variant
if (Sfx.IsAvailable(SfxCue.CShake)) { /* optional work */ }
```

- Call `Sfx.Play` directly at the actual visible beat / completed state transition. Do not poll state in `Update`, and do not call it from pure effect logic that may run without visuals.
- The return value is `true` only when an idle voice accepted the request. Missing clips, optional cues, invalid arguments, cooldowns and an exhausted pool return `false`; call sites must not use this as game logic.
- `Sfx.MasterVolume` is clamped to 0..1 and `Sfx.Muted` is a hard temporary-SFX mute. Muted or zero-volume calls exit before creating the service or consuming cooldowns/voices.
- `pitch` is clamped to `SfxService.MinPitch..MaxPitch` (0.05..3). Non-positive or NaN inputs are rejected. Use pitch/volume for same-clip family variants instead of adding logical IDs.
- The service is pre-created after scene load and also lazily ensured by `Sfx.Play` / `Sfx.IsAvailable`. It is safe before any clip exists.
- Cooldowns are per-cue interface guards, not semantic quotas. For example, `CA25` still needs its caller-level first-crossing latch, `RS01` still needs the real phase reveal point, and `PA06` still needs the caller to let the short exit cue start before closing the app.

## 3. Clip contract

Drop one file per logical cue directly under `Assets/Resources/Sfx/`. Recommended names are the enum spelling (for example `BHover.ogg`, `CA04.wav`, `CA01_CA02.wav`). Canonical v6 IDs also resolve (`B-Hover`, `CA-01 + CA-02`, `UI-11`); matching is case-insensitive and ignores spaces and punctuation, so `b_hover` resolves to `BHover`.

- There is currently one clip slot per cue. File-name suffixes such as `B-Hover-02` do **not** resolve; add a later variant-provider layer if alternate takes are needed.
- Cues without a file, including optional `CShake` and `CA25`, are silently unavailable. Unrelated or ambiguous duplicate files are ignored (duplicates warn once during resource load).
- `SfxService.RegisterClip(cue, clip)` is the explicit import/test seam; passing `null` clears its availability.
- `Sfx.IsAvailable(cue)` lets a call site skip optional work; no production call site is wired yet.

## 4. What is intentionally not in this phase

- No trigger hookup in buttons, card views, combat, shop, rewards, results, pause, compendium or transitions.
- No actual clips, synthesized placeholders, mixer groups, ducking, priority-based voice stealing or background-music ownership. A full voice pool drops a request rather than cutting a still-playing sound.
- No alternate-clip bank or persistent per-cue cooldown tuning. The few nonzero guard values in `SfxCatalog` only protect known high-frequency cues (`B-Hover`, `C-Hover`, `C-Flip`, `UI-11`, `C-Shake`, `MS-01`, `MS-02`, `CA-25`, `RS-01`).

## 5. Verification

- `Assets/Scripts/Editor/Tests/SfxCatalogTests.cs`: enum/order/count, manifest groups, optional flags, canonical-ID/name mapping, invalid lookups.
- `Assets/Scripts/Editor/Tests/SfxPlaybackRouterTests.cs`: voice choice, busy pool, per-cue cooldown/boundary, reset, invalid input and map validation.
- `Assets/Scripts/Editor/Tests/SfxServiceTests.cs`: pooled 2D sources, clip registration/clearing, no-clip safety, clamp/rejection paths and facade mute/volume behavior before service creation. Its EditMode setup invokes `Awake` explicitly because Unity does not send lifecycle callbacks to a non-play-mode component; runtime creation still goes through normal `Awake`.
- Verified on Unity 6000.3.9f1: the offline Roslyn compile check completed with zero warnings/errors, and the EditMode run finished 24/24 passed (8 catalog, 8 router, 5 service, 3 facade). No Play Mode run was used for this pure interface layer.
