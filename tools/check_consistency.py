# -*- coding: utf-8 -*-
# Status: active
# Evidence: AGENTS.md; docs/ConsistencyTool.md

"""Three-way card consistency checker: engine prefabs / Notion 4.0 DB / server card_catalog.

Data flow (inputs are produced by the paired scripts, all kept under tools/outputs/):
	unity_cards_40_current.json   <- python extract_unity_cards_40.py   (engine side)
	notion_40db_rows.json         <- node notion_query_40db.js          (Notion side)
	catalog_current.tsv (+versions) <- python dump_catalog.py [--prod]  (admin side)

Checks: ID coverage per side, name/rarity/tags/ATK/desc/extraAttackTimes drift,
catalog cost vs rarity price baseline, catalog staleness vs prefab git history,
game_version health. Writes an HTML report and exits non-zero on error-level drift.

Usage:
	python tools/check_consistency.py [--refresh [--prod]] [--report PATH]

--refresh re-runs the three extractors before checking; --prod makes the catalog
step read the live ECS DB instead of the local dev DB (which nothing syncs from
prod, so it is often stale); --report PATH overrides the default output
tools/outputs/consistency_report_<date>.html.

Exit code: 0 = clean, 1 = ERROR-level drift found (report written), 2 = a
refresh step failed (inputs left as they were, no report written).
"""
import datetime
import io
import json
import os
import re
import subprocess
import sys

sys.stdout = io.TextIOWrapper(sys.stdout.buffer, encoding="utf-8", errors="replace")

OUT = os.path.join("tools", "outputs")
UNITY_JSON = os.path.join(OUT, "unity_cards_40_current.json")
NOTION_JSON = os.path.join(OUT, "notion_40db_rows.json")
CATALOG_TSV = os.path.join(OUT, "catalog_current.tsv")
CATALOG_VER_TSV = os.path.join(OUT, "catalog_versions.tsv")
TAGNAMES_DIR = os.path.join("Assets", "SORefs", "Strings", "TagNames")
PRICE_DIR = os.path.join("Assets", "SORefs", "ShopRefs", "Money")
PREFAB_ROOT = "Assets/Prefabs/Cards/4.0"
# Deck-slot meter cards price dynamically via DeckSizeIncreaseEffect — skip baseline.
DECK_SLOT_METER_PREFIX = ("UTILITY_SLOT_", "SYSTEM_INCREASE_DECK_SIZE")

RARITY_CANON = {"normal": "common", "common": "common", "uncommon": "uncommon", "rare": "rare"}
# Notion 生物 column predicate (2026-09-14 taxonomy): Creature=实体, others=现象.
NOTION_CREATURE_VALUE = {"Creature": "生物", "None": "非生物", "Token": "非生物"}


def dec(s):
	r"""Decode a Unity YAML escaped string literal (\uNNNN, \xNN, folded lines)."""
	s = re.sub(r"\n\s*", "", s or "")
	if s.startswith('"') and s.endswith('"'):
		s = s[1:-1]
	s = re.sub(r"\\u([0-9A-Fa-f]{4})", lambda m: chr(int(m.group(1), 16)), s)
	s = re.sub(r"\\x([0-9A-Fa-f]{2})", lambda m: chr(int(m.group(1), 16)), s)
	return s


def load_tagmap():
	"""EN enum name -> Chinese display name, from the TagName StringSO assets."""
	mapping = {}
	for f in sorted(os.listdir(TAGNAMES_DIR)):
		if not f.startswith("TagName_") or not f.endswith(".asset"):
			continue
		en = f[len("TagName_"):-len(".asset")]
		text = open(os.path.join(TAGNAMES_DIR, f), encoding="utf-8").read()
		m = re.search(r"value: (.*)", text)
		if m:
			mapping[en] = dec(m.group(1).strip())
	return mapping


