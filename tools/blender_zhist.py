"""blender -b --factory-startup --disable-autoexec -P tools/blender_zhist.py -- <clean.glb>
Prints how many faces sit at each height of a cleaned piece (20 bands), to choose a zmin/zmax cut."""
import bpy, sys
a = sys.argv[sys.argv.index("--") + 1:]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=a[0])
zs, xs = [], []
for o in bpy.context.scene.objects:
    if o.type != "MESH": continue
    for p in o.data.polygons:
        c = o.matrix_world @ p.center; zs.append(c.z); xs.append(abs(c.x))
lo, hi = min(zs), max(zs); n = 20
for i in range(n):
    a0 = lo + (hi - lo) * i / n; a1 = lo + (hi - lo) * (i + 1) / n
    band = [x for z, x in zip(zs, xs) if a0 <= z < a1 or (i == n - 1 and z == hi)]
    print(f"ZH {a0:8.3f}..{a1:8.3f}: {len(band):6d} faces, widest |x| {max(band) if band else 0:.3f}")
