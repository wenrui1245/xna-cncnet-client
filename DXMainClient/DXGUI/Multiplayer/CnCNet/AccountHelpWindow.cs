using ClientCore.Extensions;
using ClientGUI;
using Microsoft.Xna.Framework;
using Rampastring.XNAUI;
using Rampastring.XNAUI.XNAControls;
using System;

namespace DTAClient.DXGUI.Multiplayer.CnCNet
{
    /// <summary>
    /// Displays a player-oriented explanation of how the War of Dawn account
    /// system works (no technical details). Opened from the "Help" button on
    /// the account login window and the user center window.
    /// </summary>
    class AccountHelpWindow : XNAWindow
    {
        public AccountHelpWindow(WindowManager windowManager) : base(windowManager)
        {
        }

        private const string DEFAULT_HELP_TEXT =
            "Campaign, skirmish, LAN games and replays are available without an account.\n\n" +
            "A registered account is required for online play and uploading achievement progress. " +
            "Achievements earned while signed out are stored locally and merged into the next account you log in to.\n\n" +
            "Registration is free. Use your nickname or email address and password to log in. " +
            "Password recovery and changing computers are available from the login screen. " +
            "Remembered accounts expire after 14 days without extending the deadline on use.";

        private XNATextBlock textBlock;
        private HelpScrollPanel scrollPanel;

        public override void Initialize()
        {
            Name = "AccountHelpWindow";
            ClientRectangle = new Rectangle(0, 0, 540, 560);
            BackgroundTexture = AssetLoader.LoadTextureUncached("logindialogbg.png");

            var lblTitle = new XNALabel(WindowManager);
            lblTitle.Name = "lblTitle";
            lblTitle.FontIndex = 1;
            lblTitle.Text = "ACCOUNT HELP".L10N("Client:Main:WoDHelpTitle");
            AddChild(lblTitle);
            lblTitle.CenterOnParent();
            lblTitle.ClientRectangle = new Rectangle(lblTitle.X, 12, lblTitle.Width, lblTitle.Height);

            scrollPanel = new HelpScrollPanel(WindowManager);
            scrollPanel.Name = "scrollPanel";
            scrollPanel.ClientRectangle = new Rectangle(12, lblTitle.Bottom + 8,
                Width - 24, Height - lblTitle.Height - 24 - 46);
            scrollPanel.PanelBackgroundDrawMode = PanelBackgroundImageDrawMode.STRETCHED;
            scrollPanel.BackgroundTexture = AssetLoader.CreateTexture(new Color(0, 0, 0, 160), 4, 4);
            AddChild(scrollPanel);

            // The text block re-wraps its text based on its width, so the width
            // must be assigned before the text is set.
            textBlock = new XNATextBlock(WindowManager);
            textBlock.Name = "textBlock";
            textBlock.ClientRectangle = new Rectangle(8, 8,
                scrollPanel.Width - VerticalScrollBarWidth() - 24, 100);
            textBlock.PanelBackgroundDrawMode = PanelBackgroundImageDrawMode.STRETCHED;
            textBlock.Alpha = 0.0f;
            textBlock.Text = GetHelpText();
            textBlock.ClientRectangle = new Rectangle(8, 8,
                textBlock.ClientRectangle.Width, GetRequiredTextHeight());
            scrollPanel.GetContentPanel().AddChild(textBlock);

            var btnClose = new XNAClientButton(WindowManager);
            btnClose.Name = "btnClose";
            btnClose.ClientRectangle = new Rectangle((Width - 160) / 2, Height - 34, 160, 23);
            btnClose.Text = "Close".L10N("Client:Main:ButtonClose");
            btnClose.LeftClick += (s, e) => Disable();
            AddChild(btnClose);

            base.Initialize();
            CenterOnParent();
        }

        private int VerticalScrollBarWidth() => 21;

        /// <summary>
        /// Exposes the scroll panel's content panel (children must be added
        /// to the content panel, mirroring the AgreementScrollPanel pattern).
        /// </summary>
        private sealed class HelpScrollPanel : XNAScrollPanel
        {
            public HelpScrollPanel(WindowManager windowManager) : base(windowManager)
            {
            }

            public XNAPanel GetContentPanel() => ContentPanel;
        }

        /// <summary>
        /// Returns the localized help text, or the built-in English text
        /// if no translation is available.
        /// </summary>
        private string GetHelpText()
        {
            return DEFAULT_HELP_TEXT.L10N("Client:Main:WoDOptionalAccountHelp");
        }

        private int GetRequiredTextHeight()
        {
            // XNATextBlock fixes up its Text to contain line breaks for its width;
            // the required height equals the number of lines times the line height.
            int lineCount = 1;
            foreach (char c in textBlock.Text)
                if (c == '\n') lineCount++;

            int lineHeight = (int)Renderer.GetTextDimensions("A", textBlock.FontIndex).Y + 2;
            return lineCount * lineHeight + textBlock.TextYPosition * 2;
        }
    }
}
