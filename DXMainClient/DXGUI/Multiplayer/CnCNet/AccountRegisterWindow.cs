using ClientCore;
using ClientCore.Accounts;
using ClientCore.Extensions;

using ClientGUI;

using DTAClient.Online;

using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

using Rampastring.XNAUI;
using Rampastring.XNAUI.XNAControls;

using System;
using System.IO;
using System.Threading;

namespace DTAClient.DXGUI.Multiplayer.CnCNet
{
    /// <summary>
    /// Account registration window. Two steps:
    /// 1. Fill in nickname, password, e-mail and a captcha, then request a
    ///    verification e-mail.
    /// 2. Enter the 6-digit code from the e-mail to confirm registration.
    /// On success, raises the AccountCreated event.
    /// </summary>
    class AccountRegisterWindow : XNAWindow
    {
        public AccountRegisterWindow(WindowManager windowManager) : base(windowManager)
        {
        }

        /// <summary>Raised after the account has been created; carries the session token and nickname.</summary>
        public event EventHandler<AccountCreatedEventArgs> AccountCreated;
        /// <summary>Raised when the user closes the window (back to login).</summary>
        public event EventHandler Cancelled;

        private XNALabel lblTitle;
        private XNALabel lblStatus;

        private XNALabel lblNick;
        private XNATextBox tbNick;
        private XNALabel lblPass;
        private XNAPasswordBox tbPass;
        private XNALabel lblPass2;
        private XNAPasswordBox tbPass2;
        private XNALabel lblEmail;
        private XNATextBox tbEmail;

        private XNALabel lblCaptcha;
        private CaptchaBox captchaBox;
        private XNATextBox tbCaptcha;
        private XNAClientButton btnRefreshCaptcha;

        private XNALabel lblMailCode;
        private XNATextBox tbMailCode;

        private XNAClientButton btnSendCode;
        private XNAClientButton btnConfirm;
        private XNAClientButton btnBack;

        private XNAClientCheckBox chkAgree;
        private XNALinkLabel lblViewAgreement;
        private UserAgreementWindow agreementWindow;

        private string captchaId;
        private bool busy;
        private bool awaitingMailCode;
        private DateTime mailCodeExpiresAt;
        private string deliveryId;
        private DateTime nextDeliveryCheck;
        private string captchaNotice;

        // 60-second cooldown for requesting a new verification e-mail.
        private XNATimerControl cooldownTimer;
        private int sendCodeCooldownSecondsLeft;

        private readonly string SEND_CODE_TEXT = "SEND VERIFICATION E-MAIL".L10N("Client:Main:WoDRegSendCode");
        private readonly string SEND_CODE_COOLDOWN = "Resend in {0}s".L10N("Client:Main:WoDResendIn");

