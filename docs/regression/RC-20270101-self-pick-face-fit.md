# RC-20270101-self-pick-face-fit — Shop self-pick button label overflowed its white back plate

> Status: active
> Title: Shop self-pick button label overflowed its white back plate
> Plan: plan-outer-loop-self-pick-playground-2026-12-31.md
> Category: visual
> EditMode: pass
> Play: pass
> PlayTier: T1
> VerifyMode: manual
> Fixed: 2027-01-01
> Legacy: none
> LastVerified: 2027-01-01

## Scenario

At G5 (session-0 deck pick pending) the shop deck-track slot-0 self-pick button rendered its
four-glyph label wider than the white back plate: the plate stayed at the authored 1.5x0.8 local
size (~0.96 world units wide) because the intended sizing call was a play-mode no-op at
`authoredFaceSize == 1`. Fixed behavior: the label is permanently "自选被动" (no hover swap, empty
hoverText), and the white plate plus its grounded shadow widen once at build time to cover the
settled label with even side padding, while the root BoxCollider2D becomes a fixed symmetric box
covering plate + shadow ground offset + hover/press envelope. Deck and Upgrade tracks share the
same builder, so both fix together.

## Systems

- Assets/Scripts/UXPrototype/ShopUXManager.SelfPick.cs
- Assets/Scripts/Editor/PlayTools/OuterLoopSelfPickProbe.cs
- Assets/Scripts/Editor/Tests/ShopSelfPickFaceSizingTests.cs
- Assets/Prefabs/ShopHud/PriceButton.prefab (read-only sizing reference)

## Verify

**Step:** Enter the shop at G5 with the deck self-pick pending; look at the deck-track slot-0
self-pick button, hover it, press it, then click it.<br>**Check:** Label always reads "自选被动"
in rest/hover/press; white plate fully covers the four glyphs with even side padding; plate stays
inside the deck panel's left inner edge (0.4 world-unit margin) and clear of the slot-1 card and
its price button; shadow keeps its authored bottom-right ground offset; clicking still opens the
self-pick compendium.

## Probe

- Trigger: shop.enter
- Window: 1.0
- Assert: log_free

## Play Evidence

<!-- regression-baseline: play=pending last= -->
- 2027-01-01 | session=eye-20270101-selfpick-face | kind=manual | tier=T1 | result=pass | User Play eye-check 2027-01-01 at G5 self-pick pending: deck and upgrade track buttons show fixed label, plate covers glyphs with even padding, no panel or slot-1 overlap
