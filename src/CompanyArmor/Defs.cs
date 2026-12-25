using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using UnityEngine;

namespace CompanyArmorMod
{
    /// <summary>A kind of armor or armor piece: an item, researched with Company R&amp;D and bought from CRD STORE.</summary>
    public class ArmorDef
    {
        /// <summary>Id (starts with "companyarmor."), the name players see, what it does in one line, the vanilla item
        /// whose model the carried item copies, and an unused spare.</summary>
        public string Id, Name, Effect, Look, Requires;
        /// <summary>The colour the carried item's model is tinted with.</summary>
        public Color Tint = Color.white;
        /// <summary>Company R&amp;D research: the scrap names and item tags that count towards this project.</summary>
        public string[] Items = new string[0], Tags = new string[0];
        /// <summary>Armor (0 = a piece): its place in the order, 1 is the weakest.</summary>
        public int Tier;
        /// <summary>A piece: which one (a single flag of <see cref="Piece"/>).</summary>
        public Piece Piece;
        /// <summary>How many levels it can be researched to with Company R&amp;D.</summary>
        public int MaxLevel = 1;
        internal ConfigEntry<int> Block, Durability, Price;
        internal ConfigEntry<bool> On;
        internal int DefaultBlock, DefaultDurability, DefaultPrice;
        /// <summary>The game item and its network prefab, once made (null before the game's network starts).</summary>
        public Item Item;
        /// <summary>See <see cref="Item"/>.</summary>
        public GameObject Prefab;

        /// <summary>True for an armor tier, false for a piece.</summary>
        public bool IsArmor => Tier > 0;
        /// <summary>Share of each hit this armor blocks, 0..1.</summary>
        public float BlockShare => (Block?.Value ?? DefaultBlock) / 100f;
        /// <summary>Damage it blocks in all before it breaks (the Durability setting).</summary>
        public int MaxWear => Durability?.Value ?? DefaultDurability;
        /// <summary>Its price before any discount (the Price setting).</summary>
        public int BasePrice => Price?.Value ?? DefaultPrice;
        /// <summary>Its Enabled setting: off means not researched or sold.</summary>
        public bool Enabled => On == null || On.Value;
    }

    /// <summary>The special pieces, as flags: a player can wear any mix of them.</summary>
    [Flags]
    public enum Piece { None = 0, Harness = 1, Boots = 2, Gorget = 4, WebCutters = 8 }

    /// <summary>A ward against one monster's one-shot kill: a Company R&amp;D project with levels. Each level is one more try
    /// a day that monster kind needs before it can kill a player wearing armor (her Q58 answer, 2026-12-09).</summary>
    public class WardDef
    {
        /// <summary>Id (starts with "companyarmor.ward."), the monster's name as players know it, and what the ward does.</summary>
        public string Id, Monster, Effect;
        /// <summary>Company R&amp;D research: the scrap names and item tags that count towards this project.</summary>
        public string[] Items = new string[0], Tags = new string[0];
        /// <summary>The monster's class name in the game (the kill attempt is caught there).</summary>
        public string EnemyClass;
        internal ConfigEntry<bool> On;
        /// <summary>Its setting: off means not researched, and the monster kills as usual.</summary>
        public bool Enabled => On == null || On.Value;
    }

    /// <summary>The lists of armor tiers, pieces and wards, and look-ups into them.</summary>
    internal static class Defs
    {
        public const string Ns = "companyarmor.";

        /// <summary>Her tiers (Q44), ordered by me: her order, except Vibranium before Unobtanium ("unobtainium" is the thing
        /// you can't get, so it's the top). Numbers are mine, each a setting.</summary>
        public static readonly List<ArmorDef> Armor = new List<ArmorDef>
        {
            A(1, "leather", "Leather armor", new Color(0.55f, 0.36f, 0.2f), 20, 40, 60, new[] { "Whoopie cushion", "Rubber Ducky", "Toilet paper" }, new[] { "soft" }),
            A(2, "kevlar", "Kevlar vest", new Color(0.4f, 0.45f, 0.3f), 30, 70, 100, new[] { "Toilet paper", "Gift", "Plastic fish" }, new[] { "gun" }),
            A(3, "aluminum", "Aluminum plate", new Color(0.85f, 0.88f, 0.92f), 40, 100, 150, new[] { "Cookie pan", "Garbage lid", "Tea kettle" }, new string[0]),
            A(4, "steel", "Steel plate", new Color(0.6f, 0.62f, 0.66f), 50, 140, 220, new[] { "Metal sheet", "Stop sign", "Yield sign" }, new string[0]),
            A(5, "heavysteel", "Heavy steel plate", new Color(0.35f, 0.36f, 0.4f), 60, 180, 300, new[] { "Big bolt", "Large axle", "V-type engine" }, new[] { "engine" }),
            // Spartan armor sits below vibranium (her pick; Halo fan art, under Microsoft's Game Content Usage Rules)
            A(6, "spartan", "Spartan armor", new Color(0.45f, 0.5f, 0.4f), 65, 210, 350, new[] { "Toy robot", "Laser pointer", "Remote" }, new[] { "electronic" }),
            A(7, "vibranium", "Vibranium plate", new Color(0.55f, 0.45f, 0.95f), 70, 240, 400, new[] { "Gold bar", "Golden cup", "Ring" }, new[] { "precious" }),
            A(8, "unobtanium", "Unobtanium plate", new Color(0.3f, 1f, 0.85f), 80, 320, 520, new[] { "Apparatus", "Hive" }, new string[0]),
        };

