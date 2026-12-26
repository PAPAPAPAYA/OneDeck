# Status: active
# Evidence: docs/Sim4_Approximation_Ledger.md; plans/plan-sim4-engine-parity-backlog-2026-12-08.md

"""ResultStatsDemoV3 dataset capture (v5) — scan, score, pick, emit.

History:
- 2026-12-05: identity-based replay of one sim4 match (seed from its own
batch_seed) with a per-side CombatStats subclass; featured the 22-round
revive war. Two sim fidelity gaps were found and post-filtered here
(atk<=0 no-op / blood-pact ledger).
- 2026-12-06: sim source FIXED (user ruling 修改代码): resolve_attack_40
no-ops the whole action when the attack attribute (self_atk terms) <= 0,
and CombatStats excludes blood-pact-converted hits from dmg/max_attack.
Consequence: any gate-affected match shifts the shared rng stream, so
every downstream match identity (decks + winner + hp) in a batch moves —
identity-based replay can no longer find the old target.
- 2026-12-06: this version scans whole batches under the FIXED sim,
captures per-side stats AND per-round HP trajectories for every match,
scores candidates, and emits the best one as result_stats_demo_match.json.
The per-side attack filters are kept as tripwires (they are no-ops under
the fixed sim) and still report meta.fidelity_dropped.
- 2026-12-14: sim engine-parity step 3 (A15 death per reveal, A16 fatigue,
  A18 self-attacks). The attack payload carries 'self'; self-attacks are
  never converted by blood pact, so the per-side blood-pact tripwire skips
  non-self hits only, same as CombatStats._on_attack. Fatigue reveals of
  SYSTEM_FATIGUE appear in the per-side ledgers like any other card.
- 2026-12-17: engine-parity step 5 (B1/B2/B4). Per-side and per-round
  ledgers now live in sim.CombatStats and its stats['rows'] record is the
  single settlement-row shaping implementation; this tool only scans,
  scores, picks and emits JSON.

Batch-level engine-parity evidence (2026-12-06, curse batch hp25):
negative-dmg records 55 -> 0; blood-pact side unique-cid dmg entries 0;
unhealthy 8 -> 2; verbs/triggers/combat/sanity selftests all green.

Scoring (for a readable demo page): decided by KILL, 4-40 rounds (the 4
floor keeps the short demo-population matches in view; sim4 rounds have a
median of 3), both sides deal at least 12 damage, no RELIC_BLOOD_PACT, at
least 3 damaging cards, >= 8 distinct reveals, >= 120 total reveals, real
enhancement activity, and lead changes / longer matches preferred.

Output: tools/outputs/result_stats_demo_match.json
"""
import json
import random
import sys
import os

HERE = os.path.dirname(os.path.abspath(__file__))
TOOLS_SCRIPTS = os.path.join(os.path.dirname(HERE), 'scripts')
sys.path.insert(0, TOOLS_SCRIPTS)

import one_deck_damage_sim as sim  # noqa: E402

SCAN_BATCHES = [
	# (seed, axis, size, hp_max) — variety of axes under the fixed sim
	('sim4|10|50|revive', 'revive', 10, 50),
	('sim4|10|50|uniform', 'uniform', 10, 50),
	('sim4|10|50|bury', 'bury', 10, 50),
	('sim4|10|50|deathrattle', 'deathrattle', 10, 50),
	('sim4|10|25|revive', 'revive', 10, 25),
	('sim4|10|50|curse', 'curse', 10, 50),
	('sim4|10|25|deathrattle', 'deathrattle', 10, 25),
]

PICK_INDEX = int(sys.argv[1]) if len(sys.argv) > 1 else 0

TRAJ = [None]  # current match trajectory: [{'A': hp, 'B': hp}, ...]


# ---- per-round HP trajectory probes (monkey-patched, sim untouched) ----
_orig_setup = sim.setup_combat_40
_orig_shuffle = sim.shuffle_round_40
_orig_run_combat = sim.run_combat_40


def _setup_probe(deck_a, deck_b, hp_max=None):
	st = _orig_setup(deck_a, deck_b, hp_max=hp_max)
	TRAJ[0] = [{'A': st.hp['A'], 'B': st.hp['B']}]
	return st


def _shuffle_probe(state, rng):
	if TRAJ[0] is not None:
		# snapshot = end state of the previous round (pre-shuffle)
		TRAJ[0].append({'A': state.hp['A'], 'B': state.hp['B']})
	return _orig_shuffle(state, rng)


def _run_combat_probe(state, rng=None, **caps):
	# caps stay the sim's own defaults (engine CombatBudgetGuard values)
	r = _orig_run_combat(state, rng=rng, **caps)
	if TRAJ[0] is not None:
		TRAJ[0].append({'A': state.hp['A'], 'B': state.hp['B']})
	return r


sim.setup_combat_40 = _setup_probe
sim.shuffle_round_40 = _shuffle_probe
sim.run_combat_40 = _run_combat_probe


