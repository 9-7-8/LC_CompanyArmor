# Company Armor

A Lethal Company (v81) mod: armor you wear. With [Company R&D](https://github.com/9-7-8/company-rnd) installed, the crew researches each armor tier at a Company R&D robot, in order, and each player buys their own from `CRD STORE`. Without it, every tier and piece is in the game's own store from the start, in a section of its own (`COMPANY ARMOR:`, or [Store Sections](https://github.com/9-7-8/LC_StoreSections)' `ARMOR` when that's installed). Then you pick it up and put it on. It blocks part of every hit until it wears out. Four special pieces each stop one thing monsters do to you, and wards make every one-shot kill take more tries.

Needs LethalLib. Company R&D (0.13.0 or newer) is optional: a soft dependency since 0.2.0. Everyone in the lobby needs the mod, and either all with Company R&D or all without.

## What it adds

### Armor (eight tiers, each a setting)
| Tier | Blocks of each hit | Blocks in all before it breaks | Price |
|---|---|---|---|
| Leather armor | 20% | 40 | 60 |
| Kevlar vest | 30% | 70 | 100 |
| Aluminum plate | 40% | 100 | 150 |
| Steel plate | 50% | 140 | 220 |
| Heavy steel plate | 60% | 180 | 300 |
| Spartan armor | 65% | 210 | 350 |
| Vibranium plate | 70% | 240 | 400 |
| Unobtanium plate | 80% | 320 | 520 |

- With Company R&D, each tier is researched after the one before it. Without it, all are for sale from day one; the price rises with the tier (pieces: 100 to 120). The same `Price` setting counts in both stores. Hold it and press **LMB** to put it on; the item goes and you wear it. One armor at a time: putting on another drops the old one at your feet, with its wear.
- It blocks hits that go through the game's `PlayerControllerB.DamagePlayer`: monsters, turrets, mines, other players. Not fall damage, drowning, choking or being left behind.
- Your HUD shows what you wear, under your health, in the game's terminal font: `STEEL PLATE 72%`.
- Dying drops your armor (with its wear) and pieces by your body. Being fired loses them, like the ship's other things.
- What everyone wears is kept in the host's save.
- **You see it on everyone.** Each tier and piece has its own model, drawn on the wearer's body and moving with it. In first person your own armor is only a shadow, like your suit.

### Pieces (worn alongside armor; they don't wear out)
| Piece | What it stops |
|---|---|
| Bracing harness | Knockback: Old Bird stomps, Sapsucker kicks, Feiopar pounces, mine blasts, the Kidnapper Fox's fling |
| Weighted boots | Being lifted or dragged: Tulip Snakes can't fly you up, the Kidnapper Fox's tongue can't pull you. Researched further with Company R&D (up to 3 levels), each level makes a Forest Keeper fumble one more grab at you each day: he goes through his whole grab with nobody in his hand. Without Company R&D, worn boots give one fumble a day |
| Gorget | Head grabs: a Snare Flea can't latch on |
| Web cutters | Bunker Spider webs: walking into one cuts it, and it doesn't slow or hold you |

### Wards (research only)
One Company R&D project per monster that kills in one go: Bracken, Masked, Jester, Eyeless dog, Old Bird, Earth Leviathan, Nutcracker, Maneater, Barber, Kidnapper Fox, Ghost Girl. Each level (up to 3 by default) makes that kind of monster fail to kill you once more each day, after which it can't kill you for a few seconds, so you can get away. By default wards only work while you wear armor. Without Company R&D there are no wards (they're research only): monsters kill as usual, and the log says so once.

