#!/usr/bin/env python3
# Status: active
# Evidence: docs/CommentPolicy.md

"""Comment statistics for the comment-necessity audit tracked in docs/CommentAudit.html.

A small C# lexer skips string / char literals (regular, verbatim, interpolated
with holes, raw) so a `//` inside a string is never counted as a comment.
Read-only; the only write is --inject, which replaces the inventory block
inside the tracker page.

Scope = first-party scripts (Assets/Scripts + Assets/DevLog.cs). Third-party
folders (DOTween, MilkShake, TutorialInfo, TextMesh Pro) are never scanned.

Usage:
	python tools/scripts/comment_audit_stats.py                                  # per-folder summary
	python tools/scripts/comment_audit_stats.py --files                          # per-file table
	python tools/scripts/comment_audit_stats.py --json                           # inventory JSON (stdout)
	python tools/scripts/comment_audit_stats.py --inject docs/CommentAudit.html  # refresh the tracker inventory
	python tools/scripts/comment_audit_stats.py Assets/Scripts/Card/CardScript.cs # list every comment block
"""

import argparse
import json
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SCAN_DIRS = ["Assets/Scripts"]
SCAN_FILES = ["Assets/DevLog.cs"]

CJK_RE = re.compile(r"[\u3000-\u303f\u3400-\u4dbf\u4e00-\u9fff\uff00-\uffef]")
DATE_RE = re.compile(r"\b20\d\d-\d\d(?:-\d\d)?\b")
TODO_RE = re.compile(r"\b(?:TODO|FIXME|HACK|XXX|WORKAROUND)\b")
REF_RE = re.compile(r"(?:docs?|plans?)/|\.md\b|\u00a7|AGENTS\.md")
BANNER_RE = re.compile(r"^[-=*_#~+/\\|<>.:]+$")
# Heuristic only: a comment line that looks like commented-out code.
CODE_RE = re.compile(
	r"[;{}]\s*$"
	r"|^(?:if|for|foreach|while|switch|using|catch|lock)\s*\("
	r"|^(?:var|int|float|double|bool|string)\s+\w+\s*[=;,)]"
	r"|^\s*#(?:if|else|elif|endif|region|endregion)"
	r"|=>"
	r"|^[A-Za-z_][\w.]*\s*\([^()]*\)\s*;?$"
)
INVENTORY_BEGIN = "/*INVENTORY-BEGIN*/"
INVENTORY_END = "/*INVENTORY-END*/"