def load_price_refs():
	"""Rarity -> base shop price, from the Common/Uncommon/RarePriceRef IntSO assets."""
	prices = {}
	for rarity in ("Common", "Uncommon", "Rare"):
		path = os.path.join(PRICE_DIR, "%sPriceRef.asset" % rarity)
		if not os.path.exists(path):
			continue
		text = open(path, encoding="utf-8").read()
		m = re.search(r"value: (-?\d+)", text)
		if m:
			prices[rarity.lower()] = int(m.group(1))
	return prices


def load_unity():
	cards = json.load(open(UNITY_JSON, encoding="utf-8"))
	by_id, dupes = {}, []
	for c in cards:
		cid = c["cardTypeID"]
		if cid in by_id:
			dupes.append((cid, c["file"], by_id[cid]["file"]))
			continue
		by_id[cid] = c
	return by_id, dupes


def load_notion():
	data = json.load(open(NOTION_JSON, encoding="utf-8"))
	by_id, no_id, backup = {}, [], []
	for r in data.get("results", []):
		cid = (r.get("CARD_TYPE_ID") or "").strip()
		if not cid:
			no_id.append(r.get("中文名") or r.get("id"))
			continue
		if cid in by_id:
			no_id.append(cid + " (duplicate row)")
			continue
		by_id[cid] = r
		if r.get("状态"):
			backup.append(cid)
	return by_id, no_id, backup


def load_catalog():
	rows, versions = {}, []
	for line in open(CATALOG_VER_TSV, encoding="utf-8"):
		parts = line.rstrip("\n").split("\t")
		if len(parts) == 2:
			versions.append((parts[0], int(parts[1])))
	for line in open(CATALOG_TSV, encoding="utf-8"):
		parts = line.rstrip("\n").split("\t")
		if len(parts) >= 7 and parts[0] == "CAT":
			rows[parts[1]] = {
				"name": parts[2], "rarity": parts[3], "cost": parts[4],
				"tags": parts[5], "updated_at": parts[6],
			}
	return rows, versions


def git_prefab_dates():
	"""Prefab path -> date (YYYY-MM-DD) of its last commit under the 4.0 root."""
	proc = subprocess.run(
		["git", "log", "--name-only", "--format=@%ad", "--date=short", "--", PREFAB_ROOT],
		capture_output=True, text=True, encoding="utf-8", errors="replace")
	dates, current = {}, None
	for line in proc.stdout.splitlines():
		line = line.strip()
		if line.startswith("@"):
			current = line[1:]
		elif line and current:
			dates.setdefault(line, current)  # newest-first log: first hit wins
	return dates


def norm_desc(s, tagmap):
	if not s:
		return ""
	s = re.sub(r"</?b>", "", s)
	s = re.sub(r"<tag:(\w+)>", lambda m: "[" + tagmap.get(m.group(1), m.group(1)) + "]", s)
	# prefab desc convention wraps the placeholder in brackets: tag为[<tag:X>]的…
	s = s.replace("[[", "[").replace("]]", "]")
	s = s.replace("×", "x")
	for a, b in (("：", ":"), ("，", ","), ("；", ";"), ("（", "("), ("）", ")")):
		s = s.replace(a, b)
	return re.sub(r"\s+", "", s)


def strip_b(s):
	"""Markup-free display value for the report's per-side cells."""
	return re.sub(r"</?b>", "", s or "")


def parse_tags_json(raw):
	try:
		return json.loads(raw) if raw else []
	except ValueError:
		return ["<unparseable: %s>" % raw]


def to_int(v):
	try:
		return int(str(v).strip())
	except (ValueError, TypeError):
		return 0


def arg_value(flag):
	"""Value of a `--flag value` pair, or None when the flag is absent."""
	if flag not in sys.argv:
		return None
	i = sys.argv.index(flag)
	return sys.argv[i + 1] if i + 1 < len(sys.argv) else None


