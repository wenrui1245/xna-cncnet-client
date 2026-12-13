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

internal sealed record CampaignSite(string Name, float Latitude, float Longitude, bool OnMoon = false);
internal sealed record CampaignMarker(CampaignSite Site, bool Launchable);

/// <summary>Orthographic globe. The map and mission pins use the same geographic axes.</summary>
internal sealed class CampaignGlobe : XNAControl
{
    private const float MaximumZoom = 4f;
    private const float GridInterval = MathHelper.Pi / 12;
    private const float IntroDuration = 0.78f;
    private const float ScanStart = 0.07f;
    private const float ScanDuration = 0.58f;
    private static readonly Color Cyan = new(114, 232, 255);
    private static readonly Color Amber = new(255, 205, 106);
    private static readonly Color PreviewMarker = new(157, 170, 183);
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
    private uint[] countrySamples = Array.Empty<uint>();
    private readonly List<Pin> pins = new();
    private readonly List<CapitalMarker> capitals = new();
    private readonly List<Vector2> chinaIslandSymbols = new();
    private IReadOnlyList<CampaignMarker> markers = Array.Empty<CampaignMarker>();
    private CampaignSite? lunarSite;
    private MapLevel[] mapLevels = Array.Empty<MapLevel>();
    private MapLevel[] moonMapLevels = Array.Empty<MapLevel>();
    private Texture2D? globe;
    private Texture2D? highlight;
    private Texture2D? capitalStar;
    private Texture2D? moonThumbnail;
    private CampaignGeography geography = null!;
    private byte highlightedCountry;
    private bool highlightDirty;
    private Rectangle renderedViewport;
    private float longitude = MathHelper.ToRadians(-25);
    private float latitude = MathHelper.ToRadians(29);
    private float zoom = 1f;
    private Vector2 zoomOffset;
    private (float Longitude, float Latitude, float Zoom, Vector2 Offset) earthView;
    private bool viewingMoon;
    private bool surfaceDirty = true;
    private float introElapsed = IntroDuration;
    private bool pressing;
    private bool pressingBodyToggle;
    private bool dragging;
    private Point dragStart;
    private Point previousCursor;

    private sealed record MapLevel(Rgba32[] Pixels, int Width, int Height);
    private readonly record struct Pin(CampaignMarker Marker, Vector2 Anchor, Vector2 Position);
    private readonly record struct CapitalMarker(byte CountryId, Vector2 Position);

    public CampaignGlobe(WindowManager windowManager) : base(windowManager)
    {
        Name = nameof(CampaignGlobe);
    }

    public event Action<CampaignSite?>? SiteSelected;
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
    private bool IntroPlaying => introElapsed < IntroDuration;
    private float ScanProgress => MathHelper.Clamp((introElapsed - ScanStart) / ScanDuration, 0f, 1f);
    private string BodyToggleText => viewingMoon
        ? "Return to Earth".L10N("Client:CampaignGlobe:ReturnToEarth") : lunarSite?.Name ?? string.Empty;

    private Rectangle BodyToggleBounds
    {
        get
        {
            if (lunarSite == null)
                return Rectangle.Empty;

            int width = (int)Math.Ceiling(Renderer.GetTextDimensions(BodyToggleText, 0).X);
            return new Rectangle(Viewport.X + 5, Viewport.Y + 5, width + (viewingMoon ? 18 : 52), 42);
        }
    }

    public override void Initialize()
    {
        mapLevels = LoadMapLevels("world.png");
        moonMapLevels = LoadMapLevels("moon.jpg");
        moonThumbnail = CreateMoonThumbnail(moonMapLevels[moonMapLevels.Length - 1]);
        geography = new CampaignGeography();
        capitalStar = CreateCapitalStar();

        base.Initialize();
    }

