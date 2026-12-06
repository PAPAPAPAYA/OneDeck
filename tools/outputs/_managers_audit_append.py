# -*- coding: utf-8 -*-
"""Append Managers-batch audit entries to docs/CommentAudit.html.

Data-driven: verdicts live in tools/outputs/_managers_audit_data.txt
(pipe-delimited). The driver:
  1. parses the data file,
  2. re-scans every file with comment_audit_stats.scan_file (fresh block starts),
  3. asserts verdict lines are real block starts and d+r+k == inventory blocks,
  4. auto-truncates q from the actual comment text (never hand-copied),
  5. merges entries into the audit JSON between the script markers,
  6. writes back as CRLF and re-verifies by re-parsing.

Read-only for the audited .cs files; only docs/CommentAudit.html is written.
"""
import json
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
sys.path.insert(0, os.path.join(ROOT, "tools", "scripts"))
import comment_audit_stats as cas  # noqa: E402

DATA = os.path.join(HERE, sys.argv[1]) if len(sys.argv) > 1 else os.path.join(HERE, "_managers_audit_data.txt")
HTML = os.path.join(ROOT, "docs", "CommentAudit.html")
DATE = "2026-12-06"
AUDIT_OPEN = '<script type="application/json" id="audit">'
AUDIT_CLOSE = "</script>"
INV_OPEN = "/*INVENTORY-BEGIN*/"
INV_CLOSE = "/*INVENTORY-END*/"


def parse_data():
    entries, cur = [], None
    with open(DATA, "rb") as f:
        raw = f.read().decode("utf-8")
    assert "`" not in raw, "backtick in data file breaks the page md() renderer"
    for ln, line in enumerate(raw.split("\n"), 1):
        line = line.rstrip("\r")
        if not line:
            continue
        parts = line.split("|")
        tag = parts[0]
        if tag == "F":
            cur = {"path": parts[1], "n": "", "dg": [], "rg": [], "kl": [], "xx": []}
            entries.append(cur)
        elif cur is None:
            raise AssertionError("line %d before any F:" % ln)
        elif tag == "N":
            cur["n"] = parts[1]
        elif tag == "DG":
            ls = [int(x) for x in parts[2].split(",") if x]
            cur["dg"].append({"l": int(parts[1]), "ls": ls, "w": parts[3]})
        elif tag == "RG":
            ls = [int(x) for x in parts[2].split(",") if x]
            cur["rg"].append({"l": int(parts[1]), "ls": ls, "w": parts[3], "f": parts[4]})
        elif tag == "KL":
            cur["kl"].append((int(parts[1]), parts[2]))
        elif tag == "XX":
            cur["xx"].append(parts[1])
        else:
            raise AssertionError("unknown tag on line %d: %r" % (ln, tag))
    return entries