def run_step(name, cmd):
	"""Run one input-producing step, surfacing its output.

	The children are chatty (the extractor lists every card) and their failures —
	an expired Notion token above all — arrive on stderr. Capture and echo both,
	otherwise a failed refresh surfaces as a bare CalledProcessError whose actual
	reason is swallowed. Exit 2 marks "inputs stale", keeping it distinct from the
	exit 1 the drift check itself uses.
	"""
	print("refreshing %s..." % name)
	proc = subprocess.run(cmd, capture_output=True, text=True, encoding="utf-8", errors="replace")
	sys.stdout.write(proc.stdout)
	if proc.returncode != 0:
		if proc.stderr.strip():
			sys.stderr.write(proc.stderr)
		sys.stderr.write("step '%s' failed (exit %d) - inputs were NOT refreshed\n"
			% (name, proc.returncode))
		sys.exit(2)


def main():
	refresh = "--refresh" in sys.argv
	prod = "--prod" in sys.argv
	if refresh:
		run_step("engine prefabs (Assets/Prefabs/Cards/4.0)",
			[sys.executable, os.path.join(OUT, "extract_unity_cards_40.py")])
		run_step("Notion 4.0 DB", ["node", os.path.join(OUT, "notion_query_40db.js")])
		dump_cmd = [sys.executable, os.path.join(OUT, "dump_catalog.py")]
		if prod:
			dump_cmd.append("--prod")
		run_step("server catalog (%s)" % ("prod" if prod else "local dev DB"), dump_cmd)

	tagmap = load_tagmap()
	prices = load_price_refs()
	unity, dupes = load_unity()
	notion, notion_no_id, notion_backup = load_notion()
	catalog, versions = load_catalog()
	git_dates = git_prefab_dates()

	issues = []  # {card, sev, field, detail, sides, fault, vals}  sev: ERROR / WARN / INFO
	# sides: which report columns (engine/notion/catalog) show the issue's chips.
	# fault: which of those sides the severity highlight marks as needing action —
	# defaults to sides; narrowed where one side is merely the reference value
	# (e.g. catalog.* drifts: engine is trusted, only catalog must be re-uploaded).
	# vals: per-side display values for two-sided diffs, keyed by the same names;
	# single-sided issues carry everything in detail instead.

	def add(card, sev, field, detail, sides=(), vals=None, fault=None):
		issues.append({"card": card, "sev": sev, "field": field, "detail": detail,
			"sides": tuple(sides), "fault": tuple(sides if fault is None else fault),
			"vals": vals or {}})

	# --- Coverage -----------------------------------------------------------------
	unity_ids, notion_ids, catalog_ids = set(unity), set(notion), set(catalog)
	active_notion = {cid for cid in notion_ids if not notion[cid].get("状态")}
	unconfigured = {cid for cid in notion_ids
	                if notion[cid].get("Unity 配置状态") and notion[cid]["Unity 配置状态"] != "已配置"}

	for cid in sorted(unity_ids - notion_ids):
		add(cid, "ERROR", "coverage", "prefab 无 Notion 行", ("notion",))
	for cid in sorted(unity_ids - catalog_ids):
		add(cid, "ERROR", "coverage", "prefab 未上传到服务器 catalog", ("catalog",))
	for cid in sorted(catalog_ids - unity_ids):
		add(cid, "ERROR", "coverage", "catalog 僵尸行(无对应 prefab, 疑似 3.0 残留)", ("catalog",))
	for cid in sorted(notion_ids - unity_ids):
		if notion[cid].get("状态"):
			continue  # 备用/已删 rows are intentionally un-built
		sev = "INFO" if cid in unconfigured else "WARN"
		add(cid, sev, "coverage", "Notion 行无 prefab(%s%s)" % (
			notion[cid].get("状态") or "启用",
			", " + notion[cid]["Unity 配置状态"] if notion[cid].get("Unity 配置状态") != "已配置" else ""),
			("notion",))
	for cid, f1, f2 in dupes:
		add(cid, "WARN", "duplicate", "重复 cardTypeID: %s / %s" % (f1, f2), ("engine",))

	# --- Field drift (engine vs notion vs catalog) --------------------------------
	for cid in sorted(unity_ids):
		u, n, c = unity[cid], notion.get(cid), catalog.get(cid)
		# In-progress Notion rows (需新机制/需小改/可直接配置) downgrade diffs to WARN.
		floor = "WARN" if cid in unconfigured else "ERROR"
		if not n:
			continue
		if u["displayName"] != (n.get("中文名") or ""):
			add(cid, floor, "中文名", "engine=%r notion=%r" % (u["displayName"], n.get("中文名")),
				("engine", "notion"), {"engine": u["displayName"], "notion": n.get("中文名") or "(空)"})
		u_rar = RARITY_CANON.get(u["rarityName"], u["rarityName"])
		n_rar = RARITY_CANON.get((n.get("rarity") or "").lower(), (n.get("rarity") or "").lower())
		if u_rar != n_rar:
			add(cid, floor, "rarity", "engine=%s notion=%s" % (u_rar, n_rar),
				("engine", "notion"), {"engine": u_rar, "notion": n_rar or "(空)"})
		# tags: two per-side conventions, each mirroring that side's real source —
		# Notion tag column tracks myTags only; CardCatalogUploader uploads
		# myTags + reservedTag, so the catalog side must compare against the union.
		reserved = [u["reservedTag"]] if u["reservedTag"] != "None" else []
		u_tags_notion = sorted(tagmap.get(t, t) for t in u["myTags"])
		u_tags_catalog = sorted(tagmap.get(t, t) for t in u["myTags"] + reserved)
		n_tags = sorted(parse_tags_json(n.get("tag") or "[]"))
		unmapped = [t for t in u["myTags"] + reserved if t not in tagmap]
		if unmapped:
			add(cid, "WARN", "tags", "未映射 tag 枚举: %s" % unmapped, ("engine",))
		elif u_tags_notion != n_tags:
			add(cid, floor, "tags", "engine(myTags)=%s notion=%s" % (u_tags_notion, n_tags),
				("engine", "notion"),
				{"engine": ", ".join(u_tags_notion) or "(无)", "notion": ", ".join(n_tags) or "(无)"})
		# ATK: catalog has no ATK column, two-way only.
		if to_int(u["printedAttack"]) != to_int(n.get("ATK")):
			add(cid, floor, "ATK", "engine=%s notion=%s" % (to_int(u["printedAttack"]), to_int(n.get("ATK"))),
				("engine", "notion"),
				{"engine": to_int(u["printedAttack"]), "notion": to_int(n.get("ATK"))})
		if to_int(u["extraAttackTimes"]) != to_int(n.get("ExtraATKTimes")):
			add(cid, floor, "extraAttackTimes", "engine=%s notion=%s" % (
				to_int(u["extraAttackTimes"]), to_int(n.get("ExtraATKTimes"))),
				("engine", "notion"),
				{"engine": to_int(u["extraAttackTimes"]), "notion": to_int(n.get("ExtraATKTimes"))})
		# desc: normalized (b-strip, tag placeholder -> Chinese phrase, fullwidth -> half).
		if norm_desc(u["cardDesc"], tagmap) != norm_desc(n.get("card desc"), tagmap):
			add(cid, floor, "desc", "engine=%r notion=%r" % (u["cardDesc"], n.get("card desc")),
				("engine", "notion"),
				{"engine": strip_b(u["cardDesc"]), "notion": n.get("card desc") or "(空)"})
		# creature predicate
		if n.get("生物") and NOTION_CREATURE_VALUE.get(u["cardType"]) != n["生物"]:
			add(cid, floor, "实体/现象", "engine=%s(%s) notion=%s" % (u["cardType"], NOTION_CREATURE_VALUE.get(u["cardType"]), n["生物"]),
				("engine", "notion"),
				{"engine": NOTION_CREATURE_VALUE.get(u["cardType"]) or "(空)", "notion": n["生物"]})
		# --- engine vs catalog (name/rarity/tags only; no desc/ATK columns server-side)
		if c:
			if u["displayName"] != c["name"]:
				add(cid, "ERROR", "catalog.name", "engine=%r catalog=%r (catalog 疑似过期)" % (u["displayName"], c["name"]),
					("engine", "catalog"), {"engine": u["displayName"], "catalog": c["name"]}, fault=("catalog",))
			c_rar = RARITY_CANON.get(c["rarity"].lower(), c["rarity"].lower())
			if u_rar != c_rar:
				add(cid, "ERROR", "catalog.rarity", "engine=%s catalog=%s" % (u_rar, c_rar),
					("engine", "catalog"), {"engine": u_rar, "catalog": c_rar}, fault=("catalog",))
			c_tags = sorted(tagmap.get(t, t) for t in parse_tags_json(c["tags"]))
			if u_tags_catalog != c_tags:
				add(cid, "ERROR", "catalog.tags", "engine(myTags+reserved)=%s catalog=%s" % (u_tags_catalog, c_tags),
					("engine", "catalog"),
					{"engine": ", ".join(u_tags_catalog) or "(无)", "catalog": ", ".join(c_tags) or "(无)"},
					fault=("catalog",))
			# cost baseline: rarity price refs; deck-slot meter card is dynamic, skip.
			if not cid.startswith(DECK_SLOT_METER_PREFIX) and u_rar in prices:
				if to_int(c["cost"]) != prices[u_rar]:
					add(cid, "WARN", "catalog.cost", "catalog=%s 基线(%s)=%s" % (c["cost"], u_rar, prices[u_rar]),
						("catalog",))
			# staleness: prefab committed after the last catalog upload of this row.
			up_at = (c["updated_at"] or "")[:10]
			prefab_key = os.path.join(PREFAB_ROOT, u["folder"], u["file"] + ".prefab").replace("\\", "/")
			commit = git_dates.get(prefab_key)
			if commit and commit > up_at:
				add(cid, "WARN", "catalog.stale", "prefab 改于 %s, catalog 上传于 %s (改卡后未重传)" % (commit, up_at),
					("catalog",))

	# --- Report -------------------------------------------------------------------
	err = [i for i in issues if i["sev"] == "ERROR"]
	warn = [i for i in issues if i["sev"] == "WARN"]
	info = [i for i in issues if i["sev"] == "INFO"]
	print("unity=%d notion=%d(active %d) catalog=%d | ERROR=%d WARN=%d INFO=%d" % (
		len(unity), len(notion), len(active_notion), len(catalog), len(err), len(warn), len(info)))
	report_path = write_report(issues, unity, notion, catalog, versions, prices, tagmap,
		dupes, notion_no_id, notion_backup, arg_value("--report"))
	print("report: %s" % report_path)
	for sev in ("ERROR", "WARN"):
		for i in issues:
			if i["sev"] == sev:
				print("%s %-18s %-16s %s" % (sev, i["card"], i["field"], i["detail"]))
	sys.exit(1 if err else 0)


