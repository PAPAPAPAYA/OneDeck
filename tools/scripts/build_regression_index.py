#!/usr/bin/env python3
# Status: active
# Evidence: AGENTS.md; docs/RegressionTracking.md; docs/RegressionChecklist.md
# Note: Source of truth is docs/regression/RC-*.md; docs/RegressionChecklist.md is generated read-only.

"""Generate docs/RegressionChecklist.md from docs/regression/RC-*.md entries and validate them.

Single source of truth is one Markdown file per regression scenario under docs/regression/.
Its contiguous blockquote block under the H1 holds machine-managed fields:

	> Status: active|superseded|obsolete
	> Title: one-line scenario summary
	> Plan: plan-xxx-YYYY-MM-DD.md | prd-xxx-YYYY-MM-DD.md | none
	> Category: visual|ui|animation|audio|gameplay
	> EditMode: pass|fail|not-run|n/a|unknown
	> Play: pending|pass|fail|n/a
	> PlayTier: T1|T2
	> VerifyMode: auto|manual
	> Fixed: YYYY-MM-DD
	> Legacy: none | <legacy integer> | <legacy integer> (L<legacy file line>)

Play and LastVerified are recomputed from the append-only '## Play Evidence' section by
tools/scripts/collect_play_evidence.py. Run this script after entry or evidence edits, then
run tools/scripts/build_plan_index.py so plan headers and docs/PlanIndex.md stay in sync.
"""

from __future__ import annotations

import argparse
import datetime as dt
import re
import sys
import tempfile
import unittest
from collections import Counter, defaultdict
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]

ENTRY_STATUS = ("active", "superseded", "obsolete")
CATEGORY = ("visual", "ui", "animation", "audio", "gameplay")
EDIT_MODE = ("pass", "fail", "not-run", "n/a", "unknown")
PLAY = ("pending", "pass", "fail", "n/a")
PLAY_TIER = ("T1", "T2")
TIER_RANK = {"T1": 3, "T2": 2, "T3": 1}
VERIFY_MODE = ("auto", "manual")

REQUIRED_FIELDS = ("Status", "Title", "Plan", "Category", "EditMode", "Play", "PlayTier", "VerifyMode", "Fixed")
HEADER_ORDER = (
	"Status",
	"Title",
	"Plan",
	"Category",
	"EditMode",
	"Play",
	"PlayTier",
	"VerifyMode",
	"Fixed",
	"Legacy",
	"Tests",
	"LastVerified",
	"Superseded-By",
	"Obsolete",
	"Note",
)
OPTIONAL_FIELDS = tuple(k for k in HEADER_ORDER if k not in REQUIRED_FIELDS and k != "Legacy")

ENTRIES_REL_DIR = "docs/regression"
INDEX_REL_PATH = "docs/RegressionChecklist.md"
HTML_TWIN_REL_PATH = "docs/RegressionChecklist.html"

ENTRY_STEM_RE = re.compile(r"^RC-\d{8}-[a-z0-9][a-z0-9-]*$")
FIELD_LINE_RE = re.compile(r"^>\s*([A-Za-z][A-Za-z0-9-]*):\s*(.*?)\s*$")
BLOCKQUOTE_LINE_RE = re.compile(r"^>\s?(.*)$")
H1_RE = re.compile(r"^#\s+.+")
H2_RE = re.compile(r"^##\s+(.+?)\s*$")
LEGACY_FIELD_RE = re.compile(r"^(?:none|\d+(?: \(L\d+\))?)$")
LEGACY_ID_NUM_RE = re.compile(r"^(\d+)")
DATE_RE = re.compile(r"^\d{4}-\d{2}-\d{2}$")
SUPERSEDED_PREFIX_RE = re.compile(r"^RC-[a-z0-9-]+$")
EVIDENCE_RE = re.compile(
	r"^-\s+(\d{4}-\d{2}-\d{2})\s*\|\s*session=([^\s|]+)\s*\|\s*kind=(auto|manual|trigger)\s*\|\s*tier=(T1|T2|T3)\s*\|\s*result=(pass|fail|pending|trigger)\s*\|\s*(.*?)\s*$"
)
BASELINE_RE = re.compile(r"^<!--\s*regression-baseline:\s*play=(pending|pass|fail|n/a)\s+last=(\d{4}-\d{2}-\d{2}|)\s*-->$")
PROBE_SCALAR_KEYS = ("Trigger", "Window", "Cooldown", "Pre", "Stim", "Obs", "Sig", "Neg", "Cost", "ScenarioProbe")
PROBE_LINE_RE = re.compile(r"^-\s+([A-Za-z]+):\s*(.*?)\s*$")
SCENARIO_PROBE_RE = re.compile(r"^[a-z0-9_.:-]+$")
KNOWN_TRIGGERS = (
	"shop.enter", "shop.reroll", "shop.buy", "shop.sell", "shop.hover_card",
	"phase.to_combat", "phase.to_result", "phase.transition_active",
	"combat.reveal", "settle.enter", "settle.reveal_dim", "ui.opponent_select",
)
KNOWN_ASSERT_TOKENS = (
	"log_free", "input_gate_released", "frame_count_advances",
	"shelf_clearance", "shelf_on_screen", "utility_panel_scale_uniform",
	"settle_dim_consistent",
)


def _normalize_lf(text: str) -> str:
	return text.replace("\r\n", "\n").replace("\r", "\n")


def _to_crlf(text_lf: str) -> str:
	return _normalize_lf(text_lf).rstrip("\n") + "\n"


def _crlf_bytes(text_lf: str) -> bytes:
	return _to_crlf(text_lf).replace("\n", "\r\n").encode("utf-8")


def _cell(value: str) -> str:
	return (value or "-").replace("|", "\\|").replace("\r", " ").replace("\n", " ").strip() or "-"


def _plan_cell(plan_value: str) -> str:
	if not plan_value or plan_value == "none":
		return "none"
	return f"[{_cell(plan_value)}](../plans/{plan_value})"


def _valid_iso_date(value: str) -> bool:
	if not DATE_RE.match(value or ""):
		return False
	try:
		dt.date.fromisoformat(value)
		return True
	except ValueError:
		return False


def _is_fence(line: str) -> bool:
	t = line.lstrip(" \t")
	return t.startswith("```") or t.startswith("~~~")


def locate_header_block(lines: list[str]) -> tuple[int, int] | None:
	"""Return inclusive [start, end] 0-based indices of the contiguous header blockquote."""
	h1_idx = next((i for i, l in enumerate(lines) if H1_RE.match(l)), None)
	if h1_idx is None:
		return None
	start = h1_idx + 1
	while start < len(lines) and not lines[start].strip():
		start += 1
	if start >= len(lines) or not lines[start].lstrip().startswith(">"):
		return None
	end = start
	while end + 1 < len(lines) and lines[end + 1].lstrip().startswith(">"):
		end += 1
	return start, end


