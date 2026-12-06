"""Generate the Steam Workshop cover (1024x512) for Commissary Mixed Pay 1.0.0.

Right side is a pure explanatory diagram (how the price is composed), NOT a mock UI:
the mod does not add any new screen or panel.
"""
import os
from PIL import Image, ImageDraw, ImageFont

W, H = 1024, 512
ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT_DIR = os.path.join(ROOT, "dist", "workshop-commissary")
os.makedirs(OUT_DIR, exist_ok=True)

BG_TOP = (16, 20, 27)
BG_BOTTOM = (30, 34, 44)
ORANGE = (255, 176, 64)
GREEN = (98, 214, 132)
WHITE = (245, 247, 252)
GREY = (168, 176, 192)
DIM = (124, 132, 148)

img = Image.new("RGB", (W, H), BG_TOP)
d = ImageDraw.Draw(img)
for y in range(H):
    t = y / H
    d.line([(0, y), (W, y)], fill=(
        int(BG_TOP[0] + (BG_BOTTOM[0] - BG_TOP[0]) * t),
        int(BG_TOP[1] + (BG_BOTTOM[1] - BG_TOP[1]) * t),
        int(BG_TOP[2] + (BG_BOTTOM[2] - BG_TOP[2]) * t),
    ))

FONT = "C:/Windows/Fonts/"
f_title = ImageFont.truetype(FONT + "msyhbd.ttc", 54)
f_sub = ImageFont.truetype(FONT + "msyhbd.ttc", 24)
f_body = ImageFont.truetype(FONT + "msyh.ttc", 21)
f_small = ImageFont.truetype(FONT + "msyh.ttc", 18)
f_tiny = ImageFont.truetype(FONT + "msyh.ttc", 16)
f_num = ImageFont.truetype(FONT + "msyhbd.ttc", 22)

# left accent bar + bottom rule
d.rectangle([0, 0, 6, H], fill=ORANGE)
d.rectangle([0, H - 4, W, H], fill=ORANGE)

x0 = 52
d.text((x0, 62), "配给站混合支付", font=f_title, fill=WHITE)
d.text((x0, 132), "Commissary Mixed Pay  ·  v1.1.0", font=f_sub, fill=ORANGE)
d.text((x0, 184), "票券优先，不够的部分用信用点补差", font=f_body, fill=GREY)

bullets = [
    ("票券够", "只扣票券，信用点不动（完全原版）"),
    ("票券不够", "扣光票券 + 差额从信用点扣"),
    ("都不够", "拦截购买并提示，不扣钱"),
]
y = 246
for name, desc in bullets:
    d.ellipse([x0, y + 6, x0 + 8, y + 14], fill=GREEN)
    d.text((x0 + 20, y), name, font=f_body, fill=GREEN)
    d.text((x0 + 120, y), desc, font=f_small, fill=GREY)
    y += 44

d.text((x0, 396), "不改库存上限 · 不改每日/事件补货 · 不改价格",
       font=f_small, fill=DIM)
d.text((x0, 436), "Probably Stolen 0.46D",
       font=f_tiny, fill=(138, 146, 162))

# ---- right: plain explanatory diagram (NOT a UI mock) ----
bx, bw = 646, 68
btop, bbottom = 178, 402
total = 25.0
tokens = 10.0
split = int((bbottom - btop) * tokens / total)

d.text((bx, 136), "价格 25 的支付构成（示例）", font=f_small, fill=DIM)

# price bar: tokens part (orange) + cash part (green)
d.rectangle([bx, btop, bx + bw, btop + split], fill=ORANGE)
d.rectangle([bx, btop + split + 3, bx + bw, bbottom], fill=GREEN)

# value labels to the right of the bar
d.text((bx + bw + 22, btop + split // 2 - 16), "票券 10", font=f_num, fill=ORANGE)
d.text((bx + bw + 22, btop + split // 2 + 12), "先扣配给站票券", font=f_tiny, fill=DIM)

d.text((bx + bw + 22, btop + split + (bbottom - btop - split) // 2 - 16), "信用点 15", font=f_num, fill=GREEN)
d.text((bx + bw + 22, btop + split + (bbottom - btop - split) // 2 + 12), "票券不够时补差", font=f_tiny, fill=DIM)

d.text((bx, bbottom + 14), "示意，非游戏界面", font=f_tiny, fill=(108, 116, 132))

img.save(os.path.join(OUT_DIR, "preview.png"), "PNG", optimize=True)
print("cover:", os.path.join(OUT_DIR, "preview.png"), img.size)
