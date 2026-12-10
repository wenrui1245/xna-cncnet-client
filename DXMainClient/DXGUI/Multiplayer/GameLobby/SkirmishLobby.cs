using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

using ClientCore;
using ClientCore.Extensions;
using ClientCore.I18N;
using ClientCore.Statistics;

using ClientGUI;

using DTAClient.Domain;
using DTAClient.Domain.Multiplayer;
using DTAClient.DXGUI.Generic;

using Microsoft.Xna.Framework;

using Rampastring.Tools;
using Rampastring.XNAUI;
using Rampastring.XNAUI.XNAControls;

namespace DTAClient.DXGUI.Multiplayer.GameLobby
{
    public class SkirmishLobby : GameLobbyBase, ISwitchable
    {
        private const string SETTINGS_PATH = "Client/SkirmishSettings.ini";

        public SkirmishLobby(WindowManager windowManager, TopBar topBar, MapLoader mapLoader, DiscordHandler discordHandler, Random random)
            : base(windowManager, "SkirmishLobby", mapLoader, false, discordHandler, random)
        {
            this.topBar = topBar;
            this.random = random;
        }

        public event EventHandler Exited;

        private Random random;

        TopBar topBar;

        private XNALabel lblMapPreviewHint;

        public override void Initialize()
        {
            base.Initialize();

            if (string.Equals(ClientConfiguration.Instance.LocalGame, "WOD", StringComparison.OrdinalIgnoreCase))
            {
                ReflowGameOptions();
                RegisterChallengePresets();
            }

            MapPreviewBox.EnablePreviewZoom();

            lblMapPreviewHint = new XNALabel(WindowManager)
            {
                Name = nameof(lblMapPreviewHint),
                FontIndex = 0,
                TextColor = new Color(180, 205, 215),
                Text = "Click the map preview to enlarge it".L10N("Client:Main:MapPreviewEnlargeHint")
            };
            AddChild(lblMapPreviewHint);

            RandomSeed = random.Next();

            //InitPlayerOptionDropdowns(128, 98, 90, 48, 55, new Point(6, 24));
            InitPlayerOptionDropdowns();

            btnLeaveGame.Text = "Main Menu".L10N("Client:Main:MainMenu");

            //MapPreviewBox.EnableContextMenu = true;

            const string spectatorName = "Spectator";
            AddSideToDropDown(ddPlayerSides[0], spectatorName, spectatorName.L10N("Client:Sides:SpectatorSide"), AssetLoader.LoadTexture("spectatoricon.png"));

            MapPreviewBox.LocalStartingLocationSelected += MapPreviewBox_LocalStartingLocationSelected;
            MapPreviewBox.StartingLocationApplied += MapPreviewBox_StartingLocationApplied;

            WindowManager.CenterControlOnScreen(this);

            LoadSettings();

            CopyPlayerDataToUI();

            ProgramConstants.PlayerNameChanged += ProgramConstants_PlayerNameChanged;
            ddPlayerSides[0].SelectedIndexChanged += PlayerSideChanged;

            PlayerExtraOptionsPanel?.SetIsHost(true);
        }

        private void RegisterChallengePresets()
        {
            if (loadOrSaveGameOptionPresetWindow == null)
                return;

            foreach (var challenge in SkirmishChallengePreset.All)
            {
                string name = challenge.EnglishName.L10N($"INI:Achievements:{challenge.AchievementId}:Name");
                string description = Translation.Instance.LookUp($"INI:Achievements:{challenge.AchievementId}:Description", string.Empty);
                loadOrSaveGameOptionPresetWindow.AddBuiltInPreset(name, description, () => LoadChallengePreset(challenge, name));
            }
        }

