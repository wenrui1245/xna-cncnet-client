"""Build the War of Dawn tech tree catalog and art atlas from a local mod installation."""

import argparse
import ctypes
import io
import json
import mmap
import re
import struct
import zlib
from collections import defaultdict
from contextlib import ExitStack
from functools import lru_cache
from pathlib import Path
from xml.etree import ElementTree
from zipfile import ZipFile

from PIL import Image, ImageDraw, ImageOps


FACTIONS = (
    ("GDI", ["Allied Forces", "同盟国联军", "同盟國聯軍"], "GACNST",
     (("AMERICANS", "America"), ("ALLIANCE", "Pacific Island Chain"), ("BRITISH", "Europa Joint Council"))),
    ("NOD", ["Soviet Union", "苏维埃联盟", "蘇維埃聯盟"], "NACNST",
     (("CONFEDERATION", "Atlas Confederation"), ("RUSSIANS", "Soviet Russia"), ("CHINA", "Eastern United Front"))),
    ("THIRDSIDE", ["Erebus", "厄瑞玻斯", "厄瑞玻斯"], "YACNST",
     (("YURIMIND", "Psionic Mandate"), ("YURIGEN", "Chaos Legion"), ("YURIVIRUS", "Ares Order"))),
)
CATEGORIES = {"BUILDINGTYPES": "Building", "INFANTRYTYPES": "Infantry",
              "VEHICLETYPES": "Vehicle", "AIRCRAFTTYPES": "Aircraft"}
STOLEN_LABS = ("GATECH", "NATECH", "YATECH")
LICENSES = {"GATECHUP": "TECHUP1", "GATECHUP2": "TECHUP2"}
PROTOCOL_IDS = {"WOD.PROTOCOL.RESOURCEDEVELOPMENT": "RESD",
                "WOD.PROTOCOL.CRYFOTREES": "DATOUUPJZ",
                "WOD.PROTOCOL.BALLISTICDETECTION": "TIMES"}
PROTOCOL_MILESTONES = {"T1XY": 1, "T2XY": 2}
PROTOCOL_COOLDOWNS = {"BZJZ", "BZJZ2"}
CONSTRUCTION_YARDS = {base for _, _, base, _ in FACTIONS}
# These entries currently lack an English string in the mod's language table.
ENGLISH_NAME_FALLBACKS = {"NAMISL2": "Nuclear Silo Upgrade: ICBM"}
OPENING_PROTOCOL_EFFECTS = {
    "RESD": [
        "One of the three opening Allied protocols. Provides funds and unlocks the Ore Generator.",
        "盟军初始三项协议之一。提供资金并解锁矿石产生器。",
        "盟軍初始三項協議之一。提供資金並解鎖礦石產生器。",
    ],
}
FLAG_CROPS = {
    "AMERICANS": (266, 61, 420, 137), "ALLIANCE": (266, 61, 420, 137), "BRITISH": (266, 60, 420, 136),
    "CONFEDERATION": (266, 62, 420, 136), "RUSSIANS": (266, 62, 420, 136), "CHINA": (266, 62, 420, 136),
    "YURIMIND": (266, 62, 420, 137), "YURIGEN": (266, 62, 420, 137), "YURIVIRUS": (266, 62, 420, 137),
}

# Outlines of the three emblems in the author's poster, measured on a 1000-pixel-wide preview.
LOGO_OUTLINES = (
    ((15, 355), (54, 366), (98, 373), (129, 368), (144, 355), (161, 368), (177, 375),
     (229, 370), (288, 358), (283, 390), (268, 408), (233, 421), (191, 438), (183, 461),
     (155, 531), (143, 530), (110, 460), (106, 441), (69, 430), (30, 414), (18, 405), (12, 380)),
    ((401, 351), (418, 374), (434, 382), (450, 393), (461, 414), (483, 421), (473, 435),
     (481, 472), (465, 494), (468, 531), (436, 517), (411, 532), (380, 515), (333, 535),
     (339, 494), (317, 459), (322, 427), (308, 410), (301, 389), (342, 388), (360, 365), (391, 370)),
    ((535, 380), (570, 365), (605, 355), (639, 346), (666, 342), (681, 350), (690, 369),
     (681, 394), (650, 423), (629, 456), (615, 489), (618, 516), (607, 528), (584, 528),
     (572, 513), (566, 478), (551, 443), (532, 393)),
)


