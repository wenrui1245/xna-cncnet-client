using System;
using System.Collections.Generic;
using ClientCore.Extensions;
using DTAClient.Domain;
using Microsoft.Xna.Framework;
using Rampastring.XNAUI;

namespace DTAClient.DXGUI.Generic.OptionPanels
{
    partial class DisplayOptionsPanel
    {
        private Dictionary<string, string> rendererGuide;
        private Dictionary<string, string> simdGuide;
        private string rendererGuideTitle;
        private string simdGuideTitle;
        private string customRendererGuide;

        private void InitializeGraphicsGuides()
        {
            rendererGuideTitle = "Renderer guide".L10N("Client:DTAConfig:RendererGuideTitle");
            simdGuideTitle = "SIMD guide".L10N("Client:DTAConfig:SimdGuideTitle");
            customRendererGuide = "See the renderer's documentation.".L10N("Client:DTAConfig:RendererGuideCustom");
            rendererGuide = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["Default"] = "Original DirectDraw for testing.".L10N("Client:DTAConfig:RendererGuideDefault"),
                ["CNC_DDRAW"] = "First choice for modern Windows.".L10N("Client:DTAConfig:RendererGuideCnc"),
                ["TS_DDRAW"] = "Try if CnC-DDraw has display issues.".L10N("Client:DTAConfig:RendererGuideTs"),
                ["ReShade"] = "For post-processing effects.".L10N("Client:DTAConfig:RendererGuideReShade")
            };
            simdGuide = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["Vanilla"] = "Original drawing code for testing.".L10N("Client:DTAConfig:SimdGuideVanilla"),
                ["Scalar"] = "Plugin drawing without SIMD.".L10N("Client:DTAConfig:SimdGuideScalar"),
                ["SSE2"] = "Lower cap for compatibility tests.".L10N("Client:DTAConfig:SimdGuideSse2"),
                ["AVX2"] = "Recommended for everyday play.".L10N("Client:DTAConfig:SimdGuideAvx2"),
                ["AVX512"] = "Benchmark on supported CPUs.".L10N("Client:DTAConfig:SimdGuideAvx512")
            };
        }

        protected override void DrawPanel()
        {
            base.DrawPanel();
            if (simdGuide == null)
                return;

            const int margin = 12;
            const int columnGap = 12;
            const int headerHeight = 25;
            int top = Math.Max(chkBackBufferInVRAM.Bottom, ddTranslation.Bottom) + 12;
            int rows = Math.Max(ddRenderer.Items.Count, ddMaxSimdLevel.Items.Count);
            int rowHeight = Math.Min(23, (Height - top - margin - headerHeight - 5) / rows);
            if (rowHeight < 15)
                return;

            int columnWidth = (Width - margin * 2 - columnGap) / 2;
            int guideHeight = headerHeight + rowHeight * rows + 5;
            var rendererBounds = new Rectangle(margin, top, columnWidth, guideHeight);
            var simdBounds = new Rectangle(rendererBounds.Right + columnGap, top, columnWidth, guideHeight);
            DrawGuideSurface(rendererBounds, rendererGuideTitle);
            DrawGuideSurface(simdBounds, simdGuideTitle);

            for (int i = 0; i < ddRenderer.Items.Count; i++)
            {
                if (ddRenderer.Items[i].Tag is DirectDrawWrapper renderer)
                {
                    string description = rendererGuide.TryGetValue(renderer.InternalName, out string help)
                        ? help
                        : customRendererGuide;
                    DrawGuideRow(rendererBounds, top + headerHeight + i * rowHeight, rowHeight,
                        renderer.UIName, description, i == ddRenderer.SelectedIndex);
                }
            }

            for (int i = 0; i < ddMaxSimdLevel.Items.Count; i++)
            {
                var level = (string)ddMaxSimdLevel.Items[i].Tag;
                DrawGuideRow(simdBounds, top + headerHeight + i * rowHeight, rowHeight,
                    level, simdGuide[level], i == ddMaxSimdLevel.SelectedIndex);
            }
        }

        private void DrawGuideSurface(Rectangle bounds, string title)
        {
            FillRectangle(bounds, new Color(7, 23, 33));
            DrawRectangle(bounds, new Color(36, 73, 91), 1);
            DrawString(title, 0, new Vector2(bounds.X + 9, bounds.Y + 4), new Color(144, 209, 226));
        }

        private void DrawGuideRow(Rectangle bounds, int y, int height, string name, string description, bool selected)
        {
            const int font = 0;
            const int padding = 9;
            const int nameWidth = 85;
            if (selected)
                FillRectangle(new Rectangle(bounds.X + 3, y, bounds.Width - 6, height), new Color(19, 48, 62));

            int textY = y + Renderer.GetSingleLineTextYPadding(font, height);
            DrawGuideText(name, new Vector2(bounds.X + padding, textY), nameWidth - 6,
                selected ? new Color(237, 199, 132) : new Color(209, 226, 234));
            DrawGuideText(description, new Vector2(bounds.X + padding + nameWidth, textY),
                bounds.Width - padding * 2 - nameWidth, new Color(174, 194, 204));
        }

        private void DrawGuideText(string text, Vector2 position, int availableWidth, Color color)
        {
            const int font = 0;
            float measured = Renderer.GetTextDimensions(text, font).X;
            float scale = measured > availableWidth ? (float)availableWidth / measured : 1f;
            DrawString(text, font, position, color, scale);
        }
    }
}