        private void LoadChallengePreset(SkirmishChallengePreset challenge, string name)
        {
            GameOptionPreset options = BuildChallengeOptions(challenge);
            int[] opponentSides = challenge.Countries?.Select(country =>
                ddPlayerSides[0].Items.FindIndex(item => string.Equals(item.Tag as string, country, StringComparison.OrdinalIgnoreCase)))
                .ToArray() ?? new int[challenge.OpponentCount];

            if (options == null || opponentSides.Any(side => side < 0))
            {
                AddNotice("This challenge is unavailable because a required game option or country is missing.".L10N("Client:Main:ChallengePresetUnavailable"));
                return;
            }

            var candidateMaps = GameModeMaps.Where(map => map.Map.Official)
                .OrderByDescending(map => map.GameMode.Name == GameModeNames.Canonical("Standard"))
                .ThenBy(map => map.MaxPlayers)
                .ThenBy(map => map.Map.BaseFilePath, StringComparer.Ordinal);
            var candidates = candidateMaps.Prepend(GameModeMap).Distinct();
            int preferredSide = IsPlayerSpectator(Players[0]) ? 0 : Players[0].SideId;
            var checkBoxes = options.GetCheckBoxValues();
            var dropDowns = options.GetDropDownValues();
            var selection = candidates
                .Where(map => IsChallengeMapCompatible(map, challenge, opponentSides, checkBoxes, dropDowns))
                .Select(map => (Map: map, PlayerSide: GetChallengePlayerSide(map, preferredSide, opponentSides)))
                .FirstOrDefault(choice => choice.PlayerSide >= 0);

            if (selection.Map == null)
            {
                AddNotice(string.Format("No skirmish map supports the required settings and {0} players for this challenge."
                    .L10N("Client:Main:ChallengePresetNoMap"), challenge.OpponentCount + 1));
                return;
            }

            bool mapChanged = selection.Map != GameModeMap;
            if (mapChanged)
            {
                GameModeMap = selection.Map;
                RefreshMapSelectionUI();
            }

            if (PlayerExtraOptionsPanel != null)
            {
                PlayerExtraOptionsPanel.UseTeamStartMappings = false;
                if (challenge.UnitedSeven)
                    PlayerExtraOptionsPanel.ForcedNoTeams = false;
                if (challenge.Countries != null)
                    PlayerExtraOptionsPanel.ForcedRandomSides = false;
            }

            Players[0].TeamId = 0;
            Players[0].SideId = selection.PlayerSide;
            AIPlayers.Clear();
            foreach (int side in opponentSides)
            {
                AIPlayers.Add(new PlayerInfo(AILevelToName(PlayerInfo.HardAILevel), side, 0, 0, challenge.UnitedSeven ? 1 : 0)
                {
                    IsAI = true,
                    AILevel = PlayerInfo.HardAILevel
                });
            }

            CopyPlayerDataToUI();
            ApplyGameOptionPreset(options);
            foreach (var dropDown in DropDowns)
            {
                if (dropDown.AllowDropDown && dropDowns.TryGetValue(dropDown.Name, out int index))
                    dropDown.UserSelectedIndex = index;
            }

            string message = mapChanged
                ? "Loaded {0}. The map was changed to {1}.".L10N("Client:Main:ChallengePresetLoadedWithMap")
                : "Loaded {0}.".L10N("Client:Main:ChallengePresetLoaded");
            AddNotice(string.Format(message, name, selection.Map.Map.Name));
        }

        private GameOptionPreset BuildChallengeOptions(SkirmishChallengePreset challenge)
        {
            var options = new GameOptionPreset(challenge.AchievementId);
            foreach (var entry in challenge.GetCheckBoxValues())
            {
                if (!CheckBoxes.Any(option => option.Name == entry.Key))
                    return null;
                options.AddCheckBoxValue(entry.Key, entry.Value);
            }

            if (challenge.UnitedSeven)
            {
                foreach (var entry in SkirmishChallengePreset.UnitedSevenDropDowns)
                {
                    var dropDown = DropDowns.Find(option => option.Name == entry.Key);
                    int index = dropDown?.Items.FindIndex(item => string.Equals(
                        (item.Tag as string)?.Replace('\\', '/'), entry.Value, StringComparison.OrdinalIgnoreCase)) ?? -1;
                    if (index < 0)
                        return null;
                    options.AddDropDownValue(entry.Key, index);
                }
            }

            return options;
        }

