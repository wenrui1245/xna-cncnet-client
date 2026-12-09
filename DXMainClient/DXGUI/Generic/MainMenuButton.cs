using System;
using System.IO;
using ClientGUI;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Rampastring.XNAUI;
using Image = SixLabors.ImageSharp.Image;

namespace DTAClient.DXGUI.Generic;

/// <summary>A main menu button with the optional War of Dawn terminal style.</summary>
internal sealed class MainMenuButton(WindowManager windowManager) : XNAClientButton(windowManager)
{
    private const float SweepPeriod = 1.85f;
    private const float TrailLength = 48f;
    private const int TrailSlices = 8;

    // The outline follows the clipped corners of the bundled 240 × 40 button textures.
    private static readonly Vector2[] Outline =
    [
        new(11.5f, 1.5f), new(238f, 1.5f), new(238f, 29f),
        new(228f, 39f), new(1.5f, 39f), new(1.5f, 11.5f), new(11.5f, 1.5f)
    ];

    private Vector2[] outlinePoints;
    private float[] outlineDistances;
    private bool mouseOver;
    private float phase;
    private float glow;
    private CommandRoomMenuArt roomArt;
    private string hologramTitle;
    private string hologramSubtitle;
    private bool isExitDoor;

    public void UseCommandRoomArt(CommandRoomMenuArt art, string title = null, string subtitle = null)
    {
        roomArt = art;
        hologramTitle = title;
        hologramSubtitle = subtitle;
    }

    public void UseCommandRoomDoorArt(CommandRoomMenuArt art)
    {
        roomArt = art;
        isExitDoor = true;
    }

    public void ApplyTerminalStyle(bool primary)
    {
        string stem = primary ? "primary" : "button";
        IdleTexture = LoadTerminalTexture(stem + ".png");
        HoverTexture = LoadTerminalTexture(stem + "-hover.png");
        outlinePoints = new Vector2[Outline.Length];
        outlineDistances = new float[Outline.Length];
        UpdateOutline();
    }

    internal static Texture2D LoadTerminalTexture(string fileName)
    {
        using Stream stream = typeof(MainMenuButton).Assembly.GetManifestResourceStream("DTAClient.MainMenuAssets." + fileName)
            ?? throw new InvalidOperationException("Missing War of Dawn main menu texture: " + fileName);
        using var image = Image.Load(stream);
        return AssetLoader.TextureFromImage(image);
    }

    public override void OnMouseEnter()
    {
        base.OnMouseEnter();
        mouseOver = true;
    }

    public override void OnMouseLeave()
    {
        base.OnMouseLeave();
        mouseOver = false;
    }

    public override void Update(GameTime gameTime)
    {
        base.Update(gameTime);
        if (outlinePoints == null && roomArt == null)
            return;

        float seconds = (float)gameTime.ElapsedGameTime.TotalSeconds;
        bool hovering = Visible && mouseOver && IsDirectlyActive && Enabled && AllowClick && !Cursor.LeftDown;
        glow = MathHelper.Clamp(glow + seconds * (hovering ? 10f : -7f), 0f, 1f);

        if (glow > 0f)
            phase = (phase + seconds / SweepPeriod) % 1f;
        else
            phase = 0f;
    }

    protected override void OnClientRectangleUpdated()
    {
        base.OnClientRectangleUpdated();
        if (outlinePoints != null)
            UpdateOutline();
    }

    private void UpdateOutline()
    {
        var scale = new Vector2(Width / 240f, Height / 40f);
        for (int i = 0; i < Outline.Length; i++)
        {
            outlinePoints[i] = Outline[i] * scale;
            if (i > 0)
                outlineDistances[i] = outlineDistances[i - 1] + Vector2.Distance(outlinePoints[i - 1], outlinePoints[i]);
        }
    }

    public override void Draw(GameTime gameTime)
    {
        if (roomArt != null)
        {
            float opacity = Enabled && AllowClick ? Alpha : Alpha * 0.55f;
            if (isExitDoor)
                roomArt.DrawExitDoorLight(RenderRectangle(), glow * opacity);
            else if (hologramTitle != null)
                roomArt.DrawButton(RenderRectangle(), hologramTitle, hologramSubtitle, glow, phase, opacity);
            else
                roomArt.DrawTrophy(RenderRectangle(), glow, opacity);

            return;
        }

        base.Draw(gameTime);
        if (glow <= 0f || !Enabled || !AllowClick || Parent?.Enabled == false)
            return;

        float perimeter = outlineDistances[outlineDistances.Length - 1];
        if (perimeter <= 0f)
            return;

        DrawTrail(phase * perimeter, perimeter, glow * Alpha);
        DrawTrail((phase + 0.5f) * perimeter, perimeter, glow * Alpha * 0.8f);
    }

    private void DrawTrail(float head, float perimeter, float opacity)
    {
        float sliceLength = Math.Min(TrailLength, perimeter * 0.18f) / TrailSlices;
        for (int i = 0; i < TrailSlices; i++)
        {
            float level = (i + 1f) / TrailSlices;
            float brightness = level * level * opacity;
            float start = head - (TrailSlices - i) * sliceLength;
            DrawOutlineSlice(start, sliceLength, perimeter, brightness);
        }
    }

    private void DrawOutlineSlice(float start, float length, float perimeter, float brightness)
    {
        float position = (start + perimeter) % perimeter;
        int edge = 0;
        while (edge < outlineDistances.Length - 2 && outlineDistances[edge + 1] <= position)
            edge++;

        while (length > 0.001f)
        {
            float edgeStart = outlineDistances[edge];
            float edgeEnd = outlineDistances[edge + 1];
            float segment = Math.Min(length, edgeEnd - position);
            if (segment > 0f)
            {
                float span = edgeEnd - edgeStart;
                Vector2 a = Vector2.Lerp(outlinePoints[edge], outlinePoints[edge + 1], (position - edgeStart) / span);
                Vector2 b = Vector2.Lerp(outlinePoints[edge], outlinePoints[edge + 1], (position + segment - edgeStart) / span);
                DrawLine(a, b, new Color(72, 201, 255) * (brightness * 0.24f), 5);
                DrawLine(a, b, new Color(167, 232, 255) * brightness, 2);
            }

            length -= segment;
            edge = (edge + 1) % (outlinePoints.Length - 1);
            position = outlineDistances[edge];
        }
    }
}