def render_header_block(fields: dict[str, str]) -> list[str]:
	out: list[str] = []
	for key in HEADER_ORDER:
		val = (fields.get(key) or "").strip()
		if key in REQUIRED_FIELDS or key == "Legacy":
			if val:
				out.append(f"> {key}: {val}")
		elif val:
			out.append(f"> {key}: {val}")
	return out


def set_header_fields(text: str, updates: dict[str, str]) -> str:
	"""Surgically rewrite only the canonical header blockquote in canonical field order."""
	lines_lf = _normalize_lf(text).split("\n")
	span = locate_header_block(lines_lf)
	if span is None:
		raise ValueError("entry has no contiguous header blockquote under H1")
	start, end = span
	fields: dict[str, str] = {}
	for l in lines_lf[start:end + 1]:
		m = FIELD_LINE_RE.match(l)
		if m:
			fields[m.group(1)] = m.group(2)
	for k, v in updates.items():
		if k not in HEADER_ORDER:
			raise ValueError(f"unsupported header field: {k}")
		fields[k] = (v or "").strip()
	new_block = render_header_block(fields)
	merged = lines_lf[:start] + new_block + lines_lf[end + 1:]
	return _to_crlf("\n".join(merged)).replace("\n", "\r\n")


def extract_sections(lines_lf: list[str], start_idx: int) -> dict[str, list[str]]:
	sections: dict[str, list[str]] = {}
	current: str | None = None
	in_fence = False
	for line in lines_lf[start_idx:]:
		if _is_fence(line):
			in_fence = not in_fence
		if not in_fence:
			m = H2_RE.match(line)
			if m:
				current = m.group(1)
				sections.setdefault(current, [])
				continue
		if current is not None:
			sections[current].append(line)
	return sections


def parse_probe_section(lines: list[str] | None) -> dict:
	probe: dict = {"asserts": []}
	for raw in lines or []:
		m = PROBE_LINE_RE.match(raw)
		if not m:
			continue
		key, val = m.group(1), m.group(2)
		if key == "Assert":
			probe["asserts"].append(val)
		elif key in PROBE_SCALAR_KEYS:
			probe[key] = val
	return probe


def parse_evidence_lines(lines: list[str] | None) -> list[dict]:
	records: list[dict] = []
	for raw in lines or []:
		m = EVIDENCE_RE.match(raw)
		if m:
			records.append({
				"date": m.group(1),
				"session": m.group(2),
				"kind": m.group(3),
				"tier": m.group(4),
				"result": m.group(5),
				"detail": m.group(6),
			})
	return records


def parse_baseline(lines: list[str] | None) -> tuple[str, str] | None:
	for raw in lines or []:
		m = BASELINE_RE.match(raw.strip())
		if m:
			return m.group(1), m.group(2)
	return None


def is_decisive_evidence(rec: dict, fields: dict[str, str]) -> bool:
	kind, result, tier = rec["kind"], rec["result"], rec["tier"]
	if TIER_RANK.get(tier, 0) < TIER_RANK.get(fields["PlayTier"], 3):
		return False
	if kind == "manual":
		return result in ("pass", "fail", "pending")
	if kind == "auto" and fields["VerifyMode"] == "auto" and result in ("pass", "fail"):
		return True
	return False


def compute_play_fields(fields: dict[str, str], evidence: list[dict], baseline: tuple[str, str] | None) -> tuple[str, str]:
	decisive = [r for r in evidence if is_decisive_evidence(r, fields)]
	if decisive:
		last = decisive[-1]
		return last["result"], last["date"]
	if baseline is not None:
		return baseline[0], baseline[1]
	return fields["Play"], fields.get("LastVerified", "")


def format_evidence_record(rec: dict) -> str:
	detail = " ".join((rec.get("detail") or "").split()) or "recorded"
	return (
		f"- {rec['date']} | session={rec['session']} | kind={rec['kind']} | tier={rec['tier']} | "
		f"result={rec['result']} | {detail}"
	)


def apply_evidence_state(text: str, evidence: list[dict], baseline: tuple[str, str] | None) -> str:
	"""Rewrite '## Play Evidence' and sync Play/LastVerified from evidence + baseline."""
	lines_lf = _normalize_lf(text).rstrip("\n").split("\n")
	ev_start = next((i for i, l in enumerate(lines_lf) if H2_RE.match(l) and H2_RE.match(l).group(1) == "Play Evidence"), None)
	base_play, base_last = baseline if baseline is not None else ("pending", "")
	block_lines = [f"<!-- regression-baseline: play={base_play} last={base_last} -->"]
	block_lines.extend(format_evidence_record(r) for r in evidence)
	if ev_start is None:
		new_lines = lines_lf + ["", "## Play Evidence", ""] + block_lines
	else:
		ev_end = len(lines_lf)
		for j in range(ev_start + 1, len(lines_lf)):
			if H2_RE.match(lines_lf[j]) or H1_RE.match(lines_lf[j]):
				ev_end = j
				break
		tail = lines_lf[ev_end:]
		sep = [""] if tail and tail[0].strip() else []
		tail_trimmed = list(tail)
		while tail_trimmed and not tail_trimmed[0].strip():
			tail_trimmed.pop(0)
		new_lines = lines_lf[:ev_start + 1] + [""] + block_lines + (["", *tail_trimmed] if tail_trimmed else [])

	merged = "\n".join(new_lines)
	tmp_fields: dict[str, str] = {}
	span = locate_header_block(new_lines)
	if span is None:
		raise ValueError("entry has no contiguous header blockquote under H1")
	for l in new_lines[span[0]:span[1] + 1]:
		m = FIELD_LINE_RE.match(l)
		if m:
			tmp_fields[m.group(1)] = m.group(2)
	play, last_v = compute_play_fields(tmp_fields, evidence, baseline)
	return set_header_fields(merged, {"Play": play, "LastVerified": last_v})


def compute_awaiting_eye(fields: dict[str, str], evidence: list[dict]) -> list[dict]:
	"""Manual items with T1/T2 trigger evidence newer than their latest manual pass/fail verdict.

	Triggers below the entry's PlayTier do not close or promote an item, and are reported only
	as informational context by callers. Only triggers at or above PlayTier are listed here.
	"""
	if fields["Status"] != "active" or fields["VerifyMode"] != "manual":
		return []
	if fields.get("Play") not in ("pending", "fail"):
		return []
	min_rank = TIER_RANK.get(fields["PlayTier"], 3)
	last_verdict_idx = -1
	for idx, rec in enumerate(evidence):
		if rec["kind"] == "manual" and rec["result"] in ("pass", "fail", "pending") and TIER_RANK.get(rec["tier"], 0) >= min_rank:
			last_verdict_idx = idx
	pending: dict[str, dict] = {}
	for rec in evidence[last_verdict_idx + 1:]:
		if rec["kind"] != "trigger" or rec["result"] != "trigger":
			continue
		if TIER_RANK.get(rec["tier"], 0) < min_rank:
			continue
		bucket = pending.setdefault(rec["session"], {"session": rec["session"], "count": 0, "last_date": rec["date"], "details": []})
		bucket["count"] += 1
		bucket["last_date"] = rec["date"]
		if rec["detail"] and rec["detail"] not in bucket["details"]:
			bucket["details"].append(rec["detail"])
	return [pending[k] for k in sorted(pending.keys())]


