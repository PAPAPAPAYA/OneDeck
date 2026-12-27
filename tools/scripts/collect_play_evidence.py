#!/usr/bin/env python3
# Status: active
# Evidence: docs/RegressionTracking.md; tools/scripts/build_regression_index.py

"""Collect Play / auto / manual / trigger evidence into docs/regression/RC-*.md and rebuild indexes.

Sources (combinable):
1. JSONL probe/run logs: --log FILE (repeatable; directories read *.jsonl inside) or --logs-dir DIR.
	By default also scans RegressionLogs/*.jsonl when that directory exists (disable with --no-default-logs).
	Each non-blank line is one JSON object:
	{"rc": "RC-20261227-slug", "session": "probe-20261227-01", "kind": "auto", "tier": "T1",
	 "result": "pass", "detail": "shop.enter probe; log=RegressionLogs/x.log", "date": "2026-12-27"}
	- "rc" may be one RC id or a list of RC ids ("ids" or "id" also accepted).
	- "date" is optional (defaults to --date or today). "session" is optional only when --session is given.
	- Allowed (kind, result): (auto, pass|fail), (manual, pass|fail|pending), (trigger, trigger).
	- kind=auto only changes Play when the entry's VerifyMode is auto (enforced by build_regression_index.py).

2. Manual verdicts: --manual RC-ID=pass|fail|pending (repeatable). Requires --session. Optional --tier (default T1)
	and --note TEXT. Use --manual RC-ID=pending to reopen an entry (human verdict overrides prior auto pass).

3. Session revert: --revert-session SESSION (repeatable) removes all evidence lines of those sessions and recomputes
	Play / LastVerified (falling back to the migration baseline when nothing decisive remains).

4. Trigger scan: --trigger-since COMMIT runs `git diff --name-only COMMIT` and records kind=trigger lines on active
	VerifyMode=manual entries whose '## Systems' section names a changed .cs/.prefab/.asset/.uxml/.uss/.shader/.hlsl file.
	Triggers never overwrite Play directly; on manual entries with Play pending/fail they surface as awaiting-eye items
	in docs/RegressionChecklist.md. Session defaults to 'trigger-YYYYMMDD' unless --session is given.

Idempotency: records dedupe on (session, kind, tier, result, normalized detail); files and indexes are written only
when bytes change. Writes are validated on a temporary mirror first so invalid evidence never touches real files.
Rebuild refreshes docs/RegressionChecklist.md, plan '> Regression:' lines and docs/PlanIndex.md. Use --check for a
read-only dry run. Run --self-test for unit tests on temporary fixtures.
"""

from __future__ import annotations

import argparse
import datetime as dt
import json
import re
import shutil
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import build_regression_index as bri  # noqa: E402
import build_plan_index as bpi  # noqa: E402

ROOT = Path(__file__).resolve().parents[2]
DEFAULT_LOGS_DIR = "RegressionLogs"
VALID_TIERS = ("T1", "T2", "T3")
ALLOWED_KIND_RESULT = {
	"auto": ("pass", "fail"),
	"manual": ("pass", "fail", "pending"),
	"trigger": ("trigger",),
}
SESSION_RE = re.compile(r"^[^\s|]+$")
RC_ID_RE = re.compile(r"^RC-\d{8}-[a-z0-9][a-z0-9-]*$")
SYSTEM_FILE_RE = re.compile(r"[A-Za-z0-9_]+\.(?:cs|prefab|asset|uxml|uss|shader|hlsl)")


def _norm_detail(value: object) -> str:
	return " ".join(str(value or "").split()) or "recorded"


def _norm_date(value: str) -> bool:
	return bool(re.match(r"^\d{4}-\d{2}-\d{2}$", value or ""))


def make_record(session: str, kind: str, tier: str, result: str, detail: str, date_str: str) -> dict:
	return {
		"date": date_str,
		"session": session,
		"kind": kind,
		"tier": tier,
		"result": result,
		"detail": _norm_detail(detail),
	}


