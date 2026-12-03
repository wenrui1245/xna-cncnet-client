using ClientCore.Extensions;
using ClientGUI;
using Microsoft.Xna.Framework;
using Rampastring.XNAUI;
using Rampastring.XNAUI.XNAControls;
using System;

namespace DTAClient.DXGUI.Multiplayer.CnCNet
{
    /// <summary>
    /// Displays the War of Dawn online service agreement in a scrollable text view.
    /// </summary>
    class UserAgreementWindow : XNAWindow
    {
        public UserAgreementWindow(WindowManager windowManager) : base(windowManager)
        {
        }

        private const string DEFAULT_AGREEMENT_TEXT =
            "WAR OF DAWN - ONLINE SERVICE AGREEMENT\n\n" +

            "1. Information collected. To provide online services, this game collects and " +
            "stores the following data: your account nickname; your e-mail address; a hardware " +
            "fingerprint (a SHA-256 hash derived from machine identifiers such as the machine GUID, " +
            "volume serial number and CPU/board identifiers - raw hardware data is never sent); " +
            "your IP address; and the chat messages you send on official chat channels.\n\n" +

            "2. Purpose of the data. The hardware fingerprint is used to enforce the " +
            "one-account-per-machine policy. Your e-mail address is used for account verification, " +
            "machine unbinding and account recovery. IP addresses are used for rate limiting and " +
            "guest trial time accounting. Chat messages are processed for automatic censoring of " +
            "banned words.\n\n" +

            "3. Account rules. One account is allowed per machine. You may change your nickname " +
            "at most twice per calendar month. Nicknames must not contain offensive or forbidden " +
            "words. Administrators may ban accounts that misbehave; banned accounts can no longer " +
            "log in or join the online lobby.\n\n" +

            "4. Guest sessions. Guest sessions are limited to 2 hours of play time per machine " +
            "and network, and do not require an account.\n\n" +

            "5. Data retention. Account data is stored on the official game server only, is used " +
            "exclusively for the purposes described above, and is never sold or shared with third " +
            "parties.\n\n" +

            "6. Consent. By creating an account or starting a guest session you acknowledge that " +
            "you have read and agree to this agreement. If you do not agree, do not create an " +
            "account and do not use the online services.";

        private XNATextBlock textBlock;
        private AgreementScrollPanel scrollPanel;

        public override void Initialize()
        {
            Name = "UserAgreementWindow";
            ClientRectangle = new Rectangle(0, 0, 540, 560);
            BackgroundTexture = AssetLoader.LoadTextureUncached("logindialogbg.png");

            var lblTitle = new XNALabel(WindowManager);
            lblTitle.Name = "lblTitle";
            lblTitle.FontIndex = 1;
            lblTitle.Text = "USER AGREEMENT".L10N("Client:Main:WoDTermsTitle");
            AddChild(lblTitle);
            lblTitle.CenterOnParent();
            lblTitle.ClientRectangle = new Rectangle(lblTitle.X, 12, lblTitle.Width, lblTitle.Height);

            scrollPanel = new AgreementScrollPanel(WindowManager);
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
            textBlock.Text = GetAgreementText();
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
        /// to the content panel, mirroring the GameFiltersScrollPanel pattern).
        /// </summary>
        private sealed class AgreementScrollPanel : XNAScrollPanel
        {
            public AgreementScrollPanel(WindowManager windowManager) : base(windowManager)
            {
            }

            public XNAPanel GetContentPanel() => ContentPanel;
        }

        /// <summary>
        /// Returns the localized agreement text, or the built-in English text
        /// if no translation is available.
        /// </summary>
        private string GetAgreementText()
        {
            string translated = "USER AGREEMENT_PLACEHOLDER".L10N("Client:Main:WoDTermsText");
            // L10N returns the default value when no translation exists; use a
            // sentinel so we can distinguish "translated" from "untranslated".
            if (translated != null && translated != "USER AGREEMENT_PLACEHOLDER")
                return translated;
            return DEFAULT_AGREEMENT_TEXT;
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
