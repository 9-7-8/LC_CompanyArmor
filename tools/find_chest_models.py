"""python -I tools/find_chest_models.py <out-dir>
Chest-only armor pieces (her ask 2026-12-09: chest only, a rigid piece on the chest bone, no rigging).
Sketchfab public API, read-only. Free + downloadable, CC0 / BY / SA / NC (no ND), no NoAI tag, under 8,000 triangles.
Writes <out-dir>/candidates.json and one thumbnail per model (<n>.jpg) plus sheet.png, a numbered contact sheet."""
import json, os, sys, time, urllib.parse, urllib.request

QUERIES = ["chest plate", "breastplate", "cuirass", "chest armor", "leather chest armor", "leather vest armor",
           "bulletproof vest", "tactical vest", "plate carrier", "body armor", "kevlar vest", "sci-fi chest armor",
           "sci-fi armor vest", "futuristic chest plate", "power armor chest", "riot armor", "knight breastplate",
           "steel cuirass", "low poly armor", "armor torso"]
LICENCES = ["cc0", "by", "by-sa", "by-nc", "by-nc-sa"]
UA = {"User-Agent": "lc-dev-setup"}


def get(url, raw=False):
    for _ in range(3):
        try:
            with urllib.request.urlopen(urllib.request.Request(url, headers=UA), timeout=30) as r:
                return r.read() if raw else json.load(r)
        except Exception as e:
            err = e; time.sleep(2)
    print("  failed:", url, err, file=sys.stderr)
    return b"" if raw else {}


out = sys.argv[1]; os.makedirs(out, exist_ok=True)
seen, rows = set(), []
for q in QUERIES:
    for lic in LICENCES:
        res = get("https://api.sketchfab.com/v3/search?" + urllib.parse.urlencode(
            {"type": "models", "q": q, "downloadable": "true", "license": lic, "sort_by": "-likeCount", "count": 24})).get("results", [])
        for m in res:
            uid = m.get("uid")
            if uid in seen: continue
            seen.add(uid)
            tags = {t.get("name", "").lower() for t in m.get("tags", [])}
            tris = m.get("faceCount") or 0
            if "noai" in tags or "no-ai" in tags or tris == 0 or tris > 8000: continue
            thumbs = sorted((m.get("thumbnails") or {}).get("images", []), key=lambda i: abs((i.get("width") or 0) - 256))
            rows.append({"uid": uid, "name": m.get("name", "?"), "tris": tris, "licence": (m.get("license") or {}).get("label", lic),
                         "author": m.get("user", {}).get("displayName", "?"), "likes": m.get("likeCount", 0),
                         "url": "https://sketchfab.com/3d-models/" + uid, "thumb": thumbs[0]["url"] if thumbs else "", "query": q})
print(len(rows), "candidates", file=sys.stderr)
rows.sort(key=lambda r: -r["likes"])
for i, r in enumerate(rows):
    r["n"] = i
    if r["thumb"]:
        data = get(r["thumb"], raw=True)
        if data: open(os.path.join(out, f"{i}.jpg"), "wb").write(data)
json.dump(rows, open(os.path.join(out, "candidates.json"), "w", encoding="utf-8"), indent=1, ensure_ascii=False)

from PIL import Image, ImageDraw
cols, cell = 8, 220
for page in range(0, len(rows), 48):
    chunk = rows[page:page + 48]
    sheet = Image.new("RGB", (cols * cell, ((len(chunk) + cols - 1) // cols) * cell), "black")
    d = ImageDraw.Draw(sheet)
    for k, r in enumerate(chunk):
        x, y = (k % cols) * cell, (k // cols) * cell
        p = os.path.join(out, f"{r['n']}.jpg")
        if os.path.exists(p):
            try:
                im = Image.open(p).convert("RGB"); im.thumbnail((cell - 4, cell - 24)); sheet.paste(im, (x + 2, y + 2))
            except Exception: pass
        d.rectangle([x, y + cell - 22, x + cell, y + cell], fill="black")
        d.text((x + 4, y + cell - 20), f"{r['n']}  {r['tris']}t  {r['name'][:22]}", fill="white")
    sheet.save(os.path.join(out, f"sheet{page // 48}.png"))