        private bool IsChallengeMapCompatible(GameModeMap map, SkirmishChallengePreset challenge, int[] opponentSides,
            Dictionary<string, bool> checkBoxes, Dictionary<string, int> dropDowns)
        {
            int playerCount = challenge.OpponentCount + 1;
            if (map == null || map.IsCoop || map.CoopInfo != null || map.HumanPlayersOnly || map.MultiplayerOnly ||
                map.MaxPlayers < playerCount || (map.EnforceMinPlayers && map.MinPlayers > playerCount) ||
                (challenge.UnitedSeven && map.ForceNoTeams))
                return false;

            var bannedCountries = map.GameMode.DisallowedPlayerSides.Concat(map.GameMode.DisallowedComputerPlayerSides).ToHashSet();
            if (opponentSides.Any(side => side >= RandomSelectorCount && bannedCountries.Contains(side - RandomSelectorCount)) ||
                (challenge.UnitedSeven && SideCount - bannedCountries.Count < 2))
                return false;

            return MatchForcedOptions(checkBoxes, map.GameMode.ForcedCheckBoxValues.Concat(map.Map.ForcedCheckBoxValues)) &&
                MatchForcedOptions(dropDowns, map.GameMode.ForcedDropDownValues.Concat(map.Map.ForcedDropDownValues));
        }

        private static bool MatchForcedOptions<T>(Dictionary<string, T> values, IEnumerable<KeyValuePair<string, T>> forced)
            => forced.GroupBy(option => option.Key).All(group => !values.TryGetValue(group.Key, out T value) ||
                EqualityComparer<T>.Default.Equals(value, group.Last().Value));

        private int GetChallengePlayerSide(GameModeMap map, int preferredSide, int[] opponentSides)
        {
            var bannedCountries = map.GameMode.DisallowedPlayerSides.Concat(map.GameMode.DisallowedHumanPlayerSides).ToHashSet();
            if (opponentSides[0] == 0)
                return bannedCountries.Contains(preferredSide - RandomSelectorCount) ? 0 : preferredSide;

            // Speedrunning the Superpowers requires a country outside the opponent roster.
            var eligibleSides = Enumerable.Range(RandomSelectorCount, SideCount)
                .Where(side => !opponentSides.Contains(side) && !bannedCountries.Contains(side - RandomSelectorCount));
            return eligibleSides.Contains(preferredSide) ? preferredSide : eligibleSides.DefaultIfEmpty(-1).First();
        }

        private void ReflowGameOptions()
        {
            var panel = FindChild<XNAPanel>("GameOptionsPanel", optional: true);
            if (panel == null)
                return;

            var controls = panel.Children.Where(control => control.Visible).ToArray();
            var columns = new List<int>();
            foreach (int x in controls.Where(control => control is GameLobbyCheckBox || control is GameLobbyDropDown)
                .Select(control => control.X).Distinct().OrderBy(x => x))
            {
                // A small indent belongs to the same column as the option above it.
                if (columns.Count == 0 || x - columns[columns.Count - 1] >= 28)
                    columns.Add(x);
            }

            if (columns.Count == 0)
                return;

            columns[0] = Math.Min(columns[0], controls.Min(control => control.X));
            int bottom = 0;
            for (int i = 0; i < columns.Count; i++)
            {
                int left = columns[i];
                int next = i + 1 < columns.Count ? columns[i + 1] : panel.Width;
                int right = next - (i + 1 < columns.Count ? 6 : 16);
                var column = controls.Where(control => control.X >= left && control.X < next).ToArray();
                int columnBottom = ReflowGameOptionColumn(column, right, btnSaveLoadGameOptions);
                bottom = Math.Max(bottom, columnBottom);
            }

            OptionTextLayout.ScrollIfOverflowing(panel, bottom);
        }

        private static int ReflowGameOptionColumn(XNAControl[] column, int right, XNAClientButton presets)
        {
            var checkBoxes = column.OfType<GameLobbyCheckBox>().OrderBy(checkBox => checkBox.Y).ToArray();
            if (checkBoxes.Length == 0 || column.Any(control => control is not GameLobbyCheckBox && control != presets))
                return OptionTextLayout.Reflow(column, right);

            const int rowHeight = 24;
            const int rowGap = 6;
            int y = checkBoxes[0].Y;
            foreach (var checkBox in checkBoxes)
            {
                OptionTextLayout.WrapCaption(checkBox, right - checkBox.X);
                checkBox.Y = y;
                y += Math.Max(rowHeight, checkBox.Height + rowGap);
            }

            int bottom = checkBoxes[checkBoxes.Length - 1].Bottom;
            if (column.Contains(presets))
            {
                presets.Y = bottom + 12;
                OptionTextLayout.WrapCaption(presets, right - presets.X);
                bottom = presets.Bottom;
            }

            return bottom;
        }

