#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

using ClientCore.Extensions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Rampastring.XNAUI;
using Rampastring.XNAUI.XNAControls;
using SixLabors.ImageSharp.PixelFormats;

namespace DTAClient.DXGUI.Campaign;

internal sealed record CampaignSite(string Name, float Latitude, float Longitude);

/// <summary>Orthographic globe. The map and mission pins use the same geographic axes.</summary>
internal sealed class CampaignGlobe : XNAControl
{
    private const int TextureSize = 384;
    private const float TextureRadius = TextureSize * 0.46f;
    private const float GridInterval = MathHelper.Pi / 12;
    private static readonly Color Cyan = new(114, 232, 255);
    private static readonly Color Amber = new(255, 205, 106);
    private static readonly Color Panel = new(5, 17, 29);
    private readonly Color[] pixels = new Color[TextureSize * TextureSize];
    private readonly List<SurfacePixel> surface = new();
    private readonly List<Pin> pins = new();
    private IReadOnlyList<CampaignSite> sites = Array.Empty<CampaignSite>();
    private Rgba32[] map = Array.Empty<Rgba32>();
    private Texture2D? globe;
    private int mapWidth;
    private int mapHeight;
    private float longitude = MathHelper.ToRadians(-25);
    private float latitude = MathHelper.ToRadians(29);
    private bool surfaceDirty = true;
    private bool pressing;
    private bool dragging;
    private Point dragStart;
    private Point previousCursor;

    private readonly record struct SurfacePixel(int Index, float X, float Y, float Z, float Light, float Scan);
    private readonly record struct Pin(CampaignSite Site, Vector2 Anchor, Vector2 Position);

    public CampaignGlobe(WindowManager windowManager) : base(windowManager)
    {
        Name = nameof(CampaignGlobe);
    }

    public event Action<CampaignSite>? SiteSelected;
    public CampaignSite? SelectedSite { get; set; }

    private int Size => Math.Max(1, Math.Min(Width - 12, Height - 74));
    private Vector2 Center => new(Width * 0.5f, 26 + (Height - 74) * 0.5f);
    private float Radius => Size * (TextureRadius / TextureSize);

    public override void Initialize()
    {
        using Stream stream = typeof(CampaignGlobe).Assembly.GetManifestResourceStream("DTAClient.CampaignAssets.world.png")
            ?? throw new InvalidOperationException("The campaign globe texture is missing.");
        using var image = SixLabors.ImageSharp.Image.Load<Rgba32>(stream);
        mapWidth = image.Width;
        mapHeight = image.Height;
        map = new Rgba32[mapWidth * mapHeight];
        image.CopyPixelDataTo(map);

        for (int y = 0; y < TextureSize; y++)
        {
            float ny = (TextureSize * 0.5f - y - 0.5f) / TextureRadius;
            for (int x = 0; x < TextureSize; x++)
            {
                float nx = (x + 0.5f - TextureSize * 0.5f) / TextureRadius;
                float distance = nx * nx + ny * ny;
                int index = y * TextureSize + x;
                if (distance >= 1f)
                {
                    float glow = MathHelper.Clamp(1 - (distance - 1) * 9, 0, 1);
                    pixels[index] = new Color(36, 172, 229) * (0.38f * glow * glow);
                    continue;
                }

                float z = (float)Math.Sqrt(1 - distance);
                float light = MathHelper.Clamp(0.65f + z * 0.38f - nx * 0.15f + ny * 0.13f, 0.55f, 1.15f);
                surface.Add(new SurfacePixel(index, nx, ny, z, light, y % 4 == 0 ? 0.86f : 1f));
            }
        }

        base.Initialize();
    }

    public void SetSites(IReadOnlyList<CampaignSite> locations)
    {
        sites = locations;
        SelectedSite = null;
    }

    public void Focus(CampaignSite site)
    {
        SelectedSite = site;
        SetView(MathHelper.ToRadians(site.Longitude), MathHelper.ToRadians(site.Latitude));
    }

