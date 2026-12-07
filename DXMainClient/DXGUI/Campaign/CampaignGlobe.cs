#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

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
    private const float MaximumZoom = 4f;
    private const float GridInterval = MathHelper.Pi / 12;
    private static readonly Color Cyan = new(114, 232, 255);
    private static readonly Color Amber = new(255, 205, 106);
    private static readonly Color Panel = new(5, 17, 29);
    private Color[] pixels = Array.Empty<Color>();
    private readonly List<Pin> pins = new();
    private IReadOnlyList<CampaignSite> sites = Array.Empty<CampaignSite>();
    private MapLevel[] mapLevels = Array.Empty<MapLevel>();
    private Texture2D? globe;
    private Rectangle renderedViewport;
    private float longitude = MathHelper.ToRadians(-25);
    private float latitude = MathHelper.ToRadians(29);
    private float zoom = 1f;
    private Vector2 zoomOffset;
    private bool surfaceDirty = true;
    private bool pressing;
    private bool dragging;
    private Point dragStart;
    private Point previousCursor;

    private sealed record MapLevel(Rgba32[] Pixels, int Width, int Height);
    private readonly record struct Pin(CampaignSite Site, Vector2 Anchor, Vector2 Position);

    public CampaignGlobe(WindowManager windowManager) : base(windowManager)
    {
        Name = nameof(CampaignGlobe);
    }

    public event Action<CampaignSite>? SiteSelected;
    public CampaignSite? SelectedSite { get; set; }

    private Rectangle Viewport => new(8, 30, Math.Max(1, Width - 16), Math.Max(1, Height - 85));
    private float BaseRadius => Math.Min(Viewport.Width, Viewport.Height) * 0.47f;
    private Vector2 Center
    {
        get
        {
            Point center = Viewport.Center;
            return new Vector2(center.X, center.Y) + zoomOffset;
        }
    }
    private float Radius => BaseRadius * zoom;

    public override void Initialize()
    {
        using Stream stream = typeof(CampaignGlobe).Assembly.GetManifestResourceStream("DTAClient.CampaignAssets.world.png")
            ?? throw new InvalidOperationException("The campaign globe texture is missing.");
        using var image = SixLabors.ImageSharp.Image.Load<Rgba32>(stream);
        var map = new Rgba32[image.Width * image.Height];
        image.CopyPixelDataTo(map);
        var full = new MapLevel(map, image.Width, image.Height);
        var half = Downsample(full);
        mapLevels = [full, half, Downsample(half)];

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
        zoomOffset = Vector2.Zero;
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
        pressing = Viewport.Contains(dragStart) &&
            (Vector2.DistanceSquared(new Vector2(dragStart.X, dragStart.Y), Center) <= Radius * Radius || HitTest(dragStart) != null);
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
        zoom = 1f;
        zoomOffset = Vector2.Zero;
        if (SelectedSite != null)
            Focus(SelectedSite);
        else
            SetView(MathHelper.ToRadians(-25), MathHelper.ToRadians(29));
    }

    public override void OnMouseScrolled(InputEventArgs e)
    {
        Point cursor = GetCursorPoint();
        if (!Viewport.Contains(cursor))
            return;

        e.Handled = true;
        float nextZoom = MathHelper.Clamp(zoom * (float)Math.Pow(1.25, Cursor.ScrollWheelValue / 3f), 1f, MaximumZoom);
        if (nextZoom == zoom)
            return;

        var cursorPosition = new Vector2(cursor.X, cursor.Y);
        // Keep the surface point under the cursor in place as the sphere grows.
        zoomOffset += (cursorPosition - Center) * (1f - nextZoom / zoom);
        zoom = nextZoom;
        ClampZoomOffset();
        surfaceDirty = true;
        if (pressing)
        {
            dragging = true;
            previousCursor = cursor;
        }
    }

    private void ClampZoomOffset()
    {
        float limit = BaseRadius * (zoom - 1f);
        zoomOffset = Vector2.Clamp(zoomOffset, new Vector2(-limit), new Vector2(limit));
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

    private static MapLevel Downsample(MapLevel source)
    {
        int width = source.Width / 2;
        int height = source.Height / 2;
        var samples = new Rgba32[width * height];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int i = 2 * (y * source.Width + x);
                Rgba32 a = source.Pixels[i];
                Rgba32 b = source.Pixels[i + 1];
                Rgba32 c = source.Pixels[i + source.Width];
                Rgba32 d = source.Pixels[i + source.Width + 1];
                samples[y * width + x] = new Rgba32((byte)((a.R + b.R + c.R + d.R) / 4),
                    (byte)((a.G + b.G + c.G + d.G) / 4), (byte)((a.B + b.B + c.B + d.B) / 4),
                    (byte)((a.A + b.A + c.A + d.A) / 4));
            }
        }

        return new MapLevel(samples, width, height);
    }

    private static Vector4 SampleMap(MapLevel map, float lon, float lat)
    {
        float u = (lon / MathHelper.TwoPi + 0.5f) * map.Width - 0.5f;
        float v = MathHelper.Clamp((0.5f - lat / MathHelper.Pi) * map.Height - 0.5f, 0f, map.Height - 1);
        int x = (int)Math.Floor(u);
        int y = (int)v;
        int x0 = (x + map.Width) % map.Width;
        int x1 = (x0 + 1) % map.Width;
        int row0 = y * map.Width;
        int row1 = Math.Min(y + 1, map.Height - 1) * map.Width;
        return Vector4.Lerp(
            Vector4.Lerp(ToColor(map.Pixels[row0 + x0]), ToColor(map.Pixels[row0 + x1]), u - x),
            Vector4.Lerp(ToColor(map.Pixels[row1 + x0]), ToColor(map.Pixels[row1 + x1]), u - x), v - y);
    }

    private static Vector4 ToColor(Rgba32 pixel) => new(pixel.R, pixel.G, pixel.B, pixel.A / 255f);

    private void RebuildSurface(Rectangle viewport)
    {
        ClampZoomOffset();
        Vector2 center = Center - new Vector2(viewport.X, viewport.Y);
        float radius = Radius;
        float cos = (float)Math.Cos(latitude);
        float sin = (float)Math.Sin(latitude);
        float yaw = longitude;
        float circumference = MathHelper.TwoPi * radius;
        MapLevel map = mapLevels.FirstOrDefault(level => level.Width <= circumference * 1.55f) ?? mapLevels[mapLevels.Length - 1];
        if (globe == null || globe.IsDisposed || globe.Width != viewport.Width || globe.Height != viewport.Height)
        {
            globe?.Dispose();
            globe = new Texture2D(WindowManager.GraphicsDevice, viewport.Width, viewport.Height);
            pixels = new Color[viewport.Width * viewport.Height];
        }

        // Render only the visible panel at its actual pixel dimensions, even when zoomed in.
        Parallel.For(0, viewport.Height, row =>
        {
            float ny = (center.Y - row - 0.5f) / radius;
            for (int column = 0; column < viewport.Width; column++)
            {
                float nx = (column + 0.5f - center.X) / radius;
                float distance = nx * nx + ny * ny;
                int index = row * viewport.Width + column;
                if (distance >= 1f)
                {
                    float glow = MathHelper.Clamp(1f - (distance - 1f) * radius / 20f, 0f, 1f);
                    pixels[index] = new Color(36, 172, 229) * (0.27f * glow * glow);
                    continue;
                }

                float z = (float)Math.Sqrt(1f - distance);
                float y = MathHelper.Clamp(ny * cos + z * sin, -1f, 1f);
                float lat = (float)Math.Asin(y);
                float lon = MathHelper.WrapAngle((float)Math.Atan2(nx, z * cos - ny * sin) + yaw);
                Vector4 land = SampleMap(map, lon, lat);
                float light = MathHelper.Clamp(0.71f + z * 0.34f - nx * 0.11f + ny * 0.1f, 0.56f, 1.14f);
                float gridWidth = 1f / radius / Math.Max(0.48f, z);
                float meridian = GridDistance(lon) * (float)Math.Sqrt(1f - y * y);
                float grid = MathHelper.Clamp(1f - Math.Min(GridDistance(lat), meridian) / gridWidth, 0f, 1f);
                var ocean = new Vector3(9, 36, 57) * light;
                var color = ocean * (1f - land.W) + new Vector3(land.X, land.Y, land.Z) * (0.9f * light);
                color += new Vector3(7, 17, 26) * land.W + new Vector3(10, 45, 62) * grid;
                color += new Vector3(8, 69, 96) * ((1f - z) * (1f - z));
                pixels[index] = new Color((int)color.X, (int)color.Y, (int)color.Z);
            }
        });

        globe.SetData(pixels);
        renderedViewport = viewport;
        surfaceDirty = false;
    }

    private static float GridDistance(float angle) => Math.Abs(angle - (float)Math.Round(angle / GridInterval) * GridInterval);

    private void ProjectPins()
    {
        pins.Clear();
        Rectangle viewport = Viewport;
        viewport.Inflate(-9, -9);
        Vector2 center = Center;
        float radius = Radius;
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

            Vector2 anchor = center + new Vector2(x, z * pitchSin - y * pitchCos) * radius;
            if (!viewport.Contains((int)anchor.X, (int)anchor.Y))
                continue;

            Vector2 position = anchor;
            // Spread crowded markers with short leader lines, preserving a separate hit target for each site.
            for (int attempt = 0; attempt < 48 && pins.Any(pin => Vector2.DistanceSquared(position, pin.Position) < 17 * 17); attempt++)
            {
                float angle = attempt % 12 * MathHelper.TwoPi / 12;
                float offset = 17 + attempt / 12 * 15;
                position = anchor + new Vector2((float)Math.Cos(angle), (float)Math.Sin(angle)) * offset;
                position.X = MathHelper.Clamp(position.X, viewport.Left, viewport.Right - 1);
                position.Y = MathHelper.Clamp(position.Y, viewport.Top, viewport.Bottom - 1);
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
        Rectangle viewport = Viewport;
        if (surfaceDirty || globe == null || globe.IsDisposed || viewport != renderedViewport)
            RebuildSurface(viewport);

        FillControlArea(Panel);
        DrawRectangle(new Rectangle(0, 0, Width, Height), Cyan * 0.28f);
        DrawStringWithShadow("Campaign globe".L10N("Client:CampaignGlobe:Title"), 1, new Vector2(12, 8), Cyan);
        string zoomText = zoom.ToString("P0");
        DrawStringWithShadow(zoomText, 0, new Vector2(Width - 12 - Renderer.GetTextDimensions(zoomText, 0).X, 8), Cyan);
        DrawTexture(globe!, viewport, Color.White);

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
        DrawStringWithShadow("Scroll to zoom · Drag to rotate · Click a marker".L10N("Client:CampaignGlobe:Hint"),
            0, new Vector2(12, Height - 23), Cyan);
        base.Draw(gameTime);
    }

    public override void Kill()
    {
        globe?.Dispose();
        base.Kill();
    }
}
