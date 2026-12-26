#!/usr/bin/env python3
# Status: active
# Evidence: AGENTS.md; docs/PlanIndex.md

"""Generate docs/PlanIndex.md from plans/*.md Status headers and validate them.

Single source of truth is the contiguous blockquote block in each plan's preamble:
	> Status: proposed|in_progress|implemented|archived
	> Evidence: commit 0bb45934; tests ...
	> Note: remaining items (optional)
	> Archived: 2026-12-26 user decision — reason (required iff Status: archived)
"""

from __future__ import annotations

import argparse
import re
import subprocess
import sys
import tempfile
import unittest
from collections import Counter
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
STATUSES = ("proposed", "in_progress", "implemented", "archived")
STATUS_LINE_RE = re.compile(r"^>\s*Status:\s*(\S+)\s*$")
FIELD_LINE_RE = re.compile(r"^>\s*(Evidence|Note|Archived):\s*(.*?)\s*$")
LEGACY_STATUS_RE = re.compile(
	r"^(?P<prefix>\s*>?\s*(?:-\s*)?(?:\*\*)?)(?P<label>Status|状态)(?=(?P<close>\*\*)?\s*[:：])",
	re.IGNORECASE,
)
DATE_IN_NAME_RE = re.compile(r"\d{4}-\d{2}-\d{2}")
HASH_RE = re.compile(r"(?<![0-9A-Za-z])[0-9a-fA-F]{7,40}(?![0-9A-Za-z])")
BLOCKQUOTE_FIELD_RE = re.compile(r"^>\s*(Status|Evidence|Note|Archived)\b")
H1_RE = re.compile(r"^#\s+.+")
H2_RE = re.compile(r"^##\s")

INDEX_REL_PATH = "docs/PlanIndex.md"
TRACKER_REL_PATH = "docs/PlanTracker.html"


def _normalize_lf(text: str) -> str:
	return text.replace("\r\n", "\n").replace("\r", "\n")


