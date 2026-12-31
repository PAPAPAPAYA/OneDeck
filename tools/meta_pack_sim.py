# Status: active
# Evidence: docs/OuterLoop_Design_Of_Record.md
# Note: Live-pool outer-loop pack and career simulator for current MetaRollService/MetaSettleService economy; successor to archived outer_loop_sim.py.

"""
Live-pool outer-loop pack & career simulator for OneDeck.

Ports the current production outer-loop services so pack rarity weights and graduation pace can be
evaluated without opening Unity:
	- Pool: Assets/SORefs/ShopRefs/ShopPoolRef.asset + card prefabs -> MetaPoolProvider.Describe.
	- Utility target gating: Assets/Scripts/Managers/UtilityAvailability.cs.
	- Row grammar & pack contents: Assets/Scripts/Managers/MetaRollService.cs.
	- Settlement & unlock snapshot semantics: Assets/Scripts/Managers/MetaSettleService.cs
	  (UI path: BeginSession pre-rolls all rows, tile flips never mutate session.ActiveSnapshot,
	  ClaimPick materializes against live owned, applies the claim-time roster cap guard, and
	  pre-rolled unclaimed rows stay exactly as rolled at session start).
	- Meta pack contents: RollMetaPack draws uniform random without replacement among the uncapped
	  roster ids (the stream is Python random.Random: statistically faithful, not bit-identical to
	  C# System.Random).
	- "sreroll" (转运) grants free per-visit shop rerolls, a shop economy bonus outside the
	  card-pool graduation math, so it is kept in the roster (eligible for meta pack draws) but its
	  grant is not modeled as an XP/card-pool modifier.
	- fixed_g5_settle_reroll (反悔) sits in FIXED_UNLOCK_CATALOG for batch-order parity; its
	  optional once-per-settlement pack-row reroll is a player policy this milestone model does not
	  assume (rows are never auto-rerolled).
	- Opponent strength curve: Assets/Scripts/Net/OpponentStrengthPlanner.cs.

Why checked in: docs/OuterLoop_Design_Of_Record.md Watchpoint/Tools note requires new models to live in
the repo rather than an archived prototype. tools/archive/outer_loop_sim.py models the retired 2026-11-28
g x p_gold economy and is left untouched.

Knob semantics:
	- gold_chance maps to MetaConfigSO.goldChance (live field; overridden per run via gold_chance kwarg
	  or swept via --gold-list / --gold-grid).
	- w_fill (rare_fill_weight) maps to live MetaConfigSO.rareFillWeight (Route 1, default 0.2): Rare
	  weight vs U=1 on global fill slots of every card pack (including gold pack slots 2+). None uses
	  cfg["rareFillWeight"]; pass 1.0 for the pre-Route-1 uniform fill.
	- w_dir (directed_rare_weight) maps to live MetaConfigSO.directedRareWeight (Route 1, default 0.2):
	  Rare weight vs U=1 on a Directed pack's kind slot ONLY. Gold's guaranteed Rare slot stays uniform.
	  w_dir has no effect once a kind holds only Rares (all weights scale equally), and never affects
	  AvailableKinds (kinds still become unavailable only when 0 unowned candidates remain).
	- These knobs change neither XP, picks granted, nor pack sizes, so pick cadence is invariant; only
	  the rarity composition of claims (and target-gated utility rejection timing) changes.

Usage:
	python tools/meta_pack_sim.py
	python tools/meta_pack_sim.py sweep --trials 2000 --policy gold_dir_mixed
	python tools/meta_pack_sim.py packs --w-fill 1.0
	python tools/meta_pack_sim.py grid --trials 1000
	python tools/meta_pack_sim.py min --trials 1500 --tol 0
"""
import argparse
import math
import os
import random
import re
import statistics
import sys
import time
from collections import Counter

REPO_ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))

SHOP_POOL_REF_PATH = os.path.join(REPO_ROOT, "Assets", "SORefs", "ShopRefs", "ShopPoolRef.asset")
META_CONFIG_PATH = os.path.join(REPO_ROOT, "Assets", "SORefs", "OuterLoop", "MetaConfig.asset")
OPP_MATCHING_CONFIG_PATH = os.path.join(REPO_ROOT, "Assets", "Resources", "OpponentMatchingConfig.asset")
GAME_SCENE_PATH = os.path.join(REPO_ROOT, "Assets", "Scenes", "GameScene.unity")

# Script GUIDs from the corresponding .cs.meta files (CardScript / three meter effects).
CARD_SCRIPT_GUID = "f47b4b127fc943869d9dbca8f00704e8"
METER_GUIDS = (
	"83350cd29f6e37648be41dfcb00a5759",  # DeckSizeIncreaseEffect
	"d0eb91575cb21f447ab1c44d5f2aa91d",  # UpgradeCapIncreaseEffect
	"52ec319e7dc39d04883e670017b01eef",  # HpMaxIncreaseEffect
)

# EnumStorage.Tag ints (append-only enum; serialized prefab myTags store these ints).
TAG_NONE = 0
TAG_DEATHRATTLE = 3
TAG_BURY = 4
TAG_ENHANCE = 5
TAG_BELIEVER = 6
TAG_EXILE = 7
TAG_CURSE = 8
TAG_AWAKEN = 9
TAG_PASSIVE = 10
TAG_REVIVE = 11
TAG_ENHANCEREACTION = 12
TAG_MULTIATTACK = 13

# UtilityAvailability target-dependent UtilityKind ints.
UKIND_RARITY_SLOT_U = 5
UKIND_RARITY_SLOT_R = 6
UKIND_RARITY_WEIGHT = 7
UKIND_RESERVED_TAG = 10

KIND_NAMES = (
	"ReviveAwaken", "BelieverExile", "Curse", "Grave", "DeathRattle",
	"Enhance", "EnhanceReaction", "MultiAttack", "Passive", "Utility",
)

# MetaOffer kinds as tuples (offer_kind, directed_kind, meta_ids); 0=Directed, 1=Gold, 2=Mixed, 3=Meta.
OFFER_DIR, OFFER_GOLD, OFFER_MIXED, OFFER_META = 0, 1, 2, 3

DIRECTED_ID = "fixed_g1_directed_packs"
GOLD_ID = "fixed_g2_gold_pack"
RUNSHAPE_G4_ID = "fixed_g4_run_shape"
ROW_WIDTH_ID = "fixed_g8_row_width"
XP_GAIN_ID = "fixed_g10_xp_gain"
META_POOL_ID = "fixed_g11_meta_pool"

# MetaFixedUnlockCatalog.All order is load-bearing: Due() walks in this exact order and stops at
# fixedUnlockOfferCap, so unpresented rungs remain due for later settlements.
FIXED_UNLOCK_CATALOG = (
	(DIRECTED_ID, 1),
	(GOLD_ID, 2),
	("fixed_g4_slots", 4),
	("fixed_g4_ceilings", 4),
	(RUNSHAPE_G4_ID, 4),
	("fixed_g5_settle_reroll", 5),
	("fixed_g6_ceilings", 6),
	("fixed_g8_slots", 8),
	(ROW_WIDTH_ID, 8),
	("fixed_g8_run_shape", 8),
	("fixed_g10_ceilings", 10),
	(XP_GAIN_ID, 10),
	(META_POOL_ID, 11),
	("fixed_g20_ceilings", 20),
)