def validate_record(rec: dict) -> str | None:
	if not _norm_date(rec["date"]):
		return f"invalid date '{rec['date']}' (expected YYYY-MM-DD)"
	if not SESSION_RE.match(rec["session"]):
		return f"invalid session '{rec['session']}' (no whitespace or '|')"
	if rec["kind"] not in ALLOWED_KIND_RESULT:
		return f"invalid kind '{rec['kind']}'"
	if rec["tier"] not in VALID_TIERS:
		return f"invalid tier '{rec['tier']}'"
	if rec["result"] not in ALLOWED_KIND_RESULT[rec["kind"]]:
		return f"result '{rec['result']}' not allowed for kind '{rec['kind']}' (allowed: {', '.join(ALLOWED_KIND_RESULT[rec['kind']])})"
	return None


def resolve_log_files(log_args: list[str], logs_dir_arg: str | None, use_default: bool, root: Path) -> tuple[list[Path], list[str]]:
	files: list[Path] = []
	errors: list[str] = []

	def add_path(p: Path, required: bool) -> None:
		if p.is_dir():
			files.extend(sorted(x for x in p.glob("*.jsonl") if x.is_file()))
		elif p.is_file():
			files.append(p)
		elif required:
			errors.append(f"log path not found: {p}")

	for raw in log_args:
		p = Path(raw)
		if not p.is_absolute():
			p = (root / p) if (root / p).exists() or not Path(raw).exists() else Path(raw)
		add_path(p.resolve() if not p.is_absolute() else p, True)

	dirs: list[Path] = []
	if logs_dir_arg:
		dp = Path(logs_dir_arg)
		dirs.append(dp if dp.is_absolute() else root / dp)
	elif use_default:
		dirs.append(root / DEFAULT_LOGS_DIR)

	for dp in dirs:
		if dp.is_dir():
			add_path(dp, False)
		elif logs_dir_arg:
			errors.append(f"--logs-dir not found: {dp}")

	seen: set[str] = set()
	uniq: list[Path] = []
	for f in files:
		key = str(f.resolve())
		if key not in seen:
			seen.add(key)
			uniq.append(f)
	return uniq, errors


def collect_jsonl_records(
	files: list[Path], known_ids: set[str], default_session: str, default_date: str
) -> tuple[list[tuple[str, dict]], list[str]]:
	out: list[tuple[str, dict]] = []
	errors: list[str] = []
	for fp in files:
		try:
			raw_lines = fp.read_text(encoding="utf-8-sig").splitlines()
		except Exception as e:
			errors.append(f"{fp}: cannot read UTF-8 JSONL ({e})")
			continue
		for lineno, line in enumerate(raw_lines, start=1):
			if not line.strip():
				continue
			try:
				obj = json.loads(line)
			except json.JSONDecodeError as e:
				errors.append(f"{fp}:{lineno}: invalid JSON ({e.msg})")
				continue
			if not isinstance(obj, dict):
				errors.append(f"{fp}:{lineno}: expected a JSON object")
				continue
			rc_val = obj.get("rc", obj.get("ids", obj.get("id")))
			if isinstance(rc_val, str):
				rc_ids = [rc_val]
			elif isinstance(rc_val, list) and all(isinstance(x, str) for x in rc_val):
				rc_ids = rc_val
			else:
				errors.append(f"{fp}:{lineno}: missing 'rc' (string or list of RC ids)")
				continue
			kind = str(obj.get("kind", "auto"))
			tier = str(obj.get("tier", "T1"))
			session = str(obj.get("session", default_session or ""))
			date_str = str(obj.get("date", default_date))
			detail = _norm_detail(obj.get("detail", obj.get("log", "recorded")))
			rec = make_record(session, kind, tier, str(obj.get("result", "")), detail, date_str)
			err = validate_record(rec)
			if err:
				errors.append(f"{fp}:{lineno}: {err}")
				continue
			for rid in rc_ids:
				if rid not in known_ids:
					errors.append(f"{fp}:{lineno}: unknown regression id '{rid}'")
					continue
				out.append((rid, rec))
	return out, errors


def collect_manual_records(
	manual_args: list[str], known_ids: set[str], session: str, tier: str, note: str, date_str: str
) -> tuple[list[tuple[str, dict]], list[str]]:
	if not manual_args:
		return [], []
	out: list[tuple[str, dict]] = []
	errors: list[str] = []
	if not session:
		return [], ["--manual requires --session (so manual batches stay revertible)"]
	for spec in manual_args:
		if "=" not in spec:
			errors.append(f"--manual expects RC-ID=pass|fail|pending, got '{spec}'")
			continue
		rid, verdict = spec.split("=", 1)
		rid, verdict = rid.strip(), verdict.strip()
		if rid not in known_ids or not RC_ID_RE.match(rid):
			errors.append(f"--manual unknown regression id '{rid}'")
			continue
		rec = make_record(session, "manual", tier, verdict, note or "manual verdict", date_str)
		err = validate_record(rec)
		if err:
			errors.append(f"--manual {rid}: {err}")
			continue
		out.append((rid, rec))
	return out, errors