    private static MapLevel[] LoadMapLevels(string name)
    {
        using var stream = CampaignGeography.OpenAsset(name);
        using var image = SixLabors.ImageSharp.Image.Load<Rgba32>(stream);
        var map = new Rgba32[image.Width * image.Height];
        image.CopyPixelDataTo(map);
        var full = new MapLevel(map, image.Width, image.Height);
        var half = Downsample(full);
        return [full, half, Downsample(half)];
    }

    public void ResetIntro(bool play)
    {
        introElapsed = play ? 0f : IntroDuration;
        pressing = dragging = false;
    }

    public void SetSites(IReadOnlyList<CampaignMarker> locations)
    {
        SetBody(false);
        markers = locations;
        lunarSite = locations.FirstOrDefault(marker => marker.Site.OnMoon)?.Site;
        SelectedSite = null;
        surfaceDirty = true;
    }

    public void Focus(CampaignSite site)
    {
        SetBody(site.OnMoon);
        SelectedSite = site;
        zoomOffset = Vector2.Zero;
        SetView(MathHelper.ToRadians(site.Longitude), MathHelper.ToRadians(site.Latitude));
    }

    private void SetBody(bool showMoon)
    {
        if (viewingMoon == showMoon)
            return;

        if (showMoon)
        {
            earthView = (longitude, latitude, zoom, zoomOffset);
            (longitude, latitude, zoom, zoomOffset) = (0f, 0f, 1f, Vector2.Zero);
        }
        else
        {
            (longitude, latitude, zoom, zoomOffset) = earthView;
        }

        viewingMoon = showMoon;
        surfaceDirty = true;
    }

    private void ToggleBody()
    {
        SetBody(!viewingMoon);
        SiteSelected?.Invoke(viewingMoon ? lunarSite : null);
    }

    private void SetView(float yaw, float pitch)
    {
        longitude = MathHelper.WrapAngle(yaw);
        latitude = MathHelper.Clamp(pitch, -MathHelper.PiOver2, MathHelper.PiOver2);
        surfaceDirty = true;
    }

    public override void Update(GameTime gameTime)
    {
        if (IntroPlaying)
            introElapsed = Math.Min(IntroDuration, introElapsed + (float)gameTime.ElapsedGameTime.TotalSeconds);

        base.Update(gameTime);

        // WindowManager dispatches OnLeftClick after this update, on button release.
        if (!WindowManager.HasFocus || (!Cursor.LeftDown && (!IsActive || !IsLeftPressedOn)))
            pressing = false;

        if (pressing && Cursor.LeftDown && !pressingBodyToggle)
            TrackDrag();
    }

    public override void OnMouseLeftDown(InputEventArgs e)
    {
        introElapsed = IntroDuration;
        dragStart = previousCursor = GetCursorPoint();
        pressingBodyToggle = BodyToggleBounds.Contains(dragStart);
        pressing = pressingBodyToggle || (Viewport.Contains(dragStart) &&
            (Vector2.DistanceSquared(new Vector2(dragStart.X, dragStart.Y), Center) <= Radius * Radius || HitTest(dragStart) != null));
        dragging = false;
        e.Handled = true;
    }

    public override void OnLeftClick(InputEventArgs e)
    {
        e.Handled = true;
        if (!pressing)
            return;

        if (pressingBodyToggle)
        {
            pressing = false;
            pressingBodyToggle = false;
            if (BodyToggleBounds.Contains(GetCursorPoint()))
                ToggleBody();

            return;
        }


        TrackDrag();
        pressing = false;
        if (!dragging && HitTest(dragStart) is CampaignSite site && site == HitTest(GetCursorPoint()))
            SiteSelected?.Invoke(site);
    }

    public override void OnMiddleClick(InputEventArgs e)
    {
        e.Handled = true;
        introElapsed = IntroDuration;
        zoom = 1f;
        zoomOffset = Vector2.Zero;
        if (SelectedSite != null)
            Focus(SelectedSite);
        else
            SetView(viewingMoon ? 0f : MathHelper.ToRadians(-25), viewingMoon ? 0f : MathHelper.ToRadians(29));
    }

