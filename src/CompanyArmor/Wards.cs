using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using GameNetcodeStuff;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;

namespace CompanyArmorMod
{
    /// <summary>Wards (her Q58 answer: "upgrades that slow down each of the one shot kills") and the Weighted boots' Forest
    /// Keeper fumble ("Each tier makes him require one additional full animation cycle to attempt to pick you up").
    ///
    /// Every one-shot kill in v81 starts on the victim's own computer, when the monster touches them
    /// (OnCollideWithPlayer). There, a ward refuses the attempt before anything starts: the monster's request to the host
    /// (most monsters) or the kill itself (Kidnapper Fox, Barber, Ghost Girl, Earth Leviathan, which kill on the spot).
    /// Each researched level refuses one attempt a day per kind of monster; after each, that kind can't kill you for a few
    /// seconds (a setting), so you can get away. Flags the monster set on this computer for the attempt are put back.</summary>
    internal static class Wards
    {
        static PlayerControllerB Local => StartOfRound.Instance?.localPlayerController;

        /// <summary>The kill-attempt requests, by monster class: they ask the host to start the kill animation.</summary>
        static readonly Dictionary<string, string> attemptRpc = new Dictionary<string, string>
        {
            ["FlowermanAI"] = "KillPlayerAnimationServerRpc",
            ["MaskedPlayerEnemy"] = "KillPlayerAnimationServerRpc",
            ["CaveDwellerAI"] = "KillPlayerAnimationServerRpc",
            ["JesterAI"] = "KillPlayerServerRpc",
            ["MouthDogAI"] = "KillPlayerServerRpc",
            ["NutcrackerEnemyAI"] = "LegKickPlayerServerRpc",
            ["RadMechAI"] = "GrabPlayerServerRpc",
        };
        /// <summary>Monsters that kill on the spot, then tell everyone (these messages are held back too when a ward held).</summary>
        static readonly Dictionary<string, string> afterKillRpc = new Dictionary<string, string>
        {
            ["BushWolfEnemy"] = "DoKillPlayerAnimationServerRpc",
            ["ClaySurgeonAI"] = "KillPlayerServerRpc",
            ["DressGirlAI"] = null,
            ["SandWormAI"] = null,
        };
        /// <summary>Flags a monster sets on this computer when it starts a kill; put back when the ward refused it.</summary>
        static readonly string[] localFlags = { "startingKillAnimationLocalClient", "inKillAnimation" };

        static readonly Dictionary<Type, List<FieldInfo>> flagFields = new Dictionary<Type, List<FieldInfo>>();
        /// <summary>The flags this kind of monster has (looked up once, quietly: most have only one of them, or none).</summary>
        static List<FieldInfo> FlagsOf(Type t)
        {
            if (flagFields.TryGetValue(t, out var l)) return l;
            l = new List<FieldInfo>();
            foreach (var name in localFlags)
                for (var x = t; x != null && x != typeof(object); x = x.BaseType)
                {
                    var fi = x.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                    if (fi != null) { if (fi.FieldType == typeof(bool)) l.Add(fi); break; }
                }
            return flagFields[t] = l;
        }

        /// <summary>One touch by a warded monster, from the start of its touch code to the end: what it was like before,
        /// and whether a ward refused the kill on the way.</summary>
        class Touch { public EnemyAI Enemy; public WardDef Ward; public bool Blocked; public Dictionary<string, bool> Flags = new Dictionary<string, bool>(); public EnemyAI HeldBy; }
        static Touch touch;

        /// <summary>Kills refused today, by ward id.</summary>
        static readonly Dictionary<string, int> used = new Dictionary<string, int>();
        /// <summary>When each ward's safe seconds end, by ward id.</summary>
        static readonly Dictionary<string, float> safeUntil = new Dictionary<string, float>();
        /// <summary>Grabs fumbled today, by Forest Keeper (network object id).</summary>
        static readonly Dictionary<ulong, int> fumbles = new Dictionary<ulong, int>();
        static bool landed;

        /// <summary>Times of the game's EatPlayerAnimation: how long the Forest Keeper is locked at the start of his grab,
        /// and how long the rest of it takes.</summary>
        const float GrabLockSeconds = 0.2f, GrabRestSeconds = 4.4f;

        /// <summary>The game marks a server RPC that is being carried out (not sent) in this field of the monster.</summary>
        static readonly FieldInfo rpcStage = AccessTools.Field(typeof(NetworkBehaviour), "__rpc_exec_stage");