def read_text(path):
    try:
        return path.read_text(encoding="utf-8-sig")
    except UnicodeError:
        return path.read_text(encoding="gb18030")


def csv(value):
    return [part.strip().upper() for part in value.split(",")
            if part.strip().upper() not in ("", "NONE", "<NONE>")]


def load_ini(root, filename):
    sections = defaultdict(dict)
    seen = set()

    def read_file(path):
        path = path.resolve(strict=True)
        if path in seen:
            return
        seen.add(path)
        local = defaultdict(dict)
        active = None
        for line in read_text(path).splitlines():
            line, _, comment = line.partition(";")
            line = line.strip()
            header = re.match(r"^\[([^\]]+)\](?::\[([^\]]+)\])?", line)
            if header:
                active = local[header[1].upper()]
                if header[2]:
                    active["$INHERITS"] = header[2].upper()
                if re.fullmatch(r"[\u3400-\u9fff]{2,20}", comment.strip()):
                    active["$NAME"] = comment.strip()
            elif active is not None and "=" in line:
                key, value = line.split("=", 1)
                active[key.strip().upper()] = value.strip()
        for section, fields in local.items():
            sections[section].update(fields)
        for include in local.get("$INCLUDE", {}).values():
            read_file(root / include)

    @lru_cache(maxsize=None)
    def resolve(section):
        fields = sections.get(section, {})
        base = {}
        for parent in reversed(csv(fields.get("$INHERITS", ""))):
            base.update(resolve(parent))
        return base | fields

    read_file(root / filename)
    return {section: resolve(section) for section in sections}


def read_workbook(path):
    entries = {}
    with ZipFile(path) as book:
        strings = ["".join(node.text or "" for node in row.findall(".//{*}t"))
                   for row in ElementTree.fromstring(book.read("xl/sharedStrings.xml"))]
        targets = {row.get("Id"): row.get("Target") for row in
                   ElementTree.fromstring(book.read("xl/_rels/workbook.xml.rels"))}
        for sheet in ElementTree.fromstring(book.read("xl/workbook.xml")).findall(".//{*}sheet"):
            rel = next(value for name, value in sheet.attrib.items() if name.endswith("}id"))
            target = targets[rel]
            member = target.lstrip("/") if target.startswith("/") else "xl/" + target
            rows = ElementTree.fromstring(book.read(member)).findall(".//{*}row")
            for row in rows[1:]:
                cells = {}
                for cell in row.findall("{*}c"):
                    value = cell.findtext("{*}v")
                    if value is not None:
                        cells[cell.get("r").rstrip("0123456789")] = strings[int(value)] if cell.get("t") == "s" else value
                if sheet.get("name").endswith(("建筑", "步兵", "载具", "飞行器")) and cells.get("A") and cells.get("B") and cells.get("C"):
                    entries[cells["B"].strip().upper()] = (cells["A"].strip(), cells["C"].strip())
    return entries


def strings(path):
    values = {}
    key = ""
    for line in read_text(path).splitlines():
        entry = re.match(r"^([^\s:]+(?::[^\s:]+)*):\s(.*)$", line)
        if entry:
            key = entry[1].upper()
            values[key] = entry[2].strip()
        elif line.startswith(" ") and key.startswith("DESCRIPTION:"):
            values[key] += "\n" + line.strip()
    return values


