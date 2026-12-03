using ClientCore;
using ClientCore.Extensions;
using ClientGUI;
using DTAClient.Online;
using Microsoft.Xna.Framework;
using Rampastring.XNAUI;
using Rampastring.XNAUI.XNAControls;
using System;
using System.Threading;

namespace DTAClient.DXGUI.Multiplayer.CnCNet
{
    /// <summary>
    /// War of Dawn user center: displays account status, allows renaming
    /// (max 2 renames per month), machine unbinding and logging out.
    /// </summary>
    class UserCenterWindow : XNAWindow
    {
        public UserCenterWindow(WindowManager windowManager) : base(windowManager)
        {
        }

        /// <summary>Raised when the user logs out of the current session.</summary>
        public event EventHandler LogoutRequested;

        private XNALabel lblTitle;
        private XNALabel lblStatus;
        private XNALabel lblNickInfo;
        private XNALabel lblKindInfo;

        private XNALabel lblRenameSection;
        private XNATextBox tbNewName;
        private XNAClientButton btnRename;

        private XNALabel lblUnbindSection;
        private XNATextBox tbUnbindAccount;
        private XNAPasswordBox tbUnbindPass;
        private XNAClientButton btnSendUnbindCode;
        private XNATextBox tbUnbindCode;
        private XNAClientButton btnUnbindConfirm;

        private XNAClientButton btnLogout;
        private XNAClientButton btnClose;

        private bool busy;

