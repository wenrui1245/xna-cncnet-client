using ClientCore;
using DTAClient.Domain.Multiplayer.CnCNet;
using DTAClient.Online;
using ClientGUI;
using ClientCore.Extensions;
using Microsoft.Xna.Framework;
using Rampastring.XNAUI;
using Rampastring.XNAUI.XNAControls;
using System;
using System.Threading;

namespace DTAClient.DXGUI.Multiplayer.CnCNet
{
    /// <summary>
    /// War of Dawn account login window.
    /// Supports regular account login, guest trial login, account registration
    /// and machine unbinding. On success, triggers the Connect event which
    /// starts the IRC connection (with SASL authentication using the session token).
    /// </summary>
    class CnCNetLoginWindow : XNAWindow
    {
        public CnCNetLoginWindow(WindowManager windowManager) : base(windowManager)
        {
        }

        XNALabel lblTitle;
        XNALabel lblStatus;
        XNALabel lblAccount;
        XNATextBox tbAccount;
        XNALabel lblPassword;
        XNAPasswordBox tbPassword;
        XNAClientCheckBox chkRememberMe;
        XNAClientButton btnLogin;
        XNAClientButton btnGuest;
        XNAClientButton btnRegister;
        XNAClientButton btnCancel;

        private XNAClientButton btnHelp;
        private AccountHelpWindow helpWindow;
        private AccountSecurityWindow securityWindow;
        private XNAClientButton btnUnbind;
        private XNAClientButton btnReset;

        /// <summary>Raised when a session is ready and the IRC connection should start.</summary>
        public event EventHandler Cancelled;
        public event EventHandler Connect;

        /// <summary>Raised when the user clicks the registration button.</summary>
        public event EventHandler RegisterClicked;

        /// <summary>Whether the window is currently waiting for an API response.</summary>
        private bool busy;

