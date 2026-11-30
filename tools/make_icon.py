"""Generates the SlideHawk icon: src/SlideHawk.Desktop/Assets/slidehawk.ico + .png and assets/slidehawk-256.png.
Run: python tools/make_icon.py   (needs Pillow)

An ember-orange tile with a white 16:9 slide on top of a second one behind it. The slide has a title bar,
text lines and a pie chart, and a round play badge sits on its corner.
"""
from PIL import Image, ImageDraw, ImageFilter
import os

S = 1024
here = os.path.dirname(os.path.abspath(__file__))
root = os.path.dirname(here)


def lerp(a, b, t):
    t = max(0.0, min(1.0, t))
    return tuple(int(a[i] + (b[i] - a[i]) * t) for i in range(len(a)))


def grad(box, c0, c1):
    x0, y0, x1, y1 = box
    g = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    px = g.load()
    for y in range(int(y0), int(y1)):
        for x in range(int(x0), int(x1)):
            t = (x - x0) / (x1 - x0) * 0.35 + (y - y0) / (y1 - y0) * 0.65
            px[x, y] = lerp(c0, c1, t)
    return g


def rounded_mask(box, r):
    m = Image.new("L", (S, S), 0)
    ImageDraw.Draw(m).rounded_rectangle(box, radius=r, fill=255)
    return m


def shadow(img, mask, offset=12, blur=22, alpha=120, color=(70, 20, 0)):
    sh = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    sh.paste(color + (alpha,), (0, 0), mask)
    img.alpha_composite(sh.filter(ImageFilter.GaussianBlur(blur)), (0, offset))


img = Image.new("RGBA", (S, S), (0, 0, 0, 0))

# Tile
tile = [96, 96, 928, 928]
shadow(img, rounded_mask([110, 130, 914, 934], 190), 0, 34, 130, (60, 18, 0))
img.paste(grad(tile, (255, 150, 92, 255), (200, 62, 30, 255)), (0, 0), rounded_mask(tile, 196))
hl = Image.new("RGBA", (S, S), (0, 0, 0, 0))
ImageDraw.Draw(hl).ellipse([60, -260, 964, 360], fill=(255, 255, 255, 40))
hl = hl.filter(ImageFilter.GaussianBlur(40))
img.paste(hl, (0, 0), Image.composite(hl.split()[3], Image.new("L", (S, S), 0), rounded_mask(tile, 196)))

# Back slide (offset, translucent)
back = [262, 236, 842, 562]
bm = rounded_mask(back, 38)
layer = Image.new("RGBA", (S, S), (0, 0, 0, 0))
layer.paste((255, 226, 205, 150), (0, 0), bm)
img.alpha_composite(layer)

# Front slide
front = [182, 330, 782, 668]
fm = rounded_mask(front, 40)
shadow(img, fm, 16, 24, 120)
img.paste((255, 255, 255, 255), (0, 0), fm)
d = ImageDraw.Draw(img)
# title bar and text lines
d.rounded_rectangle([238, 384, 520, 420], radius=18, fill=(214, 78, 38, 255))
for i, w in enumerate([250, 210, 232]):
    y = 466 + i * 54
    d.rounded_rectangle([238, y, 238 + w, y + 24], radius=12, fill=(222, 206, 196, 255))
# pie chart
cx, cy, r = 642, 520, 92
d.ellipse([cx - r, cy - r, cx + r, cy + r], fill=(255, 196, 120, 255))
d.pieslice([cx - r, cy - r, cx + r, cy + r], -90, 130, fill=(214, 78, 38, 255))
d.pieslice([cx - r, cy - r, cx + r, cy + r], 130, 210, fill=(64, 40, 32, 255))

# Play badge on the corner
bx, by, br = 760, 700, 128
badge = Image.new("L", (S, S), 0)
ImageDraw.Draw(badge).ellipse([bx - br, by - br, bx + br, by + br], fill=255)
shadow(img, badge, 12, 20, 140, (40, 10, 0))
img.paste(grad([bx - br, by - br, bx + br, by + br], (72, 44, 34, 255), (30, 18, 14, 255)), (0, 0), badge)
d = ImageDraw.Draw(img)
d.ellipse([bx - br, by - br, bx + br, by + br], outline=(255, 255, 255, 255), width=14)
tri = [(bx - 34, by - 56), (bx - 34, by + 56), (bx + 62, by)]
d.polygon(tri, fill=(255, 255, 255, 255))

out_dir = os.path.join(root, "src", "SlideHawk.Desktop", "Assets")
os.makedirs(out_dir, exist_ok=True)
os.makedirs(os.path.join(root, "assets"), exist_ok=True)
small = img.resize((256, 256), Image.LANCZOS)
small.save(os.path.join(out_dir, "slidehawk.png"))
small.save(os.path.join(root, "assets", "slidehawk-256.png"))
img.save(os.path.join(out_dir, "slidehawk.ico"), sizes=[(16, 16), (24, 24), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)])
print("icon written")
