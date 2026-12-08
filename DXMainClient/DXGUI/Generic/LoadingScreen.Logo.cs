using System;
using System.Collections.Generic;
using ClientCore.Extensions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Rampastring.XNAUI;
using Image = SixLabors.ImageSharp.Image;

namespace DTAClient.DXGUI.Generic
{
    public partial class LoadingScreen
    {
        private const int LogoColumns = 14;
        private const int LogoRows = 8;
        private const float PieceTravelSeconds = 0.24f;
        private const float LogoSettledSeconds = 0.98f;
        private const float LogoDurationScale = 2f;
        private const float MinimumStartupSeconds = 1.14f * LogoDurationScale;

        private Texture2D startupLogo;
        private Texture2D startupBackdrop;
        private Rectangle logoArtwork;
        private readonly List<(Rectangle Source, Vector2 Offset, float Start)> logoPieces = new();
        private float logoElapsed;
        private bool skipLogoAssembly;
        private int startupProgressPercent;
        private bool drawnCompleteProgress;

        private void InitializeLogoAssembly()
        {
            using var stream = typeof(LoadingScreen).Assembly
                .GetManifestResourceStream("DTAClient.StartupAssets.war-of-dawn-logo.png")
                ?? throw new InvalidOperationException("The War of Dawn startup logo is missing.");
            using var image = Image.Load(stream);
            startupLogo = AssetLoader.TextureFromImage(image);
            CreateLogoPieces();
            startupBackdrop = CreateStartupBackdrop();
            DrawBorders = false;
            UpdateStartupBounds();
        }

        private void UpdateStartupBounds()
        {
            var bounds = new Rectangle(0, 0, WindowManager.RenderResolutionX, WindowManager.RenderResolutionY);
            if (ClientRectangle != bounds)
                ClientRectangle = bounds;
        }

        private void CreateLogoPieces()
        {
            int width = startupLogo.Width;
            int height = startupLogo.Height;
            var pixels = new Color[width * height];
            startupLogo.GetData(pixels);
            int left = width, top = height, right = 0, bottom = 0;
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    if (pixels[y * width + x].A == 0)
                        continue;

                    left = Math.Min(left, x);
                    top = Math.Min(top, y);
                    right = Math.Max(right, x + 1);
                    bottom = Math.Max(bottom, y + 1);
                }
            }