def empty_plan_summary(plan_filename: str = "") -> dict:
	return {
		"plan": plan_filename,
		"total": 0,
		"active": 0,
		"retired": 0,
		"closed": 0,
		"open": 0,
		"editmode_pass": 0,
		"play_owed": 0,
		"play_pending": 0,
		"editmode_pending": 0,
		"failing": 0,
		"pass": 0,
		"pending": 0,
		"fail": 0,
		"na": 0,
		"closed_ids": [],
		"play_pending_ids": [],
		"editmode_pending_ids": [],
		"failing_ids": [],
		"open_items": [],
		"oldest_open_fixed": "",
		"text": "",
	}


def format_plan_regression(summary: dict) -> str:
	"""Canonical single-line value after '> Regression: ' ('' means omit the line; managed by build_plan_index.py)."""
	if summary["total"] == 0:
		return ""
	s = f"{summary['closed']}/{summary['active']} closed"
	if summary["active"] > 0:
		if summary["play_pending_ids"]:
			s += "; play-pending: " + ", ".join(summary["play_pending_ids"])
		if summary["editmode_pending_ids"]:
			s += "; editmode-pending: " + ", ".join(summary["editmode_pending_ids"])
		if summary["failing_ids"]:
			s += "; failing: " + ", ".join(summary["failing_ids"])
	else:
		s += " (all linked entries retired)"
	if summary["retired"]:
		s += f"; retired: {summary['retired']}"
	return s


def summarize_plan_entries(plan_filename: str, entries: list[dict]) -> dict:
	"""Derive closure per plan: active entry closed iff Play == pass and EditMode != fail."""
	linked = [e for e in entries if e["fields"].get("Plan", "none") == plan_filename]
	active = [e for e in linked if e["fields"]["Status"] == "active"]
	retired = len(linked) - len(active)
	closed_items = []
	failing_items = []
	play_pending_items = []
	editmode_pending_items = []
	for e in active:
		f = e["fields"]
		em = f.get("EditMode", "unknown")
		em_ok = em in ("pass", "n/a")
		play = f.get("Play", "pending")
		if play == "pass" and em != "fail":
			closed_items.append(e)
		elif play == "fail" or em == "fail":
			failing_items.append(e)
		elif em_ok:
			play_pending_items.append(e)
		else:
			editmode_pending_items.append(e)
	open_items = sorted(failing_items + play_pending_items + editmode_pending_items, key=lambda e: (e["fields"].get("Fixed", ""), e["id"]))
	s = empty_plan_summary(plan_filename)
	s.update({
		"total": len(linked),
		"active": len(active),
		"retired": retired,
		"closed": len(closed_items),
		"open": len(open_items),
		"editmode_pass": sum(1 for e in active if e["fields"].get("EditMode") in ("pass", "n/a")),
		"play_owed": sum(1 for e in active if e["fields"].get("Play") in ("pending", "fail")),
		"play_pending": len(play_pending_items),
		"editmode_pending": len(editmode_pending_items),
		"failing": len(failing_items),
		"pass": sum(1 for e in active if e["fields"]["Play"] == "pass"),
		"pending": sum(1 for e in active if e["fields"]["Play"] == "pending"),
		"fail": sum(1 for e in active if e["fields"]["Play"] == "fail"),
		"na": sum(1 for e in active if e["fields"]["Play"] == "n/a"),
		"closed_ids": sorted(e["id"] for e in closed_items),
		"play_pending_ids": sorted(e["id"] for e in play_pending_items),
		"editmode_pending_ids": sorted(e["id"] for e in editmode_pending_items),
		"failing_ids": sorted(e["id"] for e in failing_items),
		"open_items": open_items,
		"oldest_open_fixed": min((e["fields"].get("Fixed", "") for e in open_items if e["fields"].get("Fixed")), default=""),
	})
	s["text"] = format_plan_regression(s)
	return s


def collect_plan_summaries(root: Path, entries: list[dict]) -> dict[str, dict]:
	plan_names = sorted({e["fields"]["Plan"] for e in entries if e["fields"].get("Plan", "none") != "none"})
	return {name: summarize_plan_entries(name, entries) for name in plan_names}


