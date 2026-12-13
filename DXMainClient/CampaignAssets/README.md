# War of Dawn campaign globe

`world.png` is the 4096 × 2048 equirectangular texture converted from the mod author's custom
`世界地图.png` export, created with [Historical MapChart](https://historicalmapchart.net/world-cold-war.html).
`countries.png` assigns the same coordinates to 174 areas for pointer picking and border
highlighting. The political boundaries use 31 December 1989 as a baseline. In the War of Dawn
setting, East and West Germany are merged into Germany with Berlin as its capital.

`country-ids.txt` lists the area IDs in atlas order, starting at 1. `countries.tsv` stores
area labels, capitals or administrative seats, and their coordinates in the same order.
Labels are available in English, Simplified Chinese and Traditional Chinese. Capital stars
stay visible on the globe. Hovering over a country reveals its capital name.

China's land and island shapes use region data derived from Tianditu, with coastal island
detail from the national 1:1,000,000 dataset. The maritime dashes are rendered over the ocean
as a separate layer. Taiwan, the Diaoyu Islands and the Spratly Islands share China's ID.
The display follows the Ministry of Natural Resources' public map specifications as a reference.
[Region data](https://github.com/JayMuShui/chinese-global-compliant-geodata/tree/3cf3485789876c37be6193bf2848cf9aaa40f758),
[public map specifications](https://ghzyj.gz.gov.cn/zwgk/newzcfg/ywly/content/post_9466245.html),
[Diaoyu Islands coordinates](https://www.mfa.gov.cn/diaoyudao/chn/xwdt/201209/t20120915_8523866.htm).

The China coastline detail is credited as `引自全国地理信息资源目录服务系统（www.webmap.cn）`.
Small-state outlines and city coordinates also draw on Natural Earth.
[GMT CN-border](https://docs.gmt-china.org/latest/dataset/CN-border/),
[Natural Earth](https://www.naturalearthdata.com/).

To regenerate the textures with Windows PowerShell, use the original 7752 × 3498 export
and the data files linked below. If the area IDs change, update the label rows to match.
[world-cold-war.svg](https://historicalmapchart.net/svg/world-cold-war.svg),
[chn-level-1.json](https://raw.githubusercontent.com/JayMuShui/chinese-global-compliant-geodata/3cf3485789876c37be6193bf2848cf9aaa40f758/src/geojson/countries/as/chn/global/chn-level-1.json),
[CN-border-L1.gmt](https://raw.githubusercontent.com/gmt-china/china-geospatial-data/main/CN-border-L1.gmt).

```powershell
powershell.exe -File Scripts/Convert-WoDCampaignGlobe.ps1 `
    -SourceMap 'C:\path\to\世界地图.png' `
    -HistoricalSvg 'C:\path\to\world-cold-war.svg' `
    -ChinaRegions 'C:\path\to\chn-level-1.json' `
    -ChinaIslandBorders 'C:\path\to\CN-border-L1.gmt'
```

Mission locations are keyed by `[Battles]` entry in `WoDCampaignLocations.cs`.
Regional briefings use a representative point. Yuri's Revenge missions with
`Enabled=False` can be previewed from the globe with gray markers. The uncharted
Pacific island uses an approximate position. The lunar mission uses an illustrative
marker on the separate Moon view, which restores the Earth camera when closed.

`moon.jpg` is the 2048 × 1024 lunar mosaic from NASA's Scientific Visualization Studio,
encoded as JPEG from the 2019 LROC TIFF. [CGI Moon Kit](https://svs.gsfc.nasa.gov/4720/).

The campaign speed dropdown reads and saves Phobos's
`[Phobos] CampaignDefaultGameSpeed` in `RA2MD.ini`. It converts the
GS0–GS6 setting to the spawner's delay index when launching a mission.

Antarctica uses the public-domain Natural Earth 1:50m coastline stored in
[WoDCampaignAntarctica.geojson](../../Scripts/WoDCampaignAntarctica.geojson).
After rebuilding the original map, run Scripts/Add-WoDCampaignAntarctica.py
with Pillow installed. Antarctica has no capital star or territorial claim divisions.
[Source dataset](https://github.com/nvkelso/natural-earth-vector/blob/master/geojson/ne_50m_admin_0_countries.geojson).