    private void SetView(float yaw, float pitch)
    {
        longitude = MathHelper.WrapAngle(yaw);
        latitude = MathHelper.Clamp(pitch, -MathHelper.PiOver2, MathHelper.PiOver2);
        surfaceDirty = true;
    }

    public override void Update(GameTime gameTime)
    {
        base.Update(gameTime);

        // WindowManager dispatches OnLeftClick after this update, on button release.
        if (!WindowManager.HasFocus || (!Cursor.LeftDown && (!IsActive || !IsLeftPressedOn)))
            pressing = false;

        if (pressing && Cursor.LeftDown)
            TrackDrag();
    }

    public override void OnMouseLeftDown(InputEventArgs e)
    {
        dragStart = previousCursor = GetCursorPoint();
        pressing = Vector2.DistanceSquared(new Vector2(dragStart.X, dragStart.Y), Center) <= Radius * Radius || HitTest(dragStart) != null;
        dragging = false;
        e.Handled = true;
    }

    public override void OnLeftClick(InputEventArgs e)
    {
        e.Handled = true;
        if (!pressing)
            return;

        TrackDrag();
        pressing = false;
        if (!dragging && HitTest(dragStart) is CampaignSite site && site == HitTest(GetCursorPoint()))
            SiteSelected?.Invoke(site);
    }

    public override void OnMiddleClick(InputEventArgs e)
    {
        e.Handled = true;
        if (SelectedSite != null)
            Focus(SelectedSite);
        else
            SetView(MathHelper.ToRadians(-25), MathHelper.ToRadians(29));
    }

    protected override void OnEnabledChanged(object sender, EventArgs args)
    {
        if (!Enabled)
            pressing = false;

        base.OnEnabledChanged(sender, args);
    }

    private void TrackDrag()
    {
        Point cursor = GetCursorPoint();
        var fromStart = new Vector2(cursor.X - dragStart.X, cursor.Y - dragStart.Y);
        if (!dragging && fromStart.LengthSquared() <= 16)
            return;

        dragging = true;
        var delta = new Vector2(cursor.X - previousCursor.X, cursor.Y - previousCursor.Y);
        if (delta != Vector2.Zero)
            SetView(longitude - delta.X / Radius, latitude + delta.Y / Radius);

        previousCursor = cursor;
    }

    private void RebuildSurface()
    {
        float cos = (float)Math.Cos(latitude);
        float sin = (float)Math.Sin(latitude);
        foreach (SurfacePixel point in surface)
        {
            float y = MathHelper.Clamp(point.Y * cos + point.Z * sin, -1, 1);
            float localZ = point.Z * cos - point.Y * sin;
            float lat = (float)Math.Asin(y);
            float lon = MathHelper.WrapAngle((float)Math.Atan2(point.X, localZ) + longitude);
            int tx = Math.Min(mapWidth - 1, (int)((lon / MathHelper.TwoPi + 0.5f) * mapWidth));
            int ty = Math.Min(mapHeight - 1, (int)((0.5f - lat / MathHelper.Pi) * mapHeight));
            Rgba32 land = map[ty * mapWidth + tx];

            float gridWidth = 1.6f / TextureRadius / Math.Max(0.36f, point.Z);
            float meridian = GridDistance(lon) * (float)Math.Sqrt(1 - y * y);
            float grid = MathHelper.Clamp(1 - Math.Min(GridDistance(lat), meridian) / gridWidth, 0, 1);
            float rim = (1 - point.Z) * (1 - point.Z);
            var ocean = new Vector3(9, 39, 62) * point.Light;
            var baseColor = land.A == 0 ? ocean : new Vector3(land.R, land.G, land.B) * (0.82f * point.Light) + new Vector3(9, 23, 37);
            baseColor = (baseColor + new Vector3(9, 58, 78) * grid + new Vector3(11, 99, 132) * rim) * point.Scan;
            pixels[point.Index] = new Color((int)baseColor.X, (int)baseColor.Y, (int)baseColor.Z);
        }

        if (globe == null || globe.IsDisposed)
            globe = new Texture2D(WindowManager.GraphicsDevice, TextureSize, TextureSize);

        globe.SetData(pixels);
        surfaceDirty = false;
    }

