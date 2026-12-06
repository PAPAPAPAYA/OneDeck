import json, re

cards = json.load(open('tools/outputs/unity_cards_40_current.json', encoding='utf-8'))
pool = [c for c in cards if c['folder'] in ('0_Common', '1_Uncommon', '2_Rare')]
noncom = [c for c in pool if c['rarityName'] != 'common']
is_util = lambda c: c['utilityKind'] not in ('', '0')
def mem(c, tags): return any(t in c['myTags'] for t in tags)
FAM = {'RA': ('Revive', 'Awaken'), 'BE': ('Believer', 'Exile'), 'CU': ('Curse',), 'GR': ('Bury',)}
MEC = {'遗言': ('DeathRattle',), '强化': ('Enhance',), '强化反应': ('EnhanceReaction',),
	   '多次攻击': ('MultiAttack',), '被动': ('Passive',)}

def clean(s):
	# <tag:X> placeholders render as the tag display name (v2 card-ref convention);
	# all other markup (<b>, <color=...>, <size=...>) strips to plain text.
	s = re.sub(r'<tag:(\w+)>', lambda m: TAGNAME.get(m.group(1), m.group(1)), s or '')
	s = re.sub(r'</?[a-zA-Z]+[^>]*>', '', s)
	return s.strip()

# tag display names straight from the StringSO assets (decoded)
import glob
TAGNAME = {}
pat = re.compile(r"\\u([0-9a-fA-F]{4})")
for f in glob.glob('Assets/SORefs/Strings/TagNames/*.asset'):
	txt = open(f, encoding='utf-8').read()
	m = re.search(r'value: "(.*?)"', txt)
	key = f.replace('\\', '/').split('/')[-1].replace('TagName_', '').replace('.asset', '')
	v = m.group(1) if m else ''
	TAGNAME[key] = pat.sub(lambda mm: chr(int(mm.group(1), 16)), v)

out = []
for c in sorted(noncom, key=lambda x: x['cardTypeID']):
	kinds = [k for k, t in FAM.items() if mem(c, t)]
	for k, t in MEC.items():
		if is_util(c):
			continue
		if mem(c, t):
			kinds.append(k)
	if is_util(c):
		kinds.append('UTILITY')
	tagged = any(mem(c, t) for t in list(FAM.values()) + list(MEC.values()))
	if not is_util(c) and not tagged:
		kinds.append('MIXED')
	out.append({'i': c['cardTypeID'], 'n': c['displayName'], 'r': 2 if c['rarityName'] == 'rare' else 1,
				'a': c['printedAttack'] or '', 'ct': c['cardType'], 'd': clean(c['cardDesc']), 'k': kinds})
json.dump(out, open('tools/outputs/_packdemo_cards_min.json', 'w', encoding='utf-8'),
		  ensure_ascii=False, separators=(',', ':'))
print('cards:', len(out))