        public override void Update(GameTime gameTime)
        {
            base.Update(gameTime);

            int left = Math.Max(lblMapName.Right, lblGameMode.Right) + 12;
            int right = Math.Min(lblMapAuthor.X, lblMapSize.X) - 12;
            lblMapPreviewHint.Visible = Map != null && right - left >= lblMapPreviewHint.Width;
            lblMapPreviewHint.X = Math.Max(left, Math.Min(right - lblMapPreviewHint.Width,
                MapPreviewBox.X + (MapPreviewBox.Width - lblMapPreviewHint.Width) / 2));
            lblMapPreviewHint.Y = lblMapName.Y +
                (Math.Max(lblGameMode.Bottom, lblMapSize.Bottom) - lblMapName.Y - lblMapPreviewHint.Height) / 2;
        }

        protected override void ToggleFavoriteMap()
        {
            base.ToggleFavoriteMap();

            if (GameModeMap != null && GameModeMap.IsFavorite)
                return;

            RefreshForFavoriteMapRemoved();
        }

        protected override void AddNotice(string message, Color color)
        {
            XNAMessageBox.Show(WindowManager, "Message".L10N("Client:Main:MessageTitle"), message);
        }

        protected override void OnEnabledChanged(object sender, EventArgs args)
        {
            base.OnEnabledChanged(sender, args);
            if (Enabled)
                UpdateDiscordPresence(true);
            else
                ResetDiscordPresence();
        }

        private void ProgramConstants_PlayerNameChanged(object sender, EventArgs e)
        {
            Players[0].Name = ProgramConstants.PLAYERNAME;
            CopyPlayerDataToUI();
        }

        private void MapPreviewBox_StartingLocationApplied(object sender, EventArgs e)
        {
            CopyPlayerDataToUI();
        }

        private void MapPreviewBox_LocalStartingLocationSelected(object sender, LocalStartingLocationEventArgs e)
        {
            Players[0].StartingLocation = e.StartingLocationIndex + 1;
            CopyPlayerDataToUI();
        }

        private string CheckGameValidity()
        {
            int totalPlayerCount = Players.Count(p => p.SideId < ddPlayerSides[0].Items.Count - 1)
                + AIPlayers.Count;

            if (GameModeMap.MultiplayerOnly)
            {
                return string.Format("{0} can only be played on CnCNet and LAN.".L10N("Client:Main:GameModeMultiplayerOnly"),
                    GameModeMap.ToString());
            }

            if (GameModeMap.EnforceMinPlayers && totalPlayerCount < GameModeMap.MinPlayers)
            {
                return string.Format("{0} cannot be played with less than {1} players.".L10N("Client:Main:GameModeInsufficientPlayers"),
                    GameModeMap.ToString(), GameModeMap.MinPlayers);
            }

            if (GameModeMap.EnforceMaxPlayers)
            {
                if (totalPlayerCount > GameModeMap.MaxPlayers)
                {
                    return string.Format("{0} cannot be played with more than {1} players.".L10N("Client:Main:TooManyPlayers"),
                        GameModeMap.ToString(), GameModeMap.MaxPlayers);
                }

                IEnumerable<PlayerInfo> concatList = Players.Concat(AIPlayers);

                foreach (PlayerInfo pInfo in concatList)
                {
                    if (pInfo.StartingLocation == 0)
                        continue;

                    if (concatList.Count(p => p.StartingLocation == pInfo.StartingLocation) > 1)
                    {
                        return "Multiple players cannot share the same starting location on the selected map.".L10N("Client:Main:StartLocationOccupied");
                    }
                }
            }

            if (GameModeMap.IsCoop && Players[0].SideId == ddPlayerSides[0].Items.Count - 1)
            {
                return "Co-op missions cannot be spectated. You'll have to show a bit more effort to cheat here.".L10N("Client:Main:CoOpMissionSpectatorPrompt");
            }

            var teamMappingsError = GetTeamMappingsError();
            if (!string.IsNullOrEmpty(teamMappingsError))
                return teamMappingsError;

            return null;
        }

        protected override void BtnLaunchGame_LeftClick(object sender, EventArgs e)
        {
            string error = CheckGameValidity();

            if (error == null)
            {
                SaveSettings();
                StartGameOrShowError();
                return;
            }

            XNAMessageBox.Show(WindowManager, "Cannot launch game".L10N("Client:Main:LaunchGameErrorTitle"), error);
        }

