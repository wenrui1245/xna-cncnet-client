using System;
using System.IO;

using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Rampastring.XNAUI;
using SixLabors.ImageSharp.PixelFormats;
using Image = SixLabors.ImageSharp.Image;

namespace DTAClient.DXGUI.Generic;

/// <summary>Draws projected menu lettering and the illuminated achievement trophy.</summary>
internal sealed class CommandRoomMenuArt : IDisposable
{
    private readonly GraphicsDevice device;
    private readonly RasterizerState scanRasterizer = new() { CullMode = CullMode.None, ScissorTestEnable = true };
    private readonly Texture2D halo;
    private readonly Texture2D trophy;
    private readonly Texture2D litTrophy;

    public CommandRoomMenuArt(GraphicsDevice device, Texture2D halo)
    {
        this.device = device;
        this.halo = halo;
        try
        {
            using Stream stream = typeof(CommandRoomMenuArt).Assembly.GetManifestResourceStream("DTAClient.CommandRoomAssets.achievement-trophy.png")
                ?? throw new InvalidDataException("Missing command room achievement trophy.");
            using var image = Image.Load<Rgba32>(stream);
            trophy = AssetLoader.TextureFromImage(image) ?? throw new InvalidDataException("Could not load the achievement trophy.");
            image.ProcessPixelRows(accessor =>
            {
                for (int y = 0; y < accessor.Height; y++)
                {
                    var row = accessor.GetRowSpan(y);
                    for (int x = 0; x < row.Length; x++)
                    {
                        Rgba32 pixel = row[x];
                        float horizontal = (x / (float)row.Length - 0.37f) * 2.9f;
                        float vertical = (y / (float)accessor.Height - 0.23f) * 2.8f;
                        float light = (float)Math.Exp(-4f * (horizontal * horizontal + vertical * vertical));
                        row[x] = new Rgba32(LightChannel(pixel.R, light), LightChannel(pixel.G, light * 1.5f),
                            LightChannel(pixel.B, light * 3.7f), pixel.A);
                    }
                }
            });
            litTrophy = AssetLoader.TextureFromImage(image) ?? throw new InvalidDataException("Could not light the achievement trophy.");
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private static byte LightChannel(byte value, float light) => (byte)Math.Min(255f, value * (1f + light));

    public void DrawButton(Rectangle bounds, string title, string subtitle, float hover, float phase, float opacity)
    {
        float height = bounds.Height;
        float lift = height * hover * 0.055f;
        var main = new ProjectedText(title, 3, new Vector2(bounds.Center.X, bounds.Y + height * 0.418f - lift), height * 0.35f, bounds.Width * 0.83f);
        var detail = new ProjectedText(subtitle, 1, new Vector2(bounds.Center.X, bounds.Y + height * 0.676f - lift), height * 0.13f, bounds.Width * 0.75f);
        int footprintWidth = Math.Max(1, (int)(main.Bounds.Width * (1.13f + 0.14f * hover)));
        var spill = new Rectangle(bounds.Center.X - footprintWidth / 2, bounds.Y + (int)(height * 0.69f), footprintWidth, Math.Max(1, (int)(height * 0.23f)));
        Renderer.DrawTexture(halo, spill, new Color(61, 229, 255) * (opacity * (0.35f + 0.21f * hover)));

        // Light from the projector gives the glyphs visible depth over the illuminated terrain.
        var thickness = new Vector2(-0.041f, 0.065f) * height;
        for (int layer = 5; layer >= 1; layer--)
        {
            float depth = layer / 5f;
            Color color = Color.Lerp(new Color(40, 176, 205), new Color(4, 38, 64), depth) * (opacity * 0.58f);
            main.Draw(color, thickness * depth);
            detail.Draw(color * 0.74f, thickness * (depth * 0.52f));
        }

        main.DrawFace(Color.Lerp(new Color(182, 242, 252), Color.White, hover * 0.83f) * opacity);
        detail.DrawFace(new Color(126, 224, 243) * opacity);

        if (hover > 0f && phase < 0.62f)
            DrawLetterSweep(main, detail, phase / 0.62f, hover * opacity);
    }

    private void DrawLetterSweep(ProjectedText main, ProjectedText detail, float phase, float opacity)
    {
        Rectangle letters = Rectangle.Union(main.Bounds, detail.Bounds);
        Rectangle visible = Rectangle.Intersect(letters, device.Viewport.Bounds);
        if (visible.Width <= 0 || visible.Height <= 0)
            return;

        // Narrow scissor bands form a diagonal highlight across the glyphs without lighting the air beside them.
        int bandHeight = Math.Max(2, letters.Height / 12);
        int bandWidth = Math.Max(2, letters.Height / 10);
        float lean = letters.Height * 0.51f;
        float x = MathHelper.Lerp(letters.Left - lean - bandWidth, letters.Right, phase);
        Rectangle previous = device.ScissorRectangle;
        Renderer.PushSettings(new SpriteBatchSettings(SpriteSortMode.Immediate, BlendState.AlphaBlend,
            SamplerState.LinearClamp, DepthStencilState.None, scanRasterizer, null));
        try
        {
            for (int y = visible.Top; y < visible.Bottom; y += bandHeight)
            {
                int left = (int)(x + (letters.Bottom - y) * 0.51f);
                var band = Rectangle.Intersect(visible, new Rectangle(left, y, bandWidth, bandHeight));
                if (band.Width <= 0 || band.Height <= 0)
                    continue;

                device.ScissorRectangle = band;
                main.Draw(Color.White * opacity, Vector2.Zero);
                detail.Draw(Color.White * opacity, Vector2.Zero);
            }
        }
        finally
        {
            device.ScissorRectangle = previous;
            Renderer.PopSettings();
        }
    }

    private readonly struct ProjectedText
    {
        private readonly string text;
        private readonly int font;
        private readonly Vector2 position;
        private readonly float scale;

        public ProjectedText(string text, int font, Vector2 center, float height, float width)
        {
            this.text = text ?? string.Empty;
            this.font = font;
            Vector2 size = Renderer.GetTextDimensions(this.text, font);
            scale = Math.Min(height / Math.Max(1f, size.Y), width / Math.Max(1f, size.X));
            size *= scale;
            position = center - size * 0.5f;
            Bounds = new Rectangle((int)position.X, (int)position.Y, (int)Math.Ceiling(size.X), (int)Math.Ceiling(size.Y));
        }

        public Rectangle Bounds { get; }

        public void Draw(Color color, Vector2 offset) => Renderer.DrawString(text, font, position + offset, color, scale);

        public void DrawFace(Color color) => Renderer.DrawStringWithShadow(text, font, position, color, scale);
    }

    public void DrawTrophy(Rectangle bounds, float hover, float opacity)
    {
        float scale = Math.Min(bounds.Width / (float)trophy.Width, bounds.Height / (float)trophy.Height);
        int width = Math.Max(1, (int)Math.Round(trophy.Width * scale));
        int height = Math.Max(1, (int)Math.Round(trophy.Height * scale));
        var cup = new Rectangle(bounds.Center.X - width / 2, bounds.Bottom - height, width, height);
        int footWidth = Math.Max(1, (int)(width * 0.74f));
        var foot = new Rectangle(cup.Center.X - footWidth / 2, cup.Bottom - height / 10, footWidth, height / 7);
        Renderer.DrawTexture(halo, foot, Color.Black * (opacity * 0.78f));
        Renderer.DrawTexture(trophy, cup, Color.Lerp(new Color(205, 199, 185), Color.White, hover) * opacity);

        if (hover > 0f)
        {
            Renderer.DrawTexture(halo, foot, new Color(255, 180, 83) * (hover * opacity * 0.28f));
            Renderer.DrawTexture(litTrophy, cup, Color.White * (hover * opacity));
            var rim = new Rectangle(cup.X + (int)(width * 0.25f), cup.Y - height / 11, width / 6, height / 4);
            Renderer.DrawTexture(halo, rim, new Color(255, 225, 170) * (hover * opacity * 0.91f));
        }
    }

    public void DrawExitDoorLight(Rectangle bounds, float brightness)
    {
        if (brightness <= 0f)
            return;

        var signLight = new Rectangle(bounds.X, bounds.Y + bounds.Height / 6, bounds.Width, bounds.Height / 3);
        Renderer.DrawTexture(halo, signLight, new Color(255, 214, 145) * (brightness * 0.42f));
    }

    public void Dispose()
    {
        scanRasterizer.Dispose();
        trophy?.Dispose();
        litTrophy?.Dispose();
    }
}