def collect_trigger_records(
	root: Path, since_commit: str, entries: list[dict], session: str, date_str: str
) -> tuple[list[tuple[str, dict]], list[str]]:
	proc = subprocess.run(
		["git", "diff", "--name-only", since_commit],
		cwd=root, capture_output=True, text=True, encoding="utf-8", check=False, timeout=30,
	)
	if proc.returncode != 0:
		return [], [f"git diff --name-only {since_commit} failed: {proc.stderr.strip()}"]
	changed_names = {Path(line.strip()).name for line in proc.stdout.splitlines() if line.strip()}
	sess = session or f"trigger-{date_str.replace('-', '')}"
	short = since_commit[:12]
	out: list[tuple[str, dict]] = []
	for e in entries:
		f = e["fields"]
		if f.get("Status") != "active" or f.get("VerifyMode") != "manual":
			continue
		systems_text = "\n".join(e.get("sections", {}).get("Systems", []))
		mentioned = set(SYSTEM_FILE_RE.findall(systems_text))
		matched = sorted(mentioned & changed_names)
		if not matched:
			continue
		shown = ", ".join(matched[:4]) + (f" (+{len(matched) - 4} more)" if len(matched) > 4 else "")
		detail = f"systems touched since {short}: {shown}"
		rec = make_record(sess, "trigger", f.get("PlayTier", "T1"), "trigger", detail, date_str)
		out.append((e["id"], rec))
	return out, []


def load_entry_evidence(text: str) -> tuple[list[dict], tuple[str, str] | None]:
	lines_lf = bri._normalize_lf(text).rstrip("\n").split("\n")
	sections = bri.extract_sections(lines_lf, 0)
	ev_lines = sections.get("Play Evidence", [])
	return bri.parse_evidence_lines(ev_lines), bri.parse_baseline(ev_lines)


def merge_entry_evidence(
	text: str, incoming: list[dict], revert_sessions: set[str]
) -> tuple[str, int, int]:
	ev, baseline = load_entry_evidence(text)
	removed = 0
	if revert_sessions:
		kept = [r for r in ev if r["session"] not in revert_sessions]
		removed = len(ev) - len(kept)
		ev = kept
	seen = {(r["session"], r["kind"], r["tier"], r["result"], _norm_detail(r["detail"])) for r in ev}
	added = 0
	for rec in incoming:
		key = (rec["session"], rec["kind"], rec["tier"], rec["result"], _norm_detail(rec["detail"]))
		if key in seen:
			continue
		seen.add(key)
		ev.append(rec)
		added += 1
	return bri.apply_evidence_state(text, ev, baseline), added, removed


def validate_prospective_on_mirror(root: Path, updates: dict[Path, bytes]) -> list[str]:
	with tempfile.TemporaryDirectory() as tmp:
		mirror = Path(tmp)
		shutil.copytree(root / bri.ENTRIES_REL_DIR, mirror / bri.ENTRIES_REL_DIR)
		plans_src = root / "plans"
		if plans_src.is_dir():
			shutil.copytree(plans_src, mirror / "plans")
		for path, data in updates.items():
			rel = path.resolve().relative_to(root.resolve())
			dst = mirror / rel
			dst.parent.mkdir(parents=True, exist_ok=True)
			dst.write_bytes(data)
		_, errs = bri.collect_and_validate(mirror, skip_git=True)
		return errs


