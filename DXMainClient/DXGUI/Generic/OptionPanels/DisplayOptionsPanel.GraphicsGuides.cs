using System;
using System.Collections.Generic;
using System.Linq;
using ClientCore.Extensions;
using ClientGUI;
using DTAClient.Domain;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Rampastring.XNAUI;
using Rampastring.XNAUI.XNAControls;

namespace DTAClient.DXGUI.Generic.OptionPanels
{
    partial class DisplayOptionsPanel
    {
        private GraphicsGuidePanel graphicsGuide;
        private XNAClientDropDown graphicsGuideSource;

        private static string RenderModeGuideTitle => "Choosing a render mode".L10N("Client:DTAConfig:RenderModeGuideTitle");
        private static string ColorPrecisionGuideTitle => "Choosing color precision".L10N("Client:DTAConfig:ColorPrecisionGuideTitle");

        private void InitializeGraphicsGuides(int leftColumnX, bool spacious)
        {
            if (spacious)
            {
                AddGraphicsSectionLabel("Game graphics".L10N("Client:DTAConfig:GameGraphicsHeading"), leftColumnX);
                AddGraphicsSectionLabel("Client interface".L10N("Client:DTAConfig:ClientInterfaceHeading"), Width / 2 + 24);
            }

            AddGraphicsHelpButton("btnRendererGuide", ddRenderer, RenderModeGuideTitle);
            AddGraphicsHelpButton("btnColorPrecisionGuide", ddColorPrecision, ColorPrecisionGuideTitle);

            graphicsGuide = new GraphicsGuidePanel(WindowManager);
            AddChild(graphicsGuide);
            graphicsGuide.Disable();

            ddRenderer.SelectedIndexChanged += GraphicsSelectionChanged;
            ddColorPrecision.SelectedIndexChanged += GraphicsSelectionChanged;
        }

        private void AddGraphicsSectionLabel(string text, int x)
        {
            AddChild(new XNALabel(WindowManager)
            {
                ClientRectangle = new Rectangle(x, 20, 0, 0),
                FontIndex = 1,
                Text = text,
                TextColor = new Color(148, 207, 225)
            });
        }

        private void AddGraphicsHelpButton(string name, XNAClientDropDown source, string title)
        {
            var button = new XNAClientButton(WindowManager)
            {
                Name = name,
                ClientRectangle = new Rectangle(source.X - 30, source.Y, 18, 18),
                IdleTexture = AssetLoader.LoadTexture("questionMark.png"),
                HoverTexture = AssetLoader.LoadTexture("questionMark_c.png"),
                ToolTipText = title
            };
            button.LeftClick += (_, _) =>
            {
                if (graphicsGuide.Visible && graphicsGuideSource == source)
                {
                    graphicsGuide.Disable();
                    return;
                }

                graphicsGuideSource = source;
                ShowGraphicsGuide();
            };
            AddChild(button);
        }

        private void GraphicsSelectionChanged(object sender, EventArgs e)
        {
            if (graphicsGuide.Visible && sender == graphicsGuideSource)
                ShowGraphicsGuide();
        }

        private void ShowGraphicsGuide()
        {
            string title = graphicsGuideSource == ddRenderer ? RenderModeGuideTitle : ColorPrecisionGuideTitle;
            var entries = graphicsGuideSource.Items.Select((item, index) =>
                (item.Text, GraphicsAdvice(item.Tag), index == graphicsGuideSource.SelectedIndex));

            int width = Math.Min(416, Width - 48);
            graphicsGuide.SetEntries(title, entries, width);
            graphicsGuide.X = Width - width - 28;
            graphicsGuide.Y = Math.Max(12, Math.Min(ddTranslation.Y + ddTranslation.DropDownTexture.Height + 18,
                Height - graphicsGuide.Height - 20));
            graphicsGuide.Enable();
        }