DEFAULT_META_CONFIG = {
	"winXp": 1.0, "lossXp": 0.25, "slope": 0.5,
	"gradeOverflow": 1.0, "gradeOnTarget": 1.0, "gradeBelow": 0.5,
	"rowWidth": 3, "rowWidthWide": 4,
	"goldChance": 0.09, "directedChance": 0.3, "directedPerTier": 0.1, "directedCap": 0.5,
	"metaChancePerSlot": 0.1, "metaCardsPerPack": 2,
	"directedRareWeight": 0.2, "rareFillWeight": 0.2,
	"xpPerTierBonus": 0.5,  # Not serialized in MetaConfig.asset; C# field initializer value.
	"packSizeEarly": 2, "packSizeLate": 3, "earlyPickCount": 5,
	"utilityStableTargetMin": 5, "fixedUnlockOfferCap": 3,
}

DEFAULT_ROSTER = (("xp", 2), ("dir", 2), ("hp", 3), ("funds", 3), ("income", 3), ("sreroll", 1))
DEFAULT_OPP_MATCHING = {
	"curveStartOffset": -147, "curveEndOffset": 35, "depthStepPerBand": 40,
	"ftueRuns": 3, "ftueRampRuns": 4, "ftueStartOffset": -512, "ftuePreferWeakest": 1,
}
# Measured weakest FTUE opponent EffectiveRatings on the live pool (uploader_mmr floor 1048).
LIVE_FTUE_WEAKEST_EFF = (1048, 1008, 968, 928)


def _read_text(path):
	with open(path, "r", encoding="utf-8") as f:
		return f.read()


def _parse_yaml_scalars(text):
	"""Extract flat `  key: value` scalars from a Unity YAML asset (no external YAML dependency)."""
	out = {}
	for ln in text.splitlines():
		m = re.match(r"^  ([A-Za-z0-9_]+):[ \t]*(.*)$", ln)
		if not m:
			continue
		key, raw = m.group(1), m.group(2).strip()
		if raw == "" or raw.startswith("{"):
			continue
		try:
			if "." in raw or "e" in raw.lower():
				out[key] = float(raw)
			else:
				out[key] = int(raw)
		except ValueError:
			out[key] = raw
	return out


def _parse_roster(text):
	roster = []
	in_roster = False
	cur_id = None
	for ln in text.splitlines():
		if ln.startswith("  roster:"):
			in_roster = True
			continue
		if in_roster:
			m_id = re.match(r"^  - id:[ \t]*(\S+)", ln)
			m_cap = re.match(r"^    cap:[ \t]*(\d+)", ln)
			if m_id:
				cur_id = m_id.group(1)
			elif m_cap and cur_id is not None:
				roster.append((cur_id, int(m_cap.group(1))))
				cur_id = None
			elif ln.startswith("  ") and not ln.startswith("   "):
				break
	return tuple(roster) if roster else DEFAULT_ROSTER


def load_meta_config():
	text = _read_text(META_CONFIG_PATH)
	scalars = _parse_yaml_scalars(text)
	cfg = dict(DEFAULT_META_CONFIG)
	for k in cfg:
		if k in scalars:
			cfg[k] = scalars[k]
	cfg["roster"] = _parse_roster(text)
	return cfg


def load_opp_matching_config():
	scalars = _parse_yaml_scalars(_read_text(OPP_MATCHING_CONFIG_PATH))
	cfg = dict(DEFAULT_OPP_MATCHING)
	for k in cfg:
		if k in scalars:
			cfg[k] = scalars[k]
	return cfg


def load_run_shape_ladders():
	"""Read PhaseManager runBattles/runWinTargets from GameScene.unity (hex-packed int32 arrays)."""
	battles, targets = [4, 7, 10], [2, 4, 6]
	text = _read_text(GAME_SCENE_PATH)
	for field, dest in (("runBattles", battles), ("runWinTargets", targets)):
		m = re.search(r"^  " + field + r":[ \t]*([0-9a-fA-F]+)$", text, re.M)
		if m:
			h = m.group(1)
			vals = [int.from_bytes(bytes.fromhex(h[i:i + 8]), "little") for i in range(0, len(h), 8)]
			if vals:
				dest[:] = vals
	return tuple(battles), tuple(targets)


def _parse_tags(raw):
	s = raw.strip()
	if not s:
		return []
	if s.startswith("[") and s.endswith("]"):
		inner = s[1:-1].strip()
		return [int(x.strip()) for x in inner.split(",") if x.strip()]
	bs = bytes.fromhex(s)
	return [int.from_bytes(bs[i:i + 4], "little") for i in range(0, len(bs), 4)]


def _build_guid_to_prefab():
	mapping = {}
	for base, _dirs, files in os.walk(os.path.join(REPO_ROOT, "Assets")):
		for name in files:
			if not name.endswith(".prefab.meta"):
				continue
			mp = os.path.join(base, name)
			m = re.search(r"^guid:[ \t]*([0-9a-f]+)", _read_text(mp), re.M)
			if m:
				mapping[m.group(1)] = mp[:-5]
	return mapping


def _load_shop_pool_guids():
	lines = _read_text(SHOP_POOL_REF_PATH).splitlines()
	guids = []
	in_deck = False
	for ln in lines:
		if ln.startswith("  deck:"):
			in_deck = True
			continue
		if in_deck:
			m = re.match(r"^  - \{fileID: \d+, guid: ([0-9a-f]+), type: 3\}", ln)
			if m:
				guids.append(m.group(1))
			else:
				break
	return guids