def validate_entry(entry: dict, root: Path, all_ids: set[str]) -> list[str]:
	errors: list[str] = []
	rel = entry["rel_path"]
	fields = entry["fields"]
	raw_bytes = entry["raw_bytes"]

	if b"\r\r" in raw_bytes:
		errors.append(f"{rel}: contains double carriage returns")
	if raw_bytes.count(b"\n") != raw_bytes.count(b"\r\n"):
		errors.append(f"{rel}: file must use CRLF line endings")
	if not ENTRY_STEM_RE.match(entry["id"]):
		errors.append(f"{rel}: filename stem must match RC-YYYYMMDD-<slug> (lowercase ascii slug)")

	for key in REQUIRED_FIELDS:
		if not fields.get(key, "").strip():
			errors.append(f"{rel}: missing required '> {key}:' field")

	span = locate_header_block(entry["lines_lf"])
	if span is None:
		errors.append(f"{rel}: missing contiguous blockquote header block under H1")
	else:
		for l in entry["lines_lf"][span[0]:span[1] + 1]:
			if not FIELD_LINE_RE.match(l):
				errors.append(f"{rel}: non-field line inside header blockquote: {l!r}")
	for key in entry["duplicate_fields"]:
		errors.append(f"{rel}: duplicate header field '{key}:'")
	for key in fields:
		if key not in HEADER_ORDER:
			errors.append(f"{rel}: unknown header field '{key}:'")

	status = fields.get("Status", "")
	if status and status not in ENTRY_STATUS:
		errors.append(f"{rel}: invalid Status '{status}' (allowed: {', '.join(ENTRY_STATUS)})")
	if fields.get("Category") and fields["Category"] not in CATEGORY:
		errors.append(f"{rel}: invalid Category '{fields['Category']}'")
	if fields.get("EditMode") and fields["EditMode"] not in EDIT_MODE:
		errors.append(f"{rel}: invalid EditMode '{fields['EditMode']}'")
	if fields.get("Play") and fields["Play"] not in PLAY:
		errors.append(f"{rel}: invalid Play '{fields['Play']}'")
	if fields.get("PlayTier") and fields["PlayTier"] not in PLAY_TIER:
		errors.append(f"{rel}: invalid PlayTier '{fields['PlayTier']}'")
	if fields.get("VerifyMode") and fields["VerifyMode"] not in VERIFY_MODE:
		errors.append(f"{rel}: invalid VerifyMode '{fields['VerifyMode']}'")

	plan_val = fields.get("Plan", "")
	if plan_val and plan_val != "none":
		if "/" in plan_val or "\\" in plan_val or not plan_val.endswith(".md") or not (root / "plans" / plan_val).is_file():
			errors.append(f"{rel}: Plan '{plan_val}' is not an existing .md file in plans/ (use filename only or 'none')")

	fixed = fields.get("Fixed", "")
	if fixed and not _valid_iso_date(fixed):
		errors.append(f"{rel}: Fixed '{fixed}' must be a valid YYYY-MM-DD date")
	last_v = fields.get("LastVerified", "")
	if last_v and not _valid_iso_date(last_v):
		errors.append(f"{rel}: LastVerified '{last_v}' must be empty or a valid YYYY-MM-DD date")

	legacy = fields.get("Legacy", "none")
	if not LEGACY_FIELD_RE.match(legacy):
		errors.append(f"{rel}: Legacy '{legacy}' must be 'none', '<int>' or '<int> (L<line>)'")

	sup_by = fields.get("Superseded-By", "")
	obsolete = fields.get("Obsolete", "")
	if status == "superseded":
		if not sup_by:
			errors.append(f"{rel}: Status superseded requires '> Superseded-By: <entry-id>'")
		else:
			sup_id = sup_by[:-3] if sup_by.endswith(".md") else sup_by
			if not SUPERSEDED_PREFIX_RE.match(sup_id) or sup_id not in all_ids:
				errors.append(f"{rel}: Superseded-By '{sup_by}' does not match an existing RC-... entry ID")
			elif sup_id == entry["id"]:
				errors.append(f"{rel}: Superseded-By cannot point to itself")
	elif sup_by:
		errors.append(f"{rel}: Superseded-By is only allowed when Status is superseded")

	if status == "obsolete":
		m = re.match(r"^(\d{4}-\d{2}-\d{2})\s+(\S.*)$", obsolete)
		if not m or not _valid_iso_date(m.group(1)):
			errors.append(f"{rel}: Status obsolete requires '> Obsolete: YYYY-MM-DD <non-empty reason>'")
	elif obsolete:
		errors.append(f"{rel}: Obsolete field is only allowed when Status is obsolete")

	for sec_name in ("Scenario", "Verify"):
		body = "\n".join(entry["sections"].get(sec_name, [])).strip()
		if not body:
			errors.append(f"{rel}: body section '## {sec_name}' is required and must be non-empty")

	probe = entry["probe"]
	if "Window" in probe:
		try:
			if float(probe["Window"]) < 0:
				errors.append(f"{rel}: Probe Window must be >= 0")
		except ValueError:
			errors.append(f"{rel}: Probe Window must be a number of seconds")
	if "Cooldown" in probe:
		try:
			if float(probe["Cooldown"]) < 0:
				errors.append(f"{rel}: Probe Cooldown must be >= 0")
		except ValueError:
			errors.append(f"{rel}: Probe Cooldown must be a number of seconds")
	if fields.get("VerifyMode") == "auto" and status == "active":
		trigger = probe.get("Trigger", "")
		if not trigger or trigger == "none":
			errors.append(f"{rel}: VerifyMode auto requires '## Probe' '- Trigger: <trigger-key>'")
		if not probe["asserts"]:
			errors.append(f"{rel}: VerifyMode auto requires at least one '- Assert: <check>' line in '## Probe'")
	if status == "active" and "Trigger" in probe and probe["Trigger"] not in ("", "none") and probe["Trigger"] not in KNOWN_TRIGGERS:
		errors.append(f"{rel}: unknown Probe Trigger '{probe['Trigger']}' (allowed: {', '.join(KNOWN_TRIGGERS)})")
	if "ScenarioProbe" in probe and not SCENARIO_PROBE_RE.match(probe["ScenarioProbe"]):
		errors.append(f"{rel}: Probe ScenarioProbe '{probe['ScenarioProbe']}' must match [a-z0-9_.:-]+")
	for a in probe["asserts"]:
		if a not in KNOWN_ASSERT_TOKENS:
			errors.append(f"{rel}: unknown Probe Assert '{a}' (allowed: {', '.join(KNOWN_ASSERT_TOKENS)})")

	expected_play, expected_last = compute_play_fields(fields, entry["evidence"], entry["baseline"])
	if fields.get("Play") != expected_play or last_v != expected_last:
		errors.append(
			f"{rel}: Play/LastVerified ('{fields.get('Play')}', '{last_v}') do not match evidence/baseline ('{expected_play}', '{expected_last}'); "
			"run collect_play_evidence.py or fix the evidence block"
		)
	for rec in entry["evidence"]:
		if not _valid_iso_date(rec["date"]):
			errors.append(f"{rel}: invalid date in evidence line: {rec['date']}")
		if (rec["kind"] == "trigger") != (rec["result"] == "trigger"):
			errors.append(f"{rel}: evidence kind=trigger must pair with result=trigger (got kind={rec['kind']} result={rec['result']})")
		if rec["kind"] == "auto" and rec["result"] not in ("pass", "fail"):
			errors.append(f"{rel}: kind=auto evidence only allows result pass|fail (got {rec['result']})")
	if "Play Evidence" in entry["sections"]:
		content_lines = [
			l for l in entry["sections"]["Play Evidence"]
			if l.strip() and not l.strip().startswith("<!--")
		]
		if len(content_lines) != len(entry["evidence"]):
			errors.append(f"{rel}: '## Play Evidence' contains malformed evidence line(s) not matching '- <date> | session=.. | kind=.. | tier=.. | result=.. | <detail>'")

	return errors


def parse_entry_file(path: Path, root: Path) -> tuple[dict | None, list[str]]:
	raw = path.read_bytes()
	try:
		text = raw.decode("utf-8-sig")
	except UnicodeDecodeError as exc:
		return None, [f"{path.name}: not valid UTF-8 ({exc})"]
	lines_lf = _normalize_lf(text).split("\n")
	span = locate_header_block(lines_lf)
	fields: dict[str, str] = {}
	duplicates: list[str] = []
	if span is not None:
		for l in lines_lf[span[0]:span[1] + 1]:
			m = FIELD_LINE_RE.match(l)
			if m:
				if m.group(1) in fields:
					duplicates.append(m.group(1))
				fields[m.group(1)] = m.group(2)
	sections = extract_sections(lines_lf, (span[1] + 1) if span else 0)
	ev_lines = sections.get("Play Evidence", [])
	try:
		rel_path = path.relative_to(root).as_posix()
	except ValueError:
		rel_path = path.as_posix()
	entry = {
		"id": path.stem,
		"file": path.name,
		"path": path,
		"rel_path": rel_path,
		"raw_bytes": raw,
		"lines_lf": lines_lf,
		"fields": fields,
		"duplicate_fields": duplicates,
		"sections": sections,
		"probe": parse_probe_section(sections.get("Probe")),
		"evidence": parse_evidence_lines(ev_lines),
		"baseline": parse_baseline(ev_lines),
	}
	return entry, []


