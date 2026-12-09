using System;
using System.IO;

using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Rampastring.XNAUI;
using SixLabors.ImageSharp.PixelFormats;
using Image = SixLabors.ImageSharp.Image;

namespace DTAClient.DXGUI.Generic;

/// <summary>Draws the open holographic rails and the illuminated achievement trophy.</summary>
internal sealed class CommandRoomMenuArt : IDisposable
{
    private static readonly Color CoolRail = new(79, 215, 237);
    private static readonly Color HotRail = new(171, 246, 255);
    private static readonly Vector2[] Rail = [new(0.035f, 0.31f), new(0.115f, 0.11f), new(0.221f, 0.11f),
        new(0.244f, 0.155f), new(0.765f, 0.155f), new(0.806f, 0.11f)];

    private readonly Texture2D halo;
    private readonly Texture2D glass;
    private readonly Texture2D trophy;
    private readonly Texture2D litTrophy;

    public CommandRoomMenuArt(GraphicsDevice device, Texture2D halo)
    {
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
            glass = CreateGlass(device);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private static byte LightChannel(byte value, float light) => (byte)Math.Min(255f, value * (1f + light));

    private static Texture2D CreateGlass(GraphicsDevice device)
    {
        const int width = 224;
        const int height = 64;
        var pixels = new Color[width * height];
        var tint = new Color(6, 29, 44);
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                float side = Math.Min(x, width - 1 - x) / (float)width;
                float edge = Math.Min(y, height - 1 - y) / (float)height;
                float horizontal = MathHelper.SmoothStep(0f, 1f, Math.Min(1f, side * 9f));
                float vertical = MathHelper.SmoothStep(0f, 1f, Math.Min(1f, Math.Max(0f, edge - 0.04f) * 9f));
                pixels[y * width + x] = tint * (horizontal * vertical * (y % 4 == 0 ? 0.76f : 0.94f));
            }
        }

        var texture = new Texture2D(device, width, height);
        texture.SetData(pixels);
        return texture;
    }

    public void DrawButton(Rectangle bounds, string title, string subtitle, float hover, float phase, float opacity)
    {
        Renderer.DrawTexture(glass, bounds, Color.White * opacity);
        var railColor = Color.Lerp(CoolRail, HotRail, hover) * (opacity * MathHelper.Lerp(0.71f, 1f, hover));
        int thickness = Math.Max(1, (int)Math.Round(bounds.Height * 0.020f));

        Vector2 At(Vector2 uv) => new(bounds.X + bounds.Width * uv.X, bounds.Y + bounds.Height * uv.Y);

        void DrawSegment(Vector2 start, Vector2 end, Color color, int width) => Renderer.DrawLine(At(start), At(end), color, width);

        for (int side = 0; side < 2; side++)
        {
            Vector2 Mirror(Vector2 p) => side == 0 ? p : Vector2.One - p;

            for (int i = 1; i < Rail.Length; i++)
            {
                Vector2 start = Mirror(Rail[i - 1]);
                Vector2 end = Mirror(Rail[i]);
                DrawSegment(start, end, railColor * (0.09f + 0.10f * hover), thickness * 5);
                DrawSegment(start, end, railColor, thickness);
            }

            for (int accent = 0; accent < 3; accent++)
            {
                float x = 0.125f + accent * 0.023f;
                DrawSegment(Mirror(new Vector2(x, 0.236f)), Mirror(new Vector2(x + 0.022f, 0.171f)), railColor * 0.87f, thickness);
            }

            for (int arrow = 0; arrow < 2; arrow++)
            {
                float x = 0.096f + arrow * 0.027f;
                Vector2 head = Mirror(new Vector2(x + 0.021f, 0.5f));
                DrawSegment(Mirror(new Vector2(x, 0.44f)), head, railColor, thickness);
                DrawSegment(head, Mirror(new Vector2(x, 0.56f)), railColor, thickness);
            }
        }

        if (hover > 0f && phase < 0.62f)
        {
            // Sweep a single oblique glint, clipping it to the face of the hologram.
            const float slope = 0.17f;
            float x = MathHelper.Lerp(0.02f - slope, 0.98f, phase / 0.62f);
            float bottom = Math.Max(0.08f, 1f - (0.95f - x) / slope);
            float top = Math.Min(0.92f, 1f - (0.05f - x) / slope);
            if (top > bottom)
            {
                var start = new Vector2(x + slope * (1f - bottom), bottom);
                var end = new Vector2(x + slope * (1f - top), top);
                DrawSegment(start, end, HotRail * (opacity * hover * 0.27f), thickness * 4);
                DrawSegment(start, end, Color.White * (opacity * hover), Math.Max(1, thickness / 2));
            }
        }

        DrawTitle(title, 3, At(new Vector2(0.5f, 0.436f)), bounds.Height * 0.31f, bounds.Width * 0.64f,
            new Color(213, 252, 255) * opacity);
        DrawTitle(subtitle, 1, At(new Vector2(0.5f, 0.661f)), bounds.Height * 0.126f, bounds.Width * 0.66f,
            new Color(147, 225, 235) * opacity);
    }

    private static void DrawTitle(string text, int font, Vector2 center, float height, float width, Color color)
    {
        if (string.IsNullOrEmpty(text))
            return;

        Vector2 size = Renderer.GetTextDimensions(text, font);
        float scale = Math.Min(height / size.Y, width / size.X);
        Renderer.DrawStringWithShadow(text, font, center - size * (scale * 0.5f), color, scale);
    }

    public void DrawTrophy(Rectangle bounds, float hover, float opacity)
    {
        float scale = Math.Min(bounds.Width / (float)trophy.Width, bounds.Height / (float)trophy.Height);
        int width = Math.Max(1, (int)Math.Round(trophy.Width * scale));
        int height = Math.Max(1, (int)Math.Round(trophy.Height * scale));
        var cup = new Rectangle(bounds.Center.X - width / 2, bounds.Bottom - height, width, height);
        var foot = new Rectangle(cup.Center.X - width / 2, cup.Bottom - height / 6, width, height / 4);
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

    public void Dispose()
    {
        glass?.Dispose();
        trophy?.Dispose();
        litTrophy?.Dispose();
    }
}