        /// <summary>Hooks each enabled ward's monster: its touch (where every one-shot kill starts), its kill request or
        /// kill message, the player's KillPlayer for monsters that kill on the spot, and the Forest Keeper's grab request.</summary>
        public static void Patch(Harmony h)
        {
            int n = 0;
            foreach (var w in Defs.Wards.Where(w => w.Enabled))
            {
                var t = typeof(EnemyAI).Assembly.GetType(w.EnemyClass);
                var collide = t != null ? AccessTools.DeclaredMethod(t, "OnCollideWithPlayer") : null;
                if (collide == null) { Plugin.Log.LogWarning($"{w.Monster} ward: no {w.EnemyClass}.OnCollideWithPlayer in this game version"); continue; }
                h.Patch(collide, prefix: new HarmonyMethod(typeof(Wards), nameof(TouchStart)), postfix: new HarmonyMethod(typeof(Wards), nameof(TouchEnd)));
                if (attemptRpc.TryGetValue(w.EnemyClass, out var rpc))
                {
                    var m = AccessTools.DeclaredMethod(t, rpc);
                    if (m == null) { Plugin.Log.LogWarning($"{w.Monster} ward: no {w.EnemyClass}.{rpc}"); continue; }
                    h.Patch(m, prefix: new HarmonyMethod(typeof(Wards), nameof(Attempt)));
                }
                else if (afterKillRpc.TryGetValue(w.EnemyClass, out var after) && after != null)
                {
                    var m = AccessTools.DeclaredMethod(t, after);
                    if (m != null) h.Patch(m, prefix: new HarmonyMethod(typeof(Wards), nameof(AfterKill)));
                }
                n++;
            }
            h.Patch(AccessTools.Method(typeof(PlayerControllerB), nameof(PlayerControllerB.KillPlayer)), prefix: new HarmonyMethod(typeof(Wards), nameof(Kill)) { priority = Priority.First });
            h.Patch(AccessTools.DeclaredMethod(typeof(ForestGiantAI), nameof(ForestGiantAI.GrabPlayerServerRpc)), prefix: new HarmonyMethod(typeof(Wards), nameof(Grab)));
            Plugin.Log.LogInfo($"Wards hooked for {n} monsters, and the Forest Keeper's grab for the Weighted boots");
        }

        /// <summary>A new day: every ward and the boots are full again.</summary>
        public static void Tick()
        {
            Worn.Tick();
            bool now = StartOfRound.Instance != null && StartOfRound.Instance.shipHasLanded;
            if (now && !landed) { used.Clear(); safeUntil.Clear(); fumbles.Clear(); }
            landed = now;
        }

        /// <summary>True while the host is carrying out the request: only the sending side is ever refused.</summary>
        static bool IsExecuting(NetworkBehaviour b)
        {
            var stage = rpcStage?.GetValue(b);
            return stage != null && stage.ToString() == "Execute";
        }

        // ---------------- the touch ----------------
        /// <summary>In the safe seconds after a ward held, that kind of monster can't touch you at all: its touch code is skipped,
        /// so nothing after a refused kill runs again every frame (the Kidnapper Fox's touch reads its target right after the kill).</summary>
        static bool TouchStart(EnemyAI __instance, Collider other)
        {
            var me = Local;
            touch = null;
            if (!Plugin.On || me == null || other == null || other.GetComponent<PlayerControllerB>() != me || me.isPlayerDead) return true;
            var w = Defs.WardFor(__instance.GetType().Name);
            if (w == null || !w.Enabled) return true;
            if (InSafeWindow(w)) return false;
            touch = new Touch { Enemy = __instance, Ward = w, HeldBy = me.inAnimationWithEnemy };
            foreach (var fi in FlagsOf(__instance.GetType())) touch.Flags[fi.Name] = (bool)fi.GetValue(__instance);
            return true;
        }

        static bool InSafeWindow(WardDef w) =>
            (!Plugin.WardsNeedArmor.Value || Worn.MyArmor != null) && safeUntil.TryGetValue(w.Id, out var until) && Time.time < until;

        /// <summary>After the monster's touch code: if a ward refused the kill, the flags it set for the kill are put back.</summary>
        static void TouchEnd(EnemyAI __instance)
        {
            var t = touch;
            touch = null;
            if (t == null || t.Enemy != __instance || !t.Blocked) return;
            foreach (var fi in FlagsOf(__instance.GetType())) if (t.Flags.TryGetValue(fi.Name, out var v)) fi.SetValue(__instance, v);
            var me = Local;
            if (me != null && me.inAnimationWithEnemy == __instance && t.HeldBy != __instance) me.inAnimationWithEnemy = t.HeldBy;
        }

        /// <summary>The monster asks the host to start killing the local player: refused if a ward holds.</summary>
        static bool Attempt(NetworkBehaviour __instance, int __0)
        {
            var t = touch;
            var me = Local;
            if (t == null || t.Enemy != __instance || me == null || __0 != (int)me.playerClientId || IsExecuting(__instance)) return true;
            if (t.Blocked || Holds(t.Ward)) { t.Blocked = true; return false; }
            return true;
        }

