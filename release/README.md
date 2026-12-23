# Company Armor

**Stop dying in one hit.** Buy real armor from the store (or research it with Company R&D), get your own, strap it on, and walk back out of the facility with the loot instead of leaving it next to your body.

Tired of a Bracken snapping your neck the second you turn around? A Jester popping and ending the run? A Forest Keeper scooping you up from behind? Company Armor gives you a way to fight back: armor that takes the sting out of every hit, special pieces that stop the things monsters do to you, and wards that make every one-shot kill need more than one try.

## Armor: eight tiers, from leather to unobtanium
Every tier is in the store from day one, in its own **COMPANY ARMOR** section (with Store Sections installed, its **ARMOR** section, Web cutters under TOOLS): `buy leather`, wait for the dropship, and press **LMB** to put it on. Better armor costs more.

![The COMPANY ARMOR section of the store](https://raw.githubusercontent.com/9-7-8/LC_CompanyArmor/main/docs/store-section.png)

Play with [Company R&D](https://github.com/9-7-8/company-rnd)? Then you research each tier at a robot instead and buy it from **CRD STORE**.

| Tier | Blocks of each hit |
|---|---|
| Leather armor | 20% |
| Kevlar vest | 30% |
| Aluminum plate | 40% |
| Steel plate | 50% |
| Heavy steel plate | 60% |
| Spartan armor | 65% |
| Vibranium plate | 70% |
| Unobtanium plate | 80% |

Armor wears down as it blocks, and your HUD shows how much is left (`STEEL PLATE 72%`). When you die it drops by your body, so the crew can carry it home. Worn armor weighs nothing.

**Your crew sees what you wear.** Every tier and piece has its own model on your body, from a brown leather vest to Spartan plate, so you can tell at a glance who's geared up to go first.

## Pieces: specialise against the monster that keeps killing you
- **Bracing harness:** no more being thrown around by Old Bird stomps, Sapsucker kicks, Feiopar pounces or mine blasts.
- **Weighted boots:** Tulip Snakes can't fly you away and the Kidnapper Fox can't drag you off. A Forest Keeper fumbles his grab once a day (more with Company R&D upgrades): he goes through the whole animation with nobody in his hand while you run.
- **Gorget:** Snare Fleas can't latch onto your head.
- **Web cutters:** walk straight through Bunker Spider webs, cutting them as you go.

## Wards: every one-shot kill takes another try (with Company R&D)
Research a ward against the Bracken, Masked, Jester, Eyeless dog, Old Bird, Earth Leviathan, Nutcracker, Maneater, Barber, Kidnapper Fox or Ghost Girl. Each level lets you survive that monster's kill once more each day, with a few seconds to get away. Wards work while you wear armor.

## Everything is a setting
Every tier's protection, durability and price, each piece and ward on or off, ward levels and safe seconds. With LethalConfig, all of it is in the in-game menu.

## Needs
- LethalLib
- Optional: [Company R&D](https://github.com/9-7-8/company-rnd) 0.13.0 or newer, for research and wards
- Everyone in the lobby needs the mod.

## For mod makers
A public API (`CompanyArmorMod.Api`): what players wear, events when armor blocks or breaks or a ward holds, and `AddTier` to add your own armor.

## Testing
Tested with a built-in self-test, solo and with two copies of the game over LAN (each player sees the other's armor; wear and breaking stay in step). Not played by two people yet: please report anything odd on GitHub.

<details><summary>Test runs</summary>

| Date | Run | Result |
|---|---|---|
| 2026-12-09 | Solo self-test | 98 pass, 0 fail |
| 2026-12-09 | Two copies over LAN | 20 pass, 0 fail |
| 2026-12-09 | 0.2.0 solo self-test without Company R&D | 31 pass, 0 fail |
| 2026-12-09 | 0.2.0 solo self-test with Company R&D | 98 pass, 0 fail |

</details>

## Credits
Armor models by Iam_thearchitect, count_zero, shaundrodgers, McCarthy3D, Mikesaz, Kaan Tezcan, Ghosttisti, buh and otosakanum2 (CC BY 4.0); full list and changes in CREDITS.md. Spartan armor: Company Armor was created under Microsoft's "Game Content Usage Rules" using assets from Halo; it is not endorsed by or affiliated with Microsoft. Steel plate: unofficial Fan Content permitted under the Wizards of the Coast Fan Content Policy; not approved or endorsed by Wizards.
