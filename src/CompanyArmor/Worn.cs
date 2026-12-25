using System.Collections;
using System.Collections.Generic;
using System.Linq;
using GameNetcodeStuff;
using HarmonyLib;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace CompanyArmorMod
{
    /// <summary>What one player wears: an armor tier (0 = none) with its wear left, and the pieces.</summary>
    public class WornState
    {
        /// <summary>The armor's tier (0: none) and the damage it can still block.</summary>
        public int Tier, Wear;
        /// <summary>The pieces worn, as flags.</summary>
        public Piece Pieces;
        /// <summary>Nothing is worn.</summary>
        public bool Empty => Tier <= 0 && Pieces == Piece.None;
        /// <summary>A copy that can be changed without changing what the player wears.</summary>
        public WornState Copy() => new WornState { Tier = Tier, Wear = Wear, Pieces = Pieces };
    }

    /// <summary>Who wears what. The host keeps everyone's (by Steam id, or name on LAN), saves it with the game and decides
    /// every put-on; each player's own game knows its own and wears it down as hits land, telling the host.</summary>
    [HarmonyPatch]
    internal static class Worn
    {
        const string AskMsg = "CompanyArmor.Ask", PutOnMsg = "CompanyArmor.PutOn", StateMsg = "CompanyArmor.State",
            UpdateMsg = "CompanyArmor.Update", DiedMsg = "CompanyArmor.Died", ItemWearMsg = "CompanyArmor.ItemWear",
            FumbleMsg = "CompanyArmor.Fumble", RefuseMsg = "CompanyArmor.Refuse";
        const string SaveKey = "CompanyArmor.Worn";
        /// <summary>The Company's moon (71-Gordion) in the game's list of levels.</summary>
        const int CompanyLevelId = 3;
        /// <summary>A client waits this long after joining before asking the host what it wears, and waits this long
        /// for an armor item to appear before giving up on setting its wear.</summary>
        const float AskDelaySeconds = 2f, ItemWaitSeconds = 10f;

        /// <summary>The local player's.</summary>
        public static WornState Me = new WornState();
        /// <summary>The host's record of everyone's.</summary>
        static readonly Dictionary<string, WornState> saved = new Dictionary<string, WornState>();
        static bool asked;
        static float askAt;

        public static ArmorDef MyArmor => Me.Tier > 0 && Me.Wear > 0 ? Defs.TierOf(Me.Tier) : null;
        public static bool Has(Piece p) => Plugin.On && (Me.Pieces & p) != 0;
        static bool IsServer => NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer;

        static string KeyOf(PlayerControllerB p) => p == null ? null : p.playerSteamId != 0 ? p.playerSteamId.ToString() : p.playerUsername;
        static PlayerControllerB PlayerOf(ulong clientId) =>
            StartOfRound.Instance?.allPlayerScripts?.FirstOrDefault(p => p != null && p.actualClientId == clientId && (p.isPlayerControlled || p.isPlayerDead));
        static WornState Record(PlayerControllerB p)
        {
            var key = KeyOf(p);
            if (key == null) return new WornState();
            if (!saved.TryGetValue(key, out var s)) saved[key] = s = new WornState();
            return s;
        }

        // ---------------- hooking up ----------------
        /// <summary>StartOfRound.Start runs once the lobby's network is up: the host loads its record and the message handlers go on.</summary>
        [HarmonyPostfix, HarmonyPatch(typeof(StartOfRound), "Start")]
        static void Hook()
        {
            Me = new WornState(); asked = false; askAt = Time.time + AskDelaySeconds;
            var nm = NetworkManager.Singleton;
            var msg = nm?.CustomMessagingManager;
            if (msg == null) return;
            if (nm.IsServer)
            {
                Load();
                msg.RegisterNamedMessageHandler(AskMsg, (c, _) => SendStateTo(c, 0));
                msg.RegisterNamedMessageHandler(PutOnMsg, (c, r) => { r.ReadValueSafe(out ulong id); PutOn(c, id); });
                msg.RegisterNamedMessageHandler(UpdateMsg, (c, r) => { var s = ReadState(r); var p = PlayerOf(c); if (p != null) Set(Record(p), s); });
                msg.RegisterNamedMessageHandler(DiedMsg, (c, r) => { r.ReadValueSafe(out Vector3 at); var s = ReadState(r); Died(PlayerOf(c), at, s); });
                msg.RegisterNamedMessageHandler(FumbleMsg, (c, r) => { r.ReadValueSafe(out ulong id); RelayFumble(id); });
            }
            else
            {
                msg.RegisterNamedMessageHandler(StateMsg, (_, r) => { r.ReadValueSafe(out ulong used); var s = ReadState(r); GotState(s, used); });
                msg.RegisterNamedMessageHandler(ItemWearMsg, (_, r) =>
                {
                    r.ReadValueSafe(out int n);
                    for (int i = 0; i < n; i++) { r.ReadValueSafe(out ulong id); r.ReadValueSafe(out int wear); SetItemWear(id, wear); }
                });
                msg.RegisterNamedMessageHandler(FumbleMsg, (_, r) => { r.ReadValueSafe(out ulong id); Wards.PlayFumble(id); });
                msg.RegisterNamedMessageHandler(RefuseMsg, (_, r) => { r.ReadValueSafe(out string s); Hud.Tip(s); });
            }
        }

        /// <summary>Leaving the lobby: the handlers come off and the records are forgotten (the save file keeps them).</summary>
        [HarmonyPrefix, HarmonyPatch(typeof(StartOfRound), "OnDestroy")]
        static void Unhook()
        {
            var msg = NetworkManager.Singleton?.CustomMessagingManager;
            if (msg != null)
                foreach (var m in new[] { AskMsg, PutOnMsg, StateMsg, UpdateMsg, DiedMsg, ItemWearMsg, FumbleMsg, RefuseMsg })
                    msg.UnregisterNamedMessageHandler(m);
            saved.Clear(); Me = new WornState();
        }

        /// <summary>Every frame: a client asks the host what it wears once its player is in the game.</summary>
        public static void Tick()
        {
            var me = StartOfRound.Instance?.localPlayerController;
            if (asked || me == null || NetworkManager.Singleton == null || !NetworkManager.Singleton.IsConnectedClient || Time.time < askAt) return;
            asked = true;
            if (IsServer) { Me = Record(me); return; }
            using (var w = new FastBufferWriter(4, Allocator.Temp))
                NetworkManager.Singleton.CustomMessagingManager.SendNamedMessage(AskMsg, NetworkManager.ServerClientId, w);
        }

        // ---------------- messages ----------------
        static void WriteState(FastBufferWriter w, WornState s) { w.WriteValueSafe(s.Tier); w.WriteValueSafe(s.Wear); w.WriteValueSafe((int)s.Pieces); }
        static WornState ReadState(FastBufferReader r)
        {
            r.ReadValueSafe(out int t); r.ReadValueSafe(out int wear); r.ReadValueSafe(out int p);
            return new WornState { Tier = t, Wear = wear, Pieces = (Piece)p };
        }
        static void Set(WornState to, WornState from) { to.Tier = from.Tier; to.Wear = from.Wear; to.Pieces = from.Pieces; }

        /// <summary>Host: tells a player what they wear (and which item they just put on, to take out of their hands),
        /// and the wear of every armor item there is.</summary>
        static void SendStateTo(ulong client, ulong used)
        {
            var p = PlayerOf(client);
            if (p == null) { Plugin.Log.LogWarning($"No player for client {client} yet"); return; }
            var s = Record(p);
            if (client == NetworkManager.ServerClientId) { GotState(s, used); return; }
            var msg = NetworkManager.Singleton.CustomMessagingManager;
            using (var w = new FastBufferWriter(32, Allocator.Temp)) { w.WriteValueSafe(used); WriteState(w, s); msg.SendNamedMessage(StateMsg, client, w); }
            if (used == 0) SendItemWears(client, Object.FindObjectsOfType<ArmorItem>().Where(a => a.Wear >= 0).ToList());
        }

        static void GotState(WornState s, ulong used)
        {
            if (IsServer) Me = Record(StartOfRound.Instance.localPlayerController); else Set(Me, s);
            var me = StartOfRound.Instance?.localPlayerController;
            if (used != 0 && me != null && me.currentlyHeldObjectServer != null && me.currentlyHeldObjectServer.NetworkObjectId == used)
            {
                me.DespawnHeldObject();
                // the item's "Drop ... [G]" and "Put on [LMB]" tips would otherwise stay on screen with empty hands
                HUDManager.Instance?.ClearControlTips();
            }
            Plugin.Log.LogInfo($"Wearing: {Describe(Me)}");
        }

        public static string Describe(WornState s)
        {
            var parts = new List<string>();
            var a = Defs.TierOf(s.Tier);
            if (s.Tier > 0 && a != null) parts.Add($"{a.Name} ({s.Wear}/{a.MaxWear})");
            parts.AddRange(Defs.Pieces.Where(d => (s.Pieces & d.Piece) != 0).Select(d => d.Name));
            return parts.Count == 0 ? "nothing" : string.Join(", ", parts);
        }

        public static void SendItemWear(ArmorItem a) => SendItemWears(null, new List<ArmorItem> { a });

        static void SendItemWears(ulong? client, List<ArmorItem> items)
        {
            var msg = NetworkManager.Singleton?.CustomMessagingManager;
            if (msg == null || items.Count == 0) return;
            using (var w = new FastBufferWriter(8 + 12 * items.Count, Allocator.Temp))
            {
                w.WriteValueSafe(items.Count);
                foreach (var a in items) { w.WriteValueSafe(a.NetworkObjectId); w.WriteValueSafe(a.Wear); }
                if (client.HasValue) msg.SendNamedMessage(ItemWearMsg, client.Value, w);
                else msg.SendNamedMessageToAll(ItemWearMsg, w);
            }
        }

        static void SetItemWear(ulong id, int wear) => Ticker.Run(SetItemWearSoon(id, wear));

        static IEnumerator SetItemWearSoon(ulong id, int wear)
        {
            for (float until = Time.time + ItemWaitSeconds; Time.time < until;)
            {
                var sm = NetworkManager.Singleton?.SpawnManager;
                if (sm != null && sm.SpawnedObjects.TryGetValue(id, out var no) && no != null)
                {
                    var a = no.GetComponent<ArmorItem>();
                    if (a != null) a.Wear = wear;
                    yield break;
                }
                yield return null;
            }
        }

        // ---------------- putting on ----------------
        /// <summary>The local player used an armor item in their hands: ask the host (who decides, so two players can't
        /// both put on the same one).</summary>
        public static void RequestPutOn(ArmorItem a)
        {
            if (!Plugin.On) { Hud.Tip("Company Armor is turned off in the settings."); return; }
            if (IsServer) { PutOn(NetworkManager.ServerClientId, a.NetworkObjectId); return; }
            using (var w = new FastBufferWriter(8, Allocator.Temp))
            {
                w.WriteValueSafe(a.NetworkObjectId);
                NetworkManager.Singleton.CustomMessagingManager.SendNamedMessage(PutOnMsg, NetworkManager.ServerClientId, w);
            }
        }

        /// <summary>Host, when the ship lands at the Company: everyone's worn armor gets RepairAtCompanyPercent of its
        /// durability back (100 = good as new). Broken armor is gone, so there is nothing to repair.</summary>
        [HarmonyPostfix, HarmonyPatch(typeof(StartOfRound), "OnShipLandedMiscEvents")]
        static void RepairAtCompany()
        {
            try
            {
                var sor = StartOfRound.Instance;
                int pct = Plugin.RepairAtCompany.Value;
                if (!Plugin.On || !IsServer || pct <= 0 || sor == null || sor.currentLevel == null || sor.currentLevel.levelID != CompanyLevelId) return;
                foreach (var p in sor.allPlayerScripts)
                {
                    if (p == null || !p.isPlayerControlled) continue;
                    var s = Record(p);
                    var d = s.Tier > 0 && s.Wear > 0 ? Defs.TierOf(s.Tier) : null;
                    if (d == null || s.Wear >= d.MaxWear) continue;
                    int was = s.Wear;
                    s.Wear = Mathf.Min(d.MaxWear, s.Wear + Mathf.CeilToInt(d.MaxWear * pct / 100f));
                    Plugin.Log.LogInfo($"{p.playerUsername}'s {d.Name} repaired at the Company: {was} -> {s.Wear}/{d.MaxWear}");
                    SendStateTo(p.actualClientId, 0);
                    Refuse(p.actualClientId, $"The Company repaired your {d.Name} ({s.Wear}/{d.MaxWear}).");
                }
            }
            catch (System.Exception e) { Plugin.Log.LogError("Repair at the Company failed: " + e); }
        }

        /// <summary>Host: shows one player a tip (a refused put-on, or the Company's repair).</summary>
        static void Refuse(ulong client, string why)
        {
            if (client == NetworkManager.ServerClientId) { Hud.Tip(why); return; }
            using (var w = new FastBufferWriter(64 + 2 * why.Length, Allocator.Temp))
            {
                w.WriteValueSafe(why);
                NetworkManager.Singleton.CustomMessagingManager.SendNamedMessage(RefuseMsg, client, w);
            }
        }

        /// <summary>Host: a player puts on the armor item they hold. Armor they already wear comes off as an item at their
        /// feet, with its wear (DESIGN.md: one armor at a time). A piece they already wear is refused.</summary>
        static void PutOn(ulong client, ulong itemId)
        {
            var p = PlayerOf(client);
            var sm = NetworkManager.Singleton?.SpawnManager;
            if (p == null || sm == null || !sm.SpawnedObjects.TryGetValue(itemId, out var no) || no == null) return;
            var a = no.GetComponent<ArmorItem>();
            var d = a?.Def;
            if (d == null || a.playerHeldBy != p || p.isPlayerDead) return;
            var s = Record(p);
            if (!d.IsArmor && (s.Pieces & d.Piece) != 0) { Refuse(client, $"You already wear {d.Name}."); return; }
            if (d.IsArmor)
            {
                var old = Defs.TierOf(s.Tier);
                if (s.Tier > 0 && s.Wear > 0 && old != null) Items.Spawn(old, s.Wear, p.transform.position + p.transform.forward * 0.5f);
                s.Tier = d.Tier; s.Wear = a.WearLeft;
            }
            else s.Pieces |= d.Piece;
            Plugin.Log.LogInfo($"{p.playerUsername} put on {d.Name}; now wears {Describe(s)}");
            Api.RaisePutOn(p, d);
            SendStateTo(client, itemId);
        }

        // ---------------- wearing down, breaking, dying ----------------
        /// <summary>The local player's armor blocked some damage.</summary>
        public static void WearDown(int blocked)
        {
            if (Me.Tier <= 0 || blocked <= 0) return;
            var d = Defs.TierOf(Me.Tier);
            Me.Wear -= blocked;
            if (Me.Wear <= 0)
            {
                Me.Wear = 0; Me.Tier = 0;
                Hud.Broke(d);
                Api.RaiseBroken(StartOfRound.Instance.localPlayerController, d);
            }
            SendUpdate();
        }

        static void SendUpdate()
        {
            if (IsServer || NetworkManager.Singleton?.CustomMessagingManager == null) return; // the host's Me is its record
            using (var w = new FastBufferWriter(16, Allocator.Temp))
            {
                WriteState(w, Me);
                NetworkManager.Singleton.CustomMessagingManager.SendNamedMessage(UpdateMsg, NetworkManager.ServerClientId, w);
            }
        }

        static bool wasDead;
        /// <summary>KillPlayer can be called on someone already dead: remembered, so armor drops only on a real death.</summary>
        [HarmonyPrefix, HarmonyPatch(typeof(PlayerControllerB), nameof(PlayerControllerB.KillPlayer))]
        static void BeforeKill(PlayerControllerB __instance) { wasDead = __instance.isPlayerDead; }

        /// <summary>Dying drops what you wear by your body, with its wear, so the crew can carry it home.</summary>
        [HarmonyPostfix, HarmonyPatch(typeof(PlayerControllerB), nameof(PlayerControllerB.KillPlayer))]
        static void AfterKill(PlayerControllerB __instance)
        {
            if (wasDead || !__instance.isPlayerDead || __instance != StartOfRound.Instance?.localPlayerController || Me.Empty) return;
            var at = __instance.transform.position;
            var s = Me.Copy();
            if (IsServer) Died(__instance, at, s);
            else
            {
                using (var w = new FastBufferWriter(32, Allocator.Temp))
                {
                    w.WriteValueSafe(at); WriteState(w, s);
                    NetworkManager.Singleton.CustomMessagingManager.SendNamedMessage(DiedMsg, NetworkManager.ServerClientId, w);
                }
                Me = new WornState();
            }
        }

        static void Died(PlayerControllerB p, Vector3 at, WornState s)
        {
            if (p == null) return;
            var rec = Record(p);
            int n = 0;
            var armor = Defs.TierOf(s.Tier);
            if (armor != null && s.Wear > 0) { Items.Spawn(armor, s.Wear, at + Random.insideUnitSphere * 0.3f); n++; }
            foreach (var d in Defs.Pieces.Where(d => (s.Pieces & d.Piece) != 0)) { Items.Spawn(d, -1, at + Random.insideUnitSphere * 0.4f); n++; }
            rec.Tier = 0; rec.Wear = 0; rec.Pieces = Piece.None;
            Plugin.Log.LogInfo($"{p.playerUsername} died; {n} armor items dropped by the body");
        }

        // ---------------- the Forest Keeper fumble (Weighted boots) ----------------
        public static void SendFumble(ulong giantId)
        {
            if (IsServer) { RelayFumble(giantId); return; }
            using (var w = new FastBufferWriter(8, Allocator.Temp))
            {
                w.WriteValueSafe(giantId);
                NetworkManager.Singleton.CustomMessagingManager.SendNamedMessage(FumbleMsg, NetworkManager.ServerClientId, w);
            }
        }

        static void RelayFumble(ulong giantId)
        {
            Wards.PlayFumble(giantId);
            using (var w = new FastBufferWriter(8, Allocator.Temp))
            {
                w.WriteValueSafe(giantId);
                var others = NetworkManager.Singleton.ConnectedClientsIds.Where(c => c != NetworkManager.ServerClientId).ToList();
                if (others.Count > 0) NetworkManager.Singleton.CustomMessagingManager.SendNamedMessage(FumbleMsg, others, w);
            }
        }

        // ---------------- saving ----------------
        /// <summary>The host's record of what everyone wears goes into the save file whenever the game saves.</summary>
        [HarmonyPostfix, HarmonyPatch(typeof(GameNetworkManager), nameof(GameNetworkManager.SaveGameValues))]
        static void Save()
        {
            if (!IsServer) return;
            try
            {
                var file = GameNetworkManager.Instance.currentSaveFileName;
                var text = string.Join(";", saved.Where(kv => !kv.Value.Empty).Select(kv => $"{kv.Key.Replace(";", "").Replace("|", "")}|{kv.Value.Tier}|{kv.Value.Wear}|{(int)kv.Value.Pieces}"));
                ES3.Save(SaveKey, text, file);
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("Couldn't save what everyone wears: " + e.Message); }
        }

        static void Load()
        {
            saved.Clear();
            try
            {
                var file = GameNetworkManager.Instance.currentSaveFileName;
                if (!ES3.KeyExists(SaveKey, file)) return;
                foreach (var e in ES3.Load(SaveKey, file, "").Split(';'))
                {
                    var f = e.Split('|');
                    if (f.Length == 4 && int.TryParse(f[1], out int t) && int.TryParse(f[2], out int w) && int.TryParse(f[3], out int pc))
                        saved[f[0]] = new WornState { Tier = t, Wear = w, Pieces = (Piece)pc };
                }
                Plugin.Log.LogInfo($"Loaded what {saved.Count} players wear");
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("Couldn't load what everyone wears: " + e.Message); }
        }

        /// <summary>Fired: everything is lost, as with the ship's other things.</summary>
        [HarmonyPostfix, HarmonyPatch(typeof(GameNetworkManager), nameof(GameNetworkManager.ResetSavedGameValues))]
        static void Fired()
        {
            if (!IsServer) return;
            foreach (var s in saved.Values) { s.Tier = 0; s.Wear = 0; s.Pieces = Piece.None; }
            // Safe to ignore: the records above are already empty, and the next save writes them over the old ones.
            try { ES3.DeleteKey(SaveKey, GameNetworkManager.Instance.currentSaveFileName); } catch { }
            Plugin.Log.LogInfo("Fired: everyone's armor is gone");
        }

        /// <summary>ResetShip runs on every computer when the crew is fired.</summary>
        [HarmonyPostfix, HarmonyPatch(typeof(StartOfRound), nameof(StartOfRound.ResetShip))]
        static void ShipReset()
        {
            // clients: the host's record is cleared by Fired(); clear our own copy too
            if (!IsServer) Me = new WornState();
        }

        /// <summary>For the self-test and the API: what a player wears, as the host knows it (or the local player's own).</summary>
        public static WornState Of(PlayerControllerB p)
        {
            if (p == null) return new WornState();
            if (p == StartOfRound.Instance?.localPlayerController) return Me;
            return IsServer ? Record(p) : new WornState();
        }

#if DEBUG
        internal static void TestSet(WornState s) { Set(Me, s); SendUpdate(); }
#endif
    }
}