def lex(src):
	"""Return (raw comments, is_code, is_comment) for one C# source text.

	One raw comment = one /*..*/, one // line, or one /// line. Consecutive
	full-line // comments are merged later by merge_blocks().
	"""
	n = len(src)
	lines = src.count("\n") + 2
	mode = "code"  # code | line | block | str | verb | char
	i = 0
	line = 0
	start = 0
	start_line = 0
	kind = ""
	trailing = False
	pre_code = False
	line_has_code = False
	interp = False
	holes = []  # suspended interpolated strings: [mode, brace depth, interp]
	comments = []
	is_code = [False] * lines
	is_comment = [False] * lines

	def close_line_comment(end):
		comments.append({
			"kind": kind, "start": start_line, "end": start_line,
			"lines": [src[start:end].rstrip("\r")], "trailing": trailing,
		})

	while i < n:
		c = src[i]
		if c == "\n":
			if mode == "line":
				close_line_comment(i)
				mode = "code"
			elif mode in ("str", "char"):
				mode = "code"  # unterminated literal: resync on the next line
			line += 1
			line_has_code = False
			i += 1
			continue

		if mode == "code":
			if c in " \t\r\f\v":
				i += 1
				continue
			was_code = line_has_code
			if src.startswith("//", i):
				kind = "doc" if src.startswith("///", i) and not src.startswith("////", i) else "line"
				mode, start, start_line, trailing = "line", i, line, was_code
				is_comment[line] = True
				i += 2
				continue
			if src.startswith("/*", i):
				mode, start, start_line, trailing, pre_code = "block", i, line, was_code, was_code
				is_comment[line] = True
				i += 2
				continue
			if c == "@" and src.startswith('"', i + 1):
				interp = i > 0 and src[i - 1] == "$"
				mode = "verb"
				i += 2
			elif src.startswith('"""', i):
				end = src.find('"""', i + 3)
				end = n if end < 0 else end + 3
				nl = src.count("\n", i, end)
				for l in range(line, line + nl + 1):
					is_code[l] = True
				line += nl
				line_has_code = True
				i = end
				continue
			elif c == '"':
				interp = i > 0 and (src[i - 1] == "$" or (src[i - 1] == "@" and i > 1 and src[i - 2] == "$"))
				mode = "str"
				i += 1
			elif c == "'":
				mode = "char"
				i += 1
			else:
				if holes:
					if c == "{":
						holes[-1][1] += 1
					elif c == "}":
						hole = holes[-1]
						if hole[1] == 0:
							holes.pop()
							mode, interp = hole[0], hole[2]
							i += 1
							line_has_code = True
							is_code[line] = True
							continue
						hole[1] -= 1
				i += 1
			line_has_code = True
			is_code[line] = True
			continue

		if mode == "str":
			line_has_code = True
			is_code[line] = True
			if c == "\\":
				i += 2
			elif c == '"':
				mode = "code"
				i += 1
			elif interp and c == "{":
				if src.startswith("{{", i):
					i += 2
				else:
					holes.append(["str", 0, interp])
					mode = "code"
					i += 1
			else:
				i += 2 if (interp and src.startswith("}}", i)) else 1
			continue

		if mode == "verb":
			line_has_code = True
			is_code[line] = True
			if src.startswith('""', i):
				i += 2
			elif c == '"':
				mode = "code"
				i += 1
			elif interp and c == "{":
				if src.startswith("{{", i):
					i += 2
				else:
					holes.append(["verb", 0, interp])
					mode = "code"
					i += 1
			else:
				i += 1
			continue

		if mode == "char":
			line_has_code = True
			is_code[line] = True
			if c == "\\":
				i += 2
			else:
				if c == "'":
					mode = "code"
				i += 1
			continue

		if mode == "block":
			is_comment[line] = True
			if src.startswith("*/", i):
				texts = [l.rstrip("\r") for l in src[start:i + 2].split("\n")]
				comments.append({
					"kind": "block", "start": start_line, "end": line,
					"lines": texts, "trailing": trailing,
				})
				mode = "code"
				if start_line == line:
					line_has_code = pre_code
				i += 2
				continue
			i += 1
			continue

		# mode == "line": the newline branch closes it
		is_comment[line] = True
		i += 1

	if mode == "line":
		close_line_comment(n)
	return comments, is_code, is_comment


def merge_blocks(raw):
	"""Merge consecutive full-line // (or ///) comments into one block."""
	blocks = []
	for c in sorted(raw, key=lambda c: c["start"]):
		prev = blocks[-1] if blocks else None
		if (c["kind"] in ("line", "doc") and not c["trailing"] and prev is not None
				and prev["kind"] == c["kind"] and prev["end"] == c["start"] - 1):
			prev["lines"].extend(c["lines"])
			prev["end"] = c["end"]
		else:
			b = dict(c)
			if c["trailing"]:
				b["kind"] = "trail"
			blocks.append(b)
	return blocks


def plain_text(block):
	"""Comment lines with the //, ///, /*, */ and leading * markers removed."""
	out = []
	for l in block["lines"]:
		if block["kind"] == "block":
			l = re.sub(r"^\s*/\*", "", l)
			l = re.sub(r"\*/\s*$", "", l)
			l = re.sub(r"^\s*\*(?!/)\s?", "", l)
		else:
			l = re.sub(r"^\s*//+", "", l, count=1)
		out.append(l.strip())
	return out