        /// <summary>Monsters that kill on the spot: the kill is refused if a ward holds.</summary>
        static bool Kill(PlayerControllerB __instance)
        {
            var t = touch;
            if (t == null || __instance != Local || __instance.isPlayerDead || attemptRpc.ContainsKey(t.Ward.EnemyClass)) return true;
            if (t.Blocked || Holds(t.Ward)) { t.Blocked = true; return false; }
            return true;
        }

        /// <summary>...and so is their message telling everyone to show the kill.</summary>
        static bool AfterKill(NetworkBehaviour __instance)
        {
            var t = touch;
            return t == null || t.Enemy != __instance || !t.Blocked || IsExecuting(__instance);
        }

        /// <summary>Does a ward stop this kill now? Inside the safe seconds after one held: yes, without using a level.</summary>
        static bool Holds(WardDef w)
        {
            if (Plugin.WardsNeedArmor.Value && Worn.MyArmor == null) return false;
            if (InSafeWindow(w)) return true;
            int level = CrdLink.Level(w.Id);
            used.TryGetValue(w.Id, out int n);
            if (n >= level) return false;
            used[w.Id] = n + 1;
            safeUntil[w.Id] = Time.time + Plugin.WardSeconds.Value;
            int left = level - n - 1;
            Hud.Tip($"Your {w.Monster} ward held! Get away: {Plugin.WardSeconds.Value} seconds. {(left == 0 ? "No more today." : left == 1 ? "1 more today." : left + " more today.")}");
            Plugin.Log.LogInfo($"Ward {w.Monster} held ({n + 1}/{level} today)");
            Api.RaiseWard(Local, w, left);
            return true;
        }

        // ---------------- Weighted boots: the Forest Keeper fumbles ----------------
        /// <summary>The Forest Keeper asks the host to pick the local player up: refused while the boots have fumbles left today.</summary>
        static bool Grab(ForestGiantAI __instance, int playerId)
        {
            var me = Local;
            if (!Plugin.On || me == null || playerId != (int)me.playerClientId || IsExecuting(__instance) || !Worn.Has(Piece.Boots)) return true;
            var boots = Defs.PieceOf(Piece.Boots);
            int level = boots != null ? CrdLink.Level(boots.Id) : 0;
            fumbles.TryGetValue(__instance.NetworkObjectId, out int n);
            if (n >= level) return true;
            fumbles[__instance.NetworkObjectId] = n + 1;
            int left = level - n - 1;
            Hud.Tip($"Your weighted boots held: the Forest Keeper fumbled his grab! {(left == 0 ? "He won't fumble again today." : left == 1 ? "He'll fumble once more today." : $"He'll fumble {left} more times today.")}");
            Plugin.Log.LogInfo($"Forest Keeper fumbled ({n + 1}/{level} today)");
            Api.RaiseStopped(me, Piece.Boots, "Forest Keeper");
            Worn.SendFumble(__instance.NetworkObjectId);
            return false;
        }

        /// <summary>Every computer: the Forest Keeper goes through his whole grab with nobody in his hand.</summary>
        public static void PlayFumble(ulong giantId)
        {
            var sm = NetworkManager.Singleton?.SpawnManager;
            if (sm == null || !sm.SpawnedObjects.TryGetValue(giantId, out var no) || no == null) return;
            var g = no.GetComponent<ForestGiantAI>();
            if (g == null || g.isEnemyDead || g.inSpecialAnimationWithPlayer != null || g.inEatingPlayerAnimation) return;
            g.StartCoroutine(Fumble(g));
        }

        /// <summary>The game's EatPlayerAnimation without a player: the same trigger and the same times.</summary>
        static IEnumerator Fumble(ForestGiantAI g)
        {
            g.lookingAtTarget = false;
            g.creatureAnimator.SetTrigger("EatPlayer");
            g.inEatingPlayerAnimation = true;
            g.inSpecialAnimation = true;
            yield return new WaitForSeconds(GrabLockSeconds);
            g.inSpecialAnimation = false;
            yield return new WaitForSeconds(GrabRestSeconds);
            if (g != null && g.inSpecialAnimationWithPlayer == null)
            {
                g.creatureVoice.Stop();
                g.inEatingPlayerAnimation = false;
            }
        }

#if DEBUG
        internal static int UsedToday(string id) => used.TryGetValue(id, out var n) ? n : 0;
        internal static int FumblesOf(ulong id) => fumbles.TryGetValue(id, out var n) ? n : 0;
        internal static void ResetDay() { used.Clear(); safeUntil.Clear(); fumbles.Clear(); }
        internal static void ClearSafe() { safeUntil.Clear(); }
#endif
    }
}
