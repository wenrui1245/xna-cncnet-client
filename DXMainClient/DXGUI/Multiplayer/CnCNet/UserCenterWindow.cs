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
    /// War of Dawn user center: displays account status (nickname, type,
    /// masked e-mail), allows renaming (max 2 per month) and machine
    /// unbinding (requires the account password AND an e-mail verification
    /// code), and logging out.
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
        private XNALabel lblEmailInfo;

        private XNALabel lblRenameSection;
        private XNATextBox tbNewName;
        private XNAClientButton btnRename;

        private XNALabel lblUnbindSection;
        private XNALabel lblUnbindPass;
        private XNAPasswordBox tbUnbindPass;
        private XNAClientButton btnSendUnbindCode;
        private XNALabel lblUnbindCode;
        private XNATextBox tbUnbindCode;
        private XNAClientButton btnUnbindVerify;
        private XNALabel lblUnbindResult;

        private XNAClientButton btnLogout;
        private XNAClientButton btnClose;

        private XNAClientButton btnHelp;
        private AccountHelpWindow helpWindow;
        private AccountSecurityWindow securityWindow;

        // 60-second cooldown for requesting a new verification code.
        private XNATimerControl cooldownTimer;
        private int sendCodeCooldownSecondsLeft;

        private bool busy;

        private readonly string SEND_CODE_TEXT = "SEND VERIFICATION CODE".L10N("Client:Main:WoDSendUnbindCode");
        private readonly string SEND_CODE_COOLDOWN = "Resend in {0}s".L10N("Client:Main:WoDResendIn");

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

            lblEmailInfo = new XNALabel(WindowManager);
            lblEmailInfo.Name = "lblEmailInfo";
            lblEmailInfo.ClientRectangle = new Rectangle(12, lblKindInfo.Bottom + 4, Width - 24, 16);
            AddChild(lblEmailInfo);

            y = lblEmailInfo.Bottom + 14;

            lblRenameSection = new XNALabel(WindowManager);
            lblRenameSection.Name = "lblRenameSection";
            lblRenameSection.FontIndex = 1;
            // ClientRectangle before Text - Text auto-sizes the label.
            lblRenameSection.ClientRectangle = new Rectangle(12, y, Width - 24, 16);
            lblRenameSection.Text = "RENAME ACCOUNT (MAX 2 PER MONTH)".L10N("Client:Main:WoDRenameSection");
            AddChild(lblRenameSection);

            tbNewName = new XNATextBox(WindowManager);
            tbNewName.Name = "tbNewName";
            tbNewName.ClientRectangle = new Rectangle(12, lblRenameSection.Bottom + 4, 180, 19);
            tbNewName.MaximumTextLength = ClientConfiguration.Instance.MaxNameLength;
            AddChild(tbNewName);

            // Button width 92 matches the existing 92pxbtn.png theme asset.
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
            // ClientRectangle before Text - Text auto-sizes the label.
            lblUnbindSection.ClientRectangle = new Rectangle(12, y, Width - 24, 16);
            lblUnbindSection.Text = "CHANGE COMPUTER (UNBIND ACCOUNT)".L10N("Client:Main:WoDUnbindSection");
            AddChild(lblUnbindSection);

            // Step 1: enter the account password.
            lblUnbindPass = new XNALabel(WindowManager);
            lblUnbindPass.Name = "lblUnbindPass";
            lblUnbindPass.ClientRectangle = new Rectangle(12, lblUnbindSection.Bottom + 4, Width - 24, 16);
            lblUnbindPass.Text = "1. Enter your account password:".L10N("Client:Main:WoDUnbindPassHint");
            AddChild(lblUnbindPass);

            tbUnbindPass = new XNAPasswordBox(WindowManager);
            tbUnbindPass.Name = "tbUnbindPass";
            tbUnbindPass.ClientRectangle = new Rectangle(12, lblUnbindPass.Bottom + 4, 220, 19);
            tbUnbindPass.MaximumTextLength = 128;
            AddChild(tbUnbindPass);

            y = tbUnbindPass.Bottom + 8;

            btnSendUnbindCode = new XNAClientButton(WindowManager);
            btnSendUnbindCode.Name = "btnSendUnbindCode";
            btnSendUnbindCode.ClientRectangle = new Rectangle((Width - 160) / 2, y, 160, 23);
            btnSendUnbindCode.Text = SEND_CODE_TEXT;
            btnSendUnbindCode.LeftClick += BtnSendUnbindCode_LeftClick;
            AddChild(btnSendUnbindCode);

            // Step 2: enter the verification code from the e-mail.
            lblUnbindCode = new XNALabel(WindowManager);
            lblUnbindCode.Name = "lblUnbindCode";
            lblUnbindCode.ClientRectangle = new Rectangle(12, btnSendUnbindCode.Bottom + 8, Width - 24, 16);
            lblUnbindCode.Text = "2. Enter the verification code sent to your e-mail:".L10N("Client:Main:WoDUnbindCodeHint");
            AddChild(lblUnbindCode);

            tbUnbindCode = new XNATextBox(WindowManager);
            tbUnbindCode.Name = "tbUnbindCode";
            tbUnbindCode.ClientRectangle = new Rectangle(12, lblUnbindCode.Bottom + 4, 180, 19);
            tbUnbindCode.MaximumTextLength = 6;
            tbUnbindCode.IMEDisabled = true;
            AddChild(tbUnbindCode);

            btnUnbindVerify = new XNAClientButton(WindowManager);
            btnUnbindVerify.Name = "btnUnbindVerify";
            btnUnbindVerify.ClientRectangle = new Rectangle(tbUnbindCode.Right + 8, tbUnbindCode.Y - 2, 92, 23);
            btnUnbindVerify.Text = "Verify".L10N("Client:Main:WoDUnbindVerify");
            btnUnbindVerify.LeftClick += BtnUnbindConfirm_LeftClick;
            AddChild(btnUnbindVerify);

            lblUnbindResult = new XNALabel(WindowManager);
            lblUnbindResult.Name = "lblUnbindResult";
            lblUnbindResult.ClientRectangle = new Rectangle(12, btnUnbindVerify.Bottom + 8, Width - 24, 16);
            lblUnbindResult.Visible = false;
            AddChild(lblUnbindResult);

            btnLogout = new XNAClientButton(WindowManager);
            btnLogout.Name = "btnLogout";
            btnLogout.ClientRectangle = new Rectangle(12, Height - 62, 133, 23);
            btnLogout.Text = "LOG OUT".L10N("Client:Main:WoDLogout");
            btnLogout.LeftClick += (s, e) => Logout();
            AddChild(btnLogout);

            btnClose = new XNAClientButton(WindowManager);
            btnClose.Name = "btnClose";
            btnClose.ClientRectangle = new Rectangle(Width - 145, Height - 62, 133, 23);
            btnClose.Text = "Close".L10N("Client:Main:ButtonClose");
            btnClose.LeftClick += (s, e) => Disable();
            AddChild(btnClose);

            // Small "Help" button in the top-right corner; opens the account
            // system explanation page (player-oriented).
            btnHelp = new XNAClientButton(WindowManager);
            btnHelp.Name = "btnHelp";
            btnHelp.ClientRectangle = new Rectangle(Width - 104, 12, 92, 23);
            btnHelp.Text = "Help".L10N("Client:Main:WoDHelpButton");
            btnHelp.LeftClick += (s, e) => helpWindow.Enable();
            AddChild(btnHelp);

            helpWindow = new AccountHelpWindow(WindowManager);
            DarkeningPanel.AddAndInitializeWithControl(WindowManager, helpWindow);
            helpWindow.Disable();

            securityWindow = new AccountSecurityWindow(WindowManager);
            DarkeningPanel.AddAndInitializeWithControl(WindowManager, securityWindow);
            securityWindow.Disable();
            var btnChangePassword = new XNAClientButton(WindowManager);
            btnChangePassword.ClientRectangle = new Rectangle(12, 434, 160, 23);
            btnChangePassword.Text = "Change password".L10N("Client:Main:WoDSecurityChange");
            btnChangePassword.LeftClick += (s, e) => securityWindow.Open(AccountSecurityMode.ChangePassword, AccountSession.Nickname);
            AddChild(btnChangePassword);
            var btnSessions = new XNAClientButton(WindowManager);
            btnSessions.ClientRectangle = new Rectangle(Width - 172, 434, 160, 23);
            btnSessions.Text = "Active sessions".L10N("Client:Main:WoDSecuritySessions");
            btnSessions.LeftClick += (s, e) => securityWindow.Open(AccountSecurityMode.Sessions, AccountSession.Nickname);
            AddChild(btnSessions);
            EnabledChanged += (s, e) =>
            {
                bool show = AccountSession.Kind == AccountKind.User;
                btnChangePassword.Visible = btnSessions.Visible = show;
                if (!show)
                    securityWindow.Disable();
            };

            // 1-second timer that drives the send-code cooldown countdown.
            cooldownTimer = new XNATimerControl(WindowManager);
            cooldownTimer.Name = "cooldownTimer";
            cooldownTimer.Interval = TimeSpan.FromSeconds(1);
            cooldownTimer.AutoReset = true;
            cooldownTimer.TimeElapsed += CooldownTimer_Tick;
            AddChild(cooldownTimer);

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
            btnUnbindVerify.Enabled = !value;
            btnSendUnbindCode.Enabled = !value && sendCodeCooldownSecondsLeft <= 0;
        }

        /// <summary>Refreshes the account info labels from the current session.</summary>
        public void RefreshInfo()
        {
            bool isGuest = AccountSession.Kind == AccountKind.Guest;

            lblNickInfo.Text = "Nickname: ".L10N("Client:Main:WoDLabelNickname") + AccountSession.Nickname;

            if (isGuest)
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

            lblEmailInfo.Text = "Bound e-mail: ".L10N("Client:Main:WoDLabelBoundEmail")
                + (string.IsNullOrEmpty(AccountSession.MaskedEmail) ? "-" : AccountSession.MaskedEmail);

            // Guests only see their nickname and account type - renaming and
            // machine unbinding do not apply to guest sessions.
            bool showAccountExtras = !isGuest;
            lblEmailInfo.Visible = showAccountExtras;
            lblRenameSection.Visible = showAccountExtras;
            tbNewName.Visible = showAccountExtras;
            btnRename.Visible = showAccountExtras;
            lblUnbindSection.Visible = showAccountExtras;
            lblUnbindPass.Visible = showAccountExtras;
            tbUnbindPass.Visible = showAccountExtras;
            btnSendUnbindCode.Visible = showAccountExtras;
            lblUnbindCode.Visible = showAccountExtras;
            tbUnbindCode.Visible = showAccountExtras;
            btnUnbindVerify.Visible = showAccountExtras;
            lblUnbindResult.Visible = false;
            lblStatus.Text = string.Empty;

            // Collapse the window for guests and move the bottom buttons up.
            int height = isGuest ? 195 : 500;
            ClientRectangle = new Rectangle(X, Y, Width, height);
            btnLogout.ClientRectangle = new Rectangle(12, height - 34, 133, 23);
            btnClose.ClientRectangle = new Rectangle(Width - 145, height - 34, 133, 23);
            CenterOnParent();
        }

        // ---------------- Send unbind code (60s cooldown) ----------------

        private void StartSendCodeCooldown()
        {
            sendCodeCooldownSecondsLeft = 60;
            btnSendUnbindCode.Enabled = false;
            cooldownTimer.Start();
        }

        private void CooldownTimer_Tick(object sender, EventArgs e)
        {
            sendCodeCooldownSecondsLeft--;

            if (sendCodeCooldownSecondsLeft > 0)
            {
                btnSendUnbindCode.Text = string.Format(SEND_CODE_COOLDOWN, sendCodeCooldownSecondsLeft);
            }
            else
            {
                cooldownTimer.Pause();
                btnSendUnbindCode.Text = SEND_CODE_TEXT;
                btnSendUnbindCode.Enabled = !busy;
            }
        }

        private void BtnSendUnbindCode_LeftClick(object sender, EventArgs e)
        {
            if (busy)
                return;

            if (AccountSession.Kind != AccountKind.User)
            {
                SetStatus("Guest sessions do not have an account to unbind.".L10N("Client:Main:WoDGuestNoRename"), true);
                return;
            }

            StartSendCodeCooldown();
            SetStatus("Sending unbind code...".L10N("Client:Main:WoDSendingUnbindCode"), false);

            string account = AccountSession.Nickname;

            new Thread(() =>
            {
                var result = AccountsApi.UnbindInit(account);
                WindowManager.AddCallback(new Action<ApiResult>(OnUnbindCodeSent), result);
            })
            { IsBackground = true, Name = "WoDUnbindInit" }.Start();
        }

        private void OnUnbindCodeSent(ApiResult result)
        {
            SetStatus(result.Ok ? result.GetString("message") : (result.Error ?? "Request failed."),
                !result.Ok);
        }

        // ---------------- Unbind (password + verification code) ----------------

        private void BtnUnbindConfirm_LeftClick(object sender, EventArgs e)
        {
            if (busy)
                return;

            if (AccountSession.Kind != AccountKind.User)
            {
                SetUnbindResult("解绑失败！游客会话没有账号。".L10N("Client:Main:WoDUnbindFailGeneric"), false);
                return;
            }

            string password = tbUnbindPass.Password;
            string code = tbUnbindCode.Text.Trim();

            if (password.Length == 0)
            {
                SetUnbindResult("解绑失败！请填写正确的密码。".L10N("Client:Main:WoDUnbindFailPassword"), false);
                return;
            }

            if (code.Length == 0)
            {
                SetUnbindResult("解绑失败！请填写正确的验证码。".L10N("Client:Main:WoDUnbindFailCode"), false);
                return;
            }

            SetBusy(true);
            lblUnbindResult.Visible = false;
            SetStatus("Unbinding...".L10N("Client:Main:WoDUnbinding"), false);

            string account = AccountSession.Nickname;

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

            if (result.Ok)
            {
                tbUnbindPass.Password = string.Empty;
                tbUnbindCode.Text = string.Empty;
                SetStatus(string.Empty, false);
                SetUnbindResult("解绑成功！下次登录将绑定当前电脑。".L10N("Client:Main:WoDUnbindSuccess"), true);
                Disable();
                AccountSession.ClearSession();
                return;
            }

            SetUnbindResult(result.Error ?? "Verification failed.", false);
        }

        private void Logout()
        {
            if (busy)
                return;

            string token = AccountSession.Token;
            SetBusy(true);
            btnLogout.Enabled = false;
            new Thread(() =>
            {
                var result = AccountsApi.Logout(token);
                WindowManager.AddCallback(new Action(() =>
                {
                    SetBusy(false);
                    btnLogout.Enabled = true;
                    if (result.Ok || result.StatusCode == 401)
                        LogoutRequested?.Invoke(this, EventArgs.Empty);
                    else
                        SetStatus(result.Error ?? "Logout failed.", true);
                }));
            }) { IsBackground = true, Name = "WoDLogout" }.Start();
        }

        private void SetUnbindResult(string text, bool success)
        {
            lblUnbindResult.Text = text;
            lblUnbindResult.TextColor = success ? Color.Lime : Color.Red;
            lblUnbindResult.Visible = true;
        }

        // ---------------- Rename ----------------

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
    }
}
