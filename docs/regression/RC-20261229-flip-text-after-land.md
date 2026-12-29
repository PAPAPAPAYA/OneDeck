# RC-20261229-flip-text-after-land — Animated reveal shows face text only after flip completes, never mid-squash

> Status: active
> Title: Animated reveal shows face text only after flip completes, never mid-squash
> Plan: none
> Category: visual
> EditMode: pass
> Play: pass
> PlayTier: T1
> VerifyMode: manual
> Fixed: 2026-12-29
> Legacy: none
> LastVerified: 2026-12-29
> Tests: CardPhysFlipTextTimingTests

## Scenario

Physical card face-up flips (`CardPhysObjScript.SetFaceUp(true, animated: true)` — combat reveal / pop-up and shop card flip) set `isFaceUp = true` at tween start, while the `CardBack` -> `cardFace` swap happens at the scaleX=0 midpoint. Previously `Update()` writers (especially `RefreshAttackDisplay()` and a first-frame cache-miss `UpdateCardDescription()`) immediately re-activated TMP prints on top of the still-visible squashing card back in half 1; then the midpoint `ApplyFaceVisibility()` activated all TMP prints together with `cardFace` so text squashed/stretched from zero width in half 2. Fixed behavior: all face TMP prints stay hidden for the entire flip tween; only back/card-face art swaps at the midpoint; text appears in one clean step at `scaleX=1` before `onComplete`, already refreshed to final text and row visibility (never-cover, instant flips, and cover flips unchanged).

## Systems

CardPhysObjScript.cs (`SetFaceUp`, `ApplyFaceVisibility`, `CompleteDeferredFlipText`, `KillFlipTween`, `RefreshAttackDisplay`, `Update`, `BuildFlipRoot`, `_deferFlipTextUntilComplete` / `isFlipTextDeferred`, `_faceTextElements`); docs/FaceDownFlipSystem.md; CardPhysFlipTextTimingTests.cs.

## Verify

**Step:** In Combat, click to reveal cards (both creature/attack cards and non-attack effect cards, plus `<dmg>`-bearing cards whose text changes when Power applies); in Shop, reroll so shop cards flip face-up.<br>**Check:** During half 1 (back squashing to 0) and half 2 (face opening 0->1), NO name/desc/attack/rarity text is visible on the back or squashing/stretching on the face; card art + back swap at the midpoint as before; when the card lands flat face-up, all its text is immediately present, fully aligned, with correct strings (no unformatted prefab sample text); attack number never appears on non-attack cards; price button still waits for `!isFlipPlaying`; instant flips and shuffle force-covers behave as before.

## Probe

- Trigger: combat.reveal
- Window: 1.5
- Assert: log_free

## Related

- Predecessor pattern: `RC-20260930-row125` (price button popped over back during first half; fixed via `isFlipPlaying` guard).
- Non-attack sample guard: `RC-20261213-row178` / `AttackFloorClampAndSplitPrintTests.RefreshAttackDisplay_FlipUp_DoesNotResurrectBakedSample`.

## Play Evidence

<!-- regression-baseline: play=pending last= -->
- 2026-12-29 | session=eye-20261229-flip-text | kind=manual | tier=T1 | result=pass | User Play eye-check passed (user confirmed "没有问题" for text timing after Plan A follow-up; initial eye-check also accepted text deferral timing while flagging stale art/color, which Plan A then fixed and user approved overall).
