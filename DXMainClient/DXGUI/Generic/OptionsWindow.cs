using ClientCore.Extensions;
using ClientCore;
using DTAClient.Domain.Multiplayer.CnCNet;
using ClientGUI;
using DTAClient.DXGUI.Generic.OptionPanels;
using Microsoft.Xna.Framework;
using Rampastring.Tools;
using Rampastring.XNAUI;
using Rampastring.XNAUI.XNAControls;
using System;
using System.Collections.Generic;
using ClientUpdater;
using DTAClient.Domain;

namespace DTAClient.DXGUI.Generic
{
    public class OptionsWindow : XNAWindow
    {
        public OptionsWindow(WindowManager windowManager, GameCollection gameCollection,
            DirectDrawWrapperManager directDrawWrapperManager, TunnelHandler tunnelHandler) : base(windowManager)
        {
            this.gameCollection = gameCollection;
            this.directDrawWrapperManager = directDrawWrapperManager;
            this.tunnelHandler = tunnelHandler;
        }

        public event EventHandler OnForceUpdate;

        private const int DISPLAY_INDEX = 0;
        private const int AUDIO_INDEX = 1;
        private const int GAME_INDEX = 2;
        private const int CNCNET_INDEX = 3;
        private const int STORAGE_INDEX = 4;
        private const int UPDATER_INDEX = 5;
        private const int COMPONENTS_INDEX = 6;

        private XNAClientTabControl tabControl;
        private bool useWideLayout;

        private XNAOptionsPanel[] optionsPanels;
        private ComponentsPanel componentsPanel;

        private DisplayOptionsPanel displayOptionsPanel;
        private XNAControl topBar;

        private readonly GameCollection gameCollection;
        private readonly DirectDrawWrapperManager directDrawWrapperManager;
        private readonly TunnelHandler tunnelHandler;

