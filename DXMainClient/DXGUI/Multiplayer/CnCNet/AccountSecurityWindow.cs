#nullable enable
using System;
using System.Text;
using System.Text.Json;
using System.Threading;
using ClientCore.Extensions;
using ClientGUI;
using DTAClient.Online;
using Microsoft.Xna.Framework;
using Rampastring.XNAUI;
using Rampastring.XNAUI.XNAControls;

namespace DTAClient.DXGUI.Multiplayer.CnCNet
{
    enum AccountSecurityMode { Unbind, ResetPassword, ChangePassword, Sessions }

    /// <summary>Account recovery remains available before a device can log in.</summary>
    sealed class AccountSecurityWindow : XNAWindow
    {
        private XNALabel title = null!;
        private XNATextBlock status = null!;
        private XNATextBox account = null!;
        private XNAPasswordBox password = null!;
        private XNAPasswordBox newPassword = null!;
        private XNAPasswordBox repeatPassword = null!;
        private XNATextBox code = null!;
        private XNALabel accountLabel = null!;
        private XNALabel passwordLabel = null!;
        private XNALabel newPasswordLabel = null!;
        private XNALabel repeatPasswordLabel = null!;
        private XNALabel codeLabel = null!;
        private XNAClientButton sendCode = null!;
        private XNAClientButton confirm = null!;
        private XNAClientButton close = null!;
        private AccountSecurityMode mode;
        private bool busy;
        private DateTime resendAt;

        public AccountSecurityWindow(WindowManager windowManager) : base(windowManager) { }

        public override void Initialize()
        {
            Name = nameof(AccountSecurityWindow);
            ClientRectangle = new Rectangle(0, 0, 460, 560);
            title = Label(string.Empty, 16);
            title.FontIndex = 1;
            status = new XNATextBlock(WindowManager);
            status.ClientRectangle = new Rectangle(16, 42, Width - 32, 65);
            status.Alpha = 0;
            AddChild(status);
            accountLabel = Label("Account (nickname or e-mail):".L10N("Client:Main:WoDAccount"), 118);
            account = new XNATextBox(WindowManager) { ClientRectangle = new Rectangle(16, 140, 420, 19), MaximumTextLength = 254, IMEDisabled = true };
            AddChild(account);
            passwordLabel = Label("Current password:".L10N("Client:Main:WoDCurrentPassword"), 174);
            password = PasswordBox(196);
            newPasswordLabel = Label("New password (12-128 characters):".L10N("Client:Main:WoDNewPassword"), 230);
            newPassword = PasswordBox(252);
            repeatPasswordLabel = Label("Repeat new password:".L10N("Client:Main:WoDRepeatPassword"), 286);
            repeatPassword = PasswordBox(308);
            codeLabel = Label("E-mail verification code:".L10N("Client:Main:WoDMailCode"), 342);
            code = new XNATextBox(WindowManager) { ClientRectangle = new Rectangle(16, 364, 180, 19), MaximumTextLength = 6, IMEDisabled = true };
            AddChild(code);
            sendCode = Button("Send code".L10N("Client:Main:WoDSecuritySendCode"), 16, 405);
            sendCode.LeftClick += (_, _) => SendCode();
            confirm = Button("Confirm".L10N("Client:Main:WoDSecurityConfirm"), Width - 176, 405);
            confirm.LeftClick += (_, _) => Confirm();
            close = Button("Close".L10N("Client:Main:ButtonClose"), (Width - 160) / 2, Height - 42);
            close.LeftClick += (_, _) =>
            {
                password.Password = newPassword.Password = repeatPassword.Password = string.Empty;
                code.Text = string.Empty;
                Disable();
            };
            base.Initialize();
            // GenericWindow.ini is applied by the base initializer and can set a translucent texture.
            // Apply the security dialog's opaque surface after theming so underlying credentials stay hidden.
            BackgroundTexture = AssetLoader.CreateTexture(new Color(18, 20, 24), 1, 1);
            RemapColor = Color.White;
            PanelBackgroundDrawMode = PanelBackgroundImageDrawMode.STRETCHED;
            status.DrawBorders = false;
            CenterOnParent();
        }

        private XNALabel Label(string text, int y)
        {
            var label = new XNALabel(WindowManager);
            label.ClientRectangle = new Rectangle(16, y, 0, 0);
            label.Text = text;
            AddChild(label);
            return label;
        }

