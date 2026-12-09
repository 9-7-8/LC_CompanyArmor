"""python -I tools/melange_nologo.py
The Melange vest's colour texture carries its maker's "M" logo in four places (her ask, 2026-12-09: take it off; left
blank). Copies model-sources/melange-vest/melange-tactical-vest.zip to work/melange-nologo.zip with each logo painted over:
inside each box, the bright (gold) pixels are filled with the box's plain fabric colour, their edges blended from the fabric around them.
The source zip stays as downloaded (raw stays raw)."""
import io, os, zipfile
from PIL import Image, ImageFilter

R = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SRC = os.path.join(R, "model-sources", "melange-vest", "melange-tactical-vest.zip")
OUT = os.path.join(R, "work", "melange-nologo.zip")
# boxes on the 1024 px texture (x0, y0, x1, y1): small M square, M on the side, M badge with laurels, laurel wings
BOXES = [(620, 85, 690, 160), (0, 520, 65, 590), (15, 815, 150, 925), (875, 660, 1000, 725)]


def clean(im):
    px = im.load()
    for x0, y0, x1, y1 in BOXES:
        hole = set()
        for y in range(y0, y1):
            for x in range(x0, x1):
                r, g, b = px[x, y][:3]
                if (r + g + b) / 3 > 62 or r - b > 12:   # gold print, not the black fabric
                    hole.add((x, y))
        # grow the hole a little so the print's soft edge goes too
        hole |= {(x + dx, y + dy) for x, y in hole for dx in (-1, 0, 1) for dy in (-1, 0, 1)}
        # the fabric's own colour: the middle of the box's dark pixels; the hole is filled with it, then edges blended in
        fabric = sorted(px[x, y] for y in range(y0, y1) for x in range(x0, x1) if (x, y) not in hole)
        flat = fabric[len(fabric) // 2] if fabric else (40, 40, 40)
        for p in [p for p in hole if not any((p[0] + dx, p[1] + dy) not in hole for dx in (-2, 0, 2) for dy in (-2, 0, 2))]:
            px[p] = flat; hole.discard(p)
        while hole:
            filled = {}
            for x, y in hole:
                ns = [px[x + dx, y + dy] for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1))
                      if (x + dx, y + dy) not in hole and 0 <= x + dx < im.width and 0 <= y + dy < im.height]
                if ns: filled[(x, y)] = tuple(sum(c[i] for c in ns) // len(ns) for i in range(len(ns[0])))
            if not filled: break
            for p, c in filled.items(): px[p] = c
            hole -= set(filled)
        # soften the patch so it reads as fabric, not a smear
        box = im.crop((x0, y0, x1, y1)).filter(ImageFilter.GaussianBlur(1.2))
        im.paste(box, (x0, y0))
    return im


with zipfile.ZipFile(SRC) as zi, zipfile.ZipFile(OUT, "w", zipfile.ZIP_DEFLATED) as zo:
    for n in zi.namelist():
        data = zi.read(n)
        if n.endswith("_DIF.png"):
            im = clean(Image.open(io.BytesIO(data)).convert("RGB"))
            b = io.BytesIO(); im.save(b, "PNG"); data = b.getvalue()
            im.resize((768, 768)).save(os.path.join(R, "work", "melange-nologo-check.png"))
            im.save(os.path.join(R, "work", "melange-nologo-DIF.png"))   # the FBX embeds its own copy: the clean step swaps this in
        zo.writestr(n, data)
print("written", OUT)
