#!/usr/bin/env python3
# Status: active
# Evidence: docs/SfxIterationGuide.md

"""Summarize SFX attempts from one OneDeck PlayModeTrace session.

SfxTrace writes sfx.jsonl beside the PlayModeTrace log in
CombatLogs/PlayMode/Play_<stamp>/. This script reads that file without
touching the project and reports play frequency, spacing, active-voice overlap,
same-frame stacks, rejection reasons and call origins.

Run from anywhere with the project Python:
	python tools/scripts/analyze_sfx_log.py
	python tools/scripts/analyze_sfx_log.py path/to/Play_.../sfx.jsonl --top 20
	python tools/scripts/analyze_sfx_log.py path/to/Play_... --stacks 12 --json
"""

from __future__ import annotations

import argparse
import json
import math
import sys
from collections import Counter, defaultdict
from pathlib import Path


def _as_int(value: object, default: int = 0) -> int:
	try:
		return int(value)
	except (TypeError, ValueError):
		return default


def _as_float(value: object, default: float = 0.0) -> float:
	try:
		number = float(value)
	except (TypeError, ValueError):
		return default
	return number if math.isfinite(number) else default


def resolve_log_path(argument: str | None) -> Path:
	if argument:
		candidate = Path(argument).expanduser()
		if candidate.is_dir():
			direct = candidate / "sfx.jsonl"
			if direct.is_file():
				return direct
			nested = list(candidate.glob("Play_*/sfx.jsonl"))
			if nested:
				return max(nested, key=lambda path: path.stat().st_mtime)
		return candidate

	roots = [Path(__file__).resolve().parents[2], Path.cwd()]
	for root in roots:
		candidates = list((root / "CombatLogs" / "PlayMode").glob("Play_*/sfx.jsonl"))
		if candidates:
			return max(candidates, key=lambda path: path.stat().st_mtime)
	return Path.cwd() / "CombatLogs" / "PlayMode" / "Play_<stamp>" / "sfx.jsonl"


def load_records(path: Path) -> tuple[list[dict], int]:
	records: list[dict] = []
	malformed = 0
	with path.open("r", encoding="utf-8-sig") as handle:
		for raw_line in handle:
			line = raw_line.strip()
			if not line:
				continue
			try:
				entry = json.loads(line)
			except (json.JSONDecodeError, ValueError):
				malformed += 1
				continue
			if not isinstance(entry, dict):
				malformed += 1
				continue
			if entry.get("type") != "sfx":
				continue
			records.append(entry)
	return records, malformed


def _percentile(sorted_values: list[float], fraction: float) -> float | None:
	if not sorted_values:
		return None
	position = (len(sorted_values) - 1) * fraction
	lower = math.floor(position)
	upper = math.ceil(position)
	if lower == upper:
		return sorted_values[lower]
	weight = position - lower
	return sorted_values[lower] * (1.0 - weight) + sorted_values[upper] * weight


def _active_before(record: dict) -> int:
	active = record.get("activeBefore")
	if isinstance(active, list):
		return len(active)
	return _as_int(record.get("activeCountBefore"))


def _active_after(record: dict) -> int:
	active = record.get("activeAfter")
	if isinstance(active, list):
		return len(active)
	return _active_before(record)


def _same_cue_before(record: dict) -> int:
	value = record.get("sameCueActiveBefore")
	if value is not None:
		return max(0, _as_int(value))
	active = record.get("activeBefore")
	if isinstance(active, list):
		return active.count(record.get("cue"))
	return 0