        private XNAPasswordBox PasswordBox(int y)
        {
            var box = new XNAPasswordBox(WindowManager) { ClientRectangle = new Rectangle(16, y, 420, 19), MaximumTextLength = 128, IMEDisabled = true };
            AddChild(box);
            return box;
        }

        private XNAClientButton Button(string text, int x, int y)
        {
            var button = new XNAClientButton(WindowManager) { ClientRectangle = new Rectangle(x, y, 160, 23), Text = text };
            AddChild(button);
            return button;
        }

        public void Open(AccountSecurityMode securityMode, string accountName)
        {
            mode = securityMode;
            account.Text = accountName;
            password.Password = newPassword.Password = repeatPassword.Password = string.Empty;
            code.Text = string.Empty;
            status.Text = string.Empty;
            resendAt = DateTime.MinValue;
            bool sessions = mode == AccountSecurityMode.Sessions;
            bool needsNewPassword = mode is AccountSecurityMode.ResetPassword or AccountSecurityMode.ChangePassword;
            bool needsOldPassword = mode is AccountSecurityMode.Unbind or AccountSecurityMode.ChangePassword;
            bool needsCode = mode is AccountSecurityMode.Unbind or AccountSecurityMode.ResetPassword;
            account.Visible = accountLabel.Visible = !sessions;
            password.Visible = passwordLabel.Visible = needsOldPassword;
            newPassword.Visible = newPasswordLabel.Visible = needsNewPassword;
            repeatPassword.Visible = repeatPasswordLabel.Visible = needsNewPassword;
            code.Visible = codeLabel.Visible = sendCode.Visible = needsCode;
            confirm.Text = sessions ? "Revoke all sessions".L10N("Client:Main:WoDRevokeSessions") : "Confirm".L10N("Client:Main:WoDSecurityConfirm");
            title.Text = mode switch
            {
                AccountSecurityMode.Unbind => "Change computer".L10N("Client:Main:WoDSecurityUnbind"),
                AccountSecurityMode.ResetPassword => "Reset password".L10N("Client:Main:WoDSecurityResetTitle"),
                AccountSecurityMode.ChangePassword => "Change password".L10N("Client:Main:WoDSecurityChange"),
                _ => "Active sessions".L10N("Client:Main:WoDSecuritySessions"),
            };
            status.Text = mode switch
            {
                AccountSecurityMode.Unbind => "Verify your password and e-mail code to unbind this account. Existing sessions will be revoked.".L10N("Client:Main:WoDSecurityUnbindHint"),
                AccountSecurityMode.ResetPassword => "Reset your password using the bound e-mail. Existing sessions will be revoked.".L10N("Client:Main:WoDSecurityResetHint"),
                AccountSecurityMode.ChangePassword => "Choose a new account password. This will sign out all active sessions.".L10N("Client:Main:WoDSecurityChangeHint"),
                _ => string.Empty,
            };
            status.ClientRectangle = new Rectangle(16, 42, Width - 32, sessions ? 245 : 56);
            int nextY = 108;
            if (!sessions)
            {
                PositionRow(accountLabel, account, ref nextY);
                if (needsOldPassword)
                    PositionRow(passwordLabel, password, ref nextY);
                if (needsNewPassword)
                {
                    PositionRow(newPasswordLabel, newPassword, ref nextY);
                    PositionRow(repeatPasswordLabel, repeatPassword, ref nextY);
                }
                if (needsCode)
                    PositionRow(codeLabel, code, ref nextY);
            }
            else
                nextY = 304;

            nextY += 8;
            sendCode.ClientRectangle = new Rectangle(16, nextY, 160, 23);
            confirm.ClientRectangle = new Rectangle(Width - 176, nextY, 160, 23);
            close.ClientRectangle = new Rectangle((Width - 160) / 2, nextY + 46, 160, 23);
            ClientRectangle = new Rectangle(X, Y, Width, nextY + 92);
            CenterOnParent();
            SetBusy(false);
            account.Enabled = mode is AccountSecurityMode.Unbind or AccountSecurityMode.ResetPassword;
            Enable();
            if (sessions)
                Run(() => AccountsApi.ListSessions(AccountSession.Token), ShowSessions);
        }

