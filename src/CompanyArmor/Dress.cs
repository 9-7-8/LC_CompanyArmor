using System.Collections.Generic;
using System.Linq;
using GameNetcodeStuff;
using HarmonyLib;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering;

namespace CompanyArmorMod
{
    /// <summary>Worn armor shown on every player's body (2026-12-09: the pieces she fitted in the armor fitter). The host
    /// tells everyone what each player wears (tier and pieces only, never the wear); every game then puts the pieces on
    /// the bodies it draws, on their bones, so they move with the animation. Your own body is only drawn as a shadow
    /// in first person, as the game does with the suit, so you never see your own armor from inside.</summary>
    [HarmonyPatch]
    internal static class Dress
    {
        const string LooksMsg = "CompanyArmor.Looks", LooksAskMsg = "CompanyArmor.LooksAsk";

        /// <summary>What each player wears, by player number (playerClientId): (armor tier, pieces).</summary>
        static readonly Dictionary<int, (int tier, Piece pieces)> looks = new Dictionary<int, (int, Piece)>();
        /// <summary>The pieces put on each player's body, and what they show.</summary>
        static readonly Dictionary<int, (string key, List<GameObject> parts, SkinnedMeshRenderer skin)> dressed = new Dictionary<int, (string, List<GameObject>, SkinnedMeshRenderer)>();
        static string lastSent;
        static float nextSend, nextDress;
        /// <summary>Seconds between the host's checks for a change to send, and between everyone's checks of the bodies.</summary>
        const float SendEverySeconds = 0.5f, DressEverySeconds = 0.25f;

        static bool IsServer => NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer;

        /// <summary>StartOfRound.Start runs once the lobby's network is up: the message handlers go on here.</summary>
        [HarmonyPostfix, HarmonyPatch(typeof(StartOfRound), "Start")]
        static void Hook()
        {
            looks.Clear(); lastSent = null; Undress();
            var nm = NetworkManager.Singleton;
            var msg = nm?.CustomMessagingManager;
            if (msg == null) return;
            if (nm.IsServer) msg.RegisterNamedMessageHandler(LooksAskMsg, (c, _) => Send(c));
            else
            {
                msg.RegisterNamedMessageHandler(LooksMsg, (_, r) => Read(r));
                using (var w = new FastBufferWriter(4, Allocator.Temp)) msg.SendNamedMessage(LooksAskMsg, NetworkManager.ServerClientId, w);
            }
        }

        /// <summary>Leaving the lobby: the handlers come off and every armor part made is destroyed.</summary>
        [HarmonyPrefix, HarmonyPatch(typeof(StartOfRound), "OnDestroy")]
        static void Unhook()
        {
            var msg = NetworkManager.Singleton?.CustomMessagingManager;
            if (msg != null) { msg.UnregisterNamedMessageHandler(LooksMsg); msg.UnregisterNamedMessageHandler(LooksAskMsg); }
            looks.Clear(); Undress();
        }

        static (int, Piece) Shown(WornState s) => (s.Tier > 0 && s.Wear > 0 ? s.Tier : 0, s.Pieces);

        // ---------------- the host tells everyone ----------------
        /// <summary>Host: everyone's looks from its records (its own player's is its Me).</summary>
        static List<(int id, int tier, Piece pieces)> Current()
        {
            var sor = StartOfRound.Instance;
            var list = new List<(int, int, Piece)>();
            if (sor?.allPlayerScripts == null) return list;
            foreach (var p in sor.allPlayerScripts)
            {
                if (p == null || !p.isPlayerControlled) continue;
                var (t, pc) = Shown(Worn.Of(p));
                if (t > 0 || pc != Piece.None) list.Add(((int)p.playerClientId, t, pc));
            }
            return list;
        }

        static void Write(FastBufferWriter w, List<(int id, int tier, Piece pieces)> list)
        {
            w.WriteValueSafe(list.Count);
            foreach (var (id, t, pc) in list) { w.WriteValueSafe(id); w.WriteValueSafe(t); w.WriteValueSafe((int)pc); }
        }

        static void Read(FastBufferReader r)
        {
            r.ReadValueSafe(out int n);
            looks.Clear();
            for (int i = 0; i < n; i++)
            {
                r.ReadValueSafe(out int id); r.ReadValueSafe(out int t); r.ReadValueSafe(out int pc);
                looks[id] = (t, (Piece)pc);
            }
        }

        /// <summary>Host: sends everyone's looks to one client (null: to every client).</summary>
        static void Send(ulong? client)
        {
            var nm = NetworkManager.Singleton;
            if (nm?.CustomMessagingManager == null) return;
            var list = Current();
            using (var w = new FastBufferWriter(8 + 12 * list.Count, Allocator.Temp))
            {
                Write(w, list);
                if (client.HasValue) { if (client.Value != NetworkManager.ServerClientId) nm.CustomMessagingManager.SendNamedMessage(LooksMsg, client.Value, w); }
                else
                {
                    var others = nm.ConnectedClientsIds.Where(c => c != NetworkManager.ServerClientId).ToList();
                    if (others.Count > 0) nm.CustomMessagingManager.SendNamedMessage(LooksMsg, others, w);
                }
            }
        }

