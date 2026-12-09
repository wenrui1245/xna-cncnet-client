using System;
using System.Globalization;
using System.IO;

using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Rampastring.XNAUI;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;
using Rectangle = Microsoft.Xna.Framework.Rectangle;
using Color = Microsoft.Xna.Framework.Color;

namespace DTAClient.DXGUI.Generic;

/// <summary>The War of Dawn main menu's background and instrument displays.</summary>
internal sealed class CommandRoomScene : IDisposable
{
    private const int ArtWidth = CommandRoomCamera.ArtWidth;
    private const int ArtHeight = CommandRoomCamera.ArtHeight;
    private static readonly Rectangle Windows = new(450, 90, 1360, 330);
    private static readonly Rectangle CampaignScreen = new(114, 151, 307, 148);
    private static readonly Rectangle CampaignTitle = new(123, 154, 292, 52);
    private static readonly Rectangle VersionReadout = new(1739, 416, 70, 34);
    private static readonly Rectangle PlayersReadout = new(800, 413, 266, 38);
    private static readonly Rectangle ExitWall = new(1808, 100, 112, 498);
    private static readonly Rectangle ExitDoor = new(1816, 345, 96, 242);
    private static readonly Color Aqua = new(85, 233, 243);
    private static readonly Color ScreenWhite = new(195, 252, 255);
    private static readonly Color Amber = new(255, 162, 91);
    private static readonly Vector2 Projector = new(960f, 105f);
    private static readonly Vector2[] Coast =
    [
        new(252, 191), new(269, 185), new(291, 189), new(308, 179), new(324, 187),
        new(340, 183), new(354, 198), new(376, 193), new(389, 202), new(383, 219),
        new(395, 236), new(377, 245), new(367, 261), new(349, 258), new(331, 267),
        new(311, 259), new(290, 263), new(277, 247), new(263, 242), new(268, 222),
        new(254, 210), new(252, 191)
    ];
    private static readonly Vector2[] HostileSectors = [new(303, 206), new(346, 231), new(370, 211), new(311, 249)];
    private static readonly Vector2[] RadarContacts = [new(-21, -17), new(34, -13), new(9, 28), new(-29, 19), new(15, -31)];

    private readonly Texture2D room;
    private readonly Texture2D windows;
    private readonly Texture2D halo;
    private readonly Texture2D sun;
    private readonly Texture2D moon;
    private readonly Texture2D logo;
    private readonly Texture2D campaignTitle;
    private readonly Texture2D exitWall;
    private readonly GraphicsDevice device;
    private readonly CommandRoomCamera camera;
    private readonly CommandRoomTerrain terrain;
    private RenderTarget2D roomPlate;
    private RenderTarget2D worldPlate;
    private bool overheadCaptured;
    public CommandRoomMenuArt MenuArt { get; }
    private float scale;
    private Vector2 origin;

