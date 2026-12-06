# -*- coding: utf-8 -*-
"""Land the audited comment verdicts (Effects + Managers batches) into the .cs files.

Source of truth: docs/CommentAudit.html audit JSON (d=2026-12-05/12-06, st=audited).
- d findings: delete the comment blocks (text-anchored resolution).
- r findings: rewrite per RTAB (English-only output asserted).
- k blocks and VISUAL-FIX blocks are never touched.

Resolution per finding: block at the hinted line first, then text match among
unclaimed blocks (identical-q families claim greedily top-down). A finding
whose text exists nowhere reports 'gone' (already satisfied, e.g. by the
12-06 sync fix) instead of erroring.

Primitive edits carry ORIGINAL line indices and are applied bottom-up, so
every index stays valid until its turn. Writes CRLF.
"""
import io
import json
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
sys.path.insert(0, os.path.join(ROOT, "tools", "scripts"))
import comment_audit_stats as cas  # noqa: E402

HTML = os.path.join(ROOT, "docs", "CommentAudit.html")
MARK = '<script type="application/json" id="audit">'
CJK_RE = re.compile(r"[\u3000-\u303f\u3400-\u4dbf\u4e00-\u9fff\uff00-\uffef]")

# r op table: file -> list of (anchor_substring, ops|None).
# ops: ("swap", [(old,new)...])        substring replacements on the joined text
#      ("set", [lines])                replace whole block text
#      ("reindent", oldpref, newpref)  per-line prefix swap on the source lines
#      ("split_cm535",)                CombatManager orphan-doc split
# None = consume the finding without changing anything (already satisfied).
RTAB = {
	"Assets/Scripts/Effects/AttackEffect.cs": [
		("Attack-action timepoint", ("swap", [
			(", 2026-09-05 per-segment redesign", ", per-segment redesign"),
			('战旗 "友方[攻击者]攻击时"', 'BATTLE_HORN "when a friendly [attacker] attacks"'),
		])),
	],
	"Assets/Scripts/Effects/StatusEffect/AttackGainReactionEffect.cs": [
		("Attack-gain reaction", ("swap", [
			('WEAPON_SPIRIT "每当友方获得攻击力:额外 +1"', 'WEAPON_SPIRIT "whenever a friendly card gains attack: +1 more"'),
			('POWER_CRAVER "获得攻击力时:获得 2 倍攻击力"', 'POWER_CRAVER "when gaining attack: gain twice that much"'),
		])),
		("Give attack to the card that just gained attack", ("swap", [
			(" (2026-11-26)", ""),
		])),
	],
	"Assets/Scripts/Effects/StatusEffect/AttackGiverEffect.cs": [
		("Attack granting has no status-effect", ("swap", [
			("The 强化 target pool", "The enhancement target pool"),
		])),
		("Masked self (IgnoresAttackBuffs): ApplyAttackCore logs", ("swap", [
			(" (2026-11-26)", ""),
		])),
		("masked cards are never grant targets", ("swap", [
			(" (2026-11-26)", ""),
		])),
		("Printed text is 强化N友方实体", ("swap", [
			("Printed text is 强化N友方实体:", 'Printed text is "Enhance N friendly creatures":'),
			("is not a 实体 (2026-09-02 type\nsplit)", "is not a creature"),
			(" (2026-09-04 ruling)", ""),
		])),
		("Same creature-only enhance pool", ("swap", [
			("(RIFT_REAPER 友方实体)", "(RIFT_REAPER friendly creatures)"),
		])),
		("Masked cards never receive attack growth", ("reindent", "\t\t\t//", "\t\t\t\t//")),
		("Give permanent attack to the card that most recently", ("swap", [
			('"被动：友方实体被强化时：强化1该实体"', '"passive: when a friendly creature is enhanced: enhance that creature by 1"'),
		])),
		("Apply a THIS-ROUND attack modifier", ("swap", [
			('"所有实体本回合攻击力-1"', '"all creatures lose 1 attack this round"'),
			("(2026-09-02 type split replaced the former curse-typeID exclusion)",
			 "(the type system replaced the former curse-typeID exclusion)"),
			("this is not a 强化 grant", "this is not an enhancement grant"),
		])),
	],
	"Assets/Scripts/Effects/AttackResolverSource.cs": [
		("Dynamic attack source", ("swap", [
			('"attack = Y (常态结算)"', '"attack = Y (static settlement)"'),
			("future 镜面诅咒 / 咒蚀之眠 / 战争英雄 / 王牌", "future cards (see the Notion DB)"),
			("enemy-side 常态结算", "enemy-side static settlement"),
		])),
		("Sum of all friendly cards' attack", ("swap", [("(人人为我)", "(ALL_FOR_ONE)")])),
		("Number of friendly cards", ("swap", [("(血肉聚集体)", "(FLESH_COMBINATION)")])),
		("Friendly cards below the start card", ("swap", [("(全能人 / 尸眠)", "(ALMIGHTY / Corpse Sleep)")])),
		("Friendly cards with the rift cardTypeID", ("swap", [("(全能人 友方[次元裂缝]数)", "(ALMIGHTY friendly [rift] count)")])),
		("Sum of attack on enemy cards", ("swap", [("(镜面诅咒 / 全能人)", "(Mirror Curse / ALMIGHTY)")])),
		("Highest attack among enemy cards", ("swap", [("(咒蚀之眠)", "(Curse-Etch Sleep)")])),
		("Highest attack among friendly cards", ("swap", [("(MIMIC_BLADE 攻击力=友方最高攻击力)", "(MIMIC_BLADE attack = highest friendly attack)")])),
		("This round's friendly revives", ("swap", [("(REANIMATOR 攻击力=本回合复活友方数)", "(REANIMATOR attack = friendly revives this round)")])),
	],
	"Assets/Scripts/Effects/AttackTimesGiverEffect.cs": [
		("Attack-times granting counterpart", ("swap", [
			("so 被强化 reactions must not fire", "so enhanced-gain reactions must not fire"),
		])),
		("Permanently give +N attack times to this card itself", ("swap", [
			('"攻击次数+1,复活自身"', '"+1 attack times, revive itself"'),
		])),
		("EXILE_BERSERKER", ("swap", [
			('"本回合每放逐过3友方,攻击次数+1"', '"this round, every 3 friendly cards self-exiled: +1 attack times"'),
		])),
		("Bump the faction's per-round creature attack-times aura", ("swap", [
			('"本回合友方实体攻击次数+1"', '"this round, friendly creatures gain +1 attack times"'),
		])),
		("Permanently give +N attack times to the currently revealed", ("swap", [
			("(RELIC_CURSE_HASTE 被动, bound to", "(RELIC_CURSE_HASTE passive, bound to"),
		])),
	],
	"Assets/Scripts/Effects/BuryEffect.cs": [
		("TEST-ONLY(2026-07-31): Added to test Start Card burial", ("set", [
			"TEST-ONLY: ignoreStartCardBoundary is a test affordance for Start Card burial",
			"in BuryNextXCards - not a production feature. Revisit/remove once the test concludes.",
		])),
		("4.0 passive cards live below the Start Card permanently", ("swap", [
			("Their 埋葬卡组顶N卡 targets", "Their BuryNextXCards targets"),
			("(RELIC_CHAIN_BURIAL regression 2026-08-30)", "(RELIC_CHAIN_BURIAL regression)"),
		])),
		("If this card is already below the Start Card", ("set", [
			"TEST-ONLY: bypassed when ignoreStartCardBoundary is on.",
		])),
		("TEST-ONLY(2026-07-31): ignoreStartCardBoundary lets the loop dig", ("set", [
			"TEST-ONLY: lets the loop dig past the Start Card down to index 0.",
		])),
		("TEST-ONLY(2026-07-31): ignoreStartCardBoundary lets the neutral", ("set", [
			"TEST-ONLY: lets the neutral Start Card become a valid target.",
		])),
		("causer-based per-round friendly-burial counters", ("set", [
			"4.0 E4: causer-based per-round friendly-burial counters (RELIC_TALLY).",
			"The victim-side counters above count cards buried OF a side regardless of",
			"burier; these count burials CAUSED by each side of FRIENDLY cards only -",
			"the buried card must share the burier's faction, and ALL friendly card",
			"types count (burying a friendly curse/token feeds the counter; enemy",
			"cards buried by me do not). Neutral sources are skipped.",
		])),
	],
	"Assets/Scripts/Effects/BuriedCreatureAttackEffect.cs": [
		("DEATHBED_GRANT engine", ("swap", [
			('"被动：友方实体被埋葬时：该友方实体攻击"', '"passive: when a friendly creature is buried: that creature attacks"'),
			("closing the 强化×埋葬 loop", "closing the enhance/burial loop"),
		])),
	],
	"Assets/Scripts/Effects/StatusEffect/ConsumeStatusEffect.cs": [
		("a rule-defined attack cannot be weakened", ("swap", [(" (2026-11-26)", "")])),
		("symmetric drain exclusion", ("swap", [(" (2026-11-26)", "")])),
	],
	"Assets/Scripts/Effects/CurseEffect.cs": [
		("Repeats the IntSO value as a COUNT", ("swap", [
			('"本回合每埋葬1实体，强化1敌方诅咒"', '"this round, every creature buried: enhance an enemy curse by 1"'),
		])),
		("Execute logic immediately so AnimationRequest is captured", ("swap", [
			(" (2026-11-26)", ""),
		])),
	],
	"Assets/Scripts/Effects/DeathrattleTriggerEffect.cs": [
		("Deathrattle chaining engine", ("swap", [
			('LAST_RITES "遗言：触发所有在墓地友方的遗言"',
			 'LAST_RITES "deathrattle: trigger all graveyard friendly deathrattles"'),
		])),
	],
	"Assets/Scripts/Effects/EffectScript.cs": [
		("Creature membership filter for movement-effect pools", ("swap", [
			("Phenomenon (2026-09-15, renamed from NonCreature)", "Phenomenon (renamed from NonCreature)"),
			("Token (2026-09-02 as Status, renamed 2026-09-14)", "Token (renamed from Status)"),
			("(token衍生物: 信徒 RIFT + 诅咒 JU_ON)", "(tokens: RIFT believers + JU_ON curses)"),
			("Damager (2026-10-06, plan-card-selector-targeting", "Damager (plan-card-selector-targeting"),
		])),
		("Per-card combat stats: Power stacks granted", ("swap", [
			("(locked decision 2026-07-23)", "(locked decision)"),
		])),
	],
	"Assets/Scripts/Effects/ExileEffect.cs": [
		("self-side exile count by causer side", ("swap", [
			('(RIFT_REAPER "每放逐1友方")', '(RIFT_REAPER "each friendly card exiled")'),
		])),
	],
	"Assets/Scripts/Effects/GravePuppeteerEffect.cs": [
		("GRAVE_PUPPETEER engine", ("swap", [
			('"让墓地1友方实体攻击；墓地无友方则埋葬1友方遗言卡"',
			 '"the graveyard\'s 1 friendly creature attacks; if there is none, bury 1 friendly deathrattle-tagged card"'),
			("Ruling 2026-08-30: A variant", "Ruling: A variant"),
			("burying 1 friendly 遗言-tagged card", "burying 1 friendly deathrattle-tagged card"),
		])),
		("Fallback: no friendly creature in the grave", ("swap", [
			("bury 1 friendly 遗言 card", "bury 1 friendly deathrattle-tagged card"),
		])),
	],
	"Assets/Scripts/Effects/GraveRobberEffect.cs": [
		("GRAVE_ROBBER engine", ("swap", [
			('"复活1攻击力最高敌方；攻击力变为该卡攻击力"',
			 '"revive the enemy with the highest attack; this card\'s attack becomes that attack"'),
			("Ruling 2026-08-30: SNAPSHOT", "Ruling: SNAPSHOT"),
		])),
		("The snapshot REPLACES the card's attack identity", ("swap", [
			(" (2026-11-26)", ""),
		])),
	],
	"Assets/Scripts/Effects/HPAlterEffect.cs": [
		("Total damage for one hit", ("set", [
			"Virtual so AttackEffect can substitute the card attack attribute as the damage source.",
		])),
		("Per-card combat stats: actual HP lost by the victim", ("swap", [
			(" (supersedes the raw pre-shield decision of 2026-07-23)", ""),
		])),
	],
	"Assets/Scripts/Effects/MassSacrificeEffect.cs": [
		("MASS_SACRIFICE engine", ("swap", [
			('"埋葬所有友方；每埋葬1友方，生成1信徒"', '"bury all friendly cards; each friendly card buried spawns 1 believer"'),
			("Ruling 2026-08-31: the generated believers", "Ruling: the generated believers"),
			("信徒 mass-producer", "believer mass-producer"),
		])),
	],
	"Assets/Scripts/Effects/ReviveEffect.cs": [
		("4.0 revive/awaken engine", ("swap", [
			("苏醒 semantics", "Awaken semantics"),
		])),
		("Append-only: prefabs serialize this as ints", ("swap", [
			("Phenomenon (2026-09-15, renamed from NonCreature)", "Phenomenon (renamed from NonCreature)"),
			("Token (2026-09-02 as Status, renamed 2026-09-14)", "Token (renamed from Status)"),
			("(token衍生物: 信徒 RIFT + 诅咒 JU_ON)", "(tokens: RIFT believers + JU_ON curses)"),
		])),
		("Snapshot post-move indices BEFORE raising awaken events", ("swap", [
			("(苏醒 -> effects)", "(awaken -> effects)"),
		])),
	],
	"Assets/Scripts/Effects/RiftOverrideAwareReviveEffect.cs": [
		("RELIC_RIFT_OVERRIDE engine", ("swap", [
			('"被动：友方[信徒]效果变为：复活1敌方[诅咒]；放逐自身"',
			 '"passive: friendly [believer] effects become: revive 1 enemy [curse]; exile itself"'),
		])),
	],
	"Assets/Scripts/Effects/StageEffect.cs": [
		("Grave-side exclusion", ("swap", [
			("Grave-side exclusion (2026-09-17):", "Grave-side exclusion:"),
		])),
	],
	"Assets/Scripts/Effects/StartCardShuffleEffect.cs": [
		("Round number increment", ("set", [
			"Round increment lives here so fatigue and shuffle share one recorder animation phase.",
		])),
	],
	"Assets/Scripts/Effects/StatusEffect/StatusEffectGiverEffect.cs": [
		('"Damaging" = damage capability', ("swap", [
			("not card type (2026-09-02 type split): creatures", "not card type: creatures"),
		])),
	],
	"Assets/Scripts/Effects/shop/HpMaxIncreaseEffect.cs": [
		("HP-max meter card effect", ("swap", [
			("HP-max meter card effect (2026-12-05):", "HP-max meter card effect:"),
			("same family as 长夜 / 添龛", "same family as the other meter cards (deck-size / upgrade-cap)"),
		])),
	],
	"Assets/Scripts/Managers/CombatManager.cs": [
		("Get the count of cards that actually participate", ("split_cm535",)),
		("Index of the Start Card in combinedDeckZone", ("swap", [("(王座区)", "")])),
		("The N cards in the throne zone (Start Card", ("swap", [
			("(Start Card 前 N 张)", "(directly above the Start Card)"),
		])),
		("Whether a card is currently in the throne zone", ("swap", [
			("(Start Card 前 N 张)", "(directly above the Start Card)"),
		])),
		("Move a card into the throne zone", None),
	],
	"Assets/Scripts/Managers/ShopBoardPipeline.cs": [
		("Spell wave =", ("swap", [
			("Spell wave = 现象 pool:", "Spell wave = phenomenon pool:"),
			(" (2026-09-15)", ""),
		])),
	],
}