        public override void Initialize()
        {
            Name = "AccountRegisterWindow";
            // Height fits step 2 (verification-code entry): the confirm button
            // sits above the Back button without overlapping it.
            ClientRectangle = new Rectangle(0, 0, 380, 520);
            BackgroundTexture = AssetLoader.LoadTextureUncached("logindialogbg.png");

            lblTitle = new XNALabel(WindowManager);
            lblTitle.Name = "lblTitle";
            lblTitle.FontIndex = 1;
            lblTitle.Text = "CREATE ACCOUNT".L10N("Client:Main:WoDRegisterTitle");
            AddChild(lblTitle);
            lblTitle.CenterOnParent();
            lblTitle.ClientRectangle = new Rectangle(lblTitle.X, 12, lblTitle.Width, lblTitle.Height);

            lblStatus = new XNALabel(WindowManager);
            lblStatus.Name = "lblStatus";
            lblStatus.ClientRectangle = new Rectangle(12, lblTitle.Bottom + 8, Width - 24, 36);
            lblStatus.Text = string.Empty;
            AddChild(lblStatus);

            int y = lblStatus.Bottom + 4;

            lblNick = new XNALabel(WindowManager);
            lblNick.Name = "lblNick";
            // NOTE: ClientRectangle must be assigned BEFORE Text - setting Text
            // auto-sizes the label, and a later 0-size rectangle assignment
            // would collapse it to 0x0 and make it invisible.
            lblNick.ClientRectangle = new Rectangle(12, y, 0, 0);
            lblNick.Text = "Nickname (letters/digits/underscores):".L10N("Client:Main:WoDRegNick");
            AddChild(lblNick);

            tbNick = new XNATextBox(WindowManager);
            tbNick.Name = "tbNick";
            tbNick.ClientRectangle = new Rectangle(12, lblNick.Bottom + 2, 200, 19);
            tbNick.MaximumTextLength = ClientConfiguration.Instance.MaxNameLength;
            AddChild(tbNick);

            y = tbNick.Bottom + 8;

            lblPass = new XNALabel(WindowManager);
            lblPass.Name = "lblPass";
            lblPass.ClientRectangle = new Rectangle(12, y, 0, 0);
            lblPass.Text = "Password (6-12 characters):".L10N("Client:Main:WoDRegPass");
            AddChild(lblPass);

            tbPass = new XNAPasswordBox(WindowManager);
            tbPass.Name = "tbPass";
            tbPass.ClientRectangle = new Rectangle(12, lblPass.Bottom + 2, 200, 19);
            tbPass.MaximumTextLength = 12;
            AddChild(tbPass);

            y = tbPass.Bottom + 8;

            lblPass2 = new XNALabel(WindowManager);
            lblPass2.Name = "lblPass2";
            lblPass2.ClientRectangle = new Rectangle(12, y, 0, 0);
            lblPass2.Text = "Confirm password:".L10N("Client:Main:WoDRegPass2");
            AddChild(lblPass2);

            tbPass2 = new XNAPasswordBox(WindowManager);
            tbPass2.Name = "tbPass2";
            tbPass2.ClientRectangle = new Rectangle(12, lblPass2.Bottom + 2, 200, 19);
            tbPass2.MaximumTextLength = 12;
            AddChild(tbPass2);

            y = tbPass2.Bottom + 8;

            lblEmail = new XNALabel(WindowManager);
            lblEmail.Name = "lblEmail";
            lblEmail.ClientRectangle = new Rectangle(12, y, 0, 0);
            lblEmail.Text = "E-mail (used for verification & unbinding):".L10N("Client:Main:WoDRegEmail");
            AddChild(lblEmail);

            tbEmail = new XNATextBox(WindowManager);
            tbEmail.Name = "tbEmail";
            tbEmail.ClientRectangle = new Rectangle(12, lblEmail.Bottom + 2, Width - 24, 19);
            tbEmail.MaximumTextLength = 128;
            AddChild(tbEmail);

            y = tbEmail.Bottom + 10;

            lblCaptcha = new XNALabel(WindowManager);
            lblCaptcha.Name = "lblCaptcha";
            lblCaptcha.ClientRectangle = new Rectangle(12, y, 0, 0);
            lblCaptcha.Text = "Enter the characters shown below:".L10N("Client:Main:WoDRegCaptcha");
            AddChild(lblCaptcha);

            captchaBox = new CaptchaBox(WindowManager);
            captchaBox.Name = "captchaBox";
            captchaBox.ClientRectangle = new Rectangle(12, lblCaptcha.Bottom + 4, 200, 56);
            AddChild(captchaBox);

            btnRefreshCaptcha = new XNAClientButton(WindowManager);
            btnRefreshCaptcha.Name = "btnRefreshCaptcha";
            btnRefreshCaptcha.ClientRectangle = new Rectangle(captchaBox.Right + 8, captchaBox.Y, 92, 23);
            btnRefreshCaptcha.Text = "Refresh".L10N("Client:Main:WoDRegRefreshCaptcha");
            btnRefreshCaptcha.LeftClick += (s, e) =>
            {
                if (awaitingMailCode)
                    ReturnToEmail(null);
                else
                    RefreshCaptcha();
            };
            AddChild(btnRefreshCaptcha);

            tbCaptcha = new XNATextBox(WindowManager);
            tbCaptcha.Name = "tbCaptcha";
            tbCaptcha.ClientRectangle = new Rectangle(12, captchaBox.Bottom + 6, 200, 19);
            tbCaptcha.MaximumTextLength = 8;
            tbCaptcha.IMEDisabled = true;
            AddChild(tbCaptcha);

            y = tbCaptcha.Bottom + 8;

            // User agreement: registration requires explicit consent.
            chkAgree = new XNAClientCheckBox(WindowManager);
            chkAgree.Name = "chkAgree";
            chkAgree.ClientRectangle = new Rectangle(12, y, 0, 0);
            chkAgree.TextPadding = 7;
            chkAgree.Text = "I have read and agree to the".L10N("Client:Main:WoDAgreePrefix");
            AddChild(chkAgree);

            lblViewAgreement = new XNALinkLabel(WindowManager);
            lblViewAgreement.Name = "lblViewAgreement";
            lblViewAgreement.Text = "User Agreement".L10N("Client:Main:WoDTermsLink");
            lblViewAgreement.ClientRectangle = new Rectangle(chkAgree.Right + 4,
                chkAgree.Y, lblViewAgreement.Width, lblViewAgreement.Height);
            lblViewAgreement.LeftClick += (s, e) => agreementWindow.Enable();
            AddChild(lblViewAgreement);

            y = chkAgree.Bottom + 8;

            lblMailCode = new XNALabel(WindowManager);
            lblMailCode.Name = "lblMailCode";
            lblMailCode.ClientRectangle = new Rectangle(12, y, 0, 0);
            lblMailCode.Text = "Verification code from your e-mail:".L10N("Client:Main:WoDRegMailCode");
            lblMailCode.Visible = false;
            AddChild(lblMailCode);

            tbMailCode = new XNATextBox(WindowManager);
            tbMailCode.Name = "tbMailCode";
            tbMailCode.ClientRectangle = new Rectangle(12, lblMailCode.Bottom + 2, 200, 19);
            tbMailCode.MaximumTextLength = 6;
            tbMailCode.IMEDisabled = true;
            tbMailCode.Visible = false;
            AddChild(tbMailCode);

            // Button width 160 matches the existing 160pxbtn.png theme asset.
            int buttonX = (Width - 160) / 2;

            btnSendCode = new XNAClientButton(WindowManager);
            btnSendCode.Name = "btnSendCode";
            btnSendCode.ClientRectangle = new Rectangle(buttonX, y + 8, 160, 23);
            btnSendCode.Text = SEND_CODE_TEXT;
            btnSendCode.LeftClick += BtnSendCode_LeftClick;
            AddChild(btnSendCode);

            btnConfirm = new XNAClientButton(WindowManager);
            btnConfirm.Name = "btnConfirm";
            btnConfirm.ClientRectangle = new Rectangle(buttonX, tbMailCode.Bottom + 8, 160, 23);
            btnConfirm.Text = "CONFIRM REGISTRATION".L10N("Client:Main:WoDRegConfirm");
            btnConfirm.LeftClick += BtnConfirm_LeftClick;
            btnConfirm.Visible = false;
            AddChild(btnConfirm);

            btnBack = new XNAClientButton(WindowManager);
            btnBack.Name = "btnBack";
            btnBack.ClientRectangle = new Rectangle(buttonX, Height - 34, 160, 23);
            btnBack.Text = "Back".L10N("Client:Main:ButtonBack");
            btnBack.LeftClick += (s, e) =>
            {
                deliveryId = null;
                cooldownTimer.Pause();
                Cancelled?.Invoke(this, EventArgs.Empty);
            };
            AddChild(btnBack);

            agreementWindow = new UserAgreementWindow(WindowManager);
            DarkeningPanel.AddAndInitializeWithControl(WindowManager, agreementWindow);
            agreementWindow.Disable();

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
            lblStatus.Text = Renderer.FixText(text, lblStatus.FontIndex, Width - 24).Text;
            lblStatus.TextColor = isError ? Color.Red : Color.White;
        }

