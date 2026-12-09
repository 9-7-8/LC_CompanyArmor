using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace CompanyArmorMod
{
    /// <summary>Debug builds only. With --armor-preview: the game's own plain player model (a copy of the local player's body as it stands on the ship, stripped as
    /// Suit Tailor's preview does) on a stage far below the map, wearing each tier and the pieces in turn, photographed from
    /// the front, the side and the back. One picture per look: BepInEx/armor-look-*.png. For her to approve each model.</summary>
    internal class Preview : MonoBehaviour
    {
        static readonly Vector3 Place = new Vector3(0f, -2400f, 0f);
        const int W = 420, H = 640;

        internal static void Start(GameObject host)
        {
            if (!System.Environment.GetCommandLineArgs().Contains("--armor-preview")) return;
            host.AddComponent<Preview>();
        }

        static void Fact(string s) => Plugin.Log.LogInfo("CA LOOK " + s);

        IEnumerator Start()
        {
            // the local player's own body, standing on the ship (the Masked prefab rests slumped): copied as it stands
            Transform src = null;
            for (float t = 0; t < 120f && src == null; t += 1f)
            {
                yield return new WaitForSeconds(1f);
                var me = GameNetworkManager.Instance?.localPlayerController;
                if (me != null && me.isPlayerControlled && me.thisPlayerModel != null && StartOfRound.Instance != null && StartOfRound.Instance.shipHasLanded)
                    src = me.thisPlayerModel.transform.parent;
            }
            if (src == null) { Fact("no player model found"); yield break; }
            yield return new WaitForSeconds(3f);

            var stage = new GameObject("CompanyArmorPreviewStage");
            stage.transform.position = Place;
            var copy = Instantiate(src.gameObject, stage.transform);
            copy.transform.localPosition = Vector3.zero; copy.transform.localRotation = Quaternion.identity; copy.transform.localScale = Vector3.one;
            foreach (var a in copy.GetComponentsInChildren<Animator>(true)) a.enabled = false;
            Strip(copy);
            yield return null; yield return null;
            var skin = copy.GetComponentsInChildren<SkinnedMeshRenderer>(true).OrderByDescending(r => r.sharedMesh != null ? r.sharedMesh.vertexCount : 0).First();
            var body = Look.Measure(copy.transform, skin);
            Fact("bones: " + string.Join(", ", body.Bones.Keys));
            var all = new Bounds(body.Points[0], Vector3.zero); foreach (var p in body.Points) all.Encapsulate(p);
            Fact($"body: {all.size.x:0.00} wide, {all.size.y:0.00} tall, {all.size.z:0.00} deep");
            var template = skin.sharedMaterial;
            bool inside = skin.bones.Length > 0 && skin.bones.All(x => x != null && x.IsChildOf(copy.transform));
            Fact($"skin {skin.name}: {skin.sharedMesh?.vertexCount} vertices, bones inside the copy {inside}, root bone {skin.rootBone?.name}, renderer bounds {skin.bounds.center} size {skin.bounds.size}, copy at {copy.transform.position}, layer {copy.layer}, renderers {copy.GetComponentsInChildren<Renderer>(true).Length}");
            Fact($"chest bone at {body.Bone("spine.003")?.position}, foot.L at {body.Bone("foot.L")?.position}");

            // camera and lights
            // framed on what's drawn (the renderer's bounds), not the measured points
            var drawn = skin.bounds;
            var mid = new Vector3(copy.transform.position.x, drawn.center.y, copy.transform.position.z);
            float tall = Mathf.Clamp(drawn.size.y, 1f, 3f);
            var camGo = new GameObject("Camera"); camGo.transform.SetParent(stage.transform, false);
            var cam = camGo.AddComponent<Camera>(); cam.fieldOfView = 26f; cam.nearClipPlane = 0.05f; cam.farClipPlane = 30f;
            var hd = camGo.AddComponent<HDAdditionalCameraData>();
            hd.clearColorMode = HDAdditionalCameraData.ClearColorMode.Color; hd.backgroundColorHDR = new Color(0.16f, 0.17f, 0.19f); hd.volumeLayerMask = 0;
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 1 };
            cam.targetTexture = rt;
            float dist = tall * 0.6f / Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            Light(stage.transform, mid + new Vector3(0.8f, 1.2f, 2.2f), mid, 2200f);
            Light(stage.transform, mid + new Vector3(-1.2f, 0.9f, -2.2f), mid, 1400f);
            Light(stage.transform, mid + new Vector3(-1.5f, 0.2f, 1.2f), mid, 900f);

            if (System.Environment.GetCommandLineArgs().Contains("--armor-fitdump")) { Dump(copy, body, template); yield return null; }

            var looks = new List<(string name, string[] ids)>();
            foreach (var d in Defs.Armor) looks.Add(($"{d.Tier}-{d.Id.Substring(Defs.Ns.Length)}", new[] { d.Id }));
            looks.Add(("9-harness", new[] { Defs.Ns + "harness" }));
            looks.Add(("10-boots", new[] { Defs.Ns + "boots" }));
            looks.Add(("11-webcutters", new[] { Defs.Ns + "webcutters" }));
            looks.Add(("12-kevlar-and-all-pieces", new[] { Defs.Ns + "harness", Defs.Ns + "kevlar", Defs.Ns + "boots", Defs.Ns + "webcutters" }));

            var sheet = new Texture2D(W * 3, H, TextureFormat.RGB24, false);
            foreach (var (name, ids) in looks)
            {
                var made = new List<GameObject>();
                foreach (var id in ids)
                    if (Look.ByDef.TryGetValue(id, out var s)) made.AddRange(Look.Put(body, s, template, copy.layer, id));
                int v = 0;
                foreach (var angle in new[] { 25f, 90f, 200f })
                {
                    var dir = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
                    camGo.transform.position = mid + dir * dist + Vector3.up * 0.15f;
                    camGo.transform.LookAt(mid);
                    yield return null; yield return new WaitForEndOfFrame();
                    cam.Render();
                    var prev = RenderTexture.active; RenderTexture.active = rt;
                    sheet.ReadPixels(new Rect(0, 0, W, H), W * v, 0); RenderTexture.active = prev;
                    v++;
                }
                sheet.Apply();
                var path = Path.Combine(Paths.BepInExRootPath, $"armor-look-{name}.png");
                File.WriteAllBytes(path, ImageConversion.EncodeToPNG(sheet));
                Fact($"picture {Path.GetFileName(path)}: {made.Count} parts");
                foreach (var g in made) Destroy(g);
                yield return null;
            }
            Fact("done");
        }

        /// <summary>Stands the body up in the pose it was modelled in (the Masked prefab rests in a slumped pose): animator
        /// off, each bone put back where the mesh's bind poses say.</summary>
        static void BindPose(GameObject copy, SkinnedMeshRenderer skin)
        {
            foreach (var a in copy.GetComponentsInChildren<Animator>(true)) a.enabled = false;
            var bp = skin.sharedMesh.bindposes; var bones = skin.bones;
            var r = skin.transform.localToWorldMatrix;
            // parents first, so a child's world pose isn't moved again by its parent afterwards
            var order = Enumerable.Range(0, bones.Length).Where(i => bones[i] != null && i < bp.Length)
                .OrderBy(i => { int d = 0; for (var t = bones[i]; t != null; t = t.parent) d++; return d; });
            foreach (var i in order)
            {
                var m = r * bp[i].inverse;
                bones[i].position = m.GetColumn(3);
                bones[i].rotation = Quaternion.LookRotation(m.GetColumn(2), m.GetColumn(1));
            }
        }

        // ---------------- the fitting page's data (--armor-fitdump) ----------------
        static readonly System.Globalization.CultureInfo Ci = System.Globalization.CultureInfo.InvariantCulture;
        static string V(Vector3 v) => string.Format(Ci, "[{0:0.#####},{1:0.#####},{2:0.#####}]", v.x, v.y, v.z);
        static string Q(Quaternion q) => string.Format(Ci, "[{0:0.#####},{1:0.#####},{2:0.#####},{3:0.#####}]", q.x, q.y, q.z, q.w);

        /// <summary>Writes BepInEx/armor-fit/: the standing body (each renderer baked into the body's frame, as piece-style
        /// .mesh files with its colour texture), every bone's place in the body's frame, and where each shape is put now.
        /// The fitting page loads these. Private: it's the game's own model, never published.</summary>
        static void Dump(GameObject copy, Look.Body body, Material template)
        {
            var dir = Path.Combine(Paths.BepInExRootPath, "armor-fit"); Directory.CreateDirectory(dir);
            var root = copy.transform; var inv = Quaternion.Inverse(root.rotation);
            var parts = new List<string>(); int n = 0;
            foreach (var r in copy.GetComponentsInChildren<Renderer>(true))
            {
                Mesh m; Matrix4x4 toWorld;
                if (r is SkinnedMeshRenderer sk) { if (sk.sharedMesh == null) continue; m = new Mesh(); sk.BakeMesh(m, false); toWorld = Matrix4x4.TRS(sk.transform.position, sk.transform.rotation, Vector3.one); }
                else { var mf = r.GetComponent<MeshFilter>(); if (mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) continue; m = mf.sharedMesh; toWorld = r.transform.localToWorldMatrix; }
                if (!r.enabled || !r.gameObject.activeInHierarchy || r.name.StartsWith("LOD2") || r.name.StartsWith("LOD3")) continue;
                if (r.name.StartsWith("LOD") && r.name != "LOD1" && copy.GetComponentsInChildren<Renderer>(true).Any(o => o.name == "LOD1")) continue;
                var name = $"body{n++}";
                var vs = m.vertices; var ns = m.normals; var uv = m.uv; var tris = m.triangles;
                using (var w = new BinaryWriter(File.Create(Path.Combine(dir, name + ".mesh"))))
                {
                    w.Write("CAM1".ToCharArray()); w.Write(vs.Length); w.Write(tris.Length / 3);
                    for (int i = 0; i < vs.Length; i++)
                    {
                        var p = root.InverseTransformPoint(toWorld.MultiplyPoint3x4(vs[i]));
                        var q = ns.Length == vs.Length ? root.InverseTransformDirection(toWorld.MultiplyVector(ns[i]).normalized) : Vector3.up;
                        var t = uv.Length == vs.Length ? uv[i] : Vector2.zero;
                        w.Write(p.x); w.Write(p.y); w.Write(p.z); w.Write(q.x); w.Write(q.y); w.Write(q.z); w.Write(t.x); w.Write(t.y);
                    }
                    foreach (var i in tris) w.Write(i);
                }
                var mat = r.sharedMaterial; Texture tex = null;
                if (mat != null) tex = mat.HasProperty("_BaseColorMap") ? mat.GetTexture("_BaseColorMap") : mat.mainTexture;
                bool hasTex = tex != null && SaveTexture(tex, Path.Combine(dir, name + ".png"));
                var col = mat != null && mat.HasProperty("_BaseColor") ? mat.GetColor("_BaseColor") : Color.white;
                parts.Add($"{{\"file\":\"{name}\",\"renderer\":\"{r.name}\",\"texture\":{(hasTex ? $"\"{name}.png\"" : "null")},\"color\":{V(new Vector3(col.r, col.g, col.b))}}}");
                Fact($"dump {name}: {r.name}, {vs.Length} vertices, texture {hasTex}");
            }
            var bones = body.Bones.Select(kv => $"\"{kv.Key}\":{{\"p\":{V(root.InverseTransformPoint(kv.Value.position))},\"r\":{Q(inv * kv.Value.rotation)},\"s\":{V(kv.Value.lossyScale)},\"parent\":\"{kv.Value.parent?.name}\"}}");
            // where each shape sits now (automatic fit, or her fits), in the body's frame
            var shapes = new List<string>();
            foreach (var kv in Look.ByDef)
            {
                var made = Look.Put(body, kv.Value, template, copy.layer, kv.Key);
                var items = made.Select(g => $"{{\"bone\":\"{g.transform.parent.name}\",\"p\":{V(root.InverseTransformPoint(g.transform.position))},\"r\":{Q(inv * g.transform.rotation)},\"s\":{V(g.transform.lossyScale)}}}");
                shapes.Add($"\"{kv.Key}\":{{\"file\":\"{kv.Value.File}\",\"slot\":\"{kv.Value.Slot}\",\"colour\":{(kv.Value.Colour.HasValue ? V(new Vector3(kv.Value.Colour.Value.r, kv.Value.Colour.Value.g, kv.Value.Colour.Value.b)) : "null")},\"parts\":[{string.Join(",", items)}]}}");
                foreach (var g in made) DestroyImmediate(g);
            }
            File.WriteAllText(Path.Combine(dir, "fitdata.json"), "{\n\"body\":[" + string.Join(",\n", parts) + "],\n\"bones\":{" + string.Join(",\n", bones) + "},\n\"shapes\":{" + string.Join(",\n", shapes) + "}\n}\n");
            Fact($"fit dump written: {parts.Count} body parts, {body.Bones.Count} bones, {shapes.Count} shapes");
        }

        static bool SaveTexture(Texture t, string path)
        {
            try
            {
                var rt = RenderTexture.GetTemporary(t.width, t.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                Graphics.Blit(t, rt);
                var prev = RenderTexture.active; RenderTexture.active = rt;
                var tex = new Texture2D(t.width, t.height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, t.width, t.height), 0, 0); tex.Apply();
                RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt);
                File.WriteAllBytes(path, ImageConversion.EncodeToPNG(tex)); Destroy(tex);
                return true;
            }
            catch (System.Exception e) { Fact("texture not saved: " + e.Message); return false; }
        }

        static void Light(Transform parent, Vector3 at, Vector3 lookAt, float lumen)
        {
            var go = new GameObject("Light"); go.transform.SetParent(parent, false);
            go.transform.position = at; go.transform.LookAt(lookAt);
            var hd = go.AddHDLight(HDLightTypeAndShape.Point);
            hd.SetIntensity(lumen, LightUnit.Lumen); hd.SetRange(10f);
        }

        /// <summary>Only the body stays (Suit Tailor's way): no mask, scripts, colliders, sounds or physics.</summary>
        static void Strip(GameObject copy)
        {
            foreach (var t in copy.GetComponentsInChildren<Transform>(true).ToList())
                if (t != null && t != copy.transform && t.name.ToLowerInvariant().Contains("mask")) DestroyImmediate(t.gameObject);
            foreach (var c in copy.GetComponentsInChildren<Component>(true).ToList())
            {
                if (c == null || c is Transform || c is Renderer || c is MeshFilter || c is Animator || c is LODGroup) continue;
                if (c is Joint || c is Rigidbody) continue;
                DestroyImmediate(c);
            }
            foreach (var j in copy.GetComponentsInChildren<Joint>(true)) DestroyImmediate(j);
            foreach (var r in copy.GetComponentsInChildren<Rigidbody>(true)) DestroyImmediate(r);
            var anim = copy.GetComponentInChildren<Animator>(true);
            if (anim != null) { anim.applyRootMotion = false; anim.cullingMode = AnimatorCullingMode.AlwaysAnimate; }
            foreach (var r in copy.GetComponentsInChildren<Renderer>(true)) { r.enabled = true; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; }
            copy.SetActive(true);
        }
    }
}
