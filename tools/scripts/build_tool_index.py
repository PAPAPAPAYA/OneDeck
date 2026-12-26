#!/usr/bin/env python3
# Status: active
# Evidence: AGENTS.md; docs/ToolIndex.md

"""Generate docs/ToolIndex.md from tool script Status headers and validate them.

Single source of truth is the contiguous Status block in the top 40 lines of each script:
Status header: Status: active|reference|deprecated|archived (prefixed with # for py/ps1, // for js, rem for bat)
Fields: Evidence (required for active), Superseded-By (for deprecated, or Note),
and Note (required for reference and archived; explains why kept or what replaces it).

The dated-twin convention is abolished: recurring tools write fixed-path files only,
and --check fails if dated twins or dated_output call sites reappear.
"""

from __future__ import annotations

import argparse
import ast
import io
import re
import sys
import tempfile
import tokenize
import unittest
from collections import Counter
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
STATUSES = ("active", "reference", "deprecated", "archived")
SCRIPT_SUFFIXES = (".py", ".js", ".bat", ".ps1")
MAX_HEADER_LINE = 40

INDEX_REL_PATH = "docs/ToolIndex.md"
ARCHIVE_REL_DIR = "tools/archive"
TWINS_DIR_REL = "tools/outputs"
HELPER_REL_PATH = "tools/scripts/" + "dated_" + "output.py"
SELF_REL_PATH = "tools/scripts/build_tool_index.py"

DATED_TWIN_NAME_RE = re.compile(r"_\d{8}_\d{6}\.[^.]+$")
LEGACY_DASH_TWIN_RE = re.compile(r"^notion_40db_rows_\d{4}-\d{2}-\d{2}\.json$")
# Built by concatenation so this guard module never matches its own literal scan.
FORBIDDEN_TWIN_TOKENS = ("dated_" + "output", "alias_copy(", "Dated-artifact convention")
PATH_PREFIXES = ("tools/", "docs/", "Assets/", ".agents/", "server/")
FIELD_KEYS = ("Status", "Evidence", "Superseded-By", "Note")


def _comment_re(suffix: str, body: str, flags: int = 0) -> re.Pattern[str]:
	if suffix == ".js":
		return re.compile(r"^//[ \t]*" + body + r"[ \t]*$", flags)
	if suffix == ".bat":
		return re.compile(r"^rem[ \t]*" + body + r"[ \t]*$", flags | re.IGNORECASE)
	return re.compile(r"^#[ \t]*" + body + r"[ \t]*$", flags)


def _status_re(suffix: str) -> re.Pattern[str]:
	return _comment_re(suffix, r"Status:\s*(\S+)")


def _field_re(suffix: str) -> re.Pattern[str]:
	return _comment_re(suffix, r"(Evidence|Superseded-By|Note):\s*(.*?)")


def _status_line_any_re(suffix: str) -> re.Pattern[str]:
	return _comment_re(suffix, r"Status:.*")


def _normalize_lf(text: str) -> str:
	return text.replace("\r\n", "\n").replace("\r", "\n")


def _prefix_token(suffix: str) -> str:
	return "//" if suffix == ".js" else ("rem" if suffix == ".bat" else "#")


