# -*- coding: utf-8 -*-
"""Add fuzzy hint-line rule for drifted anchor blocks (word-overlap >= 60%)."""
import io

P = 'tools/outputs/_audit_landing.py'
src = io.open(P, 'rb').read().decode('utf-8')
NL = chr(10)
BSN = chr(92) + 'n'

anchor = ('\t\t\t\tif pick is None:' + NL
          + '\t\t\t\t\tcands = [bi for bi, blk in enumerate(blocks)' + NL
          + '\t\t\t\t\t         if bi not in claims and matches("' + BSN + '".join(blk["texts"]))]')
assert anchor in src, 'insertion point not found'
fuzzy = (
	'\t\t\t\tif hb_next_needed:' + NL  # placeholder replaced below
)
fuzzy = (
	'\t\t\t\thb = next((bi for bi, blk in enumerate(blocks)' + NL
	+ '\t\t\t\t           if bi not in claims and blk["start"] == item["l"]), None)' + NL
	+ '\t\t\t\tif hb is not None:' + NL
	+ '\t\t\t\t\tkw = {w.lower() for w in frags[0].split() if len(w) >= 4}' + NL
	+ '\t\t\t\t\tbw = "' + BSN + '".join(blocks[hb]["texts"]).lower().split()' + NL
	+ '\t\t\t\t\tif kw and sum(1 for w in kw if w in bw) >= 0.6 * len(kw):' + NL
	+ '\t\t\t\t\t\tpick = hb' + NL
	+ anchor)
src = src.replace(anchor, fuzzy, 1)
io.open(P, 'wb').write(src.encode('utf-8'))
print('fuzzy rule installed')
