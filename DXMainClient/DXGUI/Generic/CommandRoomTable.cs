using System;

using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Rampastring.XNAUI;

namespace DTAClient.DXGUI.Generic;

/// <summary>Reprojects the painted tabletop as the camera pitches down over it.</summary>
internal sealed class CommandRoomTable : IDisposable
{
    private const int MeshSteps = 24;
    private static readonly Vector2 FarLeft = new(475, 467);
    private static readonly Vector2 FarRight = new(1435, 467);
    private static readonly Vector2 NearLeft = new(203, 858);
    private static readonly Vector2 NearRight = new(1721, 858);
    internal static readonly Rectangle OverheadBounds = new(58, 59, 1804, 956);

    private readonly GraphicsDevice device;
    private readonly BasicEffect effect;
    private readonly VertexPositionColorTexture[] vertices = new VertexPositionColorTexture[(MeshSteps + 1) * (MeshSteps + 1)];
    private readonly short[] indices = new short[MeshSteps * MeshSteps * 6];

    public CommandRoomTable(GraphicsDevice device, Texture2D room)
    {
        this.device = device;
        effect = new BasicEffect(device) { TextureEnabled = true, VertexColorEnabled = true, Texture = room };

        int index = 0;
        for (int y = 0; y <= MeshSteps; y++)
        {
            for (int x = 0; x <= MeshSteps; x++)
            {
                int vertex = y * (MeshSteps + 1) + x;
                Vector2 source = ProjectPoint(FarLeft, FarRight, NearLeft, NearRight, x / (float)MeshSteps, y / (float)MeshSteps);
                vertices[vertex].TextureCoordinate = source / new Vector2(room.Width, room.Height);

                if (x < MeshSteps && y < MeshSteps)
                {
                    short a = (short)vertex;
                    short b = (short)(vertex + 1);
                    short c = (short)(vertex + MeshSteps + 1);
                    short d = (short)(c + 1);
                    indices[index++] = a;
                    indices[index++] = b;
                    indices[index++] = c;
                    indices[index++] = b;
                    indices[index++] = d;
                    indices[index++] = c;
                }
            }
        }
    }

    public void Draw(Vector2 roomOrigin, float roomScale, Rectangle overhead, float pitch)
    {
        var farLeft = Vector2.Lerp(roomOrigin + FarLeft * roomScale, new Vector2(overhead.Left, overhead.Top), pitch);
        var farRight = Vector2.Lerp(roomOrigin + FarRight * roomScale, new Vector2(overhead.Right, overhead.Top), pitch);
        var nearLeft = Vector2.Lerp(roomOrigin + NearLeft * roomScale, new Vector2(overhead.Left, overhead.Bottom), pitch);
        var nearRight = Vector2.Lerp(roomOrigin + NearRight * roomScale, new Vector2(overhead.Right, overhead.Bottom), pitch);
        float opacity = MathHelper.SmoothStep(0f, 1f, Math.Min(1f, pitch * 8f));
        Color lighting = Color.Lerp(Color.White, new Color(135, 184, 197), pitch) * opacity;
        float feather = 1f - MathHelper.SmoothStep(0f, 1f, Math.Max(0f, (pitch - 0.55f) / 0.45f));

        int index = 0;
        for (int y = 0; y <= MeshSteps; y++)
        {
            float v = y / (float)MeshSteps;
            for (int x = 0; x <= MeshSteps; x++)
            {
                float u = x / (float)MeshSteps;
                Vector2 location = ProjectPoint(farLeft, farRight, nearLeft, nearRight, u, v);
                float fromEdge = Math.Min(Math.Min(u, 1f - u), Math.Min(v, 1f - v));
                float edgeOpacity = MathHelper.SmoothStep(0f, 1f, Math.Min(1f, fromEdge * 12f));
                vertices[index].Position = new Vector3(location, 0f);
                vertices[index++].Color = lighting * MathHelper.Lerp(1f, edgeOpacity, feather);
            }
        }

        Renderer.EndDraw();
        try
        {
            var viewport = device.Viewport;
            effect.Projection = Matrix.CreateOrthographicOffCenter(0, viewport.Width, viewport.Height, 0, 0, 1);
            device.BlendState = BlendState.AlphaBlend;
            device.DepthStencilState = DepthStencilState.None;
            device.RasterizerState = RasterizerState.CullNone;
            foreach (EffectPass pass in effect.CurrentTechnique.Passes)
            {
                pass.Apply();
                device.SamplerStates[0] = SamplerState.LinearClamp;
                device.DrawUserIndexedPrimitives(PrimitiveType.TriangleList, vertices, 0, vertices.Length, indices, 0, indices.Length / 3);
            }
        }
        finally
        {
            Renderer.BeginDraw();
        }
    }

    // Map a unit square to a trapezoid with horizontal ends, keeping the perspective across its depth.
    private static Vector2 ProjectPoint(Vector2 farLeft, Vector2 farRight, Vector2 nearLeft, Vector2 nearRight, float u, float v)
    {
        float farWidth = farRight.X - farLeft.X;
        float nearWidth = nearRight.X - nearLeft.X;
        float depth = v * farWidth / MathHelper.Lerp(nearWidth, farWidth, v);
        return Vector2.Lerp(Vector2.Lerp(farLeft, farRight, u), Vector2.Lerp(nearLeft, nearRight, u), depth);
    }

    public void Dispose() => effect.Dispose();
}
