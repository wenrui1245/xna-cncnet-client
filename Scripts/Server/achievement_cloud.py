"""Personal achievement sync. Match receipts are idempotent across devices and save reloads."""
import json
from pathlib import Path
import re
import time

DEFINITIONS = json.loads(Path(__file__).with_name("achievement_definitions.json").read_text(encoding="utf-8"))
RECEIPT = re.compile(r"[0-9a-f]{32}\.[0-9]{1,2}\Z")
EVENT_IDS = {item["id"] for item in DEFINITIONS if item.get("timing") == "Event"}
MAP_ID = re.compile(r"[0-9a-f]{40}\Z")
COUNTERS = ("ElapsedFrames", "UnitKills", "BuildingKills", "UnitLosses", "BuildingLosses", "AircraftKills", "CapturedYards", "OneBuilding", "Allies", "HumanAllies", "EnemyAI", "HardEnemyAI",
            "ChallengeHistory", "HeroOnly", "HeroKillPercent", "CombatLosses", "OtherPower", "PowerEnemyMask", "FriendlyFactoryKills", "EnemyEngineerRepairs", "EngineerYards", "LabsProduced", "IsPacific", "PacificHardAI", "OtherUnitsProduced", "TanksProduced", "BetrayedDefeated", "AlliedRestoredBase", "RebuiltMCV", "TanyaKillPercent", "MercrYardKills", "MaxBuffTypes")


COUNTERS += ("EventHistory", "MiningIncome", "ZeroPowerObserved", "IsSoviet", "IsMindMandate", "EnemyMindMandates",
             "BrutesProduced", "BarracksProduced", "SovietFactories", "FixedWingProduced", "OtherNonBuilderUnits",
             "SelfBaseDestroyed", "ControlledUnitKills", "IsChina", "UnitedSeven", "FinalYards", "DroneInfections",
             "EngineerVehicleRepairs", "EmptyIronCurtain", "SoldYard", "MindOverloadDeath", "SpyIncome", "AllInfiltrated",
             "NuclearUpgrade", "NumericGroupsUsed", "DesolatorKills", "OverheatDeath", "SoulGhosts", "OilIncome",
             "CampaignMission", "CampaignHard", "SaveUsed", "ChallengeSettings", "AllRandomAI")
SCHEMA = 2


def integer(fields, key, minimum=0, maximum=1_000_000_000):
    value = fields.get(key, "0")
    if not isinstance(value, str) or len(value) > 24 or not re.fullmatch(r"-?[0-9]+", value):
        raise ValueError("Invalid achievement metric")
    value = int(value)
    if not minimum <= value <= maximum:
        raise ValueError("Achievement metric is out of range")
    return value


def validate(fields):
    if not isinstance(fields, dict) or len(fields) > 128 or any(not isinstance(k, str) or len(k) > 80 or not isinstance(v, str) or len(v) > 256 for k, v in fields.items()):
        raise ValueError("Invalid match record")
    receipt = fields.get("ID", "") + "." + fields.get("House", "")
    if not RECEIPT.fullmatch(receipt):
        raise ValueError("Invalid match identity")
    event = fields.get("Event", "")
    if fields.get("Result") == "Event":
        if event not in EVENT_IDS or fields.get("Receipt") != receipt + ".event." + event:
            raise ValueError("Invalid achievement event identity")
        receipt = fields["Receipt"]
    elif event or ("Receipt" in fields and fields["Receipt"] != receipt):
        raise ValueError("Invalid match receipt")
    schema = integer(fields, "Schema", 1, SCHEMA) if "Schema" in fields else 1
    completed = integer(fields, "Timestamp", 1577836800, int(time.time()) + 300)
    if fields.get("Mode") not in ("Skirmish", "Multiplayer", "Campaign") or fields.get("Result") not in ("Win", "Loss", "Abort", "Restart", "Event"):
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
    data.update(Schema=schema, IsCampaign=int(fields["Mode"] == "Campaign"), Mode=fields["Mode"], Result=fields["Result"], MapID=map_id, Timestamp=completed, Event=event)
    return receipt, data


def award(conn, account_id, key, timestamp):
    conn.execute("INSERT INTO account_achievements(account_id,achievement_id,unlocked_at) VALUES(?,?,?) "
                 "ON CONFLICT(account_id,achievement_id) DO UPDATE SET unlocked_at=min(unlocked_at,excluded.unlocked_at)",
                 (account_id, key, timestamp))