def rebuild_indexes(root: Path) -> tuple[list[str], int]:
	"""Refresh RegressionChecklist.md, managed '> Regression:' plan lines and PlanIndex.md (write only on change)."""
	changed_files: list[str] = []
	entries, bri_errs = bri.collect_and_validate(root)
	if bri_errs:
		return [f"post-write regression validation failed: {e}" for e in bri_errs[:10]]
	idx_path = root / bri.INDEX_REL_PATH
	idx_bytes = bri._crlf_bytes(bri.render_index(entries))
	if not idx_path.is_file() or idx_path.read_bytes() != idx_bytes:
		idx_path.write_bytes(idx_bytes)
		changed_files.append(bri.INDEX_REL_PATH)

	synced, sync_errs = bpi.sync_plan_regression_lines(root)
	if sync_errs:
		return sync_errs, len(changed_files)
	if synced:
		changed_files.append(f"{synced} plans/*.md '> Regression:' line(s)")

	records, plan_errs = bpi.collect_and_validate(root)
	if plan_errs:
		return plan_errs, len(changed_files)
	out = bpi.render_index(records).replace("\n", "\r\n").encode("utf-8")
	plan_idx = root / bpi.INDEX_REL_PATH
	if not plan_idx.is_file() or plan_idx.read_bytes() != out:
		plan_idx.write_bytes(out)
		changed_files.append(bpi.INDEX_REL_PATH)
	return [], len(changed_files)


def run_pipeline(args: argparse.Namespace) -> tuple[int, list[str], str]:
	root = Path(args.root).resolve()
	today = args.date or dt.date.today().isoformat()
	if not _norm_date(today):
		return 2, [], f"invalid --date '{today}'"

	entries, bri_errs = bri.collect_and_validate(root)
	if bri_errs:
		return 1, bri_errs, ""
	known_ids = {e["id"] for e in entries}
	by_id = {e["id"]: e for e in entries}

	log_files, log_errs = resolve_log_files(args.log or [], args.logs_dir, not args.no_default_logs, root)
	errors = list(log_errs)

	incoming_by_id: dict[str, list[dict]] = {}
	jsonl_pairs, jsonl_errs = collect_jsonl_records(log_files, known_ids, args.session or "", today)
	errors.extend(jsonl_errs)
	manual_pairs, manual_errs = collect_manual_records(
		args.manual or [], known_ids, args.session or "", args.tier, args.note or "", today
	)
	errors.extend(manual_errs)

	trigger_pairs: list[tuple[str, dict]] = []
	if args.trigger_since:
		if (root / ".git").exists():
			trigger_pairs, trig_errs = collect_trigger_records(root, args.trigger_since, entries, args.session or "", today)
			errors.extend(trig_errs)
		else:
			errors.append("--trigger-since requires a git repository")

	if errors:
		return 1, errors, ""

	for pair in jsonl_pairs + manual_pairs + trigger_pairs:
		incoming_by_id.setdefault(pair[0], []).append(pair[1])

	revert_sessions = set(args.revert_session or [])
	touched_ids = sorted(set(incoming_by_id.keys()) | ({rid for rid in known_ids} if revert_sessions else set()))

	updates: dict[Path, bytes] = {}
	total_added = 0
	total_removed = 0
	for rid in touched_ids:
		entry = by_id[rid]
		p = root / bri.ENTRIES_REL_DIR / entry["file"]
		raw = p.read_bytes()
		text = raw.decode("utf-8-sig")
		merged, added, removed = merge_entry_evidence(text, incoming_by_id.get(rid, []), revert_sessions)
		out_bytes = merged.encode("utf-8")
		if out_bytes != raw:
			updates[p] = out_bytes
			total_added += added
			total_removed += removed

	if updates:
		mirror_errs = validate_prospective_on_mirror(root, updates)
		if mirror_errs:
			return 1, mirror_errs, ""

	if args.check:
		summary = (
			f"dry-run OK: {len(updates)} entr{'y' if len(updates) == 1 else 'ies'} would change "
			f"(+{total_added} evidence, -{total_removed} reverted); 0 files written"
		)
		return 0, [], summary

	for p, data in updates.items():
		p.write_bytes(data)

	idx_errors, idx_writes = rebuild_indexes(root)
	if idx_errors:
		return 1, idx_errors, ""

	summary = (
		f"updated {len(updates)} entry file(s) (+{total_added} evidence lines, -{total_removed} reverted); "
		f"index/plan files written or updated: {idx_writes}"
	)
	return 0, [], summary


