using System;
using System.Collections.Generic;

using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace DTAClient.DXGUI.Generic;

/// <summary>The terrain, map markers and projected light in the command room's world space.</summary>
internal sealed class CommandRoomTerrain : IDisposable
{
    private const int Columns = 96;
    private const int Rows = 64;
    private const int MarkerSegments = 32;
    private const int ContactsPerSide = 8;
    private static readonly Vector3[] TableOutline =
    [
        CommandRoomCamera.TablePoint(473f, 500f), CommandRoomCamera.TablePoint(585f, 370f),
        CommandRoomCamera.TablePoint(672f, 275f), CommandRoomCamera.TablePoint(686f, 231f),
        CommandRoomCamera.TablePoint(818f, 117f), CommandRoomCamera.TablePoint(886f, 181f)
    ];
    private static readonly Vector3 Emitter = CommandRoomCamera.ProjectorPoint(960f, 105f);
    private static readonly Vector2[] Markers = [new(0.26f, 0.31f), new(0.565f, 0.105f), new(0.80f, 0.44f)];
    private static readonly Vector2[] ContactRing = [new(1f, 0f), new(0.707f, 0.707f), new(0f, 1f), new(-0.707f, 0.707f),
        new(-1f, 0f), new(-0.707f, -0.707f), new(0f, -1f), new(0.707f, -0.707f)];
    private static readonly Ridge[] Ridges =
    [
        new(new(0.12f, 0.22f), new(0.44f, 0.115f), 0.073f, 0.28f),
        new(new(0.12f, 0.32f), new(0.37f, 0.46f), 0.055f, 0.15f),
        new(new(0.73f, 0.19f), new(0.89f, 0.37f), 0.078f, 0.247f),
        new(new(0.60f, 0.30f), new(0.88f, 0.24f), 0.043f, 0.136f),
        new(new(0.11f, 0.73f), new(0.36f, 0.74f), 0.075f, 0.232f),
        new(new(0.29f, 0.58f), new(0.435f, 0.63f), 0.053f, 0.146f),
        new(new(0.68f, 0.57f), new(0.924f, 0.65f), 0.07f, 0.18f),
        new(new(0.73f, 0.87f), new(0.89f, 0.82f), 0.05f, 0.16f),
        new(new(0.27f, 0.90f), new(0.53f, 0.89f), 0.049f, 0.13f)
    ];

    private readonly GraphicsDevice device;
    private readonly BasicEffect effect;
    private readonly VertexPositionColor[] surface = new VertexPositionColor[(Columns + 1) * (Rows + 1)];
    private readonly short[] triangles = new short[Columns * Rows * 6];
    private readonly VertexPositionColor[] wire;
    private readonly VertexPositionColor[] markerLines = new VertexPositionColor[Markers.Length * (MarkerSegments * 4 + 2)];
    private readonly VertexPositionColor[] beam = new VertexPositionColor[96];
    private readonly VertexPositionColor[] scan = new VertexPositionColor[Columns * 4];
    private readonly VertexPositionColor[] contacts = new VertexPositionColor[ContactsPerSide * 2 * 2 * ContactRing.Length * 3];

    public CommandRoomTerrain(GraphicsDevice graphicsDevice)
    {
        device = graphicsDevice;
        effect = new BasicEffect(device) { VertexColorEnabled = true };
        int triangle = 0;
        var lineVertices = new List<VertexPositionColor>();
        for (int y = 0; y <= Rows; y++)
        {
            float v = y / (float)Rows;
            for (int x = 0; x <= Columns; x++)
            {
                float u = x / (float)Columns;
                Vector3 point = Position(u, v);
                int vertex = y * (Columns + 1) + x;
                surface[vertex] = new VertexPositionColor(point, SurfaceColor(u, v, point.Y));
                if (x >= Columns || y >= Rows)
                    continue;

                short a = (short)vertex;
                short b = (short)(vertex + 1);
                short c = (short)(vertex + Columns + 1);
                short d = (short)(c + 1);
                triangles[triangle++] = a;
                triangles[triangle++] = b;
                triangles[triangle++] = c;
                triangles[triangle++] = b;
                triangles[triangle++] = d;
                triangles[triangle++] = c;

                Vector3 right = Position((x + 1f) / Columns, v);
                Vector3 near = Position(u, (y + 1f) / Rows);
                Vector3 diagonal = Position((x + 1f) / Columns, (y + 1f) / Rows);
                if (y % 2 == 0)
                    AddLine(lineVertices, point, right, new Color(31, 147, 173, 104));
                if (x % 2 == 0)
                    AddLine(lineVertices, point, near, new Color(31, 147, 173, 94));

                AddContours(lineVertices, point, right, near);
                AddContours(lineVertices, right, diagonal, near);
            }
        }

        wire = lineVertices.ToArray();
    }

