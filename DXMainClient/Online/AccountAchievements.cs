#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

using ClientCore;
using ClientCore.Achievements;
using ClientCore.Launch;
using ClientCore.Launch.Spawner;

using DTAClient.DXGUI.Multiplayer.GameLobby;

using Rampastring.Tools;

namespace DTAClient.Online
{
    /// <summary>Account scoping and cloud transport; the engine remains responsible for unlock decisions.</summary>
    internal static class AccountAchievements
    {
        private static readonly object sync = new object();
        private static string MatchReceipt(Dictionary<string, string> fields) =>
            fields.TryGetValue("Receipt", out string? receipt) ? receipt : fields["ID"] + "." + fields["House"];
        public static AchievementCatalog LoadCatalog()
        {
            string path = SafePath.CombineFilePath(ProgramConstants.GetResourcePath(), "Achievements.ini");
            if (!File.Exists(path))
                path = SafePath.CombineFilePath(ProgramConstants.GetBaseResourcePath(), "Achievements.ini");

            return AchievementCatalog.Load(path);
        }

        public static string Profile => AccountSession.Kind == AccountKind.User && AccountSession.AccountId > 0
            ? "account-" + AccountSession.AccountId.ToString(System.Globalization.CultureInfo.InvariantCulture)
            : "local";

        public static AchievementManager CreateManager(AchievementCatalog catalog)
        {
            var manager = new AchievementManager(ProgramConstants.GamePath, catalog.CloudSync ? catalog.WithProfile(Profile) : catalog);
            manager.Refresh();
            if (catalog.CloudSync && AccountSession.Kind == AccountKind.User && AccountSession.AccountId > 0)
                MergeLocalImports(manager, catalog, AccountSession.AccountId);
            return manager;
        }

        private static IReadOnlyList<Dictionary<string, string>> MergeLocalImports(AchievementManager manager, AchievementCatalog catalog, int accountId)
        {
            lock (sync)
            {
                var matches = new List<Dictionary<string, string>>();
                try
                {
                    string profile = "account-" + accountId.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    bool claim = AccountSession.AccountId == accountId && !GameSessionManager.IsGameRunning;
                    var states = manager.Snapshot.States.ToList();
                    foreach (string imported in LocalAchievementImports.Claim(ProgramConstants.GamePath, catalog, profile, claim))
                    {
                        var source = new AchievementManager(ProgramConstants.GamePath, catalog.WithProfile(imported));
                        source.Refresh();
                        states.AddRange(source.Snapshot.States);
                        matches.AddRange(source.ReadMatches());
                    }
                    var dates = states.Where(state => state.Unlocked && state.CompletedAt.HasValue)
                        .GroupBy(state => state.Definition.Id).ToDictionary(group => group.Key, group => group.Min(state => state.CompletedAt!.Value));
                    var progress = states.GroupBy(state => state.Definition.ProgressKey)
                        .ToDictionary(group => group.Key, group => group.Max(state => state.Progress));
                    manager.MergeCloudState(dates, progress);
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    Logger.Log("Local achievement import deferred: " + ex.Message);
                }
                return matches;
            }
        }

        public static void ConfigureMap(IniFile map, bool hellAI = false, bool smartAI = false, string mapId = "")
        {
            AchievementCatalog catalog = LoadCatalog();
            if (!catalog.Enabled || !catalog.CloudSync)
                return;

            string rules = SafePath.CombineFilePath(ProgramConstants.GetBaseResourcePath(), "AchievementsRules.ini");
            if (!File.Exists(rules))
                return;

            MapCodeHelper.ApplyMapCode(map, new IniFile(rules, new UTF8Encoding(false, true), applyBaseIni: false));
            map.SetStringValue("AchievementSystem", "Directory", catalog.Directory);
            map.SetStringValue("AchievementSystem", "ModID", catalog.ModId);
            // All peers receive identical rules. Only spawn.ini contains the local account profile.
            map.SetStringValue("AchievementSystem", "Profile", "signed-out");
            map.SetStringValue("AchievementSystem", "File", catalog.File);
            map.SetIntValue("AchievementContext", "HellAI", hellAI ? 1 : 0);
            map.SetIntValue("AchievementContext", "SmartAI", smartAI ? 1 : 0);
            map.SetStringValue("AchievementContext", "MapID", mapId);
        }

        private static void ConfigureCampaign(IniFile spawn, string scenario, bool hard)
        {
            string mission = Path.GetFileNameWithoutExtension(scenario).ToUpperInvariant();
            string[] ra2 = { "ALL01T", "ALL02S", "ALL03U", "ALL04U", "ALL05S", "ALL06U", "ALL07T", "ALL08U", "ALL09T", "ALL10S", "ALL11T", "ALL12S",
                "SOV01T", "SOV02T", "SOV03U", "SOV04S", "SOV05U", "SOV06T", "SOV07S", "SOV08U", "SOV09U", "SOV10T", "SOV11S", "SOV12S" };
            int id = Array.IndexOf(ra2, mission) + 1;
            if (mission == "WDSOV02")
                id = 25;
            else if (mission == "YURI01")
                id = 26;

            spawn.SetIntValue("AccountAchievements", "CampaignRules", 1);
            spawn.SetIntValue("AccountAchievements", "CampaignMission", id);
            spawn.SetIntValue("AccountAchievements", "CampaignHard", hard ? 1 : 0);
        }

