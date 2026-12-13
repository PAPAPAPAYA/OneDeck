p = "plans/plan-outer-loop-uiux-2026-12-04.md"
data = open(p, "rb").read().decode("utf-8").replace("\r\n", "\n")

def rep(old, new, tag):
	global data
	assert old in data, "anchor not found: " + tag
	data = data.replace(old, new)

# P1 header revision note
rep("""> one pick per crossed XP threshold - no per-run cap, no carry. Changed in place: S1, S5, 3, 4, 5, 6.
> Economy design of record:""",
"""> one pick per crossed XP threshold - no per-run cap, no carry. Changed in place: S1, S5, 3, 4, 5, 6.
> Revision 2026-12-08 (sync to the economy doc's rhythm pass, commit 510ee12d; PackOfferDemo synced the
> same day): the run shape is a FIXED battle count (4/7/10 battles, win targets 2/4/6 - no hearts, no
> early stop; escalation -10 points/battle after the target, floor 20%), XP is GRADED by performance
> (overflow x2 / on-target x1 / below x0.5), the curve settles at slope 0.5, and the XP upgrade is TWO
> milestone purchases (G10/G16, +50% each, each costs one pick); endless is superseded by 6.3. Changed
> in place: 1, S1, S2, S5, 5 and 6.
> Economy design of record:""", "p1")

# P2 section 1 flow table trigger
rep("""| 战斗 -> 结算/卡包解锁 | run end (`wins >= winCon` or `hearts <= 0`) | push up 1 more page (NEW) |""",
"""| 战斗 -> 结算/卡包解锁 | run end (the FIXED battle count played out, economy doc 6.3: 4/7/10 battles) | push up 1 more page (NEW) |""", "p2")

# P3 S1 picks bullet numbers
rep("""- Picks (2026-12-05 second pass; cap removed 2026-12-06): the run-end grants one pick per XP threshold
  the run crossed, in full - no cap, no carry (economy doc 6.2). Early run-ends carry several picks
  (first run ~3.3, then 2.6 / 1.9 / 1.5 with the proposed parameters), 12-36% carry none. Each pick
  gets a fresh row of 3 offers. The page walks the picks in order (offer row -> reveal -> [确认] -> next
  pick's offer row); when the last pick is confirmed the page exits.""",
"""- Picks (2026-12-05 second pass; cap removed 2026-12-06; params SETTLED 12-08): the run-end grants one
  pick per XP threshold the run crossed, in full - no cap, no carry (economy doc 6.2). At the settled
  parameters (slope 0.5, graded XP) the first run carries ~2 picks and 19% of run-ends carry none.
  Each pick gets a fresh row of 3 offers. The page walks the picks in order (offer row -> reveal ->
  [确认] -> next pick's offer row); when the last pick is confirmed the page exits.""", "p3")

# P4 S1 XP bar bullet + grade line
rep("""- XP bar (proposed): a bar on the settle page showing the run's XP gain and "X XP to the next pack".
  Together with the run stats and a single [确认] exit it is the whole content of a no-pack run-end -
  no empty offer row.""",
"""- XP bar (proposed): a bar on the settle page showing the run's XP gain and "X XP to the next pack".
  The header carries the 6.3 settle-page GRADE line (below / on / overflow target) instead of a
  WIN/LOSE banner - under the fixed battle count there are no lost runs, only win counts. Together
  with the run stats and a single [确认] exit it is the whole content of a no-pack run-end - no
  empty offer row.""", "p4")

# P5 S1 endless bullet superseded
rep("""- Endless mode (declared direction, economy doc 6.3; phasing open): at 6 wins the settle page would
  also offer [继续] - the run resumes instead of exiting (no `ResetRun`), and every later
  single-combat popup offers [继续] / [结束并开包]. Not designed here; it changes the Exit rule above.""",
"""- Endless mode (SUPERSEDED 12-08, economy doc 6.3): the escalation is pulled into every run (-10
  points/battle once the target win lands, floor 20%) under the fixed battle count - there is no
  [继续] offer and no stop decision; the Exit rule above is unchanged.""", "p5")

# P6 S2 contents
rep("""- Contents: WIN/LOSE + Rounds + Wins/Hearts (existing text), the per-card stats panel
  (`ResultStatsPanel` unchanged), and an explicit [继续] button - advancing requires the button
  (ESC opens settings instead; no any-click advance). Non-terminal only: the terminal outcome
  never shows this popup (the run-end path goes to S1 instead).""",
"""- Contents: WIN/LOSE + Rounds + battle wins so far vs the run's win target (12-08: the fixed battle
  count removed hearts), the per-card stats panel (`ResultStatsPanel` unchanged), and an explicit
  [继续] button - advancing requires the button (ESC opens settings instead; no any-click advance).
  Non-terminal only: every battle settles here except the run's LAST one (that path goes to S1).""", "p6")

