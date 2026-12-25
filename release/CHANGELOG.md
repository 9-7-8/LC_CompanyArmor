# Changelog

## 0.3.4
- Code clean-up; no change in behaviour.

## 0.3.3
- Less memory: each armor look's picture is now held once, on the graphics card, instead of twice (about 1.4 MB a look instead of 2.8 MB). Nothing looks different.
- New setting `CompressArmorTextures` (off): also compresses the pictures, to about 0.35 MB a look. Colours can band slightly on smooth shading, so compare before leaving it on. Restart after changing it.
- For look mods: `Api.LookPixels` gives a look's picture as pixels. The texture on `Api.LookMaterial` can no longer be read directly; with Armor Tailor 0.1.1 or older installed it still can, so that pairing keeps working, but update Armor Tailor to 0.1.2 to get the saving.

## 0.3.2
- With Store Sections (0.2.0 or newer) and without Company R&D, the armor and pieces in the game's store go in Store Sections' ARMOR section, just after the weapons (the same section Company R&D gives them), and Web cutters in TOOLS, instead of a COMPANY ARMOR heading of our own. Without Store Sections the store page is as before.

## 0.3.1
- Armor is repaired at the Company. When the ship lands there, the armor each player wears gets its durability back: all of it by default. Set how much with `RepairAtCompanyPercent` (0 to 100; 0 turns it off; the host's setting counts). Broken armor is gone and isn't brought back.
- With Company R&D 0.19.13 or newer, the armor you wear shows on its effects list on the left, with the share of each hit it blocks and how much it has left to block ("Leather armor: blocks 30%, 80/100 left"), and so does each piece you wear.

## 0.3.0
- For look mods such as Armor Tailor: `Api.Dressed` tells other mods each time armor is drawn on a body, with the renderers drawing it, and `Api.LookIds`, `LookMesh`, `LookMaterial` and `DressModel` let them read the armor's models and put a piece on a menu preview. No change in play.

## 0.2.0
- Company R&D is optional now. Without it, every armor tier and piece is in the game's store from the start, in a COMPANY ARMOR section of its own, at its price (higher for each tier); bought with BUY and brought by the dropship. Wards need Company R&D (they're research); Weighted boots alone make a Forest Keeper fumble once a day.

## 0.1.0
- First version: eight armor tiers (leather to unobtanium, Spartan armor among them), each drawn on the wearer's body, four pieces (Bracing harness, Weighted boots, Gorget, Web cutters), wards against eleven monsters' one-shot kills, all researched with Company R&D and sold in CRD STORE.
