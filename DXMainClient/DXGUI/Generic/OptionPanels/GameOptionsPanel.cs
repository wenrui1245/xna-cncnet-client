using ClientCore;
using DTAClient.Domain;
using DTAClient.Domain.Multiplayer.CnCNet;
using DTAClient.DXGUI.Multiplayer.CnCNet;
using DTAClient.Online;
using ClientGUI;
using ClientCore.Extensions;
using ClientGUI.Settings;
using Microsoft.Xna.Framework;
using Rampastring.Tools;
using Rampastring.XNAUI;
using Rampastring.XNAUI.XNAControls;
using System;
using System.Collections.Generic;
using System.Linq;

namespace DTAClient.DXGUI.Generic.OptionPanels
{
    class GameOptionsPanel : XNAOptionsPanel
    {

        private const string TEXT_BACKGROUND_COLOR_TRANSPARENT = "0";
        private const string TEXT_BACKGROUND_COLOR_BLACK = "12";
        private const int MAX_SCROLL_RATE = 6;

        public GameOptionsPanel(WindowManager windowManager, UserINISettings iniSettings, XNAControl topBar)
            : base(windowManager, iniSettings)
        {
            this.topBar = topBar;
        }

        private XNALabel lblScrollRateValue;

        private XNATrackbar trbScrollRate;
        private XNAClientCheckBox chkTargetLines;
        private XNAClientCheckBox chkScrollCoasting;
        private XNAClientCheckBox chkTooltips;
        private XNAClientCheckBox chkAltToUndeploy;
        private XNAClientCheckBox chkBlackChatBackground;
        private XNAClientCheckBox chkShowHiddenObjects;
        private XNAClientCheckBox chkRecordReplays;
        private XNAClientButton btnUserCenter;
        private XNAClientButton btnConfigureHotkeys;

        private XNAControl topBar;

        private UserCenterWindow userCenterWindow;

        private HotkeyConfigurationWindow hotkeyConfigWindow;