## How it works
- **Items:** when the game's network starts (`GameNetworkManager.Start`, prefix), each armor item is a copy of a vanilla item (`NetworkPrefabs.CloneNetworkPrefab`): Metal sheet for armor, Steering wheel, Big bolt, Ring and Kitchen knife for the pieces, tinted. The copy's own behaviour is replaced by `ArmorItem` (a `PhysicsProp`), which saves its wear with the game.
- **Research and store:** with Company R&D (0.13.0 or newer, found in `Chainloader.PluginInfos`), through its API: `Api.AddItemGear` for armor and pieces (sold in CRD STORE once researched), `Api.AddLevels` for wards, `Api.GetLevel` to read levels. Only `CrdLink.cs` touches its types, in `NoInlining` methods called only when it's installed.
- **Without Company R&D:** each item is a LethalLib shop item (`Items.RegisterShopItem`, with an INFO page), so the game's own `BUY`, sales and dropship handle it. `Terminal.TextPostProcess` (postfix) moves their lines out of the store's item list into a `COMPANY ARMOR:` section right after it, armor by tier, then the pieces. With Store Sections 0.2.0+ (soft dependency, `StoreSectionsSupport.cs`, 0.3.2) that postfix stands aside: `Api.AddSection("ARMOR", "ARMOR", 150)` and `SetSection` for each item (Web cutters in `TOOLS`), the same sections Company R&D uses for them.
- **Who wears what:** the host decides every put-on (so two players can't put on the same item), keeps everyone's state by Steam id (player name on LAN) and saves it in the save file (`GameNetworkManager.SaveGameValues`, postfix; read back in `StartOfRound.Start`, postfix, where the message handlers are also registered, and taken off again in `StartOfRound.OnDestroy`, prefix). Each player's own game wears its armor down as hits land and tells the host. Messages use Netcode's named messages (no RPCs of our own). Dying (`PlayerControllerB.KillPlayer`, prefix and postfix on the dying player's computer) drops what was worn by the body. Being fired clears it: `GameNetworkManager.ResetSavedGameValues` (postfix, host) and `StartOfRound.ResetShip` (postfix, clients). Landing at the Company (`StartOfRound.OnShipLandedMiscEvents`, postfix, host) repairs worn armor by `RepairAtCompanyPercent`.
- **Blocking:** `PlayerControllerB.DamagePlayer` (prefix) lowers the damage on the hit player's own computer.
- **Pieces:** the harness puts back `externalForceAutoFade` after `RadMechAI.Stomp`, `GiantKiwiAI.AnimationEventB`, `PumaAI.OnCollideWithPlayer`, `Landmine.SpawnExplosion` and `BushWolfEnemy.Update`; the boots skip `FlowerSnakeEnemy.StartLiftingClungPlayer` for you (Tulip Snakes lift you through your jetpack controls, which you then never get) and put back `externalForces` after `BushWolfEnemy.Update`; the gorget skips `CentipedeAI.OnCollideWithPlayer` for you; the web cutters skip `SandSpiderWebTrap.OnTriggerStay` for you and call `SandSpiderAI.BreakWebServerRpc` once.
- **Wards:** every one-shot kill in v81 starts in the monster's `OnCollideWithPlayer` on the victim's own computer. A ward refuses it there: the request to start the kill (`FlowermanAI`, `MaskedPlayerEnemy` and `CaveDwellerAI.KillPlayerAnimationServerRpc`; `JesterAI` and `MouthDogAI.KillPlayerServerRpc`; `NutcrackerEnemyAI.LegKickPlayerServerRpc`; `RadMechAI.GrabPlayerServerRpc`), or for monsters that kill on the spot (`BushWolfEnemy`, `ClaySurgeonAI`, `DressGirlAI`, `SandWormAI`) the `PlayerControllerB.KillPlayer` call and their message showing the kill. Flags the monster set for the attempt are put back.
- **Looks:** the models are meshes and textures built into the DLL (`Assets/Pieces/*.mesh`, `*.png`; no asset bundle), made from the models in CREDITS.md with Blender (`tools/make_pieces.sh`, `tools/blender_export_mesh.py`). `Look.cs` builds them in the game and parents each to a bone of the player's `thisPlayerModel` skin, placed by `Assets/Pieces/fits.txt` (one line per part: bone, position, rotation and scale in that bone's frame, set by hand). `Dress.cs`: the host sends every player's tier and pieces (a named message, whenever they change and when someone joins); every game dresses the bodies it draws, twice a second if something changed. The parts copy the body's `shadowCastingMode`, so your own armor is a shadow only in first person, as the game does with the suit. No colliders: the parts can't be grabbed, scanned or hit. Memory (0.3.3): a look's 512 x 512 picture is decoded from the DLL the first time that look is drawn and kept as one shared material; its texture is uploaded and then made non-readable, so only the graphics copy remains (about 1.4 MB a look with mipmaps, where 0.3.2 held 2.8 MB). `CompressArmorTextures` (off by default, not yet compared in the game) also compresses it with `Texture2D.Compress` (about 0.35 MB). Meshes stay readable: Armor Tailor and the fitter read their vertices.
- **Forest Keeper fumble:** `ForestGiantAI.GrabPlayerServerRpc` (prefix) on the grabbed player's computer; the fumble (the `EatPlayer` animation trigger with the game's timing, nobody held) plays on every computer.

