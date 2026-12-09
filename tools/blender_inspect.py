"""blender -b --factory-startup --disable-autoexec -P tools/blender_inspect.py -- <model.glb|.zip> <out.png>
Lists every mesh part (name, triangles, size, centre) and renders a front + side picture with the parts in different colours,
numbered, so the parts to keep can be picked. A .zip (Sketchfab original) is unpacked to a temp folder first."""
import bpy, sys, os, math, tempfile, zipfile, colorsys
from mathutils import Vector

args = sys.argv[sys.argv.index("--") + 1:]
src, out = args[0], args[1]
bpy.ops.wm.read_factory_settings(use_empty=True)
if src.lower().endswith(".zip"):
    tmp = tempfile.mkdtemp(); zipfile.ZipFile(src).extractall(tmp)
    cands = [os.path.join(r, f) for r, _, fs in os.walk(tmp) for f in fs if f.lower().endswith((".fbx", ".glb", ".gltf", ".obj", ".blend"))]
    src = sorted(cands, key=lambda p: [".fbx", ".glb", ".gltf", ".obj", ".blend"].index(os.path.splitext(p)[1].lower()))[0]
ext = os.path.splitext(src)[1].lower()
if ext in (".glb", ".gltf"): bpy.ops.import_scene.gltf(filepath=src)
elif ext == ".fbx": bpy.ops.import_scene.fbx(filepath=src)
elif ext == ".obj": bpy.ops.wm.obj_import(filepath=src)
print("SOURCE", os.path.basename(src))

meshes = [o for o in bpy.context.scene.objects if o.type == "MESH"]
dg = bpy.context.evaluated_depsgraph_get()
lo, hi = Vector((1e9,) * 3), Vector((-1e9,) * 3)
info = []
for i, o in enumerate(meshes):
    ev = o.evaluated_get(dg); m = ev.to_mesh()
    tris = sum(len(p.vertices) - 2 for p in m.polygons)
    pts = [o.matrix_world @ v.co for v in m.vertices]
    ev.to_mesh_clear()
    if not pts: continue
    a = Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
    b = Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
    lo = Vector(map(min, lo, a)); hi = Vector(map(max, hi, b))
    info.append((i, o, tris, a, b))
    print(f"PART {i}: {o.name} | {tris} tris | size {b.x-a.x:.2f} x {b.y-a.y:.2f} x {b.z-a.z:.2f} | centre {(a.x+b.x)/2:.2f},{(a.y+b.y)/2:.2f},{(a.z+b.z)/2:.2f} | armature {bool(o.find_armature())}")
print(f"TOTAL {sum(t for _, _, t, _, _ in info)} tris, {len(info)} parts, size {hi.x-lo.x:.2f} x {hi.y-lo.y:.2f} x {hi.z-lo.z:.2f}")

# colour each part, number it
for k, (i, o, *_r) in enumerate(info):
    mat = bpy.data.materials.new(f"part{i}"); r, g, b = colorsys.hsv_to_rgb((k * 0.618) % 1, 0.65, 0.95)
    mat.diffuse_color = (r, g, b, 1)
    o.data.materials.clear(); o.data.materials.append(mat)
    o.color = (r, g, b, 1)
sc = bpy.context.scene
sc.render.engine = "BLENDER_WORKBENCH"; sc.display.shading.color_type = "OBJECT"; sc.display.shading.light = "STUDIO"
sc.render.resolution_x, sc.render.resolution_y = 1400, 800
centre = (lo + hi) / 2; size = max(hi - lo)
cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam")); sc.collection.objects.link(cam); sc.camera = cam
cam.data.type = "ORTHO"; cam.data.ortho_scale = size * 1.25
for k, (i, o, t, a, b) in enumerate(info):  # labels
    txt = bpy.data.curves.new(f"l{i}", "FONT"); txt.body = str(i); txt.size = size * 0.04
    lo_ = bpy.data.objects.new(f"l{i}", txt); sc.collection.objects.link(lo_)
    lo_.location = ((a + b) / 2) + Vector((0, -size, 0)); lo_.rotation_euler = (math.radians(90), 0, 0); lo_.color = (0, 0, 0, 1)
shots = []
for name, d, rot in (("front", Vector((0, -1, 0)), (math.radians(90), 0, 0)), ("side", Vector((1, 0, 0)), (math.radians(90), 0, math.radians(90)))):
    cam.location = centre + d * size * 3; cam.rotation_euler = rot
    for k, (i, *_r) in enumerate(info):
        l = bpy.data.objects[f"l{i}"]; l.hide_render = name != "front"
    sc.render.filepath = out.replace(".png", f"-{name}.png"); bpy.ops.render.render(write_still=True); shots.append(sc.render.filepath)
print("PICTURES", shots)