        private void SetBusy(bool value)
        {
            busy = value;
            tbNick.Enabled = tbEmail.Enabled = tbPass.Enabled = tbPass2.Enabled = tbCaptcha.Enabled =
                chkAgree.Enabled = !value && !awaitingMailCode;
            tbMailCode.Enabled = !value && awaitingMailCode;
            btnRefreshCaptcha.Text = awaitingMailCode
                ? "Edit e-mail".L10N("Client:Main:WoDRegEditEmail")
                : "Refresh".L10N("Client:Main:WoDRegRefreshCaptcha");
            btnSendCode.Enabled = !value && sendCodeCooldownSecondsLeft <= 0;
            btnConfirm.Enabled = !value;
            btnRefreshCaptcha.Enabled = !value;
            btnBack.Enabled = !value;
        }

        /// <summary>
        /// Resets the window to step 1 and refreshes the captcha image.
        /// </summary>
        public void Open()
        {
            deliveryId = null;
            tbNick.Text = string.Empty;
            tbPass.Password = string.Empty;
            tbPass2.Password = string.Empty;
            tbEmail.Text = string.Empty;
            tbCaptcha.Text = string.Empty;
            tbMailCode.Text = string.Empty;
            awaitingMailCode = false;
            lblMailCode.Visible = false;
            tbMailCode.Visible = false;
            btnSendCode.Visible = true;
            btnConfirm.Visible = false;
            chkAgree.Visible = true;
            lblViewAgreement.Visible = true;
            chkAgree.Checked = false;
            SetStatus(string.Empty, false);

            // Reset the send-code cooldown.
            sendCodeCooldownSecondsLeft = 0;
            cooldownTimer.Pause();
            btnSendCode.Text = SEND_CODE_TEXT;

            RefreshCaptcha();
        }

