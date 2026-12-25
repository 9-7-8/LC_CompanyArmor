# Company Armor

Armor you wear in Lethal Company (v81). Buy it, pick it up and put it on. It blocks part of every hit until it wears out, special pieces each stop one thing monsters do to you, and wards make a one-shot kill take more than one try.

## What you get

### Armor: eight tiers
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

- **Buy it from the store.** Every tier and piece is in the game's store from the start, in a `COMPANY ARMOR:` section (with [Store Sections](https://github.com/9-7-8/LC_StoreSections), its `ARMOR` section). With [Company R&D](https://github.com/9-7-8/company-rnd) the crew researches each tier at a robot, in order, and each player buys their own from `CRD STORE`.
- **Hold it and press LMB to put it on.** One armor at a time: putting on another drops the old one at your feet, with its wear.
- **It blocks hits from monsters, turrets, mines and other players.** Not fall damage, drowning, choking or being left behind.
- **Your HUD shows what you wear** under your health: `STEEL PLATE 72%`.
- **You see it on everyone.** Each tier and piece has its own model on the wearer's body.
- **Landing at the Company repairs the armor you wear.**
- Dying drops your armor (with its wear) and pieces by your body. Being fired loses them. What everyone wears is kept in the host's save.

### Pieces: worn alongside armor, and they don't wear out
| Piece | What it stops |
|---|---|
| Bracing harness | Knockback: Old Bird stomps, Sapsucker kicks, Feiopar pounces, mine blasts, the Kidnapper Fox's fling |
| Weighted boots | Being lifted or dragged: Tulip Snakes can't fly you up and the Kidnapper Fox's tongue can't pull you. A Forest Keeper fumbles one grab at you each day (up to three with Company R&D research) |
| Gorget | Head grabs: a Snare Flea can't latch on |
| Web cutters | Bunker Spider webs: walking into one cuts it, and it doesn't slow or hold you |

### Wards: with Company R&D only
One research project per monster that kills in one go: Bracken, Masked, Jester, Eyeless dog, Old Bird, Earth Leviathan, Nutcracker, Maneater, Barber, Kidnapper Fox, Ghost Girl. Each level (up to 3) makes that monster fail to kill you once more each day, and then it can't kill you for a few seconds, so you can get away. By default wards only work while you wear armor.

## What it needs
- Lethal Company v81 with BepInEx, and LethalLib.
- **Everyone in the lobby needs the mod.**
- [Company R&D](https://github.com/9-7-8/company-rnd) 0.13.0 or newer is optional. Either everyone has it or nobody does.
- Works with Store Sections, LethalConfig and [Armor Tailor](https://github.com/9-7-8/LC_ArmorTailor) (recolour your armor).

## Settings
Every number above is a setting: each tier's block, durability and price, each tier, piece and ward on or off, ward levels and safe seconds. Also the HUD line, whether armor is drawn on players, and how much the Company repairs (`RepairAtCompanyPercent`, 100). They are in the BepInEx config file, or in LethalConfig in game. Prices are read when the game starts.

## Install
Download the zip from [Releases](https://github.com/9-7-8/LC_CompanyArmor/releases) and import it into your mod manager, or unzip it into your profile folder.

## Known limits
- Without Company R&D there are no wards.
- The Gorget is worn under the helmet and has no model.
- In first person your own armor is only a shadow, like your suit.

## Testing
Tested with a built-in self-test: one player with and without Company R&D, and two copies of the game over LAN on one PC. Not yet played with a second player.

## Licence and credits
Code: GPL-3.0, see LICENSE. Models: see CREDITS.md (CC BY 4.0, with the Microsoft and Wizards of the Coast notices).

Armor models by Iam_thearchitect, count_zero, shaundrodgers, McCarthy3D, Mikesaz, Kaan Tezcan, Ghosttisti, buh and otosakanum2 (CC BY 4.0); full list and changes in [CREDITS.md](CREDITS.md). Spartan armor: Company Armor was created under Microsoft's "Game Content Usage Rules" using assets from Halo; it is not endorsed by or affiliated with Microsoft. Steel plate: unofficial Fan Content permitted under the Wizards of the Coast Fan Content Policy; not approved or endorsed by Wizards.

Developers: how it works, the patched game methods, the API and the test runs are in [DEVELOPERS.md](DEVELOPERS.md).
