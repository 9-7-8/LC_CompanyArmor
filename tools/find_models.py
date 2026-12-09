"""python -I tools/find_models.py <out.md>
Searches Sketchfab's public API (read-only, no login) for free, downloadable, CC0 / CC-BY (and NC/SA, which our rules allow)
models for each armor tier and piece. Skips NoAI-tagged models, ND licences and anything over 8,000 triangles. Writes a
shortlist, low-poly first. Downloads still need her Sketchfab login (MODELS.md in lethal-company/)."""
import json, sys, time, urllib.parse, urllib.request

WANTED = [
    ("leather", "Leather armor", ["leather armor", "leather cuirass", "leather chest armor"]),
    ("kevlar", "Kevlar vest", ["kevlar vest", "bulletproof vest", "tactical vest", "plate carrier"]),
    ("aluminum", "Aluminum plate", ["breastplate", "chest plate armor", "cuirass"]),
    ("steel", "Steel plate", ["steel breastplate", "plate armor chest", "knight cuirass"]),
    ("heavysteel", "Heavy steel plate", ["heavy armor chest", "heavy plate armor", "riot armor"]),
    ("vibranium", "Vibranium plate", ["sci-fi chest armor", "futuristic armor vest", "power armor chest"]),
    ("unobtanium", "Unobtanium plate", ["sci-fi body armor", "exosuit chest", "alien armor"]),
    ("harness", "Bracing harness", ["climbing harness", "safety harness", "tactical harness"]),
    ("boots", "Weighted boots", ["heavy boots", "combat boots", "work boots"]),
    ("gorget", "Gorget", ["gorget", "neck guard armor", "armor collar"]),
    ("webcutters", "Web cutters", ["shears", "bolt cutters", "garden shears", "scissors"]),
]
UA = {"User-Agent": "lc-dev-setup"}
LICENCES = ["cc0", "by", "by-sa", "by-nc", "by-nc-sa"]


def get(url):
    for _ in range(3):
        try:
            with urllib.request.urlopen(urllib.request.Request(url, headers=UA), timeout=30) as r:
                return json.load(r)
        except Exception as e:
            err = e; time.sleep(2)
    print("  failed:", url, err, file=sys.stderr)
    return {}


def search(q, lic):
    return get("https://api.sketchfab.com/v3/search?" + urllib.parse.urlencode(
        {"type": "models", "q": q, "downloadable": "true", "license": lic, "sort_by": "-likeCount", "count": 24})).get("results", [])


out = ["# Armor model shortlist (Claude, from Sketchfab's public API)", "",
       "by: claude, reviewed: no. Free and downloadable, CC0 / CC-BY / NC / SA, no NoAI tag, under 8,000 triangles. "
       "Licence, tags and size checked here; looks NOT judged: open the links. The Leather Armor Cuirass she linked "
       "(2026-12-09) is a paid Store model tagged NoAI, so it can't be used.", ""]
for key, title, queries in WANTED:
    seen, rows = set(), []
    for q in queries:
        for lic in LICENCES:
            for m in search(q, lic):
                uid = m.get("uid")
                if uid in seen: continue
                seen.add(uid)
                tags = {t.get("name", "").lower() for t in m.get("tags", [])}
                tris = m.get("faceCount") or 0
                label = (m.get("license") or {}).get("label", lic)
                if "noai" in tags or "no-ai" in tags or tris == 0 or tris > 8000 or "nd" in lic: continue
                rows.append((tris, m.get("name", "?"), label, m.get("user", {}).get("displayName", "?"), m.get("likeCount", 0),
                             "https://sketchfab.com/3d-models/" + uid))
    rows.sort()
    out += [f"## {title} (`{key}`)", "", "| Triangles | Model | Licence | Author | Likes | Link |", "|---|---|---|---|---|---|"]
    out += [f"| {t:,} | {n.replace('|', '/')} | {l} | {a.replace('|', '/')} | {k} | {u} |" for t, n, l, a, k, u in rows[:8]] or ["| | none found | | | | |"]
    out.append("")
    print(title, len(rows), file=sys.stderr)
open(sys.argv[1], "w", encoding="utf-8").write("\n".join(out))