    private readonly record struct Ridge(Vector2 From, Vector2 To, float Width, float Height);

    private static Vector3 Position(float u, float v)
    {
        float z = MathHelper.Lerp(TableOutline[0].Z, TableOutline[TableOutline.Length - 1].Z, v);
        int index = 1;
        while (index < TableOutline.Length - 1 && TableOutline[index].Z < z)
            index++;

        Vector3 far = TableOutline[index - 1];
        Vector3 near = TableOutline[index];
        float edgeX = MathHelper.Lerp(far.X, near.X, (z - far.Z) / (near.Z - far.Z));
        return new Vector3((1f - u * 2f) * edgeX, Elevation(u, v), z);
    }

    private static float River(float v) => 0.53f + 0.18f * (float)Math.Sin(v * 7.2f - 0.78f)
        + 0.055f * (float)Math.Sin(v * 16.4f + 1.4f);

    private static float Elevation(float u, float v)
    {
        var point = new Vector2(u, v);
        float height = 0f;
        foreach (Ridge ridge in Ridges)
        {
            Vector2 axis = ridge.To - ridge.From;
            float t = MathHelper.Clamp(Vector2.Dot(point - ridge.From, axis) / axis.LengthSquared(), 0f, 1f);
            float distance = Vector2.Distance(point, ridge.From + axis * t) / ridge.Width;
            float profile = 0.75f + 0.25f * (float)Math.Sin(t * 12f + ridge.From.X * 31f);
            height = Math.Max(height, ridge.Height * profile * (float)Math.Exp(-distance * distance));
        }

        float noise = Noise(u * 17f, v * 13f) * 0.50f + Noise(u * 43f, v * 31f) * 0.32f + Noise(u * 91f, v * 61f) * 0.18f;
        float valley = MathHelper.SmoothStep(0f, 1f, MathHelper.Clamp((Math.Abs(u - River(v)) - 0.014f) * 16f, 0f, 1f));
        float edge = MathHelper.SmoothStep(0f, 1f, MathHelper.Clamp(Math.Min(Math.Min(u, 1f - u), Math.Min(v, 1f - v)) * 9f, 0f, 1f));
        return 0.008f + (height * (0.58f + noise * 0.67f) + noise * 0.021f) * valley * edge;
    }

    private static float Noise(float x, float y)
    {
        int ix = (int)x;
        int iy = (int)y;
        float u = MathHelper.SmoothStep(0f, 1f, x - ix);
        float v = MathHelper.SmoothStep(0f, 1f, y - iy);
        return MathHelper.Lerp(MathHelper.Lerp(Lattice(ix, iy), Lattice(ix + 1, iy), u),
            MathHelper.Lerp(Lattice(ix, iy + 1), Lattice(ix + 1, iy + 1), u), v);
    }

    private static float Lattice(int x, int y)
    {
        uint hash = unchecked((uint)(x * 374761393 + y * 668265263));
        hash = unchecked((hash ^ (hash >> 13)) * 1274126177u);
        return (hash & 65535) / 65535f;
    }

    private static Color SurfaceColor(float u, float v, float height)
    {
        float difference = Elevation(u - 0.004f, v + 0.007f) - height;
        float light = MathHelper.Clamp(0.20f + 8f * difference + height * 2f, 0f, 1f);
        Color rock = Color.Lerp(new Color(8, 34, 46), new Color(22, 103, 122), light);
        float riverDistance = Math.Abs(u - River(v));
        float flow = 1f - MathHelper.SmoothStep(0f, 1f, MathHelper.Clamp((riverDistance - 0.010f) * 85f, 0f, 1f));
        return Color.Lerp(rock, new Color(20, 139, 163), flow * 0.84f);
    }