def upsert_header(text: str, suffix: str, fields: dict[str, str]) -> str:
	status = fields.get("status", "")
	if status not in STATUSES:
		raise ValueError(f"invalid status: {status}")

	lines = _normalize_lf(text).split("\n")
	status_re = _status_re(suffix)
	field_re = _field_re(suffix)
	tok = _prefix_token(suffix)

	# Strip an existing contiguous header block plus the blank separator we emit after it.
	for i, line in enumerate(lines):
		if status_re.match(line):
			j = i
			while j < len(lines) and (status_re.match(lines[j]) or field_re.match(lines[j])):
				j += 1
			if j < len(lines) and lines[j].strip() == "":
				j += 1
			del lines[i:j]
			break

	insert_pos = 0
	if suffix in (".py", ".ps1"):
		while insert_pos < len(lines) and insert_pos < 2:
			l = lines[insert_pos].strip()
			if l.startswith("#!") or "coding" in l and l.startswith("#"):
				insert_pos += 1
			else:
				break
	elif suffix == ".js":
		if lines and lines[0].strip().startswith("#!"):
			insert_pos = 1
		if insert_pos < len(lines) and lines[insert_pos].strip() in ("'use strict';", '"use strict";'):
			insert_pos += 1
	elif suffix == ".bat":
		if lines and lines[0].strip().lower().startswith("@echo off"):
			insert_pos = 1

	while insert_pos < len(lines) and lines[insert_pos].strip() == "":
		del lines[insert_pos]

	block = [f"{tok} Status: {status}"]
	if fields.get("evidence", "").strip():
		block.append(f"{tok} Evidence: {fields['evidence'].strip()}")
	if fields.get("superseded_by", "").strip():
		block.append(f"{tok} Superseded-By: {fields['superseded_by'].strip()}")
	if fields.get("note", "").strip():
		block.append(f"{tok} Note: {fields['note'].strip()}")
	if insert_pos < len(lines):
		block.append("")
	lines[insert_pos:insert_pos] = block
	return "\n".join(lines)


def parse_header(text: str, rel_path: str, suffix: str) -> tuple[dict | None, list[str]]:
	errors: list[str] = []
	lines = _normalize_lf(text).split("\n")
	status_re = _status_re(suffix)
	field_re = _field_re(suffix)
	status_any_re = _status_line_any_re(suffix)

	doc_span: tuple[int, int] | None = None
	if suffix == ".py":
		try:
			tree = ast.parse("\n".join(lines))
			doc = ast.get_docstring(tree, clean=False)
			if doc is not None and tree.body and isinstance(tree.body[0], ast.Expr):
				node = tree.body[0]
				doc_span = (node.lineno - 1, (node.end_lineno or node.lineno) - 1)
		except SyntaxError:
			pass

	all_status_lines = [
		i for i, l in enumerate(lines)
		if status_any_re.match(l) and not (doc_span and doc_span[0] <= i <= doc_span[1])
	]
	if not all_status_lines:
		if rel_path.startswith(ARCHIVE_REL_DIR + "/"):
			return None, ["script under tools/archive/ must carry a Status header (archived or deprecated)"]
		return None, []
	if len(all_status_lines) > 1:
		return None, ["multiple Status header lines found"]
	idx = all_status_lines[0]
	if idx >= MAX_HEADER_LINE:
		return None, [f"Status header must be within top {MAX_HEADER_LINE} lines (found at line {idx + 1})"]
	m = status_re.match(lines[idx])
	if not m:
		return None, ["Status line has empty or malformed value"]

	raw_fields: dict[str, str] = {}
	seen: set[str] = set()
	j = idx
	while j < len(lines):
		line = lines[j]
		fm = field_re.match(line)
		if j != idx and not fm:
			break
		key = "Status" if j == idx else fm.group(1)  # type: ignore[union-attr]
		val = (m.group(1) if j == idx and m else (fm.group(2) if fm else "")).strip()
		if key in seen:
			errors.append(f"duplicate header field: {key}")
		seen.add(key)
		raw_fields[key] = val
		j += 1

	status = raw_fields.get("Status", "")
	evidence = raw_fields.get("Evidence", "")
	superseded_by = raw_fields.get("Superseded-By", "")
	note = raw_fields.get("Note", "")

	if status not in STATUSES:
		errors.append(f"invalid Status '{status}' (expected one of {', '.join(STATUSES)})")

	for key, val in raw_fields.items():
		if not val:
			errors.append(f"{key} value must not be empty")
		elif not val.isascii():
			errors.append(f"{key} value must be English/ASCII (no non-ASCII or mojibake characters)")

	if status == "active":
		if not evidence:
			errors.append("Evidence is required for Status: active")
		if superseded_by:
			errors.append("Superseded-By is not allowed for Status: active (use Status: deprecated)")
	elif status == "reference":
		if not note:
			errors.append("Note is required for Status: reference")
	elif status == "deprecated":
		if not superseded_by and not note:
			errors.append("Superseded-By or Note is required for Status: deprecated")
	elif status == "archived":
		if not note:
			errors.append("Note is required for Status: archived")

	if superseded_by.startswith(PATH_PREFIXES):
		raw_fields["_check_path"] = re.split(r"[;\s]", superseded_by, maxsplit=1)[0]

	rec = {
		"path": rel_path,
		"status": status,
		"evidence": evidence,
		"superseded_by": superseded_by,
		"note": note,
		"indexed": True,
		"_check_path": raw_fields.get("_check_path", ""),
	}
	return rec, errors


