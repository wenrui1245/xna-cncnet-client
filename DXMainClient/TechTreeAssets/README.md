# War of Dawn tech tree

The catalog covers the nine subfactions from the standard lobby. It follows the
mod's included rules and inherited sections for production, house restrictions,
prerequisites, construction variants, licenses, protocol conditions and stolen
technology. Tech tiers come from tech-building descriptions and progression.
The registration workbook is a reference for names and the late electromagnetic
branch. The client uses the INI TechLevel only to filter unavailable entries.

The cameo atlas uses the art references from `expandmd10.mix`, with the other
mod archives as fallbacks. The faction emblems come from `曙光之战宣传图.png`.
Country flags are cropped from the load screens named by each country's
`File.LoadScreen` setting.

Regenerate the three resources on Windows with Python and Pillow.

```powershell
python Scripts/Build-WoDTechTree.py 'D:\path\to\mod' 'C:\path\to\曙光之战注册名词典.xlsx' 'D:\path\to\曙光之战宣传图.png'
```