        protected override void BtnLeaveGame_LeftClick(object sender, EventArgs e)
        {
            Exited?.Invoke(this, EventArgs.Empty);

            PlayerExtraOptionsPanel?.Disable();
            Disable();

            topBar.RemovePrimarySwitchable(this);
            ResetDiscordPresence();
        }

        private void PlayerSideChanged(object sender, EventArgs e)
        {
            UpdateDiscordPresence();
        }

        protected override void UpdateDiscordPresence(bool resetTimer = false)
        {
            if (discordHandler == null || Map == null || GameMode == null || !Initialized)
                return;

            int playerIndex = Players.FindIndex(p => p.Name == ProgramConstants.PLAYERNAME);
            if (playerIndex >= MAX_PLAYER_COUNT || playerIndex < 0)
                return;

            XNAClientDropDown sideDropDown = ddPlayerSides[playerIndex];
            if (sideDropDown.SelectedItem == null)
                return;

            string side = (string)sideDropDown.SelectedItem.Tag;
            string currentState = ProgramConstants.IsInGame ? "In Game" : "Setting Up";

            discordHandler.UpdatePresence(
                Map.UntranslatedName, GameMode.UntranslatedUIName, currentState, side, resetTimer);
        }

        protected override bool AllowPlayerOptionsChange()
        {
            return true;
        }

        protected override int GetDefaultMapRankIndex(GameModeMap gameModeMap)
        {
            return StatisticsManager.Instance.GetSkirmishRankForDefaultMap(gameModeMap.Map.UntranslatedName, gameModeMap.MaxPlayers);
        }

        protected override void GameProcessExited()
        {
            base.GameProcessExited();

            DdGameModeMapFilter_SelectedIndexChanged(null, EventArgs.Empty); // Refresh ranks

            RandomSeed = random.Next();
        }

        public void Open()
        {
            topBar.AddPrimarySwitchable(this);
            Enable();
        }

        public void SwitchOn()
        {
            Enable();
        }

        public void SwitchOff()
        {
            Disable();
        }

        public string GetSwitchName()
        {
            return "Skirmish Lobby".L10N("Client:Main:SkirmishLobby");
        }

        /// <summary>
        /// Saves skirmish settings to an INI file on the file system.
        /// </summary>
        private void SaveSettings()
        {
            try
            {
                FileInfo settingsFileInfo = SafePath.GetFile(ProgramConstants.GamePath, SETTINGS_PATH);

                // Delete the file so we don't keep potential extra AI players that already exist in the file
                settingsFileInfo.Delete();

                var skirmishSettingsIni = new IniFile(settingsFileInfo.FullName);

                skirmishSettingsIni.SetStringValue("Player", "Info", Players[0].ToString());

                for (int i = 0; i < AIPlayers.Count; i++)
                {
                    skirmishSettingsIni.SetStringValue("AIPlayers", i.ToString(), AIPlayers[i].ToString());
                }

                skirmishSettingsIni.SetStringValue("Settings", "Map", Map?.SHA1 ?? string.Empty);
                skirmishSettingsIni.SetStringValue("Settings", "GameModeMapFilter", ddGameModeMapFilter.SelectedItem?.Text);
                skirmishSettingsIni.SetIntValue("Settings", "Difficulty", PreviousSelectedDifficulty);

                if (ClientConfiguration.Instance.SaveSkirmishGameOptions)
                {
                    foreach (GameLobbyDropDown dd in DropDowns)
                    {
                        skirmishSettingsIni.SetStringValue("GameOptions", dd.Name, dd.UserSelectedIndex + "");
                    }

                    foreach (GameLobbyCheckBox cb in CheckBoxes)
                    {
                        skirmishSettingsIni.SetStringValue("GameOptions", cb.Name, cb.Checked.ToString());
                    }
                }

                skirmishSettingsIni.WriteIniFile();
            }
            catch (Exception ex)
            {
                Logger.Log("Saving skirmish settings failed! Reason: " + ex.ToString());

#if DEBUG
                Debugger.Break();
#endif
            }
        }