            logoArtwork = new Rectangle(left, top, right - left, bottom - top);
            for (int row = 0; row < LogoRows; row++)
            {
                int y0 = top + row * logoArtwork.Height / LogoRows;
                int y1 = top + (row + 1) * logoArtwork.Height / LogoRows;
                for (int column = 0; column < LogoColumns; column++)
                {
                    int x0 = left + column * logoArtwork.Width / LogoColumns;
                    int x1 = left + (column + 1) * logoArtwork.Width / LogoColumns;
                    var source = new Rectangle(x0, y0, x1 - x0, y1 - y0);
                    if (!ContainsArtwork(source, pixels, width))
                        continue;

                    float horizontal = (2f * column + 1f) / LogoColumns - 1f;
                    float vertical = (2f * row + 1f) / LogoRows - 1f;
                    float stagger = ((column * 3 + row * 5) % 4) * 0.015f;
                    // The title occupies the middle three rows of the trimmed artwork.
                    bool title = row >= 3 && row <= 5;
                    float start = title
                        ? 0.43f + 0.26f * column / (LogoColumns - 1) + stagger
                        : 0.05f + 0.31f * Math.Abs(horizontal) + stagger;
                    logoPieces.Add((source, new Vector2(horizontal * 52f, vertical * 32f), start));
                }
            }
        }

        private static bool ContainsArtwork(Rectangle piece, Color[] pixels, int width)
        {
            for (int y = piece.Top; y < piece.Bottom; y++)
            {
                for (int x = piece.Left; x < piece.Right; x++)
                {
                    if (pixels[y * width + x].A != 0)
                        return true;
                }
            }

            return false;
        }

        private static Texture2D CreateStartupBackdrop()
        {
            const int width = 96;
            const int height = 56;
            var edge = new Color(5, 12, 20);
            var center = new Color(23, 49, 65);
            var pixels = new Color[width * height];
            for (int y = 0; y < height; y++)
            {
                float dy = (y / (height - 1f) - 0.46f) * 2.2f;
                for (int x = 0; x < width; x++)
                {
                    float dx = (x / (width - 1f) - 0.5f) * 1.9f;
                    float glow = Math.Max(0f, 1f - dx * dx - dy * dy);
                    pixels[y * width + x] = Color.Lerp(edge, center, glow * glow);
                }
            }

            var texture = AssetLoader.CreateTexture(edge, width, height);
            texture.SetData(pixels);
            return texture;
        }

        protected override void DrawPanel()
        {
            if (startupLogo == null)
            {
                base.DrawPanel();
                return;
            }

            DrawTexture(startupBackdrop, new Rectangle(0, 0, Width, Height), Color.White);
            int width = Math.Max(1, Math.Min(440, (int)(Width * 0.48f)));
            float scale = (float)width / logoArtwork.Width;
            int height = (int)Math.Round(logoArtwork.Height * scale);
            var destination = new Rectangle((Width - width) / 2, (int)(Height * 0.45f) - height / 2, width, height);

            float animationTime = logoElapsed / LogoDurationScale;
            if (skipLogoAssembly || animationTime >= LogoSettledSeconds)
                DrawTexture(startupLogo, logoArtwork, destination, Color.White);
            else
                DrawLogoPieces(destination, scale, animationTime);

            const int font = 0;
            int trackWidth = Math.Min(width, 250);
            int trackY = destination.Bottom + 29;
            int percentWidth = (int)Math.Ceiling(Renderer.GetTextDimensions("100%", font).X);
            int trackX = (Width - trackWidth - 12 - percentWidth) / 2;
            FillRectangle(new Rectangle(trackX, trackY, trackWidth, 3), new Color(48, 78, 91));
            int filledWidth = trackWidth * startupProgressPercent / 100;
            if (filledWidth > 0)
                FillRectangle(new Rectangle(trackX, trackY, filledWidth, 3), new Color(214, 154, 83));

            string percentage = FormattableString.Invariant($"{startupProgressPercent}%");
            int textY = trackY + Renderer.GetSingleLineTextYPadding(font, 3);
            DrawString(percentage, font, new Vector2(trackX + trackWidth + 12, textY), Color.White);
            drawnCompleteProgress = startupProgressPercent == 100;

            if (!skipLogoAssembly && animationTime < LogoSettledSeconds)
            {
                string hint = "Esc skips the animation".L10N("Client:Main:WoDStartupSkipAnimation");
                float hintX = (Width - Renderer.GetTextDimensions(hint, font).X) / 2;
                DrawString(hint, font, new Vector2(hintX, trackY + 17), new Color(159, 184, 197));
            }
        }

        private void DrawLogoPieces(Rectangle destination, float scale, float animationTime)
        {
            foreach (var piece in logoPieces)
            {
                float progress = MathHelper.Clamp((animationTime - piece.Start) / PieceTravelSeconds, 0f, 1f);
                if (progress == 0f)
                    continue;

                float remaining = 1f - progress;
                float travel = remaining * remaining * remaining;
                int offsetX = (int)Math.Round(piece.Offset.X * travel * scale);
                int offsetY = (int)Math.Round(piece.Offset.Y * travel * scale);
                int left = (int)Math.Round((piece.Source.Left - logoArtwork.Left) * scale);
                int right = (int)Math.Round((piece.Source.Right - logoArtwork.Left) * scale);
                int top = (int)Math.Round((piece.Source.Top - logoArtwork.Top) * scale);
                int bottom = (int)Math.Round((piece.Source.Bottom - logoArtwork.Top) * scale);
                var target = new Rectangle(destination.X + left + offsetX, destination.Y + top + offsetY,
                    right - left, bottom - top);
                float opacity = Math.Min(1f, progress * 2.8f);
                DrawTexture(startupLogo, piece.Source, target, Color.White * opacity);
            }
        }
    }
}
