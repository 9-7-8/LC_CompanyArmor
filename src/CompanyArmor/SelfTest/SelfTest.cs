using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx;
using GameNetcodeStuff;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CompanyArmorMod
{
    /// <summary>Debug builds only (never in a release). With --armor-test, during Modpack Builder's smoke test once the ship
    /// has landed: the items and Company R&amp;D projects, research unlocked by hand, putting armor on and swapping it, hits
    /// blocked and wearing it down, fall damage not blocked, breaking, the four pieces (mine knockback, Snare Flea, web),
    /// every ward against its monster (spawned next to you, its touch called as the game would), a ward running out, the
    /// Forest Keeper's fumble, saving, the HUD line in the terminal font, and dying with armor on.
    /// A refused kill must not reach the game; one that's let through is caught by a test-only hook (so the run goes on)
    /// and counted, which proves each check can fail. Lines start "CA FACT" / "CA PASS" / "CA FAIL".
    /// Pictures: BepInEx/armor-N-*.png.</summary>
    internal static class SelfTest
    {
        static string[] Args => Environment.GetCommandLineArgs();
        static bool Has(string a) => Args.Contains(a);
        static int passes, fails;

        internal static void Start(GameObject host)
        {
            if (!Has("--armor-test")) return;
            host.AddComponent<Runner>();
            var h = new Harmony(Plugin.Guid + ".test");
            // a kill the wards let through: counted and stopped here, so the test goes on
            foreach (var (cls, rpc) in new[] { ("FlowermanAI", "KillPlayerAnimationServerRpc"), ("MaskedPlayerEnemy", "KillPlayerAnimationServerRpc"),
                ("CaveDwellerAI", "KillPlayerAnimationServerRpc"), ("JesterAI", "KillPlayerServerRpc"), ("MouthDogAI", "KillPlayerServerRpc"),
                ("NutcrackerEnemyAI", "LegKickPlayerServerRpc"), ("RadMechAI", "GrabPlayerServerRpc") })
            {
                var m = AccessTools.DeclaredMethod(typeof(EnemyAI).Assembly.GetType(cls), rpc);
                if (m != null) h.Patch(m, prefix: new HarmonyMethod(typeof(SelfTest), nameof(CatchAttempt)) { priority = Priority.Last });
            }
            h.Patch(AccessTools.Method(typeof(PlayerControllerB), nameof(PlayerControllerB.KillPlayer)), prefix: new HarmonyMethod(typeof(SelfTest), nameof(CatchKill)) { priority = Priority.Last });
            h.Patch(AccessTools.Method(typeof(ForestGiantAI), "BeginEatPlayer"), prefix: new HarmonyMethod(typeof(SelfTest), nameof(CatchEat)) { priority = Priority.Last });
            // Experimentation has no Old Bird nests and no mold: without these the Old Bird and the fox remove themselves at once
            h.Patch(AccessTools.Method(typeof(MoldSpreadManager), nameof(MoldSpreadManager.GetWeeds)), prefix: new HarmonyMethod(typeof(SelfTest), nameof(Weeds)));
            Fact("test = on");
        }

        static bool spawningForTest, nestWas;
        static EnemyType nestType;
        static bool Weeds(ref bool __result) { if (!spawningForTest) return true; __result = true; return false; }

        static bool catching;
        static int attempts, kills, eats;
        static bool CatchAttempt(bool __runOriginal) { if (!__runOriginal || !catching) return __runOriginal; attempts++; return false; }
        static bool CatchKill(bool __runOriginal) { if (!__runOriginal || !catching) return __runOriginal; kills++; return false; }
        static bool CatchEat(bool __runOriginal) { if (!__runOriginal || !catching) return __runOriginal; eats++; return false; }

        static void Fact(string s) => Plugin.Log.LogInfo("CA FACT " + s);
        static void Check(bool ok, string name, string detail = "")
        {
            if (ok) passes++; else fails++;
            Plugin.Log.LogInfo($"CA {(ok ? "PASS" : "FAIL")} {name}{(detail != "" ? " (" + detail + ")" : "")}");
        }

        // ---------------- Company R&D's research, set by hand (reflection: its save is internal) ----------------
        static object Progress(string id)
        {
            var store = typeof(CompanyRnD.Api).Assembly.GetType("CompanyRnD.Store");
            var s = AccessTools.Field(store, "S").GetValue(null);
            return AccessTools.Method(s.GetType(), "Progress").Invoke(s, new object[] { id });
        }
        static void Research(string id, int level)
        {
            var p = Progress(id);
            Traverse.Create(p).Field("Unlocked").SetValue(level > 0);
            Traverse.Create(p).Field("EffectLevel").SetValue(Math.Max(1, level));
        }

        class Runner : MonoBehaviour
        {
            bool started;
            int pictures;

            void Update()
            {
                var sor = StartOfRound.Instance;
                if (started || sor == null || sor.localPlayerController == null || !sor.shipHasLanded || RoundManager.Instance == null || !RoundManager.Instance.dungeonCompletedGenerating) return;
                started = true;
                StartCoroutine(Has("--mb-lan-join") ? Joiner() : Has("--mb-lan-host") ? LanHost() : CrdLink.Present ? Run() : StoreRun());
            }

            static PlayerControllerB Me => StartOfRound.Instance.localPlayerController;
            static Collider MeCollider => Me.GetComponent<CharacterController>();

            IEnumerator Picture(string name)
            {
                yield return new WaitForEndOfFrame();
                var path = Path.Combine(Paths.BepInExRootPath, $"armor-{++pictures}-{name}.png");
                ScreenCapture.CaptureScreenshot(path);
                Fact($"picture = {Path.GetFileName(path)}");
                yield return new WaitForSeconds(0.3f);
            }

            static IEnumerator Until(Func<bool> f, float secs)
            {
                for (float end = Time.time + secs; Time.time < end && !f(); ) yield return null;
            }

            static IEnumerator Grab(GrabbableObject g)
            {
                var me = Me;
                if (me.currentlyHeldObjectServer != null && me.currentlyHeldObjectServer != g) { me.DiscardHeldObject(); yield return new WaitForSeconds(1f); }
                me.TeleportPlayer(g.transform.position + Vector3.right * 0.8f + Vector3.up * 0.1f);
                yield return new WaitForSeconds(0.4f);
                var off = Object.FindObjectsOfType<GrabbableObject>().Where(o => o != g).SelectMany(o => o.GetComponentsInChildren<Collider>()).Where(c => c.enabled).ToList();
                foreach (var c in off) c.enabled = false;
                var cam = me.gameplayCamera.transform; var was = cam.rotation;
                var hits = g.GetComponentsInChildren<Collider>().Where(c => c.enabled && !c.isTrigger).ToList();
                var aim = hits.Count > 0 ? hits[0].bounds.center : g.transform.position;
                cam.rotation = Quaternion.LookRotation(aim - cam.position);
                me.BeginGrabObject();
                cam.rotation = was;
                foreach (var c in off) if (c != null) c.enabled = true;
                yield return Until(() => me.currentlyHeldObjectServer == g && !me.isGrabbingObjectAnimation, 5f);
                yield return new WaitForSeconds(0.3f);
            }

            /// <summary>Spawns an item, picks it up and uses it (LMB): putting it on.</summary>
            IEnumerator PutOn(ArmorDef d, int wear = -1)
            {
                var a = Items.Spawn(d, wear, Me.transform.position + Me.transform.forward * 1.2f);
                yield return new WaitForSeconds(0.6f);
                yield return Grab(a);
                Check(Me.currentlyHeldObjectServer == a, $"picked up {d.Name}");
                lastItem = a;
                a.ItemActivate(true, true);
                yield return new WaitForSeconds(1f);
            }
            ArmorItem lastItem;

            static int Hit(int damage, bool fall = false, CauseOfDeath cause = CauseOfDeath.Mauling)
            {
                Me.health = 100;
                Me.DamagePlayer(damage, false, true, cause, 0, fall);
                return 100 - Me.health;
            }

            static EnemyType TypeOf(string cls)
            {
                var t = typeof(EnemyAI).Assembly.GetType(cls);
                return StartOfRound.Instance.levels.SelectMany(l => l.Enemies.Concat(l.OutsideEnemies).Concat(l.DaytimeEnemies))
                    .Select(e => e?.enemyType).FirstOrDefault(e => e?.enemyPrefab != null && e.enemyPrefab.GetComponent(t) != null)
                    // some (the Kidnapper Fox) are on no moon's list: they spawn their own way
                    ?? Resources.FindObjectsOfTypeAll<EnemyType>().FirstOrDefault(e => e?.enemyPrefab != null && e.enemyPrefab.GetComponent(t) != null);
            }

            static EnemyAI Spawn(string cls, float ahead = 1.6f)
            {
                var et = TypeOf(cls);
                if (et == null) return null;
                var me = Me;
                var at = me.transform.position + me.transform.forward * ahead;
                // the nest check runs in the monster's Start, a frame later: Settle puts the setting back
                nestType = et; nestWas = et.requireNestObjectsToSpawn;
                et.requireNestObjectsToSpawn = false; spawningForTest = true;
                var r = RoundManager.Instance.SpawnEnemyGameObject(at, 0f, -1, et);
                return r.TryGet(out var no) ? no.GetComponent<EnemyAI>() : null;
            }

            static void Remove(EnemyAI e)
            {
                if (e == null) return;
                try { e.KillEnemyOnOwnerClient(true); } catch { }
                if (e != null && e.NetworkObject != null && e.NetworkObject.IsSpawned) e.NetworkObject.Despawn(true);
            }

            static void ClearFlags(EnemyAI e)
            {
                foreach (var f in new[] { "startingKillAnimationLocalClient", "inKillAnimation" })
                    e.GetType().GetField(f, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.SetValue(e, false);
            }

            /// <summary>Spawned for a check only: its own AI is switched off, so it can't attack on its own (the Old Bird
            /// grabbed the test player during the wait in run 2) and only the touches the test makes count.</summary>
            static IEnumerator Settle(EnemyAI e)
            {
                yield return new WaitForSeconds(0.4f);
                spawningForTest = false;
                if (nestType != null) { nestType.requireNestObjectsToSpawn = nestWas; nestType = null; }
                if (e != null) e.enabled = false;
                yield return new WaitForSeconds(0.2f);
            }

            static void SetState(EnemyAI e, int state) { e.currentBehaviourStateIndex = state; e.previousBehaviourStateIndex = state; }

            /// <summary>What each monster needs to be doing for its touch to be a kill attempt (from the game's own checks).</summary>
            static void Ready(EnemyAI e)
            {
                try { ReadyInner(e); }
                catch (System.Exception x) { Fact($"getting {e?.GetType().Name} ready failed: {x.GetType().Name} {x.Message} at {x.StackTrace?.Split('\n').FirstOrDefault()}"); }
            }

            /// <summary>Why the Old Bird's touch didn't start a grab (its own checks, in order).</summary>
            static void WhyNotOldBird(EnemyAI e)
            {
                // each part on its own: run 4's single line threw before it printed anything
                string Try(System.Func<object> f) { try { return f()?.ToString() ?? "null"; } catch (System.Exception x) { return x.GetType().Name; } }
                var tr = Traverse.Create(e);
                Fact("Old Bird: timeSinceGrabbingPlayer " + Try(() => tr.Field("timeSinceGrabbingPlayer").GetValue()) +
                     ", attemptingGrab " + Try(() => tr.Field("attemptingGrab").GetValue()) +
                     ", inSpecialAnimation " + Try(() => e.inSpecialAnimation) +
                     ", me in elevator " + Try(() => Me.isInElevator) +
                     ", standard conditions " + Try(() => e.MeetsStandardPlayerCollisionConditions(MeCollider) != null) +
                     ", isOutside " + Try(() => e.isOutside) + ", me inside " + Try(() => Me.isInsideFactory) +
                     ", distance " + Try(() => Vector3.Distance(e.transform.position, Me.transform.position).ToString("0.0")) +
                     ", line hits " + Try(() =>
                     {
                         var center = tr.Field("centerPosition").GetValue<Transform>();
                         if (center == null) return "no centerPosition";
                         return Physics.Linecast(center.position, Me.transform.position + Vector3.up * 0.6f, out var h, StartOfRound.Instance.collidersAndRoomMaskAndDefault, QueryTriggerInteraction.Ignore)
                             ? $"{h.collider.name} (layer {LayerMask.LayerToName(h.collider.gameObject.layer)}, on {h.collider.transform.root.name})" : "nothing";
                     }));
            }

            static void ReadyInner(EnemyAI e)
            {
                e.ventAnimationFinished = true; e.stunNormalizedTimer = -1f; e.isOutside = !Me.isInsideFactory;
                var tr = Traverse.Create(e);
                switch (e.GetType().Name)
                {
                    case "JesterAI": SetState(e, 2); tr.Field("inKillAnimation").SetValue(false); break;
                    case "MouthDogAI": SetState(e, 3); break;
                    case "CaveDwellerAI": SetState(e, 3); tr.Field("leapTimer").SetValue(1f); break;
                    case "NutcrackerEnemyAI": tr.Field("timeSinceHittingPlayer").SetValue(5f); tr.Field("reloadingGun").SetValue(false); tr.Field("aimingGun").SetValue(false); break;
                    case "RadMechAI": tr.Field("attemptingGrab").SetValue(true); tr.Field("timeSinceGrabbingPlayer").SetValue(5f); e.inSpecialAnimation = false; break;
                    case "ClaySurgeonAI": tr.Field("timeSinceSnip").SetValue(5f); break;
                    case "BushWolfEnemy":
                        tr.Field("foundSpawningPoint").SetValue(true); tr.Field("timeSinceTakingDamage").SetValue(0f);
                        tr.Field("lastHitByPlayer").SetValue(Me); e.targetPlayer = Me; tr.Field("currentHidingSpot").SetValue(e.transform.position); tr.Field("inKillAnimation").SetValue(false);
                        break;
                    case "DressGirlAI": SetState(e, 1); tr.Field("hauntingLocalPlayer").SetValue(true); tr.Field("hauntingPlayer").SetValue(Me); break;
                    case "SandWormAI": tr.Field("emerged").SetValue(true); break;
                }
            }

            static void Wear(int tier, int wear, Piece pieces) => Worn.TestSet(new WornState { Tier = tier, Wear = wear, Pieces = pieces });

            static bool OwnPartsShadowOnly() =>
                Me.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.name.StartsWith("CompanyArmor_")).All(r => r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly);

            static PlayerControllerB Other => StartOfRound.Instance.allPlayerScripts.FirstOrDefault(p => p != null && p != Me && p.isPlayerControlled);

            /// <summary>A picture of another player from a test camera two metres away, from whichever side has a clear view.</summary>
            IEnumerator Look(PlayerControllerB at, string name)
            {
                var chest = at.transform.position + Vector3.up * 1.2f;
                Vector3 from = chest + at.transform.forward * 2.2f;
                for (int i = 0; i < 8; i++)
                {
                    var dir = Quaternion.Euler(0f, 45f * i, 0f) * at.transform.forward;
                    if (!Physics.Raycast(chest, dir, 2.4f, StartOfRound.Instance.collidersAndRoomMaskAndDefault, QueryTriggerInteraction.Ignore)) { from = chest + dir * 2.2f; break; }
                }
                var go = new GameObject("CompanyArmorTestCamera");
                var cam = go.AddComponent<Camera>(); cam.fieldOfView = 50f; cam.nearClipPlane = 0.05f;
                cam.cullingMask = Me.gameplayCamera.cullingMask | (1 << at.thisPlayerModel.gameObject.layer);
                go.AddComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalCameraData>();
                go.transform.position = from; go.transform.LookAt(chest - Vector3.up * 0.3f);
                var rt = new RenderTexture(960, 720, 24, RenderTextureFormat.ARGB32);
                cam.targetTexture = rt;
                yield return null; yield return new WaitForEndOfFrame();
                cam.Render();
                var tex = new Texture2D(960, 720, TextureFormat.RGB24, false);
                var prev = RenderTexture.active; RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, 960, 720), 0, 0); RenderTexture.active = prev;
                var path = Path.Combine(Paths.BepInExRootPath, $"armor-{++pictures}-{name}.png");
                File.WriteAllBytes(path, ImageConversion.EncodeToPNG(tex));
                Fact($"picture = {Path.GetFileName(path)}");
                Destroy(tex); cam.targetTexture = null; rt.Release(); Destroy(rt); Destroy(go);
            }

            /// <summary>Two copies over LAN: the host puts on leather and hands the joiner Kevlar and Weighted boots;
            /// each side checks the other's armor is drawn on their body, and the host sees the joiner's hits wear it down.</summary>
            IEnumerator LanHost()
            {
                yield return new WaitForSeconds(3f);
                float t0 = Time.time;
                while (Other == null && Time.time - t0 < 60f) yield return null;
                var other = Other;
                Check(other != null, "lan host: the joiner is in the game");
                if (other == null) yield break;
                yield return PutOn(Defs.TierOf(1));
                Check(Worn.Me.Tier == 1, "lan host: leather put on", Worn.Describe(Worn.Me));
                Items.Spawn(Defs.Get(Defs.Ns + "kevlar"), -1, Me.transform.position + Me.transform.right * 1.5f);
                Items.Spawn(Defs.PieceOf(Piece.Boots), -1, Me.transform.position - Me.transform.right * 1.5f);
                Fact("lan host: kevlar and boots spawned for the joiner");
                t0 = Time.time;
                while (Time.time - t0 < 90f && !(Worn.Of(other).Tier == 2 && (Worn.Of(other).Pieces & Piece.Boots) != 0)) yield return null;
                Check(Worn.Of(other).Tier == 2 && (Worn.Of(other).Pieces & Piece.Boots) != 0, "lan host: the joiner wears kevlar and boots", Worn.Describe(Worn.Of(other)));
                yield return new WaitForSeconds(1.5f);
                Check(Dress.PartsOn(other) >= 3, "lan host: the joiner's kevlar and both boots are drawn on their body", Dress.PartsOn(other).ToString());
                Check(other.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.name.StartsWith("CompanyArmor_")).All(r => r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.On),
                    "lan host: the joiner's armor is drawn fully (not shadow only)");
                yield return Look(other, "lan-host-sees-joiner");
                int full = Defs.Get(Defs.Ns + "kevlar").MaxWear;
                t0 = Time.time;
                while (Time.time - t0 < 60f && Worn.Of(other).Wear >= full) yield return null;
                Check(Worn.Of(other).Wear < full, "lan host: the joiner's hits wear their armor down (host's record)", Worn.Describe(Worn.Of(other)));
                // the joiner takes the kevlar off by breaking it: their look goes back to boots only
                t0 = Time.time;
                while (Time.time - t0 < 60f && Worn.Of(other).Tier != 0) yield return null;
                yield return new WaitForSeconds(1.5f);
                Check(Worn.Of(other).Tier == 0 && Dress.PartsOn(other) == 2, "lan host: broken kevlar comes off the joiner's body, boots stay", $"{Worn.Describe(Worn.Of(other))}, parts {Dress.PartsOn(other)}");
                Fact($"lan host done: {passes} pass, {fails} fail");
            }

            IEnumerator Joiner()
            {
                yield return new WaitForSeconds(3f);
                var kevlar = Defs.Get(Defs.Ns + "kevlar");
                var boots = Defs.PieceOf(Piece.Boots);
                ArmorItem Find(ArmorDef d) => Object.FindObjectsOfType<ArmorItem>().FirstOrDefault(a => a.DefId == d.Id && a.playerHeldBy == null && !a.isHeld);
                float t0 = Time.time;
                while (Time.time - t0 < 90f && (Find(kevlar) == null || Find(boots) == null)) yield return null;
                foreach (var d in new[] { kevlar, boots })
                {
                    var a = Find(d);
                    Check(a != null, $"lan joiner: {d.Name} item arrived");
                    if (a == null) yield break;
                    yield return Grab(a);
                    Check(Me.currentlyHeldObjectServer == a, $"lan joiner: picked up {d.Name}");
                    a.ItemActivate(true, true);
                    t0 = Time.time;
                    while (Time.time - t0 < 10f && Me.currentlyHeldObjectServer == a) yield return null;
                }
                Check(Worn.Me.Tier == kevlar.Tier && (Worn.Me.Pieces & Piece.Boots) != 0, "lan joiner: the host agreed, kevlar and boots on", Worn.Describe(Worn.Me));
                yield return new WaitForSeconds(1.5f);
                Check(Dress.PartsOn(Me) >= 3, "lan joiner: own armor drawn", Dress.PartsOn(Me).ToString());
                Check(OwnPartsShadowOnly(), "lan joiner: own armor is a shadow only in first person");
                var host = Other;
                Check(host != null && Dress.LooksOf(host) == "1|0", "lan joiner: told the host wears leather", host == null ? "no host player" : Dress.LooksOf(host));
                Check(Dress.PartsOn(host) >= 1, "lan joiner: the host's leather is drawn on their body", Dress.PartsOn(host).ToString());
                if (host != null) yield return Look(host, "lan-joiner-sees-host");
                int took = Hit(20);
                Check(took < 20, "lan joiner: kevlar blocks part of a hit", $"20 -> {took}");
                yield return new WaitForSeconds(3f);
                // wear it out: hits until it breaks
                for (int i = 0; i < 200 && Worn.Me.Tier != 0; i++) { Hit(30); yield return null; }
                Me.health = 100;
                Check(Worn.Me.Tier == 0 && (Worn.Me.Pieces & Piece.Boots) != 0, "lan joiner: kevlar broke, boots stay", Worn.Describe(Worn.Me));
                yield return new WaitForSeconds(1.5f);
                Check(Dress.PartsOn(Me) == 2, "lan joiner: only the boots drawn now", Dress.PartsOn(Me).ToString());
                Fact($"lan joiner done: {passes} pass, {fails} fail");
            }

            /// <summary>Without Company R&amp;D (5hy): everything in the game's store from the start, in a section of its own; bought
            /// through the game's own buy and dropship; wards do nothing; Weighted boots fumble a Forest Keeper once. Touches no
            /// Company R&amp;D type (it isn't installed).</summary>
            IEnumerator StoreRun()
            {
                Fact($"start without Company R&D: {Defs.Armor.Count} tiers, {Defs.Pieces.Count} pieces, {Defs.Wards.Count} wards");
                yield return new WaitForSeconds(3f);
                var term = Object.FindObjectOfType<Terminal>();
                Check(term != null, "a terminal");
                if (term == null) yield break;

                // ---- one warning in the log ----
                string log = "";
                try { using (var f = new FileStream(Path.Combine(Paths.BepInExRootPath, "LogOutput.log"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) log = new StreamReader(f).ReadToEnd(); }
                catch (Exception e) { Fact("log not read: " + e.Message); }
                int warns = log.Split('\n').Count(l => l.Contains("Company R&D isn't installed"));
                Check(warns == 1, "one log warning that Company R&D isn't installed", warns.ToString());

                // ---- sold in the game's store, at their prices ----
                foreach (var d in Defs.All)
                {
                    var it = term.buyableItemsList.FirstOrDefault(i => i != null && i.itemName == d.Name);
                    Check(it != null && it.creditsWorth == d.BasePrice && it.spawnPrefab?.GetComponent<ArmorItem>()?.DefId == d.Id,
                        $"{d.Name} in the store at ${d.BasePrice}", it == null ? "not in the store" : $"${it.creditsWorth}");
                }
                var prices = Defs.Armor.OrderBy(d => d.Tier).Select(d => d.BasePrice).ToList();
                Check(prices.Zip(prices.Skip(1), (a, b) => b > a).All(x => x), "armor costs more each tier", string.Join(",", prices));

                // ---- the store page: their own section after the game's items ----
                var storeNode = term.terminalNodes.allKeywords.FirstOrDefault(k => k.word == "store")?.specialKeywordResult;
                string page = storeNode == null ? null : term.TextPostProcess(storeNode.displayText, storeNode);
                Fact("store page:\n" + page);
                var lines = (page ?? "").Split('\n').ToList();
                int head = lines.IndexOf(Items.Heading);
                var order = Defs.Armor.OrderBy(d => d.Tier).Concat(Defs.Pieces).Select(d => lines.FindIndex(l => l.StartsWith("* " + d.Name + "  //  Price: $"))).ToList();
                Check(head > 0, "the store page has a COMPANY ARMOR section");
                Check(order.All(i => i > head) && order.Zip(order.Skip(1), (a, b) => b == a + 1).All(x => x) && order[0] == head + 1,
                    "all twelve listed in it, weakest armor first, then the pieces, nothing else between", string.Join(",", order));
                int shovel = lines.FindIndex(l => l.StartsWith("* Shovel  //"));
                Check(shovel > 0 && shovel < head, "the game's own items stay above it", $"shovel {shovel}, heading {head}");
                // as a player does: walk up and use the terminal (the game moves you and your camera), then type STORE
                Me.TeleportPlayer(term.terminalTrigger.transform.position + Vector3.up * 0.1f);
                yield return new WaitForSeconds(0.5f);
                try { term.terminalTrigger.Interact(Me.transform); }
                catch (Exception e) { Fact("terminal not opened for the picture: " + e.Message); }
                yield return new WaitForSeconds(2.5f);
                try { term.LoadNewNode(storeNode); }
                catch (Exception e) { Fact("store page not loaded: " + e.Message); }
                yield return new WaitForSeconds(2f);
                yield return Picture("store-top");
                foreach (var v in new[] { 0.6f, 0.45f, 0.3f })
                {
                    try { term.scrollBarVertical.value = v; } catch { }
                    yield return new WaitForSeconds(0.5f);
                    yield return Picture("store-armor-" + (int)(v * 100));
                }
                try { term.scrollBarVertical.value = 0f; } catch { }
                yield return new WaitForSeconds(0.5f);
                yield return Picture("store-section");
                try { term.QuitTerminal(); } catch (Exception e) { Fact("terminal not closed: " + e.Message); }
                yield return new WaitForSeconds(1f);

                // ---- info and buying: the game's own words and dropship ----
                var info = term.terminalNodes.allKeywords.FirstOrDefault(k => k.word == "info")?.compatibleNouns?.FirstOrDefault(c => c.noun.word.StartsWith("leather"))?.result;
                Check(info != null && info.displayText.Contains(Defs.TierOf(1).Effect), "INFO LEATHER tells what it does", info?.displayText);
                var buy1 = term.terminalNodes.allKeywords.FirstOrDefault(k => k.word == "buy")?.compatibleNouns?.FirstOrDefault(c => c.noun.word.StartsWith("leather"))?.result;
                var buy2 = buy1?.terminalOptions?.FirstOrDefault(o => o.noun.word == "confirm")?.result;
                Check(buy2 != null && buy2.buyItemIndex >= 0 && term.buyableItemsList[buy2.buyItemIndex].itemName == "Leather armor", "BUY LEATHER orders leather armor");
                if (buy2 != null)
                {
                    term.groupCredits = 1000;
                    term.playerDefinedAmount = 1;
                    term.LoadNewNodeIfAffordable(buy2);
                    int paid = 1000 - term.groupCredits;
                    int sale = term.itemSalesPercentages[buy2.buyItemIndex];
                    Check(paid == (int)(Defs.TierOf(1).BasePrice * (sale / 100f)), "it charged the store price", $"paid {paid}, sale {sale}%");
                    Fact($"ordered: {term.orderedItemsFromTerminal.Count}");
                    var before = Object.FindObjectsOfType<ArmorItem>().ToList();
                    float t0 = Time.time;
                    ArmorItem came = null;
                    var ship = Object.FindObjectOfType<ItemDropship>();
                    bool opened = false;
                    while (Time.time - t0 < 120f && came == null)
                    {
                        // the dropship lands, then waits for someone to open it (as a player would: the test opens it)
                        if (!opened && ship != null && ship.shipLanded && !ship.shipDoorsOpened) { opened = true; Fact($"dropship landed after {Time.time - t0:0}s; opening it"); ship.TryOpeningShip(); }
                        came = Object.FindObjectsOfType<ArmorItem>().FirstOrDefault(a => !before.Contains(a) && a.DefId == Defs.TierOf(1).Id);
                        yield return new WaitForSeconds(0.5f);
                    }
                    Check(came != null, "the dropship brought it", $"{Time.time - t0:0}s");
                    if (came != null)
                    {
                        yield return new WaitForSeconds(4f);
                        Me.inTerminalMenu = false;
                        yield return Grab(came);
                        came.ItemActivate(true, true);
                        yield return new WaitForSeconds(1f);
                        Check(Worn.Me.Tier == 1 && Worn.Me.Wear == Defs.TierOf(1).MaxWear, "the bought leather put on, as new", Worn.Describe(Worn.Me));
                        Wear(0, 0, Piece.None);
                        int b20 = Hit(20);
                        Wear(1, Defs.TierOf(1).MaxWear, Piece.None);
                        int a20 = Hit(20);
                        Check(a20 < b20, "and it blocks part of a hit", $"{b20} -> {a20}");
                    }
                }

                // ---- wards do nothing; Weighted boots fumble once ----
                var ward = Defs.Wards[0];
                Check(CrdLink.Level(ward.Id) == 0, "wards at level 0 (Company R&D research only)");
                int bootsLevel = CrdLink.Level(Defs.PieceOf(Piece.Boots).Id);
                Check(bootsLevel == 1, "Weighted boots count as level 1", bootsLevel.ToString());
                yield return Outside();
                {
                    Wards.ResetDay();
                    var e = Spawn(ward.EnemyClass);
                    if (e != null) yield return Settle(e);
                    if (e == null) Check(false, $"{ward.Monster}: spawn one");
                    else
                    {
                        Wear(4, 140, Piece.None);
                        attempts = kills = 0; catching = true;
                        Ready(e);
                        e.OnCollideWithPlayer(MeCollider);
                        Check(attempts + kills == 1 && Wards.UsedToday(ward.Id) == 0, $"{ward.Monster}: with armor on, the kill goes through (no ward)", $"attempts {attempts}, kills {kills}");
                        catching = false;
                        if (Me.inAnimationWithEnemy == e) Me.inAnimationWithEnemy = null;
                        Remove(e);
                        Me.health = 100;
                        yield return new WaitForSeconds(0.8f);
                    }
                }
                yield return Keeper(bootsLevel);

                Wear(0, 0, Piece.None);
                Fact($"done: {passes} passed, {fails} failed");
                File.WriteAllText(Path.Combine(Paths.BepInExRootPath, "armor-selftest.txt"), $"passed {passes}\nfailed {fails}\n");
            }

            IEnumerator Run()
            {
                Fact($"start: {Defs.Armor.Count} tiers, {Defs.Pieces.Count} pieces, {Defs.Wards.Count} wards");
                yield return new WaitForSeconds(3f);
                var me = Me;

                // ---- items ----
                var all = StartOfRound.Instance.allItemsList.itemsList;
                foreach (var d in Defs.All)
                {
                    var it = all.FirstOrDefault(i => i != null && i.itemName == d.Name);
                    var gos = it?.spawnPrefab?.GetComponents<GrabbableObject>();
                    Check(it != null && gos != null && gos.Length == 1 && gos[0] is ArmorItem ai && ai.DefId == d.Id, $"item {d.Name}",
                        it == null ? "not in the game's item list" : $"behaviours={string.Join(",", gos?.Select(g => g.GetType().Name) ?? new string[0])}");
                }

                // ---- Company R&D: locked, then researched ----
                var locked = CompanyRnD.Api.GetCarriedGear(true);
                var open = CompanyRnD.Api.GetCarriedGear(false);
                Check(Defs.All.All(d => locked.Contains(d.Name)), "every item is a CRD STORE project", string.Join(",", Defs.All.Where(d => !locked.Contains(d.Name)).Select(d => d.Name)));
                Check(!open.Contains("Leather armor"), "leather armor not sold before research");
                Check(CrdLink.Level(Defs.Wards[0].Id) == 0, "wards at level 0 before research");
                foreach (var d in Defs.Armor) Research(d.Id, 1);
                foreach (var d in Defs.Pieces) Research(d.Id, d.Piece == Piece.Boots ? 2 : 1);
                foreach (var w in Defs.Wards) Research(w.Id, Plugin.WardLevels.Value);
                open = CompanyRnD.Api.GetCarriedGear(false);
                Check(Defs.All.All(d => open.Contains(d.Name)), "researched: all sold in CRD STORE");
                Check(CompanyRnD.Api.GetPrice("Steel plate") > 0, "CRD STORE has a price for steel plate", CompanyRnD.Api.GetPrice("Steel plate").ToString());
                int wardLevel = CrdLink.Level(Defs.Wards[0].Id), bootsLevel = CrdLink.Level(Defs.PieceOf(Piece.Boots).Id);
                Fact($"ward level {wardLevel}, boots level {bootsLevel}");
                Check(wardLevel >= 1 && bootsLevel >= 1, "levels read back from Company R&D");

                // ---- without armor ----
                Wear(0, 0, Piece.None);
                // what each hit does with no armor (Company R&D's Plating, if researched, still counts: armor stacks with it)
                int b16 = Hit(16), b20 = Hit(20), b35 = Hit(35), bFall = Hit(20, fall: true), bDrown = Hit(20, cause: CauseOfDeath.Drowning);
                Fact($"no armor: 16 -> {b16}, 20 -> {b20}, 35 -> {b35}, fall 20 -> {bFall}, drowning 20 -> {bDrown}");
                Check(b20 > 0, "no armor: a hit hurts", b20.ToString());

                // ---- put on leather ----
                var leather = Defs.TierOf(1); var steel = Defs.TierOf(4);
                yield return PutOn(leather);
                Check(Worn.Me.Tier == 1 && Worn.Me.Wear == leather.MaxWear, "leather put on, as new", Worn.Describe(Worn.Me));
                Check(Me.currentlyHeldObjectServer == null, "the item left your hands");
                Check(HUDManager.Instance.controlTipLines.All(t => !t.enabled || !t.text.Contains("Leather")), "the item's tips left the screen",
                    string.Join(" / ", HUDManager.Instance.controlTipLines.Where(t => t.enabled).Select(t => t.text)));
                Check(lastItem == null || !lastItem.NetworkObject.IsSpawned, "the item is gone");
                yield return new WaitForSeconds(0.8f);
                Check(Dress.PartsOn(Me) > 0, "leather drawn on your body", Dress.PartsOn(Me).ToString());
                Check(OwnPartsShadowOnly(), "your own armor is a shadow only in first person, like your suit");
                int took = Hit(20);
                Check(took == b16, "leather: a 20 hit hurts like a 16 without armor", $"{took} vs {b16}");
                Check(Worn.Me.Wear == leather.MaxWear - 4, "leather wore down by 4", Worn.Me.Wear.ToString());
                yield return new WaitForSeconds(0.5f);
                Check(Hud.LastLine != null && Hud.LastLine.StartsWith("LEATHER ARMOR 90%"), "HUD shows LEATHER ARMOR 90%", Hud.LastLine ?? "nothing");
                yield return Picture("hud-leather");

                // ---- swap to steel: leather drops with its wear ----
                int leatherWear = Worn.Me.Wear;
                yield return PutOn(steel);
                Check(Worn.Me.Tier == 4 && Worn.Me.Wear == steel.MaxWear, "steel put on", Worn.Describe(Worn.Me));
                var dropped = Object.FindObjectsOfType<ArmorItem>().FirstOrDefault(a => a.DefId == leather.Id && a.Wear == leatherWear);
                Check(dropped != null, "the leather came off as an item, wear kept", string.Join(",", Object.FindObjectsOfType<ArmorItem>().Select(a => a.DefId + ":" + a.Wear)));
                took = Hit(40);
                Check(took == b20, "steel: a 40 hit hurts like a 20 without armor", $"{took} vs {b20}");
                took = Hit(20, fall: true);
                Check(took == bFall && Worn.Me.Wear == steel.MaxWear - 20, "fall damage is not blocked", $"took {took} vs {bFall}, wear {Worn.Me.Wear}");
                took = Hit(20, cause: CauseOfDeath.Drowning);
                Check(took == bDrown, "drowning is not blocked", $"{took} vs {bDrown}");

                // ---- breaking ----
                Wear(4, 5, Piece.None);
                Hud.LastTip = null;
                took = Hit(40);
                Check(took == b35 && Worn.Me.Tier == 0, "worn out: blocks its last 5, then breaks", $"took {took}, {Worn.Describe(Worn.Me)}");
                Check(Hud.LastTip != null && Hud.LastTip.Contains("broke"), "a tip says it broke", Hud.LastTip ?? "none");

                // ---- pieces ----
                foreach (var p in Defs.Pieces) yield return PutOn(p);
                Check(Worn.Me.Pieces == (Piece.Harness | Piece.Boots | Piece.Gorget | Piece.WebCutters), "all four pieces on", Worn.Describe(Worn.Me));
                Hud.LastTip = null;
                yield return PutOn(Defs.PieceOf(Piece.Gorget));
                Check(Me.currentlyHeldObjectServer == lastItem && Hud.LastTip != null && Hud.LastTip.Contains("already"), "a second gorget is refused", Hud.LastTip ?? "no tip");
                if (Me.currentlyHeldObjectServer != null) Me.DiscardHeldObject();
                yield return new WaitForSeconds(0.5f);
                yield return Picture("hud-pieces");

                // harness: a mine's blast doesn't throw you
                yield return Knock(true);
                Wear(0, 0, Piece.None);
                yield return Knock(false);

                // boots: Tulip Snakes can't lift you
                yield return Snake(true);
                yield return Snake(false);

                // gorget: a Snare Flea can't latch on
                yield return Flea(true);
                yield return Flea(false);

                // web cutters: a web doesn't hold you
                yield return Web(true);
                yield return Web(false);

                // ---- wards: outside the ship (in it, the Old Bird can't grab you and dogs can't reach you through the doors) ----
                yield return Outside();
                foreach (var w in Defs.Wards) yield return Ward(w);
                yield return WardRunsOut(Defs.Wards[0], wardLevel);

                // ---- Forest Keeper fumble (Weighted boots) ----
                yield return Keeper(bootsLevel);

                // ---- saving ----
                Wear(4, 99, Piece.Gorget);
                Me.health = 100;
                GameNetworkManager.Instance.SaveGameValues();
                string saved = ES3.Load("CompanyArmor.Worn", GameNetworkManager.Instance.currentSaveFileName, "");
                Check(saved.Contains("|4|99|4"), "what you wear is saved with the game", saved);

                // ---- dying with armor on ----
                Wear(4, 77, Piece.Boots);
                catching = false;
                var at = Me.transform.position;
                Me.KillPlayer(Vector3.zero, true, CauseOfDeath.Mauling);
                yield return new WaitForSeconds(2f);
                var near = Object.FindObjectsOfType<ArmorItem>().Where(a => Vector3.Distance(a.transform.position, at) < 4f).ToList();
                Check(near.Any(a => a.DefId == steel.Id && a.Wear == 77) && near.Any(a => a.DefId == Defs.PieceOf(Piece.Boots).Id),
                    "dying drops your armor (wear kept) and pieces by your body", string.Join(",", near.Select(a => a.DefId + ":" + a.Wear)));
                Check(Worn.Me.Empty, "and you wear nothing", Worn.Describe(Worn.Me));
                Fact($"done: {passes} passed, {fails} failed");
                File.WriteAllText(Path.Combine(Paths.BepInExRootPath, "armor-selftest.txt"), $"passed {passes}\nfailed {fails}\n");
            }

            /// <summary>Out of the ship, on open ground 15 to 40 m away.</summary>
            IEnumerator Outside()
            {
                var ship = StartOfRound.Instance.elevatorTransform.position;
                var node = GameObject.FindGameObjectsWithTag("OutsideAINode").Select(n => n.transform.position)
                    .Where(p => { float d = Vector3.Distance(p, ship); return d > 15f && d < 40f; }).OrderBy(p => Vector3.Distance(p, ship)).FirstOrDefault();
                if (node == Vector3.zero) { Fact("no outside spot found"); yield break; }
                Me.TeleportPlayer(node);
                Me.isInElevator = false; Me.isInHangarShipRoom = false; Me.isInsideFactory = false;
                yield return new WaitForSeconds(1f);
                Fact($"outside at {node}, {Vector3.Distance(node, ship):0} m from the ship");
            }

            IEnumerator Knock(bool harness)
            {
                Wear(0, 0, harness ? Piece.Harness : Piece.None);
                Me.externalForceAutoFade = Vector3.zero;
                var at = Me.transform.position + Me.transform.forward * 3f + Vector3.up * 0.3f;
                Landmine.SpawnExplosion(at, false, 0f, 0.01f, 0, 30f);
                float f = Me.externalForceAutoFade.magnitude;
                Check(harness ? f < 0.01f : f > 1f, harness ? "harness: a blast doesn't throw you" : "no harness: a blast throws you", f.ToString("0.00"));
                Me.externalForceAutoFade = Vector3.zero;
                yield return new WaitForSeconds(0.5f);
            }

            IEnumerator Snake(bool boots)
            {
                Wear(4, 140, boots ? Piece.Boots : Piece.None);
                var sn = Spawn("FlowerSnakeEnemy") as FlowerSnakeEnemy;
                if (sn == null) { Check(false, "spawn a Tulip Snake"); yield break; }
                yield return new WaitForSeconds(0.5f);
                Me.jetpackControls = false; Me.disablingJetpackControls = false;
                sn.clingingToPlayer = Me;
                AccessTools.Method(typeof(FlowerSnakeEnemy), "StartLiftingClungPlayer").Invoke(sn, null);
                bool lifted = Me.jetpackControls;
                Check(boots ? !lifted : lifted, boots ? "boots: a Tulip Snake can't take you up" : "no boots: a Tulip Snake takes you up");
                sn.clingingToPlayer = null;
                Me.jetpackControls = false; Me.disablingJetpackControls = false;
                Remove(sn);
                yield return new WaitForSeconds(0.5f);
            }

            IEnumerator Flea(bool gorget)
            {
                Wear(4, 140, gorget ? Piece.Gorget : Piece.None);
                var c = Spawn("CentipedeAI") as CentipedeAI;
                if (c == null) { Check(false, "spawn a Snare Flea"); yield break; }
                yield return new WaitForSeconds(0.5f);
                Ready(c); SetState(c, 2); c.clingingToPlayer = null;
                c.OnCollideWithPlayer(MeCollider);
                bool clung = c.clingingToPlayer == Me;
                Check(gorget ? !clung : clung, gorget ? "gorget: a Snare Flea can't latch on" : "no gorget: a Snare Flea latches on");
                Remove(c);
                yield return new WaitForSeconds(0.5f);
                Me.health = 100;
            }

            IEnumerator Web(bool cutters)
            {
                Wear(4, 140, cutters ? Piece.WebCutters : Piece.None);
                var s = Spawn("SandSpiderAI", 6f) as SandSpiderAI;
                if (s == null) { Check(false, "spawn a Bunker Spider"); yield break; }
                yield return new WaitForSeconds(0.5f);
                int webs = Object.FindObjectsOfType<SandSpiderWebTrap>().Length;
                s.SpawnWebTrapServerRpc(Me.transform.position + Vector3.left * 1.5f + Vector3.up, Me.transform.position + Vector3.right * 1.5f + Vector3.up);
                yield return Until(() => Object.FindObjectsOfType<SandSpiderWebTrap>().Length > webs, 3f);
                var web = Object.FindObjectsOfType<SandSpiderWebTrap>().OrderBy(t => Vector3.Distance(t.transform.position, Me.transform.position)).FirstOrDefault();
                if (web == null) { Check(false, "a web was made"); Remove(s); yield break; }
                int before = Me.isMovementHindered;
                AccessTools.Method(typeof(SandSpiderWebTrap), "OnTriggerStay").Invoke(web, new object[] { MeCollider });
                int after = Me.isMovementHindered;
                Check(cutters ? after == before : after == before + 1, cutters ? "web cutters: the web doesn't hold you" : "no web cutters: the web holds you", $"{before} -> {after}");
                if (!cutters) AccessTools.Method(typeof(SandSpiderWebTrap), "PlayerLeaveWeb").Invoke(web, new object[] { Me });
                yield return new WaitForSeconds(1f);
                if (cutters) Check(web == null || !web.gameObject.activeInHierarchy, "web cutters cut the web");
                Remove(s);
                Me.isMovementHindered = 0; Me.hinderedMultiplier = 1f;
                yield return new WaitForSeconds(0.5f);
            }

            IEnumerator Ward(WardDef w)
            {
                Wards.ResetDay();
                var e = Spawn(w.EnemyClass);
                if (e == null) { Check(false, $"{w.Monster}: spawn one", "no enemy type found"); yield break; }
                yield return Settle(e);
                if (e == null) { Check(false, $"{w.Monster}: stays spawned", "it removed itself"); yield break; }
                // wearing armor: refused
                Wear(4, 140, Piece.None);
                attempts = kills = 0; catching = true; Hud.LastTip = null;
                Ready(e);
                if (e.GetType().Name == "RadMechAI") WhyNotOldBird(e);
                e.OnCollideWithPlayer(MeCollider);
                Check(!Me.isPlayerDead && attempts == 0 && kills == 0 && Wards.UsedToday(w.Id) == 1 && Hud.LastTip != null && Hud.LastTip.Contains("ward held"),
                    $"{w.Monster} ward: the kill is refused", $"attempts {attempts}, kills {kills}, used {Wards.UsedToday(w.Id)}, tip {Hud.LastTip}");
                var jk = e.GetType().Name == "JesterAI" ? e.GetType().GetField("inKillAnimation", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) : null;
                if (jk != null) Check(!(bool)jk.GetValue(e), $"{w.Monster}: its local kill flag was put back");
                var flag = e.GetType().GetField("startingKillAnimationLocalClient", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (flag != null) Check(!(bool)flag.GetValue(e), $"{w.Monster}: its local kill flag was put back");
                if (Me.inAnimationWithEnemy == e) Check(false, $"{w.Monster}: you're left in its animation");
                // again at once: still safe, no level used
                Ready(e);
                e.OnCollideWithPlayer(MeCollider);
                Check(attempts == 0 && kills == 0 && Wards.UsedToday(w.Id) == 1, $"{w.Monster}: safe for a few seconds after", $"attempts {attempts}, kills {kills}, used {Wards.UsedToday(w.Id)}");
                // without armor (WardsNeedArmor): let through
                Wear(0, 0, Piece.None);
                Ready(e);
                ClearFlags(e);
                if (Me.inAnimationWithEnemy == e) Me.inAnimationWithEnemy = null;
                e.OnCollideWithPlayer(MeCollider);
                Check(attempts + kills == 1, $"{w.Monster}: without armor the kill goes through (the check can fail)", $"attempts {attempts}, kills {kills}");
                catching = false;
                if (Me.inAnimationWithEnemy == e) Me.inAnimationWithEnemy = null;
                Remove(e);
                Me.health = 100;
                yield return new WaitForSeconds(0.8f);
            }

            IEnumerator WardRunsOut(WardDef w, int level)
            {
                Wards.ResetDay();
                var e = Spawn(w.EnemyClass);
                if (e == null) yield break;
                yield return Settle(e);
                if (e == null) yield break;
                Wear(4, 140, Piece.None);
                attempts = kills = 0; catching = true;
                for (int i = 0; i <= level; i++)
                {
                    Wards.ClearSafe();
                    Ready(e);
                    ClearFlags(e);
                    e.OnCollideWithPlayer(MeCollider);
                }
                Check(Wards.UsedToday(w.Id) == level && attempts + kills == 1, $"{w.Monster} ward: holds {level} times a day, then not", $"used {Wards.UsedToday(w.Id)}, through {attempts + kills}");
                catching = false;
                Remove(e);
                yield return new WaitForSeconds(0.5f);
            }

            IEnumerator Keeper(int level)
            {
                Wards.ResetDay();
                var g = Spawn("ForestGiantAI", 4f) as ForestGiantAI;
                if (g == null) { Check(false, "spawn a Forest Keeper"); yield break; }
                yield return new WaitForSeconds(1f);
                Wear(4, 140, Piece.Boots);
                eats = 0; catching = true;
                g.GrabPlayerServerRpc((int)Me.playerClientId);
                yield return new WaitForSeconds(0.3f);
                Check(eats == 0 && g.inEatingPlayerAnimation, "boots: the Forest Keeper fumbles (his whole grab, nobody in his hand)", $"eats {eats}, animating {g.inEatingPlayerAnimation}");
                yield return Picture("keeper-fumble");
                yield return Until(() => !g.inEatingPlayerAnimation, 7f);
                Check(!g.inEatingPlayerAnimation, "his grab ends after one animation", $"{g.inEatingPlayerAnimation}");
                for (int i = 1; i < level; i++) { g.GrabPlayerServerRpc((int)Me.playerClientId); yield return Until(() => !g.inEatingPlayerAnimation, 7f); yield return new WaitForSeconds(0.2f); }
                Check(Wards.FumblesOf(g.NetworkObjectId) == level && eats == 0, $"boots level {level}: {level} fumbles", $"fumbles {Wards.FumblesOf(g.NetworkObjectId)}, eats {eats}");
                g.GrabPlayerServerRpc((int)Me.playerClientId);
                yield return new WaitForSeconds(0.5f);
                Check(eats >= 1, "then his grab works (the check can fail; his AI retries the caught grab, so more than one)", $"eats {eats}");
                catching = false;
                Remove(g);
                yield return new WaitForSeconds(0.5f);
            }
        }
    }
}
