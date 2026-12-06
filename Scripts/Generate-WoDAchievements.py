"""Generate the engine rules, client catalog and server allowlist from one definition set."""
from pathlib import Path
import json

ROOT = Path(__file__).resolve().parent.parent
ITEMS = []


def add(key, name, description, conditions=(), *, mode="Any", result="Win", progress="", target=0, hidden=False, timing="End"):
    if key in {"OneManArmy", "Barbarian", "PeoplesWar", "AmericanSuperman"}:
        conditions = [("Flag.ChallengeHistory", "EQ", 1)] + list(conditions)
    ITEMS.append(dict(id=key, name=name, description=description, conditions=list(conditions),
                      mode=mode, result=result, progress=progress, target=target, hidden=hidden, timing=timing))


add("FirstSkirmishWin", "首战告捷", "使用当前账号首次赢得一场遭遇战。", mode="Skirmish")
add("TenSkirmishWins", "渐入佳境", "累计获得 10 场遭遇战胜利。", [("Total.SkirmishWins", "GE", 10)], mode="Skirmish", progress="SkirmishWins", target=10)
add("HundredSkirmishWins", "身经百战", "累计获得 100 场遭遇战胜利。", [("Total.SkirmishWins", "GE", 100)], mode="Skirmish", progress="SkirmishWins", target=100)
add("FastSkirmishWin", "兵贵神速", "在 10 分钟游戏逻辑时间内赢得遭遇战。", [("ElapsedFrames", "LE", 9000)], mode="Skirmish")
add("HundredUnitKills", "势如破竹", "单局消灭至少 100 个敌方非建筑单位并获胜。", [("UnitKills", "GE", 100)])
add("TwentyBuildingKills", "摧城拔寨", "单局摧毁至少 20 座敌方建筑并获胜。", [("BuildingKills", "GE", 20)])
add("ThousandKills", "战场老兵", "累计摧毁 1,000 个敌方单位或建筑。", [("Total.EligibleKills", "GE", 1000)], result="Any", progress="EligibleKills", target=1000)
add("EliteCommander", "精兵强将", "单局消灭至少 30 个敌方非建筑单位，自身非建筑单位的战斗损失不超过 5 个并获胜。", [("UnitKills", "GE", 30), ("UnitLosses", "LE", 5)])
add("NoBuildingLoss", "固若金汤", "没有建筑被摧毁的情况下获胜。", [("BuildingLosses", "EQ", 0)])
add("RichAsNation", "富可敌国", "获胜时净资金达到 500,000。借贷负担不计入净资金。", [("NetCash", "GE", 500000)])
add("OneVersusThree", "以一敌三", "无盟友，独自击败至少三个冷酷 AI。", [("Flag.Allies", "EQ", 0), ("Flag.HardEnemyAI", "GE", 3)], mode="Skirmish")
add("FactionMaster", "阵营通才", "使用全部三个主要阵营各获得一次胜利。", [("Total.UniqueSides", "GE", 3)], progress="UniqueSides", target=3)
add("WorldConqueror", "纵横四海", "在 10 张不同地图上获得胜利。", [("Total.UniqueMaps", "GE", 10)], progress="UniqueMaps", target=10)
add("EngineerRaid", "工程奇袭", "永久占领一座敌方建造厂并最终获胜。临时心灵控制不计入。", [("Flag.CapturedYards", "GE", 1)])
add("AirSupremacy", "空中霸主", "单局使用空军消灭至少 50 个敌方非建筑单位并获胜。", [("Flag.AircraftKills", "GE", 50)])
add("LastStand", "绝境翻盘", "在遭遇战中，只剩一座建筑的情况下最终赢得胜利。", [("Flag.OneBuilding", "GE", 1)])
add("ComradesInArms", "同袍之谊", "与至少一名真人盟友共同获得胜利。", [("Flag.HumanAllies", "GE", 1)], mode="Multiplayer")
add("GoDeeper", "勇往直下", "无盟友，独自击败至少一个地狱级冷酷 AI。@We Need to Go Deeper —— 致敬 Minecraft。", [("Flag.Allies", "EQ", 0), ("Flag.HardEnemyAI", "GE", 1), ("Flag.HellAI", "EQ", 1)], mode="Skirmish")
add("HellTerminator", "地狱终结者", "无盟友，独自击败七个地狱级冷酷 AI。", [("Flag.Allies", "EQ", 0), ("Flag.HardEnemyAI", "GE", 7), ("Flag.HellAI", "EQ", 1)], mode="Skirmish")
add("SmartEnough", "哪里智能了？", "无盟友，在开启智能 AI 的前提下取得一场胜利。", [("Flag.Allies", "EQ", 0), ("Flag.SmartAI", "EQ", 1)])
add("Surrounded", "腹背受敌", "无盟友，独自击败至少两个冷酷 AI。", [("Flag.Allies", "EQ", 0), ("Flag.HardEnemyAI", "GE", 2)], mode="Skirmish")
add("DebugVictory", "演都不演了", "在开启调试模式的前提下取得一场游戏的胜利。", [("Flag.DebugMode", "EQ", 1)], hidden=True)
add("LoveSoldiers", "爱兵如子", "单局自身非建筑单位的战斗损失不超过 5 个并获胜。", [("UnitLosses", "LE", 5)])
add("OneManArmy", "一人成军", "己方其他作战单位全部阵亡、只剩英雄作战单位时，英雄合计击杀占本人整局敌方非建筑单位击杀至少 50%，并取得胜利。后勤单位可以留存。", [("Flag.HeroOnly", "EQ", 1), ("Flag.HeroKillPercent", "GE", 50), ("Flag.CombatLosses", "GE", 1)])
add("QuickDefeat", "溃不成军", "开局 5 分钟游戏时间以内失败。", [("ElapsedFrames", "LE", 4500)], result="Loss")
add("SpeedrunPowers", "速通五常", "使用美利坚合众国、欧罗巴联合体、东方联合阵线、苏维埃俄罗斯以外的国家，无盟友，在同一局内击败这四个国家的地狱级智能冷酷 AI。", [("Flag.Allies", "EQ", 0), ("Flag.OtherPower", "EQ", 1), ("Flag.PowerEnemyMask", "EQ", 15), ("Flag.HellAI", "EQ", 1), ("Flag.SmartAI", "EQ", 1)], mode="Skirmish")
add("FriendlyFactoryFire", "痛击我的队友", "在遭遇战中摧毁盟友的任意生产建筑。", [("Flag.FriendlyFactoryKills", "GE", 1)], mode="Skirmish", result="Any", timing="Event")
add("EngineerRescue", "三天三夜", "敌方建筑生命值低于 10% 时，被敌方工程师修复。", [("Flag.EnemyEngineerRepairs", "GE", 1)], result="Any", timing="Event")
add("EngineerCapture", "兵不厌诈", "在遭遇战中使用工程师占领敌方建造厂。", [("Flag.EngineerYards", "GE", 1)], mode="Skirmish", result="Any", timing="Event")
add("Barbarian", "野蛮人", "不建造作战实验室，赢下一场对局。", [("Flag.LabsProduced", "EQ", 0)])
add("JudgmentDay", "裁决之日", "首次在遭遇战中使用西太平洋岛链以外的子阵营，击败西太平洋岛链的地狱级冷酷 AI。", [("Flag.IsPacific", "EQ", 0), ("Flag.PacificHardAI", "GE", 1), ("Flag.HellAI", "EQ", 1)], mode="Skirmish")
add("PeoplesWar", "人民战争", "只训练步兵和建造矿车，完成一场遭遇战。建筑建造不受限制，胜负结算均可。", [("Flag.OtherUnitsProduced", "EQ", 0)], mode="Skirmish", result="Any")
add("SteelTorrent", "钢铁洪流", "在有效对局中累计建造 100 辆坦克后，赢得一场遭遇战。", [("Total.EligibleTanks", "GE", 100)], mode="Skirmish", progress="EligibleTanks", target=100)
add("Backstab", "背刺", "在遭遇战中通过外交功能向盟友宣战，并击败该盟友取得最终胜利。", [("Flag.BetrayedDefeated", "GE", 1)], mode="Skirmish")
add("BaseRestored", "断骨复愈", "失去建造厂后，在遭遇战中由队友帮助重新获得建造厂。", [("Flag.AlliedRestoredBase", "GE", 1)], mode="Skirmish", result="Any", timing="Event")
add("RebuildMCV", "重整旗鼓", "建造厂被敌人摧毁后，在遭遇战中重新制造一辆基地车。", [("Flag.RebuiltMCV", "GE", 1)], mode="Skirmish", result="Any", timing="Event")
add("AmericanSuperman", "美利坚超人", "在遭遇战中使用谭雅击杀至少 80% 的本人整局敌方非建筑单位击杀目标，并取得胜利。", [("Flag.TanyaKillPercent", "GE", 80)], mode="Skirmish")
add("RedLiberator", "人民解放军", "在遭遇战中使用赤先锋摧毁敌方一座建造厂。", [("Flag.MercrYardKills", "GE", 1)], mode="Skirmish", result="Any", timing="Event")
add("BuffCocktail", "狂乱的鸡尾酒", "单次对局中，一个单位同时具有至少十种正在生效的 Phobos AE 或万花镜 kAE。相同效果叠层只计一种。", [("Flag.MaxBuffTypes", "GE", 10)], result="Any", timing="Event")


