"""blender -b --factory-startup --disable-autoexec -P tools/blender_export_mesh.py -- <baked .fbx> <out .mesh>
Writes a baked piece (one mesh, UVMap, from blender_bake_prop.py) as a small binary the mod turns into a Unity Mesh in game,
so no Unity editor (or licence) is needed. Coordinates are converted to Unity's: Blender front -Y -> Unity +Z, up Z -> Y,
the piece's right (-X) -> +X (a mirror, so triangles are reversed).
Format (little endian): 'CAM1', int vertices, int triangles, then per vertex 8 floats (pos xyz, normal xyz, uv),
then 3 ints per triangle."""
import bpy, bmesh, sys, struct
a = sys.argv[sys.argv.index("--") + 1:]
src, out = a[0], a[1]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=src)
obj = next(o for o in bpy.data.objects if o.type == "MESH")
bpy.context.view_layer.objects.active = obj; obj.select_set(True)
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
me = obj.data
bm = bmesh.new(); bm.from_mesh(me); bmesh.ops.triangulate(bm, faces=bm.faces); bm.to_mesh(me); bm.free()
me.calc_loop_triangles()
uv = me.uv_layers.active.data
verts, index, tris = [], {}, []
def conv(v): return (-v[0], v[2], -v[1])
for lt in me.loop_triangles:
    tri = []
    for li in lt.loops:
        l = me.loops[li]
        p = conv(me.vertices[l.vertex_index].co); n = conv(l.normal); t = tuple(uv[li].uv)
        key = (round(p[0], 5), round(p[1], 5), round(p[2], 5), round(n[0], 3), round(n[1], 3), round(n[2], 3), round(t[0], 5), round(t[1], 5))
        if key not in index: index[key] = len(verts); verts.append(p + n + t)
        tri.append(index[key])
    tris.append((tri[0], tri[2], tri[1]))   # mirrored: reverse the winding
with open(out, "wb") as f:
    f.write(b"CAM1"); f.write(struct.pack("<ii", len(verts), len(tris)))
    for v in verts: f.write(struct.pack("<8f", *v))
    for t in tris: f.write(struct.pack("<3i", *t))
xs = [v[0] for v in verts]; ys = [v[1] for v in verts]; zs = [v[2] for v in verts]
print(f"MESH {out}: {len(verts)} vertices, {len(tris)} triangles, size {max(xs)-min(xs):.3f} x {max(ys)-min(ys):.3f} x {max(zs)-min(zs):.3f}")