def badge(sev):
	color = {"ERROR": "#c0392b", "WARN": "#b8860b", "INFO": "#566"}[sev]
	return '<span class="b" style="background:%s">%s</span>' % (color, sev)


def esc(s):
	return (str(s).replace("&", "&amp;").replace("<", "&lt;").replace(">", "&gt;"))


# Report columns, in fixed display order. Issues carry `sides` naming these.
REPORT_SIDES = (("engine", "引擎 prefab"), ("notion", "Notion 设计"), ("catalog", "服务器 catalog"))
SIDE_COLORS = {"engine": "#2563a8", "notion": "#7a3fa0", "catalog": "#2e7d32"}


def side_cell(rows, side):
	"""One report cell: severity highlight + per-issue chips for this side only.

	Chips render in every involved side (`sides`); the red/yellow highlight and
	chip accent render only in faulted sides (`fault`) — an involved-but-trusted
	side (e.g. engine as the reference value of a catalog.* drift) shows its
	value as a neutral gray chip. Two-sided diffs show each side's own value
	(`vals`) so the drift reads as a side-by-side comparison; single-sided
	issues fall back to the detail text.
	"""
	faulted = {i["sev"] for i in rows if side in i["fault"]}
	involved = [i for i in rows if side in i["sides"]]
	if not involved:
		return '<td class="cell-ok">✓</td>'
	if not faulted:
		cls = "cell-ref"
	elif "ERROR" in faulted:
		cls = "cell-err"
	else:
		cls = "cell-warn"
	chips = []
	for i in involved:
		val = i["vals"].get(side)
		label = '<b>%s</b> ' % esc(i["field"])
		body = label + (esc(val) if val is not None else esc(i["detail"]))
		kind = i["sev"].lower() if side in i["fault"] else "ref"
		chips.append('<div class="chip chip-%s">%s</div>' % (kind, body))
	return '<td class="%s">%s</td>' % (cls, "".join(chips))


