using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Rampastring.XNAUI;
using Rampastring.XNAUI.XNAControls;

namespace DTAClient.DXGUI.Generic
{
    /// <summary>Fits translated option captions into the space available in their existing rows.</summary>
    internal static class OptionTextLayout
    {
        private const int ControlGap = 6;
        private const int RowTolerance = 5;

        private sealed class Entry(XNAControl control)
        {
            public XNAControl Control { get; } = control;
            public Rectangle Original { get; } = GetBounds(control);
            public Rectangle Positioned { get; set; }
        }

        public static int Reflow(IEnumerable<XNAControl> controls, int rightEdge)
        {
            var entries = controls.Where(control => control.Visible && control is not XNAPanel)
                .Select(control => new Entry(control)).OrderBy(entry => entry.Original.Top).ToArray();

            foreach (var entry in entries)
            {
                int limit = rightEdge;
                foreach (var neighbor in entries)
                {
                    if (neighbor.Original.Left > entry.Original.Left &&
                        neighbor.Original.Top < entry.Original.Bottom &&
                        entry.Original.Top < neighbor.Original.Bottom)
                    {
                        limit = Math.Min(limit, neighbor.Original.Left - ControlGap);
                    }
                }

                WrapCaption(entry.Control, limit - entry.Original.Left);
                entry.Positioned = GetBounds(entry.Control);
            }

            int bottom = 0;
            for (int row = 0; row < entries.Length;)
            {
                int next = row + 1;
                while (next < entries.Length && entries[next].Original.Top - entries[row].Original.Top <= RowTolerance)
                    next++;

                int shift = 0;
                for (int i = row; i < next; i++)
                {
                    Rectangle current = entries[i].Positioned;
                    for (int j = 0; j < row; j++)
                    {
                        var previous = entries[j];
                        Rectangle above = previous.Positioned;
                        if (above.Bottom > previous.Original.Bottom &&
                            current.Left < above.Right && above.Left < current.Right)
                        {
                            shift = Math.Max(shift, above.Bottom + ControlGap - current.Top);
                        }
                    }
                }

                for (int i = row; i < next; i++)
                {
                    var entry = entries[i];
                    entry.Control.Y += shift;
                    entry.Positioned = GetBounds(entry.Control);
                    bottom = Math.Max(bottom, entry.Positioned.Bottom);
                }

                row = next;
            }

            return bottom;
        }

        public static void WrapCaption(XNAControl control, int availableWidth)
        {
            if (string.IsNullOrWhiteSpace(control.Text))
                return;

            int font;
            int textWidth = availableWidth;
            switch (control)
            {
                case XNALabel { TextAnchor: LabelTextAnchorInfo.NONE } label:
                    font = label.FontIndex;
                    break;
                case XNACheckBox checkBox:
                    font = checkBox.FontIndex;
                    textWidth -= (checkBox.CheckedTexture?.Width ?? 0) + checkBox.TextPadding;
                    break;
                case XNAButton { AdaptiveText: true } button:
                    font = button.FontIndex;
                    textWidth = Math.Min(availableWidth, button.Width) - 12;
                    break;
                default:
                    return;
            }

            if (textWidth < 16 || Renderer.MeasureString(control.Text, font).X <= textWidth)
                return;

            var fitted = Renderer.FixText(control.Text, font, textWidth).Text.Split('\n').Select(line => line.TrimStart())
                .SelectMany(line => Renderer.MeasureString(line, font).X > textWidth
                    ? Renderer.GetFixedTextLines(line, font, textWidth, keepBlankLines: true)
                    : (IEnumerable<string>)new[] { line });
            control.Text = string.Join("\n", fitted);
            if (control is XNAButton)
                control.Height = Math.Max(control.Height, (int)Math.Ceiling(Renderer.GetTextDimensions(control.Text, font).Y) + 8);
        }

        public static void ScrollIfOverflowing(XNAPanel panel, int contentBottom)
        {
            if (contentBottom <= panel.Height)
                return;

            var controls = panel.Children.ToArray();
            var scroll = new OptionScrollPanel(panel.WindowManager)
            {
                ClientRectangle = new Rectangle(0, 0, panel.Width, panel.Height),
                DrawBorders = false,
                IncludeHiddenChildrenInContentSize = false,
                AllowScroll = (false, true),
                AllowKeyboardInput = false,
                ScrollStep = 24,
                OverscrollMargin = new Point(0, 6)
            };
            panel.AddChild(scroll);
            foreach (var control in controls)
            {
                panel.RemoveChild(control);
                scroll.AddExistingOption(control);
            }
            scroll.SetContentBottom(contentBottom);
        }

        private static Rectangle GetBounds(XNAControl control)
        {
            var bounds = control.ClientRectangle;
            if (control is XNALabel label && !string.IsNullOrEmpty(label.Text))
            {
                Vector2 textSize = Renderer.GetTextDimensions(label.Text, label.FontIndex);
                bounds.Width = (int)Math.Ceiling(textSize.X);
                bounds.Height = (int)Math.Ceiling(textSize.Y);
            }

            return bounds;
        }

        private sealed class OptionScrollPanel(WindowManager windowManager) : XNAScrollPanel(windowManager)
        {
            public void AddExistingOption(XNAControl control) => ContentPanel.AddChildWithoutInitialize(control);

            public void SetContentBottom(int bottom) => ContentPanel.AddChild(new XNAPanel(WindowManager)
            {
                ClientRectangle = new Rectangle(0, bottom - 1, 1, 1),
                DrawBorders = false,
                InputEnabled = false
            });
        }
    }
}