        // ---------------- Send verification e-mail (60s cooldown) ----------------

        private void StartSendCodeCooldown()
        {
            sendCodeCooldownSecondsLeft = 60;
            btnSendCode.Enabled = false;
            cooldownTimer.Start();
        }

        private void CooldownTimer_Tick(object sender, EventArgs e)
        {
            if (!busy && awaitingMailCode && DateTime.UtcNow >= mailCodeExpiresAt)
            {
                ResetExpiredMailCode();
                return;
            }

            if (!busy && awaitingMailCode && !string.IsNullOrEmpty(deliveryId) && DateTime.UtcNow >= nextDeliveryCheck)
                CheckDelivery(deliveryId);

            sendCodeCooldownSecondsLeft = Math.Max(0, sendCodeCooldownSecondsLeft - 1);

            if (sendCodeCooldownSecondsLeft > 0)
            {
                btnSendCode.Text = string.Format(SEND_CODE_COOLDOWN, sendCodeCooldownSecondsLeft);
            }
            else
            {
                if (!awaitingMailCode)
                    cooldownTimer.Pause();
                btnSendCode.Text = SEND_CODE_TEXT;
                btnSendCode.Enabled = !busy;
            }
        }

        private void CheckDelivery(string ticket)
        {
            nextDeliveryCheck = DateTime.MaxValue;
            new Thread(() =>
            {
                var result = AccountsApi.RegisterDelivery(ticket);
                WindowManager.AddCallback(new Action(() =>
                {
                    if (ticket != deliveryId || !awaitingMailCode)
                        return;

                    nextDeliveryCheck = DateTime.UtcNow.AddSeconds(sendCodeCooldownSecondsLeft > 0 ? 12 : 30);
                    string error = DeliveryError(result);

                    if (!busy && error != null)
                        ReturnToEmail(error);
                    else if (result.GetString("deliveryStatus") == "unavailable")
                        deliveryId = null;
                }));
            })
            { IsBackground = true, Name = "WoDRegDelivery" }.Start();
        }

        private static string DeliveryError(ApiResult result) => result.GetString("deliveryError") switch
        {
            "user_unknown" => "Mailbox not found. Check the spelling of the mailbox name.".L10N("Client:Main:WoDRegNoMailbox"),
            "domain_invalid" => "This domain cannot receive mail. Check the e-mail domain.".L10N("Client:Main:WoDRegBadDomain"),
            "mailbox_full" => "Mailbox full. Free up space or use another address.".L10N("Client:Main:WoDRegMailboxFull"),
            _ => null
        };

        private void RefreshCaptcha(string notice = null)
        {
            if (busy)
                return;

            captchaNotice = notice;
            tbCaptcha.Text = string.Empty;
            SetBusy(true);
            SetStatus(notice ?? "Loading captcha...".L10N("Client:Main:WoDRegLoadingCaptcha"), notice != null);

            new Thread(() =>
            {
                var result = AccountsApi.GetCaptcha();
                WindowManager.AddCallback(new Action<ApiResult>(OnCaptchaLoaded), result);
            })
            { IsBackground = true, Name = "WoDCaptcha" }.Start();
        }

