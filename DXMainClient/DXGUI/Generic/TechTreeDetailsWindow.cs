#nullable enable

using System;
using System.Globalization;

using ClientCore.Extensions;
using ClientGUI;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Rampastring.XNAUI;
using Rampastring.XNAUI.XNAControls;

namespace DTAClient.DXGUI.Generic;

internal sealed class TechTreeDetailsWindow : XNAWindow
{
    private const int Margin = 14;
    private const int HeaderBottom = 86;
    private static readonly Color TooltipText = new(131, 232, 237);
    private readonly TechTreeObject item;
    private readonly int language;
    private readonly Texture2D icons;
    private readonly Point openedFrom;
    private RenderTarget2D? motionSurface;
    private readonly string cost = "";
    private readonly string buildTime = "";
    private readonly string? power;

    public TechTreeDetailsWindow(WindowManager manager, TechTreeObject item, int language, Texture2D icons,
        Point openedFrom) : base(manager)
    {
        this.item = item;
        this.language = language;
        this.icons = icons;
        this.openedFrom = openedFrom;
        if (item.Production is { } stats)
        {
            cost = (stats.Cost < 0 ? "+$" : "$") + Math.Abs((long)stats.Cost).ToString(CultureInfo.InvariantCulture);
            int seconds = stats.BuildFrames / 15;
            buildTime = FormattableString.Invariant($"{seconds / 60:00}:{seconds % 60:00}");
            if (stats.Power != 0)
                power = stats.Power.ToString("+0;-0", CultureInfo.InvariantCulture);
        }
    }

    protected override bool LockInputDuringOpening => true;

    private int HeaderTextX => item.Icon < 0 ? Margin : Margin + TechTreePackage.IconWidth + 14;

    public override void Initialize()
    {
        Name = nameof(TechTreeDetailsWindow);
        ClientRectangle = new Rectangle(0, 0, Math.Min(620, WindowManager.RenderResolutionX - 32),
            Math.Min(456, WindowManager.RenderResolutionY - 36));
        BackgroundTexture = AssetLoader.CreateTexture(new Color(8, 19, 26), 1, 1);
        PanelBackgroundDrawMode = PanelBackgroundImageDrawMode.STRETCHED;

        var heading = new XNALabel(WindowManager)
        {
            Name = "lblTechTreeDetailsName",
            FontIndex = 1,
            Text = Renderer.GetStringWithLimitedWidth(item.Names[language], 1, Width - HeaderTextX - Margin),
            TextColor = TooltipText,
            ClientRectangle = new Rectangle(HeaderTextX, 21, 0, 0)
        };
        AddChild(heading);

        var scroll = new DetailsScrollPanel(WindowManager)
        {
            Name = "techTreeDetailsScroll",
            ClientRectangle = new Rectangle(Margin, HeaderBottom + 7, Width - Margin * 2, Height - HeaderBottom - 52),
            AllowScroll = (false, true)
        };
        AddChild(scroll);
        scroll.SetText(GameDescription());

        var back = new XNAClientButton(WindowManager)
        {
            Name = "btnTechTreeDetailsBack",
            Text = "Back".L10N("Client:TechTree:Back"),
            IdleTexture = AssetLoader.LoadTextureUncached("133pxbtn.png"),
            HoverTexture = AssetLoader.LoadTextureUncached("133pxbtn_c.png"),
            ClientRectangle = new Rectangle((Width - UIDesignConstants.BUTTON_WIDTH_133) / 2,
                Height - 33, UIDesignConstants.BUTTON_WIDTH_133, UIDesignConstants.BUTTON_HEIGHT)
        };
        back.LeftClick += (_, _) => Close();
        AddChild(back);

        base.Initialize();
        CenterOnParent();
        Point center = GetWindowRectangle().Center;
        var direction = new Vector2(openedFrom.X - center.X, openedFrom.Y - center.Y);
        UseWindowMotion(Vector2.Clamp(direction * 0.10f, new Vector2(-13), new Vector2(13)), 160f, 140f);
        StartOpeningMotion();
    }