def _git_tracked_plan_names(root: Path) -> set[str] | None:
	import subprocess
	try:
		proc = subprocess.run(
			["git", "ls-files", "--", "plans/*.md"],
			cwd=root, capture_output=True, text=True, check=False, timeout=20,
		)
	except Exception:
		return None
	if proc.returncode != 0:
		return None
	return {line.strip().replace("\\", "/").split("/")[-1] for line in proc.stdout.splitlines() if line.strip().endswith(".md")}


def collect_and_validate(root: Path, skip_git: bool = False) -> tuple[list[dict], list[str]]:
	entries_dir = root / ENTRIES_REL_DIR
	entries: list[dict] = []
	errors: list[str] = []

	if not entries_dir.is_dir():
		return [], [f"missing directory: {entries_dir}"]

	for p in sorted(entries_dir.iterdir(), key=lambda x: x.name):
		if p.is_dir() or p.suffix.lower() != ".md":
			continue
		if not p.name.startswith("RC-") or not p.name.endswith(".md"):
			errors.append(f"{ENTRIES_REL_DIR}/{p.name}: unexpected file (only RC-*.md entry files belong in docs/regression/)")
			continue
		entry, errs = parse_entry_file(p, root)
		errors.extend(errs)
		if entry is not None:
			entries.append(entry)

	seen: set[str] = set()
	dups: set[str] = set()
	for e in entries:
		if e["id"] in seen:
			dups.add(e["id"])
		seen.add(e["id"])
	for d in sorted(dups):
		errors.append(f"duplicate entry ID: {d}")

	all_ids = set(seen)
	for e in entries:
		errors.extend(validate_entry(e, root, all_ids))

	if not skip_git and (root / ".git").exists():
		tracked_plans = _git_tracked_plan_names(root)
		if tracked_plans is not None:
			for e in entries:
				plan_val = e["fields"].get("Plan", "none")
				if plan_val != "none" and plan_val not in tracked_plans:
					errors.append(f"{e['rel_path']}: Plan '{plan_val}' is not git-tracked (commit or git add it first)")

	# Retired entries pointing at another entry create chains; only warn-free direct targets exist.
	by_id = {e["id"]: e for e in entries}
	for e in entries:
		sup = e["fields"].get("Superseded-By", "")
		sup_id = sup[:-3] if sup.endswith(".md") else sup
		visited = {e["id"]}
		cur = sup_id
		while cur and cur in by_id:
			if cur in visited:
				errors.append(f"{e['rel_path']}: Superseded-By chain cycle detected involving {cur}")
				break
			visited.add(cur)
			nxt = by_id[cur]["fields"].get("Superseded-By", "")
			cur = nxt[:-3] if nxt.endswith(".md") else nxt

	legacy_nums: dict[str, list[str]] = defaultdict(list)
	for e in entries:
		m = LEGACY_ID_NUM_RE.match(e["fields"].get("Legacy", ""))
		if m:
			legacy_nums[m.group(1)].append(e["id"])

	html_twin = root / HTML_TWIN_REL_PATH
	if html_twin.exists():
		errors.append(f"{HTML_TWIN_REL_PATH} still exists (must be removed; docs/RegressionChecklist.md replaces it)")

	entries.sort(key=lambda e: e["id"])
	return entries, errors


def _sort_key_newest_fixed(e: dict) -> tuple[int, str]:
	d = e["fields"].get("Fixed", "")
	return (-int(d.replace("-", "")) if d else 0, e["id"])


