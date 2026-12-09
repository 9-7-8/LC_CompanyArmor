"""python -I tools/find_boots.py <outdir>
Sketchfab public API search for light, free, downloadable boots (CC0/CC-BY family, under 3,000 triangles), skipping NoAI tags
and anything that looks like a game rip (game names in tags, "Items>" style names). Writes boots.md with links and a
numbered thumbnail sheet boots.png for her to pick from."""
import json, sys, time, io, os, urllib.parse, urllib.request
from PIL import Image, ImageDraw, ImageFont

UA = {"User-Agent": "lc-dev-setup"}
QUERIES = ["boots", "boot", "combat boots", "work boots", "armor boots", "metal boots", "heavy boots", "military boots", "rubber boots", "steel toe boots"]
RIP_WORDS = ["zelda", "twilight princess", "nintendo", "rip", "ripped", "fortnite", "minecraft", "skyrim", "halo", "counter-strike", "cs2", "csgo",
             "overwatch", "pokemon", "mario", "fallout", "elden", "dark souls", "warframe", "roblox", "valorant", "apex", "pubg", "ffxiv", "wow", "genshin", "metroid", "ratchet", "shrek", "hello neighbor"]
out = sys.argv[1]; os.makedirs(out, exist_ok=True)

def get(url):
    for _ in range(4):
        try:
            with urllib.request.urlopen(urllib.request.Request(url, headers=UA), timeout=30) as r:
                return json.load(r) if not url.endswith((".jpeg", ".jpg", ".png")) and "media.sketchfab" not in url else r.read()
        except Exception as e:
            time.sleep(3)
    return None

seen, found = set(), []
for q in QUERIES:
    for lic in ["cc0", "by", "by-sa", "by-nc", "by-nc-sa"]:
        url = "https://api.sketchfab.com/v3/search?" + urllib.parse.urlencode({"type": "models", "q": q, "downloadable": "true", "license": lic, "max_face_count": 3000, "count": 24})
        d = get(url); time.sleep(0.6)
        for m in (d or {}).get("results", []):
            if m["uid"] in seen: continue
            seen.add(m["uid"])
            tags = [t["name"].lower() for t in m.get("tags", [])]
            text = (m["name"] + " " + " ".join(tags)).lower()
            nm = m["name"].lower()
            if "boot" not in nm or any(w in nm for w in ["booth", "puss", "dachshund", "u-boot", "neighbor", "space jump", "ratchet", "sword", "metroid"]): continue
            if any(t in ("noai", "no-ai", "noaitraining") for t in tags): continue
            if any(w in text for w in RIP_WORDS) or ">" in m["name"]: continue
            if (m.get("faceCount") or 0) > 3000 or m.get("price"): continue
            thumbs = sorted(m.get("thumbnails", {}).get("images", []), key=lambda i: abs(i["width"] - 256))
            found.append(dict(uid=m["uid"], name=m["name"], tris=m.get("faceCount"), by=m["user"]["username"], lic=lic,
                              url="https://sketchfab.com/3d-models/" + m["uid"], thumb=thumbs[0]["url"] if thumbs else None))
found.sort(key=lambda f: f["tris"] or 0)
found = found[:40]
f = ImageFont.truetype("arial.ttf", 16)
sheet = Image.new("RGB", (8 * 220, 220 * ((len(found) + 7) // 8)), (30, 30, 30))
with open(os.path.join(out, "boots.md"), "w", encoding="utf-8") as md:
    for i, m in enumerate(found, 1):
        md.write(f"{i}. [{m['name']}]({m['url']}) - {m['tris']} triangles, {m['lic']}, by {m['by']}\n")
        if m["thumb"]:
            raw = get(m["thumb"])
            try:
                im = Image.open(io.BytesIO(raw)).convert("RGB"); im.thumbnail((216, 196))
                sheet.paste(im, (((i - 1) % 8) * 220 + 2, ((i - 1) // 8) * 220 + 22))
            except Exception: pass
        ImageDraw.Draw(sheet).text((((i - 1) % 8) * 220 + 4, ((i - 1) // 8) * 220 + 2), f"{i}  {m['tris']} tris", fill=(255, 200, 120), font=f)
sheet.save(os.path.join(out, "boots.png"))
print(len(found), "boots")