    public override void OnMouseScrolled(InputEventArgs e)
    {
        Point cursor = GetCursorPoint();
        if (!Viewport.Contains(cursor) || BodyToggleBounds.Contains(cursor))
            return;

        e.Handled = true;
        introElapsed = IntroDuration;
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

    private static Color ShadeMoon(MapLevel map, float nx, float ny, float z, float lon, float lat)
    {
        Vector4 sample = SampleMap(map, lon, lat);
        float albedo = sample.X * 0.30f + sample.Y * 0.59f + sample.Z * 0.11f;
        float light = MathHelper.Clamp(0.58f + 0.43f * z - 0.26f * nx + 0.16f * ny, 0.25f, 1.2f);
        float surface = 20f + albedo * light;
        float rim = (1f - z) * (1f - z);

        return new Color((int)(surface * 0.81f), (int)(surface * 0.94f + 18f * rim),
            (int)(surface * 1.04f + 35f * rim));
    }

    private Texture2D CreateMoonThumbnail(MapLevel map)
    {
        const int size = 48;
        var image = new Color[size * size];
        for (int y = 0; y < size; y++)
        {
            float ny = 1f - 2f * (y + 0.5f) / size;
            for (int x = 0; x < size; x++)
            {
                float nx = 2f * (x + 0.5f) / size - 1f;
                float distance = nx * nx + ny * ny;
                if (distance >= 1f)
                    continue;

                float z = (float)Math.Sqrt(1f - distance);
                float lon = (float)Math.Atan2(nx, z);
                float lat = (float)Math.Asin(ny);
                float coverage = MathHelper.Clamp((1f - distance) * size * 0.25f, 0f, 1f);
                image[y * size + x] = ShadeMoon(map, nx, ny, z, lon, lat) * coverage;
            }
        }

        var texture = new Texture2D(WindowManager.GraphicsDevice, size, size);
        texture.SetData(image);
        return texture;
    }

    private void RebuildSurface(Rectangle viewport)
    {
        ClampZoomOffset();
        Vector2 center = Center - new Vector2(viewport.X, viewport.Y);
        float radius = Radius;
        float cos = (float)Math.Cos(latitude);
        float sin = (float)Math.Sin(latitude);
        float yaw = longitude;
        float circumference = MathHelper.TwoPi * radius;
        MapLevel[] levels = viewingMoon ? moonMapLevels : mapLevels;
        MapLevel map = levels.FirstOrDefault(level => level.Width <= circumference * 1.55f) ?? levels[levels.Length - 1];
        if (globe == null || globe.IsDisposed || globe.Width != viewport.Width || globe.Height != viewport.Height)
        {
            globe?.Dispose();
            highlight?.Dispose();
            globe = new Texture2D(WindowManager.GraphicsDevice, viewport.Width, viewport.Height);
            highlight = new Texture2D(WindowManager.GraphicsDevice, viewport.Width, viewport.Height);
            pixels = new Color[viewport.Width * viewport.Height];
            highlightPixels = new Color[pixels.Length];
            visibleCountries = new byte[pixels.Length];
            countrySamples = new uint[pixels.Length];
        }

        // Render only the visible panel at its actual pixel dimensions, even when zoomed in.
        int width = viewport.Width;
        int height = viewport.Height;
        Parallel.For(0, viewport.Height, row =>
        {
            float ny = (center.Y - row - 0.5f) / radius;
            for (int column = 0; column < width; column++)
            {
                float nx = (column + 0.5f - center.X) / radius;
                int index = row * width + column;
                pixels[index] = RenderSample(nx, ny, out byte country);
                visibleCountries[index] = country;
                countrySamples[index] = country * 0x01010101u;
            }
        });

        // Supersample the edges only. Keep the center IDs for exact, stable country picking.
        float sampleOffset = 0.25f / radius;
        Parallel.For(0, height, row =>
        {
            float ny = (center.Y - row - 0.5f) / radius;
            for (int column = 0; column < width; column++)
            {
                int index = row * width + column;
                byte country = visibleCountries[index];
                bool edge = (column > 0 && visibleCountries[index - 1] != country)
                    || (column < width - 1 && visibleCountries[index + 1] != country)
                    || (row > 0 && visibleCountries[index - width] != country)
                    || (row < height - 1 && visibleCountries[index + width] != country);
                if (!edge)
                    continue;

                float nx = (column + 0.5f - center.X) / radius;
                Color a = RenderSample(nx - sampleOffset, ny - sampleOffset, out byte idA);
                Color b = RenderSample(nx + sampleOffset, ny - sampleOffset, out byte idB);
                Color c = RenderSample(nx - sampleOffset, ny + sampleOffset, out byte idC);
                Color d = RenderSample(nx + sampleOffset, ny + sampleOffset, out byte idD);
                pixels[index] = new Color((a.R + b.R + c.R + d.R) / 4, (a.G + b.G + c.G + d.G) / 4,
                    (a.B + b.B + c.B + d.B) / 4, (a.A + b.A + c.A + d.A) / 4);
                countrySamples[index] = idA | ((uint)idB << 8) | ((uint)idC << 16) | ((uint)idD << 24);
            }
        });

        globe.SetData(pixels);
        renderedViewport = viewport;
        surfaceDirty = false;
        highlightDirty = true;
        ProjectGeographyMarkers(viewport);

        Color RenderSample(float nx, float ny, out byte country)
        {
            float distance = nx * nx + ny * ny;
            if (distance >= 1f)
            {
                country = 0;
                float glow = MathHelper.Clamp(1f - (distance - 1f) * radius / 20f, 0f, 1f);
                return new Color(36, 172, 229) * (0.27f * glow * glow);
            }

            float z = (float)Math.Sqrt(1f - distance);
            float y = MathHelper.Clamp(ny * cos + z * sin, -1f, 1f);
            float lat = (float)Math.Asin(y);
            float lon = MathHelper.WrapAngle((float)Math.Atan2(nx, z * cos - ny * sin) + yaw);
            if (viewingMoon)
            {
                country = 0;
                return ShadeMoon(map, nx, ny, z, lon, lat);
            }

            country = geography.GetId(lon, lat);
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

            return new Color((int)color.X, (int)color.Y, (int)color.Z);
        }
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
        foreach (CampaignMarker marker in markers)
        {
            CampaignSite site = marker.Site;
            if (site.OnMoon != viewingMoon)
                continue;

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

            pins.Add(new Pin(marker, anchor, position));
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
            closest = pin.Marker.Site;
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
                    uint samples = countrySamples[index];
                    float coverage = CountryCoverage(samples, country);
                    float alpha = 0f;
                    if (coverage > 0f)
                    {
                        float interior = coverage;
                        if (x > 1)
                            interior = Math.Min(interior, CountryCoverage(countrySamples[index - 2], country));
                        if (x < width - 2)
                            interior = Math.Min(interior, CountryCoverage(countrySamples[index + 2], country));
                        if (y > 1)
                            interior = Math.Min(interior, CountryCoverage(countrySamples[index - width * 2], country));
                        if (y < viewport.Height - 2)
                            interior = Math.Min(interior, CountryCoverage(countrySamples[index + width * 2], country));

                        alpha = coverage * MathHelper.Lerp(0.95f, 0.12f, interior);
                    }

                    if (country == CampaignGeography.China)
                        alpha += CountryCoverage(samples, CampaignGeography.MaritimeLine) * 0.9f;

                    highlightPixels[index] = Amber * alpha;
                }
            }

            highlight!.SetData(highlightPixels);
            highlightedCountry = country;
            highlightDirty = false;
        }

