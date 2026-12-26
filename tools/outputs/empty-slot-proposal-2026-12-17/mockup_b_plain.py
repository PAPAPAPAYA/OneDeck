# Status: reference
# Evidence: plans/plan-empty-card-slot-refresh-2026-12-17.md
# Note: Plain-variant mockup PNG generator for the 2026-12-17 empty-card-slot proposal; writes PNG preview in its own proposal folder.

from PIL import Image, ImageDraw, ImageFont

OUT = r"tools/outputs/empty-slot-proposal-2026-12-17/empty_slot_b_plain.png"
S = 2

def comp(fg, bg, a):
	return tuple(int(round(fg[i] * a + bg[i] * (1 - a))) for i in range(3))

PAPER = (207, 203, 194)
NAVY = (26, 48, 55)
PANEL = comp(NAVY, PAPER, 0.698)
GW = (209, 205, 200)
WELL = comp(NAVY, PANEL, 0.42)

W, H = 1560, 820
img = Image.new("RGB", (W * S, H * S), (242, 239, 232))
d = ImageDraw.Draw(img, "RGBA")

def font(sz, bold=False):
	return ImageFont.truetype(r"C:\Windows\Fonts\msyhbd.ttc" if bold else r"C:\Windows\Fonts\msyh.ttc", sz * S)

def rr(x, y, w, h, r, fill=None, outline=None, width=1):
	d.rounded_rectangle([int(x*S), int(y*S), int((x+w)*S), int((y+h)*S)], radius=int(r*S), fill=fill, outline=outline, width=int(width*S))

def txt(x, y, s, sz, fill, bold=False, anchor="la"):
	d.text((int(x*S), int(y*S)), s, font=font(sz, bold), fill=fill, anchor=anchor)

txt(64, 42, "方向 B · 圆角暗槽（无字版）", 42, (26, 48, 55), True)
txt(66, 104, "按你的反馈去掉「空位」二字，槽内不再放任何文字或图标。以下仍为合成示意，非游戏截图。", 21, (90, 102, 105))

PX, PY, PW, PH = 64, 166, 640, 590
rr(PX, PY, PW, PH, 24, fill=PANEL)
txt(PX + 28, PY + 22, "卡组", 25, GW, True)
txt(PX + PW - 28, PY + 25, "02/06", 19, (155, 163, 161), False, "ra")

CW, CH = 152, 219
GAPX, GAPY = 36, 18
GX = PX + (PW - (3 * CW + 2 * GAPX)) // 2
GY = PY + 84

def draw_card(x, y, name, atk):
	r = CW * 0.047
	rr(x, y + 5, CW, CH, r, fill=(16, 29, 34, 110))
	rr(x, y, CW, CH, r, fill=(232, 227, 214))
	rr(x + 10, y + 10, CW - 20, CH * 0.51, 3, fill=(26, 48, 55))
	motif = (CW - 56) / 2
	rr(x + 28 + motif - 4, y + 33, 40, 56, 2, fill=(209, 205, 200))
	d.rectangle([(x + 37 + motif - 4)*S, (y + 43)*S, (x + 44 + motif - 4)*S, (y + 79)*S], fill=(26, 48, 55))
	d.rectangle([(x + 50 + motif - 4)*S, (y + 50)*S, (x + 57 + motif - 4)*S, (y + 79)*S], fill=(26, 48, 55))
	for k, ww in enumerate((88, 106, 64)):
		rr(x + 13, y + CH * 0.57 + k * 11, ww, 4, 2, fill=(120, 122, 114))
	yy = y + CH - 38
	rr(x + 12, yy, CW - 24, 2, 1, fill=(70, 76, 72))
	txt(x + 13, yy + 19, name, 15, (36, 53, 60), True, "lm")
	txt(x + CW - 13, yy + 19, atk, 16, (36, 53, 60), True, "rm")

def draw_well(x, y):
	rr(x, y, CW, CH, CW * 0.047, fill=WELL)

grid = [("卡牌名", "2×2"), ("卡牌名", "2×2"), None, None, None, None]
for i, item in enumerate(grid):
	r_, c_ = divmod(i, 3)
	x = GX + c_ * (CW + GAPX)
	y = GY + r_ * (CH + GAPY)
	if item is None:
		draw_well(x, y)
	else:
		draw_card(x, y, item[0], item[1])

RX = 762
txt(RX, PY + 20, "这版的取舍", 27, (26, 48, 55), True)
lines = [
    ("轮廓", ["同款 RoundedCorner 9-slice；", "与真卡同占地、同圆角，填入时不跳轮廓。"]),
    ("深度", ["Navy 约 42% 叠在当前面板底色上，", "比面板略深；无硬边内阴影。"]),
    ("内容", ["槽内全空：没有「空位」、没有「＋」、没有图标。"]),
    ("交互", ["无投影、无悬停、无碰撞；", "仍是排在真卡后面的纯背景。"]),
]
yy = PY + 78
for head, rows in lines:
	rr(RX, yy + 3, 74, 30, 15, fill=NAVY)
	txt(RX + 37, yy + 18, head, 16, GW, True, "mm")
	for i, line in enumerate(rows):
		txt(RX, yy + 42 + i * 31, line, 20, (45, 58, 62))
	yy += 42 + len(rows) * 31 + 18
txt(64, H - 52, "注：颜色 / 透明度为按当前调色板合成的起点值，实机预览后可再压深或减淡。", 19, (90, 102, 105))

img = img.resize((W, H), Image.LANCZOS)
img.save(OUT)
print("saved", OUT)