def load_pool_cards():
	"""Build the MetaCardRef-equivalent card list from ShopPoolRef and its card prefabs."""
	guid_to_path = _build_guid_to_prefab()
	guids = _load_shop_pool_guids()
	cards = []
	for g in guids:
		p = guid_to_path.get(g)
		if p is None:
			raise RuntimeError("ShopPoolRef guid %s did not resolve to a prefab" % g)
		txt = _read_text(p)
		card_doc = None
		has_meter = False
		for d in txt.split("--- !u!")[1:]:
			if re.search(r"m_Script:[ \t]*\{fileID:[ \t]*11500000,[ \t]*guid:[ \t]*" + CARD_SCRIPT_GUID, d):
				card_doc = d
			for mg in METER_GUIDS:
				if re.search(r"m_Script:[ \t]*\{fileID:[ \t]*11500000,[ \t]*guid:[ \t]*" + mg, d):
					has_meter = True
		if card_doc is None:
			raise RuntimeError("No CardScript document in %s" % p)

		def field(name, default=""):
			m = re.search(r"^  " + re.escape(name) + r":[ \t]*(.*)$", card_doc, re.M)
			return m.group(1).strip() if m else default

		rarity = int(field("rarity", "0"))
		is_start = int(field("isStartCard", "0")) == 1
		is_passive = int(field("isPassive", "0")) == 1
		ukind = int(field("utilityKind", "0"))
		rtag = int(field("reservedTag", "0"))
		mtags = re.search(r"^  myTags:[ \t]*(.*)$", card_doc, re.M)
		tags = _parse_tags(mtags.group(1)) if mtags else []
		wrar = []
		lines = card_doc.splitlines()
		for idx, ln in enumerate(lines):
			if ln.startswith("  utilityRarityWeightMults:"):
				if ln.split(":", 1)[1].strip() == "[]":
					break
				cur_r = None
				for sub in lines[idx + 1:]:
					if sub.startswith("  - rarity:"):
						cur_r = int(sub.split(":")[1].strip())
					elif sub.startswith("    mult:") and cur_r is not None:
						if float(sub.split(":")[1].strip()) > 0 and cur_r not in wrar:
							wrar.append(cur_r)
						cur_r = None
					else:
						break
				break

		is_util = is_passive and ukind != 0
		ukind_eff = ukind if is_util else 0
		td = is_util and ukind_eff in (UKIND_RARITY_SLOT_U, UKIND_RARITY_SLOT_R,
			UKIND_RARITY_WEIGHT, UKIND_RESERVED_TAG)
		if not td:
			reqs = ()
		elif ukind_eff == UKIND_RARITY_SLOT_U:
			reqs = (("r", 1),)
		elif ukind_eff == UKIND_RARITY_SLOT_R:
			reqs = (("r", 2),)
		elif ukind_eff == UKIND_RARITY_WEIGHT:
			seen = []
			for r in wrar:
				if r not in seen:
					seen.append(r)
			reqs = tuple(("r", r) for r in seen)
		else:
			reqs = (("t", rtag if is_util else TAG_NONE),)

		tset = set(tags)
		kmask = 0
		if TAG_REVIVE in tset or TAG_AWAKEN in tset:
			kmask |= 1 << 0
		if TAG_BELIEVER in tset or TAG_EXILE in tset:
			kmask |= 1 << 1
		if TAG_CURSE in tset:
			kmask |= 1 << 2
		if TAG_BURY in tset:
			kmask |= 1 << 3
		is_combat = not is_util
		if is_combat and TAG_DEATHRATTLE in tset:
			kmask |= 1 << 4
		if is_combat and TAG_ENHANCE in tset:
			kmask |= 1 << 5
		if is_combat and TAG_ENHANCEREACTION in tset:
			kmask |= 1 << 6
		if is_combat and TAG_MULTIATTACK in tset:
			kmask |= 1 << 7
		if is_combat and TAG_PASSIVE in tset:
			kmask |= 1 << 8
		if is_util:
			kmask |= 1 << 9

		cards.append({
			"typeID": field("cardTypeID"),
			"name": os.path.basename(p)[:-7],
			"rarity": rarity,  # 0=Common, 1=Uncommon, 2=Rare
			"tags": tuple(tags),
			"isUtil": is_util, "isCombat": is_combat, "ukind": ukind_eff,
			"stable": (not is_util) and (not is_start) and (not has_meter),
			"td": td, "reqs": reqs, "kmask": kmask,
		})
	return cards


class PoolModel:
	"""Pre-indexed non-Common pool for fast Monte Carlo (owned sets store non-Common indices)."""

	def __init__(self, cards, cfg):
		self.cfg = cfg
		self.cards = cards
		self.non_common = [c for c in cards if c["rarity"] != 0]
		self.n_nc = len(self.non_common)
		self.n_common = len(cards) - self.n_nc
		self.rar = [c["rarity"] for c in self.non_common]
		self.kmask = [c["kmask"] for c in self.non_common]
		self.td = [c["td"] for c in self.non_common]
		self.reqs = [c["reqs"] for c in self.non_common]
		self.rare_indices = tuple(i for i in range(self.n_nc) if self.rar[i] == 2)
		self.u_indices = tuple(i for i in range(self.n_nc) if self.rar[i] == 1)
		self.n_rare = len(self.rare_indices)
		self.n_u = len(self.u_indices)
		self.all_indices = tuple(range(self.n_nc))
		self.td_indices = tuple(i for i in range(self.n_nc) if self.td[i])
		self.non_td_indices = tuple(i for i in range(self.n_nc) if not self.td[i])

		# Stable non-utility target lookup per requirement; Common targets always count as unlocked.
		stable = [c for c in cards if c["stable"] and not c["isUtil"]]
		self.req_common_count = {}
		self.req_nc_list = {}
		reqs_seen = set(r for c in self.non_common if c["td"] for r in c["reqs"])
		for req in reqs_seen:
			if req[0] == "r":
				match = lambda c, rv=req[1]: c["rarity"] == rv
			else:
				match = lambda c, tv=req[1]: req[1] != TAG_NONE and tv in c["tags"]
			self.req_common_count[req] = sum(1 for c in stable if c["rarity"] == 0 and match(c))
			nc_map = {c["typeID"]: i for i, c in enumerate(self.non_common)}
			self.req_nc_list[req] = tuple(
				nc_map[c["typeID"]] for c in stable if c["rarity"] != 0 and match(c) and c["typeID"] in nc_map
			)

		self.kind_cards = tuple(
			tuple(i for i in range(self.n_nc) if self.kmask[i] & (1 << k)) for k in range(10)
		)


def count_targets(pm, req, owned, extra=None):
	n = pm.req_common_count.get(req, 0)
	nc_list = pm.req_nc_list.get(req, ())
	if extra is None:
		for j in nc_list:
			if j in owned:
				n += 1
	else:
		for j in nc_list:
			if j in owned or j in extra:
				n += 1
	return n


def meets_targets(pm, idx, owned, extra=None):
	if not pm.td[idx]:
		return True
	mn = max(0, int(pm.cfg["utilityStableTargetMin"]))
	if mn <= 0:
		return True
	rq = pm.reqs[idx]
	if not rq:
		return False
	for r in rq:
		if count_targets(pm, r, owned, extra) < mn:
			return False
	return True


def is_cand(pm, idx, owned):
	"""UtilityAvailability.IsPackRewardCandidate for a non-Common index."""
	if idx in owned:
		return False
	if not pm.td[idx]:
		return True
	return meets_targets(pm, idx, owned)


def can_reach(pm, idx, owned, unowned_indices, size):
	"""Port of UtilityAvailability.CanReachWithPack for a non-Common index."""
	if not pm.td[idx]:
		return True
	mn = max(0, int(pm.cfg["utilityStableTargetMin"]))
	if mn <= 0 or meets_targets(pm, idx, owned):
		return True
	if size <= 1:
		return False
	rq = pm.reqs[idx]
	if not rq:
		return False
	max_new = size - 1
	unowned_set = unowned_indices if isinstance(unowned_indices, (set, frozenset)) else set(unowned_indices)
	for r in rq:
		cur = count_targets(pm, r, owned)
		if cur >= mn:
			continue
		needed = mn - cur
		if needed > max_new:
			return False
		fresh = sum(1 for j in pm.req_nc_list.get(r, ()) if j in unowned_set and j not in owned)
		if fresh < needed:
			return False
	return True


def cum_need(n, cfg):
	if cfg["slope"] == 0.5 and n >= 0:
		m = n // 2
		s = m * (m + 1)
		return s + (m + 1 if n % 2 == 1 else 0)
	return sum(1 + int(math.floor(cfg["slope"] * (i - 1))) for i in range(1, n + 1))


def picks_crossed(career_xp, granted, cfg):
	n = granted
	crossed = 0
	while career_xp + 1e-9 >= cum_need(n + 1, cfg):
		n += 1
		crossed += 1
	return crossed


def run_xp(wins, losses, target, xp_tier, cfg):
	mult = 1.0 + cfg["xpPerTierBonus"] * xp_tier
	xp = wins * cfg["winXp"] * mult + losses * cfg["lossXp"]
	grade = cfg["gradeOverflow"] if wins >= target + 2 else (cfg["gradeOnTarget"] if wins >= target else cfg["gradeBelow"])
	return xp * grade


