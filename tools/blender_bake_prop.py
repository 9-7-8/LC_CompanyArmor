"""blender -b --factory-startup -P blender_bake_prop.py -- <src fbx/glb/dae/obj> <out dir> <name> <size m> <max tris> [palette png] [tex px]

Makes a small, cheap game prop from any model:
  import -> (optional) put a palette texture on every material -> join -> decimate to <max tris>
  -> scale so the longest side is <size m> -> pivot at the centre of its bounds
  -> new UVs -> bake its colours (textures or flat material colours alike) into one <tex px> PNG
  -> export <out>/<name>.fbx + <name>.png, and a preview <name>_preview.png.
One mesh, one material, one small texture: cheap to draw and tiny on disk.
"""
import bpy, sys, os, mathutils
a = sys.argv[sys.argv.index("--") + 1:]
src, out, name, size, max_tris = a[0], a[1], a[2], float(a[3]), int(a[4])
palette = a[5] if len(a) > 5 and a[5] not in ("", "-") else None
px = int(a[6]) if len(a) > 6 else 256
os.makedirs(out, exist_ok=True)

bpy.ops.wm.read_factory_settings(use_empty=True)
ext = os.path.splitext(src)[1].lower()
if ext == ".fbx": bpy.ops.import_scene.fbx(filepath=src)
elif ext == ".dae": bpy.ops.wm.collada_import(filepath=src)
elif ext == ".obj": bpy.ops.wm.obj_import(filepath=src)
else: bpy.ops.import_scene.gltf(filepath=src)

# not the helper shape the glTF importer makes for skeletons (it's hidden, so it can't be selected)
meshes = [o for o in bpy.data.objects if o.type == "MESH" and o.visible_get()]
# KEEP=mat1,mat2: bake only the parts using these materials, but size and centre them by the WHOLE model,
# so several parts baked separately (a gun and its claw) still line up with each other.
frame = None
if os.environ.get("KEEP"):
    keep = [k.strip() for k in os.environ["KEEP"].split(",")]
    ws = [o.matrix_world @ v.co for o in meshes for v in o.data.vertices]
    flo = mathutils.Vector([min(w[i] for w in ws) for i in range(3)]); fhi = mathutils.Vector([max(w[i] for w in ws) for i in range(3)])
    frame = (flo, fhi)
    for o in list(meshes):
        if not any(m is not None and m.name in keep for m in o.data.materials):
            bpy.data.objects.remove(o, do_unlink=True); meshes.remove(o)
for o in bpy.data.objects:
    if o.type != "MESH": o.hide_render = True

if palette:
    img = bpy.data.images.load(palette)
    for o in meshes:
        if not o.data.materials: o.data.materials.append(bpy.data.materials.new("m"))
        for i, m in enumerate(o.data.materials):
            if m is None: m = bpy.data.materials.new("m"); o.data.materials[i] = m
            m.use_nodes = True
            nt = m.node_tree; bsdf = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
            t = nt.nodes.new("ShaderNodeTexImage"); t.image = img; t.interpolation = "Closest"
            nt.links.new(t.outputs["Color"], bsdf.inputs["Base Color"])

bpy.ops.object.select_all(action="DESELECT")
for o in meshes: o.select_set(True)
bpy.context.view_layer.objects.active = meshes[0]
# keep parents' transforms; drop skeletons (an armature left on the mesh squashes it once scaled), keep the rest pose
for o in meshes:
    for md in [m for m in o.modifiers if m.type == "ARMATURE"]: o.modifiers.remove(md)
for o in meshes:
    mw = o.matrix_world.copy(); o.parent = None; o.matrix_world = mw
if len(meshes) > 1: bpy.ops.object.join()
obj = bpy.context.view_layer.objects.active
obj.name = obj.data.name = name
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)

def tris(o): return sum(len(p.vertices) - 2 for p in o.data.polygons)
before = tris(obj)
if before > max_tris:
    m = obj.modifiers.new("Decimate", "DECIMATE"); m.ratio = max_tris / before; m.use_collapse_triangulate = True
    bpy.ops.object.modifier_apply(modifier=m.name)
tm = obj.modifiers.new("Tri", "TRIANGULATE"); bpy.ops.object.modifier_apply(modifier=tm.name)

# scale and centre
vs = [v.co for v in obj.data.vertices]
lo = mathutils.Vector([min(v[i] for v in vs) for i in range(3)]); hi = mathutils.Vector([max(v[i] for v in vs) for i in range(3)])
if frame: lo, hi = frame
s = size / max(hi - lo)
c = (lo + hi) / 2
for v in obj.data.vertices: v.co = (v.co - c) * s

# bake: new UVs, one image
old_uv = obj.data.uv_layers.active
old_uv_name = old_uv.name if old_uv is not None else None  # layer references go stale once a layer is added
# a mesh can have 8 UV layers at most: make room if it's full (losing the last one that isn't active)
while len(obj.data.uv_layers) >= 8:
    obj.data.uv_layers.remove(next(l for l in reversed(list(obj.data.uv_layers)) if l.name != old_uv_name))