        /// <summary>The special pieces (her Q44 addition and Q58 answer): each blocks one thing, worn alongside armor.</summary>
        public static readonly List<ArmorDef> Pieces = new List<ArmorDef>
        {
            P(Piece.Harness, "harness", "Bracing harness", "Steering wheel", new Color(1f, 0.6f, 0.2f), 120,
                "Stops knockback: Old Bird stomps, Sapsucker kicks, Feiopar pounces, mine blasts, the Kidnapper Fox's fling.",
                new[] { "Steering wheel", "Large axle", "Bell" }, new[] { "climbing" }, 1),
            P(Piece.Boots, "boots", "Weighted boots", "Big bolt", new Color(0.4f, 0.4f, 0.45f), 120,
                "Keeps you on the ground: Tulip Snakes can't fly you up and the Kidnapper Fox's tongue can't drag you. Each level makes a Forest Keeper fumble one more grab at you each day, a whole grab of his.",
                new[] { "Cash register", "Big bolt", "Foot" }, new string[0], 3),
            P(Piece.Gorget, "gorget", "Gorget", "Ring", new Color(0.8f, 0.75f, 0.6f), 100,
                "Guards your head: a Snare Flea can't latch on.",
                new[] { "Ribcage", "Bone", "Teeth" }, new string[0], 1),
            P(Piece.WebCutters, "webcutters", "Web cutters", "Kitchen knife", new Color(0.7f, 0.95f, 1f), 100,
                "Cuts through Bunker Spider webs as you walk into them: they don't slow you or hold you.",
                new[] { "Egg beater", "Brush", "Dust pan" }, new[] { "blade" }, 1),
        };

        /// <summary>Wards: one per monster that kills in one go (v81). The Forest Keeper is the Weighted boots' (her words).
        /// Scrap: the monster's own Company R&amp;D specimen or tissue sample where there is one, else scrap that suits it.</summary>
        public static readonly List<WardDef> Wards = new List<WardDef>
        {
            W("bracken", "Bracken", "FlowermanAI", new[] { "Bracken specimen", "Ribcage" }, new string[0]),
            W("masked", "Masked", "MaskedPlayerEnemy", new[] { "Comedy", "Tragedy" }, new string[0]),
            W("jester", "Jester", "JesterAI", new[] { "Jester specimen", "Clown horn" }, new[] { "music" }),
            W("dog", "Eyeless dog", "MouthDogAI", new[] { "Eyeless dog tissue sample", "Ear" }, new string[0]),
            W("oldbird", "Old Bird", "RadMechAI", new[] { "Old Bird tissue sample", "Control pad" }, new string[0]),
            W("worm", "Earth Leviathan", "SandWormAI", new[] { "Earth Leviathan tissue sample", "Bottles" }, new string[0]),
            W("nutcracker", "Nutcracker", "NutcrackerEnemyAI", new[] { "Toy robot", "Toy train" }, new string[0]),
            W("maneater", "Maneater", "CaveDwellerAI", new[] { "Egg", "Plastic cup" }, new string[0]),
            W("barber", "Barber", "ClaySurgeonAI", new[] { "Brush", "Perfume bottle" }, new string[0]),
            W("fox", "Kidnapper Fox", "BushWolfEnemy", new[] { "Tongue", "Hand" }, new string[0]),
            W("ghostgirl", "Ghost Girl", "DressGirlAI", new[] { "Painting", "Magic 7 ball" }, new string[0]),
        };

        static ArmorDef A(int tier, string id, string name, Color tint, int block, int wear, int price, string[] items, string[] tags) => new ArmorDef
        {
            Tier = tier,
            Id = Ns + id,
            Name = name,
            Look = "Metal sheet",
            Tint = tint,
            DefaultBlock = block,
            DefaultDurability = wear,
            DefaultPrice = price,
            Items = items,
            Tags = tags,
            Effect = $"Worn armor: blocks {block}% of every hit until it has blocked {wear} damage.",
        };

        static ArmorDef P(Piece piece, string id, string name, string look, Color tint, int price, string effect, string[] items, string[] tags, int maxLevel) => new ArmorDef
        {
            Piece = piece,
            Id = Ns + id,
            Name = name,
            Look = look,
            Tint = tint,
            DefaultPrice = price,
            Effect = effect,
            Items = items,
            Tags = tags,
            MaxLevel = maxLevel,
        };

        static WardDef W(string id, string monster, string cls, string[] items, string[] tags) => new WardDef
        {
            Id = Ns + "ward." + id,
            Monster = monster,
            EnemyClass = cls,
            Items = items,
            Tags = tags,
            Effect = $"While you wear armor: survive a {monster}'s kill once a day per level.",
        };

        public static IEnumerable<ArmorDef> All => Armor.Concat(Pieces);
        public static ArmorDef Get(string id) => All.FirstOrDefault(d => d.Id == id);
        public static ArmorDef TierOf(int tier) => Armor.FirstOrDefault(d => d.Tier == tier);
        public static ArmorDef PieceOf(Piece p) => Pieces.FirstOrDefault(d => d.Piece == p);
        public static WardDef WardFor(string enemyClass) => Wards.FirstOrDefault(w => w.EnemyClass == enemyClass);
    }
}
