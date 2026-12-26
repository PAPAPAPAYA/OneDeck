# Attack Floor Clamp + Card-Face x±y Attack Print (2026-12-06)

> Status: implemented
> Evidence: 99aeaa54 (attack floor clamp and XY print)
> Note: Full-suite EditMode regression count not recorded in plan.

原状态: implemented, full-suite regression pending. Rulings by user in session (see chat):
negative attack is ILLEGAL; Option A debt semantics; x±y face format; JU_ON shows `0+3`;
monochrome; halfwidth parens for xN.

## Rulings (all user-approved)

| # | Decision | Choice |
|---|----------|--------|
| 1 | Attack floor | GetAttack read-port single-exit clamp; negative = illegal state |
| 2 | Debt semantics | Option A: write ports untouched, ledgers keep raw values, later buffs repay debt |
| 3 | x±y split | x = printedAttack, y = ALL post-base non-resolver deltas (growth + this-round mod + grave aura) |
| 4 | Negative y | `3-3` (clamped effective value, raw ledger never on the face) |
| 5 | xN | `(3+1)×2` halfwidth parens; masked cards keep plain `5×2` |
| 6 | Grave aura | counts into y (buried card face jumps 3 → 3+1) |
| 7 | Color | monochrome (no rich text on ±y) |
| 8 | Masked cards | plain total (IgnoresAttackBuffs); normalized base=total y=0 for cache keys |
| 9 | JU_ON | `0+3` accepted (printedAttack 0 + alwaysShowAttack; whole attack is growth) |

## Engine changes

### CardScript.GetAttack() — read-port floor (Option A)
All four branches (snapshot hold / curse override / plain sum / dynamic resolver with
cycle-cut fallback) compute into one local; single exit `return value < 0 ? 0 : value`.
The curse-override `-1` inactive sentinel stays AHEAD of the floor (flooring it would turn
"inactive" into "attack 0" and short-circuit the plain sum). Write ports (`ModifyAttack` /
`ModifyAttackThisRound`) untouched.

Why not a write-port budget clamp: a tick that is legal while a grave aura is armed exposes
a negative raw total once the aura expires at round reset — only the read port can
guarantee the invariant. The three negative producers: curse weaken (per-tick `>0` guard,
but aura-inclusive drain written into permanent growth), TransferAttacks (drains effective
incl. aura into permanent growth — permanent kill intended, negative form was the accident),
WEAKENING_FIELD (this-round, no guard, negative within the round).

### CardScript.GetAttackForDisplay() — frozen read also floored (review P1)
`_displayAttack` can hold a negative back-derived playback baseline (RecorderAnimationPlayer:
`GetAttack() - pendingDeltas`). Floor at the READ; the stored value stays raw so per-request
delta stepping keeps exact arithmetic.

### CardScript.TryGetAttackSplitForDisplay(int displayAttack, out x, out y)
Takes the total in (caller reads GetAttackForDisplay once — avoids double aura scans per
frame). Returns false for masked cards with normalized out (base=total, modifier=0) so
cache keys stay distinct from an equal unmasked total.

### CardPhysObjScript — FormatAttackPrint + field-compare cache
- `FormatAttackPrint(baseAttack, modifier, times, split)` — pure static, all string shapes
	testable without TMP.
- Cache: `_attackPrintApplied/_attackPrintHidden/_attackPrintBase/_attackPrintModifier/
	_attackPrintTimes` field compare. Replaces the packed int key `(attack*397)^times` —
	a packed key collides on real values ((1,0,1) vs (0,31,1) under x*31+y style packing)
	and would silently swallow a change.

## Face format table (clamped world: total >= 0 always)

| State | Print |
|---|---|
| y = 0 | `3` |
| y > 0 | `3+1` |
| y < 0 | `3-3` |
| printedAttack 0, all-buff (JU_ON) | `0+3` |
| times > 1, split | `(3+1)×2` |
| masked, times > 1 | `5×2` |

## Tests (AttackFloorClampAndSplitPrintTests, 12 cases)

Four branch floors (plain/resolver/snapshot-0/curse-override-0 + sentinel release), debt
repay walk, this-round floor + round reset, P1 negative back-derived baseline, split helper
plain + masked normalization, all FormatAttackPrint shapes, face text + cache-gate repaint
on equal total different split, hidden print.

## Known behavior changes (accepted)

- `FindCardWithExtremeAttack`: negative cards join the 0-tier tie shuffle — the only
	observable selection change; RNG stream shifts ONLY in matches reaching those states
	(old Seed_*.txt / DeterminismDigest_*.txt not comparable there). Same caveat applies to
	CardSelectorSolver ApplySort pickers and ALL_FOR_ONE-style sums of other cards' attacks.
- sim4 parity: **DONE same day (user ask)** — `one_deck_damage_sim.py` `atk` property now
	returns `max(0, printed_atk + enhance_total + atk_mod_round)` (single sum site; the sim
	does not model the grave aura term). One selftest assertion updated from the old illegal
	semantics (`atk == -1` after weaken → `atk == 0 and atk_mod_round == -1`); the other four
	selftests pass unchanged (`--selftest-40` still fails at its pre-existing pool-drift
	StopIteration, unrelated). Floor is a pure read — no RNG stream impact.

## Open follow-ups

- **Width probe result (2026-12-06, edit-mode preferred-width probe on
	PhysicalCardParent.prefab, fontSize 20.3, attack box 5 local units)**: the singleton
	split shapes fit about as well as the CURRENT format — `3+1` clears the name box by a
	hair (0.004 world), same order as today's `3×2` (0.012). The collision is specific to
	xN + split: `(3+1)×2` (7.11 local > 5 box) intrudes ~0.6 world units into the name box.
	**RESOLVED same day, user option A**: FormatAttackPrint wraps only that shape in
	`<size=70%>` rich text — measured fit at 70% (80% still overflows the box);
	single-segment and masked shapes keep full size. Residual ~0.2-0.26 world can still
	reach the name-box tail on fully-squashed very long names (same nature as the
	pre-existing `3×2` boundary case). RegressionChecklist row 171.
- sim4 floor (deferred, exact one-liner in the section above).
- Play verification (all prior attack-display work is also Play-pending).