def run_shape_tier(fixed):
	return (1 if RUNSHAPE_G4_ID in fixed else 0) + (1 if "fixed_g8_run_shape" in fixed else 0)


def _ftue_blend_weight(run_number, opp_cfg):
	ftue_runs = max(0, int(opp_cfg["ftueRuns"]))
	if ftue_runs <= 0 or run_number <= 0:
		return 1.0
	if run_number <= ftue_runs:
		return 0.0
	ramp = max(1, int(opp_cfg["ftueRampRuns"]))
	return max(0.0, min(1.0, (run_number - ftue_runs) / float(ramp)))


def _opponent_offset(run_number, battle_index, battle_count, opp_cfg):
	start = opp_cfg["curveStartOffset"]
	end = opp_cfg["curveEndOffset"]
	if battle_count <= 1:
		base = start
	else:
		t = max(0.0, min(1.0, battle_index / float(battle_count - 1)))
		base = start + round((end - start) * t)
	w = _ftue_blend_weight(run_number, opp_cfg)
	if w >= 1.0:
		return base
	return round((1.0 - w) * opp_cfg["ftueStartOffset"] + w * base)


def gold_live(pm, owned):
	for i in pm.rare_indices:
		if is_cand(pm, i, owned):
			return True
	return False


def available_kinds(pm, owned):
	mask = 0
	for i in pm.all_indices:
		if i in owned:
			continue
		if pm.td[i] and not meets_targets(pm, i, owned):
			continue
		mask |= pm.kmask[i]
	return [k for k in range(10) if mask & (1 << k)]


