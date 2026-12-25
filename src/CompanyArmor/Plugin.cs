using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

#if DEBUG
// Armor Tailor's self-test (Debug builds only) puts armor on with Worn.TestSet
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("ArmorTailor")]
#endif

namespace CompanyArmorMod
{
    /// <summary>Company Armor: armor you wear, researched with Company R&amp;D and bought per player from CRD STORE, or without
    /// Company R&amp;D bought in the game's store (its own section). It blocks
    /// part of every hit until it wears out. Special pieces stop knockback, being lifted, head grabs and spider webs; wards
    /// make each one-shot kill take more tries.</summary>
    [BepInPlugin(Guid, Name, Version)]
    [BepInDependency("evaisa.lethallib")]
    [BepInDependency(CrdGuid, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(LethalConfigSupport.Guid, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(LobbyCompat.Guid, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(StoreSectionsSupport.Guid, BepInDependency.DependencyFlags.SoftDependency)]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "nine78.companyarmor", Name = "Company Armor", Version = "0.3.4";
        internal const string CrdGuid = "nine78.companyrnd";
        internal const string Description = "Armor you wear, researched with Company R&D or bought in the store: eight tiers from leather to unobtanium, pieces against knockback, lifting, head grabs and webs, and wards that slow every one-shot kill.";
        internal static ManualLogSource Log;
        internal static ConfigEntry<bool> Enabled, WardsNeedArmor, ShowHud, ShowOnPlayers, CompressLooks;
        internal static ConfigEntry<int> WardLevels, WardSeconds, BootsLevels, RepairAtCompany;

        internal static bool On => Enabled == null || Enabled.Value;

        void Awake()
        {
            Log = Logger;
            Enabled = Config.Bind("General", "Enabled", true,
                "Armor, pieces and wards. Off: they still exist as research and items (so saves and lobbies match), but do nothing.");
            ShowHud = Config.Bind("General", "ShowArmorOnHud", true,
                "Show what you wear, and how worn your armor is, under your health.");
            ShowOnPlayers = Config.Bind("General", "ShowArmorOnPlayers", true,
                "Draw the armor and pieces each player wears on their body. Off: nobody's armor is drawn on your screen (it still protects).");
            CompressLooks = Config.Bind("General", "CompressArmorTextures", false,
                "Keep each armor's picture compressed in graphics memory: about 0.35 MB a look instead of 1.4 MB. Colours can band slightly on smooth shading, " +
                "so it's off until you've compared the two. Only your own screen; read when a look is first drawn, so restart after changing it.");
            RepairAtCompany = Config.Bind("General", "RepairAtCompanyPercent", 100, new ConfigDescription(
                "When the ship lands at the Company, the armor each player wears gets this much of its durability back, in percent (100 = good as new). Broken armor is gone and isn't brought back. 0: no repairs. The host's setting counts.",
                new AcceptableValueRange<int>(0, 100)));
            WardsNeedArmor = Config.Bind("Wards", "WardsNeedArmor", true,
                "Wards only work for players wearing armor (any tier, not worn out). Off: they work for everyone.");
            WardLevels = Config.Bind("Wards", "WardLevels", 3, new ConfigDescription(
                "How many levels each ward can be researched to. Each level is one more failed kill a day for that kind of monster. The host's setting counts.",
                new AcceptableValueRange<int>(1, 5)));
            WardSeconds = Config.Bind("Wards", "SecondsSafeAfterWard", 4, new ConfigDescription(
                "After a ward stops a kill, that kind of monster can't kill you for this many seconds, so you can get away.",
                new AcceptableValueRange<int>(1, 15)));
            BootsLevels = Config.Bind("Pieces", "WeightedBootsLevels", 3, new ConfigDescription(
                "How many levels the Weighted boots can be researched to. Each level makes a Forest Keeper fumble one more grab at you each day (her Q58 answer). The host's setting counts.",
                new AcceptableValueRange<int>(1, 5)));

            foreach (var d in Defs.Armor)
            {
                string s = "Armor - " + d.Name;
                d.On = Config.Bind(s, "Enabled", true, $"{d.Name}: with Company R&D, researched after the tier before it, then sold in CRD STORE; without it, sold in the game's store from the start. Off: not researched or sold.");
                d.Block = Config.Bind(s, "BlockPercent", d.DefaultBlock, new ConfigDescription("How much of every hit it blocks, in percent.", new AcceptableValueRange<int>(1, 100)));
                d.Durability = Config.Bind(s, "Durability", d.DefaultDurability, new ConfigDescription("How much damage it blocks in all before it breaks.", new AcceptableValueRange<int>(1, 5000)));
                d.Price = Config.Bind(s, "Price", d.DefaultPrice, new ConfigDescription("What one costs, before any discount: in CRD STORE with Company R&D, in the game's store without it. Read at start.", new AcceptableValueRange<int>(0, 5000)));
                d.Effect = $"Worn armor: blocks {d.Block.Value}% of every hit until it has blocked {d.Durability.Value} damage.";
            }
            foreach (var d in Defs.Pieces)
            {
                string s = "Piece - " + d.Name;
                d.On = Config.Bind(s, "Enabled", true, d.Effect + " Off: not researched or sold.");
                d.Price = Config.Bind(s, "Price", d.DefaultPrice, new ConfigDescription("What one costs, before any discount: in CRD STORE with Company R&D, in the game's store without it. Read at start.", new AcceptableValueRange<int>(0, 5000)));
                if (d.Piece == Piece.Boots) d.MaxLevel = BootsLevels.Value;
            }
            foreach (var w in Defs.Wards)
                w.On = Config.Bind("Wards", "Ward" + w.Monster.Replace(" ", ""), true, $"The {w.Monster} ward. Off: not researched, and {w.Monster}s kill as usual.");

            LethalConfigSupport.TryRegister(Config, Description, Logger, "General/ShowArmorOnHud", "General/ShowArmorOnPlayers", "General/RepairAtCompanyPercent");
            LobbyCompat.TryRegister(Logger);
            CrdLink.Register();
            StoreSectionsSupport.Register();
            var harmony = new Harmony(Guid);
            harmony.PatchAll(typeof(Items));
            harmony.PatchAll(typeof(Worn));
            harmony.PatchAll(typeof(Protection));
            harmony.PatchAll(typeof(Dress));
            Wards.Patch(harmony);
            var go = new GameObject("CompanyArmor") { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(go);
            go.AddComponent<Ticker>();
#if DEBUG
            SelfTest.Start(go);
            Preview.Start(go);
#endif
            Log.LogInfo($"{Name} {Version} loaded: {Defs.Armor.Count(d => d.Enabled)} armor tiers, {Defs.Pieces.Count(d => d.Enabled)} pieces, {Defs.Wards.Count(w => w.Enabled)} wards{(On ? "" : "; it's turned off in the settings")}");
        }
    }

    /// <summary>Runs every frame: the HUD line, and a new day's ward counts.</summary>
    internal class Ticker : MonoBehaviour
    {
        static Ticker me;
        void Awake() { me = this; }
        /// <summary>Runs a coroutine on the mod's own object (lives for the whole game).</summary>
        public static void Run(System.Collections.IEnumerator c) { if (me != null) me.StartCoroutine(c); }

        void Update()
        {
            Wards.Tick();
            Hud.Tick();
            Dress.Tick();
        }
    }
}
