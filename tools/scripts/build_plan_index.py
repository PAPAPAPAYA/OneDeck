#!/usr/bin/env python3
# Status: active
# Evidence: AGENTS.md; docs/PlanIndex.md

"""Generate docs/PlanIndex.md and managed '> Regression:' plan lines from plans/*.md headers + docs/regression/ entries.

Single source of truth for plan status is the contiguous blockquote block in each plan's preamble:
	> Status: proposed|in_progress|implemented|archived
	> Evidence: commit 0bb45934; tests ...
	> Note: remaining items (optional)
	> Archived: 2026-12-26 user decision — reason (required iff Status: archived)
	> Regression: 1/2 closed; play-pending: RC-... (MANAGED by this script from entry '> Plan:' links; never hand-edit)

Linkage source of truth is entry-side '> Plan: <plan filename>' in docs/regression/RC-*.md (owned by
tools/scripts/build_regression_index.py). This script depends on build_regression_index one-way; build_regression_index
never imports or edits plan files. Write mode syncs managed '> Regression:' into plans/*.md and rebuilds
docs/RegressionChecklist.md + docs/PlanIndex.md; '--check' verifies everything without writing.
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

sys.path.insert(0, str(Path(__file__).resolve().parent))
import build_regression_index as bri  # noqa: E402

ROOT = Path(__file__).resolve().parents[2]
STATUSES = ("proposed", "in_progress", "implemented", "archived")
STATUS_LINE_RE = re.compile(r"^>\s*Status:\s*(\S+)\s*$")
FIELD_LINE_RE = re.compile(r"^>\s*(Evidence|Note|Archived|Regression):\s*(.*?)\s*$")
LEGACY_STATUS_RE = re.compile(
	r"^(?P<prefix>\s*>?\s*(?:-\s*)?(?:\*\*)?)(?P<label>Status|状态)(?=(?P<close>\*\*)?\s*[:：])",
	re.IGNORECASE,
)
DATE_IN_NAME_RE = re.compile(r"\d{4}-\d{2}-\d{2}")
HASH_RE = re.compile(r"(?<![0-9A-Za-z])[0-9a-fA-F]{7,40}(?![0-9A-Za-z])")
BLOCKQUOTE_FIELD_RE = re.compile(r"^>\s*(Status|Evidence|Note|Archived|Regression)\b")
REGRESSION_MANAGED_RE = re.compile(r"^\d+/\d+ closed(?: \(all linked entries retired\))?(?:; (?:play-pending|editmode-pending|failing): RC-[a-z0-9-]+(?:, RC-[a-z0-9-]+)*)*(?:; retired: \d+)?$")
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
	if record.get("regression", "").strip():
		block.append(f"> Regression: {record['regression'].strip()}")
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
	regression = fields.get("Regression", "")
	if regression and not REGRESSION_MANAGED_RE.match(regression):
		errors.append("'> Regression:' is script-managed (expected '<C>/<A> closed...' or omitted); never hand-write prose here — use '> Note:'")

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
		"regression": regression,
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


def _summary_of(record: dict) -> dict:
	s = record.get("reg_summary")
	return s if isinstance(s, dict) else bri.empty_plan_summary(record.get("file", ""))


def format_regression_cell(summary: dict) -> str:
	if summary["total"] == 0:
		return "-"
	if summary["open"] == 0:
		return f"✅ {summary['closed']}/{summary['active']}"
	parts = []
	if summary["failing"] > 0:
		parts.append(f"fail {summary['failing']}")
	if summary["play_pending"] > 0:
		parts.append(f"Play {summary['play_pending']}")
	if summary["editmode_pending"] > 0:
		parts.append(f"EditMode {summary['editmode_pending']}")
	breakdown = ", ".join(parts)
	if summary["failing"] > 0:
		return f"🔴 {summary['closed']}/{summary['active']} ({breakdown})"
	if summary["editmode_pending"] > 0:
		return f"🟠 {summary['closed']}/{summary['active']} ({breakdown})"
	return f"🟡 {summary['closed']}/{summary['active']} ({breakdown})"


def _status_sort_rank(status: str) -> int:
	return {"implemented": 0, "in_progress": 1, "proposed": 2, "archived": 3}.get(status, 4)


def render_index(records: list[dict]) -> str:
	counts = Counter(r["status"] for r in records)
	summaries = [_summary_of(r) for r in records]
	total_closed = sum(s["closed"] for s in summaries)
	total_open = sum(s["open"] for s in summaries)
	lines = [
		"# Plan Index",
		"",
		"<!-- Generated by tools/scripts/build_plan_index.py from plans/*.md Status headers and docs/regression/ '> Plan:' links. Do not edit by hand. -->",
		"Source of truth: `> Status:` in `plans/*.md` (code status) and `> Plan:` in `docs/regression/RC-*.md` (regression linkage). `> Regression:` in plans is script-managed. Rebuild with `python tools/scripts/build_plan_index.py`.",
		"",
		"## Summary",
		"",
		"| Status | Count |",
		"| --- | --- |",
	]
	for s in STATUSES:
		lines.append(f"| `{s}` | {counts.get(s, 0)} |")
	lines.append(f"| **Total** | **{len(records)}** |")
	lines += [
		"",
		f"Regression closure across linked entries: **{total_closed} closed / {total_open} open** ({sum(1 for s in summaries if s['open'] > 0)} plan(s) with unclosed items; `implemented` = code landed, NOT Play-verified).",
		"",
	]

	closure_records = [r for r in records if _summary_of(r)["open"] > 0]
	closure_records.sort(key=lambda r: (_status_sort_rank(r["status"]), _summary_of(r)["oldest_open_fixed"] or "9999", r["file"]))
	lines += [
		"## Needs Regression Closure",
		"",
		"Every plan (regardless of code `Status`) that still owns unclosed active regression entries (`Play != pass` or `EditMode == fail`; retired `superseded`/`obsolete` entries do not count). `Closed` + `Fail` + `Only Play left` + `EditMode not ready` = active entry count (the three open buckets are mutually exclusive).",
		"",
	]
	if closure_records:
		lines += [
			"| Plan | Status | Closed | Fail | Only Play left | EditMode not ready | Unclosed | Oldest open Fixed |",
			"| --- | --- | --- | --- | --- | --- | --- | --- |",
		]
		for r in closure_records:
			s = _summary_of(r)
			st_label = f"`{r['status']}`"
			if r["status"] == "archived" and "regression-waived" in r["archived"].lower():
				st_label += " (regression-waived)"
			lines.append(
				f"| [{_cell(r['file'])}](../plans/{r['file']}) | {st_label} | {s['closed']}/{s['active']} | {s['failing']} | {s['play_pending']} | {s['editmode_pending']} | {s['open']} | {s['oldest_open_fixed'] or '-'} |"
			)
	else:
		lines.append("None — no unclosed linked regression items.")
	lines.append("")

	open_records = [r for r in records if r["status"] in ("proposed", "in_progress")]
	open_records.sort(key=lambda r: (0 if r["status"] == "proposed" else 1, -_date_num(r["date"]), r["file"]))
	lines += [
		"## Open Plans (proposed and in_progress)",
		"",
		"| Date | Plan | Status | Regression | Remaining items / Note |",
		"| --- | --- | --- | --- | --- |",
	]
	for r in open_records:
		lines.append(
			f"| {r['date']} | [{_cell(r['file'])}](../plans/{r['file']}) | `{r['status']}` | {format_regression_cell(_summary_of(r))} | {_cell(r['note'] or r['evidence'])} |"
		)
	lines.append("")

	all_records = sorted(records, key=lambda r: (-_date_num(r["date"]), r["file"]))
	lines += [
		"## All Plans",
		"",
		"| Date | Plan | Status | Regression | Evidence | Note / Archived |",
		"| --- | --- | --- | --- | --- | --- |",
	]
	for r in all_records:
		tail_info = r["archived"] if r["status"] == "archived" else r["note"]
		lines.append(
			f"| {r['date']} | [{_cell(r['file'])}](../plans/{r['file']}) | `{r['status']}` | {format_regression_cell(_summary_of(r))} | {_cell(r['evidence'])} | {_cell(tail_info)} |"
		)
	return "\n".join(lines) + "\n"


def _date_num(date_str: str) -> int:
	try:
		return int(date_str.replace("-", ""))
	except ValueError:
		return 0


def collect_plan_headers(root: Path) -> tuple[list[dict], list[str]]:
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
	return records, errors


def load_regression_entries(root: Path, skip_git: bool = False) -> tuple[list[dict], list[str]]:
	if not (root / bri.ENTRIES_REL_DIR).is_dir():
		return [], []
	entries, errs = bri.collect_and_validate(root, skip_git=skip_git)
	return entries, [f"regression: {e}" for e in errs]


def sync_plan_regression_lines(root: Path, skip_git: bool = False) -> tuple[int, list[str]]:
	"""Write managed '> Regression:' into plans/*.md (only when changed) and refresh RegressionChecklist.md.

	Does NOT require plans' existing '> Regression:' to be fresh (that is what this sync fixes). Refuses to
	write anything if headers or regression entries are invalid.
	"""
	records, errors = collect_plan_headers(root)
	if errors:
		return 0, errors
	reg_entries, reg_errors = load_regression_entries(root, skip_git=skip_git)
	if reg_errors:
		return 0, reg_errors

	changed = 0
	if (root / bri.ENTRIES_REL_DIR).is_dir():
		idx_bytes = bri._crlf_bytes(bri.render_index(reg_entries))
		idx_path = root / bri.INDEX_REL_PATH
		if not idx_path.is_file() or idx_path.read_bytes() != idx_bytes:
			idx_path.parent.mkdir(parents=True, exist_ok=True)
			idx_path.write_bytes(idx_bytes)

	for rec in records:
		p = root / "plans" / rec["file"]
		raw = p.read_bytes()
		bom = raw.startswith(b"\xef\xbb\xbf")
		text = raw.decode("utf-8-sig" if bom else "utf-8")
		summary = bri.summarize_plan_entries(rec["file"], reg_entries)
		updated_text = upsert_status_block(text, {**rec, "regression": summary["text"]})
		updated_bytes = updated_text.encode("utf-8-sig" if bom else "utf-8")
		if updated_bytes != raw:
			p.write_bytes(updated_bytes)
			changed += 1
	return changed, []


def collect_and_validate(root: Path, skip_git: bool = False) -> tuple[list[dict], list[str]]:
	records, errors = collect_plan_headers(root)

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

	reg_entries, reg_errors = load_regression_entries(root, skip_git=skip_git)
	errors.extend(reg_errors)
	for rec in records:
		summary = bri.summarize_plan_entries(rec["file"], reg_entries)
		rec["reg_summary"] = summary
		expected_reg = summary["text"]
		if rec.get("regression", "") != expected_reg:
			errors.append(
				f"{rec['file']}: '> Regression:' is stale or hand-edited (expected '{expected_reg or '<omit>'}', found '{rec.get('regression', '')}'); run python tools/scripts/build_plan_index.py"
			)
		if rec["status"] == "archived" and summary["open"] > 0 and "regression-waived" not in rec["archived"].lower():
			errors.append(
				f"{rec['file']}: archived plan has {summary['open']} unclosed regression item(s); close them or add 'regression-waived' to the Archived reason (also list why)"
			)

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
		bri_idx = root / bri.INDEX_REL_PATH
		if (root / bri.ENTRIES_REL_DIR).is_dir() and bri_idx.is_file():
			reg_entries, _ = load_regression_entries(root, skip_git=skip_git)
			exp_reg_idx = bri._crlf_bytes(bri.render_index(reg_entries)).decode("utf-8")
			if bri_idx.read_bytes().decode("utf-8").replace("\r\n", "\n") != exp_reg_idx.replace("\r\n", "\n"):
				errors.append(f"{bri.INDEX_REL_PATH} is stale; run python tools/scripts/build_regression_index.py")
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


	def test_regression_managed_line_and_prose_rejected(self) -> None:
		reg_text = "1/2 closed; play-pending: RC-20261227-abc"
		out = upsert_status_block("# T\n\n## Body\n", self._rec("implemented", regression=reg_text))
		rec, errs = parse_header(out, "plan-x-2026-01-01.md")
		self.assertEqual(errs, [])
		self.assertEqual(rec["regression"], reg_text)  # type: ignore[index]
		self.assertEqual(upsert_status_block(out, self._rec("implemented", regression=reg_text)), out)
		self.assertLess(out.index("> Evidence:"), out.index("> Regression:"))
		_, errs2 = parse_header("> Status: implemented\n> Evidence: x\n> Regression: rows 10 pending\n", "a.md")
		self.assertTrue(any("script-managed" in e for e in errs2))

	def test_render_index_regression_column_and_closure_section(self) -> None:
		r_closed = self._rec("implemented", file="plan-b-2026-01-01.md", date="2026-01-01", title="B",
			reg_summary=bri.empty_plan_summary("plan-b-2026-01-01.md"))
		s_open = bri.empty_plan_summary("plan-a-2026-01-02.md")
		s_open.update({"total": 2, "active": 2, "closed": 1, "open": 1, "editmode_pass": 2, "play_owed": 1, "play_pending": 1, "oldest_open_fixed": "2026-01-05", "text": "1/2 closed; play-pending: RC-x"})
		r_open = self._rec("implemented", file="plan-a-2026-01-02.md", date="2026-01-02", title="A", reg_summary=s_open)
		r_prop = self._rec("proposed", file="plan-c-2026-01-03.md", date="2026-01-03", title="C")
		out = render_index([r_closed, r_open, r_prop])
		self.assertIn("| Date | Plan | Status | Regression |", out)
		self.assertIn("## Needs Regression Closure", out)
		sec = out[out.index("## Needs Regression Closure"):out.index("## Open Plans")]
		self.assertIn("plan-a-2026-01-02.md", sec)
		self.assertNotIn("plan-b-2026-01-01.md", sec)
		self.assertIn("🟡 1/2 (Play 1)", out)
		mixed = {"total": 4, "active": 4, "closed": 1, "open": 3, "failing": 1, "play_pending": 1, "editmode_pending": 1}
		self.assertEqual(format_regression_cell(mixed), "🔴 1/4 (fail 1, Play 1, EditMode 1)")
		closed_summary = {**bri.empty_plan_summary("x"), "total": 1, "active": 1, "closed": 1, "retired": 2}
		self.assertEqual(format_regression_cell(closed_summary), "✅ 1/1")
		reg_retired = bri.format_plan_regression(closed_summary)
		self.assertRegex(reg_retired, REGRESSION_MANAGED_RE)
		self.assertRegex("0/0 closed (all linked entries retired); retired: 1", REGRESSION_MANAGED_RE)
		self.assertRegex("2/3 closed; play-pending: RC-20261227-a, RC-20261227-b; editmode-pending: RC-20261227-c; failing: RC-20261227-d; retired: 4", REGRESSION_MANAGED_RE)
		self.assertEqual(format_regression_cell(bri.empty_plan_summary("none")), "-")

	def test_sync_archive_gate_and_stale_detection_on_temp_repo(self) -> None:
		with tempfile.TemporaryDirectory() as tmp:
			root = Path(tmp)
			(root / "plans").mkdir()
			(root / bri.ENTRIES_REL_DIR).mkdir(parents=True)
			plan_name = "plan-demo-2026-12-20.md"
			plan_text = "# Demo\n\n> Status: implemented\n> Evidence: local tests\n\nBody\n"
			(root / "plans" / plan_name).write_bytes(plan_text.replace("\n", "\r\n").encode("utf-8"))
			bri.scaffold_entry(root, "demo", "Demo regression", plan_name, "manual", "visual", "T1", "2026-12-20")
			# Before sync: stale (missing '> Regression:').
			_, errs_before = collect_and_validate(root, skip_git=True)
			self.assertTrue(any("stale or hand-edited" in e for e in errs_before))
			# Write mode syncs; second sync is idempotent (0 files changed).
			changed, serrs = sync_plan_regression_lines(root, skip_git=True)
			self.assertEqual(serrs, [])
			self.assertEqual(changed, 1)
			self.assertTrue((root / bri.INDEX_REL_PATH).is_file())
			changed2, _ = sync_plan_regression_lines(root, skip_git=True)
			self.assertEqual(changed2, 0)
			recs, errs_after = collect_and_validate(root, skip_git=True)
			self.assertEqual(errs_after, [])
			self.assertEqual(recs[0]["reg_summary"]["open"], 1)
			self.assertIn("0/1 closed", recs[0]["regression"])
			(root / INDEX_REL_PATH).write_bytes(render_index(recs).replace("\n", "\r\n").encode("utf-8"))
			self.assertEqual(run_check(root, skip_git=True), [])
			# Archive gate blocks archiving with open regression unless regression-waived.
			p_text = (root / "plans" / plan_name).read_text(encoding="utf-8")
			arch_text = p_text.replace("> Status: implemented", "> Status: archived").replace("> Evidence: local tests", "> Archived: 2026-12-27 superseded by newer page")
			(root / "plans" / plan_name).write_bytes(arch_text.replace("\n", "\r\n").encode("utf-8"))
			_, errs_arch = collect_and_validate(root, skip_git=True)
			self.assertTrue(any("regression-waived" in e for e in errs_arch))
			waived_text = arch_text.replace("superseded by newer page", "superseded by newer page (regression-waived: legacy visual covered by new suite)")
			(root / "plans" / plan_name).write_bytes(waived_text.replace("\n", "\r\n").encode("utf-8"))
			# Waived header still needs '> Regression:' matching (unchanged text, so still fresh).
			_, errs_waived = collect_and_validate(root, skip_git=True)
			self.assertEqual(errs_waived, [])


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

	changed, sync_errors = sync_plan_regression_lines(ROOT)
	if sync_errors:
		for e in sync_errors:
			print(f"ERROR: {e}")
		print("Refusing to sync plan Regression headers until errors above are fixed.")
		return 1

	records, errors = collect_and_validate(ROOT)
	if errors:
		for e in errors:
			print(f"ERROR: {e}")
		print(f"Refusing to write {INDEX_REL_PATH} until {len(errors)} header/hash/reconciliation error(s) are fixed.")
		return 1

	out = render_index(records).replace("\n", "\r\n").encode("utf-8")
	idx_path = ROOT / INDEX_REL_PATH
	if not idx_path.is_file() or idx_path.read_bytes() != out:
		idx_path.write_bytes(out)
	print(f"Wrote {INDEX_REL_PATH} ({len(records)} plans; synced '> Regression:' in {changed} plan file(s)).")
	return 0


if __name__ == "__main__":
	sys.exit(main())
