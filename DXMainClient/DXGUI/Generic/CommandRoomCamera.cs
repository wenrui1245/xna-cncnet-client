using System;

using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Rampastring.XNAUI;

namespace DTAClient.DXGUI.Generic;

/// <summary>Moves a perspective camera over the command table in the painted room.</summary>
internal sealed class CommandRoomCamera : IDisposable
{
    public const int ArtWidth = 1920;
    public const int ArtHeight = 1080;
    private const float FocalLength = 875f;
    private const float StandingHeight = 1.45f;
    private const float LeaningHeight = 1.27f;
    private const float BackWallDepth = 3.5f;
    private const float SideWallHalfWidth = 2.36f;
    private const int MeshColumns = 48;
    private const int MeshRows = 48;

    // Calibrate the initial camera to the tabletop's vanishing point in the painted image.
    private const float FarTableEdge = 467f;
    private const float NearTableEdge = 858f;
    private const float FarTableWidth = 960f;
    private const float NearTableWidth = 1518f;
    private const float VanishingY = FarTableEdge - FarTableWidth * (NearTableEdge - FarTableEdge) / (NearTableWidth - FarTableWidth);
    private static readonly float StandingPitch = (float)Math.Atan2(ArtHeight * 0.5f - VanishingY, FocalLength);
    private static readonly float StandingSin = (float)Math.Sin(StandingPitch);
    private static readonly float StandingCos = (float)Math.Cos(StandingPitch);
    private static readonly float StandingTarget = -StandingHeight * StandingCos / StandingSin;
    private static readonly float TableCenter = (TraceArt(ArtWidth * 0.5f, FarTableEdge).Z + TraceArt(ArtWidth * 0.5f, NearTableEdge).Z) * 0.5f;
    private static readonly Matrix Projection = Matrix.CreatePerspectiveFieldOfView(
        2f * (float)Math.Atan(ArtHeight * 0.5f / FocalLength), ArtWidth / (float)ArtHeight, 0.08f, 25f);

    private readonly GraphicsDevice device;
    private readonly BasicEffect effect;
    private readonly VertexPositionTexture[] vertices = new VertexPositionTexture[(MeshColumns + 1) * (MeshRows + 1)];
    private readonly short[] indices = new short[MeshColumns * MeshRows * 6];

    public CommandRoomCamera(GraphicsDevice device)
    {
        this.device = device;
        effect = new BasicEffect(device) { TextureEnabled = true, Projection = Projection };

        int index = 0;
        for (int y = 0; y <= MeshRows; y++)
        {
            float v = y / (float)MeshRows;
            for (int x = 0; x <= MeshColumns; x++)
            {
                float u = x / (float)MeshColumns;
                int vertex = y * (MeshColumns + 1) + x;
                vertices[vertex] = new VertexPositionTexture(TraceArt(u * ArtWidth, v * ArtHeight), new Vector2(u, v));

                if (x < MeshColumns && y < MeshRows)
                {
                    short topLeft = (short)vertex;
                    short bottomLeft = (short)(vertex + MeshColumns + 1);
                    indices[index++] = topLeft;
                    indices[index++] = (short)(topLeft + 1);
                    indices[index++] = bottomLeft;
                    indices[index++] = (short)(topLeft + 1);
                    indices[index++] = (short)(bottomLeft + 1);
                    indices[index++] = bottomLeft;
                }
            }
        }
    }

    private static Vector3 ArtRay(float x, float y)
    {
        float horizontal = (x - ArtWidth * 0.5f) / FocalLength;
        float vertical = (ArtHeight * 0.5f - y) / FocalLength;
        return new Vector3(horizontal, vertical * StandingCos - StandingSin, -StandingCos - vertical * StandingSin);
    }

    public static Vector3 TablePoint(float y, float x = ArtWidth * 0.5f)
    {
        Vector3 ray = ArtRay(x, y);
        return new Vector3(0f, StandingHeight, 0f) + ray * (-StandingHeight / ray.Y);
    }

    public static Vector3 ProjectorPoint(float x, float y, float distance)
    {
        Vector3 ray = ArtRay(x, y);
        return new Vector3(0f, StandingHeight, 0f) + ray * (-distance / ray.Z);
    }

    private static Vector3 TraceArt(float x, float y)
    {
        Vector3 ray = ArtRay(x, y);
        float wall = Math.Min(-BackWallDepth / ray.Z, SideWallHalfWidth / Math.Max(0.001f, Math.Abs(ray.X)));
        float depth = Math.Min(-StandingHeight / ray.Y, wall);
        // Keep the painted tabletop, rim and room in one continuous projection.
        return new Vector3(0f, StandingHeight, 0f) + ray * depth;
    }

    private static Matrix View(float progress)
    {
        float height = MathHelper.Lerp(StandingHeight, LeaningHeight, progress);
        var eye = new Vector3(0f, height, TableCenter * progress);
        var target = new Vector3(0f, 0f, MathHelper.Lerp(StandingTarget, TableCenter, progress));
        // Derive camera up from its right axis so the final straight-down view has no roll.
        var up = Vector3.Normalize(Vector3.Cross(Vector3.Right, target - eye));
        return Matrix.CreateLookAt(eye, target, up);
    }

    public static Rectangle ProjectArt(Rectangle rectangle, Rectangle fittedCanvas, float progress)
    {
        var viewport = new Viewport(fittedCanvas.X, fittedCanvas.Y, fittedCanvas.Width, fittedCanvas.Height);
        Matrix view = View(progress);
        Vector3 topLeft = viewport.Project(TraceArt(rectangle.Left, rectangle.Top), Projection, view, Matrix.Identity);
        Vector3 topRight = viewport.Project(TraceArt(rectangle.Right, rectangle.Top), Projection, view, Matrix.Identity);
        Vector3 bottomLeft = viewport.Project(TraceArt(rectangle.Left, rectangle.Bottom), Projection, view, Matrix.Identity);
        Vector3 bottomRight = viewport.Project(TraceArt(rectangle.Right, rectangle.Bottom), Projection, view, Matrix.Identity);

        int left = (int)Math.Round(Math.Min(topLeft.X, bottomLeft.X));
        int top = (int)Math.Round(Math.Min(topLeft.Y, bottomLeft.Y));
        int right = (int)Math.Round(Math.Max(topRight.X, bottomRight.X));
        int bottom = (int)Math.Round(Math.Max(topRight.Y, bottomRight.Y));
        return new Rectangle(left, top, Math.Max(1, right - left), Math.Max(1, bottom - top));
    }

    public void Draw(Texture2D room, float progress, CommandRoomTerrain terrain, double elapsed)
    {
        Renderer.EndDraw();
        try
        {
            Matrix view = View(progress);
            effect.View = view;
            effect.Texture = room;
            device.BlendState = BlendState.Opaque;
            device.DepthStencilState = DepthStencilState.Default;
            device.RasterizerState = RasterizerState.CullNone;
            foreach (EffectPass pass in effect.CurrentTechnique.Passes)
            {
                pass.Apply();
                device.SamplerStates[0] = SamplerState.LinearClamp;
                device.DrawUserIndexedPrimitives(PrimitiveType.TriangleList, vertices, 0, vertices.Length, indices, 0, indices.Length / 3);
            }

            terrain.Draw(view, Projection, elapsed);
        }
        finally
        {
            Renderer.BeginDraw();
        }
    }

    public void Dispose() => effect.Dispose();
}
