# -*- coding: utf-8 -*-
"""Deferred-error flow for _audit_landing.py (family pairing must be able
to clear unresolved markers). Self-diagnosing: prints near-misses."""
import io

P = 'tools/outputs/_audit_landing.py'
src = io.open(P, 'rb').read().decode('utf-8').replace(chr(13) + chr(10), chr(10))
NL = chr(10)

def find(pred, what):
    for i, l in enumerate(src.split(NL)):
        if pred(l):
            return i, l
    raise SystemExit('NOT FOUND: ' + what)

lines = src.split(NL)

# site 1: the unresolved error line (exact content known from grep)
i_err = find(lambda l: 'errors.append("%s: unresolved L%d %r"' in l, 'error line')[0]
err_line = lines[i_err]
indent_err = err_line[:len(err_line) - len(err_line.lstrip())]
lines[i_err] = indent_err + 'deferred_err[id(item)] = ' + err_line.strip()[len('errors.append('):]
# close the paren that was removed: original was errors.append(EXPR); now deferred_err[id(item)] = EXPR;
if not lines[i_err].rstrip().endswith(';'):
    pass  # expression form keeps its trailing ')' consumed above? verify below
# simpler: rebuild exactly
lines[i_err] = indent_err + 'deferred_err[id(item)] = ' + err_line.strip()[len('errors.append('):-1]
print('site1 ok:', lines[i_err].strip()[:80])

# site 2: after 'claims[pick] = item' (the one right after the continue), pop the error
i_claim = i_err
while 'claims[pick] = item' not in lines[i_claim]:
    i_claim += 1
indent_claim = lines[i_claim][:len(lines[i_claim]) - len(lines[i_claim].lstrip())]
lines.insert(i_claim + 1, indent_claim + 'deferred_err.pop(id(item), None)')
print('site2 ok: popped after claims line', i_claim + 2)

# site 3: init deferred_err near errors/gone init
i_init = find(lambda l: l.strip().startswith('errors, gone = [], []'), 'init')[0]
indent_init = lines[i_init][:len(lines[i_init]) - len(lines[i_init].lstrip())]
lines.insert(i_init + 1, indent_init + 'deferred_err = {}')
print('site3 ok')

# site 4: pairing claims pop
i_pair = find(lambda l: 'zip(sorted(_items' in l, 'pairing zip')[0]
i_pair_claim = i_pair
while 'claims[bi] = it' not in lines[i_pair_claim]:
    i_pair_claim += 1
indent_pc = lines[i_pair_claim][:len(lines[i_pair_claim]) - len(lines[i_pair_claim].lstrip())]
lines.insert(i_pair_claim + 1, indent_pc + 'deferred_err.pop(id(it), None)')
print('site4 ok')

# site 5: flush deferred errors before the abort
i_ab = find(lambda l: l.strip() == 'if errors:', 'abort check')[0]
indent_ab = lines[i_ab][:len(lines[i_ab]) - len(lines[i_ab].lstrip())]
lines.insert(i_ab, indent_ab + 'errors.extend(deferred_err.values())')
print('site5 ok')

out = NL.join(lines)
io.open(P, 'wb').write(out.replace(NL, chr(13) + NL).encode('utf-8'))
print('all sites patched')