def classify(block):
	texts = plain_text(block)
	joined = "\n".join(texts)
	m = DATE_RE.search(joined)
	return {
		"start": block["start"] + 1,
		"end": block["end"] + 1,
		"kind": block["kind"],
		"cjk": bool(CJK_RE.search(joined)),
		"date": m.group(0) if m else "",
		"todo": bool(TODO_RE.search(joined)),
		"vf": "VISUAL-FIX" in joined,
		"ref": bool(REF_RE.search(joined)),
		"code": sum(1 for t in texts if CODE_RE.search(t)),
		"banner": sum(1 for t in texts if t and BANNER_RE.match(t)),
		"empty": sum(1 for t in texts if not t),
		"texts": texts,
	}


def scan_file(path):
	with open(path, "rb") as f:
		src = f.read().decode("utf-8-sig", errors="replace")
	raw, is_code, is_comment = lex(src)
	loc = src.count("\n") + (0 if not src or src.endswith("\n") else 1)
	blocks = [classify(b) for b in merge_blocks(raw)]
	return {
		"path": os.path.relpath(path, ROOT).replace("\\", "/"),
		"loc": loc,
		"code": sum(1 for l in range(loc) if is_code[l]),
		"com": sum(1 for l in range(loc) if is_comment[l] and not is_code[l]),
		"trail": sum(1 for l in range(loc) if is_comment[l] and is_code[l]),
		"blank": sum(1 for l in range(loc) if not is_code[l] and not is_comment[l]),
		"blocks": len(blocks),
		"doc": sum(1 for b in blocks if b["kind"] == "doc"),
		"blockkind": sum(1 for b in blocks if b["kind"] == "block"),
		"cjk": sum(1 for b in blocks if b["cjk"]),
		"date": sum(1 for b in blocks if b["date"]),
		"todo": sum(1 for b in blocks if b["todo"]),
		"vf": sum(1 for b in blocks if b["vf"]),
		"ref": sum(1 for b in blocks if b["ref"]),
		"codelike": sum(b["code"] for b in blocks),
		"banner": sum(b["banner"] for b in blocks),
		"empty": sum(b["empty"] for b in blocks),
		"_blocks": blocks,
	}


def first_party_files():
	files = []
	for d in SCAN_DIRS:
		for base, dirs, names in os.walk(os.path.join(ROOT, d)):
			dirs[:] = sorted(x for x in dirs if x not in ("TextMesh Pro", "DOTween", "MilkShake", "TutorialInfo"))
			for name in sorted(names):
				if name.endswith(".cs"):
					files.append(os.path.join(base, name))
	for f in SCAN_FILES:
		if os.path.exists(os.path.join(ROOT, f)):
			files.append(os.path.join(ROOT, f))
	return files


def folder_of(path):
	parts = path.split("/")
	if len(parts) > 3 and parts[0] == "Assets" and parts[1] == "Scripts":
		return "Scripts/" + parts[2]
	return parts[0] if len(parts) == 2 else "/".join(parts[:-1])


# Inventory row order, consumed by docs/CommentAudit.html.
ROW = ["path", "loc", "com", "trail", "blocks", "doc", "blockkind", "cjk", "date", "todo", "vf", "ref", "codelike", "banner", "empty"]