def summarize(records: list[dict], malformed: int, path: Path, top: int, stack_limit: int, origin_limit: int) -> dict:
	played = [record for record in records if record.get("result") == "played"]
	rejected = [record for record in records if record.get("result") != "played"]
	elapsed_values = [_as_float(record.get("elapsedMs")) for record in records]
	duration_ms = max(elapsed_values) if elapsed_values else 0.0
	duration_minutes = duration_ms / 60000.0
	played_per_minute = len(played) / duration_minutes if duration_minutes > 0.0 else None

	reject_reasons = Counter(str(record.get("reason") or "unknown") for record in rejected)
	by_cue: dict[str, dict] = defaultdict(lambda: {"attempts": 0, "played": 0, "reasons": Counter(), "played_records": []})
	for record in records:
		cue_id = str(record.get("cue") or "invalid")
		bucket = by_cue[cue_id]
		bucket["attempts"] += 1
		if record.get("result") == "played":
			bucket["played"] += 1
			bucket["played_records"].append(record)
		else:
			bucket["reasons"][str(record.get("reason") or "unknown")] += 1

	cues: list[dict] = []
	for cue_id, bucket in by_cue.items():
		played_records = bucket["played_records"]
		gaps_ms: list[float] = []
		previous_ms: float | None = None
		for record in played_records:
			current_ms = _as_float(record.get("elapsedMs"), _as_float(record.get("tMs")))
			if previous_ms is not None:
				gaps_ms.append(max(0.0, current_ms - previous_ms))
			previous_ms = current_ms
		sorted_gaps = sorted(gaps_ms)
		active_before = [_active_before(record) for record in played_records]
		cues.append({
			"cue": cue_id,
			"attempts": bucket["attempts"],
			"played": bucket["played"],
			"rejected": bucket["attempts"] - bucket["played"],
			"rejectReasons": dict(sorted(bucket["reasons"].items())),
			"playedPerMinute": round(bucket["played"] / duration_minutes, 2) if duration_minutes > 0.0 else None,
			"gapP50Ms": round(_percentile(sorted_gaps, 0.50), 2) if sorted_gaps else None,
			"gapP95Ms": round(_percentile(sorted_gaps, 0.95), 2) if sorted_gaps else None,
			"avgActiveBefore": round(sum(active_before) / len(active_before), 2) if active_before else None,
			"sameCueActiveBefore": sum(_same_cue_before(record) for record in played_records),
		})
	cues.sort(key=lambda cue: (-cue["played"], -cue["attempts"], cue["cue"]))

	frame_buckets: dict[int, list[dict]] = defaultdict(list)
	for record in played:
		frame_buckets[_as_int(record.get("frame"), -1)].append(record)
	frames: list[dict] = []
	for frame, frame_records in frame_buckets.items():
		if len(frame_records) < 2:
			continue
		frames.append({
			"frame": frame,
			"elapsedMs": round(_as_float(frame_records[0].get("elapsedMs")), 2),
			"cues": dict(Counter(str(record.get("cue") or "invalid") for record in frame_records)),
		})
	frames.sort(key=lambda frame: (frame["elapsedMs"], frame["frame"]))

	origins: Counter[tuple[str, str]] = Counter()
	origin_played: Counter[tuple[str, str]] = Counter()
	phases: dict[str, list[int]] = defaultdict(lambda: [0, 0])
	for record in records:
		is_played = record.get("result") == "played"
		origin_key = (str(record.get("origin") or "unknown"), str(record.get("phase") or "unknown"))
		origins[origin_key] += 1
		if is_played:
			origin_played[origin_key] += 1
		phase_counts = phases[str(record.get("phase") or "unknown")]
		phase_counts[0] += 1
		if is_played:
			phase_counts[1] += 1
	origin_rows = [
		{"origin": origin, "phase": phase, "attempts": origins[(origin, phase)], "played": origin_played[(origin, phase)]}
		for origin, phase in origins
	]
	origin_rows.sort(key=lambda row: (-row["played"], -row["attempts"], row["origin"], row["phase"]))

	active_after_values = [_active_after(record) for record in played]
	active_before_values = [_active_before(record) for record in played]
	return {
		"log": str(path),
		"records": len(records),
		"malformedLines": malformed,
		"played": len(played),
		"rejected": len(rejected),
		"cueCount": len(cues),
		"originCount": len(origin_rows),
		"durationSeconds": round(duration_ms / 1000.0, 3),
		"playedPerMinute": round(played_per_minute, 2) if played_per_minute is not None else None,
		"avgActiveBefore": round(sum(active_before_values) / len(active_before_values), 2) if active_before_values else None,
		"maxActiveAfter": max(active_after_values) if active_after_values else 0,
		"framesWithMultiplePlayed": len(frames),
		"sameCueOverlapRecords": sum(1 for record in played if _same_cue_before(record) > 0),
		"rejectReasons": dict(sorted(reject_reasons.items())),
		"phases": [
			{"phase": phase, "attempts": counts[0], "played": counts[1]}
			for phase, counts in sorted(phases.items(), key=lambda item: item[0])
		],
		"cues": cues[:top],
		"stacks": frames[:stack_limit],
		"origins": origin_rows[:origin_limit],
	}


