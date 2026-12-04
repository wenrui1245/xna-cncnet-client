#nullable enable

using System;

using ClientCore.Extensions;

using Microsoft.Xna.Framework;

using Rampastring.XNAUI;
using Rampastring.XNAUI.XNAControls;

namespace DTAClient.DXGUI.Generic
{
    /// <summary>A short, non-modal notification shown after returning from a game.</summary>
    internal sealed class AchievementNotification : XNAControl
    {
        private readonly Action openAchievements;
        private string description = string.Empty;
        private double remainingSeconds;

        public AchievementNotification(WindowManager windowManager, Action openAchievements) : base(windowManager)
        {
            this.openAchievements = openAchievements;
            Name = nameof(AchievementNotification);
            UpdateOrder = int.MaxValue;
            DrawOrder = int.MaxValue;
            Disable();
        }

        public void Show(string name, int count)
        {
            description = count == 1 ? name : string.Format("{0} and {1} more".L10N("Client:Achievements:MoreUnlocked"), name, count - 1);
            remainingSeconds = 8;
            Enable();
        }

        public override void Update(GameTime gameTime)
        {
            ClientRectangle = new Rectangle(Math.Max(0, WindowManager.RenderResolutionX - 436),
                Math.Max(0, WindowManager.RenderResolutionY - 108), 420, 92);
            remainingSeconds -= gameTime.ElapsedGameTime.TotalSeconds;

            if (remainingSeconds <= 0)
                Disable();

            base.Update(gameTime);
        }

        public override void OnLeftClick(InputEventArgs inputEventArgs)
        {
            inputEventArgs.Handled = true;
            Disable();
            openAchievements();
        }

        public override void Draw(GameTime gameTime)
        {
            float opacity = (float)Math.Min(1, Math.Min(8 - remainingSeconds, remainingSeconds) / 0.25);
            FillControlArea(Color.Black * (0.9f * opacity));
            DrawRectangle(new Rectangle(0, 0, Width, Height), UISettings.ActiveSettings.PanelBorderColor * opacity);
            DrawStringWithShadow("Achievement unlocked".L10N("Client:Achievements:UnlockedNotification"), 1,
                new Vector2(12, 10), UISettings.ActiveSettings.AltColor * opacity);

            string text = Renderer.FixText(Renderer.GetSafeString(description, 0), 0, Width - 24).Text;
            string firstLine = text.Split('\n')[0];

            DrawStringWithShadow(firstLine, 0, new Vector2(12, 38), Color.White * opacity);
            DrawStringWithShadow("Click to view achievements".L10N("Client:Achievements:ViewNotification"), 0,
                new Vector2(12, 64), UISettings.ActiveSettings.TextColor * opacity);
        }
    }
}