def score(rec, traj, enh_total=0):
	"""Higher = better demo fit. Returns (score, reasons) or None."""
	dmg = rec['stats']['dmg']
	decks = rec['deck_a'] + rec['deck_b']
	winner = rec['winner']
	hp = rec['hp_final']
	rounds = rec['rounds']
	reveals = rec['stats']['reveals']
	burials = rec['stats']['burials']
	a_set, b_set = set(rec['deck_a']), set(rec['deck_b'])
	pos_a = sum(v for k, v in dmg.items() if k in a_set and v > 0)
	pos_b = sum(v for k, v in dmg.items() if k in b_set and v > 0)
	dealers_a = sum(1 for k, v in dmg.items() if k in a_set and v > 0)
	dealers_b = sum(1 for k, v in dmg.items() if k in b_set and v > 0)
	distinct = len(set(reveals))
	total_reveals = sum(reveals.values())
	why = []
	if winner is None:
		return None
	# A kill ends with the loser at exactly 0: HP clamps at 0 since backlog A4
	# (2026-12-15), the old "< 0" test would have rejected every match.
	if min(hp['A'], hp['B']) > 0:
		return None  # want a kill, not a timeout judgment
	if not (4 <= rounds <= 40):
		return None
	if 'RELIC_BLOOD_PACT' in decks:
		return None
	if pos_a < 12 or pos_b < 12:
		return None
	if dealers_a + dealers_b < 3:
		return None
	if distinct < 8 or total_reveals < 120:
		return None
	if not dmg or max(dmg.values()) > 500:
		return None
	# demo needs a live 强化 story: require real enhancement activity
	if enh_total < 30:
		return None
	# NOTE: no token-flood guard — under the fixed rules long wars are rare,
	# and a dominant card's line IS the story (e.g. believer floods)
	# lead changes across the trajectory (A-ahead <-> B-ahead)
	signs = []
	for point in traj:
		delta = point['A'] - point['B']
		if delta:
			signs.append(1 if delta > 0 else -1)
	changes = sum(1 for x, y in zip(signs, signs[1:]) if x != y)
	kill_round = rounds
	s = (min(rounds, 30)
		 + total_reveals / 40.0
		 + sum(burials.values()) / 25.0
		 + (dealers_a + dealers_b) * 3
		 + changes * 5
		 + (10 if kill_round >= 12 else 0)
		 + min(enh_total, 200) / 20.0)
	why.append(f'rounds={rounds} kill rev={changes} reveals={total_reveals}'
			   f' dmgA={pos_a} dmgB={pos_b} dealers={dealers_a}+{dealers_b}'
			   f' distinct={distinct} burials={sum(burials.values())}'
			   f' enh={enh_total}')
	return (s, '; '.join(why))


def main():
	cands = []
	for seed, axis, size, hp_max in SCAN_BATCHES:
		rng = random.Random(seed)
		batch_recs = []

		def sink(rec, _batch=seed):
			batch_recs.append((rec, list(TRAJ[0] or [])))

		sim.run_batch_40(200, size, hp_max,
						 axis=None if axis == 'uniform' else axis,
						 rng=rng, sink=sink)
		dropped = sum(sum(r['stats']['fidelity_dropped'].values())
					  for r, _t in batch_recs)
		print(f'[{seed}] matches={len(batch_recs)} tripwire-drops={dropped}')
		for rec, traj in batch_recs:
			enh_total = sum(row['enhG'] for row in rec['stats']['rows'])
			s = score(rec, traj, enh_total)
			if s:
				cands.append((s[0], s[1], seed, axis, rec, traj))
	print(f'candidates: {len(cands)}')
	cands.sort(key=lambda t: -t[0])
	for s, why, seed, axis, rec, traj in cands[:6]:
		print(f'  {s:7.1f} [{axis}] {why}')

	assert cands, 'no candidate match found'
	s, why, seed, axis, rec, traj = cands[PICK_INDEX]
	print(f'picked #{PICK_INDEX}: [{axis}] {seed} — {why}')
	st = rec['stats']
	out_rows = st['rows']

	# Revive source attribution (fix 6): awaken payloads carry source_owner —
	# attribute by the source card's owner directly (deck-membership guessing
	# retired; FLURRY_REVIVER-style both-deck cards now attribute exactly).
	revives_by_side = {'A': {}, 'B': {}, '(none)': {}, 'ambig': {}}
	for row in out_rows:
		n = sum(v for _rnd, v in row['rounds']['rev'])
		if n:
			bucket = row['side'] if row['side'] in ('A', 'B') else 'ambig'
			revives_by_side[bucket][row['cid']] = \
				revives_by_side[bucket].get(row['cid'], 0) + n
	enh_recv = {'A': sum(r['curseEnh'] for r in out_rows if r['side'] == 'B'),
				'B': sum(r['curseEnh'] for r in out_rows if r['side'] == 'A')}
	out = {
		'meta': {
			'source': 'tools/scripts/one_deck_damage_sim.py sim4 (fixed '
					  '2026-12-06) batch scan capture',
			'batch_seed': seed, 'axis': axis,
			'winner': rec['winner'], 'rounds': rec['rounds'],
			'hp_max': 50, 'hp_final': rec['hp_final'],
			'healthy': rec['healthy'], 'divergence': rec['divergence'],
			'total_reveals': sum(st['reveals'].values()),
			'attack_events': sum(r['attackEvents'] for r in out_rows),
			'attack_segments': sum(r['attackSegments'] for r in out_rows),
			'max_hit': st['max_attack'],
			'curse_enh_total': sum(st['curse_enh'].values()),
			'enh_recv_by_side': enh_recv,
			'deck_a': rec['deck_a'], 'deck_b': rec['deck_b'],
			'revives_by_side': revives_by_side,
			'fidelity_dropped': st['fidelity_dropped'],
		},
		'hpTraj': traj,
		'rows': out_rows,
	}
	path = os.path.join(HERE, 'result_stats_demo_match.json')
	with open(path, 'w', encoding='utf-8') as f:
		json.dump(out, f, ensure_ascii=False, indent=1)
	print(f'written: {path}')
	print('traj points:', len(traj), 'hp_final:', rec['hp_final'])
	for r in out_rows:
		print(r)


if __name__ == '__main__':
	main()
