using System;
using ClientCore;
using ClientCore.Extensions;
using ClientGUI;
using Microsoft.Xna.Framework;
using Rampastring.XNAUI;
using Rampastring.XNAUI.XNAControls;

namespace DTAClient.DXGUI.Generic
{
    /// <summary>
    /// A window that redirects users to manually download an update.
    /// </summary>
    public class ManualUpdateQueryWindow : XNAWindow
    {
        public delegate void ClosedEventHandler(object sender, EventArgs e);
        public event ClosedEventHandler Closed;

        public ManualUpdateQueryWindow(WindowManager windowManager) : base(windowManager) { }

        private const int Padding = 14;
        private XNALabel lblDescription;
        private XNAClientButton btnDownload;
        private XNAClientButton btnClose;
        private int minimumHeight;

        private string downloadUrl;
        private string descriptionText;

        public override void Initialize()
        {
            Name = "ManualUpdateQueryWindow";
            ClientRectangle = new Rectangle(0, 0, 320, 154);
            BackgroundTexture = AssetLoader.LoadTexture("updatequerybg.png");

            lblDescription = new XNALabel(WindowManager);
            lblDescription.Name = nameof(lblDescription);
            lblDescription.ClientRectangle = new Rectangle(Padding, Padding, 0, 0);
            lblDescription.Text = ("Version {0} is available.\n\nManual download and installation is\nrequired.").L10N("Client:Main:ManualDownloadAvailable");

            btnDownload = new XNAClientButton(WindowManager);
            btnDownload.Name = nameof(btnDownload);
            btnDownload.ClientRectangle = new Rectangle(0, 0, 110, 23);
            btnDownload.Text = "View Downloads".L10N("Client:Main:ButtonViewDownloads");
            btnDownload.LeftClick += BtnDownload_LeftClick;

            btnClose = new XNAClientButton(WindowManager);
            btnClose.Name = nameof(btnClose);
            btnClose.ClientRectangle = new Rectangle(0, 0, 92, 23);
            btnClose.Text = "Close".L10N("Client:Main:ButtonClose");
            btnClose.LeftClick += BtnClose_LeftClick;

            AddChild(lblDescription);
            AddChild(btnDownload);
            AddChild(btnClose);

            base.Initialize();

            // loaded from INI
            descriptionText = lblDescription.Text;
            minimumHeight = Height;
            Width = Math.Max(Width, btnDownload.Width + btnClose.Width + 3 * Padding);
            LayoutPrompt();
        }

        private void LayoutPrompt()
        {
            // Older themes position Close outside the window. Anchor after applying the theme.
            int buttonHeight = Math.Max(btnDownload.Height, btnClose.Height);
            Height = Math.Max(minimumHeight, lblDescription.Bottom + 2 * Padding + buttonHeight);
            btnDownload.X = Padding;
            btnClose.X = Width - Padding - btnClose.Width;
            btnDownload.Y = Height - Padding - btnDownload.Height;
            btnClose.Y = Height - Padding - btnClose.Height;

            CenterOnParent();
        }

        private void BtnDownload_LeftClick(object sender, EventArgs e)
            => ProcessLauncher.StartShellProcess(downloadUrl);

        private void BtnClose_LeftClick(object sender, EventArgs e)
            => Closed?.Invoke(this, e);

        public void SetInfo(string version, string downloadUrl)
        {
            this.downloadUrl = downloadUrl;
            string message = string.Format(descriptionText, version);
            lblDescription.Text = Renderer.FixText(message, lblDescription.FontIndex, Width - lblDescription.X - Padding).Text;
            LayoutPrompt();
        }
    }
}