def _check_python_source(text_lf: str, rel_path: str) -> list[str]:
	errors: list[str] = []
	try:
		compile(text_lf, rel_path, "exec")
	except (SyntaxError, ValueError) as exc:
		return [f"python compile() failed: {exc}"]
	try:
		for tok in tokenize.generate_tokens(io.StringIO(text_lf).readline):
			if tok.type == tokenize.INDENT and " " in tok.string:
				errors.append(f"INDENT token at line {tok.start[0]} mixes spaces (use leading tabs only)")
				break
	except (tokenize.TokenError, IndentationError) as exc:
		errors.append(f"tokenize failed: {exc}")
	return errors


def _script_rel_paths(root: Path) -> list[str]:
	found: set[str] = set()
	tools_dir = root / "tools"
	if tools_dir.is_dir():
		for p in tools_dir.rglob("*"):
			if p.is_file() and p.suffix in SCRIPT_SUFFIXES and "__pycache__" not in p.parts:
				found.add(p.relative_to(root).as_posix())
	skills_dir = root / ".agents" / "skills"
	if skills_dir.is_dir():
		for scripts_dir in skills_dir.glob("*/scripts"):
			if scripts_dir.is_dir():
				for p in scripts_dir.rglob("*"):
					if p.is_file() and p.suffix in SCRIPT_SUFFIXES and "__pycache__" not in p.parts:
						found.add(p.relative_to(root).as_posix())
	return sorted(found)


def _git_tracked_rel_paths(root: Path) -> set[str] | None:
	# Only git-tracked scripts belong in ToolIndex.md; untracked local scripts would make
	# committed docs/ToolIndex.md stale on every other checkout.
	if not (root / ".git").exists():
		return None
	import subprocess
	try:
		proc = subprocess.run(
			["git", "-C", str(root), "ls-files", "-z", "--cached"],
			capture_output=True, check=False,
		)
	except OSError:
		return None
	if proc.returncode != 0:
		return None
	return {s for s in proc.stdout.decode("utf-8", errors="replace").split("\0") if s}