        private void OnCaptchaLoaded(ApiResult result)
        {
            SetBusy(false);

            if (!result.Ok)
            {
                SetStatus(captchaNotice ?? result.Error ?? "Failed to load captcha.", true);
                return;
            }

            captchaId = result.GetString("captchaId");
            string image = result.GetString("image");

            if (string.IsNullOrEmpty(captchaId) || string.IsNullOrEmpty(image))
            {
                SetStatus("Server returned an invalid captcha.", true);
                return;
            }

            try
            {
                string base64 = image.Substring(image.IndexOf(',') + 1);
                byte[] pngBytes = Convert.FromBase64String(base64);
                using var stream = new MemoryStream(pngBytes);
                var imageSharp = SixLabors.ImageSharp.Image.Load(stream);
                var texture = AssetLoader.TextureFromImage(imageSharp);
                captchaBox.SetTexture(texture ?? AssetLoader.CreateTexture(Color.White, 240, 80));
                SetStatus(captchaNotice ?? string.Empty, captchaNotice != null);
                captchaNotice = null;
            }
            catch (Exception ex)
            {
                SetStatus("Failed to display captcha: " + ex.Message, true);
            }
        }

        private void BtnSendCode_LeftClick(object sender, EventArgs e)
        {
            if (busy || awaitingMailCode || sendCodeCooldownSecondsLeft > 0)
                return;

            string nick = tbNick.Text.Trim();
            string pass = tbPass.Password;
            string pass2 = tbPass2.Password;
            string captcha = tbCaptcha.Text.Trim();

            if (!RegistrationEmail.TryParse(tbEmail.Text, out string email, out string suggestion))
            {
                SetStatus(suggestion == null
                    ? "Enter a valid e-mail address.".L10N("Client:Main:WoDRegInvalidEmail")
                    : string.Format("Check the domain. Did you mean {0}?".L10N("Client:Main:WoDRegEmailTypo"), suggestion), true);
                return;
            }

            if (nick.Length == 0 || pass.Length == 0 || captcha.Length == 0)
            {
                SetStatus("All fields are required.".L10N("Client:Main:WoDRegAllFields"), true);
                return;
            }

            if (!chkAgree.Checked)
            {
                SetStatus("You must read and agree to the User Agreement before registering.".L10N("Client:Main:WoDAgreeRequired"), true);
                return;
            }

            if (pass != pass2)
            {
                SetStatus("The passwords do not match.".L10N("Client:Main:WoDRegPassMismatch"), true);
                return;
            }

            if (pass.Length < 6 || pass.Length > 12)
            {
                SetStatus("Use a password of 6-12 characters.".L10N("Client:Main:WoDRegPasswordHint"), true);
                return;
            }

            SetBusy(true);
            SetStatus(string.Empty, false);
            string prompt = "Check both parts of the address. Send the code here?".L10N("Client:Main:WoDRegEmailPrompt");
            var dialog = XNAMessageBox.ShowYesNoDialog(WindowManager,
                "Confirm e-mail".L10N("Client:Main:WoDRegEmailTitle"), prompt + "\n\n" + WrapAddress(email));
            dialog.NoClickedAction += _ => SetBusy(false);
            dialog.YesClickedAction += _ => SendCode(nick, pass, email, captcha);
        }

        private static string WrapAddress(string email)
        {
            // The ordinary word wrapper cannot break a long ASCII address.
            int start = 0;

            for (int i = 1; i < email.Length; i++)
            {
                if (Renderer.GetTextDimensions(email.Substring(start, i - start + 1), 0).X <= 480)
                    continue;

                email = email.Insert(i, "\n");
                start = ++i;
            }

            return email;
        }

        private void SendCode(string nick, string pass, string email, string captcha)
        {
            SetStatus("Sending verification e-mail...".L10N("Client:Main:WoDRegSending"), false);
            string hwid = HwidUtil.GetHwid();

            new Thread(() =>
            {
                var result = AccountsApi.RegisterInit(nick, pass, email, hwid, captchaId, captcha);
                WindowManager.AddCallback(new Action<ApiResult>(OnInitDone), result);
            })
            { IsBackground = true, Name = "WoDRegInit" }.Start();
        }

        private void OnInitDone(ApiResult result)
        {
            if (!result.Ok)
            {
                SetBusy(false);
                string error = DeliveryError(result) ?? result.Error ?? "Registration failed.";

                if (result.GetBool("captcha"))
                {
                    RefreshCaptcha(error);
                }
                else
                {
                    SetStatus(error, true);
                }

                return;
            }

            awaitingMailCode = true;
            deliveryId = result.GetString("deliveryId");
            nextDeliveryCheck = DateTime.UtcNow.AddSeconds(5);
            mailCodeExpiresAt = DateTime.UtcNow.AddMinutes(10);
            SetBusy(false);
            StartSendCodeCooldown();
            lblMailCode.Visible = true;
            tbMailCode.Visible = true;
            btnSendCode.Visible = false;
            btnConfirm.Visible = true;
            chkAgree.Visible = false;   // consent was given in step 1
            lblViewAgreement.Visible = false;
            SetStatus("A verification code has been sent to your e-mail. It is valid for 10 minutes.".L10N("Client:Main:WoDRegCodeSent"), false);
        }

