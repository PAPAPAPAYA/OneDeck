import glob, re

pat = re.compile(r"\\u([0-9a-fA-F]{4})")
rows = []
for f in sorted(glob.glob("Assets/SORefs/Colors/*.asset")):
	txt = open(f, encoding="utf-8").read()
	name = f.replace("\\", "/").split("/")[-1].replace(".asset", "")
	m = re.search(r"r: ([\d.eE+-]+)", txt)
	g = re.search(r"g: ([\d.eE+-]+)", txt)
	b = re.search(r"b: ([\d.eE+-]+)", txt)
	a = re.search(r"a: ([\d.eE+-]+)", txt)
	grp = re.search(r"group: (\d+)", txt)
	if not (m and g and b):
		continue
	r_, g_, b_ = float(m.group(1)), float(g.group(1)), float(b.group(1))
	a_ = float(a.group(1)) if a else 1.0
	hx = "#%02x%02x%02x" % (round(r_ * 255), round(g_ * 255), round(b_ * 255))
	rows.append((grp.group(1) if grp else "?", name, hx, round(a_, 2)))
for row in rows:
	print(row)
print(len(rows), "color assets")
