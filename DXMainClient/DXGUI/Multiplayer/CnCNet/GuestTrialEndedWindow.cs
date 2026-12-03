using ClientCore;
using ClientCore.Extensions;
using ClientGUI;
using Microsoft.Xna.Framework;
using Rampastring.Tools;
using Rampastring.XNAUI;
using Rampastring.XNAUI.XNAControls;
using System;
using System.Diagnostics;
using System.Linq;

namespace DTAClient.DXGUI.Multiplayer.CnCNet
{
    /// <summary>
    /// A mandatory, top-level window shown when a guest trial has ended.
    /// Cannot be dismissed without choosing an option: "Exit" quits the client,
    /// "Log In" and "Create Account" open the corresponding windows.
    /// If the game process is running while this window appears, it is killed.
    /// </summary>
    class GuestTrialEndedWindow : XNAWindow
    {
        public GuestTrialEndedWindow(WindowManager windowManager) : base(windowManager)
        {
        }

        /// <summary>Raised when the user chooses to log in / register; the host should open the login window.</summary>
        public event EventHandler LoginRequested;
        public event EventHandler RegisterRequested;

        private XNALabel lblTitle;
        private XNALabel lblText;

        public override void Initialize()
        {
            Name = "GuestTrialEndedWindow";
            ClientRectangle = new Rectangle(0, 0, 460, 260);
            BackgroundTexture = AssetLoader.LoadTextureUncached("logindialogbg.png");

            lblTitle = new XNALabel(WindowManager);
            lblTitle.Name = "lblTitle";
            lblTitle.FontIndex = 1;
            lblTitle.Text = "GUEST TRIAL ENDED".L10N("Client:Main:WoDTrialEndedTitle");
            AddChild(lblTitle);
            lblTitle.CenterOnParent();
            lblTitle.ClientRectangle = new Rectangle(lblTitle.X, 14, lblTitle.Width, lblTitle.Height);

            lblText = new XNALabel(WindowManager);
            lblText.Name = "lblText";
            lblText.ClientRectangle = new Rectangle(16, lblTitle.Bottom + 12, Width - 32, 90);
            lblText.Text = ("Your 2-hour guest trial is over.\n" +
                "Please log in to a registered account to continue playing.\n" +
                "Registration is free - it only exists to prevent people from\n" +
                "reselling or re-uploading modified versions of this mod.").L10N("Client:Main:WoDTrialEndedText");
            AddChild(lblText);

            // Width 160 matches the existing 160pxbtn.png theme asset.
            int buttonY = lblText.Bottom + 16;

            var btnExit = new XNAClientButton(WindowManager);
            btnExit.Name = "btnExit";
            btnExit.ClientRectangle = new Rectangle(16, buttonY, 133, 23);
            btnExit.Text = "Exit".L10N("Client:Main:WoDTrialExit");
            btnExit.LeftClick += (s, e) => Environment.Exit(0);
            AddChild(btnExit);

            var btnLogin = new XNAClientButton(WindowManager);
            btnLogin.Name = "btnLogin";
            btnLogin.ClientRectangle = new Rectangle((Width - 160) / 2, buttonY, 160, 23);
            btnLogin.Text = "LOG IN".L10N("Client:Main:WoDLogIn");
            btnLogin.LeftClick += (s, e) => { Disable(); LoginRequested?.Invoke(this, EventArgs.Empty); };
            AddChild(btnLogin);

            var btnRegister = new XNAClientButton(WindowManager);
            btnRegister.Name = "btnRegister";
            btnRegister.ClientRectangle = new Rectangle(Width - 149, buttonY, 133, 23);
            btnRegister.Text = "REGISTER".L10N("Client:Main:WoDTrialRegister");
            btnRegister.LeftClick += (s, e) => { Disable(); RegisterRequested?.Invoke(this, EventArgs.Empty); };
            AddChild(btnRegister);

            base.Initialize();
            CenterOnParent();
        }

        /// <summary>
        /// Kills the game process if it is running (the trial must not be
        /// bypassed by staying in-game while the trial window is open).
        /// </summary>
        public static void KillGameProcess()
        {
            try
            {
                foreach (string name in new[] { "gamemd", "Syringe" })
                {
                    foreach (var process in Process.GetProcessesByName(name))
                    {
                        try
                        {
                            process.Kill();
                            Logger.Log("GuestTrialEndedWindow: killed process " + name);
                        }
                        catch (Exception ex)
                        {
                            Logger.Log("GuestTrialEndedWindow: failed to kill " + name + ": " + ex.Message);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.Log("GuestTrialEndedWindow: KillGameProcess failed: " + ex.Message);
            }
        }
    }
}
