from PIL import Image, ImageDraw, ImageFont

OUT = r"tools/outputs/empty-slot-proposal-2026-12-17"

def composite(fg, bg, a):
    return tuple(int(round(fg[i] * a + bg[i] * (1 - a))) for i in range(3))

PAPER = (207, 203, 194)
NAVY = (26, 48, 55)
PANEL = composite(NAVY, PAPER, 0.698)
GW = (209, 205, 200)
GW2 = (191, 188, 181)
SLATE = (90, 102, 105)
DARKSLATE = (36, 53, 60)

S = 2
W, H = 1680, 980
img = Image.new("RGB", (W * S, H * S), (242, 239, 232))
d = ImageDraw.Draw(img, "RGBA")

def font(sz, bold=False):
    path = r"C:\Windows\Fonts\msyhbd.ttc" if bold else r"C:\Windows\Fonts\msyh.ttc"
    return ImageFont.truetype(path, sz * S)

def rr(x, y, w, h, r, fill=None, outline=None, width=1):
    box = [int(x * S), int(y * S), int((x + w) * S), int((y + h) * S)]
    d.rounded_rectangle(box, radius=int(r * S), fill=fill, outline=outline, width=int(width * S))

def txt(x, y, s, sz, fill, bold=False, anchor="la"):
    d.text((int(x * S), int(y * S)), s, font=font(sz, bold), fill=fill, anchor=anchor)

# Title
txt(64, 44, "空卡位样式刷新 · 方向示意", 42, (26, 48, 55), True)
txt(66, 106, "非游戏截图：面板 / 卡片底色按当前调色板合成，仅用于比较形态与明暗关系。", 21, (90, 102, 105))

CARD_W, CARD_H = 150, 216

def slot_base(x, y, w, h, r, fill, outline=None, ow=2):
    rr(x, y, w, h, r, fill=fill, outline=outline, width=ow)

def draw_current(x, y):
    w, h = CARD_W, CARD_H
    d.rectangle([x*S, y*S, (x+w)*S-1, (y+h)*S-1], fill=DARKSLATE)
    # hard inset strips: 3px top + left black .35, 2px bottom + right white .05
    sh = (0, 0, 0, int(255*.35)); hl = (255, 255, 255, int(255*.05))
    for t in range(2):
        d.rectangle([x*S, (y+t)*S, (x+w)*S-1, (y+t+1)*S-1], fill=sh)
        d.rectangle([(x+t)*S, y*S, (x+t+1)*S-1, (y+h)*S-1], fill=sh)
    for t in range(2):
        d.rectangle([x*S, (y+h-1-t)*S, (x+w)*S-1, (y+h-t)*S-1], fill=hl)
        d.rectangle([(x+w-1-t)*S, y*S, (x+w-t)*S-1, (y+h)*S-1], fill=hl)
    txt(x + w/2, y + h/2 - 20, "空卡位", 21, SLATE, False, "mm")
    txt(x + w/2, y + h/2 + 12, "从商店购买卡牌", 13, SLATE, False, "mm")

def draw_ghost(x, y, wash=0.07, line=0.26, glyph=0.55, label=False):
    w, h = CARD_W, CARD_H
    r = w * 0.047
    fill = composite(GW, PANEL, wash)
    edge = composite(GW, PANEL, line)
    slot_base(x, y, w, h, r, fill, edge, 2)
    # plus in GreyWhite 2 at glyph alpha over fill
    gcol = composite(GW2, fill, glyph)
    cx, cy = x + w/2, y + h/2 - (10 if label else 0)
    arm = 19
    for (x0, y0, x1, y1) in ((cx-arm, cy, cx+arm, cy), (cx, cy-arm, cx, cy+arm)):
        d.rounded_rectangle([int((x0)*S), int((y0-2.5)*S), int((x1)*S), int((y1+2.5)*S)], radius=int(2.5*S), fill=gcol)
    if label:
        txt(cx, cy + 32, "空位", 17, gcol, True, "mm")

def draw_well(x, y):
    w, h = CARD_W, CARD_H
    r = w * 0.047
    fill = composite(NAVY, PANEL, 0.42)
    slot_base(x, y, w, h, r, fill)
    # faint top inner shade 1px
    gcol = composite(GW2, fill, 0.62)
    txt(x + w/2, y + h/2, "空位", 21, gcol, True, "mm")