def matches(definition, data):
    if definition.get("timing", "End") == "Event":
        if data["Result"] != "Event" or data["Event"] != definition["id"]:
            return False
    elif data["Result"] not in ("Win", "Loss"):
        return False
    if definition["result"] != "Any" and definition["result"] != data["Result"]:
        return False
    if definition["mode"] != "Any" and definition["mode"] != data["Mode"]:
        return False
    if definition["id"] == "DebugVictory":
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
        inserted = conn.execute("INSERT OR IGNORE INTO achievement_matches(account_id,receipt,completed_at,mode,result,eligible,unit_kills,building_kills,side,map_id,tanks_produced,payload) VALUES(?,?,?,?,?,?,?,?,?,?,?,?)",
                                (account_id, receipt, data["Timestamp"], data["Mode"], data["Result"], int(eligible),
                                 data["UnitKills"], data["BuildingKills"], data["Side"], data["MapID"], data["TanksProduced"], json.dumps(data, separators=(",", ":")))).rowcount
        if inserted:
            for definition in DEFINITIONS:
                if not definition["progress"] and matches(definition, data):
                    award(conn, account_id, definition["id"], data["Timestamp"])
        acknowledged.append(receipt)

    rows = conn.execute("SELECT count(*) AS n,coalesce(sum(unit_kills+building_kills),0) AS kills,coalesce(sum(tanks_produced),0) AS tanks FROM achievement_matches WHERE account_id=? AND eligible=1", (account_id,)).fetchone()
    wins = conn.execute("SELECT count(*) FROM achievement_matches WHERE account_id=? AND eligible=1 AND mode='Skirmish' AND result='Win'", (account_id,)).fetchone()[0]
    map_dates = [row[0] for row in conn.execute("SELECT min(completed_at) FROM achievement_matches WHERE account_id=? AND eligible=1 AND result='Win' AND map_id!='' GROUP BY map_id ORDER BY min(completed_at)", (account_id,))]
    side_dates = [row[0] for row in conn.execute("SELECT min(completed_at) FROM achievement_matches WHERE account_id=? AND eligible=1 AND result='Win' AND side BETWEEN 0 AND 2 GROUP BY side ORDER BY min(completed_at)", (account_id,))]
    progress = {"SkirmishWins": wins, "EligibleKills": rows["kills"], "EligibleTanks": rows["tanks"], "UniqueMaps": len(map_dates), "UniqueSides": len(side_dates)}
    # New counters are read from validated payloads; no database migration or
    # interpretation of missing legacy metrics as a successful zero condition.
    all_matches = [json.loads(row[0]) for row in conn.execute(
        "SELECT payload FROM achievement_matches WHERE account_id=? ORDER BY completed_at,receipt", (account_id,))]
    normal = [data for data in all_matches if not data.get("DebugMode", 0) and data.get("Participants", 0) > 1
              and data.get("Result") in ("Win", "Loss", "Abort", "Restart")]
    brutes = 0
    brute_date = None
    for data in normal:
        brutes += data.get("BrutesProduced", 0)
        if brute_date is None and brutes >= 1000:
            brute_date = data["Timestamp"]
    wins_by_day = {}
    first_missions, last_missions, clean_missions = {}, {}, {}
    for data in normal:
        if data["Result"] != "Win":
            continue
        if data["Mode"] == "Skirmish":
            day = (data["Timestamp"] + 8 * 3600) // 86400
            wins_by_day.setdefault(day, data["Timestamp"])
        mission = data.get("CampaignMission", 0)
        if data["Mode"] != "Campaign" or not data.get("CampaignHard"):
            continue
        if mission in (1, 13):
            first_missions.setdefault(mission, data["Timestamp"])
        if mission in (12, 24):
            last_missions.setdefault(mission, data["Timestamp"])
        if 1 <= mission <= 24 and data.get("EventHistory") == 1 and not data.get("SaveUsed"):
            clean_missions.setdefault(mission, data["Timestamp"])
    streak = best_streak = 0
    previous = -1
    streak_date = None
    for day, timestamp in sorted(wins_by_day.items()):
        streak = streak + 1 if day == previous + 1 else 1
        best_streak = max(best_streak, streak)
        if streak_date is None and streak >= 10:
            streak_date = timestamp
        previous = day
    progress.update(EligibleBrutes=brutes, WinStreak=best_streak, RA2First=len(first_missions),
                    RA2Last=len(last_missions), RA2NoSave=len(clean_missions))
    new_dates = {"EligibleBrutes": brute_date, "WinStreak": streak_date,
                 "RA2First": max(first_missions.values(), default=0), "RA2Last": max(last_missions.values(), default=0),
                 "RA2NoSave": max(clean_missions.values(), default=0)}
    for definition in DEFINITIONS:
        key = definition["progress"]
        target = definition["target"]
        if not key or progress[key] < target:
            continue
        if key in new_dates:
            timestamp = new_dates[key]
            if timestamp is None:
                continue
        elif key == "SkirmishWins":
            timestamp = conn.execute("SELECT completed_at FROM achievement_matches WHERE account_id=? AND eligible=1 AND mode='Skirmish' AND result='Win' ORDER BY completed_at,receipt LIMIT 1 OFFSET ?", (account_id, target - 1)).fetchone()[0]
        elif key == "EligibleKills":
            timestamp = conn.execute("SELECT completed_at FROM (SELECT completed_at,sum(unit_kills+building_kills) OVER (ORDER BY completed_at,receipt ROWS UNBOUNDED PRECEDING) AS total FROM achievement_matches WHERE account_id=? AND eligible=1) WHERE total>=? ORDER BY completed_at LIMIT 1", (account_id, target)).fetchone()[0]
        elif key == "EligibleTanks":
            completed = conn.execute("SELECT completed_at FROM (SELECT completed_at,mode,result,sum(tanks_produced) OVER (ORDER BY completed_at,receipt ROWS UNBOUNDED PRECEDING) AS total FROM achievement_matches WHERE account_id=? AND eligible=1) WHERE total>=? AND mode='Skirmish' AND result='Win' ORDER BY completed_at LIMIT 1", (account_id, target)).fetchone()
            if not completed:
                continue
            timestamp = completed[0]
        else:
            timestamp = (map_dates if key == "UniqueMaps" else side_dates)[target - 1]
        award(conn, account_id, definition["id"], timestamp)

    unlocked = {row["achievement_id"]: row["unlocked_at"] for row in conn.execute("SELECT achievement_id,unlocked_at FROM account_achievements WHERE account_id=?", (account_id,))}
    return {"ok": True, "account_id": account_id, "unlocked": list(unlocked), "completed_at": unlocked,
            "progress": progress, "acknowledged": acknowledged, "achievement_schema": SCHEMA}
