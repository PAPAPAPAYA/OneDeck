# -*- coding: utf-8 -*-
"""Wire processed riso card art (friendly/hostile) into CardScript face sprites.

Reads   CardImageAssets/processed/{friendly,hostile}/NNN_中文名.jpg
Copies  Assets/Sprites/CardArt/Handcrafted/{friendly,hostile}/NNN_中文名.jpg (+ generated .meta)
Wires   CardScript.ownerCardFaceSprite  = friendly guid
        CardScript.opponentCardFaceSprite = hostile guid
Targets 114 cards from tools/outputs/unity_cards_40_current.json + RIFT/JU_ON tokens.

Run with --dry-run to validate mapping and prefab detection without writing.
"""

import io
import json
import os
import re
import shutil
import subprocess
import sys
import unicodedata
import uuid

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SRC = os.path.join(ROOT, "CardImageAssets", "processed")
DST = os.path.join(ROOT, "Assets", "Sprites", "CardArt", "Handcrafted")
UNITY_JSON = os.path.join(ROOT, "tools", "outputs", "unity_cards_40_current.json")
CARDS_40 = os.path.join(ROOT, "Assets", "Prefabs", "Cards", "4.0")
TOKEN_DIR = os.path.join(ROOT, "Assets", "Prefabs", "Cards", "3.0 no cost (current)", "_DONT INCLUDE", "Token")
CARDS_SCRIPT_GUID = "f47b4b127fc943869d9dbca8f00704e8"  # Assets/Scripts/Card/CardScript.cs.meta
TEMPLATE_REF = "HEAD:Assets/Sprites/CardArt/Handcrafted/friendly/018_4_1_riso_dark_ink.jpg.meta"

DRY = "--dry-run" in sys.argv


def norm(s):
	return "".join(ch for ch in unicodedata.normalize("NFKC", str(s)) if not ch.isspace())


def load_template():
	out = subprocess.check_output(["git", "show", TEMPLATE_REF], cwd=ROOT)
	text = out.decode("utf-8")
	assert "spritePixelsToUnits: 100" in text, "template PPU is not 100"
	assert "textureType: 8" in text, "template is not a Sprite import"
	return text


def make_meta(template, guid):
	return re.sub(r"(?m)^guid: [0-9a-f]{32}$", "guid: " + guid, template, count=1)


def parse_name(fname):
	m = re.match(r"^(\d+)_(.+)\.jpg$", fname)
	if not m:
		raise SystemExit("unexpected processed filename: " + fname)
	return int(m.group(1)), m.group(2)


def build_mapping():
	cards = json.load(io.open(UNITY_JSON, encoding="utf-8"))
	name_to_card = {}
	for c in cards:
		key = norm(c["displayName"])
		if key in name_to_card:
			raise SystemExit("duplicate displayName: " + c["displayName"])
		name_to_card[key] = c

	files = [parse_name(f) for f in os.listdir(os.path.join(SRC, "friendly")) if f.endswith(".jpg")]
	hostile = [parse_name(f) for f in os.listdir(os.path.join(SRC, "hostile")) if f.endswith(".jpg")]
	files.sort()
	if sorted(n for n, _ in files) != sorted(n for n, _ in hostile):
		raise SystemExit("friendly/hostile numbering mismatch")
	if [nm for _, nm in files] != [nm for _, nm in hostile]:
		raise SystemExit("friendly/hostile name mismatch")

	rows = []
	seen_cards = set()
	for num, name in files:
		key = norm(name)
		if key in name_to_card:
			c = name_to_card[key]
			prefab = os.path.join(CARDS_40, c["folder"], c["file"] + ".prefab")
			row = {"num": num, "art": name, "cardTypeID": c["cardTypeID"], "prefab": prefab}
			seen_cards.add(c["cardTypeID"])
		elif key == norm("信徒"):
			row = {"num": num, "art": name, "cardTypeID": "RIFT", "prefab": os.path.join(TOKEN_DIR, "RIFT.prefab")}
		elif key == norm("诅咒"):
			row = {"num": num, "art": name, "cardTypeID": "JU_ON", "prefab": os.path.join(TOKEN_DIR, "JU_ON.prefab")}
		else:
			raise SystemExit("processed art not mapped to a card: {}_{}".format(num, name))
		rows.append(row)

	card_ids = [r["cardTypeID"] for r in rows]
	if len(card_ids) != len(set(card_ids)):
		raise SystemExit("duplicate card mapping")
	missing = [c["cardTypeID"] for c in cards if c["cardTypeID"] not in seen_cards]
	if missing:
		raise SystemExit("Unity cards without art: " + ", ".join(missing))
	for r in rows:
		if not os.path.exists(r["prefab"]):
			raise SystemExit("prefab missing: " + r["prefab"])
	return rows


