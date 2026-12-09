"""blender -b --factory-startup --disable-autoexec -P tools/blender_clean_piece.py -- <src glb|zip> <out.glb> <recipe json>
First step for a worn armor piece: keep only the parts we want, cut away what doesn't belong on a chest (sleeves,
legs, a helmet, a stand), then export a clean GLB for blender_bake_prop.py (join, decimate, one baked texture, FBX).
Recipe keys (all optional):
  keep: [part numbers]  as tools/blender_inspect.py numbers them (mesh objects in import order)
  xmax: number          cut everything further than this from the middle, sideways (|x|; sleeves), in the
                        model's own units after parts are joined
  zmin, zmax: numbers   cut everything below / above (height)
  xlo, xhi: numbers     cut everything left of / right of (signed x; one boot out of a pair)
  ymin, ymax: numbers   cut front / back
  mirror_x: true        flip left-right (a right boot made into a left one)
  turn_x: degrees       turn about the left-right axis first (a model lying down: its up made Blender's up)
  turn_z: degrees       turn about the vertical axis so the front faces -Y (Blender's front)
  swap: {"name part": "png path"}  replace each image whose name contains the part (an FBX's embedded texture)
  pose: true            apply a skinned model's current pose before cutting (else its rest pose)"""
import bpy, bmesh, sys, os, json, math, tempfile, zipfile
from mathutils import Vector, Matrix

a = sys.argv[sys.argv.index("--") + 1:]
src, out, recipe = a[0], a[1], json.loads(a[2])
bpy.ops.wm.read_factory_settings(use_empty=True)
if src.lower().endswith(".zip"):
    tmp = tempfile.mkdtemp(); zipfile.ZipFile(src).extractall(tmp)
    cands = [os.path.join(r, f) for r, _, fs in os.walk(tmp) for f in fs if f.lower().endswith((".fbx", ".glb", ".gltf", ".obj"))]
    src = sorted(cands, key=lambda p: [".fbx", ".glb", ".gltf", ".obj"].index(os.path.splitext(p)[1].lower()))[0]
ext = os.path.splitext(src)[1].lower()
if ext in (".glb", ".gltf"): bpy.ops.import_scene.gltf(filepath=src)
elif ext == ".fbx": bpy.ops.import_scene.fbx(filepath=src)
elif ext == ".obj": bpy.ops.wm.obj_import(filepath=src)

for part, path in (recipe.get("swap") or {}).items():
    new = bpy.data.images.load(path)
    for mat in bpy.data.materials:
        if not mat.use_nodes: continue
        for n in mat.node_tree.nodes:
            if n.type == "TEX_IMAGE" and n.image is not None and part.lower() in (n.image.name + n.image.filepath).lower():
                print(f"SWAP {mat.name}: {n.image.name} -> {os.path.basename(path)}"); n.image = new

meshes = [o for o in bpy.context.scene.objects if o.type == "MESH"]
keep = recipe.get("keep")
for i, o in enumerate(list(meshes)):
    if keep is not None and i not in keep:
        bpy.data.objects.remove(o, do_unlink=True)
meshes = [o for o in bpy.context.scene.objects if o.type == "MESH"]

# bake every part's transform (and pose, if asked) into its vertices, then drop skeletons
dg = bpy.context.evaluated_depsgraph_get()
for o in meshes:
    if recipe.get("pose") and any(m.type == "ARMATURE" for m in o.modifiers):
        ev = o.evaluated_get(dg); me = bpy.data.meshes.new_from_object(ev); o.modifiers.clear(); o.data = me
    else:
        for m in [m for m in o.modifiers if m.type == "ARMATURE"]: o.modifiers.remove(m)
    mw = o.matrix_world.copy(); o.parent = None; o.matrix_world = mw
for o in [o for o in bpy.context.scene.objects if o.type != "MESH"]: bpy.data.objects.remove(o, do_unlink=True)
bpy.ops.object.select_all(action="DESELECT")
for o in meshes: o.select_set(True)
bpy.context.view_layer.objects.active = meshes[0]
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
if len(meshes) > 1: bpy.ops.object.join()
obj = bpy.context.view_layer.objects.active

if recipe.get("turn_x"):
    obj.data.transform(Matrix.Rotation(math.radians(recipe["turn_x"]), 4, "X"))
if recipe.get("turn_z"):
    obj.data.transform(Matrix.Rotation(math.radians(recipe["turn_z"]), 4, "Z"))
if recipe.get("mirror_x"):
    obj.data.transform(Matrix.Scale(-1, 4, (1, 0, 0))); obj.data.flip_normals()

# cuts: delete faces whose centre lies outside the kept box (clean enough at these sizes, keeps UVs)
bm = bmesh.new(); bm.from_mesh(obj.data)
def outside(c):
    if "xmax" in recipe and abs(c.x) > recipe["xmax"]: return True
    if "xlo" in recipe and c.x < recipe["xlo"]: return True
    if "xhi" in recipe and c.x > recipe["xhi"]: return True
    for k, ax, lo in (("zmin", 2, True), ("zmax", 2, False), ("ymin", 1, True), ("ymax", 1, False)):
        if k in recipe and ((c[ax] < recipe[k]) if lo else (c[ax] > recipe[k])): return True
    return False
gone = [f for f in bm.faces if outside(f.calc_center_median())]
bmesh.ops.delete(bm, geom=gone, context="FACES")
loose = [v for v in bm.verts if not v.link_faces]
bmesh.ops.delete(bm, geom=loose, context="VERTS")
bm.to_mesh(obj.data); bm.free()

vs = [v.co for v in obj.data.vertices]
lo = Vector([min(v[i] for v in vs) for i in range(3)]); hi = Vector([max(v[i] for v in vs) for i in range(3)])
print(f"CLEAN {len(obj.data.polygons)} faces, {len(gone)} cut, size {hi.x-lo.x:.3f} x {hi.y-lo.y:.3f} x {hi.z-lo.z:.3f}")
bpy.ops.export_scene.gltf(filepath=out, export_format="GLB", use_selection=False)