class Simulator:
	def __init__(self, pool_cards=None, meta_cfg=None, opp_cfg=None, run_ladders=None):
		self.cfg = dict(meta_cfg) if meta_cfg is not None else load_meta_config()
		self.opp_cfg = dict(opp_cfg) if opp_cfg is not None else load_opp_matching_config()
		self.battles_ladder, self.targets_ladder = run_ladders if run_ladders is not None else load_run_shape_ladders()
		self.cards = pool_cards if pool_cards is not None else load_pool_cards()
		self.pm = PoolModel(self.cards, self.cfg)

	def roll_row(self, owned, meta_tiers, fixed_active, rng, gold_chance=None, dir_chance=None):
		cfg = self.cfg
		pm = self.pm
		row = []
		used_kinds = set()
		gold_used = False
		width = cfg["rowWidthWide"] if ROW_WIDTH_ID in fixed_active else cfg["rowWidth"]
		meta_open = META_POOL_ID in fixed_active
		gold_unlocked = GOLD_ID in fixed_active
		dir_unlocked = DIRECTED_ID in fixed_active
		gc = cfg["goldChance"] if gold_chance is None else gold_chance
		dp = None
		if dir_chance is not None:
			dp = dir_chance
		roster = cfg["roster"]
		max_meta = cfg["metaCardsPerPack"]
		meta_chance = cfg["metaChancePerSlot"]
		rand = rng.random
		rchoice = rng.choice

		for _ in range(width):
			if meta_open and rand() < meta_chance:
				uncapped = [rid for rid, cap in roster if meta_tiers.get(rid, 0) < cap]
				n_take = min(max(0, max_meta), len(uncapped))
				mids = rng.sample(uncapped, n_take) if n_take > 0 else []
				if mids:
					row.append((OFFER_META, -1, tuple(mids)))
					continue
			r = rand()
			gl = (not gold_used) and gold_unlocked and gold_live(pm, owned)
			gold = gc if gl else 0.0
			if gl and r < gold:
				row.append((OFFER_GOLD, -1, ()))
				gold_used = True
				continue
			u = (r - gold) / (1.0 - gold) if gold > 0 else r
			dprob = min(cfg["directedCap"], cfg["directedChance"] + cfg["directedPerTier"] * meta_tiers.get("dir", 0)) if dp is None else dp
			dprob = max(0.0, min(1.0, dprob))
			if dir_unlocked and u < dprob:
				avail_k = available_kinds(pm, owned)
				kinds = [k for k in avail_k if k not in used_kinds]
				if kinds:
					dk = kinds[int(rand() * len(kinds))]
					used_kinds.add(dk)
					row.append((OFFER_DIR, dk, ()))
					continue
			row.append((OFFER_MIXED, -1, ()))
		return row

	def materialize(self, offer, owned, pick_index, rng, rare_fill_weight=None,
		dir_fill_kind_only=False, claimed_this_run_end=None, directed_rare_weight=None):
		"""Port of MetaRollService.Materialize (rareFillWeight on fill, directedRareWeight on kind slot)."""
		pm = self.pm
		kind, dk, mids = offer
		if kind == OFFER_META:
			return [], mids
		cfg = self.cfg
		wf = cfg.get("rareFillWeight", 1.0) if rare_fill_weight is None else rare_fill_weight
		wd = cfg.get("directedRareWeight", 1.0) if directed_rare_weight is None else directed_rare_weight
		size = cfg["packSizeEarly"] if pick_index <= cfg["earlyPickCount"] else cfg["packSizeLate"]
		unowned = [i for i in pm.all_indices if i not in owned and (claimed_this_run_end is None or i not in claimed_this_run_end)]
		cpool = [i for i in unowned if not pm.td[i] or can_reach(pm, i, owned, unowned, size)]
		rchoice = rng.choice
		rand = rng.random
		rar = pm.rar
		kmask = pm.kmask
		bit = (1 << dk) if dk >= 0 else 0

		def weighted_pick(items, w):
			if w == 1.0:
				return rchoice(items)
			tot = 0.0
			for it in items:
				tot += w if rar[it] == 2 else 1.0
			if tot <= 0.0:
				return rchoice(items)
			r = rand() * tot
			acc = 0.0
			for it in items:
				wt = w if rar[it] == 2 else 1.0
				if wt <= 0.0:
					continue
				acc += wt
				if r <= acc:
					return it
			return items[-1]

		while True:
			avail = list(cpool)
			picked = []
			if kind == OFFER_GOLD:
				rares = [i for i in avail if rar[i] == 2]
				if rares:
					p = rchoice(rares)
					picked.append(p)
					avail.remove(p)
			elif kind == OFFER_DIR:
				kp = [i for i in avail if kmask[i] & bit]
				if kp:
					p = weighted_pick(kp, wd)
					picked.append(p)
					avail.remove(p)
			while len(picked) < size and avail:
				if dir_fill_kind_only and kind == OFFER_DIR:
					kp = [i for i in avail if kmask[i] & bit]
					pool_fill = kp if kp else avail
				else:
					pool_fill = avail
				p = weighted_pick(pool_fill, wf)
				picked.append(p)
				avail.remove(p)
			extra = set(picked)
			rejected = [p for p in picked if pm.td[p] and not meets_targets(pm, p, owned, extra)]
			if not rejected:
				return picked, ()
			rej = set(rejected)
			cpool = [i for i in cpool if i not in rej]

	def choose_offer(self, row, policy, rng, pref_lane, owned):
		if policy == "first":
			return 0
		if policy == "uniform":
			return rng.randrange(len(row))
		golds = [i for i, o in enumerate(row) if o[0] == OFFER_GOLD]
		dirs = [i for i, o in enumerate(row) if o[0] == OFFER_DIR]
		mixeds = [i for i, o in enumerate(row) if o[0] == OFFER_MIXED]
		metas = [i for i, o in enumerate(row) if o[0] == OFFER_META]
		if policy == "gold_dir_mixed":
			if golds:
				return golds[0]
			if dirs:
				return rng.choice(dirs)
			if mixeds:
				return rng.choice(mixeds)
			return rng.randrange(len(row))
		if policy == "lane_loyal":
			pref = [i for i in dirs if row[i][1] == pref_lane]
			if pref:
				return pref[0]
			return self.choose_offer(row, "gold_dir_mixed", rng, pref_lane, owned)
		if policy == "rare_hunter":
			if golds:
				return golds[0]
			if dirs:
				best_i, best_key = dirs[0], None
				for i in dirs:
					dk = row[i][1]
					tot = rr = 0
					for idx in self.pm.kind_cards[dk]:
						if is_cand(self.pm, idx, owned):
							tot += 1
							if self.pm.rar[idx] == 2:
								rr += 1
					key = (rr / tot if tot else 0.0, rng.random())
					if best_key is None or key > best_key:
						best_key, best_i = key, i
				return best_i
			if mixeds:
				return rng.choice(mixeds)
			return metas[0] if metas else 0
		if policy == "meta_focus":
			for inds in (metas, golds, dirs, mixeds):
				if inds:
					return inds[0]
			return 0
		raise ValueError("Unknown policy: %s" % policy)

	def _battle_win_prob(self, win_mode, games, bi, battles, mmr, opp_cfg, p_flat):
		if p_flat is not None:
			return p_flat, mmr
		if win_mode == "curve":
			off = _opponent_offset(games, bi, battles, opp_cfg)
			return 1.0 / (1.0 + 10.0 ** (off / 400.0)), mmr
		if win_mode == "live":
			if games <= int(opp_cfg["ftueRuns"]) and bi < len(LIVE_FTUE_WEAKEST_EFF):
				eff = LIVE_FTUE_WEAKEST_EFF[bi]
			else:
				off = _opponent_offset(games, bi, battles, opp_cfg)
				eff = max(mmr + off, LIVE_FTUE_WEAKEST_EFF[-1] - int(opp_cfg["depthStepPerBand"]) * bi)
			p_b = 1.0 / (1.0 + 10.0 ** ((eff - mmr) / 400.0))
			return p_b, eff
		raise ValueError("Unknown win_mode: %s" % win_mode)

	def simulate_career(self, policy="gold_dir_mixed", win_mode="curve", max_g=50, seed=1,
		p_flat=None, gold_chance=None, dir_chance=None, rare_fill_weight=None,
		dir_fill_kind_only=False, milestones=(1, 2, 3, 4, 5, 8, 10, 15, 20, 25, 30, 35, 40, 50),
		directed_rare_weight=None):
		"""Simulate one career on the production UI settlement path."""
		rng = random.Random(seed)
		pm = self.pm
		cfg = self.cfg
		opp_cfg = self.opp_cfg
		owned = set()
		claimed_this_run_end = None
		fixed = set()
		meta_tiers = {}
		roster_caps = dict(cfg["roster"])
		career_xp = 0.0
		picks_granted = 0
		snaps = {}
		mstone = set(milestones)
		u_done = None
		r_done = None
		all_done_g = None
		r_left_at_u = None
		u_left_at_r = None
		u_r_order = None
		claim_seq = 0
		mmr = 1000
		mmr_games = 0
		pref_lane = rng.choice([0, 1, 2, 3]) if policy == "lane_loyal" else 0
		offer_opened = Counter()
		rare_drawn = 0
		cards_drawn = 0
		battles_lad = self.battles_ladder
		targets_lad = self.targets_ladder
		xp_gain_id = XP_GAIN_ID
		offer_cap = cfg["fixedUnlockOfferCap"]
		n_u_goal = pm.n_u
		n_r_goal = pm.n_rare
		n_all_goal = pm.n_nc

		for games in range(1, max_g + 1):
			tier = min(run_shape_tier(fixed), len(battles_lad) - 1)
			battles = battles_lad[tier]
			target = targets_lad[tier]
			wins = 0
			for bi in range(battles):
				p_b, opp_mmr = self._battle_win_prob(win_mode, games, bi, battles, mmr, opp_cfg, p_flat)
				won = 1 if rng.random() < p_b else 0
				wins += won
				if win_mode == "live" and p_flat is None:
					exp = 1.0 / (1.0 + 10.0 ** ((opp_mmr - mmr) / 400.0))
					k = 40 if mmr_games < 10 else 16
					delta = int(round(k * ((1 if won else 0) - exp)))
					mmr = max(100, mmr + max(-40, min(40, delta)))
					mmr_games += 1
			losses = battles - wins
			xp = run_xp(wins, losses, target, meta_tiers.get("xp", 0), cfg)
			career_xp += xp
			active_snapshot = set(fixed)
			granted = picks_crossed(career_xp, picks_granted, cfg)
			first_pick_index = picks_granted + 1
			picks_granted += granted

			fixed_offered = [fid for fid, g in FIXED_UNLOCK_CATALOG if games >= g and fid not in fixed]
			if offer_cap > 0:
				fixed_offered = fixed_offered[:offer_cap]
			session_rows = [self.roll_row(owned, meta_tiers, active_snapshot, rng, gold_chance, dir_chance)
				for _ in range(granted)]

			for fid in fixed_offered:
				fixed.add(fid)
				if fid == xp_gain_id and meta_tiers.get("xp", 0) < 1:
					meta_tiers["xp"] = meta_tiers.get("xp", 0) + 1

			for i in range(granted):
				row = session_rows[i]
				if not row:
					continue
				pick_index = first_pick_index + i
				c_idx = self.choose_offer(row, policy, rng, pref_lane, owned)
				offer = row[c_idx]
				offer_opened[offer[0]] += 1
				pk_indices, pk_mids = self.materialize(offer, owned, pick_index, rng, rare_fill_weight, dir_fill_kind_only, claimed_this_run_end, directed_rare_weight)
				claim_seq += 1
				if offer[0] == OFFER_META:
					for mid in pk_mids:
						cap_m = roster_caps.get(mid, 0)
						if cap_m > 0 and meta_tiers.get(mid, 0) < cap_m:
							meta_tiers[mid] = meta_tiers.get(mid, 0) + 1
				else:
					for pidx in pk_indices:
						owned.add(pidx)
						if claimed_this_run_end is not None:
							claimed_this_run_end.add(pidx)
						cards_drawn += 1
						if pm.rar[pidx] == 2:
							rare_drawn += 1
				if u_done is None and n_u_goal > 0:
					uc = sum(1 for j in pm.u_indices if j in owned)
					if uc >= n_u_goal:
						u_done = (games, claim_seq)
						r_left_at_u = sum(1 for j in pm.rare_indices if j not in owned)
				if r_done is None and n_r_goal > 0:
					rc = sum(1 for j in pm.rare_indices if j in owned)
					if rc >= n_r_goal:
						r_done = (games, claim_seq)
						u_left_at_r = sum(1 for j in pm.u_indices if j not in owned)
				if u_done is not None and r_done is not None and u_r_order is None:
					u_r_order = "U_first" if u_done < r_done else ("R_first" if r_done < u_done else "same")
				if all_done_g is None and len(owned) >= n_all_goal:
					all_done_g = games

			if games in mstone:
				snaps[games] = (len(owned), sum(1 for j in pm.rare_indices if j in owned), picks_granted)
			# Early exit once milestones are past and pool is complete only saves tail work when all_done_g
			# is beyond the last requested milestone; keep running to max_g so tail percentiles stay honest.

		return {
			"snaps": snaps, "u_done": u_done, "r_done": r_done, "all_done_g": all_done_g,
			"r_left_at_u": r_left_at_u, "u_left_at_r": u_left_at_r, "u_r_order": u_r_order,
			"offer_opened": offer_opened, "rare_drawn": rare_drawn, "cards_drawn": cards_drawn,
		}