        private void BtnConfirm_LeftClick(object sender, EventArgs e)
        {
            if (busy || !awaitingMailCode)
                return;

            if (DateTime.UtcNow >= mailCodeExpiresAt)
            {
                ResetExpiredMailCode();
                return;
            }

            string nick = tbNick.Text.Trim();
            string code = tbMailCode.Text.Trim();

            if (code.Length == 0)
            {
                SetStatus("Please enter the verification code from your e-mail.".L10N("Client:Main:WoDRegEnterCode"), true);
                return;
            }

            SetBusy(true);
            SetStatus("Confirming registration...".L10N("Client:Main:WoDRegConfirming"), false);

            string hwid = HwidUtil.GetHwid();

            new Thread(() =>
            {
                var result = AccountsApi.RegisterConfirm(nick, code, hwid);
                WindowManager.AddCallback(new Action<ApiResult>(OnConfirmDone), result);
            })
            { IsBackground = true, Name = "WoDRegConfirm" }.Start();
        }

        private void ResetExpiredMailCode()
            => ReturnToEmail("Verification code expired. Please request a new code.".L10N("Client:Main:WoDRegCodeExpired"));

        private void ReturnToEmail(string notice)
        {
            deliveryId = null;
            awaitingMailCode = false;
            tbMailCode.Text = string.Empty;
            lblMailCode.Visible = tbMailCode.Visible = btnConfirm.Visible = false;
            btnSendCode.Visible = chkAgree.Visible = lblViewAgreement.Visible = true;
            sendCodeCooldownSecondsLeft = 0;
            cooldownTimer.Pause();
            btnSendCode.Text = SEND_CODE_TEXT;
            SetBusy(false);
            RefreshCaptcha(notice);
        }

        private void OnConfirmDone(ApiResult result)
        {
            SetBusy(false);

            if (!result.Ok)
            {
                if (result.GetBool("code_expired"))
                    ResetExpiredMailCode();
                else
                    SetStatus(result.Error ?? "Registration failed.", true);
                return;
            }

            cooldownTimer.Pause();
            deliveryId = null;
            string token = result.GetString("token");
            string nickname = result.GetString("nickname");
            string maskedEmail = result.GetString("email_masked");
            SetStatus(string.Empty, false);
            AccountCreated?.Invoke(this, new AccountCreatedEventArgs(token, nickname, false, maskedEmail,
                result.GetInt("account_id"), result.GetTimestamp("expires_at")));
        }
    }

    /// <summary>Event arguments for a successfully created account.</summary>
    class AccountCreatedEventArgs : EventArgs
    {
        public AccountCreatedEventArgs(string token, string nickname, bool isAdmin, string maskedEmail,
            int accountId, long expiration)
        {
            Token = token;
            Nickname = nickname;
            IsAdmin = isAdmin;
            MaskedEmail = maskedEmail;
            AccountId = accountId;
            Expiration = expiration;
        }

        public string Token { get; }
        public string Nickname { get; }
        public bool IsAdmin { get; }
        public string MaskedEmail { get; }
        public int AccountId { get; }
        public long Expiration { get; }
    }

    /// <summary>
    /// A simple control that displays the captcha texture.
    /// </summary>
    class CaptchaBox : XNAControl
    {
        private Texture2D texture;

        public CaptchaBox(WindowManager windowManager) : base(windowManager)
        {
        }

        public void SetTexture(Texture2D texture)
        {
            this.texture = texture;
        }

        public override void Draw(GameTime gameTime)
        {
            FillControlArea(Color.Black);
            if (texture != null)
            {
                float scale = Math.Min((float)Width / texture.Width, (float)Height / texture.Height);
                var destinationRectangle = new Rectangle(
                    (Width - (int)(texture.Width * scale)) / 2,
                    (Height - (int)(texture.Height * scale)) / 2,
                    (int)(texture.Width * scale),
                    (int)(texture.Height * scale));
                DrawTexture(texture, destinationRectangle, Color.White);
            }

            base.Draw(gameTime);
        }
    }
}
