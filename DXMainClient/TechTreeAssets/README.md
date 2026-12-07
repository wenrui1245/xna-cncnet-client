# War of Dawn tech tree

The catalog covers the nine subfactions from the standard lobby and reserves
an empty slot for the Four-leaf Clover Legion. It follows the
mod's included rules and inherited sections for production, house restrictions,
prerequisites, construction variants, licenses, protocol conditions and stolen
technology. Tech tiers come from tech-building descriptions and progression.
The registration workbook is a reference for names and the late electromagnetic
branch. The client uses the INI TechLevel only to filter unavailable entries.

The default overview arranges faction-wide or subfaction entries by category.
The defense section uses the game's Combat construction tab. Exclusive entries
show their country flags. The unlock view retains the tech-tier and source filters.

Construction yards are treated as starting infrastructure when resolving
dependencies and are omitted from the view. Protocol choices come from
`ProtocolTypes` and their availability weapons. Superweapons show the player
abilities available with the standard rules and all superweapon options enabled.
[Ares availability rules](https://ares-developers.github.io/Ares-docs/new/superweapons/availability.html).

The cameo atlas uses the art references from `expandmd10.mix`, with the other
mod archives as fallbacks. The playable faction emblems come from `曙光之战宣传图.png`.
The Clover Legion emblem uses the supplied transparent `clover-insignia.png`.
Country flags are cropped from the load screens named by each country's
`File.LoadScreen` setting.

Regenerate the three resources on Windows with Python and Pillow.

```powershell
python Scripts/Build-WoDTechTree.py 'D:\path\to\mod' 'C:\path\to\曙光之战注册名词典.xlsx' 'D:\path\to\曙光之战宣传图.png'
```
