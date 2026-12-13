"""Restore Antarctica after Convert-WoDCampaignGlobe.ps1. Requires Pillow."""
from pathlib import Path
import json
from PIL import Image, ImageDraw, ImageFilter


def main():
    scripts = Path(__file__).resolve().parent
    assets = scripts.parent / 'DXMainClient' / 'CampaignAssets'
    world = Image.open(assets / 'world.png').convert('RGBA')
    atlas = Image.open(assets / 'countries.png').convert('L')
    width, height = world.size
    assert atlas.size == world.size
    ids = (assets / 'country-ids.txt').read_text(encoding='utf-8-sig').splitlines()
    labels = (assets / 'countries.tsv').read_text(encoding='utf-8-sig').splitlines()
    assert len(ids) == len(labels)
    if 'Antarctica' not in ids:
        ids.append('Antarctica')
        labels.append('Antarctica\tAntarctica\t南极洲\t南極洲\t\t\t\t-90\t0')
    region = ids.index('Antarctica') + 1
    assert region < 254
    start = int(height * (90 + 60) / 180)
    scale = 4
    mask = Image.new('L', (width * scale, (height - start) * scale))
    draw = ImageDraw.Draw(mask)
    feature = json.loads((scripts / 'WoDCampaignAntarctica.geojson').read_text(encoding='utf8'))
    assert feature['geometry']['type'] == 'MultiPolygon'
    for polygon in feature['geometry']['coordinates']:
        for index, ring in enumerate(polygon):
            points = [((lon + 180) / 360 * width * scale,
                       ((90 - lat) / 180 * height - start) * scale) for lon, lat in ring]
            draw.polygon(points, fill=255 if index == 0 else 0)
    mask = mask.resize((width, height - start), Image.Resampling.LANCZOS)
    solid = mask.point(lambda value: 255 if value >= 128 else 0)
    interior = solid.filter(ImageFilter.MinFilter(3))
    ice = Image.new('RGBA', mask.size, (37, 63, 73, 255))
    ice.paste((221, 219, 209, 255), (0, 0, *mask.size), interior)
    ice.putalpha(mask)
    world.alpha_composite(ice, (0, start))
    band = atlas.crop((0, start, width, height))
    band.paste(region, (0, 0), solid)
    atlas.paste(band, (0, start))
    world.save(assets / 'world.png', optimize=True)
    atlas.save(assets / 'countries.png', optimize=True)
    (assets / 'country-ids.txt').write_text('\n'.join(ids) + '\n', encoding='utf8')
    (assets / 'countries.tsv').write_text('\n'.join(labels) + '\n', encoding='utf8')
    print('Antarctica atlas ID', region)


if __name__ == '__main__':
    main()