        public static bool ConfigureCurrentLaunch(LaunchRequest request)
        {
            AchievementCatalog catalog = LoadCatalog();
            if (!catalog.CloudSync)
                return true;

            var spawn = new IniFile(SpawnFiles.SpawnIniFile.FullName, new UTF8Encoding(false), applyBaseIni: false);
            bool replay = request is ReplayLaunchRequest;
            if (catalog.Enabled)
            {
                string mapPath = SpawnFiles.SpawnMapFile.FullName;
                switch (request)
                {
                    case MissionLaunchRequest mission:
                        ConfigureCampaign(spawn, mission.Scenario, mission.ComputerDifficulty == 0);
                        break;
                    case SavedMissionLaunchRequest { CustomMissionID: null }:
                        var achievementMap = new IniFile(mapPath);
                        ConfigureMap(achievementMap);
                        achievementMap.WriteIniFile();
                        break;
                    case ReplayLaunchRequest:
                        IsolateReplay(mapPath);
                        break;
                }
            }

            bool enabled = !replay;
            spawn.SetStringValue("AccountAchievements", "Profile", replay ? "replay" : Profile);
            spawn.SetBooleanValue("AccountAchievements", "Enabled", enabled);
            spawn.WriteIniFile();
            return enabled;
        }

        private static void IsolateReplay(string path)
        {
            if (!File.Exists(path))
                return;

            var map = new IniFile(path, MapCodeHelper.GetMapEncoding(path));
            map.SetBooleanValue("AchievementSystem", "Enabled", false);
            // Save/keyframe restoration preserves the current storage profile.
            map.SetStringValue("AchievementSystem", "Profile", "replay");
            map.WriteIniFile();
        }

        public static bool Sync(AchievementManager manager, int accountId, string token)
        {
            lock (sync)
            {
                try
                {
                    string directory = SafePath.CombineDirectoryPath(ProgramConstants.GamePath, "Client", "CloudAchievements");
                    string cache = Path.Combine(directory, "account-" + accountId.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".json");
                    for (string? part = cache; part != null && part.Length > ProgramConstants.GamePath.TrimEnd(Path.DirectorySeparatorChar).Length; part = Path.GetDirectoryName(part))
                        if ((File.Exists(part) || Directory.Exists(part)) && (File.GetAttributes(part) & FileAttributes.ReparsePoint) != 0)
                            return false;

                    var acknowledged = new HashSet<string>(StringComparer.Ordinal);
                    if (File.Exists(cache) && new FileInfo(cache).Length <= 16 * 1024 * 1024)
                    {
                        try
                        {
                            acknowledged.UnionWith(JsonSerializer.Deserialize<string[]>(File.ReadAllText(cache)) ?? Array.Empty<string>());
                        }
                        catch (JsonException)
                        {
                            // Re-uploading after a damaged cache is safe: the server deduplicates receipts.
                        }
                    }

                    var imported = MergeLocalImports(manager, LoadCatalog(), accountId);
                    var pending = manager.ReadMatches().Concat(imported).Where(fields => fields.ContainsKey("ID") && fields.ContainsKey("House")).GroupBy(MatchReceipt).Select(group => group.First()).Where(fields =>
                        !acknowledged.Contains(MatchReceipt(fields))).ToList();
                    // Read capability before sending new fields/events to an older production server.
                    // Unsupported receipts remain on disk for upload after the formal server release.
                    int schema = 1;
                    // Bound requests per refresh to stay below the account API's rate limit.
                    for (int request = 0; request < 16; request++)
                    {
                        var batch = request == 0 ? Array.Empty<Dictionary<string, string>>() : pending.Where(fields =>
                            !fields.TryGetValue("Schema", out string? version) || (int.TryParse(version, out int value) && value <= schema)).Take(8).ToArray();
                        ApiResult result = AccountsApi.SyncAchievementMatches(token, batch);
                        if (!result.Ok || result.GetInt("account_id") != accountId || !result.Data.HasValue)
                            return false;

                        JsonElement data = result.Data.Value;
                        if (data.TryGetProperty("achievement_schema", out JsonElement capability) && capability.TryGetInt32(out int supported))
                            schema = supported;
                        var dates = data.GetProperty("completed_at").EnumerateObject().ToDictionary(entry => entry.Name, entry => entry.Value.GetInt64());
                        var progress = data.GetProperty("progress").EnumerateObject().ToDictionary(entry => entry.Name, entry => entry.Value.GetInt64());
                        manager.MergeCloudState(dates, progress);
                        if (batch.Length == 0 && request != 0)
                            return pending.Count == 0;
                        if (request == 0)
                        {
                            if (pending.Count == 0)
                                return true;

                            continue;
                        }

                        var ids = new HashSet<string>(data.GetProperty("acknowledged").EnumerateArray().Select(value => value.GetString() ?? string.Empty));
                        if (batch.Any(fields => !ids.Contains(MatchReceipt(fields))))
                            return false;

                        acknowledged.UnionWith(ids);
                        Directory.CreateDirectory(directory);
                        string temporary = cache + ".tmp";
                        if (File.Exists(temporary) && (File.GetAttributes(temporary) & FileAttributes.ReparsePoint) != 0)
                            return false;

                        File.WriteAllText(temporary, JsonSerializer.Serialize(acknowledged.ToArray()), new UTF8Encoding(false));
                        if (File.Exists(cache))
                            File.Replace(temporary, cache, null);
                        else
                            File.Move(temporary, cache);

                        pending.RemoveRange(0, batch.Length);
                        if (pending.Count == 0)
                            return true;
                    }

                    return false;
                }
                catch (Exception ex) when (ex is InvalidOperationException || ex is KeyNotFoundException ||
                    ex is IOException || ex is UnauthorizedAccessException || ex is JsonException)
                {
                    return false;
                }
            }
        }
    }
}