        public override void Initialize()
        {
            Name = "CnCNetLoginWindow";
            ClientRectangle = new Rectangle(0, 0, 360, 380);
            BackgroundTexture = AssetLoader.LoadTextureUncached("logindialogbg.png");

            lblTitle = new XNALabel(WindowManager);
            lblTitle.Name = "lblTitle";
            lblTitle.FontIndex = 1;
            lblTitle.Text = "WAR OF DAWN".L10N("Client:Main:WoDTitle");
            AddChild(lblTitle);
            lblTitle.CenterOnParent();
            lblTitle.ClientRectangle = new Rectangle(12, 12, lblTitle.Width, lblTitle.Height);

            lblStatus = new XNALabel(WindowManager);
            lblStatus.Name = "lblStatus";
            lblStatus.ClientRectangle = new Rectangle(12, lblTitle.Bottom + 8, Width - 24, 36);
            lblStatus.Text = string.Empty;
            AddChild(lblStatus);

            lblAccount = new XNALabel(WindowManager);
            lblAccount.Name = "lblAccount";
            // ClientRectangle before Text - Text auto-sizes the label.
            lblAccount.ClientRectangle = new Rectangle(12, lblStatus.Bottom + 4, 0, 0);
            lblAccount.Text = "Account (nickname or e-mail):".L10N("Client:Main:WoDAccount");
            AddChild(lblAccount);

            tbAccount = new XNATextBox(WindowManager);
            tbAccount.Name = "tbAccount";
            tbAccount.ClientRectangle = new Rectangle(12, lblAccount.Bottom + 2, 240, 19);
            tbAccount.MaximumTextLength = 254;
            tbAccount.IMEDisabled = true;
            AddChild(tbAccount);

            lblPassword = new XNALabel(WindowManager);
            lblPassword.Name = "lblPassword";
            lblPassword.ClientRectangle = new Rectangle(12, tbAccount.Bottom + 8, 0, 0);
            lblPassword.Text = "Password:".L10N("Client:Main:WoDPassword");
            AddChild(lblPassword);

            tbPassword = new XNAPasswordBox(WindowManager);
            tbPassword.Name = "tbPassword";
            tbPassword.ClientRectangle = new Rectangle(12, lblPassword.Bottom + 2, 240, 19);
            tbPassword.MaximumTextLength = 128;
            tbPassword.IMEDisabled = true;
            AddChild(tbPassword);

            chkRememberMe = new XNAClientCheckBox(WindowManager);
            chkRememberMe.Name = "chkRememberMe";
            chkRememberMe.ClientRectangle = new Rectangle(12, tbPassword.Bottom + 8, 0, 0);
            chkRememberMe.Text = "Remember me (automatic login)".L10N("Client:Main:WoDRememberMe");
            chkRememberMe.TextPadding = 7;
            chkRememberMe.Checked = true;
            AddChild(chkRememberMe);

            // Button width 160 matches the existing 160pxbtn.png theme asset.
            int buttonX = (Width - 160) / 2;

            btnLogin = new XNAClientButton(WindowManager);
            btnLogin.Name = "btnLogin";
            btnLogin.ClientRectangle = new Rectangle(buttonX, chkRememberMe.Bottom + 10, 160, 23);
            btnLogin.Text = "LOG IN".L10N("Client:Main:WoDLogIn");
            btnLogin.LeftClick += BtnLogin_LeftClick;
            AddChild(btnLogin);

            btnGuest = new XNAClientButton(WindowManager);
            btnGuest.Name = "btnGuest";
            btnGuest.ClientRectangle = new Rectangle(buttonX, btnLogin.Bottom + 8, 160, 23);
            btnGuest.Text = "PLAY AS GUEST (2-HOUR TRIAL)".L10N("Client:Main:WoDGuestLogin");
            btnGuest.LeftClick += BtnGuest_LeftClick;
            AddChild(btnGuest);

            btnRegister = new XNAClientButton(WindowManager);
            btnRegister.Name = "btnRegister";
            btnRegister.ClientRectangle = new Rectangle(buttonX, btnGuest.Bottom + 8, 160, 23);
            btnRegister.Text = "CREATE ACCOUNT".L10N("Client:Main:WoDRegister");
            btnRegister.LeftClick += BtnRegister_LeftClick;
            AddChild(btnRegister);

            btnCancel = new XNAClientButton(WindowManager);
            btnCancel.Name = "btnCancel";
            btnCancel.ClientRectangle = new Rectangle(buttonX, Height - 34, 160, 23);
            btnCancel.Text = "Cancel".L10N("Client:Main:ButtonCancel");
            btnCancel.LeftClick += BtnCancel_LeftClick;
            AddChild(btnCancel);

            // Small "Help" button in the top-right corner; opens the account
            // system explanation page (player-oriented).
            btnHelp = new XNAClientButton(WindowManager);
            btnHelp.Name = "btnHelp";
            btnHelp.ClientRectangle = new Rectangle(Width - 104, 10, 92, 23);
            btnHelp.Text = "Help".L10N("Client:Main:WoDHelpButton");
            btnHelp.LeftClick += (s, e) => helpWindow.Enable();
            AddChild(btnHelp);

            helpWindow = new AccountHelpWindow(WindowManager);
            DarkeningPanel.AddAndInitializeWithControl(WindowManager, helpWindow);
            helpWindow.Disable();

            securityWindow = new AccountSecurityWindow(WindowManager);
            DarkeningPanel.AddAndInitializeWithControl(WindowManager, securityWindow);
            securityWindow.Disable();

            btnUnbind = new XNAClientButton(WindowManager);
            btnUnbind.ClientRectangle = new Rectangle(12, btnRegister.Bottom + 10, 160, 23);
            btnUnbind.Text = "Change computer".L10N("Client:Main:WoDSecurityUnbind");
            btnUnbind.LeftClick += (s, e) => securityWindow.Open(AccountSecurityMode.Unbind, tbAccount.Text);
            AddChild(btnUnbind);

            btnReset = new XNAClientButton(WindowManager);
            btnReset.ClientRectangle = new Rectangle(Width - 172, btnUnbind.Y, 160, 23);
            btnReset.Text = "Forgot password".L10N("Client:Main:WoDSecurityReset");
            btnReset.LeftClick += (s, e) => securityWindow.Open(AccountSecurityMode.ResetPassword, tbAccount.Text);
            AddChild(btnReset);

            base.Initialize();

            CenterOnParent();
        }