    private static void AddLine(List<VertexPositionColor> vertices, Vector3 start, Vector3 end, Color color)
    {
        var lift = new Vector3(0f, 0.0017f, 0f);
        vertices.Add(new VertexPositionColor(start + lift, color));
        vertices.Add(new VertexPositionColor(end + lift, color));
    }

    private static void AddContours(List<VertexPositionColor> vertices, Vector3 a, Vector3 b, Vector3 c)
    {
        float minimum = Math.Min(a.Y, Math.Min(b.Y, c.Y));
        float maximum = Math.Max(a.Y, Math.Max(b.Y, c.Y));
        const float interval = 0.024f;
        for (float level = (float)Math.Ceiling(minimum / interval) * interval; level < maximum; level += interval)
        {
            Vector3 first = default;
            Vector3 last = default;
            int count = 0;

            void Cross(Vector3 start, Vector3 end)
            {
                if ((start.Y < level) == (end.Y < level))
                    return;

                Vector3 point = Vector3.Lerp(start, end, (level - start.Y) / (end.Y - start.Y));
                if (count++ == 0)
                    first = point;
                else
                    last = point;
            }

            Cross(a, b);
            Cross(b, c);
            Cross(c, a);
            if (count == 2)
                AddLine(vertices, first, last, new Color(69, 205, 224, 169));
        }
    }

    public void Draw(Matrix view, Matrix projection, double elapsed, float contactOpacity)
    {
        effect.View = view;
        effect.Projection = projection;
        effect.CurrentTechnique.Passes[0].Apply();
        device.DepthStencilState = DepthStencilState.Default;
        device.BlendState = BlendState.Opaque;
        device.DrawUserIndexedPrimitives(PrimitiveType.TriangleList, surface, 0, surface.Length, triangles, 0, triangles.Length / 3);

        device.DepthStencilState = DepthStencilState.DepthRead;
        device.BlendState = BlendState.Additive;
        device.DrawUserPrimitives(PrimitiveType.LineList, wire, 0, wire.Length / 2);
        DrawMarkers(elapsed);
        DrawProjector(elapsed);
        DrawScan(elapsed);
        if (contactOpacity > 0f)
            DrawContacts(view, elapsed, contactOpacity);
    }

    private void DrawMarkers(double elapsed)
    {
        int index = 0;
        for (int marker = 0; marker < Markers.Length; marker++)
        {
            Vector3 center = Position(Markers[marker].X, Markers[marker].Y) + new Vector3(0f, 0.008f, 0f);
            float phase = (float)((elapsed * 0.48 + 0.31 * marker) % 1.0);
            var glow = new Color(255, 185, 82, 207);
            markerLines[index++] = new VertexPositionColor(center, glow);
            markerLines[index++] = new VertexPositionColor(center + new Vector3(0f, 0.11f, 0f), new Color(255, 238, 179));
            for (int ring = 0; ring < 2; ring++)
            {
                float radius = ring == 0 ? 0.054f : 0.060f + phase * 0.09f;
                Color color = ring == 0 ? glow : new Color(255, 185, 82, (int)((1f - phase) * 162));
                for (int step = 0; step < MarkerSegments; step++)
                {
                    markerLines[index++] = new VertexPositionColor(center + RingPoint(step, radius), color);
                    markerLines[index++] = new VertexPositionColor(center + RingPoint(step + 1, radius), color);
                }
            }
        }

        device.DrawUserPrimitives(PrimitiveType.LineList, markerLines, 0, index / 2);
    }

    private static Vector3 RingPoint(int step, float radius)
    {
        float angle = step * MathHelper.TwoPi / MarkerSegments;
        return new Vector3((float)Math.Cos(angle) * radius, 0f, (float)Math.Sin(angle) * radius);
    }