# P7 S5 XP bullet
rep("""  - XP (economy doc §6.2; parameters proposed): run XP = wins x 1 + losses x `loss_xp` (endless wins
    x `endless_mult`), added to the account total at CloseRun. Pick n is granted when the total
    crosses the accumulated `need(n) = 1 + floor(slope x (n-1))`; a run-end grants one pick per
    threshold crossed, in full - no per-run cap, no carry state (removed 2026-12-06). Abandoned runs
    grant nothing. Persisted in `player_xp` (economy doc §12).""",
"""  - XP (economy doc §6.2 SETTLED 12-08): run XP = (wins x 1 x xp_mult + losses x `loss_xp` 0.25) x
    performance grade - overflow wins >= target+2 x2 / on-target x1 / below-target x0.5 - added to
    the account total at CloseRun. Pick n is granted when the total crosses the accumulated
    `need(n) = 1 + floor(0.5 x (n-1))` (thresholds 1, 2, 4, 6, 9, 12, 16, 20, 25, ...; 256 XP across
    the 31 grant slots = 29 packs + 2 purchases); a run-end grants one pick per threshold crossed,
    in full - no per-run cap, no carry state (removed 2026-12-06). Abandoned runs grant nothing.
    Persisted in `player_xp` (economy doc §12). Run shape = the fixed battle ladder 4/7/10 battles /
    targets 2/4/6 riding the G4/G8 milestones (6.3); escalation -10 points/battle past the target
    (floor 20%), no XP multiplier past it.""", "p7")

# P8 S5 pack size settled
rep("""  - Pack size: 2 cards for picks 1-5, 3 afterwards (proposed - keyed to the pick index, not to games).""",
"""  - Pack size: 2 cards for picks 1-5, 3 afterwards (keyed to the pick index, not to games).""", "p8")

# P9 S5 global upgrades bullet
rep("""  - Global upgrades: `player_meta` tiers for the directed-probability upgrade (+0.125 each; two
    purchases reach the 1.0 cap) and for the XP-gain upgrade - additive inputs read by the row / XP
    functions above. The meta upgrade raises p only, never q (economy doc 4.7).""",
"""  - Global upgrades: `player_meta` tiers for the directed-probability upgrade (+0.125 each; two
    purchases reach the 1.0 cap) and the XP-gain upgrade - SETTLED 12-08 as TWO purchases (offered
    at the run-10 and run-16 settles, each +50% win XP -> x2 total, each costs one pick, i.e.
    consumes that grant) - additive inputs read by the row / XP functions above. The meta upgrade
    raises p only, never q (economy doc 4.7).""", "p9")

# P10 section 5 test plan
rep("""  Rares, never offered after the last Rare); pack size by pick index (2 for picks 1-5, then 3); XP
  pure functions (run XP from wins/losses, thresholds, picks per run-end = every crossed threshold,
  no cap, no carry, abandoned run = 0); no Common in any pack; bypass auto-claim idempotency (each
  granted pick consumed once per run, no double claim).""",
"""  Rares, never offered after the last Rare); pack size by pick index (2 for picks 1-5, then 3); run
  shape (fixed battle ladder 4/7/10 / targets 2/4/6 riding G4/G8; escalation -10/battle floor 20%);
  graded XP boundaries (overflow >= target+2 x2 / on-target x1 / below x0.5; the upgrade multiplies
  win XP only); XP pure functions (thresholds at slope 0.5, picks per run-end = every crossed
  threshold, no cap, no carry, abandoned run = 0); XP-upgrade milestone spawn (exactly once at the
  run-10 and run-16 settles, consumes the pick, x1.5 each); no Common in any pack; bypass auto-claim
  idempotency (each granted pick consumed once per run, no double claim).""", "p10")

# P11 open item 6
rep("""6. (2026-12-05, second pass) XP parameters are proposals (economy doc 16.9): loss XP, slope, pack size
   by pick index, one row per pick, endless wins x1.5 - confirm before the demo rebuild. The per-run
   pick cap and its carry were REMOVED (2026-12-06) and are no longer parameters.""",
"""6. SETTLED 2026-12-08 (economy doc 16.9): loss XP 0.25, slope 0.5, graded performance XP, pack size
   by pick index, one row per pick, XP upgrade = two purchases costing a pick. The per-run pick cap
   stays REMOVED. Re-tune on the demo simulator first if anything changes.""", "p11")

# P12 open item 7
rep("""7. (2026-12-05) No-pack run-end design (12-36% of runs): XP bar + single confirm - tune in the demo.""",
"""7. (2026-12-05; re-checked 12-08: 19% of run-ends at the settled curve) No-pack run-end design: XP
   bar + single confirm - tuned in the demo.""", "p12")

# P13 open item 8
rep("""8. (2026-12-05) Meta card cadence (how often an offer slot is a meta card) and its two v1 effects
   (global directed upgrade, XP gain) - undecided.""",
"""8. (2026-12-05; narrowed 12-08) The XP-gain meta card is SETTLED as the two milestone purchases (S5);
   still undecided: the offer cadence for the remaining meta cards (global directed upgrade, row
   refresh, HP+, ...) - the demo exposes it as metaChance.""", "p13")

# P14 open item 10
rep("""10. (2026-12-05) Endless mode ([继续] after 6 wins) changes the settle page's exit rule and the
    single-combat popup; phasing and engine impact are open (economy doc 6.3, 16.11).""",
"""10. Endless mode SUPERSEDED 2026-12-08 (economy doc 6.3, 16.11): the escalation lives inside every
    run; no [继续] offer and no stop decision - the settle exit rule and the popup are unchanged.""", "p14")

open(p, "wb").write(data.replace("\n", "\r\n").encode("utf-8"))
print("plan synced, bytes:", len(data))
