using System;

using DTAClient.DXGUI.Campaign;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Rampastring.XNAUI;
using Rampastring.XNAUI.XNAControls;

namespace DTAClient.DXGUI.Generic;

/// <summary>Turns the instrument screen into a preview and direct entrance to the campaign.</summary>
internal sealed class CommandRoomCampaignButton : XNAButton
{
    private const float ZoomDuration = 0.48f;
    private static readonly Color Cyan = new(123, 240, 249);

    private readonly CampaignTagSelector campaigns;
    private RenderTarget2D preview;
    private float hover;
    private float zoomElapsed = -1f;
    private bool menuInputEnabled;
    private bool returning;

    public CommandRoomCampaignButton(WindowManager windowManager, CampaignTagSelector campaigns) : base(windowManager)
    {
        this.campaigns = campaigns;
        AdaptiveText = false;
        DrawOrder = int.MaxValue;
        HoverSoundEffect = new EnhancedSoundEffect("MainMenu/button.wav");
        LeftClick += (_, _) => BeginZoom();
    }

    private void BeginZoom()
    {
        if (zoomElapsed >= 0f || campaigns.MissionSelector is not { CanPreviewInCommandRoom: true } || campaigns.IsOpen)
            return;

        StartZoom(false);
    }

    private void StartZoom(bool shrink)
    {
        returning = shrink;
        zoomElapsed = 0f;
        menuInputEnabled = Parent.InputEnabled;
        Parent.InputEnabled = false;
    }

    public override void Update(GameTime gameTime)
    {
        base.Update(gameTime);

        float elapsed = (float)gameTime.ElapsedGameTime.TotalSeconds;
        if (zoomElapsed >= 0f)
        {
            zoomElapsed += elapsed;
            if (zoomElapsed >= ZoomDuration)
            {
                Parent.InputEnabled = menuInputEnabled;
                zoomElapsed = -1f;
                if (returning)
                {
                    hover = 1f;
                }
                else
                {
                    CancelPreview();
                    if (!campaigns.IsOpen)
                        campaigns.MissionSelector.OpenFromCommandRoom(() => StartZoom(true));
                }
            }
            return;
        }

        bool showPreview = IsDirectlyActive && campaigns.MissionSelector is { CanPreviewInCommandRoom: true } && !campaigns.IsOpen;
        hover = MathHelper.Clamp(hover + elapsed * (showPreview ? 7f : -8f), 0f, 1f);
        if (hover <= 0f)
            ReleasePreview();
    }

    public override void Draw(GameTime gameTime)
    {
        bool zooming = zoomElapsed >= 0f;
        if ((!zooming && hover <= 0f) || campaigns.MissionSelector is not { CanPreviewInCommandRoom: true } window)
            return;

        if (preview == null || preview.Width != window.Width || preview.Height != window.Height)
        {
            ReleasePreview();
            preview = new RenderTarget2D(WindowManager.GraphicsDevice, window.Width, window.Height, false,
                SurfaceFormat.Color, DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
            window.RenderCommandRoomPreview(gameTime, preview);
        }

        Rectangle screen = RenderRectangle();
        Rectangle miniature = FitPreview(screen);
        float reveal = MathHelper.SmoothStep(0f, 1f, hover);
        Rectangle destination = miniature;
        float previewOpacity = reveal;

        if (zooming)
        {
            float progress = MathHelper.SmoothStep(0f, 1f, MathHelper.Clamp(zoomElapsed / ZoomDuration, 0f, 1f));
            if (returning)
                progress = 1f - progress;
            destination = Interpolate(miniature, window.GetWindowRectangle(), progress);
            var viewport = new Rectangle(0, 0, WindowManager.RenderResolutionX, WindowManager.RenderResolutionY);
            Renderer.FillRectangle(viewport, Color.Black * (progress * (128f / 255f)));
            previewOpacity = 1f;
        }
        else
        {
            Renderer.FillRectangle(screen, new Color(5, 20, 29) * (0.97f * reveal));
            Renderer.DrawRectangle(screen, Cyan * (0.82f * reveal));
        }

        Renderer.PushSettings(new SpriteBatchSettings(SpriteSortMode.Deferred, BlendState.AlphaBlend,
            SamplerState.LinearClamp, null, null, null));
        Renderer.DrawTexture(preview, destination, Color.White * previewOpacity);
        Renderer.PopSettings();
    }

    private Rectangle FitPreview(Rectangle screen)
    {
        float scale = Math.Min((screen.Width - 8f) / preview.Width, (screen.Height - 8f) / preview.Height);
        int width = Math.Max(1, (int)Math.Round(preview.Width * scale));
        int height = Math.Max(1, (int)Math.Round(preview.Height * scale));
        return new Rectangle(screen.Center.X - width / 2, screen.Center.Y - height / 2, width, height);
    }

    private static Rectangle Interpolate(Rectangle from, Rectangle to, float amount) => new(
        (int)Math.Round(MathHelper.Lerp(from.X, to.X, amount)),
        (int)Math.Round(MathHelper.Lerp(from.Y, to.Y, amount)),
        (int)Math.Round(MathHelper.Lerp(from.Width, to.Width, amount)),
        (int)Math.Round(MathHelper.Lerp(from.Height, to.Height, amount)));

    public void CancelPreview()
    {
        if (zoomElapsed >= 0f)
            Parent.InputEnabled = menuInputEnabled;

        zoomElapsed = -1f;
        hover = 0f;
        ReleasePreview();
    }

    private void ReleasePreview()
    {
        preview?.Dispose();
        preview = null;
    }

    public override void Kill()
    {
        CancelPreview();
        base.Kill();
    }
}