        public override void Initialize()
        {
            Name = "UserCenterWindow";
            ClientRectangle = new Rectangle(0, 0, 400, 500);
            BackgroundTexture = AssetLoader.LoadTextureUncached("logindialogbg.png");

            lblTitle = new XNALabel(WindowManager);
            lblTitle.Name = "lblTitle";
            lblTitle.FontIndex = 1;
            lblTitle.Text = "USER CENTER".L10N("Client:Main:WoDUserCenterTitle");
            AddChild(lblTitle);
            lblTitle.CenterOnParent();
            lblTitle.ClientRectangle = new Rectangle(lblTitle.X, 12, lblTitle.Width, lblTitle.Height);

            lblStatus = new XNALabel(WindowManager);
            lblStatus.Name = "lblStatus";
            lblStatus.ClientRectangle = new Rectangle(12, lblTitle.Bottom + 8, Width - 24, 36);
            lblStatus.Text = string.Empty;
            AddChild(lblStatus);

            int y = lblStatus.Bottom + 4;

            lblNickInfo = new XNALabel(WindowManager);
            lblNickInfo.Name = "lblNickInfo";
            lblNickInfo.ClientRectangle = new Rectangle(12, y, Width - 24, 16);
            AddChild(lblNickInfo);

            lblKindInfo = new XNALabel(WindowManager);
            lblKindInfo.Name = "lblKindInfo";
            lblKindInfo.ClientRectangle = new Rectangle(12, lblNickInfo.Bottom + 4, Width - 24, 16);
            AddChild(lblKindInfo);

            y = lblKindInfo.Bottom + 14;

            lblRenameSection = new XNALabel(WindowManager);
            lblRenameSection.Name = "lblRenameSection";
            lblRenameSection.FontIndex = 1;
            lblRenameSection.Text = "RENAME ACCOUNT (MAX 2 PER MONTH)".L10N("Client:Main:WoDRenameSection");
            lblRenameSection.ClientRectangle = new Rectangle(12, y, Width - 24, 16);
            AddChild(lblRenameSection);

            tbNewName = new XNATextBox(WindowManager);
            tbNewName.Name = "tbNewName";
            tbNewName.ClientRectangle = new Rectangle(12, lblRenameSection.Bottom + 4, 180, 19);
            tbNewName.MaximumTextLength = ClientConfiguration.Instance.MaxNameLength;
            AddChild(tbNewName);

            btnRename = new XNAClientButton(WindowManager);
            btnRename.Name = "btnRename";
            btnRename.ClientRectangle = new Rectangle(tbNewName.Right + 8, tbNewName.Y - 2, 92, 23);
            btnRename.Text = "Rename".L10N("Client:Main:WoDRenameButton");
            btnRename.LeftClick += BtnRename_LeftClick;
            AddChild(btnRename);

            y = tbNewName.Bottom + 16;

            lblUnbindSection = new XNALabel(WindowManager);
            lblUnbindSection.Name = "lblUnbindSection";
            lblUnbindSection.FontIndex = 1;
            lblUnbindSection.Text = "CHANGE COMPUTER (UNBIND ACCOUNT)".L10N("Client:Main:WoDUnbindSection");
            lblUnbindSection.ClientRectangle = new Rectangle(12, y, Width - 24, 16);
            AddChild(lblUnbindSection);

            tbUnbindAccount = new XNATextBox(WindowManager);
            tbUnbindAccount.Name = "tbUnbindAccount";
            tbUnbindAccount.ClientRectangle = new Rectangle(12, lblUnbindSection.Bottom + 4, Width - 24, 19);
            tbUnbindAccount.MaximumTextLength = ClientConfiguration.Instance.MaxNameLength;
            AddChild(tbUnbindAccount);

            tbUnbindPass = new XNAPasswordBox(WindowManager);
            tbUnbindPass.Name = "tbUnbindPass";
            tbUnbindPass.ClientRectangle = new Rectangle(12, tbUnbindAccount.Bottom + 6, Width - 24, 19);
            tbUnbindPass.MaximumTextLength = 64;
            AddChild(tbUnbindPass);

            btnSendUnbindCode = new XNAClientButton(WindowManager);
            btnSendUnbindCode.Name = "btnSendUnbindCode";
            btnSendUnbindCode.ClientRectangle = new Rectangle((Width - 160) / 2, tbUnbindPass.Bottom + 8, 160, 23);
            btnSendUnbindCode.Text = "SEND UNBIND CODE TO MY E-MAIL".L10N("Client:Main:WoDSendUnbindCode");
            btnSendUnbindCode.LeftClick += BtnSendUnbindCode_LeftClick;
            AddChild(btnSendUnbindCode);

            tbUnbindCode = new XNATextBox(WindowManager);
            tbUnbindCode.Name = "tbUnbindCode";
            tbUnbindCode.ClientRectangle = new Rectangle(12, btnSendUnbindCode.Bottom + 6, 180, 19);
            tbUnbindCode.MaximumTextLength = 6;
            tbUnbindCode.IMEDisabled = true;
            AddChild(tbUnbindCode);

            btnUnbindConfirm = new XNAClientButton(WindowManager);
            btnUnbindConfirm.Name = "btnUnbindConfirm";
            btnUnbindConfirm.ClientRectangle = new Rectangle(tbUnbindCode.Right + 8, tbUnbindCode.Y - 2, 92, 23);
            btnUnbindConfirm.Text = "Unbind".L10N("Client:Main:WoDUnbindConfirm");
            btnUnbindConfirm.LeftClick += BtnUnbindConfirm_LeftClick;
            AddChild(btnUnbindConfirm);

            btnLogout = new XNAClientButton(WindowManager);
            btnLogout.Name = "btnLogout";
            btnLogout.ClientRectangle = new Rectangle(12, Height - 62, 133, 23);
            btnLogout.Text = "LOG OUT".L10N("Client:Main:WoDLogout");
            btnLogout.LeftClick += (s, e) => LogoutRequested?.Invoke(this, EventArgs.Empty);
            AddChild(btnLogout);

            btnClose = new XNAClientButton(WindowManager);
            btnClose.Name = "btnClose";
            btnClose.ClientRectangle = new Rectangle(Width - 145, Height - 62, 133, 23);
            btnClose.Text = "Close".L10N("Client:Main:ButtonClose");
            btnClose.LeftClick += (s, e) => Disable();
            AddChild(btnClose);

            base.Initialize();
            CenterOnParent();
        }

        private void SetStatus(string text, bool isError)
        {
            lblStatus.Text = text;
            lblStatus.TextColor = isError ? Color.Red : Color.White;
        }

        private void SetBusy(bool value)
        {
            busy = value;
            btnRename.Enabled = !value;
            btnSendUnbindCode.Enabled = !value;
            btnUnbindConfirm.Enabled = !value;
        }

        /// <summary>Refreshes the account info labels from the current session.</summary>
        public void RefreshInfo()
        {
            lblNickInfo.Text = "Nickname: " + AccountSession.Nickname;

            if (AccountSession.Kind == AccountKind.Guest)
            {
                int remaining = Math.Max(0, AccountSession.GuestRemainingSeconds);
                lblKindInfo.Text = string.Format(("Account type: Guest trial ({0:00}:{1:00}:{2:00} remaining)").L10N("Client:Main:WoDGuestTimeRemaining"),
                    remaining / 3600, remaining % 3600 / 60, remaining % 60);
            }
            else
            {
                lblKindInfo.Text = "Account type: Regular account".L10N("Client:Main:WoDKindRegular")
                    + (AccountSession.IsAdmin ? " (Administrator)".L10N("Client:Main:WoDAdministrator") : string.Empty);
            }

            tbUnbindAccount.Text = AccountSession.Nickname;
        }

