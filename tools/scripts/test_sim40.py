# Status: active
# Evidence: docs/Sim4_Approximation_Ledger.md; plans/plan-sim4-engine-parity-backlog-2026-12-08.md

"""Regression checks for the sim4 Step 5 settlement-stat changes."""
import os
import random
import sys
import unittest


TOOLS_SCRIPTS = os.path.dirname(os.path.abspath(__file__))
if TOOLS_SCRIPTS not in sys.path:
	sys.path.insert(0, TOOLS_SCRIPTS)

import one_deck_damage_sim as sim  # noqa: E402


class Sim4Step5Tests(unittest.TestCase):
	def test_prefab_container_wiring_matches_scan(self):
		pool_rows = [
			(cid, card) for cid, card in sim.CARD_POOL_40.items()
		]
		self.assertEqual(len(pool_rows), 112)
		container_counts = [
			sum(card['containers_by_event'].values())
			for _cid, card in pool_rows
		]
		# 2026-12-26 dry-swing cleanup: removed the dead 0-ATK attack container on
		# RIFT_ACOLYTE and SACRIFICIAL_SPIRIT (3 -> 2 containers each, sum 162 -> 160).
		self.assertEqual(sum(container_counts), 160)
		self.assertEqual(sorted(container_counts),
						 sorted([0] * 18 + [1] * 36 + [2] * 50 + [3] * 8))
		self.assertEqual(sim.CARD_POOL_40['RIFT_ACOLYTE']['containers_by_event'],
						 {'OnMeRevealed': 1, 'OnMeRevived': 1})
		self.assertEqual(sim.CARD_POOL_40['SACRIFICIAL_SPIRIT']['containers_by_event'],
						 {'OnMeRevealed': 2})
		self.assertEqual(sum(1 for n in container_counts if n > 0), 94)
		self.assertEqual(sim.CARD_POOL_40['DOOM_HERALD']
						 ['containers_by_event'], {'OnMeRevealed': 3})
		self.assertEqual(sim.CARD_POOL_40['GRAVE_MILLER']
						 ['containers_by_event'], {'OnMeRevealed': 3})
		self.assertEqual(sim.CARD_POOL_40['GRAVE_TOGETHER_4.0']
						 ['containers_by_event'], {'OnMeRevealed': 3})
		self.assertEqual(sim.CARD_POOL_40['GRAVE_DREDGER']
						 ['containers_by_event'], {'OnMeRevealed': 2})
		self.assertEqual(sim.CARD_POOL_40['DEATHBED_PORTER']
						 ['containers_by_event'],
						 {'OnMeRevealed': 1, 'OnMeBuried': 2})
		self.assertEqual(sim.CARD_POOL_40['RELIC_GRAVE_CURSE']
						 ['containers_by_event'], {'AfterShuffle': 1})
		self.assertNotIn('SYSTEM_INCREASE_UPGRADE_CAP',
						 sim.CONTAINER_WIRING_40)
		self.assertEqual(sum(len(v) for v in sim.CONTAINER_WIRING_40['JU_ON']
							 .values()), 1)
		self.assertEqual(sum(len(v) for v in sim.CONTAINER_WIRING_40['RIFT']
							 .values()), 2)

	def test_multi_container_trigger_counts_keep_raw_reveals(self):
		deck = [sim.build_card40('DOOM_HERALD', 'A')]
		state = sim.setup_combat_40(
			deck, [], hp_max=50)
		stats = sim.CombatStats(state)
		sim.reveal_top_40(state)
		key = ('DOOM_HERALD', 'A')
		self.assertEqual(stats.reveals[key[0]], 1)
		self.assertEqual(stats.reveals_by[key], 1)
		self.assertEqual(stats.triggers[key], 3)
		self.assertEqual(stats.r_trig[key + (state.round_num,)], 3)
		rows = sim.settlement_rows_40(stats, deck, [])
		row = next(r for r in rows if r['cid'] == 'DOOM_HERALD')
		self.assertEqual(row['trig'], 3)
		self.assertEqual(row['rounds']['trig'], [(state.round_num, 3)])

	def test_reveal_settle_is_not_a_burial(self):
		deck = [sim.build_card40(cid, 'A') for cid in
				('HEXER', 'BATTLE_HORN')]
		state = sim.setup_combat_40(deck, [], hp_max=50)
		stats = sim.CombatStats(state)
		card = sim.reveal_top_40(state)
		self.assertEqual(card.cid, 'BATTLE_HORN')
		self.assertEqual(stats.triggers[('BATTLE_HORN', 'A')], 1)
		sim.settle_revealed_to_bottom_40(state, card)
		self.assertEqual(stats.burials_by, {})
		self.assertEqual(stats.r_buried, {})
		other = next(c for c in state.deck if c.cid == 'HEXER')
		sim.bury_card_40(state, other)
		self.assertEqual(stats.burials_by[('HEXER', 'A')], 1)
		self.assertEqual(stats.r_buried[
			('HEXER', 'A', state.round_num)], 1)

	def test_attack_reactions_count_each_segment(self):
		state = sim.setup_combat_40(
			[sim.build_card40(cid, 'A') for cid in (
				'TWIN_STRIKER', 'RELIC_HIVE', 'RELIC_ATTACK_HEX',
				'RELIC_ATTACK_BURIAL')], [], hp_max=50)
		stats = sim.CombatStats(state)
		striker = next(c for c in state.deck if c.cid == 'TWIN_STRIKER')
		sim.verb_attack(state, striker, times=3)
		for cid in ('RELIC_HIVE', 'RELIC_ATTACK_HEX',
					'RELIC_ATTACK_BURIAL'):
			self.assertEqual(stats.triggers[(cid, 'A')], 3)
			self.assertEqual(stats.r_trig[(cid, 'A', state.round_num)], 3)
		self.assertEqual(stats.attack_events, 3)
		self.assertEqual(stats.attacks_by[('TWIN_STRIKER', 'A')],
						 (3, 9))

	def test_hostile_curse_reveal_counts_only_enemy_curse(self):
		state = sim.setup_combat_40(
			[sim.build_card40(cid, 'A') for cid in (
				'CURSE_THIRST_BEAST_4.0', 'RELIC_CURSE_HASTE')],
			[sim.build_card40(sim.CURSE_TOKEN_CID, 'B')], hp_max=50)
		stats = sim.CombatStats(state)
		sim.reveal_top_40(state)
		for cid in ('CURSE_THIRST_BEAST_4.0', 'RELIC_CURSE_HASTE'):
			self.assertEqual(stats.triggers[(cid, 'A')], 1)
		self.assertEqual(stats.triggers[(sim.CURSE_TOKEN_CID, 'B')], 1)

	def test_after_shuffle_timing_counts_round_passives(self):
		state = sim.setup_combat_40(
			[sim.build_card40(cid, 'A') for cid in (
				'RELIC_GRAVE_CURSE', 'RELIC_BLOOD_PACT',
				'RELIC_GRAVE_LORD', 'RELIC_RIFT_OVERRIDE', 'RELIC_TALLY')],
			[sim.build_card40(cid, 'B') for cid in (
				'RELIC_TRAINER', 'RELIC_WHITE_BANNER',
				'RIFT_HATCHERY')], hp_max=50)
		stats = sim.CombatStats(state)
		sim.shuffle_round_40(state, random.Random(5))
		for cid in ('RELIC_GRAVE_CURSE', 'RELIC_BLOOD_PACT',
					'RELIC_GRAVE_LORD', 'RELIC_RIFT_OVERRIDE'):
			self.assertEqual(stats.triggers[(cid, 'A')], 1)
			self.assertEqual(stats.r_trig[(cid, 'A', state.round_num)], 1)
		self.assertEqual(stats.triggers[('RELIC_TALLY', 'A')], 1)
		for cid in ('RELIC_TRAINER', 'RELIC_WHITE_BANNER', 'RIFT_HATCHERY'):
			self.assertEqual(stats.triggers[(cid, 'B')], 1)
		self.assertEqual(state.bus.fired['after_shuffle'], 1)

	def test_cost_checked_containers_only_count_when_cost_is_open(self):
		without_believer = sim.setup_combat_40(
			[sim.build_card40('RIFT_GUIDE_4.0', 'A')], [], hp_max=50)
		sim.reveal_top_40(without_believer)
		self.assertEqual(
			without_believer.trigger_counts.get(('RIFT_GUIDE_4.0', 'A'), 0), 0)

		with_believer = sim.setup_combat_40(
			[sim.build_card40(cid, 'A') for cid in
			 ('RIFT', 'RIFT_GUIDE_4.0')], [], hp_max=50)
		revealed = sim.reveal_top_40(with_believer)
		self.assertEqual(revealed.cid, 'RIFT_GUIDE_4.0')
		self.assertEqual(with_believer.trigger_counts[
			('RIFT_GUIDE_4.0', 'A')], 1)
		self.assertEqual(with_believer.bus.fired['any_exiled'], 1)

		spent = sim.setup_combat_40(
			[sim.build_card40(cid, 'A') for cid in
			 ('RIFT', 'RIFT_REVIVER')], [], hp_max=50)
		reviver = next(c for c in spent.deck if c.cid == 'RIFT_REVIVER')
		slot, charges = sim._revive_gate_slot_40(spent, reviver, None)
		reviver.revive_gate[slot] = [spent.round_num, charges]
		sim.reveal_top_40(spent)
		self.assertEqual(spent.trigger_counts.get(('RIFT_REVIVER', 'A'), 0), 0)

		open_gate = sim.setup_combat_40(
			[sim.build_card40(cid, 'A') for cid in
			 ('RIFT', 'RIFT_REVIVER')], [], hp_max=50)
		sim.reveal_top_40(open_gate)
		self.assertEqual(open_gate.trigger_counts[('RIFT_REVIVER', 'A')], 1)

	def test_enhanced_stats_have_one_ledger_and_no_doubling(self):
		state = sim.setup_combat_40(
			[sim.build_card40('TWIN_STRIKER', 'A')], [], hp_max=50)
		stats = sim.CombatStats(state)
		card = next(c for c in state.deck if c.cid == 'TWIN_STRIKER')
		sim.give_enhance_40(state, card, 4, source=card)
		key = (card.cid, 'A', state.round_num)
		self.assertEqual(stats.enh_giv_by[key], 4)
		self.assertEqual(stats.enh_rec_by[key], 4)
		self.assertEqual(stats.r_enh, {})
		self.assertEqual(sum(stats.enh_by.values()), 0)

	def test_friendly_reaction_counters_follow_engine_predicates(self):
		state = sim.setup_combat_40(
			[sim.build_card40(cid, 'A') for cid in
			 ('RELIC_CHAIN_BURIAL', 'WEAPON_SPIRIT_4.0',
			  'RELIC_DEATH_KNELL', 'HEXER')], [], hp_max=50)
		stats = sim.CombatStats(state)
		relic = next(c for c in state.deck if c.cid == 'RELIC_CHAIN_BURIAL')
		friend = next(c for c in state.deck if c.cid == 'HEXER')
		enemy = sim.build_card40('HEXER', 'B')
		# One friend and one enemy burial: only the friend counts.
		sim.add_alive_40(state, enemy, position='top')
		sim.bury_card_40(state, friend, source=relic)
		sim.bury_card_40(state, enemy, source=relic)
		self.assertEqual(stats.triggers.get(('RELIC_CHAIN_BURIAL', 'A'), 0), 1)
		# Revive one friend; the enemy-owned revive must not increment.
		sim.revive_card_40(state, friend)
		self.assertEqual(stats.triggers.get(('RELIC_DEATH_KNELL', 'A'), 0), 1)
		# The spirit reacts to a friendly enhance but not to an enemy one.
		sim.give_enhance_40(state, friend, 1, source=relic)
		sim.give_enhance_40(state, enemy, 1, source=relic)
		self.assertEqual(stats.triggers.get(('WEAPON_SPIRIT_4.0', 'A'), 0), 1)

	def test_batch_sink_contains_settlement_rows_and_triggers(self):
		captured = []
		sim.run_batch_40(2, 6, 25, rng=random.Random('sim4-step5-test'),
						 sink=captured.append)
		self.assertEqual(len(captured), 2)
		for rec in captured:
			stats = rec['stats']
			rows = stats['rows']
			self.assertEqual(sum(row['copies'] for row in rows
								 if row['side'] == 'A'), 6)
			self.assertEqual(sum(row['copies'] for row in rows
								 if row['side'] == 'B'), 6)
			self.assertEqual(sum(row['trig'] for row in rows),
							 sum(stats['triggers'].values()))
			self.assertEqual(sum(row['buried'] for row in rows),
							 sum(stats['burials'].values()))
			self.assertTrue(any(row['trig'] > 0 for row in rows))
			self.assertTrue(any(row['rounds']['trig'] for row in rows))
			for row in rows:
				self.assertEqual(
					row['enhG'], sum(v for _r, v in row['rounds']['enhG']))
				self.assertEqual(
					row['enhRec'],
					sum(v for _r, v in row['rounds']['enhRec']))


	def test_zero_attack_dry_swing_raises_events_without_hp_or_damage(self):
		state = sim.setup_combat_40(
			[sim.build_card40('TWIN_STRIKER', 'A')], [], hp_max=50)
		stats = sim.CombatStats(state)
		card = next(c for c in state.deck if c.cid == 'TWIN_STRIKER')
		card.printed_atk = 0
		card.enhance_total = 0
		card.atk_mod_round = 0
		payloads = []
		state.bus.subscribe('attack', payloads.append)

		self.assertEqual(sim.resolve_attack_40(state, card, times=1), 0)
		self.assertEqual(state.hp['B'], 50)
		self.assertEqual(state.hp['A'], 50)
		self.assertEqual(len(payloads), 1)
		self.assertEqual((payloads[0]['total'], payloads[0]['actual']), (0, 0))
		self.assertFalse(payloads[0]['self'])
		self.assertEqual(stats.attack_events, 1)
		self.assertEqual(stats.dropped_nogate, 1)
		self.assertEqual(stats.dropped_bloodpact, 0)
		self.assertEqual(sum(stats.dmg.values()), 0)
		self.assertEqual(stats.attacks_by.get((card.cid, 'A'), (0, 0)), (0, 0))

	def test_negative_total_dry_swing_never_heals_target(self):
		state = sim.setup_combat_40(
			[sim.build_card40('TWIN_STRIKER', 'A')], [], hp_max=50)
		card = next(c for c in state.deck if c.cid == 'TWIN_STRIKER')
		card.printed_atk = 0
		state.hp['B'] = 42
		payloads = []
		state.bus.subscribe('attack', payloads.append)

		ret = sim.resolve_attack_40(state, card, times=1, terms=[('fixed', -3)])
		self.assertEqual(ret, 0)
		self.assertEqual(state.hp['B'], 42)
		self.assertEqual(state.damage_dealt['B'], 0)
		self.assertEqual(len(payloads), 1)
		self.assertEqual((payloads[0]['total'], payloads[0]['actual']), (0, 0))

	def test_dry_swing_skips_blood_pact_and_times_zero_noops(self):
		state = sim.setup_combat_40(
			[sim.build_card40('TWIN_STRIKER', 'A')], [], hp_max=50)
		stats = sim.CombatStats(state)
		card = next(c for c in state.deck if c.cid == 'TWIN_STRIKER')
		card.printed_atk = 0
		state.passive_flags['blood_pact'] = {'A': 1, 'B': 0}
		payloads = []
		state.bus.subscribe('attack', payloads.append)

		self.assertEqual(sim.resolve_attack_40(state, card, times=3), 0)
		self.assertEqual(state.hp['B'], 50)
		self.assertEqual(len(payloads), 3)
		self.assertEqual([p['segment'] for p in payloads], [1, 2, 3])
		self.assertTrue(all(p['total'] == 0 and p['actual'] == 0 for p in payloads))
		self.assertEqual(stats.attack_events, 3)
		self.assertEqual(stats.dropped_nogate, 3)
		self.assertEqual(stats.dropped_bloodpact, 0)
		self.assertFalse(stats.enh_giv_by)
		self.assertFalse([c for c in state.deck
						  if c.cid == sim.CURSE_TOKEN_CID and c.owner == 'B'])

		payloads.clear()
		self.assertEqual(sim.resolve_attack_40(state, card, times=0), 0)
		self.assertEqual(sim.resolve_attack_40(state, card, times=-2), 0)
		self.assertEqual(len(payloads), 0)

	def test_force_dry_swing_one_segment_even_with_positive_attack(self):
		state = sim.setup_combat_40(
			[sim.build_card40('TWIN_STRIKER', 'A')], [], hp_max=50)
		stats = sim.CombatStats(state)
		card = next(c for c in state.deck if c.cid == 'TWIN_STRIKER')
		card.printed_atk = 6
		state.passive_flags['blood_pact'] = {'A': 1, 'B': 0}
		payloads = []
		state.bus.subscribe('attack', payloads.append)

		self.assertEqual(
			sim.resolve_attack_40(state, card, times=3, force_dry_swing=True), 0)
		self.assertEqual(state.hp['B'], 50)
		self.assertEqual(len(payloads), 1)
		self.assertEqual((payloads[0]['total'], payloads[0]['segments']), (0, 1))
		self.assertEqual(stats.attack_events, 1)
		self.assertEqual(stats.dropped_nogate, 1)
		self.assertEqual(stats.dropped_bloodpact, 0)

		# Next attack is not tainted by the one-shot force flag and blood pact still works for >0 hits.
		state.passive_flags['blood_pact'] = {'A': 0, 'B': 0}
		self.assertEqual(sim.resolve_attack_40(state, card, times=3), 18)
		self.assertEqual(state.hp['B'], 32)

	def test_grave_robber_miss_and_hit_paths_via_reveal(self):
		# Miss: enemy grave empty -> forced single dry swing even when robber has attackGrowth.
		miss = sim.setup_combat_40(
			[sim.build_card40('GRAVE_ROBBER', 'A')], [], hp_max=50)
		miss_stats = sim.CombatStats(miss)
		robber = next(c for c in miss.deck if c.cid == 'GRAVE_ROBBER')
		robber.enhance_total = 4
		sim.reveal_top_40(miss)
		self.assertEqual(miss.hp['B'], 50)
		self.assertIsNone(robber.attack_snapshot)
		self.assertEqual(miss_stats.attack_events, 1)
		self.assertEqual(miss_stats.dropped_nogate, 1)
		self.assertEqual(sum(miss_stats.dmg.values()), 0)

		# Hit: enemy grave has a creature -> snapshot its live attack and swing normally.
		hit = sim.setup_combat_40(
			[sim.build_card40('GRAVE_ROBBER', 'A')], [], hp_max=50)
		hit_stats = sim.CombatStats(hit)
		robber_h = next(c for c in hit.deck if c.cid == 'GRAVE_ROBBER')
		enemy_body = sim.build_card40('TWIN_STRIKER', 'B')
		enemy_body.printed_atk = 5
		hit.deck.insert(0, enemy_body)
		hit.start_card_index += 1
		sim.reveal_top_40(hit)
		self.assertEqual(robber_h.attack_snapshot, 5)
		self.assertFalse(sim.is_in_graveyard_40(hit, enemy_body))
		self.assertEqual(hit.hp['B'], 45)
		self.assertEqual(sum(hit_stats.dmg.values()), 5)


if __name__ == '__main__':
	unittest.main(verbosity=2)