        private static void PositionRow(XNALabel label, XNATextBox box, ref int nextY)
        {
            label.ClientRectangle = new Rectangle(16, nextY, label.Width, label.Height);
            box.ClientRectangle = new Rectangle(16, nextY + 22, box.Width, box.Height);
            nextY += 56;
        }

        private void SetBusy(bool value)
        {
            busy = value;
            confirm.Enabled = sendCode.Enabled = close.Enabled = !value;
            account.Enabled = !value && mode is AccountSecurityMode.Unbind or AccountSecurityMode.ResetPassword;
            password.Enabled = newPassword.Enabled = repeatPassword.Enabled = code.Enabled = !value;
        }

        private void Run(Func<ApiResult> action, Action<ApiResult> completed)
        {
            if (busy)
                return;

            SetBusy(true);
            status.Text = "Please wait...".L10N("Client:Main:WoDSecurityWaiting");
            new Thread(() =>
            {
                var result = action();
                WindowManager.AddCallback(new Action(() =>
                {
                    SetBusy(false);
                    completed(result);
                }));
            }) { IsBackground = true, Name = "WoDAccountSecurity" }.Start();
        }

        private void SendCode()
        {
            if (DateTime.UtcNow < resendAt)
            {
                status.Text = "Wait 60 seconds before requesting another code.".L10N("Client:Main:WoDSecurityCodeCooldown");
                return;
            }

            string name = account.Text.Trim();
            if (name.Length == 0)
                return;

            resendAt = DateTime.UtcNow.AddSeconds(60);
            Run(() => mode == AccountSecurityMode.Unbind ? AccountsApi.UnbindInit(name) : AccountsApi.ResetPasswordInit(name),
                result => status.Text = result.Ok ? result.GetString("message") : result.Error);
        }

        private void Confirm()
        {
            string name = account.Text.Trim();
            string oldPassword = password.Password;
            string replacement = newPassword.Password;
            string verification = code.Text.Trim();
            if (mode is AccountSecurityMode.ResetPassword or AccountSecurityMode.ChangePassword &&
                (replacement.Length < 12 || replacement != repeatPassword.Password))
            {
                status.Text = "Use a password of at least 12 characters and enter it twice.".L10N("Client:Main:WoDSecurityPasswordHint");
                return;
            }

            string token = AccountSession.Token;
            Run(() => mode switch
            {
                AccountSecurityMode.Unbind => AccountsApi.UnbindConfirm(name, oldPassword, verification),
                AccountSecurityMode.ResetPassword => AccountsApi.ResetPasswordConfirm(name, verification, replacement),
                AccountSecurityMode.ChangePassword => AccountsApi.ChangePassword(token, oldPassword, replacement),
                _ => AccountsApi.RevokeAllSessions(token),
            }, result =>
            {
                password.Password = newPassword.Password = repeatPassword.Password = string.Empty;
                if (!result.Ok)
                {
                    status.Text = result.Error;
                    return;
                }

                code.Text = string.Empty;
                status.Text = "Completed. Previous sessions have been revoked; log in again.".L10N("Client:Main:WoDSecurityDone");
                confirm.Enabled = sendCode.Enabled = false;
                if (AccountSession.HasSession)
                {
                    Disable();
                    AccountSession.ClearSession();
                }
            });
        }

        private void ShowSessions(ApiResult result)
        {
            if (!result.Ok || result.Data is not JsonElement data || !data.TryGetProperty("sessions", out var sessions))
            {
                status.Text = result.Error;
                return;
            }

            var display = new StringBuilder();
            int shown = 0;
            foreach (var session in sessions.EnumerateArray())
            {
                if (++shown > 7)
                {
                    display.AppendLine("…");
                    break;
                }

                string issued = DateTimeOffset.FromUnixTimeSeconds(session.GetProperty("created_at").GetInt64()).ToLocalTime().ToString("yyyy-MM-dd HH:mm");
                display.Append(issued).Append(" | ").Append(session.GetProperty("ip").GetString());
                if (session.GetProperty("current").GetBoolean())
                    display.Append(" *");
                display.AppendLine();
            }

            display.AppendLine("* Current session. Revoking all also signs out this client.".L10N("Client:Main:WoDSecuritySessionsHint"));
            status.Text = display.ToString();
        }
    }
}