def read_csf(path):
    data = path.read_bytes()
    if data[:4] != b" FSC":
        raise ValueError(f"Invalid string table: {path}")
    count = struct.unpack_from("<I", data, 8)[0]
    offset = 24
    values = {}
    for _ in range(count):
        kind, count_strings, length = struct.unpack_from("<4sII", data, offset)
        if kind != b" LBL":
            raise ValueError(f"Invalid label in {path}")
        offset += 12
        label = data[offset:offset + length].decode("ascii").upper()
        offset += length
        for _ in range(count_strings):
            kind, length = struct.unpack_from("<4sI", data, offset)
            offset += 8
            values[label] = bytes(value ^ 255 for value in data[offset:offset + length * 2]).decode("utf-16le")
            offset += length * 2
            if kind == b"WRTS":
                offset += 4 + struct.unpack_from("<I", data, offset)[0]
    return values


def traditional(value):
    buffer = ctypes.create_unicode_buffer(len(value) * 2 + 1)
    count = ctypes.windll.kernel32.LCMapStringEx("zh-CN", 0x04000000, value, len(value),
                                                buffer, len(buffer), None, None, 0)
    return buffer.value if count else value


def mix_id(name):
    raw = name.replace("/", "\\").upper().encode("ascii")
    trailing = len(raw) % 4
    if trailing:
        raw += bytes([trailing]) + bytes([raw[-trailing]]) * (3 - trailing)
    return zlib.crc32(raw)


class Cameos:
    def __init__(self, root, stack):
        self.archives = []
        # The mod's MIX headers are unencrypted. Index the files without copying their contents.
        for filename in ("expandmd10.mix", "expandmd50.mix", "expandmd25.mix"):
            path = root / filename
            if not path.exists():
                continue
            file = stack.enter_context(path.open("rb"))
            data = stack.enter_context(mmap.mmap(file.fileno(), 0, access=mmap.ACCESS_READ))
            flags, count, _ = struct.unpack_from("<IHI", data)
            if flags & 0x20000:
                continue
            end = 10 + 12 * count
            entries = {key: (end + offset, length)
                       for key, offset, length in struct.iter_unpack("<III", data[10:end])}
            self.archives.append((data, entries))
        if not self.archives:
            raise ValueError("No readable mod cameo archive found")

    def read(self, filename):
        key = mix_id(filename)
        for data, entries in self.archives:
            if key in entries:
                offset, length = entries[key]
                return data[offset:offset + length]
        return None

    def image(self, fields, fallback):
        for filename in dict.fromkeys((fields.get("CAMEOPCX", ""), fallback + "ICON.PCX")):
            if not filename.lower().endswith(".pcx"):
                continue
            data = self.read(filename)
            if data:
                with Image.open(io.BytesIO(data)) as icon:
                    return icon.convert("RGBA")
        return None


