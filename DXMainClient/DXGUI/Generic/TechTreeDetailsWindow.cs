#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;

using ClientCore.Extensions;
using ClientCore.I18N;
using ClientGUI;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Rampastring.XNAUI;
using Rampastring.XNAUI.XNAControls;

namespace DTAClient.DXGUI.Generic;

internal sealed class TechTreeDetailsWindow : XNAWindow
{
    private readonly TechTreeObject item;
    private readonly int language;

    public TechTreeDetailsWindow(WindowManager manager, TechTreeObject item, int language) : base(manager)
    {
        this.item = item;
        this.language = language;
    }

    public override void Initialize()
    {
        Name = nameof(TechTreeDetailsWindow);
        ClientRectangle = new Rectangle(0, 0, Math.Min(620, WindowManager.RenderResolutionX - 32),
            Math.Min(456, WindowManager.RenderResolutionY - 36));
        BackgroundTexture = AssetLoader.CreateTexture(new Color(12, 26, 38), 1, 1);
        PanelBackgroundDrawMode = PanelBackgroundImageDrawMode.STRETCHED;

        var heading = new XNALabel(WindowManager)
        {
            Name = "lblTechTreeDetailsName",
            FontIndex = 1,
            Text = Renderer.GetStringWithLimitedWidth(item.Names[language], 1, Width - 28),
            ClientRectangle = new Rectangle(14, 13, 0, 0)
        };
        AddChild(heading);

        var scroll = new DetailsScrollPanel(WindowManager)
        {
            Name = "techTreeDetailsScroll",
            ClientRectangle = new Rectangle(14, 45, Width - 28, Height - 90),
            AllowScroll = (false, true)
        };
        AddChild(scroll);
        scroll.SetText(DetailsText());

        var back = new XNAClientButton(WindowManager)
        {
            Name = "btnTechTreeDetailsBack",
            Text = "Back".L10N("Client:TechTree:Back"),
            ClientRectangle = new Rectangle((Width - UIDesignConstants.BUTTON_WIDTH_133) / 2,
                Height - 33, UIDesignConstants.BUTTON_WIDTH_133, UIDesignConstants.BUTTON_HEIGHT)
        };
        back.LeftClick += (_, _) => Close();
        AddChild(back);

        base.Initialize();
        CenterOnParent();
    }

    private string DetailsText()
    {
        var lines = new List<string>();
        if (item.Production is { } stats)
        {
            CultureInfo culture = Translation.Instance.Culture;
            int seconds = stats.BuildFrames / 15;
            lines.Add("Cost".L10N("Client:TechTree:DetailCost") + "  " + stats.Cost.ToString("N0", culture));
            lines.Add(stats.Power > 0
                ? "Power output".L10N("Client:TechTree:DetailPowerOutput") + "  +" + stats.Power.ToString("N0", culture)
                : "Power use".L10N("Client:TechTree:DetailPowerUse") + "  " + (-(long)stats.Power).ToString("N0", culture));
            lines.Add("Base build time".L10N("Client:TechTree:DetailBuildTime") + "  " +
                string.Format(culture, "{0}:{1:00}", seconds / 60, seconds % 60));
            lines.Add("One factory, full power, game time.".L10N("Client:TechTree:DetailTimeBasis"));
            lines.Add("");
        }

        string? description = item.Description?[language];
        if (string.IsNullOrWhiteSpace(description))
            description = item.ProtocolEffect?[language];
        lines.Add("Game description".L10N("Client:TechTree:DetailDescription"));
        lines.Add(string.IsNullOrWhiteSpace(description)
            ? "No game description is available.".L10N("Client:TechTree:DetailNoDescription")
            : description!);
        return string.Join("\n", lines);
    }

    public override void Update(GameTime gameTime)
    {
        if (Parent?.IsActive == true && Keyboard.PressedKeys.Contains(Keys.Escape))
        {
            Close();
            return;
        }
        base.Update(gameTime);
    }

    private void Close()
    {
        if (Parent is DarkeningPanel panel)
        {
            WindowManager.RemoveControl(panel);
            panel.Kill();
            panel.BackgroundTexture?.Dispose();
        }
    }

    public override void Kill()
    {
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
                Alpha = 0.0f
            };
            block.Text = Renderer.GetSafeString(text, block.FontIndex);
            int height = (int)Math.Ceiling(Renderer.GetTextDimensions(block.Text, block.FontIndex).Y) + 16;
            block.ClientRectangle = new Rectangle(block.X, block.Y, block.Width, height);
            ContentPanel.AddChild(block);
        }
    }
}
