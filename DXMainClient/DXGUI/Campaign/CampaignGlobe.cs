#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

using ClientCore;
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
    // Official East China Sea island coordinates and representative South China Sea island locations.
    private static readonly (float Latitude, float Longitude)[] ChinaIslandLocations =
    [
        (25.74333f, 123.47333f), (25.92333f, 123.68167f), (25.92167f, 124.55833f),
        (16.833f, 112.343f), (10.377f, 114.363f)
    ];
    private Color[] pixels = Array.Empty<Color>();
    private Color[] highlightPixels = Array.Empty<Color>();
    private byte[] visibleCountries = Array.Empty<byte>();
    private readonly List<Pin> pins = new();
    private readonly List<CapitalLabel> capitals = new();
    private readonly List<Vector2> chinaIslandSymbols = new();
    private IReadOnlyList<CampaignSite> sites = Array.Empty<CampaignSite>();
    private MapLevel[] mapLevels = Array.Empty<MapLevel>();
    private Texture2D? globe;
    private Texture2D? highlight;
    private Texture2D? capitalStar;
    private CampaignGeography geography = null!;
    private byte highlightedCountry;
    private bool highlightDirty;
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
    private readonly record struct CapitalLabel(CampaignCountry Country, Vector2 Star, Rectangle Label);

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
        using var stream = CampaignGeography.OpenAsset("world.png");
        using var image = SixLabors.ImageSharp.Image.Load<Rgba32>(stream);
        var map = new Rgba32[image.Width * image.Height];
        image.CopyPixelDataTo(map);
        var full = new MapLevel(map, image.Width, image.Height);
        var half = Downsample(full);
        mapLevels = [full, half, Downsample(half)];
        geography = new CampaignGeography();
        capitalStar = CreateCapitalStar();

        base.Initialize();
    }

    public void SetSites(IReadOnlyList<CampaignSite> locations)
    {
        sites = locations;
        SelectedSite = null;
        surfaceDirty = true;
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
            highlight?.Dispose();
            globe = new Texture2D(WindowManager.GraphicsDevice, viewport.Width, viewport.Height);
            highlight = new Texture2D(WindowManager.GraphicsDevice, viewport.Width, viewport.Height);
            pixels = new Color[viewport.Width * viewport.Height];
            highlightPixels = new Color[pixels.Length];
            visibleCountries = new byte[pixels.Length];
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
                    visibleCountries[index] = 0;
                    continue;
                }

                float z = (float)Math.Sqrt(1f - distance);
                float y = MathHelper.Clamp(ny * cos + z * sin, -1f, 1f);
                float lat = (float)Math.Asin(y);
                float lon = MathHelper.WrapAngle((float)Math.Atan2(nx, z * cos - ny * sin) + yaw);
                byte country = geography.GetId(lon, lat);
                visibleCountries[index] = country;
                Vector4 land = SampleMap(map, lon, lat);
                float light = MathHelper.Clamp(0.71f + z * 0.34f - nx * 0.11f + ny * 0.1f, 0.56f, 1.14f);
                float gridWidth = 1f / radius / Math.Max(0.48f, z);
                float meridian = GridDistance(lon) * (float)Math.Sqrt(1f - y * y);
                float grid = MathHelper.Clamp(1f - Math.Min(GridDistance(lat), meridian) / gridWidth, 0f, 1f);
                var ocean = new Vector3(9, 36, 57) * light;
                var color = ocean * (1f - land.W) + new Vector3(land.X, land.Y, land.Z) * (0.9f * light);
                color += new Vector3(7, 17, 26) * land.W + new Vector3(10, 45, 62) * grid;
                color += new Vector3(8, 69, 96) * ((1f - z) * (1f - z));
                if (country == CampaignGeography.MaritimeLine)
                    color = Vector3.Lerp(color, new Vector3(110, 181, 195), 0.65f);
                pixels[index] = new Color((int)color.X, (int)color.Y, (int)color.Z);
            }
        });

        globe.SetData(pixels);
        renderedViewport = viewport;
        surfaceDirty = false;
        highlightDirty = true;
        ProjectPins();
        LayoutCapitals(viewport);
    }

    private static float GridDistance(float angle) => Math.Abs(angle - (float)Math.Round(angle / GridInterval) * GridInterval);

    private bool Project(float latitudeDegrees, float longitudeDegrees, out Vector2 point)
    {
        float pitchSin = (float)Math.Sin(latitude);
        float pitchCos = (float)Math.Cos(latitude);
        float lat = MathHelper.ToRadians(latitudeDegrees);
        float delta = MathHelper.ToRadians(longitudeDegrees) - longitude;
        float x = (float)(Math.Cos(lat) * Math.Sin(delta));
        float y = (float)Math.Sin(lat);
        float z = (float)(Math.Cos(lat) * Math.Cos(delta));
        point = Center + new Vector2(x, z * pitchSin - y * pitchCos) * Radius;
        return y * pitchSin + z * pitchCos > 0.035f;
    }

    private void ProjectPins()
    {
        pins.Clear();
        Rectangle viewport = Viewport;
        viewport.Inflate(-9, -9);
        foreach (CampaignSite site in sites)
        {
            if (!Project(site.Latitude, site.Longitude, out Vector2 anchor) || !viewport.Contains((int)anchor.X, (int)anchor.Y))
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

    private CampaignCountry? CountryAt(Rectangle viewport, Point pointer)
    {
        if (!viewport.Contains(pointer))
            return null;

        var position = new Vector2(pointer.X, pointer.Y);
        foreach (Vector2 island in chinaIslandSymbols)
            if (Vector2.DistanceSquared(island, position) <= 10f)
                return geography.GetCountry(CampaignGeography.China);

        int index = (pointer.Y - viewport.Y) * viewport.Width + pointer.X - viewport.X;
        return geography.GetCountry(visibleCountries[index]);
    }

    private void DrawCountryHighlight(Rectangle viewport, byte country)
    {
        if (country == 0)
        {
            highlightedCountry = 0;
            return;
        }

        if (highlightDirty || country != highlightedCountry)
        {
            int width = viewport.Width;
            for (int y = 0; y < viewport.Height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    int index = y * width + x;
                    byte id = visibleCountries[index];
                    if (id == country)
                    {
                        bool edge = (x > 1 && visibleCountries[index - 2] != country)
                            || (x < width - 2 && visibleCountries[index + 2] != country)
                            || (y > 1 && visibleCountries[index - width * 2] != country)
                            || (y < viewport.Height - 2 && visibleCountries[index + width * 2] != country);
                        highlightPixels[index] = Amber * (edge ? 0.95f : 0.12f);
                    }
                    else
                    {
                        highlightPixels[index] = country == CampaignGeography.China && id == CampaignGeography.MaritimeLine
                            ? Amber * 0.9f : Color.Transparent;
                    }
                }
            }

            highlight!.SetData(highlightPixels);
            highlightedCountry = country;
            highlightDirty = false;
        }

        DrawTexture(highlight!, viewport, Color.White);
    }

    private void LayoutCapitals(Rectangle viewport)
    {
        capitals.Clear();
        chinaIslandSymbols.Clear();
        viewport.Inflate(-6, -6);
        if (viewport.Width <= 0 || viewport.Height <= 0)
            return;

        foreach (var island in ChinaIslandLocations)
            if (Project(island.Latitude, island.Longitude, out Vector2 point) && viewport.Contains((int)point.X, (int)point.Y))
                chinaIslandSymbols.Add(point);

        var visible = new List<(CampaignCountry Country, Vector2 Star)>();
        var occupied = new List<Rectangle>();
        foreach (CampaignCountry country in geography.Countries)
        {
            if (!Project(country.Latitude, country.Longitude, out Vector2 position)
                || !viewport.Contains((int)position.X, (int)position.Y))
                continue;

            visible.Add((country, position));
            occupied.Add(new Rectangle((int)position.X - 5, (int)position.Y - 5, 11, 11));
        }

        foreach (Pin pin in pins)
            occupied.Add(new Rectangle((int)pin.Position.X - 6, (int)pin.Position.Y - 6, 13, 13));

        foreach (var entry in visible)
        {
            Vector2 size = Renderer.GetTextDimensions(entry.Country.Capital, 0);
            int width = Math.Min(viewport.Width, (int)Math.Ceiling(size.X) + 4);
            int height = Math.Min(viewport.Height, (int)Math.Ceiling(size.Y) + 2);
            Rectangle label = FindLabelSpace(viewport, entry.Star, width, height, occupied);
            capitals.Add(new CapitalLabel(entry.Country, entry.Star, label));
            occupied.Add(label);
        }
    }

    private static Rectangle FindLabelSpace(Rectangle bounds, Vector2 anchor, int width, int height, List<Rectangle> occupied)
    {
        Rectangle best = Rectangle.Empty;
        int smallestOverlap = int.MaxValue;
        for (int ring = 0; ring < 9; ring++)
        {
            for (int direction = 0; direction < 12; direction++)
            {
                double angle = direction * Math.PI / 6;
                int x = (int)(anchor.X + Math.Cos(angle) * (width / 2f + 8 + ring * 14) - width / 2f);
                int y = (int)(anchor.Y + Math.Sin(angle) * (height / 2f + 8 + ring * 12) - height / 2f);
                var area = new Rectangle(Math.Max(bounds.Left, Math.Min(bounds.Right - width, x)),
                    Math.Max(bounds.Top, Math.Min(bounds.Bottom - height, y)), width, height);
                int overlap = 0;
                foreach (Rectangle used in occupied)
                {
                    Rectangle intersection = Rectangle.Intersect(used, area);
                    overlap += intersection.Width * intersection.Height;
                    if (overlap >= smallestOverlap)
                        break;
                }

                if (overlap == 0)
                    return area;

                if (overlap < smallestOverlap)
                {
                    smallestOverlap = overlap;
                    best = area;
                }
            }
        }

        return best;
    }

    private Texture2D CreateCapitalStar()
    {
        const int size = 21;
        var vertices = new Vector2[10];
        for (int index = 0; index < vertices.Length; index++)
        {
            double angle = -Math.PI / 2 + index * Math.PI / 5;
            float radius = index % 2 == 0 ? 1f : 0.43f;
            vertices[index] = new Vector2((float)Math.Cos(angle), (float)Math.Sin(angle)) * radius;
        }

        var image = new Color[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float coverage = 0f;
                for (int sample = 0; sample < 4; sample++)
                {
                    float px = (x + 0.25f + sample % 2 * 0.5f) * 2 / size - 1;
                    float py = (y + 0.25f + sample / 2 * 0.5f) * 2 / size - 1;
                    bool inside = false;
                    for (int index = 0; index < vertices.Length; index++)
                    {
                        Vector2 a = vertices[index];
                        Vector2 b = vertices[(index + 1) % vertices.Length];
                        if ((a.Y > py) != (b.Y > py) && px < (b.X - a.X) * (py - a.Y) / (b.Y - a.Y) + a.X)
                            inside = !inside;
                    }
                    if (inside)
                        coverage += 0.25f;
                }
                image[y * size + x] = Color.White * coverage;
            }
        }

        var texture = new Texture2D(WindowManager.GraphicsDevice, size, size);
        texture.SetData(image);
        return texture;
    }

    private void DrawCountryToolTip(string text, Point pointer)
    {
        int font = ClientConfiguration.Instance.ToolTipFontIndex;
        int margin = Math.Max(6, ClientConfiguration.Instance.ToolTipMargin);
        Vector2 size = Renderer.GetTextDimensions(text, font);
        int width = (int)Math.Ceiling(size.X) + margin * 2;
        int height = (int)Math.Ceiling(size.Y) + margin * 2;
        int x = Math.Max(3, Math.Min(Width - width - 3, pointer.X + 15));
        int y = pointer.Y - height - 9;
        if (y < 3)
            y = Math.Min(Height - height - 3, pointer.Y + 17);

        var bounds = new Rectangle(x, y, width, height);
        FillRectangle(bounds, UISettings.ActiveSettings.BackgroundColor);
        DrawRectangle(bounds, Amber);
        DrawStringWithShadow(text, font, new Vector2(x + margin, y + margin), Color.White);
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

        Point pointer = GetCursorPoint();
        CampaignCountry? country = IsActive && !pressing ? CountryAt(viewport, pointer) : null;
        DrawCountryHighlight(viewport, country?.Id ?? 0);

        foreach (Vector2 island in chinaIslandSymbols)
            FillRectangle(new Rectangle((int)island.X, (int)island.Y, 2, 2), country?.Id == CampaignGeography.China ? Amber : Cyan * 0.7f);

        foreach (CapitalLabel capital in capitals)
        {
            Color color = capital.Country == country ? Amber : new Color(255, 239, 193);
            if (!capital.Label.Contains((int)capital.Star.X, (int)capital.Star.Y))
                DrawLine(capital.Star, new Vector2(MathHelper.Clamp(capital.Star.X, capital.Label.Left, capital.Label.Right),
                    MathHelper.Clamp(capital.Star.Y, capital.Label.Top, capital.Label.Bottom)), color * 0.36f);
            DrawTexture(capitalStar!, new Rectangle((int)capital.Star.X - 5, (int)capital.Star.Y - 5, 11, 11), color);
            DrawStringWithShadow(capital.Country.Capital, 0, new Vector2(capital.Label.X + 2, capital.Label.Y + 1), color);
        }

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
        if (country != null)
            DrawCountryToolTip(country.Name, pointer);

        base.Draw(gameTime);
    }

    public override void Kill()
    {
        globe?.Dispose();
        highlight?.Dispose();
        capitalStar?.Dispose();
        base.Kill();
    }
}
