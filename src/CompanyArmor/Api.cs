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
                Id = id, Name = name, Look = look ?? "Metal sheet", Tint = tint, Tier = Defs.Armor.Max(d => d.Tier) + 1,
                DefaultBlock = Mathf.Clamp(blockPercent, 1, 100), DefaultDurability = Mathf.Max(1, durability), DefaultPrice = Mathf.Max(0, price),
                Items = items ?? new string[0], Tags = tags ?? new string[0],
                Effect = $"Worn armor: blocks {blockPercent}% of every hit until it has blocked {durability} damage.",
            };
            if (!CompanyRnD.Api.AddItemGear(id, name, d2.Effect, d2.Tags, d2.Items, name, d2.DefaultPrice, top?.Id)) return false;
            Defs.Armor.Add(d2);
            Plugin.Log.LogInfo($"Another mod added an armor tier: {name} ({id})");
            return true;
        }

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
