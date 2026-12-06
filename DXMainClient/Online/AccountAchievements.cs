#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

using ClientCore;
using ClientCore.Achievements;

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
            : "signed-out";

        public static AchievementManager CreateManager(AchievementCatalog catalog) =>
            new AchievementManager(ProgramConstants.GamePath, catalog.CloudSync ? catalog.WithProfile(Profile) : catalog);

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

        public static void ConfigureCurrentLaunch()
        {
            if (!LoadCatalog().CloudSync)
                return;

            string path = SafePath.CombineFilePath(ProgramConstants.GamePath, ProgramConstants.SPAWNER_SETTINGS);
            var spawn = new IniFile(path);
            bool replay = !string.IsNullOrEmpty(spawn.GetStringValue("Settings", "ReplayFile", ""));
            spawn.SetStringValue("AccountAchievements", "Profile", replay ? "replay" : Profile);
            spawn.SetBooleanValue("AccountAchievements", "Enabled", !replay && AccountSession.Kind == AccountKind.User && AccountSession.AccountId > 0);
            spawn.WriteIniFile();
        }

        public static void IsolateReplay(string path)
        {
            AchievementCatalog catalog = LoadCatalog();
            if (!catalog.Enabled || !catalog.CloudSync || !File.Exists(path))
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

                    var pending = manager.ReadMatches().Where(fields => fields.ContainsKey("ID") && fields.ContainsKey("House") &&
                        !acknowledged.Contains(MatchReceipt(fields))).ToList();
                    // Bound requests per refresh to stay below the account API's rate limit.
                    for (int request = 0; request < 16; request++)
                    {
                        var batch = pending.Take(8).ToArray();
                        ApiResult result = AccountsApi.SyncAchievementMatches(token, batch);
                        if (!result.Ok || result.GetInt("account_id") != accountId || !result.Data.HasValue)
                            return false;

                        JsonElement data = result.Data.Value;
                        var dates = data.GetProperty("completed_at").EnumerateObject().ToDictionary(entry => entry.Name, entry => entry.Value.GetInt64());
                        var progress = data.GetProperty("progress").EnumerateObject().ToDictionary(entry => entry.Name, entry => entry.Value.GetInt64());
                        manager.MergeCloudState(dates, progress);
                        if (batch.Length == 0)
                            return true;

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