        // ---------------- every game: dressing the bodies ----------------
        /// <summary>Every frame (from the Ticker): the host sends a change when there is one (checked twice a second);
        /// everyone re-dresses a body whose looks changed.</summary>
        public static void Tick()
        {
            var sor = StartOfRound.Instance;
            if (sor?.allPlayerScripts == null || NetworkManager.Singleton == null) return;
            if (IsServer && Time.time >= nextSend)
            {
                nextSend = Time.time + SendEverySeconds;
                var list = Current();
                looks.Clear();
                foreach (var (id, t, pc) in list) looks[id] = (t, pc);
                var sig = string.Join(";", list.Select(x => $"{x.id}|{x.tier}|{(int)x.pieces}")) + "#" + string.Join(",", NetworkManager.Singleton.ConnectedClientsIds);
                if (sig != lastSent) { lastSent = sig; Send(null); }
            }
            if (Time.time < nextDress) return;
            nextDress = Time.time + DressEverySeconds;
            var me = sor.localPlayerController;
            foreach (var p in sor.allPlayerScripts)
            {
                if (p == null) continue;
                int id = (int)p.playerClientId;
                (int tier, Piece pieces) want = (0, Piece.None);
                if (Plugin.On && Plugin.ShowOnPlayers.Value && p.isPlayerControlled && !p.isPlayerDead && p.thisPlayerModel != null)
                    want = p == me ? Shown(Worn.Me) : looks.TryGetValue(id, out var l) ? l : (0, Piece.None);
                var key = $"{want.tier}|{(int)want.pieces}";
                dressed.TryGetValue(id, out var had);
                bool gone = had.parts != null && had.parts.Any(g => g == null);
                if (had.key != key || had.skin != p.thisPlayerModel || gone) Put(p, id, want.tier, want.pieces, key);
                // first person: your own body is a shadow only (the game sets this on the suit), so the armor follows it
                if (dressed.TryGetValue(id, out var now) && now.parts != null && p.thisPlayerModel != null)
                    foreach (var g in now.parts)
                        if (g != null) { var r = g.GetComponent<MeshRenderer>(); if (r.shadowCastingMode != p.thisPlayerModel.shadowCastingMode) r.shadowCastingMode = p.thisPlayerModel.shadowCastingMode; }
            }
        }

        static void Put(PlayerControllerB p, int id, int tier, Piece pieces, string key)
        {
            if (dressed.TryGetValue(id, out var old) && old.parts != null) foreach (var g in old.parts) if (g != null) Object.Destroy(g);
            var parts = new List<GameObject>();
            var pending = new List<(string id, Renderer[] r)>();
            var skin = p.thisPlayerModel;
            if (skin != null && (tier > 0 || pieces != Piece.None))
            {
                var ids = new List<string>();
                var armor = Defs.TierOf(tier);
                if (tier > 0 && armor != null) ids.Add(armor.Id);
                ids.AddRange(Defs.Pieces.Where(d => (pieces & d.Piece) != 0).Select(d => d.Id));
                Look.Body body = null;
                foreach (var defId in ids)
                {
                    if (!Look.ByDef.TryGetValue(defId, out var shape)) continue; // the gorget has no model: it's worn under the helmet
                    if (body == null) body = Look.Measure(skin.transform.parent, skin);
                    var made = Look.Put(body, shape, skin.sharedMaterial, skin.gameObject.layer, defId);
                    parts.AddRange(made);
                    if (made.Count > 0) pending.Add((defId, made.Select(g => (Renderer)g.GetComponent<MeshRenderer>()).ToArray()));
                }
                // no colliders were made; the pieces must never be grabbed, scanned or shot at
                foreach (var g in parts) g.GetComponent<MeshRenderer>().shadowCastingMode = skin.shadowCastingMode;
            }
            dressed[id] = (key, parts, skin);
            foreach (var (defId, r) in pending) Api.RaiseDressed(p, defId, r);   // after the shadow mode is set: look mods may swap materials
        }

        static void Undress()
        {
            foreach (var d in dressed.Values) if (d.parts != null) foreach (var g in d.parts) if (g != null) Object.Destroy(g);
            dressed.Clear();
        }

        /// <summary>For the self-test: how many armor parts are on a player's body now.</summary>
        internal static int PartsOn(PlayerControllerB p) =>
            p != null && dressed.TryGetValue((int)p.playerClientId, out var d) && d.parts != null ? d.parts.Count(g => g != null) : 0;
        /// <summary>For the self-test: the looks the host sent for a player, as "tier|pieces".</summary>
        internal static string LooksOf(PlayerControllerB p) =>
            p != null && looks.TryGetValue((int)p.playerClientId, out var l) ? $"{l.tier}|{(int)l.pieces}" : "0|0";
    }
}
