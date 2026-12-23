using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using LethalLib.Modules;
using Unity.Netcode;
using UnityEngine;
using NetworkPrefabs = LethalLib.Modules.NetworkPrefabs;

namespace CompanyArmorMod
{
    /// <summary>A piece of armor lying around or carried: LMB puts it on. Its wear is kept when the game saves.</summary>
    public class ArmorItem : PhysicsProp
    {
        /// <summary>Which armor or piece (an <see cref="ArmorDef"/> id). Set on the prefab, copied to every copy.</summary>
        public string DefId;
        /// <summary>Damage it can still block; -1 = as new. Only the host's value counts.</summary>
        public int Wear = -1;

        public ArmorDef Def => Defs.Get(DefId);
        public int WearLeft => Wear < 0 ? (Def?.MaxWear ?? 0) : Wear;

        public override void ItemActivate(bool used, bool buttonDown = true)
        {
            base.ItemActivate(used, buttonDown);
            if (!buttonDown || playerHeldBy == null || !IsOwner) return;
            Worn.RequestPutOn(this);
        }

        public override void SetControlTipsForItem()
        {
            var tips = new List<string> { "Put on : [LMB]" };
            var d = Def;
            if (d != null && d.IsArmor) tips.Add($"Wear : {Mathf.CeilToInt(100f * WearLeft / Mathf.Max(1, d.MaxWear))}%");
            HUDManager.Instance?.ChangeControlTipMultiple(tips.ToArray(), true, itemProperties);
        }

        public override int GetItemDataToSave() => Wear;
        public override void LoadItemSaveData(int saveData) { Wear = saveData; }
    }

    /// <summary>Copies of a cloned prefab inherit its HideAndDontSave flags, and the game's FindObjectsOfType (saving the
    /// ship's items, among others) skips such objects. This clears them on every copy (as Company R&amp;D's Findable does).</summary>
    public class Findable : MonoBehaviour
    {
        void Awake() { gameObject.hideFlags = HideFlags.None; }
    }

    /// <summary>Makes the items: a copy of a vanilla item (its model, sounds and how it's held), tinted, with
    /// <see cref="ArmorItem"/> in place of its own behaviour. Made before the network starts, so every player's game knows them.</summary>
    [HarmonyPatch]
    internal static class Items
    {
        static bool made;

        [HarmonyPatch(typeof(GameNetworkManager), "Start")]
        [HarmonyPrefix]
        static void MakeItems()
        {
            if (made) return;
            var cfg = NetworkManager.Singleton?.NetworkConfig?.Prefabs;
            if (cfg == null) { Plugin.Log.LogWarning("The network's prefab list isn't ready; no armor items"); return; }
            var prefabs = (cfg.Prefabs ?? new List<NetworkPrefab>())
                .Concat((cfg.NetworkPrefabsLists ?? new List<NetworkPrefabsList>()).Where(l => l != null).SelectMany(l => l.PrefabList))
                .Select(p => p?.Prefab).Where(p => p != null).Distinct().ToList();
            made = true;
            foreach (var d in Defs.All) Make(d, prefabs);
        }

        static void Make(ArmorDef d, List<GameObject> prefabs)
        {
            var src = prefabs.FirstOrDefault(p => p.GetComponent<GrabbableObject>()?.itemProperties?.itemName == d.Look);
            if (src == null) { Plugin.Log.LogWarning($"{d.Name}: no vanilla '{d.Look}' to copy"); return; }
            var go = NetworkPrefabs.CloneNetworkPrefab(src, "CompanyArmor_" + d.Id.Replace(Defs.Ns, ""));
            var old = go.GetComponent<GrabbableObject>();
            var item = Object.Instantiate(old.itemProperties);
            item.name = "CompanyArmor_" + d.Id.Replace(Defs.Ns, "") + "Item";
            item.itemName = d.Name; item.spawnPrefab = go; item.isScrap = false; item.creditsWorth = 0;
            item.minValue = item.maxValue = 0;
            item.toolTips = new[] { "Put on : [LMB]" };
            item.saveItemVariable = true; item.canBeGrabbedBeforeGameStart = true;
            item.requiresBattery = false; item.twoHanded = false; item.twoHandedAnimation = false;
            item.itemSpawnsOnGround = true;

            // the copy's own behaviour goes; ArmorItem takes over everything the game set on it
            var neu = go.AddComponent<ArmorItem>();
            foreach (var f in AccessTools.GetDeclaredFields(typeof(GrabbableObject)).Where(f => !f.IsStatic && !f.IsLiteral && !f.IsInitOnly))
                f.SetValue(neu, f.GetValue(old));
            neu.itemProperties = item; neu.DefId = d.Id; neu.grabbable = true; neu.grabbableToEnemies = true;
            Object.DestroyImmediate(old, true);

            foreach (var sn in go.GetComponentsInChildren<ScanNodeProperties>(true))
            { sn.headerText = d.Name; sn.subText = d.IsArmor ? "Company armor" : "Armor piece"; sn.nodeType = 0; }
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                if (r is MeshRenderer || r is SkinnedMeshRenderer) r.sharedMaterials = r.sharedMaterials.Select(m => Tint(m, d.Tint)).ToArray();

            go.AddComponent<Findable>();
            if (!CrdLink.Present && d.Enabled) LethalLib.Modules.Items.RegisterShopItem(item, null, null, InfoNode(d), d.BasePrice);
            else LethalLib.Modules.Items.RegisterItem(item);
            d.Item = item; d.Prefab = go;
            Plugin.Log.LogInfo($"Made {d.Name} from the vanilla {d.Look}.");
        }

