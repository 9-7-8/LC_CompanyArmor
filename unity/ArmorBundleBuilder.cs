// Builds the Company Armor asset bundle "companyarmor": one prefab per worn piece, CompanyArmor_<Name>, each one mesh with
// one HDRP/Lit material and its baked texture (made by tools/make_pieces.sh). Copied into Company R&D's Unity project
// (Assets/CompanyArmor/Editor) by tools/build_bundle.sh, which runs it:
// Unity.exe -batchmode -projectPath <project> -executeMethod ArmorBundleBuilder.Build -quit -logFile <log>
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

public static class ArmorBundleBuilder
{
    const string Root = "Assets/CompanyArmor";
    const string Gen = Root + "/Generated";
    const string BundleName = "companyarmor";
    static readonly List<string> report = new List<string>();

    public static void Build()
    {
        try { BuildInner(); }
        catch (Exception e) { Debug.LogError("ARMOR BUNDLE FAILED: " + e); EditorApplication.Exit(1); }
    }

    static void BuildInner()
    {
        AssetDatabase.Refresh();
        Directory.CreateDirectory(Gen);
        var lit = Shader.Find("HDRP/Lit");
        if (lit == null) throw new Exception("HDRP/Lit shader not found");
        var piecesDir = Root + "/Pieces";
        foreach (var dir in Directory.GetDirectories(piecesDir))
        {
            var name = Path.GetFileName(dir);
            var fbx = $"{piecesDir}/{name}/{name}.fbx"; var png = $"{piecesDir}/{name}/{name}.png";
            if (!File.Exists(fbx) || !File.Exists(png)) { report.Add($"{name}: missing fbx or png"); continue; }
            var ti = (TextureImporter)AssetImporter.GetAtPath(png);
            ti.textureType = TextureImporterType.Default; ti.sRGBTexture = true; ti.maxTextureSize = 1024;
            ti.isReadable = true; // the mod recolours tiers from it (leather is the kevlar vest, browned)
            ti.textureCompression = TextureImporterCompression.Uncompressed; ti.SaveAndReimport();
            var mi = (ModelImporter)AssetImporter.GetAtPath(fbx);
            mi.materialImportMode = ModelImporterMaterialImportMode.None; mi.animationType = ModelImporterAnimationType.None;
            mi.isReadable = true; // the mod measures it to fit it to the body
            mi.SaveAndReimport();
            var m = new Material(lit) { name = "Armor_" + name };
            m.SetTexture("_BaseColorMap", AssetDatabase.LoadAssetAtPath<Texture2D>(png));
            m.SetFloat("_Metallic", 0.25f); m.SetFloat("_Smoothness", 0.45f);
            try { UnityEditor.Rendering.HighDefinition.HDShaderUtils.ResetMaterialKeywords(m); } catch { }
            AssetDatabase.CreateAsset(m, $"{Gen}/Armor_{name}.mat");
            var root = new GameObject("CompanyArmor_" + name);
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(fbx));
            inst.transform.SetParent(root.transform, false);
            foreach (var r in inst.GetComponentsInChildren<Renderer>()) r.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>($"{Gen}/Armor_{name}.mat");
            PrefabUtility.SaveAsPrefabAsset(root, $"{Gen}/CompanyArmor_{name}.prefab");
            UnityEngine.Object.DestroyImmediate(root);
            report.Add($"{name}: ok");
        }
        foreach (var p in AssetDatabase.FindAssets("", new[] { Gen }).Select(AssetDatabase.GUIDToAssetPath))
            AssetImporter.GetAtPath(p).SetAssetBundleNameAndVariant(BundleName, "");
        var outDir = "ArmorBuild";
        Directory.CreateDirectory(outDir);
        var build = new[] { new AssetBundleBuild { assetBundleName = BundleName, assetNames = AssetDatabase.GetAssetPathsFromAssetBundle(BundleName) } };
        var manifest = BuildPipeline.BuildAssetBundles(outDir, build, BuildAssetBundleOptions.ChunkBasedCompression, BuildTarget.StandaloneWindows64);
        if (manifest == null) throw new Exception("BuildAssetBundles returned null");
        report.Add("bundle assets: " + string.Join(", ", build[0].assetNames.Select(Path.GetFileName)));
        File.WriteAllLines(Path.Combine(outDir, "build-report.txt"), report);
        Debug.Log("ARMOR BUNDLE OK\n" + string.Join("\n", report));
    }
}