def _median(vals):
	return float(statistics.median(vals)) if vals else None


def _pct(sorted_vals, q):
	if not sorted_vals:
		return None
	idx = min(len(sorted_vals) - 1, max(0, int(round(q * (len(sorted_vals) - 1)))))
	return sorted_vals[idx]


def summarize_runs(results, pm, label, show_games=(1, 2, 3, 5, 8, 10, 15, 20, 30)):
	print("\n=== %s ===" % label)
	print("Run  | picks | owned/N      | Rare/Nr      | P(>=1R) | Rare% of owned | Rare lead vs pool share")
	pm_games = sorted({g for r in results for g in r["snaps"]})
	n_nc_total = float(pm.n_nc)
	n_r_total = float(pm.n_rare)
	for g in show_games:
		if g not in pm_games:
			continue
		rows = [r["snaps"][g] for r in results if g in r["snaps"]]
		n = len(rows)
		mp = sum(r[2] for r in rows) / n
		mo = sum(r[0] for r in rows) / n
		mr = sum(r[1] for r in rows) / n
		p1 = sum(1 for r in rows if r[1] >= 1) / n
		rp = mr / mo if mo else 0.0
		lead = (mr / n_r_total) - (mo / n_nc_total)
		print(f"G{g:<3d} | {mp:5.1f} | {mo:5.1f} ({mo/n_nc_total:4.0%}) | {mr:5.2f} ({mr/n_r_total:4.1%}) | {p1:7.1%} | {rp:14.1%} | {lead*100:+6.1f}pp")


def summarize_completion(results, pm, verbose=False, label=None):
	n = len(results)
	u_vals = sorted(r["u_done"][0] for r in results if r["u_done"] is not None)
	r_vals = sorted(r["r_done"][0] for r in results if r["r_done"] is not None)
	all_vals = sorted(r["all_done_g"] for r in results if r["all_done_g"] is not None)
	u_med, r_med, all_med = _median(u_vals), _median(r_vals), _median(all_vals)
	r_after_u = sum(1 for r in results if r["r_left_at_u"] is not None and r["r_left_at_u"] > 0) / n
	r_before_u_strict = sum(1 for r in results if r["u_r_order"] == "R_first") / n
	r_left_vals = [r["r_left_at_u"] for r in results if r["r_left_at_u"] is not None]
	mean_r_left = sum(r_left_vals) / len(r_left_vals) if r_left_vals else float("nan")
	u_left_vals = [r["u_left_at_r"] for r in results if r["u_left_at_r"] is not None]
	mean_u_left = sum(u_left_vals) / len(u_left_vals) if u_left_vals else float("nan")
	by20_r = sum(1 for g in r_vals if g <= 20) / n
	if verbose:
		if label is not None:
			print("\n=== %s ===" % label)
		print(
			f"N={n} | U{pm.n_u} med={u_med} (p10={_pct(u_vals, 0.1)}, p90={_pct(u_vals, 0.9)}, done={len(u_vals)}/{n})"
			f" | R{pm.n_rare} med={r_med} (p10={_pct(r_vals, 0.1)}, p90={_pct(r_vals, 0.9)}, done={len(r_vals)}/{n}, <=G20 {by20_r:.1%})"
			f" | All-{pm.n_nc} med={all_med} (p10={_pct(all_vals, 0.1)}, p90={_pct(all_vals, 0.9)}, done={len(all_vals)}/{n})"
		)
		print(
			f"  At U completion: P(still missing Rare)={r_after_u:.1%}, mean Rare left={mean_r_left:.2f}"
			f" | At R completion: mean U left={mean_u_left:.2f} | P(R finished strictly before U)={r_before_u_strict:.1%}"
		)
	return {
		"u_med": u_med, "r_med": r_med, "all_med": all_med,
		"u_p10": _pct(u_vals, 0.1), "all_p10": _pct(all_vals, 0.1), "all_p90": _pct(all_vals, 0.9),
		"u_done_frac": len(u_vals) / n, "r_done_frac": len(r_vals) / n, "all_done_frac": len(all_vals) / n,
		"r_after_u_frac": r_after_u, "mean_r_left_at_u": mean_r_left, "mean_u_left_at_r": mean_u_left,
		"r_before_u_frac": r_before_u_strict,
	}


def print_compact_row(label, results, pm, baseline=None):
	s = summarize_completion(results, pm)
	g1 = [r["snaps"][1] for r in results if 1 in r["snaps"]]
	g10 = [r["snaps"][10] for r in results if 10 in r["snaps"]]
	g20 = [r["snaps"][20] for r in results if 20 in r["snaps"]]
	p1_g1 = sum(1 for r in g1 if r[1] >= 1) / len(g1) if g1 else 0.0
	r_g10 = sum(r[1] for r in g10) / len(g10) if g10 else 0.0
	r_g20 = sum(r[1] for r in g20) / len(g20) if g20 else 0.0
	o_g20 = sum(r[0] for r in g20) / len(g20) if g20 else 0.0
	flags = []
	if baseline is not None:
		if s["all_med"] is not None and baseline["all_med"] is not None and s["all_med"] > baseline["all_med"]:
			flags.append("AllSlower")
		if s["u_med"] is not None and baseline["u_med"] is not None and s["u_med"] > baseline["u_med"]:
			flags.append("USlower")
	print(
		f"{label:<38} | G1 P>=1R {p1_g1:5.1%} R {sum(r[1] for r in g1)/max(1,len(g1)):.2f}"
		f" | G10 R {r_g10:5.2f} | G20 R {r_g20:5.2f}/{o_g20:4.1f}"
		f" | U{pm.n_u} {str(s['u_med']):>4} R{pm.n_rare} {str(s['r_med']):>4} All {str(s['all_med']):>4}"
		f" | R left at U done {s['r_after_u_frac']:5.1%} (mean {s['mean_r_left_at_u']:4.2f})"
		f" | {','.join(flags) if flags else 'ok'}"
	)
	return s


def run_batch(sim, n, seed_base, max_g=60, **kw):
	return [sim.simulate_career(max_g=max_g, seed=seed_base + i * 31, **kw) for i in range(n)]


