import glob, re, json, sys

pat = re.compile(r"\\u([0-9a-fA-F]{4})")
names = {}
for f in sorted(glob.glob("Assets/SORefs/Strings/TagNames/*.asset")):
	txt = open(f, encoding="utf-8").read()
	m = re.search(r'value: "(.*?)"', txt)
	key = f.replace("\\", "/").split("/")[-1].replace("TagName_", "").replace(".asset", "")
	v = m.group(1) if m else ""
	names[key] = pat.sub(lambda mm: chr(int(mm.group(1), 16)), v)
sys.stdout.buffer.write(json.dumps(names, ensure_ascii=False).encode("utf-8"))
sys.stdout.buffer.write(b"\n")
