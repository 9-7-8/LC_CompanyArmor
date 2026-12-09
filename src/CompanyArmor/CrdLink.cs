using System.Linq;
using Crd = CompanyRnD.Api;

namespace CompanyArmorMod
{
    /// <summary>The projects in Company R&amp;D (a hard dependency, her words: "a new mod that will require company R&amp;D").
    /// Armor tiers are researched in order; pieces and wards after the first tier.</summary>
    internal static class CrdLink
    {
        public static void Register()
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

        public static int Level(string id) => Crd.GetLevel(id);
        public static bool Researched(string id) => Crd.IsResearched(id);
    }
}
