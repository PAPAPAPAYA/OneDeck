# -*- coding: utf-8 -*-
"""Rewrite the q-resolution block in _audit_landing.py (driver-generation
tolerant matching). One-shot patcher."""
import io
import re

P = 'tools/outputs/_audit_landing.py'
src = io.open(P, 'rb').read().decode('utf-8')

pat = re.compile(
	"\t\tfor item in work\\[path\\]:\n"
	"\t\t\tq = item\\[\"q\"\\]\n"
	".*?"
	'gone\\.append\\("%s L%d %r" % \\(path, item\\["l"\\], q\\[:40\\]\\)\\)\n',
	re.S)
m = pat.search(src)
assert m, 'resolve block not found'

NL = '\\n'  # literal backslash-n in the produced code
DQ = '\\"'
new_block = (
	'\t\tfor item in work[path]:\n'
	'\t\t\t# normalize q across driver generations:\n'
	'\t\t\t# 12-05 style: full plain text with /// or // prefix, code\u2026comment\n'
	'\t\t\t# trail form, or mid-text \u2026 truncation; 12-06 style: 50-char prefix.\n'
	'\t\t\tq = item["q"].strip().rstrip("\u2026").strip()\n'
	'\t\t\tif " // " in q:\n'
	'\t\t\t\tq = q.split(" // ", 1)[1].strip()\n'
	'\t\t\tq = re.sub(r"^(///|//)' + '\\\\s*' + '", "", q)\n'
	'\t\t\tfrags = sorted({f.strip() for f in [q] + q.split("\u2026") if len(f.strip()) >= 12},\n'
	'\t\t\t               key=len, reverse=True)\n'
	'\t\t\tif not frags:\n'
	'\t\t\t\tfrags = [q]\n'
	'\t\t\tdef matches(joined, frags=frags):\n'
	'\t\t\t\treturn any(f in joined for f in frags)\n'
	'\t\t\tpick = None\n'
	'\t\t\tfor bi, blk in enumerate(blocks):\n'
	'\t\t\t\tif bi in claims or blk["start"] != item["l"]:\n'
	'\t\t\t\t\tcontinue\n'
	'\t\t\t\tif matches("' + NL + '".join(blk["texts"])):\n'
	'\t\t\t\t\tpick = bi\n'
	'\t\t\t\t\tbreak\n'
	'\t\t\tif pick is None:\n'
	'\t\t\t\tcands = [bi for bi, blk in enumerate(blocks)\n'
	'\t\t\t\t         if bi not in claims and matches("' + NL + '".join(blk["texts"]))]\n'
	'\t\t\t\tif cands:\n'
	'\t\t\t\t\tpick = cands[0]\n'
	'\t\t\tif pick is None:\n'
	'\t\t\t\tif not any(f in src for f in frags):\n'
	'\t\t\t\t\tgone.append("%s L%d %r" % (path, item["l"], frags[0][:40]))\n'
	'\t\t\t\telse:\n'
	'\t\t\t\t\terrors.append("%s: unresolved L%d %r" % (path, item["l"], frags[0][:40]))\n'
	'\t\t\t\tcontinue\n'
	'\t\t\tclaims[pick] = item\n')
src = src[:m.start()] + new_block + src[m.end():]
src = src.replace(
	'\t\t\t\tcontinue\n'
	'\t\t\tclaims[pick] = item\n'
	'\t\tif unresolved:\n'
	'\t\t\tfor it in unresolved:\n'
	'\t\t\t\terrors.append("%s: unresolved L%d %r" % (path, it["l"], it["q"][:40]))\n'
	'\t\t\tcontinue\n'
	'\n'
	'\t\trtab = RTAB.get(path, [])',
	'\t\t\tclaims[pick] = item\n'
	'\n'
	'\t\trtab = RTAB.get(path, [])')
io.open(P, 'wb').write(src.encode('utf-8'))
print('patched ok')