        DrawTexture(highlight!, viewport, Color.White);
    }

    private static float CountryCoverage(uint samples, byte country)
    {
        int covered = ((byte)samples == country ? 1 : 0)
            + ((byte)(samples >> 8) == country ? 1 : 0)
            + ((byte)(samples >> 16) == country ? 1 : 0)
            + ((byte)(samples >> 24) == country ? 1 : 0);

        return covered * 0.25f;
    }

    private void ProjectGeographyMarkers(Rectangle viewport)
    {
        capitals.Clear();
        chinaIslandSymbols.Clear();
        if (viewingMoon)
            return;

        viewport.Inflate(-6, -6);
        if (viewport.Width <= 0 || viewport.Height <= 0)
            return;

        foreach (var island in ChinaIslandLocations)
            if (Project(island.Latitude, island.Longitude, out Vector2 point) && viewport.Contains((int)point.X, (int)point.Y))
                chinaIslandSymbols.Add(point);

        foreach (CampaignCountry country in geography.Countries)
        {
            if (string.IsNullOrWhiteSpace(country.Capital))
                continue;

            if (Project(country.Latitude, country.Longitude, out Vector2 position) &&
                viewport.Contains((int)position.X, (int)position.Y))
            {
                capitals.Add(new CapitalMarker(country.Id, position));
            }
        }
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

    private void DrawCountryLabels(CampaignCountry country, Point pointer, Vector2? capital, Rectangle viewport)
    {
        int font = ClientConfiguration.Instance.ToolTipFontIndex;
        int margin = Math.Max(6, ClientConfiguration.Instance.ToolTipMargin);
        string text = country.Name;
        Rectangle toolTip = GetCountryToolTipBounds(text, pointer, font, margin);
        if (capital is not Vector2 star || !TryDrawCapitalName(country.Capital, star, viewport, toolTip))
        {
            text += "\n" + country.Capital;
            toolTip = GetCountryToolTipBounds(text, pointer, font, margin);
        }

        FillRectangle(toolTip, UISettings.ActiveSettings.BackgroundColor);
        DrawRectangle(toolTip, Amber);
        DrawStringWithShadow(text, font, new Vector2(toolTip.X + margin, toolTip.Y + margin), Color.White);
    }

    private Rectangle GetCountryToolTipBounds(string text, Point pointer, int font, int margin)
    {
        Vector2 size = Renderer.GetTextDimensions(text, font);
        int width = (int)Math.Ceiling(size.X) + margin * 2;
        int height = (int)Math.Ceiling(size.Y) + margin * 2;
        int x = Math.Max(3, Math.Min(Width - width - 3, pointer.X + 15));
        int y = pointer.Y - height - 9;
        if (y < 3)
            y = Math.Min(Height - height - 3, pointer.Y + 17);

        return new Rectangle(x, y, width, height);
    }

    private bool TryDrawCapitalName(string name, Vector2 star, Rectangle viewport, Rectangle toolTip)
    {
        const int margin = 3;
        const int starGap = 9;
        Vector2 size = Renderer.GetTextDimensions(name, 0);
        int width = (int)Math.Ceiling(size.X) + margin * 2;
        int height = (int)Math.Ceiling(size.Y) + margin * 2;
        if (height > viewport.Height)
            return false;

        int y = Math.Max(viewport.Top, Math.Min(viewport.Bottom - height, (int)star.Y - height / 2));
        var label = new Rectangle((int)star.X + starGap, y, width, height);
        if (label.Right > viewport.Right || label.Intersects(toolTip))
            label.X = (int)star.X - starGap - width;
        if (label.Left < viewport.Left || label.Intersects(toolTip))
            return false;

        FillRectangle(label, Panel);
        DrawStringWithShadow(name, 0, new Vector2(label.X + margin, label.Y + margin), Amber);

        return true;
    }

    private void DrawBodyToggle(Rectangle bounds, bool hovered)
    {
        if (bounds.IsEmpty)
            return;

        Color color = hovered ? Amber : Cyan;
        FillRectangle(bounds, Panel);
        DrawRectangle(bounds, color * (hovered ? 0.9f : 0.55f));
        string text = BodyToggleText;
        float textHeight = Renderer.GetTextDimensions(text, 0).Y;
        if (!viewingMoon)
            DrawTexture(moonThumbnail!, new Rectangle(bounds.X + 5, bounds.Y + 5, 32, 32), Color.White);

        DrawStringWithShadow(text, 0, new Vector2(bounds.X + (viewingMoon ? 9 : 43),
            bounds.Y + (bounds.Height - textHeight) / 2f), color);
    }

    private static Vector2 FromCenter(Vector2 position, Vector2 center, float scale) =>
        center + (position - center) * scale;

    private float ScanVisibility(Vector2 position, Vector2 center)
    {
        if (!IntroPlaying)
            return 1f;

        Vector2 delta = position - center;
        float angle = MathHelper.WrapAngle((float)Math.Atan2(delta.Y, delta.X) + MathHelper.PiOver2);
        if (angle < 0f)
            angle += MathHelper.TwoPi;
        float reveal = (ScanProgress * MathHelper.TwoPi - angle) / 0.22f;
        return MathHelper.Clamp(reveal + Math.Max(0f, (introElapsed - ScanStart - ScanDuration) / 0.11f), 0f, 1f);
    }

    private void DrawRadar(Vector2 center, float scale)
    {
        if (!IntroPlaying || introElapsed <= ScanStart)
            return;

        float radius = BaseRadius * scale;
        float fade = MathHelper.Clamp((IntroDuration - introElapsed) / 0.16f, 0f, 1f);
        Point origin = GetRenderPoint();
        var renderCenter = center + new Vector2(origin.X, origin.Y);
        Renderer.DrawCircle(renderCenter, radius * 0.92f, Cyan * (fade * 0.34f), 54);
        Renderer.DrawCircle(renderCenter, radius * 0.56f, Cyan * (fade * 0.16f), 42);

        float swept = ScanProgress * MathHelper.TwoPi;
        for (int i = 12; i >= 0; i--)
        {
            float ray = swept - i * 0.032f;
            if (ray < 0f)
                continue;

            float angle = ray - MathHelper.PiOver2;
            var direction = new Vector2((float)Math.Cos(angle), (float)Math.Sin(angle));
            float brightness = i == 0 ? 0.85f : (13 - i) / 104f;
            DrawLine(center, center + direction * (radius * 0.92f), Cyan * (fade * brightness), i == 0 ? 2 : 1);
        }
    }

    public override void Draw(GameTime gameTime)
    {
        Rectangle viewport = Viewport;
        if (surfaceDirty || globe == null || globe.IsDisposed || viewport != renderedViewport)
            RebuildSurface(viewport);

        FillControlArea(Panel);
        DrawRectangle(new Rectangle(0, 0, Width, Height), Cyan * 0.28f);
        string title = viewingMoon ? lunarSite!.Name : "Campaign globe".L10N("Client:CampaignGlobe:Title");
        DrawStringWithShadow(title, 1, new Vector2(12, 8), Cyan);
        string zoomText = zoom.ToString("P0");
        DrawStringWithShadow(zoomText, 0, new Vector2(Width - 12 - Renderer.GetTextDimensions(zoomText, 0).X, 8), Cyan);
        Point middle = viewport.Center;
        var radarCenter = new Vector2(middle.X, middle.Y);
        float settling = 1f - Math.Min(1f, introElapsed / 0.28f);
        float introScale = 1f + 0.06f * settling * settling * settling;
        int sourceWidth = Math.Max(1, (int)Math.Round(viewport.Width / introScale));
        int sourceHeight = Math.Max(1, (int)Math.Round(viewport.Height / introScale));
        var surfaceSource = new Rectangle((viewport.Width - sourceWidth) / 2, (viewport.Height - sourceHeight) / 2,
            sourceWidth, sourceHeight);
        DrawTexture(globe!, surfaceSource, viewport, Color.White);

        Point pointer = GetCursorPoint();
        Rectangle bodyToggle = BodyToggleBounds;
        bool hoveringToggle = IsActive && bodyToggle.Contains(pointer);
        bool canHoverGlobe = IsActive && !IntroPlaying && !pressing && !hoveringToggle;
        CampaignCountry? country = canHoverGlobe && !viewingMoon ? CountryAt(viewport, pointer) : null;
        DrawCountryHighlight(viewport, country?.Id ?? 0);

        foreach (Vector2 island in chinaIslandSymbols)
        {
            Vector2 position = FromCenter(island, radarCenter, introScale);
            var bounds = new Rectangle((int)position.X, (int)position.Y, 2, 2);
            if (viewport.Contains(bounds))
                FillRectangle(bounds, country?.Id == CampaignGeography.China ? Amber : Cyan * (0.7f * ScanVisibility(island, radarCenter)));
        }

        Vector2? hoveredCapital = null;
        foreach (CapitalMarker capital in capitals)
        {
            bool isHovered = capital.CountryId == country?.Id;
            if (isHovered)
                hoveredCapital = capital.Position;

            Vector2 position = FromCenter(capital.Position, radarCenter, introScale);
            var star = new Rectangle((int)position.X - 5, (int)position.Y - 5, 11, 11);
            if (!IntroPlaying || viewport.Contains(star))
                DrawTexture(capitalStar!, star, isHovered ? Amber : new Color(255, 239, 193) * ScanVisibility(capital.Position, radarCenter));
        }

        CampaignSite? hovered = canHoverGlobe ? HitTest(pointer) : null;
        if (!canHoverGlobe)
            ProjectPins();

        DrawRadar(radarCenter, introScale);
        foreach (Pin pin in pins)
        {
            Vector2 position = FromCenter(pin.Position, radarCenter, introScale);
            Vector2 anchor = FromCenter(pin.Anchor, radarCenter, introScale);
            if (IntroPlaying && !viewport.Contains(new Rectangle((int)position.X - 6, (int)position.Y - 6, 12, 12)))
                continue;

            CampaignSite pinSite = pin.Marker.Site;
            Color color = pinSite == hovered || pinSite == SelectedSite
                ? Amber : pin.Marker.Launchable ? Cyan : PreviewMarker;
            color *= ScanVisibility(pin.Position, radarCenter);
            DrawLine(anchor, position, color * 0.6f);
            var horizontal = new Vector2(6, 0);
            var vertical = new Vector2(0, 6);
            DrawLine(position - vertical, position + horizontal, color, 2);
            DrawLine(position + horizontal, position + vertical, color, 2);
            DrawLine(position + vertical, position - horizontal, color, 2);
            DrawLine(position - horizontal, position - vertical, color, 2);
        }

        string site = hovered?.Name ?? SelectedSite?.Name ?? string.Empty;
        DrawStringWithShadow(site, 1, new Vector2(12, Height - 49), Amber);
        DrawStringWithShadow("Scroll to zoom · Drag to rotate · Click a marker".L10N("Client:CampaignGlobe:Hint"),
            0, new Vector2(12, Height - 23), Cyan);
        DrawBodyToggle(bodyToggle, hoveringToggle);
        if (country != null)
            DrawCountryLabels(country, pointer, hoveredCapital, viewport);

        base.Draw(gameTime);
    }

    public override void Kill()
    {
        globe?.Dispose();
        highlight?.Dispose();
        capitalStar?.Dispose();
        moonThumbnail?.Dispose();
        base.Kill();
    }
}