def render_index(entries: list[dict]) -> str:
	status_counts = Counter(e["fields"]["Status"] for e in entries)
	active = [e for e in entries if e["fields"]["Status"] == "active"]
	play_counts = Counter(e["fields"]["Play"] for e in active)
	pending_entries = [e for e in active if e["fields"]["Play"] in ("pending", "fail")]
	pending_mode = Counter(e["fields"]["VerifyMode"] for e in pending_entries)
	linked_count = sum(1 for e in active if e["fields"].get("Plan", "none") != "none")

	lines = [
		"# Regression Checklist — OneDeck",
		"",
		"<!-- Generated by tools/scripts/build_regression_index.py from docs/regression/RC-*.md. Do not edit by hand. -->",
		"Source of truth: one file per scenario under `docs/regression/RC-*.md`. Workflow and field reference: `docs/RegressionTracking.md`.",
		"Rebuild after edits: `python tools/scripts/build_regression_index.py; python tools/scripts/build_plan_index.py`.",
		"",
		"## Summary",
		"",
		"| Metric | Count |",
		"| --- | --- |",
		]
	lines.append(f"| Entries total | {len(entries)} |")
	for s in ENTRY_STATUS:
		lines.append(f"| Status `{s}` | {status_counts.get(s, 0)} |")
	for p in PLAY:
		lines.append(f"| Active Play `{p}` | {play_counts.get(p, 0)} |")
	lines.append(f"| Open (pending/fail) VerifyMode `auto` | {pending_mode.get('auto', 0)} |")
	lines.append(f"| Open (pending/fail) VerifyMode `manual` | {pending_mode.get('manual', 0)} |")
	lines.append(f"| Active entries linked to a plan (`> Plan:`) | {linked_count} |")
	lines.append(f"| Active entries unlinked (`Plan: none`) | {len(active) - linked_count} |")
	lines.append("")

	lines += [
		"## Open Play Items (pending or fail)",
		"",
		"Entries below are not automatically marked by Play: the Regression Probe Hub only surfaces exact matches for entries with a curated `- ScenarioProbe:` ID in `## Probe`, and verdicts flip `Play` only after a human eye click (manual search covers all active items). Legacy `row N` references resolve via the `Legacy` column.",
		"",
		"| ID | Scenario | Plan | Mode | Tier | Fixed | Legacy |",
		"| --- | --- | --- | --- | --- | --- | --- |",
	]
	open_sorted = sorted(pending_entries, key=lambda e: (e["fields"].get("Plan") == "none", e["fields"].get("Plan", ""), *_sort_key_newest_fixed(e)))
	for e in open_sorted:
		f = e["fields"]
		lines.append(
			f"| [{e['id']}](regression/{e['file']}) | {_cell(f['Title'])} | {_plan_cell(f['Plan'])} | `{f['VerifyMode']}` | `{f['PlayTier']}` | {f['Fixed']} | {_cell(f.get('Legacy', 'none'))} |"
		)
	if not open_sorted:
		lines.append("| - | None — all active entries have Play pass or n/a | - | - | - | - | - |")
	lines.append("")

	eye_rows: list[tuple[dict, list[dict]]] = []
	for e in active:
		eye = compute_awaiting_eye(e["fields"], e["evidence"])
		if eye:
			eye_rows.append((e, eye))
	lines += [
		"## Awaiting Eye Confirmation (triggered in Play, manual verdict pending)",
		"",
		"Probe triggers prove the scenario context occurred in a real Play session; they never auto-pass subjective items. Confirm or reject with `python tools/scripts/collect_play_evidence.py --manual <RC-ID>=pass --session <id>` (or `=fail` / `=pending`).",
		"",
		"| ID | Scenario | Session(s) | Last Triggered | Detail |",
		"| --- | --- | --- | --- | --- |",
	]
	for e, buckets in sorted(eye_rows, key=lambda pair: _sort_key_newest_fixed(pair[0])):
		sessions = ", ".join(b["session"] for b in buckets)
		last_date = max(b["last_date"] for b in buckets)
		details = "; ".join(buckets[-1]["details"][:2]) or "trigger observed"
		lines.append(f"| [{e['id']}](regression/{e['file']}) | {_cell(e['fields']['Title'])} | {_cell(sessions)} | {last_date} | {_cell(details)} |")
	if not eye_rows:
		lines.append("| - | None | - | - | - |")
	lines.append("")

	audit_items = [e for e in entries if "Audit:" in e["fields"].get("Note", "")]
	lines += [
		"## Data Quality Notes",
		"",
		"Legacy anomalies and cross-source contradictions recorded at migration (never silently rewritten):",
		"",
	]
	if audit_items:
		for e in sorted(audit_items, key=lambda x: x["id"]):
			note = e["fields"]["Note"]
			idx = note.find("Audit:")
			short = note[idx:]
			lines.append(f"- [{e['id']}](regression/{e['file']}) (Legacy `{_cell(e['fields'].get('Legacy', 'none'))}`): {_cell(short)}")
	else:
		lines.append("- None.")
	lines.append("")

	lines += [
		"## Active Entries by Category",
		"",
	]
	for cat in CATEGORY:
		items = [e for e in active if e["fields"]["Category"] == cat]
		items.sort(key=lambda e: _sort_key_newest_fixed(e))
		lines += [
			f"### {cat} ({len(items)})",
			"",
			"| ID | Legacy | Scenario | Plan | EditMode | Play | Mode | Tier | Last Verified | Fixed |",
			"| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |",
		]
		for e in items:
			f = e["fields"]
			lines.append(
				f"| [{e['id']}](regression/{e['file']}) | {_cell(f.get('Legacy', 'none'))} | {_cell(f['Title'])} | {_plan_cell(f['Plan'])} | `{f['EditMode']}` | `{f['Play']}` | `{f['VerifyMode']}` | `{f['PlayTier']}` | {f.get('LastVerified') or '-'} | {f['Fixed']} |"
			)
		lines.append("")

	retired = [e for e in entries if e["fields"]["Status"] != "active"]
	retired.sort(key=lambda e: _sort_key_newest_fixed(e))
	lines += [
		"## Retired Entries (superseded or obsolete — kept for history, never deleted)",
		"",
		"| ID | Legacy | Scenario | Status | Reason / Target |",
		"| --- | --- | --- | --- | --- |",
	]
	for e in retired:
		f = e["fields"]
		reason = f.get("Obsolete") if f["Status"] == "obsolete" else f.get("Superseded-By")
		lines.append(f"| [{e['id']}](regression/{e['file']}) | {_cell(f.get('Legacy', 'none'))} | {_cell(f['Title'])} | `{f['Status']}` | {_cell(reason)} |")
	if not retired:
		lines.append("| - | - | None | - | - |")

	return "\n".join(lines) + "\n"


def run_check(root: Path) -> list[str]:
	entries, errors = collect_and_validate(root)
	if not errors:
		expected = render_index(entries).replace("\n", "\r\n")
		index_path = root / INDEX_REL_PATH
		if not index_path.is_file():
			errors.append(f"missing {INDEX_REL_PATH}; run python tools/scripts/build_regression_index.py")
		else:
			actual = index_path.read_bytes().decode("utf-8-sig")
			if actual.replace("\r\n", "\n") != expected.replace("\r\n", "\n"):
				errors.append(f"{INDEX_REL_PATH} is stale; run python tools/scripts/build_regression_index.py")
	return errors


def write_index(root: Path, skip_git: bool = False) -> Path:
	"""Validate all entries and write docs/RegressionChecklist.md (CRLF UTF-8 no BOM)."""
	entries, errors = collect_and_validate(root, skip_git=skip_git)
	if errors:
		raise ValueError("refusing to write regression index; entry errors: " + "; ".join(errors[:10]))
	out_path = root / INDEX_REL_PATH
	out_path.write_bytes(_crlf_bytes(render_index(entries)))
	return out_path


def scaffold_entry(root: Path, slug: str, title: str, plan: str, verify_mode: str, category: str, play_tier: str, fixed: str) -> Path:
	if not re.match(r"^[a-z0-9][a-z0-9-]*$", slug or ""):
		raise ValueError("slug must be lowercase ascii letters, digits and hyphens")
	if not _valid_iso_date(fixed):
		raise ValueError("fixed date must be YYYY-MM-DD")
	if verify_mode not in VERIFY_MODE:
		raise ValueError("verify_mode must be auto or manual")
	if category not in CATEGORY:
		raise ValueError("category must be one of " + ", ".join(CATEGORY))
	if play_tier not in PLAY_TIER:
		raise ValueError("play_tier must be T1 or T2")
	compact = fixed.replace("-", "")
	stem = f"RC-{compact}-{slug}"
	path = root / ENTRIES_REL_DIR / f"{stem}.md"
	if path.exists():
		raise FileExistsError(f"entry already exists: {path}")
	fields = {
		"Status": "active",
		"Title": title.strip(),
		"Plan": plan,
		"Category": category,
		"EditMode": "unknown",
		"Play": "pending",
		"PlayTier": play_tier,
		"VerifyMode": verify_mode,
		"Fixed": fixed,
		"Legacy": "none",
	}
	body = "\n".join([
		f"# {stem} — {title.strip()}",
		"",
		*render_header_block(fields),
		"",
		"## Scenario",
		"",
		"Describe the scenario and the fixed regression behavior.",
		"",
		"## Systems",
		"",
		"List touched scripts, prefabs or SO assets.",
		"",
		"## Verify",
		"",
		"**Step:** exact steps from real game flow.<br>**Check:** objective pass criteria.",
		"",
		"## Probe",
		"",
		f"- Trigger: {'shop.enter' if verify_mode == 'manual' else 'shop.enter'}",
		"- Window: 1.0",
		"- Assert: log_free",
		"",
		"## Play Evidence",
		"",
		f"<!-- regression-baseline: play=pending last= -->",
	])
	path.parent.mkdir(parents=True, exist_ok=True)
	path.write_bytes(_crlf_bytes(body))
	return path


