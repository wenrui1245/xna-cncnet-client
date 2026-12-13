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
            "HOW THE WAR OF DAWN ACCOUNT SYSTEM WORKS\n\n" +

            "1. Why do I need an account?\n" +
            "The account system helps the mod author protect the mod against " +
            "copyright violations and enables features such as achievements and " +
            "leaderboards. It also stops people from impersonating other players, " +
            "lets us deal with cheaters and troublemakers, and protects the mod " +
            "from being resold or stolen by others. Creating an account is " +
            "completely free - it only requires an e-mail address for verification.\n\n" +

            "2. One machine, one account\n" +
            "Each computer can register one account. This is how we prevent people " +
            "from mass-creating accounts. If you want to switch to another computer, " +
            "open the User Center and use \"CHANGE COMPUTER (UNBIND ACCOUNT)\": " +
            "enter your password, request a verification code sent to your e-mail, " +
            "and enter the code. After unbinding succeeds, the next login will bind " +
            "your account to the new computer.\n\n" +

            "3. Nicknames\n" +
            "Your nickname is your identity in the lobby and chat, so nobody else " +
            "can register or use it while your account exists. You can change your " +
            "nickname at most twice per calendar month, and offensive nicknames are " +
            "not allowed.\n\n" +

            "4. Guest trial\n" +
            "You can try the mod without an account by clicking \"PLAY AS GUEST\". " +
            "A guest session lasts up to 2 hours per computer and network. The " +
            "trial time is counted on the official server, so reinstalling the game " +
            "or deleting files will not reset it. When the trial is used up, " +
            "register an account to keep playing.\n\n" +

            "5. Your privacy\n" +
            "We only store what is needed to run the online service: your nickname, " +
            "your e-mail address, a pseudonymous hardware fingerprint of your computer " +
            "(used only to enforce the one-account-per-machine rule) and your IP " +
            "address (used only for the guest trial time and anti-abuse). Nothing " +
            "is shared with third parties or used for any other purpose.\n\n" +

            "6. Violations and bans\n" +
            "1. Distributing the game itself without permission or using this mod " +
            "for profit: permanent ban of the account, IP address and device.\n" +
            "2. Using cheat tools or modifying the game's INI files: a ban of the " +
            "account, IP address and device of at least 14 days depending on " +
            "severity, up to a permanent ban; playing is not possible during the ban.\n" +
            "3. Insulting or repeatedly harassing other players in chat channels or " +
            "game rooms: once verified after a report, a ban of the account, IP " +
            "address and device of at least 7 days; playing is not possible during " +
            "the ban.\n" +
            "4. Griefing in PvP matches (not participating seriously or deliberately " +
            "harming teammates): once verified after a report, a ban of the account, " +
            "IP address and device of at least 14 days; online play is not possible " +
            "during the ban.\n" +
            "* The final right of interpretation of the above rules belongs to the " +
            "server administrators and the mod author. Anyone banned more than " +
            "three times within one month will be banned permanently.\n\n" +

            "7. Good to know\n" +
            "- Security checks use a generic error. Check your password and code, " +
            "or request a fresh code after the cooldown.\n" +
            "- If someone misbehaves in chat, contact the administrator (SoarCloud). " +
            "Rule-breaking accounts can be banned from the online service.\n" +
            "- Nobody from the team will ever ask for your password. Use a password " +
            "you don't use anywhere else.\n" +
            "- Change your password and review sessions in the User Center. " +
            "Forgotten passwords and device unbinding are available before login. " +
            "Password changes and unbinding revoke your existing sessions.";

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
            string translated = "ACCOUNT HELP_PLACEHOLDER".L10N("Client:Main:WoDHelpText");
            // L10N returns the default value when no translation exists; use a
            // sentinel so we can distinguish "translated" from "untranslated".
            string offline = "Remembered login: after signing in online, you can play offline until the fixed 14-day expiry. Reopening the client does not extend this period. Online games require an Internet connection and server validation. Guest trials require an Internet connection.".L10N("Client:Main:WoDOfflineLoginHelp");
            return offline + "\n\n" + (translated != null && translated != "ACCOUNT HELP_PLACEHOLDER" ? translated : DEFAULT_HELP_TEXT);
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