        // ---------------- without Company R&D: the game's store (5hy) ----------------
        // Her words (2026-12-09): "without it you can just buy the armor from the store (their own section, all available from
        // the beginning, scaled cost)". LethalLib sells them as the game's own items (buy, info, dropship, sales); the store page
        // moves their lines out of the items list into a section of their own, strongest armor last, then the pieces.

        static TerminalNode InfoNode(ArmorDef d)
        {
            var n = ScriptableObject.CreateInstance<TerminalNode>();
            n.name = "CompanyArmor_" + d.Id.Replace(Defs.Ns, "") + "Info";
            n.displayText = $"{d.Name.ToUpperInvariant()}\n\n{d.Effect}\n\n"
                + "Hold it and press [LMB] to put it on.\n\n";
            n.clearPreviousText = true; n.maxCharactersToType = 25;
            return n;
        }

        internal const string Heading = "COMPANY ARMOR:";

        /// <summary>The store page with our lines in a section of their own, right after the game's items.</summary>
        internal static string Section(string page)
        {
            if (CrdLink.Present || StoreSectionsSupport.Active || page == null) return page;   // 0.3.2: Store Sections' ARMOR section instead
            var mine = Defs.Armor.OrderBy(d => d.Tier).Concat(Defs.Pieces).Where(d => d.Enabled).Select(d => d.Name).ToList();
            var lines = page.Split('\n').ToList();
            var ours = new Dictionary<string, string>();
            int at = -1;
            for (int i = lines.Count - 1; i >= 0; i--)
            {
                var l = lines[i];
                var name = mine.FirstOrDefault(m => l.StartsWith("* " + m + "  //  Price: $"));
                if (name == null || ours.ContainsKey(name)) continue;
                ours[name] = l; lines.RemoveAt(i); at = i;
            }
            if (ours.Count == 0) return page;
            var add = new List<string> { "", Heading };
            add.AddRange(mine.Where(ours.ContainsKey).Select(m => ours[m]));
            lines.InsertRange(at, add);
            return string.Join("\n", lines);
        }

        [HarmonyPatch(typeof(Terminal), "TextPostProcess")]
        [HarmonyPostfix]
        static void StorePage(ref string __result)
        {
            try { __result = Section(__result); }
            catch (System.Exception e) { Plugin.Log.LogWarning("Couldn't give the armor its own section on the store page: " + e.Message); }
        }

        static readonly Dictionary<(Material, Color), Material> tinted = new Dictionary<(Material, Color), Material>();
        static Material Tint(Material src, Color tint)
        {
            if (src == null) return null;
            if (tinted.TryGetValue((src, tint), out var t)) return t;
            t = new Material(src) { name = src.name + "_armor" };
            if (t.HasProperty("_BaseColor")) t.SetColor("_BaseColor", src.GetColor("_BaseColor") * tint);
            if (t.HasProperty("_Color")) t.SetColor("_Color", src.GetColor("_Color") * tint);
            tinted[(src, tint)] = t;
            return t;
        }

        /// <summary>The host spawns a piece of armor (with its wear) at a spot, and tells everyone its wear.</summary>
        public static ArmorItem Spawn(ArmorDef d, int wear, Vector3 at)
        {
            if (d?.Prefab == null || RoundManager.Instance == null) return null;
            var sor = StartOfRound.Instance;
            bool inShip = sor != null && sor.shipBounds != null && sor.shipBounds.bounds.Contains(at);
            var parent = inShip ? sor.elevatorTransform : RoundManager.Instance.spawnedScrapContainer;
            var go = Object.Instantiate(d.Prefab, at + Vector3.up * 0.4f, Quaternion.identity, parent);
            var a = go.GetComponent<ArmorItem>();
            a.Wear = wear; a.fallTime = 0f;
            if (inShip) { a.isInShipRoom = true; a.isInElevator = true; }
            go.GetComponent<NetworkObject>().Spawn();
            Worn.SendItemWear(a);
            return a;
        }
    }
}