class _SelfTests(unittest.TestCase):
	def _fields(self, **kw: str) -> dict[str, str]:
		base = {
			"Status": "active",
			"Title": "Sample scenario",
			"Plan": "none",
			"Category": "visual",
			"EditMode": "unknown",
			"Play": "pending",
			"PlayTier": "T1",
			"VerifyMode": "manual",
			"Fixed": "2026-12-27",
			"Legacy": "none",
		}
		base.update(kw)
		return base

	def _entry_text(self, fields: dict[str, str], probe_lines: list[str] | None = None, evidence: list[str] | None = None, baseline: str = "play=pending last=") -> str:
		parts = [
			f"# {fields['Title']}",
			"",
			*render_header_block(fields),
			"",
			"## Scenario",
			"",
			"Scenario body.",
			"",
			"## Verify",
			"",
			"Step and check.",
		]
		if probe_lines is not None:
			parts += ["", "## Probe", "", *probe_lines]
		parts += ["", "## Play Evidence", "", f"<!-- regression-baseline: {baseline} -->"]
		if evidence:
			parts += evidence
		return _to_crlf("\n".join(parts)).replace("\n", "\r\n")

	def _parse_text(self, text: str, root: Path, name: str = "RC-20261227-sample.md") -> dict:
		p = root / ENTRIES_REL_DIR / name
		p.parent.mkdir(parents=True, exist_ok=True)
		p.write_bytes(text.encode("utf-8"))
		e, errs = parse_entry_file(p, root)
		self.assertEqual(errs, [])
		return e  # type: ignore[return-value]

	def test_valid_manual_entry_and_set_header(self) -> None:
		with tempfile.TemporaryDirectory() as tmp:
			root = Path(tmp)
			text = self._entry_text(self._fields())
			e = self._parse_text(text, root)
			self.assertEqual(validate_entry(e, root, {e["id"]}), [])
			updated = apply_evidence_state(text, [], ("pass", "2026-12-27"))
			self.assertIn("> Play: pass\r\n", updated)
			self.assertNotIn("\n", updated.replace("\r\n", ""))
			e2 = self._parse_text(updated, root)
			self.assertEqual(validate_entry(e2, root, {e2["id"]}), [])
			ev = [{"date": "2026-12-28", "session": "s1", "kind": "manual", "tier": "T1", "result": "pass", "detail": "human eye verdict"}]
			manual_text = self._entry_text(self._fields(VerifyMode="manual"))
			updated = apply_evidence_state(manual_text, ev, ("pending", ""))
			self.assertIn("> Play: pass\r\n", updated)
			self.assertNotIn("\n", updated.replace("\r\n", ""))
			e2 = self._parse_text(updated, root)
			self.assertEqual(validate_entry(e2, root, {e2["id"]}), [])

	def test_auto_entry_requires_trigger_and_assert(self) -> None:
		with tempfile.TemporaryDirectory() as tmp:
			root = Path(tmp)
			f = self._fields(VerifyMode="auto")
			e = self._parse_text(self._entry_text(f, probe_lines=["- Trigger: none"]), root)
			errs = validate_entry(e, root, {e["id"]})
			self.assertTrue(any("Trigger:" in x for x in errs))
			self.assertTrue(any("Assert:" in x for x in errs))
		e2 = self._parse_text(self._entry_text(f, probe_lines=["- Trigger: shop.reroll", "- Assert: log_free"]), root)
		self.assertEqual(validate_entry(e2, root, {e2["id"]}), [])
		bad = self._parse_text(self._entry_text(f, probe_lines=["- Trigger: shop.rerol", "- Assert: not_a_check"]), root)
		berrs = validate_entry(bad, root, {bad["id"]})
		self.assertTrue(any("unknown Probe Trigger" in x for x in berrs))
		self.assertTrue(any("unknown Probe Assert" in x for x in berrs))

	def test_evidence_derivation_tiers_and_manual_guard(self) -> None:
		f = self._fields(VerifyMode="manual", PlayTier="T1")
		ev = [
			{"date": "2026-12-26", "session": "s1", "kind": "auto", "tier": "T1", "result": "pass", "detail": "a"},
			{"date": "2026-12-26", "session": "s1", "kind": "trigger", "tier": "T1", "result": "trigger", "detail": "t"},
			{"date": "2026-12-26", "session": "s1", "kind": "manual", "tier": "T3", "result": "pass", "detail": "low"},
		]
		# Auto evidence never auto-passes a manual item; T3 manual verdict does not close a T1 item.
		self.assertEqual(compute_play_fields(f, ev, ("pending", "")), ("pending", ""))
		eye = compute_awaiting_eye(f, ev)
		self.assertEqual(len(eye), 1)
		self.assertEqual(eye[0]["session"], "s1")
		ev.append({"date": "2026-12-27", "session": "s1", "kind": "manual", "tier": "T1", "result": "pass", "detail": "user confirmed"})
		self.assertEqual(compute_play_fields(f, ev, ("pending", "")), ("pass", "2026-12-27"))
		self.assertEqual(compute_awaiting_eye(f, ev), [])
		ev.append({"date": "2026-12-28", "session": "s2", "kind": "manual", "tier": "T1", "result": "pending", "detail": "reopened"})
		self.assertEqual(compute_play_fields(f, ev, ("pending", "")), ("pending", "2026-12-28"))
		remaining = [r for r in ev if r["session"] != "s2"]
		self.assertEqual(compute_play_fields(f, remaining, ("pending", "")), ("pass", "2026-12-27"))

	def test_auto_mode_accepts_auto_and_manual_override(self) -> None:
		f = self._fields(VerifyMode="auto", PlayTier="T1")
		base = ("pending", "")
		ev = [{"date": "2026-12-26", "session": "s1", "kind": "auto", "tier": "T2", "result": "pass", "detail": "t2"}]
		self.assertEqual(compute_play_fields(f, ev, base), ("pending", ""))
		ev.append({"date": "2026-12-27", "session": "s2", "kind": "auto", "tier": "T1", "result": "pass", "detail": "t1"})
		self.assertEqual(compute_play_fields(f, ev, base), ("pass", "2026-12-27"))
		# Latest human manual verdict overrides earlier auto pass.
		ev.append({"date": "2026-12-28", "session": "s3", "kind": "manual", "tier": "T1", "result": "fail", "detail": "eye failed"})
		self.assertEqual(compute_play_fields(f, ev, base), ("fail", "2026-12-28"))
		# Reverting session s3 drops the fail line and restores auto pass from s2.
		ev_after = [r for r in ev if r["session"] != "s3"]
		self.assertEqual(compute_play_fields(f, ev_after, base), ("pass", "2026-12-27"))
		# Reverting s2 too falls back to baseline.
		self.assertEqual(compute_play_fields(f, [], base), ("pending", ""))

	def test_plan_rollup_and_format(self) -> None:
		with tempfile.TemporaryDirectory() as tmp:
			root = Path(tmp)
			(root / "plans").mkdir()
			(root / "plans" / "plan-x-2026-12-20.md").write_text("x", encoding="utf-8")
			base = self._fields(Plan="plan-x-2026-12-20.md", EditMode="pass", Play="pass")
			e1 = self._parse_text(self._entry_text(base), root, "RC-20261227-a.md")
			e2 = self._parse_text(self._entry_text({**base, "EditMode": "pass", "Play": "pending"}), root, "RC-20261227-b.md")
			e3 = self._parse_text(self._entry_text({**base, "EditMode": "unknown", "Play": "pending"}), root, "RC-20261227-c.md")
			e4 = self._parse_text(self._entry_text({**base, "EditMode": "fail", "Play": "fail"}), root, "RC-20261227-d.md")
			e5 = self._parse_text(self._entry_text({**base, "Status": "obsolete", "Play": "pending"}), root, "RC-20261227-e.md")
			e6 = self._parse_text(self._entry_text({**base, "EditMode": "unknown", "Play": "pass"}), root, "RC-20261227-f.md")
			e7 = self._parse_text(self._entry_text({**base, "EditMode": "fail", "Play": "pass"}), root, "RC-20261227-g.md")
			s = summarize_plan_entries("plan-x-2026-12-20.md", [e1, e2, e3, e4, e5, e6, e7])
			self.assertEqual((s["total"], s["active"], s["retired"]), (7, 6, 1))
			self.assertEqual((s["closed"], s["open"], s["play_pending"], s["editmode_pending"], s["failing"]), (2, 4, 1, 1, 2))
			self.assertEqual(s["play_pending_ids"], ["RC-20261227-b"])
			self.assertEqual(s["editmode_pending_ids"], ["RC-20261227-c"])
			self.assertEqual(s["failing_ids"], ["RC-20261227-d", "RC-20261227-g"])
			self.assertIn("editmode-pending: RC-20261227-c", s["text"])
			self.assertEqual(format_plan_regression(empty_plan_summary("plan-none.md")), "")
			s2 = summarize_plan_entries("plan-x-2026-12-20.md", [e1, e5])
			self.assertEqual((s2["closed"], s2["active"], s2["open"]), (1, 1, 0))
			self.assertEqual(s2["text"], "1/1 closed; retired: 1")
			s3 = summarize_plan_entries("plan-x-2026-12-20.md", [e5])
			self.assertEqual(s3["text"], "0/0 closed (all linked entries retired); retired: 1")

	def test_superseded_and_obsolete_rules_and_html_twin(self) -> None:
		with tempfile.TemporaryDirectory() as tmp:
			root = Path(tmp)
			(root / ENTRIES_REL_DIR).mkdir(parents=True)
			self._parse_text(self._entry_text(self._fields()), root, "RC-20261227-base.md")
			bad = self._entry_text(self._fields(Status="superseded"))
			e = self._parse_text(bad, root, "RC-20261227-sub.md")
			self.assertTrue(any("Superseded-By" in x for x in validate_entry(e, root, {e["id"], "RC-20261227-base"})))
			good = self._entry_text(self._fields(Status="superseded", **{"Superseded-By": "RC-20261227-base"}))
			e2 = self._parse_text(good, root, "RC-20261227-sub2.md")
			self.assertEqual(validate_entry(e2, root, {e2["id"], "RC-20261227-base"}), [])
			obs_bad = self._entry_text(self._fields(Status="obsolete", Obsolete="2026-12-27"))
			e3 = self._parse_text(obs_bad, root, "RC-20261227-obs.md")
			self.assertTrue(any("Obsolete:" in x for x in validate_entry(e3, root, {e3["id"]})))
			(root / HTML_TWIN_REL_PATH).write_text("<html/>", encoding="utf-8")
			_, errs = collect_and_validate(root)
			self.assertTrue(any("RegressionChecklist.html still exists" in x for x in errs))

	def test_scaffold_entry_is_valid(self) -> None:
		with tempfile.TemporaryDirectory() as tmp:
			root = Path(tmp)
			p = scaffold_entry(root, "sample-case", "Sample case", "none", "auto", "ui", "T1", "2026-12-27")
			e, errs = parse_entry_file(p, root)
			self.assertEqual(errs, [])
			self.assertEqual(validate_entry(e, root, {e["id"]}), [])  # type: ignore[index]