def _print_text(summary: dict, top: int, stack_limit: int, origin_limit: int) -> None:
	print(f"SFX trace: {summary['log']}")
	if summary["malformedLines"]:
		print(f"Malformed JSON lines skipped: {summary['malformedLines']}")
	rate = "n/a" if summary["playedPerMinute"] is None else f"{summary['playedPerMinute']:.1f}/min"
	active = "n/a" if summary["avgActiveBefore"] is None else f"{summary['avgActiveBefore']:.2f}"
	duration = summary["durationSeconds"]
	print(f"Attempts: {summary['records']} | played: {summary['played']} | rejected: {summary['rejected']} | duration: {duration:.2f}s | played rate: {rate}")
	print(f"Active voices before play (avg): {active} | max active after play: {summary['maxActiveAfter']} | same-frame stacks: {summary['framesWithMultiplePlayed']} | same-cue overlap records: {summary['sameCueOverlapRecords']}")
	if summary["rejectReasons"]:
		reason_text = ", ".join(f"{reason}={count}" for reason, count in summary["rejectReasons"].items())
		print(f"Rejected reasons: {reason_text}")
	if summary["phases"]:
		phase_text = ", ".join(f"{row['phase']} {row['played']}/{row['attempts']}" for row in summary["phases"])
		print(f"Phases (played/attempts): {phase_text}")
	print("")
	print("Cues by play count (played/attempts, per-minute, gap p50/p95, avg active before):")
	if not summary["cues"]:
		print("  (no records)")
	for cue in summary["cues"]:
		cue_rate = "n/a" if cue["playedPerMinute"] is None else f"{cue['playedPerMinute']:.1f}"
		if cue["gapP50Ms"] is None:
			gap = "n/a"
		else:
			gap = f"{cue['gapP50Ms']:.0f}/{cue['gapP95Ms']:.0f}ms"
		cue_active = "n/a" if cue["avgActiveBefore"] is None else f"{cue['avgActiveBefore']:.2f}"
		rejected_suffix = ""
		if cue["rejectReasons"]:
			rejected_suffix = " | rejected: " + ", ".join(f"{reason}={count}" for reason, count in cue["rejectReasons"].items())
		print(f"  {cue['cue']:<10} {cue['played']:>4}/{cue['attempts']:<4} {cue_rate:>7}/min  gap {gap:<16} active {cue_active:<5} sameCueBefore={cue['sameCueActiveBefore']}{rejected_suffix}")
	if summary["cueCount"] > len(summary["cues"]):
		print(f"  (showing top {top}; use --top to widen)")
	print("")
	if summary["stacks"]:
		print(f"Stacks: multiple played cues in one frame (showing {len(summary['stacks'])}, limit {stack_limit}):")
		for stack in summary["stacks"]:
			cues = ", ".join(f"{cue} x{count}" if count > 1 else cue for cue, count in stack["cues"].items())
			print(f"  frame {stack['frame']}  +{stack['elapsedMs'] / 1000.0:.3f}s  {cues}")
	else:
		print("Stacks: none (no frame contains two played cues)")
	if summary["origins"]:
		print("")
		print(f"Top origins (played/attempts, limit {origin_limit}):")
		for row in summary["origins"]:
			print(f"  {row['played']:>4}/{row['attempts']:<4}  {row['phase']:<10} {row['origin']}")
		if summary["originCount"] > len(summary["origins"]):
			print(f"  (showing top {origin_limit}; use --origins to widen)")
	if origin_limit == 0:
		print("Origins: hidden (--origins 0)")


def main(argv: list[str] | None = None) -> int:
	parser = argparse.ArgumentParser(description="Summarize OneDeck SfxTrace sfx.jsonl play frequency, timing and overlap.")
	parser.add_argument("path", nargs="?", help="sfx.jsonl, its Play_<stamp> session folder, or CombatLogs/PlayMode (default: newest session)")
	parser.add_argument("--top", type=int, default=20, help="max cue rows in output (default: 20)")
	parser.add_argument("--stacks", type=int, default=10, help="max stacked-frame rows in output (default: 10)")
	parser.add_argument("--origins", type=int, default=10, help="max call-origin rows in output (default: 10; 0 hides)")
	parser.add_argument("--json", action="store_true", help="emit the summary as JSON instead of text")
	args = parser.parse_args(argv)
	if args.top < 0 or args.stacks < 0 or args.origins < 0:
		parser.error("--top, --stacks and --origins must be non-negative")
	path = resolve_log_path(args.path)
	if not path.is_file():
		print(f"SFX log not found: {path}", file=sys.stderr)
		print("Run a Play Mode session with PlayModeTrace active, then pass its sfx.jsonl path.", file=sys.stderr)
		return 2
	try:
		records, malformed = load_records(path)
	except OSError as error:
		print(f"Cannot read SFX log {path}: {error}", file=sys.stderr)
		return 2
	summary = summarize(records, malformed, path, args.top, args.stacks, args.origins)
	if args.json:
		print(json.dumps(summary, ensure_ascii=False, indent=2))
	else:
		_print_text(summary, args.top, args.stacks, args.origins)
	return 0


if __name__ == "__main__":
	raise SystemExit(main())