def collect_and_validate(root: Path) -> tuple[list[dict], list[str]]:
	records: list[dict] = []
	errors: list[str] = []

	helper = root / HELPER_REL_PATH
	if helper.exists():
		errors.append(f"{HELPER_REL_PATH} still exists (dated-twin rule abolished; remove helper and call sites)")

	twins_out = root / TWINS_DIR_REL
	if twins_out.is_dir():
		for p in sorted(twins_out.iterdir()):
			if p.is_file() and (DATED_TWIN_NAME_RE.search(p.name) or LEGACY_DASH_TWIN_RE.search(p.name)):
				errors.append(f"{p.relative_to(root).as_posix()}: dated-twin file exists (overwritten fixed-path files only; delete twin)")

	archive_dir = root / ARCHIVE_REL_DIR

	all_rel_paths = _script_rel_paths(root)
	tracked = _git_tracked_rel_paths(root)
	rel_paths = [r for r in all_rel_paths if tracked is None or r in tracked]
	if not (root / "tools").is_dir():
		return [], [f"missing directory: {root / 'tools'}"]

	# Twin-token scan covers every script in tools/ (even unindexed ones) except archive and self.
	for rel in all_rel_paths:
		if rel == SELF_REL_PATH or rel.startswith(ARCHIVE_REL_DIR + "/"):
			continue
		raw_for_tok = (root / rel).read_bytes()
		text_for_tok = raw_for_tok.decode("utf-8", errors="replace")
		for token in FORBIDDEN_TWIN_TOKENS:
			if token in text_for_tok:
				errors.append(f"{rel}: references abolished dated-twin convention ({token}); write fixed-path outputs only")

	for rel in rel_paths:
		p = root / rel
		raw = p.read_bytes()
		lf_only = raw.count(b"\n") != raw.count(b"\r\n") or b"\r\r" in raw
		try:
			text = raw.decode("utf-8-sig")
		except UnicodeDecodeError as exc:
			errors.append(f"{rel}: not valid UTF-8 ({exc})")
			continue

		rec, errs = parse_header(text, rel, p.suffix)
		for e in errs:
			errors.append(f"{rel}: {e}")

		if rec is None:
			records.append({
				"path": rel,
				"status": "",
				"evidence": "",
				"superseded_by": "",
				"note": "",
				"lines": len(_normalize_lf(text).splitlines()),
				"indexed": False,
			})
			continue

		if lf_only:
			errors.append(f"{rel}: headered script must use CRLF line endings")
		if p.suffix == ".py":
			for e in _check_python_source(_normalize_lf(text), rel):
				errors.append(f"{rel}: {e}")
		if rec["_check_path"] and not (root / rec["_check_path"]).exists():
			errors.append(f"{rel}: Superseded-By target '{rec['_check_path']}' does not exist")

		records.append(rec)

	return records, errors


def _cell(text: str) -> str:
	return (text or "").replace("|", "\\|").replace("\n", " ").strip()


