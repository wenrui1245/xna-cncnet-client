"""Personal achievement sync. Match receipts are idempotent across devices and save reloads."""
import json
from pathlib import Path
import re
import time

DEFINITIONS = json.loads(Path(__file__).with_name("achievement_definitions.json").read_text(encoding="utf-8"))
RECEIPT = re.compile(r"[0-9a-f]{32}\.[0-9]{1,2}\Z")
MAP_ID = re.compile(r"[0-9a-f]{40}\Z")
COUNTERS = ("ElapsedFrames", "UnitKills", "BuildingKills", "UnitLosses", "BuildingLosses", "AircraftKills", "CapturedYards", "OneBuilding", "Allies", "HumanAllies", "EnemyAI", "HardEnemyAI")


def integer(fields, key, minimum=0, maximum=1_000_000_000):
    value = fields.get(key, "0")
    if not isinstance(value, str) or len(value) > 24 or not re.fullmatch(r"-?[0-9]+", value):
        raise ValueError("Invalid achievement metric")
    value = int(value)
    if not minimum <= value <= maximum:
        raise ValueError("Achievement metric is out of range")
    return value


def validate(fields):
    if not isinstance(fields, dict) or len(fields) > 48 or any(not isinstance(k, str) or not isinstance(v, str) or len(v) > 256 for k, v in fields.items()):
        raise ValueError("Invalid match record")
    receipt = fields.get("ID", "") + "." + fields.get("House", "")
    if not RECEIPT.fullmatch(receipt):
        raise ValueError("Invalid match identity")
    completed = integer(fields, "Timestamp", 1577836800, int(time.time()) + 300)
    if fields.get("Mode") not in ("Skirmish", "Multiplayer", "Campaign") or fields.get("Result") not in ("Win", "Loss", "Abort", "Restart"):
        raise ValueError("Invalid match outcome")
    data = {key: integer(fields, key) for key in COUNTERS}
    data.update(NetCash=integer(fields, "NetCash", -(2**53), 2**53),
                Participants=integer(fields, "Participants", 1, 32), Side=integer(fields, "Side", -1, 63),
                DebugMode=integer(fields, "DebugMode", 0, 1), HellAI=integer(fields, "HellAI", 0, 1), SmartAI=integer(fields, "SmartAI", 0, 1))
    if data["HardEnemyAI"] > data["EnemyAI"] or data["EnemyAI"] >= data["Participants"] or data["Allies"] >= data["Participants"]:
        raise ValueError("Inconsistent participant counts")
    map_id = fields.get("MapID", "")
    if map_id and not MAP_ID.fullmatch(map_id):
        raise ValueError("Invalid map identity")
    data.update(Mode=fields["Mode"], Result=fields["Result"], MapID=map_id, Timestamp=completed)
    return receipt, data


def award(conn, account_id, key, timestamp):
    conn.execute("INSERT INTO account_achievements(account_id,achievement_id,unlocked_at) VALUES(?,?,?) "
                 "ON CONFLICT(account_id,achievement_id) DO UPDATE SET unlocked_at=min(unlocked_at,excluded.unlocked_at)",
                 (account_id, key, timestamp))


def matches(definition, data):
    if data["Result"] not in ("Win", "Loss"):
        return False
    if definition["result"] != "Any" and definition["result"] != data["Result"]:
        return False
    if definition["mode"] != "Any" and definition["mode"] != data["Mode"]:
        return False
    if definition["hidden"]:
        if not data["DebugMode"]:
            return False
    elif data["DebugMode"] or data["Participants"] < 2:
        return False
    for metric, op, value in definition["conditions"]:
        current = data.get(metric.removeprefix("Flag."), 0)
        if not {"GE": current >= value, "LE": current <= value, "EQ": current == value}[op]:
            return False
    return True


def sync(conn, account_id, body):
    batch = body.get("matches", [])
    if not isinstance(batch, list) or len(batch) > 8:
        raise ValueError("Too many match records")
    if batch and body.get("protocol") != 2:
        raise ValueError("Achievement client update required")
    checked = [validate(fields) for fields in batch]
    acknowledged = []
    for receipt, data in checked:
        eligible = not data["DebugMode"] and data["Participants"] > 1 and data["Result"] in ("Win", "Loss")
        inserted = conn.execute("INSERT OR IGNORE INTO achievement_matches(account_id,receipt,completed_at,mode,result,eligible,unit_kills,building_kills,side,map_id,payload) VALUES(?,?,?,?,?,?,?,?,?,?,?)",
                                (account_id, receipt, data["Timestamp"], data["Mode"], data["Result"], int(eligible),
                                 data["UnitKills"], data["BuildingKills"], data["Side"], data["MapID"], json.dumps(data, separators=(",", ":")))).rowcount
        if inserted:
            for definition in DEFINITIONS:
                if not definition["progress"] and matches(definition, data):
                    award(conn, account_id, definition["id"], data["Timestamp"])
        acknowledged.append(receipt)

    rows = conn.execute("SELECT count(*) AS n,coalesce(sum(unit_kills+building_kills),0) AS kills FROM achievement_matches WHERE account_id=? AND eligible=1", (account_id,)).fetchone()
    wins = conn.execute("SELECT count(*) FROM achievement_matches WHERE account_id=? AND eligible=1 AND mode='Skirmish' AND result='Win'", (account_id,)).fetchone()[0]
    map_dates = [row[0] for row in conn.execute("SELECT min(completed_at) FROM achievement_matches WHERE account_id=? AND eligible=1 AND result='Win' AND map_id!='' GROUP BY map_id ORDER BY min(completed_at)", (account_id,))]
    side_dates = [row[0] for row in conn.execute("SELECT min(completed_at) FROM achievement_matches WHERE account_id=? AND eligible=1 AND result='Win' AND side BETWEEN 0 AND 2 GROUP BY side ORDER BY min(completed_at)", (account_id,))]
    progress = {"SkirmishWins": wins, "EligibleKills": rows["kills"], "UniqueMaps": len(map_dates), "UniqueSides": len(side_dates)}
    for definition in DEFINITIONS:
        key = definition["progress"]
        target = definition["target"]
        if not key or progress[key] < target:
            continue
        if key == "SkirmishWins":
            timestamp = conn.execute("SELECT completed_at FROM achievement_matches WHERE account_id=? AND eligible=1 AND mode='Skirmish' AND result='Win' ORDER BY completed_at,receipt LIMIT 1 OFFSET ?", (account_id, target - 1)).fetchone()[0]
        elif key == "EligibleKills":
            timestamp = conn.execute("SELECT completed_at FROM (SELECT completed_at,sum(unit_kills+building_kills) OVER (ORDER BY completed_at,receipt ROWS UNBOUNDED PRECEDING) AS total FROM achievement_matches WHERE account_id=? AND eligible=1) WHERE total>=? ORDER BY completed_at LIMIT 1", (account_id, target)).fetchone()[0]
        else:
            timestamp = (map_dates if key == "UniqueMaps" else side_dates)[target - 1]
        award(conn, account_id, definition["id"], timestamp)

    unlocked = {row["achievement_id"]: row["unlocked_at"] for row in conn.execute("SELECT achievement_id,unlocked_at FROM account_achievements WHERE account_id=?", (account_id,))}
    return {"ok": True, "account_id": account_id, "unlocked": list(unlocked), "completed_at": unlocked,
            "progress": progress, "acknowledged": acknowledged}