        public override void Initialize()
        {
            Name = "OptionsWindow";
            useWideLayout = string.Equals(ClientConfiguration.Instance.LocalGame, "WOD", StringComparison.OrdinalIgnoreCase);
            int width = useWideLayout ? Math.Max(576, Math.Min(852, WindowManager.RenderResolutionX - 48)) : 576;
            int height = useWideLayout ? Math.Max(475, Math.Min(568, WindowManager.RenderResolutionY - 44)) : 475;
            ClientRectangle = new Rectangle(0, 0, width, height);
            BackgroundTexture = AssetLoader.LoadTextureUncached("optionsbg.png");

            const int tabCount = 7;
            int tabWidth = useWideLayout && Width >= 806 ? 110 : UIDesignConstants.BUTTON_WIDTH_78;
            int tabX = useWideLayout ? (Width - tabCount * tabWidth) / 2 : 12;

            tabControl = CompactHologramTabControl.Create(WindowManager);
            tabControl.Name = "tabControl";
            tabControl.ClientRectangle = new Rectangle(tabX, 12, 0, 23);
            tabControl.FontIndex = 1;
            tabControl.ClickSound = new EnhancedSoundEffect("button.wav");
            tabControl.AddTab("Display".L10N("Client:DTAConfig:TabDisplay"), tabWidth);
            tabControl.AddTab("Audio".L10N("Client:DTAConfig:TabAudio"), tabWidth);
            tabControl.AddTab("Game".L10N("Client:DTAConfig:TabGame"), tabWidth);
            tabControl.AddTab("CnCNet".L10N("Client:DTAConfig:TabCnCNet"), tabWidth);
            tabControl.AddTab("Storage".L10N("Client:DTAConfig:TabStorage"), tabWidth);
            tabControl.AddTab("Updater".L10N("Client:DTAConfig:TabUpdater"), tabWidth);
            tabControl.AddTab("Addons".L10N("Client:DTAConfig:TabAddons"), tabWidth);

            tabControl.SelectedTabIndex = DISPLAY_INDEX;
            tabControl.SelectedIndexChanged += TabControl_SelectedIndexChanged;

            var btnCancel = CompactHologramButton.Create(WindowManager);
            btnCancel.Name = "btnCancel";
            int buttonInset = useWideLayout ? 24 : 12;
            btnCancel.ClientRectangle = new Rectangle(Width - UIDesignConstants.BUTTON_WIDTH_92 - buttonInset,
                Height - 35, UIDesignConstants.BUTTON_WIDTH_92, UIDesignConstants.BUTTON_HEIGHT);
            btnCancel.Text = "Cancel".L10N("Client:DTAConfig:ButtonCancel");
            btnCancel.LeftClick += BtnBack_LeftClick;

            var btnSave = CompactHologramButton.Create(WindowManager);
            btnSave.Name = "btnSave";
            btnSave.ClientRectangle = new Rectangle(buttonInset, btnCancel.Y, UIDesignConstants.BUTTON_WIDTH_92, UIDesignConstants.BUTTON_HEIGHT);
            btnSave.Text = "Save".L10N("Client:DTAConfig:ButtonSave");
            btnSave.LeftClick += BtnSave_LeftClick;

            displayOptionsPanel = new DisplayOptionsPanel(WindowManager, UserINISettings.Instance, directDrawWrapperManager);
            componentsPanel = new ComponentsPanel(WindowManager, UserINISettings.Instance);
            var updaterOptionsPanel = new UpdaterOptionsPanel(WindowManager, UserINISettings.Instance);
            updaterOptionsPanel.OnForceUpdate += (s, e) => { Disable(); OnForceUpdate?.Invoke(this, EventArgs.Empty); };

            optionsPanels = new XNAOptionsPanel[]
            {
                displayOptionsPanel,
                new AudioOptionsPanel(WindowManager, UserINISettings.Instance),
                new GameOptionsPanel(WindowManager, UserINISettings.Instance, topBar),
                new CnCNetOptionsPanel(WindowManager, UserINISettings.Instance, gameCollection, tunnelHandler),
                new StorageOptionsPanel(WindowManager, UserINISettings.Instance),
                updaterOptionsPanel,
                componentsPanel,
            };

            if (ClientConfiguration.Instance.ModMode || Updater.UpdateMirrors == null || Updater.UpdateMirrors.Count < 1)
            {
                tabControl.Tabs[UPDATER_INDEX].Selectable = false;
                tabControl.Tabs[COMPONENTS_INDEX].Selectable = false;
            }
            else if (Updater.CustomComponents == null || Updater.CustomComponents.Count < 1)
                tabControl.Tabs[COMPONENTS_INDEX].Selectable = false;

            foreach (var panel in optionsPanels)
            {
                AddChild(panel);
                panel.Load();
                panel.Disable();
            }

            optionsPanels[DISPLAY_INDEX].Enable();

            AddChild(tabControl);
            AddChild(btnCancel);
            AddChild(btnSave);

            base.Initialize();

            CenterOnParent();
        }

        protected override void DrawPanel()
        {
            const int cornerSize = 40;
            var texture = BackgroundTexture;
            if (!useWideLayout || texture == null ||
                texture.Width <= cornerSize * 2 || texture.Height <= cornerSize * 2)
            {
                base.DrawPanel();
                return;
            }

            // Keep the corners and edge thickness at their native size.
            Span<int> sourceX = stackalloc int[] { 0, cornerSize, texture.Width - cornerSize, texture.Width };
            Span<int> sourceY = stackalloc int[] { 0, cornerSize, texture.Height - cornerSize, texture.Height };
            Span<int> targetX = stackalloc int[] { 0, cornerSize, Width - cornerSize, Width };
            Span<int> targetY = stackalloc int[] { 0, cornerSize, Height - cornerSize, Height };
            for (int y = 0; y < 3; y++)
            {
                for (int x = 0; x < 3; x++)
                {
                    var source = new Rectangle(sourceX[x], sourceY[y], sourceX[x + 1] - sourceX[x], sourceY[y + 1] - sourceY[y]);
                    var target = new Rectangle(targetX[x], targetY[y], targetX[x + 1] - targetX[x], targetY[y + 1] - targetY[y]);
                    DrawTexture(texture, source, target, RemapColor);
                }
            }
        }