        public override void Initialize()
        {
            base.Initialize();

            Name = "GameOptionsPanel";

            var lblScrollRate = new XNALabel(WindowManager);
            lblScrollRate.Name = nameof(lblScrollRate);
            lblScrollRate.ClientRectangle = new Rectangle(12,
                14, 0, 0);
            lblScrollRate.Text = "Scroll Rate:".L10N("Client:DTAConfig:ScrollRate");

            lblScrollRateValue = new XNALabel(WindowManager);
            lblScrollRateValue.Name = nameof(lblScrollRateValue);
            lblScrollRateValue.FontIndex = 1;
            lblScrollRateValue.Text = "0";
            lblScrollRateValue.ClientRectangle = new Rectangle(
                Width - lblScrollRateValue.Width - 12,
                lblScrollRate.Y, 0, 0);

            trbScrollRate = new XNATrackbar(WindowManager);
            trbScrollRate.Name = nameof(trbScrollRate);
            trbScrollRate.ClientRectangle = new Rectangle(
                lblScrollRate.Right + 32,
                lblScrollRate.Y - 2,
                lblScrollRateValue.X - lblScrollRate.Right - 47,
                22);
            trbScrollRate.BackgroundTexture = AssetLoader.CreateTexture(new Color(0, 0, 0, 128), 2, 2);
            trbScrollRate.MinValue = 0;
            trbScrollRate.MaxValue = MAX_SCROLL_RATE;
            trbScrollRate.ValueChanged += TrbScrollRate_ValueChanged;

            chkScrollCoasting = new SettingCheckBox(WindowManager, true, UserINISettings.OPTIONS, "ScrollMethod", true, "0", "1");
            chkScrollCoasting.Name = nameof(chkScrollCoasting);
            chkScrollCoasting.ClientRectangle = new Rectangle(
                lblScrollRate.X,
                trbScrollRate.Bottom + 20, 0, 0);
            chkScrollCoasting.Text = "Scroll Coasting".L10N("Client:DTAConfig:ScrollCoasting");

            chkTargetLines = new SettingCheckBox(WindowManager, true, UserINISettings.OPTIONS, "UnitActionLines");
            chkTargetLines.Name = nameof(chkTargetLines);
            chkTargetLines.ClientRectangle = new Rectangle(
                lblScrollRate.X,
                chkScrollCoasting.Bottom + 5, 0, 0);
            chkTargetLines.Text = "Target Lines".L10N("Client:DTAConfig:TargetLines");

            chkTooltips = new SettingCheckBox(WindowManager, true, UserINISettings.OPTIONS, "ToolTips");
            chkTooltips.Name = nameof(chkTooltips);

            btnUserCenter = new XNAClientButton(WindowManager);
            btnUserCenter.Name = nameof(btnUserCenter);
            btnUserCenter.Text = "Open User Center".L10N("Client:DTAConfig:WoDOpenUserCenter");
            btnUserCenter.LeftClick += BtnUserCenter_LeftClick;

            if (ClientConfiguration.Instance.ClientGameType == ClientType.TS)
            {
                chkTooltips.ClientRectangle = new Rectangle(
                    lblScrollRate.X,
                    chkTargetLines.Bottom + 5, 0, 0);
                chkTooltips.Text = "Tooltips".L10N("Client:DTAConfig:Tooltips");
            }
            else
            {
                chkShowHiddenObjects = new SettingCheckBox(WindowManager, true, UserINISettings.OPTIONS, "ShowHidden");
                chkShowHiddenObjects.Name = nameof(chkShowHiddenObjects);
                chkShowHiddenObjects.ClientRectangle = new Rectangle(
                    lblScrollRate.X,
                    chkTargetLines.Bottom + 5, 0, 0);
                chkShowHiddenObjects.Text = "Show Hidden Objects".L10N("Client:DTAConfig:YRShowHidden");

                chkTooltips.ClientRectangle = new Rectangle(
                    lblScrollRate.X,
                    chkShowHiddenObjects.Bottom + 5, 0, 0);
                chkTooltips.Text = "Tooltips".L10N("Client:DTAConfig:Tooltips");

                AddChild(chkShowHiddenObjects);
            }

            if (ClientConfiguration.Instance.ClientGameType == ClientType.TS)
            {
                chkBlackChatBackground = new SettingCheckBox(WindowManager, false, UserINISettings.OPTIONS, "TextBackgroundColor", true, TEXT_BACKGROUND_COLOR_BLACK, TEXT_BACKGROUND_COLOR_TRANSPARENT);
                chkBlackChatBackground.Name = nameof(chkBlackChatBackground);
                chkBlackChatBackground.ClientRectangle = new Rectangle(
                    chkScrollCoasting.X,
                    chkTooltips.Bottom + 5, 0, 0);
                chkBlackChatBackground.Text = "Use black background for in-game chat messages".L10N("Client:DTAConfig:TSUseBlackBackgroundChat");

                AddChild(chkBlackChatBackground);

                chkAltToUndeploy = new SettingCheckBox(WindowManager, true, UserINISettings.OPTIONS, "MoveToUndeploy");
                chkAltToUndeploy.Name = nameof(chkAltToUndeploy);
                chkAltToUndeploy.ClientRectangle = new Rectangle(
                    chkScrollCoasting.X,
                    chkBlackChatBackground.Bottom + 24, 0, 0);
                chkAltToUndeploy.Text = "Undeploy units by holding Alt key instead of a regular move command".L10N("Client:DTAConfig:TSUndeployAltKey");

                AddChild(chkAltToUndeploy);
            }

            if (ReplayManager.IsSupported)
            {
                chkRecordReplays = new XNAClientCheckBox(WindowManager);
                chkRecordReplays.Name = nameof(chkRecordReplays);
                chkRecordReplays.ClientRectangle = new Rectangle(
                    lblScrollRate.X,
                    (chkAltToUndeploy ?? chkTooltips).Bottom + 6, 0, 0);
                chkRecordReplays.Text = "Record Replays".L10N("Client:DTAConfig:RecordReplays");

                AddChild(chkRecordReplays);
            }

            btnUserCenter.ClientRectangle = new Rectangle(12, 0,
                UIDesignConstants.BUTTON_WIDTH_160, UIDesignConstants.BUTTON_HEIGHT);

            userCenterWindow = new UserCenterWindow(WindowManager);
            DarkeningPanel.AddAndInitializeWithControl(WindowManager, userCenterWindow);
            userCenterWindow.Disable();
            userCenterWindow.LogoutRequested += UserCenterWindow_LogoutRequested;

            hotkeyConfigWindow = new HotkeyConfigurationWindow(WindowManager);
            DarkeningPanel.AddAndInitializeWithControl(WindowManager, hotkeyConfigWindow);
            hotkeyConfigWindow.Disable();

            btnConfigureHotkeys = new XNAClientButton(WindowManager);
            btnConfigureHotkeys.Name = nameof(btnConfigureHotkeys);
            btnConfigureHotkeys.ClientRectangle = new Rectangle(0, 0,
                UIDesignConstants.BUTTON_WIDTH_160, UIDesignConstants.BUTTON_HEIGHT);
            btnConfigureHotkeys.Text = "Configure Hotkeys".L10N("Client:DTAConfig:ConfigureHotkeys");
            btnConfigureHotkeys.LeftClick += BtnConfigureHotkeys_LeftClick;

            AddChild(lblScrollRate);
            AddChild(lblScrollRateValue);
            AddChild(trbScrollRate);
            AddChild(chkScrollCoasting);
            AddChild(chkTargetLines);
            AddChild(chkTooltips);
            AddChild(btnUserCenter);
            AddChild(btnConfigureHotkeys);
        }