## Settings
Every number above (prices are read at start), each tier, piece and ward on or off, ward levels and safe seconds, the boots' levels, the HUD line (`ShowArmorOnHud`), whether armor is drawn on players (`ShowArmorOnPlayers`), how much of its durability worn armor gets back at the Company (`RepairAtCompanyPercent`, 100; the host's setting counts), and `CompressArmorTextures` (off; compressed look textures, read when a look is first drawn). With LethalConfig installed they show in its menu.

## For other mods
`Api.Dressed` (0.3.0) fires on every computer each time an armor or piece is drawn on a body, with its renderers, so look mods can swap their materials ([Armor Tailor](https://github.com/9-7-8/LC_ArmorTailor) does); `Api.LookIds`, `Api.LookMesh`, `Api.LookMaterial` and `Api.DressModel` give the models and put one piece on a menu preview model. `Api.LookPixels(id, out width, out height)` (0.3.3) gives a look's picture as pixels, decoded anew on each call. Since 0.3.3 the texture on `LookMaterial` is not readable, so read pixels with `LookPixels`, not `GetPixels32`; while Armor Tailor 0.1.1 or older is installed (it reads the texture) Company Armor keeps the textures readable and uncompressed, as before.
`CompanyArmorMod.Api`: the tiers, pieces and wards; what a player wears; events (put on, blocked, broken, a piece stopped something, a ward held); `AddTier` to add your own armor tier from your plugin's `Awake`. Best effort: documented, may change before 1.0.

## Testing
Debug builds carry a self-test (`SelfTest/`, never in a Release build; the packager decompiles the DLL and refuses test code). It runs in Modpack Builder's smoke test with the Core essentials and Blame Finder, on Experimentation.
- **Solo** (`--armor-test`): every item and Company R&D project, research, putting on and swapping armor, hits blocked and wear, fall damage not blocked, breaking, the four pieces, every ward against its monster (spawned and its touch called as the game would; a kill let through is caught and counted, so each check can fail), the Forest Keeper fumble, saving, the HUD line, armor drawn on your body (shadow only), the item's tips gone after putting it on, dying with armor on.
- **Solo without Company R&D** (same switch, a profile without it): one log warning; all twelve items in the game's store at their prices, rising by tier; the store page's own section, in order, below the game's items; INFO; BUY with the right charge, the dropship bringing it, putting the bought armor on and it blocking; wards at level 0 and a kill going through with armor on; the boots' one fumble.
- **LAN** (two copies of the game on one PC, `--mb-lan-host` / `--mb-lan-join`): the host puts on leather and hands the joiner Kevlar and Weighted boots; each side checks the other's armor is drawn on their body, the host's record follows the joiner's wear, and broken Kevlar comes off the joiner's body while the boots stay.

| Date | Run | Result |
|---|---|---|
| 2026-12-09 | 0.1.0 solo | 98 pass, 0 fail |
| 2026-12-09 | 0.1.0 two copies over LAN | 20 pass, 0 fail |
| 2026-12-09 | 0.2.0 solo without Company R&D (`MB-CAS` profile) | 31 pass, 0 fail |
| 2026-12-09 | 0.2.0 solo with Company R&D | 98 pass, 0 fail |

The LAN run wasn't repeated for 0.2.0: with Company R&D nothing on that path changed. Not yet: a human two-player game, or a LAN run without Company R&D.

<details><summary>Test runs</summary>

| Date | Run | Result |
|---|---|---|
| 2026-12-09 | Solo self-test (run 10) | 98 pass, 0 fail |
| 2026-12-09 | LAN, two copies | host 8 pass, joiner 12 pass, 0 fail; host and joiner agree on moon, seed and scrap (0 differences) |
| 2026-12-10 | 0.3.0 look API, through Armor Tailor's self-tests (solo with and without MoreCompany, LAN) | `Api.Dressed` on host and joiner, `DressModel` on both menu preview models, `LookMesh`/`LookMaterial` for all 11 drawn items: 27, 27 and 25 + 25 pass, 0 fail. Not rerun: Company Armor's own self-test (0.3.0 adds only the API and the preview-only boot placement) |

</details>

## License
Code: GPL-3.0, see LICENSE. Models: see CREDITS.md (CC BY 4.0, with the Microsoft and Wizards of the Coast notices).