def render_index(records: list[dict]) -> str:
	indexed = [r for r in records if r["indexed"]]
	unindexed = [r for r in records if not r["indexed"]]
	counts = Counter(r["status"] for r in indexed)

	lines = [
		"# Tool Index",
		"",
		"<!-- Generated by tools/scripts/build_tool_index.py from tool script Status headers. Do not edit by hand. -->",
		"Source of truth: the top `Status` header block in each tool script. Rebuild with `python tools/scripts/build_tool_index.py`; validate with `python tools/scripts/build_tool_index.py --check`.",
		"",
		"## Summary",
		"",
		"| Status | Count |",
		"| --- | --- |",
	]
	for s in STATUSES:
		lines.append(f"| `{s}` | {counts.get(s, 0)} |")
	lines.append(f"| `unindexed` (pending triage) | {len(unindexed)} |")
	lines.append(f"| **Indexed total** | **{len(indexed)}** |")
	lines.append(f"| **All tracked scripts** | **{len(records)}** |")
	lines.append("")

	lines += [
		"## Maintenance Rules",
		"",
		"- **Header block**: contiguous comment block within the top 40 lines — `# Status:` / `// Status:` / `rem Status:` (for `.bat`, after `@echo off`; for `.js` with `'use strict';`, after that line so the directive is preserved; for Python, `upsert_header` places it after shebang/coding cookie and before the module docstring). Fields: `Evidence`, `Superseded-By`, `Note` (ASCII/English only, each on one line).",
		"- **Statuses**: `active` = maintained current entry point (requires `Evidence`); `reference` = kept model, companion test, or frozen-baseline tool rather than a general entry point (requires `Note`); `deprecated` = superseded, do not use for new work (requires `Superseded-By` or `Note`); `archived` = retired historical script (requires `Note`). Scripts physically under `tools/archive/` must be `archived` or `deprecated`.",
		"- **Format gate**: every headered script must be UTF-8 and CRLF; headered `.py` files must pass `compile()` and use leading tabs (no spaces in `INDENT` tokens).",
		"- **Dated twins are abolished**: recurring tools overwrite fixed-path outputs only; git commit history archives snapshots (`consistency_report_<YYYY-MM-DD>.html` is a daily human report, not a snapshot twin). `tools/scripts/dated_output.py`, `alias_copy()`, `<stem>_<YYYYMMDD_HHMMSS>.<ext>` copies, and dated `notion_40db_rows_<YYYY-MM-DD>.json` snapshots in `tools/outputs/` are forbidden — `--check` fails if they reappear.",
		"- **Scope hygiene**: one-off patch scripts and scratch outputs belong in `.agent_workspace/` or `%TEMP%`, not in `tools/`. Rows under `Unindexed Scripts` are inventoried but not yet classified — do not treat them as endorsed active tools.",
		"- **Tracked-only indexing**: only scripts tracked by git (`git ls-files --cached`) appear in this index and in `--check` freshness checks, so untracked local scripts never make a committed index stale. `git add` new tool scripts before rebuilding the index.",
		"",
	]

	groups = [
		("active", "## Active Tools", ("Tool", "Evidence", "Note")),
		("reference", "## Reference Tools", ("Tool", "Evidence", "Note")),
		("deprecated", "## Deprecated Tools", ("Tool", "Superseded by", "Note")),
		("archived", "## Archived Tools", ("Tool", "Note")),
	]
	for status, heading, cols in groups:
		sub = sorted((r for r in indexed if r["status"] == status), key=lambda r: r["path"])
		lines += [heading, ""]
		if not sub:
			lines += ["(none)", ""]
			continue
		lines.append("| " + " | ".join(cols) + " |")
		lines.append("| " + " | ".join("---" for _ in cols) + " |")
		for r in sub:
			link = f"[{_cell(r['path'])}](../{_cell(r['path'])})"
			if status == "active":
				row = [link, _cell(r["evidence"]), _cell(r["note"])]
			elif status == "reference":
				row = [link, _cell(r["evidence"]), _cell(r["note"])]
			elif status == "deprecated":
				row = [link, _cell(r["superseded_by"]), _cell(r["note"])]
			else:
				row = [link, _cell(r["note"])]
			lines.append("| " + " | ".join(row) + " |")
		lines.append("")

	lines += [
		"## Unindexed Scripts (pending triage)",
		"",
		"These scripts have no top `Status:` header yet. Absence from Active/Deprecated above means **unclassified**, not dead.",
		"",
		"| Tool | Lines |",
		"| --- | --- |",
	]
	for r in sorted(unindexed, key=lambda r: r["path"]):
		lines.append(f"| [{_cell(r['path'])}](../{_cell(r['path'])}) | {r['lines']} |")
	lines.append("")
	return "\n".join(lines)


def run_check(root: Path) -> tuple[int, int, list[str]]:
	records, errors = collect_and_validate(root)
	indexed_count = sum(1 for r in records if r["indexed"])
	expected = render_index(records).replace("\n", "\r\n").encode("utf-8")
	index_path = root / INDEX_REL_PATH
	if not index_path.is_file():
		errors.append(f"missing {INDEX_REL_PATH}; run python tools/scripts/build_tool_index.py")
	elif index_path.read_bytes() != expected:
		errors.append(f"{INDEX_REL_PATH} is stale or not CRLF; run python tools/scripts/build_tool_index.py")
	return indexed_count, len(records), errors