        protected override void ReadChildControlAttributes(IniFile iniFile)
        {
            base.ReadChildControlAttributes(iniFile);

            if (Width >= 700 && string.Equals(ClientConfiguration.Instance.LocalGame, "WOD", StringComparison.OrdinalIgnoreCase))
                ArrangeCheckBoxes();

            int bottom = Children.Where(control => control.Visible && control != btnUserCenter && control != btnConfigureHotkeys)
                .Select(control => control.Bottom)
                .DefaultIfEmpty(trbScrollRate.Bottom).Max();
            int rowY = bottom + 12;
            btnUserCenter.ClientRectangle = new Rectangle(12, rowY, btnUserCenter.Width, btnUserCenter.Height);
            btnConfigureHotkeys.ClientRectangle = new Rectangle(btnUserCenter.Right + 8, rowY,
                btnConfigureHotkeys.Width, btnConfigureHotkeys.Height);
        }

        private void ArrangeCheckBoxes()
        {
            const int columnCount = 4;
            const int columnMargin = 12;
            const int childIndent = 12;
            // The original INI locations still determine the group and order of configured options.
            const int legacyColumnWidth = 140;

            var columns = Enumerable.Range(0, columnCount)
                .Select(_ => new List<(XNAClientCheckBox CheckBox, int Indent)>()).ToArray();
            var checkBoxes = Children.OfType<XNAClientCheckBox>()
                .Where(checkBox => checkBox.Visible)
                .OrderBy(checkBox => checkBox.Y == 0 ? int.MaxValue : checkBox.Y);

            foreach (var checkBox in checkBoxes)
            {
                var parent = (checkBox as SettingCheckBoxBase)?.ParentCheckBox;
                var anchor = parent ?? checkBox;
                var column = anchor.X == 0 && anchor.Y == 0
                    ? columns.OrderBy(items => items.Count).First()
                    : columns[Math.Max(0, Math.Min(columnCount - 1, (anchor.X + 10) / legacyColumnWidth))];
                column.Add((checkBox, parent == null ? 0 : childIndent));
            }

            int columnWidth = (Width - columnMargin * 2) / columnCount;
            for (int i = 0; i < columns.Length; i++)
            {
                int x = columnMargin + i * columnWidth;
                int y = trbScrollRate.Bottom + 18;
                foreach (var (checkBox, indent) in columns[i])
                {
                    int available = columnWidth - indent - columnMargin;
                    if (checkBox.Width > available)
                    {
                        int textWidth = available - checkBox.TextPadding - (checkBox.CheckedTexture?.Width ?? 0);
                        checkBox.Text = Renderer.FixText(checkBox.Text, checkBox.FontIndex, textWidth).Text;
                    }

                    checkBox.ClientRectangle = new Rectangle(x + indent, y, checkBox.Width, checkBox.Height);
                    y += Math.Max(22, checkBox.Height + 4);
                }
            }
        }

        private void BtnUserCenter_LeftClick(object sender, EventArgs e)
        {
            userCenterWindow.RefreshInfo();
            userCenterWindow.Enable();

            if (topBar.Enabled)
            {
                topBar.Disable();
                userCenterWindow.EnabledChanged += UserCenterWindow_EnabledChanged;
            }
        }

        private void UserCenterWindow_EnabledChanged(object sender, EventArgs e)
        {
            userCenterWindow.EnabledChanged -= UserCenterWindow_EnabledChanged;
            topBar.Enable();
        }

        private void UserCenterWindow_LogoutRequested(object sender, EventArgs e)
        {
            // Close the user center, then clear the session. The CnCNet lobby
            // listens to AccountSession.SessionChanged and re-shows the account
            // login window on top of everything.
            userCenterWindow.Disable();
            AccountSession.ClearSession();
        }

        private void BtnConfigureHotkeys_LeftClick(object sender, EventArgs e)
        {
            hotkeyConfigWindow.Enable();

            if (topBar.Enabled)
            {
                topBar.Disable();
                hotkeyConfigWindow.EnabledChanged += HotkeyConfigWindow_EnabledChanged;
            }
        }

        private void HotkeyConfigWindow_EnabledChanged(object sender, EventArgs e)
        {
            hotkeyConfigWindow.EnabledChanged -= HotkeyConfigWindow_EnabledChanged;
            topBar.Enable();
        }

        private void TrbScrollRate_ValueChanged(object sender, EventArgs e)
        {
            lblScrollRateValue.Text = trbScrollRate.Value.ToString();
        }

        public override void Load()
        {
            base.Load();
            
            int scrollRate = ReverseScrollRate(IniSettings.ScrollRate);

            if (scrollRate >= trbScrollRate.MinValue && scrollRate <= trbScrollRate.MaxValue)
            {
                trbScrollRate.Value = scrollRate;
                lblScrollRateValue.Text = scrollRate.ToString();
            }

            if (chkRecordReplays != null)
                chkRecordReplays.Checked = IniSettings.RecordReplays;
        }

        public override bool Save()
        {
            bool restartRequired = base.Save();

            IniSettings.ScrollRate.Value = ReverseScrollRate(trbScrollRate.Value);

            if (chkRecordReplays != null)
                IniSettings.RecordReplays.Value = chkRecordReplays.Checked;

            return restartRequired;
        }

        private int ReverseScrollRate(int scrollRate)
        {
            return Math.Abs(scrollRate - MAX_SCROLL_RATE);
        }
    }
}