def main():
	sys.stdout.reconfigure(encoding="utf-8")
	ap = argparse.ArgumentParser(description="Comment statistics for the OneDeck comment audit.")
	ap.add_argument("paths", nargs="*", help=".cs files to list block by block")
	ap.add_argument("--files", action="store_true", help="per-file table")
	ap.add_argument("--json", action="store_true", help="inventory JSON (stdout)")
	ap.add_argument("--inject", metavar="HTML", help="rewrite the inventory block inside the tracker page")
	args = ap.parse_args()

	if args.paths:
		for p in args.paths:
			full = p if os.path.isabs(p) else os.path.join(ROOT, p)
			r = scan_file(full)
			print("## {} - {} lines, {} blocks".format(r["path"], r["loc"], r["blocks"]))
			for b in r["_blocks"]:
				flags = [k for k in ("cjk", "todo", "vf", "ref") if b[k]]
				if b["date"]:
					flags.append(b["date"])
				if b["code"]:
					flags.append("code?{}".format(b["code"]))
				print("L{}-{} [{}] {}".format(b["start"], b["end"], b["kind"], ",".join(flags)))
				for t in b["texts"]:
					print("    " + t)
		return

	results = []
	for f in first_party_files():
		try:
			results.append(scan_file(f))
		except Exception as e:  # a broken file must not sink the whole scan
			print("SKIP {}: {}".format(f, e), file=sys.stderr)
	results.sort(key=lambda r: r["path"])

	if args.json or args.inject:
		rows = [[r[k] for k in ROW] for r in results]
		payload = json.dumps(rows, ensure_ascii=True, separators=(",", ":"))
		if args.json:
			print(payload)
		if args.inject:
			target = args.inject if os.path.isabs(args.inject) else os.path.join(ROOT, args.inject)
			with open(target, "rb") as f:
				html = f.read().decode("utf-8")
			a = html.find(INVENTORY_BEGIN)
			b = html.find(INVENTORY_END)
			if a < 0 or b < 0 or b < a:
				sys.exit("inventory markers not found in " + args.inject)
			html = html[:a + len(INVENTORY_BEGIN)] + payload + html[b:]
			with open(target, "wb") as f:
				f.write(html.encode("utf-8"))
			print("injected {} rows into {}".format(len(rows), args.inject))
		return

	if args.files:
		print("{:<70} {:>6} {:>6} {:>6} {:>7} {:>5} {:>4} {:>4} {:>4} {:>4} {:>4} {:>4}".format(
			"file", "loc", "com", "trail", "blocks", "doc", "cjk", "date", "todo", "vf", "code", "ban"))
		for r in results:
			print("{:<70} {:>6} {:>6} {:>6} {:>7} {:>5} {:>4} {:>4} {:>4} {:>4} {:>4} {:>4}".format(
				r["path"], r["loc"], r["com"], r["trail"], r["blocks"], r["doc"],
				r["cjk"], r["date"], r["todo"], r["vf"], r["codelike"], r["banner"]))
		return

	agg = {}
	for r in results:
		a = agg.setdefault(folder_of(r["path"]), dict(files=0, loc=0, com=0, trail=0, blocks=0, doc=0, cjk=0, date=0, todo=0, vf=0, ref=0, codelike=0, banner=0, empty=0))
		a["files"] += 1
		for k in ("loc", "com", "trail", "blocks", "doc", "cjk", "date", "todo", "vf", "ref", "codelike", "banner", "empty"):
			a[k] += r[k]
	print("{:<22} {:>5} {:>7} {:>7} {:>6} {:>7} {:>7} {:>6} {:>5} {:>5} {:>4} {:>4} {:>5} {:>5} {:>5}".format(
		"folder", "files", "loc", "com", "trail", "blocks", "density", "doc", "cjk", "date", "todo", "vf", "ref", "code", "ban"))
	total = dict(files=0, loc=0, com=0, trail=0, blocks=0, doc=0, cjk=0, date=0, todo=0, vf=0, ref=0, codelike=0, banner=0, empty=0)
	for name in sorted(agg):
		a = agg[name]
		den = "{:.1f}%".format(100.0 * a["com"] / a["loc"]) if a["loc"] else "-"
		print("{:<22} {:>5} {:>7} {:>7} {:>6} {:>7} {:>7} {:>6} {:>5} {:>5} {:>4} {:>4} {:>5} {:>5} {:>5}".format(
			name, a["files"], a["loc"], a["com"], a["trail"], a["blocks"], den,
			a["doc"], a["cjk"], a["date"], a["todo"], a["vf"], a["ref"], a["codelike"], a["banner"]))
		for k in total:
			total[k] += a[k]
	den = "{:.1f}%".format(100.0 * total["com"] / total["loc"]) if total["loc"] else "-"
	print("{:<22} {:>5} {:>7} {:>7} {:>6} {:>7} {:>7} {:>6} {:>5} {:>5} {:>4} {:>4} {:>5} {:>5} {:>5}".format(
		"TOTAL", total["files"], total["loc"], total["com"], total["trail"], total["blocks"], den,
		total["doc"], total["cjk"], total["date"], total["todo"], total["vf"], total["ref"], total["codelike"], total["banner"]))


if __name__ == "__main__":
	main()