def find_cardscript_block(lines):
	"""Return (start, end) line range of the single CardScript MonoBehaviour doc."""
	starts = [i for i, l in enumerate(lines) if l.startswith("--- !u!")]
	hits = []
	for k, s in enumerate(starts):
		e = starts[k + 1] if k + 1 < len(starts) else len(lines)
		block = "".join(lines[s:e])
		# Unity writes m_EditorClassIdentifier only for some scripts; match the script guid instead.
		if "guid: " + CARDS_SCRIPT_GUID in block and re.search(r"(?m)^  cardTypeID: ", block):
			hits.append((s, e))
	if len(hits) != 1:
		raise SystemExit("expected exactly 1 CardScript block, found {}".format(len(hits)))
	return hits[0]


def edit_prefab(path, own_guid, opp_guid):
	with io.open(path, encoding="utf-8", newline="") as fh:
		text = fh.read()
	nl = "\r\n" if "\r\n" in text else "\n"
	lines = text.splitlines(keepends=True)
	s, e = find_cardscript_block(lines)

	shop = [i for i in range(s, e) if re.match(r"^  shopRollWeightMultiplier:", lines[i])]
	if len(shop) != 1:
		raise SystemExit("shopRollWeightMultiplier not found exactly once in " + path)
	insert_at = shop[0] + 1

	def new_line(name, guid):
		return "  {}: {{fileID: 21300000, guid: {}, type: 3}}{}".format(name, guid, nl)

	own_pat = re.compile(r"^  ownerCardFaceSprite:")
	opp_pat = re.compile(r"^  opponentCardFaceSprite:")
	own_idx = [i for i in range(s, e) if own_pat.match(lines[i])]
	opp_idx = [i for i in range(s, e) if opp_pat.match(lines[i])]
	if len(own_idx) > 1 or len(opp_idx) > 1:
		raise SystemExit("duplicate face-sprite field in " + path)

	own_line = new_line("ownerCardFaceSprite", own_guid)
	opp_line = new_line("opponentCardFaceSprite", opp_guid)

	shift = 0
	if own_idx:
		lines[own_idx[0]] = own_line
	else:
		# Owner goes first; if an opponent line already exists, keep it right after.
		lines.insert(opp_idx[0] if opp_idx else insert_at, own_line)
		shift = 1

	# Re-locate after the possible insertion above.
	own_idx = [i for i in range(s, e + shift) if own_pat.match(lines[i])]
	opp_idx = [i for i in range(s, e + shift) if opp_pat.match(lines[i])]
	if opp_idx:
		lines[opp_idx[0]] = opp_line
	else:
		lines.insert(own_idx[0] + 1, opp_line)

	out = "".join(lines)
	if not DRY:
		with io.open(path, "w", encoding="utf-8", newline="") as fh:
			fh.write(out)

	# verify
	again = out.splitlines(keepends=True)
	s2, e2 = find_cardscript_block(again)
	own = [l for l in again[s2:e2] if own_pat.match(l)]
	opp = [l for l in again[s2:e2] if opp_pat.match(l)]
	if len(own) != 1 or own_guid not in own[0]:
		raise SystemExit("owner verify failed: " + path)
	if len(opp) != 1 or opp_guid not in opp[0]:
		raise SystemExit("opponent verify failed: " + path)


def main():
	template = load_template()
	rows = build_mapping()
	print("mapping rows:", len(rows))

	guids = {}
	for side in ("friendly", "hostile"):
		src_dir = os.path.join(SRC, side)
		dst_dir = os.path.join(DST, side)
		if not DRY:
			os.makedirs(dst_dir, exist_ok=True)
		for num, name in sorted(parse_name(f) for f in os.listdir(src_dir) if f.endswith(".jpg")):
			fname = "{:03d}_{}.jpg".format(num, name)
			src = os.path.join(src_dir, fname)
			dst = os.path.join(dst_dir, fname)
			meta = dst + ".meta"
			guid = uuid.uuid4().hex
			guids[(side, fname)] = guid
			if not DRY:
				shutil.copyfile(src, dst)
				with io.open(meta, "w", encoding="utf-8", newline="\n") as fh:
					fh.write(make_meta(template, guid))
		print(side, "files:", len([f for f in os.listdir(src_dir) if f.endswith('.jpg')]))

	edited = 0
	for r in rows:
		art_name = "{:03d}_{}.jpg".format(r["num"], r["art"])
		own_guid = guids[("friendly", art_name)]
		opp_guid = guids[("hostile", art_name)]
		edit_prefab(r["prefab"], own_guid, opp_guid)
		edited += 1
	print("prefabs edited:", edited, "(dry-run)" if DRY else "")


if __name__ == "__main__":
	main()