cols = [
    dict(title="现状 · 圆角缺席", sub="09-17 凹槽版", fn=draw_current, lines=[
        "方角 + 深色实心，像面板上的缺口",
        "两行 SlateGrey 文字对比度约 2.15:1",
        "真卡是圆角面，填入时轮廓会跳一下"]),
    dict(title="方向 A · 幽灵牌位", sub="推荐", fn=draw_ghost, lines=[
        "同 RoundedCorner 9-slice、同占地、同圆角",
        "约 7% GreyWhite 水洗面 + 26% 细描边，无投影",
        "居中「＋」取代两行说明，两栏通用",
        "平面、无悬停，明确它不是可点击的卡"]),
    dict(title="方向 B · 圆角暗槽", sub="保守", fn=draw_well, lines=[
        "保留「暗格」语汇，换同款圆角 + Navy 叠层",
        "单行「空位」提亮到可读",
        "改动最小，但神态最接近现状"]),
]

X0, GAP, CW = 64, 32, 482
TOP = 166
for i, c in enumerate(cols):
    x = X0 + i * (CW + GAP)
    txt(x, TOP, c["title"], 29, (26, 48, 55), True)
    sub = c["sub"]
    if i == 0:
        txt(x, TOP + 42, sub, 19, (90, 102, 105))
    elif i == 1:
        # recommended pill
        rr(x, TOP + 42, 80, 30, 15, fill=NAVY)
        txt(x + 40, TOP + 56, sub, 17, GW, True, "mm")
    else:
        rr(x + 0, TOP + 42, 80, 30, 15, outline=(90, 102, 105), width=1)
        txt(x + 40, TOP + 56, sub, 17, (90, 102, 105), True, "mm")

    sy = TOP + 90
    rr(x, sy, CW, 372, 22, fill=PANEL)
    # "卡组" mini header + counter to set shop context
    txt(x + 26, sy + 22, "卡组", 24, GW, True)
    txt(x + CW - 26, sy + 24, "02/05", 18, (155, 163, 161), False, "ra")
    # real card sample on the left, placeholder on the right
    cardx, cardy = x + 48, sy + 92
    slotx = x + CW - 48 - CARD_W
    rr(cardx, cardy + 5, CARD_W, CARD_H, CARD_W * 0.047, fill=(16, 29, 34, 110))  # hard shadow glimpse
    rr(cardx, cardy, CARD_W, CARD_H, CARD_W * 0.047, fill=(232, 227, 214))
    # simplified card face: art window, text rules, divider
    rr(cardx + 10, cardy + 10, CARD_W - 20, 112, 3, fill=(26, 48, 55))
    # small art motif
    rr(cardx + 55, cardy + 39, 40, 54, 2, fill=(209, 205, 200))
    d.rectangle([(cardx + 63)*S, (cardy + 48)*S, (cardx + 70)*S, (cardy + 84)*S], fill=(26, 48, 55))
    d.rectangle([(cardx + 76)*S, (cardy + 54)*S, (cardx + 83)*S, (cardy + 84)*S], fill=(26, 48, 55))
    # fake desc lines
    for k, ww in enumerate((84, 104, 62)):
        rr(cardx + 13, cardy + 133 + k * 11, ww, 4, 2, fill=(120, 122, 114))
    rr(cardx + 12, cardy + 178, CARD_W - 24, 2, 1, fill=(70, 76, 72))
    txt(cardx + 13, cardy + 196, "卡牌名", 14, (36, 53, 60), True, "lm")
    txt(cardx + CARD_W - 13, cardy + 196, "2×2", 15, (36, 53, 60), True, "rm")
    c["fn"](slotx, cardy)

    ty = sy + 372 + 26
    for j, line in enumerate(c["lines"]):
        # bullet dot
        d.ellipse([int((x + 8) * S), int((ty + 10) * S), int((x + 16) * S), int((ty + 18) * S)], fill=(26, 48, 55))
        txt(x + 28, ty, line, 19, (45, 58, 62))
        ty += 36

# Footer
txt(64, H - 52, "注：A 的「＋」可按需要加回小号「空位」文字（备选 A2）；具体 alpha 需在实机预览微调。", 19, (90, 102, 105))

img = img.resize((W, H), Image.LANCZOS)
img.save(OUT + r"\empty_slot_options.png")
print("saved", img.size)
