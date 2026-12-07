using ClientCore;
using ClientGUI;
using DTAClient.Domain;
using ClientCore.Extensions;
using Microsoft.Xna.Framework;
using Rampastring.XNAUI;
using Rampastring.Tools;
using System;
using System.Diagnostics;
using System.Linq;

namespace DTAClient.DXGUI.Generic
{
    public class ExtrasWindow : XNAWindow
    {
        private StatisticsWindow statisticsWindow;
        private TechTreeWindow techTreeWindow;

        public ExtrasWindow(WindowManager windowManager, StatisticsWindow statisticsWindow) : base(windowManager)
        {
            this.statisticsWindow = statisticsWindow;
        }

        public override void Initialize()
        {
            Name = "ExtrasWindow";
            ClientRectangle = new Rectangle(0, 0, 284, 190);
            BackgroundTexture = AssetLoader.LoadTexture("extrasMenu.png");

            var btnExStatistics = new XNAClientButton(WindowManager);
            btnExStatistics.Name = nameof(btnExStatistics);
            btnExStatistics.ClientRectangle = new Rectangle(76, 17, UIDesignConstants.BUTTON_WIDTH_133, UIDesignConstants.BUTTON_HEIGHT);
            btnExStatistics.Text = "Statistics".L10N("Client:Main:Statistics");
            btnExStatistics.LeftClick += BtnExStatistics_LeftClick;

            var btnExMapEditor = new XNAClientButton(WindowManager);
            btnExMapEditor.Name = nameof(btnExMapEditor);
            btnExMapEditor.ClientRectangle = new Rectangle(76, 59, UIDesignConstants.BUTTON_WIDTH_133, UIDesignConstants.BUTTON_HEIGHT);
            btnExMapEditor.Text = "Map Editor".L10N("Client:Main:MapEditor");
            btnExMapEditor.LeftClick += BtnExMapEditor_LeftClick;

            var btnExCredits = new XNAClientButton(WindowManager);
            btnExCredits.Name = nameof(btnExCredits);
            btnExCredits.ClientRectangle = new Rectangle(76, 101, UIDesignConstants.BUTTON_WIDTH_133, UIDesignConstants.BUTTON_HEIGHT);
            btnExCredits.Text = "Credits".L10N("Client:Main:Credits");
            btnExCredits.LeftClick += BtnExCredits_LeftClick;

            var btnExCancel = new XNAClientButton(WindowManager);
            btnExCancel.Name = nameof(btnExCancel);
            btnExCancel.ClientRectangle = new Rectangle(76, 160, UIDesignConstants.BUTTON_WIDTH_133, UIDesignConstants.BUTTON_HEIGHT);
            btnExCancel.Text = "Cancel".L10N("Client:Main:ButtonCancel");
            btnExCancel.LeftClick += BtnExCancel_LeftClick;

            AddChild(btnExStatistics);
            AddChild(btnExMapEditor);
            AddChild(btnExCredits);
            AddChild(btnExCancel);

            base.Initialize();

            if (string.Equals(ClientConfiguration.Instance.LongGameName, "War of Dawn", StringComparison.OrdinalIgnoreCase))
                AddTechTreeButton(btnExStatistics, btnExCancel);

            CenterOnParent();
            UseWindowMotion(new Vector2(0, 14), 170f);
        }

        private void AddTechTreeButton(XNAClientButton template, XNAClientButton cancel)
        {
            int gap = Math.Max(12, template.Height / 3);
            int bottom = Children.OfType<XNAClientButton>()
                .Where(button => button.Visible && button != cancel)
                .Select(button => button.Bottom).DefaultIfEmpty(template.Bottom).Max();
            var button = new XNAClientButton(WindowManager)
            {
                Name = "btnExTechTree",
                Text = "Tech Tree".L10N("Client:TechTree:Title"),
                IdleTexture = template.IdleTexture,
                HoverTexture = template.HoverTexture,
                HoverSoundEffect = template.HoverSoundEffect,
                FontIndex = template.FontIndex,
                TextColorIdle = template.TextColorIdle,
                TextColorHover = template.TextColorHover,
                ClientRectangle = new Rectangle(template.X, bottom + gap, template.Width, template.Height)
            };
            if (cancel.Visible && cancel.ClientRectangle.Intersects(button.ClientRectangle))
                cancel.Y = button.Bottom + gap;

            Height = Math.Max(Height, Math.Max(button.Bottom, cancel.Bottom) + 12);
            button.LeftClick += BtnExTechTree_LeftClick;
            AddChild(button);
        }

        private void BtnExTechTree_LeftClick(object sender, EventArgs e)
        {
            if (techTreeWindow == null)
            {
                techTreeWindow = new TechTreeWindow(WindowManager, Enable);
                DarkeningPanel.AddAndInitializeWithControl(WindowManager, techTreeWindow);
            }

            Disable();
            techTreeWindow.Open();
        }

        private void BtnExStatistics_LeftClick(object sender, EventArgs e)
        {
            Disable();
            statisticsWindow.Enable();
        }

        private void BtnExMapEditor_LeftClick(object sender, EventArgs e)
        {
            OSVersion osVersion = ClientConfiguration.Instance.GetOperatingSystemVersion();
            using var mapEditorProcess = new Process();

            if (osVersion != OSVersion.UNIX)
                mapEditorProcess.StartInfo.FileName = SafePath.CombineFilePath(ProgramConstants.GamePath, ClientConfiguration.Instance.MapEditorExePath);
            else
                mapEditorProcess.StartInfo.FileName = SafePath.CombineFilePath(ProgramConstants.GamePath, ClientConfiguration.Instance.UnixMapEditorExePath);

            mapEditorProcess.StartInfo.UseShellExecute = false;

            mapEditorProcess.Start();

            Disable();
        }

        private void BtnExCredits_LeftClick(object sender, EventArgs e)
        {
            ProcessLauncher.StartShellProcess(ClientConfiguration.Instance.CreditsURL);
        }

        private void BtnExCancel_LeftClick(object sender, EventArgs e)
        {
            CloseWithMotion();
        }
    }
}
