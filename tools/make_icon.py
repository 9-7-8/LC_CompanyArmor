"""python -I tools/make_icon.py: draws release/icon.png (256x256): a steel chest plate with an orange glowing edge on a dark
background, four rivets and claw scratches, in the game's terminal colours. Our own art, no game assets; no body shape (gender neutral)."""
import os
from PIL import Image, ImageDraw, ImageFilter

R = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
S = 4 * 256
img = Image.new("RGB", (S, S), (8, 9, 11))


def plate(scale=1.0):
    # a shield-like plate: flat shoulders, straight sides, pointed bottom
    cx, top = S * .5, S * .16
    w, h = S * .30 * scale, S * .70 * scale
    pts = [(cx - w, top + S * .06), (cx - w * .55, top), (cx - w * .18, top + S * .05), (cx + w * .18, top + S * .05),
           (cx + w * .55, top), (cx + w, top + S * .06), (cx + w * .92, top + h * .62), (cx, top + h), (cx - w * .92, top + h * .62)]
    return pts


# orange glow behind the edge
glow = Image.new("RGB", (S, S), (0, 0, 0))
ImageDraw.Draw(glow).polygon(plate(1.06), fill=(255, 107, 0))
glow = glow.filter(ImageFilter.GaussianBlur(S // 28))
img = Image.blend(img, glow, 0.55)
d = ImageDraw.Draw(img)
d.polygon(plate(1.0), fill=(255, 107, 0))                 # orange rim
d.polygon(plate(0.93), fill=(110, 116, 126))              # steel
# a lighter band down the middle (the plate's ridge)
cx = S * .5
d.polygon([(cx - S * .035, S * .23), (cx + S * .035, S * .23), (cx + S * .02, S * .78), (cx - S * .02, S * .78)], fill=(150, 156, 166))
# shadow on one side
d.polygon([(cx + S * .04, S * .23), (cx + S * .25, S * .22), (cx + S * .24, S * .58), (cx + S * .02, S * .80)], fill=(92, 97, 106))
# rivets
for x, y in ((cx - S * .21, S * .27), (cx + S * .21, S * .27), (cx - S * .20, S * .55), (cx + S * .20, S * .55)):
    r = S * .018
    d.ellipse([x - r, y - r, x + r, y + r], fill=(60, 63, 70))
    d.ellipse([x - r * .5, y - r * .7, x + r * .3, y - r * .1], fill=(190, 195, 205))
# a dent from a hit
for k in range(3):
    d.line([(cx - S * (.16 - .03 * k), S * (.36 + .025 * k)), (cx - S * (.07 - .03 * k), S * (.45 + .025 * k))], fill=(70, 74, 82), width=S // 140)

img = img.resize((256, 256), Image.LANCZOS)
os.makedirs(os.path.join(R, "release"), exist_ok=True)
img.save(os.path.join(R, "release", "icon.png"))
print("release/icon.png")