        private void BtnCancel_LeftClick(object sender, EventArgs e)
        {
            // War of Dawn: without an account session the client has nothing
            // else to offer, so cancelling the login exits the client
            // (same behaviour as the guest trial ended window's Exit button).
            Environment.Exit(0);
        }

        private void BtnRegister_LeftClick(object sender, EventArgs e)
        {
            RegisterClicked?.Invoke(this, EventArgs.Empty);
        }

        private void SetStatus(string text, bool isError)
        {
            lblStatus.Text = text;
            lblStatus.TextColor = isError ? Microsoft.Xna.Framework.Color.Red : Microsoft.Xna.Framework.Color.White;
        }

        private void SetBusy(bool value)
        {
            busy = value;
            btnLogin.Enabled = !value;
            btnGuest.Enabled = !value;
            btnRegister.Enabled = !value;
            btnUnbind.Enabled = !value;
            btnReset.Enabled = !value;
            tbAccount.Enabled = !value;
            tbPassword.Enabled = !value;
        }

        private void BtnLogin_LeftClick(object sender, EventArgs e)
        {
            if (busy)
                return;

            string account = tbAccount.Text.Trim();
            string password = tbPassword.Password;

            if (account.Length == 0 || password.Length == 0)
            {
                SetStatus("Please enter your account name and password.".L10N("Client:Main:WoDEnterCredentials"), true);
                return;
            }

            SetBusy(true);
            SetStatus("Logging in...".L10N("Client:Main:WoDLoggingIn"), false);

            string hwid = HwidUtil.GetHwid();
            bool remember = chkRememberMe.Checked;

            new Thread(() =>
            {
                var result = AccountsApi.Login(account, password, hwid);
                WindowManager.AddCallback(new Action<ApiResult>(r => OnLoginDone(r, remember)), result);
            })
            { IsBackground = true, Name = "WoDLogin" }.Start();
        }

        private void OnLoginDone(ApiResult result, bool remember)
        {
            SetBusy(false);

            if (!result.Ok)
            {
                SetStatus(result.Error ?? "Login failed.", true);
                return;
            }

            string token = result.GetString("token");
            string nickname = result.GetString("nickname");
            bool isAdmin = result.GetBool("is_admin");
            string maskedEmail = result.GetString("email_masked");

            CompleteLogin(token, nickname, AccountKind.User, isAdmin, remember, maskedEmail,
                result.GetInt("account_id"), result.GetTimestamp("expires_at"));
        }

        private void BtnGuest_LeftClick(object sender, EventArgs e)
        {
            if (busy)
                return;

            SetBusy(true);
            SetStatus("Starting guest session...".L10N("Client:Main:WoDStartingGuest"), false);

            string hwid = HwidUtil.GetHwid();

            new Thread(() =>
            {
                var result = AccountsApi.GuestStart(hwid);
                WindowManager.AddCallback(new Action<ApiResult>(OnGuestDone), result);
            })
            { IsBackground = true, Name = "WoDGuest" }.Start();
        }

        private void OnGuestDone(ApiResult result)
        {
            SetBusy(false);

            if (!result.Ok)
            {
                SetStatus(result.Error ?? "Could not start a guest session.", true);
                return;
            }

            string token = result.GetString("token");
            string nickname = result.GetString("nickname");
            AccountSession.GuestRemainingSeconds = result.GetInt("remaining");

            CompleteLogin(token, nickname, AccountKind.Guest, false, false, null);
        }