        private void BtnRename_LeftClick(object sender, EventArgs e)
        {
            if (busy)
                return;

            if (AccountSession.Kind != AccountKind.User)
            {
                SetStatus("Guest sessions cannot rename the nickname.".L10N("Client:Main:WoDGuestNoRename"), true);
                return;
            }

            string newName = tbNewName.Text.Trim();
            if (newName.Length == 0)
            {
                SetStatus("Please enter a new nickname.".L10N("Client:Main:WoDEnterNewName"), true);
                return;
            }

            SetBusy(true);
            SetStatus("Renaming...".L10N("Client:Main:WoDRenaming"), false);

            string token = AccountSession.Token;

            new Thread(() =>
            {
                var result = AccountsApi.Rename(token, newName);
                WindowManager.AddCallback(new Action<ApiResult>(OnRenameDone), result);
            })
            { IsBackground = true, Name = "WoDRename" }.Start();
        }

        private void OnRenameDone(ApiResult result)
        {
            SetBusy(false);

            if (!result.Ok)
            {
                SetStatus(result.Error ?? "Rename failed.", true);
                return;
            }

            string newNickname = result.GetString("nickname") ?? tbNewName.Text.Trim();
            AccountSession.UpdateNickname(newNickname);
            ProgramConstants.PLAYERNAME = newNickname;
            UserINISettings.Instance.PlayerName.Value = newNickname;
            tbNewName.Text = string.Empty;
            RefreshInfo();
            SetStatus("Nickname changed successfully. The new nickname takes effect after reconnecting to CnCNet.".L10N("Client:Main:WoDRenameDone"), false);
        }

        private void BtnSendUnbindCode_LeftClick(object sender, EventArgs e)
        {
            if (busy)
                return;

            string account = tbUnbindAccount.Text.Trim();
            if (account.Length == 0)
            {
                SetStatus("Please enter your account name.".L10N("Client:Main:WoDEnterAccount"), true);
                return;
            }

            SetBusy(true);
            SetStatus("Sending unbind code...".L10N("Client:Main:WoDSendingUnbindCode"), false);

            new Thread(() =>
            {
                var result = AccountsApi.UnbindInit(account);
                WindowManager.AddCallback(new Action<ApiResult>(OnUnbindCodeSent), result);
            })
            { IsBackground = true, Name = "WoDUnbindInit" }.Start();
        }

        private void OnUnbindCodeSent(ApiResult result)
        {
            SetBusy(false);
            SetStatus(result.Ok ? result.GetString("message") : (result.Error ?? "Request failed."),
                !result.Ok);
        }

        private void BtnUnbindConfirm_LeftClick(object sender, EventArgs e)
        {
            if (busy)
                return;

            string account = tbUnbindAccount.Text.Trim();
            string password = tbUnbindPass.Password;
            string code = tbUnbindCode.Text.Trim();

            if (account.Length == 0 || password.Length == 0 || code.Length == 0)
            {
                SetStatus("Account name, password and verification code are required.".L10N("Client:Main:WoDUnbindFields"), true);
                return;
            }

            SetBusy(true);
            SetStatus("Unbinding...".L10N("Client:Main:WoDUnbinding"), false);

            new Thread(() =>
            {
                var result = AccountsApi.UnbindConfirm(account, password, code);
                WindowManager.AddCallback(new Action<ApiResult>(OnUnbindDone), result);
            })
            { IsBackground = true, Name = "WoDUnbindConfirm" }.Start();
        }

        private void OnUnbindDone(ApiResult result)
        {
            SetBusy(false);

            if (!result.Ok)
            {
                SetStatus(result.Error ?? "Unbind failed.", true);
                return;
            }

            tbUnbindPass.Password = string.Empty;
            tbUnbindCode.Text = string.Empty;
            SetStatus("Unbound successfully. The next login from any machine will re-bind it.".L10N("Client:Main:WoDUnbindDone"), false);
        }
    }
}
