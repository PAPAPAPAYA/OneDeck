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
		self.assertEqual(sum(container_counts), 156)
		self.assertEqual(sorted(container_counts),
						 sorted([0] * 18 + [1] * 39 + [2] * 48 + [3] * 7))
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


if __name__ == '__main__':
	unittest.main(verbosity=2)
