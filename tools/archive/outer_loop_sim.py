# Status: archived
# Note: Models the retired 2026-11-28 pack g x p_gold economy for historical reproducibility; current outer-loop pack economics are documented in docs/OuterLoop_Design_Of_Record.md.

"""
Outer-loop meta progression simulator (design doc: docs/archive/OuterLoop_MetaProgression_Design_2026-11-28.md).

Models the out-of-run pack economy over a card pool derived from the Notion 4.0 DB
(pool spec snapshot: tools/outputs/outer_loop_pool_spec.json):
	- no-repeat draws (owned cards never reappear -> deterministic graduation),
	- pack = 1 directed slot (lane pool, tier-gated rare chance) + (size-1) global mixed slots,
	- hybrid grammar: K random tag packs in the offer row + one standing directed pack,
	- milestone ladder (games-driven), double-pick from game N.

Usage:
	python tools/archive/outer_loop_sim.py [--trials 300] [--g 0.3333] [--p-gold 0.75]
		[--ladder '{"2":"tag","6":"size3","20":"pick2"}'] [--policies chase,focus,smart]
		[--spec tools/outputs/outer_loop_pool_spec.json] [--seed 90000]

Policies: chase = gold packs first; focus = standing directed pack only; smart = focus∩gold > focus > gold > row.
"""
import argparse, json, random, statistics, collections, os, sys

AXES = ['ReviveAwaken', 'BelieverExile', 'Curse', 'Grave']

def build_cards(spec, rng):
	"""Expand the lane/rest spec into card dicts. Hybrid edge counts are taken from the
	primary lane (round-robin over rarities) and tagged with the partner lane too."""
	cards = []
	for lane in AXES:
		for r, n in sorted(spec['lanes'].get(lane, {}).items()):
			for i in range(n):
				cards.append({'id': f'{lane}_{r}_{i}', 'lanes': {lane}, 'r': r})
	edges = spec.get('hybrids', {})
	for key, n in sorted(edges.items()):
		a, b = key.split('|')
		# round-robin across a's cards, most-available rarity first
		pool_a = [c for c in cards if AXES[0] in c['lanes'] or c['lanes'] == {a}]
		take = [c for c in cards if c['lanes'] == {a}]
		rng.shuffle(take)
		for c in take[:n]:
			c['lanes'] = {a, b}
	rest = spec.get('rest', {})
	for r, n in sorted(rest.items()):
		for i in range(n):
			cards.append({'id': f'Rest_{r}_{i}', 'lanes': set(), 'r': r})
	return cards

def cand(cards, owned, lane=None):
	if lane is None:
		return [c for c in cards if c['id'] not in owned]
	return [c for c in cards if c['id'] not in owned and lane in c['lanes']]