def main():
    entries = parse_data()
    print("parsed %d entries" % len(entries))

    with open(HTML, "rb") as f:
        html = f.read().decode("utf-8")

    inv_txt = html[html.index(INV_OPEN) + len(INV_OPEN): html.index(INV_CLOSE)]
    inventory = {}
    for row in json.loads(inv_txt):
        inventory[row[0]] = row[4]  # blocks

    a0 = html.index(AUDIT_OPEN) + len(AUDIT_OPEN)
    a1 = html.index(AUDIT_CLOSE, a0)
    audit = json.loads(html[a0:a1])
    for e in entries:
        if e["path"] in audit:
            raise AssertionError("entry already exists: " + e["path"])

    errors = []
    for e in entries:
        path = e["path"]
        if path not in inventory:
            errors.append("%s: not in inventory" % path)
            continue
        full = os.path.join(ROOT, path.replace("/", os.sep))
        scanned = cas.scan_file(full)
        starts = {b["start"] for b in scanned["_blocks"]}
        texts = {b["start"]: [t for t in b["texts"] if t] for b in scanned["_blocks"]}
        if scanned["blocks"] != inventory[path]:
            errors.append("%s: fresh blocks %d != inventory %d"
                          % (path, scanned["blocks"], inventory[path]))
        dl, rl = [], []
        for g in e["dg"]:
            dl.extend([g["l"]] + g["ls"])
        for g in e["rg"]:
            rl.extend([g["l"]] + g["ls"])
        for ln_ in dl + rl + [k for k, _ in e["kl"]]:
            if ln_ not in starts:
                errors.append("%s: line %d is not a comment-block start" % (path, ln_))
        overlap = sorted(set(dl) & set(rl))
        if overlap:
            errors.append("%s: lines both d and r: %s" % (path, overlap))
        k = scanned["blocks"] - len(dl) - len(rl)
        if k < 0:
            errors.append("%s: verdicts (%d+%d) exceed blocks %d"
                          % (path, len(dl), len(rl), scanned["blocks"]))
        e["counts"] = (k, len(dl), len(rl))
        e["texts"] = texts
        e["tagline"] = lambda ts: next(
            (t for t in ts if t and not re.match(r"^</?[a-zA-Z][\w]*>\s*$", t)), "")

    if errors:
        print("VALIDATION FAILED (%d):" % len(errors))
        for msg in errors:
            print("  " + msg)
        sys.exit(1)

    new_keys = []
    for e in entries:
        k, d, r = e["counts"]
        findings = []
        for g in e["dg"]:
            group = [g["l"]] + g["ls"]
            item = {"v": "d", "l": g["l"]}
            if g["ls"]:
                item["ls"] = g["ls"]
            qt = e["texts"].get(g["l"]) or [""]
            base = e["tagline"](qt) or qt[0]
            q = base[:50]
            item["q"] = q + ("…" if len(base) > 50 else "")
            item["w"] = g["w"]
            item["f"] = ("%d 条全删。" % len(group)) if len(group) > 1 else "删除。"
            findings.append(item)
        for g in e["rg"]:
            item = {"v": "r", "l": g["l"]}
            if g["ls"]:
                item["ls"] = g["ls"]
            qt = e["texts"].get(g["l"]) or [""]
            base = e["tagline"](qt) or qt[0]
            q = base[:50]
            item["q"] = q + ("…" if len(base) > 50 else "")
            item["w"] = g["w"]
            item["f"] = g["f"]
            findings.append(item)
        audited = d + r > 0
        entry = {
            "d": DATE,
            "st": "audited" if audited else "clean",
            "n": e["n"],
            "c": {"k": k, "d": d, "r": r, "x": len(e["xx"]), "a": 0},
            "f": findings,
            "k": [[str(ln_), label] for ln_, label in e["kl"]],
            "x": list(e["xx"]),
        }
        audit[e["path"]] = entry
        new_keys.append((e["path"], entry["st"], k, d, r, len(e["xx"])))

    dumped = json.dumps(audit, ensure_ascii=False, indent="\t")
    dumped = dumped.replace("\n", "\r\n")
    new_html = html[:a0] + "\r\n" + dumped + "\r\n" + html[a1:]

    with open(HTML, "wb") as f:
        f.write(new_html.encode("utf-8"))

    # Re-verify from disk.
    with open(HTML, "rb") as f:
        back = f.read()
    assert back.count(b"\n") == back.count(b"\r\n"), "lone LF introduced"
    b0 = back.decode("utf-8")
    j0 = b0.index(AUDIT_OPEN) + len(AUDIT_OPEN)
    j1 = b0.index(AUDIT_CLOSE, j0)
    reparsed = json.loads(b0[j0:j1])
    assert len(reparsed) == len(audit), "entry count changed on rewrite"
    for path in reparsed:
        assert path in inventory, "unknown path in final json: " + path

    tot_d = tot_r = tot_x = tot_k = clean = 0
    print("\nappended %d entries:" % len(new_keys))
    for path, st, k, d, r, x in new_keys:
        tot_k += k
        tot_d += d
        tot_r += r
        tot_x += x
        clean += 1 if st == "clean" else 0
        print("  %-64s %-8s k=%-3d d=%-3d r=%d x=%d" % (path.rsplit("/", 1)[-1], st, k, d, r, x))
    print("\nTotals: keep=%d delete=%d rewrite=%d notes=%d clean-files=%d/%d"
          % (tot_k, tot_d, tot_r, tot_x, clean, len(new_keys)))
    print("HTML size: %d bytes, CRLF ok, audit entries now %d" % (len(back), len(reparsed)))


if __name__ == "__main__":
    main()
