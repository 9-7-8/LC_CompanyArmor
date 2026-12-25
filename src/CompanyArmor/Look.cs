using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace CompanyArmorMod
{
    /// <summary>What armor looks like on a body: rigid pieces fixed to the bone they sit on (her ask, 2026-12-09: chest only,
    /// no animating; every piece shows while worn). Each piece is a small mesh and texture inside the DLL (Assets/Pieces,
    /// made by tools/make_pieces.sh and tools/blender_export_mesh.py), built into a Unity mesh in game, so no asset bundle.
    /// It's sized to the body it goes on, measured from that body's own mesh, so it fits any scale.</summary>
    internal static class Look
    {
        internal enum Slot { Chest, Harness, Feet, Hands }

        /// <summary>One shape: its mesh file, which way it's turned to face forward, and how big it is next to the body part.</summary>
        internal class Shape
        {
            public string File; public Slot Slot;
            /// <summary>Degrees about the vertical axis that turn the model's front to the body's front.</summary>
            public float Yaw;
            /// <summary>Chest and harness: width / the gap between the shoulder joints. Feet: length / the foot's length. Hands: length in metres.</summary>
            public float Size = 1.2f;
            /// <summary>Chest and harness: the most height allowed, as a share of neck to waist.</summary>
            public float Length = 1f;
            /// <summary>Recolour: the texture made into shades of this colour (null: as it is).</summary>
            public Color? Colour;
        }

        /// <summary>Her picks (2026-12-09). Leather is the kevlar vest made brown, with its logo taken off.</summary>
        internal static readonly Dictionary<string, Shape> ByDef = new Dictionary<string, Shape>
        {
            [Defs.Ns + "leather"] = new Shape { File = "Melange", Slot = Slot.Chest, Size = 1.3f, Length = 0.85f, Colour = new Color(0.55f, 0.34f, 0.18f) },
            [Defs.Ns + "kevlar"] = new Shape { File = "Melange", Slot = Slot.Chest, Size = 1.3f, Length = 0.85f, Colour = new Color(0.22f, 0.23f, 0.25f) },
            [Defs.Ns + "aluminum"] = new Shape { File = "BodyArmor", Slot = Slot.Chest, Size = 1.3f, Length = 0.85f, Colour = new Color(0.82f, 0.84f, 0.88f) },
            [Defs.Ns + "steel"] = new Shape { File = "Avacynian", Slot = Slot.Chest, Yaw = 90f, Size = 1.3f },
            [Defs.Ns + "heavysteel"] = new Shape { File = "BodyArmor", Slot = Slot.Chest, Size = 1.35f, Length = 0.9f },
            [Defs.Ns + "spartan"] = new Shape { File = "Spartan", Slot = Slot.Chest, Size = 1.45f },
            [Defs.Ns + "vibranium"] = new Shape { File = "SciFiChest", Slot = Slot.Chest, Size = 1.3f, Length = 0.85f },
            [Defs.Ns + "unobtanium"] = new Shape { File = "SciFiClothing", Slot = Slot.Chest, Size = 1.4f },
            [Defs.Ns + "harness"] = new Shape { File = "DivingHarness", Slot = Slot.Harness, Size = 1.15f },
            [Defs.Ns + "boots"] = new Shape { File = "Boot", Slot = Slot.Feet, Yaw = 180f, Size = 1.6f },
            [Defs.Ns + "webcutters"] = new Shape { File = "Claw", Slot = Slot.Hands, Size = 0.3f },
        };

        // ---------------- meshes and materials, made once ----------------
        static readonly Dictionary<string, Mesh> meshes = new Dictionary<string, Mesh>();
        static readonly Dictionary<string, Material> materials = new Dictionary<string, Material>();

        static Stream Resource(string name) => typeof(Look).Assembly.GetManifestResourceStream("CompanyArmor.Pieces." + name);

        internal static Mesh MeshOf(string file)
        {
            if (meshes.TryGetValue(file, out var m)) return m;
            using (var s = Resource(file + ".mesh"))
            {
                if (s == null) { Plugin.Log.LogWarning($"no mesh {file} in the DLL"); return meshes[file] = null; }
                var r = new BinaryReader(s);
                if (new string(r.ReadChars(4)) != "CAM1") { Plugin.Log.LogWarning($"{file}: not a piece mesh"); return meshes[file] = null; }
                int nv = r.ReadInt32(), nt = r.ReadInt32();
                var pos = new Vector3[nv]; var nrm = new Vector3[nv]; var uv = new Vector2[nv];
                for (int i = 0; i < nv; i++)
                {
                    pos[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                    nrm[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                    uv[i] = new Vector2(r.ReadSingle(), r.ReadSingle());
                }
                var tri = new int[nt * 3];
                for (int i = 0; i < tri.Length; i++) tri[i] = r.ReadInt32();
                m = new Mesh { name = "CompanyArmor_" + file, indexFormat = nv > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
                m.vertices = pos; m.normals = nrm; m.uv = uv; m.triangles = tri;
                m.RecalculateBounds(); m.RecalculateTangents();
                return meshes[file] = m;
            }
        }

        internal static Material MaterialOf(Shape s, Material template)
        {
            string key = KeyOf(s);
            if (materials.TryGetValue(key, out var mat) && mat != null) return mat;
            var tex = Picture(s);
            tex.name = "CompanyArmor_" + key;
            // Only the graphics card needs the picture: letting go of the copy in system memory halves what a look costs.
            // A look mod from before LookPixels (Armor Tailor 0.1.1 or older) still reads this texture, so with one
            // installed it's left as it was.
            if (!OldLookReader)
            {
                if (Plugin.CompressLooks.Value) tex.Compress(false);
                tex.Apply(false, true);
            }
            var shader = Shader.Find("HDRP/Lit");
            mat = shader != null ? new Material(shader) : new Material(template);
            mat.name = "CompanyArmor_" + key;
            mat.SetTexture("_BaseColorMap", tex); mat.SetColor("_BaseColor", Color.white);
            mat.SetFloat("_Metallic", 0.2f); mat.SetFloat("_Smoothness", 0.4f);
            return materials[key] = mat;
        }

        /// <summary>A shape's picture as its texture stores it (bottom row first), decoded from the DLL each time it's
        /// asked for: look mods read it once and keep what they need.</summary>
        internal static Color32[] PixelsOf(Shape s, out int width, out int height)
        {
            var tex = Picture(s);
            width = tex.width; height = tex.height;
            var px = tex.GetPixels32();
            UnityEngine.Object.Destroy(tex);
            return px;
        }

        static string KeyOf(Shape s) => s.File + (s.Colour.HasValue ? "/" + ColorUtility.ToHtmlStringRGB(s.Colour.Value) : "");

        /// <summary>The shape's picture from the DLL, recoloured if the shape says so; still readable.</summary>
        static Texture2D Picture(Shape s)
        {
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, true);
            using (var st = Resource(s.File + ".png"))
            using (var ms = new MemoryStream()) { st?.CopyTo(ms); ImageConversion.LoadImage(tex, ms.ToArray(), false); }
            if (s.Colour.HasValue) Recolour(tex, s.Colour.Value);
            return tex;
        }

        const string ArmorTailorGuid = "nine78.armortailor";
        static readonly Version FirstLookPixelsReader = new Version(0, 1, 2);
        static bool OldLookReader =>
            BepInEx.Bootstrap.Chainloader.PluginInfos.TryGetValue(ArmorTailorGuid, out var info) && info.Metadata.Version < FirstLookPixelsReader;

        /// <summary>Shades of one colour: dark parts stay dark, light parts take the colour (the black vest made into leather).</summary>
        static void Recolour(Texture2D t, Color c)
        {
            var px = t.GetPixels32();
            for (int i = 0; i < px.Length; i++)
            {
                float l = (0.3f * px[i].r + 0.59f * px[i].g + 0.11f * px[i].b) / 255f;
                float k = 0.3f + 1.1f * l;
                px[i] = new Color32((byte)Mathf.Clamp(c.r * k * 255f, 0, 255), (byte)Mathf.Clamp(c.g * k * 255f, 0, 255), (byte)Mathf.Clamp(c.b * k * 255f, 0, 255), 255);
            }
            t.SetPixels32(px); t.Apply(true);
        }

        // ---------------- the body ----------------
        /// <summary>A body measured once: its bones and where its skin is, in the body's own frame (x right, y up, z forward).</summary>
        internal class Body
        {
            public Transform Root; public SkinnedMeshRenderer Skin;
            public Dictionary<string, Transform> Bones = new Dictionary<string, Transform>();
            public Vector3[] Points;
            public Transform Bone(params string[] names)
            {
                foreach (var n in names) if (Bones.TryGetValue(n, out var b)) return b;
                return null;
            }
            public Vector3 Local(Vector3 world) => Root.InverseTransformPoint(world);
            public Vector3 World(Vector3 local) => Root.TransformPoint(local);
        }

        internal static Body Measure(Transform root, SkinnedMeshRenderer skin)
        {
            var b = new Body { Root = root, Skin = skin };
            foreach (var t in skin.bones) if (t != null && !b.Bones.ContainsKey(t.name)) b.Bones[t.name] = t;
            var baked = new Mesh();
            skin.BakeMesh(baked, false);   // unscaled: the bones already carry the body's scale
            var m = Matrix4x4.TRS(skin.transform.position, skin.transform.rotation, Vector3.one);
            b.Points = baked.vertices.Select(v => root.InverseTransformPoint(m.MultiplyPoint3x4(v))).ToArray();
            UnityEngine.Object.Destroy(baked);
            return b;
        }

        static Bounds Around(Body b, Vector3 centre, float radius, float below, float above)
        {
            Bounds? r = null;
            foreach (var p in b.Points)
            {
                if (p.y < centre.y - below || p.y > centre.y + above) continue;
                if (new Vector2(p.x - centre.x, p.z - centre.z).magnitude > radius) continue;
                if (r == null) r = new Bounds(p, Vector3.zero); else { var x = r.Value; x.Encapsulate(p); r = x; }
            }
            return r ?? new Bounds(centre, Vector3.one * 0.1f);
        }

        /// <summary>The shape's own bounds after its turn.</summary>
        static Bounds Turned(Mesh m, Quaternion q)
        {
            var bb = m.bounds; Bounds? r = null;
            for (int i = 0; i < 8; i++)
            {
                var c = q * new Vector3(i % 2 == 0 ? bb.min.x : bb.max.x, (i / 2) % 2 == 0 ? bb.min.y : bb.max.y, i / 4 == 0 ? bb.min.z : bb.max.z);
                if (r == null) r = new Bounds(c, Vector3.zero); else { var x = r.Value; x.Encapsulate(c); r = x; }
            }
            return r.Value;
        }

        // ---------------- putting a piece on ----------------
        /// <summary>Puts the shape on the body; returns the objects made (one, or two for feet and hands).</summary>
        // ---------------- fits she set by hand (the fitting page, 2026-12-09) ----------------
        /// <summary>One placed part: the bone it rides on and where it sits in that bone's own frame.</summary>
        internal class Fit { public string Bone; public Vector3 P, S; public Quaternion R; }
        static Dictionary<string, List<Fit>> fits;

        /// <summary>Fits from Assets/Pieces/fits.txt, saved by the fitting page: one line per part,
        /// "id|bone|px py pz|rx ry rz rw|sx sy sz", numbers in the bone's frame. A shape without lines is placed automatically.</summary>
        internal static Dictionary<string, List<Fit>> Fits
        {
            get
            {
                if (fits != null) return fits;
                fits = new Dictionary<string, List<Fit>>();
                using (var st = Resource("fits.txt"))
                {
                    if (st == null) return fits;
                    var ci = System.Globalization.CultureInfo.InvariantCulture;
                    foreach (var raw in new StreamReader(st).ReadToEnd().Split('\n'))
                    {
                        var line = raw.Trim();
                        if (line.Length == 0 || line.StartsWith("#")) continue;
                        var f = line.Split('|');
                        if (f.Length < 5) { Plugin.Log.LogWarning("fits.txt: bad line " + line); continue; }
                        float[] N(string x) => x.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(v => float.Parse(v, ci)).ToArray();
                        var p = N(f[2]); var r = N(f[3]); var sc = N(f[4]);
                        if (!fits.TryGetValue(f[0], out var list)) fits[f[0]] = list = new List<Fit>();
                        list.Add(new Fit { Bone = f[1], P = new Vector3(p[0], p[1], p[2]), R = new Quaternion(r[0], r[1], r[2], r[3]), S = new Vector3(sc[0], sc[1], sc[2]) });
                    }
                }
                return fits;
            }
        }

        /// <param name="handFits">False: placed automatically from this body's own bones even if there's a hand fit
        /// (menu previews: their models stand in a resting pose, where the boots' hand fit sinks under the feet).</param>
        internal static List<GameObject> Put(Body b, Shape s, Material template, int layer, string tag, bool handFits = true)
        {
            var made = new List<GameObject>();
            var mesh = MeshOf(s.File);
            if (mesh == null) return made;
            var mat = MaterialOf(s, template);
            if (handFits && Fits.TryGetValue(tag, out var byHand) && byHand.Count > 0)
            {
                foreach (var f in byHand)
                {
                    var bone = b.Bone(f.Bone);
                    if (bone == null) { Plugin.Log.LogWarning($"no bone {f.Bone} on this body for {tag}"); continue; }
                    var go = new GameObject("CompanyArmor_" + tag); go.layer = layer;
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    go.AddComponent<MeshRenderer>().sharedMaterial = mat;
                    go.transform.SetParent(bone, false);
                    go.transform.localPosition = f.P; go.transform.localRotation = f.R; go.transform.localScale = f.S;
                    made.Add(go);
                }
                return made;
            }
            var turn = Quaternion.Euler(0f, s.Yaw, 0f);
            var own = Turned(mesh, turn);
            switch (s.Slot)
            {
                case Slot.Chest:
                case Slot.Harness:
                {
                    var chest = b.Bone("spine.003", "spine.002");
                    var neck = b.Bone("spine.004");
                    if (chest == null) { Plugin.Log.LogWarning("no chest bone on this body"); break; }
                    var c = b.Local(chest.position);
                    float neckY = neck != null ? b.Local(neck.position).y : c.y + 0.2f;
                    // sized by the shoulders: the gap between the two shoulder bones, times the shape's Size
                    var sl = b.Bone("arm.L_upper", "shoulder.L"); var sr = b.Bone("arm.R_upper", "shoulder.R");
                    float shoulders = sl != null && sr != null ? Mathf.Abs(b.Local(sl.position).x - b.Local(sr.position).x) : 0.4f;
                    float scale = shoulders * s.Size / Mathf.Max(0.01f, own.size.x);
                    // never longer than neck to waist (her note 2026-12-09: the vests were too long and way oversized)
                    var waist = b.Bone("spine");
                    float torsoLen = waist != null ? neckY - b.Local(waist.position).y : 0.45f;
                    scale = Mathf.Min(scale, torsoLen * s.Length / Mathf.Max(0.01f, own.size.y));
                    // top of the piece at the neck, centred on the chest bone
                    var at = new Vector3(c.x - own.center.x * scale, neckY - own.max.y * scale + 0.05f, c.z - own.center.z * scale);
                    Plugin.Log.LogInfo($"CA LOOK fit {tag}: shoulders {shoulders:0.000}, scale {scale:0.000}, size {own.size * scale}, at {at}");
                    // a flat piece (plates modelled thin) is stretched front to back so it clears the chest
                    float deep = own.size.z * scale, need = shoulders * 1.0f;
                    float stretch = deep < need ? need / Mathf.Max(0.01f, deep) : 1f;
                    at.z = c.z - own.center.z * scale * stretch;
                    var go = Make(b, chest, mesh, mat, turn, scale, at, false, layer, tag);
                    // and widened back to the shoulders when the waist cap made it narrow (her note: "too narrow now")
                    float wide = shoulders * s.Size / Mathf.Max(0.01f, own.size.x * scale);
                    Stretch(go, turn, Vector3.forward, stretch);
                    Stretch(go, turn, Vector3.right, wide);
                    made.Add(go);
                    break;
                }
                case Slot.Feet:
                    foreach (var side in new[] { "L", "R" })
                    {
                        var foot = b.Bone("foot." + side);
                        if (foot == null) { Plugin.Log.LogWarning("no foot." + side + " bone on this body"); continue; }
                        var f = b.Local(foot.position);
                        var toe = b.Bone("toe." + side); var heel = b.Bone("heel.02." + side);
                        var tp = toe != null ? b.Local(toe.position) : f + new Vector3(0, -0.08f, 0.15f);
                        var hp = heel != null ? b.Local(heel.position) : f + new Vector3(0, -0.08f, -0.05f);
                        float length = Mathf.Max(0.12f, Mathf.Abs(tp.z - hp.z) * 1.6f);
                        float scale = length * s.Size / Mathf.Max(0.01f, own.size.z);
                        float soleY = Mathf.Min(tp.y, hp.y) - 0.03f;
                        var at = new Vector3(f.x - own.center.x * scale, soleY - own.min.y * scale, (tp.z + hp.z) * 0.5f - own.center.z * scale);
                        Plugin.Log.LogInfo($"CA LOOK fit {tag}.{side}: foot {length:0.000}, scale {scale:0.000}, size {own.size * scale}");
                        made.Add(Make(b, foot, mesh, mat, turn, scale, at, side == "L", layer, tag));
                    }
                    break;
                case Slot.Hands:
                    foreach (var side in new[] { "L", "R" })
                    {
                        var hand = b.Bone("hand." + side);
                        if (hand == null) { Plugin.Log.LogWarning("no hand." + side + " bone on this body"); continue; }
                        // along the forearm, past the knuckles: the blades point where the hand points
                        var lower = hand.parent;
                        var dir = lower != null ? (hand.position - lower.position).normalized : -b.Root.up;
                        float scale = s.Size / Mathf.Max(0.01f, own.size.z);
                        var rot = Quaternion.LookRotation(dir, b.Root.forward) * turn;
                        var go = Make(b, hand, mesh, mat, Quaternion.identity, scale, b.Local(hand.position + dir * (s.Size * 0.35f)), side == "L", layer, tag);
                        go.transform.rotation = rot;
                        made.Add(go);
                    }
                    break;
            }
            return made;
        }

        /// <summary>Stretches a piece along one of the body's axes (given in the body's frame), in the mesh's own axes.</summary>
        static void Stretch(GameObject go, Quaternion turn, Vector3 bodyAxis, float by)
        {
            if (by <= 1.001f) return;
            var axis = Quaternion.Inverse(turn) * bodyAxis;
            var k = new Vector3(Mathf.Abs(axis.x), Mathf.Abs(axis.y), Mathf.Abs(axis.z));
            go.transform.localScale = Vector3.Scale(go.transform.localScale, Vector3.one + k * (by - 1f));
        }

        static GameObject Make(Body b, Transform bone, Mesh mesh, Material mat, Quaternion turn, float scale, Vector3 localAt, bool mirror, int layer, string tag)
        {
            var go = new GameObject("CompanyArmor_" + tag);
            go.layer = layer;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat;
            go.transform.position = b.World(mirror ? new Vector3(localAt.x, localAt.y, localAt.z) : localAt);
            go.transform.rotation = b.Root.rotation * turn;
            go.transform.localScale = new Vector3(mirror ? -scale : scale, scale, scale);
            go.transform.SetParent(bone, true);
            return go;
        }
    }
}
