using System;
using System.Linq;

using ClientCore;
using ClientCore.Extensions;
using ClientCore.I18N;

namespace DTAClient.Domain.Multiplayer;

internal static class GameModeNames
{
    private const string Battle = "Battle";
    private const string Standard = "Standard";

    internal static bool MergeBattleModes =>
        string.Equals(ClientConfiguration.Instance.LongGameName, "War of Dawn", StringComparison.OrdinalIgnoreCase);

    internal static string Canonical(string name) =>
        MergeBattleModes && string.Equals(name, Standard, StringComparison.OrdinalIgnoreCase) ? Battle : name;

    internal static string Translate(string name, string displayName)
    {
        string key = $"INI:GameModes:{name}:UIName";
        return MergeBattleModes && name == Battle
            ? Translation.Instance.LookUp(key, $"INI:GameModes:{Standard}:UIName", displayName)
            : displayName.L10N(key);
    }

    /// <summary>Older clients look up the mode as well as the hash for a map selected by the host.</summary>
    internal static string ForNetwork(GameModeMap selection)
    {
        string name = selection?.GameMode.Name ?? string.Empty;
        if (MergeBattleModes && name == Battle &&
            selection.Map.GameModes.Contains(Standard, StringComparer.OrdinalIgnoreCase) &&
            !selection.Map.GameModes.Contains(Battle, StringComparer.OrdinalIgnoreCase))
            return Standard;

        return name;
    }
}