def cmd_sweep(args):
	sim = Simulator()
	baseline = run_batch(sim, args.trials, args.seed, max_g=args.max_g, policy=args.policy, win_mode=args.win_mode)
	gc_base = sim.cfg["goldChance"]
	wf_base = sim.cfg["rareFillWeight"]
	wd_base = sim.cfg.get("directedRareWeight", 1.0)
	print("Pool: %d Commons, %d U, %d R (%d non-Common)" % (sim.pm.n_common, sim.pm.n_u, sim.pm.n_rare, sim.pm.n_nc))
	print("Policy=%s, win_mode=%s, goldChance=%.3f, w_fill=%.2f, w_dir=%.2f" % (
		args.policy, args.win_mode, gc_base, wf_base, wd_base))
	summarize_runs(baseline, sim.pm, "Baseline career curve")
	s_base = summarize_completion(baseline, sim.pm, verbose=True, label="Baseline completion & U/R ordering")
	print("\n--- Single-knob sweeps (seed-matched) ---")
	seen = set()
	for gc in sorted(set([0.0, 0.03, 0.05, 0.07, gc_base] + list(args.gold_list))):
		key = (round(gc, 6), round(wf_base, 6))
		if key in seen:
			continue
		seen.add(key)
		res = baseline if key == (round(gc_base, 6), round(wf_base, 6)) else run_batch(
			sim, args.trials, args.seed, max_g=args.max_g, policy=args.policy, win_mode=args.win_mode, gold_chance=gc)
		print_compact_row(f"goldChance={gc:.3f}, w_fill={wf_base:.2f}", res, sim.pm, s_base)
	for wf in sorted(set([0.1, 0.2, 0.25, 0.35, 0.5, 0.7] + list(args.wfill_list))):
		key = (round(gc_base, 6), round(wf, 6))
		if key in seen:
			continue
		seen.add(key)
		res = run_batch(sim, args.trials, args.seed, max_g=args.max_g, policy=args.policy,
			win_mode=args.win_mode, rare_fill_weight=wf)
		print_compact_row(f"goldChance={gc_base:.3f}, w_fill={wf:.2f}", res, sim.pm, s_base)


def _hyper_p0(N, R, s):
	if N <= 0 or s > N or s - R > N - R:
		return 0.0
	return math.comb(N - R, s) / math.comb(N, s) if N - R >= s else 0.0


def cmd_packs(args):
	sim = Simulator()
	pm = sim.pm
	print("Initial non-Common pool: N=%d (U=%d, R=%d)" % (pm.n_nc, pm.n_u, pm.n_rare))
	rng = random.Random(args.seed)
	mc = args.trials
	rows = [("Mixed", (OFFER_MIXED, -1, ())), ("Gold", (OFFER_GOLD, -1, ()))]
	rows += [("Dir %s" % KIND_NAMES[k], (OFFER_DIR, k, ())) for k in range(10)]
	wf = sim.cfg["rareFillWeight"] if args.w_fill is None else args.w_fill
	wd = sim.cfg.get("directedRareWeight", 1.0) if args.w_dir is None else args.w_dir
	print("Weights: w_fill=%.2f (fill slots), w_dir=%.2f (directed kind slot only); Gold Rare slot uniform" % (wf, wd))
	print("\nPack             | size | P(0R)   P(1R)   P(2R)   P(3R)  | P(>=1R)  | E[#R]")
	for label, offer in rows:
		for size in (2, 3):
			pick_idx = 1 if size == 2 else sim.cfg["earlyPickCount"] + 1
			hist = Counter()
			for _ in range(mc):
				pk, _m = sim.materialize(offer, set(), pick_idx, rng, wf, False, None, wd)
				hist[sum(1 for i in pk if pm.rar[i] == 2)] += 1
			p0, p1, p2, p3 = (hist[k] / mc for k in range(4))
			ge1 = 1.0 - p0
			er = sum(k * hist[k] for k in hist) / mc
			print(f"{label:<17}| {size:4d} | {p0:6.2%} {p1:6.2%} {p2:6.2%} {p3:6.2%} | {ge1:8.2%} | {er:.3f}")


def _meets_constraints(s, base, tol_all, tol_u, tol_r):
	if tol_all is not None and (s["all_med"] is None or s["all_med"] > base["all_med"] + tol_all):
		return False
	if tol_u is not None and (s["u_med"] is None or s["u_med"] > base["u_med"] + tol_u):
		return False
	if tol_r is not None and (s["r_med"] is None or s["r_med"] > base["r_med"] + tol_r):
		return False
	return True


def _pareto_minimal(points):
	"""Coordinate-wise minimal (gold_chance, w_fill) pairs: no other feasible point <= on both axes."""
	out = []
	for p in points:
		dominated = False
		for q in points:
			if q is p:
				continue
			if q["gold_chance"] <= p["gold_chance"] and q["w_fill"] <= p["w_fill"] and (
				q["gold_chance"] < p["gold_chance"] or q["w_fill"] < p["w_fill"]):
				dominated = True
				break
		if not dominated:
			out.append(p)
	out.sort(key=lambda p: (p["gold_chance"], p["w_fill"]))
	return out


def cmd_grid(args):
	sim = Simulator()
	base = run_batch(sim, args.trials, args.seed, max_g=args.max_g, policy=args.policy, win_mode=args.win_mode)
	s_base = summarize_completion(base, sim.pm)
	print("Baseline (q=%.3f, w_fill=%.2f): U%d med=%s, R%d med=%s, All med=%s" % (
		sim.cfg["goldChance"], sim.cfg["rareFillWeight"], sim.pm.n_u, s_base["u_med"], sim.pm.n_rare, s_base["r_med"], s_base["all_med"]))
	tol_all = args.tol_all if args.tol_all is not None else 0.0
	tol_u = args.tol_u
	tol_r = args.tol_r

	points = []
	print("\nGrid sweep (gold_chance x w_fill); tolerance All+%s, U+%s, R+%s:" % (tol_all, tol_u, tol_r))
	print("label                                  | U_med R_med All_med | P(R left at U done) mean R left | All p10-p90 | feasible")
	for gc in args.gold_grid:
		for wf in args.wfill_grid:
			res = run_batch(sim, args.trials, args.seed, max_g=args.max_g, policy=args.policy,
				win_mode=args.win_mode, gold_chance=gc, rare_fill_weight=wf)
			s = summarize_completion(res, sim.pm)
			ok = _meets_constraints(s, s_base, tol_all, tol_u, tol_r)
			points.append({"gold_chance": gc, "w_fill": wf, "ok": ok, "s": s})
			print(
				f"q={gc:<5.3f} w={wf:<5.2f}                  | {str(s['u_med']):>5} {str(s['r_med']):>5} {str(s['all_med']):>7} | "
				f"{s['r_after_u_frac']:19.1%} {s['mean_r_left_at_u']:9.2f} | {str(s['all_p10']):>4}-{str(s['all_p90']):<4} | {ok}"
			)
	feas = [p for p in points if p["ok"]]
	front = _pareto_minimal(feas)
	print("\nCoordinate-wise minimal feasible (gold_chance, w_fill):")
	for p in front:
		s = p["s"]
		print(f"  gold_chance={p['gold_chance']:.4f}, w_fill={p['w_fill']:.3f} -> U {s['u_med']}, R {s['r_med']}, All {s['all_med']}, "
			f"P(R left at U)={s['r_after_u_frac']:.1%}, mean R left={s['mean_r_left_at_u']:.2f}")


