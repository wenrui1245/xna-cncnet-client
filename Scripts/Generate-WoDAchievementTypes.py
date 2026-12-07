"""Extract achievement classification labels from the mod's own descriptions."""
import argparse
import json
from pathlib import Path
import re


def generate(mod, output):
    entries = {}
    key = ""
    for line in (mod / "stringtable01.llf").read_text(encoding="utf-8-sig").splitlines():
        match = re.match(r"^(\S+):\s*(.*)$", line)
        if match:
            key = match[1]
            entries[key] = match[2]
        elif key:
            entries[key] += "\n" + line
    heroes, tanks = [], []
    for label, value in entries.items():
        if not label.lower().startswith("description:"):
            continue
        role = next((line.strip() for line in value.splitlines() if "【单位类型】" in line), "")
        if "英雄单位" in role and label.split(":", 1)[1].upper() != "TIANY2":
            heroes.append(label)
        if "坦克" in role and "反坦克单位" not in role:
            tanks.append(label)
    result = {
        "HeroTypes": ["TANY", "BORIS", "YURIX", "TIANY", "YING", "CHITZ", "KINGS", "Rainear", "CASILIO", "OGQW", "MKX"],
        "HeroDescriptions": sorted(heroes), "TankDescriptions": sorted(tanks),
        "TankTypes": ["MTNK", "HTNK", "LTNK", "TNKD", "TTNK", "MIND", "ROBO", "YTNK", "APOC", "BFRT"],
        "ExcludedHeroes": ["TIANY2"], "TanyaTypes": ["TANY"], "RedVanguardTypes": ["MERCR"],
        "BruteTypes": ["BRUTE"], "SovietWarFactories": ["NAWEAP"], "MindCountries": ["YuriMind"],
        "ChinaCountries": ["China"], "OverloadTypes": ["MIND"], "OverheatTypes": ["YTNK2"],
        "OverheatWarheads": ["GaCostBloodWH"], "OilTypes": ["CAOILD"], "DroneTypes": ["DRON", "DRON2"],
        "GhostTypes": ["GHST"], "GhostAnimations": ["GHOSTA"],
        "SoulCitizenTypes": ["CIVY1", "CIVY2", "CIVY3", "CIVY4", "CIVY5"],
        "NuclearUpgradeTypes": ["NAMISL2"], "DesolatorTypes": ["DESO"],
        "LabTypes": ["GATECH", "NATECH", "YATECH", "YBLAB", "CNTECH"],
        "PowerCountries": ["Americans", "British", "China", "Russians"], "PacificCountries": ["Alliance"],
    }
    output.parent.mkdir(parents=True, exist_ok=True)
    output.write_text(json.dumps(result, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("mod", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    generate(args.mod, args.output)
