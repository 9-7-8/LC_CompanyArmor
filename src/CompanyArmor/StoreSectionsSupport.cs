using System;
using System.Linq;
using System.Reflection;
using BepInEx.Bootstrap;
using HarmonyLib;

namespace CompanyArmorMod
{
    /// <summary>Store Sections (soft dependency, 0.2.0 or later; the owner, 2026-12-23: every mod that sells in the store gets a
    /// deliberate section). Without Company R&amp;D, the armor and pieces sold in the game's store go in Store Sections' ARMOR
    /// section, the same one (id, heading and place) Company R&amp;D gives them when it sells them, so the store looks the
    /// same either way; Web cutters go in TOOLS, as Company R&amp;D puts them. Our own COMPANY ARMOR heading is then left out
    /// (Store Sections draws the page). With Company R&amp;D, it sorts them (CRD STORE); without Store Sections nothing
    /// changes.</summary>
    internal static class StoreSectionsSupport
    {
        internal const string Guid = "nine78.storesections", Armor = "ARMOR", Tools = "TOOLS";

        /// <summary>Store Sections 0.2.0 or newer is installed and took our sections.</summary>
        internal static bool Active { get; private set; }

        internal static void Register()
        {
            if (CrdLink.Present || !Chainloader.PluginInfos.ContainsKey(Guid)) return;
            try
            {
                var api = AccessTools.TypeByName("StoreSectionsMod.Api");
                MethodInfo add = api == null ? null : AccessTools.Method(api, "AddSection", new[] { typeof(string), typeof(string), typeof(int) }),
                    set = api == null ? null : AccessTools.Method(api, "SetSection", new[] { typeof(string), typeof(string) });
                if (add == null || set == null) { Plugin.Log.LogInfo("Store Sections is older than 0.2.0: the armor keeps its own COMPANY ARMOR heading"); return; }
                add.Invoke(null, new object[] { Armor, Armor, 150 });   // just after the weapons, as Company R&D adds it
                foreach (var d in Defs.Armor.OrderBy(d => d.Tier).Concat(Defs.Pieces))
                    set.Invoke(null, new object[] { d.Name, d.Piece == Piece.WebCutters ? Tools : Armor });
                Active = true;
                Plugin.Log.LogInfo("Store Sections: the armor and pieces are in its ARMOR section (Web cutters in TOOLS)");
            }
            catch (Exception e) { Plugin.Log.LogWarning("Couldn't give the armor its Store Sections section: " + e.Message); }
        }
    }
}