        public void SetTopBar(XNAControl topBar) => this.topBar = topBar;

        /// <summary>
        /// Parses extra options defined by the modder
        /// from an INI file. Called from XNAWindow.SetAttributesFromINI.
        /// </summary>
        /// <param name="iniFile">The INI file.</param>
        protected override void GetINIAttributes(IniFile iniFile)
        {
            base.GetINIAttributes(iniFile);

            foreach (var panel in optionsPanels)
            {
                panel.ParseUserOptions(iniFile);
                if (useWideLayout)
                {
                    int bottom = OptionTextLayout.Reflow(panel.Children, panel.Width - 18);
                    OptionTextLayout.ScrollIfOverflowing(panel, bottom);
                }
            }
        }

        private void TabControl_SelectedIndexChanged(object sender, EventArgs e)
        {
            foreach (var panel in optionsPanels)
                panel.Disable();

            optionsPanels[tabControl.SelectedTabIndex].Enable();
            optionsPanels[tabControl.SelectedTabIndex].RefreshPanel();
        }

        private void BtnBack_LeftClick(object sender, EventArgs e)
        {
            if (Updater.IsComponentDownloadInProgress())
            {
                var msgBox = new XNAMessageBox(WindowManager, "Downloads in progress".L10N("Client:DTAConfig:DownloadingTitle"),
                    ("Optional component downloads are in progress. The downloads will be cancelled if you exit the Options menu.\n\n" +
                    "Are you sure you want to continue?").L10N("Client:DTAConfig:DownloadingText"), XNAMessageBoxButtons.YesNo);
                msgBox.Show();
                msgBox.YesClickedAction = ExitDownloadCancelConfirmation_YesClicked;

                return;
            }

            WindowManager.SoundPlayer.SetVolume(Convert.ToSingle(UserINISettings.Instance.ClientVolume));
            Disable();
        }

        private void ExitDownloadCancelConfirmation_YesClicked(XNAMessageBox messageBox)
        {
            componentsPanel.CancelAllDownloads();
            WindowManager.SoundPlayer.SetVolume(Convert.ToSingle(UserINISettings.Instance.ClientVolume));
            Disable();
        }

        private void BtnSave_LeftClick(object sender, EventArgs e)
        {
            if (Updater.IsComponentDownloadInProgress())
            {
                XNAMessageBox msgBox = new XNAMessageBox(WindowManager, "Downloads in progress".L10N("Client:DTAConfig:DownloadingTitle"),
                      ("Optional component downloads are in progress. The downloads will be cancelled if you exit the Options menu.\n\n" +
                      "Are you sure you want to continue?").L10N("Client:DTAConfig:DownloadingText"), XNAMessageBoxButtons.YesNo);
                msgBox.Show();
                msgBox.YesClickedAction = SaveDownloadCancelConfirmation_YesClicked;

                return;
            }

            SaveSettings();
        }

        private void SaveDownloadCancelConfirmation_YesClicked(XNAMessageBox messageBox)
        {
            componentsPanel.CancelAllDownloads();

            SaveSettings();
        }