        /// <summary>
        /// Loads skirmish settings from an INI file on the file system.
        /// </summary>
        private void LoadSettings()
        {
            if (!SafePath.GetFile(ProgramConstants.GamePath, SETTINGS_PATH).Exists)
            {
                InitDefaultSettings();
                return;
            }

            var skirmishSettingsIni = new IniFile(SafePath.CombineFilePath(ProgramConstants.GamePath, SETTINGS_PATH));

            string gameModeMapFilterName = skirmishSettingsIni.GetStringValue("Settings", "GameModeMapFilter", string.Empty);
            if (string.IsNullOrEmpty(gameModeMapFilterName))
                gameModeMapFilterName = skirmishSettingsIni.GetStringValue("Settings", "GameMode", string.Empty); // legacy

            var gameModeMapFilter = ddGameModeMapFilter.Items.Find(i => i.Text == gameModeMapFilterName)?.Tag as GameModeMapFilter;
            if (gameModeMapFilter == null)
            {
                string modeName = GameModeNames.Canonical(gameModeMapFilterName);
                GameMode mode = GameModeMaps.GameModes.FirstOrDefault(gm => gm.Name == modeName);
                if (mode != null)
                    gameModeMapFilter = ddGameModeMapFilter.Items.Find(i => i.Text == mode.UIName)?.Tag as GameModeMapFilter;
            }

            if (gameModeMapFilter == null || !gameModeMapFilter.Any())
                gameModeMapFilter = GetDefaultGameModeMapFilter();

            var gameModeMap = gameModeMapFilter.GetGameModeMaps().FirstOrDefault();

            if (gameModeMap != null)
            {
                GameModeMap = gameModeMap;

                ddGameModeMapFilter.SelectedIndex = ddGameModeMapFilter.Items.FindIndex(i => i.Tag == gameModeMapFilter);
                PreviousSelectedDifficulty = skirmishSettingsIni.GetIntValue("Settings", "Difficulty", 0);

                if (GameModeMap.GameMode != null && GameModeMap.GameMode.UseDifficultyDropDown == true && ddDifficulty != null)
                    ddDifficulty.SelectedIndex = PreviousSelectedDifficulty;

                string mapSHA1 = skirmishSettingsIni.GetStringValue("Settings", "Map", string.Empty);

                int gameModeMapIndex = GetSortedGameModeMaps().FindIndex(gmm => gmm.Map.SHA1 == mapSHA1);

                if (gameModeMapIndex > -1)
                {
                    lbGameModeMapList.SelectedIndex = gameModeMapIndex;

                    while (gameModeMapIndex > lbGameModeMapList.LastIndex)
                        lbGameModeMapList.TopIndex++;
                }
            }
            else
                LoadDefaultGameModeMap();

            var player = PlayerInfo.FromString(skirmishSettingsIni.GetStringValue("Player", "Info", string.Empty));

            if (player == null)
            {
                Logger.Log("Failed to load human player information from skirmish settings!");
                InitDefaultSettings();
                return;
            }

            CheckLoadedPlayerVariableBounds(player);

            player.Name = ProgramConstants.PLAYERNAME;
            Players.Add(player);

            List<string> keys = skirmishSettingsIni.GetSectionKeys("AIPlayers");

            if (keys == null)
            {
                keys = new List<string>(); // No point skip parsing all settings if only AI info is missing.
                //Logger.Log("AI player information doesn't exist in skirmish settings!");
                //InitDefaultSettings();
                //return;
            }

            bool AIAllowed = GameModeMap != null && !GameModeMap.HumanPlayersOnly;
            foreach (string key in keys)
            {
                if (!AIAllowed) break;
                var aiPlayer = PlayerInfo.FromString(skirmishSettingsIni.GetStringValue("AIPlayers", key, string.Empty));

                CheckLoadedPlayerVariableBounds(aiPlayer, true);

                if (aiPlayer == null)
                {
                    Logger.Log("Failed to load AI player information from skirmish settings!");
                    InitDefaultSettings();
                    return;
                }

                if (AIPlayers.Count < MAX_PLAYER_COUNT - 1)
                    AIPlayers.Add(aiPlayer);
            }

            if (ClientConfiguration.Instance.SaveSkirmishGameOptions)
            {
                foreach (GameLobbyDropDown dd in DropDowns)
                {
                    // Maybe we should build an union of the game mode and map
                    // forced options, we'd have less repetitive code that way

                    if (GameMode != null)
                    {
                        int gameModeMatchIndex = GameMode.ForcedDropDownValues.FindIndex(p => p.Key.Equals(dd.Name));
                        if (gameModeMatchIndex > -1)
                        {
                            Logger.Log("Dropdown '" + dd.Name + "' has forced value in gamemode - saved settings ignored.");
                            continue;
                        }
                    }

                    if (Map != null)
                    {
                        int gameModeMatchIndex = Map.ForcedDropDownValues.FindIndex(p => p.Key.Equals(dd.Name));
                        if (gameModeMatchIndex > -1)
                        {
                            Logger.Log("Dropdown '" + dd.Name + "' has forced value in map - saved settings ignored.");
                            continue;
                        }
                    }

                    dd.UserSelectedIndex = skirmishSettingsIni.GetIntValue("GameOptions", dd.Name, dd.UserSelectedIndex);

                    if (dd.UserSelectedIndex > -1 && dd.UserSelectedIndex < dd.Items.Count)
                        dd.SelectedIndex = dd.UserSelectedIndex;
                }

                foreach (GameLobbyCheckBox cb in CheckBoxes)
                {
                    if (GameMode != null)
                    {
                        int gameModeMatchIndex = GameMode.ForcedCheckBoxValues.FindIndex(p => p.Key.Equals(cb.Name));
                        if (gameModeMatchIndex > -1)
                        {
                            Logger.Log("Checkbox '" + cb.Name + "' has forced value in gamemode - saved settings ignored.");
                            continue;
                        }
                    }

                    if (Map != null)
                    {
                        int gameModeMatchIndex = Map.ForcedCheckBoxValues.FindIndex(p => p.Key.Equals(cb.Name));
                        if (gameModeMatchIndex > -1)
                        {
                            Logger.Log("Checkbox '" + cb.Name + "' has forced value in map - saved settings ignored.");
                            continue;
                        }
                    }

                    cb.Checked = skirmishSettingsIni.GetBooleanValue("GameOptions", cb.Name, cb.Checked);
                }
            }
        }

