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

        private void InitializeGraphicsGuides(XNALabel rendererLabel, XNALabel simdLabel, bool spacious)
        {
            if (spacious)
            {
                AddGraphicsSectionLabel("Game graphics".L10N("Client:DTAConfig:GameGraphicsHeading"), rendererLabel.X);
                AddGraphicsSectionLabel("Client interface".L10N("Client:DTAConfig:ClientInterfaceHeading"), Width / 2 + 24);
            }

            AddGraphicsHelpButton("btnRendererGuide", rendererLabel, ddRenderer,
                "How to choose a renderer".L10N("Client:DTAConfig:RendererGuideTitle"));
            AddGraphicsHelpButton("btnSimdGuide", simdLabel, ddMaxSimdLevel,
                "How to choose a SIMD level".L10N("Client:DTAConfig:SimdGuideTitle"));

            graphicsGuide = new GraphicsGuidePanel(WindowManager);
            AddChild(graphicsGuide);
            graphicsGuide.Disable();

            ddRenderer.SelectedIndexChanged += GraphicsSelectionChanged;
            ddMaxSimdLevel.SelectedIndexChanged += GraphicsSelectionChanged;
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

        private void AddGraphicsHelpButton(string name, XNALabel label, XNAClientDropDown source, string title)
        {
            var button = new XNAClientButton(WindowManager)
            {
                Name = name,
                ClientRectangle = new Rectangle(Math.Min(label.Right + 5, source.X - 22), label.Y - 2, 18, 18),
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
            bool renderer = graphicsGuideSource == ddRenderer;
            string title = renderer
                ? "How to choose a renderer".L10N("Client:DTAConfig:RendererGuideTitle")
                : "How to choose a SIMD level".L10N("Client:DTAConfig:SimdGuideTitle");

            var entries = graphicsGuideSource.Items.Select((item, index) =>
            {
                string name = renderer ? ((DirectDrawWrapper)item.Tag).UIName : (string)item.Tag;
                string advice = renderer ? RendererAdvice((DirectDrawWrapper)item.Tag) : SimdAdvice(name);
                return (name, advice, index == graphicsGuideSource.SelectedIndex);
            });

            int width = Math.Min(416, Width - 48);
            graphicsGuide.SetEntries(title, entries, width);
            graphicsGuide.X = Width - width - 28;
            graphicsGuide.Y = Math.Max(12, Math.Min(ddTranslation.Y + ddTranslation.DropDownTexture.Height + 18,
                Height - graphicsGuide.Height - 20));
            graphicsGuide.Enable();
        }

        private static string RendererAdvice(DirectDrawWrapper renderer) => renderer.InternalName switch
        {
            "Default" => "Keep the original renderer if the game already runs smoothly on your older PC."
                .L10N("Client:DTAConfig:RendererGuideDefault"),
            "CNC_DDRAW" => "Start here on Windows 10 or 11. It also works for windowed and borderless play."
                .L10N("Client:DTAConfig:RendererGuideCnc"),
            "TS_DDRAW" => "Try this if CnC-DDraw gives you a black screen or stutters on your PC."
                .L10N("Client:DTAConfig:RendererGuideTs"),
            "ReShade" => "Choose this for visual filters if your graphics card has performance to spare."
                .L10N("Client:DTAConfig:RendererGuideReShade"),
            _ => "Keep this option if it runs smoothly on your PC."
                .L10N("Client:DTAConfig:RendererGuideCustom")
        };

        private static string SimdAdvice(string level) => level switch
        {
            "Vanilla" => "Choose this if you prefer the original visuals or the other levels look wrong."
                .L10N("Client:DTAConfig:SimdGuideVanilla"),
            "Scalar" => "Try this if the game still looks wrong at SSE2. It may run more slowly."
                .L10N("Client:DTAConfig:SimdGuideScalar"),
            "SSE2" => "A conservative choice for an older PC if the game is unstable at the recommended setting."
                .L10N("Client:DTAConfig:SimdGuideSse2"),
            "AVX2" => "Recommended for most PCs. The game chooses a lower level when your processor needs it."
                .L10N("Client:DTAConfig:SimdGuideAvx2"),
            "AVX512" => "Try this if your processor supports AVX-512. Keep it if the game feels smoother."
                .L10N("Client:DTAConfig:SimdGuideAvx512"),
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