def build_arg_parser() -> argparse.ArgumentParser:
	parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
	parser.add_argument("--root", default=str(ROOT), help="repo root (default: this repository)")
	parser.add_argument("--log", action="append", help="JSONL file or directory containing *.jsonl (repeatable)")
	parser.add_argument("--logs-dir", help="directory of JSONL files (overrides default RegressionLogs/)")
	parser.add_argument("--no-default-logs", action="store_true", help="do not auto-scan RegressionLogs/*.jsonl")
	parser.add_argument("--manual", action="append", help="RC-ID=pass|fail|pending manual verdict (repeatable; needs --session)")
	parser.add_argument("--tier", default="T1", choices=VALID_TIERS, help="tier for --manual verdicts (default T1)")
	parser.add_argument("--note", default="", help="detail note for --manual verdicts")
	parser.add_argument("--session", default="", help="session id for manual/trigger/log records without one")
	parser.add_argument("--date", default="", help="YYYY-MM-DD date override (default: today)")
	parser.add_argument("--revert-session", action="append", help="remove all evidence of SESSION (repeatable)")
	parser.add_argument("--trigger-since", default="", help="git commit-ish: record trigger lines for manual entries whose Systems changed since COMMIT")
	parser.add_argument("--check", action="store_true", help="dry-run: validate and report without writing any file")
	parser.add_argument("--self-test", action="store_true", help="run unit tests on temporary fixtures")
	return parser


