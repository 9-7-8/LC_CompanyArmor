using System.Collections.Generic;
using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine;

namespace CompanyArmorMod
{
    /// <summary>What worn armor and pieces do to the local player. Every hit goes through the game's DamagePlayer on the
    /// hit player's own computer, so everything here runs there.</summary>
    [HarmonyPatch]
    internal static class Protection
    {
        static PlayerControllerB Local => StartOfRound.Instance?.localPlayerController;

        /// <summary>Not for armor: falling (Featherfall's job), drowning and choking, being left behind.</summary>
        static bool Blockable(bool fallDamage, CauseOfDeath cause) =>
            !fallDamage && cause != CauseOfDeath.Gravity && cause != CauseOfDeath.Drowning && cause != CauseOfDeath.Suffocation && cause != CauseOfDeath.Abandoned;

        /// <summary>Armor blocks its share of the hit, and wears down by what it blocked.</summary>
        [HarmonyPrefix, HarmonyPatch(typeof(PlayerControllerB), nameof(PlayerControllerB.DamagePlayer))]
        [HarmonyPriority(Priority.High)]
        static void Block(PlayerControllerB __instance, ref int damageNumber, bool fallDamage, CauseOfDeath causeOfDeath)
        {
            if (!Plugin.On || damageNumber <= 0 || __instance != Local || !__instance.IsOwner || __instance.isPlayerDead) return;
            var a = Worn.MyArmor;
            if (a == null || !Blockable(fallDamage, causeOfDeath)) return;
            int blocked = Mathf.Min(Mathf.RoundToInt(damageNumber * a.BlockShare), Worn.Me.Wear);
            if (blocked <= 0) return;
            int was = damageNumber;
            damageNumber -= blocked;
            Worn.WearDown(blocked);
            Api.RaiseBlocked(__instance, a, was, blocked);
            Hud.Blocked();
        }

        // ---------------- Bracing harness: no knockback ----------------
        // Each of these monster methods pushes the player it hits by setting externalForceAutoFade. The prefix keeps what
        // it was and the postfix puts it back for a wearer: Old Bird stomp, Sapsucker kick, Feiopar pounce, mine blast.
        static Vector3 fadeBefore, forcesBefore; // before the monster's code ran
        static void Remember() { var me = Local; if (me != null) { fadeBefore = me.externalForceAutoFade; forcesBefore = me.externalForces; } }
        static void UndoKnock() { var me = Local; if (me != null && Worn.Has(Piece.Harness) && !me.isPlayerDead) me.externalForceAutoFade = fadeBefore; }

        [HarmonyPrefix, HarmonyPatch(typeof(RadMechAI), "Stomp")] static void StompPre() => Remember();
        [HarmonyPostfix, HarmonyPatch(typeof(RadMechAI), "Stomp")] static void StompPost() => UndoKnock();
        [HarmonyPrefix, HarmonyPatch(typeof(GiantKiwiAI), nameof(GiantKiwiAI.AnimationEventB))] static void KiwiPre() => Remember();
        [HarmonyPostfix, HarmonyPatch(typeof(GiantKiwiAI), nameof(GiantKiwiAI.AnimationEventB))] static void KiwiPost() => UndoKnock();
        [HarmonyPrefix, HarmonyPatch(typeof(PumaAI), nameof(PumaAI.OnCollideWithPlayer))] static void PumaPre() => Remember();
        [HarmonyPostfix, HarmonyPatch(typeof(PumaAI), nameof(PumaAI.OnCollideWithPlayer))] static void PumaPost() => UndoKnock();
        [HarmonyPrefix, HarmonyPatch(typeof(Landmine), nameof(Landmine.SpawnExplosion))] static void MinePre() => Remember();
        [HarmonyPostfix, HarmonyPatch(typeof(Landmine), nameof(Landmine.SpawnExplosion))] static void MinePost() => UndoKnock();

        /// <summary>The Kidnapper Fox: its fling is knockback (harness); its pull is being dragged (boots).</summary>
        [HarmonyPrefix, HarmonyPatch(typeof(BushWolfEnemy), nameof(BushWolfEnemy.Update))] static void FoxPre() => Remember();
        [HarmonyPostfix, HarmonyPatch(typeof(BushWolfEnemy), nameof(BushWolfEnemy.Update))]
        static void FoxPost(BushWolfEnemy __instance)
        {
            var me = Local;
            if (me == null || me.isPlayerDead || __instance.targetPlayer != me) return;
            UndoKnock();
            if (Worn.Has(Piece.Boots)) me.externalForces = forcesBefore;
        }

        // ---------------- Weighted boots: not lifted ----------------
        /// <summary>Tulip Snakes lift you by taking over your jetpack controls (their force only counts while those are on):
        /// with the boots they never get them. They still cling.</summary>
        [HarmonyPrefix, HarmonyPatch(typeof(FlowerSnakeEnemy), "StartLiftingClungPlayer")]
        static bool Snake(FlowerSnakeEnemy __instance)
        {
            var me = Local;
            if (me == null || __instance.clingingToPlayer != me || !Worn.Has(Piece.Boots)) return true;
            Api.RaiseStopped(me, Piece.Boots, "Tulip Snake");
            return false;
        }

        // ---------------- Gorget: no Snare Flea on your head ----------------
        /// <summary>Seconds before the gorget's tip may show again while the flea keeps trying.</summary>
        const float FleaTipEverySeconds = 6f;
        /// <summary>The Snare Flea's behaviour state while it drops from the ceiling onto a head.</summary>
        const int FleaFallingState = 2;
        static float fleaTipAt;
        /// <summary>The Snare Flea latches on in its touch code: skipped for a wearer, so it never clings.</summary>
        [HarmonyPrefix, HarmonyPatch(typeof(CentipedeAI), nameof(CentipedeAI.OnCollideWithPlayer))]
        static bool Flea(CentipedeAI __instance, Collider other)
        {
            var me = Local;
            if (me == null || !Worn.Has(Piece.Gorget) || other == null || other.GetComponent<PlayerControllerB>() != me) return true;
            if (__instance.currentBehaviourStateIndex == FleaFallingState && __instance.clingingToPlayer == null && Time.time > fleaTipAt)
            {
                fleaTipAt = Time.time + FleaTipEverySeconds;
                Hud.Tip("Your gorget kept the Snare Flea off your head.");
                Api.RaiseStopped(me, Piece.Gorget, "Snare Flea");
            }
            return false;
        }

        // ---------------- Web cutters: webs don't hold you ----------------
        /// <summary>Webs already cut (instance ids), so each is asked to break only once.</summary>
        static readonly HashSet<int> cut = new HashSet<int>();
        /// <summary>A web slows and holds whoever stands in it from this trigger: skipped for a wearer, and the web is cut.</summary>
        [HarmonyPrefix, HarmonyPatch(typeof(SandSpiderWebTrap), "OnTriggerStay")]
        static bool Web(SandSpiderWebTrap __instance, Collider other)
        {
            var me = Local;
            if (me == null || !Worn.Has(Piece.WebCutters) || other == null || other.GetComponent<PlayerControllerB>() != me) return true;
            if (__instance.mainScript != null && cut.Add(__instance.GetInstanceID()))
            {
                __instance.mainScript.BreakWebServerRpc(__instance.trapID, (int)me.playerClientId); // cut, as if hit with a shovel
                Api.RaiseStopped(me, Piece.WebCutters, "Bunker Spider web");
            }
            return false;
        }
    }
}
