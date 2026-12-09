using System.Linq;
using System.Runtime.CompilerServices;
using BepInEx.Bootstrap;
using Crd = CompanyRnD.Api;

namespace CompanyArmorMod
{
    /// <summary>The projects in Company R&amp;D, a soft dependency since 0.2.0 (her words 2026-12-09: "change it so crd is a soft
    /// dependency, and without it you can just buy the armor from the store"). Armor tiers are researched in order; pieces and
    /// wards after the first tier. Only the NoInlining methods here touch Company R&amp;D's types, and only when it's installed.</summary>
    internal static class CrdLink
    {
        /// <summary>Is Company R&amp;D 0.13.0 or newer installed (its Api.AddLevels and GetLevel)? Decided once, at start.</summary>
        public static readonly bool Present = Chainloader.PluginInfos.TryGetValue(Plugin.CrdGuid, out var info)
            && info.Metadata.Version >= new System.Version(0, 13, 0);
        static bool TooOld => !Present && Chainloader.PluginInfos.ContainsKey(Plugin.CrdGuid);

        public static void Register()
        {
            if (!Present)
            {
                // her rule (2026-12-08): Company R&D options act like vanilla without it, with ONE warning in the log
                Plugin.Log.LogWarning((TooOld ? "Company R&D is older than 0.13.0, so it's left out" : "Company R&D isn't installed") + ": armor and pieces are sold in the game's store from the start, and the wards (Company R&D research) do nothing.");
                return;
            }
            RegisterProjects();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static void RegisterProjects()
        {
            string prev = null, first = null;
            foreach (var d in Defs.Armor.Where(d => d.Enabled).OrderBy(d => d.Tier))
            {
                if (!Crd.AddItemGear(d.Id, d.Name, d.Effect, d.Tags, d.Items, d.Name, d.BasePrice, prev))
                    Plugin.Log.LogWarning($"Company R&D refused the project {d.Name}");
                prev = d.Id; first = first ?? d.Id;
            }
            foreach (var d in Defs.Pieces.Where(d => d.Enabled))
            {
                bool ok = d.MaxLevel > 1
                    ? Crd.AddItemGear(d.Id, d.Name, d.Effect, d.Tags, d.Items, d.Name, d.BasePrice, first, d.MaxLevel)
                    : Crd.AddItemGear(d.Id, d.Name, d.Effect, d.Tags, d.Items, d.Name, d.BasePrice, first);
                if (!ok) Plugin.Log.LogWarning($"Company R&D refused the project {d.Name}");
            }
            foreach (var w in Defs.Wards.Where(w => w.Enabled))
                if (!Crd.AddLevels(w.Id, w.Monster + " ward", w.Effect, w.Tags, w.Items, Plugin.WardLevels.Value, first))
                    Plugin.Log.LogWarning($"Company R&D refused the project {w.Monster} ward");
        }

        /// <summary>A research level. Without Company R&amp;D: wards 0 (they're research only); a piece bought from the store
        /// counts as level 1 (the Weighted boots then make a Forest Keeper fumble once a day).</summary>
        public static int Level(string id) => Present ? CrdLevel(id) : Defs.Get(id) != null ? 1 : 0;

        [MethodImpl(MethodImplOptions.NoInlining)]
        static int CrdLevel(string id) => Crd.GetLevel(id);

        /// <summary>Api.AddTier's project, researched after <paramref name="after"/>. True without Company R&amp;D (nothing to add).</summary>
        public static bool AddTier(ArmorDef d, string after) => !Present || CrdAddTier(d, after);

        [MethodImpl(MethodImplOptions.NoInlining)]
        static bool CrdAddTier(ArmorDef d, string after) => Crd.AddItemGear(d.Id, d.Name, d.Effect, d.Tags, d.Items, d.Name, d.DefaultPrice, after);
    }
}