    public CommandRoomScene(GraphicsDevice graphicsDevice)
    {
        device = graphicsDevice;
        try
        {
            room = ReadTexture("CommandRoomAssets.room.png");
            windows = ReadTexture("CommandRoomAssets.windows.jpg");
            logo = ReadTexture("StartupAssets.war-of-dawn-logo.png", holographic: true);
            campaignTitle = ReadTexture("CommandRoomAssets.campaign-title.png");
            exitWall = ReadTexture("CommandRoomAssets.exit-wall.png");
            halo = CreateCelestialTexture(graphicsDevice, (x, y, radius) => Color.White * (float)Math.Pow(Math.Max(0, 1f - radius), 2.4));
            sun = CreateCelestialTexture(graphicsDevice, (x, y, radius) => new Color(255, 245, 208)
                * MathHelper.SmoothStep(0f, 1f, MathHelper.Clamp((1f - radius) * 6f, 0f, 1f)));
            moon = CreateCelestialTexture(graphicsDevice, PaintMoon);
            camera = new CommandRoomCamera(graphicsDevice);
            terrain = new CommandRoomTerrain(graphicsDevice);
            MenuArt = new CommandRoomMenuArt(graphicsDevice, halo);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private static Texture2D ReadTexture(string resource, bool holographic = false)
    {
        using Stream stream = typeof(CommandRoomScene).Assembly.GetManifestResourceStream("DTAClient." + resource)
            ?? throw new InvalidDataException("Missing command room asset: " + resource);
        using var image = Image.Load<Rgba32>(stream);
        if (holographic)
        {
            // The original emblem has clear top and bottom margins. Retain the full emblem.
            image.Mutate(canvas => canvas.Crop(new SixLabors.ImageSharp.Rectangle(0, 42, image.Width, 156)));
            image.ProcessPixelRows(accessor =>
            {
                for (int y = 0; y < accessor.Height; y++)
                {
                    var row = accessor.GetRowSpan(y);
                    for (int x = 0; x < row.Length; x++)
                    {
                        Rgba32 color = row[x];
                        float value = (0.26f * color.R + 0.60f * color.G + 0.14f * color.B) / 255f;
                        float scan = y % 5 == 0 ? 0.68f : 1f;
                        row[x] = new Rgba32((byte)(100 + 100 * value), (byte)(188 + 65 * value),
                            255, (byte)(color.A * value * scan));
                    }
                }
            });
        }
        return AssetLoader.TextureFromImage(image) ?? throw new InvalidDataException("Could not load " + resource);
    }

    private static Texture2D CreateCelestialTexture(GraphicsDevice device, Func<float, float, float, Color> paint)
    {
        const int size = 96;
        var pixels = new Color[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) * (2f / size) - 1f;
                float v = (y + 0.5f) * (2f / size) - 1f;
                pixels[y * size + x] = paint(u, v, (float)Math.Sqrt(u * u + v * v));
            }
        }
        var texture = new Texture2D(device, size, size);
        texture.SetData(pixels);
        return texture;
    }

    private static float DiscAlpha(float radius) => MathHelper.Clamp((1f - radius) * 45f, 0f, 1f);

    private static Color PaintMoon(float x, float y, float radius)
    {
        if (radius >= 1f)
            return Color.Transparent;

        float surface = 0.86f + 0.07f * (float)(Math.Sin(16f * x + 9f * y) * Math.Cos(10f * y - 5f * x));
        float basin = 0.19f * (float)Math.Exp(-9f * ((x + 0.32f) * (x + 0.32f) + (y - 0.10f) * (y - 0.10f)));
        float shadow = MathHelper.SmoothStep(0.12f, 1f, MathHelper.Clamp((x + 0.70f) * 1.35f, 0f, 1f));
        return Color.Lerp(new Color(54, 76, 110), new Color(224, 240, 255), surface - basin)
            * (DiscAlpha(radius) * shadow);
    }

    public static Rectangle GetCampaignScreenBounds(Rectangle viewport, float pitch) => ProjectCockpit(CampaignScreen, viewport, pitch);
    public static Rectangle GetVersionReadoutBounds(Rectangle viewport, float pitch) => ProjectCockpit(VersionReadout, viewport, pitch);
    public static Rectangle GetPlayersReadoutBounds(Rectangle viewport, float pitch) => ProjectCockpit(PlayersReadout, viewport, pitch);
    public static Rectangle GetExitDoorBounds(Rectangle viewport, float pitch) => ProjectCockpit(ExitDoor, viewport, pitch);

    public static float CockpitVisibility(float pitch) => 1f - MathHelper.SmoothStep(0f, 1f, Math.Min(1f, pitch / 0.28f));

    public static Rectangle Project(Rectangle art, Rectangle viewport)
    {
        (Vector2 position, float factor) = Fit(viewport);
        return Project(art, position, factor);
    }

    public static Rectangle ProjectCockpit(Rectangle art, Rectangle viewport, float pitch)
    {
        if (pitch <= 0f)
            return Project(art, viewport);

        return CommandRoomCamera.ProjectArt(art, Project(new Rectangle(0, 0, ArtWidth, ArtHeight), viewport), pitch);
    }

    private static (Vector2 Position, float Scale) Fit(Rectangle viewport)
    {
        float factor = Math.Min(viewport.Width / (float)ArtWidth, viewport.Height / (float)ArtHeight);
        return (new Vector2(viewport.X + (viewport.Width - ArtWidth * factor) * 0.5f,
            viewport.Y + (viewport.Height - ArtHeight * factor) * 0.5f), factor);
    }

    public void Draw(Rectangle viewport, DateTime localTime, double elapsedSeconds)
        => DrawTableView(viewport, localTime, elapsedSeconds, 0f);