class _SelfTests(unittest.TestCase):
	def _make_repo(self, root: Path, verify_mode: str = "auto") -> Path:
		(root / "plans").mkdir(parents=True, exist_ok=True)
		(root / bri.ENTRIES_REL_DIR).mkdir(parents=True, exist_ok=True)
		plan_name = "plan-ev-demo-2026-12-20.md"
		plan_text = "# Demo\n\n> Status: implemented\n> Evidence: local tests\n\n## Body\n\ntext\n"
		(root / "plans" / plan_name).write_bytes(bri._crlf_bytes(plan_text))
		p = bri.scaffold_entry(root, "ev-demo", "Evidence demo", plan_name, verify_mode, "visual", "T1", "2026-12-20")
		if verify_mode == "auto":
			bri_text = p.read_text(encoding="utf-8")
			lines = bri_text.replace("\r\n", "\n").split("\n")
			idx = next(i for i, l in enumerate(lines) if l.strip() == "## Probe")
			lines[idx + 1:idx + 1] = ["", "- Trigger: shop.enter", "- Window: 1.5", "- Assert: log_free"]
			p.write_bytes(bri._crlf_bytes("\n".join(lines)))
		bri.write_index(root, skip_git=True)
		return p

	def _args(self, root: Path, **kw: object) -> argparse.Namespace:
		base = {
			"root": str(root), "log": None, "logs_dir": None, "no_default_logs": True,
			"manual": None, "tier": "T1", "note": "", "session": "", "date": "2026-12-27",
			"revert_session": None, "trigger_since": "", "check": False, "self_test": False,
		}
		base.update(kw)
		return argparse.Namespace(**base)

	def test_jsonl_ingest_idempotent_and_auto_tier_guard(self) -> None:
		with tempfile.TemporaryDirectory() as tmp:
			root = Path(tmp)
			ep = self._make_repo(root, verify_mode="auto")
			rid = ep.stem
			log_dir = root / DEFAULT_LOGS_DIR
			log_dir.mkdir()
			(log_dir / "run.jsonl").write_text(
				"\n".join([
					json.dumps({"rc": rid, "session": "s1", "kind": "auto", "tier": "T1", "result": "pass", "detail": "T1 probe ok"}),
					json.dumps({"rc": rid, "session": "s1", "kind": "auto", "tier": "T3", "result": "pass", "detail": "weak T3 probe"}),
				]) + "\n",
				encoding="utf-8",
			)
			# Dry-run writes nothing.
			before = ep.read_bytes()
			code, errs, msg = run_pipeline(self._args(root, check=True))
			self.assertEqual((code, errs), (0, []), msg)
			self.assertEqual(ep.read_bytes(), before)

			# Real run with default RegressionLogs scan.
			code, errs, msg = run_pipeline(self._args(root, no_default_logs=False))
			self.assertEqual((code, errs), (0, []), msg)
			text = ep.read_text(encoding="utf-8")
			self.assertIn("> Play: pass", text)
			self.assertIn("> LastVerified: 2026-12-27", text)
			self.assertIn("weak T3 probe", text)  # recorded, but not decisive

			# Second run idempotent: zero byte changes on entry, plan, and indexes.
			snap = {str(p): p.read_bytes() for p in list(root.glob("**/*.md"))}
			code2, errs2, msg2 = run_pipeline(self._args(root, no_default_logs=False))
			self.assertEqual((code2, errs2), (0, []), msg2)
			self.assertTrue(all(Path(k).read_bytes() == v for k, v in snap.items()), "files changed on idempotent rerun")

			# Session revert restores migration baseline (pending).
			code3, errs3, _ = run_pipeline(self._args(root, revert_session=["s1"]))
			self.assertEqual((code3, errs3), (0, []))
			self.assertIn("> Play: pending", ep.read_text(encoding="utf-8"))
			self.assertNotIn("session=s1", ep.read_text(encoding="utf-8"))

	def test_manual_verdict_reopen_and_malformed_rejected_atomically(self) -> None:
		with tempfile.TemporaryDirectory() as tmp:
			root = Path(tmp)
			ep = self._make_repo(root, verify_mode="manual")
			rid = ep.stem
			# Manual pass works for VerifyMode manual.
			code, errs, _ = run_pipeline(self._args(root, manual=[f"{rid}=pass"], session="eye1", note="eye checked"))
			self.assertEqual((code, errs), (0, []))
			self.assertIn("> Play: pass", ep.read_text(encoding="utf-8"))

			# Reopen with manual pending.
			code, errs, _ = run_pipeline(self._args(root, manual=[f"{rid}=pending"], session="eye2", note="regressed in 0.9"))
			self.assertEqual((code, errs), (0, []))
			self.assertIn("> Play: pending", ep.read_text(encoding="utf-8"))

			# Bad batch (valid + unknown id + invalid tier result) is rejected with zero writes.
			before = ep.read_bytes()
			plan_before = (root / "plans" / "plan-ev-demo-2026-12-20.md").read_bytes()
			code_bad, errs_bad, _ = run_pipeline(self._args(
				root, manual=[f"{rid}=fail", "RC-20260101-nope=pass"], session="bad"
			))
			self.assertEqual(code_bad, 1)
			self.assertTrue(errs_bad)
			self.assertEqual(ep.read_bytes(), before)
			self.assertEqual((root / "plans" / "plan-ev-demo-2026-12-20.md").read_bytes(), plan_before)

	def test_trigger_scan_from_systems_section(self) -> None:
		with tempfile.TemporaryDirectory() as tmp:
			root = Path(tmp)
			ep = self._make_repo(root, verify_mode="manual")
			txt = ep.read_text(encoding="utf-8")
			txt = txt.replace("List touched scripts, prefabs or SO assets.", "ShopUXManager.cs and ShopHudPage.prefab")
			ep.write_bytes(bri._crlf_bytes(txt))

			# Run inside real repo git? Use mock patch on subprocess.run via unittest.mock.
			from unittest import mock
			(root / ".git").mkdir(exist_ok=True)
			fake = subprocess.CompletedProcess(args=[], returncode=0, stdout="Assets/Scripts/UXPrototype/ShopUXManager.cs\n", stderr="")
			with mock.patch("subprocess.run", return_value=fake), mock.patch(
				"build_regression_index._git_tracked_plan_names", return_value={"plan-ev-demo-2026-12-20.md"}
			):
				code, errs, _ = run_pipeline(self._args(root, trigger_since="HEAD~1"))
			self.assertEqual((code, errs), (0, []))
			out = ep.read_text(encoding="utf-8")
			self.assertIn("kind=trigger", out)
			self.assertIn("ShopUXManager.cs", out)
			# Trigger alone never flips Play to pass/fail.
			self.assertIn("> Play: pending", out)


def run_self_test() -> int:
	suite = unittest.defaultTestLoader.loadTestsFromTestCase(_SelfTests)
	res = unittest.TextTestRunner(verbosity=1, stream=sys.stderr).run(suite)
	return 0 if res.wasSuccessful() else 1


def main(argv: list[str] | None = None) -> int:
	parser = build_arg_parser()
	args = parser.parse_args(argv)
	if args.self_test:
		return run_self_test()
	code, errors, summary = run_pipeline(args)
	for e in errors:
		print(f"ERROR: {e}")
	if code != 0:
		return code
	print(summary)
	return 0


if __name__ == "__main__":
	sys.exit(main())