def run_self_test() -> int:
	suite = unittest.defaultTestLoader.loadTestsFromTestCase(_SelfTests)
	res = unittest.TextTestRunner(verbosity=2, stream=sys.stderr).run(suite)
	return 0 if res.wasSuccessful() else 1


def main() -> int:
	parser = argparse.ArgumentParser(description=__doc__)
	parser.add_argument("--check", action="store_true", help="read-only validation of entries and index freshness")
	parser.add_argument("--self-test", action="store_true", help="run unit tests on temporary fixtures without touching repo files")
	parser.add_argument("--new", metavar="SLUG", help="scaffold a new docs/regression/RC-YYYYMMDD-<slug>.md entry")
	parser.add_argument("--title", default="", help="one-line scenario title (required with --new)")
	parser.add_argument("--plan", default="none", help="plan filename in plans/ or 'none' (used with --new)")
	parser.add_argument("--verify-mode", choices=VERIFY_MODE, default="manual", help="VerifyMode for --new")
	parser.add_argument("--category", choices=CATEGORY, default="visual", help="Category for --new")
	parser.add_argument("--play-tier", choices=PLAY_TIER, default="T1", help="PlayTier for --new")
	parser.add_argument("--fixed", default=dt.date.today().isoformat(), help="YYYY-MM-DD fix date for --new")
	args = parser.parse_args()

	if args.self_test:
		return run_self_test()

	if args.new:
		if not args.title.strip():
			print("ERROR: --title is required with --new")
			return 1
		try:
			path = scaffold_entry(ROOT, args.new, args.title, args.plan, args.verify_mode, args.category, args.play_tier, args.fixed)
		except (ValueError, FileExistsError) as exc:
			print(f"ERROR: {exc}")
			return 1
		print(f"Created {path.relative_to(ROOT).as_posix()}")
		print("Next: fill Scenario/Verify and Probe, then run python tools/scripts/build_regression_index.py; python tools/scripts/build_plan_index.py")
		return 0

	if args.check:
		errors = run_check(ROOT)
		if errors:
			for e in errors:
				print(f"ERROR: {e}")
			print(f"Regression index check FAILED ({len(errors)} error(s)).")
			return 1
		entries, _ = collect_and_validate(ROOT)
		print(f"Regression index check OK ({len(entries)} entries; {INDEX_REL_PATH} up to date).")
		return 0

	entries, errors = collect_and_validate(ROOT)
	if errors:
		for e in errors:
			print(f"ERROR: {e}")
		print(f"Refusing to write {INDEX_REL_PATH} until {len(errors)} entry error(s) are fixed.")
		return 1

	out = _crlf_bytes(render_index(entries))
	(ROOT / INDEX_REL_PATH).write_bytes(out)
	print(f"Wrote {INDEX_REL_PATH} ({len(entries)} entries).")
	return 0


if __name__ == "__main__":
	sys.exit(main())
