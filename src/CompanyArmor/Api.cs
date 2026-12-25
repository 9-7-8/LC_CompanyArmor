using System;
using System.Linq;
using GameNetcodeStuff;
using UnityEngine;

namespace CompanyArmorMod
{
    /// <summary>For other mods (her standard, 2026-12-08: new content mods ship a public API). Best effort: documented, may
    /// change before 1.0. Read what players wear, hear when armor is put on, blocks, breaks or a ward holds, and add your
    /// own armor tier from your plugin's Awake (with Company Armor as a dependency, so it has loaded first).</summary>
    public static class Api
    {
        /// <summary>A player put on armor or a piece (on the host).</summary>
        public static event Action<PlayerControllerB, ArmorDef> PutOn;
        /// <summary>A player's armor blocked part of a hit (on that player's computer): armor, damage before, damage blocked.</summary>
        public static event Action<PlayerControllerB, ArmorDef, int, int> Blocked;
        /// <summary>A player's armor wore out (on that player's computer).</summary>
        public static event Action<PlayerControllerB, ArmorDef> Broken;
        /// <summary>A piece stopped something (on that player's computer): the piece, and what it stopped ("Snare Flea").</summary>
        public static event Action<PlayerControllerB, Piece, string> Stopped;
        /// <summary>A ward stopped a kill (on that player's computer): the ward, and how many more it stops today.</summary>
        public static event Action<PlayerControllerB, WardDef, int> WardHeld;

        /// <summary>Every armor tier, weakest first.</summary>
        public static ArmorDef[] Tiers => Defs.Armor.OrderBy(d => d.Tier).ToArray();
        /// <summary>Every piece.</summary>
        public static ArmorDef[] Pieces => Defs.Pieces.ToArray();
        /// <summary>Every ward.</summary>
        public static WardDef[] Wards => Defs.Wards.ToArray();

        /// <summary>What a player wears. Exact for the local player; for others only on the host (elsewhere: nothing).</summary>
        public static WornState GetWorn(PlayerControllerB player) => Worn.Of(player).Copy();

        /// <summary>Share of each hit the local player's armor blocks now (0 if none or worn out).</summary>
        public static float LocalBlockShare => Worn.MyArmor?.BlockShare ?? 0f;

        /// <summary>Adds an armor tier above the others, researched after the strongest one. Call it from your plugin's
        /// Awake, before the game's network starts. "look" is the vanilla item whose model it copies. False if the id is
        /// taken or it's too late.</summary>
        public static bool AddTier(string id, string name, string look, Color tint, int blockPercent, int durability, int price, string[] items, string[] tags)
        {
            if (string.IsNullOrEmpty(id) || Defs.Get(id) != null || GameNetworkManager.Instance != null) return false;
            var top = Defs.Armor.Where(d => d.Enabled).OrderByDescending(d => d.Tier).FirstOrDefault();
            var d2 = new ArmorDef
            {
                Id = id,
                Name = name,
                Look = look ?? "Metal sheet",
                Tint = tint,
                Tier = Defs.Armor.Max(d => d.Tier) + 1,
                DefaultBlock = Mathf.Clamp(blockPercent, 1, 100),
                DefaultDurability = Mathf.Max(1, durability),
                DefaultPrice = Mathf.Max(0, price),
                Items = items ?? new string[0],
                Tags = tags ?? new string[0],
                Effect = $"Worn armor: blocks {blockPercent}% of every hit until it has blocked {durability} damage.",
            };
            if (!CrdLink.AddTier(d2, top?.Id)) return false;
            Defs.Armor.Add(d2);
            Plugin.Log.LogInfo($"Another mod added an armor tier: {name} ({id})");
            return true;
        }

        // ---------------- looks (0.3.0, for Armor Tailor and other look mods) ----------------
        /// <summary>A player's body was dressed with one armor or piece (on every computer, each time the parts are made):
        /// the player, the armor's id, and the renderers drawing it. Swap their materials to recolour it; Company Armor
        /// doesn't touch a part's material again until it makes the part anew.</summary>
        public static event Action<PlayerControllerB, string, Renderer[]> Dressed;

        /// <summary>Ids of the armor and pieces that are drawn on a body (have a model), weakest armor first.</summary>
        public static string[] LookIds => Defs.All.Where(d => Look.ByDef.ContainsKey(d.Id)).Select(d => d.Id).ToArray();

        /// <summary>The name players see for an armor or piece (null if there's none with that id).</summary>
        public static string NameOf(string id) => Defs.Get(id)?.Name;

        /// <summary>The mesh an armor or piece is drawn with (null: no model). Shared: don't change it.</summary>
        public static Mesh LookMesh(string id) => Look.ByDef.TryGetValue(id ?? "", out var s) ? Look.MeshOf(s.File) : null;

        /// <summary>The material an armor or piece is drawn with. Shared: copy it before changing it. Since 0.3.3 its
        /// texture is no longer readable (that kept a second copy of every look in memory): read the picture with
        /// <see cref="LookPixels"/> instead.</summary>
        public static Material LookMaterial(string id, Material template = null) =>
            Look.ByDef.TryGetValue(id ?? "", out var s) ? Look.MaterialOf(s, template) : null;

        /// <summary>The picture an armor or piece is drawn with: its pixels as the texture stores them (bottom row first)
        /// and its size. Null if the id has no model. It's decoded anew on every call (a few milliseconds, about 1 MB),
        /// so keep the result rather than asking again. Main thread only. Since 0.3.3.</summary>
        public static Color32[] LookPixels(string id, out int width, out int height)
        {
            width = height = 0;
            return Look.ByDef.TryGetValue(id ?? "", out var s) ? Look.PixelsOf(s, out width, out height) : null;
        }

        /// <summary>Puts one armor or piece on any body that uses the player model (a menu preview, for example), the way
        /// it's worn. "skin" is the body's SkinnedMeshRenderer; the parts take its layer. Returns the objects made (destroy
        /// them to take it off); none if the id has no model or the body isn't the player model.</summary>
        public static GameObject[] DressModel(SkinnedMeshRenderer skin, string id)
        {
            if (skin == null || !Look.ByDef.TryGetValue(id ?? "", out var shape)) return new GameObject[0];
            var body = Look.Measure(skin.transform.parent, skin);
            // feet are placed from the preview body's own toes and heels: menu models stand in a resting pose
            return Look.Put(body, shape, skin.sharedMaterial, skin.gameObject.layer, id, handFits: shape.Slot != Look.Slot.Feet).ToArray();
        }

        internal static void RaiseDressed(PlayerControllerB p, string id, Renderer[] r) => Safe(() => Dressed?.Invoke(p, id, r));
        internal static void RaisePutOn(PlayerControllerB p, ArmorDef d) => Safe(() => PutOn?.Invoke(p, d));
        internal static void RaiseBlocked(PlayerControllerB p, ArmorDef d, int was, int blocked) => Safe(() => Blocked?.Invoke(p, d, was, blocked));
        internal static void RaiseBroken(PlayerControllerB p, ArmorDef d) => Safe(() => Broken?.Invoke(p, d));
        internal static void RaiseStopped(PlayerControllerB p, Piece piece, string what) => Safe(() => Stopped?.Invoke(p, piece, what));
        internal static void RaiseWard(PlayerControllerB p, WardDef w, int left) => Safe(() => WardHeld?.Invoke(p, w, left));

        static void Safe(Action a)
        {
            try { a(); }
            catch (Exception e) { Plugin.Log.LogWarning("Another mod's Company Armor event handler failed: " + e.Message); }
        }
    }
}