    public override void Draw(GameTime gameTime)
    {
        if (MotionProgress >= 1f)
        {
            DrawContents(gameTime);
            return;
        }

        var viewport = WindowManager.GraphicsDevice.Viewport;
        if (motionSurface == null || motionSurface.Width != viewport.Width || motionSurface.Height != viewport.Height)
        {
            motionSurface?.Dispose();
            motionSurface = new RenderTarget2D(WindowManager.GraphicsDevice, viewport.Width, viewport.Height,
                false, SurfaceFormat.Color, DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
        }

        Renderer.PushRenderTarget(motionSurface);
        try
        {
            WindowManager.GraphicsDevice.Clear(Color.Transparent);
            DrawContents(gameTime);
        }
        finally
        {
            Renderer.PopRenderTarget();
        }

        Rectangle source = RenderRectangle();
        float scale = MathHelper.Lerp(0.97f, 1f, MotionProgress);
        int width = (int)Math.Round(source.Width * scale);
        int height = (int)Math.Round(source.Height * scale);
        var destination = new Rectangle(source.X + (source.Width - width) / 2,
            source.Y + (source.Height - height) / 2, width, height);
        var settings = Renderer.GetCurrentSettings();
        Renderer.PushSettings(new SpriteBatchSettings(settings.SpriteSortMode, settings.BlendState, SamplerState.LinearClamp,
            settings.DepthStencilState, settings.RasterizerState, settings.Effect));
        try
        {
            Renderer.DrawTexture(motionSurface, source, destination, Color.White);
        }
        finally
        {
            Renderer.PopSettings();
        }
    }

    private void DrawContents(GameTime gameTime)
    {
        base.Draw(gameTime);
        FillRectangle(new Rectangle(Margin, HeaderBottom, Width - Margin * 2, 1), TooltipText * 0.32f);
        if (item.Icon >= 0)
        {
            int slot = item.Icon;
            const int width = TechTreePackage.IconWidth;
            const int height = TechTreePackage.IconHeight;
            var bounds = new Rectangle(Margin, 13, width, height);
            var source = new Rectangle(slot % TechTreePackage.IconColumns * width,
                slot / TechTreePackage.IconColumns * height, width, height);
            DrawTexture(icons, source, bounds, Color.White);
            DrawRectangle(bounds, TooltipText * 0.45f);
        }

        if (item.Production != null)
            DrawProductionStats();
    }

    private void DrawProductionStats()
    {
        const int y = 49;
        const int gap = 14;
        int x = HeaderTextX;
        DrawStringWithShadow(cost, 0, new Vector2(x, y), TooltipText);
        x += (int)Math.Ceiling(Renderer.GetTextDimensions(cost, 0).X) + gap;

        Vector2 clockCenter = new(x + 5, y + 8);
        Point origin = GetRenderPoint();
        Renderer.DrawCircle(new Vector2(origin.X, origin.Y) + clockCenter, 4.5f, TooltipText, 12);
        DrawLine(clockCenter - new Vector2(0, 3), clockCenter, TooltipText);
        DrawLine(clockCenter, clockCenter + new Vector2(2, 1), TooltipText);
        FillRectangle(new Rectangle(x + 4, y + 1, 3, 1), TooltipText);
        x += 13;
        DrawStringWithShadow(buildTime, 0, new Vector2(x, y), TooltipText);

        if (power != null)
        {
            x += (int)Math.Ceiling(Renderer.GetTextDimensions(buildTime, 0).X) + gap;
            DrawLine(new Vector2(x + 7, y + 2), new Vector2(x + 2, y + 9), TooltipText);
            DrawLine(new Vector2(x + 2, y + 9), new Vector2(x + 7, y + 9), TooltipText);
            DrawLine(new Vector2(x + 7, y + 9), new Vector2(x + 3, y + 15), TooltipText);
            DrawStringWithShadow(power, 0, new Vector2(x + 12, y), TooltipText);
        }
    }

    private string GameDescription()
    {
        string? description = item.Description?[language];
        if (string.IsNullOrWhiteSpace(description))
            description = item.ProtocolEffect?[language];
        return string.IsNullOrWhiteSpace(description)
            ? "No game description is available.".L10N("Client:TechTree:DetailNoDescription")
            : description!;
    }

    public override void Update(GameTime gameTime)
    {
        if (Parent?.IsActive == true && Keyboard.PressedKeys.Contains(Keys.Escape))
            Close();

        base.Update(gameTime);
    }

    private void Close()
    {
        if (Parent is DarkeningPanel panel)
        {
            CloseWithMotion(() =>
            {
                WindowManager.RemoveControl(panel);
                panel.Kill();
                panel.BackgroundTexture?.Dispose();
            });
        }
    }

    public override void Kill()
    {
        motionSurface?.Dispose();
        BackgroundTexture?.Dispose();
        base.Kill();
    }

    private sealed class DetailsScrollPanel : XNAScrollPanel
    {
        public DetailsScrollPanel(WindowManager manager) : base(manager)
        {
        }

        public void SetText(string text)
        {
            var block = new XNATextBlock(WindowManager)
            {
                Name = "techTreeDetailsText",
                ClientRectangle = new Rectangle(4, 4, Width - 34, 26),
                DrawBorders = false,
                TextColor = TooltipText,
                Alpha = 0.0f
            };
            block.Text = Renderer.GetSafeString(text, block.FontIndex);
            int height = (int)Math.Ceiling(Renderer.GetTextDimensions(block.Text, block.FontIndex).Y) + 16;
            block.ClientRectangle = new Rectangle(block.X, block.Y, block.Width, height);
            ContentPanel.AddChild(block);
        }
    }
}
