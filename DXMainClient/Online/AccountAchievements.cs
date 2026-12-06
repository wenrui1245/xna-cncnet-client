#nullable enable

using System;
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

        public static void ConfigureSkirmishMap(IniFile map)
        {
            AchievementCatalog catalog = LoadCatalog();
            if (!catalog.Enabled || !catalog.CloudSync)
                return;

            map.SetBooleanValue("AchievementSystem", "Enabled", false);
            map.SetStringValue("AchievementSystem", "Profile", Profile);
            if (AccountSession.Kind != AccountKind.User || AccountSession.AccountId <= 0)
                return;

            string rules = SafePath.CombineFilePath(ProgramConstants.GetBaseResourcePath(), "AchievementsRules.ini");
            if (!File.Exists(rules))
                return;

            MapCodeHelper.ApplyMapCode(map, new IniFile(rules, new UTF8Encoding(false, true), applyBaseIni: false));
            map.SetStringValue("AchievementSystem", "Directory", catalog.Directory);
            map.SetStringValue("AchievementSystem", "ModID", catalog.ModId);
            map.SetStringValue("AchievementSystem", "Profile", Profile);
            map.SetStringValue("AchievementSystem", "File", catalog.File);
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
            ApiResult result = AccountsApi.SyncAchievements(token,
                manager.Snapshot.States.Where(state => state.Unlocked).Select(state => state.Definition.Id));
            if (!result.Ok || result.GetInt("account_id") != accountId || !result.Data.HasValue)
                return false;

            try
            {
                JsonElement unlocked = result.Data.Value.GetProperty("unlocked");
                manager.MergeCloudUnlocks(unlocked.EnumerateArray()
                    .Select(value => value.GetString() ?? string.Empty).ToArray());

                return true;
            }
            catch (Exception ex) when (ex is InvalidOperationException || ex is System.Collections.Generic.KeyNotFoundException)
            {
                return false;
            }
        }
    }
}