def write_report(issues, unity, notion, catalog, versions, prices, tagmap, dupes, notion_no_id,
		notion_backup, out_path=None):
	by_card = {}
	for i in issues:
		by_card.setdefault(i["card"], []).append(i)
	now = datetime.datetime.now().strftime("%Y-%m-%d %H:%M")
	path = out_path or os.path.join(OUT, "consistency_report_%s.html" % datetime.date.today().isoformat())
	os.makedirs(os.path.dirname(os.path.abspath(path)), exist_ok=True)
	err_n = sum(1 for i in issues if i["sev"] == "ERROR")
	warn_n = sum(1 for i in issues if i["sev"] == "WARN")
	info_n = sum(1 for i in issues if i["sev"] == "INFO")
	side_cards = {s: sorted({i["card"] for i in issues if s in i["fault"]}) for s, _ in REPORT_SIDES}
	h = ['<!DOCTYPE html><html lang="zh"><head><meta charset="utf-8"><title>OneDeck 三侧一致性检查</title><style>',
	     "body{font-family:'Segoe UI',sans-serif;margin:24px;color:#222;max-width:1280px}",
	     "h2{border-bottom:2px solid #888;padding-bottom:4px;margin-top:36px}",
	     "table{border-collapse:collapse;font-size:13px;width:100%}",
	     "th,td{border:1px solid #bbb;padding:4px 8px;text-align:left;vertical-align:top}",
	     "th{background:#eee}.b{color:#fff;border-radius:4px;padding:1px 6px;font-size:11px}",
	     ".muted{color:#777}",
	     "code{background:#f4f4f4;padding:0 3px}",
	     ".sidecount{display:inline-block;border-radius:4px;color:#fff;padding:2px 10px;margin-right:10px;font-size:13px}",
	     ".cell-ok{text-align:center;color:#aaa;background:#fafafa}",
	     ".cell-err{background:#fdf0ef;border-left:3px solid #c0392b}",
	     ".cell-warn{background:#fdf9ec;border-left:3px solid #b8860b}",
	     ".cell-ref{border-left:3px solid #ccc}",
	     ".chip{margin:3px 0;padding:2px 6px;background:#fff;border:1px solid #ddd;border-radius:4px;line-height:1.45}",
	     ".chip b{margin-right:6px}",
	     ".chip-error{border-left:3px solid #c0392b}",
	     ".chip-warn{border-left:3px solid #b8860b}",
	     ".chip-info{border-left:3px solid #566}",
	     ".chip-ref{border-left:3px solid #bbb;color:#666}",
	     "summary{cursor:pointer;margin:14px 0 6px;font-size:15px;font-weight:bold}",
	     "td.cardcell code{font-size:12px}",
	     "</style></head><body>",
	     "<h1>OneDeck 三侧一致性检查</h1><p class=muted>generated %s (UTC+8) | unity=%d notion=%d catalog=%d | "
	     "ERROR=%d WARN=%d INFO=%d | 价格基线=%s</p>" % (
		     esc(now), len(unity), len(notion), len(catalog), err_n, warn_n, info_n, esc(prices)),
	     ]
	# Per-side impact strip: at a glance, which side of the pipeline needs action.
	h.append("<p>需处理卡数（按责任侧）：")
	for s, label in REPORT_SIDES:
		h.append('<span class="sidecount" style="background:%s">%s %d</span>'
			% (SIDE_COLORS[s], esc(label), len(side_cards[s])))
	h.append("</p>")
	h.append('<p class=muted>红/黄列 = 该侧需处理；灰 chip = 参照值（该侧无责）；双侧漂移在两列并排显示各自的值。</p>')
	if not by_card:
		h.append("<p>无问题 ✓</p>")

	def issue_table(cards):
		out = ["<table><tr><th style=width:190px>卡</th>"]
		for _, label in REPORT_SIDES:
			out.append("<th>%s</th>" % esc(label))
		out.append("</tr>")
		for cid in cards:
			rows = by_card[cid]
			worst = "ERROR" if any(i["sev"] == "ERROR" for i in rows) else (
				"WARN" if any(i["sev"] == "WARN" for i in rows) else "INFO")
			name = unity.get(cid, {}).get("displayName") or notion.get(cid, {}).get("中文名") or ""
			rar = unity.get(cid, {}).get("rarityName") or ""
			out.append('<tr><td class="cardcell"><code>%s</code><br>%s%s %s</td>' % (
				esc(cid), esc(name),
				' <span class=muted>(%s)</span>' % esc(rar) if rar else "",
				badge(worst)))
			for s, _ in REPORT_SIDES:
				out.append(side_cell(rows, s))
			out.append("</tr>")
		out.append("</table>")
		return "".join(out)

	err_cards = sorted(cid for cid, rows in by_card.items()
		if any(i["sev"] == "ERROR" for i in rows))
	warn_cards = sorted(cid for cid in by_card if cid not in err_cards)
	if err_cards:
		h.append("<details open><summary>%s ERROR 卡（%d）</summary>%s</details>"
			% (badge("ERROR"), len(err_cards), issue_table(err_cards)))
	if warn_cards:
		h.append("<details><summary>%s/%s 卡（%d，折叠）</summary>%s</details>"
			% (badge("WARN"), badge("INFO"), len(warn_cards), issue_table(warn_cards)))
	# Version health.
	h.append("<h2>catalog game_version 健康</h2><table><tr><th>game_version</th><th>行数</th></tr>")
	for v, n in versions:
		h.append("<tr><td>%s</td><td>%d</td></tr>" % (esc(v), n))
	h.append("</table><p class=muted>admin 取名口径 = 行数最多的版本（server.js loadCatalogMap）。</p>")
	# Notion design-only rows.
	h.append("<h2>Notion 侧附加信息</h2><ul>")
	h.append("<li>备用/已删行（不要求 prefab）: %s</li>" % (esc(", ".join(notion_backup)) or "无"))
	h.append("<li>无 CARD_TYPE_ID 或重复行: %s</li>" % (esc(", ".join(map(str, notion_no_id))) or "无"))
	h.append("<li>重复 cardTypeID prefab: %d 组</li>" % len(dupes))
	h.append("</ul></body></html>")
	with open(path, "w", encoding="utf-8", newline="\r\n") as fp:
		fp.write("\n".join(h))
	return path


if __name__ == "__main__":
	main()
