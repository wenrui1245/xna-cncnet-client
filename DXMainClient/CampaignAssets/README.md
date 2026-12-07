# War of Dawn campaign globe

`world.png` is the 4096 × 2048 equirectangular texture converted from the mod author's custom
`世界地图.png` export. The source map was created with [Historical MapChart](https://historicalmapchart.net/world-cold-war.html).
The conversion retains its colors, boundaries and stripes. The export's legend
and attribution sit outside the globe texture.

To regenerate the texture from the same map export, run
`powershell.exe -File Scripts/Convert-WoDCampaignGlobe.ps1 -SourceMap <path>`.
The projection is calibrated to the original 7752 × 3498 export.

Mission coordinates are keyed by `[Battles]` entry in `WoDCampaignLocations.cs`.
The mission briefing supplies the place name. A briefing that names only a region
uses a representative point. Unspecified and off-world locations have no pin.

The campaign speed dropdown reads and saves Phobos's
`[Phobos] CampaignDefaultGameSpeed` in `RA2MD.ini`. It converts the
GS0–GS6 setting to the spawner's delay index when launching a mission.