def load_findings():
	with open(HTML, "rb") as f:
		t = f.read().decode("utf-8")
	audit = json.loads(t[t.index(MARK) + len(MARK): t.index("</script>", t.index(MARK))])
	work = {}
	for path, e in audit.items():
		if e["d"] not in ("2026-12-05", "2026-12-06") or e["st"] != "audited":
			continue
		items = []
		for g in e["f"]:
			q = g["q"].rstrip("…").strip()
			if not q:
				continue
			for ln in [g["l"]] + g.get("ls", []):
				items.append({"v": g["v"], "l": ln, "q": q, "sib": ln != g["l"]})
		if items:
			work[path] = items
	return work


def ops_to_new_texts(texts, ops):
	kind, payload = ops
	if kind == "swap":
		joined = "\n".join(texts)
		for old, new in payload:
			if old not in joined:
				raise AssertionError("swap target missing: %r" % old[:60])
			joined = joined.replace(old, new)
		return [x.rstrip() for x in joined.split("\n")]
	if kind == "set":
		return list(payload)
	raise AssertionError("unhandled op kind %r (handled at primitive level)" % kind)


def main():
	work = load_findings()
	print("files in scope:", len(work))
	errors, gone = [], []
	deferred_err = {}
	n_del = n_rw = 0
	for path in sorted(work):
		full = os.path.join(ROOT, path.replace("/", os.sep))
		with open(full, "rb") as f:
			src = f.read().decode("utf-8-sig")
		blocks = cas.scan_file(full)["_blocks"]
		lines = src.splitlines()  # tolerates mixed EOLs; write normalizes to CRLF
		had_nl = src.endswith("\n")

		print("  ..", path.rsplit("/", 1)[-1])
		claims = {}
		for item in work[path]:
			# 12-05 q styles: full plain text w/ /// prefix, "code…comment" trails,
			# mid-… truncation; 12-06 style: 50-char prefix. Normalize to key fragments.
			q = item["q"].strip().rstrip("…").strip()
			if " // " in q:
				q = q.split(" // ", 1)[1].strip()
			q = re.sub(r"^(///|//)\s*", "", q)
			frags = sorted({f.strip() for f in [q] + q.split("…") if len(f.strip()) >= 12},
			               key=len, reverse=True) or [q]
			sibling = item.get("sib", False)
			def matches(joined, frags=frags):
				return any(f in joined for f in frags)
			pick = None
			if not sibling:
				for bi, blk in enumerate(blocks):
					if bi in claims or blk["start"] != item["l"]:
						continue
					if matches("\n".join(blk["texts"])):
						pick = bi
						break
				if pick is None:
					for bi, blk in enumerate(blocks):
						if bi in claims or abs(blk["start"] - item["l"]) > 3:
							continue
						if matches("\n".join(blk["texts"])):
							pick = bi
							break
				hb = next((bi for bi, blk in enumerate(blocks)
					           if bi not in claims and blk["start"] == item["l"]), None)
				if hb is not None:
						kw = {w.lower() for w in frags[0].split() if len(w) >= 4}
						bw = "\n".join(blocks[hb]["texts"]).lower().split()
						if kw and sum(1 for w in kw if w in bw) >= 0.6 * len(kw):
							pick = hb
				if pick is None:
					cands = [bi for bi, blk in enumerate(blocks)
					           if bi not in claims and matches("\n".join(blk["texts"]))]
					if len(cands) == 1:
						pick = cands[0]
			else:
				for bi, blk in enumerate(blocks):
					if bi in claims:
						continue
					if blk["start"] == item["l"] or abs(blk["start"] - item["l"]) <= 2:
						pick = bi
						break
			if pick is None:
				probe = frags[0] if not sibling else "// line-drifted"
				if item["v"] == "d" and not sibling and frags[0] in src:
					deferred_err[id(item)] = "%s: unresolved L%d %r" % (path, item["l"], frags[0][:40])
				else:
					gone.append("%s L%d %r" % (path, item["l"], (frags[0][:40] if not sibling else "sib")))
				continue
			claims[pick] = item
			deferred_err.pop(id(item), None)
		def frags_of(it):
			q = it["q"].strip().rstrip("…").strip()
			if " // " in q:
				q = q.split(" // ", 1)[1].strip()
			q = re.sub(r"^(///|//)\s*", "", q)
			fs = sorted({f.strip() for f in [q] + q.split("…") if len(f.strip()) >= 12}, key=len, reverse=True) or [q]
			return fs
		done_items = set()
		# same-key family pairing: unresolved items whose key text occurs exactly as
		# many times among unclaimed blocks are paired in document order (parallel-edit
		# drift keeps relative order of identical comments).
		_unres = list(work[path])
		_bykey = {}
		for it in _unres:
			_k = it.setdefault("_fk", frags_of(it))
			_bykey.setdefault(_k[0], []).append(it)
		for _k, _items in _bykey.items():
			if len(_items) < 2:
				continue
			_cands = [bi for bi, blk in enumerate(blocks)
				 if bi not in claims and _k in "\n".join(blk["texts"])]
			if len(_cands) != len(_items):
				continue
			for it, bi in zip(sorted(_items, key=lambda x: x["l"]), sorted(_cands)):
				claims[bi] = it
				deferred_err.pop(id(it), None)
			pass

		rtab = RTAB.get(path, [])
		rmap, extras = {}, []
		claimed = set(claims.keys())
		for bi, item in claims.items():
			if item["v"] != "r":
				continue
			joined = "\n".join(blocks[bi]["texts"])
			match = next(((a, o) for a, o in rtab if a in joined), None)
			if match is None:
				continue  # already rewritten on a previous run (no anchor text left)
			rmap[bi] = match
		for anchor, ops in rtab:
			if ops is None:
				continue
			bi = next((i for i, blk in enumerate(blocks)
					   if anchor in "\n".join(blk["texts"])), None)
			if bi is None:
				continue  # already rewritten on a previous run
			if bi in claimed:
				continue
			extras.append((bi, (anchor, ops)))

		# primitive edits: {"anchor": original_line_hint, "apply": fn(lines)}
		prims = []
		for bi, item in claims.items():
			blk = blocks[bi]
			s0, e0 = blk["start"] - 1, blk["end"] - 1
			if item["v"] == "d":
				if blk["kind"] == "trail":
					ln = lines[s0]
					cut = next((m.start() for m in re.finditer(r"//", ln)
								if blk["texts"] and ln[m.start():].strip("/").strip().startswith(blk["texts"][0][:15])), None)
					if cut is None:
						errors.append("%s L%d: trail cut failed" % (path, blk["start"]))
						continue
					prims.append({"anchor": s0, "apply": (lambda L, s, c: L.__setitem__(s, L[s][:c].rstrip())), "args": (s0, cut)})
				else:
					prims.append({"anchor": e0, "apply": (lambda L, s, e: [L.__setitem__(i, None) for i in range(s, e + 1)]), "args": (s0, e0)})
			else:
				if bi not in rmap:
					continue  # error already recorded (no matching op anchor)
				anchor, ops = rmap[bi]
				if ops is None:
					continue
				if ops[0] not in ("swap", "set"):
					new_texts_probe = None
				else:
					try:
						new_texts_probe = ops_to_new_texts(blocks[bi]["texts"], ops)
					except AssertionError:
						continue  # ops already applied on a previous run
				if ops[0] == "reindent":
					oldp, newp = ops[1], ops[2]
					def appl(L, s=s0, e=e0, o=oldp, n=newp):
						for i in range(s, e + 1):
							if L[i].startswith(o):
								L[i] = n + L[i][len(o):]
					prims.append({"anchor": e0, "apply": appl, "args": ()})
				elif ops[0] == "split_cm535":
					ins_at = next((li for li, ln in enumerate(lines)
								   if re.match(r"^\s+(public|private|protected).*\bGetEffectiveDeckSize\(", ln)), None)
					if ins_at is None:
						errors.append("%s: GetEffectiveDeckSize signature not found" % path)
						continue
					indent = lines[s0][: len(lines[s0]) - len(lines[s0].lstrip())]
					doc_lines = [indent + "/// " + t for t in
								 ["<summary>",
								  "Find Start Card instance in combinedDeckZone (or revealZone) by isStartCard flag.",
								  "</summary>"]]
					count_doc = [indent + "/// <summary>Get the count of cards that actually participate in effect calculation in the deck (excluding Start Card).</summary>"]
					prims.append({"anchor": ins_at, "apply": (lambda L, at=ins_at, il=count_doc: L.__setitem__(slice(at, at), il)), "args": ()})
					prims.append({"anchor": e0, "apply": (lambda L, s=s0, e=e0, nl=doc_lines: L.__setitem__(slice(s, e + 1), nl)), "args": ()})
				else:
					new_texts = new_texts_probe
					if new_texts is None:
						continue  # non-text op fell through
					bad = [x for x in new_texts if CJK_RE.search(x)]
					if bad:
						errors.append("%s L%d: CJK left: %r" % (path, blk["start"], bad[0][:60]))
						continue
					first = lines[s0]
					indent = first[: len(first) - len(first.lstrip())]
					marker = "///" if first.lstrip().startswith("///") else "//"
					if blk["kind"] == "trail":
						ln = lines[s0]
						ci = ln.index("//")
						code = ln[:ci].rstrip()
						prims.append({"anchor": s0, "apply": (lambda L, s, v: L.__setitem__(s, v)), "args": (s0, code + " " + marker + " " + " ".join(new_texts))})
					else:
						new_lines = [indent + marker + " " + t if t else indent + marker for t in new_texts]
						prims.append({"anchor": e0, "apply": (lambda L, s, e, nl: L.__setitem__(slice(s, e + 1), nl)), "args": (s0, e0, new_lines)})
		for bi, (anchor, ops) in extras:
			if ops is None or ops[0] not in ("swap", "set"):
				continue  # reindent/split ops only apply via the findings path
			blk = blocks[bi]
			s0, e0 = blk["start"] - 1, blk["end"] - 1
			try:
				new_texts = ops_to_new_texts(blk["texts"], ops)
			except AssertionError:
				continue  # ops already applied on a previous run
			bad = [x for x in new_texts if CJK_RE.search(x)]
			if bad:
				errors.append("%s L%d: CJK left (extra): %r" % (path, blk["start"], bad[0][:60]))
				continue
			first = lines[s0]
			indent = first[: len(first) - len(first.lstrip())]
			marker = "///" if first.lstrip().startswith("///") else "//"
			errors.extend(deferred_err.values())
			new_lines = [indent + marker + " " + t if t else indent + marker for t in new_texts]
			prims.append({"anchor": e0, "apply": (lambda L, s, e, nl: L.__setitem__(slice(s, e + 1), nl)), "args": (s0, e0, new_lines)})

		if errors:
			break
		if not prims:
			continue

		prims.sort(key=lambda p: -p["anchor"])
		for p in prims:
			p["apply"](lines, *p["args"])

		out = [ln for ln in lines if ln is not None]
		text = "\r\n".join(out)
		if not text.endswith("\r\n"):
			text += "\r\n"
		with open(full, "wb") as f:
			f.write(text.encode("utf-8"))
		nd = sum(1 for p in prims if "setitem" in repr(p["apply"]) and p["anchor"] != 0)
		n_del += nd
		n_rw += len(prims) - nd
		print("  %-58s edits=%d" % (path.rsplit("/", 1)[-1], len(prims)))

	if gone:
		print("\nGONE (already satisfied): %d" % len(gone))
		for g in gone:
			print("  " + g)
	if errors:
		print("\nERRORS (%d):" % len(errors))
		for e in errors:
			print("  " + e)
		sys.exit(1)
	print("\nDONE across %d files" % len(work))


if __name__ == "__main__":
	main()