class _SelfTests(unittest.TestCase):
	def setUp(self) -> None:
		self.tmp = tempfile.TemporaryDirectory()
		self.root = Path(self.tmp.name)
		(self.root / "tools" / "scripts").mkdir(parents=True)
		(self.root / "tools" / "outputs").mkdir(parents=True)
		(self.root / "docs").mkdir(parents=True)

	def tearDown(self) -> None:
		self.tmp.cleanup()

	def _write(self, rel: str, text: str, crlf: bool = True) -> None:
		p = self.root / rel
		p.parent.mkdir(parents=True, exist_ok=True)
		if crlf:
			text = _normalize_lf(text).replace("\n", "\r\n")
		p.write_bytes(text.encode("utf-8"))

	def test_upsert_preserves_docstring_shebang_and_use_strict(self) -> None:
		src = '#!/usr/bin/env python3\n# -*- coding: utf-8 -*-\n"""Module docstring."""\n\nX = 1\n'
		fields = {"status": "active", "evidence": "docs/X.md"}
		out = upsert_header(src, ".py", fields)
		self.assertEqual(out, upsert_header(out, ".py", fields))
		self.assertEqual(ast.get_docstring(ast.parse(out)), "Module docstring.")
		compile(out, "x.py", "exec")
		lines = out.split("\n")
		self.assertEqual(lines[0], "#!/usr/bin/env python3")
		self.assertEqual(lines[1], "# -*- coding: utf-8 -*-")
		self.assertEqual(lines[2], "# Status: active")

		js = "'use strict';\nconst x = 1;\n"
		js_out = upsert_header(js, ".js", fields)
		self.assertEqual(js_out.split("\n")[0], "'use strict';")
		self.assertEqual(js_out.split("\n")[1], "// Status: active")
		self.assertEqual(js_out, upsert_header(js_out, ".js", fields))

		bat = "@echo off\nsetlocal\n"
		bat_out = upsert_header(bat, ".bat", fields)
		self.assertEqual(bat_out.split("\n")[0], "@echo off")
		self.assertEqual(bat_out.split("\n")[1], "rem Status: active")

		doc_like = '"""\nExample:\n# Status: active\n\t# Status: active\n"""\nX = 1\n'
		rec_doc, errs_doc = parse_header(doc_like, "tools/doc.py", ".py")
		self.assertIsNone(rec_doc)
		self.assertEqual(errs_doc, [])
		indented_only = "def f():\n\t# Status: active\n\tpass\n"
		rec_ind, errs_ind = parse_header(indented_only, "tools/ind.py", ".py")
		self.assertIsNone(rec_ind)
		self.assertEqual(errs_ind, [])

	def test_status_specific_rules_and_ascii(self) -> None:
		_, e1 = parse_header("# Status: active\n", "tools/x.py", ".py")
		self.assertTrue(any("Evidence is required" in e for e in e1))
		_, e2 = parse_header("# Status: reference\n", "tools/x.py", ".py")
		self.assertTrue(any("Note is required" in e for e in e2))
		_, e3 = parse_header("# Status: archived\n", "tools/x.py", ".py")
		self.assertTrue(any("Note is required" in e for e in e3))
		_, e4 = parse_header("# Status: deprecated\n", "tools/x.py", ".py")
		self.assertTrue(e4)
		_, e5 = parse_header("# Status: active\n# Evidence: docs/a.md\n# Superseded-By: tools/y.py\n", "tools/x.py", ".py")
		self.assertTrue(any("not allowed for Status: active" in e for e in e5))
		_, e6 = parse_header("# Status: active\n# Evidence: docs/—bad.md\n", "tools/x.py", ".py")
		self.assertTrue(any("ASCII" in e for e in e6))
		_, e7 = parse_header("# Status: done\n", "tools/x.py", ".py")
		self.assertTrue(any("invalid Status" in e for e in e7))

	def test_duplicates_position_and_unknown_fields(self) -> None:
		_, e1 = parse_header("# Status: active\n# Evidence: a\n\n# Status: active\n", "tools/x.py", ".py")
		self.assertTrue(any("multiple Status" in e for e in e1))
		src = "# filler\n" * 45 + "# Status: archived\n# Note: old\n"
		_, e2 = parse_header(src, "tools/x.py", ".py")
		self.assertTrue(any("top 40" in e for e in e2))
		_, e3 = parse_header("# Status: active\n# Evidence:\n", "tools/x.py", ".py")
		self.assertTrue(any("must not be empty" in e for e in e3))

	def test_python_tab_and_crlf_and_compile_gate(self) -> None:
		self._write("tools/scripts/spaced.py", "# Status: active\n# Evidence: docs/a.md\ndef f():\n    return 1\n")
		_, errs = collect_and_validate(self.root)
		self.assertTrue(any("mixes spaces" in e for e in errs))

		(self.root / "tools/scripts/spaced.py").unlink()
		self._write("tools/scripts/docstring_space.py", '# Status: active\n# Evidence: docs/a.md\n"""\n  indented doc line\n"""\n\ndef f():\n\treturn 1\n')
		_, errs2 = collect_and_validate(self.root)
		self.assertEqual(errs2, [])

		self._write("tools/scripts/lf.py", "# Status: active\n# Evidence: docs/a.md\nx = 1\n", crlf=False)
		self._write("tools/scripts/syntax.py", "# Status: active\n# Evidence: docs/a.md\ndef broken(:\n")
		_, errs3 = collect_and_validate(self.root)
		self.assertTrue(any("lf.py: headered script must use CRLF" in e for e in errs3))
		self.assertTrue(any("syntax.py: python compile() failed" in e for e in errs3))

	def test_dated_twin_resurrection_guards(self) -> None:
		self._write("tools/scripts/dated_" + "output.py", "def alias_copy(p, ts=None):\n\treturn p\n")
		self._write("tools/outputs/unity_cards_40_20261226_215500.json", "{}")
		self._write("tools/outputs/notion_40db_rows_2026-08-30.json", "{}")
		self._write("tools/outputs/unindexed_helper.py", "from dated_" + "output import alias_copy\n")
		_, errs = collect_and_validate(self.root)
		joined = "\n".join(errs)
		self.assertIn(HELPER_REL_PATH + " still exists", joined)
		self.assertIn("dated-twin file exists", joined)
		self.assertIn("unindexed_helper.py: references abolished dated-twin convention", joined)

	def test_archive_and_superseded_path_and_unindexed_render(self) -> None:
		self._write("tools/archive/old.py", "# Status: archived\n# Note: retired model\nx = 1\n")
		self._write("tools/archive/unlabeled.py", "x = 2\n")
		self._write("tools/scripts/new_tool.py", "# Status: active\n# Evidence: docs/a.md\nx = 3\n")
		self._write("tools/scripts/old_dep.py", "# Status: deprecated\n# Superseded-By: tools/scripts/new_tool.py\nx = 4\n")
		self._write("tools/scripts/bad_dep.py", "# Status: deprecated\n# Superseded-By: tools/scripts/nope_missing.py\nx = 5\n")
		self._write("tools/scripts/unindexed.py", "x = 6\n")
		records, errs = collect_and_validate(self.root)
		joined = "\n".join(errs)
		self.assertIn("tools/archive/unlabeled.py: script under tools/archive/ must carry a Status header", joined)
		self.assertTrue(any("nope_missing.py" in e and "does not exist" in e for e in errs))
		rendered = render_index(records)
		self.assertIn("| `active` | 1 |", rendered)
		self.assertIn("| `archived` | 1 |", rendered)
		self.assertIn("| `deprecated` | 2 |", rendered)
		self.assertIn("## Unindexed Scripts (pending triage)", rendered)
		self.assertIn("[tools/scripts/unindexed.py](../tools/scripts/unindexed.py)", rendered)
		self.assertNotIn("unindexed` (pending triage) | 0", rendered)

	def test_check_detects_missing_and_stale_index(self) -> None:
		self._write("tools/scripts/a.py", "# Status: active\n# Evidence: docs/a.md\nx = 1\n")
		_, _, errs1 = run_check(self.root)
		self.assertTrue(any("missing docs/ToolIndex.md" in e for e in errs1))
		out = render_index(collect_and_validate(self.root)[0]).replace("\n", "\r\n").encode("utf-8")
		(self.root / INDEX_REL_PATH).write_bytes(out)
		idx2, _, errs2 = run_check(self.root)
		self.assertEqual(idx2, 1)
		self.assertEqual(errs2, [])
		(self.root / INDEX_REL_PATH).write_bytes(b"stale\n")
		_, _, errs3 = run_check(self.root)
		self.assertTrue(any("is stale" in e for e in errs3))

	def test_js_without_header_is_unindexed(self) -> None:
		self._write("tools/outputs/plain.js", "'use strict';\nconsole.log(1);\n")
		records, errs = collect_and_validate(self.root)
		self.assertEqual(errs, [])
		self.assertEqual(len(records), 1)
		self.assertFalse(records[0]["indexed"])

	def test_untracked_scripts_excluded_from_index_when_git_present(self) -> None:
		import subprocess
		init = subprocess.run(["git", "-C", str(self.root), "init", "-q"], capture_output=True)
		if init.returncode != 0:
			self.skipTest("git unavailable in test environment")
		self._write("tools/scripts/tracked.py", "# Status: active\n# Evidence: docs/a.md\nx = 1\n")
		add = subprocess.run(["git", "-C", str(self.root), "add", "tools/scripts/tracked.py"], capture_output=True)
		self.assertEqual(add.returncode, 0, add.stderr.decode("utf-8", errors="replace"))
		# Untracked headered script, untracked headerless archive script: both must be ignored.
		self._write("tools/scripts/untracked.py", "# Status: active\n# Evidence: docs/missing.md\nx = 2\n")
		self._write("tools/archive/untracked_nohdr.py", "x = 3\n")
		records, errs = collect_and_validate(self.root)
		self.assertEqual(errs, [], errs)
		self.assertEqual([r["path"] for r in records], ["tools/scripts/tracked.py"])
		out = render_index(records).replace("\n", "\r\n").encode("utf-8")
		(self.root / INDEX_REL_PATH).write_bytes(out)
		idx, total, check_errs = run_check(self.root)
		self.assertEqual((idx, total, check_errs), (1, 1, []))


