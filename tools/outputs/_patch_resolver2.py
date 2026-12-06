# -*- coding: utf-8 -*-
"""Second resolver rewrite for _audit_landing.py:
- anchor findings (l): text-key match (hint-line preference), then unique text match.
- sibling findings (ls): line-identity only (exact line, else +/-2 window) — their
  texts differ from the finding's representative q, so text matching would steal
  wrong blocks.
"""
import io

P = 'tools/outputs/_audit_landing.py'
src = io.open(P, 'rb').read().decode('utf-8')
NL = chr(10)
BSN = chr(92) + 'n'

start_marker = '\t\tclaims = {}' + NL
end_marker = '\t\t\tclaims[pick] = item' + NL
i0 = src.index(start_marker)
i1 = src.index(end_marker) + len(end_marker)

B = '\t\t'
new = []
new.append(B + 'claims = {}')
new.append(B + 'for item in work[path]:')
new.append(B + '\t# 12-05 q styles: full plain text w/ /// prefix, "code\u2026comment" trails,')
new.append(B + '\t# mid-\u2026 truncation; 12-06 style: 50-char prefix. Normalize to key fragments.')
new.append(B + '\tq = item["q"].strip().rstrip("\u2026").strip()')
new.append(B + '\tif " // " in q:')
new.append(B + '\t\tq = q.split(" // ", 1)[1].strip()')
new.append(B + '\tq = re.sub(r"^(///|//)' + chr(92) + 's*", "", q)')
new.append(B + '\tfrags = sorted({f.strip() for f in [q] + q.split("\u2026") if len(f.strip()) >= 12},')
new.append(B + '\t               key=len, reverse=True) or [q]')
new.append(B + '\tsibling = item.get("sib", False)')
new.append(B + '\tdef matches(joined, frags=frags):')
new.append(B + '\t\treturn any(f in joined for f in frags)')
new.append(B + '\tpick = None')
new.append(B + '\tif not sibling:')
new.append(B + '\t\tfor bi, blk in enumerate(blocks):')
new.append(B + '\t\t\tif bi in claims or blk["start"] != item["l"]:')
new.append(B + '\t\t\t\tcontinue')
new.append(B + '\t\t\tif matches("' + BSN + '".join(blk["texts"])):')
new.append(B + '\t\t\t\tpick = bi')
new.append(B + '\t\t\t\tbreak')
new.append(B + '\t\tif pick is None:')
new.append(B + '\t\t\tfor bi, blk in enumerate(blocks):')
new.append(B + '\t\t\t\tif bi in claims or abs(blk["start"] - item["l"]) > 3:')
new.append(B + '\t\t\t\t\tcontinue')
new.append(B + '\t\t\t\tif matches("' + BSN + '".join(blk["texts"])):')
new.append(B + '\t\t\t\t\tpick = bi')
new.append(B + '\t\t\t\t\tbreak')
new.append(B + '\t\tif pick is None:')
new.append(B + '\t\t\tcands = [bi for bi, blk in enumerate(blocks)')
new.append(B + '\t\t\t           if bi not in claims and matches("' + BSN + '".join(blk["texts"]))]')
new.append(B + '\t\t\tif len(cands) == 1:')
new.append(B + '\t\t\t\tpick = cands[0]')
new.append(B + '\telse:')
new.append(B + '\t\tfor bi, blk in enumerate(blocks):')
new.append(B + '\t\t\tif bi in claims:')
new.append(B + '\t\t\t\tcontinue')
new.append(B + '\t\t\tif blk["start"] == item["l"] or abs(blk["start"] - item["l"]) <= 2:')
new.append(B + '\t\t\t\tpick = bi')
new.append(B + '\t\t\t\tbreak')
new.append(B + '\tif pick is None:')
new.append(B + '\t\tprobe = frags[0] if not sibling else "// line-drifted"')
new.append(B + '\t\tif not sibling and any(f in src for f in frags):')
new.append(B + '\t\t\terrors.append("%s: unresolved L%d %r" % (path, item["l"], frags[0][:40]))')
new.append(B + '\t\telse:')
new.append(B + '\t\t\tgone.append("%s L%d %r" % (path, item["l"], (frags[0][:40] if not sibling else "sib")))')
new.append(B + '\t\tcontinue')
new.append(end_marker.strip(NL) + NL)
block_text = NL.join(new)

src = src[:i0] + block_text + src[i1:]

# mark siblings: extend load_findings item dicts
src = src.replace(
	'for ln in [g["l"]] + g.get("ls", []):' + NL +
	'\t\t\t\titems.append({"v": g["v"], "l": ln, "q": q})',
	'for ln in [g["l"]] + g.get("ls", []):' + NL +
	'\t\t\t\titems.append({"v": g["v"], "l": ln, "q": q, "sib": ln != g["l"]})')
io.open(P, 'wb').write(src.encode('utf-8'))
print('resolver v2 installed')
