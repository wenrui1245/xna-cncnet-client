using System;
using System.Collections;
using System.Collections.Generic;
using Bitmap = System.Drawing.Bitmap;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml;
using Point = System.Windows.Point;
using Brush = System.Windows.Media.Brush;
using Pen = System.Windows.Media.Pen;
using Rectangle = System.Drawing.Rectangle;
using PixelFormat = System.Drawing.Imaging.PixelFormat;

public static class CampaignMapProjection
{
    private const int Width = 4096;
    private const int Height = 2048;
    private const byte China = 1;
    private const byte MaritimeLine = 254;
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    // Robinson projection tables sampled every five degrees of latitude.
    private static readonly double[] RobinsonWidth = {1,.9986,.9954,.99,.9822,.973,.96,.9427,.9216,.8962,.8679,.835,.7986,.7597,.7186,.6732,.6213,.5722,.5322};
    private static readonly double[] RobinsonHeight = {0,.062,.124,.186,.248,.31,.372,.434,.4958,.5571,.6176,.6769,.7346,.7903,.8435,.8936,.9394,.9761,1};

    public static void Convert(string source, string historicalSvg, string chinaRegions, string chinaIslandBorders, string smallStatesPath, string outputDirectory)
    {
        using (var image = new Bitmap(source))
        using (var map = new Bitmap(Width, Height, PixelFormat.Format32bppArgb))
        using (var countryAtlas = new Bitmap(Width, Height, PixelFormat.Format8bppIndexed))
        {
            if (image.Width != 7752 || image.Height != 3498)
                throw new ArgumentException("The source must be the calibrated 7752 x 3498 campaign map export.");

            var raw = image.LockBits(new Rectangle(0, 0, image.Width, image.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            int stride = raw.Stride;
            byte[] original = new byte[stride * raw.Height];
            Marshal.Copy(raw.Scan0, original, 0, original.Length);
            image.UnlockBits(raw);

            int flatWidth = Width;
            int flatHeight = (int)Math.Round((double)Width / image.Width * image.Height);
            var names = new SortedDictionary<byte, string> { { China, "China" } };
            byte[] historical = RasterizeHistorical(historicalSvg, flatWidth, flatHeight, names);
            byte[] smallStates = RasterizeSmallStates(smallStatesPath, names);
            File.WriteAllLines(Path.Combine(outputDirectory, "country-ids.txt"), names.Values);
            byte[] china = RasterizeChina(chinaRegions, chinaIslandBorders, false);
            byte[] maritime = RasterizeChina(chinaRegions, chinaIslandBorders, true);
            byte[] before = new byte[Width * Height];
            byte[] countries = new byte[before.Length];
            byte[] projected = new byte[before.Length * 4];
            int mainland = SourcePixel(105, 35, image.Width, image.Height, stride);
            int germanFill = SourcePixel(7.1, 50.74, image.Width, image.Height, stride);
            byte germany = names.Single(pair => pair.Value == "Germany").Key;

            for (int y = 0; y < Height; y++)
            {
                double latitude = 90 - (y + .5) * 180 / Height;
                for (int x = 0; x < Width; x++)
                {
                    double longitude = (x + .5) * 360 / Width - 180;
                    Point flat = Robinson(longitude, latitude);
                    int index = y * Width + x;
                    int src = SourcePixel(flat, image.Width, image.Height, stride);
                    if (src >= 0 && !(flat.X >= 81 && flat.X <= 147 && flat.Y >= 300 && flat.Y <= 351) && !(flat.X >= 896 && flat.Y >= 474))
                    {
                        int bx = (int)(flat.X * flatWidth / 1100);
                        int by = (int)(flat.Y * flatWidth / 1100);
                        if (bx >= 0 && bx < flatWidth && by >= 0 && by < flatHeight)
                            before[index] = historical[by * flatWidth + bx];
                        if (original[src] <= 248 || original[src + 1] <= 248 || original[src + 2] <= 248)
                            WritePixel(projected, index, original, src);
                    }
                    if (smallStates[index] != 0)
                    {
                        before[index] = smallStates[index];
                        if (projected[index * 4 + 3] == 0)
                        {
                            projected[index * 4] = 221;
                            projected[index * 4 + 1] = 219;
                            projected[index * 4 + 2] = 209;
                            projected[index * 4 + 3] = 255;
                        }
                    }
                    countries[index] = china[index] == China ? China : before[index];
                }
            }

            // Update picking and paint together so the old China border cannot remain inside the corrected area.
            for (int y = 1; y < Height - 1; y++)
            {
                for (int x = 1; x < Width - 1; x++)
                {
                    int i = y * Width + x;
                    if (china[i] == China)
                    {
                        if (before[i] != China || IsEdge(before, i, China) || projected[i * 4 + 3] == 0)
                            WritePixel(projected, i, original, mainland);
                        if (IsEdge(china, i, China))
                            DarkenBorder(projected, i);
                    }
                    else if (before[i] == China)
                    {
                        // A correction may transfer a sliver to an adjacent country or replace it with water.
                        int replacement = NearestNonChina(before, projected, x, y);
                        countries[i] = replacement >= 0 ? before[replacement] : (byte)0;
                        if (replacement < 0)
                            Array.Clear(projected, i * 4, 4);
                        else
                            Array.Copy(projected, replacement * 4, projected, i * 4, 4);
                    }
                    if (before[i] == germany && !IsEdge(before, i, germany))
                        WritePixel(projected, i, original, germanFill);
                    if (countries[i] == 0 && maritime[i] == MaritimeLine)
                        countries[i] = MaritimeLine;
                }
            }

            var mapPixels = map.LockBits(new Rectangle(0, 0, Width, Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            Marshal.Copy(projected, 0, mapPixels.Scan0, projected.Length);
            map.UnlockBits(mapPixels);
            map.Save(Path.Combine(outputDirectory, "world.png"), ImageFormat.Png);

            var palette = countryAtlas.Palette;
            for (int i = 0; i < palette.Entries.Length; i++)
                palette.Entries[i] = System.Drawing.Color.FromArgb(i, i, i);
            countryAtlas.Palette = palette;
            var countryPixels = countryAtlas.LockBits(new Rectangle(0, 0, Width, Height), ImageLockMode.WriteOnly, PixelFormat.Format8bppIndexed);
            Marshal.Copy(countries, 0, countryPixels.Scan0, countries.Length);
            countryAtlas.UnlockBits(countryPixels);
            countryAtlas.Save(Path.Combine(outputDirectory, "countries.png"), ImageFormat.Png);
        }
    }

    private static int NearestNonChina(byte[] before, byte[] colors, int x, int y)
    {
        // Search outward in eight directions; prefer an actual neighboring land pixel over a blank hatch.
        for (int radius = 1; radius <= 18; radius++)
        {
            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dy == 0) continue;
                    int sx = x + dx * radius, sy = y + dy * radius;
                    if (sx < 0 || sx >= Width || sy < 0 || sy >= Height) continue;
                    int index = sy * Width + sx;
                    if (before[index] != China && (before[index] == 0 || colors[index * 4 + 3] != 0)) return index;
                }
            }
        }
        return -1;
    }

    private static void WritePixel(byte[] output, int pixel, byte[] source, int offset)
    {
        int index = pixel * 4;
        output[index] = source[offset];
        output[index + 1] = source[offset + 1];
        output[index + 2] = source[offset + 2];
        output[index + 3] = 255;
    }

    private static bool IsEdge(byte[] mask, int pixel, byte value)
    {
        return mask[pixel - 1] != value || mask[pixel + 1] != value || mask[pixel - Width] != value || mask[pixel + Width] != value;
    }

    private static void DarkenBorder(byte[] output, int pixel)
    {
        for (int channel = 0; channel < 3; channel++)
            output[pixel * 4 + channel] = (byte)(output[pixel * 4 + channel] * 0.56);
    }

    private static Point Robinson(double longitude, double latitude)
    {
        double row = Math.Abs(latitude) / 5;
        int i = Math.Min(17, (int)row);
        double t = row - i;
        double width = RobinsonWidth[i] + (RobinsonWidth[i + 1] - RobinsonWidth[i]) * t;
        double height = RobinsonHeight[i] + (RobinsonHeight[i + 1] - RobinsonHeight[i]) * t;
        return new Point(548.25 + longitude * width * 2.9395833333,
            284.5 - Math.Sign(latitude) * height * 90 * 2.9833333333);
    }

    private static int SourcePixel(double lon, double lat, int width, int height, int stride)
    {
        return SourcePixel(Robinson(lon, lat), width, height, stride);
    }

    private static int SourcePixel(Point flat, int width, int height, int stride)
    {
        double scale = width / 1100d;
        int x = (int)(flat.X * scale), y = (int)(flat.Y * scale);
        return x >= 0 && x < width && y >= 0 && y < height ? y * stride + x * 4 : -1;
    }

    private static DrawingVisual CreateMask()
    {
        var visual = new DrawingVisual();
        RenderOptions.SetEdgeMode(visual, EdgeMode.Aliased);
        return visual;
    }

    private static byte[] ReadMask(DrawingVisual visual, int width, int height, byte id)
    {
        var target = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        target.Render(visual);
        var raw = new byte[width * height * 4];
        target.CopyPixels(raw, width * 4, 0);
        var mask = new byte[width * height];
        for (int i = 0; i < mask.Length; i++)
            mask[i] = raw[i * 4 + 3] >= 128 ? id : (byte)0;
        return mask;
    }

    private static byte[] RasterizeHistorical(string path, int width, int height, SortedDictionary<byte, string> names)
    {
        var svg = new XmlDocument { XmlResolver = null };
        svg.Load(path);
        double sourceWidth = double.Parse(svg.DocumentElement.GetAttribute("width"), Invariant);
        double sourceHeight = double.Parse(svg.DocumentElement.GetAttribute("height"), Invariant);
        var ids = new Dictionary<string, byte> { { "China", China }, { "Taiwan", China } };
        var atlas = new byte[width * height];
        var transform = new ScaleTransform(width / sourceWidth, height / sourceHeight);
        foreach (XmlElement region in svg.DocumentElement.ChildNodes.OfType<XmlElement>())
        {
            Match date = Regex.Match(region.GetAttribute("id"), @"^(.+)_(\d{4})_(\d{4})$");
            if (!date.Success || int.Parse(date.Groups[2].Value) > 1989 || int.Parse(date.Groups[3].Value) < 1989) continue;
            string key = date.Groups[1].Value;
            // War of Dawn's timeline never divided Germany after World War II.
            if (key == "Germany_Federal_Republic" || key == "Germany_Democratic_Republic") key = "Germany";
            byte id;
            if (!ids.TryGetValue(key, out id))
            {
                id = checked((byte)(names.Count + 1));
                if (id >= MaritimeLine) throw new InvalidDataException("Country atlas is out of IDs.");
                ids[key] = id;
                names[id] = key;
            }

            Geometry geometry = Geometry.Parse("F1 " + region.GetAttribute("d"));
            RasterizeRegion(atlas, width, height, geometry, transform, id);
        }
        return atlas;
    }

    private static void RasterizeRegion(byte[] atlas, int width, int height, Geometry geometry, Transform transform, byte id)
    {
        Rect bounds = transform.TransformBounds(geometry.Bounds);
        if (bounds.IsEmpty) return;
        int left = Math.Max(0, (int)Math.Floor(bounds.Left));
        int top = Math.Max(0, (int)Math.Floor(bounds.Top));
        int right = Math.Min(width, (int)Math.Ceiling(bounds.Right));
        int bottom = Math.Min(height, (int)Math.Ceiling(bounds.Bottom));
        int tileWidth = right - left, tileHeight = bottom - top;
        if (tileWidth <= 0 || tileHeight <= 0) return;
        var visual = CreateMask();
        using (DrawingContext drawing = visual.RenderOpen())
        {
            drawing.PushTransform(new TranslateTransform(-left, -top));
            drawing.PushTransform(transform);
            drawing.DrawGeometry(Brushes.White, null, geometry);
            drawing.Pop();
            drawing.Pop();
        }
        // Resolve coverage per country before compositing. Blending IDs at an edge can yield an unrelated country.
        byte[] tile = ReadMask(visual, tileWidth, tileHeight, id);
        for (int y = 0; y < tileHeight; y++)
            for (int x = 0; x < tileWidth; x++)
                if (tile[y * tileWidth + x] != 0) atlas[(top + y) * width + left + x] = id;
    }

    private static byte[] RasterizeSmallStates(string path, SortedDictionary<byte, string> names)
    {
        var json = ReadGeoJson(path);
        var atlas = new byte[Width * Height];
        foreach (Dictionary<string, object> feature in (IList)json["features"])
        {
            var properties = (Dictionary<string, object>)feature["properties"];
            var geometry = (Dictionary<string, object>)feature["geometry"];
            var parts = (IList)geometry["coordinates"];
            var polygons = (string)geometry["type"] == "Polygon" ? new object[] { parts } : parts;
            byte id = checked((byte)(names.Count + 1));
            names[id] = (string)properties["key"];
            foreach (IList polygon in polygons)
            {
                var shape = new StreamGeometry { FillRule = FillRule.EvenOdd };
                using (StreamGeometryContext builder = shape.Open())
                    foreach (IList ring in polygon) BeginRing(builder, ring.Cast<object>().Select(GeoPoint).ToArray(), true, true);
                RasterizeRegion(atlas, Width, Height, shape, Transform.Identity, id);
                Rect bounds = shape.Bounds;
                if (!bounds.IsEmpty && bounds.Width < 1.25 && bounds.Height < 1.25)
                {
                    int x = (int)(bounds.Left + bounds.Width / 2), y = (int)(bounds.Top + bounds.Height / 2);
                    if (x >= 0 && x < Width && y >= 0 && y < Height) atlas[y * Width + x] = id;
                }
            }
        }
        return atlas;
    }

    private static Dictionary<string, object> ReadGeoJson(string path)
    {
        return new JavaScriptSerializer { MaxJsonLength = int.MaxValue }
            .Deserialize<Dictionary<string, object>>(File.ReadAllText(path));
    }

    private static byte[] RasterizeChina(string regions, string islandBorders, bool maritime)
    {
        var json = ReadGeoJson(regions);
        var visual = CreateMask();
        var land = Brushes.White;
        var line = new Pen(Brushes.White, 1.35);
        using (DrawingContext drawing = visual.RenderOpen())
        {
            int boundaryIndex = 0;
            foreach (Dictionary<string, object> feature in (IList)json["features"])
            {
                var geometry = (Dictionary<string, object>)feature["geometry"];
                var parts = (IList)geometry["coordinates"];
                string type = (string)geometry["type"];
                if (type == "MultiLineString")
                {
                    // The source distinguishes the 10 maritime segments as its seventh boundary feature.
                    if (maritime && boundaryIndex == 6 && parts.Count == 10)
                        foreach (IList part in parts) DrawRing(drawing, part.Cast<object>().Select(GeoPoint).ToArray(), null, line, false);
                    boundaryIndex++;
                }
                else if (!maritime && (type == "MultiPolygon" || type == "Polygon"))
                {
                    var polygons = type == "Polygon" ? new object[] { parts } : parts;
                    foreach (IList polygon in polygons)
                    {
                        var shape = new StreamGeometry { FillRule = FillRule.EvenOdd };
                        using (StreamGeometryContext points = shape.Open())
                        {
                            foreach (IList ring in polygon)
                            {
                                Point[] projected = ring.Cast<object>().Select(GeoPoint).ToArray();
                                BeginRing(points, projected, true, true);
                            }
                        }
                        drawing.DrawGeometry(land, null, shape);
                    }
                }
            }

            if (!maritime)
            {
                // Use map symbols for islands smaller than a texel, at the State Oceanic Administration's published coordinates.
                DrawIslandSymbol(drawing, land, 123 + 28.4 / 60, 25 + 44.6 / 60); // Diaoyu Island
                DrawIslandSymbol(drawing, land, 123 + 40.9 / 60, 25 + 55.4 / 60); // Huangwei Islet
                DrawIslandSymbol(drawing, land, 124 + 33.5 / 60, 25 + 55.3 / 60); // Chiwei Islet
                // Closed, small coastal rings from the national 1:1,000,000 data retain actual island geometry.
                foreach (string section in Regex.Split(File.ReadAllText(islandBorders), @"(?m)^>[^\n]*\n").Skip(1))
                {
                    Point[] ring = section.Split('\n').Where(row => row.Length > 0 && char.IsDigit(row[0]))
                        .Select(row => row.Split((char[])null, StringSplitOptions.RemoveEmptyEntries))
                        .Select(row => new Point(double.Parse(row[0], Invariant), double.Parse(row[1], Invariant))).ToArray();
                    if (ring.Length < 4 || ring.First() != ring.Last() || ring.Any(p => p.X < 105 || p.X > 125 || p.Y < 3 || p.Y > 28)) continue;
                    if (ring.Max(p => p.X) - ring.Min(p => p.X) > 0.5 || ring.Max(p => p.Y) - ring.Min(p => p.Y) > 0.5) continue;
                    Point[] mapRing = ring.Select(p => GeoPoint(p.X, p.Y)).ToArray();
                    DrawRing(drawing, mapRing, land, null, true);
                    Point centroid = new Point(mapRing.Average(p => p.X), mapRing.Average(p => p.Y));
                    if (mapRing.All(p => (p - centroid).Length < 0.65))
                        drawing.DrawEllipse(land, null, new Point(Math.Floor(centroid.X) + 0.5, Math.Floor(centroid.Y) + 0.5), 0.6, 0.6);
                }
            }
        }
        return ReadMask(visual, Width, Height, maritime ? MaritimeLine : China);
    }

    private static void DrawIslandSymbol(DrawingContext drawing, Brush brush, double lon, double lat)
    {
        Point center = GeoPoint(lon, lat);
        drawing.DrawRectangle(brush, null, new Rect(Math.Floor(center.X), Math.Floor(center.Y), 1, 1));
    }

    private static Point GeoPoint(object value)
    {
        var pair = (IList)value;
        return GeoPoint(System.Convert.ToDouble(pair[0], Invariant), System.Convert.ToDouble(pair[1], Invariant));
    }

    private static Point GeoPoint(double lon, double lat)
    {
        return new Point((lon + 180) * Width / 360, (90 - lat) * Height / 180);
    }

    private static void DrawRing(DrawingContext drawing, Point[] positions, Brush fill, Pen stroke, bool closed)
    {
        var geometry = new StreamGeometry();
        using (StreamGeometryContext points = geometry.Open())
            BeginRing(points, positions, fill != null, closed);
        drawing.DrawGeometry(fill, stroke, geometry);
    }

    private static void BeginRing(StreamGeometryContext context, Point[] points, bool filled, bool closed)
    {
        if (points.Length < 2) return;
        context.BeginFigure(points[0], filled, closed);
        context.PolyLineTo(points.Skip(1).ToArray(), true, false);
    }
}