class Atlas:
    def __init__(self, width, height, columns):
        self.size = width, height
        self.columns = columns
        self.images = []

    def add(self, image):
        if image is None:
            return -1
        index = len(self.images)
        frame = Image.new("RGBA", self.size)
        if image.width > frame.width or image.height > frame.height:
            image = ImageOps.contain(image, frame.size, Image.Resampling.LANCZOS)
        frame.alpha_composite(image, ((frame.width - image.width) // 2, (frame.height - image.height) // 2))
        self.images.append(frame)
        return index

    def save(self, path):
        columns = self.columns
        rows = (len(self.images) + columns - 1) // columns
        width, height = self.size
        image = Image.new("RGBA", (columns * width, rows * height))
        for i, tile in enumerate(self.images):
            image.paste(tile, (i % columns * width, i // columns * height))
        image.save(path, optimize=True)


class Catalog:
    def __init__(self, root, workbook, cameos, atlas, identities):
        self.root = root
        self.rules = load_ini(root, "rulesmd.ini")
        self.art = load_ini(root, "artmd.ini")
        self.categories = {code.upper(): category for section, category in CATEGORIES.items()
                           for code in self.rules[section].values()}
        protocol_sections = [value.upper() for value in self.rules.get("PROTOCOLTYPES", {}).values()]
        self.protocols = {PROTOCOL_IDS.get(section, section): self.rules[section] for section in protocol_sections}
        self.protocol_availability = {code: self.rules.get(fields.get("PROTOCOL.AVAILABILITY.SUPERWEAPON", "").upper(), {})
                                      for code, fields in self.protocols.items()}
        self.superweapons = {value.upper() for value in self.rules["SUPERWEAPONTYPES"].values()}
        self.protocol_tiers = {
            code: 1 + max((PROTOCOL_MILESTONES.get(atom, 0) for atom in csv(fields.get("SW.AUXBUILDINGS", ""))), default=0)
            for code, fields in self.protocol_availability.items()
        }
        self.languages = [strings(root / "Resources" / "Translations" / language / "stringtable01.llf")
                          for language in ("en", "zh-Hans", "zh-hant")]
        self.csf = read_csf(root / "ra2md.csf")
        self.dictionary = read_workbook(workbook)
        self.cameos = cameos
        self.atlas = atlas
        self.identities = identities
        self.objects = {}
        self.missing_icons = set()
        self.generics = {group: csv(value) for group, value in self.rules["GENERICPREREQUISITES"].items()}
        for group in ("POWER", "FACTORY", "BARRACKS", "RADAR", "TECH", "PROC"):
            self.generics[group] = csv(self.rules["GENERAL"]["PREREQUISITE" + group])
        self.generics["PROC"] += csv(self.rules["GENERAL"].get("PREREQUISITEPROCALTERNATE", ""))
        self.forms = defaultdict(set)
        for code, fields in self.rules.items():
            for key in ("PLACEBUILDING.ONLAND", "PLACEBUILDING.ONWATER"):
                self.forms[code].update(csv(fields.get(key, "")))
        self.tech_gates = {}
        for code, category in self.categories.items():
            if category == "Building":
                fields = self.rules.get(code, {})
                key = fields.get("UIDESCRIPTION", "Description:" + code).upper()
                description = self.languages[1].get(key, "")
                if match := re.search(r"解锁[^\n]{0,10}T([123])(?:科技|单位)", description):
                    self.tech_gates[code] = int(match[1])
        self.tech_gates.update({"GATECHUP": 2, "GATECHUP2": 3, "CAEMPT": 2})
        # The electric route lacks a T3 lab. Keep the dictionary's explicit late electric units in T3.
        self.electric_late = {code for code, (_, tier) in self.dictionary.items()
                              if tier == "T3" and "CAEMPT" in csv(self.rules.get(code, {}).get("PREREQUISITE", ""))}
        self.tech_gates.update({code: 3 for code in self.electric_late if self.categories[code] == "Building"})

    def names(self, code, fields):
        key = fields.get("UINAME", "Name:" + code).upper()
        keys = (key, "NAME:" + code)
        variants = [next((table[k].splitlines()[0].strip() for k in keys if table.get(k)), "")
                    for table in self.languages]
        reference = self.dictionary.get(code, (None, None))[0]
        english = variants[0] or ENGLISH_NAME_FALLBACKS.get(code) or fields.get("NAME") or reference or code
        csf_name = next((self.csf[k].strip().splitlines()[0].strip() for k in keys if self.csf.get(k, "").strip()), "")
        simplified = variants[1] or csf_name or reference or fields.get("$NAME") or english
        return [english, simplified, variants[2] or traditional(simplified)]

    def descriptions(self, code, fields):
        keys = (fields.get("UIDESCRIPTION", "").upper(), "DESCRIPTION:" + code)

        def lookup(table):
            return next((table[key].strip() for key in keys if table.get(key, "").strip()), "")

        descriptions = [lookup(table) for table in self.languages]
        descriptions[1] = descriptions[1] or lookup(self.csf)
        descriptions[2] = descriptions[2] or traditional(descriptions[1])
        return descriptions

    def production(self, fields, category):
        if category in ("Protocol", "License", "Superweapon"):
            return None

        general = self.rules["GENERAL"]
        cost = int(float(fields.get("COST", "0")))
        has_power = category == "Building" or general.get("UNITPOWERDRAIN", "no").lower() in ("yes", "true", "1")
        power = int(fields.get("POWER", "0")) if has_power else 0
        # Match the tooltip's base time at full power with a single factory.
        frames = int(cost * float(general["BUILDSPEED"]) * (900 / 1000))
        frames = int(frames * float(fields.get("BUILDTIMEMULTIPLIER", "1")))
        if category == "Building" and fields.get("WALL", "no").lower() in ("yes", "true", "1"):
            frames = int(frames * float(general.get("WALLBUILDSPEEDCOEFFICIENT", "0.5")))
        return {"Cost": cost, "Power": power, "BuildFrames": max(54, frames)}

    def object(self, code):
        if code in self.objects:
            return
        if code in LICENSES:
            fields = self.rules[LICENSES[code]]
            artwork = {"CAMEOPCX": fields["SIDEBARPCX"]}
            category = "License"
        elif code in self.protocols:
            fields = self.protocols[code]
            artwork = {"CAMEOPCX": fields["ICON"]}
            category = "Protocol"
        elif code in self.superweapons:
            fields = self.rules[code]
            artwork = {"CAMEOPCX": fields.get("SIDEBARPCX", "")}
            category = "Superweapon"
        else:
            fields = self.rules[code]
            artwork = self.art.get(fields.get("IMAGE", code).upper(), self.art.get(code, {}))
            category = self.categories[code]
            if category == "Vehicle":
                if fields.get("NAVAL", "").lower() == "yes":
                    category = "Naval"
                elif set(csv(fields.get("PREREQUISITE", ""))) & {"GAAIRC", "NAAIRB", "YAAIRF", "JICHANG"}:
                    category = "Aircraft"
        icon = self.cameos.image(artwork, code)
        if icon is None:
            for parent in csv(fields.get("$INHERITS", "")):
                icon = self.cameos.image(self.art.get(parent, {}), parent)
                if icon:
                    break
        if icon is None and code not in LICENSES:
            self.missing_icons.add(code)
        self.objects[code] = {"Names": self.names(code, fields), "Category": category, "Icon": self.atlas.add(icon)}
        descriptions = self.descriptions(code, fields)
        if any(descriptions):
            self.objects[code]["Description"] = descriptions
        if production := self.production(fields, category):
            self.objects[code]["Production"] = production
        if category == "Building" and fields.get("BUILDCAT", "").lower() == "combat":
            self.objects[code]["IsDefense"] = True
        if code in OPENING_PROTOCOL_EFFECTS:
            self.objects[code]["ProtocolEffect"] = OPENING_PROTOCOL_EFFECTS[code]
        elif category == "Protocol":
            key = fields.get("UIDESCRIPTION", "").upper()
            descriptions = [self.protocol_effect(table.get(key, "")) for table in self.languages]
            descriptions[1] = descriptions[1] or self.protocol_effect(self.csf.get(key, ""))
            descriptions[2] = descriptions[2] or traditional(descriptions[1])
            if descriptions[1]:
                self.objects[code]["ProtocolEffect"] = descriptions

    @staticmethod
    def protocol_effect(description):
        lines = [line.strip() for line in description.splitlines() if line.strip()]
        for index, line in enumerate(lines):
            if match := re.match(r"^(?:协议效果|協議效果|效|Effect|Protocol Effect)\s*[:：]\s*(.*)$", line, re.I):
                return " ".join(part for part in [match[1], *lines[index + 1:]] if part)
        return " ".join(line for line in lines if "专属协议" not in line and not line.startswith(("类型", "Type:")))

    def can_own(self, code, country, faction):
        fields = self.rules.get(code, {})
        tech = fields.get("TECHLEVEL", "-1")
        if not tech.lstrip("-").isdigit() or not 0 <= int(tech) <= 10:
            return False
        member = {country, faction}
        required = set(csv(fields.get("REQUIREDHOUSES", "")))
        forbidden = set(csv(fields.get("FORBIDDENHOUSES", ""))) | set(csv(fields.get("FACTORYOWNERS.FORBIDDEN", "")))
        return bool(set(csv(fields.get("OWNER", ""))) & member and
                    (not required or required & member) and not forbidden & member)

    def options(self, atom, available):
        options = [atom] if atom in available else []
        for value in self.generics.get(atom, []):
            options.extend(self.options(value, available))
        return list(dict.fromkeys(options))

    def requirements(self, code, available):
        fields = self.rules[code]
        prerequisites = [self.options(atom, available) for atom in csv(fields.get("PREREQUISITE", ""))]
        return prerequisites if all(prerequisites) else None

    def stolen_labs(self, code):
        fields = self.rules[code]
        kinds = [int(value) for value in csv(fields.get("PREREQUISITE.STOLENTECHS", "")) if value.isdigit()]
        for i, faction in enumerate(("ALLIED", "SOVIET", "THIRD")):
            if fields.get("REQUIRESSTOLEN" + faction + "TECH", "").lower() == "yes":
                kinds.append(i)
        return list(dict.fromkeys(STOLEN_LABS[i] for i in kinds if i < len(STOLEN_LABS)))

    def countries_protocols(self, country):
        return {code: fields for code, fields in self.protocols.items()
                if country in csv(fields.get("PROTOCOL.COUNTRIES", country))}

    def protocol_grants(self, protocols):
        grants = defaultdict(list)
        for code, fields in protocols.items():
            for effect in csv(fields.get("PROTOCOL.EFFECTS", "")):
                properties = self.rules[effect]
                target = properties.get("PROTOCOL.TARGET", "").upper()
                if target and properties.get("PROTOCOL.EFFECT", "").lower() in ("limbobuilding", "building"):
                    if code not in grants[target]:
                        grants[target].append(code)
        return grants

    def append_entry(self, entries, code, stage, sources, requirements, blockers=(), stolen=(), granted_by=()):
        # Placement variants can resolve to the same prerequisite after the displayed IDs are mapped.
        grouped = {}
        for group in requirements:
            if group:
                grouped.setdefault(frozenset(group), group)
        requirements = list(grouped.values())
        for obj in sorted({code, *sources, *blockers, *stolen, *granted_by,
                           *(item for group in requirements for item in group)}):
            self.object(obj)
        entry = {"Id": code, "Tier": stage, "Sources": list(dict.fromkeys(sources)),
                 "Needs": requirements, "Blocks": list(dict.fromkeys(blockers)), "Stolen": list(stolen)}
        if granted_by:
            entry["GrantedBy"] = list(granted_by)
        entries.append(entry)

    def weapon_entries(self, entries, country, faction, available, tiers, visible):
        providers = defaultdict(list)
        for building in sorted(available):
            if self.categories.get(building) == "Building":
                for key in ("SUPERWEAPON", "SUPERWEAPON2", "SUPERWEAPONS"):
                    for weapon in csv(self.rules[building].get(key, "")):
                        if building not in providers[weapon]:
                            providers[weapon].append(building)

        for code in sorted(self.superweapons):
            fields = self.rules.get(code, {})
            if not fields.get("UINAME") or not fields.get("SIDEBARPCX"):
                continue
            if any(fields.get(flag, "").lower() in ("no", "false", "0")
                   for flag in ("SW.ALLOWPLAYER", "SW.SHOWCAMEO")):
                continue
            members = {country, faction}
            required = set(csv(fields.get("SW.REQUIREDHOUSES", "")))
            forbidden = set(csv(fields.get("SW.FORBIDDENHOUSES", "")))
            if (required and not members & required) or members & forbidden:
                continue
            tech_level = fields.get("SW.TECHLEVEL", "0")
            if tech_level.isdigit() and int(tech_level) > 10:
                continue
            always = fields.get("SW.ALWAYSGRANTED", "").lower() in ("yes", "true", "1")
            buildings = providers[code]
            if not buildings and not always:
                continue
            aux = csv(fields.get("SW.AUXBUILDINGS", fields.get("AUXBUILDING", "")))
            aux_technos = csv(fields.get("SW.AUXTECHNOS", ""))
            aux_available = [code for code in aux if code in available]
            technos_available = [code for code in aux_technos if code in tiers]
            if (aux and not aux_available) or (aux_technos and not technos_available):
                continue
            prereq_groups = [group for group in ([] if always else [buildings]) + [aux_available, technos_available] if group]
            requirements = [visible(group) for group in prereq_groups]
            requirements = [list(group) for group in dict.fromkeys(tuple(group) for group in requirements) if group]
            sources = [obj for group in requirements for obj in group]
            blockers = visible([obj for obj in csv(fields.get("SW.NEGBUILDINGS", "")) if obj in available] +
                               [obj for obj in csv(fields.get("SW.NEGTECHNOS", "")) if obj in tiers])
            stage = max((min(tiers[value] for value in group) for group in prereq_groups), default=1)
            if code in LICENSES.values():
                # These two superweapons are the purchasable licenses already shown in the tree.
                continue
            self.append_entry(entries, code, stage, sources, requirements, blockers)

    def roster(self, country, faction, base):
        candidates = {code for code in self.categories if self.can_own(code, country, faction)}
        protocols = self.countries_protocols(country)
        grants = self.protocol_grants(protocols)
        tech_gates = self.tech_gates | {code: self.protocol_tiers[code] for code in protocols}
        tech_gates.update({target: min(self.protocol_tiers[code] for code in options)
                           for target, options in grants.items() if target not in tech_gates})
        available = {base}
        if faction == "GDI":
            available.update(LICENSES)
        available.update(grants)

        # Reachability excludes campaign/AI-only objects whose prerequisites cannot be obtained in a normal lobby game.
        products = set()
        while True:
            next_products = {code for code in candidates if self.requirements(code, available) is not None}
            next_available = set(available)
            for code in next_products:
                if self.categories[code] == "Building":
                    next_available.add(code)
                    next_available.update(form for form in self.forms[code] if form in self.categories)
                if not self.stolen_labs(code):
                    for deployed in csv(self.rules[code].get("DEPLOYSINTO", "")):
                        if self.categories.get(deployed) == "Building":
                            next_available.add(deployed)
            if next_available == available and products == next_products:
                break
            available, products = next_available, next_products

        placements = {form: code for code in sorted(products)
                      for form in self.forms[code] if form in available and form not in products}
        tiers = {code: tech_gates.get(placements.get(code, code), 1) for code in available | products}
        prereqs = {code: self.requirements(code, available) or [] for code in tiers}
        while True:
            updated = {code: tiers[placements[code]] if code in placements else
                       tiers[code] if code in tech_gates or code == base else
                       max((min(tiers[item] for item in group) for group in prereqs[code]), default=1)
                       for code in tiers}
            if updated == tiers:
                break
            tiers = updated

        entries = []

        def visible(group):
            if any(code in CONSTRUCTION_YARDS for code in group):
                return []
            ids = []
            for code in group:
                code = placements.get(code, code)
                if code in PROTOCOL_COOLDOWNS:
                    continue
                if code in grants and code not in products and code not in LICENSES:
                    ids.extend(grants[code])
                else:
                    ids.append(code)
            return list(dict.fromkeys(ids))

        for code in sorted((products | (available & LICENSES.keys())) - CONSTRUCTION_YARDS):
            requirements = self.requirements(code, available) or []
            if code == "GATECHUP2":
                requirements = [["GATECHUP"]]
            for needed in csv(self.rules[code].get("POWERSUPBUILDING", "")):
                if needed in available and not any(needed in group for group in requirements):
                    choices = [item for item in csv(self.rules[code]["POWERSUPBUILDING"]) if item in available]
                    requirements.append(choices)
                    break
            blockers = [choice for atom in csv(self.rules[code].get("PREREQUISITE.NEGATIVE", ""))
                        for choice in self.options(atom, available)]
            stolen = self.stolen_labs(code)
            stage = 4 if stolen else 3 if code in self.electric_late else tiers[code]
            if stolen:
                sources = stolen
            elif code in tech_gates:
                sources = [code]
            else:
                sources = [item for group in requirements for item in group if tiers[item] == stage]
                if code in self.electric_late and not sources:
                    sources = [item for group in requirements for item in group if item in {"CAUP", "CAEMPT"}]
                preferred = [item for item in sources if item in tech_gates]
                sources = preferred or sources
            source_ids = [obj for source in sources for obj in visible([source])]
            self.append_entry(entries, code, stage, source_ids, [visible(group) for group in requirements],
                              visible(blockers), stolen, grants.get(code, []) if code in LICENSES else [])
        for code in sorted(protocols):
            availability = self.protocol_availability[code]
            aux = csv(availability.get("SW.AUXBUILDINGS", ""))
            blockers = csv(availability.get("SW.NEGBUILDINGS", ""))
            self.append_entry(entries, code, self.protocol_tiers[code], [code],
                              [visible([obj for obj in aux if obj in available])],
                              [obj for obj in visible([obj for obj in blockers if obj in available]) if obj != code])
        self.weapon_entries(entries, country, faction, available, tiers, visible)
        print(f"{country}: " + ", ".join(f"{stage}={sum(e['Tier'] == stage for e in entries)}" for stage in range(1, 5)))
        return entries

    def build(self, promo, clover):
        poster = Image.open(promo).convert("RGBA")
        scale = poster.width / 1000
        groups = []
        for (faction, name, base, members), outline in zip(FACTIONS, LOGO_OUTLINES):
            mask = Image.new("L", poster.size)
            ImageDraw.Draw(mask).polygon([(round(x * scale), round(y * scale)) for x, y in outline], fill=255)
            logo = poster.copy()
            logo.putalpha(mask)
            flag_items = []
            for country, lobby in members:
                fields = self.rules[country]
                labels = []
                for locale in ("en", "zh-Hans", "zh-hant"):
                    translation = self.root / "Resources" / "Translations" / locale / "Translation.ini"
                    name_key = "INI:Sides:" + lobby + "="
                    label = next((line.split("=", 1)[1].strip() for line in read_text(translation).splitlines()
                                  if line.startswith(name_key)), "")
                    labels.append(label)
                labels[0] = labels[0] or lobby
                labels[1] = labels[1] or self.names(country, fields)[1]
                labels[2] = labels[2] or traditional(labels[1])
                filename = fields["FILE.LOADSCREEN"]
                with Image.open(io.BytesIO(self.cameos.read(filename))) as loading_screen:
                    flag_index = self.identities.add(loading_screen.crop(FLAG_CROPS[country]).convert("RGBA"))
                flag_items.append({"Names": labels, "Flag": flag_index,
                                   "Entries": self.roster(country, faction, base)})
            groups.append({"Names": name, "Logo": self.identities.add(logo.crop(mask.getbbox())), "Countries": flag_items})
        with Image.open(clover) as emblem:
            groups.append({"Names": ["Four-leaf Clover Legion", "四叶草联合军团", "四葉草聯合軍團"],
                           "Logo": self.identities.add(emblem.convert("RGBA")), "Countries": []})
        return {"Factions": groups, "Objects": self.objects}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("mod", type=Path)
    parser.add_argument("dictionary", type=Path)
    parser.add_argument("poster", type=Path)
    parser.add_argument("--output", default=Path(__file__).resolve().parents[1] / "DXMainClient/TechTreeAssets", type=Path)
    parser.add_argument("--clover-logo", type=Path,
                        default=Path(__file__).resolve().parents[1] / "DXMainClient/TechTreeAssets/clover-insignia.png")
    args = parser.parse_args()
    with ExitStack() as stack:
        atlas = Atlas(80, 60, 16)
        identities = Atlas(192, 112, 4)
        catalog = Catalog(args.mod, args.dictionary, Cameos(args.mod, stack), atlas, identities)
        result = catalog.build(args.poster, args.clover_logo)
        args.output.mkdir(parents=True, exist_ok=True)
        (args.output / "tree.json").write_text(json.dumps(result, ensure_ascii=False, separators=(",", ":")), encoding="utf-8")
        atlas.save(args.output / "icons.png")
        identities.save(args.output / "identities.png")
        print(f"{len(result['Objects'])} objects, {len(atlas.images)} images")
        print("Missing cameos:", ", ".join(sorted(catalog.missing_icons)))


if __name__ == "__main__":
    main()