        private void SaveSettings()
        {
            if (RefreshOptionPanels())
                return;

            bool restartRequired = false;
            int previousMaxKeptReplays = UserINISettings.Instance.MaxKeptReplays;
            int previousMaxReplayFolderSizeMB = UserINISettings.Instance.MaxReplayFolderSizeMB;

            try
            {
                foreach (var panel in optionsPanels)
                    restartRequired = panel.Save() || restartRequired;

                UserINISettings.Instance.SaveSettings();

                if (previousMaxKeptReplays != UserINISettings.Instance.MaxKeptReplays.Value ||
                    previousMaxReplayFolderSizeMB != UserINISettings.Instance.MaxReplayFolderSizeMB.Value)
                {
                    List<string> deletedReplays = ReplayManager.Prune();

                    if (deletedReplays.Count > 0)
                    {
                        XNAMessageBox.Show(WindowManager,
                            "Old Replays Cleaned Up".L10N("Client:DTAConfig:ReplayCleanupTitle"),
                            string.Format(("To satisfy the new replay limits, the following {0} old replays " +
                                "were deleted (protected replays are kept):\n\n{1}")
                                .L10N("Client:DTAConfig:ReplayCleanupText"),
                                deletedReplays.Count, string.Join("\n", deletedReplays)));
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.Log("Saving settings failed! Error message: " + ex.ToString());
                XNAMessageBox.Show(WindowManager, "Saving Settings Failed".L10N("Client:DTAConfig:SaveSettingFailTitle"),
                    "Saving settings failed! Error message:".L10N("Client:DTAConfig:SaveSettingFailText") + " " + ex.Message);
            }

            Disable();

            if (restartRequired)
            {
                var msgBox = new XNAMessageBox(WindowManager, "Restart Required".L10N("Client:DTAConfig:RestartClientTitle"),
                    ("The client needs to be restarted for some of the changes to take effect.\n\n" +
                    "Do you want to restart now?").L10N("Client:DTAConfig:RestartClientText"), XNAMessageBoxButtons.YesNo);
                msgBox.Show();
                msgBox.YesClickedAction = RestartMsgBox_YesClicked;
            }
        }

        private void RestartMsgBox_YesClicked(XNAMessageBox messageBox) => WindowManager.RestartGame();

        /// <summary>
        /// Refreshes the option panels to account for possible
        /// changes that could affect theirs functionality.
        /// Shows the popup to inform the user if needed.
        /// </summary>
        /// <returns>A bool that determines whether the 
        /// settings values were changed.</returns>
        private bool RefreshOptionPanels()
        {
            bool optionValuesChanged = false;

            foreach (var panel in optionsPanels)
                optionValuesChanged = panel.RefreshPanel() || optionValuesChanged;

            if (optionValuesChanged)
            {
                XNAMessageBox.Show(WindowManager, "Setting Value(s) Changed".L10N("Client:DTAConfig:SettingChangedTitle"),
                    ("One or more setting values are\n" +
                    "no longer available and were changed.\n\n" +
                    "You may want to verify the new setting\n" +
                    "values in client's options window.").L10N("Client:DTAConfig:SettingChangedText"));

                return true;
            }

            return false;
        }

        public void RefreshSettings()
        {
            foreach (var panel in optionsPanels)
                panel.Load();

            RefreshOptionPanels();

            foreach (var panel in optionsPanels)
                panel.Save();

            UserINISettings.Instance.SaveSettings();
        }

        public void Open()
        {
            foreach (var panel in optionsPanels)
                panel.Load();

            RefreshOptionPanels();

            componentsPanel.Open();

            Enable();
        }

        public void ToggleMainMenuOnlyOptions(bool enable)
        {
            foreach (var panel in optionsPanels)
            {
                panel.ToggleMainMenuOnlyOptions(enable);
            }
        }

        public void SwitchToCustomComponentsPanel()
        {
            foreach (var panel in optionsPanels)
                panel.Disable();

            tabControl.SelectedTabIndex = COMPONENTS_INDEX;
        }

        public void InstallCustomComponent(int id) => componentsPanel.InstallComponent(id);

        public void PostInit()
        {
            if (ClientConfiguration.Instance.ClientGameType == ClientType.TS)
                displayOptionsPanel.PostInit();
        }
    }
}