        private void CompleteLogin(string token, string nickname, AccountKind kind, bool isAdmin, bool remember,
            string maskedEmail, int accountId = 0, long expiration = 0)
        {
            if (string.IsNullOrEmpty(token) || string.IsNullOrEmpty(nickname))
            {
                SetStatus("Server returned an invalid session.", true);
                return;
            }

            AccountSession.SetSession(token, nickname, kind, isAdmin, maskedEmail, remember, accountId, expiration);
            if (AccountSession.ExpireIfNeeded())
                return;

            ProgramConstants.PLAYERNAME = nickname;
            UserINISettings.Instance.PlayerName.Value = nickname;

            SetStatus(string.Empty, false);
            tbPassword.Text = string.Empty;

            Connect?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>
        /// Called when the login window is displayed. If a persisted session token
        /// exists, validates it against the server first and connects automatically
        /// only when the session is still valid. Stale sessions are cleared and the
        /// login UI is shown again; network failures keep the session for a retry.
        /// </summary>
        public void LoadSettings()
        {
            // A remembered session takes priority over showing the login UI,
            // but it must be validated with the server before connecting.
            if (AccountSession.HasSession)
            {
                ProgramConstants.PLAYERNAME = AccountSession.Nickname;
                UserINISettings.Instance.PlayerName.Value = AccountSession.Nickname;
                SetBusy(true);
                lblStatus.Text = "Checking saved session...".L10N("Client:Main:WoDCheckingSession");
                RefreshSessionInfo();
                return;
            }

            tbAccount.Text = UserINISettings.Instance.PlayerName;
            if (AccountSession.HasExpired)
            {
                SetBusy(false);
                SetStatus("Your saved session has expired. Please log in again.".L10N("Client:Main:WoDSessionExpired"), true);
            }
        }

        /// <summary>
        /// War of Dawn: refreshes a remembered session's info (admin flag,
        /// masked e-mail, nickname) from the accounts server, since those are
        /// not fully persisted locally.
        /// </summary>
        private void RefreshSessionInfo()
        {
            if (!AccountSession.HasSession)
                return;

            string token = AccountSession.Token;
            string hwid = HwidUtil.GetHwid();

            new Thread(() =>
            {
                var result = AccountsApi.SessionInfo(token, hwid);
                WindowManager.AddCallback(new Action<ApiResult>(r => OnSessionInfoReceived(token, r)), result);
            })
            { IsBackground = true, Name = "WoDSessionInfo" }.Start();
        }

        private void OnSessionInfoReceived(string requestedToken, ApiResult result)
        {
            if (requestedToken != AccountSession.Token || AccountSession.ExpireIfNeeded())
                return;

            SetBusy(false);

            if (!result.Ok)
            {
                if (result.TransportError)
                {
                    // The accounts server could not be reached. Keep the session
                    // so a later launch can retry; don't connect to the lobby
                    // under an unverified session either.
                    lblStatus.Text = "Could not reach the account server. Check your network and try again."
                        .L10N("Client:Main:WoDSessionNetworkError");
                    return;
                }

                // The remembered session is no longer valid on the server
                // (expired, revoked, banned, or used from another machine) -
                // clear it and show the login UI.
                bool banned = result.GetBool("banned");
                bool hwidMismatch = result.GetBool("hwid_mismatch");
                AccountSession.ClearSession();
                tbAccount.Text = UserINISettings.Instance.PlayerName;
                string message = banned
                    ? "Your account is banned. Please log in with another account."
                    : hwidMismatch
                        ? "This session belongs to another computer. Please log in again."
                        : "Your saved session has expired. Please log in again.";
                lblStatus.Text = message.L10N(banned ? "Client:Main:WoDSessionBanned"
                    : hwidMismatch ? "Client:Main:WoDSessionHwidMismatch"
                    : "Client:Main:WoDSessionExpired");
                return;
            }

            string nickname = result.GetString("nickname");
            string kind = result.GetString("kind");
            bool isAdmin = result.GetBool("is_admin");
            string maskedEmail = result.GetString("email_masked");

            if (kind == "guest")
                AccountSession.SetSession(AccountSession.Token, nickname, AccountKind.Guest, false, maskedEmail, false);
            else
                AccountSession.SetSession(AccountSession.Token, nickname, AccountKind.User, isAdmin, maskedEmail,
                    AccountSession.IsRemembered, result.GetInt("account_id"), result.GetTimestamp("expires_at"));

            if (AccountSession.ExpireIfNeeded())
                return;

            ProgramConstants.PLAYERNAME = AccountSession.Nickname;
            UserINISettings.Instance.PlayerName.Value = AccountSession.Nickname;

            lblStatus.Text = string.Empty;

            // The session is verified - now connect.
            Connect?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>Displays a status message inside the login window (e.g. after registration).</summary>
        public void ShowStatus(string text, bool isError) => SetStatus(text, isError);
    }
}