def run_sim(policy, cards, ladder, g, p_gold, K, trials, seed_base):
	tot, adn, arar, r12, r20 = [], [], [], [], []
	for t in range(trials):
		rng = random.Random(seed_base + t)
		owned = set()
		lad = {int(k): v for k, v in ladder.items()}
		size, pick2, targeted = 2, False, False
		packs = 0
		anchor = None
		a_done = a_rare = None
		lane_done = {}
		while len(owned) < len(cards):
			packs += 1
			for th in sorted(list(lad)):
				if packs == th:
					e = lad.pop(th)
					if e == 'size3': size = 3
					elif e == 'tag': targeted = True
					elif e == 'pick2': pick2 = True
			for _ in range(2 if pick2 else 1):
				if targeted:
					offers = []
					for _ in range(K):
						avail = [L for L in AXES if cand(cards, owned, L)]
						if not avail:
							break
						lane = rng.choice(avail)
						has_r = any(c['r'] == 'R' for c in cand(cards, owned, lane))
						offers.append((lane, rng.random() < g and has_r, False))
					av = [L for L in AXES if cand(cards, owned, L)]
					if av:
						lane = max(av, key=lambda L: sum(1 for c in cards if L in c['lanes'] and c['id'] in owned))
						has_r = any(c['r'] == 'R' for c in cand(cards, owned, lane))
						offers.append((lane, rng.random() < g and has_r, True))
					if not offers:
						for _ in range(size):
							mm = cand(cards, owned)
							if not mm:
								break
							owned.add(rng.choice(mm)['id'])
						continue
					def fsc(o):
						return sum(1 for c in cards if o[0] in c['lanes'] and c['id'] in owned) + (50 if o[2] else 0)
					if policy == 'chase':
						golds = [o for o in offers if o[1]]
						pick_o = max(golds, key=fsc) if golds else max(offers, key=lambda o: (fsc(o), o[2]))
					elif policy == 'focus':
						pick_o = max(offers, key=lambda o: (o[2], fsc(o)))
					else:
						best = max(offers, key=lambda o: (o[2], fsc(o)))[0]
						rank = lambda o: (2 if o[0] == best else 0) + (1 if o[1] else 0)
						pick_o = max(offers, key=rank)
					lane, gold, _ = pick_o
					if anchor is None:
						anchor = lane
					pool = cand(cards, owned, lane)
					rr = [c for c in pool if c['r'] == 'R']
					if gold and rr and rng.random() < p_gold:
						pick = rng.choice(rr)
					else:
						pick = rng.choice(pool)
					owned.add(pick['id'])
					for _ in range(size - 1):
						mm = cand(cards, owned)
						if not mm:
							break
						owned.add(rng.choice(mm)['id'])
				else:
					for _ in range(size):
						mm = cand(cards, owned)
						if not mm:
							break
						owned.add(rng.choice(mm)['id'])
			if anchor and a_done is None and all(c['id'] in owned for c in cards if anchor in c['lanes']):
				a_done = packs
			if anchor and a_rare is None and all(c['id'] in owned for c in cards if anchor in c['lanes'] and c['r'] == 'R'):
				a_rare = packs
			if packs == 12:
				r12.append(sum(1 for c in cards if c['r'] == 'R' and c['id'] in owned))
			if packs == 20:
				r20.append(sum(1 for c in cards if c['r'] == 'R' and c['id'] in owned))
			if len(owned) == len(cards):
				tot.append(packs)
				adn.append(a_done)
				arar.append(a_rare)
				break
	med = statistics.median
	fmt = lambda xs: f'{med([x for x in xs if x]):.0f}' if any(x for x in xs) else '-'
	return (f'graduation {med(tot):.0f} (p10-90 {sorted(tot)[trials//10]}-{sorted(tot)[trials*9//10]}) | '
			f'anchor complete @{fmt(adn)} | anchor rares @{fmt(arar)} | total rares @12/20 '
			f'{statistics.mean(r12):.1f}/{statistics.mean(r20):.1f} of {sum(1 for c in cards if c["r"]=="R")}')

def main():
	ap = argparse.ArgumentParser()
	ap.add_argument('--trials', type=int, default=300)
	ap.add_argument('--g', type=float, default=1.0/3)
	ap.add_argument('--p-gold', type=float, default=0.75)
	ap.add_argument('--K', type=int, default=3)
	ap.add_argument('--ladder', default='{"2":"tag","6":"size3","20":"pick2"}')
	ap.add_argument('--policies', default='chase,focus,smart')
	ap.add_argument('--spec', default=os.path.join(os.path.dirname(__file__), 'outputs', 'outer_loop_pool_spec.json'))
	ap.add_argument('--seed', type=int, default=90000)
	args = ap.parse_args()
	spec = json.load(open(args.spec, encoding='utf-8'))
	rng = random.Random(args.seed)
	cards = build_cards(spec, rng)
	ladder = json.loads(args.ladder)
	n_r = sum(1 for c in cards if c['r'] == 'R')
	print(f'pool: {len(cards)} cards ({n_r} rare), lanes: '
		  + ', '.join(f'{L}={sum(1 for c in cards if L in c["lanes"] and len(c["lanes"])==1)}+hyb' for L in AXES))
	for pol in args.policies.split(','):
		print(f'{pol:>6}: ' + run_sim(pol.strip(), cards, ladder, args.g, args.p_gold, args.K, args.trials, args.seed))

if __name__ == '__main__':
	main()