def generate():
    catalog = ["; Generated by Scripts/Generate-WoDAchievements.py", "[Settings]", "Enabled=yes", "CloudSync=yes",
               "Directory=Achievements", "ModID=WarOfDawn", "Profile=signed-out", "File=records.ini", "", "[Achievements]"]
    catalog += [f"{i}={item['id']}" for i, item in enumerate(ITEMS)]
    rules = ["; Shared map configuration; account profile is read locally from spawn.ini.", "[AchievementSystem]",
             "Enabled=yes", "UseClientProfile=yes", "WriteMatchJournal=yes", "FilterAchievementTotals=yes", "TrackBattleChallenges=yes",
             "Directory=Achievements", "ModID=WarOfDawn", "Profile=signed-out", "File=records.ini", "CountAllies=no", "CountNeutral=no", "", "[AchievementRecords]"]
    rules += [f"{item['id']}={item['id']}" for item in ITEMS]
    rules += ["", "[AchievementRules]"] + [f"{item['id']}={item['id']}.Rule" for item in ITEMS]
    for item in ITEMS:
        key = item["id"]
        assert len(key) <= 31
        catalog += ["", f"[{key}]", f"Name={item['name']}", f"Description={item['description']}", "Section=Achievements", f"Key={key}", f"Hidden={'yes' if item['hidden'] else 'no'}"]
        if item["progress"]:
            catalog += ["ProgressSection=Totals", f"ProgressKey={item['progress']}", f"Target={item['target']}"]
        rules += ["", f"[{key}]", "Section=Achievements", f"Key={key}", "Operation=Unlock", "", f"[{key}.Rule]",
                  f"Timing={item['timing']}", f"Mode={item['mode']}", f"Result={item['result']}", f"Records={key}"]
        conditions = item["conditions"] if key == "DebugVictory" else [("Flag.DebugMode", "EQ", 0), ("Flag.Participants", "GE", 2)] + item["conditions"]
        rules += [f"Condition{i + 1}={metric},{op},{value}" for i, (metric, op, value) in enumerate(conditions)]
    output = ROOT / "AdditionalFiles" / "WoD"
    groups = json.loads((output / "AchievementUnitTypes.json").read_text(encoding="utf-8"))
    rules += ["", "[AchievementChallengeTypes]"] + [key + "=" + ",".join(values) for key, values in groups.items()]
    (output / "Achievements.ini").write_text("\n".join(catalog) + "\n", encoding="utf-8")
    (output / "AchievementsRules.ini").write_text("\n".join(rules) + "\n", encoding="utf-8")
    (ROOT / "Scripts" / "Server" / "achievement_definitions.json").write_text(json.dumps(ITEMS, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")


if __name__ == "__main__":
    generate()