        private static string GraphicsAdvice(object option) => option switch
        {
            YrRenderMode.Auto => "Recommended. The game chooses a renderer based on hardware support and performance."
                .L10N("Client:DTAConfig:RenderModeGuideAuto"),
            YrRenderMode.CPU => "Draw on the CPU. Use DX9 for display, or GDI if DX9 is unavailable. No DX11 required."
                .L10N("Client:DTAConfig:RenderModeGuideCPU"),
            YrRenderMode.GPU => "Use DX11 hardware acceleration. If the GPU lacks feature level 11_0, the CPU draws the battlefield instead."
                .L10N("Client:DTAConfig:RenderModeGuideGPU"),
            YrColorPrecision.Auto => "Follow the mod's preferred color format. The game checks device support automatically."
                .L10N("Client:DTAConfig:ColorPrecisionGuideAuto"),
            YrColorPrecision.RGB565 => "Use 16-bit color for compatibility. Gradients may show visible bands."
                .L10N("Client:DTAConfig:ColorPrecisionGuide565"),
            YrColorPrecision.RGB888 => "Use 24-bit color for smoother gradients. Falls back to RGB565 if unavailable."
                .L10N("Client:DTAConfig:ColorPrecisionGuide888"),
            _ => string.Empty
        };

        protected override void OnVisibleChanged(object sender, EventArgs args)
        {
            base.OnVisibleChanged(sender, args);
            if (!Visible)
                graphicsGuide?.Disable();
        }

        public override void Update(GameTime gameTime)
        {
            base.Update(gameTime);
            if (graphicsGuide?.Visible == true && IsActive && Keyboard.PressedKeys.Contains(Keys.Escape))
                graphicsGuide.Disable();
        }

        private sealed class GraphicsGuidePanel : XNAPanel
        {
            private const int RowStart = 39;
            private const int Padding = 12;
            private const int NameWidth = 92;
            private readonly List<(string Name, string Advice, bool Selected, int Height)> rows = new();
            private string title = string.Empty;
            private XNAClientButton closeButton;

            public GraphicsGuidePanel(WindowManager windowManager) : base(windowManager)
            {
                Name = nameof(GraphicsGuidePanel);
            }

            public override void Initialize()
            {
                DrawBorders = false;
                closeButton = new XNAClientButton(WindowManager)
                {
                    Name = "btnCloseGraphicsGuide",
                    ClientRectangle = new Rectangle(0, 7, 75, 23),
                    Text = "Close".L10N("Client:Main:ButtonClose")
                };
                closeButton.LeftClick += (_, _) => Disable();
                AddChild(closeButton);
                base.Initialize();
            }

            public void SetEntries(string caption, IEnumerable<(string Name, string Advice, bool Selected)> entries,
                int width)
            {
                title = caption;
                rows.Clear();
                int height = RowStart + 7;
                foreach (var entry in entries)
                {
                    string text = Renderer.FixText(entry.Advice, 0, width - Padding * 2 - NameWidth).Text;
                    int rowHeight = Math.Max(25, (int)Math.Ceiling(Renderer.GetTextDimensions(text, 0).Y) + 8);
                    rows.Add((entry.Name, text, entry.Selected, rowHeight));
                    height += rowHeight;
                }

                ClientRectangle = new Rectangle(X, Y, width, height);
                closeButton.X = width - closeButton.Width - 8;
            }

            protected override void DrawPanel()
            {
                FillControlArea(new Color(8, 25, 36));
                DrawRectangle(new Rectangle(0, 0, Width, Height), new Color(54, 104, 124), 1);
                DrawString(title, 1, new Vector2(Padding, 9), new Color(154, 218, 238));
                FillRectangle(new Rectangle(Padding, 32, Width - Padding * 2, 1), new Color(42, 78, 94));

                int y = RowStart;
                foreach (var row in rows)
                {
                    if (row.Selected)
                        FillRectangle(new Rectangle(5, y, Width - 10, row.Height), new Color(22, 54, 69));

                    DrawString(row.Name, 0, new Vector2(Padding, y + 3),
                        row.Selected ? new Color(247, 203, 132) : new Color(211, 230, 237));
                    DrawString(row.Advice, 0, new Vector2(Padding + NameWidth, y + 3), new Color(182, 203, 213));
                    y += row.Height;
                }
            }
        }
    }
}
