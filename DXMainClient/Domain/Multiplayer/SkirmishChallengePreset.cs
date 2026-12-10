using System.Collections.Generic;

namespace DTAClient.Domain.Multiplayer;

internal sealed record SkirmishChallengePreset(
    string AchievementId,
    string EnglishName,
    int OpponentCount,
    bool HellAI = false,
    bool SmartAI = false,
    bool UnitedSeven = false,
    IReadOnlyList<string> Countries = null)
{
    public static IReadOnlyList<SkirmishChallengePreset> All { get; } =
    [
        new("SmartEnough", "So Much for Smart AI", 1, SmartAI: true),
        new("Surrounded", "Caught in the Crossfire", 2),
        new("OneVersusThree", "One Against Three", 3),
        new("GoDeeper", "We Need to Go Deeper", 1, HellAI: true),
        new("SpeedrunPowers", "Speedrunning the Superpowers", 4, HellAI: true, SmartAI: true,
            Countries: ["America", "Europa Joint Council", "Eastern United Front", "Soviet Russia"]),
        new("HellTerminator", "Hell's Terminator", 7, HellAI: true),
        new("TheEnd", "The End?", 7, HellAI: true, SmartAI: true, UnitedSeven: true)
    ];

    public static IReadOnlyDictionary<string, string> UnitedSevenDropDowns { get; } =
        new Dictionary<string, string>
        {
            ["cmbCredits"] = "10000",
            ["cmbStartingUnits"] = "0",
            ["cmbOreGrowth"] = "INI/Game Options/Ore/OreNormal.ini"
        };

    public Dictionary<string, bool> GetCheckBoxValues()
    {
        var values = new Dictionary<string, bool>
        {
            ["chkDebugMode"] = false,
            ["chkBrutalAI"] = HellAI,
            ["chkSmartAI"] = SmartAI
        };
        if (UnitedSeven)
        {
            values.Add("chkFogOfWar", true);
            values.Add("chkCrates", false);
        }

        return values;
    }
}