    private void DrawProjector(double elapsed)
    {
        int index = 0;
        float intensity = 0.90f + 0.10f * (float)Math.Sin(elapsed * 2.2);
        for (int layer = 0; layer < 8; layer++)
        {
            float inset = layer * 0.042f;
            var lensColor = new Color(37, 167, 190, (int)((20 - layer) * intensity));
            var floorColor = new Color(12, 83, 112, 2);
            Vector3 farLeft = Position(inset, inset);
            Vector3 farRight = Position(1f - inset, inset);
            Vector3 nearLeft = Position(inset, 1f - inset);
            Vector3 nearRight = Position(1f - inset, 1f - inset);

            void Face(Vector3 left, Vector3 right)
            {
                beam[index++] = new VertexPositionColor(Emitter, lensColor);
                beam[index++] = new VertexPositionColor(left, floorColor);
                beam[index++] = new VertexPositionColor(right, floorColor);
            }

            Face(farLeft, farRight);
            Face(farRight, nearRight);
            Face(nearRight, nearLeft);
            Face(nearLeft, farLeft);
        }

        device.DrawUserPrimitives(PrimitiveType.TriangleList, beam, 0, index / 3);
    }

    private void DrawScan(double elapsed)
    {
        float cycle = (float)(elapsed % 6.2 / 6.2);
        const float active = 0.69f;
        if (cycle >= active)
            return;

        float v = cycle / active;
        int index = 0;
        var lift = new Vector3(0f, 0.004f, 0f);
        var bright = new Color(97, 227, 250, 133);
        var dim = new Color(44, 168, 204, 61);
        float trailing = Math.Max(0f, v - 0.013f);
        for (int x = 0; x < Columns; x++)
        {
            float left = x / (float)Columns;
            float right = (x + 1f) / Columns;
            scan[index++] = new VertexPositionColor(Position(left, v) + lift, bright);
            scan[index++] = new VertexPositionColor(Position(right, v) + lift, bright);
            scan[index++] = new VertexPositionColor(Position(left, trailing) + lift, dim);
            scan[index++] = new VertexPositionColor(Position(right, trailing) + lift, dim);
        }

        device.DrawUserPrimitives(PrimitiveType.LineList, scan, 0, index / 2);
    }

    private void DrawContacts(Matrix view, double elapsed, float opacity)
    {
        int index = 0;
        var right = new Vector3(view.M11, view.M21, view.M31);
        var up = new Vector3(view.M12, view.M22, view.M32);
        for (int side = 0; side < 2; side++)
        {
            float direction = side == 0 ? -1f : 1f;
            Color signal = side == 0 ? new Color(72, 143, 255) : new Color(255, 76, 87);
            for (int contact = 0; contact < ContactsPerSide; contact++)
            {
                int rank = contact % 4;
                float lane = contact < 4 ? 0.35f : 0.68f;
                double phase = (contact < 4 ? 1.00 : 0.88) * elapsed + rank * 0.64 + side * 1.63;
                float closing = 0.5f + 0.5f * (float)Math.Sin(phase);
                float v = lane + (rank - 1.5f) * 0.034f + 0.018f * (float)Math.Sin(phase * 1.33 + contact);
                float u = River(lane) + direction * (0.107f - 0.074f * closing + 0.010f * (rank % 2));
                float pulse = 0.84f + 0.16f * (float)Math.Sin(phase * 3.5);
                Vector3 position = Position(u, v) + new Vector3(0f, 0.015f, 0f);
                AddContactDisc(ref index, position, right, up, 0.018f, signal * (0.42f * opacity), Color.Transparent);
                Color center = Color.Lerp(signal, Color.White, 0.24f);
                AddContactDisc(ref index, position, right, up, 0.0072f, center * (pulse * opacity), signal * (0.72f * opacity));
            }
        }

        device.BlendState = BlendState.AlphaBlend;
        device.DrawUserPrimitives(PrimitiveType.TriangleList, contacts, 0, index / 3);
    }

    private void AddContactDisc(ref int index, Vector3 center, Vector3 right, Vector3 up, float radius, Color inside, Color outside)
    {
        Vector3 OnRim(int step)
        {
            Vector2 point = ContactRing[step % ContactRing.Length];
            return center + (right * point.X + up * point.Y) * radius;
        }

        for (int step = 0; step < ContactRing.Length; step++)
        {
            contacts[index++] = new VertexPositionColor(center, inside);
            contacts[index++] = new VertexPositionColor(OnRim(step), outside);
            contacts[index++] = new VertexPositionColor(OnRim(step + 1), outside);
        }
    }

    public void Dispose() => effect.Dispose();
}