def cmd_min(args):
	"""Refine the Pareto frontier of minimal (gold_chance, w_fill) on a fine grid, then verify at high N."""
	sim = Simulator()
	base = run_batch(sim, args.trials, args.seed, max_g=args.max_g, policy=args.policy, win_mode=args.win_mode)
	s_base = summarize_completion(base, sim.pm)
	print("Baseline: U%d med=%s, R%d med=%s, All med=%s" % (
		sim.pm.n_u, s_base["u_med"], sim.pm.n_rare, s_base["r_med"], s_base["all_med"]))

	gold_grid = args.gold_grid
	wf_grid = args.wfill_grid
	points = []
	for gc in gold_grid:
		for wf in wf_grid:
			res = run_batch(sim, args.trials, args.seed, max_g=args.max_g, policy=args.policy,
				win_mode=args.win_mode, gold_chance=gc, rare_fill_weight=wf)
			s = summarize_completion(res, sim.pm)
			ok = _meets_constraints(s, s_base, args.tol, args.tol_u, args.tol_r)
			points.append({"gold_chance": gc, "w_fill": wf, "ok": ok, "s": s})
	front = _pareto_minimal([p for p in points if p["ok"]])
	print("\nCoarse frontier (high-N verification at N=%d, seed=%d):" % (args.verify_trials, args.seed + 999983))
	verified = []
	for p in front:
		res = run_batch(sim, args.verify_trials, args.seed + 999983, max_g=args.max_g, policy=args.policy,
			win_mode=args.win_mode, gold_chance=p["gold_chance"], rare_fill_weight=p["w_fill"])
		s = summarize_completion(res, sim.pm)
		ok = _meets_constraints(s, s_base, args.tol, args.tol_u, args.tol_r)
		verified.append({"gold_chance": p["gold_chance"], "w_fill": p["w_fill"], "s": s, "ok": ok})
		print(f"  q={p['gold_chance']:.2f} w={p['w_fill']:.2f} -> All med {s['all_med']} (base {s_base['all_med']}), "
			f"U med {s['u_med']} (base {s_base['u_med']}), R med {s['r_med']} (base {s_base['r_med']}), "
			f"P(R left at U)={s['r_after_u_frac']:.1%}, mean R left={s['mean_r_left_at_u']:.2f} {'[OK]' if ok else '[FAILS VERIFY]'}")
	verified_ok = [p for p in verified if p["ok"]]
	fin = _pareto_minimal(verified_ok)
	print("\nVerified Pareto-minimal (gold_chance, w_fill):")
	for p in fin:
		print(f"  gold_chance={p['gold_chance']:.2f}, w_fill={p['w_fill']:.2f}")


def self_check(sim):
	cfg = sim.cfg
	for n in range(0, 200):
		loop_v = sum(1 + int(math.floor(cfg["slope"] * (i - 1))) for i in range(1, n + 1))
		assert cum_need(n, cfg) == loop_v, "cum_need mismatch at %d" % n
	# Analytic G1 mean picks at flat 95% win rate on run shape (4 battles, target 2): thresholds 1, 2, 4.
	m1 = 0.0
	for w in range(5):
		p = math.comb(4, w) * (0.95 ** w) * (0.05 ** (4 - w))
		xp = run_xp(w, 4 - w, 2, 0, cfg)
		n = sum(1 for k in range(1, 20) if xp + 1e-9 >= cum_need(k, cfg))
		m1 += p * n
	res = run_batch(sim, 3000, 987654, max_g=1, p_flat=0.95)
	sim_picks = sum(r["snaps"][1][2] for r in res) / len(res)
	assert abs(sim_picks - m1) < 0.03, "G1 mean picks %.3f vs analytic %.3f" % (sim_picks, m1)
	return m1, sim_picks


def main(argv=None):
	ap = argparse.ArgumentParser(description="OneDeck live-pool outer-loop pack & career simulator")
	sub = ap.add_subparsers(dest="cmd")

	def add_common(p):
		p.add_argument("--seed", type=int, default=314159, help="Base RNG seed for seed-matched batches")
		p.add_argument("--trials", type=int, default=1200, help="Careers per config (or packs per offer for packs)")
		p.add_argument("--max-g", type=int, default=60, help="Max games per career")
		p.add_argument("--policy", default="gold_dir_mixed",
			choices=["gold_dir_mixed", "uniform", "rare_hunter", "lane_loyal", "meta_focus", "first"],
			help="Player offer-picking policy (gold_dir_mixed = Gold > Directed > Mixed > Meta)")
		p.add_argument("--win-mode", default="curve", choices=["curve", "live"],
			help="curve = design target opponent offsets; live = measured FTUE weakest + pool floor MMR model")

	p_sw = sub.add_parser("sweep", help="Baseline + single-knob goldChance / w_fill sweeps")
	add_common(p_sw)
	p_sw.add_argument("--gold-list", type=float, nargs="*", default=[])
	p_sw.add_argument("--wfill-list", type=float, nargs="*", default=[])
	p_sw.set_defaults(func=cmd_sweep)

	p_pk = sub.add_parser("packs", help="Initial pack content Monte Carlo for all offer kinds")
	p_pk.add_argument("--seed", type=int, default=314159)
	p_pk.add_argument("--trials", type=int, default=100000)
	p_pk.add_argument("--w-fill", type=float, default=None, help="Rare weight on fill slots (default: MetaConfig.rareFillWeight)")
	p_pk.add_argument("--w-dir", type=float, default=None, help="Rare weight on directed kind slot (default: MetaConfig.directedRareWeight)")
	p_pk.set_defaults(func=cmd_packs)

	p_gr = sub.add_parser("grid", help="Joint (goldChance, w_fill) grid with graduation tolerance constraints")
	add_common(p_gr)
	p_gr.add_argument("--gold-grid", type=float, nargs="*", default=[0.0, 0.02, 0.03, 0.04, 0.05, 0.06, 0.07, 0.09, 0.13])
	p_gr.add_argument("--wfill-grid", type=float, nargs="*", default=[0.15, 0.2, 0.25, 0.3, 0.35, 0.4, 0.5, 0.65, 0.8, 1.0])
	p_gr.add_argument("--tol-all", type=float, default=0.0, help="Allowed increase in all-81 median game vs baseline")
	p_gr.add_argument("--tol-u", type=float, default=None, help="Allowed increase in all-U median game vs baseline")
	p_gr.add_argument("--tol-r", type=float, default=None, help="Allowed increase in all-R median game vs baseline")
	p_gr.set_defaults(func=cmd_grid)

	p_mn = sub.add_parser("min", help="Coarse grid + high-N verification of minimal (goldChance, w_fill)")
	add_common(p_mn)
	p_mn.add_argument("--gold-grid", type=float, nargs="*",
		default=[round(0.01 * i, 2) for i in range(14)])
	p_mn.add_argument("--wfill-grid", type=float, nargs="*",
		default=[round(0.05 * i, 2) for i in range(1, 21)])
	p_mn.add_argument("--verify-trials", type=int, default=5000)
	p_mn.add_argument("--tol", type=float, default=0.0, help="Allowed increase in all-card median game")
	p_mn.add_argument("--tol-u", type=float, default=None)
	p_mn.add_argument("--tol-r", type=float, default=None)
	p_mn.set_defaults(func=cmd_min)

	raw = list(argv) if argv is not None else sys.argv[1:]
	if not any(tok in {"sweep", "packs", "grid", "min"} for tok in raw):
		raw = ["sweep"] + raw
	args = ap.parse_args(raw)
	t0 = time.time()
	sim = Simulator()
	m1, sim_picks = self_check(sim)
	print("[self-check] cum_need exact OK; G1 mean picks at 95%% win: analytic %.4f, sim %.4f (%.2fs)" % (
		m1, sim_picks, time.time() - t0))
	args.func(args)
	return 0


if __name__ == "__main__":
	sys.exit(main())