bake_uv = obj.data.uv_layers.new(name="bake")
obj.data.uv_layers.active = bake_uv
bpy.ops.object.mode_set(mode="EDIT"); bpy.ops.mesh.select_all(action="SELECT")
bpy.ops.uv.smart_project(angle_limit=1.15, island_margin=0.02)
bpy.ops.object.mode_set(mode="OBJECT")
if old_uv_name is not None:
    for l in obj.data.uv_layers: l.active_render = (l.name == old_uv_name)
    # materials read textures through their own UV map nodes or the render-active map
baked = bpy.data.images.new(name + "_tex", px, px, alpha=False)
for m in obj.data.materials:
    if m is None: continue
    m.use_nodes = True
    n = m.node_tree.nodes.new("ShaderNodeTexImage"); n.image = baked
    for x in m.node_tree.nodes: x.select = False
    n.select = True; m.node_tree.nodes.active = n
    # textures sample the original UVs
    for t in [x for x in m.node_tree.nodes if x.type == "TEX_IMAGE" and x is not n]:
        if old_uv_name is not None and not t.inputs["Vector"].is_linked:
            uvn = m.node_tree.nodes.new("ShaderNodeUVMap"); uvn.uv_map = old_uv_name
            m.node_tree.links.new(uvn.outputs["UV"], t.inputs["Vector"])
if not obj.data.materials:
    m = bpy.data.materials.new("flat"); m.use_nodes = True; obj.data.materials.append(m)
    n = m.node_tree.nodes.new("ShaderNodeTexImage"); n.image = baked; m.node_tree.nodes.active = n
sc = bpy.context.scene
sc.render.engine = "CYCLES"; sc.cycles.samples = 4; sc.cycles.device = "CPU"
sc.render.bake.margin = 4
bpy.ops.object.select_all(action="DESELECT"); obj.select_set(True); bpy.context.view_layer.objects.active = obj
# bake each material's base colour as light: a diffuse bake makes metal and glass black, and misses unlit materials
for m in obj.data.materials:
    if m is None or not m.use_nodes: continue
    nt = m.node_tree
    shader = next((n for n in nt.nodes if n.type == "BSDF_PRINCIPLED"), None)
    inp = shader.inputs["Base Color"] if shader else next((n.inputs["Color"] for n in nt.nodes if n.type in ("EMISSION", "BACKGROUND")), None)
    outn = next((n for n in nt.nodes if n.type == "OUTPUT_MATERIAL" and n.is_active_output), None)
    if inp is None or outn is None: print("BAKE: no colour found in", m.name); continue
    em = nt.nodes.new("ShaderNodeEmission")
    if inp.is_linked: nt.links.new(inp.links[0].from_socket, em.inputs["Color"])
    else: em.inputs["Color"].default_value = inp.default_value
    nt.links.new(em.outputs["Emission"], outn.inputs["Surface"])
bpy.ops.object.bake(type="EMIT", use_clear=True)
png = os.path.join(out, name + ".png")
baked.filepath_raw = png; baked.file_format = "PNG"; baked.save()

# one material, only the bake UVs
for nm in [l.name for l in obj.data.uv_layers if l.name != "bake"]: obj.data.uv_layers.remove(obj.data.uv_layers[nm])
obj.data.uv_layers["bake"].name = "UVMap"
obj.data.materials.clear()
mat = bpy.data.materials.new(name); mat.use_nodes = True
bsdf = next(n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
t = mat.node_tree.nodes.new("ShaderNodeTexImage"); t.image = bpy.data.images.load(png)
mat.node_tree.links.new(t.outputs["Color"], bsdf.inputs["Base Color"])
obj.data.materials.append(mat)

bpy.ops.object.select_all(action="DESELECT"); obj.select_set(True)
bpy.ops.export_scene.fbx(filepath=os.path.join(out, name + ".fbx"), use_selection=True, object_types={"MESH"},
                         apply_scale_options="FBX_SCALE_UNITS", mesh_smooth_type="FACE", path_mode="STRIP",
                         bake_space_transform=True, axis_forward="-Z", axis_up="Y")

# preview
sc.render.engine = "BLENDER_WORKBENCH"; sc.display.shading.color_type = "TEXTURE"; sc.display.shading.light = "STUDIO"
sc.render.resolution_x = sc.render.resolution_y = 256
sc.world = bpy.data.worlds.new("w")
cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam")); sc.collection.objects.link(cam); sc.camera = cam
d = mathutils.Vector((1.0, -1.4, 0.8)).normalized(); cam.location = d * size * 1.9
cam.rotation_euler = (-cam.location).to_track_quat("-Z", "Y").to_euler(); cam.data.clip_start = 0.001
sc.render.filepath = os.path.join(out, name + "_preview.png"); bpy.ops.render.render(write_still=True)
print("PROP", name, before, "->", tris(obj), "tris", f"{px}px")
