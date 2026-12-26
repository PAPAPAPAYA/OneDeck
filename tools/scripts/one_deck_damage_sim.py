#!/usr/bin/env python3
# -*- coding: utf-8 -*-
# Status: active
# Evidence: tools/scripts/test_sim40.py; docs/Sim4_Approximation_Ledger.md

"""
OneDeck damage-per-round Monte Carlo simulator.
Assumptions (per user request):
- Real card pool, random 6v6 decks with replacement.
- Only steady-state rounds (first full cycle discarded as warmup).
- No fatigue.
- Damage to enemy includes self-damage dealt by enemy cards (e.g. JU_ON).
- Power/Counter are included where implemented; Counter/Rest skip effects are NOT modelled.
- Some graveyard/RIFT/curse interactions are approximated where exact Unity config is ambiguous.
"""

import argparse
import json
import os
import random
import re
import codecs
import sys
from collections import defaultdict, Counter

MAX_CHAIN_DEPTH = 12
MAX_POWER_PER_CARD = 20
MAX_FRIENDLY_CARDS = 12
MAX_TOTAL_DECK = 28
WARMUP_ROUNDS = 2000
RECORD_ROUNDS = 10000

START_STD_FACTOR = 0.15

DEATHRATTLE_CIDS = {
	'SOLDIER_SKELETON', 'GRAVE_PORTAL', 'AVENGER', 'CONFUSED_PORTALMANCER',
	'CURSED_CORPSE', 'SCAPEGOAT', 'SPIKE_SKELETON', 'GRAVE_KEEPER',
	'MARTYR', 'SLIME', 'WISE_BURIAL'
}

# Cards whose CostNEffectContainer uses CheckCost_IndexBeforeStartCard in Unity.
# Their effects only trigger while the card is positioned before (below) the Start Card.
LINGER_CIDS = {
	'ETERNAL_GHOST', 'CURSE_ENCHANTMENT', 'WEAPON_SPIRIT',
	'RIFT_COFFIN', 'DEATHBED_CURSE', 'QUICK_RESPONSE_PROTOCOL'
}


def meets_linger_cost(state, card):
	"""Returns True if a [Linger] card is currently before the Start Card in deck order."""
	return is_below_start(state, card)


# ---------------------------------------------------------------------------
# Card metadata (display name + rarity) from prefabs
# ---------------------------------------------------------------------------
RARITY_LABELS = {0: 'Common', 1: 'Uncommon', 2: 'Rare'}


def _load_card_info():
	"""Parse prefabs under Assets/Prefabs/Cards for displayName and rarity."""
	script_dir = os.path.dirname(os.path.abspath(__file__))
	cards_dir = os.path.join(script_dir, '..', '..', 'Assets', 'Prefabs', 'Cards', '3.0 no cost (current)')
	info = {}
	if not os.path.isdir(cards_dir):
		return info
	for root, _, files in os.walk(cards_dir):
		for fname in files:
			if not fname.endswith('.prefab'):
				continue
			path = os.path.join(root, fname)
			cid = None
			display = None
			rarity = None
			with open(path, 'r', encoding='utf-8', errors='ignore') as f:
				for line in f:
					m = re.search(r'^\s*cardTypeID:\s*([A-Za-z0-9_]+)$', line)
					if m:
						cid = m.group(1).strip()
					m = re.search(r'^\s*displayName:\s*"(.*)"$', line)
					if m:
						raw = m.group(1).strip()
						try:
							display = codecs.decode(raw, 'unicode_escape')
						except Exception:
							display = raw
					m = re.search(r'^\s*rarity:\s*(\d+)$', line)
					if m:
						rarity = int(m.group(1))
			if cid:
				info[cid] = {'display_name': display or cid, 'rarity': rarity}
	return info


CARD_INFO = _load_card_info()


def card_display(cid):
	return CARD_INFO.get(cid, {}).get('display_name', cid)


def card_rarity(cid):
	r = CARD_INFO.get(cid, {}).get('rarity')
	return RARITY_LABELS.get(r, 'Unknown')


# ---------------------------------------------------------------------------
# 4.0 card pool data layer (Step 1 of plan-python-sim-4.0-upgrade-2026-08-31)
# Trial scope: Common only. Extend TRIAL_RARITY_DIRS for later batches
# ('1_Uncommon', '2_Rare').
# ---------------------------------------------------------------------------
TRIAL_RARITY_DIRS = ('0_Common', '1_Uncommon', '2_Rare')

# Unity ReviveEffect.oncePerRound (per-round revive gate, 2026-09-20) is read
# from the prefabs at run time, per COMPONENT (REVIVE_COMPONENTS_40, backlog
# A8): the gate is an instance field, so the key is the card plus the
# component. The hand-written cid table it replaced was card-level and could
# not express a card that pairs a gated revive with an ungated one.
RARITY_DIR_TO_NAME = {'0_Common': 'normal', '1_Uncommon': 'uncommon',
					  '2_Rare': 'rare'}

# EnumStorage.CardType: None=0 (现象), Creature=1 (实体), Token=2 (衍生物).
# Tokens (RIFT / JU_ON) sit outside BOTH the 实体 and the 现象 predicates.
CARD_TYPE_NONE = 0
CARD_TYPE_CREATURE = 1
CARD_TYPE_TOKEN = 2

_PREFAB_BLOCK_SPLIT = re.compile(r'^--- !u!\d+ &\d+\s*$', re.M)
# NOTE: cardTypeID may contain a dot (e.g. AVENGER_4.0). The 3.0 loader's
# [A-Za-z0-9_]+ class silently truncates such IDs; never reuse that class here.
_CID_RE = re.compile(r'^\s+cardTypeID: ([A-Za-z0-9_.]+)\s*$', re.M)
_DISPLAY_RE = re.compile(r'^\s+displayName:\s*"(.*)"\s*$', re.M)


# EnumStorage.Tag (append-only enum; prefab myTags serializes LE int32s hex).
# Names mirror the enum order; DB tag column uses the Chinese display names.
TAG_ENUM_NAMES = {
	1: 'Linger', 2: 'ManaX', 3: 'DeathRattle', 4: 'Bury', 5: 'Enhance',
	6: 'Believer', 7: 'Exile', 8: 'Curse', 9: 'Awaken', 10: 'Passive',
	11: 'Revive', 12: 'EnhanceReaction', 13: 'MultiAttack',
}

_MY_TAGS_RE = re.compile(r'^\s+myTags: ([0-9a-fA-F]*)\s*$', re.M)


def _extract_quoted_field(block, name):
	"""Extract a double-quoted YAML scalar, tolerating Unity's line folding.

	Long strings are serialized across multiple lines inside the quotes; the
	YAML fold joins them with a single space, mirrored here.
	"""
	out, collecting = [], False
	for ln in block.split('\n'):
		if collecting:
			rest = ln.strip()
		else:
			m = re.match(r'^\s+%s: "(.*)$' % name, ln)
			if not m:
				continue
			rest = m.group(1)
			collecting = True
		if rest.endswith('"') and not rest.endswith('\\"'):
			out.append(rest[:-1])
			return ' '.join(out)
		out.append(rest)
	return None


def _parse_my_tags(block):
	m = _MY_TAGS_RE.search(block)
	if not m or not m.group(1):
		return []
	hexstr = m.group(1)
	values = [int.from_bytes(bytes.fromhex(hexstr[i:i + 8]), 'little')
			  for i in range(0, len(hexstr), 8)]
	return [TAG_ENUM_NAMES.get(v, f'Unknown{v}') for v in values]


def _int_field(block, name):
	m = re.search(r'^\s+%s: (-?\d+)\s*$' % name, block, re.M)
	return int(m.group(1)) if m else None


def _load_card_pool_40():
	"""Block-scoped prefab parse for the 4.0 card pool.

	Each prefab has exactly one CardScript block; it is identified by holding
	an inline (non-SO-reference) cardTypeID together with a displayName. Other
	components (e.g. CurseEffect) also carry a cardTypeID field but as a
	{fileID/guid} reference, which the inline regex skips.
	"""
	script_dir = os.path.dirname(os.path.abspath(__file__))
	pool = {}
	for rarity_dir in TRIAL_RARITY_DIRS:
		full_dir = os.path.join(script_dir, '..', '..', 'Assets', 'Prefabs',
								'Cards', '4.0', rarity_dir)
		if not os.path.isdir(full_dir):
			print(f'[sim4] WARNING: rarity dir not found: {full_dir}')
			continue
		for fname in sorted(os.listdir(full_dir)):
			if not fname.endswith('.prefab'):
				continue
			with open(os.path.join(full_dir, fname), 'r', encoding='utf-8',
					  errors='ignore') as f:
				text = f.read()
			blocks = [b for b in _PREFAB_BLOCK_SPLIT.split(text)
					  if _CID_RE.search(b) and _DISPLAY_RE.search(b)]
			if len(blocks) != 1:
				print(f'[sim4] WARNING: {fname}: {len(blocks)} CardScript-like '
					  f'blocks found, skipped')
				continue
			block = blocks[0]
			cid = _CID_RE.search(block).group(1)
			if cid == 'SYSTEM_INCREASE_UPGRADE_CAP':
				# 添龛 shop meter card (2026-09-30): no combat-instantiation
				# effect — excluded to keep the trial pool at 112 (2026-10-06
				# ruling). SYSTEM_INCREASE_HP_MAX / _DECK_SIZE_LITE stay IN:
				# they have real combat presence.
				continue
			m = _DISPLAY_RE.search(block)
			raw = m.group(1).strip() if m else cid
			try:
				display = codecs.decode(raw, 'unicode_escape')
			except Exception:
				display = raw
			raw_desc = _extract_quoted_field(block, 'cardDesc')
			if raw_desc is not None:
				try:
					card_desc = codecs.decode(raw_desc.strip(),
											  'unicode_escape')
				except Exception:
					card_desc = raw_desc.strip()
			else:
				card_desc = None
			card_type = _int_field(block, 'cardType')
			is_passive = _int_field(block, 'isPassive')
			utility_kind = _int_field(block, 'utilityKind')
			pool[cid] = {
				'cid': cid,
				'display_name': display or cid,
				# Raw prefab cardDesc (halfwidth punctuation + markup per
				# Card Face Template v1.1); DB-side desc is the fullwidth
				# readable variant of the same content.
				'card_desc': card_desc,
				# Rarity by directory is the source of truth; rarity_field is
				# the CardScript rarity int kept for cross-checking.
				'rarity': rarity_dir,
				'rarity_field': _int_field(block, 'rarity'),
				'printed_attack': _int_field(block, 'printedAttack'),
				'attack_growth': _int_field(block, 'attackGrowth'),
				'extra_attack_times': _int_field(block, 'extraAttackTimes'),
				'card_type': card_type,
				'is_creature': card_type == CARD_TYPE_CREATURE,
				'is_passive': bool(is_passive),
				'utility_kind': utility_kind,
				# Mirrors CardScript.IsUtilityPassive:
				# isPassive && utilityKind != UtilityKind.None
				'is_utility_passive': bool(is_passive)
					and utility_kind not in (None, 0),
				'take_up_space': bool(_int_field(block, 'physicalDeckCard')
					if _int_field(block, 'physicalDeckCard') is not None
					else _int_field(block, 'takeUpSpace')),
				'is_start_card': bool(_int_field(block, 'isStartCard')),
				'tags': _parse_my_tags(block),
				'source_file': fname,
			}
	return pool


CARD_POOL_40 = _load_card_pool_40()


# ---------------------------------------------------------------------------
# Component facts read from the prefabs at run time (engine parity step 4,
# 2026-12-15). Prefabs reference scripts by guid only, so the three script
# guids are pinned here; selftest_40 re-reads the .cs.meta files and fails
# loudly if Unity re-imports one of them under a new guid.
# ---------------------------------------------------------------------------
_SCRIPT_GUIDS_40 = {
	'Effects/ReviveEffect.cs': '5bddc72b2099c374583edd4d0a65f9b5',
	'Effects/RiftOverrideAwareReviveEffect.cs':
		'f98795a5e48a8034dbab161af415f61b',
	'Effects/AttackResolverSource.cs': '8f0a3c2b9d1e4f5a6b7c8d9e0f1a2b3c',
}
# CardTriggerOrderConfig, wired on CombatManager (GameScene).
_TRIGGER_ORDER_CONFIG_REL_40 = os.path.join('Assets', 'SORefs',
											'CardTriggerOrderConfig.asset')
_BLOCK_HEAD_RE_40 = re.compile(r'^--- !u!(\d+) &(-?\d+).*$', re.M)


def _repo_root_40():
	return os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..')


def _load_component_facts_40():
	"""Per-card component facts for the 4.0 trial pool.

	REVIVE_COMPONENTS_40[cid] = {child GO name: ReviveEffect.oncePerRound}.
	The child GO name identifies the component instance inside its card (the
	sim's gate slot); a prefab written before the oncePerRound field existed
	serializes none, which is the default 0 = unlimited.
	ATTACK_RESOLVER_CARDS_40 = cids carrying an AttackResolverSource: their
	GetAttack() resolves live, which masks them from every buff write
	(CardScript.IgnoresAttackBuffs, backlog A6).
	"""
	root = _repo_root_40()
	revive_guids = {guid for path, guid in _SCRIPT_GUIDS_40.items()
					if path.endswith('ReviveEffect.cs')}
	resolver_guid = _SCRIPT_GUIDS_40['Effects/AttackResolverSource.cs']
	revive, resolvers = {}, set()
	for rarity_dir in TRIAL_RARITY_DIRS:
		full_dir = os.path.join(root, 'Assets', 'Prefabs', 'Cards', '4.0',
								rarity_dir)
		if not os.path.isdir(full_dir):
			continue
		for fname in sorted(os.listdir(full_dir)):
			if not fname.endswith('.prefab'):
				continue
			with open(os.path.join(full_dir, fname), 'r', encoding='utf-8',
					  errors='ignore') as f:
				text = f.read()
			marks = list(_BLOCK_HEAD_RE_40.finditer(text))
			go_name, bodies = {}, []
			for i, m in enumerate(marks):
				body = text[m.end():(marks[i + 1].start()
									 if i + 1 < len(marks) else len(text))]
				if m.group(1) == '1':
					n = re.search(r'^  m_Name: (.*)$', body, re.M)
					go_name[m.group(2)] = n.group(1).strip() if n else ''
				elif m.group(1) == '114':
					bodies.append(body)
			for body in bodies:
				sg = re.search(r'^  m_Script: \{fileID: \d+, guid: ([0-9a-f]{32})',
							   body, re.M)
				if not sg:
					continue
				if sg.group(1) == resolver_guid:
					resolvers.add(fname[:-7])
				elif sg.group(1) in revive_guids:
					go = re.search(r'^  m_GameObject: \{fileID: (-?\d+)\}', body,
								   re.M)
					slot = go_name.get(go.group(1), '') if go else ''
					# top-level field only (2-space indent); nested blocks such
					# as targetSelector repeat same-named fields
					once = re.search(r'^  oncePerRound: (-?\d+)\s*$', body, re.M)
					slots = revive.setdefault(fname[:-7], {})
					if slot in slots:
						raise ValueError(
							f'[sim4] {fname}: two revive components under the '
							f'same child GO {slot!r}; the per-component gate '
							f'cannot tell them apart')
					slots[slot] = int(once.group(1)) if once else 0
	return revive, resolvers


def _load_trigger_order_40():
	"""CardTriggerOrderConfig.asset: cid -> triggerOrder. Smaller fires first
	among the configured cards; the first entry wins on a duplicate
	(CardTriggerOrderManager). Empty when the asset is absent."""
	path = os.path.join(_repo_root_40(), _TRIGGER_ORDER_CONFIG_REL_40)
	if not os.path.isfile(path):
		return {}
	with open(path, 'r', encoding='utf-8', errors='ignore') as f:
		text = f.read()
	entries = re.findall(r'^\s*- cardTypeID: (\S+)\s*\n\s+triggerOrder: (-?\d+)\s*$',
						 text, re.M)
	out = {}
	for cid, order in entries:
		out.setdefault(cid, int(order))
	return out


REVIVE_COMPONENTS_40, ATTACK_RESOLVER_CARDS_40 = _load_component_facts_40()
TRIGGER_ORDER_40 = _load_trigger_order_40()


# Effect containers are the independent trigger units in Unity.  The old sim
# registered one handler per card and counted "reveals"; this table records how
# many prefab listeners actually reach an effect container for each card/event.
_AG_EVENT_META_GUID_RE_40 = re.compile(r'^guid: ([0-9a-f]{32})\s*$', re.M)
_AG_SCRIPT_RE_40 = re.compile(
	r'^  m_Script: \{fileID: \d+, guid: ([0-9a-f]{32})', re.M)
_AG_EVENT_RE_40 = re.compile(
	r'^  event: \{fileID: 11400000, guid: ([0-9a-f]{32}), type: 2\}', re.M)
_AG_TARGET_RE_40 = re.compile(
	r'^\s+- m_Target: \{fileID: (-?\d+)\}', re.M)
_AG_COST_RE_40 = re.compile(
	r'^  checkCostEvent:\n(.*?)^  effectEvent:', re.M | re.S)
_AG_GATE_RE_40 = re.compile(r'^  gateSource: \{fileID: (-?\d+)\}', re.M)
_AG_BATCH_RE_40 = re.compile(r'^  batchContextSource: (-?\d+)', re.M)


def _load_container_wiring_40():
	"""Read GameEventListener → CostNEffectContainer wiring from prefabs.

	The returned map is per cid:
		{event stem: [container record, ...]}
	A record keeps the cost/gate fields needed to decide whether a container
	actually opens.  Token prefabs are included because they are trigger effects
	too, even though they are not in CARD_POOL_40.
	"""
	root = _repo_root_40()
	event_root = os.path.join(root, 'Assets', 'SORefs', 'GameEvents')
	event_by_guid = {}
	for dirpath, _dirnames, filenames in os.walk(event_root):
		for fname in filenames:
			if not fname.endswith('.asset.meta'):
				continue
			with open(os.path.join(dirpath, fname), 'r', encoding='utf-8',
					  errors='ignore') as f:
				m = _AG_EVENT_META_GUID_RE_40.search(f.read())
			if m:
				event_by_guid[m.group(1)] = fname[:-len('.asset.meta')]
	card_guid = 'f47b4b127fc943869d9dbca8f00704e8'
	listener_guid = '3cc6290dc6e64dadb7d801d93a3ba7a2'
	container_guid = 'a21da06ba55646f29c59d9dbf90834b3'
	paths = []
	for rarity_dir in TRIAL_RARITY_DIRS:
		full_dir = os.path.join(root, 'Assets', 'Prefabs', 'Cards', '4.0',
								rarity_dir)
		if os.path.isdir(full_dir):
			paths.extend(os.path.join(full_dir, n) for n in sorted(os.listdir(full_dir))
						 if n.endswith('.prefab'))
	token_dir = os.path.join(root, 'Assets', 'Prefabs', 'Cards',
							   '3.0 no cost (current)', '_DONT INCLUDE', 'Token')
	for token in ('JU_ON.prefab', 'RIFT.prefab'):
		path = os.path.join(token_dir, token)
		if os.path.isfile(path):
			paths.append(path)
	wiring = {}
	for path in paths:
		with open(path, 'r', encoding='utf-8', errors='ignore') as f:
			text = f.read()
		marks = list(_BLOCK_HEAD_RE_40.finditer(text))
		blocks = {}
		for i, m in enumerate(marks):
			body = text[m.end():(marks[i + 1].start()
								 if i + 1 < len(marks) else len(text))]
			blocks[m.group(2)] = (m.group(1), body)
		scripts, cid = {}, None
		for anchor, (typ, body) in blocks.items():
			if typ != '114':
				continue
			sm = _AG_SCRIPT_RE_40.search(body)
			if not sm:
				continue
			scripts[anchor] = sm.group(1)
			if sm.group(1) == card_guid:
				cm = _CID_RE.search(body)
				if cm:
					cid = cm.group(1)
		if cid is None or cid == 'SYSTEM_INCREASE_UPGRADE_CAP':
			continue
		event_by_container = {}
		for anchor, (typ, body) in blocks.items():
			if scripts.get(anchor) != listener_guid:
				continue
			em = _AG_EVENT_RE_40.search(body)
			if not em:
				raise ValueError(f'[sim4] {os.path.basename(path)}: listener '
								 'without event reference')
			ev = event_by_guid.get(em.group(1))
			if not ev:
				raise ValueError(f'[sim4] {os.path.basename(path)}: unknown '
								 f'event guid {em.group(1)}')
			response = body.split('  response:', 1)[1]
			targets = _AG_TARGET_RE_40.findall(response)
			for target in targets:
				if target in event_by_container:
					raise ValueError(f'[sim4] {cid}: container {target} has '
									 'more than one listener target')
				event_by_container[target] = ev
		by_event = {}
		for anchor, (typ, body) in blocks.items():
			if scripts.get(anchor) != container_guid:
				continue
			ev = event_by_container.get(anchor)
			if not ev:
				raise ValueError(f'[sim4] {cid}: effect container {anchor} has '
								 'no listener')
			cost_match = _AG_COST_RE_40.search(body)
			costs = (re.findall(r'm_MethodName: (\w+)', cost_match.group(1))
					 if cost_match else [])
			gate_match = _AG_GATE_RE_40.search(body)
			batch_match = _AG_BATCH_RE_40.search(body)
			record = {
				'event': ev,
				'cost_checks': costs,
				'gate_source': int(gate_match.group(1)) if gate_match else 0,
				'batch_context_source': (int(batch_match.group(1))
										 if batch_match else 0),
			}
			by_event.setdefault(ev, []).append(record)
		wiring[cid] = by_event
	return wiring


CONTAINER_WIRING_40 = _load_container_wiring_40()
for _cid, _by_event in CONTAINER_WIRING_40.items():
	if _cid in CARD_POOL_40:
		CARD_POOL_40[_cid]['containers_by_event'] = {
			ev: len(records) for ev, records in _by_event.items()
		}


def engine_instantiation_order_40(cards):
	"""One side's listener registration order (CombatManager.InstantiateDeckSide
	+ CardTriggerOrderManager.BuildInstantiationOrder): unconfigured cards in
	deck-list order first, then the configured ones by triggerOrder DESCENDING
	(later instantiation triggers earlier because GameEvent.Raise walks the
	listener list backwards), ties in deck order. combinedDeckZone keeps the
	deck-list order, so only the registration uses the returned list."""
	if not TRIGGER_ORDER_40:
		return list(cards)
	configured = [(i, c) for i, c in enumerate(cards)
				  if c.cid in TRIGGER_ORDER_40]
	if not configured:
		return list(cards)
	configured.sort(key=lambda pair: (-TRIGGER_ORDER_40[pair[1].cid], pair[0]))
	return ([c for c in cards if c.cid not in TRIGGER_ORDER_40]
			+ [c for _, c in configured])


def dump_card_pool_40(out_path):
	"""Write the trial card table as JSON and print a load summary.

	Prints the review lists required by plan Step 1: rarity dir-vs-field
	mismatch, creatures with missing/zero printed ATK, non-creatures, utility
	passives, and non-instantiable cards (physicalDeckCard=false).
	"""
	os.makedirs(os.path.dirname(out_path), exist_ok=True)
	with open(out_path, 'w', encoding='utf-8') as f:
		json.dump(sorted(CARD_POOL_40.values(), key=lambda c: c['cid']),
				  f, ensure_ascii=False, indent='\t')
		f.write('\n')

	entries = list(CARD_POOL_40.values())
	print(f'[sim4] trial scope dirs: {", ".join(TRIAL_RARITY_DIRS)}')
	print(f'[sim4] card table size: {len(entries)}')
	creatures = [c for c in entries if c['is_creature']]
	print(f"[sim4] creatures: {len(creatures)}, "
		  f"non-creatures: {len(entries) - len(creatures)}")

	def _names(items):
		return ', '.join(f"{c['cid']}({c['display_name']})" for c in items) or '(none)'

	rarity_mismatch = [c for c in entries
					   if c['rarity_field'] is not None
					   and not c['rarity'].startswith(str(c['rarity_field']) + '_')]
	print(f'[sim4] rarity dir-vs-field mismatch: {_names(rarity_mismatch)}')
	atk_missing = [c for c in creatures if c['printed_attack'] is None]
	print(f'[sim4] creatures with printedAttack missing: {_names(atk_missing)}')
	atk_zero = [c for c in creatures if c['printed_attack'] == 0]
	print(f'[sim4] creatures with printedAttack == 0 (review): {_names(atk_zero)}')
	passives = [c for c in entries if c['is_utility_passive']]
	print(f'[sim4] utility passives: {_names(passives)}')
	non_instantiable = [c for c in entries if not c['take_up_space']]
	print(f'[sim4] non-instantiable (physicalDeckCard=0): {_names(non_instantiable)}')
	print(f'[sim4] card table written: {out_path}')
	return entries


# ---------------------------------------------------------------------------
# 4.0 state & zone engine (Step 2, Common-scope trial)
# Semantics: docs/4.0_Glossary.md (2026-08-28). Zones on the combined deck:
#   graveyard = deck[0:start_card_index]   (bottom side, revealed cards rest)
#   start card = deck[start_card_index]
#   alive deck = deck[start_card_index+1:] (unrevealed; reveals pop the top)
# Passive cards sit on the graveyard side right under the start card after
# every shuffle, are never revealed and never move. Echo-bounce cards never
# enter the graveyard and cannot be revived.
# ---------------------------------------------------------------------------
BELIEVER_TOKEN_CID = 'RIFT'
CURSE_TOKEN_CID = 'JU_ON'
MAX_CHAIN_DEPTH_40 = 99  # aligned with Unity EffectChainManager
# CombatBudgetGuard reveal budgets: NotifyReveal runs inside
# CombatManager.RevealNextCardCore BEFORE TriggerRevealedCardEffect, so a
# reveal that trips a cap is still counted but its effect never runs.
MAX_REVEALS_PER_ROUND_40 = 200   # CombatBudgetGuard.maxRevealsPerRound
MAX_TOTAL_REVEALS_40 = 1500      # CombatBudgetGuard.maxTotalReveals
# Engine round index: the assembled deck has the Start Card on top, so the
# combat's FIRST reveal is the Start Card and its container runs the opening
# shuffle (roundNumRef 0 -> 1). Played round k therefore runs at index k —
# the same number the sim's round_num holds during pass k.
MAX_ROUNDS_40 = 60               # CombatBudgetGuard.maxRounds (engine round index)
# Sim-only non-termination stop: the engine has no in-combat spawn cap (the
# Infinity Gate blocks such decks before serving), but one handler call can
# request millions of spawns via the curse feedback ring, so the sim detects
# that and stops instead of hanging the process.
SPAWN_BLOWOUT_40 = 20000
# Fatigue / overtime (CombatManager.fatigueRevealThreshold / overtimeRoundThreshold /
# fatigueAmount, GameScene values). 0 disables a trigger.
FATIGUE_REVEAL_THRESHOLD_40 = 40
OVERTIME_ROUND_THRESHOLD_40 = 5      # roundNumRef of the round about to start
FATIGUE_AMOUNT_40 = 1
FATIGUE_TOKEN_CID = 'SYSTEM_FATIGUE'
FATIGUE_PRINTED_ATTACK_40 = 1        # Fatigue.prefab printedAttack
# Engine rule (AttackEffect.RaiseAttackEvents): a self-attack raises both
# onAnyCardAttacked and onAnyFriendlyCardAttacked (user ruling 2026-12-15).
SELF_ATTACK_COUNTS_AS_FRIENDLY_40 = True


class _TriggerEntry:
	"""One registry entry: a trigger owned by a card (or engine-instrumented
	when card is None), gated by a source predicate on the event payload.

	per_target marks a batchContextSource container (Unity
	EffectChainManager.EffectCanBeInvoked): inside one chain generation it
	may fire once per DISTINCT context card, so the guard key gains the
	payload's card id."""

	__slots__ = ('card', 'handler', 'pred', 'once', 'done', 'per_target',
				 'specific', 'seq')

	def __init__(self, card, handler, pred=None, once=False,
				 per_target=False, specific=False, seq=-1):
		self.card = card
		self.handler = handler
		self.pred = pred
		self.once = once
		self.done = False
		self.per_target = per_target
		# specific = the card's own OnMeXxx container (Unity RaiseSpecific:
		# component order on the one target card); seq = the owner's listener
		# registration sequence (see EventBus40.fire).
		self.specific = specific
		self.seq = seq


class EventBus40:
	"""Step 4 trigger framework.

	- Registry keyed by timing word (glossary 触发时机): entries are
	  (card, handler, source-predicate). Passive cards simply hold entries
	  with no per-round cap (2026-08-28 ruling: every matching event fires).
	- Source predicates filter by payload (faction / creature / believer /
	  curse / deathrattle-self / enhanced, ...). A failed predicate does NOT
	  consume the chain guard.
	- Anti-loop: the same (card, handler) fires at most once per OPEN chain
	  (root dispatch tree), mirroring Unity EffectChainManager; depth cap
	  default 99 (MAX_CHAIN_DEPTH_40, per-state configurable). Exception:
	  each 'attack' event is its own chain scope — guard keys recorded
	  during an attack segment are dropped when that segment's dispatch
	  finishes (Unity EffectChainManager.EndAttackSegmentScope removes the
	  guard-history entries of the reactions that fired during the segment),
	  so per-segment reactors (RELIC_HIVE, ...) fire again on the next
	  segment of the same xN attack.
	- batchContextSource containers (per_target=True, e.g. DEATHBED_GRANT)
	  guard on (card, handler, payload card): once per DISTINCT context card
	  per chain generation; same-target repeats stay blocked.
	- One-shot entries (once=True) model nested triggers (FINAL_ESCORT):
	  the outer trigger's handler subscribes a pending one-shot listener
	  that fires once at the inner timing, then removes itself.
	- Dispatch order mirrors the engine (2026-12-15, backlog A7): the target
	  card's own entries (RaiseSpecific) first, then cross-card entries newest
	  registered first (GameEvent.Raise walks the listener list backwards).
	  See _dispatch_order_40.
	"""

	def __init__(self):
		self.listeners = defaultdict(list)
		self.depth = 0
		self.max_depth = MAX_CHAIN_DEPTH_40
		self.fired = Counter()
		self.chain_guard = set()

	def subscribe(self, event, handler):
		"""Engine-instrumentation listener (no card, no guard)."""
		self.listeners[event].append(_TriggerEntry(None, handler))

	def subscribe_trigger(self, event, card, handler, pred=None, once=False,
						  per_target=False, specific=False):
		self.listeners[event].append(_TriggerEntry(card, handler, pred, once,
													per_target, specific,
													card.reg_seq))

	@staticmethod
	def _dispatch_order_40(entries):
		"""Engine firing order for one event (backlog A7).

		Unity raises a card moment in up to three passes: RaiseSpecific(target)
		runs the target's own listeners in component order (OnMeRevealed /
		OnMeBuried / OnMeRevived / OnMeGainedAttack), then the Raise() /
		RaiseOwner() / RaiseOpponent() passes run the global listener list
		BACKWARDS — the listener registered last fires first. Registration is
		the deck instantiation sequence (CombatManager.GatherDecks, reshaped by
		engine_instantiation_order_40), extended by every card spawned
		mid-combat. The sim merges those passes into one dispatch (one chain
		generation), so: the target's own entries, then cross-card entries
		newest first; several entries of one card on one event reverse with
		subscription order (its later component registers later and fires
		first). A one-shot entry keeps its owner's sequence, so an armed
		listener fires where its card was instantiated, not where it was
		armed. Instrumentation listeners (no card) run last: a nested card
		reaction therefore completes before an outer event reaches them."""
		own, cross, probes = [], [], []
		for pos, entry in enumerate(entries):
			if entry.card is None:
				probes.append(entry)
			elif entry.specific:
				own.append(entry)
			else:
				cross.append((entry.seq, pos, entry))
		cross.sort(key=lambda t: (t[0], t[1]), reverse=True)
		return own + [entry for _, _, entry in cross] + probes

	def fire(self, event, payload):
		self.fired[event] += 1
		if self.depth >= self.max_depth:
			return
		if self.depth == 0:
			self.chain_guard.clear()
		# Attack-segment scope (see the docstring bullet): snapshot on entry;
		# keys added during THIS call are dropped in the finally below.
		# Nested attack events keep working — a key added before the call is
		# in the snapshot and survives; each call removes only its own adds.
		segment_scope = set(self.chain_guard) if event == 'attack' else None
		self.depth += 1
		try:
			for entry in self._dispatch_order_40(self.listeners.get(event, ())):
				if entry.once and entry.done:
					continue
				if entry.card is not None and entry.card.exiled:
					continue
				if entry.pred is not None and not entry.pred(payload):
					continue
				key = None
				if entry.card is not None:
					if entry.per_target:
						# batchContextSource: the context card joins the key.
						key = (entry.card.id, id(entry.handler),
							   payload['card'].id)
					else:
						key = (entry.card.id, id(entry.handler))
					if key in self.chain_guard:
						continue
					self.chain_guard.add(key)
				try:
					entry.handler(payload)
				finally:
					if entry.once:
						entry.done = True
						entries = self.listeners.get(event, [])
						if entry in entries:
							entries.remove(entry)
		finally:
			self.depth -= 1
			if segment_scope is not None:
				self.chain_guard &= segment_scope
			if self.depth == 0:
				self.chain_guard.clear()


class Card40:
	__slots__ = ('id', 'cid', 'owner', 'printed_atk', 'enhance_total',
				 'atk_mod_round', 'attack_times_base', 'attack_times_mod_round',
				 'card_type', 'is_believer', 'is_passive', 'echo_bounce',
				 'echo_counter', 'exiled', 'reveal_count', 'is_start', 'tags',
				 'rarity', 'revive_gate', 'attack_snapshot', 'resolved_atk',
				 'reg_seq')
	_id_counter = 0

	def __init__(self, cid, owner, atk=0, attack_times=1, card_type=0,
				 is_believer=False, is_passive=False, is_start=False,
				 tags=None, rarity='normal'):
		Card40._id_counter += 1
		self.id = Card40._id_counter
		self.cid = cid
		self.owner = owner
		# Attack ledger mirrors Unity CardScript: printedAttack +
		# attackGrowth(=enhance_total, permanent, signed) +
		# attackModThisRound(=atk_mod_round, cleared each round start).
		self.printed_atk = atk
		self.enhance_total = 0
		self.atk_mod_round = 0
		self.attack_times_base = attack_times
		self.attack_times_mod_round = 0
		self.card_type = card_type
		self.is_believer = is_believer
		self.is_passive = is_passive
		self.echo_bounce = False
		self.echo_counter = 0
		self.exiled = False
		self.reveal_count = 0
		self.is_start = is_start
		self.tags = list(tags or [])
		self.rarity = rarity
		# Per-component revive gate (ReviveEffect.oncePerRound mirror, backlog
		# A8): component slot (child GO name) -> [round stamped, batches
		# spent]; lazy stamping off state.round_num — reading a new round
		# reopens the gate.
		self.revive_gate = {}
		# CardScript.attackSnapshotValue (-1 = none): GRAVE_ROBBER's held value.
		self.attack_snapshot = None
		# Latest live resolution of a rule-defined attack (attack_now_40):
		# CURSE_EATER / GRAVE_GIANT / MIMIC_BLADE / REANIMATOR. None = plain
		# ledger attack. The property is stateless, so it shows this cached
		# value; every attack and every attack selector re-resolves.
		self.resolved_atk = None
		# Listener registration sequence (engine instantiation order). The
		# bus dispatches cross-card listeners by it, newest first.
		self.reg_seq = -1

	@property
	def atk(self):
		# CardScript.GetAttack(): the snapshot hold and the live resolver
		# replace the ledger sum (both are buff-masked, so their growth and
		# round ledgers stay 0); the plain branch is printedAttack +
		# attackGrowth + attackModThisRound. 2026-12-06 engine parity floor:
		# the read clamps at 0 (negative attack is an illegal state; ledgers
		# keep raw values, later buffs repay the debt). (The grave aura term
		# is applied by resolve_attack_40.)
		if self.attack_snapshot is not None:
			return self.attack_snapshot
		if self.resolved_atk is not None:
			return max(0, self.resolved_atk)
		return max(0, self.printed_atk + self.enhance_total + self.atk_mod_round)

	@property
	def attack_times(self):
		return self.attack_times_base + self.attack_times_mod_round

	@property
	def is_creature(self):
		return self.card_type == CARD_TYPE_CREATURE

	@property
	def is_enhanced(self):
		# 【被强化】 predicate: signed enhance_total > 0 (weaken can drive it
		# negative through the same ledger — Unity attackGrowth semantics).
		return self.enhance_total > 0

	def __repr__(self):
		return f"Card40({self.cid},{self.owner},atk={self.atk})"


def build_card40(cid, owner):
	"""Build a Card40 from the trial card table (tokens use table defaults)."""
	if cid in (BELIEVER_TOKEN_CID, CURSE_TOKEN_CID):
		# Both tokens are CardType.Token in their prefabs.
		return Card40(cid, owner, is_believer=(cid == BELIEVER_TOKEN_CID),
					  card_type=CARD_TYPE_TOKEN)
	if cid == FATIGUE_TOKEN_CID:
		# Fatigue.prefab: CardType.Token, printedAttack 1, one container
		# wired OnMeRevealed -> AttackEffect.AttackSelf (same wiring as JU_ON).
		return Card40(cid, owner, atk=FATIGUE_PRINTED_ATTACK_40,
					  card_type=CARD_TYPE_TOKEN)
	info = CARD_POOL_40.get(cid)
	if info is None:
		raise KeyError(f'build_card40: cid not in trial table: {cid}')
	extra = info['extra_attack_times'] or 0
	return Card40(cid, owner,
				  atk=info['printed_attack'] or 0,
				  attack_times=1 + extra,
				  card_type=info['card_type'] or 0,
				  is_passive=info['is_passive'],
				  tags=info['tags'],
				  rarity=RARITY_DIR_TO_NAME.get(info['rarity'], 'normal'))


class GameState40:
	"""Combined-deck state for one 4.0 combat (both sides share the deck)."""

	def __init__(self, hp_max=None):
		self.deck = []
		self.start_card_index = -1
		self.hp = {'A': hp_max, 'B': hp_max}  # None = no HP limit
		self.round_num = 0
		self.bus = EventBus40()
		self.divergence = None  # reason string when an engine guard trips
		self.rng = random.Random()  # injected/randomized per combat in drivers
		# Damage ledger for conservation checks (Step 6): per-target-side
		# accumulated attack damage; must equal initial HP - current HP.
		self.damage_dealt = {'A': 0, 'B': 0}
		self.hp_initial = None  # snapshot taken at combat setup
		# Per-round counters (reset each shuffle) for 本回合-limited effects.
		self.exiled_friendly_this_round = {'A': 0, 'B': 0}
		# Burial counters (BuryEffect.BuryChosenCards), reset each round.
		# cards_buried_this_round: per VICTIM side, all card types, any burier
		# (ValueTrackerManager owner/enemyCardsBuriedCountRef).
		# friendly_buried_by_this_round: per BURIER side, friendly victims only,
		# all card types (creaturesBuriedBy*ThisRoundRef, read by RELIC_TALLY).
		self.cards_buried_this_round = {'A': 0, 'B': 0}
		self.friendly_buried_by_this_round = {'A': 0, 'B': 0}
		self.revived_friendly_this_round = {'A': 0, 'B': 0}
		# Static-aura / rule-modifying passive presence (owner -> count/bool);
		# computed once at combat setup (passives are immovable).
		self.passive_flags = {}
		# CombatBudgetGuard parity: the caps live on the state so
		# reveal_top_40 can evaluate them per reveal (0 disables a cap).
		# forced_draw names the tripped cap ('total_reveals' | 'rounds' |
		# 'blowout', engine CombatOutcome.DrawForced) — a budget draw is a
		# healthy sample, so it must never feed state.divergence.
		# spawned_total backs the sim-only blowout guard (SPAWN_BLOWOUT_40).
		self.total_reveals = 0
		self.reveals_this_round = 0
		self.round_force_clear = False
		self.forced_draw = None   # 'total_reveals' | 'rounds' | 'blowout'
		self.spawned_total = 0
		self.max_rounds = MAX_ROUNDS_40
		self.max_total_reveals = MAX_TOTAL_REVEALS_40
		self.max_reveals_per_round = MAX_REVEALS_PER_ROUND_40
		# Fatigue / overtime counters (A16): the thresholds ride on the state
		# like the budget caps so tests can tighten them; fatigue_added counts
		# the cards each side received (engine AddFatigueCards).
		self.fatigue_reveal_threshold = FATIGUE_REVEAL_THRESHOLD_40
		self.overtime_round_threshold = OVERTIME_ROUND_THRESHOLD_40
		self.fatigue_amount = FATIGUE_AMOUNT_40
		self.fatigue_added = {'A': 0, 'B': 0}
		# Listener registration sequence: cards register in the engine's
		# instantiation order (register_card_triggers_40, backlog A7).
		self.next_reg_seq = 0
		# One entry per CostNEffectContainer invocation that passed its cost
		# check and chain guard (including effects that later fizzle).
		self.trigger_counts = Counter()
		self.trigger_counts_by_round = Counter()
		self.trigger_event_counts = Counter()

	def _trip(self, reason):
		if self.divergence is None:
			self.divergence = reason


def graveyard_cards(state):
	return state.deck[:state.start_card_index]


def alive_cards(state):
	return state.deck[state.start_card_index + 1:]


def deck_index(state, card):
	return state.deck.index(card)


def is_in_graveyard_40(state, card):
	return deck_index(state, card) < state.start_card_index


def setup_start_card_40(state, card):
	card.is_start = True
	state.deck.insert(0, card)
	state.start_card_index = 0
	return card


def _remove_from_deck(state, card):
	idx = deck_index(state, card)
	del state.deck[idx]
	if idx < state.start_card_index:
		state.start_card_index -= 1
	return idx


def settle_revealed_to_bottom_40(state, card):
	"""Reveal-to-bottom move (CombatManager.PutRevealedCardToBottom): the
	revealed card returns to index 0. It is NOT a burial — no onMeBuried /
	onAnyCardBuried, no burial counters, no Bury stat — so deathrattles and
	burial reactions never fire on the plain reveal flow."""
	if card.exiled:
		return card
	state.deck.insert(0, card)
	state.start_card_index += 1
	return card


def bury_move_40(state, card, source=None):
	"""BuryEffect.BuryChosenCards step 1 for ONE card: move it to index 0 and
	feed the per-round counters. Returns False without touching anything when
	the engine skips the card: outside the combined deck (the reveal-zone
	card) or already in the graveyard."""
	if card.exiled:
		return False
	if card.echo_bounce:
		# Echo-bounce cards never enter the graveyard (glossary 回响X).
		state._trip(f'bury on echo-bounce card {card.cid}')
		return False
	if card.is_passive:
		state._trip(f'bury on passive card {card.cid}')
		return False
	if card not in state.deck or is_in_graveyard_40(state, card):
		return False
	_remove_from_deck(state, card)
	state.deck.insert(0, card)
	state.start_card_index += 1
	state.cards_buried_this_round[card.owner] += 1
	if source is not None and source.owner == card.owner:
		state.friendly_buried_by_this_round[source.owner] += 1
	return True


def bury_batch_40(state, cards, source=None):
	"""Bury a chosen list the way BuryChosenCards does: ALL moves first, then
	the events in list order — a buried card's deathrattle must not see a
	half-moved batch. Returns the cards that actually moved."""
	moved = [c for c in cards if bury_move_40(state, c, source)]
	for c in moved:
		state.bus.fire('any_buried', {'card': c, 'source': source})
	return moved


def bury_card_40(state, card, source=None):
	"""Single-card burial (BurySelf / the min-max attack pickers). Returns the
	card when it moved, None when the engine would skip it."""
	return card if bury_batch_40(state, [card], source) else None


def reveal_top_40(state):
	"""Pop the alive-deck top into the reveal zone (outside the deck).
	None = alive deck drained (normal round end: only start card + passives
	remain below).

	Budget caps (CombatBudgetGuard.NotifyReveal, called right after the
	reveal counters are incremented and BEFORE TriggerRevealedCardEffect):
	they are evaluated before 'revealed' fires, so a capped card is popped
	and counted but gets NO effect; a global cap additionally force-concludes
	the combat as a draw (no winner, HP untouched). The card is still
	returned so the caller settles it at the deck bottom as usual."""
	if state.start_card_index + 1 >= len(state.deck):
		return None
	card = state.deck.pop()
	card.reveal_count += 1
	state.total_reveals += 1
	state.reveals_this_round += 1
	# Engine order (CombatManager.RevealNextCardCore): the reveal counters
	# bump first, then CheckFatigueByRevealCount, then NotifyReveal (the cap
	# evaluation below) — fatigue cards join even on a capped reveal.
	check_fatigue_by_reveals_40(state)
	# Engine order: the global caps outrank the per-round clear, and a
	# tripped global cap also arms the per-round clear so no later effect
	# runs this round. Both global caps can trip on the same reveal; the
	# engine reports the round cap then (BudgetCapConclusion). The round cap
	# reads roundNumRef as is: round max_rounds trips on its first reveal.
	round_cap = (state.max_rounds > 0
				 and state.round_num >= state.max_rounds)
	total_cap = (state.max_total_reveals > 0
				 and state.total_reveals >= state.max_total_reveals)
	if round_cap or total_cap:
		state.forced_draw = 'rounds' if round_cap else 'total_reveals'
		state.round_force_clear = True
		return card
	if (state.max_reveals_per_round > 0
			and state.reveals_this_round >= state.max_reveals_per_round):
		state.round_force_clear = True
		return card
	state.bus.fire('revealed', {'card': card})
	_grant_curse_haste_40(state, card)
	return card


def _grant_curse_haste_40(state, card):
	"""RELIC_CURSE_HASTE 被动: 敌方诅咒攻击次数 +1 (AttackTimesGiverEffect.
	GiveRevealedCurseAttackTimes(1), bound to onEnemyCurseCardRevealed).

	CombatManager.TriggerRevealedCardEffect raises onAnyCardRevealed, then the
	card's own OnMeRevealed, then the hostile-curse event — so the burn that
	triggers the grant is NOT hasted. The grant is permanent on the curse
	instance (CardScript.ModifyAttackTimes) and is given again on every later
	reveal of that curse: its burns run 1, 2, 3, ... hits; every enemy haste
	passive grants once per reveal. The sim used to add a flat aura from the
	first reveal (backlog A21)."""
	if card.cid != CURSE_TOKEN_CID:
		return
	for side in ('A', 'B'):
		if side == card.owner:
			continue
		n = state.passive_flags.get('curse_haste', {}).get(side, 0)
		if n:
			card.attack_times_base += n


def revive_card_40(state, card, source=None):
	"""Graveyard -> deck top; fires 'awaken'. Passive/echo cards excluded."""
	if card.is_passive or card.echo_bounce:
		state._trip(f'revive on passive/echo card {card.cid}')
		return card
	if not is_in_graveyard_40(state, card):
		return card
	_remove_from_deck(state, card)
	state.deck.append(card)
	state.bus.fire('awaken', {'card': card,
							  'source_cid': source.cid if source else None,
							  'source_owner': source.owner if source else None})
	return card


def delayed_revive_card_40(state, card, source=None):
	"""Revive variant landing at 起始卡前一格 (one above the start card);
	fires awaken (user ruling: revive variant)."""
	if card.is_passive or card.echo_bounce:
		state._trip(f'delayed revive on passive/echo card {card.cid}')
		return card
	if not is_in_graveyard_40(state, card):
		return card
	_remove_from_deck(state, card)
	state.deck.insert(state.start_card_index + 1, card)
	state.bus.fire('awaken', {'card': card,
							  'source_cid': source.cid if source else None,
							  'source_owner': source.owner if source else None})
	return card


def echo_bounce_card_40(state, card):
	"""Revealed echo card bounces to 起始卡前一格; no graveyard, no awaken."""
	card.echo_bounce = True
	state.deck.insert(state.start_card_index + 1, card)
	return card


def stage_to_top_40(state, card):
	"""置顶: move an UNREVEALED (alive-zone) card to the deck top."""
	if is_in_graveyard_40(state, card):
		state._trip(f'stage on graveyard card {card.cid} (use revive)')
		return card
	if card.is_passive:
		state._trip(f'stage on passive card {card.cid}')
		return card
	_remove_from_deck(state, card)
	state.deck.append(card)
	return card


def add_alive_40(state, card, position='bottom'):
	"""Add an unrevealed card into the alive zone.

	position 'bottom' = index start_card_index+1 (revealed last),
	position 'top' = deck top (revealed next).
	"""
	if position == 'top':
		state.deck.append(card)
	else:
		state.deck.insert(state.start_card_index + 1, card)
	return card


def exile_card_40(state, card):
	# The card may sit in the reveal zone (outside the deck), e.g. a
	# believer exiling itself right after its reveal effect.
	if card in state.deck:
		_remove_from_deck(state, card)
	card.exiled = True
	state.exiled_friendly_this_round[card.owner] += 1
	state.bus.fire('any_exiled', {'card': card})
	return card


def attack_masked_40(state, card):
	"""CardScript.IgnoresAttackBuffs (backlog A6): a snapshot hold
	(GRAVE_ROBBER after its reveal), a live AttackResolverSource (CURSE_EATER
	/ GRAVE_GIANT / MIMIC_BLADE / REANIMATOR, read from the prefabs), or an
	active RELIC_GRAVE_CURSE override (a side's flag arms it for the OPPOSITE
	side's curse). Every buff write path is a no-op for a masked card —
	ApplyAttackCore returns before stats and events, ModifyAttack /
	ModifyAttackThisRound return — and the friendly giver pools (all
	AttackGiverEffect in the 4.0 pool) pre-exclude it, so a grant never lands
	on it."""
	if card.attack_snapshot is not None \
			or card.cid in ATTACK_RESOLVER_CARDS_40:
		return True
	if card.cid == CURSE_TOKEN_CID:
		for side in ('A', 'B'):
			if side != card.owner and state.passive_flags.get(
					'grave_curse', {}).get(side):
				return True
	return False


def attack_now_40(state, card, _resolving=None, _cache=None):
	"""CardScript.GetAttack() as ANY reader sees it at this moment (backlog A6).

	A rule-defined attack resolves on every read, not only on the carrier's
	own reveal: Unity AttackResolverSource recomputes its terms on every
	GetAttack() call, and every reader goes through it — the carrier's attack
	(AttackEffect.AttackTimes), the strongest / weakest attack selectors
	(CardScript.FindCardWithExtremeAttack), the revive-by-attack sort
	(ReviveSortBy.MaxAttack), the grave robber's hold (revived.GetAttack()).
	CURSE_EATER = enemy curses' attack total (EnemyNegativeTotal), GRAVE_GIANT
	= friendly cards in the graveyard (GraveyardFriendlyCount), MIMIC_BLADE =
	highest attack among its side's other cards (FriendlyHighest), and
	REANIMATOR = friendly revives this round (RevivedFriendlyThisRoundCount,
	wired to its prefab since backlog A22). Re-entrancy (two MIMIC_BLADE
	reading each other) falls back to the plain read, like
	CardScript.GetAttack()'s reentrancy guard. The lookup cache lives for ONE
	outermost read: with many MIMIC_BLADEs on one side, a fresh walk for
	every read enumerates every path through the rest of the side (the 12x
	pressure deck). Each card resolves at most once per read; nothing is
	reused across reads because the board changes between them. Every other
	card is its plain read (Card40.atk). The resolved value is also cached on
	the card, so a stateless Card40.atk read between two resolutions still
	shows the latest one."""
	if _cache is None:
		_cache = {}
	if _resolving is None:
		_resolving = set()
	key = id(card)
	if key in _resolving:
		return max(0, card.printed_atk + card.enhance_total
				   + card.atk_mod_round)
	if key in _cache:
		return _cache[key]
	cid = card.cid
	if cid == 'CURSE_EATER':
		value = sum(c.atk for c in deck_pool_40(state, card)
					if c.cid == CURSE_TOKEN_CID and c.owner == opp(card.owner))
	elif cid == 'GRAVE_GIANT':
		value = sum(1 for c in graveyard_cards(state) if c.owner == card.owner)
	elif cid == 'MIMIC_BLADE':
		_resolving.add(key)
		try:
			value = max((attack_now_40(state, c, _resolving, _cache) for c in
						 faction_filter(deck_pool_40(state, card), card.owner)
						 if c is not card), default=0)
		finally:
			_resolving.discard(key)
	elif cid == 'REANIMATOR':
		value = state.revived_friendly_this_round[card.owner]
	else:
		value = card.atk
		_cache[key] = value
		return value
	value = max(0, value)
	card.resolved_atk = value
	_cache[key] = value
	return value


def give_enhance_40(state, card, amount, source=None):
	"""强化N: permanent +N via the enhance ledger (Unity attackGrowth);
	tracks the 【被强化】 predicate. A masked target is immune
	(EffectScript.ApplyAttackCore, backlog A6): no ledger write, no stats,
	no events."""
	if amount <= 0:
		return card
	if attack_masked_40(state, card):
		return card
	card.enhance_total += amount
	state.bus.fire('enhanced', {'card': card, 'amount': amount,
								'source': source})
	return card


def place_passives_40(state):
	"""Force every passive to the graveyard side right under the start card.

	Glossary 被动: after each shuffle passives sit 起始卡之后（墓地侧）,
	never revealed, never moved. Called after every shuffle.
	"""
	passives = [c for c in state.deck if c.is_passive]
	for p in passives:
		_remove_from_deck(state, p)
	for p in passives:
		state.deck.insert(state.start_card_index, p)
		state.start_card_index += 1
	return passives


def shuffle_round_40(state, rng):
	"""Round boundary (Start Card AlwaysBottom config, 2026-09-08): every
	non-start card is shuffled and the start card returns to the bottom
	(index 0), so each round reveals every card exactly once. The graveyard
	is the waiting area for the next pass, not a dead zone. Passives are
	re-forced below the start card (glossary 被动)."""
	state.bus.fire('round_end', {'round': state.round_num})
	start_card = state.deck[state.start_card_index]
	others = [c for c in state.deck if c is not start_card]
	# Engine order (StartCardShuffleEffect): round index += 1, then
	# CheckFatigueNAddFatigue (new index > threshold), then the shuffle. The
	# pre-increment round_num is the round that just ended (0 at the opening
	# shuffle), so the engine's new index at this boundary is round_num + 1.
	if (state.overtime_round_threshold > 0
			and state.round_num + 1 > state.overtime_round_threshold):
		others = list(reversed(_fatigue_cards_40(state))) + others
	rng.shuffle(others)
	state.deck = [start_card] + others
	state.start_card_index = 0
	place_passives_40(state)
	state.round_num += 1
	# HandleNewRoundStart mirror: the round boundary clears the per-round
	# reveal counter and the force-clear flag, so capped effects resume.
	state.reveals_this_round = 0
	state.round_force_clear = False
	for card in state.deck:
		card.atk_mod_round = 0
		card.attack_times_mod_round = 0
	for side in ('A', 'B'):
		state.exiled_friendly_this_round[side] = 0
		state.cards_buried_this_round[side] = 0
		state.friendly_buried_by_this_round[side] = 0
		state.revived_friendly_this_round[side] = 0
	state.bus.fire('round_start', {'round': state.round_num})
	state.bus.fire('after_shuffle', {'round': state.round_num})


def resolve_attack_40(state, attacker, target_state_owner=None, terms=None,
					  times=None, force_dry_swing=False):
	"""Unified attack resolution (mirrors the single-entry idea of Unity
	AttackResolverSource).

	terms: list of ('self_atk',) | ('fixed', n); default [('self_atk',)].
	times: number of segments; default attacker.attack_times.
	force_dry_swing: GRAVE_ROBBER miss — swing exactly ONE dry-swing segment
	even when total_per_hit > 0 (user ruling 2026-12-26, plan
	plans/plan-zero-attack-dry-swing-2026-09-14.md).

	2026-12-26 dry-swing ruling (mirrors AttackEffect.AttackTimes): only
	exiled or times <= 0 (without force_dry_swing) no-ops. A segment whose
	ComputeTotalDamage() (total_per_hit) is <= 0 dry-swings: 0 damage (never
	heals on negative totals), no blood-pact conversion, still raises the
	'attack' event with total=0, actual=0 and captures its dry-swing Attack
	request in Unity. total_per_hit is recomputed per segment because attack
	reactions in segment N can change the attack read in segment N+1.
	"""
	if attacker.exiled:
		return 0
	if terms is None:
		terms = [('self_atk',)]
	for term in terms:
		if term[0] not in ('self_atk', 'fixed'):
			state._trip(f'unknown attack term {term!r}')
			return 0
	if times is None:
		times = attacker.attack_times
	if force_dry_swing:
		times = 1
	if times <= 0:
		return 0
	target = target_state_owner or opp(attacker.owner)
	# A18 (AttackSelfTimes): the attacker's own owner is the target for
	# self-attacks (JU_ON curse, fatigue token); the payload marks them so
	# friendly-only reactors and the blood-pact converter can opt out.
	is_self = target_state_owner is not None and \
		target_state_owner == attacker.owner
	blood_pact = state.passive_flags.get('blood_pact', {}).get(
		attacker.owner, 0)
	segments = times
	total = 0
	for segment in range(segments):
		total_per_hit = 0
		for term in terms:
			if term[0] == 'self_atk':
				# read live: a rule-defined attack (CURSE_EATER / GRAVE_GIANT /
				# MIMIC_BLADE / REANIMATOR) resolves at the attack, whatever
				# made it attack (attack_now_40, backlog A6)
				atk = attack_now_40(state, attacker)
				# RELIC_GRAVE_LORD (R): graveyard creatures atk +1 aura
				# (CardScript.GetGraveCreatureAttackAura). GetAttack() adds it on
				# the plain and resolver branches only — a snapshot hold
				# (GRAVE_ROBBER) returns the held value as is.
				if (attacker.is_creature and attacker.attack_snapshot is None
						and attacker in state.deck
						and is_in_graveyard_40(state, attacker)):
					atk += state.passive_flags.get('grave_lord', {}).get(
						attacker.owner, 0)
				if attacker.cid == CURSE_TOKEN_CID:
					# RELIC_GRAVE_CURSE (R): enemy curse atk = passive owner's
					# graveyard card count (set-override).
					for side in ('A', 'B'):
						if side != attacker.owner and \
								state.passive_flags.get('grave_curse', {}).get(side):
							atk = sum(1 for c in graveyard_cards(state)
									  if c.owner == side)
							break
				total_per_hit += atk
			elif term[0] == 'fixed':
				total_per_hit += term[1]
		is_dry_swing = force_dry_swing or total_per_hit <= 0
		actual = 0
		if not is_dry_swing:
			if blood_pact and not is_self:
				# RELIC_BLOOD_PACT (R): attacks deal no damage; each segment
				# enhances the attacker's enemy curse by the same amount.
				# Self-damage is excluded: AttackSelfTimes calls DecreaseMyHp
				# directly, so BloodPactConvertsDamage never sees it (A18).
				verb_enhance_enemy_curse(state, attacker, total_per_hit)
			else:
				if state.hp.get(target) is not None:
					# HPAlterEffect.ProcessDamage: clamp at 0; the HP actually
					# lost is what the per-card stats record. The damage events
					# still carry the nominal amount.
					before = state.hp[target]
					state.hp[target] = max(0, before - total_per_hit)
					actual = before - state.hp[target]
				else:
					actual = total_per_hit  # no-HP runs keep the nominal ledger
				state.damage_dealt[target] += actual
			total += total_per_hit
		# 2026-09-05 ruling: attack events fire PER SEGMENT (攻击xN -> N
		# reaction windows), and 2026-12-26 dry-swing ruling: dry-swing
		# segments raise the same attack events with total=0, actual=0.
		state.bus.fire('attack', {'attacker': attacker,
								  'target_owner': target,
								  'total': 0 if is_dry_swing else total_per_hit,
								  'actual': actual,
								  'self': is_self,
								  'segment': segment + 1, 'segments': segments})
	return total

def check_invariants_40(state):
	"""Return a list of zone-invariant violations (empty list = healthy)."""
	violations = []
	seen_ids = set()
	for idx, card in enumerate(state.deck):
		if card.id in seen_ids:
			violations.append(f'duplicate card id {card.id} ({card.cid})')
		seen_ids.add(card.id)
		if card.is_start and idx != state.start_card_index:
			violations.append(f'start card at {idx}, '
							  f'expected {state.start_card_index}')
		if card.echo_bounce and idx < state.start_card_index:
			violations.append(f'echo card {card.cid} inside graveyard')
		if card.is_passive and idx >= state.start_card_index:
			violations.append(f'passive {card.cid} outside graveyard side')
	if state.start_card_index >= len(state.deck):
		violations.append('start_card_index out of range')
	return violations


def selftest_40():
	"""Step 2 acceptance: exercise zones/invariants/attack with real cards."""
	import random as _random
	rng = _random.Random(40)
	state = GameState40(hp_max=25)
	setup_start_card_40(state, Card40('START', 'N', is_start=True))
	deck_cids = [
		('A', 'GRAVE_FIST'), ('B', 'TWIN_STRIKER'),
		('A', 'SPIKE_SKELETON_4.0'),
		('A', 'WOKEN_BLADE'), ('B', 'JU_ON'), ('A', 'RIFT_ACOLYTE'),
		('B', 'GRAVE_DREDGER'), ('A', 'RELIC_CHAIN_BURIAL'),
		('B', 'CURSE_REVIVER'), ('A', 'RIFT_INSECT_4.0'),
	]
	for owner, cid in deck_cids:
		add_alive_40(state, build_card40(cid, owner), position='top')
	place_passives_40(state)  # deck assembly -> passive placement (pre-round)
	assert len(check_invariants_40(state)) == 0, 'setup invariants'
	passive = next(c for c in state.deck if c.is_passive)
	awakened = []
	state.bus.subscribe('awaken', lambda p: awakened.append(p['card'].cid))

	shuffle_round_40(state, rng)
	assert graveyard_cards(state) == [passive], 'passive placed under start'
	assert len(alive_cards(state)) == len(deck_cids) - 1, 'alive excludes passive'

	# Reveal & settle two cards (the reveal flow is NOT a burial), attack
	# entry included, then one real burial.
	fist = next(c for c in alive_cards(state) if c.cid == 'GRAVE_FIST')
	dmg = resolve_attack_40(state, fist)
	assert dmg == 4 and state.hp['B'] == 21, f'FIST attack {dmg}'
	burials_before = state.bus.fired['any_buried']
	settle_revealed_to_bottom_40(state, reveal_top_40(state))
	settle_revealed_to_bottom_40(state, reveal_top_40(state))
	assert state.bus.fired['any_buried'] == burials_before, \
		'reveal-to-bottom must not fire burial events'
	assert state.cards_buried_this_round == {'A': 0, 'B': 0}, \
		'reveal-to-bottom must not feed the burial counters'
	spike = next(c for c in state.deck if c.cid == 'SPIKE_SKELETON_4.0')
	if not is_in_graveyard_40(state, spike):
		bury_card_40(state, spike)
	assert is_in_graveyard_40(state, spike)
	assert state.bus.fired['any_buried'] == burials_before + 1, \
		'a real burial fires exactly one burial event'
	assert state.start_card_index == 4, \
		'graveyard = 2 settled + 1 buried + passive'

	# Revive pulls to top and fires awaken.
	revive_card_40(state, spike)
	assert awakened == ['SPIKE_SKELETON_4.0'] and not is_in_graveyard_40(state, spike)
	assert state.deck[-1] is spike, 'revived card at deck top'

	# Enhance + multi-term multi-hit attack: WOKEN (atk2,x1 -> +1, +fixed1, x2).
	woken = next(c for c in alive_cards(state) if c.cid == 'WOKEN_BLADE')
	enhanced_log = []
	state.bus.subscribe('enhanced', lambda p: enhanced_log.append(p['card'].cid))
	give_enhance_40(state, woken, 1)
	assert woken.atk == 3 and woken.is_enhanced and enhanced_log == ['WOKEN_BLADE']
	woken.attack_times_mod_round = 1  # 本回合 attack times +1
	dmg = resolve_attack_40(state, woken, terms=[('self_atk',), ('fixed', 1)])
	assert dmg == 2 * (3 + 1), f'multi-term damage {dmg}'

	# Echo bounce: revealed card returns to 起始卡前一格, never revivable.
	echoed = build_card40('TWIN_STRIKER', 'B')
	add_alive_40(state, echoed, position='top')
	assert reveal_top_40(state) is echoed
	echo_bounce_card_40(state, echoed)
	assert not is_in_graveyard_40(state, echoed)
	assert state.deck[state.start_card_index + 1] is echoed
	revive_card_40(state, echoed)  # guard must trip, not move
	assert state.divergence is not None

	assert len(check_invariants_40(state)) == 0, check_invariants_40(state)
	print('[sim4] selftest 40 PASS: zones/invariants/attack/echo/bus all ok')
	print(f"[sim4] events fired: {dict(state.bus.fired)}")


# ---------------------------------------------------------------------------
# 4.0 verb library (Step 3, Common-scope subset)
# Semantics: docs/4.0_Glossary.md (2026-08-28). Key rulings encoded here:
#   强化N: N is the AMOUNT; each clause picks ONE random target.
#   埋葬N[目标]: N is the quantity; omitted predicate = random pick
#   (no player choice points in combat).
#   Enhance-style pools mirror Unity StatusEffectGiverEffect.CollectFriendlyCards:
#   the WHOLE combined deck (any zone) plus the reveal-zone card.
#   Bury pools mirror Unity BuryEffect: the LIVE zone only (cards above the
#   Start Card) — never the reveal-zone card, graveyard cards or the source.
#   Reveal-to-bottom is a plain settle, not a burial (settle_revealed_to_bottom_40).
#   Revive pools are graveyard-side only (revive's source zone).
#   Empty target pool -> verb fizzles (returns empty / None), no crash.
# Deferred to the U/R batch: 弱化/置顶/延后/复制自身/攻击力翻倍/攻击力=X/
#   攻击次数+N/回响X/触发X的遗言/交换/让墓地友方攻击 and all RELIC_ extended
#   constructions. (回响 has its Step 2 primitive: echo_bounce_card_40.)
# ---------------------------------------------------------------------------
def pred_creature(c):
	return c.card_type == CARD_TYPE_CREATURE


def pred_phenomenon(c):
	# 现象 = CardType.None exactly (EffectCreatureFilter.Phenomenon): tokens
	# (RIFT / JU_ON) are neither 实体 nor 现象.
	return c.card_type == CARD_TYPE_NONE


def pred_enhanced(c):
	return c.is_enhanced


def pred_believer_tag(c):
	# 复活1张tag为[信徒]的友方卡: believers by identity or by Believer tag.
	return c.is_believer or 'Believer' in c.tags


def pred_curse(c):
	# 敌方诅咒 = the JU_ON token by identity (ReviveEffect typeIDFilter).
	return c.cid == CURSE_TOKEN_CID


def deck_pool_40(state, source=None):
	"""Whole combined deck plus the reveal-zone card (Unity pool semantics)."""
	pool = list(state.deck)
	if source is not None and source not in pool:
		pool.append(source)
	return pool


def faction_filter(cards, faction):
	if faction is None:
		return list(cards)
	return [c for c in cards if c.owner == faction]


def select_targets_40(state, pool, predicate, rng, count=1):
	candidates = [c for c in pool if predicate(c)]
	rng.shuffle(candidates)
	return candidates[:count]


def verb_attack(state, card, times=None, terms=None):
	"""攻击 / 攻击xN: N segments via the unified attack entry."""
	return resolve_attack_40(state, card, terms=terms, times=times)


def verb_enhance(state, source, amount, predicate, rng, faction=None):
	"""强化N[目标]: ONE random target gets +amount (N = amount, not count).
	The source itself is never a candidate, whatever zone it is in: every
	friendly giver in the 4.0 pool serializes includeSelf = 0, and
	StatusEffectGiverEffect.CollectFriendlyCards drops myCard on that flag
	(reveal-zone source included). Matters once a giver is itself a creature
	(2026-12-15 refresh made WAR_TRAINER / RIFT_PRIEST / CURSE_THIRST_SHAMAN
	creatures): without this it could spend the enhancement on itself.
	Buff-masked cards are not candidates either (AttackGiverEffect removes
	them from every friendly pool, backlog A6)."""
	pool = [c for c in faction_filter(deck_pool_40(state, source), faction)
			if c is not source and not attack_masked_40(state, c)]
	targets = select_targets_40(state, pool, predicate, rng, count=1)
	if not targets:
		return None
	give_enhance_40(state, targets[0], amount, source=source)
	return targets[0]


def bury_pool_40(state, source, faction):
	"""Live-zone pool shared by every BuryEffect entry (BuryMyCards /
	BuryTheirCards / the tag variants): cards above the Start Card only. The
	reveal-zone card, graveyard cards, passives and the source itself (4.0
	pool excludeSelf = on) are never bury targets."""
	return [c for c in alive_cards(state)
			if not c.is_passive and c is not source
			and (faction is None or c.owner == faction)]


def verb_bury_targets(state, source, predicate, rng, faction=None, count=1):
	"""埋葬N[目标]: bury N random matching cards (N = quantity) out of the
	live-zone pool; the batch moves first, then its events fire."""
	pool = bury_pool_40(state, source, faction)
	targets = select_targets_40(state, pool, predicate, rng, count=count)
	return bury_batch_40(state, targets, source)


def verb_bury_deck_top(state, source, count):
	"""埋葬卡组顶N卡 (BuryEffect.BuryNextXCards): walk down from the deck top
	(reveal-zone and passive sources) or from just below an in-deck source,
	stopping at the Start Card; skip passives; bury what was found as ONE
	batch. A grave card cannot dig the grave."""
	if count <= 0:
		return []
	if source in state.deck and not source.is_passive:
		if is_in_graveyard_40(state, source):
			return []
		idx = deck_index(state, source) - 1
	else:
		idx = len(state.deck) - 1
	walk = []
	while idx > state.start_card_index and len(walk) < count:
		card = state.deck[idx]
		if not card.is_passive and not card.is_start:
			walk.append(card)
		idx -= 1
	return bury_batch_40(state, walk, source)


def verb_bury_all_friendly_40(state, source):
	"""BuryAllMyCards (MASS_SACRIFICE): every live-zone friendly card in deck
	order, no shuffle, as ONE batch."""
	return bury_batch_40(state, bury_pool_40(state, source, source.owner),
						 source)


def verb_bury_extreme_attack_40(state, source, rng, faction, highest,
								creature_only=False):
	"""BuryCardWithMaxAttack / BuryCardWithMinAttack: ONE live-zone card of the
	target side with the extreme attack, ties broken randomly. The min picker
	allows 0-attack cards; SACRIFICE_WEAKEST narrows its pool to creatures."""
	pool = bury_pool_40(state, source, faction)
	if creature_only:
		pool = [c for c in pool if c.is_creature]
	target = select_extreme_40(pool, lambda c: attack_now_40(state, c), rng,
							   highest=highest)
	return bury_card_40(state, target, source) if target else None


def verb_give_min_attack_40(state, source, amount, rng, faction=None):
	"""AttackGiverEffect.GiveFriendlyCardWithMinAttack: ONE friendly CREATURE with
	the lowest attack (0 included) gets +amount. This pool is the WHOLE deck plus
	the reveal-zone card (graveyard included), never the source itself
	(includeSelf off) and never a buff-masked card (IgnoresAttackBuffs,
	backlog A6): a masked card would waste the grant, so the engine skips it
	and the grant lands on the next lowest."""
	pool = [c for c in faction_filter(deck_pool_40(state, source), faction)
			if c.is_creature and not c.is_passive and not c.is_start
			and c is not source and not attack_masked_40(state, c)]
	target = select_extreme_40(pool, lambda c: c.atk, rng, highest=False)
	if target is not None:
		give_enhance_40(state, target, amount, source=source)
	return target


def _revive_gate_slot_40(state, card, slot):
	"""Resolve the revive component a batch belongs to (backlog A8).

	Returns (slot name, oncePerRound). An explicit slot must exist on the
	card; without one the card must have exactly one revive component (the
	single-component cards infer it). An unknown slot or an ambiguous card
	trips — a typo in a handler must never open a gate silently."""
	comps = REVIVE_COMPONENTS_40.get(card.cid)
	if slot is not None:
		if comps is None or slot not in comps:
			state._trip(f'revive gate slot {card.cid}/{slot!r} is not a '
						f'revive component of that card')
			return None, 0
		return slot, comps[slot]
	if not comps:
		return None, 0
	if len(comps) != 1:
		state._trip(f'revive gate needs a slot: {card.cid} has '
					f'{sorted(comps)}')
		return None, 0
	only = next(iter(comps))
	return only, comps[only]


def revive_gate_open(state, card, slot=None):
	"""Mirror of Unity ReviveEffect.IsGateSpent for ONE component instance
	(read-only, no charge spent): lazy per-round stamp off state.round_num;
	True = charges still available. Ungated components are always open."""
	slot, n = _revive_gate_slot_40(state, card, slot)
	if not n:
		return True
	stamp = card.revive_gate.get(slot)
	if stamp is None or stamp[0] != state.round_num:
		stamp = card.revive_gate[slot] = [state.round_num, 0]
	return stamp[1] < n


def verb_revive(state, source, predicate, rng, faction=None, count=1,
				slot=None):
	"""复活N[目标]: graveyard-side pool only (passives excluded — they are
	immovable and non-revivable); fires awaken per card.
	Per-round gate per COMPONENT (ReviveEffect.oncePerRound, instance field
	_oncePerRoundSuccesses; backlog A8): a spent gate fizzles the whole batch
	up front; the charge is spent ONCE per batch that revives at least one
	card (Unity ReviveChosenCards), empty-grave fizzles keep it. `slot` is
	the component's child GO name — required for a card whose several revive
	components are not gated alike (CURSE_SUMMONER / NECROMANCER), inferred
	for single-component cards."""
	gate_slot, gate_n = _revive_gate_slot_40(state, source, slot)
	if gate_n and not revive_gate_open(state, source, gate_slot):
		return []
	pool = [c for c in graveyard_cards(state) if not c.is_passive]
	pool = faction_filter(pool, faction)
	targets = select_targets_40(state, pool, predicate, rng, count=count)
	for t in targets:
		revive_card_40(state, t, source=source)
		if t.owner == source.owner:
			state.revived_friendly_this_round[source.owner] += 1
	if targets and gate_n:
		source.revive_gate[gate_slot][1] += 1
	return targets


def spawn_to_graveyard_40(state, card, creator=None):
	"""Generated cards (believers, curses) enter at the deck BOTTOM
	(graveyard side) — Unity CurseEffect reads the new card back from
	combinedDeckZone[0]. They wait for the next shuffle (never revealed
	this round). No burial event fires: generation is not 埋葬.

	Engine parity (2026-12-07 fidelity fix 4): the payload carries the
	creator so stats can attribute generation (Unity RegisterGeneratedCard
	credits the creator's CardsGenerated).

	Fidelity fix 5 (2026-12-07): generated cards ALSO register their
	reveal/burial/awaken triggers (register_card_triggers_40, same as setup
	deck cards) — Unity attaches the same listeners for generated cards via
	CombatFuncs. Before this, generated believers/curses never triggered
	their own effects (a believer's 复活1友方 was inert)."""
	# Blowout guards (SPAWN_BLOWOUT_40, sim-only): after a blowout every
	# spawn is dropped; the cumulative backstop also catches many small
	# spawns (e.g. one believer per reveal) reaching the cap without any
	# single huge request.
	if state.forced_draw == 'blowout':
		return card
	if state.spawned_total >= SPAWN_BLOWOUT_40:
		_blowout_40(state, f'spawn_to_graveyard spawned_total='
					f'{state.spawned_total} cid={card.cid} creator='
					f'{creator.cid if creator else None}')
		return card
	state.deck.insert(0, card)
	state.start_card_index += 1
	state.spawned_total += 1
	register_card_triggers_40(state, card)
	state.bus.fire('card_generated', {'card': card, 'creator': creator})
	return card


def _fatigue_cards_40(state):
	"""New fatigue cards for both sides (session owner first), triggers
	registered. No card_generated event and no spawned_total: the engine's
	AddFatigueCards never calls RegisterGeneratedCard."""
	cards = []
	for side in ('A', 'B'):
		for _ in range(max(state.fatigue_amount, 0)):
			card = build_card40(FATIGUE_TOKEN_CID, side)
			state.fatigue_added[side] += 1
			register_card_triggers_40(state, card)
			cards.append(card)
	return cards


def check_fatigue_by_reveals_40(state):
	"""CombatManager.CheckFatigueByRevealCount: fires exactly when the total
	reveal count (Start Card included) equals the threshold. Each card goes to
	deck index 0, owner's first, so the enemy's ends up lowest; they sit below
	the Start Card and wait for the next shuffle."""
	if (state.fatigue_reveal_threshold > 0
			and state.total_reveals == state.fatigue_reveal_threshold):
		for card in _fatigue_cards_40(state):
			state.deck.insert(0, card)
			state.start_card_index += 1


def _blowout_40(state, reason):
	"""Sim-only spawn blowout stop (SPAWN_BLOWOUT_40): trips divergence AND
	marks the combat as a forced draw so the drivers return at once instead
	of growing the deck without bound."""
	state._trip('blowout: ' + reason)
	if state.forced_draw is None:
		state.forced_draw = 'blowout'


def verb_spawn_believer(state, owner, count, source=None):
	"""生成N信徒: N RIFT tokens, graveyard-side entry (spawn_to_graveyard).
	source = the spawning card (generation creator attribution).

	Sim-only blowout guard (SPAWN_BLOWOUT_40): the engine has no in-combat
	spawn cap (the Infinity Gate blocks such decks before serving), but a
	handler can request millions of spawns here, so detect and stop."""
	if count > SPAWN_BLOWOUT_40 - state.spawned_total:
		_blowout_40(state, f'verb_spawn_believer count={count} '
					f'source={source.cid if source else None} '
					f'(spawned_total={state.spawned_total})')
		return []
	spawned = []
	for _ in range(count):
		token = build_card40(BELIEVER_TOKEN_CID, owner)
		spawn_to_graveyard_40(state, token, creator=source)
		spawned.append(token)
	return spawned


def verb_enhance_enemy_curse(state, source, amount):
	"""强化敌方诅咒 (curse-axis entry point, user ruling 2026-09-09).

	The enemy deck holds AT MOST ONE JU_ON, and a curse exists only because
	a curse-enhancing card created it: if absent, spawn one (graveyard-side
	entry); then enhance it (+amount) wherever it sits (graveyard included).
	Exiled curses count as gone — a new one may be created.
	"""
	enemy = opp(source.owner)
	curses = [c for c in state.deck
			  if c.cid == CURSE_TOKEN_CID and c.owner == enemy]
	if curses:
		target = curses[0]
	else:
		target = build_card40(CURSE_TOKEN_CID, enemy)
		spawn_to_graveyard_40(state, target, creator=source)
	give_enhance_40(state, target, amount, source=source)
	return target


def verb_exile(state, source, card):
	"""放逐: remove from the game; loses all granted effects (modeled as
	exiled flag; revival pool never sees exiled cards)."""
	return exile_card_40(state, card)


def verb_hold_attack_40(state, card, value):
	"""攻击力变为X (GraveRobberEffect.ReviveStrongestEnemyAndSnapshot): hold
	the value on the card (CardScript.attackSnapshotValue) and erase the
	ledger residue — attackGrowth and the round slot. From here on the card is
	buff-masked: the hold replaces its attack identity and no grant lands on
	it (backlog A6)."""
	card.attack_snapshot = max(0, value)
	card.enhance_total = 0
	card.atk_mod_round = 0
	return card


def verb_double_attack(state, card):
	"""攻击力翻倍: permanent; counts as enhancement (被强化)."""
	return give_enhance_40(state, card, card.atk, source=card)


def verb_add_attack_times(state, card, n, permanent=True):
	"""攻击次数+N: 带「本回合」→ round slot; 无限定 → permanent base."""
	if permanent:
		card.attack_times_base += n
	else:
		card.attack_times_mod_round += n
	return card


def verb_weaken_all_creatures(state, n=1):
	"""所有生物本回合攻击力-N: round slot (本回合限定), both sides. A
	buff-masked creature is immune (CardScript.ModifyAttackThisRound,
	backlog A6)."""
	for c in state.deck:
		if c.is_creature and not attack_masked_40(state, c):
			c.atk_mod_round -= n


def verb_copy_self(state, card):
	"""复制自身: a fresh-base copy of this card, graveyard-side entry
	(generation rule, user ruling 2026-09-09)."""
	copy = build_card40(card.cid, card.owner)
	spawn_to_graveyard_40(state, copy, creator=card)
	return copy


def verb_trigger_deathrattle(state, target):
	"""触发X的遗言: target stays where it is, no burial event fires; only the
	target's own deathrattle container runs (Unity DeathrattleTriggerEffect
	calls storage.onMeBuried.RaiseSpecific(card) — no onAnyCardBuried, so
	burial reactions like DEATHBED_GRANT do not react). Bounded by the chain
	guard alone — the engine has no per-round trigger gate: the 'me_buried'
	entry shares its handler object with the card's 'any_buried' entry
	(register_card_triggers_40), so the guard key (card.id, id(handler))
	counts a real burial and a trigger of the same card inside one chain
	generation as ONE invocation."""
	if target.is_passive or target.exiled:
		return False
	h = HANDLERS_40.get(target.cid, {})
	if not h.get('on_buried'):
		return False
	state.bus.fire('me_buried', {'card': target})
	return True


def verb_grave_attack(state, target):
	"""让墓地X攻击: the card stays in the graveyard and resolves one attack
	(attack events fire as usual)."""
	return resolve_attack_40(state, target)


def pred_deathrattle_tag(c):
	return 'DeathRattle' in c.tags


def select_extreme_40(pool, key, rng, highest=True):
	"""攻击力最高/最低/攻击次数最多 selectors; random among ties
	(no player choice points in combat)."""
	candidates = list(pool)
	if not candidates:
		return None
	rng.shuffle(candidates)
	best = (max if highest else min)(candidates, key=key)
	ties = [c for c in candidates if key(c) == key(best)]
	return rng.choice(ties)


def selftest_verbs_40():
	"""Step 3 acceptance: exercise every Common-scope verb with real cards."""
	import random as _random
	rng = _random.Random(340)
	state = GameState40(hp_max=25)
	setup_start_card_40(state, Card40('START', 'N', is_start=True))

	# Side A: three creatures + one phenomenon; side B: curse + creature.
	# (SPIRIT_CALLER, not WAR_TRAINER: the 2026-12-15 card refresh turned
	# WAR_TRAINER into a 1-attack creature.)
	a_cards = [build_card40(cid, 'A') for cid in
			   ('BLACKSMITH_4.0', 'LAST_GIFT', 'BEAST_REVIVER', 'SPIRIT_CALLER')]
	b_cards = [build_card40(cid, 'B') for cid in ('JU_ON', 'TWIN_STRIKER')]
	for card in a_cards + b_cards:
		add_alive_40(state, card, position='top')
	blacksmith = a_cards[0]
	base_atk = {c.cid: c.atk for c in a_cards}

	# 强化N semantics: N is amount, ONE random friendly creature target —
	# never the giver itself (includeSelf = 0 across the 4.0 pool).
	target = verb_enhance(state, blacksmith, 1, pred_creature, rng,
						  faction='A')
	assert target is not None and target.card_type == CARD_TYPE_CREATURE
	assert target is not blacksmith, 'a giver never enhances itself'
	assert target.atk == base_atk[target.cid] + 1, (target.cid, target.atk)
	assert target.is_enhanced and target.enhance_total == 1
	enhanced_creature = target

	# 敌方诅咒强化: curse (any zone) gets +amount.
	curse = b_cards[0]
	bury_card_40(state, curse)  # curses live in the graveyard after revealing
	got = verb_enhance(state, blacksmith, 2, pred_curse, rng, faction='B')
	assert got is curse and curse.atk == 2 and curse.is_enhanced

	# 埋葬卡组顶N卡: top 3 unrevealed buried without reveal triggers. The
	# source is a revealed card (outside the deck) like every in-game caller;
	# an in-deck source would walk down from just below itself instead.
	reveals_before = sum(c.reveal_count for c in state.deck)
	buried = verb_bury_deck_top(state, build_card40('GRAVE_DREDGER', 'A'), 3)
	assert len(buried) == 3
	assert all(is_in_graveyard_40(state, c) for c in buried)
	assert sum(c.reveal_count for c in state.deck) == reveals_before
	assert state.bus.fired['any_buried'] >= 3

	# 埋葬N[目标]: one random LIVE-ZONE friendly card buried — grave cards
	# and the source itself are never bury targets.
	grave_before = set(map(id, graveyard_cards(state)))
	more = verb_bury_targets(state, blacksmith, lambda c: True, rng,
							 faction='A', count=1)
	assert len(more) == 1 and is_in_graveyard_40(state, more[0])
	assert id(more[0]) not in grave_before and more[0] is not blacksmith

	# 复活N predicates against the now-populated graveyard.
	# creature: BEAST_REVIVER-style
	got = verb_revive(state, blacksmith, pred_creature, rng, faction='A')
	assert len(got) == 1 and got[0].card_type == CARD_TYPE_CREATURE
	assert not is_in_graveyard_40(state, got[0])
	assert state.deck[-1] is got[0], 'revive lands on deck top'
	# phenomenon: SPIRIT_CALLER-style (tokens are NOT phenomena)
	got = verb_revive(state, blacksmith, pred_phenomenon, rng, faction='A')
	assert len(got) == 1 and got[0].card_type == CARD_TYPE_NONE
	# enhanced creature: ELITE_REVIVER-style (bury the enhanced one first)
	bury_card_40(state, enhanced_creature)
	got = verb_revive(state, blacksmith,
					  lambda c: pred_creature(c) and pred_enhanced(c),
					  rng, faction='A')
	assert len(got) == 1 and got[0] is enhanced_creature
	# enemy curse: CURSE_REVIVER-style
	got = verb_revive(state, blacksmith, pred_curse, rng, faction='B')
	assert len(got) == 1 and got[0] is curse
	# fizzle on empty pool (复活: 空墓地则失效)
	assert verb_revive(state, blacksmith, pred_curse, rng,
					   faction='B') == []

	# 生成N信徒: RIFT tokens join alive zone bottom with Believer identity.
	spawned = verb_spawn_believer(state, 'A', 2)
	assert len(spawned) == 2
	assert all(c.is_believer and c.cid == 'RIFT' for c in spawned)
	assert all(c in graveyard_cards(state) for c in spawned)
	# tag为[信徒] revival pool matches tokens by identity.
	got = verb_revive(state, blacksmith, pred_believer_tag, rng, faction='A')
	assert len(got) == 1 and got[0] in spawned

	# 放逐: exiled card leaves the deck for good.
	victim = verb_bury_targets(state, blacksmith, lambda c: c.owner == 'B',
							   rng, faction='B', count=1)
	assert len(victim) == 1
	verb_exile(state, blacksmith, victim[0])
	assert victim[0].exiled and victim[0] not in state.deck

	# 攻击 via verb: GRAVE_PUNCH keeps its engine-side x2 (2026-10-06 ruling:
	# the ATK badge carries the segment count; prefab extraAttackTimes = 1).
	punch = build_card40('GRAVE_PUNCH_4.0', 'A')
	add_alive_40(state, punch, position='top')
	assert punch.attack_times == 2
	dmg = verb_attack(state, punch)
	assert dmg == 4 and state.hp['B'] == 25 - 4, f'attack {dmg}'

	# U verbs: the 2026-12-06 read floor on a plain ledger (weaken),
	# round-clear, copy-self, attack_times permanent vs 本回合. (The old
	# set_attack / signed-ledger checks ran on MIMIC_BLADE; they went with
	# backlog A6 — a resolver card never takes a ledger write, see the mask
	# block at the end of this selftest.)
	r2 = random.Random(999)
	state2 = GameState40(hp_max=None)
	setup_start_card_40(state2, Card40('START', 'N', is_start=True))
	robot = build_card40('EXILE_BERSERKER', 'A')  # creature, printed 1
	add_alive_40(state2, robot, position='top')
	verb_weaken_all_creatures(state2, 1)
	# 2026-12-06 floor parity: the read floors at 0, the round ledger keeps the raw -1.
	assert robot.atk == 0 and robot.atk_mod_round == -1 and not robot.is_enhanced, 'weaken hits round slot'
	shuffle_round_40(state2, r2)
	assert robot.atk == 1 and robot.atk_mod_round == 0, '本回合 cleared'
	verb_double_attack(state2, robot)
	assert robot.atk == 2 and robot.enhance_total == 1, '翻倍 as enhancement'
	verb_add_attack_times(state2, robot, 1, permanent=True)
	verb_add_attack_times(state2, robot, 2, permanent=False)
	assert robot.attack_times == 4
	shuffle_round_40(state2, r2)
	assert robot.attack_times == 2 and robot.attack_times_base == 2
	copied = verb_copy_self(state2, robot)
	assert copied.cid == robot.cid and copied in graveyard_cards(state2)
	assert copied.atk == 1 and copied.enhance_total == 0, 'copy is fresh-base'
	assert copied.id != robot.id

	# --- Burial parity (sim4 backlog step 1, 2026-12-13): BuryEffect pools,
	# counters, batch order, the two cost-gated / token predicates. ---
	s3 = GameState40(hp_max=25)
	setup_start_card_40(s3, Card40('START', 'N', is_start=True))
	src = build_card40('SACRIFICE_WEAKEST', 'A')  # revealed: outside the deck
	src.printed_atk = 1
	a_strong = build_card40('BLACKSMITH_4.0', 'A')
	a_strong.printed_atk = 3
	a_zero = build_card40('SPIRIT_CALLER', 'A')  # phenomenon, atk 0
	b_mid = build_card40('TWIN_STRIKER', 'B')
	b_mid.printed_atk = 5
	x1 = build_card40('HEXER', 'A')  # live top two: batch fodder
	x1.printed_atk = 4
	x2 = build_card40('ELITE_REVIVER', 'A')
	x2.printed_atk = 4
	for c in (a_zero, b_mid, a_strong, x1, x2):  # bottom -> top
		add_alive_40(s3, c, position='top')
	a_grave = build_card40('LAST_GIFT', 'A')  # parked in the graveyard
	a_grave.printed_atk = 2
	b_grave = build_card40('GRAVE_DREDGER', 'B')
	b_grave.printed_atk = 9
	for c in (a_grave, b_grave):
		s3.deck.insert(0, c)
		s3.start_card_index += 1

	# Extreme pickers read the LIVE zone only; the min picker is creature-only
	# (SACRIFICE_WEAKEST) and allows 0-attack cards.
	assert verb_bury_extreme_attack_40(s3, src, rng, 'B',
									   highest=True) is b_mid
	assert s3.deck[0] is b_mid and s3.deck.index(b_grave) == 1, \
		'grave card must not be picked (its index only shifts by the insert)'
	assert verb_bury_extreme_attack_40(s3, src, rng, 'A',
									   highest=False, creature_only=True) is a_strong
	assert s3.deck[0] is a_strong and s3.deck.index(a_grave) == 3
	# Counters: victim-side per victim; causer-side for friendly victims.
	assert s3.cards_buried_this_round == {'A': 1, 'B': 1}
	assert s3.friendly_buried_by_this_round == {'A': 1, 'B': 0}
	bury_card_40(s3, a_zero, source=src)  # friendly phenomenon
	assert s3.cards_buried_this_round == {'A': 2, 'B': 1}
	assert s3.friendly_buried_by_this_round == {'A': 2, 'B': 0}
	# The min-attack BOOST pool is the whole deck + reveal card (graveyard
	# included), creature-only, source excluded: lowest friendly creature
	# attack is the grave card (2), not the source (1).
	assert verb_give_min_attack_40(s3, src, 1, rng, faction='A') is a_grave
	assert a_grave.atk == 3
	# 0-attack creatures are eligible for both min-attack pickers; phenomena stay out.
	s3b = GameState40(hp_max=25)
	setup_start_card_40(s3b, Card40('START', 'N', is_start=True))
	zero_creature = build_card40('TWIN_STRIKER', 'A')
	zero_creature.printed_atk = 0
	zero_phenom = build_card40('SPIRIT_CALLER', 'A')  # phenomenon, atk 0
	add_alive_40(s3b, zero_phenom, position='top')
	add_alive_40(s3b, zero_creature, position='top')
	relic_src = build_card40('RELIC_TRAINER', 'A')
	assert verb_give_min_attack_40(s3b, relic_src, 1, rng, faction='A') is zero_creature
	assert zero_creature.atk == 1
	assert verb_bury_extreme_attack_40(s3b, relic_src, rng, 'A',
									   highest=False, creature_only=True) is zero_creature
	assert is_in_graveyard_40(s3b, zero_creature)
	# A card outside the deck (the reveal-zone card) is never buried.
	deck_snapshot = list(s3.deck)
	assert bury_card_40(s3, src, source=src) is None
	assert s3.deck == deck_snapshot
	# A batch moves first, then announces: at the first event every member
	# is already in the graveyard.
	seen = []
	s3.bus.subscribe('any_buried', lambda p: seen.append(
		sum(1 for c in (x1, x2) if is_in_graveyard_40(s3, c))))
	assert verb_bury_deck_top(s3, src, 2) == [x2, x1]
	assert seen == [2, 2], f'batch must move before announcing: {seen}'
	# BuryNextXCards: a grave source cannot dig the grave; an in-deck source
	# walks down from just below itself and stops at the Start Card.
	assert verb_bury_deck_top(s3, a_grave, 1) == []
	y1 = build_card40('RIFT_INSECT_4.0', 'A')
	y2 = build_card40('RIFT_ACOLYTE', 'A')
	for c in (y1, y2):
		add_alive_40(s3, c, position='top')
	assert verb_bury_deck_top(s3, y2, 5) == [y1]

	# MASS_SACRIFICE: one believer per card that actually moved; the source
	# is never buried.
	s4 = GameState40(hp_max=25)
	setup_start_card_40(s4, Card40('START', 'N', is_start=True))
	mine = [build_card40('GRAVE_FIST', 'A') for _ in range(3)]
	theirs = [build_card40('TWIN_STRIKER', 'B') for _ in range(2)]
	for c in mine + theirs:
		add_alive_40(s4, c, position='top')
	sac = build_card40('MASS_SACRIFICE', 'A')
	_mass_sacrifice_reveal(s4, sac)
	assert all(is_in_graveyard_40(s4, c) for c in mine)
	assert not any(is_in_graveyard_40(s4, c) for c in theirs)
	assert sac not in s4.deck
	assert sum(1 for c in graveyard_cards(s4) if c.is_believer) == 3

	# RIFT_GUIDE_4.0 cost: no friendly believer -> the WHOLE container stays
	# inert (no exile, no burial); otherwise exile 1 + bury 2 enemy phenomena.
	s5 = GameState40(hp_max=25)
	setup_start_card_40(s5, Card40('START', 'N', is_start=True))
	phenomena = [build_card40(cid, 'B') for cid in
				 ('SPIRIT_CALLER', 'SACRIFICE_WEAKEST', 'GRAVE_HEXER')]
	foe_creature = build_card40('TWIN_STRIKER', 'B')
	friend = build_card40('RIFT_INSECT_4.0', 'A')
	for c in phenomena + [foe_creature, friend]:
		add_alive_40(s5, c, position='top')
	guide = build_card40('RIFT_GUIDE_4.0', 'A')
	snapshot = list(s5.deck)
	_rift_guide_reveal(s5, guide)
	assert s5.deck == snapshot and not friend.exiled, \
		'no-believer cost must leave the container inert'
	rift = build_card40('RIFT', 'A')
	add_alive_40(s5, rift, position='top')
	_rift_guide_reveal(s5, guide)
	assert rift.exiled and rift not in s5.deck
	assert sum(1 for c in phenomena if is_in_graveyard_40(s5, c)) == 2
	assert not is_in_graveyard_40(s5, foe_creature), 'creature is no phenomenon'
	# Tokens are neither 实体 nor 现象; the curse predicate is identity-based.
	assert not pred_phenomenon(rift) and not pred_creature(rift)
	ju_on = build_card40('JU_ON', 'B')
	assert not pred_phenomenon(ju_on) and pred_curse(ju_on)
	assert pred_phenomenon(build_card40('SPIRIT_CALLER', 'A'))
	assert not pred_curse(rift)

	# --- 2026-12-15 card refresh: WAR_TRAINER / RIFT_PRIEST /
	# CURSE_THIRST_SHAMAN_4.0 are CREATURES now (printed attack 1) and kept
	# their wiring — no attack container — so they read as creatures, never
	# deal damage on reveal, and never spend the enhancement on themselves
	# (includeSelf = 0 on every 4.0 friendly giver). ---
	for cid in ('WAR_TRAINER', 'RIFT_PRIEST', 'CURSE_THIRST_SHAMAN_4.0'):
		assert pred_creature(build_card40(cid, 'A')), cid
	sr = GameState40(hp_max=25)
	setup_start_card_40(sr, Card40('START', 'N', is_start=True))
	trainer_r = add_alive_40(sr, build_card40('WAR_TRAINER', 'A'), position='top')
	register_card_triggers_40(sr, trainer_r)
	settle_revealed_to_bottom_40(sr, reveal_top_40(sr))
	assert sr.hp == {'A': 25, 'B': 25}, 'no attack container: no reveal damage'
	assert sr.bus.fired['attack'] == 0, sr.bus.fired
	assert trainer_r.enhance_total == 0, 'alone: a giver never enhances itself'
	# Sole other candidate, so the pick is not left to the rng.
	striker_r = add_alive_40(sr, build_card40('TWIN_STRIKER', 'A'), position='top')
	register_card_triggers_40(sr, striker_r)
	sr.deck.remove(trainer_r)
	sr.deck.append(trainer_r)  # back on top for a second reveal
	settle_revealed_to_bottom_40(sr, reveal_top_40(sr))
	assert striker_r.enhance_total == 2 and trainer_r.atk == 1, (
		striker_r.enhance_total, trainer_r.atk)
	assert sr.bus.fired['attack'] == 0 and sr.hp == {'A': 25, 'B': 25}

	# --- A14 RIFT_REAPER parity (sim4 backlog 2026-12-13): container (2)
	# reads the per-round cumulative exile counter AFTER container (1)
	# exiled the believers (FriendlyExiledByOwnerThisRoundRef read once), so
	# earlier self-side exiles boost too — independent single-point picks. ---
	s6 = GameState40(hp_max=25)
	setup_start_card_40(s6, Card40('START', 'N', is_start=True))
	rift_fodder6 = [add_alive_40(s6, build_card40(cid, 'A'), position='top')
					for cid in ('RIFT_ACOLYTE', 'HEXER')]
	for c in rift_fodder6:  # real exile_card_40 calls: counter 2
		exile_card_40(s6, c)
	target6 = add_alive_40(s6, build_card40('GRAVE_FIST', 'A'),
						   position='top')
	reaper6 = build_card40('RIFT_REAPER', 'A')
	believers6 = verb_spawn_believer(s6, 'A', 3, source=reaper6)
	boosts6 = []
	s6.bus.subscribe('enhanced',
					 lambda p: boosts6.append((p['card'], p['amount'])))
	_rift_reaper_reveal(s6, reaper6)
	assert all(b.exiled for b in believers6), 'believer pool must be exiled'
	assert boosts6 == [(target6, 1)] * 5, \
		f'counter 2 + 3 exiled believers -> 5 single-point boosts: {boosts6}'
	assert target6.enhance_total == 5

	# Same counter with NO believers: the boost still fires per earlier
	# round exile (counter read after the (empty) believer exile loop).
	s7 = GameState40(hp_max=25)
	setup_start_card_40(s7, Card40('START', 'N', is_start=True))
	rift_fodder7 = [add_alive_40(s7, build_card40(cid, 'A'), position='top')
					for cid in ('RIFT_ACOLYTE', 'HEXER')]
	for c in rift_fodder7:
		exile_card_40(s7, c)
	target7 = add_alive_40(s7, build_card40('GRAVE_FIST', 'A'),
						   position='top')
	reaper7 = build_card40('RIFT_REAPER', 'A')
	boosts7 = []
	s7.bus.subscribe('enhanced',
					 lambda p: boosts7.append((p['card'], p['amount'])))
	_rift_reaper_reveal(s7, reaper7)
	assert boosts7 == [(target7, 1)] * 2, \
		f'counter 2 + no believers -> exactly 2 boosts: {boosts7}'
	assert target7.enhance_total == 2

	# --- A16 fatigue token + A18 self-attack parity (sim4 audit step 3,
	# 2026-12-14): the fatigue token is a self-attacking card (same wiring
	# as JU_ON); blood pact never converts its damage and the
	# friendly-attacked relics never react to it. ---
	sa = GameState40(hp_max=25)
	setup_start_card_40(sa, Card40('START', 'N', is_start=True))
	fatigue_sa = build_card40(FATIGUE_TOKEN_CID, 'A')
	assert fatigue_sa.atk == FATIGUE_PRINTED_ATTACK_40 \
		and not fatigue_sa.is_creature \
		and fatigue_sa.card_type == CARD_TYPE_TOKEN
	add_alive_40(sa, fatigue_sa, position='top')
	register_card_triggers_40(sa, fatigue_sa)
	attack_payloads_sa = []
	sa.bus.subscribe('attack', lambda p: attack_payloads_sa.append(p))
	settle_revealed_to_bottom_40(sa, reveal_top_40(sa))
	assert sa.hp['A'] == 24 and sa.hp['B'] == 25, sa.hp
	assert len(attack_payloads_sa) == 1 and attack_payloads_sa[0]['self'], \
		attack_payloads_sa
	assert sa.bus.fired['card_generated'] == 0, sa.bus.fired
	assert len(check_invariants_40(sa)) == 0, check_invariants_40(sa)

	# Blood pact converts enemy-directed attacks only (A18): a self-attack
	# keeps its HP loss and generates no curse for the opponent.
	sb = GameState40(hp_max=25)
	setup_start_card_40(sb, Card40('START', 'N', is_start=True))
	ju_sb = build_card40(CURSE_TOKEN_CID, 'A')
	ju_sb.enhance_total = 3  # self-attack converts to no HP loss via DecreaseMyHp path (not blood-pact enhanced)
	add_alive_40(sb, ju_sb, position='top')
	register_card_triggers_40(sb, ju_sb)
	sb.passive_flags['blood_pact'] = {'A': 1, 'B': 0}
	settle_revealed_to_bottom_40(sb, reveal_top_40(sb))
	assert sb.hp['A'] == 22 and sb.hp['B'] == 25, sb.hp
	assert not [c for c in sb.deck
				if c.cid == CURSE_TOKEN_CID and c.owner == 'B'], \
		'self-damage must not enhance the enemy curse'
	assert len(check_invariants_40(sb)) == 0, check_invariants_40(sb)

	# Non-self attacks under blood pact still convert: no HP loss, the
	# attacker's enemy curse carries the attack value.
	sc = GameState40(hp_max=25)
	setup_start_card_40(sc, Card40('START', 'N', is_start=True))
	fist_sc = add_alive_40(sc, build_card40('GRAVE_FIST', 'A'),
						   position='top')
	register_card_triggers_40(sc, fist_sc)
	sc.passive_flags['blood_pact'] = {'A': 1, 'B': 0}
	settle_revealed_to_bottom_40(sc, reveal_top_40(sc))
	assert sc.hp['B'] == 25, sc.hp
	curses_sc = [c for c in sc.deck
				 if c.cid == CURSE_TOKEN_CID and c.owner == 'B']
	assert len(curses_sc) == 1 and curses_sc[0].atk == 4, curses_sc
	assert len(check_invariants_40(sc)) == 0, check_invariants_40(sc)

	# The friendly-attacked relics react to self-attacks too (2026-12-15 ruling:
	# RaiseAttackEvents raises onAnyFriendlyCardAttacked for self-attack segments)
	# as well as to normal attacks, one believer per segment.
	sd = GameState40(hp_max=25)
	setup_start_card_40(sd, Card40('START', 'N', is_start=True))
	ju_sd = build_card40(CURSE_TOKEN_CID, 'A')
	ju_sd.enhance_total = 1  # give 1 attack (0 attack would still dry-swing and raise attack events since 2026-12-26)
	add_alive_40(sd, ju_sd, position='top')
	hive_sd = add_alive_40(sd, build_card40('RELIC_HIVE', 'A'),
						   position='top')
	register_card_triggers_40(sd, ju_sd)
	register_card_triggers_40(sd, hive_sd)
	place_passives_40(sd)
	settle_revealed_to_bottom_40(sd, reveal_top_40(sd))
	believers_after_self_attack = 1 if SELF_ATTACK_COUNTS_AS_FRIENDLY_40 else 0
	assert len(_believer_pool(sd, 'A')) == believers_after_self_attack, \
		_believer_pool(sd, 'A')
	striker_sd = add_alive_40(sd, build_card40('TWIN_STRIKER', 'A'),
							  position='top')
	register_card_triggers_40(sd, striker_sd)
	settle_revealed_to_bottom_40(sd, reveal_top_40(sd))
	assert len(_believer_pool(sd, 'A')) == believers_after_self_attack + 2, \
		_believer_pool(sd, 'A')
	assert len(check_invariants_40(sd)) == 0, check_invariants_40(sd)

	# --- Engine parity step 4 (2026-12-15). ---
	# Pinned script guids vs the .cs.meta files: the component loaders would
	# silently read nothing if Unity re-imported a script under a new guid.
	for rel40, pinned40 in _SCRIPT_GUIDS_40.items():
		with open(os.path.join(_repo_root_40(), 'Assets', 'Scripts',
							   rel40 + '.meta'), 'r', encoding='utf-8',
				  errors='ignore') as f40:
			guid40 = re.search(r'^guid: ([0-9a-f]{32})', f40.read(400), re.M)
		assert guid40 and guid40.group(1) == pinned40, (rel40, pinned40)

	# A4: HP clamps at 0 (HPAlterEffect.ProcessDamage); the damage ledgers
	# record the HP actually lost (CombatPerCardStatsTracker.RecordDamage);
	# the attack events keep the nominal amount.
	s4a = GameState40(hp_max=25)
	setup_start_card_40(s4a, Card40('START', 'N', is_start=True))
	s4a.hp['B'] = 3
	stats4 = CombatStats(s4a)
	actuals4 = []
	s4a.bus.subscribe('attack',
					   lambda p: actuals4.append((p['total'], p['actual'])))
	big4 = Card40('TEST_BIG', 'A', atk=5, attack_times=3,
				  card_type=CARD_TYPE_CREATURE)
	add_alive_40(s4a, big4, position='top')
	assert resolve_attack_40(s4a, big4) == 15, 'nominal total is returned'
	assert actuals4 == [(5, 3), (5, 0), (5, 0)], actuals4
	assert s4a.hp['B'] == 0 and s4a.damage_dealt['B'] == 3, (
		s4a.hp, s4a.damage_dealt)
	assert stats4.dmg['TEST_BIG'] == 3 and stats4.max_attack == 5, (
		stats4.dmg, stats4.max_attack)
	s4a.hp_initial = {'A': 25, 'B': 3}
	assert conservation_ok_40(s4a)

	# A6: buff-masked cards (CardScript.IgnoresAttackBuffs).
	assert ATTACK_RESOLVER_CARDS_40 == {
		'CURSE_EATER', 'GRAVE_GIANT', 'MIMIC_BLADE',
		'REANIMATOR'}, ATTACK_RESOLVER_CARDS_40
	s6 = GameState40(hp_max=25)
	setup_start_card_40(s6, Card40('START', 'N', is_start=True))
	mimic6 = build_card40('MIMIC_BLADE', 'A')  # resolver carrier
	trainer6 = build_card40('RELIC_TRAINER', 'A')
	add_alive_40(s6, mimic6, position='top')
	assert attack_masked_40(s6, mimic6)
	# sole creature candidate and masked -> nothing to enhance (the pick is
	# random among candidates, so this is the deterministic form of the
	# pool-exclusion check)
	assert verb_enhance(s6, trainer6, 1, pred_creature, _random.Random(6),
						faction='A') is None, 'giver pool skips masked cards'
	fist6 = build_card40('GRAVE_FIST', 'A')    # plain creature
	add_alive_40(s6, fist6, position='top')
	fist_base6 = fist6.atk
	assert not attack_masked_40(s6, fist6)
	enhanced6 = []
	s6.bus.subscribe('enhanced', lambda p: enhanced6.append(p['card'].cid))
	give_enhance_40(s6, mimic6, 3, source=fist6)
	assert mimic6.enhance_total == 0 and enhanced6 == [], \
		'masked: no ledger write, no event'
	assert verb_enhance(s6, trainer6, 1, pred_creature, _random.Random(6),
						faction='A') is fist6, 'giver pool skips masked cards'
	assert verb_give_min_attack_40(s6, trainer6, 1, _random.Random(6),
									faction='A') is fist6, \
		'min-attack picker skips masked cards'
	assert fist6.atk == fist_base6 + 2 and fist6.enhance_total == 2
	verb_weaken_all_creatures(s6, 1)
	assert fist6.atk_mod_round == -1 and mimic6.atk_mod_round == 0, \
		'masked: weaken is a no-op'
	fist6.atk_mod_round = 0
	# GRAVE_ROBBER: unmasked until its first reveal, then held + masked.
	robber6 = build_card40('GRAVE_ROBBER', 'A')
	assert not attack_masked_40(s6, robber6)
	give_enhance_40(s6, robber6, 1, source=fist6)
	assert robber6.enhance_total == 1
	verb_hold_attack_40(s6, robber6, 7)
	assert robber6.atk == 7 and robber6.enhance_total == 0 \
		and not robber6.is_enhanced
	n_enh6 = len(enhanced6)
	give_enhance_40(s6, robber6, 5, source=fist6)
	assert robber6.atk == 7 and robber6.enhance_total == 0, 'hold is buff-masked'
	# RELIC_GRAVE_CURSE override masks the opposite side's curse.
	curse6 = build_card40(CURSE_TOKEN_CID, 'B')
	assert not attack_masked_40(s6, curse6)
	s6.passive_flags = {'grave_curse': {'A': 1, 'B': 0}}
	assert attack_masked_40(s6, curse6)
	give_enhance_40(s6, curse6, 2, source=fist6)
	assert curse6.enhance_total == 0 and len(enhanced6) == n_enh6
	s6.passive_flags = {}
	# Resolver cards read live, by the attack itself.
	s6e = GameState40(hp_max=25)
	setup_start_card_40(s6e, Card40('START', 'N', is_start=True))
	eater6 = build_card40('CURSE_EATER', 'A')
	curse6e = build_card40(CURSE_TOKEN_CID, 'B')
	curse6e.enhance_total = 4
	for c in (curse6e, eater6):
		add_alive_40(s6e, c, position='top')
	register_card_triggers_40(s6e, eater6)
	settle_revealed_to_bottom_40(s6e, reveal_top_40(s6e))
	assert s6e.hp['B'] == 25 - 4 and eater6.enhance_total == 0, (
		s6e.hp, eater6.enhance_total)
	# REANIMATOR is a resolver carrier since its prefab was wired (A22).
	s6r = GameState40(hp_max=25)
	setup_start_card_40(s6r, Card40('START', 'N', is_start=True))
	rea6 = build_card40('REANIMATOR', 'A')
	add_alive_40(s6r, rea6, position='top')
	register_card_triggers_40(s6r, rea6)
	s6r.revived_friendly_this_round['A'] = 2
	settle_revealed_to_bottom_40(s6r, reveal_top_40(s6r))
	assert s6r.hp['B'] == 23 and rea6.enhance_total == 0, (
		s6r.hp, rea6.enhance_total)
	# A6: the live value is what EVERY reader sees (attack_now_40), not only
	# the carrier's own reveal.
	# (a) CURSE_EATER attacked outside its reveal: the hit is the enemy
	# curse's attack now, whatever value the card resolved last.
	eater6.resolved_atk = 1
	verb_attack(s6e, eater6)
	assert s6e.hp['B'] == 25 - 8, s6e.hp
	# (b) MIMIC_BLADE copies a resolver card's LIVE value. 招魂者 resolved 1
	# at its own reveal (one friendly body below the start card); it then
	# returned to the bottom itself and three more bodies were buried, so
	# the graveyard count is 5 (the cached value is still 1).
	inert6 = next(cid for cid in sorted(CARD_POOL_40)
				  if not CARD_POOL_40[cid]['is_creature']
				  and not CARD_POOL_40[cid]['printed_attack']
				  and CARD_POOL_40[cid]['take_up_space']
				  and not CARD_POOL_40[cid]['is_passive']
				  and not CARD_POOL_40[cid]['is_start_card']
				  and cid not in REVIVE_COMPONENTS_40)
	s6m = GameState40(hp_max=25)
	setup_start_card_40(s6m, Card40('START', 'N', is_start=True))
	bodies6 = [build_card40(inert6, 'A') for _ in range(4)]
	giant6 = build_card40('GRAVE_GIANT', 'A')
	for c in bodies6 + [giant6]:
		add_alive_40(s6m, c, position='top')
	register_card_triggers_40(s6m, giant6)
	bury_card_40(s6m, bodies6[0])
	settle_revealed_to_bottom_40(s6m, reveal_top_40(s6m))
	assert s6m.hp['B'] == 24 and giant6.resolved_atk == 1, (s6m.hp, giant6.resolved_atk)
	for c in bodies6[1:]:
		bury_card_40(s6m, c)
	assert giant6.atk == 1 and attack_now_40(s6m, giant6) == 5, (
		giant6.atk, attack_now_40(s6m, giant6))
	mimic6b = build_card40('MIMIC_BLADE', 'A')
	add_alive_40(s6m, mimic6b, position='top')
	register_card_triggers_40(s6m, mimic6b)
	settle_revealed_to_bottom_40(s6m, reveal_top_40(s6m))
	assert s6m.hp['B'] == 24 - 2 * 5 and mimic6b.enhance_total == 0, (
		s6m.hp, mimic6b.enhance_total)
	# (c) GRAVE_ROBBER picks the strongest enemy on the live attack and holds
	# the revived card's live attack: the enemy 招魂者 in the graveyard counts
	# itself + 2 bodies (3, the cached value is none), and once revived only
	# the 2 bodies remain (2).
	s6g = GameState40(hp_max=25)
	setup_start_card_40(s6g, Card40('START', 'N', is_start=True))
	xbodies6 = [build_card40(inert6, 'B') for _ in range(2)]
	xgiant6 = build_card40('GRAVE_GIANT', 'B')
	robber6c = build_card40('GRAVE_ROBBER', 'A')
	for c in xbodies6 + [xgiant6, robber6c]:
		add_alive_40(s6g, c, position='top')
	for c in xbodies6 + [xgiant6]:
		bury_card_40(s6g, c)
	register_card_triggers_40(s6g, robber6c)
	settle_revealed_to_bottom_40(s6g, reveal_top_40(s6g))
	assert not is_in_graveyard_40(s6g, xgiant6) \
		and robber6c.attack_snapshot == 2 and s6g.hp['B'] == 23 \
		and xgiant6.enhance_total == 0, (
			is_in_graveyard_40(s6g, xgiant6), robber6c.attack_snapshot, s6g.hp)
	assert len(check_invariants_40(s6m)) == 0, check_invariants_40(s6m)
	assert len(check_invariants_40(s6g)) == 0, check_invariants_40(s6g)

	# A8: the revive gate is per COMPONENT instance (ReviveEffect.
	# oncePerRound), read from the prefabs.
	assert sorted(c for c, slots in REVIVE_COMPONENTS_40.items()
				  if any(slots.values())) == [
		'BEAST_REVIVER', 'CURSE_SUMMONER', 'DUO_REVIVER', 'ELITE_REVIVER',
		'GRAVE_HEXER', 'KINGSLAYER', 'MASS_REVIVER', 'NECROMANCER',
		'RELIC_CURSE_REVIVAL', 'REVIVE_SUMMONER', 'RIFT_REVIVER',
		'RIFT_SHEPHERD', 'SOUL_TRADER', 'SPIRIT_CALLER']
	assert REVIVE_COMPONENTS_40['CURSE_SUMMONER'] == {
		'revive 1 friend': 1, 'revive enemy curse': 0}
	assert REVIVE_COMPONENTS_40['NECROMANCER'] == {
		'awaken revive 1': 0, 'revive 1 friendly': 1}
	s8 = GameState40(hp_max=25)
	setup_start_card_40(s8, Card40('START', 'N', is_start=True))
	friend8 = build_card40('TWIN_STRIKER', 'A')
	xcurse8 = build_card40(CURSE_TOKEN_CID, 'B')
	summoner8 = build_card40('CURSE_SUMMONER', 'A')
	for c in (friend8, xcurse8, summoner8):
		add_alive_40(s8, c, position='top')
	bury_card_40(s8, friend8)
	bury_card_40(s8, xcurse8)
	register_card_triggers_40(s8, summoner8)
	# one reveal: the friendly revive spends ITS charge, the curse revive
	# (a second, ungated component) still runs
	settle_revealed_to_bottom_40(s8, reveal_top_40(s8))
	assert not is_in_graveyard_40(s8, friend8), 'revive 1 friend'
	assert not is_in_graveyard_40(s8, xcurse8), 'curse revive is not gated'
	friend8b = build_card40('LAST_GIFT', 'A')
	add_alive_40(s8, friend8b, position='top')
	bury_card_40(s8, friend8b)
	s8.deck.remove(summoner8)
	s8.deck.append(summoner8)
	settle_revealed_to_bottom_40(s8, reveal_top_40(s8))
	assert is_in_graveyard_40(s8, friend8b), 'friendly revive: once per round'
	assert summoner8.revive_gate == {'revive 1 friend': [s8.round_num, 1]}
	# NECROMANCER: the awaken revive is a second, ungated component.
	s8n = GameState40(hp_max=25)
	setup_start_card_40(s8n, Card40('START', 'N', is_start=True))
	necro8 = build_card40('NECROMANCER', 'A')
	mates8 = [build_card40(cid, 'A') for cid in ('GRAVE_FIST', 'TWIN_STRIKER')]
	for c in mates8 + [necro8]:
		add_alive_40(s8n, c, position='top')
		bury_card_40(s8n, c)
	register_card_triggers_40(s8n, necro8)
	assert verb_revive(s8n, build_card40('BLACKSMITH_4.0', 'A'),
					   lambda c: c is necro8, _random.Random(8), faction='A')
	assert sum(1 for c in mates8
			   if not is_in_graveyard_40(s8n, c)) == 1, 'awaken: revive 1 friendly'
	s8n.deck.remove(necro8)
	s8n.deck.append(necro8)
	settle_revealed_to_bottom_40(s8n, reveal_top_40(s8n))
	assert all(not is_in_graveyard_40(s8n, c) for c in mates8), \
		'reveal: revive 1 friendly has its own charge'
	# a typo in a slot name, or an ambiguous card, trips instead of opening
	for slot8 in ('no such slot', None):
		s8t = GameState40(hp_max=25)
		assert revive_gate_open(s8t, summoner8, slot8), 'falls back to open'
		assert s8t.divergence is not None, (slot8, s8t.divergence)

	assert len(check_invariants_40(s3)) == 0, check_invariants_40(s3)
	assert len(check_invariants_40(s4)) == 0, check_invariants_40(s4)
	assert len(check_invariants_40(s5)) == 0, check_invariants_40(s5)
	assert len(check_invariants_40(s6)) == 0, check_invariants_40(s6)
	assert len(check_invariants_40(s7)) == 0, check_invariants_40(s7)
	assert len(check_invariants_40(state)) == 0, check_invariants_40(state)
	print('[sim4] selftest verbs 40 PASS: attack/enhance/bury/revive/'
		  'spawn/exile + predicates + burial parity all ok')
	print('[sim4] selftest verbs A16/A18 PASS: fatigue token self-attack, '
		  'blood-pact self exclusion, relic self-attack reaction')
	print('[sim4] selftest verbs step 4 PASS: HP clamp + actual damage (A4), '
		  'buff mask (A6), per-component revive gate (A8)')


def selftest_triggers_40():
	"""Step 4 acceptance: registry, source predicates, anti-loop, depth cap,
	one-shot nested listeners, per-segment attack events."""
	import random as _random
	rng = _random.Random(440)
	state = GameState40(hp_max=25)
	setup_start_card_40(state, Card40('START', 'N', is_start=True))
	soldier = build_card40('SOLDIER_SKELETON_4.0', 'A')
	waker = build_card40('WAKING_FIGHTER', 'A')
	fist = build_card40('GRAVE_FIST', 'A')
	twin = build_card40('TWIN_STRIKER', 'B')
	insect = build_card40('RIFT_INSECT_4.0', 'A')
	# Fodder for the burial/exile sequences below.
	fodder = [build_card40(cid, owner) for cid, owner in
			  (('RIFT_ACOLYTE', 'A'), ('GRAVE_DREDGER', 'B'),
			   ('CURSE_REVIVER', 'A'), ('WOKEN_BLADE', 'B'))]
	for card in (soldier, waker, fist, twin, insect) + tuple(fodder):
		add_alive_40(state, card, position='top')

	# 1) 遗言 self-scoped: pred filters to the card's own burial.
	deathrattles = []
	state.bus.subscribe_trigger('any_buried', soldier,
								lambda p: deathrattles.append(p['card'].cid),
								pred=lambda p: p['card'] is soldier)
	bury_card_40(state, fist)
	assert deathrattles == [], 'other cards burial must not trigger'
	bury_card_40(state, soldier)
	assert deathrattles == ['SOLDIER_SKELETON_4.0']

	# 2) faction predicate (友方苏醒时 style).
	friendly_awakens = []
	state.bus.subscribe_trigger('awaken', waker,
								lambda p: friendly_awakens.append(p['card'].cid),
								pred=lambda p: p['card'].owner == 'A')
	revive_card_40(state, twin)  # enemy awaken: not counted
	assert friendly_awakens == []
	revive_card_40(state, soldier)  # friendly awaken: counted
	assert friendly_awakens == ['SOLDIER_SKELETON_4.0']

	# 3) anti-loop: a handler re-firing its own timing within the same
	# open chain must not run twice.
	loop_calls = []
	def retrigger(payload):
		loop_calls.append(1)
		state.bus.fire('any_buried', payload)
	state.bus.subscribe_trigger('any_buried', twin, retrigger,
								pred=lambda p: True)
	bury_card_40(state, insect)  # root dispatch; nested fire is guarded
	assert loop_calls == [1], f'anti-loop broken: {len(loop_calls)} runs'

	# 3b) exiled cards hold no live triggers.
	verb_exile(state, twin, twin)
	bury_card_40(state, fodder[3])  # any other REAL burial
	assert len(loop_calls) == 1, 'exiled card trigger must be skipped'

	# 4) depth cap is configurable and stops runaway chains.
	state2 = GameState40()
	state2.bus.max_depth = 4
	ping_runs = []
	def ping(payload):
		ping_runs.append(1)
		state2.bus.fire('ping', payload)
	state2.bus.subscribe('ping', ping)
	state2.bus.fire('ping', {})
	assert len(ping_runs) == 4, f'depth cap: {len(ping_runs)} runs'

	# 5) one-shot nested listener (FINAL_ESCORT mechanism): register on the
	# outer timing, fires once at the inner timing, then removes itself.
	escorts = []
	def register_escort(payload):
		state.bus.subscribe_trigger('any_buried', waker,
									lambda p: escorts.append(p['card'].cid),
									pred=lambda p: True, once=True)
	state.bus.subscribe_trigger('revealed', waker, register_escort,
								pred=lambda p: p['card'] is waker)
	stage_to_top_40(state, waker)  # 置顶: bring waker to the deck top
	assert reveal_top_40(state) is waker  # arms the one-shot listener
	settle_revealed_to_bottom_40(state, waker)
	assert escorts == [], 'reveal-to-bottom must not fire the armed listener'
	bury_card_40(state, fodder[0])
	assert escorts == ['RIFT_ACOLYTE']
	bury_card_40(state, fodder[1])
	assert escorts == ['RIFT_ACOLYTE'], 'one-shot must fire exactly once'

	# 6) passives fire on EVERY matching event, no per-round cap.
	passive_hits = []
	state.bus.subscribe('any_buried', lambda p: passive_hits.append(1))
	bury_card_40(state, fodder[2])
	bury_card_40(state, soldier)
	assert len(passive_hits) == 2

	# 7) attack events fire per segment (2026-09-05 ruling).
	segments = []
	state.bus.subscribe('attack', lambda p: segments.append(p['segment']))
	punch = build_card40('GRAVE_PUNCH_4.0', 'A')
	add_alive_40(state, punch, position='top')
	verb_attack(state, punch, times=2)  # per-segment ruling test
	assert segments == [1, 2], f'per-segment events: {segments}'

	# 8) per-target batch context (A10, batchContextSource): inside ONE root
	# dispatch tree a per-target container fires once per DISTINCT payload
	# card (guard key card+handler+context card); same-target repeats stay
	# blocked. The batch runs from an instrumentation listener so all fires
	# share one root tree — top-level calls would each be their own root.
	grant = build_card40('DEATHBED_GRANT', 'A')
	spirit = build_card40('WEAPON_SPIRIT_4.0', 'A')
	for passive in (grant, spirit):
		add_alive_40(state, passive, position='top')
	place_passives_40(state)  # engine placement: passives graveyard side
	register_card_triggers_40(state, grant)
	register_card_triggers_40(state, spirit)
	victims = [add_alive_40(state, build_card40(cid, 'A'), position='top')
			   for cid in ('GRAVE_FIST', 'RIFT_INSECT_4.0', 'ELITE_REVIVER')]
	grant_attacks = []
	state.bus.subscribe('attack',
						lambda p: grant_attacks.append(p['attacker']))

	def root_bury_batch(_payload):
		bury_batch_40(state, victims)  # three 'any_buried' fires, ONE tree
	state.bus.subscribe('root_a10', root_bury_batch)
	state.bus.fire('root_a10', {})
	assert grant_attacks == victims, \
		f'one attack per distinct victim: {[a.cid for a in grant_attacks]}'

	# Same card twice in one tree: the context key repeats -> second blocked.
	grant_attacks.clear()
	stray = add_alive_40(state, build_card40('ELITE_REVIVER', 'A'),
						 position='top')

	def root_double_bury(_payload):
		state.bus.fire('any_buried', {'card': stray, 'source': None})
		state.bus.fire('any_buried', {'card': stray, 'source': None})
	state.bus.subscribe('root_a10b', root_double_bury)
	state.bus.fire('root_a10b', {})
	assert grant_attacks == [stray], \
		f'same-target repeat must stay blocked: {[a.cid for a in grant_attacks]}'

	# WEAPON_SPIRIT_4.0: reacts once per DISTINCT enhanced card in one tree
	# (+1 each), while its own +1 for the SAME card stays blocked (no loop).
	ws_a = add_alive_40(state, build_card40('GRAVE_FIST', 'A'), position='top')
	ws_b = add_alive_40(state, build_card40('RIFT_INSECT_4.0', 'A'),
						position='top')
	ws_events = []
	state.bus.subscribe('enhanced', lambda p: ws_events.append(
		(p['card'], p['amount'], p['source'])))

	def root_enhance_batch(_payload):
		give_enhance_40(state, ws_a, 2)
		give_enhance_40(state, ws_b, 1)
	state.bus.subscribe('root_a10c', root_enhance_batch)
	state.bus.fire('root_a10c', {})
	assert ws_a.enhance_total == 3 and ws_b.enhance_total == 2, \
		f'per-target boost: {ws_a.enhance_total}/{ws_b.enhance_total}'
	# The spirit's reaction fire (inner) completes before the outer fire's
	# loop reaches the instrumentation listener, so it records first.
	assert ws_events == [(ws_a, 1, spirit), (ws_a, 2, None),
						 (ws_b, 1, spirit), (ws_b, 1, None)], \
		f'enhanced events: {ws_events}'

	# 9) attack-segment chain scope (A9): every 'attack' event is its own
	# chain scope (Unity EndAttackSegmentScope), so a per-segment reactor
	# fires on EACH segment of an xN attack inside one root tree. The attack
	# runs from an instrumentation listener so both segments share the root.
	# 9a) RELIC_HIVE: one believer per segment.
	s9 = GameState40(hp_max=25)
	setup_start_card_40(s9, Card40('START', 'N', is_start=True))
	add_alive_40(s9, build_card40('RELIC_HIVE', 'A'), position='top')
	place_passives_40(s9)
	striker = add_alive_40(s9, build_card40('TWIN_STRIKER', 'A'),
						   position='top')
	for c in s9.deck:
		register_card_triggers_40(s9, c)
	believers9 = []
	s9.bus.subscribe('card_generated', lambda p: believers9.append(p['card']))

	def root_attack9(_payload):
		verb_attack(s9, striker, times=2)  # two segments, ONE root tree
	s9.bus.subscribe('root_a9', root_attack9)
	s9.bus.fire('root_a9', {})
	assert len(believers9) == 2, f'per-segment believers: {len(believers9)}'
	assert s9.bus.fired['attack'] == 2, f'attack segments: {dict(s9.bus.fired)}'
	assert s9.trigger_counts[('RELIC_HIVE', 'A')] == 2, \
		f'A9 reaction containers: {dict(s9.trigger_counts)}'

	# 9b) RELIC_ATTACK_HEX: the enemy curse gains +1 per segment (total +2).
	s9b = GameState40(hp_max=25)
	setup_start_card_40(s9b, Card40('START', 'N', is_start=True))
	add_alive_40(s9b, build_card40('RELIC_ATTACK_HEX', 'A'), position='top')
	place_passives_40(s9b)
	striker_b = add_alive_40(s9b, build_card40('TWIN_STRIKER', 'A'),
							 position='top')
	for c in s9b.deck:
		register_card_triggers_40(s9b, c)

	def root_attack9b(_payload):
		verb_attack(s9b, striker_b, times=2)
	s9b.bus.subscribe('root_a9b', root_attack9b)
	s9b.bus.fire('root_a9b', {})
	curses_b = [c for c in s9b.deck if c.cid == CURSE_TOKEN_CID]
	assert len(curses_b) == 1 and curses_b[0].enhance_total == 2, \
		f'per-segment curse boost: {[c.enhance_total for c in curses_b]}'
	assert s9b.bus.fired['attack'] == 2, f'attack segments: {dict(s9b.bus.fired)}'
	assert s9b.trigger_counts[('RELIC_ATTACK_HEX', 'A')] == 2, \
		f'A9 reaction containers: {dict(s9b.trigger_counts)}'

	# 9c) RELIC_ATTACK_BURIAL: one deck-top burial per segment (total 2).
	s9c = GameState40(hp_max=25)
	setup_start_card_40(s9c, Card40('START', 'N', is_start=True))
	add_alive_40(s9c, build_card40('RELIC_ATTACK_BURIAL', 'A'), position='top')
	place_passives_40(s9c)
	striker_c = add_alive_40(s9c, build_card40('TWIN_STRIKER', 'A'),
							 position='top')
	fodder9c = [add_alive_40(s9c, build_card40(cid, 'A'), position='top')
				for cid in ('RIFT_ACOLYTE', 'HEXER')]
	for c in s9c.deck:
		register_card_triggers_40(s9c, c)
	buried9c = []
	s9c.bus.subscribe('any_buried', lambda p: buried9c.append(p['card']))

	def root_attack9c(_payload):
		verb_attack(s9c, striker_c, times=2)
	s9c.bus.subscribe('root_a9c', root_attack9c)
	s9c.bus.fire('root_a9c', {})
	assert buried9c == [fodder9c[1], fodder9c[0]], \
		f'per-segment burials: {[c.cid for c in buried9c]}'
	assert s9c.bus.fired['attack'] == 2, f'attack segments: {dict(s9c.bus.fired)}'
	assert s9c.trigger_counts[('RELIC_ATTACK_BURIAL', 'A')] == 2, \
		f'A9 reaction containers: {dict(s9c.trigger_counts)}'

	# 9d) Self-attacks also raise the friendly-attack event (user ruling 2026-12-15):
	# JU_ON's own burn is an attack segment for the attack-reactive relics.
	s9d = GameState40(hp_max=25)
	setup_start_card_40(s9d, Card40('START', 'N', is_start=True))
	ju9d = build_card40(CURSE_TOKEN_CID, 'A')
	ju9d.enhance_total = 1
	add_alive_40(s9d, ju9d, position='top')
	add_alive_40(s9d, build_card40('RELIC_ATTACK_HEX', 'A'), position='top')
	for c in list(s9d.deck):
		register_card_triggers_40(s9d, c)
	place_passives_40(s9d)
	settle_revealed_to_bottom_40(s9d, reveal_top_40(s9d))
	enemy_curses9d = [c for c in s9d.deck
					  if c.cid == CURSE_TOKEN_CID and c.owner == 'B']
	if SELF_ATTACK_COUNTS_AS_FRIENDLY_40:
		assert len(enemy_curses9d) == 1 and enemy_curses9d[0].enhance_total == 1, \
			[f'{c.owner}:{c.enhance_total}' for c in enemy_curses9d]
	else:
		assert enemy_curses9d == [], enemy_curses9d

	# 9e) RELIC_ATTACK_BURIAL: the curse self-attack buries the live-zone top.
	s9e = GameState40(hp_max=25)
	setup_start_card_40(s9e, Card40('START', 'N', is_start=True))
	fodder9e = [add_alive_40(s9e, build_card40(cid, 'A'), position='top')
				for cid in ('RIFT_ACOLYTE', 'HEXER')]
	ju9e = build_card40(CURSE_TOKEN_CID, 'A')
	ju9e.enhance_total = 1
	add_alive_40(s9e, ju9e, position='top')
	add_alive_40(s9e, build_card40('RELIC_ATTACK_BURIAL', 'A'),
				 position='top')
	for c in list(s9e.deck):
		register_card_triggers_40(s9e, c)
	place_passives_40(s9e)
	buried9e = []
	s9e.bus.subscribe('any_buried', lambda p: buried9e.append(p['card']))
	settle_revealed_to_bottom_40(s9e, reveal_top_40(s9e))
	if SELF_ATTACK_COUNTS_AS_FRIENDLY_40:
		assert buried9e == [fodder9e[1]], [c.cid for c in buried9e]
	else:
		assert buried9e == [], [c.cid for c in buried9e]

	# 10) No per-round trigger gate (engine facts 2026-12-13): the engine has
	# no (card, timing) round gate — a card revealed, settled, revived and
	# revealed AGAIN in the same round runs its reveal effect a second time.
	# Each reveal is its own root dispatch tree (CombatManager resets the
	# chain generation after every reveal), so the second fire is not
	# blocked; the removed (card, 'revealed') round key swallowed it.
	s10 = GameState40(hp_max=25)
	setup_start_card_40(s10, Card40('START', 'N', is_start=True))
	soldier10 = add_alive_40(s10, build_card40('SOLDIER_SKELETON_4.0', 'A'),
							 position='top')
	for c in s10.deck:
		register_card_triggers_40(s10, c)
	reveal_attacks10 = []
	s10.bus.subscribe('attack',
					  lambda p: reveal_attacks10.append(p['attacker']))

	def root_reveal10(_payload):
		assert reveal_top_40(s10) is soldier10
		settle_revealed_to_bottom_40(s10, soldier10)
	s10.bus.subscribe('root_no_gate', root_reveal10)
	s10.bus.fire('root_no_gate', {})
	assert reveal_attacks10 == [soldier10], 'first reveal effect ran'
	# Same round: the soldier is revived (the move its own deathrattle makes)
	# and revealed again — the reveal effect must run again.
	revive_card_40(s10, soldier10)
	assert s10.deck[-1] is soldier10, 'revived to deck top'
	s10.bus.fire('root_no_gate', {})
	assert reveal_attacks10 == [soldier10, soldier10], \
		f'no per-round gate: {len(reveal_attacks10)} reveal effects'

	# 11) "Trigger a deathrattle" obeys the chain guard alone (no per-round
	# gate): same card + same effect component once per chain generation
	# (EffectChainManager.EffectCanBeInvoked). The real-burial path and the
	# trigger path share one handler object (one guard key), and a NEW root
	# tree resets the generation. SPIKE_SKELETON_4.0's deathrattle (attack x2
	# from the graveyard) is counted through the 'attack' instrumentation.
	s11 = GameState40(hp_max=25)
	setup_start_card_40(s11, Card40('START', 'N', is_start=True))
	spike11 = add_alive_40(s11, build_card40('SPIKE_SKELETON_4.0', 'A'),
						   position='top')
	for c in s11.deck:
		register_card_triggers_40(s11, c)
	dr_attacks11 = []
	s11.bus.subscribe('attack',
					  lambda p: dr_attacks11.append(p['attacker']))

	def root_trigger_twice(_payload):
		assert verb_trigger_deathrattle(s11, spike11)
		assert verb_trigger_deathrattle(s11, spike11)
	s11.bus.subscribe('root_dr_a', root_trigger_twice)
	s11.bus.fire('root_dr_a', {})
	assert len(dr_attacks11) == 2, \
		f'one run per generation: {len(dr_attacks11)} attacks'

	# Real burial + trigger of the SAME card inside one root tree: one run
	# in total (shared guard key, engine "same card + same effect component").
	def root_bury_then_trigger(_payload):
		assert bury_card_40(s11, spike11) is spike11
		assert verb_trigger_deathrattle(s11, spike11)
	s11.bus.subscribe('root_dr_b', root_bury_then_trigger)
	s11.bus.fire('root_dr_b', {})
	assert len(dr_attacks11) == 4, \
		f'real burial + trigger = one run: {len(dr_attacks11)} attacks'

	# DEATHBED_GRANT reacts to real burials only: the trigger path raises no
	# onAnyCardBuried (DeathrattleTriggerEffect -> onMeBuried only), so no
	# 'any_buried' fires and the run count rises by exactly spike's own x2
	# attack (grant's reaction would add a third segment). And the same
	# trigger in a LATER root tree runs again (generation reset).
	grant11 = build_card40('DEATHBED_GRANT', 'A')
	add_alive_40(s11, grant11, position='top')
	place_passives_40(s11)
	register_card_triggers_40(s11, grant11)
	any_buried_before = s11.bus.fired['any_buried']

	def root_trigger_only(_payload):
		assert verb_trigger_deathrattle(s11, spike11)
	s11.bus.subscribe('root_dr_c', root_trigger_only)
	s11.bus.fire('root_dr_c', {})
	assert s11.bus.fired['any_buried'] == any_buried_before, \
		'trigger path must not raise onAnyCardBuried'
	assert len(dr_attacks11) == 6, \
		f'new generation reruns (grant silent): {len(dr_attacks11)} attacks'

	# --- Engine parity step 4 (2026-12-15, backlog A7): dispatch order. ---
	# 10) Engine instantiation sequence (CardTriggerOrderManager): the
	# unconfigured cards in deck order, then the configured ones by
	# triggerOrder DESC; the listener list fires backwards, so the smallest
	# triggerOrder fires first and the enemy side (instantiated after the
	# owner side) fires before it on a global Raise.
	assert TRIGGER_ORDER_40 == {'RELIC_TRAINER': 10,
								'RELIC_WHITE_BANNER': 20}, TRIGGER_ORDER_40
	deck10 = [build_card40(cid, 'A') for cid in (
		'RELIC_WHITE_BANNER', 'TWIN_STRIKER', 'RELIC_TRAINER', 'GRAVE_FIST')]
	assert [c.cid for c in engine_instantiation_order_40(deck10)] == [
		'TWIN_STRIKER', 'GRAVE_FIST', 'RELIC_WHITE_BANNER', 'RELIC_TRAINER']
	s10b = GameState40(hp_max=25)
	setup_start_card_40(s10b, Card40('START', 'N', is_start=True))
	# side A's deck = deck10 + the hatchery; side B's deck = one trainer
	deck10b = deck10 + [build_card40('RIFT_HATCHERY', 'A')]
	deck10c = [build_card40('RELIC_TRAINER', 'B')]
	for c in deck10b + deck10c:
		add_alive_40(s10b, c, position='top')
	for c in (engine_instantiation_order_40(deck10b)
			  + engine_instantiation_order_40(deck10c)):
		register_card_triggers_40(s10b, c)
	trace10 = []
	for e in s10b.bus.listeners['round_start']:
		def wrap10(p, _o=e.handler, _c=e.card):
			trace10.append((_c.owner, _c.cid))
			return _o(p)
		e.handler = wrap10
	s10b.bus.fire('round_start', {'round': 1})
	assert trace10 == [('B', 'RELIC_TRAINER'), ('A', 'RELIC_TRAINER'),
					   ('A', 'RELIC_WHITE_BANNER'), ('A', 'RIFT_HATCHERY')], trace10

	# 11) One dispatch = the target's own RaiseSpecific listeners in
	# component order, then the Raise()-type listeners newest-registered
	# first; a one-shot armed later fires where its OWNER was registered.
	bus11 = EventBus40()
	c_own11, c_old11, c_new11 = (build_card40(cid, 'A') for cid in (
		'TWIN_STRIKER', 'GRAVE_FIST', 'GRAVE_DREDGER'))
	c_own11.reg_seq, c_old11.reg_seq, c_new11.reg_seq = 0, 1, 3
	trace11 = []
	bus11.subscribe_trigger('ev', c_own11, lambda p: trace11.append('own-1'),
							specific=True)
	bus11.subscribe_trigger('ev', c_own11, lambda p: trace11.append('own-2'),
							specific=True)
	bus11.subscribe_trigger('ev', c_old11, lambda p: trace11.append('old'))
	bus11.subscribe_trigger('ev', c_new11, lambda p: trace11.append('armed'),
							once=True)
	bus11.fire('ev', {'card': c_own11})
	assert trace11 == ['own-1', 'own-2', 'armed', 'old'], trace11
	trace11.clear()
	bus11.fire('ev', {'card': c_own11})
	assert trace11 == ['own-1', 'own-2', 'old'], trace11

	# 12) Real cards: a buried card's own deathrattle runs BEFORE the burial
	# reactions whatever the registration order (BuryEffect raises onMeBuried,
	# then onAnyCardBuried, then onFriendlyCardBuried).
	for first12, second12 in (('LAST_GIFT', 'RELIC_CHAIN_BURIAL'),
							  ('RELIC_CHAIN_BURIAL', 'LAST_GIFT')):
		s12 = GameState40(hp_max=25)
		setup_start_card_40(s12, Card40('START', 'N', is_start=True))
		by_cid12 = {'LAST_GIFT': build_card40('LAST_GIFT', 'A'),
					'RELIC_CHAIN_BURIAL': build_card40('RELIC_CHAIN_BURIAL', 'A')}
		add_alive_40(s12, by_cid12['LAST_GIFT'], position='top')
		add_alive_40(s12, build_card40('TWIN_STRIKER', 'A'), position='top')
		register_card_triggers_40(s12, by_cid12[first12])
		register_card_triggers_40(s12, by_cid12[second12])
		trace12 = []
		for e in s12.bus.listeners['any_buried']:
			def wrap12(p, _o=e.handler, _c=e.card):
				trace12.append(_c.cid)
				return _o(p)
			e.handler = wrap12
		bury_card_40(s12, by_cid12['LAST_GIFT'],
					 source=by_cid12['RELIC_CHAIN_BURIAL'])
		assert trace12[0] == 'LAST_GIFT', (first12, trace12)
		assert 'RELIC_CHAIN_BURIAL' in trace12, (first12, trace12)
		assert len(check_invariants_40(s12)) == 0, check_invariants_40(s12)

	# 13) RELIC_CURSE_HASTE (backlog A21): the +1 attack times is granted by
	# onEnemyCurseCardRevealed, which CombatManager.TriggerRevealedCardEffect
	# raises AFTER the curse's own OnMeRevealed — the burn that triggers it
	# is not hasted. Permanent, granted again on every later reveal.
	s13 = GameState40(hp_max=25)
	setup_start_card_40(s13, Card40('START', 'N', is_start=True))
	ju13 = build_card40(CURSE_TOKEN_CID, 'B')
	ju13.enhance_total = 1
	add_alive_40(s13, ju13, position='top')
	register_card_triggers_40(s13, ju13)
	s13.passive_flags = {'curse_haste': {'A': 1, 'B': 0}}
	settle_revealed_to_bottom_40(s13, reveal_top_40(s13))
	assert s13.hp['B'] == 24 and ju13.attack_times == 2, (s13.hp, ju13.attack_times)
	shuffle_round_40(s13, _random.Random(13))  # the grant persists across rounds
	settle_revealed_to_bottom_40(s13, reveal_top_40(s13))
	assert s13.hp['B'] == 22 and ju13.attack_times == 3, (s13.hp, ju13.attack_times)
	assert len(check_invariants_40(s13)) == 0, check_invariants_40(s13)

	assert len(check_invariants_40(state)) == 0, check_invariants_40(state)
	assert len(check_invariants_40(s9)) == 0, check_invariants_40(s9)
	assert len(check_invariants_40(s9b)) == 0, check_invariants_40(s9b)
	assert len(check_invariants_40(s9c)) == 0, check_invariants_40(s9c)
	assert len(check_invariants_40(s10)) == 0, check_invariants_40(s10)
	assert len(check_invariants_40(s11)) == 0, check_invariants_40(s11)
	print('[sim4] selftest triggers 40 PASS: registry/predicates/anti-loop/'
		  'depth-cap/one-shot/per-segment/no-per-round-gate all ok')
	print('[sim4] selftest triggers step 4 PASS: dispatch order (A7), '
		  'curse haste timing (A21)')


# ---------------------------------------------------------------------------
# Step 5: per-card handlers (Common trial, 30 cards + JU_ON token)
# Every handler is hand-written per cardTypeID (no desc NLP); the original
# cardDesc is quoted next to each handler for review. Semantics follow
# docs/4.0_Glossary.md; approximations are declared in
# docs/Sim4_Approximation_Ledger.md. Clause order inside a handler follows
# desc clause order, which matches the prefab's persistent-call order on every
# multi-call card except GRAVE_PUNCH_4.0 (that one follows the wiring).
# Several listeners on ONE card's OnMeXxx event fire in component order
# (RaiseSpecific walks GetComponentsInChildren forward; Play probe
# 2026-12-13), so desc order is the engine order there as well.
# ---------------------------------------------------------------------------
HANDLERS_40 = {}
LEDGERED_40 = {
	# 购买: 生命值上限+8, 放逐自身 (2026-09-16: buy-time shop effect,
	# no longer an in-combat passive; never enters the combat deck).
	'SYSTEM_INCREASE_HP_MAX',
	# 卡位+1，放逐自身 — physicalDeckCard=0: never instantiated in combat
	# (shop-only deck-cap meter card).
	'SYSTEM_INCREASE_DECK_SIZE_LITE',
	# Shop passives: no combat effect; occupy deck slots as never-revealed
	# passives (graveyard side), diluting the pool — modeled by placement.
	'UTILITY_INCOME_1', 'UTILITY_DISCOUNT_1', 'UTILITY_ODDS_1',
	'UTILITY_OPTION_1', 'UTILITY_REROLL_1', 'UTILITY_SLOT_U_1',
	# Uncommon shop passives: no combat effect; occupy deck slots as
	# never-revealed passives (graveyard side), diluting the pool.
	'UTILITY_CREATURES_1', 'UTILITY_ODDS_2', 'UTILITY_SLOT_U_2',
	'UTILITY_SPELLS_1', 'UTILITY_WEIGHT_U',
	# 2026-09-16 shop passives.
	'UTILITY_HALFPRICE_1', 'UTILITY_OPTION_P_1',
	# 2026-09-16 demoted from rare to uncommon.
	'UTILITY_TAG_AWAKEN', 'UTILITY_TAG_CURSE', 'UTILITY_TAG_REVIVE',
	'UTILITY_WEIGHT_R', 'UTILITY_SLOT_R',
}


def _handler40(cid, **kw):
	HANDLERS_40[cid] = kw


def _revive_pred(*preds):
	return lambda c: all(p(c) for p in preds)


# AVENGER_4.0 厉鬼: 攻击x2；遗言：强化自身1
def _avenger_reveal(state, card):
	verb_attack(state, card)  # attack_times = 2 from prefab


def _avenger_buried(state, card):
	give_enhance_40(state, card, 1, source=card)


_handler40('AVENGER_4.0', on_revealed=_avenger_reveal,
		   on_buried=_avenger_buried)


# BEAST_REVIVER 笼里的东西/马戏团的地下室: 攻击；复活1生物友方
def _beast_reviver_reveal(state, card):
	verb_attack(state, card)
	verb_revive(state, card, pred_creature, state.rng, faction=card.owner)


_handler40('BEAST_REVIVER', on_revealed=_beast_reviver_reveal)


# BLACKSMITH_4.0 巷口的磨刀人/骨匠: 攻击；强化1友方生物
def _blacksmith_reveal(state, card):
	verb_attack(state, card)
	verb_enhance(state, card, 1, pred_creature, state.rng, faction=card.owner)


_handler40('BLACKSMITH_4.0', on_revealed=_blacksmith_reveal)


# CURSE_REVIVER 洗不掉的印子/收蛊人: 攻击；复活1敌方诅咒
def _curse_reviver_reveal(state, card):
	verb_attack(state, card)
	verb_revive(state, card, pred_curse, state.rng, faction=opp(card.owner))


_handler40('CURSE_REVIVER', on_revealed=_curse_reviver_reveal)


# ELITE_REVIVER 描过金的牌位/镀金圣髑: 攻击；复活1被强化过的友方生物
def _elite_reviver_reveal(state, card):
	verb_attack(state, card)
	verb_revive(state, card, _revive_pred(pred_creature, pred_enhanced),
				state.rng, faction=card.owner)


_handler40('ELITE_REVIVER', on_revealed=_elite_reviver_reveal)


# GRAVE_HEXER 白事先生/降头师 (非生物, no attack): 复活1友方；强化1敌方诅咒
def _grave_hexer_reveal(state, card):
	verb_revive(state, card, lambda c: True, state.rng, faction=card.owner)
	verb_enhance_enemy_curse(state, card, 1)


_handler40('GRAVE_HEXER', on_revealed=_grave_hexer_reveal)


# GRAVE_DREDGER 还没停的挖掘机/掘墓人: 攻击；埋葬卡组顶3卡
def _grave_dredger_reveal(state, card):
	verb_attack(state, card)
	verb_bury_deck_top(state, card, 3)


_handler40('GRAVE_DREDGER', on_revealed=_grave_dredger_reveal)


# GRAVE_FIST 替死鬼/血祭: 埋葬1友方；攻击
def _grave_fist_reveal(state, card):
	verb_bury_targets(state, card, lambda c: True, state.rng,
					  faction=card.owner)
	verb_attack(state, card)


_handler40('GRAVE_FIST', on_revealed=_grave_fist_reveal)


# GRAVE_PUNCH_4.0 没有指纹的凶器/剜心祭: 埋葬1友方；攻击x2
def _grave_punch_reveal(state, card):
	verb_attack(state, card)  # attack_times = 2 from prefab
	verb_bury_targets(state, card, lambda c: True, state.rng,
					  faction=card.owner)


_handler40('GRAVE_PUNCH_4.0', on_revealed=_grave_punch_reveal)


# HEXER 对面楼的那场火/蛊婆: 攻击；强化2敌方诅咒
def _hexer_reveal(state, card):
	verb_attack(state, card)
	verb_enhance_enemy_curse(state, card, 2)


_handler40('HEXER', on_revealed=_hexer_reveal)


# LAST_GIFT 遗物整理师/遗赠: 攻击；遗言：强化2友方生物
def _last_gift_reveal(state, card):
	verb_attack(state, card)


def _last_gift_buried(state, card):
	verb_enhance(state, card, 2, pred_creature, state.rng, faction=card.owner)


_handler40('LAST_GIFT', on_revealed=_last_gift_reveal,
		   on_buried=_last_gift_buried)


# RIFT_ACOLYTE 侍僧 (非生物, 2026-09-16 设计: 无攻击): 生成1信徒;苏醒:生成1信徒
def _rift_acolyte_reveal(state, card):
	verb_spawn_believer(state, card.owner, 1, source=card)


def _rift_acolyte_awaken(state, card):
	verb_spawn_believer(state, card.owner, 1, source=card)


_handler40('RIFT_ACOLYTE', on_revealed=_rift_acolyte_reveal,
		   on_awaken=_rift_acolyte_awaken)


# RIFT_INSECT_4.0 门口多出的鞋印/新皈依者: 攻击；生成1信徒
def _rift_insect_reveal(state, card):
	verb_attack(state, card)
	verb_spawn_believer(state, card.owner, 1, source=card)


_handler40('RIFT_INSECT_4.0', on_revealed=_rift_insect_reveal)


# RIFT_SHEPHERD 来接人的黑车/牧羊人: 攻击；复活1张tag为[信徒]的友方卡
def _rift_shepherd_reveal(state, card):
	verb_attack(state, card)
	verb_revive(state, card, pred_believer_tag, state.rng, faction=card.owner)


_handler40('RIFT_SHEPHERD', on_revealed=_rift_shepherd_reveal)


# SACRIFICIAL_SPIRIT 陪葬的活物/活殉 (非生物, no attack):
# 埋葬1友方；强化4敌方诅咒
def _sacrificial_spirit_reveal(state, card):
	verb_bury_targets(state, card, lambda c: True, state.rng,
					  faction=card.owner)
	verb_enhance_enemy_curse(state, card, 4)


_handler40('SACRIFICIAL_SPIRIT', on_revealed=_sacrificial_spirit_reveal)


# SOLDIER_SKELETON_4.0 换岗的哨兵/骸骨哨兵: 攻击；遗言：复活自身
def _soldier_reveal(state, card):
	verb_attack(state, card)


def _soldier_buried(state, card):
	revive_card_40(state, card)  # self-revive, fires own awaken (none)


_handler40('SOLDIER_SKELETON_4.0', on_revealed=_soldier_reveal,
		   on_buried=_soldier_buried)


# SPIKE_SKELETON_4.0 医学院的标本/带刺的标本: 攻击；遗言：攻击x2
def _spike_reveal(state, card):
	verb_attack(state, card)


def _spike_buried(state, card):
	verb_attack(state, card, times=2)  # attacks from the graveyard, stays


_handler40('SPIKE_SKELETON_4.0', on_revealed=_spike_reveal,
		   on_buried=_spike_buried)


# SPIRIT_CALLER 降灵会 (2026-09-16 设计: 无攻击): 复活1友方现象
def _spirit_caller_reveal(state, card):
	verb_revive(state, card, pred_phenomenon, state.rng, faction=card.owner)


_handler40('SPIRIT_CALLER', on_revealed=_spirit_caller_reveal)


# TWIN_STRIKER 一对纸人/连体人: 攻击x2
def _twin_striker_reveal(state, card):
	verb_attack(state, card)  # attack_times = 2 from prefab


_handler40('TWIN_STRIKER', on_revealed=_twin_striker_reveal)


# WAKING_FIGHTER 梦游的拳手/回魂尸: 攻击；苏醒：强化自身1
def _waking_fighter_reveal(state, card):
	verb_attack(state, card)


def _waking_fighter_awaken(state, card):
	give_enhance_40(state, card, 1, source=card)


_handler40('WAKING_FIGHTER', on_revealed=_waking_fighter_reveal,
		   on_awaken=_waking_fighter_awaken)


# WOKEN_BLADE 头七的刀/尸变: 攻击；苏醒：攻击x2
def _woken_blade_reveal(state, card):
	verb_attack(state, card)


def _woken_blade_awaken(state, card):
	verb_attack(state, card, times=2)


_handler40('WOKEN_BLADE', on_revealed=_woken_blade_reveal,
		   on_awaken=_woken_blade_awaken)


# WAR_TRAINER (creature since the 2026-12-15 card refresh, no attack container): 强化2友方生物
def _war_trainer_reveal(state, card):
	verb_enhance(state, card, 2, pred_creature, state.rng, faction=card.owner)


_handler40('WAR_TRAINER', on_revealed=_war_trainer_reveal)


# JU_ON 诅咒 token (enemy-deck native): 揭晓时攻击自身 — attacks the side
# whose deck it haunts; entry point for the whole curse axis.
def _ju_on_reveal(state, card):
	resolve_attack_40(state, card, target_state_owner=card.owner)


_handler40('JU_ON', on_revealed=_ju_on_reveal)


# SYSTEM_FATIGUE 坏兆 (fatigue token): 揭晓时对己方攻击 — OnMeRevealed -> AttackSelf
def _fatigue_reveal(state, card):
	resolve_attack_40(state, card, target_state_owner=card.owner)


_handler40(FATIGUE_TOKEN_CID, on_revealed=_fatigue_reveal)


# ---------------------------------------------------------------------------
# Uncommon batch (U, ~40 cards)
# ---------------------------------------------------------------------------
def _believer_pool(state, owner):
	return [c for c in deck_pool_40(state) if c.is_believer
			and c.owner == owner and not c.exiled]


# RIFT 信徒 token: 复活1友方,去除自身 (去除 modeled as exile: leaves play,
# no deathrattle). RELIC_RIFT_OVERRIDE (R) rewrites the effect to
# 复活1敌方诅咒;放逐自身 via the rift_override presence flag.
def _rift_reveal(state, card):
	if state.passive_flags.get('rift_override', {}).get(card.owner):
		verb_revive(state, card, pred_curse, state.rng,
					faction=opp(card.owner))
	else:
		verb_revive(state, card, lambda c: True, state.rng,
					faction=card.owner)
	verb_exile(state, card, card)


_handler40('RIFT', on_revealed=_rift_reveal)


# REANIMATOR 百鬼夜行: 攻击;攻击力=本回合复活友方数
# AttackResolverSource.Source.RevivedFriendlyThisRoundCount, carried by the
# prefab since A22 (2026-12-16). The value is live and read BY the attack —
# this round's friendly revive count at THIS reveal. (The sim used to attack
# first and then store the count, hitting with the previous reveal's value.)
def _reanimator_reveal(state, card):
	card.resolved_atk = attack_now_40(state, card)
	verb_attack(state, card)


_handler40('REANIMATOR', on_revealed=_reanimator_reveal)


# RIFT_STRIKER 鞭笞者: 攻击x2;生成1信徒
def _rift_striker_reveal(state, card):
	verb_attack(state, card)  # attack_times = 2 from prefab
	verb_spawn_believer(state, card.owner, 1, source=card)


_handler40('RIFT_STRIKER', on_revealed=_rift_striker_reveal)


# RIFT_MEDIUM 扶乩 (非生物): 生成2信徒;苏醒:复活1友方
def _rift_medium_reveal(state, card):
	verb_spawn_believer(state, card.owner, 2, source=card)


def _rift_medium_awaken(state, card):
	verb_revive(state, card, lambda c: True, state.rng, faction=card.owner)


_handler40('RIFT_MEDIUM', on_revealed=_rift_medium_reveal,
		   on_awaken=_rift_medium_awaken)


# FINAL_ESCORT 扶灵人: 攻击;遗言:回合结束前:复活1墓地的最高攻击力友方生物
def _final_escort_reveal(state, card):
	verb_attack(state, card)


def _final_escort_buried(state, card):
	# Nested trigger: arm a one-shot round_end listener.
	def do(_payload):
		_record_trigger_containers_40(state, card, 'BeforeStartCardReveal')
		pool = [c for c in graveyard_cards(state)
				if c.owner == card.owner and c.is_creature]
		t = select_extreme_40(pool, lambda c: attack_now_40(state, c),
							  state.rng)
		if t:
			revive_card_40(state, t, source=card)
	state.bus.subscribe_trigger('round_end', card, do, once=True)


_handler40('FINAL_ESCORT', on_revealed=_final_escort_reveal,
		   on_buried=_final_escort_buried)


# DEATHBED_PORTER 抬棺人: 攻击;遗言:攻击;置顶1友方非生物
def _deathbed_porter_reveal(state, card):
	verb_attack(state, card)


def _deathbed_porter_buried(state, card):
	verb_attack(state, card)
	verb_revive(state, card, pred_phenomenon, state.rng, faction=card.owner)


_handler40('DEATHBED_PORTER', on_revealed=_deathbed_porter_reveal,
		   on_buried=_deathbed_porter_buried)


# NECROMANCER 招魂执事 (非生物): 每回合一次,复活1友方;苏醒:复活1友方
# Two ReviveEffect instances: only the reveal one is gated (oncePerRound 1);
# the awaken one never is, and it shares no charge with the first (backlog
# A8). Separate handler objects keep their chain-guard keys apart too.
def _necromancer_reveal(state, card):
	verb_revive(state, card, lambda c: True, state.rng, faction=card.owner,
				slot='revive 1 friendly')


def _necromancer_awaken(state, card):
	verb_revive(state, card, lambda c: True, state.rng, faction=card.owner,
				slot='awaken revive 1')


_handler40('NECROMANCER', on_revealed=_necromancer_reveal,
		   on_awaken=_necromancer_awaken)


# AWAKENED_REAPER 勾魂人: 攻击;苏醒:埋葬1敌方
def _awakened_reaper_reveal(state, card):
	verb_attack(state, card)


def _awakened_reaper_awaken(state, card):
	verb_bury_targets(state, card, lambda c: True, state.rng,
					  faction=opp(card.owner))


_handler40('AWAKENED_REAPER', on_revealed=_awakened_reaper_reveal,
		   on_awaken=_awakened_reaper_awaken)


# RIFT_HATCHERY 黑弥撒 (非生物): 生成3信徒;回合开始:埋葬自身
def _rift_hatchery_reveal(state, card):
	verb_spawn_believer(state, card.owner, 3, source=card)


def _rift_hatchery_round_start(state, card):
	bury_card_40(state, card, source=card)


_handler40('RIFT_HATCHERY', on_revealed=_rift_hatchery_reveal,
		   on_round_start=_rift_hatchery_round_start)


# FUNERAL_WILL 冥约 (非生物): 埋葬卡组顶2卡;遗言:复活1友方到末尾
# (复活到末尾 = the delayed-revive placement: 起始卡前一格, last revealed)
def _funeral_will_reveal(state, card):
	verb_bury_deck_top(state, card, 2)


def _funeral_will_buried(state, card):
	pool = [c for c in graveyard_cards(state)
			if c.owner == card.owner and not c.is_passive]
	t = select_targets_40(state, pool, lambda c: True, state.rng, 1)
	if t:
		delayed_revive_card_40(state, t[0], source=card)


_handler40('FUNERAL_WILL', on_revealed=_funeral_will_reveal,
		   on_buried=_funeral_will_buried)


# GRAVE_TOGETHER_4.0 同葬: 攻击;埋葬1友方;埋葬2敌方
def _grave_together_reveal(state, card):
	verb_attack(state, card)
	verb_bury_targets(state, card, lambda c: True, state.rng,
					  faction=card.owner)
	verb_bury_targets(state, card, lambda c: True, state.rng,
					  faction=opp(card.owner), count=2)


_handler40('GRAVE_TOGETHER_4.0', on_revealed=_grave_together_reveal)


# SOUL_TRADER 以命换命 (非生物): 复活2友方;埋葬1友方
def _soul_trader_reveal(state, card):
	verb_revive(state, card, lambda c: True, state.rng, faction=card.owner,
				count=2)
	verb_bury_targets(state, card, lambda c: True, state.rng,
					  faction=card.owner)


_handler40('SOUL_TRADER', on_revealed=_soul_trader_reveal)


# REVIVE_SUMMONER (creature since the 2026-12-15 card refresh, no attack container): 复活1友方;生成1信徒
def _revive_summoner_reveal(state, card):
	verb_revive(state, card, lambda c: True, state.rng, faction=card.owner)
	verb_spawn_believer(state, card.owner, 1, source=card)


_handler40('REVIVE_SUMMONER', on_revealed=_revive_summoner_reveal)


# EULOGIST 司悼人: 埋葬1张tag为[遗言]的友方卡;攻击
def _eulogist_reveal(state, card):
	verb_bury_targets(state, card, pred_deathrattle_tag, state.rng,
					  faction=card.owner)
	verb_attack(state, card)


_handler40('EULOGIST', on_revealed=_eulogist_reveal)


# RELIC_TALLY 血账 被动: 回合结束前:本回合每埋葬1生物,强化1敌方诅咒
def _relic_tally_round_end(state, card, _payload):
	# causer-side counter: burials this card's side CAUSED, friendly victims
	# of any card type (creaturesBuriedBy*ThisRoundRef).
	n = state.friendly_buried_by_this_round[card.owner]
	if n:
		verb_enhance_enemy_curse(state, card, n)


_handler40('RELIC_TALLY',
		   passive_events=[('round_end', None, _relic_tally_round_end)])


# GRAVE_GIANT 招魂者: 攻击力=墓地友方数量;攻击 (AttackResolverSource term
# GraveyardFriendlyCount). GetAttack() resolves live — for this attack and for
# every other reader (attack_now_40) — and the carrier is buff-masked (backlog
# A6): the value never enters the enhance ledger.
def _grave_giant_reveal(state, card):
	card.resolved_atk = attack_now_40(state, card)
	verb_attack(state, card)


_handler40('GRAVE_GIANT', on_revealed=_grave_giant_reveal)


# RELIC_CHAIN_BURIAL 连坐 被动: 友方被埋葬时,埋葬卡组顶1卡
def _relic_chain_burial_event(state, card, payload):
	if payload['card'].owner == card.owner:
		verb_bury_deck_top(state, card, 1)


_handler40('RELIC_CHAIN_BURIAL',
		   passive_events=[('any_buried', None, _relic_chain_burial_event)])


# GRAVE_PUPPETEER 操尸人 (非生物):
# 让墓地1友方生物攻击;墓地无友方则埋葬1张tag为[遗言]的友方卡
def _grave_puppeteer_reveal(state, card):
	pool = [c for c in graveyard_cards(state)
			if c.owner == card.owner and c.is_creature]
	target = select_targets_40(state, pool, lambda c: True, state.rng, 1)
	if target:
		verb_grave_attack(state, target[0])
	else:
		verb_bury_targets(state, card, pred_deathrattle_tag, state.rng,
						  faction=card.owner)


_handler40('GRAVE_PUPPETEER', on_revealed=_grave_puppeteer_reveal)


# DEATHBED_GRANT 垂死反扑 被动: 友方生物被埋葬时:该友方生物攻击
# batchContextSource: reacts once per DISTINCT buried victim per chain
# generation (LastCardBuried context card in the guard key).
def _deathbed_grant_event(state, card, payload):
	if payload['card'].owner == card.owner and payload['card'].is_creature:
		resolve_attack_40(state, payload['card'])


_handler40('DEATHBED_GRANT',
		   passive_events=[('any_buried', None, _deathbed_grant_event, True)])


# UNDYING_WARRIOR 钉不死的人: 攻击;强化反应:复活自身
def _undying_warrior_reveal(state, card):
	verb_attack(state, card)


def _undying_warrior_enhanced(state, card):
	revive_card_40(state, card, source=card)


_handler40('UNDYING_WARRIOR', on_revealed=_undying_warrior_reveal,
		   on_enhanced=_undying_warrior_enhanced)


# GRAVE_ROBBER 食尸鬼: 复活1攻击力最高敌方;攻击力变为该卡攻击力
def _grave_robber_reveal(state, card):
	pool = [c for c in graveyard_cards(state)
			if c.owner == opp(card.owner) and not c.is_passive]
	# both reads go through GetAttack(): the strongest ENEMY is picked on the
	# live attack (ReviveSortBy.MaxAttack) and the revived card is read live
	target = select_extreme_40(pool, lambda c: attack_now_40(state, c),
							   state.rng)
	if target:
		revive_card_40(state, target, source=card)
		# GraveRobberEffect reads the revived card AFTER the awaken events
		# (so awaken buffs are part of the hold), then the hold masks the
		# card from every later grant.
		verb_hold_attack_40(state, card, attack_now_40(state, target))
		verb_attack(state, card)
	else:
		# Miss ruling (2026-12-26): GRAVE_ROBBER still swings once as a forced
		# dry swing (exactly 1 segment, 0 HP loss, no snapshot, no leak into
		# later attacks). Call resolve_attack_40 directly, not verb_attack,
		# so the miss does not swing twice (GraveRobberEffect.ForceDrySwingOnce
		# is consumed by the container's single follow-up Attack()).
		resolve_attack_40(state, card, force_dry_swing=True)


_handler40('GRAVE_ROBBER', on_revealed=_grave_robber_reveal)


# EXILE_BERSERKER 狂信徒: 攻击;本回合每放逐过3友方,本回合攻击次数+1
def _exile_berserker_reveal(state, card):
	extra = state.exiled_friendly_this_round[card.owner] // 3
	verb_attack(state, card, times=1 + extra)


_handler40('EXILE_BERSERKER', on_revealed=_exile_berserker_reveal)


# SACRIFICE_WEAKEST 替罪羔羊 (非生物): 埋葬1攻击力最低友方实体;强化1该卡
# Two independent containers with two DIFFERENT pools (they only usually land
# on the same card): the bury picks the lowest attack among live-zone friendly
# creatures, the boost picks the lowest attack among ALL friendly creatures
# (graveyard included). 0-attack creatures qualify in both pools. The halves
# run in desc order, which is the engine's component order (Play probe
# 2026-12-13: BURY then BOOST).
def _sacrifice_weakest_reveal(state, card):
	verb_bury_extreme_attack_40(state, card, state.rng, card.owner,
								highest=False, creature_only=True)
	verb_give_min_attack_40(state, card, 1, state.rng, faction=card.owner)


_handler40('SACRIFICE_WEAKEST', on_revealed=_sacrifice_weakest_reveal)


# FLURRY_REVIVER 死不瞑目 (非生物): 复活1攻击次数最多友方生物
def _flurry_reviver_reveal(state, card):
	pool = [c for c in graveyard_cards(state)
			if c.owner == card.owner and c.is_creature]
	target = select_extreme_40(pool, lambda c: c.attack_times, state.rng)
	if target:
		revive_card_40(state, target, source=card)


_handler40('FLURRY_REVIVER', on_revealed=_flurry_reviver_reveal)


# KINGSLAYER (creature since the 2026-12-15 card refresh, no attack container): 埋葬1攻击力最高敌方;每回合一次,复活1友方
# The bury pool is the live zone only (a grave card is never re-buried). The
# halves run in desc order, which is the engine's component order (Play probe
# 2026-12-13: BURY then REVIVE).
def _kingslayer_reveal(state, card):
	verb_bury_extreme_attack_40(state, card, state.rng, opp(card.owner),
								highest=True)
	verb_revive(state, card, lambda c: True, state.rng, faction=card.owner)


_handler40('KINGSLAYER', on_revealed=_kingslayer_reveal)


# CURSE_GARDENER 养蛊人 (非生物): 强化1敌方诅咒;复活1敌方诅咒
def _curse_gardener_reveal(state, card):
	verb_enhance_enemy_curse(state, card, 1)
	verb_revive(state, card, pred_curse, state.rng, faction=opp(card.owner))


_handler40('CURSE_GARDENER', on_revealed=_curse_gardener_reveal)


# MIMIC_BLADE 模仿者: 攻击力=友方最高攻击力;攻击x2 (AttackResolverSource term
# FriendlyHighest, carrier excluded; no rng — HighestAttack is a plain max).
# Live resolver, buff-masked (backlog A6).
def _mimic_blade_reveal(state, card):
	card.resolved_atk = attack_now_40(state, card)
	verb_attack(state, card)  # attack_times = 2 from prefab


_handler40('MIMIC_BLADE', on_revealed=_mimic_blade_reveal)




# RIFT_PRIEST (creature since the 2026-12-15 card refresh, no attack container): 生成2信徒;强化1友方生物
def _rift_priest_reveal(state, card):
	verb_spawn_believer(state, card.owner, 2, source=card)
	verb_enhance(state, card, 1, pred_creature, state.rng, faction=card.owner)


_handler40('RIFT_PRIEST', on_revealed=_rift_priest_reveal)


# CURSE_EATER 人头人: 攻击;攻击力=敌方诅咒攻击力 (AttackResolverSource term
# EnemyNegativeTotal). The resolver is read BY the attack — GetAttack() inside
# AttackTimes — so the value is the enemy curse's attack at THIS reveal (the
# sim used to attack first and then store the value, hitting with the one left
# over from the previous reveal). Live resolver, buff-masked (backlog A6).
def _curse_eater_reveal(state, card):
	card.resolved_atk = attack_now_40(state, card)
	verb_attack(state, card)


_handler40('CURSE_EATER', on_revealed=_curse_eater_reveal)


# SNOWBALL 蛊王: 攻击x2;强化反应:强化自身1
def _snowball_reveal(state, card):
	verb_attack(state, card)  # attack_times = 2 from prefab


def _snowball_enhanced(state, card):
	give_enhance_40(state, card, 1, source=card)


_handler40('SNOWBALL', on_revealed=_snowball_reveal,
		   on_enhanced=_snowball_enhanced)


# COMBO_GRANTER 执鞭人: 攻击;本回合1友方生物攻击次数+1
def _combo_granter_reveal(state, card):
	verb_attack(state, card)
	pool = [c for c in alive_cards(state)
			if c.owner == card.owner and c.is_creature]
	target = select_targets_40(state, pool, lambda c: True, state.rng, 1)
	if target:
		target[0].attack_times_mod_round += 1


_handler40('COMBO_GRANTER', on_revealed=_combo_granter_reveal)


# WEAKENING_FIELD 瘴气 (非生物): 所有生物本回合攻击力-1
def _weakening_field_reveal(state, card):
	verb_weaken_all_creatures(state, 1)


_handler40('WEAKENING_FIELD', on_revealed=_weakening_field_reveal)


# RELIC_TRAINER 邪印 被动: 回合开始:强化1攻击力最低友方实体
def _relic_trainer_round_start(state, card, _payload):
	verb_give_min_attack_40(state, card, 1, state.rng, faction=card.owner)


_handler40('RELIC_TRAINER',
		   passive_events=[('round_start', None, _relic_trainer_round_start)])


# RIFT_GUIDE_4.0 献祭司事 (非生物): 放逐1友方信徒:埋葬2敌方现象
# One container: cost "own a believer" (CostNEffectContainer.
# CheckCost_HasOwnCardOfType) -> exile 1 believer -> bury 2 enemy phenomena.
# A failed cost leaves the WHOLE container inert, burial included (A11).
def _rift_guide_reveal(state, card):
	believer = select_targets_40(state, _believer_pool(state, card.owner),
								 lambda c: True, state.rng, 1)
	if not believer:
		return
	verb_exile(state, card, believer[0])
	verb_bury_targets(state, card, pred_phenomenon, state.rng,
					  faction=opp(card.owner), count=2)


_handler40('RIFT_GUIDE_4.0', on_revealed=_rift_guide_reveal)


# RIFT_REVIVER 以人易物 (非生物): 放逐1友方信徒: 每回合两次,复活2友方现象
# (cost = has-believer + gate mirror, Unity CheckCost_ReviveGateOpen: a spent
# gate or no available believer leaves the whole container inert — the exile
# never fires without its revive payoff; oncePerRound = 2)
def _rift_reviver_reveal(state, card):
	if not revive_gate_open(state, card):
		return
	believer = select_targets_40(state, _believer_pool(state, card.owner),
								 lambda c: True, state.rng, 1)
	if not believer:
		return
	verb_exile(state, card, believer[0])
	verb_revive(state, card, pred_phenomenon, state.rng,
				faction=card.owner, count=2)


_handler40('RIFT_REVIVER', on_revealed=_rift_reviver_reveal)


# WOKEN_HEX (creature with attack 0 since the 2026-12-15 card refresh, no attack container): 强化1敌方诅咒;苏醒:强化2敌方诅咒
def _woken_hex_reveal(state, card):
	verb_enhance_enemy_curse(state, card, 1)


def _woken_hex_awaken(state, card):
	verb_enhance_enemy_curse(state, card, 2)


_handler40('WOKEN_HEX', on_revealed=_woken_hex_reveal,
		   on_awaken=_woken_hex_awaken)


# RELIC_ATTACK_BURIAL 埋骨地 被动: 友方每次攻击时,埋葬卡组顶1卡
def _relic_attack_burial_event(state, card, payload):
	# AttackEffect.RaiseAttackEvents raises onAnyFriendlyCardAttacked for
	# self-attacks too (user ruling 2026-12-15).
	if payload.get('self') and not SELF_ATTACK_COUNTS_AS_FRIENDLY_40:
		return
	if payload['attacker'].owner == card.owner:
		verb_bury_deck_top(state, card, 1)


_handler40('RELIC_ATTACK_BURIAL',
		   passive_events=[('attack', None, _relic_attack_burial_event)])


# CURSE_SUMMONER 走阴人 (非生物): 每回合一次,复活1友方;复活1敌方诅咒
# Two ReviveEffect instances: only the friendly revive is gated (oncePerRound
# 1); the enemy-curse revive never is (backlog A8 — the card-level gate used
# to let the first revive spend the charge and fizzle the second).
def _curse_summoner_reveal(state, card):
	verb_revive(state, card, lambda c: True, state.rng, faction=card.owner,
				slot='revive 1 friend')
	verb_revive(state, card, pred_curse, state.rng, faction=opp(card.owner),
				slot='revive enemy curse')


_handler40('CURSE_SUMMONER', on_revealed=_curse_summoner_reveal)


# CURSE_THIRST_SHAMAN_4.0 (creature since the 2026-12-15 card refresh, no attack container):
# 敌方诅咒每有1攻击力:强化1友方生物
# Large-n fast path (ledger-noted approximation): the literal loop is O(n)
# full verb calls; for huge n the uniform per-point picks converge to a
# proportional split with a random remainder, which we distribute instead.
# n <= 200 keeps the literal per-point semantics.
SHAMAN_LITERAL_ENHANCE_CAP = 200


def _curse_thirst_shaman_reveal(state, card):
	curses = [c for c in state.deck
			  if c.cid == CURSE_TOKEN_CID and c.owner == opp(card.owner)]
	n = curses[0].atk if curses else 0
	if n <= SHAMAN_LITERAL_ENHANCE_CAP:
		for _ in range(max(n, 0)):
			verb_enhance(state, card, 1, pred_creature, state.rng,
						 faction=card.owner)
		return
	creatures = [c for c in state.deck
				 if c.owner == card.owner and c.is_creature
				 and not c.is_passive and not attack_masked_40(state, c)]
	if not creatures:
		return
	base, rem = divmod(max(n, 0), len(creatures))
	for c in creatures:
		if base:
			give_enhance_40(state, c, base, source=card)
	for _ in range(rem):
		c = creatures[state.rng.randrange(len(creatures))]
		give_enhance_40(state, c, 1, source=card)


_handler40('CURSE_THIRST_SHAMAN_4.0',
		   on_revealed=_curse_thirst_shaman_reveal)


# COMBO_STARTER 渴血者: 攻击;强化反应:攻击次数+1 (无限定 = 永续)
def _combo_starter_reveal(state, card):
	verb_attack(state, card)


def _combo_starter_enhanced(state, card):
	verb_add_attack_times(state, card, 1, permanent=True)


_handler40('COMBO_STARTER', on_revealed=_combo_starter_reveal,
		   on_enhanced=_combo_starter_enhanced)




# CURSE_THIRST_BEAST_4.0 噬咒兽: 敌方诅咒揭晓时:复活自身;攻击
def _curse_thirst_beast_reveal(state, card):
	verb_attack(state, card)


def _curse_thirst_beast_on_curse(state, card, _payload):
	revive_card_40(state, card, source=card)


_handler40('CURSE_THIRST_BEAST_4.0',
		   on_revealed=_curse_thirst_beast_reveal,
		   on_events=[('revealed',
					   lambda p, c: p['card'].cid == CURSE_TOKEN_CID
					   and p['card'].owner == opp(c.owner),
					   _curse_thirst_beast_on_curse)])


# DETERIORATION_4.0 蛊噬 (非生物):
# 强化2敌方诅咒;敌方诅咒每有3攻击力:再强化1
# (sequential reading: bonus computed from the curse's atk after the
# initial +2; ledger-noted as approximate)
def _deterioration_reveal(state, card):
	verb_enhance_enemy_curse(state, card, 2)
	curses = [c for c in state.deck
			  if c.cid == CURSE_TOKEN_CID and c.owner == opp(card.owner)]
	bonus = (curses[0].atk // 3) if curses else 0
	if bonus:
		verb_enhance_enemy_curse(state, card, bonus)


_handler40('DETERIORATION_4.0', on_revealed=_deterioration_reveal)


# DOOM_HERALD 报丧人: 攻击;复活1攻击力最高敌方;强化3敌方诅咒
def _doom_herald_reveal(state, card):
	verb_attack(state, card)
	pool = [c for c in graveyard_cards(state)
			if c.owner == opp(card.owner) and not c.is_passive]
	target = select_extreme_40(pool, lambda c: attack_now_40(state, c),
							   state.rng)
	if target:
		revive_card_40(state, target, source=card)
	verb_enhance_enemy_curse(state, card, 3)


_handler40('DOOM_HERALD', on_revealed=_doom_herald_reveal)


# HEXBLADE 咒刃: 攻击;每有1攻击力,强化1敌方诅咒
# Per-point granularity collapses exactly to a single +n enhance (same
# target, no randomness); n can reach the millions in 萨满 feedback decks.
def _hexblade_reveal(state, card):
	verb_attack(state, card)
	n = max(card.atk, 0)
	if n:
		verb_enhance_enemy_curse(state, card, n)


_handler40('HEXBLADE', on_revealed=_hexblade_reveal)


# RELIC_CURSE_GRAVE 勾魂簿 被动: 敌方诅咒揭晓时,埋葬1敌方
def _relic_curse_grave_event(state, card, payload):
	if payload['card'].cid == CURSE_TOKEN_CID and payload['card'].owner == opp(card.owner):
		verb_bury_targets(state, card, lambda c: True, state.rng,
						  faction=opp(card.owner))


_handler40('RELIC_CURSE_GRAVE',
		   passive_events=[('revealed', None, _relic_curse_grave_event)])


# RELIC_CURSE_REVIVAL 耳语唤尸 被动: 敌方诅咒揭晓时,复活1友方
def _relic_curse_revival_event(state, card, payload):
	if payload['card'].cid == CURSE_TOKEN_CID and payload['card'].owner == opp(card.owner):
		verb_revive(state, card, lambda c: True, state.rng,
					faction=card.owner)


_handler40('RELIC_CURSE_REVIVAL',
		   passive_events=[('revealed', None, _relic_curse_revival_event)])


# ---------------------------------------------------------------------------
# Rare batch (R)
# ---------------------------------------------------------------------------
# BATTLE_HORN 股骨号角 (非生物, 升R): 本回合友方实体攻击次数+1
def _battle_horn_reveal(state, card):
	for c in state.deck:
		if c.owner == card.owner and c.is_creature:
			c.attack_times_mod_round += 1


_handler40('BATTLE_HORN', on_revealed=_battle_horn_reveal)


# MASS_REVIVER 空墓园 (非生物, 升R): 复活3友方✦卡
def _mass_reviver_reveal(state, card):
	verb_revive(state, card, lambda c: c.rarity == 'normal', state.rng,
				faction=card.owner, count=3)


_handler40('MASS_REVIVER', on_revealed=_mass_reviver_reveal)


# DECIMATION 什一抽杀: 埋葬4友方,本回合每埋葬过1友方,埋葬数-1;攻击
def _decimation_reveal(state, card):
	# victim-side counter: cards of this side buried this round, any burier,
	# any card type (BuryMyCards_CountBasedOnFriendlyBuried).
	bury_n = max(4 - state.cards_buried_this_round[card.owner], 0)
	verb_bury_targets(state, card, lambda c: True, state.rng,
					  faction=card.owner, count=bury_n)
	verb_attack(state, card)


_handler40('DECIMATION', on_revealed=_decimation_reveal)


# QUAD_STRIKER 百臂巨人: 攻击x4 (prefab extra=3; desc dropped the xN text
# but field+MultiAttack tag agree — field is authoritative here)
def _quad_striker_reveal(state, card):
	verb_attack(state, card)


_handler40('QUAD_STRIKER', on_revealed=_quad_striker_reveal)


# REVIVING_STRIKER 无头武生: 攻击;遗言:攻击次数+1 (无限定=永续),复活自身
def _reviving_striker_reveal(state, card):
	verb_attack(state, card)


def _reviving_striker_buried(state, card):
	verb_add_attack_times(state, card, 1, permanent=True)
	revive_card_40(state, card, source=card)


_handler40('REVIVING_STRIKER', on_revealed=_reviving_striker_reveal,
		   on_buried=_reviving_striker_buried)


# SLIME_4.0 管道里的活物: 攻击;遗言:复制自身
def _slime_reveal(state, card):
	verb_attack(state, card)


def _slime_buried(state, card):
	verb_copy_self(state, card)


_handler40('SLIME_4.0', on_revealed=_slime_reveal,
		   on_buried=_slime_buried)


# GRAVE_MILLER 血肉磨坊: 攻击;埋葬2友方;埋葬卡组顶5卡
def _grave_miller_reveal(state, card):
	verb_attack(state, card)
	verb_bury_targets(state, card, lambda c: True, state.rng,
					  faction=card.owner, count=2)
	verb_bury_deck_top(state, card, 5)


_handler40('GRAVE_MILLER', on_revealed=_grave_miller_reveal)


# SWARM_CURSER 诅咒唱诗班 (非生物):
# 生成1信徒;每有1友方信徒,强化1敌方诅咒 (同目标+N,折叠为单次)
def _swarm_curser_reveal(state, card):
	verb_spawn_believer(state, card.owner, 1, source=card)
	n = len(_believer_pool(state, card.owner))
	if n:
		verb_enhance_enemy_curse(state, card, n)


_handler40('SWARM_CURSER', on_revealed=_swarm_curser_reveal)


# SWARM_QUEEN 黑圣母: 攻击;每有1攻击力,生成1信徒
def _swarm_queen_reveal(state, card):
	verb_attack(state, card)
	n = max(card.atk, 0)
	if n:
		verb_spawn_believer(state, card.owner, n, source=card)


_handler40('SWARM_QUEEN', on_revealed=_swarm_queen_reveal)


# RIFT_REAPER 血飨 (非生物): 放逐所有信徒,每放逐1,强化1友方实体
# Engine parity: container (1) ExileMyCardsWithTypeID(99) finishes BEFORE
# container (2) AttackGiverEffect.GiveAttackToXFriendly_BasedOnIntSO reads
# FriendlyExiledByOwnerThisRoundRef ONCE and boosts that many times
# (independent random picks, with replacement). The counter is per-round
# cumulative, so it also counts earlier self-side exiles (a believer's own
# ExileSelf revealed earlier in the round) — the boost can exceed the
# believers exiled here, or be non-zero with none at all.
def _rift_reaper_reveal(state, card):
	for believer in _believer_pool(state, card.owner):
		verb_exile(state, card, believer)
	n = state.exiled_friendly_this_round[card.owner]
	for _ in range(n):
		verb_enhance(state, card, 1, pred_creature, state.rng,
					 faction=card.owner)


_handler40('RIFT_REAPER', on_revealed=_rift_reaper_reveal)


# MILLBLADE 凌迟: 攻击;每有1攻击力,埋葬卡组顶1卡
def _millblade_reveal(state, card):
	verb_attack(state, card)
	n = max(card.atk, 0)
	if n:
		verb_bury_deck_top(state, card, n)


_handler40('MILLBLADE', on_revealed=_millblade_reveal)


# UNFINISHED_ROBOT_4.0 缝合人: 攻击;攻击力翻倍
def _robot_reveal(state, card):
	verb_attack(state, card)
	verb_double_attack(state, card)


_handler40('UNFINISHED_ROBOT_4.0', on_revealed=_robot_reveal)


# LAST_RITES 安魂弥撒 (非生物): 遗言:触发所有在墓地友方的遗言
def _last_rites_buried(state, card):
	for target in list(graveyard_cards(state)):
		if target.owner == card.owner and not target.is_passive:
			verb_trigger_deathrattle(state, target)


_handler40('LAST_RITES', on_buried=_last_rites_buried)


# DUO_REVIVER 阴婚 (非生物): 复活2友方✦✦卡
def _duo_reviver_reveal(state, card):
	verb_revive(state, card, lambda c: c.rarity == 'uncommon', state.rng,
				faction=card.owner, count=2)


_handler40('DUO_REVIVER', on_revealed=_duo_reviver_reveal)


# MASS_SACRIFICE (creature since the 2026-12-15 card refresh, no attack container): 埋葬所有友方;每埋葬1友方,生成1信徒
# One believer per card that actually moved (BuryEffect.lastSuccessfulBuryCount).
def _mass_sacrifice_reveal(state, card):
	buried = verb_bury_all_friendly_40(state, card)
	if buried:
		verb_spawn_believer(state, card.owner, len(buried), source=card)


_handler40('MASS_SACRIFICE', on_revealed=_mass_sacrifice_reveal)


# RELIC_HIVE 以血布道 被动: 友方攻击时,生成1信徒 (每段触发)
def _relic_hive_event(state, card, payload):
	if payload.get('self') and not SELF_ATTACK_COUNTS_AS_FRIENDLY_40:
		return
	if payload['attacker'].owner == card.owner:
		verb_spawn_believer(state, card.owner, 1, source=card)


_handler40('RELIC_HIVE',
		   passive_events=[('attack', None, _relic_hive_event)])


# RELIC_ATTACK_HEX 饲咒 被动: 友方攻击时,强化1敌方诅咒 (每段触发)
def _relic_attack_hex_event(state, card, payload):
	if payload.get('self') and not SELF_ATTACK_COUNTS_AS_FRIENDLY_40:
		return
	if payload['attacker'].owner == card.owner:
		verb_enhance_enemy_curse(state, card, 1)


_handler40('RELIC_ATTACK_HEX',
		   passive_events=[('attack', None, _relic_attack_hex_event)])


# RELIC_DEATH_KNELL 丧钟 被动: 友方苏醒时:触发其遗言
# batchContextSource (LastCardRevived): once per DISTINCT woken card per
# chain generation.
def _relic_death_knell_event(state, card, payload):
	if payload['card'].owner == card.owner:
		verb_trigger_deathrattle(state, payload['card'])


_handler40('RELIC_DEATH_KNELL',
		   passive_events=[('awaken', None, _relic_death_knell_event, True)])


# WEAPON_SPIRIT_4.0 妖刀 被动: 友方被强化时:强化1该友方 (per-target
# batchContextSource: reacts once per DISTINCT enhanced card per chain; its
# own +1 fires 'enhanced' again for the SAME card and stays blocked by the
# card+context guard key)
def _weapon_spirit_event(state, card, payload):
	if payload['card'].owner == card.owner:
		give_enhance_40(state, payload['card'], 1, source=card)


_handler40('WEAPON_SPIRIT_4.0',
		   passive_events=[('enhanced', None, _weapon_spirit_event, True)])


# RELIC_WHITE_BANNER 引魂幡 被动: 回合开始:置顶1友方攻击力最高生物
def _relic_white_banner_round_start(state, card, _payload):
	pool = [c for c in alive_cards(state)
			if c.owner == card.owner and c.is_creature]
	target = select_extreme_40(pool, lambda c: attack_now_40(state, c),
							   state.rng)
	if target:
		stage_to_top_40(state, target)


_handler40('RELIC_WHITE_BANNER',
		   passive_events=[('round_start', None,
							_relic_white_banner_round_start)])


def _container_cost_open_40(state, card, record):
	"""Whether a CostNEffectContainer with this wiring passes its cost check."""
	for check in record['cost_checks']:
		if check == 'CheckCost_HasOwnCardOfType':
			if not _believer_pool(state, card.owner):
				return False
		elif check == 'CheckCost_ReviveGateOpen':
			if not revive_gate_open(state, card):
				return False
		else:
			raise ValueError(f'[sim4] unmodelled trigger cost: {check}')
	if record['gate_source'] and not revive_gate_open(state, card):
		return False
	return True


def _record_trigger_containers_40(state, card, event):
	"""Book each opened CostNEffectContainer for the current combat/round."""
	records = CONTAINER_WIRING_40.get(card.cid, {}).get(event, ())
	n = sum(1 for record in records
			if _container_cost_open_40(state, card, record))
	if not n:
		return
	state.trigger_counts[(card.cid, card.owner)] += n
	state.trigger_counts_by_round[(card.cid, card.owner,
								   state.round_num)] += n
	state.trigger_event_counts[(card.cid, card.owner, event)] += n


def _run_counted_trigger_40(state, card, event, handler, *args):
	_record_trigger_containers_40(state, card, event)
	return handler(*args)


def _passive_trigger_allowed_40(card, timing, payload):
	"""Listener-side conditions that the sim checks inside passive handlers."""
	cid = card.cid
	if timing == 'attack':
		if payload.get('self') and not SELF_ATTACK_COUNTS_AS_FRIENDLY_40:
			return False
		return payload['attacker'].owner == card.owner
	if timing == 'any_buried':
		card_owner_matches = payload['card'].owner == card.owner
		if cid == 'DEATHBED_GRANT':
			return card_owner_matches and payload['card'].is_creature
		return card_owner_matches
	if timing == 'awaken':
		return payload['card'].owner == card.owner
	if timing == 'enhanced':
		return payload['card'].owner == card.owner
	if timing == 'revealed':
		return (payload['card'].cid == CURSE_TOKEN_CID
				and payload['card'].owner == opp(card.owner))
	return True


_AFTER_SHUFFLE_COUNTER_CIDS_40 = {
	'RELIC_GRAVE_CURSE', 'RELIC_BLOOD_PACT', 'RELIC_GRAVE_LORD',
	'RELIC_RIFT_OVERRIDE',
}


def _subscribe_count_only_trigger_40(state, card, timing, event, pred=None,
									 per_target=False):
	def count_trigger(_payload):
		_record_trigger_containers_40(state, card, event)
	state.bus.subscribe_trigger(timing, card, count_trigger, pred=pred,
								per_target=per_target)


def register_card_triggers_40(state, card):
	"""Attach the card's reveal/burial/awaken handlers to the registry.
	Returns False for handler-less cards (tokens / ledgered passives).

	There is NO per-round trigger gate in the engine: the only limiter inside
	one reveal cascade is the chain guard (Unity EffectChainManager
	EffectCanBeInvoked — the same (card, effect component) invokes once per
	chain generation, and CombatManager resets the generation after EVERY
	reveal via CloseOpenedChain/ResetGenerationGuards), and cycles across
	reveals are bounded by the budget guard (CombatBudgetGuard, mirrored by
	run_combat_40). Handlers are therefore subscribed directly.
	"""

	h = HANDLERS_40.get(card.cid)
	has_extra = (card.cid in _AFTER_SHUFFLE_COUNTER_CIDS_40
				 or card.cid in ('EXILE_BERSERKER', 'RELIC_CURSE_HASTE'))
	if not h and not has_extra:
		return False
	h = h or {}
	if card.reg_seq < 0:
		# Listener registration sequence (engine instantiation order, A7).
		card.reg_seq = state.next_reg_seq
		state.next_reg_seq += 1
	# The card's own OnMeXxx entries are RaiseSpecific targets: they run
	# before the cross-card listeners of the same engine moment, in component
	# order (EventBus40._dispatch_order_40).
	if h.get('on_revealed'):
		state.bus.subscribe_trigger(
			'revealed', card,
			(lambda p, c=card, f=h['on_revealed']:
				_run_counted_trigger_40(state, c, 'OnMeRevealed', f,
										state, c)),
			pred=lambda p, c=card: p['card'] is c, specific=True)
	if h.get('on_buried'):
		# ONE function object subscribed to TWO events: real burials fire
		# 'any_buried' and deathrattle triggers fire 'me_buried'
		# (verb_trigger_deathrattle mirrors DeathrattleTriggerEffect ->
		# storage.onMeBuried.RaiseSpecific, which raises ONLY the target's
		# own container). Sharing the object puts both paths under one
		# chain-guard key (card.id, id(handler)), so a real burial and a
		# trigger of the same card inside one chain generation count as ONE
		# invocation — the engine rule "same card + same effect component
		# once per generation".
		buried_f = (lambda p, c=card, f=h['on_buried']:
			_run_counted_trigger_40(state, c, 'OnMeBuried', f, state, c))
		buried_pred = lambda p, c=card: p['card'] is c
		for timing in ('any_buried', 'me_buried'):
			state.bus.subscribe_trigger(timing, card, buried_f,
										pred=buried_pred, specific=True)
	if h.get('on_awaken'):
		state.bus.subscribe_trigger(
			'awaken', card,
			(lambda p, c=card, f=h['on_awaken']:
				_run_counted_trigger_40(state, c, 'OnMeRevived', f, state, c)),
			pred=lambda p, c=card: p['card'] is c, specific=True)
	if h.get('on_enhanced'):
		# 强化反应: fires when THIS card gets enhanced.
		state.bus.subscribe_trigger(
			'enhanced', card,
			(lambda p, c=card, f=h['on_enhanced']:
				_run_counted_trigger_40(state, c, 'OnMeGainedAttack', f,
										state, c)),
			pred=lambda p, c=card: p['card'] is c, specific=True)
	if h.get('on_round_start'):
		state.bus.subscribe_trigger(
			'round_start', card,
			(lambda p, c=card, f=h['on_round_start']:
				_run_counted_trigger_40(state, c, 'BeforeRoundFinished', f,
										state, c)))
	if h.get('on_events'):
		# Card-scoped triggers on non-self timings (e.g. 敌方诅咒揭晓时).
		# pred signature: (payload, card); handler signature:
		# (state, card, payload).
		for timing, pred, f in h['on_events']:
			event = {'revealed': 'OnHostileCurseRevealed'}.get(timing)
			if not event:
				raise ValueError(f'[sim4] no count event mapping for '
								 f'{card.cid} on_events {timing}')
			state.bus.subscribe_trigger(
				timing, card,
				(lambda p, c=card, f=f, ev=event:
					_run_counted_trigger_40(state, c, ev, f, state, c, p)),
				pred=(lambda p, c=card, pr=pred: pr(p, c)) if pred else None)
	if h.get('passive_events'):
		# 被动: every matching event fires, NO per-round cap (2026-08-28
		# ruling); only the chain guard bounds a single open chain. A 4th
		# tuple element opts the container into per-target batch context
		# (batchContextSource): the guard key gains the payload card.
		for passive in h['passive_events']:
			timing, pred, f = passive[0], passive[1], passive[2]
			per_target = passive[3] if len(passive) > 3 else False
			event = {
				'attack': 'onAnyFriendlyCardAttacked',
				'any_buried': 'OnFriendlyCardBuried',
				'awaken': 'OnFriendlyCardRevived',
				'enhanced': 'OnFriendlyCardGainedAttack',
				'round_start': 'BeforeRoundFinished',
				'round_end': 'BeforeStartCardReveal',
				'revealed': 'OnHostileCurseRevealed',
			}[timing]
			state.bus.subscribe_trigger(
				timing, card,
				(lambda p, c=card, f=f, ev=event, tm=timing:
					_run_counted_trigger_40(state, c, ev, f, state, c, p)
					if _passive_trigger_allowed_40(c, tm, p)
					else f(state, c, p)),
				pred=pred, per_target=per_target)
	if card.cid in _AFTER_SHUFFLE_COUNTER_CIDS_40:
		_subscribe_count_only_trigger_40(state, card, 'after_shuffle',
										 'AfterShuffle')
	if card.cid == 'EXILE_BERSERKER':
		_subscribe_count_only_trigger_40(
			state, card, 'any_exiled', 'OnFriendlyCardExiled',
			pred=lambda p, c=card: p['card'].owner == c.owner,
			per_target=True)
	if card.cid == 'RELIC_CURSE_HASTE':
		_subscribe_count_only_trigger_40(
			state, card, 'revealed', 'OnHostileCurseRevealed',
			pred=lambda p, c=card: (p['card'].cid == CURSE_TOKEN_CID
									and p['card'].owner == opp(c.owner)))
	return True


def coverage_report_40():
	"""Zero-silent-skip check: every trial card is handled, ledgered, or
	implemented as an engine presence flag (e.g. RELIC_GRAVE_CURSE)."""
	flagged = {cid for cids in PASSIVE_PRESENCE_DEF_40.values()
			   for cid in cids}
	missing = sorted(set(CARD_POOL_40) - set(HANDLERS_40) - LEDGERED_40
					 - flagged)
	extra = sorted((set(HANDLERS_40) | LEDGERED_40) - set(CARD_POOL_40)
				   - {'JU_ON', 'RIFT', FATIGUE_TOKEN_CID})
	return missing, extra


def setup_combat_40(deck_a, deck_b, hp_max=None):
	state = GameState40(hp_max=hp_max)
	setup_start_card_40(state, Card40('START', 'N', is_start=True))
	for card in list(deck_a) + list(deck_b):
		add_alive_40(state, card, position='top')
	# combinedDeckZone keeps the deck-list order above; the LISTENERS register
	# in the engine's instantiation sequence (CombatManager.GatherDecks: side
	# A, then side B; engine_instantiation_order_40 per side), because every
	# Raise()-type event fires listeners newest-registered first (backlog A7).
	for card in (engine_instantiation_order_40(list(deck_a))
				 + engine_instantiation_order_40(list(deck_b))):
		register_card_triggers_40(state, card)
	_apply_passive_flags_40(state)
	state.hp_initial = dict(state.hp)
	return state


def _apply_passive_flags_40(state):
	"""Static-aura / rule-modifying passive presence. Passives are immovable,
	so a setup-time scan is exact for the whole combat."""
	flags = {}
	for key, cids in PASSIVE_PRESENCE_DEF_40.items():
		flags[key] = {side: sum(1 for c in state.deck
								if c.cid in cids and c.owner == side)
					  for side in ('A', 'B')}
	state.passive_flags = flags


PASSIVE_PRESENCE_DEF_40 = {
	# R-batch passives; defined here so resolve_attack_40 hooks are ready.
	'curse_haste': ('RELIC_CURSE_HASTE',),
	'blood_pact': ('RELIC_BLOOD_PACT',),
	'rift_override': ('RELIC_RIFT_OVERRIDE',),
	'grave_lord': ('RELIC_GRAVE_LORD',),
	'grave_curse': ('RELIC_GRAVE_CURSE',),
}


def run_combat_40(state, rng=None, max_rounds=MAX_ROUNDS_40,
				  max_reveals=MAX_TOTAL_REVEALS_40,
				  max_reveals_per_round=MAX_REVEALS_PER_ROUND_40):
	"""Full combat driver: rounds of reveal -> resolve -> settle until a side
	dies (HP-capped runs) or the combat ends as a FORCED DRAW because a
	budget cap tripped (CombatBudgetGuard parity: no winner, HP untouched).
	Death is checked after EVERY reveal (A15: CombatManager.RevealCards
	confirms HP before the next reveal), so the rest of a round is never
	revealed once a side hits 0. The engine's opening Start Card reveal
	(counted; its effect is the first shuffle) is mirrored before the loop.
	max_rounds <= 0 disables the round cap (loop until a death or another
	cap ends the combat). Returns the state."""
	if rng is not None:
		state.rng = rng
	# Caps ride on the state so reveal_top_40 can evaluate them per reveal,
	# the way CombatBudgetGuard.NotifyReveal does (counter already bumped).
	state.max_rounds = max_rounds
	state.max_total_reveals = max_reveals
	state.max_reveals_per_round = max_reveals_per_round
	place_passives_40(state)
	# Engine opening: the Start Card sits on top of the assembled deck, so it
	# is the combat's first reveal — counted like any other reveal
	# (RevealNextCardCore) — and its container runs the opening shuffle at
	# the top of the loop. At round index 0 only the total cap can trip.
	state.total_reveals += 1
	check_fatigue_by_reveals_40(state)
	if (state.max_total_reveals > 0
			and state.total_reveals >= state.max_total_reveals):
		state.forced_draw = 'total_reveals'
		state.round_force_clear = True
		return state
	while True:
		shuffle_round_40(state, state.rng)
		while True:
			card = reveal_top_40(state)
			if card is None:
				break  # only the start card (+ passives) remain
			if state.forced_draw in ('total_reveals', 'rounds'):
				return state
			if state.forced_draw == 'blowout':
				return state
			# 'revealed' handlers already ran inside reveal_top_40. Going back
			# to the bottom is NOT a burial (A1): deathrattles only fire when
			# an effect buries the card.
			settle_revealed_to_bottom_40(state, card)
			if state.forced_draw == 'blowout':
				return state   # raised inside this reveal's cascade
			# Engine parity (A15): RevealCards confirms HP before the next
			# reveal - a side at 0 ends the combat at once and the rest of
			# the round is never revealed. Both sides at 0 after the same
			# cascade is a natural draw (winner_of_40).
			a, b = state.hp['A'], state.hp['B']
			if (a is not None and a <= 0) or (b is not None and b <= 0):
				return state
		# The round's Start Card is revealed through the same path
		# (RevealNextCardCore counts every reveal before NotifyReveal): one
		# more reveal for the total cap, and — on a drained deck, which keeps
		# revealing one Start Card per round — the reveal where round
		# max_rounds trips. A round that still has cards trips the round cap
		# earlier, on its first real reveal inside reveal_top_40, so a combat
		# that runs out of rounds is always a forced draw, never decided by
		# comparing HP.
		state.total_reveals += 1
		check_fatigue_by_reveals_40(state)
		round_cap = (state.max_rounds > 0
					 and state.round_num >= state.max_rounds)
		if round_cap or (state.max_total_reveals > 0
						and state.total_reveals >= state.max_total_reveals):
			state.forced_draw = 'rounds' if round_cap else 'total_reveals'
			state.round_force_clear = True
			return state


def selftest_combat_40():
	"""Step 5 acceptance: full combats with real Common decks; every trial
	card handled or ledgered; no divergence; invariants hold."""
	missing, extra = coverage_report_40()
	assert not missing, f'cards without handler/ledger: {missing}'
	assert not extra, f'handlers for unknown cids: {extra}'

	rng = random.Random(1055)
	deck_a = [build_card40(cid, 'A') for cid in (
		'GRAVE_FIST', 'SPIKE_SKELETON_4.0', 'WOKEN_BLADE', 'RIFT_ACOLYTE',
		'HEXER', 'SOLDIER_SKELETON_4.0', 'TWIN_STRIKER', 'AVENGER_4.0',
		'ELITE_REVIVER', 'SYSTEM_INCREASE_HP_MAX')]
	deck_b = [build_card40(cid, 'B') for cid in (
		'GRAVE_DREDGER', 'LAST_GIFT', 'BLACKSMITH_4.0', 'RIFT_SHEPHERD',
		'CURSE_REVIVER', 'SACRIFICIAL_SPIRIT', 'WAR_TRAINER',
		'BEAST_REVIVER', 'SPIRIT_CALLER', 'RIFT_INSECT_4.0')]

	state = setup_combat_40(deck_a, deck_b, hp_max=25)
	# HP_MAX is a shop-purchase grant, not a combat-start aura.
	assert state.hp['A'] == 25, f'combat-start HP changed: {state.hp}'
	run_combat_40(state, rng, max_rounds=12)
	assert state.divergence is None, f'divergence: {state.divergence}'
	assert len(check_invariants_40(state)) == 0, check_invariants_40(state)
	assert 1 <= state.round_num <= 12, f'round count odd: {state.round_num}'
	assert state.hp['A'] <= 0 or state.hp['B'] <= 0, \
		'combat ended without a death'
	# Curse axis: a curse-enhancing card must have GENERATED a JU_ON (no
	# native curses) and a deck never holds more than one. WHICH side got
	# theirs depends on the shuffle — GRAVE_DREDGER can bury an unrevealed
	# HEXER — so the check is per-side, not "HEXER must have fired".
	curses = [c for c in state.deck if c.cid == 'JU_ON']
	assert 1 <= len(curses) <= 2, f'curse generation broken: {len(curses)}'
	assert all(sum(1 for c in curses if c.owner == side) <= 1
			   for side in ('A', 'B')), 'max one curse per deck'
	# Damage happened on at least one side; curse/believer axis exercised.
	spawned_believers = sum(1 for c in state.deck if c.is_believer)
	assert spawned_believers > 0, 'no believers spawned'
	assert state.bus.fired['attack'] > 0
	assert state.bus.fired['any_buried'] > 0
	assert state.bus.fired['awaken'] > 0, 'awaken axis never exercised'

	# Deterministic seed smoke: a few full runs stay healthy.
	for seed in range(5):
		s = setup_combat_40(
			[build_card40(cid, 'A') for cid in (
				'GRAVE_FIST', 'SPIKE_SKELETON_4.0', 'HEXER',
				'WAKING_FIGHTER', 'RIFT_SHEPHERD')],
			[build_card40(cid, 'B') for cid in (
				'GRAVE_DREDGER', 'SOLDIER_SKELETON_4.0', 'TWIN_STRIKER',
				'RIFT_INSECT_4.0', 'WOKEN_BLADE', 'LAST_GIFT')],
			hp_max=25)
		run_combat_40(s, random.Random(seed), max_rounds=20)
		assert s.divergence is None, f'seed {seed}: {s.divergence}'
		assert len(check_invariants_40(s)) == 0, (seed, check_invariants_40(s))
	print(f'[sim5] selftest combat 40 PASS: {len(HANDLERS_40)} handlers + '
		  f'{len(LEDGERED_40)} ledgered, combats healthy, coverage complete')


# ---------------------------------------------------------------------------
# Step 6: calibration, stats & reporting (Common trial)
# ---------------------------------------------------------------------------
COMBAT_POOL_40 = [cid for cid, info in CARD_POOL_40.items()
				  if info['take_up_space']]
AXIS_TAG_40 = {
	'revive': 'Revive', 'deathrattle': 'DeathRattle', 'believer': 'Believer',
	'bury': 'Bury', 'curse': 'Curse', 'enhance': 'Enhance', 'awaken': 'Awaken',
}


class CombatStats:
	"""Per-combat stats collected from bus events (no engine coupling).

	The original cid-only counters drive the balance report.  The *_by,
	per-round ledgers, triggers and attack snapshots are the main-source
	contract for the result screen and for the match export (B4).  Tuple
	keys stay Python-side; match records use settlement_rows_40().
	"""

	def __init__(self, state):
		self.state = state  # kept for passive-flag reads (blood-pact filter)
		self.reveals = Counter()
		self.dmg = Counter()
		self.awakens = Counter()
		self.burials = Counter()
		self.bury_by = Counter()     # source cid -> buries caused (Bury>F+E)
		self.generated = Counter()   # (cid, owner) -> count
		self.gen_by = Counter()      # creator cid -> generated count (Gen)
		self.curse_enh = Counter()   # source cid -> amount
		self.attack_events = 0
		self.max_attack = 0          # largest single attack (all segments)
		# B2: populated by the live count-only triggers, then read here by
		# the result-screen and match-export layers instead of raw reveals.
		self.triggers = state.trigger_counts
		self.r_trig = state.trigger_counts_by_round
		# B4: per-side and per-round settlement ledgers (formerly
		# PerSideStats in the replay capture).
		self.reveals_by = Counter()  # (cid, owner) -> reveals
		self.dmg_by = Counter()      # (cid, owner, victim_owner) -> actual
		self.attacks_by = {}         # (cid, owner) -> (events, segments)
		self.awakens_by = Counter()  # (cid, owner) -> times revived
		self.revive_sources = Counter()  # source cid -> revives triggered
		self.burials_by = Counter()  # (cid, owner) -> times buried
		self.generated_by = self.generated
		self.enh_by = Counter()      # curse target only: (source, owner) -> amount
		self.enh_giv_by = Counter()  # all targets: (source, owner, round) -> amount
		self.enh_rec_by = Counter()  # all targets: (target, owner, round) -> amount
		self.gen_src_by = Counter()  # (creator cid, owner, round) -> count
		self.max_hit = 0
		self.dropped_nogate = 0
		self.dropped_bloodpact = 0
		self.r_dmg = Counter()       # (cid, owner, round) -> non-self actual
		self.r_dmg_self = Counter()  # (cid, owner, round) -> self actual
		self.r_buried = Counter()    # (cid, owner, round) -> times buried
		self.r_enh = Counter()       # curse-target source amounts by round
		self.r_rev = Counter()       # (source cid, source owner, round) -> revives
		self.r_gen = Counter()       # (cid, owner, round) -> generated
		self.bury_src_by = Counter()  # (source, source_owner, victim_owner, round)
		bus = state.bus
		bus.subscribe('revealed', self._on_revealed)
		bus.subscribe('attack', self._on_attack)
		bus.subscribe('awaken', self._on_awaken)
		bus.subscribe('any_buried', self._on_buried)
		bus.subscribe('card_generated', self._on_generated)
		bus.subscribe('enhanced', self._on_enhanced)

	def _on_revealed(self, p):
		c = p['card']
		self.reveals[c.cid] += 1
		self.reveals_by[(c.cid, c.owner)] += 1

	def _on_awaken(self, p):
		c = p['card']
		self.awakens[c.cid] += 1
		self.awakens_by[(c.cid, c.owner)] += 1
		source = p.get('source_cid') or '(none)'
		self.revive_sources[source] += 1
		self.r_rev[(source, p.get('source_owner') or c.owner,
				   self.state.round_num)] += 1

	def _on_generated(self, p):
		c = p['card']
		rnd = self.state.round_num
		self.generated[(c.cid, c.owner)] += 1
		self.r_gen[(c.cid, c.owner, rnd)] += 1
		# Engine parity (2026-12-07 fidelity fix 4): Unity
		# RegisterGeneratedCard credits the creator's CardsGenerated.
		if p.get('creator'):
			creator = p['creator']
			self.gen_by[creator.cid] += 1
			self.gen_src_by[(creator.cid, creator.owner, rnd)] += 1

	def _on_buried(self, p):
		c = p['card']
		rnd = self.state.round_num
		self.burials[c.cid] += 1
		self.burials_by[(c.cid, c.owner)] += 1
		self.r_buried[(c.cid, c.owner, rnd)] += 1
		# Engine parity (2026-12-06 fidelity fix 3): attribute the burial to
		# its source (Unity RecordBury). 'any_buried' only fires for real
		# BuryEffect moves — the reveal-to-bottom settle is not a burial and
		# never reaches this ledger.
		if p.get('source'):
			source = p['source']
			self.bury_by[source.cid] += 1
			self.bury_src_by[(source.cid, source.owner, c.owner, rnd)] += 1

	def _on_attack(self, p):
		attacker = p['attacker']
		self.attack_events += 1
		if p['total'] <= 0:
			self.dropped_nogate += 1
			return
		# RELIC_BLOOD_PACT parity (AttackEffect.BloodPactConvertsDamage,
		# 2026-12-06 fidelity fix): converted hits deal NO HP loss, so Unity
		# never reaches RecordDamage — keep them out of the damage and
		# max-hit ledgers. The action itself still happened: attack_events
		# counts it and per-segment reactions still fire. Self-attacks are
		# never converted (A18), so they keep their ledger entry even under
		# blood pact.
		if not p.get('self') and self.state.passive_flags.get(
				'blood_pact', {}).get(attacker.owner, 0):
			self.dropped_bloodpact += 1
			return
		# Backlog A4 (CombatPerCardStatsTracker.RecordDamage gets the HP the
		# victim actually lost): overkill past 0 HP is not damage.
		actual = p.get('actual', p['total'])
		self.dmg[attacker.cid] += actual
		self.dmg_by[(attacker.cid, attacker.owner, p['target_owner'])] += actual
		rnd = self.state.round_num
		key = (attacker.cid, attacker.owner, rnd)
		if p['target_owner'] != attacker.owner:
			self.r_dmg[key] += actual
		else:
			self.r_dmg_self[key] += actual
		key2 = (attacker.cid, attacker.owner)
		ev, seg = self.attacks_by.get(key2, (0, 0))
		self.attacks_by[key2] = (ev + 1, seg + p['segments'])
		if p['total'] > self.max_attack:
			self.max_attack = p['total']
			self.max_hit = p['total']

	def _on_enhanced(self, p):
		t = p['card']
		rnd = self.state.round_num
		source = p.get('source')
		if source:
			self.enh_giv_by[(source.cid, source.owner, rnd)] += p['amount']
		self.enh_rec_by[(t.cid, t.owner, rnd)] += p['amount']
		if t.cid == CURSE_TOKEN_CID and source:
			self.curse_enh[source.cid] += p['amount']
			self.enh_by[(source.cid, source.owner)] += p['amount']
			self.r_enh[(source.cid, source.owner, rnd)] += p['amount']


def settlement_rows_40(stats, deck_a, deck_b):
	"""Build the JSON-ready result-screen rows from a finished CombatStats.

	This is the one row-shaping implementation shared by the batch export
	and the result-stats replay capture.  Keys mirror the Unity chart
	contract: damage to opponent/self, triggers, burial caused/suffered,
	revive caused/suffered, attack given/received, generation, plus the
	attack event/segment telemetry and sparse per-round buckets.
	"""
	rows = {}
	for side, deck in (('A', deck_a), ('B', deck_b)):
		for card in deck:
			key = (card.cid, side)
			rows.setdefault(key, {'copies': 0, 'generated': 0})
			rows[key]['copies'] += 1
	for (cid, owner), n in stats.generated_by.items():
		key = (cid, owner)
		rows.setdefault(key, {'copies': 0, 'generated': 0})
		rows[key]['generated'] += n

	out_rows = []
	for (cid, side), info in sorted(rows.items()):
		enemy = 'B' if side == 'A' else 'A'
		ev, seg = stats.attacks_by.get((cid, side), (0, 0))

		def rounds_of(d):
			return sorted((k[2], v) for k, v in d.items()
						  if k[0] == cid and k[1] == side and v > 0)

		rev_rounds = sorted((k[2], v) for k, v in stats.r_rev.items()
							if k[0] == cid and k[1] == side and v > 0)
		bury_pairs = [(k[2], k[3], v)
					  for k, v in stats.bury_src_by.items()
					  if k[0] == cid and k[1] == side]
		bury_by = sum(v for _vo, _r, v in bury_pairs)
		bury_f = sum(v for vo, _r, v in bury_pairs if vo == side)
		bury_e = sum(v for vo, _r, v in bury_pairs if vo != side)
		bury_rounds = {}
		for _vo, rnd, v in bury_pairs:
			bury_rounds[rnd] = bury_rounds.get(rnd, 0) + v
		giv_pairs = sorted((k[2], v) for k, v in stats.enh_giv_by.items()
						   if k[0] == cid and k[1] == side and v > 0)
		rec_pairs = sorted((k[2], v) for k, v in stats.enh_rec_by.items()
						   if k[0] == cid and k[1] == side and v > 0)
		out_rows.append({
			'cid': cid, 'side': side,
			'copies': info['copies'], 'generated': info['generated'],
			'dmgOpp': stats.dmg_by.get((cid, side, enemy), 0),
			'dmgSelf': stats.dmg_by.get((cid, side, side), 0),
			'trig': stats.triggers.get((cid, side), 0),
			'buried': stats.burials_by.get((cid, side), 0),
			'revived': stats.awakens_by.get((cid, side), 0),
			'curseEnh': stats.enh_by.get((cid, side), 0),
			'attackEvents': ev, 'attackSegments': seg,
			'buryBy': bury_by, 'buryF': bury_f, 'buryE': bury_e,
			'revSrc': sum(v for k, v in stats.r_rev.items()
						  if k[0] == cid and k[1] == side),
			'genBy': sum(v for k, v in stats.gen_src_by.items()
						 if k[0] == cid and k[1] == side),
			'enhG': sum(v for _r, v in giv_pairs),
			'enhRec': sum(v for _r, v in rec_pairs),
			'rounds': {
				'dmg': rounds_of(stats.r_dmg),
				'dmgSelf': rounds_of(stats.r_dmg_self),
				'trig': rounds_of(stats.r_trig),
				'buried': rounds_of(stats.r_buried),
				'rev': rev_rounds,
				'bury': sorted(bury_rounds.items()),
				'gen': sorted((k[2], v) for k, v in stats.r_gen.items()
							  if k[0] == cid and k[1] == side and v > 0),
				'enhG': giv_pairs,
				'enhRec': rec_pairs,
				'genBy': sorted((k[2], v) for k, v in stats.gen_src_by.items()
								if k[0] == cid and k[1] == side and v > 0),
			},
		})
	return out_rows


def _combat_stats_record_40(stats, deck_a, deck_b):
	"""Serialize one combat's stats for the match JSONL export."""
	return {
		'dmg': dict(stats.dmg),
		'reveals': dict(stats.reveals),
		'awakens': dict(stats.awakens),
		'burials': dict(stats.burials),
		'gen_by': dict(stats.gen_by),
		'bury_by': dict(stats.bury_by),
		'curse_enh': dict(stats.curse_enh),
		'max_attack': stats.max_attack,
		'believers': {f'{cid}|{owner}': n for (cid, owner), n
					  in stats.generated.items()},
		'triggers': {f'{cid}|{owner}': n for (cid, owner), n
					 in sorted(stats.triggers.items())},
		'fidelity_dropped': {
			'atk_le_0_noop': stats.dropped_nogate,
			'blood_pact_converted': stats.dropped_bloodpact,
		},
		'rows': settlement_rows_40(stats, deck_a, deck_b),
	}


def conservation_ok_40(state):
	"""HP flow check: ledgered attack damage == actual HP loss per side."""
	if state.hp_initial is None:
		return True
	for owner in ('A', 'B'):
		if state.hp_initial[owner] is None:
			continue
		loss = state.hp_initial[owner] - state.hp[owner]
		if loss != state.damage_dealt[owner]:
			return False
	return True


def build_deck_40(owner, size, rng, axis=None):
	"""Random deck with replacement; axis-conditioned when given (axis cards
	fill at least half the slots, rest drawn from the full combat pool)."""
	deck = []
	if axis:
		axis_cids = [cid for cid in COMBAT_POOL_40
					 if AXIS_TAG_40[axis] in (CARD_POOL_40[cid]['tags'] or [])]
		deck += [rng.choice(axis_cids) for _ in range(size - size // 2)]
	while len(deck) < size:
		deck.append(rng.choice(COMBAT_POOL_40))
	rng.shuffle(deck)
	return [build_card40(cid, owner) for cid in deck]


def winner_of_40(state):
	"""Battle outcome: A / B / None(draw, forced draw or undecided under
	no-HP). A budget-cap forced draw (CombatBudgetGuard) has no winner
	regardless of the remaining HP."""
	if state.forced_draw is not None:
		return None
	a, b = state.hp['A'], state.hp['B']
	if a is not None and a <= 0 and b is not None and b <= 0:
		return None
	if a is not None and a <= 0:
		return 'B'
	if b is not None and b <= 0:
		return 'A'
	if a is not None and b is not None:
		if a > b:
			return 'A'
		if b > a:
			return 'B'
	return None


def run_batch_40(sessions, size, hp_max, axis=None, rng=None, sink=None):
	"""Run a batch of combats; aggregate per-cid stats over healthy runs.

	Returns (agg, diverged): agg holds round totals and per-cid Counters
	(reveals/dmg/awakens/burials/curse_enh keyed by cid, believers keyed by
	(cid, owner), wins/presence keyed by cid); diverged counts runs dropped
	for engine divergence or conservation failure.
	sink: optional per-match callback (attribution step 1). Fires for EVERY
	combat, healthy or diverged, with a JSON-ready dict (deck cid lists,
	winner, rounds, hp_final, healthy flag, divergence reason, forced-draw
	reason, per-cid stats).
	"""
	rng = rng or random.Random()
	agg = {'rounds': 0, 'reveals': Counter(), 'dmg': Counter(),
		   'awakens': Counter(), 'burials': Counter(),
		   'curse_enh': Counter(), 'believers': Counter(),
		   'wins': Counter(), 'presence': Counter(), 'combats': 0,
		   'forced_draws': Counter()}
	diverged = 0
	for _ in range(sessions):
		deck_a = build_deck_40('A', size, rng, axis)
		deck_b = build_deck_40('B', size, rng, axis)
		state = setup_combat_40(deck_a, deck_b, hp_max=hp_max)
		stats = CombatStats(state)
		run_combat_40(state, rng)
		winner = winner_of_40(state)
		# Counted before the unhealthy drop so blowouts (which trip
		# divergence) are still visible in the forced-draw tally.
		if state.forced_draw:
			agg['forced_draws'][state.forced_draw] += 1
		if sink is not None:
			sink({
				'deck_a': [c.cid for c in deck_a],
				'deck_b': [c.cid for c in deck_b],
				'winner': winner,
				'rounds': state.round_num,
				'hp_final': {'A': state.hp['A'], 'B': state.hp['B']},
				'healthy': not (state.divergence
								or not conservation_ok_40(state)),
				'divergence': state.divergence,
				'forced': state.forced_draw,
				'stats': _combat_stats_record_40(stats, deck_a, deck_b),
			})
		if state.divergence or not conservation_ok_40(state):
			diverged += 1
			continue
		agg['combats'] += 1
		agg['rounds'] += state.round_num
		agg['reveals'] += stats.reveals
		agg['dmg'] += stats.dmg
		agg['awakens'] += stats.awakens
		agg['burials'] += stats.burials
		agg['curse_enh'] += stats.curse_enh
		agg['believers'] += stats.generated
		for cid in (c.cid for c in deck_a):
			agg['presence'][cid] += 1
			if winner == 'A':
				agg['wins'][cid] += 1
		for cid in (c.cid for c in deck_b):
			agg['presence'][cid] += 1
			if winner == 'B':
				agg['wins'][cid] += 1
	return agg, diverged


def selftest_sanity_40():
	"""Step 6 sanity checklist: HP conservation, empty-deck basis, 12xX
	pressure decks, loop truncation under the budget guard (the engine has
	no per-round trigger gate — the per-round reveal cap is what bounds a
	flood)."""
	rng = random.Random(600)

	# 1) Conservation: ledgered damage == HP loss on every capped combat.
	for i in range(30):
		state = setup_combat_40(build_deck_40('A', 6, rng),
								build_deck_40('B', 6, rng), hp_max=25)
		run_combat_40(state, rng, max_rounds=10)
		assert state.divergence is None, (i, state.divergence)
		assert conservation_ok_40(state), f'conservation broken at combat {i}'
	print('[sim6] sanity conservation: 30/30 combats balanced')

	# 2) Empty basis: start card only -> no attacks, no HP change. The engine
	# reveals the Start Card once per round (RevealNextCardCore counts it),
	# starting with the opening reveal before round 1, so a drained deck ends
	# as a round-cap forced draw with both sides alive — never by comparing
	# HP. max_rounds 3: opening + 3 round-boundary Start Cards = 4 reveals.
	state = setup_combat_40([], [], hp_max=25)
	run_combat_40(state, rng, max_rounds=3)
	assert state.divergence is None
	assert state.bus.fired['attack'] == 0
	assert state.hp == {'A': 25, 'B': 25}
	assert state.forced_draw == 'rounds', state.forced_draw
	assert state.round_num == 3, state.round_num
	assert state.total_reveals == 4, state.total_reveals
	assert winner_of_40(state) is None
	print('[sim6] sanity empty basis: no-card combat is inert, then a '
		'round-cap forced draw (opening + 3 round-boundary Start Card '
		'reveals)')

	# 3) 12xX pressure decks: every handler cid must stay bounded.
	for cid in sorted(HANDLERS_40):
		deck_a = [build_card40(cid, 'A') for _ in range(12)]
		deck_b = [build_card40(cid, 'B') for _ in range(12)]
		state = setup_combat_40(deck_a, deck_b, hp_max=25)
		run_combat_40(state, rng, max_rounds=6)
		assert state.divergence is None, f'{cid}: {state.divergence}'
		assert len(check_invariants_40(state)) == 0, cid
	assert True
	print('[sim6] sanity pressure: 12xX decks stable for all '
		  f'{len(HANDLERS_40)} handler cids')

	# 4) Loop truncation: self-revive flood must keep rounds advancing with
	# bounded reveals. No per-round trigger gate exists in the engine, so the
	# budget bound is the per-round reveal cap (CombatBudgetGuard
	# .maxRevealsPerRound) times the round count. High HP keeps it alive
	# 6 rounds.
	deck_a = [build_card40('SOLDIER_SKELETON_4.0', 'A') for _ in range(12)]
	deck_b = [build_card40('SOLDIER_SKELETON_4.0', 'B') for _ in range(12)]
	state = setup_combat_40(deck_a, deck_b, hp_max=999)
	run_combat_40(state, rng, max_rounds=6)
	assert state.divergence is None and state.round_num == 6
	assert state.bus.fired['revealed'] <= MAX_REVEALS_PER_ROUND_40 * 6, \
		'reveal flood'
	print('[sim6] sanity loop truncation: self-revive flood bounded '
		  f"({state.bus.fired['revealed']} reveals / 6 rounds)")

	# 5) Per-round reveal cap (CombatBudgetGuard.maxRevealsPerRound): capped
	# cards are still popped and settled but fire no effect; the round
	# boundary clears the flag (HandleNewRoundStart) so effects resume.
	rng5 = random.Random(605)
	deck_a = [build_card40('TWIN_STRIKER', 'A') for _ in range(6)]
	deck_b = [build_card40('TWIN_STRIKER', 'B') for _ in range(6)]
	state = setup_combat_40(deck_a, deck_b, hp_max=999)
	state.max_reveals_per_round = 3
	fired_at_round_start = []
	state.bus.subscribe('round_start',
						lambda p: fired_at_round_start.append(
							state.bus.fired['revealed']))
	run_combat_40(state, rng5, max_rounds=3, max_reveals_per_round=3)
	# 2 x 24 real reveals + the opening and two round-boundary Start Card
	# reveals (28); round 3's first reveal is where the round cap (3) trips.
	assert state.round_num == 3 and state.total_reveals == 28, \
		(state.round_num, state.total_reveals)
	assert state.forced_draw == 'rounds', state.forced_draw
	assert state.divergence is None, state.divergence
	assert fired_at_round_start[0] == 0 and len(fired_at_round_start) == 3, \
		fired_at_round_start
	fired_r1 = fired_at_round_start[1] - fired_at_round_start[0]
	fired_r2 = fired_at_round_start[2] - fired_at_round_start[1]
	# Engine formula (increment, then NotifyReveal checks >= cap): the cap-th
	# card itself is skipped, so cap 3 fires at most 3 (exactly 2) per round.
	assert fired_r1 <= 3 and fired_r2 <= 3, f'{fired_r1}/{fired_r2}'
	assert fired_r1 == 2 and fired_r2 == 2, \
		f'effects must resume next round: {fired_r1}/{fired_r2}'
	print('[sim6] sanity budget per-round cap PASS: <=3 effects/round '
		  '(2 fired, cap-th skipped), 24 reveals popped+settled per round, '
		  'resume next round')

	# 6) Total reveal cap (CombatBudgetGuard.maxTotalReveals): the combat
	# force-concludes as a draw — the tripping card gets no effect (3 fired
	# for 5 reveals), no HP touched, no divergence, no winner.
	deck_a = [build_card40('TWIN_STRIKER', 'A') for _ in range(6)]
	deck_b = [build_card40('TWIN_STRIKER', 'B') for _ in range(6)]
	state = setup_combat_40(deck_a, deck_b, hp_max=999)
	run_combat_40(state, rng5, max_reveals=5)
	assert state.forced_draw == 'total_reveals', state.forced_draw
	assert state.divergence is None, state.divergence
	assert state.total_reveals == 5, state.total_reveals
	assert state.bus.fired['revealed'] == 3, state.bus.fired['revealed']
	assert winner_of_40(state) is None
	print('[sim6] sanity budget total cap PASS: draw at 5 reveals, '
		  '3 effects fired, no winner')
	# Every Start Card reveal counts, beginning with the opening one (the
	# Start Card is on top of the assembled deck): cap 1 trips before any
	# card is revealed.
	state = setup_combat_40(deck_a, deck_b, hp_max=999)
	run_combat_40(state, rng5, max_reveals=1)
	assert state.forced_draw == 'total_reveals', state.forced_draw
	assert state.round_num == 0 and state.total_reveals == 1, \
		(state.round_num, state.total_reveals)
	assert state.bus.fired['revealed'] == 0, state.bus.fired['revealed']
	print('[sim6] sanity budget total cap PASS: opening Start Card reveal '
		  'counts (cap 1 trips before the first shuffle)')
	# The round-boundary Start Card reveal counts too: with one striker per
	# side a round is 2 real reveals + 1 Start Card reveal, so cap 4 trips
	# on the round boundary (round 1) instead of on round 2's first card.
	deck_a = [build_card40('TWIN_STRIKER', 'A')]
	deck_b = [build_card40('TWIN_STRIKER', 'B')]
	state = setup_combat_40(deck_a, deck_b, hp_max=999)
	run_combat_40(state, rng5, max_reveals=4)
	assert state.forced_draw == 'total_reveals', state.forced_draw
	assert state.round_num == 1, state.round_num
	assert state.total_reveals == 4, state.total_reveals
	assert state.bus.fired['revealed'] == 2, state.bus.fired['revealed']
	print('[sim6] sanity budget total cap PASS: Start Card reveal counts '
		  '(cap 4 trips on the round boundary)')

	# 7) Round cap (CombatBudgetGuard.maxRounds; roundNumRef during round k
	# == the sim's round_num): round max_rounds trips on its FIRST reveal,
	# before any effect of that round runs. Round 1 plays in full (12
	# effects), then round 2's first reveal force-concludes as a draw.
	deck_a = [build_card40('TWIN_STRIKER', 'A') for _ in range(6)]
	deck_b = [build_card40('TWIN_STRIKER', 'B') for _ in range(6)]
	state = setup_combat_40(deck_a, deck_b, hp_max=999)
	run_combat_40(state, rng5, max_rounds=2)
	assert state.forced_draw == 'rounds', state.forced_draw
	assert state.round_num == 2, state.round_num
	assert state.total_reveals == 15, state.total_reveals
	assert state.bus.fired['revealed'] == 12, state.bus.fired['revealed']
	assert state.divergence is None, state.divergence
	assert winner_of_40(state) is None
	print('[sim6] sanity budget round cap PASS: round 2 first reveal is a '
		  'draw, no winner')

	# 8) Spawn blowout guard (sim-only, SPAWN_BLOWOUT_40): a SWARM_QUEEN with
	# its attack pushed past the cap must trip the blowout and return fast
	# instead of hanging on millions of spawn requests.
	deck_a = [build_card40('SWARM_QUEEN', 'A'),
			  build_card40('TWIN_STRIKER', 'A'),
			  build_card40('TWIN_STRIKER', 'A')]
	deck_b = [build_card40('TWIN_STRIKER', 'B') for _ in range(3)]
	state = setup_combat_40(deck_a, deck_b, hp_max=999)
	queen = next(c for c in state.deck if c.cid == 'SWARM_QUEEN')
	queen.enhance_total = 30000
	run_combat_40(state, rng5)
	assert state.forced_draw == 'blowout', state.forced_draw
	assert str(state.divergence).startswith('blowout'), state.divergence
	assert state.spawned_total < SPAWN_BLOWOUT_40, state.spawned_total
	assert len(state.deck) < 100, len(state.deck)
	print('[sim6] sanity budget blowout PASS: queen spawn ring stopped '
		  f'(deck={len(state.deck)}, spawned={state.spawned_total})')
	# Single-call guard on a fresh state.
	state2 = setup_combat_40([], [])
	assert verb_spawn_believer(state2, 'A', 30000) == []
	assert state2.forced_draw == 'blowout', state2.forced_draw
	assert str(state2.divergence).startswith('blowout'), state2.divergence
	print('[sim6] sanity budget blowout single-call PASS: 30000-spawn '
		  'request rejected with []')

	# 9) A15: death is checked after EVERY reveal (CombatManager.RevealCards
	# confirms HP before the next reveal). With hp_max 1 the first reveal's
	# x2 attack kills the opposing player, so the round stops after one
	# reveal and the rest is never revealed.
	deck_a = [build_card40('TWIN_STRIKER', 'A') for _ in range(6)]
	deck_b = [build_card40('TWIN_STRIKER', 'B') for _ in range(6)]
	state = setup_combat_40(deck_a, deck_b, hp_max=1)
	first_revealed = []
	state.bus.subscribe('revealed',
						lambda p: first_revealed.append(p['card'].owner))
	run_combat_40(state, rng, max_rounds=2)
	assert state.bus.fired['revealed'] == 1, state.bus.fired['revealed']
	assert state.round_num == 1, state.round_num
	assert state.forced_draw is None, state.forced_draw
	assert len(alive_cards(state)) == 11, len(alive_cards(state))
	# The winner is the first revealed card's OWNER: its attack killed the
	# opposing player.
	assert winner_of_40(state) == first_revealed[0], \
		(winner_of_40(state), first_revealed)
	print('[sim6] sanity A15 single death PASS: 1 reveal ends the round, '
		  f'11 alive, winner {winner_of_40(state)}')

	# 10) A15: both sides at 0 after the SAME reveal cascade is a natural
	# draw (CombatOutcomeResolver.Resolve). The listener stands for a
	# "hit back when damaged" reaction and drives the attacker's owner to 0
	# inside the same cascade.
	deck_a = [build_card40('TWIN_STRIKER', 'A') for _ in range(6)]
	deck_b = [build_card40('TWIN_STRIKER', 'B') for _ in range(6)]
	state = setup_combat_40(deck_a, deck_b, hp_max=1)
	hit_back_done = []

	def _hit_back(p):
		if hit_back_done:
			return
		hit_back_done.append(p)
		state.hp[p['attacker'].owner] -= 1
		state.damage_dealt[p['attacker'].owner] += 1
	state.bus.subscribe('attack', _hit_back)
	reveals10 = []
	state.bus.subscribe('revealed', lambda p: reveals10.append(p['card']))
	run_combat_40(state, rng, max_rounds=2)
	assert len(reveals10) == 1, len(reveals10)
	assert state.hp['A'] <= 0 and state.hp['B'] <= 0, state.hp
	assert winner_of_40(state) is None, winner_of_40(state)
	assert conservation_ok_40(state)
	print('[sim6] sanity A15 natural draw PASS: mutual death inside one '
		  'cascade is a draw, ledger balanced')

	# 11) A16 reveal-count trigger (CheckFatigueByRevealCount): fires exactly
	# when total_reveals == threshold, once per combat; the cards land below
	# the Start Card (enemy's lowest) and wait for the next shuffle. Every
	# reveal counts, starting with the opening Start Card reveal (reveal #1),
	# so threshold 3 is the second real card of round 1.
	deck_a = [build_card40('TWIN_STRIKER', 'A') for _ in range(2)]
	deck_b = [build_card40('TWIN_STRIKER', 'B') for _ in range(2)]
	state = setup_combat_40(deck_a, deck_b, hp_max=999)
	state.fatigue_reveal_threshold = 3
	state.overtime_round_threshold = 0
	records = []
	state.bus.subscribe('revealed', lambda p: records.append(
		(state.total_reveals, [c.cid for c in state.deck[:2]],
		 [c.owner for c in state.deck[:2]], state.start_card_index)))
	stats = CombatStats(state)
	run_combat_40(state, rng, max_rounds=3)
	tri = [r for r in records if r[0] == 3]
	prev = [r for r in records if r[0] == 2]
	assert len(tri) == 1 and len(prev) == 1, (len(tri), len(prev))
	assert tri[0][1] == [FATIGUE_TOKEN_CID, FATIGUE_TOKEN_CID], tri[0][1]
	assert tri[0][2] == ['B', 'A'], tri[0][2]
	# +3 = the two fatigue inserts below the Start Card + the previous
	# reveal's own settle (+1: records are taken pre-settle).
	assert tri[0][3] == prev[0][3] + 3, (tri[0][3], prev[0][3])
	assert state.fatigue_added == {'A': 1, 'B': 1}, state.fatigue_added
	assert stats.reveals[FATIGUE_TOKEN_CID] == 2, stats.reveals
	assert state.forced_draw == 'rounds', state.forced_draw
	assert state.total_reveals == 14, state.total_reveals
	# Threshold 0 disables the trigger entirely.
	state0 = setup_combat_40(deck_a, deck_b, hp_max=999)
	state0.fatigue_reveal_threshold = 0
	state0.overtime_round_threshold = 0
	run_combat_40(state0, rng, max_rounds=2)
	assert state0.fatigue_added == {'A': 0, 'B': 0}, state0.fatigue_added
	print('[sim6] sanity A16 reveal-count PASS: fatigue at total_reveals==3 '
		  '(opening Start Card counted) below the Start Card (B lowest), '
		  'once per combat, revealed once each next round, threshold 0 inert')

	# 12) A16 round trigger (CheckFatigueNAddFatigue): round k runs at engine
	# index k (the opening Start Card reveal already ran one increment), so at
	# the shuffle that opens pass p the engine has just incremented to
	# p = round_num + 1, and the check is p > threshold. Start Card only,
	# threshold 1, 5-round cap (4 rounds played): the shuffles read round_num
	# 0..4 (new index 1..5), so passes 2..5 add one card per side; the cards
	# pile up and the played passes reveal 1, then 2, then 3 per side.
	state = setup_combat_40([], [], hp_max=999)
	state.fatigue_reveal_threshold = 0
	state.overtime_round_threshold = 1
	rounds_one = []
	state.bus.subscribe('round_end',
						lambda p: rounds_one.append(p['round']))
	stats = CombatStats(state)
	run_combat_40(state, rng, max_rounds=5)
	assert rounds_one == [0, 1, 2, 3, 4], rounds_one
	assert state.fatigue_added == {'A': 4, 'B': 4}, state.fatigue_added
	assert stats.reveals[FATIGUE_TOKEN_CID] == 12, stats.reveals
	assert state.hp == {'A': 993, 'B': 993}, state.hp
	assert state.forced_draw == 'rounds', state.forced_draw
	assert conservation_ok_40(state)
	# Production values on the same empty deck: threshold 5. A 6-round cap
	# plays rounds 1-5 and reveals no fatigue card (the first ones join for
	# round 6, whose first reveal is the cap); an 8-round cap plays rounds
	# 1-7, so round 6 reveals 1 per side and round 7 reveals 2 per side.
	for max_rounds, added, reveals, hp in ((6, 1, 0, 999), (7, 2, 2, 998),
										   (8, 3, 6, 996)):
		state = setup_combat_40([], [], hp_max=999)
		stats = CombatStats(state)
		run_combat_40(state, rng, max_rounds=max_rounds)
		assert state.fatigue_added == {'A': added, 'B': added}, state.fatigue_added
		assert stats.reveals[FATIGUE_TOKEN_CID] == reveals, stats.reveals
		assert state.hp == {'A': hp, 'B': hp}, state.hp
		assert state.forced_draw == 'rounds', state.forced_draw
	print('[sim6] sanity A16 round PASS: threshold 1 adds at the shuffles '
		  f'reading round_num 1..4 (saw {rounds_one}); threshold 5 first '
		  'adds for round 6 (6/7/8-round caps: 0/2/6 fatigue reveals)')


def _per_round(counter, rounds):
	r = max(rounds, 1)
	return {k: v / r for k, v in counter.items()}


def _batch_table(agg, title):
	"""Markdown table: per-cid 4.0 metrics for one batch."""
	rounds = max(agg['rounds'], 1)
	lines = [
		f'### {title}',
		'',
		'| Card | 中文名 | Dmg/Round | Reveals/Round | Awakens/Round | '
		'Burials/Round | Presence | Win% |',
		'|---|---|---|---|---|---|---|---|',
	]
	order = sorted(set(agg['presence']) | set(agg['dmg']) | set(agg['reveals']),
				   key=lambda c: -agg['dmg'].get(c, 0))
	for cid in order:
		info = CARD_POOL_40.get(cid)
		name = info['display_name'] if info else cid
		pres = agg['presence'].get(cid, 0)
		win = agg['wins'].get(cid, 0) / pres * 100 if pres else 0.0
		lines.append(
			f"| {cid} | {name} | {agg['dmg'].get(cid, 0) / rounds:.2f} | "
			f"{agg['reveals'].get(cid, 0) / rounds:.2f} | "
			f"{agg['awakens'].get(cid, 0) / rounds:.2f} | "
			f"{agg['burials'].get(cid, 0) / rounds:.2f} | "
			f"{pres} | {win:.0f}% |")
	lines.append('')
	return lines


def _dual_axis_tables(batches):
	"""Per-axis dual-column tables: naked (uniform) vs in-axis strength."""
	naked_agg = batches['uniform'][0]
	naked = _per_round(naked_agg['dmg'], naked_agg['rounds'])
	naked_win = {c: (naked_agg['wins'].get(c, 0) /
					 max(naked_agg['presence'].get(c, 1), 1) * 100)
				 for c in set(naked_agg['presence'])}
	lines = []
	for axis in AXIS_TAG_40:
		agg, dropped = batches[axis]
		per_round = _per_round(agg['dmg'], agg['rounds'])
		awaken_r = _per_round(agg['awakens'], agg['rounds'])
		members = sorted(cid for cid in COMBAT_POOL_40
						 if AXIS_TAG_40[axis] in (CARD_POOL_40[cid]['tags']
												  or []))
		lines += [f'### 轴: {axis}({len(members)} 卡)',
				  '',
				  f'dropped(divergence/守恒失败): {dropped}',
				  '',
				  '| Card | 中文名 | 裸 Dmg/R | 轴内 Dmg/R | 裸 Win% | '
				  '轴内 Win% | 轴内 Awakens/R |',
				  '|---|---|---|---|---|---|---|']
		for cid in sorted(members, key=lambda c: -per_round.get(c, 0)):
			info = CARD_POOL_40[cid]
			pres = agg['presence'].get(cid, 0)
			win = agg['wins'].get(cid, 0) / pres * 100 if pres else 0.0
			lines.append(
				f"| {cid} | {info['display_name']} | "
				f"{naked.get(cid, 0):.2f} | {per_round.get(cid, 0):.2f} | "
				f"{naked_win.get(cid, 0):.0f}% | {win:.0f}% | "
				f"{awaken_r.get(cid, 0):.2f} |")
		lines.append('')
	return lines


def _token_lines(batches):
	"""Believer / curse-enhance economy across all batches."""
	lines = ['### 信徒 / 诅咒经济(各批次)', '',
			 '| 批次 | RIFT 生成/战(A+B) | 诅咒强化来源 → 总量/战 |', '|---|---|---|']
	for axis, (agg, _) in batches.items():
		combats = max(agg['combats'], 1)
		believers = sum(agg['believers'].get(k, 0)
						for k in agg['believers']) / combats
		srcs = ', '.join(f'{cid} {v / combats:.1f}'
						 for cid, v in agg['curse_enh'].most_common()) or '-'
		lines.append(f'| {axis} | {believers:.2f} | {srcs} |')
	lines.append('')
	return lines


def _compare_30_40(agg):
	"""Directional guardrail vs the 3.0 sim (suffix-stripped counterparts).
	The 3.0 pool is the old power-inflated design, so only order-of-magnitude
	divergence is a modeling-bug signal."""
	src = os.path.join(os.path.dirname(os.path.abspath(__file__)),
					   'sim_results_6v6.md')
	if not os.path.isfile(src):
		return ['### 3.0 对照', '', 'sim_results_6v6.md 不存在,跳过', '']
	pairs = {}
	with open(src, encoding='utf-8') as f:
		for line in f:
			m = re.match(r'^\| (\S+) \| .+? \| \S+ \| ([\d.]+) \|', line)
			if m:
				pairs[m.group(1)] = float(m.group(2))
	rounds = max(agg['rounds'], 1)
	lines = ['### 3.0 方向性对照(同前身卡,仅数量级哨兵;3.0 为旧力量膨胀池)',
			 '',
			 '| 4.0 卡 | 3.0 前身 | 4.0 Dmg/R | 3.0 Dmg/R |', '|---|---|---|---|']
	for cid in sorted(COMBAT_POOL_40):
		if not cid.endswith('_4.0'):
			continue
		base = cid[:-4]
		if base in pairs:
			lines.append(f'| {cid} | {base} | {agg["dmg"].get(cid, 0) / rounds:.2f} '
						 f'| {pairs[base]:.2f} |')
	lines.append('')
	return lines


def generate_report_40(out_dir, sessions=200):
	"""Full-pool trial run: 4 configs x (uniform + 7 axis batches); writes
	per-config markdown reports with dual-column metrics."""
	os.makedirs(out_dir, exist_ok=True)
	configs = [(6, 25, 'report_6v6'), (6, 50, 'report_6v6_hp50'),
			   (10, 25, 'report_10v10_hp25'), (10, 50, 'report_10v10_hp50')]
	for size, hp, name in configs:
		batches = {}
		for axis in ['uniform'] + list(AXIS_TAG_40):
			batch_rng = random.Random(f'sim4|{size}|{hp}|{axis}')
			batches[axis] = run_batch_40(sessions, size, hp,
										 axis=None if axis == 'uniform'
										 else axis, rng=batch_rng)
		agg = batches['uniform'][0]
		lines = [f'# Sim4 报告 — {size}v{size}, HP={hp}', '',
				 f'sessions/批次: {sessions}; uniform combats: '
				 f'{agg["combats"]}; diverged: {batches["uniform"][1]}; '
				 f'forced_draws: {dict(agg["forced_draws"])}', '']
		lines += _batch_table(agg, '裸强度(均匀随机环境)')
		lines += _dual_axis_tables(batches)
		lines += _token_lines(batches)
		if (size, hp) == (6, None):
			lines += _compare_30_40(agg)
		path = os.path.join(out_dir, f'{name}.md')
		with open(path, 'w', encoding='utf-8') as f:
			f.write('\n'.join(lines))
		print(f'[sim6] report written: {path}')


MATCH_EXPORT_CONFIGS = [('6v6_hp25', 6, 25), ('6v6_hp50', 6, 50),
						('10v10_hp25', 10, 25), ('10v10_hp50', 10, 50)]


def export_matches_40(out_dir, sessions=200):
	"""Attribution step 1 (Sim4_Handoff_2026-09-16 §六.1): per-match JSONL.

	Mirrors the report grid exactly: 4 configs x (uniform + 7 axis batches),
	each batch re-seeded with the SAME deterministic seed as
	generate_report_40, so exported matches and report aggregates agree.
	One JSON line per combat — healthy and diverged alike (analysis filters
	by 'healthy'): deck cid lists, winner, rounds, hp_final, divergence
	reason, per-cid dmg/reveals/awakens/burials/curse_enh/believers.
	"""
	os.makedirs(out_dir, exist_ok=True)
	for name, size, hp in MATCH_EXPORT_CONFIGS:
		path = os.path.join(out_dir, f'matches_{name}.jsonl')
		with open(path, 'w', encoding='utf-8') as f:
			for axis in ['uniform'] + list(AXIS_TAG_40):
				seed = f'sim4|{size}|{hp}|{axis}'
				batch_rng = random.Random(seed)

				def _sink(rec, _axis=axis, _seed=seed, _f=f, _name=name):
					rec = dict(rec)
					rec.update({'config': _name, 'axis': _axis,
								'batch_seed': _seed})
					_f.write(json.dumps(rec, ensure_ascii=False) + '\n')

				run_batch_40(sessions, size, hp,
							 axis=None if axis == 'uniform' else axis,
							 rng=batch_rng, sink=_sink)
		n_lines = sum(1 for _ in open(path, encoding='utf-8'))
		print(f'[sim6] matches exported: {path} ({n_lines} lines)')


def flag_match_40(rec, max_rounds=MAX_ROUNDS_40,
				  max_reveals=MAX_TOTAL_REVEALS_40):
	"""Attribution flags for one match record (Sim4_Handoff §六.2).

	Non-termination signals: per the 2026-10-06 ruling, after the per-round
	revive gates NO combo should hang — a diverged/round_cap/reveal_pressure
	hit is either a real design issue or a sim<->Unity fidelity gap, and is
	reported, never silently accepted. Blowout signals: bounded but extreme
	growth (e.g. the curse feedback ring, which terminates but explodes).
	"""
	flags = []
	stats = rec.get('stats', {})
	reveals = sum(stats.get('reveals', {}).values())
	dmg_total = sum(stats.get('dmg', {}).values())
	hp_max = rec.get('hp_max')
	if not rec.get('healthy', True):
		flags.append('diverged')
	if rec.get('winner') is None:
		flags.append('no_winner')
	if rec.get('forced'):
		flags.append('forced_draw')
	if rec.get('rounds', 0) >= max_rounds:
		flags.append('round_cap')
	if reveals >= 0.8 * max_reveals:
		flags.append('reveal_pressure')
	if hp_max and dmg_total >= 8 * 2 * hp_max:
		flags.append('dmg_blowout')
	if sum(stats.get('curse_enh', {}).values()) >= 500:
		flags.append('curse_blowout')
	if hp_max and stats.get('max_attack', 0) >= 4 * hp_max:
		flags.append('one_hit_blowout')
	if rec.get('rounds', 0) >= 30:
		flags.append('long_game')
	return flags


PAIR_EXPORT_CONFIGS = [('6v6_hp25', 6, 25), ('10v10_hp50', 10, 50)]


def run_pairs_40(out_dir, seeds=3, max_rounds=MAX_ROUNDS_40,
				 max_reveals=MAX_TOTAL_REVEALS_40):
	"""Attribution step 2 (Sim4_Handoff §六.2): all-pairs enumeration.

	Every unordered combat-pool pair (plus same-card pairs) runs as a
	MIRRORED match: each side holds the same half-half multiset of the two
	cards (3+3 for 6v6, 5+5 for 10v10), independently shuffled per seed.
	Mirroring exercises same-side synergies AND cross-side mirror loops in
	one match; multiple copies give self-feeding combos room to build up.
	"""
	os.makedirs(out_dir, exist_ok=True)
	cids = sorted(COMBAT_POOL_40)
	combos = [(x, y) for i, x in enumerate(cids) for y in cids[i:]]
	for cfg_name, size, hp in PAIR_EXPORT_CONFIGS:
		half = size // 2
		path = os.path.join(out_dir, f'pairs_{cfg_name}.jsonl')
		n_written = 0
		with open(path, 'w', encoding='utf-8') as f:
			for x, y in combos:
				for seed_i in range(seeds):
					rng = random.Random(f'pairs4|{cfg_name}|{x}|{y}|{seed_i}')
					deck_a = [build_card40(x, 'A') for _ in range(size - half)] \
						+ [build_card40(y, 'A') for _ in range(half)]
					deck_b = [build_card40(x, 'B') for _ in range(size - half)] \
						+ [build_card40(y, 'B') for _ in range(half)]
					rng.shuffle(deck_a)
					rng.shuffle(deck_b)
					state = setup_combat_40(deck_a, deck_b, hp_max=hp)
					stats = CombatStats(state)
					run_combat_40(state, rng, max_rounds=max_rounds,
								  max_reveals=max_reveals)
					rec = {
						'config': cfg_name, 'size': size, 'hp_max': hp,
						'pair': [x, y], 'same_card': x == y,
						'seed_i': seed_i,
						'winner': winner_of_40(state),
						'rounds': state.round_num,
						'hp_final': {'A': state.hp['A'], 'B': state.hp['B']},
						'healthy': not (state.divergence
										or not conservation_ok_40(state)),
						'divergence': state.divergence,
						'forced': state.forced_draw,
						'stats': {
							'dmg': dict(stats.dmg),
							'reveals': dict(stats.reveals),
							'awakens': dict(stats.awakens),
							'burials': dict(stats.burials),
							'bury_by': dict(stats.bury_by),
							'curse_enh': dict(stats.curse_enh),
							'max_attack': stats.max_attack,
							'believers': {f'{cid}|{owner}': n
										  for (cid, owner), n
										  in stats.generated.items()},
						},
					}
					rec['flags'] = flag_match_40(rec, max_rounds, max_reveals)
					f.write(json.dumps(rec, ensure_ascii=False) + '\n')
					n_written += 1
		print(f'[sim6] pairs exported: {path} ({n_written} matches)')


def write_pairs_summary(out_dir, seeds):
	"""Aggregate the pairs_*.jsonl exports into pairs_summary.md."""
	by_flag = Counter()
	examples = defaultdict(list)
	blowout = []
	nonterm_keys = ('diverged', 'round_cap', 'reveal_pressure')
	total = 0
	for cfg_name, _, _hp in PAIR_EXPORT_CONFIGS:
		path = os.path.join(out_dir, f'pairs_{cfg_name}.jsonl')
		if not os.path.exists(path):
			continue
		with open(path, encoding='utf-8') as f:
			for line in f:
				rec = json.loads(line)
				total += 1
				for fl in rec['flags']:
					by_flag[fl] += 1
					if len(examples[fl]) < 5:
						examples[fl].append(
							f"{rec['pair'][0]}+{rec['pair'][1]} [{cfg_name}]")
				if set(rec['flags']) & {'dmg_blowout', 'curse_blowout',
										'one_hit_blowout'}:
					blowout.append((sum(rec['stats']['dmg'].values())
									+ sum(rec['stats']['curse_enh'].values()),
									rec['pair'], cfg_name, rec['flags']))
	lines = ['# Sim4 Step2 两卡组合枚举汇总(2026-10-06)', '',
			 f'- 覆盖:C(112,2)+同卡 = 6328 组合 × {seeds} 种子 × '
			 f'{len(PAIR_EXPORT_CONFIGS)} 配置(6v6_hp25 / 10v10_hp50),'
			 f'共 {total} 场',
			 f'- **非终止核对**(门禁后预期无无限组合):'
			 f'diverged={by_flag["diverged"]} 场,'
			 f'round_cap={by_flag["round_cap"]} 场,'
			 f'reveal_pressure={by_flag["reveal_pressure"]} 场',
			 f'- blowout:dmg_blowout={by_flag["dmg_blowout"]},'
			 f'curse_blowout={by_flag["curse_blowout"]},'
			 f'one_hit_blowout={by_flag["one_hit_blowout"]};'
			 f'no_winner={by_flag["no_winner"]},long_game={by_flag["long_game"]}',
			 '', '## 标记明细(每类至多 5 例)', '']
	for fl in sorted(by_flag):
		lines.append(f'- **{fl}** ×{by_flag[fl]}: ' + '; '.join(examples[fl]))
	blowout.sort(key=lambda t: -t[0])
	if blowout:
		lines += ['', '## blowout Top 15(dmg+curse_enh 总量排序)', '',
				  '| 量级 | 组合 | 配置 | flags |', '|---|---|---|---|']
		for score, pair, cfg, flags in blowout[:15]:
			lines.append(f'| {score:.3g} | {pair[0]} + {pair[1]} | {cfg} '
						 f'| {",".join(flags)} |')
	else:
		lines += ['', '(无 blowout 标记场)', '']
	path = os.path.join(out_dir, 'pairs_summary.md')
	with open(path, 'w', encoding='utf-8') as f:
		f.write('\n'.join(lines) + '\n')
	print(f'[sim6] pairs summary: {path} '
		  f'(nonterm total = {sum(by_flag[k] for k in nonterm_keys)})')
	return by_flag


# ---------------------------------------------------------------------------
# Attribution step 3 (Sim4_Handoff §六.3): feature regression.
# Pure-python OLS on sparse rows (no numpy dependency). Three protections
# per the handoff: (1) heavy tails winsorized at the global p99 with tail
# diagnostics; (2) batch source (axis) and config enter as covariates —
# axis conditioning DELIBERATELY correlates tags with batches, so axis
# coefficients are declared collinear and card features are read jointly;
# (3) the ledger's known approximations are declared in the report.
# ---------------------------------------------------------------------------
REGRESS_MATCH_CONFIGS = ('6v6_hp25', '6v6_hp50', '10v10_hp25', '10v10_hp50')
REGRESS_BASE_CONFIG = '6v6_hp25'
REGRESS_BASE_AXIS = 'uniform'


def _card_feature_names_40():
	return ['is_creature', 'printed_attack', 'segments', 'gate', 'copies',
			'tag_Bury', 'tag_DeathRattle', 'tag_Enhance', 'tag_Believer',
			'tag_Exile', 'tag_Curse', 'tag_Awaken', 'tag_Passive',
			'tag_Revive', 'tag_EnhanceReaction', 'tag_MultiAttack',
			'rarity_uncommon', 'rarity_rare', 'utility_passive']


_TAG_NAME_SET = set(TAG_ENUM_NAMES.values())


def _card_feature_vec_40(cid, copies=1):
	info = CARD_POOL_40[cid]
	tags = set(info['tags'] or [])
	vec = {
		'is_creature': 1.0 if info['is_creature'] else 0.0,
		'printed_attack': float(info['printed_attack'] or 0),
		'segments': float(1 + (info['extra_attack_times'] or 0)),
		'gate': 1.0 if any(REVIVE_COMPONENTS_40.get(cid, {}).values()) else 0.0,
		'copies': float(copies),
		'rarity_uncommon': 1.0 if info['rarity'] == '1_Uncommon' else 0.0,
		'rarity_rare': 1.0 if info['rarity'] == '2_Rare' else 0.0,
		'utility_passive': 1.0 if info['is_utility_passive'] else 0.0,
	}
	for t in _TAG_NAME_SET & tags:
		vec[f'tag_{t}'] = 1.0
	return vec


def _gauss_solve(a, b):
	"""Solve a·x=b (Gauss-Jordan with partial pivoting); a is modified."""
	n = len(b)
	for col in range(n):
		piv = max(range(col, n), key=lambda r: abs(a[r][col]))
		if abs(a[piv][col]) < 1e-12:
			raise ValueError('singular normal matrix')
		a[col], a[piv] = a[piv], a[col]
		b[col], b[piv] = b[piv], b[col]
		piv_inv = 1.0 / a[col][col]
		for j in range(col, n):
			a[col][j] *= piv_inv
		b[col] *= piv_inv
		for r in range(n):
			if r != col and a[r][col] != 0.0:
				f = a[r][col]
				for j in range(col, n):
					a[r][j] -= f * a[col][j]
				b[r] -= f * b[col]
	return b


def _mat_inverse(m):
	n = len(m)
	a = [row[:] + [1.0 if i == j else 0.0 for j in range(n)]
		 for i, row in enumerate(m)]
	for col in range(n):
		piv = max(range(col, n), key=lambda r: abs(a[r][col]))
		a[col], a[piv] = a[piv], a[col]
		piv_inv = 1.0 / a[col][col]
		for j in range(col, 2 * n):
			a[col][j] *= piv_inv
		for r in range(n):
			if r != col and a[r][col] != 0.0:
				f = a[r][col]
				for j in range(col, 2 * n):
					a[r][j] -= f * a[col][j]
	return [row[n:] for row in a]


def _ols_sparse(rows, k):
	"""rows: iterable of ({col: value}, y). Returns (beta, se, r2, n)."""
	xtx = [[0.0] * k for _ in range(k)]
	xty = [0.0] * k
	yn = 0.0
	y2 = 0.0
	n = 0
	for feats, y in rows:
		n += 1
		yn += y
		y2 += y * y
		idx = [(0, 1.0)] + sorted(feats.items())
		m = len(idx)
		for a_i in range(m):
			ia, va = idx[a_i]
			xty[ia] += va * y
			xav = va
			for b_i in range(a_i, m):
				ib, vb = idx[b_i]
				xtx[ia][ib] += xav * vb
				if a_i != b_i:
					xtx[ib][ia] += xav * vb
	beta = _gauss_solve([row[:] for row in xtx], xty[:])
	rss = 0.0
	for feats, y in rows:
		pred = beta[0] + sum(v * beta[c] for c, v in feats.items())
		rss += (y - pred) ** 2
	dof = max(n - k, 1)
	sigma2 = rss / dof
	xtx_inv = _mat_inverse(xtx)
	se = [(max(sigma2 * xtx_inv[j][j], 0.0)) ** 0.5 for j in range(k)]
	tss = y2 - yn * yn / n
	r2 = 1.0 - rss / tss if tss > 0 else 0.0
	return beta, se, r2, n


def _load_regress_rows(matches_dir):
	"""Read the step-1 exports; returns (damage records, deck records)."""
	dmg_rows = []   # (config, axis, cid, copies, dmg, rounds, winner)
	deck_rows = []  # (config, axis, deck cids, winner)
	for cfg in REGRESS_MATCH_CONFIGS:
		path = os.path.join(matches_dir, f'matches_{cfg}.jsonl')
		if not os.path.exists(path):
			print(f'[sim6] regression: missing {path}, skipped')
			continue
		with open(path, encoding='utf-8') as f:
			for line in f:
				rec = json.loads(line)
				if not rec.get('healthy'):
					continue
				stats = rec['stats']
				counts = Counter(rec['deck_a']) + Counter(rec['deck_b'])
				for cid in counts:
					dmg_rows.append((rec['config'], rec['axis'], cid,
									 counts[cid], stats['dmg'].get(cid, 0),
									 rec['rounds'], rec['winner']))
				deck_rows.append((rec['config'], rec['axis'],
								  rec['deck_a'], rec['deck_b'],
								  rec['winner'], rec['rounds']))
	return dmg_rows, deck_rows


def _winsorize(values, q=0.99):
	s = sorted(values)
	thr = s[min(int(len(s) * q), len(s) - 1)]
	clipped = sum(1 for v in values if v > thr)
	tail = sum(v for v in values if v > thr)
	total = sum(values)
	return thr, clipped, (tail / total if total else 0.0)


def _axis_config_feats(config, axis, col):
	feats = {}
	if axis != REGRESS_BASE_AXIS:
		feats[col[f'axis_{axis}']] = 1.0
	if config != REGRESS_BASE_CONFIG:
		feats[col[f'config_{config}']] = 1.0
	return feats


def run_regress_40(matches_dir, out_dir):
	"""Attribution step 3: fit the damage + win models, write the report."""
	os.makedirs(out_dir, exist_ok=True)
	dmg_rows, deck_rows = _load_regress_rows(matches_dir)
	if not dmg_rows:
		print('[sim6] regression: no match data — run --export-matches-40 first')
		return
	names = ['const'] + _card_feature_names_40() \
		+ [f'axis_{a}' for a in AXIS_TAG_40] \
		+ [f'config_{c}' for c in REGRESS_MATCH_CONFIGS
		   if c != REGRESS_BASE_CONFIG] + ['rounds']
	col = {n: i + 1 for i, n in enumerate(names[1:])}
	k = len(names)

	# --- damage model (winsorized p99) ---
	thr, n_clip, tail_share = _winsorize([r[4] for r in dmg_rows])
	rows = []
	for cfg, axis, cid, copies, dmg, rounds, _w in dmg_rows:
		feats = _axis_config_feats(cfg, axis, col)
		for fname, v in _card_feature_vec_40(cid, copies).items():
			feats[col[fname]] = v
		feats[col['rounds']] = rounds / 10.0
		rows.append((feats, min(dmg, thr)))
	beta_d, se_d, r2_d, n_d = _ols_sparse(rows, k)
	t_d = [beta_d[i] / se_d[i] if se_d[i] else 0.0 for i in range(k)]

	# --- residuals per cid for the league table ---
	resid = defaultdict(list)
	for (cfg, axis, cid, copies, dmg, rounds, _w), (feats, yw) in zip(
			dmg_rows, rows):
		pred = beta_d[0] + sum(v * beta_d[c] for c, v in feats.items())
		resid[cid].append(yw - pred)

	# --- win model (decided matches; deck feature sums + opponent block) ---
	wnames = ['const'] + _card_feature_names_40() \
		+ ['opp_attack_sum', 'opp_creatures', 'opp_segments_sum',
		   'opp_enhance', 'opp_revive'] \
		+ [f'axis_{a}' for a in AXIS_TAG_40] \
		+ [f'config_{c}' for c in REGRESS_MATCH_CONFIGS
		   if c != REGRESS_BASE_CONFIG] + ['rounds']
	wcol = {n: i + 1 for i, n in enumerate(wnames[1:])}
	kw = len(wnames)
	wrows = []
	for cfg, axis, da, db, winner, rounds in deck_rows:
		if winner is None:
			continue
		for side, own, oppd in (('A', da, db), ('B', db, da)):
			feats = _axis_config_feats(cfg, axis, wcol)
			ca, cb = Counter(own), Counter(oppd)
			for cid, n in ca.items():
				for fname, v in _card_feature_vec_40(cid, n).items():
					feats[wcol[fname]] = feats.get(wcol[fname], 0.0) + v
			opp_sum = sum(_card_feature_vec_40(c, n)['printed_attack']
						  for c, n in cb.items())
			opp_cr = sum(_card_feature_vec_40(c, n)['is_creature']
						 for c, n in cb.items())
			opp_sg = sum(_card_feature_vec_40(c, n)['segments']
						 for c, n in cb.items())
			opp_en = sum(n for c, n in cb.items()
						 if 'Enhance' in (CARD_POOL_40[c]['tags'] or []))
			opp_rv = sum(n for c, n in cb.items()
						 if 'Revive' in (CARD_POOL_40[c]['tags'] or []))
			feats[wcol['opp_attack_sum']] = opp_sum
			feats[wcol['opp_creatures']] = opp_cr
			feats[wcol['opp_segments_sum']] = opp_sg
			feats[wcol['opp_enhance']] = opp_en
			feats[wcol['opp_revive']] = opp_rv
			feats[wcol['rounds']] = rounds / 10.0
			wrows.append((feats, 1.0 if winner == side else 0.0))
	beta_w, se_w, r2_w, n_w = _ols_sparse(wrows, kw)
	t_w = [beta_w[i] / se_w[i] if se_w[i] else 0.0 for i in range(kw)]

	# --- league table (descriptive robust stats + model residual t) ---
	league = []
	all_cids = sorted({r[2] for r in dmg_rows})
	for cid in all_cids:
		vals = sorted(r[4] for r in dmg_rows if r[2] == cid)
		n = len(vals)
		med = vals[n // 2] if n % 2 else (vals[n // 2 - 1] + vals[n // 2]) / 2
		q1, q3 = vals[n // 4], vals[min(n - 1, 3 * n // 4)]
		rs = resid.get(cid, [])
		mr = sum(rs) / len(rs) if rs else 0.0
		sd = (sum((x - mr) ** 2 for x in rs) / max(len(rs) - 1, 1)) ** 0.5
		tsc = mr / (sd / len(rs) ** 0.5) if sd > 0 and rs else 0.0
		info = CARD_POOL_40.get(cid)
		league.append((cid, info['display_name'] if info else cid, n,
					   med, q1, q3, mr, tsc))

	_write_regress_report(out_dir, names, beta_d, se_d, t_d, r2_d, n_d,
						  thr, n_clip, tail_share,
						  wnames, beta_w, se_w, t_w, r2_w, n_w, league)


def _fmt_coef(names, beta, se, t, k):
	rows = sorted(range(1, k), key=lambda i: -abs(t[i]))
	lines = ['| 变量 | 系数 | SE | t |', '|---|---|---|---|']
	for i in rows[:18]:
		lines.append(f'| {names[i]} | {beta[i]:.3f} | {se[i]:.3f} '
					 f'| {t[i]:+.1f} |')
	return lines


def _write_regress_report(out_dir, dnames, bd, sd, td, r2d, nd, thr, nclip,
						  tail, wnames, bw, sw, tw, r2w, nw, league):
	over = sorted(league, key=lambda r: -r[7])[:10]
	under = sorted(league, key=lambda r: r[7])[:10]
	lines = ['# Sim4 Step3 特征回归归因(2026-10-06)', '',
			 '数据源:Step 1 逐场导出(healthy 场);行数:伤害模型 '
			 f'{nd}、胜率模型 {nw}(平局剔除)。', '',
			 '## 三防护声明', '',
			 f'1. **重尾截尾**:伤害 y 在全局 p99={thr:.4g} 截尾;'
			 f'被截 {nclip} 行,截尾前 top 段占总伤害 {tail * 100:.1f}%'
			 '(重尾实证,未截尾结论会由极端场主导)',
			 '2. **批次协变量**:axis/config 哑元入模;轴条件化使 tag 与批次'
			 '故意共线,axis 系数仅作对照,卡特征请联合解读',
			 '3. **已知近似**(台账):萨满 n>200 比例折叠(近似)、咒刃同目标'
			 '+N 折叠(精确)、镜像僵局仅存在于 pairs 数据(本表为轴批次实战'
			 '构成)、Power 上限为 3.0 残留描述(4.0 未用)', '',
			 '## 伤害模型(y=该卡本场伤害,p99 截尾)',
			 f'R²={r2d:.3f}, n={nd}', '']
	lines += _fmt_coef(dnames, bd, sd, td, len(dnames))
	lines += ['', '## 胜率模型(y=本侧是否获胜,线性概率,平局剔除)',
			  f'R²={r2w:.3f}, n={nw}', '']
	lines += _fmt_coef(wnames, bw, sw, tw, len(wnames))
	lines += ['', '## 超模榜(残差 t 降序;正=超出特征模型预期)',
			  '', '| Card | 中文名 | 出场 | 中位Dmg | IQR | 残差均值 | t |',
			  '|---|---|---|---|---|---|---|']
	for cid, name, n, med, q1, q3, mr, tsc in over:
		lines.append(f'| {cid} | {name} | {n} | {med:.2f} '
					 f'| {q1:.1f}~{q3:.1f} | {mr:+.3f} | {tsc:+.1f} |')
	lines += ['', '## 欠模榜(残差 t 升序;负=低于特征模型预期)', '',
			  '| Card | 中文名 | 出场 | 中位Dmg | IQR | 残差均值 | t |',
			  '|---|---|---|---|---|---|---|']
	for cid, name, n, med, q1, q3, mr, tsc in under:
		lines.append(f'| {cid} | {name} | {n} | {med:.2f} '
					 f'| {q1:.1f}~{q3:.1f} | {mr:+.3f} | {tsc:+.1f} |')
	path = os.path.join(out_dir, 'regression_report.md')
	with open(path, 'w', encoding='utf-8') as f:
		f.write('\n'.join(lines) + '\n')
	print(f'[sim6] regression report: {path} '
		  f'(dmg R2={r2d:.3f} n={nd}; win R2={r2w:.3f} n={nw}; '
		  f'p99={thr:.4g}, tail {tail * 100:.1f}%)')


class Card:
	__slots__ = ('id', 'cid', 'owner', 'power', 'bury_count', 'is_start', 'exiled', 'reveal_count')
	_id_counter = 0

	def __init__(self, cid, owner, is_start=False):
		Card._id_counter += 1
		self.id = Card._id_counter
		self.cid = cid
		self.owner = owner
		self.power = 0
		self.bury_count = 0
		self.is_start = is_start
		self.exiled = False
		self.reveal_count = 0

	def __repr__(self):
		return f"Card({self.cid},{self.owner})"


def opp(owner):
	return 'B' if owner == 'A' else 'A'


class GameState:
	def __init__(self, hp_per_side=None):
		self.deck = []
		self.start_card = None
		self.reveal_card = None
		self.reveal_placed = False
		self.round_num = 0
		self.round_started = False
		self.after_shuffle_pending = False

		self.cards_revealed_this_round = 0
		self.revealed_this_round = []
		self.friendly_buried_this_round = {'A': 0, 'B': 0}
		self.enemy_buried_this_round = {'A': 0, 'B': 0}
		self.staged_this_round = {'A': 0, 'B': 0}
		self.enemy_revealed_this_round = {'A': 0, 'B': 0}
		self.graveyard_counts = {'A': 0, 'B': 0}

		self.chain_depth = 0

		self.total_damage_instance = defaultdict(float)
		self.total_damage_persistent = defaultdict(float)
		self.rounds_with_damage_instance = defaultdict(int)
		self.present_rounds = defaultdict(int)
		self.id_to_card = {}
		self.total_rounds_recorded = 0

		# HP mode support
		self.hp_per_side = hp_per_side
		if hp_per_side is not None:
			self.hp = {'A': hp_per_side, 'B': hp_per_side}
			self.game_over = False
			self.winner = None
		else:
			self.hp = None
			self.game_over = False
			self.winner = None


# ---------------------------------------------------------------------------
# Deck helpers
# ---------------------------------------------------------------------------
def iter_listeners(state):
	for c in state.deck:
		if not c.exiled:
			yield c
	if state.reveal_card and not state.reveal_card.exiled:
		yield state.reveal_card


def is_below_start(state, card):
	if state.start_card is None or state.start_card not in state.deck:
		return False
	try:
		return state.deck.index(card) < state.deck.index(state.start_card)
	except ValueError:
		return False


def cards_in_deck(state, owner=None, exclude_start=True):
	out = []
	for c in state.deck:
		if c.exiled:
			continue
		if exclude_start and c.is_start:
			continue
		if owner is not None and c.owner != owner:
			continue
		out.append(c)
	return out


def all_friendly(state, owner):
	return cards_in_deck(state, owner)


def all_enemy(state, owner):
	return cards_in_deck(state, opp(owner))


def random_friendly(state, owner, exclude_self=None):
	pool = [c for c in all_friendly(state, owner) if c is not exclude_self]
	return random.choice(pool) if pool else None


def random_enemy(state, owner):
	pool = all_enemy(state, owner)
	return random.choice(pool) if pool else None


# ---------------------------------------------------------------------------
# Core actions
# ---------------------------------------------------------------------------
def add_power_clamped(card, amount):
	if amount <= 0:
		return
	card.power = min(MAX_POWER_PER_CARD, card.power + amount)


def damage_enemy(state, card, amount):
	if amount <= 0:
		return
	state.total_damage_instance[card.id] += amount
	state.total_damage_persistent[card.id] += amount
	if state.hp is not None:
		target = opp(card.owner)
		state.hp[target] -= amount
		if state.hp[target] <= 0:
			state.game_over = True
			state.winner = card.owner
			return
	if state.chain_depth >= MAX_CHAIN_DEPTH:
		return
	state.chain_depth += 1
	event_on_their_took_dmg(state, card.owner, amount)
	state.chain_depth -= 1


def give_power(state, target, amount, source_card=None):
	if amount <= 0 or target is None:
		return
	add = min(amount, MAX_POWER_PER_CARD - target.power)
	if add <= 0:
		return
	target.power += add
	if state.chain_depth >= MAX_CHAIN_DEPTH:
		return
	state.chain_depth += 1
	event_on_friendly_got_power(state, target, amount)
	event_on_enemy_got_power(state, target, amount)
	state.chain_depth -= 1


def stage_card(state, card, by_owner):
	if card is None or card.exiled:
		return
	if card in state.deck and is_below_start(state, card):
		return
	if card in state.deck:
		state.deck.remove(card)
		state.deck.append(card)
	elif state.reveal_card is card:
		state.reveal_placed = True
		state.deck.append(card)
	else:
		return
	state.staged_this_round[by_owner] += 1
	event_on_me_staged(state, card)


def bury_card(state, card, by_owner):
	if card is None or card.exiled:
		return
	if card in state.deck and is_below_start(state, card):
		return
	if card in state.deck:
		state.deck.remove(card)
		state.deck.insert(0, card)
	elif state.reveal_card is card:
		state.reveal_placed = True
		state.deck.insert(0, card)
	else:
		return
	if by_owner == card.owner:
		state.friendly_buried_this_round[by_owner] += 1
		state.graveyard_counts[by_owner] += 1
	else:
		state.enemy_buried_this_round[by_owner] += 1
	event_on_me_buried(state, card)
	event_on_friendly_buried(state, card)


def exile_card(state, card, by_owner):
	if card is None or card.exiled:
		return
	if card in state.deck:
		state.deck.remove(card)
	card.exiled = True
	event_on_friendly_exiled(state, card)


def count_side(state, owner):
	return sum(1 for c in state.deck if not c.is_start and c.owner == owner and not c.exiled)


def add_card(state, card, position='bottom'):
	if card.is_start:
		return
	if count_side(state, card.owner) >= MAX_FRIENDLY_CARDS:
		return
	state.id_to_card[card.id] = card
	if position == 'top':
		state.deck.append(card)
	else:
		state.deck.insert(0, card)


def trim_deck(state):
	while len(state.deck) > MAX_TOTAL_DECK:
		for i, c in enumerate(state.deck):
			if not c.is_start:
				state.deck.pop(i)
				break


# ---------------------------------------------------------------------------
# Event dispatch
# ---------------------------------------------------------------------------
def event_on_me_buried(state, card):
	handler = CARD_REGISTRY.get(card.cid, {}).get('on_buried')
	if handler:
		handler(state, card)


def event_on_friendly_buried(state, buried_card):
	for c in iter_listeners(state):
		if c.owner == buried_card.owner:
			handler = CARD_REGISTRY.get(c.cid, {}).get('on_friendly_buried')
			if handler:
				handler(state, c, buried_card)


def event_on_me_staged(state, card):
	handler = CARD_REGISTRY.get(card.cid, {}).get('on_staged')
	if handler:
		handler(state, card)


def event_on_their_took_dmg(state, dealer_owner, amount):
	for c in iter_listeners(state):
		if c.owner == dealer_owner:
			handler = CARD_REGISTRY.get(c.cid, {}).get('on_their_took_dmg')
			if handler:
				handler(state, c, amount)


def event_on_friendly_exiled(state, exiled_card):
	for c in iter_listeners(state):
		if c.owner == exiled_card.owner:
			handler = CARD_REGISTRY.get(c.cid, {}).get('on_friendly_exiled')
			if handler:
				handler(state, c, exiled_card)


def event_on_friendly_got_power(state, target_card, amount):
	for c in iter_listeners(state):
		if c.owner == target_card.owner:
			handler = CARD_REGISTRY.get(c.cid, {}).get('on_friendly_got_power')
			if handler:
				handler(state, c, target_card, amount)


def event_on_enemy_got_power(state, target_card, amount):
	for c in iter_listeners(state):
		if c.owner == opp(target_card.owner):
			handler = CARD_REGISTRY.get(c.cid, {}).get('on_enemy_got_power')
			if handler:
				handler(state, c, target_card, amount)


def event_on_enemy_curse_revealed(state, curse_owner, curse_card):
	listener_owner = opp(curse_owner)
	for c in iter_listeners(state):
		if c.owner == listener_owner:
			handler = CARD_REGISTRY.get(c.cid, {}).get('on_enemy_curse_revealed')
			if handler:
				handler(state, c, curse_card)


def event_after_shuffle(state):
	for c in iter_listeners(state):
		if c.cid == 'BOOSTER':
			handler = CARD_REGISTRY.get('BOOSTER', {}).get('after_shuffle')
			if handler:
				handler(state, c)


# ---------------------------------------------------------------------------
# Curse / RIFT helpers
# ---------------------------------------------------------------------------
def find_enemy_curse(state, owner):
	for c in state.deck:
		if c.cid == 'JU_ON' and c.owner == opp(owner):
			return c
	return None


def get_or_create_enemy_curse(state, owner):
	ju = find_enemy_curse(state, owner)
	if ju is None:
		ju = Card('JU_ON', opp(owner))
		add_card(state, ju, 'bottom')
	return ju


def find_own_curse(state, owner):
	for c in state.deck:
		if c.cid == 'JU_ON' and c.owner == owner:
			return c
	return None


def get_or_create_own_curse(state, owner):
	ju = find_own_curse(state, owner)
	if ju is None:
		ju = Card('JU_ON', owner)
		add_card(state, ju, 'bottom')
	return ju


def enhance_enemy_curse(state, owner, amount):
	if amount <= 0:
		return
	ju = get_or_create_enemy_curse(state, owner)
	give_power(state, ju, amount, None)


def enhance_own_curse(state, owner, amount):
	if amount <= 0:
		return
	ju = get_or_create_own_curse(state, owner)
	give_power(state, ju, amount, None)


def reduce_enemy_curse_power(state, owner, amount):
	ju = find_enemy_curse(state, owner)
	if ju is None or ju.power < amount:
		return False
	ju.power -= amount
	return True


def total_enemy_curse_power(state, owner):
	ju = find_enemy_curse(state, owner)
	return ju.power if ju else 0


def consume_rift(state, owner, count):
	rifts = [c for c in state.deck if c.cid == 'RIFT' and c.owner == owner]
	if len(rifts) < count:
		return False
	chosen = random.sample(rifts, count)
	for c in chosen:
		exile_card(state, c, owner)
	return True


# ---------------------------------------------------------------------------
# Reveal / round flow
# ---------------------------------------------------------------------------
def record_round(state):
	state.total_rounds_recorded += 1
	for c in state.deck:
		if c.is_start or c.exiled:
			continue
		state.present_rounds[c.id] += 1
	for cid_id, dmg in state.total_damage_instance.items():
		if dmg > 0.0001:
			state.rounds_with_damage_instance[cid_id] += 1


def reset_round(state):
	state.cards_revealed_this_round = 0
	state.revealed_this_round = []
	state.friendly_buried_this_round = {'A': 0, 'B': 0}
	state.enemy_buried_this_round = {'A': 0, 'B': 0}
	state.staged_this_round = {'A': 0, 'B': 0}
	state.enemy_revealed_this_round = {'A': 0, 'B': 0}
	state.graveyard_counts = {'A': 0, 'B': 0}
	state.total_damage_instance = defaultdict(float)
	trim_deck(state)


def shuffle_deck(state):
	start = state.start_card
	if start in state.deck:
		state.deck.remove(start)
	others = state.deck[:]
	random.shuffle(others)
	total = len(others) + 1
	mean = (total - 1) / 2.0
	std = max(1.0, total * START_STD_FACTOR)
	idx = int(round(random.gauss(mean, std)))
	idx = max(0, min(total - 2, idx))
	others.insert(idx, start)
	state.deck = others
	state.after_shuffle_pending = True


def on_start_card_revealed(state, card):
	if state.round_started:
		record_round(state)
		reset_round(state)
	state.round_num += 1
	state.round_started = True
	state.start_card = card
	shuffle_deck(state)


def reveal_card(state, card):
	state.cards_revealed_this_round += 1
	state.revealed_this_round.append(card)
	state.reveal_card = card
	state.reveal_placed = False

	if card in state.deck:
		state.deck.remove(card)

	if state.after_shuffle_pending:
		state.after_shuffle_pending = False
		event_after_shuffle(state)

	# Track enemy reveals for Quick Response Protocol
	for owner in ('A', 'B'):
		if card.owner != owner:
			state.enemy_revealed_this_round[owner] += 1
			if state.enemy_revealed_this_round[owner] % 3 == 0:
				for c in iter_listeners(state):
					if c.owner == owner and c.cid == 'QUICK_RESPONSE_PROTOCOL' and meets_linger_cost(state, c):
						target = random_friendly(state, owner, exclude_self=c)
						if target:
							stage_card(state, target, owner)

	if card.cid == 'JU_ON':
		event_on_enemy_curse_revealed(state, card.owner, card)

	handler = CARD_REGISTRY.get(card.cid, {}).get('on_reveal')
	if handler:
		handler(state, card)

	if not card.exiled and not state.reveal_placed:
		state.deck.insert(0, card)

	state.reveal_card = None
	state.reveal_placed = False



# ---------------------------------------------------------------------------
# Card effect registry
# ---------------------------------------------------------------------------
CARD_REGISTRY = {}


def register(cid, **kwargs):
	CARD_REGISTRY[cid] = kwargs


# ---------------- Bury and buried ----------------
def reveal_grave_punch(state, card):
	target = random_friendly(state, card.owner, exclude_self=card)
	if target:
		bury_card(state, target, card.owner)
	damage_enemy(state, card, (3 + card.power) * 2)


register('GRAVE_PUNCH', on_reveal=reveal_grave_punch)


def reveal_grave_together(state, card):
	ft = random_friendly(state, card.owner, exclude_self=card)
	if ft:
		bury_card(state, ft, card.owner)
	es = all_enemy(state, card.owner)
	chosen = random.sample(es, min(2, len(es))) if len(es) >= 2 else es
	for t in chosen:
		bury_card(state, t, card.owner)


register('GRAVE_TOGETHER', on_reveal=reveal_grave_together)


def reveal_corpse_canon(state, card):
	target = random_friendly(state, card.owner, exclude_self=card)
	if target:
		bury_card(state, target, card.owner)


def on_friendly_buried_corpse_canon(state, card, buried_card):
	damage_enemy(state, card, 2 + card.power)


register('CORPSE_CANON', on_reveal=reveal_corpse_canon,
		 on_friendly_buried=on_friendly_buried_corpse_canon)


def reveal_grave_invitation(state, card):
	damage_enemy(state, card, 4 + card.power)
	count = state.graveyard_counts[card.owner]
	es = all_enemy(state, card.owner)
	chosen = random.sample(es, min(count, len(es))) if count > 0 and es else []
	for t in chosen:
		bury_card(state, t, card.owner)


register('GRAVE_INVITATION', on_reveal=reveal_grave_invitation)


def reveal_grave_keeper(state, card):
	damage_enemy(state, card, 6 + card.power)


def on_friendly_buried_grave_keeper(state, card, buried_card):
	stage_card(state, card, card.owner)


register('GRAVE_KEEPER', on_reveal=reveal_grave_keeper,
		 on_friendly_buried=on_friendly_buried_grave_keeper)


def reveal_body_canon(state, card):
	count = max(0, len(all_friendly(state, card.owner)) - 1)
	damage_enemy(state, card, 3 * count + card.power)
	for c in all_friendly(state, card.owner):
		if c is card:
			continue
		bury_card(state, c, card.owner)


register('BODY_CANON', on_reveal=reveal_body_canon)


def reveal_large_scale_death(state, card):
	top = [c for c in reversed(state.deck) if not c.is_start][:4]
	for t in top:
		bury_card(state, t, card.owner)


register('LARGE_SCALE_DEATH', on_reveal=reveal_large_scale_death)


def reveal_small_scale_death(state, card):
	top = [c for c in reversed(state.deck) if not c.is_start][:2]
	for t in top:
		bury_card(state, t, card.owner)
	enhance_enemy_curse(state, card.owner, 1)


register('SMALL_SCALE_DEATH', on_reveal=reveal_small_scale_death)


def reveal_unstable_portal(state, card):
	tf = random_friendly(state, card.owner, exclude_self=card)
	if tf:
		stage_card(state, tf, card.owner)
	bf = random_friendly(state, card.owner, exclude_self=card)
	if bf:
		bury_card(state, bf, card.owner)


register('UNSTABLE_PORTAL', on_reveal=reveal_unstable_portal)


def on_staged_wise_burial(state, card):
	pool = [c for c in all_friendly(state, card.owner) if c.cid in DEATHRATTLE_CIDS]
	if pool:
		target = random.choice(pool)
		bury_card(state, target, card.owner)


register('WISE_BURIAL', on_staged=on_staged_wise_burial)


def reveal_grave_portal(state, card):
	target = random_enemy(state, card.owner)
	if target:
		bury_card(state, target, card.owner)


def on_buried_grave_portal(state, card):
	target = random_friendly(state, card.owner, exclude_self=card)
	if target:
		stage_card(state, target, card.owner)


register('GRAVE_PORTAL', on_reveal=reveal_grave_portal,
		 on_buried=on_buried_grave_portal)


def reveal_soldier_skeleton(state, card):
	damage_enemy(state, card, 3 + card.power)


def on_buried_soldier_skeleton(state, card):
	stage_card(state, card, card.owner)


register('SOLDIER_SKELETON', on_reveal=reveal_soldier_skeleton,
		 on_buried=on_buried_soldier_skeleton)


register('UNDEAD_CURSER')  # no clear damage effect in descriptions


def reveal_avenger(state, card):
	damage_enemy(state, card, 3 + card.power)


def on_buried_avenger(state, card):
	give_power(state, card, 2, card)


register('AVENGER', on_reveal=reveal_avenger, on_buried=on_buried_avenger)


def reveal_confused_portalmancer(state, card):
	target = random_friendly(state, card.owner, exclude_self=card)
	if target:
		bury_card(state, target, card.owner)


def on_buried_confused_portalmancer(state, card):
	for _ in range(3):
		add_card(state, Card('RIFT', card.owner), 'bottom')


register('CONFUSED_PORTALMANCER', on_reveal=reveal_confused_portalmancer,
		 on_buried=on_buried_confused_portalmancer)


def reveal_cursed_corpse(state, card):
	enhance_enemy_curse(state, card.owner, 1)


def on_buried_cursed_corpse(state, card):
	damage_enemy(state, card, (1 + card.power) * 3)


register('CURSED_CORPSE', on_reveal=reveal_cursed_corpse,
		 on_buried=on_buried_cursed_corpse)


def on_buried_scapegoat(state, card):
	damage_enemy(state, card, 3 + card.power)
	target = random_friendly(state, card.owner, exclude_self=card)
	if target:
		stage_card(state, target, card.owner)


register('SCAPEGOAT', on_buried=on_buried_scapegoat)


def reveal_spike_skeleton(state, card):
	damage_enemy(state, card, 3 + card.power)


def on_buried_spike_skeleton(state, card):
	damage_enemy(state, card, (2 + card.power) * 2)


register('SPIKE_SKELETON', on_reveal=reveal_spike_skeleton,
		 on_buried=on_buried_spike_skeleton)


def on_buried_martyr(state, card):
	for c in all_friendly(state, card.owner):
		give_power(state, c, 1, card)


register('MARTYR', on_buried=on_buried_martyr)


def reveal_slime(state, card):
	damage_enemy(state, card, 4 + card.power)


def on_buried_slime(state, card):
	card.bury_count += 1
	if card.bury_count >= 2:
		card.bury_count = 0
		add_card(state, Card('SLIME', card.owner), 'bottom')


register('SLIME', on_reveal=reveal_slime, on_buried=on_buried_slime)


# ---------------- Conjure ----------------
def reveal_fall_into_rift(state, card):
	if consume_rift(state, card.owner, 1):
		target = random_enemy(state, card.owner)
		if target:
			bury_card(state, target, card.owner)


register('FALL_INTO_RIFT', on_reveal=reveal_fall_into_rift)


def reveal_rift_insect(state, card):
	add_card(state, Card('RIFT', card.owner), 'bottom')


register('RIFT_INSECT', on_reveal=reveal_rift_insect)


def reveal_sacrifice_ritual(state, card):
	fs = [c for c in all_friendly(state, card.owner) if c is not card]
	chosen = random.sample(fs, min(2, len(fs))) if len(fs) >= 2 else fs
	for t in chosen:
		bury_card(state, t, card.owner)
	for _ in range(2):
		add_card(state, Card('RIFT', card.owner), 'bottom')


register('SACRIFICE_RITUAL', on_reveal=reveal_sacrifice_ritual)


def on_friendly_exiled_rift_coffin(state, card, exiled_card):
	if not meets_linger_cost(state, card):
		return
	target = random_enemy(state, card.owner)
	if target:
		bury_card(state, target, card.owner)


register('RIFT_COFFIN', on_friendly_exiled=on_friendly_exiled_rift_coffin)


def reveal_rift_dragon(state, card):
	if consume_rift(state, card.owner, 2):
		damage_enemy(state, card, 6 + card.power)


register('RIFT_DRAGON', on_reveal=reveal_rift_dragon)


def reveal_rift_guide(state, card):
	if consume_rift(state, card.owner, 2):
		es = all_enemy(state, card.owner)
		chosen = random.sample(es, min(2, len(es))) if len(es) >= 2 else es
		for t in chosen:
			bury_card(state, t, card.owner)


register('RIFT_GUIDE', on_reveal=reveal_rift_guide)


def reveal_rift_monster(state, card):
	if consume_rift(state, card.owner, 1):
		damage_enemy(state, card, 4 + card.power)


register('RIFT_MONSTER', on_reveal=reveal_rift_monster)


def reveal_rift_summoner(state, card):
	if consume_rift(state, card.owner, 1):
		target = random_friendly(state, card.owner, exclude_self=card)
		if target:
			stage_card(state, target, card.owner)


register('RIFT_SUMMONER', on_reveal=reveal_rift_summoner)


def on_friendly_exiled_deathbed_curse(state, card, exiled_card):
	if not meets_linger_cost(state, card):
		return
	enhance_enemy_curse(state, card.owner, 1)


register('DEATHBED_CURSE', on_friendly_exiled=on_friendly_exiled_deathbed_curse)


def reveal_rift_devourer(state, card):
	damage_enemy(state, card, 2 + card.power)


def on_friendly_exiled_rift_devourer(state, card, exiled_card):
	give_power(state, card, 1, card)


register('RIFT_DEVOURER', on_reveal=reveal_rift_devourer,
		 on_friendly_exiled=on_friendly_exiled_rift_devourer)


# Tokens
def reveal_rift(state, card):
	target = random_friendly(state, card.owner, exclude_self=card)
	if target:
		stage_card(state, target, card.owner)
	exile_card(state, card, card.owner)


register('RIFT', on_reveal=reveal_rift)


def reveal_ju_on(state, card):
	if card.power > 0:
		damage_enemy(state, card, card.power)


register('JU_ON', on_reveal=reveal_ju_on)


# ---------------- Curse ----------------
def reveal_curse_summoner(state, card):
	if reduce_enemy_curse_power(state, card.owner, 1):
		target = random_friendly(state, card.owner, exclude_self=card)
		if target:
			stage_card(state, target, card.owner)


register('CURSE_SUMMONER', on_reveal=reveal_curse_summoner)


def reveal_poisoner(state, card):
	enhance_enemy_curse(state, card.owner, 1)
	damage_enemy(state, card, 3 + card.power)


register('POISONER', on_reveal=reveal_poisoner)


def reveal_rift_curse(state, card):
	enhance_enemy_curse(state, card.owner, 1)
	add_card(state, Card('RIFT', card.owner), 'bottom')


register('RIFT_CURSE', on_reveal=reveal_rift_curse)


def reveal_cursed_skeleton(state, card):
	enhance_enemy_curse(state, card.owner, state.graveyard_counts[card.owner])


register('CURSED_SKELETON', on_reveal=reveal_cursed_skeleton)


def reveal_curse_thirst_beast(state, card):
	damage_enemy(state, card, 4 + card.power)


def on_enemy_curse_revealed_ctb(state, card, curse_card):
	stage_card(state, card, card.owner)


register('CURSE_THIRST_BEAST', on_reveal=reveal_curse_thirst_beast,
		 on_enemy_curse_revealed=on_enemy_curse_revealed_ctb)


def reveal_curse_thirst_shaman(state, card):
	power = total_enemy_curse_power(state, card.owner)
	fs = all_friendly(state, card.owner)
	for _ in range(power):
		if fs:
			give_power(state, random.choice(fs), 1, card)


register('CURSE_THIRST_SHAMAN', on_reveal=reveal_curse_thirst_shaman)


def on_enemy_got_power_moth_man(state, card, target_card, amount):
	if target_card.cid == 'JU_ON':
		target = random_friendly(state, card.owner, exclude_self=card)
		if target:
			stage_card(state, target, card.owner)


register('MOTH_MAN', on_enemy_got_power=on_enemy_got_power_moth_man)


def reveal_premature(state, card):
	if reduce_enemy_curse_power(state, card.owner, 1):
		ju = find_enemy_curse(state, card.owner)
		if ju:
			stage_card(state, ju, card.owner)


register('PREMATURE', on_reveal=reveal_premature)


def reveal_sacrificial_curse(state, card):
	target = random_friendly(state, card.owner, exclude_self=card)
	if target:
		bury_card(state, target, card.owner)
	enhance_enemy_curse(state, card.owner, 2)


register('SACRIFICIAL_CURSE', on_reveal=reveal_sacrificial_curse)


def reveal_crow_crowd(state, card):
	ju = get_or_create_enemy_curse(state, card.owner)
	for c in all_friendly(state, card.owner):
		if c.power > 0:
			add_power_clamped(ju, c.power)
			c.power = 0


register('CROW_CROWD', on_reveal=reveal_crow_crowd)


def on_their_took_dmg_curse_enchantment(state, card, amount):
	if not meets_linger_cost(state, card):
		return
	enhance_enemy_curse(state, card.owner, 1)


register('CURSE_ENCHANTMENT', on_their_took_dmg=on_their_took_dmg_curse_enchantment)


def reveal_deterioration(state, card):
	power = total_enemy_curse_power(state, card.owner)
	enhance_enemy_curse(state, card.owner, power // 2)


register('DETERIORATION', on_reveal=reveal_deterioration)


def reveal_proliferating_curse(state, card):
	ju = find_enemy_curse(state, card.owner)
	if ju:
		add_card(state, Card('JU_ON', opp(card.owner)), 'bottom')


register('PROLIFERATING_CURSE', on_reveal=reveal_proliferating_curse)


# ---------------- General ----------------
def reveal_blacksmith(state, card):
	target = random_friendly(state, card.owner, exclude_self=card)
	if target:
		give_power(state, target, 1, card)
	damage_enemy(state, card, 3 + card.power)


register('BLACKSMITH', on_reveal=reveal_blacksmith)


def reveal_blind_combat_priest(state, card):
	targets = [c for c in reversed(state.deck) if not c.is_start][:1]
	for t in targets:
		give_power(state, t, 3, card)


register('BLIND_COMBAT_PRIEST', on_reveal=reveal_blind_combat_priest)


def reveal_coffin_maker(state, card):
	target = random_enemy(state, card.owner)
	if target:
		bury_card(state, target, card.owner)
	damage_enemy(state, card, 3 + card.power)


register('COFFIN_MAKER', on_reveal=reveal_coffin_maker)


def reveal_curse_thirst_summoner(state, card):
	if reduce_enemy_curse_power(state, card.owner, 1):
		target = random_friendly(state, card.owner, exclude_self=card)
		if target:
			stage_card(state, target, card.owner)


register('CURSE_THIRST_SUMMONER', on_reveal=reveal_curse_thirst_summoner)


def reveal_mad_scientist(state, card):
	targets = [c for c in reversed(state.deck) if not c.is_start][:3]
	for t in targets:
		give_power(state, t, 2, card)


register('MAD_SCIENTIST', on_reveal=reveal_mad_scientist)


def reveal_sacrificial_sword(state, card):
	target = random_friendly(state, card.owner, exclude_self=card)
	if target:
		bury_card(state, target, card.owner)
	fs = [c for c in all_friendly(state, card.owner) if c is not card]
	chosen = random.sample(fs, min(2, len(fs))) if len(fs) >= 2 else fs
	for t in chosen:
		give_power(state, t, 1, card)


register('SACRIFICIAL_SWORD', on_reveal=reveal_sacrificial_sword)


def reveal_side_effect_portal(state, card):
	enhance_own_curse(state, card.owner, 2)
	target = random_friendly(state, card.owner, exclude_self=card)
	if target:
		stage_card(state, target, card.owner)


register('SIDE_EFFECT_PORTAL', on_reveal=reveal_side_effect_portal)


def reveal_the_fool(state, card):
	enemies = all_enemy(state, card.owner)
	if enemies:
		max_power = max(c.power for c in enemies)
		candidates = [c for c in enemies if c.power == max_power]
		target = random.choice(candidates)
		stage_card(state, target, card.owner)
	damage_enemy(state, card, 4 + card.power)


register('THE_FOOL', on_reveal=reveal_the_fool)


def reveal_advance_portal(state, card):
	card.reveal_count = getattr(card, 'reveal_count', 0) + 1
	if card.reveal_count % 2 == 0:
		for _ in range(2):
			target = random_friendly(state, card.owner, exclude_self=card)
			if target:
				stage_card(state, target, card.owner)


register('ADVANCE_PORTAL', on_reveal=reveal_advance_portal)


def reveal_all_for_one(state, card):
	total = sum(c.power for c in state.deck if not c.is_start)
	if state.reveal_card and not state.reveal_card.is_start:
		total += state.reveal_card.power
	damage_enemy(state, card, total + card.power)


register('ALL_FOR_ONE', on_reveal=reveal_all_for_one)


def reveal_almighty(state, card):
	card.reveal_count = getattr(card, 'reveal_count', 0) + 1
	if card.reveal_count % 2 == 0:
		damage_enemy(state, card, 1 + card.power)
		target = random_friendly(state, card.owner, exclude_self=card)
		if target:
			stage_card(state, target, card.owner)
		te = random_enemy(state, card.owner)
		if te:
			bury_card(state, te, card.owner)
		tfp = random_friendly(state, card.owner, exclude_self=card)
		if tfp:
			give_power(state, tfp, 1, card)
		add_card(state, Card('RIFT', card.owner), 'bottom')
		enhance_enemy_curse(state, card.owner, 1)


register('ALMIGHTY', on_reveal=reveal_almighty)


def reveal_anti_creature_weapon(state, card):
	es = all_enemy(state, card.owner)
	chosen = random.sample(es, min(2, len(es))) if len(es) >= 2 else es
	for t in chosen:
		bury_card(state, t, card.owner)


register('ANTI_CREATURE_WEAPON', on_reveal=reveal_anti_creature_weapon)


def reveal_bone_combination(state, card):
	damage_enemy(state, card, state.enemy_buried_this_round[card.owner] + card.power)


register('BONE_COMBINATION', on_reveal=reveal_bone_combination)


def reveal_dr_manhattan(state, card):
	if card.power >= 4:
		card.power -= 4
		for _ in range(2):
			target = random_friendly(state, card.owner, exclude_self=card)
			if target:
				stage_card(state, target, card.owner)
		es = all_enemy(state, card.owner)
		chosen = random.sample(es, min(2, len(es))) if len(es) >= 2 else es
		for t in chosen:
			bury_card(state, t, card.owner)


register('DR_MANHATTAN', on_reveal=reveal_dr_manhattan)


def reveal_flesh_combination(state, card):
	damage_enemy(state, card, len(all_friendly(state, card.owner)) + card.power)


register('FLESH_COMBINATION', on_reveal=reveal_flesh_combination)


def reveal_goblin_assassin_team(state, card):
	damage_enemy(state, card, 4 + card.power)


def on_staged_goblin_assassin_team(state, card):
	target = random_enemy(state, card.owner)
	if target:
		bury_card(state, target, card.owner)


register('GOBLIN_ASSASSIN_TEAM', on_reveal=reveal_goblin_assassin_team,
		 on_staged=on_staged_goblin_assassin_team)


def reveal_goblin_charge_team(state, card):
	damage_enemy(state, card, 2 + card.power)


def on_staged_goblin_charge_team(state, card):
	damage_enemy(state, card, 4 + card.power)


register('GOBLIN_CHARGE_TEAM', on_reveal=reveal_goblin_charge_team,
		 on_staged=on_staged_goblin_charge_team)


def reveal_power_craver(state, card):
	damage_enemy(state, card, 3 + card.power)
	give_power(state, card, 3, card)


register('POWER_CRAVER', on_reveal=reveal_power_craver)


def reveal_power_surge(state, card):
	damage_enemy(state, card, 3 + card.power)


def on_staged_power_surge(state, card):
	fs = [c for c in all_friendly(state, card.owner) if c is not card]
	chosen = random.sample(fs, min(2, len(fs))) if len(fs) >= 2 else fs
	for t in chosen:
		give_power(state, t, 1, card)


register('POWER_SURGE', on_reveal=reveal_power_surge,
		 on_staged=on_staged_power_surge)


register('QUICK_RESPONSE_PROTOCOL')  # handled inline in reveal_card


def reveal_snatcher(state, card):
	damage_enemy(state, card, 3 + card.power)


def on_staged_snatcher(state, card):
	target = random_friendly(state, card.owner, exclude_self=card)
	if target:
		stage_card(state, target, card.owner)


def on_buried_snatcher(state, card):
	target = random_enemy(state, card.owner)
	if target:
		bury_card(state, target, card.owner)


register('SNATCHER', on_reveal=reveal_snatcher, on_staged=on_staged_snatcher,
		 on_buried=on_buried_snatcher)


def reveal_tactical_breacher(state, card):
	damage_enemy(state, card, 4 + card.power)


def on_staged_tactical_breacher(state, card):
	give_power(state, card, 1, card)


register('TACTICAL_BREACHER', on_reveal=reveal_tactical_breacher,
		 on_staged=on_staged_tactical_breacher)


def on_friendly_got_power_weapon_spirit(state, card, target_card, amount):
	if not meets_linger_cost(state, card):
		return
	# Direct increment to avoid recursive Power explosion.
	if target_card is not card:
		add_power_clamped(target_card, 1)


register('WEAPON_SPIRIT', on_friendly_got_power=on_friendly_got_power_weapon_spirit)


def after_shuffle_booster(state, card):
	for _ in range(2):
		target = random_friendly(state, card.owner, exclude_self=card)
		if target:
			stage_card(state, target, card.owner)
	target = random_friendly(state, card.owner, exclude_self=card)
	if target:
		bury_card(state, target, card.owner)


register('BOOSTER', after_shuffle=after_shuffle_booster)


def reveal_elder_sorcerer(state, card):
	for _ in range(state.staged_this_round[card.owner]):
		fs = all_friendly(state, card.owner)
		if fs:
			give_power(state, random.choice(fs), 1, card)


register('ELDER_SORCERER', on_reveal=reveal_elder_sorcerer)


def on_their_took_dmg_eternal_ghost(state, card, amount):
	if not meets_linger_cost(state, card):
		return
	damage_enemy(state, card, 1 + card.power)


register('ETERNAL_GHOST', on_their_took_dmg=on_their_took_dmg_eternal_ghost)


def reveal_power_siphoner(state, card):
	total = 0
	for c in all_friendly(state, card.owner):
		if c is card:
			continue
		total += c.power
		c.power = 0
	add_power_clamped(card, total)
	damage_enemy(state, card, (2 + card.power) * 2)


register('POWER_SIPHONER', on_reveal=reveal_power_siphoner)


def reveal_power_transfer(state, card):
	es = all_enemy(state, card.owner)
	for _ in range(2):
		if es:
			target = random.choice(es)
			if target.power > 0:
				target.power -= 1
	fs = all_friendly(state, card.owner)
	chosen = random.sample(fs, min(2, len(fs))) if len(fs) >= 2 else fs
	for t in chosen:
		give_power(state, t, 1, card)


register('POWER_TRANSFER', on_reveal=reveal_power_transfer)


def reveal_unfinished_robot(state, card):
	card.power = min(MAX_POWER_PER_CARD, card.power * 2)
	damage_enemy(state, card, 0 + card.power)


register('UNFINISHED_ROBOT', on_reveal=reveal_unfinished_robot)


# ---------------------------------------------------------------------------
# Card pool
# ---------------------------------------------------------------------------
POOL = list(CARD_REGISTRY.keys())
# Do not include tokens in the initial random pool.
POOL = [c for c in POOL if c not in ('RIFT', 'JU_ON', 'START')]


# ---------------------------------------------------------------------------
# Simulation driver
# ---------------------------------------------------------------------------
def init_game(deck_size_each=6, hp_per_side=None):
	state = GameState(hp_per_side=hp_per_side)
	deck_cards = []
	for _ in range(deck_size_each):
		deck_cards.append(Card(random.choice(POOL), 'A'))
	for _ in range(deck_size_each):
		deck_cards.append(Card(random.choice(POOL), 'B'))
	state.deck = deck_cards
	start = Card('START', 'A', is_start=True)
	state.start_card = start
	state.deck.insert(0, start)
	for c in deck_cards:
		state.id_to_card[c.id] = c
	state.id_to_card[start.id] = start
	return state


def run_sim(deck_size_each=6, sessions=20, rounds_per_session=500,
			warmup_per_session=200, output_path=None, hp_per_side=None):
	global_present = defaultdict(int)
	global_damage = defaultdict(float)
	global_rounds_dmg = defaultdict(int)
	id_to_cid = {}
	total_rounds = 0
	total_steps_all = 0

	# HP mode session-level stats
	hp_mode = hp_per_side is not None
	win_counts = {'A': 0, 'B': 0, 'Draw': 0}
	total_game_rounds = 0
	total_game_damage = 0.0

	for sess in range(sessions):
		state = init_game(deck_size_each=deck_size_each, hp_per_side=hp_per_side)
		target = rounds_per_session + warmup_per_session
		total_steps = 0
		while state.round_num < target:
			if not state.deck or state.game_over:
				break
			card = state.deck.pop()
			if card.is_start:
				on_start_card_revealed(state, card)
			else:
				reveal_card(state, card)
			total_steps += 1
			total_steps_all += 1
			if total_steps_all % 100000 == 0:
				print(f"  ... session {sess + 1}/{sessions}, rounds recorded {total_rounds}, steps={total_steps_all}")

		for cid_id, present in state.present_rounds.items():
			global_present[cid_id] += present
		for cid_id, dmg in state.total_damage_persistent.items():
			global_damage[cid_id] += dmg
		for cid_id, r in state.rounds_with_damage_instance.items():
			global_rounds_dmg[cid_id] += r
		for cid_id, card in state.id_to_card.items():
			id_to_cid[cid_id] = card.cid
		total_rounds += state.total_rounds_recorded

		if hp_mode:
			if state.winner is not None:
				win_counts[state.winner] += 1
			else:
				win_counts['Draw'] += 1
			total_game_rounds += state.total_rounds_recorded
			total_game_damage += sum(state.total_damage_persistent.values())

	# Aggregate results
	totals = defaultdict(lambda: {'damage': 0.0, 'present': 0, 'rounds_dmg': 0})
	for cid_id, present in global_present.items():
		cid = id_to_cid.get(cid_id)
		if cid is None:
			continue
		totals[cid]['damage'] += global_damage.get(cid_id, 0.0)
		totals[cid]['present'] += present
		totals[cid]['rounds_dmg'] += global_rounds_dmg.get(cid_id, 0)

	rows = []
	total_damage = 0.0
	for cid, d in totals.items():
		avg = d['damage'] / d['present'] if d['present'] else 0.0
		prob = d['rounds_dmg'] / d['present'] if d['present'] else 0.0
		rows.append((cid, avg, prob, d['damage'], d['present']))
		total_damage += d['damage']

	rows.sort(key=lambda x: x[1], reverse=True)

	lines = []
	lines.append("")
	lines.append(f"# OneDeck Damage Per Round (steady state, random {deck_size_each}v{deck_size_each}, with replacement)")
	lines.append(f"Sessions: {sessions}, rounds per session: {rounds_per_session}, warmup per session: {warmup_per_session}")
	if hp_mode:
		lines.append(f"HP per side: {hp_per_side}")
		lines.append(f"A wins: {win_counts['A']} ({win_counts['A']/sessions*100:.1f}%) | B wins: {win_counts['B']} ({win_counts['B']/sessions*100:.1f}%) | Draws: {win_counts['Draw']} ({win_counts['Draw']/sessions*100:.1f}%)")
		lines.append(f"Avg rounds per game: {total_game_rounds/sessions:.2f} | Avg total damage per game: {total_game_damage/sessions:.1f}")
	lines.append(f"Total rounds recorded: {total_rounds:,}")
	lines.append(f"Unique card instances tracked: {len(global_present)}")
	lines.append(f"Unique CIDs in totals: {len(totals)}")
	if total_rounds > 0:
		lines.append(f"Total damage to enemy per round (both sides): {total_damage / total_rounds:.3f}")
	lines.append("")
	lines.append("| Card | Display Name | Rarity | Avg Dmg/Round (when present) | Prob Dmg/Round | Total Dmg | Present Rounds |")
	lines.append("|---|---|---|---|---|---|---|")
	for cid, avg, prob, dmg, present in rows:
		lines.append(f"| {cid} | {card_display(cid)} | {card_rarity(cid)} | {avg:.3f} | {prob:.3f} | {dmg:.1f} | {present:,} |")

	output = '\n'.join(lines)
	print(output)
	if output_path:
		with open(output_path, 'w', encoding='utf-8') as f:
			f.write(output)
		print(f"\n[Saved results to {output_path}]")


def write_report(deck_size_each, raw_path, report_path, hp_per_side=None):
	with open(raw_path, 'r', encoding='utf-8') as f:
		raw = f.read()
	hp_line = ""
	if hp_per_side is not None:
		hp_line = f"- 血量限制：敌我双方各 {hp_per_side} HP，任意一方 HP 降至 0 时该 session 结束。\n"
	report = (
		"# OneDeck 每回合伤害分析（蒙特卡洛模拟）\n\n"
		"## 模拟参数\n"
		f"- 卡组：真实 3.0 no cost 卡池，敌我双方各随机 {deck_size_each} 张，可重复。\n"
		"- 回合：只看稳态，两次 Start Card 触发之间为一回合。\n"
		"- Start Card 位置：按 Unity 代码中的高斯分布（mean=中间，std=deckSize×0.15， clamp 不到顶）。\n"
		"- 计入 Power/Counter 效果（Counter/Rest 跳过未建模）。\n"
		"- [Linger] 卡牌已按 Unity 的 `CheckCost_IndexBeforeStartCard` 条件判定："
		"效果只在卡牌位于 Start Card 之前（index 更小、更靠近牌底）时触发。\n"
		+ hp_line +
		"- 统计视角：对敌方玩家造成的伤害，包括敌方 JU_ON 等诅咒卡对自己的伤害。\n"
		"- 模拟量：**100 个独立 session × 每 session 500 个记录回合**。\n\n"
		"## 关键近似与限制\n"
		"1. 为了控制运行时间和防止状态爆炸，对每方卡牌总数做了软上限（约 12~28 张），"
		"RIFT/JU_ON/SLIME 复制等 token 超过上限后会被丢弃。\n"
		"2. Power 单层上限设为 20，防止 WEAPON_SPIRIT、CURSE_ENCHANTMENT 等互动出现指数爆炸。\n"
		"3. Graveyard 按“每回合内友方被埋葬数量”近似（回合结束重置）。\n"
		"4. 未实现 Counter、Rest 跳过、Shield、敌方 AI 差异等细节。\n"
		"5. 一些高成本卡（RIFT_DRAGON、DR_MANHATTAN 等）因 token/Power 资源不足，"
		"模拟中很少触发，结果可能偏低。\n\n"
		"## 结果说明\n"
		"- **Card / Display Name / Rarity**：卡牌 ID、显示名称（从 prefab 解析）和稀有度（Common=普通，Uncommon=稀有，Rare=罕见）。\n"
		"- **Avg Dmg/Round (when present)**：该卡在场时，平均每回合对敌方造成的伤害。\n"
		"- **Prob Dmg/Round (when present)**：该卡在场时，每回合至少造成一次伤害的概率。\n"
		"- **Present Rounds**：该卡（包括复制/token）在所有 session 中累计在场的回合数。\n\n"
		+ raw
	)
	with open(report_path, 'w', encoding='utf-8') as f:
		f.write(report)
	print(f"[Saved report to {report_path}]")


if __name__ == '__main__':
	base_dir = os.path.dirname(os.path.abspath(__file__))
	parser = argparse.ArgumentParser(description='OneDeck damage-per-round Monte Carlo simulator')
	parser.add_argument('--deck-size-each', type=int, default=None,
						help='Number of cards per side (default: ask / run all presets if omitted)')
	parser.add_argument('--hp-per-side', type=int, default=None,
						help='HP cap per side; omit for no HP limit')
	parser.add_argument('--sessions', type=int, default=100)
	parser.add_argument('--rounds-per-session', type=int, default=500)
	parser.add_argument('--warmup-per-session', type=int, default=200)
	parser.add_argument('--output', type=str, default=None,
						help='Raw result markdown path (auto-named if omitted)')
	parser.add_argument('--report', type=str, default=None,
						help='Formatted report path (auto-named if omitted)')
	parser.add_argument('--preset', choices=['all', 'none'], default='none',
						help='Run all preset configs (6/10 with and without 25 HP)')
	parser.add_argument('--dump-pool', choices=['common40', 'trial40'], default=None,
						help='Write the 4.0 trial card table to JSON and exit '
							 '(no simulation)')
	parser.add_argument('--selftest-40', action='store_true',
						help='Run the 4.0 engine self-test (zones, invariants, '
							 'attack entry) and exit (no simulation)')
	parser.add_argument('--report-40', action='store_true',
						help='Generate the 4.0 Common trial reports '
							 '(4 configs x axis batches) and exit')
	parser.add_argument('--export-matches-40', action='store_true',
						help='Attribution step 1: write per-match JSONL '
							 '(matches/matches_<config>.jsonl, 4 configs x '
							 'axis batches x sessions) and exit')
	parser.add_argument('--pairs-40', action='store_true',
						help='Attribution step 2: enumerate all combat-pool '
							 'pairs (6328 combos x seeds x 2 configs), flag '
							 'blowout/stall/non-termination into pairs/ and '
							 'exit')
	parser.add_argument('--regress-40', action='store_true',
						help='Attribution step 3: feature regression on the '
							 'step-1 match exports (damage + win models, '
							 'league table) into regression/ and exit')
	parser.add_argument('--seeds', type=int, default=3,
						help='Seeds per pair for --pairs-40 (default 3)')
	args = parser.parse_args()

	if args.report_40:
		generate_report_40(os.path.join(base_dir, '..', 'outputs', 'sim4'),
						   sessions=max(args.sessions, 1))
		sys.exit(0)
	if args.export_matches_40:
		export_matches_40(os.path.join(base_dir, '..', 'outputs', 'sim4',
									   'matches'),
						  sessions=max(args.sessions, 1))
		sys.exit(0)
	if args.pairs_40:
		pairs_dir = os.path.join(base_dir, '..', 'outputs', 'sim4', 'pairs')
		run_pairs_40(pairs_dir, seeds=max(args.seeds, 1))
		write_pairs_summary(pairs_dir, max(args.seeds, 1))
		sys.exit(0)
	if args.regress_40:
		run_regress_40(os.path.join(base_dir, '..', 'outputs', 'sim4',
									'matches'),
					   os.path.join(base_dir, '..', 'outputs', 'sim4',
									'regression'))
		sys.exit(0)
	if args.selftest_40:
		selftest_40()
		selftest_verbs_40()
		selftest_triggers_40()
		selftest_combat_40()
		selftest_sanity_40()
		sys.exit(0)
	if args.dump_pool:
		name = ('prefab_card_table_common.json' if args.dump_pool == 'common40'
				else 'prefab_card_table_trial.json')
		out_path = os.path.join(base_dir, '..', 'outputs', 'sim4', name)
		dump_card_pool_40(out_path)
		sys.exit(0)

	if args.preset == 'all':
		# Run all preset configs
		for size in (6, 10):
			raw_path = os.path.join(base_dir, f'sim_results_{size}v{size}.md')
			rpt_path = os.path.join(base_dir, f'damage_analysis_report_{size}v{size}.md')
			run_sim(deck_size_each=size, sessions=args.sessions,
					rounds_per_session=args.rounds_per_session,
					warmup_per_session=args.warmup_per_session,
					output_path=raw_path)
			write_report(size, raw_path, rpt_path)
			print()
		for size in (6, 10):
			raw_path = os.path.join(base_dir, f'sim_results_{size}v{size}_hp25.md')
			rpt_path = os.path.join(base_dir, f'damage_analysis_report_{size}v{size}_hp25.md')
			run_sim(deck_size_each=size, sessions=args.sessions,
					rounds_per_session=args.rounds_per_session,
					warmup_per_session=args.warmup_per_session,
					output_path=raw_path, hp_per_side=25)
			write_report(size, raw_path, rpt_path, hp_per_side=25)
			print()
	elif args.deck_size_each is None:
		parser.error('must specify --deck-size-each or use --preset all')
	else:
		hp_tag = f"_hp{args.hp_per_side}" if args.hp_per_side is not None else ""
		raw_path = args.output or os.path.join(base_dir,
			f'sim_results_{args.deck_size_each}v{args.deck_size_each}{hp_tag}.md')
		rpt_path = args.report or os.path.join(base_dir,
			f'damage_analysis_report_{args.deck_size_each}v{args.deck_size_each}{hp_tag}.md')
		run_sim(deck_size_each=args.deck_size_each, sessions=args.sessions,
				rounds_per_session=args.rounds_per_session,
				warmup_per_session=args.warmup_per_session,
				output_path=raw_path, hp_per_side=args.hp_per_side)
		write_report(args.deck_size_each, raw_path, rpt_path,
					 hp_per_side=args.hp_per_side)