def run_self_test() -> int:
	suite = unittest.defaultTestLoader.loadTestsFromTestCase(_SelfTests)
	res = unittest.TextTestRunner(verbosity=1, stream=sys.stderr).run(suite)
	return 0 if res.wasSuccessful() else 1


def main() -> int:
	parser = argparse.ArgumentParser(description=__doc__)
	parser.add_argument("--check", action="store_true", help="read-only validation of Status headers, dated-twin ban, and index freshness")
	parser.add_argument("--self-test", action="store_true", help="run unit tests on temporary fixtures without touching repo files")
	args = parser.parse_args()

	if args.self_test:
		return run_self_test()

	if args.check:
		indexed, total, errors = run_check(ROOT)
		if errors:
			for e in errors:
				print(f"ERROR: {e}")
			print(f"Tool index check FAILED ({len(errors)} error(s)).")
			return 1
		print(f"Tool index check OK ({indexed} indexed, {total - indexed} unindexed pending triage; {INDEX_REL_PATH} up to date; dated-twin ban enforced).")
		return 0

	records, errors = collect_and_validate(ROOT)
	if errors:
		for e in errors:
			print(f"ERROR: {e}")
		print(f"Refusing to write {INDEX_REL_PATH} until {len(errors)} header/convention error(s) are fixed.")
		return 1

	out = render_index(records).replace("\n", "\r\n").encode("utf-8")
	(ROOT / INDEX_REL_PATH).write_bytes(out)
	indexed = sum(1 for r in records if r["indexed"])
	print(f"Wrote {INDEX_REL_PATH} ({indexed} indexed, {len(records) - indexed} unindexed).")
	return 0


if __name__ == "__main__":
	raise SystemExit(main())
