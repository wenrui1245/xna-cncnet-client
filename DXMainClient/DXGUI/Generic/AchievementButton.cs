#nullable enable

using System;
using System.IO;

using ClientGUI;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Rampastring.XNAUI;
using Image = SixLabors.ImageSharp.Image;

namespace DTAClient.DXGUI.Generic
{
    /// <summary>A themed button with a gold championship trophy and a localized label.</summary>
    internal sealed class AchievementButton : XNAClientButton
    {
        private Texture2D? trophy;

        public AchievementButton(WindowManager windowManager) : base(windowManager)
        {
            AdaptiveText = false;
            TextColorIdle = new Color(233, 196, 109);
            TextColorHover = new Color(255, 239, 190);
        }

        public override void Initialize()
        {
            using Stream stream = typeof(AchievementButton).Assembly.GetManifestResourceStream("DTAClient.Icons.champion-trophy.png")
                ?? throw new InvalidOperationException("The achievement trophy resource is missing.");
            using var image = Image.Load(stream);
            trophy = AssetLoader.TextureFromImage(image);
            ToolTipText = Text;

            base.Initialize();
        }

        public override void Draw(GameTime gameTime)
        {
            int iconSize = Math.Max(1, Math.Min(26, Height - 6));
            const int gap = 7;
            int groupWidth = iconSize + gap + (int)Math.Ceiling(Renderer.GetTextDimensions(Text, FontIndex).X);
            int iconX = Math.Max(6, (Width - groupWidth) / 2);
            TextXPosition = iconX + iconSize + gap;
            TextYPosition = Renderer.GetTextYPadding(Text, FontIndex, Height);

            base.Draw(gameTime);

            if (trophy != null)
            {
                var tint = Color.Lerp(new Color(225, 211, 177), Color.White, HoverTextureAlpha);
                float opacity = Enabled && AllowClick ? Alpha : Alpha * 0.45f;
                DrawTexture(trophy, new Rectangle(iconX, (Height - iconSize) / 2, iconSize, iconSize), tint * opacity);
            }
        }

        public override void Kill()
        {
            trophy?.Dispose();
            trophy = null;

            base.Kill();
        }
    }
}