    private static float GridDistance(float angle) => Math.Abs(angle - (float)Math.Round(angle / GridInterval) * GridInterval);

    private void ProjectPins()
    {
        pins.Clear();
        float pitchSin = (float)Math.Sin(latitude);
        float pitchCos = (float)Math.Cos(latitude);
        foreach (CampaignSite site in sites)
        {
            float lat = MathHelper.ToRadians(site.Latitude);
            float delta = MathHelper.ToRadians(site.Longitude) - longitude;
            float x = (float)(Math.Cos(lat) * Math.Sin(delta));
            float y = (float)Math.Sin(lat);
            float z = (float)(Math.Cos(lat) * Math.Cos(delta));
            if (y * pitchSin + z * pitchCos <= 0.035f)
                continue;

            Vector2 anchor = Center + new Vector2(x, z * pitchSin - y * pitchCos) * Radius;
            Vector2 position = anchor;
            // Spread crowded markers with short leader lines, preserving a separate hit target for each site.
            for (int attempt = 0; attempt < 48 && pins.Any(pin => Vector2.DistanceSquared(position, pin.Position) < 17 * 17); attempt++)
            {
                float angle = attempt % 12 * MathHelper.TwoPi / 12;
                float offset = 17 + attempt / 12 * 15;
                position = anchor + new Vector2((float)Math.Cos(angle), (float)Math.Sin(angle)) * offset;
                position.X = MathHelper.Clamp(position.X, 12, Width - 12);
                position.Y = MathHelper.Clamp(position.Y, 29, Height - 61);
            }

            pins.Add(new Pin(site, anchor, position));
        }
    }

    private CampaignSite? HitTest(Point point)
    {
        ProjectPins();
        CampaignSite? closest = null;
        float distance = 9 * 9;
        foreach (Pin pin in pins)
        {
            float candidate = Vector2.DistanceSquared(new Vector2(point.X, point.Y), pin.Position);
            if (candidate > distance)
                continue;

            distance = candidate;
            closest = pin.Site;
        }

        return closest;
    }

    public override void Draw(GameTime gameTime)
    {
        if (surfaceDirty || globe == null || globe.IsDisposed)
            RebuildSurface();

        FillControlArea(Panel);
        DrawRectangle(new Rectangle(0, 0, Width, Height), Cyan * 0.28f);
        DrawStringWithShadow("Campaign globe".L10N("Client:CampaignGlobe:Title"), 1, new Vector2(12, 8), Cyan);
        DrawTexture(globe!, new Rectangle((int)(Center.X - Size / 2f), (int)(Center.Y - Size / 2f), Size, Size), Color.White);

        CampaignSite? hovered = IsActive && !pressing ? HitTest(GetCursorPoint()) : null;
        if (!IsActive || pressing)
            ProjectPins();

        foreach (Pin pin in pins)
        {
            Color color = pin.Site == hovered || pin.Site == SelectedSite ? Amber : Cyan;
            DrawLine(pin.Anchor, pin.Position, color * 0.6f);
            var horizontal = new Vector2(6, 0);
            var vertical = new Vector2(0, 6);
            DrawLine(pin.Position - vertical, pin.Position + horizontal, color, 2);
            DrawLine(pin.Position + horizontal, pin.Position + vertical, color, 2);
            DrawLine(pin.Position + vertical, pin.Position - horizontal, color, 2);
            DrawLine(pin.Position - horizontal, pin.Position - vertical, color, 2);
        }

        string site = hovered?.Name ?? SelectedSite?.Name ?? string.Empty;
        DrawStringWithShadow(site, 1, new Vector2(12, Height - 49), Amber);
        DrawStringWithShadow("Drag to rotate · Click a marker to select".L10N("Client:CampaignGlobe:Hint"),
            0, new Vector2(12, Height - 23), Cyan);
        base.Draw(gameTime);
    }

    public override void Kill()
    {
        globe?.Dispose();
        base.Kill();
    }
}