    public void DrawTableView(Rectangle viewport, DateTime localTime, double elapsedSeconds, float pitch)
    {
        var background = new Color(6, 11, 18);
        Renderer.FillRectangle(viewport, background);
        Rectangle destination = Project(new Rectangle(0, 0, ArtWidth, ArtHeight), viewport);
        int width = Math.Min(ArtWidth, destination.Width);
        int height = Math.Min(ArtHeight, destination.Height);
        if (roomPlate == null || roomPlate.Width != width || roomPlate.Height != height || roomPlate.IsDisposed)
        {
            roomPlate?.Dispose();
            worldPlate?.Dispose();
            roomPlate = new RenderTarget2D(device, width, height, false, SurfaceFormat.Color,
                DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
            worldPlate = new RenderTarget2D(device, width, height, false, SurfaceFormat.Color,
                DepthFormat.Depth24, 0, RenderTargetUsage.DiscardContents);
            overheadCaptured = false;
        }

        if (pitch < 1f || !overheadCaptured)
        {
            Renderer.PushRenderTarget(roomPlate);
            try
            {
                device.Clear(background);
                origin = Vector2.Zero;
                scale = width / (float)ArtWidth;
                DrawRoom(localTime, elapsedSeconds, CockpitVisibility(pitch));
            }
            finally
            {
                Renderer.PopRenderTarget();
            }

            overheadCaptured = pitch >= 1f;
        }

        Renderer.PushRenderTarget(worldPlate);
        try
        {
            device.Clear(ClearOptions.Target | ClearOptions.DepthBuffer, background, 1f, 0);
            camera.Draw(roomPlate, pitch, terrain, elapsedSeconds);
        }
        finally
        {
            Renderer.PopRenderTarget();
        }

        Renderer.DrawTexture(worldPlate, destination, Color.White);
    }

    private void DrawRoom(DateTime localTime, double elapsedSeconds, float readoutOpacity)
    {
        DrawSky(localTime, elapsedSeconds);
        Renderer.DrawTexture(room, Rect(new Rectangle(0, 0, ArtWidth, ArtHeight)), Color.White);
        DrawProjectorLens(elapsedSeconds);
        Renderer.DrawTexture(exitWall, Rect(ExitWall), Color.White);
        DrawRadar(elapsedSeconds);
        Renderer.DrawTexture(campaignTitle, Rect(CampaignTitle), Color.White);
        DrawTitle(elapsedSeconds, readoutOpacity);
        DrawReadout(PlayersReadout, bottomRule: true, readoutOpacity);
        DrawClock(localTime);
    }

    private void DrawSky(DateTime localTime, double elapsed)
    {
        float hour = (float)localTime.TimeOfDay.TotalHours;
        float height = (float)Math.Cos((hour - 12f) / 24f * MathHelper.TwoPi);
        float daylight = MathHelper.SmoothStep(0f, 1f, MathHelper.Clamp((height + 0.15f) / 0.50f, 0f, 1f));
        float twilight = 0.92f * (float)Math.Exp(-height * height / 0.035f) * daylight;
        Color outdoor = Color.Lerp(new Color(42, 60, 112), Color.White, daylight);
        outdoor = Color.Lerp(outdoor, new Color(255, 154, 101), twilight);
        Renderer.DrawTexture(windows, Rect(Windows), outdoor);

        if (daylight < 0.55f)
        {
            for (int index = 0; index < 31; index++)
            {
                float x = 485f + (index * 127 % 1290);
                float y = 113f + (index * 43 % 130);
                float sparkle = 0.45f + 0.20f * (float)Math.Sin(elapsed * 0.9 + index);
                Dot(new Vector2(x, y), index % 6 == 0 ? 2.0f : 1.2f, ScreenWhite * ((1f - daylight / 0.55f) * sparkle));
            }
        }

        bool sunVisible = hour >= 6f && hour < 18f;
        float progress = sunVisible ? (hour - 6f) / 12f : ((hour + 6f) % 24f) / 12f;
        float altitude = (float)Math.Sin(progress * MathHelper.Pi);
        var center = new Vector2(536f + 1160f * progress, 326f - altitude * 172f);
        float horizonFade = MathHelper.Clamp(altitude * 7f, 0f, 1f);
        if (sunVisible)
        {
            Glow(center, 110f, new Color(255, 158, 86) * ((0.26f + 0.35f * (1f - altitude)) * horizonFade));
            Glow(center, 43f, new Color(255, 215, 137) * (0.80f * horizonFade));
            Sprite(sun, center, 11f, Color.White * horizonFade);
        }
        else
        {
            Glow(center, 48f, new Color(116, 177, 255) * (0.45f * horizonFade));
            Sprite(moon, center, 13f, Color.White * horizonFade);
        }
    }

    private void DrawProjectorLens(double elapsed)
    {
        float pulse = 0.77f + 0.11f * (float)Math.Sin(elapsed * 1.9);
        Glow(Projector, 63f, Aqua * (pulse * 0.50f));
        Glow(Projector + new Vector2(0, 25), 48f, Aqua * (pulse * 0.24f));
    }

    private void DrawRadar(double elapsed)
    {
        Vector2 center = new(177, 248);
        const float radius = 40f;
        float angle = (float)(elapsed % 4.6 / 4.6) * MathHelper.TwoPi;
        for (int ring = 1; ring <= 3; ring++)
            Circle(center, radius * ring / 3f, Aqua * (ring == 3 ? 0.51f : 0.24f));
        Line(center - new Vector2(radius, 0), center + new Vector2(radius, 0), Aqua * 0.25f);
        Line(center - new Vector2(0, radius), center + new Vector2(0, radius), Aqua * 0.25f);

        for (int trail = 20; trail >= 0; trail--)
        {
            float rayAngle = angle - trail * 0.041f;
            Vector2 edge = center + new Vector2((float)Math.Cos(rayAngle), (float)Math.Sin(rayAngle)) * radius;
            Line(center, edge, Aqua * (trail == 0 ? 0.88f : 0.25f * (1f - trail / 21f)));
        }

        for (int i = 0; i < RadarContacts.Length; i++)
        {
            Vector2 contact = RadarContacts[i] * 0.78f + new Vector2((float)Math.Sin(elapsed * 0.6 + i) * 3f,
                (float)Math.Cos(elapsed * 0.45 + i * 1.7) * 3.5f);
            float age = (angle - (float)Math.Atan2(contact.Y, contact.X) + MathHelper.TwoPi) % MathHelper.TwoPi;
            float echo = 0.26f + 0.69f * (float)Math.Exp(-age * 1.65f);
            Color color = i % 2 == 0 ? Amber : Aqua;
            Glow(center + contact, 8f, color * echo);
            Dot(center + contact, 3f, color * echo);
        }
        DrawForceDistribution(elapsed);
    }

    private void DrawForceDistribution(double elapsed)
    {
        Vector2 Reposition(Vector2 position) => new(position.X, 209f + (position.Y - 173f) * 0.77f);

        void MapLine(Vector2 from, Vector2 to, Color color) => Line(Reposition(from), Reposition(to), color);

        MapLine(new Vector2(238, 173), new Vector2(238, 275), Aqua * 0.27f);
        for (int x = 250; x <= 406; x += 13)
            MapLine(new Vector2(x, 173), new Vector2(x, 274), Aqua * 0.095f);
        for (int y = 173; y <= 274; y += 13)
            MapLine(new Vector2(250, y), new Vector2(406, y), Aqua * 0.095f);
        for (int i = 1; i < Coast.Length; i++)
            MapLine(Coast[i - 1], Coast[i], Aqua * 0.53f);

        Vector2 first = new(281, 197);
        Vector2 second = new(327, 218);
        Vector2 third = new(361, 251);
        MapLine(first, second, Aqua * 0.35f);
        MapLine(second, third, Aqua * 0.35f);
        MapLine(new Vector2(367, 198), second, Aqua * 0.28f);
        for (int i = 0; i < HostileSectors.Length; i++)
        {
            float phase = (float)((elapsed * (0.18 + i * 0.04) + i * 0.23) % 1.0);
            Vector2 position = Reposition(HostileSectors[i]) +
                new Vector2((float)Math.Cos(elapsed * 0.50 + i) * 4f, (float)Math.Sin(elapsed * 0.66 + i) * 3f);
            Color hostile = new(255, 122, 107);
            Glow(position, 18f + phase * 5f, hostile * (0.46f - phase * 0.20f));
            Circle(position, 4f + phase * 8f, hostile * ((1f - phase) * 0.68f));
            Dot(position, 4f, hostile * 0.83f);
        }
    }

    private void DrawTitle(double elapsed, float readoutOpacity)
    {
        var logoArea = new Rectangle(1597, 372, 152, 50);
        Glow(new Vector2(1673, 404), 96f, Aqua * 0.23f);
        Renderer.DrawTexture(logo, Rect(logoArea), Color.White);
        int scanY = logoArea.Y + (int)(elapsed * 15 % logoArea.Height);
        Line(new Vector2(logoArea.Left, scanY), new Vector2(logoArea.Right, scanY), Aqua * 0.39f);
        CenterText("曙光之战", new Vector2(1673, 435), 3, 27f, 145f, ScreenWhite);
        CenterText("War Of Dawn", new Vector2(1673, 457), 1, 13f, 142f, Aqua);
        DrawReadout(VersionReadout, bottomRule: false, readoutOpacity);
    }

    private void DrawReadout(Rectangle bounds, bool bottomRule, float opacity)
    {
        if (opacity <= 0f)
            return;

        Renderer.FillRectangle(Rect(bounds), new Color(5, 22, 30) * (0.83f * opacity));
        Renderer.DrawRectangle(Rect(bounds), Aqua * (0.32f * opacity));
        if (bottomRule)
        {
            var edge = Aqua * (0.76f * opacity);
            Line(new Vector2(bounds.Left, bounds.Bottom), new Vector2(bounds.Left + 23, bounds.Bottom), edge);
            Line(new Vector2(bounds.Right - 23, bounds.Bottom), new Vector2(bounds.Right, bounds.Bottom), edge);
        }
    }

    private void DrawClock(DateTime localTime)
    {
        string time = localTime.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
        CenterText(time, new Vector2(184, 424), 1, 19f, 91f, ScreenWhite);
        Line(new Vector2(150, 442), new Vector2(217, 442), Aqua * 0.43f);
    }

    private void CenterText(string text, Vector2 center, int font, float height, float maxWidth, Color color)
    {
        var size = Renderer.GetTextDimensions(text, font);
        float fontScale = Math.Min(height / size.Y, maxWidth / size.X);
        Renderer.DrawStringWithShadow(text, font, At(center - size * (fontScale * 0.5f)), color,
            fontScale * scale);
    }

    private void Line(Vector2 from, Vector2 to, Color color) => Renderer.DrawLine(At(from), At(to), color);
    private void Circle(Vector2 center, float radius, Color color) => Renderer.DrawCircle(At(center), radius * scale, color, 32);
    private void Dot(Vector2 center, float size, Color color) =>
        Renderer.FillRectangle(Rect(new Rectangle((int)(center.X - size / 2), (int)(center.Y - size / 2), (int)Math.Ceiling(size), (int)Math.Ceiling(size))), color);
    private void Glow(Vector2 center, float radius, Color color) => Sprite(halo, center, radius, color);
    private void Sprite(Texture2D texture, Vector2 center, float radius, Color color) =>
        Renderer.DrawTexture(texture, Rect(new Rectangle((int)(center.X - radius), (int)(center.Y - radius), (int)(radius * 2), (int)(radius * 2))), color);
    private Vector2 At(Vector2 art) => origin + art * scale;
    private Rectangle Rect(Rectangle art) => Project(art, origin, scale);

    private static Rectangle Project(Rectangle art, Vector2 position, float factor) => new(
        (int)Math.Round(position.X + art.X * factor), (int)Math.Round(position.Y + art.Y * factor),
        Math.Max(1, (int)Math.Round(art.Width * factor)), Math.Max(1, (int)Math.Round(art.Height * factor)));

    public void Dispose()
    {
        MenuArt?.Dispose();
        camera?.Dispose();
        terrain?.Dispose();
        roomPlate?.Dispose();
        worldPlate?.Dispose();
        room?.Dispose();
        windows?.Dispose();
        halo?.Dispose();
        sun?.Dispose();
        moon?.Dispose();
        logo?.Dispose();
        campaignTitle?.Dispose();
        exitWall?.Dispose();
    }
}
