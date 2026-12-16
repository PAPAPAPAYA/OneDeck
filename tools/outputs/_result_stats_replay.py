"""ResultStatsDemoV3 dataset capture (v4) — scan, score, pick, emit.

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

INSTANCES = []
TRAJ = [None]  # current match trajectory: [{'A': hp, 'B': hp}, ...]


class PerSideStats(sim.CombatStats):
	"""Base counters kept identical; extra owner-keyed observers added.
	The attack filters below are tripwires: the fixed sim already no-ops
	these events, so the dropped counters should stay 0."""

	def __init__(self, state):
		super().__init__(state)
		INSTANCES.append(self)
		self._st = state
		self.reveals_by = {}
		self.dmg_by = {}        # (cid, creator_owner, victim_owner) -> total
		self.attacks_by = {}    # (cid, creator_owner) -> [events, segments]
		self.awakens_by = {}    # (cid, owner) victim-side
		self.revive_sources = {}  # source_cid -> count
		self.burials_by = {}    # (cid, owner) victim-side
		self.generated_by = {}  # (cid, owner)
		self.enh_by = {}        # (source_cid, source_owner) -> amount
		self.r_enh = {}         # enhance amounts by (source_cid, source_owner, round)
		self.enh_giv_by = {}    # (source_cid, source_owner, round) -> amount (ALL targets)
		self.enh_rec_by = {}    # (target_cid, target_owner, round) -> amount (ALL targets)
		self.gen_src_by = {}    # generation by (creator_cid, creator_owner, round)
		self.max_hit = 0
		self.dropped_nogate = 0
		self.dropped_bloodpact = 0
		# per-round distributions (v5): metric -> (cid, side, round) -> amount
		self.r_dmg = {}
		self.r_dmg_self = {}    # self-target attacks (e.g. JU_ON hits own side)
		self.r_trig = {}
		self.r_buried = {}
		self.r_rev = {}         # revive triggers by (source_cid, source_owner, round)
		self.r_gen = {}         # generated cards by (cid, owner, round)
		self.bury_src_by = {}   # (src_cid, src_owner, victim_owner, round) -> n
		bus = state.bus

		def bump(d, key, amount=1):
			d[key] = d.get(key, 0) + amount

		bus.subscribe('enhanced', self._on_enh_all)

		bus.subscribe('revealed', lambda p: (
			bump(self.reveals_by, (p['card'].cid, p['card'].owner)),
			bump(self.r_trig, (p['card'].cid, p['card'].owner,
							   state.round_num))))
		bus.subscribe('attack', self._on_attack_by)
		bus.subscribe('awaken', lambda p: bump(
			self.awakens_by, (p['card'].cid, p['card'].owner)))
		bus.subscribe('awaken', lambda p: self.revive_sources.__setitem__(
			p.get('source_cid') or '(none)',
			self.revive_sources.get(p.get('source_cid') or '(none)', 0) + 1))
		bus.subscribe('awaken', lambda p: bump(
			self.r_rev, (p.get('source_cid') or '(none)',
						 p.get('source_owner') or p['card'].owner,
						 state.round_num)))
		bus.subscribe('any_buried', lambda p: (
			bump(self.burials_by, (p['card'].cid, p['card'].owner)),
			bump(self.r_buried, (p['card'].cid, p['card'].owner,
								 state.round_num)),
			(bump(self.bury_src_by,
				  (p['source'].cid, p['source'].owner,
				   p['card'].owner, state.round_num))
			 if p.get('source') else None)))
		bus.subscribe('card_generated', lambda p: (
			bump(self.generated_by, (p['card'].cid, p['card'].owner)),
			bump(self.r_gen, (p['card'].cid, p['card'].owner,
							  state.round_num))))
		bus.subscribe('enhanced', self._on_enh_by)
		bus.subscribe('enhanced', self._on_enh_all)
		bus.subscribe('card_generated', lambda p: bump(
			self.gen_src_by, (p.get('creator').cid, p.get('creator').owner,
							  state.round_num)) if p.get('creator') else None)

	def _on_attack_by(self, p):
		a = p['attacker']
		# Tripwire 1 (fixed in sim 2026-12-06): the resolve gate must stop
		# any attack whose per-hit total is <= 0. Note raw `a.atk` can be
		# negative while the attack is legitimate (RELIC_GRAVE_CURSE
		# set-override replaces the attribute), so judge by the total.
		if p['total'] <= 0:
			self.dropped_nogate += 1
			return
		# Tripwire 2 (fixed in sim 2026-12-06): blood-pact hits must not be
		# counted into the damage ledger anymore. Self-attacks are never
		# converted (sim A18, 2026-12-14), so they keep their ledger entry.
		if not p.get('self') and self._st.passive_flags.get(
				'blood_pact', {}).get(a.owner, 0):
			self.dropped_bloodpact += 1
			return
		key = (a.cid, a.owner, p['target_owner'])
		# Backlog A4 (2026-12-15): the damage ledger is the HP the victim
		# actually lost — overkill past 0 HP is not damage, exactly like the
		# settlement page rows (CombatPerCardStatsTracker.RecordDamage gets
		# HPAlterEffect's actualHpLoss). Older sims without the field keep
		# the nominal amount.
		actual = p.get('actual', p['total'])
		self.dmg_by[key] = self.dmg_by.get(key, 0) + actual
		k3 = (a.cid, a.owner, self._st.round_num)
		if p['target_owner'] != a.owner:
			self.r_dmg[k3] = self.r_dmg.get(k3, 0) + actual
		else:
			self.r_dmg_self[k3] = self.r_dmg_self.get(k3, 0) + actual
		k2 = (a.cid, a.owner)
		ev, seg = self.attacks_by.get(k2, (0, 0))
		self.attacks_by[k2] = (ev + 1, seg + p['segments'])
		if p['total'] > self.max_hit:
			self.max_hit = p['total']

	def _on_enh_by(self, p):
		# curse-target-only ledger (kept for the curse_enh export parity)
		if p['card'].cid == sim.CURSE_TOKEN_CID and p.get('source'):
			key = (p['source'].cid, p['source'].owner)
			self.enh_by[key] = self.enh_by.get(key, 0) + p['amount']
			k2 = (p['source'].cid, p['source'].owner, self._st.round_num)
			self.r_enh[k2] = self.r_enh.get(k2, 0) + p['amount']

	def _on_enh_all(self, p):
		# Engine AtkGive/AtkRecv parity (2026-12-07): EVERY enhancement is an
		# attack-attribute grant — given side (source) and received side
		# (target card) both recorded, curse targets included.
		s = p.get('source')
		t = p['card']
		rnd = self._st.round_num
		if s:
			k = (s.cid, s.owner, rnd)
			self.enh_giv_by[k] = self.enh_giv_by.get(k, 0) + p['amount']
		k2 = (t.cid, t.owner, rnd)
		self.enh_rec_by[k2] = self.enh_rec_by.get(k2, 0) + p['amount']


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
	sim.CombatStats = PerSideStats
	cands = []
	for seed, axis, size, hp_max in SCAN_BATCHES:
		INSTANCES.clear()
		rng = random.Random(seed)
		batch_recs = []

		def sink(rec, _batch=seed):
			inst = INSTANCES.pop(0)
			batch_recs.append((rec, inst, list(TRAJ[0] or [])))

		sim.run_batch_40(200, size, hp_max,
						 axis=None if axis == 'uniform' else axis,
						 rng=rng, sink=sink)
		dropped = sum(i.dropped_nogate + i.dropped_bloodpact
					  for _, i, _t in batch_recs)
		print(f'[{seed}] matches={len(batch_recs)} tripwire-drops={dropped}')
		for rec, inst, traj in batch_recs:
			enh_total = sum(inst.enh_giv_by.values())
			s = score(rec, traj, enh_total)
			if s:
				cands.append((s[0], s[1], seed, axis, rec, inst, traj))
	print(f'candidates: {len(cands)}')
	cands.sort(key=lambda t: -t[0])
	for s, why, seed, axis, rec, inst, traj in cands[:6]:
		print(f'  {s:7.1f} [{axis}] {why}')

	assert cands, 'no candidate match found'
	s, why, seed, axis, rec, inst, traj = cands[PICK_INDEX]
	print(f'picked #{PICK_INDEX}: [{axis}] {seed} — {why}')
	st = {k: dict(getattr(inst, k)) for k in (
		'reveals_by', 'dmg_by', 'attacks_by', 'awakens_by',
		'revive_sources', 'burials_by', 'generated_by', 'enh_by',
		'r_dmg', 'r_dmg_self', 'r_trig', 'r_buried', 'r_rev', 'r_gen', 'r_enh',
		'enh_giv_by', 'enh_rec_by', 'gen_src_by', 'bury_src_by',
		'reveals', 'dmg', 'awakens', 'burials', 'generated', 'bury_by')}

	# Revive source attribution (fix 6): awaken payloads carry source_owner —
	# attribute by the source card's owner directly (deck-membership guessing
	# retired; FLURRY_REVIVER-style both-deck cards now attribute exactly).
	revives_by_side = {'A': {}, 'B': {}, '(none)': {}, 'ambig': {}}
	for (src, sown, _rnd), n in st['r_rev'].items():
		bucket = sown if sown in ('A', 'B') else 'ambig'
		revives_by_side[bucket][src] = revives_by_side[bucket].get(src, 0) + n

	# Row assembly: (cid, side); deck copies merged with generated tokens.
	rows = {}
	for side, deck in (('A', rec['deck_a']), ('B', rec['deck_b'])):
		for cid in deck:
			key = (cid, side)
			rows.setdefault(key, {'copies': 0, 'fromDeck': True,
								  'generated': 0})
			rows[key]['copies'] += 1
	for (cid, owner), n in st['generated_by'].items():
		key = (cid, owner)
		rows.setdefault(key, {'copies': 0, 'fromDeck': False,
							  'generated': 0})
		rows[key]['generated'] += n

	out_rows = []
	for (cid, side), info in sorted(rows.items()):
		enemy = 'B' if side == 'A' else 'A'
		ev, seg = st['attacks_by'].get((cid, side), (0, 0))

		def rounds_of(d):
			"""Per-round [[round, amount], ...] sorted by round for (cid, side)."""
			pairs = [(k[2], v) for k, v in d.items()
					 if k[0] == cid and k[1] == side and v > 0]
			return sorted(pairs)

		# Revive rounds: r_rev keys = (source_cid, source_owner, round) —
		# attribute by the source card's owner directly (fix 6 retired the
		# deck-membership guessing; both-deck cards attribute exactly).
		rev_rounds = sorted((k[2], v) for k, v in st['r_rev'].items()
							if k[0] == cid and k[1] == side and v > 0)
		# Burial perpetrator (sim fidelity fix 3): bury_src_by is keyed
		# (source_cid, source_owner, victim_owner, round).
		bury_pairs = [(k[2], k[3], v) for k, v in st['bury_src_by'].items()
					  if k[0] == cid and k[1] == side]
		bury_by = sum(v for _vo, _r, v in bury_pairs)
		bury_f = sum(v for vo, _r, v in bury_pairs if vo == side)
		bury_e = sum(v for vo, _r, v in bury_pairs if vo != side)
		bury_rounds = {}
		for _vo, rnd, v in bury_pairs:
			bury_rounds[rnd] = bury_rounds.get(rnd, 0) + v
		# Enhance give/receive (sim fix 4 companion, engine AtkGive/AtkRecv
		# parity): ALL enhanced events, keyed (cid, owner, round). curseEnh
		# (curse-target-only) stays as the separate curse ledger.
		giv_pairs = sorted((k[2], v) for k, v in st['enh_giv_by'].items()
						   if k[0] == cid and k[1] == side and v > 0)
		rec_pairs = sorted((k[2], v) for k, v in st['enh_rec_by'].items()
						   if k[0] == cid and k[1] == side and v > 0)
		out_rows.append({
			'cid': cid, 'side': side,
			'copies': info['copies'], 'generated': info['generated'],
			'dmgOpp': st['dmg_by'].get((cid, side, enemy), 0),
			'dmgSelf': st['dmg_by'].get((cid, side, side), 0),
			'trig': st['reveals_by'].get((cid, side), 0),
			'buried': st['burials_by'].get((cid, side), 0),
			'revived': st['awakens_by'].get((cid, side), 0),
			'curseEnh': st['enh_by'].get((cid, side), 0),
			'attackEvents': ev, 'attackSegments': seg,
			'buryBy': bury_by, 'buryF': bury_f, 'buryE': bury_e,
			'revSrc': revives_by_side[side].get(cid, 0),
			'genBy': sum(v for k, v in st['gen_src_by'].items()
						 if k[0] == cid and k[1] == side),
			'enhG': sum(v for _r, v in giv_pairs),
			'enhRec': sum(v for _r, v in rec_pairs),
			'rounds': {
				'dmg': rounds_of(st['r_dmg']),
				'dmgSelf': rounds_of(st['r_dmg_self']),
				'trig': rounds_of(st['r_trig']),
				'buried': rounds_of(st['r_buried']),
				'rev': rev_rounds,
				'bury': sorted(bury_rounds.items()),
				'gen': sorted((k[2], v) for k, v in st['r_gen'].items()
							  if k[0] == cid and k[1] == side and v > 0),
				'enhG': giv_pairs,
				'enhRec': rec_pairs,
				'genBy': sorted((k[2], v) for k, v in st['gen_src_by'].items()
								if k[0] == cid and k[1] == side and v > 0),
			},
		})

	enh_recv = {'A': sum(v for (c, o), v in st['enh_by'].items() if o == 'B'),
				'B': sum(v for (c, o), v in st['enh_by'].items() if o == 'A')}
	out = {
		'meta': {
			'source': 'tools/scripts/one_deck_damage_sim.py sim4 (fixed '
					  '2026-12-06) batch scan capture',
			'batch_seed': seed, 'axis': axis,
			'winner': rec['winner'], 'rounds': rec['rounds'],
			'hp_max': 50, 'hp_final': rec['hp_final'],
			'healthy': rec['healthy'], 'divergence': rec['divergence'],
			'total_reveals': sum(st['reveals_by'].values()),
			'attack_events': sum(v[0] for v in st['attacks_by'].values()),
			'attack_segments': sum(v[1] for v in st['attacks_by'].values()),
			'max_hit': inst.max_hit,
			'curse_enh_total': sum(st['enh_by'].values()),
			'enh_recv_by_side': enh_recv,
			'deck_a': rec['deck_a'], 'deck_b': rec['deck_b'],
			'revives_by_side': revives_by_side,
			'fidelity_dropped': {
				'atk_le_0_noop': inst.dropped_nogate,
				'blood_pact_converted': inst.dropped_bloodpact,
			},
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
