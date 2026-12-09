"""python -I tools/file_sources.py <incoming-dir> <model-sources-dir>
Moves each downloaded Sketchfab file (untouched) into model-sources/<folder>/ and writes source.txt from Sketchfab's
public API (read-only): name, link, author, licence, triangles, credit line. Same layout as lethal-company/model-sources."""
import json, os, shutil, sys, urllib.request

MODELS = {  # folder: (file, uid, what it's for, extra note)
    "melange-vest": ("melange-tactical-vest.zip", "2332ab09a90b4d0391447991be9e21eb", "tiers 1-2 (leather brown, kevlar black); logo removed", ""),
    "scifi-chest": ("sci-fi_chest_armor.glb", "34a4d75cf75f4543ba3b7a2bf3c6f48e", "vibranium", ""),
    "holster-pack": ("vest_armor_holster_lowpoly_gameready_pack.glb", "7c41d35e505c4057abe60f89537408bd", "spare vests and straps (split apart)", ""),
    "avacynian-knight": ("avacynian_knight_armor.glb", "d6cc1b40412c4eb9bcf61e6accfbc89b", "plate tiers (recoloured)",
                         "Fan art inspired by Magic: the Gathering (Wizards of the Coast Fan Content Policy: free, not endorsed by Wizards)."),
    "body-armor": ("body_armor.glb", "5a16b507ea484458aa956a3bc3548412", "plate tiers (recoloured)", ""),
    "scifi-clothing": ("sci-fi_armor_clothing.glb", "2707c5a2601244daa4226357e63c4f76", "unobtanium (decimated)", ""),
    "spartan": ("spartan_armour_mkv_-_halo_reach.glb", "57070b2fd9ff472c8988e76d8c5cbe66", "Spartan tier",
                "Fan art of Halo Reach's Mark V armour. Used under Microsoft's Game Content Usage Rules: the mod is free and "
                "non-commercial; it is not endorsed by or affiliated with Microsoft."),
    "diving-harness": ("a_diving_harness.glb", "7fcb02ee10dd4fc0b38424ca23515fba", "Bracing harness (chest; cleaned up, decimated)", "AI-generated model (Rodin Gen-1), per its Sketchfab page."),
    "articulated-boots": ("metallic_articulated_boots.glb", "50c86db635ff4d95bdc9c3db193191e8", "Weighted boots (one per foot bone; cleaned up, decimated)", "AI-generated model, per its Sketchfab page (tag createdwithai)."),
    "claws": ("claws.glb", "dbd24958bd0245d1955f0f8abb1abba8", "Web cutters (one per hand bone)", ""),
}
src, dst = sys.argv[1], sys.argv[2]
for folder, (fn, uid, use, note) in MODELS.items():
    p = os.path.join(src, fn)
    if not os.path.exists(p): print("missing", fn); continue
    d = json.load(urllib.request.urlopen(urllib.request.Request("https://api.sketchfab.com/v3/models/" + uid, headers={"User-Agent": "lc-dev-setup"}), timeout=30))
    lic = d.get("license") or {}
    url = "https://sketchfab.com/3d-models/" + uid
    user = d.get("user", {})
    out = os.path.join(dst, folder); os.makedirs(out, exist_ok=True)
    shutil.move(p, os.path.join(out, fn))
    lines = [f"for: {use}", f"file: {fn} (Sketchfab download, untouched)", f"model: {d.get('name')}", f"url: {url}",
             f"author: {user.get('displayName')} (@{user.get('username')})", f"licence: {lic.get('label')}", f"licence link: {lic.get('url')}",
             f"triangles: {d.get('faceCount')}", f"credit: \"{d.get('name')}\" ({url}) by {user.get('displayName')} is licensed under {lic.get('label')} ({lic.get('url')})."]
    if note: lines.append("note: " + note)
    open(os.path.join(out, "source.txt"), "w", encoding="utf-8").write("\n".join(lines) + "\n")
    print(folder, "ok")
