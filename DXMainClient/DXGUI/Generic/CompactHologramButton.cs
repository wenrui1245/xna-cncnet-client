using System;

using ClientCore;
using ClientGUI;
using Microsoft.Xna.Framework;
using Rampastring.XNAUI;

namespace DTAClient.DXGUI.Generic;

/// <summary>A compact, single-label version of the open-rail hologram style.</summary>
internal static class CompactHologramButton
{
    private static readonly Color Cyan = new(95, 222, 241);
    private static readonly Color HoverCyan = new(159, 242, 254);
    private static readonly Vector2[] Rail = [new(0.01f, 0.44f), new(0.09f, 0.11f), new(0.29f, 0.11f),
        new(0.325f, 0.18f), new(0.86f, 0.18f)];

    private const float SweepSeconds = 0.63f;
    internal const float SweepPeriod = 1.45f;
    internal static bool UseForCurrentTheme => string.Equals(ClientConfiguration.Instance.LocalGame, "WOD", StringComparison.OrdinalIgnoreCase) &&
        string.Equals(UserINISettings.Instance.ClientTheme.Value, "Defaults Theme", StringComparison.OrdinalIgnoreCase);

    public static XNAClientButton Create(WindowManager windowManager)
    {
        var button = new XNAClientButton(windowManager);
        ApplyTo(button);
        return button;
    }

    public static void ApplyTo(params XNAClientButton[] buttons)
    {
        if (!UseForCurrentTheme)
            return;

        foreach (var button in buttons)
        {
            if (button == null)
                continue;

            float hover = 0f;
            float sweep = SweepPeriod;
            button.DrawStyle = (control, time) =>
            {
                if (string.IsNullOrEmpty(control.Text))
                    return false;

                bool available = control.Enabled && control.AllowClick;
                bool highlighted = available && control.IsDirectlyActive;
                float elapsed = (float)time.ElapsedGameTime.TotalSeconds;
                hover = MathHelper.Clamp(hover + elapsed * (highlighted ? 9f : -7f), 0f, 1f);
                sweep = highlighted ? (sweep + elapsed) % SweepPeriod : SweepPeriod;

                float alpha = control.Alpha;
                Color text = available ? CaptionColor(hover) : control.TextColorDisabled;
                DrawSkin(control.RenderRectangle(), control.Text, control.FontIndex, text * alpha, hover,
                    available ? sweep : SweepPeriod, alpha * (available ? 1f : 0.45f));
                return true;
            };
        }
    }

    internal static Color CaptionColor(float highlight) => Color.Lerp(new Color(204, 235, 242), Color.White, highlight);

    internal static void DrawSkin(Rectangle bounds, string text, int font, Color textColor, float highlight, float sweepTime, float opacity)
    {
        Color railColor = Color.Lerp(Cyan, HoverCyan, highlight) * (opacity * MathHelper.Lerp(0.62f, 1f, highlight));

        Renderer.FillRectangle(new Rectangle(bounds.X + 2, bounds.Y + 2, Math.Max(1, bounds.Width - 4), Math.Max(1, bounds.Height - 4)),
            Color.Lerp(new Color(6, 24, 36), new Color(10, 56, 74), highlight) * opacity);
        DrawRails(bounds, railColor, highlight);

        if (highlight > 0f && sweepTime < SweepSeconds)
            DrawSweep(bounds, sweepTime, highlight * opacity);

        Vector2 size = Renderer.GetTextDimensions(text, font);
        float scale = Math.Min(1f, Math.Min(Math.Max(1f, bounds.Width - 16f) / Math.Max(1f, size.X),
            Math.Max(1f, bounds.Height - 4f) / Math.Max(1f, size.Y)));
        var center = new Vector2(bounds.Center.X, bounds.Center.Y);
        Renderer.DrawStringWithShadow(text, font, center - size * (scale * 0.5f), textColor, scale);
    }

    private static void DrawRails(Rectangle bounds, Color color, float highlight)
    {
        var size = new Vector2(bounds.Width - 1, bounds.Height - 1);
        var origin = new Vector2(bounds.X, bounds.Y);
        for (int side = 0; side < 2; side++)
        {
            Vector2 Transform(Vector2 p) => origin + (side == 0 ? p : Vector2.One - p) * size;

            for (int i = 1; i < Rail.Length; i++)
            {
                Vector2 start = Transform(Rail[i - 1]);
                Vector2 end = Transform(Rail[i]);
                if (highlight > 0f)
                    Renderer.DrawLine(start, end, color * (0.28f * highlight), 3);

                Renderer.DrawLine(start, end, color);
            }

            Renderer.DrawLine(Transform(new Vector2(0.105f, 0.336f)), Transform(new Vector2(0.145f, 0.228f)), color * 0.72f);
        }
    }

    private static void DrawSweep(Rectangle bounds, float sweepTime, float opacity)
    {
        int height = Math.Max(1, bounds.Height - 5);
        float x = MathHelper.Lerp(bounds.Left - height * 0.65f, bounds.Right, sweepTime / SweepSeconds);
        float startY = Math.Max(0f, (bounds.Left + 2 - x) / 0.65f);
        float endY = Math.Min(height, (bounds.Right - 2 - x) / 0.65f);
        if (endY <= startY)
            return;

        var start = new Vector2(x + 0.65f * startY, bounds.Bottom - 3 - startY);
        var end = new Vector2(x + 0.65f * endY, bounds.Bottom - 3 - endY);
        Renderer.DrawLine(start, end, HoverCyan * (opacity * 0.32f), 3);
        Renderer.DrawLine(start, end, Color.White * (opacity * 0.84f));
    }
}