def _leading_spaces_to_tabs(line: str) -> str:
	stripped = line.lstrip(" ")
	n = len(line) - len(stripped)
	if n < 2:
		return line
	return "\t" * (n // 2) + (" " if n % 2 else "") + stripped


def _convert_leading_spaces(text_lf: str) -> str:
	out: list[str] = []
	in_fence = False
	for line in text_lf.split("\n"):
		trimmed = line.lstrip(" \t")
		if trimmed.startswith("```") or trimmed.startswith("~~~"):
			in_fence = not in_fence
			out.append(line)
			continue
		out.append(line if in_fence else _leading_spaces_to_tabs(line))
	return "\n".join(out)


def upsert_status_block(text: str, record: dict) -> str:
	status = record["status"]
	if status not in STATUSES:
		raise ValueError(f"invalid status: {status}")

	lines = _normalize_lf(text).split("\n")
	block: list[str] = [
		f"> Status: {status}",
		f"> Evidence: {record['evidence'].strip()}" if record.get("evidence", "").strip() else "",
	]
	if record.get("note", "").strip():
		block.append(f"> Note: {record['note'].strip()}")
	if status == "archived" and record.get("archived", "").strip():
		block.append(f"> Archived: {record['archived'].strip()}")
	block = [b for b in block if b]

	h1_idx = next((i for i, l in enumerate(lines) if H1_RE.match(l)), None)

	preamble_end = 0
	if h1_idx is not None:
		preamble_end = min(len(lines), h1_idx + 45)
		for j in range(h1_idx + 1, preamble_end):
			if H2_RE.match(lines[j]):
				preamble_end = j
				break

	out: list[str] = []
	in_fence = False
	skip_block = False
	for idx, line in enumerate(lines):
		if h1_idx is not None and idx < h1_idx:
			out.append(line)
			continue
		trimmed = line.lstrip(" \t")
		if trimmed.startswith("```") or trimmed.startswith("~~~"):
			in_fence = not in_fence
			skip_block = False
			out.append(line)
			continue
		if in_fence:
			out.append(line)
			continue

		if skip_block:
			if line.startswith(">") and BLOCKQUOTE_FIELD_RE.match(line):
				continue
			skip_block = False

		m = STATUS_LINE_RE.match(line)
		if m and m.group(1) in STATUSES:
			if line.startswith(">") and idx + 1 < len(lines) and BLOCKQUOTE_FIELD_RE.match(lines[idx + 1]):
				skip_block = True
			continue

		if h1_idx is not None and idx < preamble_end:
			lm = LEGACY_STATUS_RE.match(line)
			if lm:
				line = lm.group("prefix") + "原状态" + line[lm.end("label"):]

		out.append(line)

	h1_out_idx = next((i for i, l in enumerate(out) if H1_RE.match(l)), None)
	insert_pos = (h1_out_idx + 1) if h1_out_idx is not None else 0
	while insert_pos < len(out) and out[insert_pos] == "":
		insert_pos += 1

	head = out[:insert_pos]
	while head and head[-1] == "":
		head.pop()
	tail = out[insert_pos:]
	while tail and tail[0] == "":
		tail.pop(0)
	inserted = (head + [""] if head else []) + block + [""] + tail

	joined = _convert_leading_spaces("\n".join(inserted)).rstrip("\n") + "\n"
	return joined.replace("\n", "\r\n")


def parse_header(text: str, filename: str) -> tuple[dict | None, list[str]]:
	lines = _normalize_lf(text).split("\n")
	errors: list[str] = []

	matches = [i for i, l in enumerate(lines) if STATUS_LINE_RE.match(l)]
	if not matches:
		return None, ["missing canonical '> Status: <token>' line"]
	if len(matches) > 1:
		return None, [f"multiple canonical Status lines at 1-based lines {[m + 1 for m in matches]}"]

	i = matches[0]
	status_token = STATUS_LINE_RE.match(lines[i]).group(1)  # type: ignore[union-attr]
	if status_token not in STATUSES:
		errors.append(f"invalid Status value '{status_token}' (allowed: {', '.join(STATUSES)})")
		return None, errors

	start = i
	while start > 0 and lines[start - 1].lstrip().startswith(">") and not lines[start - 1].startswith("<!--"):
		start -= 1
	end = i
	while end + 1 < len(lines) and lines[end + 1].lstrip().startswith(">"):
		end += 1

	fields: dict[str, str] = {}
	for l in lines[start:end + 1]:
		m = FIELD_LINE_RE.match(l)
		if m:
			key, val = m.group(1), m.group(2)
			if key in fields:
				errors.append(f"duplicate '{key}:' field in header block")
			fields[key] = val

	evidence = fields.get("Evidence", "")
	note = fields.get("Note", "")
	archived = fields.get("Archived", "")

	if status_token in ("implemented", "in_progress") and not evidence:
		errors.append(f"Evidence is required when Status is {status_token}")
	if status_token == "archived":
		if not archived:
			errors.append("Archived is required when Status is archived")
		else:
			am = re.match(r"^(\d{4}-\d{2}-\d{2})\b(.*)$", archived)
			if not am:
				errors.append("Archived must start with YYYY-MM-DD date")
			elif len(am.group(2).strip(" \t—–-:：")) < 2:
				errors.append("Archived must include a non-empty reason after the date")
	elif archived:
		errors.append("Archived field is only allowed when Status is archived")

	title = next((l[2:].strip() for l in lines if H1_RE.match(l)), Path(filename).stem)
	dm = DATE_IN_NAME_RE.search(filename)
	date = dm.group(0) if dm else "-"

	return {
		"file": filename,
		"status": status_token,
		"evidence": evidence,
		"note": note,
		"archived": archived,
		"title": title,
		"date": date,
	}, errors


def extract_commit_hashes(text: str) -> list[str]:
	seen: list[str] = []
	for m in HASH_RE.finditer(text or ""):
		tok = m.group(0).lower()
		if not any(c in "abcdef" for c in tok):
			continue
		if tok not in seen:
			seen.append(tok)
	return seen


def verify_commit_hashes(hashes: list[str], cwd: Path) -> dict[str, bool]:
	if not hashes:
		return {}
	payload = "\n".join(hashes) + "\n"
	proc = subprocess.run(
		["git", "cat-file", "--batch-check=%(objectname) %(objecttype)"],
		input=payload,
		text=True,
		encoding="utf-8",
		capture_output=True,
		cwd=str(cwd),
	)
	if proc.returncode != 0:
		return {h: False for h in hashes}
	out_lines = proc.stdout.splitlines()
	result: dict[str, bool] = {}
	for idx, h in enumerate(hashes):
		line = out_lines[idx] if idx < len(out_lines) else ""
		parts = line.split()
		result[h] = len(parts) >= 2 and parts[1] == "commit"
	return result


def _cell(value: str) -> str:
	return (value or "-").replace("|", "\\|").replace("\r", " ").replace("\n", " ").strip() or "-"


def render_index(records: list[dict]) -> str:
	counts = Counter(r["status"] for r in records)
	lines = [
		"# Plan Index",
		"",
		"<!-- Generated by tools/scripts/build_plan_index.py from plans/*.md Status headers. Do not edit by hand. -->",
		"Source of truth: the `> Status:` block at the top of each `plans/*.md`. Rebuild with `python tools/scripts/build_plan_index.py`.",
		"",
		"## Summary",
		"",
		"| Status | Count |",
		"| --- | --- |",
	]
	for s in STATUSES:
		lines.append(f"| `{s}` | {counts.get(s, 0)} |")
	lines.append(f"| **Total** | **{len(records)}** |")
	lines.append("")

	open_records = [r for r in records if r["status"] in ("proposed", "in_progress")]
	open_records.sort(key=lambda r: (0 if r["status"] == "proposed" else 1, -_date_num(r["date"]), r["file"]))
	lines += [
		"## Open Plans (proposed and in_progress)",
		"",
		"| Date | Plan | Status | Remaining items / Note |",
		"| --- | --- | --- | --- |",
	]
	for r in open_records:
		lines.append(f"| {r['date']} | [{_cell(r['file'])}](../plans/{r['file']}) | `{r['status']}` | {_cell(r['note'] or r['evidence'])} |")
	lines.append("")

	all_records = sorted(records, key=lambda r: (-_date_num(r["date"]), r["file"]))
	lines += [
		"## All Plans",
		"",
		"| Date | Plan | Status | Evidence | Note / Archived |",
		"| --- | --- | --- | --- | --- |",
	]
	for r in all_records:
		tail_info = r["archived"] if r["status"] == "archived" else r["note"]
		lines.append(
			f"| {r['date']} | [{_cell(r['file'])}](../plans/{r['file']}) | `{r['status']}` | {_cell(r['evidence'])} | {_cell(tail_info)} |"
		)
	return "\n".join(lines) + "\n"


def _date_num(date_str: str) -> int:
	try:
		return int(date_str.replace("-", ""))
	except ValueError:
		return 0


def collect_and_validate(root: Path, skip_git: bool = False) -> tuple[list[dict], list[str]]:
	plans_dir = root / "plans"
	records: list[dict] = []
	errors: list[str] = []

	if not plans_dir.is_dir():
		return [], [f"missing directory: {plans_dir}"]

	for p in sorted(plans_dir.glob("*.md"), key=lambda x: x.name):
		raw = p.read_bytes()
		if b"\r\r" in raw:
			errors.append(f"{p.name}: file contains double carriage returns (\\r\\r)")
		if raw.count(b"\n") != raw.count(b"\r\n"):
			errors.append(f"{p.name}: file must use CRLF line endings")
		text = raw.decode("utf-8-sig")
		rec, errs = parse_header(text, p.name)
		for e in errs:
			errors.append(f"{p.name}: {e}")
		if rec is not None:
			records.append(rec)

	all_hashes: dict[str, list[str]] = {}
	for rec in records:
		for h in extract_commit_hashes(rec["evidence"]):
			all_hashes.setdefault(h, []).append(rec["file"])
	if not skip_git and all_hashes:
		ok_map = verify_commit_hashes(list(all_hashes.keys()), root)
		for h, files in sorted(all_hashes.items()):
			if not ok_map.get(h, False):
				errors.append(f"{files[0]}: Evidence commit hash '{h}' not found as a commit in git (also in {len(files) - 1} other file(s))")

	tracker = root / TRACKER_REL_PATH
	if tracker.exists():
		errors.append(f"{TRACKER_REL_PATH} still exists (must be removed; docs/PlanIndex.md replaces it)")

	return records, errors


def run_check(root: Path, skip_git: bool = False) -> list[str]:
	records, errors = collect_and_validate(root, skip_git=skip_git)
	if records and not errors:
		expected = render_index(records).replace("\n", "\r\n")
		index_path = root / INDEX_REL_PATH
		if not index_path.is_file():
			errors.append(f"missing {INDEX_REL_PATH}; run python tools/scripts/build_plan_index.py")
		else:
			actual = index_path.read_bytes().decode("utf-8")
			if actual.replace("\r\n", "\n") != expected.replace("\r\n", "\n"):
				errors.append(f"{INDEX_REL_PATH} is stale; run python tools/scripts/build_plan_index.py")
	return errors


class _SelfTests(unittest.TestCase):
	def _rec(self, status: str, **kw: object) -> dict:
		base = {"status": status, "evidence": "commit 0bb45934", "note": "", "archived": ""}
		base.update(kw)
		return base

	def test_upsert_idempotent_and_canonical(self) -> None:
		src = "# Title\r\n\r\n> Status: Design only — not implemented\r\n> Extra context line.\r\n\r\n## Body\r\n- Status: old in body\r\n"
		once = upsert_status_block(src, self._rec("implemented", note="n1"))
		twice = upsert_status_block(once, self._rec("implemented", note="n1"))
		self.assertEqual(once, twice)
		self.assertNotIn("\n", once.replace("\r\n", ""))
		rec, errs = parse_header(once, "plan-x-2026-01-01.md")
		self.assertEqual(errs, [])
		self.assertEqual(rec["status"], "implemented")  # type: ignore[index]
		self.assertIn("> 原状态: Design only — not implemented", once)
		self.assertIn("> Extra context line.", once)
		self.assertIn("- Status: old in body", once)
		self.assertIn("> Note: n1\r\n", once)

	def test_legacy_bold_status_relabel_keeps_formatting(self) -> None:
		src = (
			"# Title\r\n\r\n"
			"- **Status**: PRD, not yet implemented\r\n"
			"**Status:** Implemented 2026-12-16\r\n"
			"**Status: ARCHIVED — NOT DOING.** Body stays bold.\r\n"
			"- 状态：待实施\r\n\r\n## Body\r\n"
		)
		out = upsert_status_block(src, self._rec("implemented"))
		self.assertIn("- **原状态**: PRD, not yet implemented", out)
		self.assertIn("**原状态:** Implemented 2026-12-16", out)
		self.assertIn("**原状态: ARCHIVED — NOT DOING.** Body stays bold.", out)
		self.assertIn("- 原状态：待实施", out)

	def test_archived_requires_reason_and_omits_for_others(self) -> None:
		s = upsert_status_block("# T\n\nbody\n", self._rec("archived", archived="2026-12-26 user decision — never doing"))
		self.assertEqual(parse_header(s, "a-2026-01-01.md")[1], [])
		s_bad, errs_bad = parse_header("> Status: archived\r\n> Archived: 2026-12-26 — \r\n", "a.md")
		self.assertTrue(errs_bad)
		_, errs2 = parse_header("> Status: implemented\r\n> Evidence: x\r\n> Archived: 2026-12-26 — no\r\n", "a.md")
		self.assertTrue(any("Archived field is only allowed" in e for e in errs2))

	def test_rules_enforced(self) -> None:
		_, e1 = parse_header("no status here\n", "a.md")
		self.assertTrue(e1)
		_, e2 = parse_header("> Status: done\r\n> Evidence: x\r\n", "a.md")
		self.assertTrue(e2)
		_, e3 = parse_header("> Status: implemented\n\n## X\n> Status: proposed\n", "a.md")
		self.assertTrue(any("multiple canonical" in e for e in e3))
		_, e4 = parse_header("> Status: implemented\n", "a.md")
		self.assertTrue(any("Evidence is required" in e for e in e4))

	def test_hash_extraction_skips_dates(self) -> None:
		h = extract_commit_hashes("commit 0bb45934 and 20261226 and 2026-12-26 and 12345678 and deadbeef")
		self.assertIn("0bb45934", h)
		self.assertIn("deadbeef", h)
		self.assertNotIn("20261226", h)
		self.assertNotIn("12345678", h)


def run_self_test(root: Path) -> int:
	suite = unittest.defaultTestLoader.loadTestsFromTestCase(_SelfTests)
	with tempfile.TemporaryDirectory() as tmp:
		res = unittest.TextTestRunner(verbosity=1, stream=sys.stderr).run(suite)
	return 0 if res.wasSuccessful() else 1


def main() -> int:
	parser = argparse.ArgumentParser(description=__doc__)
	parser.add_argument("--check", action="store_true", help="read-only validation of headers, git hashes and index freshness")
	parser.add_argument("--self-test", action="store_true", help="run unit tests on temporary fixtures without touching repo files")
	args = parser.parse_args()

	if args.self_test:
		return run_self_test(ROOT)

	if args.check:
		errors = run_check(ROOT)
		if errors:
			for e in errors:
				print(f"ERROR: {e}")
			print(f"Plan index check FAILED ({len(errors)} error(s)).")
			return 1
		print(f"Plan index check OK ({len(list((ROOT / 'plans').glob('*.md')))} plans; {INDEX_REL_PATH} up to date; commit hashes verified).")
		return 0

	records, errors = collect_and_validate(ROOT)
	if errors:
		for e in errors:
			print(f"ERROR: {e}")
		print(f"Refusing to write {INDEX_REL_PATH} until {len(errors)} header/hash error(s) are fixed.")
		return 1

	out = render_index(records).replace("\n", "\r\n").encode("utf-8")
	(ROOT / INDEX_REL_PATH).write_bytes(out)
	print(f"Wrote {INDEX_REL_PATH} ({len(records)} plans).")
	return 0


if __name__ == "__main__":
	sys.exit(main())