        /// <summary>
        /// Checks that a player's color, team and starting location
        /// don't exceed allowed bounds.
        /// </summary>
        /// <param name="pInfo">The PlayerInfo.</param>
        private void CheckLoadedPlayerVariableBounds(PlayerInfo pInfo, bool isAIPlayer = false)
        {
            int sideCount = SideCount + RandomSelectorCount;
            if (isAIPlayer) sideCount--;

            if (pInfo.SideId < 0 || pInfo.SideId > sideCount)
            {
                pInfo.SideId = 0;
            }

            if (pInfo.ColorId < 0 || pInfo.ColorId > MPColors.Count)
            {
                pInfo.ColorId = 0;
            }

            if (pInfo.TeamId < 0 || pInfo.TeamId >= ddPlayerTeams[0].Items.Count ||
                (!(GameModeMap?.IsCoop ?? false)) && (GameModeMap?.ForceNoTeams ?? false))
            {
                pInfo.TeamId = 0;
            }

            if (pInfo.StartingLocation < 0 || pInfo.StartingLocation > MAX_PLAYER_COUNT ||
                (GameModeMap?.ForceRandomStartLocations ?? false))
            {
                pInfo.StartingLocation = 0;
            }
        }

        private void InitDefaultSettings()
        {
            Players.Clear();
            AIPlayers.Clear();

            Players.Add(new PlayerInfo(ProgramConstants.PLAYERNAME, 0, 0, 0, 0));
            PlayerInfo aiPlayer = new PlayerInfo(ProgramConstants.AI_PLAYER_NAMES[0], 0, 0, 0, 0);
            aiPlayer.IsAI = true;
            aiPlayer.AILevel = 0;
            AIPlayers.Add(aiPlayer);

            LoadDefaultGameModeMap();
        }

        protected override void UpdateMapPreviewBoxEnabledStatus()
        {
            MapPreviewBox.EnableContextMenu = GameModeMap != null && !(GameModeMap.ForceRandomStartLocations || GetPlayerExtraOptions().IsForceRandomStarts);
            MapPreviewBox.EnableStartLocationSelection = MapPreviewBox.EnableContextMenu;
        }

        protected override bool UpdateLaunchGameButtonStatus()
        {
            btnLaunchGame.Enabled = base.UpdateLaunchGameButtonStatus() && GameMode != null && Map != null;
            return btnLaunchGame.Enabled;
        }
    }
}
